using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;

namespace ClclModerno
{
    /// <summary>Símbolos de texto e kaomoji (aba "Símbolos").</summary>
    internal static class SymbolData
    {
        static List<EmojiSection> _sections;

        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            {"°","grau degree"},{"©","copyright direitos autorais"},{"®","marca registrada registered r"},{"™","trademark marca tm"},{"€","euro"},{"£","libra pound"},
            {"¥","iene yuan yen"},{"₿","bitcoin"},{"$","dólar cifrão dollar"},{"R$","real reais"},{"¢","centavo cent"},{"±","mais ou menos plus minus"},{"×","vezes multiplicação multiply times"},
            {"÷","dividido divisão divide"},{"≠","diferente not equal"},{"≈","aproximadamente approx"},{"≤","menor ou igual less equal"},{"≥","maior ou igual greater equal"},{"√","raiz quadrada square root"},
            {"∞","infinito infinity"},{"π","pi"},{"½","meio metade half"},{"¼","um quarto quarter"},{"¾","três quartos"},{"²","ao quadrado squared"},{"³","ao cubo cubed"},
            {"—","travessão em dash"},{"–","meia-risca hífen en dash"},{"…","reticências ellipsis"},{"•","marcador bolinha bullet"},{"§","parágrafo seção section"},{"¶","parágrafo pilcrow paragraph"},
            {"✓","visto check certo"},{"✔","visto check certo"},{"✗","xis errado cross"},{"✘","xis errado cross"},{"★","estrela star"},{"☆","estrela vazia star"},
            {"♥","coração heart love"},{"♡","coração vazio heart"},{"№","número number"},{"℃","graus celsius"},{"℉","graus fahrenheit"},{"←","seta esquerda left arrow"},
            {"→","seta direita right arrow"},{"↑","seta cima up arrow"},{"↓","seta baixo down arrow"},{"⇒","seta dupla implica arrow"},{"⇔","seta dupla equivale arrow"},{"«","aspas angulares quote"},
            {"»","aspas angulares quote"},{"“","aspas curvas quote"},{"”","aspas curvas quote"},{"‘","aspas simples quote"},{"’","apóstrofo aspas simples quote"},{"µ","micro"},
            {"‰","por mil"},{"∑","somatório sum"},{"∆","delta variação"},{"¿","interrogação invertida question"},{"¡","exclamação invertida exclamation"},{"♪","nota musical music"},
            {"☎","telefone phone"},{"✉","envelope email mail"},{"⌘","command mac"},{"⏎","enter return"},{"ç","cedilha"},{"ã","til"},{"ß","eszett"}
        };

        static readonly string[][] Raw = ReadCatalog();

        static string[][] ReadCatalog()
        {
            var sections = new List<string[]>();
            using (var stream = typeof(SymbolData).Assembly.GetManifestResourceStream("symbol_catalog.tsv"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split('\t');
                    if (fields.Length > 1) sections.Add(fields);
                }
            }
            return sections.ToArray();
        }

        static readonly string[] Kaomoji =
        {
            "(｡◕‿◕｡)", "( ͡° ͜ʖ ͡°)", "¯\\_(ツ)_/¯", "(╯°□°)╯︵ ┻━┻", "┬─┬ノ( º _ ºノ)", "ʕ•ᴥ•ʔ", "(づ｡◕‿‿◕｡)づ",
            "(ಥ﹏ಥ)", "(≧◡≦)", "(^_^)", "(^_~)", "(>_<)", "(T_T)", "(o_O)", "(¬_¬)", "(☞ﾟヮﾟ)☞", "٩(◕‿◕)۶", "(✿◠‿◠)",
            "ヽ(•‿•)ノ", "(⌐■_■)", "(；一_一)", "(ノ◕ヮ◕)ノ*:･ﾟ✧", "ಠ_ಠ", "(•_•)", "( •_•)>⌐■-■", "ᕕ( ᐛ )ᕗ", "(｡•́︿•̀｡)",
            "(✧ω✧)", "＼(＾▽＾)／", "(￣ー￣)", "(￣▽￣)ノ", "( ˘▽˘)っ♨", "(ᵔᴥᵔ)", "┐(￣ヘ￣)┌", "(๑˃ᴗ˂)ﻭ", "(〃＾▽＾〃)",
            "(っ˘ڡ˘ς)", "(⊙_⊙)", "(°ロ°)", "(ﾉ´ヮ`)ﾉ*: ･ﾟ", "(｡♥‿♥｡)", "(*^‿^*)", "(╥_╥)", "(ᗒᗣᗕ)՞", "(ง •̀_•́)ง", "(￢‿￢ )",
            "<3", ":)", ":D", ";)", ":P", "xD", ":(", ":O", "^^", "o/"
        };

        static readonly HashSet<string> KaomojiChars = new HashSet<string>(Kaomoji);
        public static bool IsKaomoji(string value) { return KaomojiChars.Contains(value); }

        static string _secLang;
        public static List<EmojiSection> Sections
        {
            get
            {
                if (_sections != null && _secLang == I18n.ActiveLang) return _sections;
                _secLang = I18n.ActiveLang;
                _sections = new List<EmojiSection>();
                foreach (var r in Raw)
                {
                    string title = I18n.T(r[0]);
                    var items = r.Skip(1).Select(c => Make(c, title)).ToList();
                    _sections.Add(new EmojiSection { Title = title, Items = items });
                }
                _sections.Add(new EmojiSection { Title = "Kaomoji", Wide = true, Items = Kaomoji.Select(k => Make(k, "Kaomoji")).ToList() });
                return _sections;
            }
        }

        public static IEnumerable<EmojiSection> GroupedSections(Dictionary<int, string> headings, int offset)
        {
            var groups = new[]
            {
                new { Title = "Decoração e formas", Items = new[] { 1, 2, 20, 21, 22, 23, 24, 25 } },
                new { Title = "Escrita e idiomas", Items = new[] { 6, 16, 26, 27, 28 } },
                new { Title = "Números e técnicos", Items = new[] { 3, 5, 9, 10, 13, 17, 18, 19 } },
                new { Title = "Pessoas e cultura", Items = new[] { 0, 4, 7, 8, 11, 12, 14, 15, 29 } }
            };
            foreach (var group in groups)
            {
                headings.Add(offset, I18n.T(group.Title));
                foreach (int index in group.Items)
                {
                    yield return Sections[index];
                    offset++;
                }
            }
        }

        // Emoji colorido que representa cada categoria na barra lateral (na mesma ordem do catálogo; o último é Kaomoji).
        // Com a barra recolhida, um ícone desenhado se lê melhor que o primeiro símbolo da lista (que muitas vezes é uma letra ou um traço).
        static readonly string[] CategoryEmoji =
        {
            "🐾", "❤️", "⭐", "📎", "🚩", "💲", "🔣", "🎲", "🎵", "🌡️", "➡️", "☯️", "♈", "✅", "🚻",
            "🏃", "❗", "➗", "🔢", "⚙️", "🟦", "🔺", "📏", "🖼️", "🔵", "🔷", "🔤", "🔡", "🈯", "🙂"
        };

        /// <summary>Ícone da categoria: o emoji colorido quando disponível, senão o primeiro símbolo dela.</summary>
        public static EmojiEntry CategoryIcon(EmojiSection section)
        {
            if (section == null) return null;
            int index = Sections.IndexOf(section);
            if (index >= 0 && index < CategoryEmoji.Length)
            {
                if (EmojiData.ByChar.Count == 0) EmojiData.Load();
                string c = CategoryEmoji[index];
                EmojiEntry e;
                if (EmojiData.ByChar.TryGetValue(c, out e) || EmojiData.ByChar.TryGetValue(c.Replace("\uFE0F", ""), out e)
                    || EmojiData.ByChar.TryGetValue(c + "\uFE0F", out e)) return e;
            }
            return section.Wide ? new EmojiEntry { Char = "ツ", IsText = true } : section.Items.FirstOrDefault();
        }

        static EmojiEntry Make(string c, string section)
        {
            string name;
            Names.TryGetValue(c, out name);
            var e = new EmojiEntry { Char = c, IsText = true, Label = name != null ? Capital(name.Split(' ')[0]) + " · " + section : section };
            if (!EmojiData.PortugueseNames)
            {
                string localized = EmojiData.LocalName(c) ?? (I18n.ActiveLang == "en" ? EmojiData.EnglishName(c) : null);
                e.Label = string.IsNullOrEmpty(localized) ? section : Capital(localized) + " · " + section;
            }
            e.Search = EmojiData.Normalize((name ?? "") + " " + e.Label + " " + (EmojiData.EnglishName(c) ?? "") + " " + c);
            return e;
        }

        static string Capital(string s) { return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1); }

        internal static EmojiSection RecentSection(Settings settings)
        {
            return new EmojiSection
            {
                Title = I18n.T("Recentes"),
                SingleRow = true,
                Items = (settings.RecentSymbols ?? "").Split(new[] { '\u001F' }, System.StringSplitOptions.RemoveEmptyEntries)
                    .Distinct().Select(c => Find(c) ?? new EmojiEntry { Char = c, IsText = true, Label = I18n.T("Símbolo") }).ToList()
            };
        }

        public static EmojiEntry Find(string c)
        {
            foreach (var s in Sections) foreach (var e in s.Items) if (e.Char == c) return e;
            return null;
        }

        public static List<EmojiEntry> Search(string q)
        {
            var words = EmojiData.Normalize(q).Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            return Sections.SelectMany(s => s.Items).Where(e => words.All(w => e.Search.Contains(w)) || e.Char == q.Trim()).Take(400).ToList();
        }
    }
}
