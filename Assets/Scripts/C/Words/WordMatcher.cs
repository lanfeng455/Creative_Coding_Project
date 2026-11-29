// WordMatcher.cs —— 词汇匹配（STT 语音匹配 + 打字机前缀匹配）
// 输入：STT 识别文本 / 打字机缓冲区文本
// 输出：少量候选词及其权重（权重只影响后续字母概率，不决定生成结果）
// STT：把识别结果当成"可能听错的口语"，只在词典内找最接近的物件词（精确优先，其次按综合相似度）。
// 优先级：STT 结果在有效期内且能找到候选词 → 用 STT；否则用打字机前缀匹配。

using System;
using System.Collections.Generic;
using System.Text;

namespace PrototypeC.Words
{
    public enum WordCandidateSource
    {
        None,
        Stt,
        Typing
    }

    public struct WordCandidate
    {
        public string Word;
        public float Weight;
        public WordCandidateSource Source;

        public WordCandidate(string word, float weight, WordCandidateSource source)
        {
            Word = word;
            Weight = weight;
            Source = source;
        }
    }

    public sealed class WordMatcher
    {
        // —— 可调参数（由 WordProbabilitySystem 从 Inspector 同步）——
        /// <summary>STT 识别结果的有效期（秒）。</summary>
        public float SttValidSeconds = 6f;
        /// <summary>最多输出几个候选词。</summary>
        public int MaxCandidates = 5;
        /// <summary>与词典完全一致（或仅差复数）时的权重。</summary>
        public float ExactWeight = 1f;
        /// <summary>STT 匹配的最短词长（太短的虚词不参与）。</summary>
        public int SttMinTokenLength = 3;
        /// <summary>词典内最近词的最低相似度（0~1）。低于此值视为这句话没有可用的物件词。</summary>
        public float MinSttSimilarity = 0.30f;

        /// <summary>口语里的功能词/指令词：不当作物件名做近似匹配，避免 want/please 被配成 WALL。</summary>
        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "THE", "AND", "YOU", "YOUR", "WANT", "WANNA", "NEED", "PLEASE", "WITH", "FOR",
            "THIS", "THAT", "THESE", "THOSE", "HAVE", "HAS", "FROM", "INTO", "ONTO",
            "SOME", "ANY", "ALL", "CAN", "COULD", "WOULD", "SHOULD", "WILL", "ARE", "WAS",
            "WERE", "NOT", "YES", "OKAY", "HELLO", "HEY", "UMM", "HUH", "ADD", "GIVE",
            "MAKE", "PUT", "BUILD", "CREATE", "PLACE", "NEW", "BIG", "SMALL", "LITTLE",
            "NICE", "GOOD", "BAD", "RED", "BLUE", "GREEN", "YELLOW", "BLACK", "WHITE"
        };

        private readonly LocalWordDictionary _dictionary;
        private string _sttText = string.Empty;
        private float _sttTime;
        private bool _hasStt;

        // 相似度计算的复用缓冲，避免每次识别都分配数组
        private readonly int[] _bigramA = new int[26 * 26];
        private readonly int[] _bigramB = new int[26 * 26];
        private readonly int[] _letterA = new int[26];
        private readonly int[] _letterB = new int[26];

        public WordMatcher(LocalWordDictionary dictionary)
        {
            _dictionary = dictionary;
        }

        public LocalWordDictionary Dictionary => _dictionary;

        /// <summary>记录一次 STT 识别结果。now 由调用方传入，便于测试与过期控制。</summary>
        public void SetSttResult(string text, float now)
        {
            _sttText = text ?? string.Empty;
            _sttTime = now;
            _hasStt = !string.IsNullOrWhiteSpace(_sttText);
        }

        public void ClearStt()
        {
            _sttText = string.Empty;
            _hasStt = false;
        }

        public bool HasValidSttResult(float now)
        {
            return _hasStt && now - _sttTime < Math.Max(0.01f, SttValidSeconds);
        }

        /// <summary>主入口：按优先级返回候选词。没有候选时返回空列表（调用方完整回退到原生成逻辑）。</summary>
        public List<WordCandidate> GetCandidates(string typedBuffer, float now)
        {
            if (HasValidSttResult(now))
            {
                List<WordCandidate> stt = MatchStt(_sttText, MaxCandidates);
                if (stt.Count > 0)
                {
                    // 越接近过期，权重越低，避免一句话持续影响太久
                    float elapsed = Math.Max(0f, now - _sttTime);
                    float fade = Math.Max(0f, 1f - elapsed / Math.Max(0.01f, SttValidSeconds));
                    for (int i = 0; i < stt.Count; i++)
                    {
                        WordCandidate candidate = stt[i];
                        candidate.Weight *= 0.3f + 0.7f * fade;
                        stt[i] = candidate;
                    }
                    return stt;
                }
            }

            return MatchTyping(typedBuffer, MaxCandidates);
        }

        /// <summary>STT 匹配：把识别文本当成"可能听错的口语"，在词典里找最接近的物件词。
        /// 精确命中的词权重最高；听错/识别不全的词按相似度返回最近的 1~N 个候选。</summary>
        public List<WordCandidate> MatchStt(string text, int max)
        {
            var scores = new Dictionary<string, float>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(text) || _dictionary == null || _dictionary.Count == 0)
                return new List<WordCandidate>();

            foreach (string token in Tokenize(text))
            {
                if (token.Length < SttMinTokenLength) continue;
                if (StopWords.Contains(token)) continue;

                if (_dictionary.Contains(token))
                {
                    AddBest(scores, token, ExactWeight);
                    continue;
                }

                // 复数 → 单数（TOYS → TOY）
                if (token.Length > 3 && token.EndsWith("S", StringComparison.Ordinal))
                {
                    string singular = token.Substring(0, token.Length - 1);
                    if (_dictionary.Contains(singular))
                    {
                        AddBest(scores, singular, ExactWeight * 0.95f);
                        continue;
                    }
                }

                // 关键：不要求首字母一致、也不要求编辑距离 ≤1。
                // STT 经常整词听错（TABLE → PEOPLE），这里在词典内按综合相似度找最近的若干个词。
                // 没有元音的词（如 "XYZ"）基本是噪声，不参与近似匹配，避免把乱码配成物件。
                if (!HasVowel(token)) continue;

                foreach (string word in _dictionary.Words)
                {
                    float similarity = Similarity(token, word);
                    if (similarity < MinSttSimilarity) continue;
                    AddBest(scores, word, ExactWeight * similarity);
                }
            }

            return ToSorted(scores, WordCandidateSource.Stt, max);
        }

        /// <summary>综合相似度：编辑距离 + 二元组重合 + 字母重合 + 公共前缀 + 发音编码。
        /// 只用文本信息做"词典内最近词"检索，不做词典外匹配。</summary>
        private float Similarity(string a, string b)
        {
            int maxLen = Math.Max(a.Length, b.Length);
            if (maxLen == 0) return 0f;

            int distance = Levenshtein(a, b, maxLen);
            float editScore = Math.Max(0f, 1f - distance / (float)maxLen);
            float bigramScore = BigramDice(a, b);
            float letterScore = LetterDice(a, b);
            float prefixScore = CommonPrefixLength(a, b) / (float)maxLen;
            float phoneticScore = PhoneticSuffixSimilarity(a, b);

            float score = 0.40f * editScore + 0.20f * bigramScore +
                          0.10f * letterScore + 0.05f * prefixScore +
                          0.25f * phoneticScore;
            return Math.Max(0f, Math.Min(1f, score));
        }

        /// <summary>简化 Soundex 编码：首字母 + 3 位辅音分类。发音相近的词会得到相同的后缀。</summary>
        private static string Soundex(string word)
        {
            if (string.IsNullOrEmpty(word)) return "0000";

            var builder = new StringBuilder(4);
            char first = word[0];
            builder.Append(first);
            int lastCode = PhoneticCode(first);

            for (int i = 1; i < word.Length && builder.Length < 4; i++)
            {
                int code = PhoneticCode(word[i]);
                if (code == 0)
                {
                    // 元音会打断重复辅音；H/W/Y 不打断
                    char ch = word[i];
                    if (ch != 'H' && ch != 'W' && ch != 'Y') lastCode = 0;
                    continue;
                }

                if (code != lastCode)
                {
                    builder.Append((char)('0' + code));
                    lastCode = code;
                }
            }

            while (builder.Length < 4) builder.Append('0');
            return builder.ToString();
        }

        private static int PhoneticCode(char ch)
        {
            switch (ch)
            {
                case 'B': case 'F': case 'P': case 'V': return 1;
                case 'C': case 'G': case 'J': case 'K': case 'Q': case 'S': case 'X': case 'Z': return 2;
                case 'D': case 'T': return 3;
                case 'L': return 4;
                case 'M': case 'N': return 5;
                case 'R': return 6;
                default: return 0;
            }
        }

        /// <summary>比较发音编码的后 3 位（首字母常因听错而不同，比如 TABLE / PEOPLE / APPLE）。</summary>
        private static float PhoneticSuffixSimilarity(string a, string b)
        {
            string keyA = Soundex(a);
            string keyB = Soundex(b);

            int matches = 0;
            for (int i = 1; i < 4; i++)
                if (keyA[i] == keyB[i]) matches++;

            return matches / 3f;
        }

        private float BigramDice(string a, string b)
        {
            if (a.Length < 2 || b.Length < 2) return 0f;

            Array.Clear(_bigramA, 0, _bigramA.Length);
            Array.Clear(_bigramB, 0, _bigramB.Length);

            for (int i = 0; i < a.Length - 1; i++)
                _bigramA[(a[i] - 'A') * 26 + (a[i + 1] - 'A')]++;
            for (int i = 0; i < b.Length - 1; i++)
                _bigramB[(b[i] - 'A') * 26 + (b[i + 1] - 'A')]++;

            int common = 0;
            for (int i = 0; i < _bigramA.Length; i++)
                common += Math.Min(_bigramA[i], _bigramB[i]);

            int total = (a.Length - 1) + (b.Length - 1);
            return total == 0 ? 0f : 2f * common / total;
        }

        private float LetterDice(string a, string b)
        {
            Array.Clear(_letterA, 0, _letterA.Length);
            Array.Clear(_letterB, 0, _letterB.Length);

            foreach (char ch in a) if (ch >= 'A' && ch <= 'Z') _letterA[ch - 'A']++;
            foreach (char ch in b) if (ch >= 'A' && ch <= 'Z') _letterB[ch - 'A']++;

            int common = 0;
            for (int i = 0; i < _letterA.Length; i++)
                common += Math.Min(_letterA[i], _letterB[i]);

            int total = a.Length + b.Length;
            return total == 0 ? 0f : 2f * common / total;
        }

        private static int CommonPrefixLength(string a, string b)
        {
            int count = 0;
            int length = Math.Min(a.Length, b.Length);
            while (count < length && a[count] == b[count]) count++;
            return count;
        }

        private static bool HasVowel(string word)
        {
            foreach (char ch in word)
                if (ch == 'A' || ch == 'E' || ch == 'I' || ch == 'O' || ch == 'U') return true;
            return false;
        }

        /// <summary>打字机匹配：找出以当前输入为前缀的词典单词。</summary>
        public List<WordCandidate> MatchTyping(string typedBuffer, int max)
        {
            var scores = new Dictionary<string, float>(StringComparer.Ordinal);
            string typed = LocalWordDictionary.Normalize(typedBuffer);
            if (typed.Length == 0 || _dictionary == null || _dictionary.Count == 0)
                return new List<WordCandidate>();

            foreach (string word in _dictionary.Words)
            {
                if (word.Length <= typed.Length) continue;  // 已经完整拼出，后面对不上
                if (!word.StartsWith(typed, StringComparison.Ordinal)) continue;

                // 前缀越长越确定，但短前缀也保留候选（TAB → TABLE / TABLET）
                float ratio = typed.Length / (float)word.Length;
                AddBest(scores, word, 0.55f + 0.45f * ratio);
            }

            return ToSorted(scores, WordCandidateSource.Typing, max);
        }

        private static void AddBest(Dictionary<string, float> scores, string word, float weight)
        {
            if (string.IsNullOrEmpty(word) || weight <= 0f) return;

            if (scores.TryGetValue(word, out float existing))
            {
                if (weight > existing) scores[word] = weight;
            }
            else
            {
                scores[word] = weight;
            }
        }

        private static List<WordCandidate> ToSorted(
            Dictionary<string, float> scores, WordCandidateSource source, int max)
        {
            var list = new List<WordCandidate>(scores.Count);
            foreach (KeyValuePair<string, float> pair in scores)
                list.Add(new WordCandidate(pair.Key, pair.Value, source));

            list.Sort((a, b) =>
            {
                int byWeight = b.Weight.CompareTo(a.Weight);
                return byWeight != 0 ? byWeight : string.CompareOrdinal(a.Word, b.Word);
            });

            if (max > 0 && list.Count > max)
                list.RemoveRange(max, list.Count - max);
            return list;
        }

        private static IEnumerable<string> Tokenize(string text)
        {
            var builder = new StringBuilder();
            foreach (char ch in text.ToUpperInvariant())
            {
                if (ch >= 'A' && ch <= 'Z')
                {
                    builder.Append(ch);
                    continue;
                }

                if (builder.Length > 0)
                {
                    yield return builder.ToString();
                    builder.Clear();
                }
            }

            if (builder.Length > 0) yield return builder.ToString();
        }

        private static int Levenshtein(string a, string b, int maxDistance)
        {
            if (string.Equals(a, b, StringComparison.Ordinal)) return 0;
            if (Math.Abs(a.Length - b.Length) > maxDistance) return maxDistance + 1;

            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) previous[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                int rowMin = current[0];
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int insert = current[j - 1] + 1;
                    int delete = previous[j] + 1;
                    int replace = previous[j - 1] + cost;
                    current[j] = Math.Min(Math.Min(insert, delete), replace);
                    if (current[j] < rowMin) rowMin = current[j];
                }

                if (rowMin > maxDistance) return maxDistance + 1;

                int[] swap = previous;
                previous = current;
                current = swap;
            }

            return previous[b.Length];
        }
    }
}
