using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ClclModerno
{
    /// <summary>Ferramentas de texto ("Colar como…"), no lugar dos plug-ins do CLCL.</summary>
    internal static class Transforms
    {
        static readonly CultureInfo Pt = new CultureInfo("pt-BR");

        public static readonly List<KeyValuePair<string, Func<string, string>>> All = new List<KeyValuePair<string, Func<string, string>>>
        {
            T("MAIÚSCULAS", s => s.ToUpper(Pt)),
            T("minúsculas", s => s.ToLower(Pt)),
            T("Primeira Letra De Cada Palavra", s => Pt.TextInfo.ToTitleCase(s.ToLower(Pt))),
            T("Primeira letra da frase", s => string.IsNullOrWhiteSpace(s) ? s : char.ToUpper(s.TrimStart()[0], Pt) + s.TrimStart().Substring(1).ToLower(Pt)),
            T("-", null),
            T("Em uma linha só (remover quebras)", s => string.Join(" ", s.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))),
            T("Remover espaços extras", s => string.Join("\r\n", Lines(s).Select(l => Regex.Replace(l.Trim(), @"[ \t]{2,}", " ")))),
            T("Remover linhas vazias", s => string.Join("\r\n", Lines(s).Where(l => l.Trim().Length > 0))),
            T("Remover linhas duplicadas", s => string.Join("\r\n", Lines(s).Distinct())),
            T("Ordenar linhas (A–Z)", s => string.Join("\r\n", Lines(s).OrderBy(l => l, StringComparer.Create(Pt, true)))),
            T("-", null),
            T("Lista com marcadores (•)", s => string.Join("\r\n", Lines(s).Where(l => l.Trim().Length > 0).Select(l => "• " + l.Trim()))),
            T("Lista numerada", s => string.Join("\r\n", Lines(s).Where(l => l.Trim().Length > 0).Select((l, i) => (i + 1) + ". " + l.Trim()))),
            T("Entre aspas “ ”", s => "“" + s + "”"),
            T("Citação (> no início)", s => string.Join("\r\n", Lines(s).Select(l => "> " + l))),
            T("-", null),
            T("camelCase", s => Words(s, (w, i) => i == 0 ? w.ToLower(Pt) : Cap(w), "")),
            T("snake_case", s => Words(s, (w, i) => w.ToLower(Pt), "_")),
            T("kebab-case", s => Words(s, (w, i) => w.ToLower(Pt), "-")),
            T("-", null),
            T("Link limpo (sem rastreamento)", s => CleanUrl(s.Trim()) ?? s),
            T("Formatar JSON", s => JsonFormat(s, true)),
            T("Compactar JSON", s => JsonFormat(s, false)),
            T("Cor: HEX ⇄ RGB", s => ColorConvert(s)),
            T("Remover acentos", s => RemoveAccents(s)),
            T("Só números", s => new string(s.Where(char.IsDigit).ToArray())),
            T("Codificar para URL", s => EscapeForUrl(s)),
            T("Decodificar URL", s => { try { return Uri.UnescapeDataString(s.Replace('+', ' ')); } catch { return s; } }),
            T("Codificar Base64", s => Convert.ToBase64String(Encoding.UTF8.GetBytes(s))),
            T("Decodificar Base64", s => { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s.Trim())); } catch { return s; } }),
        };

        static KeyValuePair<string, Func<string, string>> T(string n, Func<string, string> f) { return new KeyValuePair<string, Func<string, string>>(n, f); }

        static string Cap(string w) { return w.Length == 0 ? w : char.ToUpper(w[0], Pt) + w.Substring(1).ToLower(Pt); }

        static string Words(string s, Func<string, int, string> f, string sep)
        {
            var words = Regex.Split(RemoveAccents(s).Trim(), @"[^A-Za-z0-9]+|(?<=[a-z])(?=[A-Z])").Where(w => w.Length > 0).ToList();
            return string.Join(sep, words.Select((w, i) => f(w, i)));
        }

        // Uri.EscapeDataString recusa textos acima de 65 mil caracteres: codifica em pedaços, sem partir um emoji
        static string EscapeForUrl(string s)
        {
            s = EmojiData.WellFormed(s);
            var sb = new StringBuilder(s.Length);
            for (int start = 0; start < s.Length; )
            {
                int length = Math.Min(32000, s.Length - start);
                if (char.IsHighSurrogate(s[start + length - 1])) length--;
                sb.Append(Uri.EscapeDataString(s.Substring(start, length)));
                start += length;
            }
            return sb.ToString();
        }

        static string ColorConvert(string s)
        {
            var c = ClipTypes.ParseColor(s.Trim());
            if (c.IsEmpty) return s;
            return s.Trim().StartsWith("rgb", StringComparison.OrdinalIgnoreCase)
                ? string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B)
                : string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B);
        }

        /// <summary>Reindenta/compacta JSON sem bibliotecas (respeita strings).</summary>
        static string JsonFormat(string s, bool pretty)
        {
            var sb = new StringBuilder();
            int ind = 0; bool str = false, esc = false;
            Func<string> indent = () => new string(' ', Math.Min(ind, 64) * 2); // aninhamento enorme esgotaria a memória
            foreach (char c in s)
            {
                if (str)
                {
                    sb.Append(c);
                    if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') str = false;
                    continue;
                }
                if (char.IsWhiteSpace(c)) continue;
                switch (c)
                {
                    case '"': str = true; sb.Append(c); break;
                    case '{': case '[':
                        sb.Append(c);
                        if (pretty) { ind++; sb.Append("\r\n").Append(indent()); }
                        break;
                    case '}': case ']':
                        if (pretty) { ind = Math.Max(0, ind - 1); sb.Append("\r\n").Append(indent()); }
                        sb.Append(c);
                        break;
                    case ',':
                        sb.Append(c);
                        if (pretty) sb.Append("\r\n").Append(indent());
                        break;
                    case ':': sb.Append(pretty ? ": " : ":"); break;
                    default: sb.Append(c); break;
                }
            }
            var r = sb.ToString();
            if (pretty) r = Regex.Replace(r, @"([\[{])\r\n\s*([\]}])", "$1$2");
            return r;
        }

        static readonly HashSet<string> TrackingParams = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fbclid", "gclid", "dclid", "gbraid", "wbraid", "msclkid", "mc_cid", "mc_eid", "igshid", "igsh", "yclid",
            "_hsenc", "_hsmi", "mkt_tok", "ref_src", "ref_url", "twclid", "ttclid", "li_fat_id", "epik", "srsltid", "_ga", "_gl", "spm"
        };

        /// <summary>Remove parâmetros de rastreamento de um link (utm_*, fbclid, gclid…). Retorna null se não for link ou nada mudar.</summary>
        public static string CleanUrl(string url)
        {
            if (url == null || url.Contains(" ") || url.Contains("\n") || !(url.StartsWith("http://") || url.StartsWith("https://"))) return null;
            int q = url.IndexOf('?');
            if (q < 0) return null;
            int hash = url.IndexOf('#', q);
            string frag = hash >= 0 ? url.Substring(hash) : "";
            string query = hash >= 0 ? url.Substring(q + 1, hash - q - 1) : url.Substring(q + 1);
            string host = "";
            try { host = new Uri(url).Host.ToLowerInvariant(); } catch { return null; }
            bool shareSi = host.EndsWith("youtube.com") || host.EndsWith("youtu.be") || host.EndsWith("spotify.com");
            var kept = query.Split('&').Where(p =>
            {
                if (p.Length == 0) return false;
                string k = p.Split('=')[0];
                if (k.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)) return false;
                if (TrackingParams.Contains(k)) return false;
                if (shareSi && (k.Equals("si", StringComparison.OrdinalIgnoreCase) || k.Equals("feature", StringComparison.OrdinalIgnoreCase) || k.Equals("pp", StringComparison.OrdinalIgnoreCase))) return false;
                return true;
            }).ToList();
            string clean = url.Substring(0, q) + (kept.Count > 0 ? "?" + string.Join("&", kept) : "") + frag;
            return clean == url ? null : clean;
        }

        static IEnumerable<string> Lines(string s) { return s.Replace("\r\n", "\n").Split('\n'); }

        public static string RemoveAccents(string s)
        {
            var d = EmojiData.WellFormed(s).Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
