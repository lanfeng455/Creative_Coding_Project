// LetterProbabilityModifier.cs —— 字母概率调整
// 输出 26 个字母的"相对权重"（不是额外权重，调用方直接按权重抽取）。
// STT：按候选词里"还没输入的后续字母"做位置加权——
//      下一个该输入的字母占绝对多数，再往后的字母依次衰减，其余字母权重极小。
// 打字机：温和提升候选词剩余字母，保留随机性。
// 没有候选词时返回 null，完整回退到原来的均匀随机。

using System;
using System.Collections.Generic;
using System.Text;

namespace PrototypeC.Words
{
    public sealed class LetterProbabilityModifier
    {
        // —— STT 强辅助（目标：30 秒内能拼出想加的物件）——
        /// <summary>下一个该输入字母的相对权重。</summary>
        public float SttNextLetterWeight = 120f;
        /// <summary>后续字母相对前一个字母的衰减比例（0.35 = 每个字母是前一个的 35%）。</summary>
        public float SttLetterDecay = 0.35f;
        /// <summary>非目标字母的相对权重（越小越不会掉出无关字母）。</summary>
        public float SttOtherLetterWeight = 0.02f;
        /// <summary>STT 相似度很低时仍保留的最低强度。</summary>
        public float SttMinConfidence = 0.5f;

        // —— 打字机辅助（温和）——
        /// <summary>非目标字母的基础权重。</summary>
        public float TypingBaseWeight = 1f;
        /// <summary>候选词剩余字母的额外权重。</summary>
        public float TypingLetterBoost = 1.5f;
        /// <summary>同一个字母在一个词里重复出现时最多计几次。</summary>
        public int TypingMaxOccurrence = 2;

        /// <summary>
        /// 计算 A-Z 的相对权重。返回 null 表示"不干预"（没有候选、或候选已经拼完）。
        /// </summary>
        public float[] BuildWeights(IReadOnlyList<WordCandidate> candidates, string typedBuffer)
        {
            if (candidates == null || candidates.Count == 0) return null;

            WordCandidate best = candidates[0];
            if (best.Source == WordCandidateSource.Stt)
                return BuildSttWeights(best, typedBuffer);

            return BuildTypingWeights(candidates, typedBuffer);
        }

        /// <summary>STT：以词典内最接近的那个词为准，按"下一个字母 → 后续字母"的位置加权。</summary>
        private float[] BuildSttWeights(WordCandidate candidate, string typedBuffer)
        {
            string word = LocalWordDictionary.Normalize(candidate.Word);
            if (word.Length == 0) return null;

            string typed = LocalWordDictionary.Normalize(typedBuffer);

            // 整个词已经输入完：不再人为控制，回到均匀随机
            if (typed.Length >= word.Length) return null;

            // 已输入是候选词前缀 → 只加权还没输入的后半段；
            // 否则（输入的不是这个词）→ 从整词第一个字母开始排优先级。
            int start = word.StartsWith(typed, StringComparison.Ordinal) ? typed.Length : 0;

            float floor = Math.Max(0f, SttOtherLetterWeight);
            var weights = new float[26];
            for (int i = 0; i < 26; i++) weights[i] = floor;

            // 相似度越低，引导越弱，但仍保留最低强度
            float confidence = Math.Max(SttMinConfidence, Math.Min(1f, candidate.Weight));
            float positionWeight = Math.Max(0f, SttNextLetterWeight) * confidence;
            float decay = Math.Max(0.01f, Math.Min(0.95f, SttLetterDecay));

            for (int i = start; i < word.Length; i++)
            {
                int index = word[i] - 'A';
                if (index >= 0 && index < 26) weights[index] += positionWeight;

                positionWeight *= decay;
                if (positionWeight < floor) break;
            }

            return weights;
        }

        /// <summary>打字机：多个前缀候选共同参与，只做温和提升。</summary>
        private float[] BuildTypingWeights(IReadOnlyList<WordCandidate> candidates, string typedBuffer)
        {
            string typed = LocalWordDictionary.Normalize(typedBuffer);

            var typedCounts = new int[26];
            CountLetters(typed, typedCounts);

            var weights = new float[26];
            for (int i = 0; i < 26; i++) weights[i] = Math.Max(0.0001f, TypingBaseWeight);

            bool any = false;
            for (int c = 0; c < candidates.Count; c++)
            {
                WordCandidate candidate = candidates[c];
                string word = LocalWordDictionary.Normalize(candidate.Word);
                if (word.Length == 0 || candidate.Weight <= 0f) continue;

                var wordCounts = new int[26];
                CountLetters(word, wordCounts);

                for (int i = 0; i < 26; i++)
                {
                    int remaining = wordCounts[i] - typedCounts[i];
                    if (remaining <= 0) continue;

                    remaining = Math.Min(remaining, Math.Max(1, TypingMaxOccurrence));
                    weights[i] += Math.Max(0f, TypingLetterBoost) * candidate.Weight * remaining;
                    any = true;
                }
            }

            return any ? weights : null;
        }

        private static void CountLetters(string text, int[] counts)
        {
            if (string.IsNullOrEmpty(text)) return;

            foreach (char ch in text.ToUpperInvariant())
            {
                if (ch < 'A' || ch > 'Z') continue;
                counts[ch - 'A']++;
            }
        }

        /// <summary>调试用：把相对权重转成 "L:12.0 E:6.0" 这样的文本。</summary>
        public static string Describe(float[] weights)
        {
            if (weights == null) return "无";

            var builder = new StringBuilder();
            for (int i = 0; i < weights.Length && i < 26; i++)
            {
                if (weights[i] <= 0.001f) continue;
                builder.Append((char)('A' + i)).Append(':').Append(weights[i].ToString("0.0")).Append(' ');
            }
            return builder.Length == 0 ? "无" : builder.ToString().Trim();
        }

        /// <summary>调试用：直接显示各字母的生成概率，便于确认 STT 强引导是否生效。</summary>
        public static string DescribeProbabilities(float[] weights)
        {
            if (weights == null) return "均匀（各约 3.8%）";

            float total = 0f;
            for (int i = 0; i < weights.Length && i < 26; i++)
                total += Math.Max(0f, weights[i]);
            if (total <= 0f) return "均匀（各约 3.8%）";

            var order = new List<int>(26);
            for (int i = 0; i < 26; i++) order.Add(i);
            order.Sort((a, b) => weights[b].CompareTo(weights[a]));

            var builder = new StringBuilder();
            float shown = 0f;
            int count = 0;
            foreach (int index in order)
            {
                float probability = Math.Max(0f, weights[index]) / total;
                if (probability < 0.005f || count >= 6) break;

                builder.Append((char)('A' + index)).Append(':')
                       .Append((probability * 100f).ToString("0.#")).Append("% ");
                shown += probability;
                count++;
            }

            float others = Math.Max(0f, 1f - shown);
            if (builder.Length == 0) return "均匀（各约 3.8%）";

            builder.Append("其他:").Append((others * 100f).ToString("0.#")).Append("%");
            return builder.ToString().Trim();
        }
    }
}
