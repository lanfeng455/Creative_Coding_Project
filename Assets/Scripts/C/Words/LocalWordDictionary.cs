// LocalWordDictionary.cs —— 本地英文词典（Word Matching 的唯一数据源）
// 只保存单词本身：统一大写、一行一个。不负责合法性判断 / 拼写纠错 / 同义词。
// 词表文件：Assets/StreamingAssets/PINOSAUR/word_list.txt（直接加行就能扩充）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PrototypeC.Words
{
    public sealed class LocalWordDictionary
    {
        private readonly HashSet<string> _lookup = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _ordered = new List<string>();

        /// <summary>词典里有效单词的数量。</summary>
        public int Count => _ordered.Count;

        /// <summary>按文件顺序排列的全部单词（大写）。</summary>
        public IReadOnlyList<string> Words => _ordered;

        /// <summary>从本地文件读取词典。文件缺失会抛 FileNotFoundException，由调用方决定如何降级。</summary>
        public static LocalWordDictionary LoadFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("词典路径为空", nameof(path));
            if (!File.Exists(path))
                throw new FileNotFoundException("找不到本地词典文件", path);

            return FromLines(File.ReadAllLines(path));
        }

        /// <summary>从任意行集合构建词典（便于测试或未来改成 TextAsset）。</summary>
        public static LocalWordDictionary FromLines(IEnumerable<string> lines)
        {
            var dictionary = new LocalWordDictionary();
            if (lines == null) return dictionary;

            foreach (string line in lines)
            {
                string word = Normalize(line);
                if (word.Length < 2) continue;          // 单个字母无法提供"后续字母"辅助
                if (dictionary._lookup.Add(word)) dictionary._ordered.Add(word);
            }
            return dictionary;
        }

        /// <summary>统一格式：去空格、转大写、只保留 A-Z。</summary>
        public static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var builder = new StringBuilder(raw.Length);
            foreach (char ch in raw.Trim().ToUpperInvariant())
                if (ch >= 'A' && ch <= 'Z') builder.Append(ch);
            return builder.ToString();
        }

        public bool Contains(string word)
        {
            string key = Normalize(word);
            return key.Length > 0 && _lookup.Contains(key);
        }

        /// <summary>找出以 prefix 开头、且还比 prefix 长的单词（已输完的词不再提供后续字母）。
        /// 结果按词典顺序返回，调用方自行按权重排序。</summary>
        public List<string> FindByPrefix(string prefix, int maxResults = int.MaxValue)
        {
            var result = new List<string>();
            string key = Normalize(prefix);
            if (key.Length == 0) return result;

            foreach (string word in _ordered)
            {
                if (word.Length <= key.Length) continue;
                if (!word.StartsWith(key, StringComparison.Ordinal)) continue;

                result.Add(word);
                if (maxResults > 0 && result.Count >= maxResults) break;
            }
            return result;
        }
    }
}
