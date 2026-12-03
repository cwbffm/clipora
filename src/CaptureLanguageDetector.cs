using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClclModerno
{
    internal static class CaptureLanguageDetector
    {
        static readonly Lazy<Dictionary<string, Dictionary<string, int>>> Profiles =
            new Lazy<Dictionary<string, Dictionary<string, int>>>(LoadProfiles);

        static Dictionary<string, Dictionary<string, int>> LoadProfiles()
        {
            var profiles = new Dictionary<string, Dictionary<string, int>>();
            string file = Path.Combine(TranslateEngine.TranslatorDir, "latin-trigrams.tsv");
            if (!File.Exists(file)) return profiles;
            foreach (string line in File.ReadLines(file))
            {
                int tab = line.IndexOf('\t');
                if (tab < 0) continue;
                var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
                var grams = line.Substring(tab + 1).Split('|');
                for (int i = 0; i < grams.Length; i++) ranks[grams[i]] = i;
                profiles[line.Substring(0, tab)] = ranks;
            }
            return profiles;
        }

        internal static string Detect(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            int length = Math.Min(text.Length, 2048);
            if (char.IsHighSurrogate(text[length - 1])) length--;
            string sample = text.Substring(0, length).ToLowerInvariant();
            const string latin = @"[a-z\u00c0-\u024f]";
            int letters = Regex.Matches(sample, @"\p{L}").Count;
            if (letters < 8 || Regex.Matches(sample, latin).Count * 4 < letters * 3) return null;

            sample = " " + Regex.Replace(sample, @"[^a-z\u00c0-\u024f]+", " ").Trim() + " ";
            var frequencies = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i + 2 < sample.Length; i++)
            {
                string gram = sample.Substring(i, 3);
                int count;
                frequencies.TryGetValue(gram, out count);
                frequencies[gram] = count + 1;
            }
            var sorted = frequencies.OrderByDescending(p => p.Value).Select(p => p.Key).Take(300).ToArray();
            var top = Profiles.Value.Select(profile =>
            {
                int distance = 0;
                for (int i = 0; i < sorted.Length; i++)
                {
                    int rank;
                    distance += profile.Value.TryGetValue(sorted[i], out rank) ? Math.Abs(rank - i) : 300;
                }
                return new KeyValuePair<string, int>(profile.Key, distance);
            }).OrderBy(p => p.Value).Take(2).ToArray();
            if (top.Length < 2 || top[1].Value - top[0].Value < sorted.Length * 3) return null;
            switch (top[0].Key)
            {
                case "eng": return "en";
                case "por": return "pt";
                case "spa": return "es";
                case "fra": return "fr";
                default: return null;
            }
        }

        internal static string ReflowOcr(string text)
        {
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var output = new System.Text.StringBuilder(text.Length);
            string previous = "";
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (output.Length > 0)
                {
                    bool wrap = previous.Length > 0 && line.Length > 0 && char.IsLower(line[0]) &&
                        !".!?…:;".Contains(previous[previous.Length - 1]);
                    output.Append(wrap ? ' ' : '\n');
                }
                output.Append(line);
                previous = line;
            }
            return output.ToString();
        }
    }
}
