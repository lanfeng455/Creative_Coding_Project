// WordProbabilitySystem.cs —— 词汇概率辅助系统（Prototype C / TemplateC_LanMay 专用）
// 组装三个模块并接到现有字符雨生成器：
//   LocalWordDictionary（本地词典） → WordMatcher（STT / 打字机匹配） → LetterProbabilityModifier（字母权重）
// 只对 B1EventScheduler 的"纯随机字母"分支叠加权重，不改变原有恐龙需求 / 火灾聚焦等逻辑。
// 场景内自动挂载，其他场景（TemplateB1 / TemplateB2）完全不受影响。

using System;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using PrototypeC.Words;

namespace PrototypeC
{
    public sealed class WordProbabilitySystem : MonoBehaviour
    {
        public static WordProbabilitySystem Instance { get; private set; }
        /// <summary>系统已就绪（词典加载成功）时，语音监听器不再走旧的整词聚焦。</summary>
        public static bool HasActiveInstance => Instance != null && Instance._matcher != null;

        [Header("本地词典")]
        [Tooltip("相对 StreamingAssets 的词典路径，一行一个单词（自动转大写）")]
        public string dictionaryFile = "PINOSAUR/word_list.txt";

        [Header("词汇匹配")]
        [Tooltip("STT 识别结果的有效期（秒）。需要在有效期内把词拼完，过期后改用打字机匹配")]
        public float sttValidSeconds = 20f;
        [Tooltip("每次最多保留几个候选词（按与词典词的相似度排序）")]
        public int maxCandidates = 5;
        [Tooltip("识别词与词典完全一致时的权重")]
        public float sttExactWeight = 1f;
        [Tooltip("词典内最近词的最低相似度（0~1）。低于此值视为没听到物件词，不调整概率")]
        public float minSttSimilarity = 0.30f;

        [Header("Whisper 识别偏置")]
        [Tooltip("把词典词作为 Whisper 初始提示词，让解码更偏向这些物件词（不改变识别流程）")]
        public bool biasWhisperWithDictionary = true;
        [Tooltip("提示词最多使用多少个词典词（受 Whisper 约 224 token 限制，建议 100~160）")]
        public int whisperPromptMaxWords = 150;

        [Header("STT 强辅助（目标：30 秒内拼出想加的物件）")]
        [Tooltip("下一个该输入字母的相对权重，越大越容易连续掉出正确字母")]
        public float sttNextLetterWeight = 120f;
        [Tooltip("后续字母相对前一个字母的衰减（0.35 表示 L 是 B 的 35%，E 是 L 的 35%）")]
        [Range(0.05f, 0.95f)] public float sttLetterDecay = 0.35f;
        [Tooltip("非目标字母的相对权重，越小越不会掉出无关字母")]
        public float sttOtherLetterWeight = 0.02f;
        [Tooltip("识别相似度很低时仍保留的最低引导强度")]
        [Range(0f, 1f)] public float sttMinConfidence = 0.5f;

        [Header("打字机辅助（温和，保留随机性）")]
        [Tooltip("非目标字母的基础权重")]
        public float typingBaseWeight = 1f;
        [Tooltip("候选词剩余字母的额外权重（普通匹配保持温和）")]
        public float typingLetterBoost = 1.5f;

        [Header("引用（留空自动查找）")]
        public B1EventScheduler scheduler;
        public TypeWriterB1 typeWriter;

        [Header("调试")]
        [Tooltip("候选词 / 字母权重变化时打印日志")]
        public bool logCandidates = true;

        private LocalWordDictionary _dictionary;
        private WordMatcher _matcher;
        private LetterProbabilityModifier _modifier;
        private WhisperVoiceListener _whisper;
        private VoskVoiceListener _vosk;
        private string _lastLogged;
        private bool _hooked;
        private bool _firstProvideLogged;

        // —— 场景自动挂载（只对 TemplateC_LanMay 生效）——

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttach(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryAttach(scene);

        private static void TryAttach(Scene scene)
        {
            if (!string.Equals(scene.name, PrototypeCStage.TrimmedSceneName)) return;
            if (Instance != null) return;

            B1EventScheduler target = FindObjectOfType<B1EventScheduler>();
            if (target == null) return;
            if (target.GetComponent<WordProbabilitySystem>() != null) return;

            target.gameObject.AddComponent<WordProbabilitySystem>();
        }

        // —— 生命周期 ——

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (scheduler == null) scheduler = FindObjectOfType<B1EventScheduler>();
            if (typeWriter == null) typeWriter = FindObjectOfType<TypeWriterB1>();

            LoadDictionary();
            if (_matcher == null) return;

            SubscribeWhisper();
            SubscribeVosk();
            if (_whisper == null && _vosk == null)
                Debug.LogWarning("[WordProb] 未找到语音监听器：语音匹配不可用，打字机前缀匹配仍然生效");

            ApplyWhisperVocabularyBias();

            if (scheduler != null)
            {
                scheduler.externalLetterWeights = ProvideWeights;
                _hooked = true;
                Debug.Log("[WordProb] 已接入 B1EventScheduler 字母生成（随机字母分支）");
            }
            else
            {
                Debug.LogWarning("[WordProb] 场景里没有 B1EventScheduler：字母概率调整未接入");
            }
        }

        private void OnDestroy()
        {
            if (_whisper != null)
            {
                _whisper.TranscriptRecognized -= OnTranscriptRecognized;
                _whisper = null;
            }

            if (_vosk != null)
            {
                _vosk.TranscriptRecognized -= OnTranscriptRecognized;
                _vosk = null;
            }

            if (_hooked && scheduler != null)
            {
                scheduler.externalLetterWeights = null;
                _hooked = false;
            }

            if (Instance == this) Instance = null;
        }

        private void LoadDictionary()
        {
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, dictionaryFile);
            try
            {
                _dictionary = LocalWordDictionary.LoadFromFile(path);
                _matcher = new WordMatcher(_dictionary)
                {
                    SttValidSeconds = sttValidSeconds,
                    MaxCandidates = maxCandidates,
                    ExactWeight = sttExactWeight,
                    MinSttSimilarity = minSttSimilarity
                };
                _modifier = new LetterProbabilityModifier
                {
                    SttNextLetterWeight = sttNextLetterWeight,
                    SttLetterDecay = sttLetterDecay,
                    SttOtherLetterWeight = sttOtherLetterWeight,
                    SttMinConfidence = sttMinConfidence,
                    TypingBaseWeight = typingBaseWeight,
                    TypingLetterBoost = typingLetterBoost
                };

                Debug.Log($"[WordProb] 词典已加载：{_dictionary.Count} 个单词（{dictionaryFile}）");
            }
            catch (Exception e)
            {
                Debug.LogError($"[WordProb] 词典加载失败，字母概率辅助不会生效：{e.Message}\n路径：{path}");
            }
        }

        private void SubscribeWhisper()
        {
            _whisper = FindObjectOfType<WhisperVoiceListener>();
            if (_whisper != null) _whisper.TranscriptRecognized += OnTranscriptRecognized;
        }

        private void SubscribeVosk()
        {
            _vosk = FindObjectOfType<VoskVoiceListener>();
            if (_vosk != null) _vosk.TranscriptRecognized += OnTranscriptRecognized;
        }

        /// <summary>把词典词作为 Whisper 初始提示词，给识别一个"物件词"的范围，降低听成无关常用词的概率。</summary>
        private void ApplyWhisperVocabularyBias()
        {
            if (!biasWhisperWithDictionary || _whisper == null || _dictionary == null) return;

            int count = Math.Max(1, whisperPromptMaxWords);
            var builder = new StringBuilder("Objects in the dinosaur world:");
            for (int i = 0; i < _dictionary.Words.Count && i < count; i++)
                builder.Append(' ').Append(_dictionary.Words[i].ToLowerInvariant());

            _whisper.SetVocabularyPrompt(builder.ToString());
            if (logCandidates)
                Debug.Log($"[WordProb] 已向 Whisper 注入词典偏置：{Math.Min(count, _dictionary.Count)} 个物件词");
        }

        private void OnTranscriptRecognized(string text)
        {
            if (_matcher == null) return;

            _matcher.SetSttResult(text, Time.time);
            if (!logCandidates) return;

            // 立刻把「词典内最近的候选」和加权字母打出来，避免误以为系统没生效
            var stt = _matcher.MatchStt(text, maxCandidates);
            if (stt.Count == 0)
            {
                Debug.Log($"[WordProb] STT「{text}」在词典里没有足够接近的物件词 → 不调整字母概率");
                return;
            }

            string typed = typeWriter != null ? typeWriter.BufferText : string.Empty;
            float[] weights = _modifier.BuildWeights(stt, typed);

            var builder = new StringBuilder();
            foreach (WordCandidate candidate in stt)
                builder.Append(candidate.Word).Append('(').Append(candidate.Weight.ToString("0.00")).Append(") ");

            Debug.Log($"[WordProb] STT「{text}」词典内最近词：{builder}→ 概率 {LetterProbabilityModifier.DescribeProbabilities(weights)}" +
                      $"（{sttValidSeconds:0.#}s 内优先于打字机匹配）");
        }

        // —— 供 B1EventScheduler 随机字母分支调用 ——

        private float[] ProvideWeights()
        {
            if (_matcher == null || _modifier == null) return null;

            if (!_firstProvideLogged)
            {
                _firstProvideLogged = true;
                Debug.Log("[WordProb] 字符雨已开始调用字母权重");
            }

            string typed = typeWriter != null ? typeWriter.BufferText : string.Empty;
            var candidates = _matcher.GetCandidates(typed, Time.time);

            float[] weights = candidates.Count > 0
                ? _modifier.BuildWeights(candidates, typed)
                : null;

            if (logCandidates) LogIfChanged(typed, candidates, weights);
            return weights;
        }

        private void LogIfChanged(string typed, System.Collections.Generic.List<WordCandidate> candidates, float[] weights)
        {
            var builder = new StringBuilder();
            if (candidates.Count == 0)
            {
                builder.Append("无（回退原生成）");
            }
            else
            {
                foreach (WordCandidate candidate in candidates)
                    builder.Append(candidate.Word).Append('(').Append(candidate.Weight.ToString("0.00")).Append(") ");

                builder.Append("→ ").Append(LetterProbabilityModifier.DescribeProbabilities(weights));
                if (!string.IsNullOrEmpty(typed)) builder.Append("  输入=").Append(typed);
            }

            string signature = builder.ToString();
            if (signature == _lastLogged) return;

            _lastLogged = signature;
            Debug.Log($"[WordProb] 候选：{signature}");
        }
    }
}
