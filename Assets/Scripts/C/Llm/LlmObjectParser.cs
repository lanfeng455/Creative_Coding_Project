// LlmObjectParser.cs —— Prototype C：LLM 物件解析通道（请求 → 严格 JSON → Schema 校验）
// 只负责「单词 → ObjectDefinition」，不构造 ObjectSpec、不碰生成参数与场景布局。
// 同时实现 IPromptFiller，把最近一次成功解析的两段描述以同步方式提供给旧的填充接口。
// 判定顺序：物件字典（直接命中 / 规范名纠错，均不重新解析物件）→ LLM（带字典相似条目参考）→ 新判定写回字典。
// 字典命中但能力尚未判定时，会补一次轻量的「能力分类」请求并把结论写回；失败不阻塞生成。

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PrototypeC
{
    public class LlmObjectParser : IPromptFiller
    {
        /// <summary>Schema 不合法或组合非法时的总尝试次数（含首次）；「不可识别」是合法结果，不重试。</summary>
        public int maxAttempts = 2;

        /// <summary>
        /// LLM 没有明确写出 capabilities 字段时，补一次轻量的「能力分类」请求并写回。
        /// 覆盖两类情况：字典命中但条目未判定、新物件的主解析没有考虑能力。
        /// 关闭后完全按已有 capabilities 执行（旧行为）。
        /// </summary>
        public bool inferMissingCapabilities = true;

        private readonly ILlmChatClient _client;
        private ObjectParseResult _lastResult;
        private string _lastInput = string.Empty;

        public LlmObjectParser(ILlmChatClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        /// <summary>按 LlmConfig 的配置创建真实通道。</summary>
        public static LlmObjectParser CreateDefault()
        {
            var client = new LlmChatClient(LlmConfig.ApiKey, LlmConfig.BaseUrl, LlmConfig.Model)
            {
                disableThinking = LlmConfig.DisableThinking,
            };

            return new LlmObjectParser(client);
        }

        public ObjectParseResult LastResult => _lastResult;

        public async Task<ObjectParseResult> ParseAsync(string input, CancellationToken ct = default)
        {
            string word = (input ?? string.Empty).Trim();
            _lastInput = word;

            if (string.IsNullOrEmpty(word))
            {
                return Remember(new ObjectParseResult
                {
                    status = ObjectParseStatus.InvalidSchema,
                    error = "输入为空",
                });
            }

            // —— 字典直接命中：不再重新解析物件；但如果能力还没判定过，补一次能力分类 ——
            if (ObjectPropertyDictionary.TryGet(word, out ObjectDefinition dictionaryHit))
            {
                await EnsureCapabilitiesAsync(word, dictionaryHit, ct);
                return Remember(new ObjectParseResult
                {
                    status = ObjectParseStatus.Ok,
                    definition = dictionaryHit,
                    fromDictionary = true,
                });
            }

            // 新物件：把字典里相似条目作为参考交给 LLM，保持同类物件的判定口径一致
            List<ObjectDefinition> similar = ObjectPropertyDictionary.FindSimilar(word);

            if (_client is LlmChatClient http && string.IsNullOrEmpty(http.apiKey))
            {
                return Remember(new ObjectParseResult
                {
                    status = ObjectParseStatus.RequestFailed,
                    error = $"未配置 LLM API Key（来源：{LlmConfig.Source}）。" +
                            LlmConfig.DescribeSearchedLocations() +
                            $"\n修复：设置环境变量 {LlmConfig.ApiKeyEnvironmentVariable}，" +
                            $"或写入 {LlmConfig.ProjectRootConfigPath}（{{\"apiKey\":\"sk-...\"}}）；" +
                            $"也可在 {LlmConfig.FallbackFileName} 里补 \"llmApiKey\":\"sk-...\"。",
                });
            }

            string lastError = "未知错误";
            string lastRaw = string.Empty;
            ObjectParseStatus lastStatus = ObjectParseStatus.InvalidSchema;

            for (int attempt = 1; attempt <= Mathf.Max(1, maxAttempts); attempt++)
            {
                // 第一次用标准 Prompt + 字典相似条目参考；重试时把上一次的拒绝原因（Schema / 非法组合）带回去
                string prompt = attempt == 1
                    ? LlmObjectPrompt.BuildUserPrompt(word, similar)
                    : LlmObjectPrompt.BuildRetryPrompt(word, lastError, similar);

                string raw;
                try
                {
                    raw = await _client.CompleteAsync(LlmObjectPrompt.SystemPrompt, prompt, ct);
                }
                catch (OperationCanceledException)
                {
                    return Remember(new ObjectParseResult
                    {
                        status = ObjectParseStatus.RequestFailed,
                        error = "请求已取消",
                    });
                }
                catch (Exception e)
                {
                    lastError = e.Message;
                    if (attempt < maxAttempts) continue;
                    return Remember(new ObjectParseResult
                    {
                        status = ObjectParseStatus.RequestFailed,
                        error = lastError,
                    });
                }

                ObjectParseResult result = ObjectDefinitionValidator.Validate(raw);
                lastRaw = raw;

                if (result.status == ObjectParseStatus.Ok || result.status == ObjectParseStatus.Unrecognized)
                {
                    if (result.status == ObjectParseStatus.Ok)
                    {
                        // LLM 已归一出规范名：若字典里已有该物件（多半是用户纠正过），以字典为准，不写回。
                        // 能力判定要挂在字典条目上，绝不能拿 LLM 的临时定义去覆盖用户纠正。
                        if (ObjectPropertyDictionary.TryGet(result.definition.objectName, out ObjectDefinition corrected))
                        {
                            bool freshDecided = result.definition.capabilitiesDecided;
                            string[] freshCapabilities = result.definition.capabilities;
                            result.definition = corrected;
                            result.fromDictionary = true;

                            if (!corrected.capabilitiesDecided)
                            {
                                if (freshDecided)
                                    ObjectPropertyDictionary.SetCapabilities(corrected, freshCapabilities);
                                else
                                    await EnsureCapabilitiesAsync(word, corrected, ct);
                            }
                        }
                        else
                        {
                            // 主解析没写 capabilities（旧 Prompt / 模型偷懒）：先补一次能力判定再落库。
                            // 明确写了空串 = LLM 认为没有能力，不再额外请求。
                            if (!result.definition.capabilitiesDecided)
                                await EnsureCapabilitiesAsync(word, result.definition, ct);

                            // 全新物件：写进字典，之后的相同输入直接命中，同时成为后续相似物件的参考
                            ObjectPropertyDictionary.AddOrReplace(result.definition);
                        }
                    }
                    return Remember(result);
                }

                lastError = result.error;
                lastStatus = result.status;

                if (attempt < maxAttempts)
                {
                    Debug.LogWarning($"[PrototypeC] LLM 输出未通过校验（{result.error}），重试第 {attempt + 1} 次");
                }
            }

            return Remember(new ObjectParseResult
            {
                status = lastStatus,
                error = lastError,
                rawText = lastRaw,
            });
        }

        /// <summary>
        /// 字典命中后的能力补判定：只在「能力未判定」时触发一次，成功后写回字典（空能力也算结论）。
        /// 没有 API Key / 请求失败 / 输出不合法时直接跳过，不阻塞物件生成，下次命中会重试。
        /// </summary>
        private async Task EnsureCapabilitiesAsync(string word, ObjectDefinition definition, CancellationToken ct)
        {
            if (!inferMissingCapabilities || definition == null || definition.capabilitiesDecided) return;
            if (_client is LlmChatClient http && string.IsNullOrEmpty(http.apiKey)) return;

            string raw;
            try
            {
                raw = await _client.CompleteAsync(
                    LlmObjectPrompt.BuildCapabilitySystemPrompt(),
                    LlmObjectPrompt.BuildCapabilityUserPrompt(word, definition),
                    ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PrototypeC] 能力判定失败（{definition.objectName}）：{e.Message}；" +
                                 "本次按无能力继续，下次命中会重试。");
                return;
            }

            if (!ObjectDefinitionValidator.TryValidateCapabilityResponse(raw, out string[] capabilities, out string error))
            {
                Debug.LogWarning($"[PrototypeC] 能力判定输出无效（{definition.objectName}）：{error}；" +
                                 "本次按无能力继续，下次命中会重试。");
                return;
            }

            ObjectPropertyDictionary.SetCapabilities(definition, capabilities);

            string text = capabilities.Length > 0 ? string.Join(",", capabilities) : "无";
            Debug.Log($"[PrototypeC] 能力判定：{definition.objectName} → {text}（已写回字典）");
        }

        /// <summary>把最近一次成功解析的两段描述交给旧填充接口；输入需与最近一次解析一致。</summary>
        public bool TryFill(string objectName, out string objectDescription, out string sizeDescription)
        {
            objectDescription = null;
            sizeDescription = null;

            if (_lastResult == null || !_lastResult.IsSuccess || _lastResult.definition == null) return false;
            if (!string.Equals((objectName ?? string.Empty).Trim(), _lastInput, StringComparison.OrdinalIgnoreCase)) return false;

            objectDescription = _lastResult.definition.objectDescription;
            sizeDescription = _lastResult.definition.sizeDescription;
            return true;
        }

        private ObjectParseResult Remember(ObjectParseResult result)
        {
            _lastResult = result;
            return result;
        }
    }
}
