using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ClclModerno
{
    internal class EmojiEntry
    {
        public string Char;
        public int Group;
        public string Label;
        public string Tags = "";
        public int Index = -1;       // posição no atlas (-1 = sem imagem, desenha como texto)
        public string Search = "";   // texto normalizado para busca
        public string LabelNorm = ""; // rótulo normalizado para ordenação rápida
        public string Tone = "";     // "1".."5" ou "1-3" (variações de pele)
        public bool IsText;          // símbolo/kaomoji (desenhado como texto)
        public EmojiEntry Parent;
        public List<EmojiEntry> Skins;

        public string CodePoints
        {
            get
            {
                var sb = new StringBuilder();
                for (int i = 0; i < Char.Length; i++)
                {
                    int cp = char.ConvertToUtf32(Char, i);
                    if (char.IsHighSurrogate(Char[i])) i++;
                    if (cp == 0xFE0F || cp == 0x200D) continue;
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append("U+").Append(cp.ToString("X4"));
                }
                return sb.ToString();
            }
        }
    }

    internal class EmojiSection
    {
        public string Title;
        public List<EmojiEntry> Items;
        public bool Wide; // células largas (kaomoji)
        public bool SingleRow;
    }

    internal static class EmojiData
    {
        public const int Cols = 64, FileTile = 64;
        /// <summary>Tamanho de cada emoji na memória: 48 px em telas até 125% (usa ~44% menos memória), 64 px acima.</summary>
        public static int Tile = 64;
        public static List<EmojiEntry> All = new List<EmojiEntry>();     // só as bases
        public static int TotalCount;                                    // bases + variações

        public static Dictionary<string, EmojiEntry> ByChar = new Dictionary<string, EmojiEntry>();
        static Dictionary<string, string> _enNames;

        /// <summary>Português (Brasil e Portugal) usa os nomes do catálogo; os outros idiomas usam o nome Unicode em inglês.</summary>
        public static bool PortugueseNames { get { return I18n.ActiveLang == "pt-BR" || I18n.ActiveLang == "pt-PT"; } }

        static Dictionary<string, string> EnNames
        {
            get
            {
                if (_enNames != null) return _enNames;
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    using (var s = typeof(EmojiData).Assembly.GetManifestResourceStream("names_en.tsv"))
                        if (s != null)
                            using (var r = new StreamReader(s, Encoding.UTF8))
                            {
                                string line;
                                while ((line = r.ReadLine()) != null)
                                {
                                    int tab = line.IndexOf('\t');
                                    if (tab > 0) map[line.Substring(0, tab)] = line.Substring(tab + 1);
                                }
                            }
                }
                catch { }
                return _enNames = map;
            }
        }

        /// <summary>Nome Unicode em inglês (null quando não houver).</summary>
        public static string EnglishName(string c)
        {
            string n;
            return c != null && (EnNames.TryGetValue(c, out n) || EnNames.TryGetValue(c.Replace("\uFE0F", ""), out n)) ? n : null;
        }

        static readonly Lazy<Dictionary<string, string>>[] LocalNames = I18n.Codes.Skip(2)
            .Select((code, column) => new Lazy<Dictionary<string, string>>(() => ReadLocalNames(column + 1))).ToArray();

        static Dictionary<string, string> ReadLocalNames(int column)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            var stream = typeof(EmojiData).Assembly.GetManifestResourceStream("emoji_names.tsv.gz");
            if (stream == null) return names; // sem o recurso: os nomes ficam em inglês/português
            using (var resource = stream)
            using (var compressed = new GZipStream(resource, CompressionMode.Decompress))
            using (var reader = new StreamReader(compressed, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split('\t');
                    if (column < fields.Length && fields[column].Length > 0) names[fields[0]] = fields[column];
                }
            }
            return names;
        }

        static Dictionary<string, string> NamesFor(string language)
        {
            int index = I18n.IndexOf(language) - 2;
            return index >= 0 ? LocalNames[index].Value : null;
        }

        static string LookupName(Dictionary<string, string> names, string value)
        {
            string name;
            if (names == null || value == null) return null;
            if (names.TryGetValue(value, out name)) return name;
            return value.IndexOf('\uFE0F') >= 0 && names.TryGetValue(value.Replace("\uFE0F", ""), out name) ? name : null;
        }

        internal static string LocalName(string value)
        {
            return LookupName(NamesFor(I18n.ActiveLang), value);
        }

        /// <summary>Nome do emoji ou símbolo no idioma da interface.</summary>
        public static string DisplayName(EmojiEntry e)
        {
            if (e == null) return "";
            if (e.IsText || I18n.ActiveLang == "pt-BR") return e.Label ?? e.Char;
            var names = NamesFor(I18n.ActiveLang);
            return LookupName(names, e.Char) ??
                (e.Parent == null ? null : LookupName(names, e.Parent.Char)) ??
                (I18n.ActiveLang == "en" ? EnglishName(e.Char) : null) ?? e.Char;
        }

        /// <summary>Palavras-chave (só em português); nos outros idiomas não aparecem na prévia.</summary>
        public static string DisplayTags(EmojiEntry e)
        {
            var b = e == null ? null : (e.Parent ?? e);
            return b == null || !PortugueseNames ? "" : b.Tags;
        }

        public static readonly int[] GroupOrder = { 0, 1, 3, 4, 5, 6, 7, 8, 9 };
        public static readonly Dictionary<int, string> GroupNames = new Dictionary<int, string>
        {
            {0, "Smileys e emoções"}, {1, "Pessoas e corpo"}, {2, "Componentes"}, {3, "Animais e natureza"},
            {4, "Comida e bebida"}, {5, "Viagens e lugares"}, {6, "Atividades"},
            {7, "Objetos"}, {8, "Símbolos"}, {9, "Bandeiras"}
        };
        public static readonly string[] ToneNames = { "Padrão", "Pele clara", "Pele morena clara", "Pele morena", "Pele morena escura", "Pele escura" };
        public static readonly Color[] ToneColors =
        {
            Color.FromArgb(0xFF, 0xCC, 0x4D), Color.FromArgb(0xF7, 0xDE, 0xCE), Color.FromArgb(0xF3, 0xD2, 0xA2),
            Color.FromArgb(0xD5, 0xAB, 0x88), Color.FromArgb(0xAF, 0x7E, 0x57), Color.FromArgb(0x7C, 0x53, 0x3E)
        };

        static Bitmap _atlas;
        static bool _atlasLoading, _atlasFailed;

        /// <summary>
        /// Começa a montar a imagem dos emojis em segundo plano (ao abrir a janela), para que a aba Emojis
        /// ou Símbolos já abra com os desenhos coloridos. Sem uso, a imagem sai da memória em 90 s.
        /// </summary>
        public static void Prewarm()
        {
            if (_atlas != null || _atlasLoading || _atlasFailed) return;
            PrepareAtlas();
            Touch();
        }
        public static event Action AtlasReady;

        // Chamado pela interface. A imagem só é publicada depois de construída.
        public static Bitmap Atlas
        {
            get
            {
                if (_atlas == null && !_atlasLoading && !_atlasFailed) PrepareAtlas();
                return _atlas;
            }
        }

        static async void PrepareAtlas()
        {
            _atlasLoading = true;
            int tile = Theme.Scale <= 1.26f ? 48 : FileTile;
            try
            {
                _atlas = await System.Threading.Tasks.Task.Run(() => BuildAtlas(tile));
                Tile = tile;
            }
            catch (Exception ex) { _atlasFailed = true; CrashLog.Write("ERRO ao preparar emojis", ex); return; } // sem o atlas, os emojis aparecem pela fonte
            finally { _atlasLoading = false; }
            if (AtlasReady != null) AtlasReady();
        }

        static Bitmap BuildAtlas(int tile)
        {
            using (var stream = typeof(EmojiData).Assembly.GetManifestResourceStream("emoji_atlas.png"))
            using (var raw = new Bitmap(stream))
            {
                int rows = (raw.Height + FileTile - 1) / FileTile;
                var atlas = new Bitmap(Cols * tile, rows * tile, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                try
                {
                    using (var graphics = Graphics.FromImage(atlas))
                    {
                        if (tile == FileTile) graphics.DrawImageUnscaled(raw, 0, 0);
                        else
                        {
                            graphics.InterpolationMode = InterpolationMode.Bilinear;
                            graphics.PixelOffsetMode = PixelOffsetMode.Half;
                            graphics.DrawImage(raw, new Rectangle(0, 0, atlas.Width, atlas.Height), 0, 0, Cols * FileTile, rows * FileTile, GraphicsUnit.Pixel);
                        }
                    }
                    return atlas;
                }
                catch { atlas.Dispose(); throw; }
            }
        }

        static readonly object _loadLock = new object();
        static readonly Lazy<System.Threading.Tasks.Task> IndexTask =
            new Lazy<System.Threading.Tasks.Task>(() => System.Threading.Tasks.Task.Run((Action)Load));

        public static bool Loaded { get { return _loaded; } }

        public static System.Threading.Tasks.Task PrepareIndexAsync() { return IndexTask.Value; }

        public static void Preload()
        {
            var work = PrepareIndexAsync();
            string language = I18n.ActiveLang;
            work.ContinueWith(task =>
            {
                if (task.IsFaulted) CrashLog.Write("ERRO ao preparar catálogo de emojis", task.Exception);
                else NamesFor(language);
            }, System.Threading.Tasks.TaskScheduler.Default);
        }

        /// <summary>Quem está usando os emojis agora (janela aberta ou menu aberto).</summary>
        public static Func<bool> InUse;
        static System.Windows.Forms.Timer _idle;

        /// <summary>Marca uso; depois de 90 segundos sem ninguém usando, a imagem dos emojis sai da memória.</summary>
        public static void Touch()
        {
            if (_idle == null)
            {
                _idle = new System.Windows.Forms.Timer { Interval = 90000 };
                _idle.Tick += (s, e) =>
                {
                    if (InUse != null && InUse()) return; // continua esperando
                    _idle.Stop();
                    ReleaseAtlas();
                    Native.TrimMemory();
                };
            }
            _idle.Stop(); _idle.Start();
        }

        public static void ReleaseAtlas()
        {
            if (_atlas == null) return;
            _atlas.Dispose();
            _atlas = null;
        }

        static volatile bool _loaded;
        public static void Load()
        {
            if (_loaded) return;
            lock (_loadLock) { if (!_loaded) LoadCore(); }
        }

        static readonly Dictionary<string, string> EnKeywords = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            {"rosto","face"},{"sorriso","smile happy"},{"sorridente","smile happy grin"},{"risonho","grin laugh smile"},
            {"risada","laugh lol funny"},{"rindo","laughing laugh"},{"rir","laugh"},{"gargalhada","laugh lol"},
            {"chorando","cry crying sad"},{"lagrimas","tears cry"},{"triste","sad"},{"choro","cry"},
            {"coracao","heart love"},{"amor","love"},{"apaixonado","love heart"},{"beijo","kiss"},
            {"olho","eye"},{"olhos","eyes"},{"piscando","wink"},{"fogo","fire flame hot"},
            {"estrela","star"},{"sol","sun sunny"},{"lua","moon"},{"nuvem","cloud"},{"chuva","rain"},
            {"neve","snow"},{"raio","lightning bolt"},{"agua","water"},{"gota","drop water"},
            {"festa","party celebrate"},{"presente","gift present"},{"bolo","cake birthday"},{"balao","balloon"},
            {"musica","music song"},{"nota","note music"},{"cachorro","dog puppy"},{"cao","dog"},
            {"gato","cat kitty"},{"passaro","bird"},{"ave","bird"},{"peixe","fish"},{"urso","bear"},
            {"leao","lion"},{"tigre","tiger"},{"macaco","monkey"},{"cobra","snake"},{"borboleta","butterfly"},
            {"abelha","bee"},{"aranha","spider"},{"flor","flower"},{"rosa","rose pink"},{"arvore","tree"},
            {"folha","leaf"},{"comida","food"},{"cafe","coffee"},{"cerveja","beer"},{"vinho","wine"},
            {"hamburguer","burger hamburger"},{"maca","apple"},{"uva","grape"},{"morango","strawberry"},
            {"pao","bread"},{"queijo","cheese"},{"ovo","egg"},{"carne","meat"},{"doce","candy sweet"},
            {"carro","car"},{"onibus","bus"},{"trem","train"},{"aviao","plane airplane flight"},
            {"navio","ship boat"},{"barco","boat ship"},{"bicicleta","bike bicycle"},{"foguete","rocket space"},
            {"casa","house home"},{"predio","building"},{"escola","school"},{"hospital","hospital"},
            {"igreja","church"},{"praia","beach"},{"montanha","mountain"},{"mundo","world globe earth"},
            {"globo","globe world"},{"terra","earth world"},{"bandeira","flag"},{"brasil","brazil"},
            {"dinheiro","money cash dollar"},{"moeda","coin money"},{"ouro","gold"},{"diamante","diamond gem"},
            {"coroa","crown king queen"},{"trofeu","trophy win"},{"medalha","medal"},{"esporte","sport"},
            {"futebol","soccer football"},{"basquete","basketball"},{"jogo","game gaming"},
            {"computador","computer laptop pc"},{"telefone","phone call"},{"celular","phone mobile"},
            {"camera","camera photo"},{"foto","photo camera"},{"relogio","clock time watch"},
            {"calendario","calendar date"},{"livro","book read"},{"lapis","pencil"},{"caneta","pen"},
            {"carta","letter mail"},{"envelope","envelope mail email"},{"pasta","folder"},{"arquivo","file"},
            {"chave","key"},{"cadeado","lock"},{"tesoura","scissors"},{"martelo","hammer tool"},
            {"ferramenta","tool"},{"lampada","bulb idea light"},{"ideia","idea bulb"},{"bateria","battery"},
            {"lixo","trash"},{"mao","hand"},{"maos","hands"},{"dedo","finger"},{"polegar","thumb thumbs"},
            {"palmas","clap applause"},{"rezar","pray please thanks"},{"forca","strong muscle"},
            {"musculo","muscle strong"},{"paz","peace victory"},{"vitoria","victory win"},
            {"proibido","ban stop no"},{"visto","check done yes"},{"certo","check yes ok"},
            {"errado","wrong cross"},{"alerta","warning alert"},{"aviso","warning"},{"perigo","danger"},
            {"seta","arrow"},{"pergunta","question"},{"interrogacao","question"},{"exclamacao","exclamation"},
            {"fantasma","ghost"},{"caveira","skull dead"},{"alien","alien"},{"extraterrestre","alien"},
            {"robo","robot"},{"diabo","devil"},{"demonio","devil"},{"anjo","angel"},{"palhaco","clown"},
            {"coco","poop"},{"raiva","angry mad"},{"bravo","angry mad"},{"zangado","angry mad"},
            {"medo","scared fear"},{"assustado","scared fear"},{"sono","sleep tired"},{"dormindo","sleep sleeping"},
            {"doente","sick ill"},{"frio","cold freeze"},{"calor","hot heat"},{"quente","hot"},
            {"oculos","glasses cool"},{"pensando","think thinking"},{"silencio","quiet shh"},
            {"surpreso","surprised shocked"},{"chocado","shocked"},{"vergonha","shy blush"},
            {"homem","man"},{"mulher","woman"},{"bebe","baby"},{"crianca","child kid"},
            {"familia","family"},{"correndo","run running"},{"dancando","dance dancing"},
            {"vermelho","red"},{"azul","blue"},{"verde","green"},{"amarelo","yellow"},
            {"laranja","orange"},{"roxo","purple"},{"preto","black"},{"branco","white"},
            {"marrom","brown"},{"cinza","gray grey"},{"circulo","circle"},{"bola","ball"},
            {"quadrado","square"},{"triangulo","triangle"},{"infinito","infinity"},{"reciclagem","recycle"},
            {"som","sound volume"},{"mudo","mute"},{"lupa","search zoom"},{"engrenagem","settings gear"},
            {"corrente","chain link"},{"feliz","happy"},{"alegre","happy"},{"fofo","cute"}
        };

        static string AppendEnKeywords(string norm)
        {
            if (string.IsNullOrEmpty(norm)) return norm;
            var parts = norm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder extra = null;
            HashSet<string> added = null;
            for (int i = 0; i < parts.Length; i++)
            {
                string en;
                if (EnKeywords.TryGetValue(parts[i], out en))
                {
                    if (extra == null) { extra = new StringBuilder(); added = new HashSet<string>(StringComparer.Ordinal); }
                    if (added.Add(en)) extra.Append(' ').Append(en);
                }
            }
            return extra != null ? norm + extra.ToString() : norm;
        }

        static void LoadCore()
        {
            var asm = typeof(EmojiData).Assembly;
            using (var s = asm.GetManifestResourceStream("emoji_pt.tsv"))
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                string line; EmojiEntry last = null;
                while ((line = r.ReadLine()) != null)
                {
                    var p = line.Split('\t');
                    if (p.Length < 6) continue;
                    int idx = int.Parse(p[5]);
                    if (p[0] == "B")
                    {
                        var e = new EmojiEntry { Char = p[1], Group = int.Parse(p[2]), Label = p[3], Tags = p[4], Index = idx };
                        e.LabelNorm = Normalize(e.Label);
                        string en;
                        e.Search = AppendEnKeywords(e.LabelNorm + " " + Normalize(e.Tags) + (EnNames.TryGetValue(e.Char, out en) ? " " + Normalize(en) : ""));
                        All.Add(e); last = e;
                        if (!ByChar.ContainsKey(e.Char)) ByChar[e.Char] = e;
                    }
                    else if (last != null)
                    {
                        var v = new EmojiEntry { Char = p[1], Group = last.Group, Tone = p[2], Label = p[3], Index = idx, Parent = last, Search = last.Search };
                        if (last.Skins == null) last.Skins = new List<EmojiEntry>();
                        last.Skins.Add(v);
                        if (!ByChar.ContainsKey(v.Char)) ByChar[v.Char] = v;
                    }
                    TotalCount++;
                }
            }
            _loaded = true;
        }

        /// <summary>Versão do emoji no tom de pele escolhido (se existir).</summary>
        public static EmojiEntry WithTone(EmojiEntry e, int tone)
        {
            if (tone <= 0 || e.Skins == null) return e;
            string t = tone.ToString(), tt = t + "-" + t;
            foreach (var s in e.Skins) if (s.Tone == t || s.Tone == tt) return s;
            return e;
        }

        public static IEnumerable<EmojiSection> Browse(Settings settings, bool includeEmpty = false)
        {
            foreach (var section in new[]
            {
                new { Title = "Recentes", Raw = settings.RecentEmojis, ApplyTone = false },
                new { Title = "Favoritos", Raw = settings.FavEmojis, ApplyTone = true }
            })
            {
                var items = (section.Raw ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(ByChar.ContainsKey).Select(c => section.ApplyTone ? WithTone(ByChar[c], settings.SkinTone) : ByChar[c]).ToList();
                if (includeEmpty || items.Count > 0) yield return new EmojiSection { Title = I18n.T(section.Title), Items = items, SingleRow = true };
            }
            foreach (var section in BrowseGroups(settings.SkinTone))
                yield return section;
        }

        static List<EmojiSection> _browseGroups;
        static string _browseLanguage;
        static int _browseTone;
        static List<EmojiSection> BrowseGroups(int tone)
        {
            string language = I18n.ActiveLang;
            if (_browseGroups != null && _browseLanguage == language && _browseTone == tone) return _browseGroups;
            var groups = All.ToLookup(e => e.Group);
            var sections = new List<EmojiSection>();
            foreach (int group in GroupOrder)
            {
                var items = groups[group].Select(e => WithTone(e, tone)).ToList();
                if (items.Count == 0) continue;
                if (group != 9)
                {
                    sections.Add(new EmojiSection { Title = I18n.T(GroupNames[group]), Items = items });
                    continue;
                }
                var comparer = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo(language), true);
                sections.Add(new EmojiSection { Title = I18n.T("Países e territórios"),
                    Items = items.Where(e => IsCountryOrTerritoryFlag(e.Char)).OrderBy(DisplayName, comparer).ToList() });
                sections.Add(new EmojiSection { Title = I18n.T("Outras bandeiras"),
                    Items = items.Where(e => !IsCountryOrTerritoryFlag(e.Char)).ToList() });
            }
            _browseLanguage = language;
            _browseTone = tone;
            return _browseGroups = sections;
        }

        static bool IsCountryOrTerritoryFlag(string value)
        {
            // UTS #51: England, Scotland and Wales use tag sequences instead of regional-indicator pairs.
            switch (value)
            {
                case "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F":
                case "\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F":
                case "\U0001F3F4\U000E0067\U000E0062\U000E0077\U000E006C\U000E0073\U000E007F":
                    return true;
                case "🇪🇺": // European Union
                case "🇺🇳": // United Nations
                    return false;
            }
            return value.Length == 4 && value[0] == '\uD83C' && value[2] == '\uD83C' &&
                value[1] >= '\uDDE6' && value[1] <= '\uDDFF' && value[3] >= '\uDDE6' && value[3] <= '\uDDFF';
        }

        public static string Normalize(string s)
        {
            var d = WellFormed(s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var c in d)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Meio emoji (substituto sem par) ou U+FFFE/U+FFFF podem vir de outro programa e faz o Normalize lançar exceção.</summary>
        internal static string WellFormed(string s)
        {
            char[] fixedChars = null;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\uFFFE' && s[i] != '\uFFFF') // o Normalize e o XML também recusam estes dois
                {
                    if (!char.IsSurrogate(s[i])) continue;
                    if (char.IsSurrogatePair(s, i)) { i++; continue; }
                }
                if (fixedChars == null) fixedChars = s.ToCharArray();
                fixedChars[i] = '\uFFFD';
            }
            return fixedChars == null ? s : new string(fixedChars);
        }

        public static Rectangle Src(EmojiEntry e)
        {
            return new Rectangle((e.Index % Cols) * Tile, (e.Index / Cols) * Tile, Tile, Tile);
        }

        const int MaxCachedFonts = 16;
        static readonly Dictionary<int, Font> _emojiFonts = new Dictionary<int, Font>();
        static readonly Dictionary<int, Font> _symFonts = new Dictionary<int, Font>();
        static bool _fontCleanupHooked;
        static Font CachedFont(Dictionary<int, Font> cache, string family, int px)
        {
            if (!_fontCleanupHooked)
            {
                _fontCleanupHooked = true;
                Theme.ScaleChanged += ClearFontCaches;
                Application.ApplicationExit += OnAppExitClearFonts;
            }
            Font f;
            if (!cache.TryGetValue(px, out f))
            {
                if (cache.Count >= MaxCachedFonts) ClearFontCache(cache);
                cache[px] = f = new Font(family, px, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            return f;
        }

        static void OnAppExitClearFonts(object sender, EventArgs e) { ClearFontCaches(); }

        public static void ClearFontCaches()
        {
            ClearFontCache(_emojiFonts);
            ClearFontCache(_symFonts);
        }

        static void ClearFontCache(Dictionary<int, Font> cache)
        {
            foreach (var f in cache.Values)
            {
                try { f.Dispose(); } catch { }
            }
            cache.Clear();
        }

        public static void Draw(Graphics g, EmojiEntry e, RectangleF dest, bool wide = false)
        {
            if (e == null) return;
            if (e.IsText)
            {
                int px = wide ? (int)Theme.Sf(14f) : (int)(dest.Height * 0.78f);
                var f = CachedFont(_symFonts, "Segoe UI Symbol", Math.Max(8, px));
                var r = Rectangle.Round(wide ? new RectangleF(dest.X - Theme.S(6), dest.Y, dest.Width + Theme.S(12), dest.Height) : new RectangleF(dest.X - dest.Width * 0.3f, dest.Y - dest.Height * 0.3f, dest.Width * 1.6f, dest.Height * 1.6f));
                TextRenderer.DrawText(g, e.Char, f, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                return;
            }
            var atlas = e.Index < 0 ? null : Atlas;
            if (atlas == null && e.Index >= 0 && !_atlasFailed)
            {
                // a imagem colorida ainda está sendo montada (fração de segundo): um espaço neutro no lugar,
                // em vez do desenho antigo da fonte do Windows, que trocaria de visual logo em seguida
                float inset = dest.Width * 0.18f;
                var ph = RectangleF.Inflate(dest, -inset, -inset);
                if (ph.Width > 2) Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 22 : 18, Theme.Text), ph, ph.Width * 0.3f);
                return;
            }
            if (atlas == null)
            {
                // Emoji muito novo sem imagem colorida: usa a fonte do sistema
                var f = CachedFont(_emojiFonts, "Segoe UI Emoji", Math.Max(8, (int)(dest.Height * 0.8f)));
                var r = Rectangle.Round(new RectangleF(dest.X - dest.Width * 0.3f, dest.Y - dest.Height * 0.3f, dest.Width * 1.6f, dest.Height * 1.6f));
                TextRenderer.DrawText(g, e.Char, f, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }
            var old = g.InterpolationMode;
            g.InterpolationMode = dest.Width <= 48f ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var src = (RectangleF)Src(e);
            src.Inflate(-0.5f, -0.5f); // não pega borda do emoji vizinho ao ampliar
            g.DrawImage(atlas, dest, src, GraphicsUnit.Pixel);
            g.InterpolationMode = old;
        }

        public static List<EmojiEntry> Search(string q, int tone, bool includeVariants = false)
        {
            var words = Normalize(q).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return new List<EmojiEntry>();
            string first = words[0];
            var localNames = NamesFor(I18n.ActiveLang);
            var bucket0 = new List<EmojiEntry>();
            var bucket1 = new List<EmojiEntry>();
            var bucket2 = new List<EmojiEntry>();
            for (int i = 0; i < All.Count; i++)
            {
                var e = All[i];
                string localName = LookupName(localNames, e.Char);
                string label = localName == null ? e.LabelNorm : Normalize(localName);
                bool ok = true;
                for (int j = 0; j < words.Length; j++)
                {
                    string w = words[j];
                    if (e.Search.IndexOf(w, StringComparison.Ordinal) < 0 && label.IndexOf(w, StringComparison.Ordinal) < 0 && e.Char != w) { ok = false; break; }
                }
                if (!ok) continue;
                if (label.StartsWith(first, StringComparison.Ordinal)) bucket0.Add(e);
                else if (label.IndexOf(first, StringComparison.Ordinal) >= 0) bucket1.Add(e);
                else bucket2.Add(e);
            }
            var matches = new List<EmojiEntry>(bucket0.Count + bucket1.Count + bucket2.Count);
            matches.AddRange(bucket0);
            matches.AddRange(bucket1);
            matches.AddRange(bucket2);
            if (!includeVariants)
            {
                for (int i = 0; i < matches.Count; i++) matches[i] = WithTone(matches[i], tone);
                return matches;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<EmojiEntry>(matches.Count * 2);
            for (int i = 0; i < matches.Count; i++)
            {
                var e = matches[i];
                var toned = WithTone(e, tone);
                if (seen.Add(toned.Char)) result.Add(toned);
                if (seen.Add(e.Char)) result.Add(e);
                if (e.Skins != null)
                {
                    for (int k = 0; k < e.Skins.Count; k++)
                    {
                        var sk = e.Skins[k];
                        if (seen.Add(sk.Char)) result.Add(sk);
                    }
                }
            }
            string qt = (q ?? "").Trim();
            EmojiEntry exact;
            if (qt.Length > 0 && ByChar.TryGetValue(qt, out exact) && seen.Add(exact.Char)) result.Add(exact);
            return result;
        }
    }

    /// <summary>Grade de emojis/símbolos com seções, rolagem e navegação por teclado.</summary>
    internal class EmojiGrid : Control
    {
        public event Action<EmojiEntry> Chosen;
        public event Action<EmojiEntry> HoverChanged;
        public event Action<int> SectionChanged;
        public event Action<EmojiEntry, Point> VariantsRequested;

        List<EmojiSection> _sections = new List<EmojiSection>();
        readonly List<EmojiEntry> _items = new List<EmojiEntry>();
        readonly List<Rectangle> _rects = new List<Rectangle>();
        readonly List<bool> _wide = new List<bool>();
        readonly List<int> _rowOf = new List<int>();
        readonly List<KeyValuePair<string, int>> _headers = new List<KeyValuePair<string, int>>();
        readonly List<int> _sectionTop = new List<int>();
        int _contentH, _scroll, _hover = -1, _sel = -1, _lastSection = -1;
        public string EmptyText = I18n.T("Nenhum emoji encontrado");
        public bool ShowHeaders = true;
        public bool PickerStyle;
        public bool WorkspaceStyle;
        public int CellLogical = 40;

        int Cell { get { return Theme.S(CellLogical); } }
        readonly List<int> _sectionCount = new List<int>();
        int HeaderH { get { return Theme.S(WorkspaceStyle ? 36 : 30); } }
        int Pad { get { return Theme.S(8); } }

        public EmojiGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        public void ClearSelection() { _sel = -1; Invalidate(); }

        public EmojiEntry SelectedEmoji { get { return _sel >= 0 && _sel < _items.Count ? _items[_sel] : null; } }
        public int ContentHeight { get { return _contentH; } }

        public void SetSections(List<EmojiSection> sections, bool keepScroll = false)
        {
            int previous = _sel;
            _sections = sections;
            if (!keepScroll) { _scroll = 0; _lastSection = -1; }
            Relayout();
            _sel = _items.Count == 0 ? -1 : keepScroll ? Math.Max(0, Math.Min(previous, _items.Count - 1)) : 0;
            _hover = -1;
            Invalidate();
            if (HoverChanged != null) HoverChanged(SelectedEmoji);
        }

        void Relayout()
        {
            _items.Clear(); _rects.Clear(); _wide.Clear(); _rowOf.Clear(); _headers.Clear(); _sectionTop.Clear(); _sectionCount.Clear();
            int avail = Math.Max(Cell, ClientSize.Width - Pad * 2 - Theme.S(6));
            int y = Theme.S(4), row = 0;
            foreach (var s in _sections)
            {
                _sectionTop.Add(y);
                if (ShowHeaders && !string.IsNullOrEmpty(s.Title)) { _headers.Add(new KeyValuePair<string, int>(s.Title, y)); y += HeaderH; }
                int gap = Theme.S(WorkspaceStyle ? 5 : s.SingleRow ? 4 : 0);
                int cw = s.Wide ? avail / Math.Max(1, avail / Theme.S(118)) : PickerStyle ? Math.Max(1, (avail - gap * 5) / 6) : Cell;
                int cols = Math.Max(1, (avail + gap) / (cw + gap));
                int visibleCount = s.SingleRow ? Math.Min(cols, s.Items.Count) : s.Items.Count;
                _sectionCount.Add(visibleCount);
                for (int i = 0; i < visibleCount; i++)
                {
                    int c = i % cols;
                    if (c == 0 && i > 0) { y += Cell; row++; }
                    _items.Add(s.Items[i]);
                    _rects.Add(new Rectangle(Pad + c * (cw + gap), y, cw, Cell));
                    _wide.Add(s.Wide);
                    _rowOf.Add(row);
                }
                if (s.Items.Count > 0) { y += Cell; row++; }
                y += Theme.S(WorkspaceStyle ? 14 : s.SingleRow ? 10 : 6);
            }
            _contentH = y + Theme.S(4);
            ClampScroll();
        }

        void ClampScroll() { _scroll = Math.Max(0, Math.Min(_scroll, Math.Max(0, _contentH - ClientSize.Height))); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        public void ScrollToSection(int i)
        {
            if (i < 0 || i >= _sectionTop.Count) return;
            _scroll = _sectionTop[i];
            ClampScroll();
            int idx = 0;
            for (int k = 0; k < i; k++) idx += _sectionCount[k];
            if (idx < _items.Count) { _sel = idx; if (HoverChanged != null) HoverChanged(SelectedEmoji); }
            Invalidate();
            if (_lastSection != i)
            {
                _lastSection = i;
                if (SectionChanged != null) SectionChanged(i);
            }
        }

        void NotifySection()
        {
            int cur = 0;
            for (int i = 0; i < _sectionTop.Count; i++) if (_sectionTop[i] <= _scroll + Theme.S(10)) cur = i;
            if (_scroll > 0 && _scroll >= _contentH - ClientSize.Height - 2 && _sectionTop.Count > 0) cur = _sectionTop.Count - 1;
            if (cur != _lastSection) { _lastSection = cur; if (SectionChanged != null) SectionChanged(cur); }
        }

        public void Step(int dx, int dy)
        {
            if (_items.Count == 0) return;
            if (_sel < 0) _sel = 0;
            else if (dx != 0) _sel = Math.Max(0, Math.Min(_items.Count - 1, _sel + dx));
            else if (dy != 0)
            {
                int row = _rowOf[_sel] + dy, x = _rects[_sel].X + _rects[_sel].Width / 2, best = -1, bestD = int.MaxValue;
                for (int i = 0; i < _items.Count; i++)
                    if (_rowOf[i] == row) { int d = Math.Abs(_rects[i].X + _rects[i].Width / 2 - x); if (d < bestD) { bestD = d; best = i; } }
                if (best >= 0) _sel = best;
            }
            EnsureVisible(_sel);
            Invalidate();
            if (HoverChanged != null) HoverChanged(SelectedEmoji);
        }

        void EnsureVisible(int i)
        {
            var r = _rects[i];
            if (r.Top - Theme.S(4) < _scroll) _scroll = r.Top - (ShowHeaders ? HeaderH : 0) - Theme.S(4);
            else if (r.Bottom + Theme.S(4) > _scroll + ClientSize.Height) _scroll = r.Bottom + Theme.S(4) - ClientSize.Height;
            ClampScroll();
            NotifySection();
        }

        public void ChooseSelected() { var e = SelectedEmoji; if (e != null && Chosen != null) Chosen(e); }

        public void RequestVariantsForSelected()
        {
            if (_sel < 0 || VariantsRequested == null) return;
            var r = _rects[_sel]; r.Offset(0, -_scroll);
            VariantsRequested(_items[_sel], PointToScreen(new Point(r.Left, r.Bottom)));
        }

        int FirstAtY(int y)
        {
            int lo = 0, hi = _rects.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_rects[mid].Bottom <= y) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        void InvalidateCell(int i)
        {
            if (i < 0 || i >= _rects.Count) return;
            var r = _rects[i];
            r.Offset(0, -_scroll);
            r.Inflate(2, 2);
            if (r.Bottom >= 0 && r.Top <= Height) Invalidate(r);
        }

        int HitTest(Point p)
        {
            var q = new Point(p.X, p.Y + _scroll);
            for (int i = FirstAtY(q.Y); i < _rects.Count; i++)
            {
                if (_rects[i].Top > q.Y) break;
                if (_rects[i].Contains(q)) return i;
            }
            return -1;
        }

        bool _sbHover, _sbDrag;
        float _sbDragOffset;
        bool HasScrollbar { get { return _contentH > ClientSize.Height && ClientSize.Height > Theme.S(16); } }
        Rectangle ScrollbarZone { get { int w = Theme.S(14); return new Rectangle(Width - w, 0, w, Height); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && HasScrollbar && ScrollbarZone.Contains(e.Location))
            {
                var thumb = Theme.ScrollbarThumbRect(ClientSize, _contentH, _scroll, true);
                if (e.Y >= thumb.Top - Theme.S(4) && e.Y <= thumb.Bottom + Theme.S(4))
                {
                    _sbDrag = true;
                    _sbDragOffset = e.Y - thumb.Top;
                    Capture = true;
                    Invalidate(ScrollbarZone);
                }
                else
                {
                    float pad = Theme.S(4);
                    float travel = Math.Max(1f, Height - pad * 2f - thumb.Height);
                    float ratio = Math.Max(0f, Math.Min(1f, (e.Y - pad - thumb.Height / 2f) / travel));
                    _scroll = (int)Math.Round(ratio * Math.Max(0, _contentH - ClientSize.Height));
                    _target = _scroll; _scrollF = _scroll; _wheelAnim.Stop();
                    ClampScroll(); Invalidate(); NotifySection();
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_sbDrag)
            {
                if (HasScrollbar)
                {
                    var thumb = Theme.ScrollbarThumbRect(ClientSize, _contentH, _scroll, true);
                    float pad = Theme.S(4);
                    float travel = Math.Max(1f, Height - pad * 2f - thumb.Height);
                    float ratio = Math.Max(0f, Math.Min(1f, (e.Y - pad - _sbDragOffset) / travel));
                    int pos = (int)Math.Round(ratio * Math.Max(0, _contentH - ClientSize.Height));
                    if (pos != _scroll) { _scroll = pos; _target = pos; _scrollF = pos; _wheelAnim.Stop(); Invalidate(); NotifySection(); }
                }
                return;
            }
            bool overSb = HasScrollbar && ScrollbarZone.Contains(e.Location);
            if (overSb != _sbHover)
            {
                _sbHover = overSb;
                if (overSb) { int prev = _hover; _hover = -1; InvalidateCell(prev); Cursor = Cursors.Default; }
                Invalidate(ScrollbarZone);
            }
            if (overSb) return;

            int h = HitTest(e.Location);
            if (h != _hover)
            {
                int prevHover = _hover, prevSel = _sel;
                _hover = h;
                if (PickerStyle && h >= 0) _sel = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                InvalidateCell(prevHover);
                InvalidateCell(h);
                if (prevSel != _sel) InvalidateCell(prevSel);
                if (HoverChanged != null) HoverChanged(h >= 0 ? _items[h] : SelectedEmoji);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_sbHover && !_sbDrag) { _sbHover = false; Invalidate(ScrollbarZone); }
            int prev = _hover;
            _hover = -1;
            InvalidateCell(prev);
            if (HoverChanged != null) HoverChanged(SelectedEmoji);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_sbDrag)
            {
                _sbDrag = false;
                Capture = false;
                _sbHover = HasScrollbar && ScrollbarZone.Contains(e.Location);
                Invalidate(ScrollbarZone);
                return;
            }
            if (HasScrollbar && ScrollbarZone.Contains(e.Location)) return;
            int h = HitTest(e.Location);
            if (h < 0) return;
            int prev = _sel;
            _sel = h;
            InvalidateCell(prev);
            InvalidateCell(h);
            if (e.Button == MouseButtons.Left) { if (Chosen != null) Chosen(_items[h]); }
            else if (e.Button == MouseButtons.Right) RequestVariantsForSelected();
        }

        float _scrollF; int _target = -1;
        readonly Timer _wheelAnim = new Timer { Interval = 15 };
        bool _wheelHooked;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_target < 0 || !_wheelAnim.Enabled) { _target = _scroll; _scrollF = _scroll; }
            _target = Math.Max(0, Math.Min(_target - e.Delta * Cell / 120 * 2, Math.Max(0, _contentH - ClientSize.Height)));
            if (!Anim.On) { _scroll = _target; ClampScroll(); Invalidate(); NotifySection(); }
            else
            {
                if (!_wheelHooked)
                {
                    _wheelAnim.Tick += (s2, e2) =>
                    {
                        bool moving = Anim.Step(ref _scrollF, _target, 0.3f);
                        _scroll = (int)Math.Round(_scrollF);
                        ClampScroll(); Invalidate(); NotifySection();
                        if (!moving) _wheelAnim.Stop();
                    };
                    _wheelHooked = true;
                }
                _wheelAnim.Start();
            }
            var p = PointToClient(Cursor.Position);
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, p.X, p.Y, 0));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (PickerStyle && !(Fill.HasBackdrop(this))) g.Clear(BackColor); else Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            if (_items.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, Theme.Ui, ClientRectangle, Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            var clip = e.ClipRectangle;
            if (WorkspaceStyle && Width >= Theme.S(180))
            {
                for (int i = 0; i < _sectionTop.Count; i++)
                {
                    if (_sectionCount[i] == 0) continue;
                    int top = _sectionTop[i] - _scroll;
                    int bottom = (i + 1 < _sectionTop.Count ? _sectionTop[i + 1] : _contentH) - _scroll - Theme.S(8);
                    if (top >= clip.Bottom) break;
                    if (bottom <= clip.Top || bottom <= top) continue;
                    Theme.FillAndDrawRound(g, Theme.Blend(Theme.Bg, Theme.Surface, .45f), Theme.Border,
                        new Rectangle(Theme.S(4), top, Width - Theme.S(16), bottom - top), Theme.Sf(10));
                }
            }
            foreach (var h in _headers)
            {
                int y = h.Value - _scroll;
                if (y > clip.Bottom) break;
                if (y + HeaderH < clip.Top) continue;
                Theme.Text1(g, PickerStyle || WorkspaceStyle ? h.Key : h.Key.ToUpperInvariant(), PickerStyle || WorkspaceStyle ? Theme.UiBold : Theme.Small, PickerStyle ? EmojiPanel.Ink : Theme.SubText, new Rectangle(Pad + Theme.S(4), y, Width, HeaderH));
            }
            int inset = Theme.S(7);
            int startIdx = FirstAtY(_scroll + clip.Top);
            for (int i = startIdx; i < _items.Count; i++)
            {
                var r = _rects[i];
                r.Offset(0, -_scroll);
                if (r.Top > clip.Bottom) break;
                if (r.Bottom < clip.Top || r.Right < clip.Left || r.Left > clip.Right) continue;
                RectangleF bg;
                if (_wide[i]) bg = new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
                else
                {
                    float sq = Math.Max(1, Math.Min(r.Width, r.Height) - Theme.S(6));
                    bg = new RectangleF(r.X + (r.Width - sq) / 2f, r.Y + (r.Height - sq) / 2f, sq, sq);
                }
                if (i == _sel || i == _hover)
                {
                    Theme.DrawNavigationSelection(g, bg, i == _sel, i == _hover);
                    if (i == _sel && Focused && ShowFocusCues)
                        Theme.DrawRound(g, Theme.AccentText, bg, Theme.Sf(8), Theme.Sf(1.5f));
                }
                else if (WorkspaceStyle && _items[i].IsText)
                    Theme.FillAndDrawRound(g, Theme.Surface, Theme.Border, bg, Theme.Sf(8));
                else if (_wide[i]) Theme.FillRound(g, Theme.Surface, bg, Theme.Sf(8));
                var item = _items[i];
                if (_wide[i]) EmojiData.Draw(g, item, bg, true);
                else
                {
                    int size = Math.Max(1, Math.Min(r.Width, r.Height) - inset * 2);
                    EmojiData.Draw(g, item, new RectangleF(r.X + (r.Width - size) / 2f, r.Y + (r.Height - size) / 2f, size, size));
                }
                // marca de variações (tons de pele)
                var baseE = item.Parent ?? item;
                if (baseE.Skins != null && (i == _hover || i == _sel))
                {
                    float s = Theme.Sf(5);
                    g.FillPolygon(Theme.BrushOf(Theme.SubText), new[] { new PointF(r.Right - 4, r.Bottom - 4 - s), new PointF(r.Right - 4, r.Bottom - 4), new PointF(r.Right - 4 - s, r.Bottom - 4) });
                }
            }
            Theme.Scrollbar(g, ClientSize, _contentH, _scroll, _sbHover, _sbDrag);
        }

        protected override bool IsInputKey(Keys k) { return true; }
        protected override void Dispose(bool disposing) { if (disposing) _wheelAnim.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Barra de categorias com ícones.</summary>
    internal class EmojiCategoryBar : Control
    {
        public bool DrawEdge = true;
        public event Action<int> Picked;
        public bool Vertical;
        public bool ShowNames;
        public bool PreferTwoColumns;
        /// <summary>Máximo de colunas quando recolhida (a lateral da janela usa mais colunas).</summary>
        public int MaxColumns = 2;
        /// <summary>Altura de cada linha em grade (0 = padrão).</summary>
        public int GridRowHeight = 28;
        public bool WrapHorizontal, HighlightRecent;
        public bool WorkspaceStyle, AllCategoriesFirst;
        int HorizontalRows { get { return WrapHorizontal && Icons.Count > 1 && Width < Theme.S(16) + Icons.Count * Theme.S(29) ? 2 : 1; } }

        internal void RefreshHorizontalLayout()
        {
            if (Vertical) return;
            int height = Theme.S(36) * HorizontalRows;
            if (Height != height) Height = height;
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (WrapHorizontal) RefreshHorizontalLayout();
        }
        /// <summary>Largura de cada ícone na grade.</summary>
        public int CellWidth = 34;
        public event Action<int> ResizeRequested;
        public Dictionary<int, string> GroupHeadings = new Dictionary<int, string>();
        readonly HashSet<string> _closedGroups = new HashSet<string>();
        int _dragStartX, _dragStartWidth;
        bool _resizing, _dragClick;
        const int NoRow = int.MinValue;
        public List<EmojiEntry> Icons = new List<EmojiEntry>();
        public List<string> Names = new List<string>();
        int _current, _hover = NoRow, _scroll;
        readonly ToolTip _tip = new ToolTip();

        public EmojiCategoryBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(40);
        }

        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }

        public static int RequestedWidth(int requested, int maximum)
        {
            int compact = Theme.S(46), named = Theme.S(146);
            if (requested < Theme.S(90) || maximum < named) return compact;
            return Math.Max(named, Math.Min(requested, maximum));
        }

        int VerticalRowHeight { get { return Theme.S(ShowNames ? 44 : Columns > 1 ? (GridRowHeight > 0 ? GridRowHeight : 28) : 34); } }
        int CompactCell { get { return CellWidth; } }
        int MaxCompactColumns { get { return Math.Max(1, MaxColumns); } }
        /// <summary>Recolhida, a barra vira uma grade de ícones (no máximo 2 colunas) para caberem as categorias.</summary>
        int Columns { get { return Vertical && !ShowNames ? Math.Max(1, Math.Min(MaxCompactColumns, (Width - GripWidth) / Theme.S(CompactCell))) : 1; } }

        /// <summary>Largura recolhida: uma ou duas colunas, conforme a altura e a categoria.</summary>
        public int CompactWidthFor(int height, bool resizable)
        {
            int rows = Math.Max(1, (height - Theme.S(12)) / Theme.S(34));
            int cols = PreferTwoColumns || Icons.Count > rows ? MaxCompactColumns : 1;
            return Math.Max(Theme.S(46), cols * Theme.S(CompactCell) + Theme.S(6) + (resizable ? Theme.S(7) : 0));
        }

        IEnumerable<int> Rows()
        {
            bool collapsed = false;
            for (int i = 0; i < Icons.Count; i++)
            {
                string title;
                if (GroupHeadings.TryGetValue(i, out title))
                {
                    yield return ~i;
                    collapsed = _closedGroups.Contains(title);
                }
                if (!collapsed) yield return i;
            }
        }

        int ScrollLimit { get { return Vertical ? Math.Max(0, (Rows().Count() + Columns - 1) / Columns * VerticalRowHeight + Theme.S(12) - Height) : 0; } }
        int GripWidth { get { return Vertical && ResizeRequested != null ? Theme.S(7) : 0; } }

        public int Current
        {
            get { return _current; }
            set
            {
                if (_current == value) return;
                _current = value;
                if (Vertical)
                {
                    int[] rows = Rows().ToArray();
                    int index = Array.IndexOf(rows, value);
                    if (index >= 0)
                    {
                        var slot = Slot(index, Math.Min(_scroll, ScrollLimit));
                        if (slot.Top < 0) _scroll = Math.Max(0, _scroll + slot.Top);
                        else if (slot.Bottom > Height) _scroll = Math.Min(ScrollLimit, _scroll + slot.Bottom - Height);
                    }
                }
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (ScrollLimit == 0) return;
            _scroll = Math.Max(0, Math.Min(ScrollLimit, _scroll - e.Delta * VerticalRowHeight / 60));
            _hover = NoRow;
            _tip.SetToolTip(this, "");
            Invalidate();
        }

        Rectangle Slot(int i, int scroll)
        {
            if (Vertical)
            {
                int h = VerticalRowHeight, cols = Columns;
                if (cols > 1)
                {
                    int cw = (Width - GripWidth - Theme.S(6)) / cols;
                    return new Rectangle(Theme.S(3) + (i % cols) * cw, Theme.S(6) + (i / cols) * h - scroll, cw, h);
                }
                return new Rectangle(0, Theme.S(6) + i * h - scroll, Width - GripWidth, h);
            }
            int rowCount = Math.Max(1, HorizontalRows);
            int columns = Math.Max(1, (Icons.Count + rowCount - 1) / rowCount);
            int row = i / columns, column = i % columns;
            int padding = Theme.S(8);
            float w = Math.Min(Theme.S(40), (float)Math.Max(0, Width - padding * 2) / columns);
            int left = padding + (int)(column * w), top = row * Height / rowCount;
            return Rectangle.FromLTRB(left, top, padding + (int)((column + 1) * w), (row + 1) * Height / rowCount);
        }

        int RowAt(Point point)
        {
            int scroll = Math.Min(_scroll, ScrollLimit), index = 0;
            foreach (int row in Rows())
                if (Slot(index++, scroll).Contains(point)) return row;
            return NoRow;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _dragClick = false;
            if (e.Button != MouseButtons.Left || GripWidth == 0 || e.X < Width - GripWidth) return;
            _dragStartX = PointToScreen(e.Location).X;
            _dragStartWidth = Width;
            _resizing = true;
            _dragClick = true;
            Capture = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_resizing) Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) _resizing = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_resizing)
            {
                ResizeRequested(_dragStartWidth + PointToScreen(e.Location).X - _dragStartX);
                return;
            }
            bool grip = GripWidth > 0 && e.X >= Width - GripWidth;
            int row = grip ? NoRow : RowAt(e.Location);
            Cursor = grip ? Cursors.VSplit : row != NoRow ? Cursors.Hand : Cursors.Default;
            if (row == _hover) return;
            _hover = row;
            Invalidate();
            _tip.SetToolTip(this, row == NoRow ? "" : row < 0 ? GroupHeadings[~row] : Names[row]);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = NoRow;
            _tip.SetToolTip(this, "");
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _dragClick || (GripWidth > 0 && e.X >= Width - GripWidth)) return;
            int row = RowAt(e.Location);
            if (row == NoRow) return;
            if (row < 0)
            {
                string title = GroupHeadings[~row];
                if (!_closedGroups.Add(title)) _closedGroups.Remove(title);
                _scroll = Math.Min(_scroll, ScrollLimit);
                Invalidate();
                return;
            }
            Current = row;
            if (Picked != null) Picked(row);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Vertical && !ShowNames) { var bg = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : Theme.Surface; if (Fill.HasBackdrop(this)) Fill.Bg(this, g, bg); else g.Clear(bg); }
            else
            {
                Fill.Bg(this, g, Vertical ? Theme.Surface : Theme.Bg);
                if (Vertical) Theme.DrawDesktopTint(g, ClientRectangle, 90f);
            }
            Theme.Smooth(g);
            int icon = Vertical ? Theme.S(18) : Theme.S(20);
            int scroll = Math.Min(_scroll, ScrollLimit), index = 0;
            foreach (int i in Rows())
            {
                var r = Slot(index++, scroll);
                if (!r.IntersectsWith(ClientRectangle)) continue;
                if (i < 0)
                {
                    string title = GroupHeadings[~i];
                    bool closed = _closedGroups.Contains(title);
                    // recolhida: só a seta centralizada (o ícone já aparece na categoria logo abaixo)
                    var arrow = ShowNames ? new Rectangle(Theme.S(7), r.Y, Theme.S(21), r.Height) : r;
                    Theme.DrawNavigationSelection(g, Rectangle.Inflate(r, -Theme.S(3), -Theme.S(5)), false, i == _hover);
                    Theme.Glyph(g, closed ? "\uE76C" : "\uE70D", arrow, Theme.AccentText);
                    if (ShowNames)
                        Theme.Text1(g, title, Theme.UiBold, Theme.AccentText,
                            new Rectangle(arrow.Right, r.Y, Math.Max(1, r.Right - arrow.Right - Theme.S(4)), r.Height));
                    continue;
                }
                int bw = Vertical ? Math.Min(Theme.S(30), Math.Max(Theme.S(20), r.Width - Theme.S(10))) : Math.Max(1, Math.Min(Theme.S(32), r.Width - Theme.S(2)));
                int bh = Vertical ? Theme.S(ShowNames ? 32 : 28) : Theme.S(31);
                var box = new RectangleF(ShowNames ? r.X + Theme.S(8) : r.X + (r.Width - bw) / 2f,
                    r.Y + (r.Height - bh) / 2f, ShowNames ? Math.Max(1, r.Width - Theme.S(16)) : bw, bh);
                var iconBox = ShowNames ? new RectangleF(box.X + Theme.S(3), box.Y, bw, box.Height) : box;
                bool selected = i == _current, hovered = i == _hover;
                bool recent = HighlightRecent && i == 0;
                if ((recent || (WorkspaceStyle && !Vertical)) && !selected && !hovered)
                    Theme.FillAndDrawRound(g, Theme.Surface2, Theme.Border, box, Theme.Sf(9));
                else Theme.DrawNavigationSelection(g, box, selected, hovered);
                if (ShowNames && i < Names.Count)
                    TextRenderer.DrawText(g, Names[i], selected ? Theme.UiBold : Theme.Ui,
                        new Rectangle((int)iconBox.Right + Theme.S(2), r.Y, Math.Max(1, r.Right - (int)iconBox.Right - Theme.S(6)), r.Height),
                        selected ? Theme.AccentText : hovered ? Theme.Text : Theme.SubText,
                        TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                if (Icons[i] != null)
                {
                    int isz = Math.Min(icon, Math.Max(1, (int)Math.Min(bw, bh) - Theme.S(4)));
                    EmojiData.Draw(g, Icons[i], new RectangleF(iconBox.X + (iconBox.Width - isz) / 2f, iconBox.Y + (iconBox.Height - isz) / 2f, isz, isz));
                }
                else
                    Theme.Glyph(g, WorkspaceStyle && AllCategoriesFirst && i == 0 ? "\uE80A" : Theme.GClock, Rectangle.Round(iconBox), i == _current || recent ? Theme.AccentText : Theme.SubText, Theme.IconSmall);
            }
            if (ScrollLimit > 0) Theme.Scrollbar(g, new Size(Width - GripWidth, Height), Height + ScrollLimit, Math.Min(_scroll, ScrollLimit), false, false);
            if (GripWidth > 0)
            {
                int x = Width - GripWidth / 2;
                g.DrawLine(Theme.PenOf(Theme.Border), x, Height / 2 - Theme.S(12), x, Height / 2 + Theme.S(12));
            }
            if (DrawEdge)
            {
                if (Vertical) g.DrawLine(Theme.PenOf(Theme.Border), Width - 1, 0, Width - 1, Height);
                else g.DrawLine(Theme.PenOf(Theme.Border), 0, Height - 1, Width, Height - 1);
            }
        }
    }

    /// <summary>Pop-up com todas as variações (tons de pele) de um emoji.</summary>
    internal class VariantPicker : Form
    {
        public EmojiEntry Result;
        readonly EmojiGrid _grid = new EmojiGrid();

        public VariantPicker(EmojiEntry e)
        {
            var b = e.Parent ?? e;
            var list = new List<EmojiEntry> { b };
            list.AddRange(b.Skins ?? new List<EmojiEntry>());
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Border;
            Padding = new Padding(1);
            int cols = list.Count <= 6 ? list.Count : 6;
            int rows = (list.Count + cols - 1) / cols;
            ClientSize = new Size(cols * Theme.S(40) + Theme.S(16) + Theme.S(6) + 2, rows * Theme.S(40) + Theme.S(16) + 2);
            _grid.ShowHeaders = false;
            _grid.Dock = DockStyle.Fill;
            Controls.Add(_grid);
            _grid.SetSections(new List<EmojiSection> { new EmojiSection { Items = list } });
            _grid.Chosen += x => { Result = x; DialogResult = DialogResult.OK; Close(); };
            Deactivate += (s, ev) => { if (Visible) Close(); };
            KeyPreview = true;
            KeyDown += (s, ev) =>
            {
                if (ev.KeyCode == Keys.Escape) Close();
                else if (ev.KeyCode == Keys.Left) _grid.Step(-1, 0);
                else if (ev.KeyCode == Keys.Right) _grid.Step(1, 0);
                else if (ev.KeyCode == Keys.Up) _grid.Step(0, -1);
                else if (ev.KeyCode == Keys.Down) _grid.Step(0, 1);
                else if (ev.KeyCode == Keys.Enter) _grid.ChooseSelected();
            };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= Native.CS_DROPSHADOW; cp.ExStyle |= Native.WS_EX_TOOLWINDOW; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.ApplyFrame(Handle, Theme.IsDark, true); }
    }
}
