using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

namespace ClclModerno
{
    internal enum ClipKind : byte { Text = 0, Image = 1, Files = 2 }

    internal class ClipItem
    {
        public ClipKind Kind;
        public string Text = "";          // texto, ou caminhos separados por \n
        public byte[] ImagePng;           // só para imagens
        public int ImageW, ImageH;
        public DateTime Time = DateTime.Now;
        public bool Pinned;
        public string Source = "";        // título da janela de origem

        static readonly Lazy<int> LongestEmoji = new Lazy<int>(() =>
        {
            EmojiData.Load();
            return EmojiData.ByChar.Keys.Max(key => key.Length);
        });

        static readonly Lazy<HashSet<string>> PickerSymbols = new Lazy<HashSet<string>>(() =>
            new HashSet<string>(SymbolData.Sections.SelectMany(section => section.Items).Select(item => item.Char)));

        string _classifiedText;
        bool _emojiOrSymbol;
        public bool IsEmojiOrSymbol
        {
            get
            {
                if (Kind != ClipKind.Text || string.IsNullOrWhiteSpace(Text)) return false;
                if (_classifiedText != Text)
                {
                    _classifiedText = Text;
                    _emojiOrSymbol = IsPickerText(Text.Trim());
                }
                return _emojiOrSymbol;
            }
        }

        static bool IsPickerText(string text)
        {
            if (PickerSymbols.Value.Contains(text)) return true;
            if (char.IsLetter(text[0]) || (text[0] < 128 && text.Length == 1)) return false;
            if (text[0] < 128 && text.IndexOf('\uFE0F') < 0 && text.IndexOf('\u20E3') < 0) return false;

            int longest = LongestEmoji.Value;
            for (int offset = 0; offset < text.Length;)
            {
                if (char.IsWhiteSpace(text[offset])) { offset++; continue; }
                int length = Math.Min(longest, text.Length - offset);
                while (length > 0 && !EmojiData.ByChar.ContainsKey(text.Substring(offset, length))) length--;
                if (length == 0) return false;
                offset += length;
            }
            return true;
        }

        /// <summary>Miniatura quadrada pronta (PNG pequeno). Gravada em disco junto da imagem.</summary>
        public volatile byte[] ThumbPng;

        private Image _thumb;
        private int _thumbQueued;

        internal bool TryQueueThumbnail()
        {
            return Kind == ClipKind.Image && ImagePng != null && ThumbPng == null &&
                System.Threading.Interlocked.CompareExchange(ref _thumbQueued, 1, 0) == 0;
        }

        /// <summary>
        /// Miniatura para as listas. Nunca decodifica o PNG original na thread da interface:
        /// usa a miniatura pronta ou agenda a geração em segundo plano (e devolve null por enquanto).
        /// </summary>
        public Image Thumb(int size)
        {
            if (Kind != ClipKind.Image) return null;
            if (_thumb != null && _thumb.Height == size) return _thumb;
            var png = ThumbPng;
            if (png == null || png.Length == 0)
            {
                ThumbQueue.Request(this);
                return null;
            }
            try
            {
                using (var stream = new MemoryStream(png, false))
                using (var src = Image.FromStream(stream))
                {
                    var b = new Bitmap(size, size);
                    try
                    {
                        using (var g = Graphics.FromImage(b))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                            g.DrawImage(src, new Rectangle(0, 0, size, size));
                        }
                    }
                    catch { b.Dispose(); throw; }
                    if (_thumb != null) _thumb.Dispose();
                    _thumb = b;
                }
            }
            catch { }
            return _thumb;
        }

        public Image FullImage()
        {
            return ImagePreview.DecodeFull(ImagePng);
        }

        string _previewCache;
        int _lineCount = -1;
        string _searchCache;
        string _searchCacheText, _searchCacheSource, _searchCacheLanguage;
        ClipKind _searchCacheKind;
        bool _searchCacheSensitive;

        public int LineCount
        {
            get
            {
                if (_lineCount >= 0) return _lineCount;
                var t = Text;
                if (string.IsNullOrEmpty(t)) return _lineCount = 1;
                int n = 1;
                for (int i = 0; i < t.Length; i++) if (t[i] == '\n') n++;
                return _lineCount = n;
            }
        }

        public string SearchText
        {
            get
            {
                if (_searchCache != null && _searchCacheText == Text && _searchCacheSource == Source &&
                    _searchCacheKind == Kind && _searchCacheSensitive == Sensitive && _searchCacheLanguage == I18n.ActiveLang)
                    return _searchCache;
                _searchCacheText = Text;
                _searchCacheSource = Source;
                _searchCacheKind = Kind;
                _searchCacheSensitive = Sensitive;
                _searchCacheLanguage = I18n.ActiveLang;
                string text = Kind == ClipKind.Image || Sensitive ? "" : (Text ?? "");
                if (text.Length > 8192) text = text.Substring(0, char.IsHighSurrogate(text[8191]) ? 8191 : 8192);
                string raw = text + " " + (Source ?? "") + " " + Type.Label;
                _searchCache = EmojiData.Normalize(raw.Length > 8192 ? raw.Substring(0, char.IsHighSurrogate(raw[8191]) ? 8191 : 8192) : raw);
                return _searchCache;
            }
        }

        public string Preview
        {
            get
            {
                if (Sensitive && !Reveal) return new string('•', Math.Min(12, Math.Max(6, (Text ?? "").Length))) + "   " + I18n.T("Conteúdo oculto");
                if (_previewCache != null) return _previewCache;
                if (Kind == ClipKind.Image) return _previewCache = I18n.T("Imagem") + " " + ImageW + " × " + ImageH;
                if (Kind == ClipKind.Files)
                {
                    var parts = (Text ?? "").Split('\n');
                    return _previewCache = parts.Length == 1 ? Path.GetFileName(parts[0]) : I18n.F("{0} arquivos:", parts.Length) + " " + string.Join(", ", parts.Take(3).Select(Path.GetFileName));
                }
                var src = Text ?? "";
                int take = Math.Min(src.Length, 400);
                var t = src.Substring(0, take).Replace("\r", "").Replace('\t', ' ').Trim();
                var nl = t.IndexOf('\n');
                if (nl >= 0) t = t.Substring(0, nl).TrimEnd() + "  …";
                else if (src.Length > take) t = t + "  …";
                return _previewCache = (t.Length > 300 ? t.Substring(0, 300) : t);
            }
        }

        public bool Sensitive;        // senha/token/código: some sozinho e não é gravado em disco
        public DateTime Expires;
        public bool Reveal;           // usuário pediu para mostrar

        bool? _hasLocalDir;
        public bool HasLocalDir
        {
            get
            {
                if (_hasLocalDir.HasValue) return _hasLocalDir.Value;
                if (Kind != ClipKind.Files) return (_hasLocalDir = false).Value;
                var paths = (Text ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                bool found = false;
                for (int i = 0; i < paths.Length; i++)
                {
                    if (!ClipTypes.IsNetworkPath(paths[i]))
                    {
                        try { if (Directory.Exists(paths[i])) { found = true; break; } } catch { }
                    }
                }
                _hasLocalDir = found;
                return found;
            }
        }

        public void SetText(string t) { Text = t; _key = null; _type = null; _previewCache = null; _lineCount = -1; _searchCache = null; _hasLocalDir = null; Time = DateTime.Now; }

        internal static ClipItem DerivedText(string text, IEnumerable<ClipItem> sources)
        {
            var result = new ClipItem { Text = text };
            foreach (var source in sources)
                if (source.Sensitive && (!result.Sensitive || source.Expires < result.Expires))
                    result.ProtectUntil(source.Expires);
            return result;
        }

        internal bool CanCopy(DateTime now) { return !Sensitive || Expires > now; }

        internal void ProtectUntil(DateTime expiry)
        {
            Sensitive = true;
            Reveal = Pinned = false;
            Expires = expiry;
            _type = null;
            _searchCache = _previewCache = null;
        }

        private ClipType _type;
        private string _typeLang;
        public ClipType Type
        {
            get
            {
                if (_type == null || _typeLang != I18n.ActiveLang) { _typeLang = I18n.ActiveLang; _type = ClipTypes.Of(this); }
                return _type;
            }
        }

        private string _key;
        /// <summary>Chave usada para detectar itens iguais (ignora diferenças invisíveis).</summary>
        public string Key
        {
            get
            {
                if (_key != null) return _key;
                if (Kind == ClipKind.Image) _key = ImageKey(ImagePng);
                else if (Kind == ClipKind.Files) _key = "2:" + string.Join("\n", (Text ?? "").Split('\n').Select(f => f.Trim().TrimEnd('\\').ToLowerInvariant()).OrderBy(f => f));
                else _key = TextKey(Text);
                return _key;
            }
        }

        public static string TextKey(string text)
        {
            var t = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = t.Split('\n').Select(l => l.TrimEnd(' ', '\t', '\u00A0'));
            return "0:" + string.Join("\n", lines).Trim('\n', ' ', '\t', '\u00A0', '\uFEFF');
        }

        /// <summary>Hash rápido da imagem (tamanho + SHA-256 dos bytes PNG, compatível com FIPS, sem decodificar bitmap na UI).</summary>
        public static string ImageKey(byte[] png)
        {
            var data = png ?? new byte[0];
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return "I:" + data.Length + ":" + Convert.ToBase64String(sha.ComputeHash(data));
        }
    }

    /// <summary>Resultado injetado na busca do histórico: emoji ou símbolo que casa com o termo.</summary>
    internal class EmojiResult : ClipItem
    {
        public EmojiEntry Entry;
        public bool IsSymbol;
    }

    internal class Template
    {
        public string Name = "";
        public string Text = "";
        public string Folder = ""; // caminho "Pasta/Subpasta"; "" = raiz
        public string Abbrev = "";  // abreviação que expande sozinha (ex.: ;ass)
        public int HotMods, HotKey;  // atalho global próprio (0 = nenhum)

        string _searchCache, _cacheName, _cacheText, _cacheFolder, _cacheAbbrev;
        public string SearchText
        {
            get
            {
                if (_searchCache != null && _cacheName == Name && _cacheText == Text && _cacheFolder == Folder && _cacheAbbrev == Abbrev)
                    return _searchCache;
                _cacheName = Name; _cacheText = Text; _cacheFolder = Folder; _cacheAbbrev = Abbrev;
                string raw = (Name ?? "") + " " + (Text ?? "") + " " + (Folder ?? "") + " " + (Abbrev ?? "");
                _searchCache = EmojiData.Normalize(raw.Length > 4096 ? raw.Substring(0, char.IsHighSurrogate(raw[4095]) ? 4095 : 4096) : raw);
                return _searchCache;
            }
        }
    }

    internal class Settings
    {
        internal Settings Copy() { return (Settings)MemberwiseClone(); }
        public int HotkeyMods = Native.MOD_ALT;
        public int HotkeyKey = 0x43; // C
        public int MaxItems = 60;
        public bool AutoPaste = true;
        public bool SaveImages = true;
        public bool StartWithWindows = false;
        public bool Paused = false;
        public long PausedUntil;          // fim da pausa temporizada (ticks UTC); 0 = até retomar
        public bool FirstRun = true;
        public int LastTab = 0;
        public string RecentEmojis = "";
        public string FavEmojis = "";
        public string RecentSymbols = "";
        public int ThemeMode = (int)ClclModerno.ThemeMode.Dark;      // 0 automático, 1 claro, 2 escuro
        public string Language = "auto"; // auto, pt, en, es
        public int AccentChoice = 1;
        public int CustomAccent = unchecked((int)0xFF06B6D4); // cor RGB personalizada
        public int SkinTone = 0;       // 0 padrão (amarelo), 1..5
        public bool ShowPreview = true;
        public string IgnoreApps = "KeePass;KeePassXC;1Password;Bitwarden";
        public int MaxAgeDays = 0;     // 0 = nunca apagar
        public int PopupPos = 2;       // 0 mouse, 1 cursor de texto, 2 centro da tela, 3 onde deixei
        public string LastFolder = "";
        public bool CleanLinks = true;
        public int PlainMods = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
        public int PlainKey = 0x56; // V
        public int PopupW = 0, PopupH = 0; // tamanho da janela (0 = padrão)
        public bool PopupMaximized = false;
        public int PreviewW = 0;
        public int SidebarW = 0;
        public bool Abbreviations = true;
        public bool QuickMenu = true;          // o atalho abre o menu compacto (como no CLCL)
        public int MenuItems = 20;            // quantidade máxima de itens acessíveis no Alt+C (1..50)
        public int MenuVisibleItems = 10;     // itens visíveis na tela inicial do Alt+C (10 ou 20)
        public Point? MenuPosition;
        public int MenuFontPx = 0, MenuWidthPx = 0, MenuHeightPx = 0; // menu compacto em pixels (0 = automático)
        public int FullMods = Native.MOD_ALT | Native.MOD_SHIFT, FullKey = 0x43; // janela completa: Alt+Shift+C
        public bool WinCHotkey = false; // atalho extra Win+C (desligado por padrão para não conflitar no Windows 11)
        public bool WinPrtScnSaved = false; public int WinPrtScnPrev = -1;     // fechar a janela ao clicar fora / ao escolher um item
        public bool AlwaysOnTop = false;
        public bool AutoUpdate;
        public int Acrylic = 0;        // 0 desligado, 2 acrílico, 3 vidro líquido (1 = antigo vidro suave, lido como 2)
        public int ThemePreset = Theme.DefaultPreset;
        /// <summary>Tema escuro para onde a lua da lateral volta depois do modo claro.</summary>
        public int DarkPreset = Theme.DefaultPreset;
        /// <summary>Tipos da lateral do histórico: ordem escolhida e ocultos com "-" (vazio = ordem alfabética, todos visíveis).</summary>
        public string SideTypes = "";
        public int TextSize = 1;       // 0 pequeno, 1 normal, 2 grande
        public bool Compact = true;
        public bool Animations = true;
        public int SnipMods = 0, SnipKey = 0x2C; // Print Screen
        public bool SnipAutoSave = false;
        public int PrevMods = Native.MOD_ALT | Native.MOD_SHIFT;
        public int PrevKey = 0x56; // V
        public bool ProtectSecrets = true;
        public int SecretMinutes = 5;
        public string SyncFolder = "";
        internal string SyncPassword = "";
        public long SyncStamp = 0;
        public int JoinSep = 0; // 0 quebra de linha, 1 linha em branco, 2 espaço, 3 vírgula, 4 ponto e vírgula // largura do painel lateral (0 = automática)
        public int SettingsW = 0, SettingsH = 0;
        public bool SettingsMaximized = false;
        public bool PopupMoved;
        public int PopupX = int.MinValue, PopupY = int.MinValue; // última posição onde o usuário deixou
        public string CaptureFolder = "";

        public string HotkeyText { get { return HotkeyToText(HotkeyMods, HotkeyKey); } }

        public static string HotkeyToText(int mods, int key)
        {
            var parts = new List<string>();
            if ((mods & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mods & Native.MOD_ALT) != 0) parts.Add("Alt");
            if ((mods & Native.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((mods & Native.MOD_WIN) != 0) parts.Add("Win");
            var k = (System.Windows.Forms.Keys)key;
            string ks = k.ToString();
            if (k >= System.Windows.Forms.Keys.D0 && k <= System.Windows.Forms.Keys.D9) ks = ks.Substring(1);
            if (k == System.Windows.Forms.Keys.Oemtilde) ks = "'";
            if (k == System.Windows.Forms.Keys.OemPeriod) ks = ".";
            if (k == System.Windows.Forms.Keys.Oemcomma) ks = ",";
            if (k == System.Windows.Forms.Keys.OemSemicolon) ks = "Ç";
            if (k == System.Windows.Forms.Keys.PrintScreen) ks = "Print Screen";
            if (key == 0) return I18n.T("(nenhum)");
            parts.Add(ks);
            return string.Join("+", parts);
        }
    }

    internal class Store
    {
        public readonly string Dir;
        public List<ClipItem> History = new List<ClipItem>();
        public List<Template> Templates = new List<Template>();
        public List<string> Folders = new List<string>();
        public Settings Settings = new Settings();
        public bool HistoryReadFailed { get; private set; }
        /// <summary>Quando o histórico não pôde ser lido: onde o arquivo original foi guardado.</summary>
        public string HistoryQuarantine { get; private set; }

        public static bool IsPortable { get; private set; }

        public static string ResolveDefaultDir(string exeDir, out bool portable)
        {
            if (!string.IsNullOrEmpty(exeDir) &&
                (File.Exists(Path.Combine(exeDir, "portable.flag")) || File.Exists(Path.Combine(exeDir, "Clipora.portable"))))
            {
                portable = true;
                return Path.Combine(exeDir, "Dados");
            }
            portable = false;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipora");
        }

        public Store(string dir = null)
        {
            if (dir != null)
            {
                Dir = dir;
            }
            else
            {
                bool p;
                string exeDir = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
                Dir = ResolveDefaultDir(exeDir, out p);
                IsPortable = p;
                if (!p) MigrateFromOldName();
            }
            Directory.CreateDirectory(Dir);
        }

        string P(string f) { return Path.Combine(Dir, f); }

        /// <summary>O programa se chamava "CLCL Moderno": traz histórico, modelos e configurações da pasta antiga.</summary>
        void MigrateFromOldName()
        {
            try
            {
                var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CLCL Moderno");
                if (Directory.Exists(Dir) || !Directory.Exists(old)) return;
                Directory.CreateDirectory(Dir);
                foreach (var f in Directory.GetFiles(old)) File.Copy(f, Path.Combine(Dir, Path.GetFileName(f)), false);
            }
            catch (Exception ex) { CrashLog.Write("Migração da pasta antiga", ex); }
        }

        public void Load()
        {
            try { LoadSettings(); } catch (Exception ex) { _configBlocked = true; CrashLog.Write("LoadSettings", ex); }
            try { LoadHistory(); }
            catch (HistoryImageReadException ex)
            {
                CrashLog.Write("LoadHistory (imagens)", ex);
                History.Clear();
                HistoryReadFailed = true;
            }
            catch (Exception ex)
            {
                CrashLog.Write("LoadHistory", ex);
                History.Clear();
                // guarda o arquivo com outro nome (nada é apagado) e começa um histórico novo, que volta a ser salvo
                try
                {
                    var bad = P("historico-danificado-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".dat");
                    File.Move(P("historico.dat"), bad);
                    HistoryQuarantine = bad;
                }
                catch (Exception moveError) { HistoryReadFailed = true; CrashLog.Write("Quarentena do histórico", moveError); } // não deu para renomear: não sobrescreve o original
            }
            // o limite escolhido se perdeu junto com o arquivo: não reduz o histórico que já existe
            if (_limitsUnknown) Settings.MaxItems = Math.Max(Settings.MaxItems, History.Count(h => !h.Pinned));
            try { RemoveDuplicates(); } catch (Exception ex) { CrashLog.Write("RemoveDuplicates", ex); }
            _syncConflict = File.Exists(SyncPendingFile);
            try
            {
                LoadTemplates();
                // Reconstruct the last local XML before edits. A timestamp alone cannot authorize replacement.
                if (SyncFile != null && !_syncConflict && File.Exists(P("modelos.dat")))
                {
                    _syncRevision = SyncHash(SyncBytes(Folders, Templates));
                    _checkFirstPull = true;
                }
            }
            catch (Exception ex) { _templatesBlocked = true; CrashLog.Write("LoadTemplates", ex); }
            if (!File.Exists(P("modelos.dat")) && Templates.Count == 0)
            {
                EnsureFolder("Exemplos");
                Templates.Add(new Template { Name = "Data de hoje", Text = "{data}", Folder = "Exemplos" });
                Templates.Add(new Template { Name = "Assinatura", Text = "Atenciosamente,\r\nSeu nome", Folder = "Exemplos" });
            }
        }

        // ---------- Configurações (INI simples) ----------
        const int MaxConfigBytes = 2 * 1024 * 1024;

        void LoadSettings()
        {
            if (!File.Exists(P("config.ini"))) return;
            var s = Settings;
            bool layoutSaved = false, menuScaleSaved = false, redesignSaved = false, themes4Saved = false, menuVisibleSaved = false;
            string ini = Encoding.UTF8.GetString(Unprotect(ReadBounded(P("config.ini"), MaxConfigBytes + 4096))).TrimStart('\uFEFF');
            bool known = false;
            foreach (var line in ini.Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                int iv; int.TryParse(v, out iv);
                switch (k)
                {
                    case "Themes4": themes4Saved = v == "1"; break;
                    case "Redesign5": redesignSaved = v == "1"; break;
                    case "MenuScale2026": menuScaleSaved = v == "1"; break;
                    case "MintLayout": layoutSaved = v == "1"; break;
                    case "HotkeyMods": s.HotkeyMods = iv; break;
                    case "HotkeyKey": if (iv > 0) s.HotkeyKey = iv; break;
                    case "MaxItems": if (iv >= 5) s.MaxItems = iv; break;
                    case "AutoPaste": s.AutoPaste = v == "1"; break;
                    case "SaveImages": s.SaveImages = v == "1"; break;
                    case "StartWithWindows": s.StartWithWindows = v == "1"; break;
                    case "Paused": s.Paused = v == "1"; break;
                    case "PausedUntil": long pu; if (long.TryParse(v, out pu) && pu > 0 && pu <= DateTime.MaxValue.Ticks) s.PausedUntil = pu; break;
                    case "FirstRun": s.FirstRun = v == "1"; break;
                    case "LastTab": s.LastTab = Math.Max(0, Math.Min(3, iv)); break;
                    case "RecentEmojis": s.RecentEmojis = v; break;
                    case "FavEmojis": s.FavEmojis = v; break;
                    case "RecentSymbols": s.RecentSymbols = v; break;
                    case "ThemeMode": s.ThemeMode = Math.Max(0, Math.Min(2, iv)); break;
                    case "Language": if (v.Length > 0) s.Language = v; break;
                    case "AccentChoice": s.AccentChoice = Math.Max(0, Math.Min(7, iv)); break;
                    case "CustomAccent": if (iv != 0) s.CustomAccent = iv; break;
                    case "SkinTone": s.SkinTone = Math.Max(0, Math.Min(5, iv)); break;
                    case "ShowPreview": s.ShowPreview = v == "1"; break;
                    case "IgnoreApps": s.IgnoreApps = v; break;
                    case "MaxAgeDays": s.MaxAgeDays = Math.Max(0, iv); break;
                    case "PopupPos": s.PopupPos = Math.Max(0, Math.Min(3, iv)); break;
                    case "PopupMoved": s.PopupMoved = v == "1"; break;
                    case "PopupX": if (v.Length > 0) s.PopupX = iv; break;
                    case "PopupY": if (v.Length > 0) s.PopupY = iv; break;
                    case "LastFolder": s.LastFolder = v; break;
                    case "CleanLinks": s.CleanLinks = v == "1"; break;
                    case "PlainMods": s.PlainMods = iv; break;
                    case "PlainKey": s.PlainKey = iv; break;
                    case "PopupW": s.PopupW = Math.Max(0, iv); break;
                    case "PopupMaximized": s.PopupMaximized = v == "1"; break;
                    case "PreviewW": s.PreviewW = Math.Max(0, iv); break;
                    case "SidebarW": s.SidebarW = Math.Max(0, iv); break;
                    case "JoinSep": s.JoinSep = Math.Max(0, Math.Min(4, iv)); break;
                    case "Abbreviations": s.Abbreviations = v == "1"; break;
                    case "QuickMenu": s.QuickMenu = v == "1"; break;
                    case "MenuFontPx": s.MenuFontPx = Math.Max(0, Math.Min(64, iv)); break;
                    case "MenuWidthPx": s.MenuWidthPx = Math.Max(0, Math.Min(4000, iv)); break;
                    case "MenuPosition":
                        var coordinates = v.Split(',');
                        int mx, my;
                        if (coordinates.Length == 2 && int.TryParse(coordinates[0], out mx) && int.TryParse(coordinates[1], out my))
                            s.MenuPosition = new Point(mx, my);
                        break;
                    case "MenuHeightPx": s.MenuHeightPx = Math.Max(0, Math.Min(4000, iv)); break;
                    case "MenuItems": s.MenuItems = Math.Max(1, Math.Min(50, iv)); break;
                    case "MenuVisibleItems": menuVisibleSaved = true; s.MenuVisibleItems = iv >= 20 ? 20 : 10; break;
                    case "FullMods": s.FullMods = iv; break;
                    case "FullKey": s.FullKey = iv; break;
                    case "WinCHotkey": s.WinCHotkey = v == "1"; break;
                    case "WinPrtScnSaved": s.WinPrtScnSaved = v == "1"; break;
                    case "WinPrtScnPrev": s.WinPrtScnPrev = iv; break;
                    case "AlwaysOnTop": s.AlwaysOnTop = v == "1"; break;
                    case "AutoUpdate": s.AutoUpdate = v == "1"; break;
                    case "Acrylic": s.Acrylic = iv == 1 ? 2 : Math.Max(0, Math.Min(3, iv)); break; // "Vidro suave" saiu: vira Acrílico
                    case "ThemePreset": s.ThemePreset = Theme.NormalizePreset(iv); break;
                    case "DarkPreset": s.DarkPreset = Theme.NormalizePreset(iv); break;
                    case "SideTypes": s.SideTypes = v ?? ""; break;
                    case "TextSize": s.TextSize = Math.Max(0, Math.Min(2, iv)); break;
                    case "Compact": s.Compact = v == "1"; break;
                    case "Animations": s.Animations = v == "1"; break;
                    case "SnipMods": s.SnipMods = iv; break;
                    case "SnipKey": s.SnipKey = iv; break;
                    case "SnipAutoSave": s.SnipAutoSave = v == "1"; break;
                    case "PrevMods": s.PrevMods = iv; break;
                    case "PrevKey": s.PrevKey = iv; break;
                    case "ProtectSecrets": s.ProtectSecrets = v == "1"; break;
                    case "SecretMinutes": s.SecretMinutes = Math.Max(1, iv); break;
                    case "LocalSyncKey": s.SyncPassword = Encoding.UTF8.GetString(Convert.FromBase64String(v)); break;
                    case "SyncFolder": s.SyncFolder = SafeLocalDir(v); break;
                    case "SyncStamp": long ls; if (long.TryParse(v, out ls)) s.SyncStamp = ls; break;
                    case "SettingsW": s.SettingsW = Math.Max(0, iv); break;
                    case "SettingsH": s.SettingsH = Math.Max(0, iv); break;
                    case "SettingsMaximized": s.SettingsMaximized = v == "1"; break;
                    case "PopupH": s.PopupH = Math.Max(0, iv); break;
                    case "CaptureFolder": s.CaptureFolder = SafeLocalDir(v); break;
                    default: continue;
                }
                known = true;
            }
            // nenhuma chave reconhecida (vazio ou lixo): guarda uma cópia, segue com os padrões e volta a salvar
            if (!known) { KeepDamaged("config.ini"); _limitsUnknown = true; return; }
            if (!menuScaleSaved && s.MenuFontPx == 12) s.MenuFontPx = 0;
            if (!layoutSaved) { s.ThemePreset = Theme.DefaultPreset; s.AccentChoice = 1; s.Acrylic = 0; s.ShowPreview = true; s.PreviewW = 0; }
            if (!redesignSaved) { s.ThemePreset = Theme.DefaultPreset; s.AccentChoice = 1; s.Compact = true; s.ShowPreview = true; }
            if (!menuVisibleSaved) s.MenuVisibleItems = s.MenuItems >= 20 ? 20 : 10;
            if (!themes4Saved) s.ThemePreset = Theme.DefaultPreset;
        }

        // Resumo do conteúdo (antes da criptografia, que varia) já gravado nesta sessão.
        volatile byte[] _savedConfig, _savedTemplates, _sentSync;
        long _sentStamp;

        static bool Unchanged(byte[] saved, byte[] hash, string path)
        {
            return saved != null && saved.SequenceEqual(hash) && File.Exists(path);
        }

        public void SaveSettings()
        {
            if (_configBlocked) throw new InvalidDataException("config.ini");
            string local = SettingsText() + "LocalSyncKey=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Settings.SyncPassword ?? "")) + Environment.NewLine;
            var plain = Encoding.UTF8.GetBytes(local);
            var hash = SyncHash(plain);
            if (Unchanged(_savedConfig, hash, P("config.ini"))) return;
            SafeWrite(P("config.ini"), ProtectBounded(plain, MaxConfigBytes + 4096));
            _savedConfig = hash;
        }

        /// <summary>As configurações no formato do config.ini (também usado para saber se algo mudou).</summary>
        public string SettingsText(Settings values = null)
        {
            var s = values ?? Settings;
            var sb = new StringBuilder();
            sb.AppendLine("; Clipora - configurações");
            sb.AppendLine("HotkeyMods=" + s.HotkeyMods);
            sb.AppendLine("HotkeyKey=" + s.HotkeyKey);
            sb.AppendLine("MaxItems=" + s.MaxItems);
            sb.AppendLine("AutoPaste=" + (s.AutoPaste ? 1 : 0));
            sb.AppendLine("SaveImages=" + (s.SaveImages ? 1 : 0));
            sb.AppendLine("StartWithWindows=" + (s.StartWithWindows ? 1 : 0));
            sb.AppendLine("Paused=" + (s.Paused ? 1 : 0));
            sb.AppendLine("PausedUntil=" + s.PausedUntil);
            sb.AppendLine("FirstRun=" + (s.FirstRun ? 1 : 0));
            sb.AppendLine("LastTab=" + s.LastTab);
            sb.AppendLine("RecentEmojis=" + OneLine(s.RecentEmojis));
            sb.AppendLine("FavEmojis=" + OneLine(s.FavEmojis));
            sb.AppendLine("RecentSymbols=" + OneLine(s.RecentSymbols));
            sb.AppendLine("ThemeMode=" + s.ThemeMode);
            sb.AppendLine("Language=" + (string.IsNullOrEmpty(s.Language) ? "auto" : OneLine(s.Language)));
            sb.AppendLine("AccentChoice=" + s.AccentChoice);
            sb.AppendLine("CustomAccent=" + s.CustomAccent);
            sb.AppendLine("SkinTone=" + s.SkinTone);
            sb.AppendLine("ShowPreview=" + (s.ShowPreview ? 1 : 0));
            sb.AppendLine("IgnoreApps=" + (s.IgnoreApps ?? "").Replace("\r", "").Replace("\n", ";"));
            sb.AppendLine("MaxAgeDays=" + s.MaxAgeDays);
            sb.AppendLine("PopupPos=" + s.PopupPos);
            sb.AppendLine("PopupMoved=" + (s.PopupMoved ? 1 : 0));
            if (s.PopupX != int.MinValue) { sb.AppendLine("PopupX=" + s.PopupX); sb.AppendLine("PopupY=" + s.PopupY); }
            sb.AppendLine("LastFolder=" + OneLine(s.LastFolder));
            sb.AppendLine("CleanLinks=" + (s.CleanLinks ? 1 : 0));
            sb.AppendLine("PlainMods=" + s.PlainMods);
            sb.AppendLine("PlainKey=" + s.PlainKey);
            sb.AppendLine("PopupW=" + s.PopupW);
            sb.AppendLine("PopupMaximized=" + (s.PopupMaximized ? 1 : 0));
            sb.AppendLine("PreviewW=" + s.PreviewW);
            sb.AppendLine("SidebarW=" + s.SidebarW);
            sb.AppendLine("JoinSep=" + s.JoinSep);
            sb.AppendLine("Abbreviations=" + (s.Abbreviations ? 1 : 0));
            sb.AppendLine("QuickMenu=" + (s.QuickMenu ? 1 : 0));
            sb.AppendLine("MenuScale2026=1");
            sb.AppendLine("MenuFontPx=" + s.MenuFontPx);
            sb.AppendLine("MenuWidthPx=" + s.MenuWidthPx);
            if (s.MenuPosition.HasValue) sb.AppendLine("MenuPosition=" + s.MenuPosition.Value.X + "," + s.MenuPosition.Value.Y);
            sb.AppendLine("MenuHeightPx=" + s.MenuHeightPx);
            sb.AppendLine("MenuItems=" + s.MenuItems);
            sb.AppendLine("MenuVisibleItems=" + (s.MenuVisibleItems >= 20 ? 20 : 10));
            sb.AppendLine("FullMods=" + s.FullMods);
            sb.AppendLine("FullKey=" + s.FullKey);
            sb.AppendLine("WinCHotkey=" + (s.WinCHotkey ? 1 : 0));
            sb.AppendLine("WinPrtScnSaved=" + (s.WinPrtScnSaved ? 1 : 0));
            sb.AppendLine("WinPrtScnPrev=" + s.WinPrtScnPrev);
            sb.AppendLine("AlwaysOnTop=" + (s.AlwaysOnTop ? 1 : 0));
            sb.AppendLine("AutoUpdate=" + (s.AutoUpdate ? 1 : 0));
            sb.AppendLine("Acrylic=" + s.Acrylic);
            sb.AppendLine("MintLayout=1");
            sb.AppendLine("Redesign5=1");
            sb.AppendLine("Themes4=1");
            sb.AppendLine("ThemePreset=" + s.ThemePreset);
            sb.AppendLine("DarkPreset=" + s.DarkPreset);
            sb.AppendLine("SideTypes=" + OneLine(s.SideTypes));
            sb.AppendLine("TextSize=" + s.TextSize);
            sb.AppendLine("Compact=" + (s.Compact ? 1 : 0));
            sb.AppendLine("Animations=" + (s.Animations ? 1 : 0));
            sb.AppendLine("SnipMods=" + s.SnipMods);
            sb.AppendLine("SnipKey=" + s.SnipKey);
            sb.AppendLine("SnipAutoSave=" + (s.SnipAutoSave ? 1 : 0));
            sb.AppendLine("PrevMods=" + s.PrevMods);
            sb.AppendLine("PrevKey=" + s.PrevKey);
            sb.AppendLine("ProtectSecrets=" + (s.ProtectSecrets ? 1 : 0));
            sb.AppendLine("SecretMinutes=" + s.SecretMinutes);
            sb.AppendLine("SyncFolder=" + OneLine(s.SyncFolder));
            sb.AppendLine("SyncStamp=" + s.SyncStamp);
            sb.AppendLine("SettingsW=" + s.SettingsW);
            sb.AppendLine("SettingsH=" + s.SettingsH);
            sb.AppendLine("SettingsMaximized=" + (s.SettingsMaximized ? 1 : 0));
            sb.AppendLine("PopupH=" + s.PopupH);
            sb.AppendLine("CaptureFolder=" + OneLine(s.CaptureFolder));
            return sb.ToString();
        }

        // ---------- Histórico (binário) ----------
        bool _legacyHistoryLoaded;

        const int MaxHistoryFile = 128 * 1024 * 1024;
        const int MaxHistoryImageFile = 64 * 1024 * 1024;

        sealed class HistorySizeException : IOException
        {
            public HistorySizeException() : base("Arquivo excede o limite de leitura.") { }
        }

        internal static byte[] ReadBounded(string path, int limit)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > limit) throw new HistorySizeException();
                using (var reader = new BinaryReader(stream, Encoding.UTF8))
                    return reader.ReadBytes((int)stream.Length);
            }
        }

        static byte[] ProtectBounded(byte[] data, int limit)
        {
            if (data.Length > limit) throw new IOException("Arquivo excede o limite de gravação.");
            var protectedData = Protect(data);
            if (protectedData.Length > limit) throw new IOException("Arquivo excede o limite de gravação.");
            return protectedData;
        }

        void LoadHistory()
        {
            if (!File.Exists(P("historico.dat"))) return;
            byte[] stored;
            try { stored = ReadBounded(P("historico.dat"), MaxHistoryFile); }
            catch (IOException ex) { throw new HistoryImageReadException(ex); }
            byte[] raw = Unprotect(stored);
            using (var r = new BinaryReader(new MemoryStream(raw), Encoding.UTF8))
            {
                if (r.ReadInt32() != 0x434C434D) throw new InvalidDataException("Formato de histórico inválido.");
                int version = r.ReadInt32();
                if (version != 1 && version != 2) throw new InvalidDataException("Versão de histórico incompatível.");
                int n = r.ReadInt32();
                if (n < 0 || n > (r.BaseStream.Length - r.BaseStream.Position) / 20)
                    throw new InvalidDataException("Contagem de itens inválida.");
                for (int i = 0; i < n; i++)
                {
                    var it = new ClipItem();
                    it.Kind = (ClipKind)r.ReadByte();
                    it.Time = new DateTime(r.ReadInt64());
                    it.Pinned = r.ReadBoolean();
                    it.Text = r.ReadString();
                    it.Source = r.ReadString();
                    if (version == 1)
                    {
                        int len = r.ReadInt32();
                        if (len < 0 || len > r.BaseStream.Length - r.BaseStream.Position - 8)
                            throw new InvalidDataException("Tamanho de imagem inválido.");
                        if (len > 0) it.ImagePng = r.ReadBytes(len);
                    }
                    else
                    {
                        string name = r.ReadString();
                        if (name.Length > 0)
                        {
                            try { it.ImagePng = ReadImageFile(name); }
                            catch (HistorySizeException) { HistoryReadFailed = true; }
                            if (it.ImagePng != null)
                            {
                                RememberImageName(it.ImagePng, name);
                                it.ThumbPng = ReadThumbFile(name);
                            }
                        }
                    }
                    it.ImageW = r.ReadInt32();
                    it.ImageH = r.ReadInt32();
                    if (it.Kind == ClipKind.Image && it.ImagePng == null) continue;
                    History.Add(it);
                }
                _legacyHistoryLoaded = version == 1;
            }
        }

        const int MagicEncrypted = 0x454C434D; // "MCLE"
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CLCL Moderno v1");

        public Action PrepareHistorySave()
        {
            if (HistoryReadFailed) return delegate {};
            var items = History.Where(h => (h.Kind != ClipKind.Image || Settings.SaveImages) && !h.Sensitive)
                .Select(h => new ClipItem { Kind = h.Kind, Time = h.Time, Pinned = h.Pinned, Text = h.Text,
                    Source = h.Source, ImagePng = h.ImagePng, ImageW = h.ImageW, ImageH = h.ImageH, ThumbPng = h.ThumbPng }).ToList();
            return () => WriteHistory(items);
        }

        // O histórico (texto) fica em historico.dat; cada imagem fica num arquivo próprio em "imagens\",
        // gravado uma única vez. Assim cada salvamento regrava só o texto, e não todas as capturas de novo.
        const string ImageDir = "imagens";
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string> _imageNames =
            new System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string>();
        readonly object _historyWriteLock = new object();

        static void RememberImageName(byte[] png, string name)
        {
            string old;
            if (!_imageNames.TryGetValue(png, out old)) try { _imageNames.Add(png, name); } catch (ArgumentException) { }
        }

        static string ImageNameOf(byte[] png)
        {
            string name;
            if (_imageNames.TryGetValue(png, out name)) return name;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var h = sha.ComputeHash(png);
                var sb = new StringBuilder(40);
                for (int i = 0; i < 16; i++) sb.Append(h[i].ToString("x2"));
                name = sb.Append(".img").ToString();
            }
            RememberImageName(png, name);
            return name;
        }

        static bool ValidImageName(string name)
        {
            return name.Length == 36 && name.EndsWith(".img") && name.Substring(0, 32).All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
        }

        sealed class HistoryImageReadException : IOException
        {
            public HistoryImageReadException(Exception cause) : base("Não foi possível ler uma imagem do histórico.", cause) { }
        }

        byte[] ReadImageFile(string name)
        {
            if (!ValidImageName(name)) return null;
            try
            {
                var path = Path.Combine(P(ImageDir), name);
                byte[] raw = ReadBounded(path, MaxHistoryImageFile);
                if (Native.IsWindows && (raw.Length < 4 || BitConverter.ToInt32(raw, 0) != MagicEncrypted))
                    throw new InvalidDataException("Imagem do histórico sem cabeçalho criptografado.");
                return Unprotect(raw);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (HistorySizeException) { throw; }
            catch (InvalidDataException ex) { throw new HistoryImageReadException(ex); }
            catch (IOException ex) { throw new HistoryImageReadException(ex); }
            catch (UnauthorizedAccessException ex) { throw new HistoryImageReadException(ex); }
            catch (System.Security.Cryptography.CryptographicException ex) { throw new HistoryImageReadException(ex); }
        }

        static byte[] Protect(byte[] data)
        {
            if (!Native.IsWindows) return data;
            // Criptografa com a conta do Windows (DPAPI): só o seu usuário consegue ler
            var enc = System.Security.Cryptography.ProtectedData.Protect(data, Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            var outp = new byte[enc.Length + 4];
            Buffer.BlockCopy(BitConverter.GetBytes(MagicEncrypted), 0, outp, 0, 4);
            Buffer.BlockCopy(enc, 0, outp, 4, enc.Length);
            return outp;
        }

        static byte[] Unprotect(byte[] raw)
        {
            if (raw.Length < 4 || BitConverter.ToInt32(raw, 0) != MagicEncrypted) return raw;
            var enc = new byte[raw.Length - 4];
            Buffer.BlockCopy(raw, 4, enc, 0, enc.Length);
            return System.Security.Cryptography.ProtectedData.Unprotect(enc, Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser);
        }

        static string ThumbNameOf(string imageName)
        {
            return ValidImageName(imageName) ? imageName.Substring(0, 32) + ".thm" : null;
        }

        byte[] ReadThumbFile(string imageName)
        {
            string thumb = ThumbNameOf(imageName);
            if (thumb == null) return null;
            try
            {
                var path = Path.Combine(P(ImageDir), thumb);
                if (!File.Exists(path)) return null;
                byte[] raw = ReadBounded(path, 2 * 1024 * 1024);
                if (Native.IsWindows && (raw.Length < 4 || BitConverter.ToInt32(raw, 0) != MagicEncrypted)) return null;
                return Unprotect(raw);
            }
            catch { return null; }
        }

        void WriteHistory(List<ClipItem> items)
        {
            lock (_historyWriteLock)
            {
                var dir = P(ImageDir);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var ms = new MemoryStream())
                {
                    using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
                    {
                        w.Write(0x434C434D); w.Write(2); w.Write(items.Count);
                        foreach (var it in items)
                        {
                            w.Write((byte)it.Kind); w.Write(it.Time.Ticks); w.Write(it.Pinned);
                            w.Write(it.Text ?? ""); w.Write(it.Source ?? "");
                            string name = "";
                            if (it.ImagePng != null && it.ImagePng.Length > 0)
                            {
                                name = ImageNameOf(it.ImagePng);
                                var file = Path.Combine(dir, name);
                                if (!File.Exists(file))
                                {
                                    Directory.CreateDirectory(dir);
                                    SafeWrite(file, ProtectBounded(it.ImagePng, MaxHistoryImageFile)); // só na primeira vez
                                }
                                used.Add(name);
                                string thumbName = ThumbNameOf(name);
                                if (thumbName != null)
                                {
                                    var thumbFile = Path.Combine(dir, thumbName);
                                    if (!File.Exists(thumbFile))
                                    {
                                        if (it.ThumbPng != null && it.ThumbPng.Length > 0)
                                        {
                                            try
                                            {
                                                Directory.CreateDirectory(dir);
                                                SafeWrite(thumbFile, ProtectBounded(it.ThumbPng, 2 * 1024 * 1024));
                                            }
                                            catch { }
                                        }
                                    }
                                    used.Add(thumbName);
                                }
                            }
                            w.Write(name);
                            w.Write(it.ImageW); w.Write(it.ImageH);
                        }
                    }
                    if (_legacyHistoryLoaded)
                    {
                        string backup = P("historico-v1.backup");
                        if (!File.Exists(backup))
                        {
                            byte[] previous = ReadBounded(P("historico.dat"), MaxHistoryFile);
                            if (previous.Length < 4 || BitConverter.ToInt32(previous, 0) != MagicEncrypted)
                                previous = Protect(previous);
                            SafeWrite(backup, previous);
                        }
                    }
                    if (ms.Length > MaxHistoryFile) throw new IOException("Histórico excede o limite de gravação.");
                    SafeWrite(P("historico.dat"), ProtectBounded(ms.ToArray(), MaxHistoryFile));
                    _legacyHistoryLoaded = false;
                }
                // apaga imagens que saíram do histórico (só depois de o histórico novo estar salvo)
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFiles(Dir, "historico-danificado-*.dat").Any())
                    {
                        foreach (var f in Directory.GetFiles(dir, "*.img"))
                            if (!used.Contains(Path.GetFileName(f))) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        foreach (var f in Directory.GetFiles(dir, "*.thm"))
                            if (!used.Contains(Path.GetFileName(f))) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        // imagem nova interrompida não deixa arquivo final para comparar
                        DeleteOrphanTemps(dir, false);
                    }
                    if (!Directory.EnumerateFiles(Dir, "historico-danificado-*.dat").Any()) DeleteOrphanTemps(Dir, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Temporários do SafeWrite deixados quando o processo foi encerrado no meio da gravação.</summary>
        static void DeleteOrphanTemps(string folder, bool keepNewest)
        {
            var limit = DateTime.Now.AddDays(-1);
            foreach (var f in Directory.GetFiles(folder, "*.tmp"))
            {
                var match = System.Text.RegularExpressions.Regex.Match(f, @"\.[0-9a-f]{32}\.tmp$");
                if (!match.Success) continue;
                var target = f.Substring(0, match.Index);
                var written = File.GetLastWriteTime(f);
                // keepNewest: o temporário mais novo que o arquivo bom pode ser a única cópia da última gravação
                if (written < limit && (!keepNewest || File.Exists(target) && written < File.GetLastWriteTime(target)))
                    try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        // ---------- Modelos ----------
        const int MagicTemplates = 0x544C434D; // "MCLT"
        const int MaxTemplatesFile = 32 * 1024 * 1024;

        bool _templatesBlocked, _configBlocked, _limitsUnknown;
        void LoadTemplates()
        {
            var path = P("modelos.dat");
            if (!File.Exists(path)) return;
            byte[] raw = Unprotect(ReadBounded(path, MaxTemplatesFile + 4096));
            using (var r = new BinaryReader(new MemoryStream(raw), Encoding.UTF8))
            {
                int first = r.ReadInt32();
                if (first != MagicTemplates)
                {
                    if (first < 0 || first > 100000) throw new InvalidDataException("Contagem de modelos inválida.");
                    for (int i = 0; i < first; i++) Templates.Add(new Template { Name = r.ReadString(), Text = r.ReadString() });
                    return;
                }
                int ver = r.ReadInt32();
                if (ver < 1 || ver > 3) throw new InvalidDataException("Versão de modelos incompatível.");
                int nf = r.ReadInt32();
                if (nf < 0 || nf > 50000) throw new InvalidDataException("Contagem de pastas inválida.");
                for (int i = 0; i < nf; i++) AddFolder(r.ReadString());
                int n = r.ReadInt32();
                if (n < 0 || n > 100000) throw new InvalidDataException("Contagem de modelos inválida.");
                for (int i = 0; i < n; i++)
                {
                    var t = new Template { Name = r.ReadString(), Text = r.ReadString(), Folder = CleanPath(r.ReadString()) };
                    if (ver >= 3) { t.Abbrev = r.ReadString(); t.HotMods = r.ReadInt32(); t.HotKey = r.ReadInt32(); }
                    AddFolder(t.Folder);
                    Templates.Add(t);
                }
                SortFolders();
            }
        }

        public void SaveTemplates()
        {
            long stamp = PrepareTemplatesSave()();
            if (stamp > 0) Settings.SyncStamp = stamp;
        }

        List<Template> CopyTemplates()
        {
            return Templates.Select(t => new Template
            {
                Name = t.Name ?? "",
                Text = t.Text ?? "",
                Folder = t.Folder ?? "",
                Abbrev = t.Abbrev ?? "",
                HotMods = t.HotMods,
                HotKey = t.HotKey
            }).ToList();
        }

        public Func<long> PrepareTemplatesSave()
        {
            var folders = new List<string>(Folders);
            var templates = CopyTemplates();
            string syncFolder = Settings.SyncFolder;
            var revision = _syncRevision;
            string password = Settings.SyncPassword;
            return () => WriteTemplatesSnapshot(folders, templates, syncFolder, revision, password);
        }

        long WriteTemplatesSnapshot(List<string> folders, List<Template> templates, string syncFolder, byte[] revision, string password)
        {
            var writing = PerfProbe.Start();
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
                {
                    w.Write(MagicTemplates); w.Write(3);
                    w.Write(folders.Count);
                    foreach (var f in folders) w.Write(f);
                    w.Write(templates.Count);
                    foreach (var t in templates)
                    {
                        w.Write(t.Name); w.Write(t.Text); w.Write(t.Folder);
                        w.Write(t.Abbrev); w.Write(t.HotMods); w.Write(t.HotKey);
                    }
                }
                if (_templatesBlocked) throw new InvalidDataException("modelos.dat");
                var plain = ms.ToArray();
                var hash = SyncHash(plain);
                if (!Unchanged(_savedTemplates, hash, P("modelos.dat")))
                {
                    SafeWrite(P("modelos.dat"), ProtectBounded(plain, MaxTemplatesFile + 4096));
                    _savedTemplates = hash;
                }
            }
            if (writing != null) PerfProbe.Record("templates", writing.ElapsedMilliseconds);
            if (string.IsNullOrEmpty(syncFolder)) return 0;
            var syncing = PerfProbe.Start();
            try { return WriteSync(folders, templates, syncFolder, revision, password); }
            catch
            {
                // modelos.dat is durable. Keep it when the next pull sees a conflicting remote version.
                _syncConflict = true;
                File.WriteAllBytes(SyncPendingFile, revision ?? new byte[0]);
                throw;
            }
            finally { if (syncing != null) PerfProbe.Record("sync", syncing.ElapsedMilliseconds); }
        }

        // ---------- Sincronização dos modelos (pasta do OneDrive/Drive) ----------
        public const string SyncFileName = "Clipora-modelos.xml";
        public string SyncFile { get { return string.IsNullOrEmpty(Settings.SyncFolder) ? null : Path.Combine(Settings.SyncFolder, SyncName(Settings.SyncPassword)); } }

        volatile byte[] _syncRevision;
        internal static string SyncName(string password)
        {
            return string.IsNullOrEmpty(password) ? SyncFileName : "Clipora-modelos.enc";
        }

        // Avoid repeating password derivation on every history save.
        sealed class SyncCache
        {
            internal string Password;
            internal byte[] Cipher, Plain;
        }
        volatile SyncCache _syncCache;
        byte[] ReadSync(string path, string password)
        {
            var raw = ReadBounded(path, MaxTemplatesFile + 4096);
            if (string.IsNullOrEmpty(password)) return raw;
            var cache = _syncCache;
            if (cache != null && cache.Password == password && raw.SequenceEqual(cache.Cipher)) return cache.Plain;
            var plain = BackupProtection.Decrypt(raw, password);
            _syncCache = new SyncCache { Password = password, Cipher = raw, Plain = plain };
            return plain;
        }
        volatile bool _syncConflict, _syncMerging, _checkFirstPull;
        string SyncPendingFile { get { return P("modelos.sync-pendente"); } }

        static byte[] SyncHash(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return sha.ComputeHash(data);
        }

        static System.Xml.XmlDocument SyncDocument(byte[] data)
        {
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            using (var input = new MemoryStream(data))
            using (var reader = System.Xml.XmlReader.Create(input, SafeXmlSettings())) doc.Load(reader);
            var root = doc.DocumentElement;
            if (root == null || (root.Name != "clipora" && root.Name != "clcl-moderno")
                || root.ChildNodes.OfType<System.Xml.XmlElement>().Any(e => e.Name != "pasta" && e.Name != "modelo"))
                throw new InvalidDataException("XML de sincronização inválido.");
            return doc;
        }

        static byte[] SyncBytes(List<string> folders, List<Template> templates)
        {
            using (var xml = new MemoryStream())
            {
                BuildTemplatesXml(folders, templates).Save(xml);
                return xml.ToArray();
            }
        }

        long WriteSync(List<string> folders, List<Template> templates, string syncFolder, byte[] revision, string password)
        {
            var f = Path.Combine(syncFolder, SyncName(password));
            Directory.CreateDirectory(syncFolder);
            byte[] output = SyncBytes(folders, templates);
            // Nada mudou desde o último envio desta sessão: não regrava (evita novo upload na nuvem a cada cópia).
            var sent = _sentSync;
            if (!_syncConflict && !_syncMerging && !_checkFirstPull && sent != null && revision != null &&
                sent.SequenceEqual(revision) && sent.SequenceEqual(SyncHash(output)) && File.Exists(f))
            {
                // Só leitura: outro PC pode ter trocado o conteúdo sem mudar a data.
                try { if (sent.SequenceEqual(SyncHash(ReadSync(f, password)))) return _sentStamp; }
                catch (Exception) { } // segue pela gravação normal, que tenta de novo e avisa
            }
            // Recheck on every retry, including in-place edits with an unchanged timestamp.
            if (output.Length > MaxTemplatesFile) throw new InvalidDataException("Sync");
            var payload = output;
            if (!string.IsNullOrEmpty(password))
            {
                var cached = _syncCache;
                if (cached != null && cached.Password == password && cached.Plain.SequenceEqual(output))
                    payload = cached.Cipher;
                else payload = BackupProtection.Encrypt(output, password);
            }
            SafeWrite(f, payload, () =>
            {
                var remote = ReadSync(f, password);
                if (revision != null && revision.SequenceEqual(SyncHash(remote))) return;
                throw new IOException("Os modelos remotos mudaram durante a gravação.");
            });
            _syncCache = payload == output ? null : new SyncCache { Password = password, Plain = output, Cipher = payload };
            _syncRevision = SyncHash(output);
            if (_syncConflict || _syncMerging) File.Delete(SyncPendingFile);
            _syncConflict = _syncMerging = false;
            _sentSync = _syncRevision;
            return _sentStamp = File.GetLastWriteTimeUtc(f).Ticks;
        }

        /// <summary>Se outro PC atualizou o arquivo da pasta de sincronização, carrega os modelos de lá.</summary>
        public bool PullSync()
        {
            var apply = PreparePull()();
            return apply != null && apply(true);
        }

        // Snapshot on the UI thread. The worker only reads the snapshot and files.
        internal Func<Func<bool, bool>> PreparePull()
        {
            var f = SyncFile;
            if (f == null) return () => null;
            var folder = Settings.SyncFolder;
            var password = Settings.SyncPassword;
            var stampBefore = Settings.SyncStamp;
            var baseline = _syncRevision;
            bool first = _checkFirstPull, conflict = _syncConflict, merging = _syncMerging;
            var folders = new List<string>(Folders);
            var templates = CopyTemplates();
            Func<bool> unchanged = () => Settings.SyncFolder == folder && Settings.SyncPassword == password &&
                Settings.SyncStamp == stampBefore && _syncRevision == baseline && _checkFirstPull == first &&
                _syncConflict == conflict && _syncMerging == merging && folders.SequenceEqual(Folders) &&
                templates.Count == Templates.Count && templates.Zip(Templates, (x, y) =>
                    x.Name == (y.Name ?? "") && x.Folder == (y.Folder ?? "") && x.Text == (y.Text ?? "") &&
                    x.Abbrev == (y.Abbrev ?? "") && x.HotMods == y.HotMods && x.HotKey == y.HotKey).All(same => same);
            return () =>
            {
                var pulling = PerfProbe.Start();
                try
                {
                    if (!File.Exists(f))
                    {
                        if (!string.IsNullOrEmpty(password)) return null;
                        var legacy = Path.Combine(folder, "CLCL-Moderno-modelos.xml");
                        if (!File.Exists(legacy)) return null;
                        File.Copy(legacy, f);
                    }
                    long stamp = File.GetLastWriteTimeUtc(f).Ticks;
                    if (!first && !conflict && baseline != null && stamp <= stampBefore) return null;
                    var remote = ReadSync(f, password);
                    var revision = SyncHash(remote);
                    if (!conflict && baseline != null && baseline.SequenceEqual(revision))
                        return accept => {
                            if (accept && unchanged()) { _checkFirstPull = false; Settings.SyncStamp = stamp; }
                            return false;
                        };
                    var doc = SyncDocument(remote);
                    bool import = !conflict || !File.Exists(SyncPendingFile) ||
                        !ReadBounded(SyncPendingFile, 32).SequenceEqual(revision);
                    // Stage encrypted bytes off the UI thread. Only a current pull may promote them.
                    var backup = P("modelos-antes-sync.dat");
                    string staged = null;
                    if (import && (templates.Count != 0 || folders.Count != 0))
                    {
                        staged = backup + "." + Guid.NewGuid().ToString("N") + ".pending";
                        SafeWrite(staged, ProtectBounded(SyncBytes(folders, templates), MaxTemplatesFile + 4096));
                    }
                    return accept =>
                    {
                        try
                        {
                            if (!accept || !unchanged()) return false;
                            if (staged != null)
                            {
                                if (File.Exists(backup)) ReplaceSavedFile(staged, backup);
                                else File.Move(staged, backup);
                                staged = null;
                            }
                        }
                        catch (IOException) { return false; }
                        catch (UnauthorizedAccessException) { return false; }
                        finally
                        {
                            if (staged != null) { try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                        }
                        _checkFirstPull = false;
                        if (!conflict && !merging)
                        {
                            Templates = new List<Template>();
                            Folders = new List<string>();
                        }
                        if (import) LoadTemplatesFromDoc(doc, true);
                        _syncRevision = revision;
                        Settings.SyncStamp = stamp;
                        return true;
                    };
                }
                catch { return null; }
                finally { if (pulling != null) PerfProbe.Record("pull", pulling.ElapsedMilliseconds); }
            };
        }

        internal void RestoreBeforeSync()
        {
            var protectedXml = ReadBounded(P("modelos-antes-sync.dat"), MaxTemplatesFile + 4096);
            if (protectedXml.Length < 4 || BitConverter.ToInt32(protectedXml, 0) != MagicEncrypted) throw new InvalidDataException();
            var doc = SyncDocument(Unprotect(protectedXml));
            LoadTemplatesFromDoc(doc, true);
        }

        /// <summary>Mescla os modelos. O fechamento das configurações agenda a gravação na fila normal.</summary>
        public void StartSync()
        {
            _syncCache = null;
            _syncRevision = null;
            _checkFirstPull = false;
            _syncMerging = true;
            var f = SyncFile;
            if (f == null) return;
            try
            {
                if (!File.Exists(f)) return;
                long stamp = File.GetLastWriteTimeUtc(f).Ticks;
                byte[] remote = ReadSync(f, Settings.SyncPassword);
                LoadTemplatesFromDoc(SyncDocument(remote), true);
                _syncRevision = SyncHash(remote);
                // Não recarregar o mesmo XML enquanto a mesclagem aguarda a fila.
                Settings.SyncStamp = stamp;
            }
            catch (Exception ex) { CrashLog.Write("Sincronização de modelos (importar)", ex); }
        }

        /// <summary>Exporta um arquivo único de backup completo (todas as configurações, temas, atalhos, favoritos, pastas e modelos).</summary>
        public void ExportBackup(string file, string password = null)
        {
            PrepareBackupExport(file, password)();
        }

        internal Action PrepareBackupExport(string file, string password, Settings settings = null)
        {
            var exportSettings = (settings ?? Settings).Copy();
            if (!string.IsNullOrEmpty(exportSettings.SyncPassword)) exportSettings.SyncFolder = "";
            string cfgText = SettingsText(exportSettings);
            string tplText;
            using (var sw = new StringWriter())
            {
                BuildTemplatesXml(Folders, Templates).Save(sw);
                tplText = sw.ToString();
            }

            var doc = new System.Xml.XmlDocument();
            var root = doc.CreateElement("clipora-backup");
            root.SetAttribute("version", "5");
            root.SetAttribute("date", DateTime.Now.ToString("o"));
            doc.AppendChild(root);

            var cfgEl = doc.CreateElement("config");
            cfgEl.InnerText = EmojiData.WellFormed(cfgText);
            root.AppendChild(cfgEl);

            var tplEl = doc.CreateElement("templates");
            tplEl.InnerText = tplText;
            root.AppendChild(tplEl);

            return () =>
            {
                using (var ms = new MemoryStream())
                {
                    doc.Save(ms);
                    var bytes = ms.ToArray();
                    if (!string.IsNullOrEmpty(password)) bytes = BackupProtection.Encrypt(bytes, password);
                    // melhor falhar agora do que gerar um backup que não pode ser restaurado
                    if (bytes.Length > BackupProtection.MaxBytes) throw new IOException("Arquivo excede o limite de gravação.");
                    SafeWrite(file, bytes);
                }
            };
        }

        /// <summary>Caminho de rede em qualquer grafia (\\x, //x, \/x): o Windows aceita todas como UNC.</summary>
        internal const int MinSyncPassword = 12;

        internal static bool IsRemotePath(string path)
        {
            return path != null && path.Length >= 2 && (path[0] == '\\' || path[0] == '/') && (path[1] == '\\' || path[1] == '/');
        }

        /// <summary>Valida um caminho de pasta local (rejeita UNC, caminhos relativos e traversal "..").</summary>
        public static string SafeLocalDir(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string p = path.Trim();
            if (p.Length < 3 || p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal)) return "";
            if (!char.IsLetter(p[0]) || p[1] != ':' || (p[2] != '\\' && p[2] != '/')) return "";
            if (p.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return "";
            var segs = p.Split('\\', '/');
            for (int i = 0; i < segs.Length; i++) if (segs[i] == "..") return "";
            try { return Path.GetFullPath(p); }
            catch { return ""; }
        }

        static System.Xml.XmlReaderSettings SafeXmlSettings()
        {
            return new System.Xml.XmlReaderSettings
            {
                CheckCharacters = false, // texto copiado do Word traz caracteres de controle, gravados como &#xB;
                DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = BackupProtection.MaxBytes // cobre tudo o que é gravado
            };
        }

        /// <summary>Importa um arquivo único de backup completo, restaurando configurações, pastas e modelos com rollback em erro.</summary>
        public int ImportBackup(string file, string password = null)
        {
            return ImportBackup(ReadBackup(file, password));
        }

        internal static System.Xml.XmlDocument ReadBackup(string file, string password)
        {
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            byte[] bytes = ReadBounded(file, BackupProtection.MaxBytes);
            if (BackupProtection.IsEncrypted(bytes)) bytes = BackupProtection.Decrypt(bytes, password);
            using (var stream = new MemoryStream(bytes, false))
            using (var r = System.Xml.XmlReader.Create(stream, SafeXmlSettings())) doc.Load(r);
            if (doc.DocumentElement == null || doc.DocumentElement.Name != "clipora-backup")
                throw new InvalidDataException("Arquivo de backup inválido.");
            var config = doc.SelectSingleNode("/clipora-backup/config");
            if (config != null && Encoding.UTF8.GetByteCount(config.InnerText) > MaxConfigBytes)
                throw new InvalidDataException("Configuração do backup muito grande.");
            return doc;
        }

        // Imported preferences must never choose a new output destination or a local key.
        internal static string RestoredPreferences(string ini)
        {
            var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                "LocalSyncKey", "SyncFolder", "SyncStamp", "CaptureFolder", "SnipAutoSave", "ProtectSecrets",
                "WinPrtScnSaved", "WinPrtScnPrev" // valor do registro deste PC
            };
            var safe = ini.Split('\n').Where(line => !blocked.Contains(line.Split('=')[0].Trim())).ToArray();
            return string.Join("\n", safe) + "\r\nSyncFolder=\r\nCaptureFolder=\r\nSyncStamp=0\r\nSnipAutoSave=0\r\nProtectSecrets=1\r\n";
        }

        internal int ImportBackup(System.Xml.XmlDocument doc)
        {
            var cfgNode = doc.SelectSingleNode("/clipora-backup/config");
            var tplNode = doc.SelectSingleNode("/clipora-backup/templates");

            // Valida e lê os modelos em memória antes de alterar qualquer estado ou disco
            int imported = 0;
            var oldTemplates = Templates;
            var oldFolders = Folders;
            List<Template> newTemplates = null;
            List<string> newFolders = null;
            if (tplNode != null && !string.IsNullOrWhiteSpace(tplNode.InnerText))
            {
                Templates = new List<Template>();
                Folders = new List<string>();
                try
                {
                    imported = ImportTemplatesXml(tplNode.InnerText);
                    newTemplates = Templates;
                    newFolders = Folders;
                }
                finally
                {
                    Templates = oldTemplates;
                    Folders = oldFolders;
                }
            }

            // Restaurar é o caminho de recuperação: guarda o arquivo ilegível e libera a gravação do que o backup traz.
            bool hasConfig = cfgNode != null && !string.IsNullOrWhiteSpace(cfgNode.InnerText);
            if (hasConfig && _configBlocked) KeepDamaged("config.ini");
            if (newTemplates != null && _templatesBlocked) KeepDamaged("modelos.dat");
            if (hasConfig) _configBlocked = false;
            if (newTemplates != null) { _templatesBlocked = false; _savedTemplates = null; }

            if (hasConfig)
            {
                Directory.CreateDirectory(Dir);
                SafeWrite(P("config.ini"), ProtectBounded(Encoding.UTF8.GetBytes(RestoredPreferences(cfgNode.InnerText)), MaxConfigBytes + 4096));
                _savedConfig = null;
                Settings.SyncPassword = "";
                Settings.SyncFolder = Settings.CaptureFolder = "";
                Settings.SnipAutoSave = false;
                Settings.ProtectSecrets = true;
                LoadSettings();
            }

            if (newTemplates != null)
            {
                Templates = newTemplates;
                Folders = newFolders;
                SaveTemplates();
            }
            return imported;
        }

        void KeepDamaged(string name)
        {
            if (File.Exists(P(name)))
                File.Copy(P(name), P(name + ".danificado-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff")));
        }

        // ---------- Pastas ----------
        public static string CleanPath(string path)
        {
            var parts = OneLine(path).Replace('\\', '/').Split('/').Select(x => x.Trim()).Where(x => x.Length > 0);
            return string.Join("/", parts);
        }

        static string OneLine(string value) { return (value ?? "").Replace('\r', ' ').Replace('\n', ' '); }

        public static string Parent(string path)
        {
            int i = path.LastIndexOf('/');
            return i < 0 ? "" : path.Substring(0, i);
        }

        public static string LeafName(string path)
        {
            int i = path.LastIndexOf('/');
            return i < 0 ? path : path.Substring(i + 1);
        }

        static bool IsUnder(string path, string folder)
        {
            return path == folder || path.StartsWith(folder + "/");
        }

        public void EnsureFolder(string path)
        {
            if (AddFolder(path)) SortFolders();
        }

        void SortFolders() { Folders.Sort(StringComparer.CurrentCultureIgnoreCase); }

        bool AddFolder(string path)
        {
            path = CleanPath(path);
            bool added = false;
            while (path.Length > 0)
            {
                if (!Folders.Contains(path)) { Folders.Add(path); added = true; }
                path = Parent(path);
            }
            return added;
        }

        public List<string> ChildFolders(string folder)
        {
            return Folders.Where(f => Parent(f) == folder).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public int CountIn(string folder)
        {
            return Templates.Count(t => IsUnder(t.Folder ?? "", folder));
        }

        public void RenameFolder(string oldPath, string newPath)
        {
            newPath = CleanPath(newPath);
            if (newPath.Length == 0 || oldPath == newPath) return;
            for (int i = 0; i < Folders.Count; i++)
                if (IsUnder(Folders[i], oldPath)) Folders[i] = newPath + Folders[i].Substring(oldPath.Length);
            foreach (var t in Templates)
                if (IsUnder(t.Folder ?? "", oldPath)) t.Folder = newPath + t.Folder.Substring(oldPath.Length);
            Folders = Folders.Distinct().ToList();
            EnsureFolder(newPath);
            Folders.Sort(StringComparer.CurrentCultureIgnoreCase);
        }

        public static bool IsInside(string path, string folder) { return IsUnder(path, folder); }

        /// <summary>Move uma pasta (com tudo dentro) para dentro de outra. Retorna o novo caminho, ou null se inválido.</summary>
        public string MoveFolder(string path, string newParent)
        {
            newParent = CleanPath(newParent);
            if (newParent == Parent(path)) return path;
            if (newParent.Length > 0 && IsUnder(newParent, path)) return null; // não pode entrar em si mesma
            string np = CleanPath(newParent.Length > 0 ? newParent + "/" + LeafName(path) : LeafName(path));
            if (Folders.Contains(np)) return null;
            RenameFolder(path, np);
            Folders.Remove(path);
            return np;
        }

        public void DeleteFolder(string path)
        {
            Folders.RemoveAll(f => IsUnder(f, path));
            Templates.RemoveAll(t => IsUnder(t.Folder ?? "", path));
        }

        // ---------- Exportar / importar modelos ----------
        static System.Xml.XmlDocument BuildTemplatesXml(List<string> folders, List<Template> templates)
        {
            var doc = new System.Xml.XmlDocument();
            var root = doc.CreateElement("clipora");
            root.SetAttribute("versao", "1");
            doc.AppendChild(root);
            foreach (var f in folders) { var e = doc.CreateElement("pasta"); e.SetAttribute("caminho", EmojiData.WellFormed(f)); root.AppendChild(e); }
            foreach (var t in templates)
            {
                var e = doc.CreateElement("modelo");
                e.SetAttribute("nome", EmojiData.WellFormed(t.Name ?? "")); e.SetAttribute("pasta", EmojiData.WellFormed(t.Folder ?? ""));
                if (!string.IsNullOrEmpty(t.Abbrev)) e.SetAttribute("abreviacao", EmojiData.WellFormed(t.Abbrev));
                if (t.HotKey != 0) { e.SetAttribute("atalhoMods", t.HotMods.ToString()); e.SetAttribute("atalhoTecla", t.HotKey.ToString()); }
                e.InnerText = EmojiData.WellFormed(t.Text ?? ""); // meio emoji não cabe em XML e derrubava o backup
                root.AppendChild(e);
            }
            return doc;
        }

        public void ExportTemplates(string file)
        {
            BuildTemplatesXml(Folders, Templates).Save(file);
        }

        public int ImportClclTemplates(string file, out int skipped)
        {
            var data = ClclDat.Read(file);
            skipped = data.Unsupported;
            int added = 0;
            foreach (string folder in data.Folders) AddFolder(folder);
            var known = new HashSet<Tuple<string, string, string>>(Templates.Select(x => Tuple.Create(x.Name, x.Folder, x.Text)));
            foreach (var template in data.Templates)
            {
                template.Folder = CleanPath(template.Folder);
                if (!known.Add(Tuple.Create(template.Name, template.Folder, template.Text))) { skipped++; continue; }
                AddFolder(template.Folder);
                Templates.Add(template);
                added++;
            }
            SortFolders();
            return added;
        }

        internal static void Disarm(IEnumerable<Template> templates)
        {
            foreach (var t in templates) { t.Abbrev = ""; t.HotMods = t.HotKey = 0; }
        }

        public int ImportTemplates(string file)
        {
            byte[] raw = ReadBounded(file, MaxTemplatesFile);
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            using (var ms = new MemoryStream(raw))
            using (var xr = System.Xml.XmlReader.Create(ms, SafeXmlSettings())) doc.Load(xr);
            return LoadTemplatesFromDoc(doc);
        }

        int ImportTemplatesXml(string xml)
        {
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            using (var sr = new StringReader(xml))
            using (var xr = System.Xml.XmlReader.Create(sr, SafeXmlSettings())) doc.Load(xr);
            return LoadTemplatesFromDoc(doc);
        }

        int LoadTemplatesFromDoc(System.Xml.XmlDocument doc, bool preserveShortcuts = false)
        {
            if (doc.DocumentElement == null) return 0;
            int n = 0;
            // conjunto em vez de busca linear: milhares de modelos não custam mais tempo quadrático
            Func<Template, Tuple<string, string, string, string, int, int>> identity = x => Tuple.Create(x.Name, x.Folder, x.Text,
                preserveShortcuts ? x.Abbrev : "", preserveShortcuts ? x.HotKey : 0, preserveShortcuts ? x.HotMods : 0);
            var known = new HashSet<Tuple<string, string, string, string, int, int>>(Templates.Select(identity));
            foreach (System.Xml.XmlElement e in doc.DocumentElement.ChildNodes.OfType<System.Xml.XmlElement>())
            {
                if (e.Name == "pasta") AddFolder(e.GetAttribute("caminho"));
                else if (e.Name == "modelo")
                {
                    var t = new Template { Name = e.GetAttribute("nome"), Folder = CleanPath(e.GetAttribute("pasta")), Text = e.InnerText, Abbrev = e.GetAttribute("abreviacao") };
                    int hm, hk;
                    if (int.TryParse(e.GetAttribute("atalhoMods"), out hm) && int.TryParse(e.GetAttribute("atalhoTecla"), out hk)) { t.HotMods = hm; t.HotKey = hk; }
                    if (!known.Add(identity(t))) continue;
                    AddFolder(t.Folder);
                    Templates.Add(t); n++;
                }
            }
            SortFolders();
            return n;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "MoveFileExW",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true),
         System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
        static extern bool MoveFileEx(string source, string destination, uint flags);

        static void ReplaceSavedFile(string temporary, string destination)
        {
            // arquivo marcado como "somente leitura" impede a troca para sempre: tira a marca
            try
            {
                var attr = File.GetAttributes(destination);
                if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(destination, attr & ~FileAttributes.ReadOnly);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            try { File.Replace(temporary, destination, null); }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                // File.Replace falhou (arquivo em uso, 0x80070497...): troca por renomeação, sem apagar o anterior antes
                const uint replaceExisting = 1, writeThrough = 8;
                if (!MoveFileEx(temporary, destination, replaceExisting | writeThrough))
                {
                    int code = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    throw new IOException(new System.ComponentModel.Win32Exception(code).Message + " (" + ex.Message + ")",
                        unchecked((int)0x80070000) | code);
                }
            }
        }

        /// <summary>
        /// Grava num arquivo temporário e troca pelo definitivo. Se outro programa (antivírus, indexação do
        /// Windows, OneDrive, backup) estiver lendo o arquivo naquele instante, espera um pouco e tenta de novo.
        /// </summary>
        static void SafeWrite(string path, byte[] data, Action verifySync = null)
        {
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            int[] waits = { 50, 100, 200, 300, 500, 700, 1000 }; // até ~3 s no total
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        if (!File.Exists(path)) File.Move(tmp, path);
                        else if (verifySync != null)
                        {
                            verifySync();
                            File.Replace(tmp, path, null);
                        }
                        else ReplaceSavedFile(tmp, path);
                        return;
                    }
                    catch (Exception ex)
                    {
                        if (attempt >= waits.Length || !Transient(ex)) throw;
                        System.Threading.Thread.Sleep(waits[attempt]);
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Erros que costumam passar sozinhos: arquivo em uso, bloqueado ou com acesso negado por um instante.</summary>
        static bool Transient(Exception ex)
        {
            if (ex is UnauthorizedAccessException) return true;
            var io = ex as IOException;
            if (io == null || io is FileNotFoundException || io is DirectoryNotFoundException || io is PathTooLongException) return false;
            int code = io.HResult & 0xffff;
            // 5 acesso negado · 32/33 arquivo em uso/bloqueado · 1175/1176/1177 falhas da troca de arquivo
            return code == 5 || code == 32 || code == 33 || code == 1175 || code == 1176 || code == 1177;
        }

        // ---------- Operações ----------
        /// <summary>Adiciona ao topo; se já existir, move para o topo. Retorna true se mudou algo.</summary>
        public bool Add(ClipItem item)
        {
            bool changed = AddToHistory(item);
            if (changed) Trim();
            return changed;
        }

        /// <summary>Imagem codificada em segundo plano: fica abaixo do que foi copiado depois dela.</summary>
        internal bool AddCapturedImage(ClipItem item)
        {
            if (!Add(item)) return false;
            if (History.Count == 0 || !ReferenceEquals(History[0], item)) return true;
            int target = 0;
            while (target + 1 < History.Count && History[target + 1].Time > item.Time) target++;
            if (target > 0) { History.RemoveAt(0); History.Insert(target, item); }
            return true;
        }

        public bool AddClipboardItem(ClipItem item)
        {
            if (item.Kind != ClipKind.Files || !item.Text.Contains("\n")) return Add(item);

            var paths = item.Text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            bool changed = false;
            // Each insertion goes to the top, so insert in reverse to preserve the clipboard order.
            for (int i = paths.Length - 1; i >= 0; i--)
                changed |= AddToHistory(new ClipItem { Kind = ClipKind.Files, Text = paths[i], Source = item.Source, Time = item.Time });
            if (changed) Trim();
            return changed;
        }

        // Check before accumulation and after edits, even if the source app changed.
        internal void ProtectText(ClipItem item, string source)
        {
            if (item.Kind != ClipKind.Text) return;
            if (Settings.ProtectSecrets && Secrets.IsSecret(item.Text, source))
                item.ProtectUntil(DateTime.Now.AddMinutes(Math.Max(1, Settings.SecretMinutes)));
            else
            {
                var prior = History.FirstOrDefault(h => h.Sensitive && h.Key == item.Key);
                if (prior != null) item.ProtectUntil(prior.Expires);
            }
        }

        internal event Action<ClipItem> ProtectedItem;

        internal void ProtectDuplicates(ClipItem item)
        {
            if (!item.Sensitive) return;
            if (ProtectedItem != null) ProtectedItem(item);
            foreach (var other in History)
                if (other.Key == item.Key) other.ProtectUntil(item.Expires);
        }

        bool AddToHistory(ClipItem item)
        {
            string key = item.Key;
            int idx = History.FindIndex(h => h.Key == key);
            if (idx >= 0 && !item.Sensitive && History[idx].Sensitive) item.ProtectUntil(History[idx].Expires);
            ProtectDuplicates(item);
            if (idx >= 0)
            {
                var existing = History[idx];
                if (idx == 0 && (!item.Sensitive || existing.Text == item.Text))
                {
                    existing.Time = DateTime.Now;
                    return true;
                }
                History.RemoveAt(idx);
                item.Pinned = !item.Sensitive && existing.Pinned;
                if (item.ThumbPng == null) item.ThumbPng = existing.ThumbPng;
            }
            if (item.Kind == ClipKind.Image && item.ThumbPng == null && item.ImagePng != null)
                ThumbQueue.Request(item);
            History.Insert(0, item);
            return true;
        }

        /// <summary>Remove itens sensíveis vencidos. Retorna os removidos.</summary>
        public List<ClipItem> ExpireSecrets()
        {
            var now = DateTime.Now;
            var gone = History.Where(h => h.Sensitive && h.Expires <= now).ToList();
            foreach (var g in gone) History.Remove(g);
            return gone;
        }

        /// <summary>Remove itens repetidos que já existam (mantém o mais recente; fixado vence).</summary>
        public int RemoveDuplicates()
        {
            var seen = new Dictionary<string, ClipItem>();
            var keep = new List<ClipItem>();
            foreach (var h in History)
            {
                ClipItem first;
                if (seen.TryGetValue(h.Key, out first))
                {
                    if (h.Sensitive && !first.Sensitive) first.ProtectUntil(h.Expires);
                    if (h.Pinned && !first.Sensitive) first.Pinned = true;
                    continue;
                }
                seen[h.Key] = h; keep.Add(h);
            }
            int removed = History.Count - keep.Count;
            History = keep;
            return removed;
        }

        public void MoveToTop(ClipItem item)
        {
            if (History.Remove(item)) { item.Time = DateTime.Now; History.Insert(0, item); }
        }

        public void Trim()
        {
            // sem as configurações os limites são desconhecidos: não apaga nada
            if (_configBlocked) return;
            if (Settings.MaxAgeDays > 0)
            {
                var limit = DateTime.Now.AddDays(-Settings.MaxAgeDays);
                History.RemoveAll(h => !h.Pinned && h.Time < limit);
            }
            while (History.Count(h => !h.Pinned) > Settings.MaxItems)
            {
                int last = History.FindLastIndex(h => !h.Pinned);
                if (last < 0) break;
                History.RemoveAt(last);
            }
        }

        public static readonly string[] JoinSeparators = { "\r\n", "\r\n\r\n", " ", ", ", "; " };
        public static readonly string[] JoinNames = { "Linha", "Linha em branco", "Espaço", "Vírgula", "Ponto e vírgula" };

        public string Join(IEnumerable<ClipItem> items, bool preview = false)
        {
            var sep = JoinSeparators[Math.Max(0, Math.Min(4, Settings.JoinSep))];
            return string.Join(sep, items.Where(i => i.Kind != ClipKind.Image).Select(i =>
                preview && i.Sensitive && !i.Reveal ? i.Preview : (i.Text ?? "").Replace("\n", i.Kind == ClipKind.Files ? "\r\n" : "\n").TrimEnd('\r', '\n')));
        }

        public static string ExpandTemplate(string text, string clipboardText = "")
        {
            int unused;
            return ExpandTemplate(text, clipboardText, out unused);
        }

        public static string ExpandTemplate(string text, string clipboardText, out int cursorBack)
        {
            cursorBack = 0;
            if (string.IsNullOrEmpty(text)) return "";
            var now = DateTime.Now;
            // Os marcadores valem só para o modelo: o texto copiado ({area}) entra depois, sem ser interpretado.
            string body = text.Replace("{diasemana}", now.ToString("dddd", new System.Globalization.CultureInfo("pt-BR")))
                       .Replace("{data}", now.ToString("dd/MM/yyyy"))
                       .Replace("{hora}", now.ToString("HH:mm"))
                       .Replace("{datahora}", now.ToString("dd/MM/yyyy HH:mm"));
            string area = clipboardText ?? "";
            string marker = "{cursor}";
            int idx = body.IndexOf(marker, StringComparison.Ordinal);
            if (idx < 0) { marker = "{|}"; idx = body.IndexOf(marker, StringComparison.Ordinal); }
            if (idx < 0) return body.Replace("{area}", area);
            string head = body.Substring(0, idx).Replace("{area}", area);
            string tail = body.Substring(idx + marker.Length).Replace("{area}", area);
            int back = CaretSteps(tail.Replace("\r\n", "\n"));
            // cada passo vira duas teclas simuladas: um texto enorme travaria o teclado
            cursorBack = back <= MaxCursorBack ? back : 0;
            return head + tail;
        }

        internal const int MaxCursorBack = 2000;

        // Setas necessárias para atravessar o texto: emoji (inclusive composto, com tom ou bandeira) conta uma.
        static int CaretSteps(string text)
        {
            int steps = 0;
            bool joined = false, flag = false;
            var elements = System.Globalization.StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                int code = element.Length > 1 && char.IsSurrogatePair(element, 0) ? char.ConvertToUtf32(element, 0) : element[0];
                if (code == 0x200D) { joined = true; continue; }
                if (joined) { joined = false; continue; }
                if (code >= 0x1F3FB && code <= 0x1F3FF && steps > 0) continue;
                if (code >= 0x1F1E6 && code <= 0x1F1FF)
                {
                    flag = !flag;
                    if (!flag) continue;
                }
                else flag = false;
                if (++steps > MaxCursorBack) break; // acima do limite o resultado é descartado
            }
            return steps;
        }

        public static byte[] ToPng(Image img)
        {
            using (var ms = new MemoryStream()) { img.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    /// <summary>
    /// Gera as miniaturas das imagens do histórico fora da thread da interface.
    /// A lista desenha o bloco do tipo enquanto a miniatura não fica pronta.
    /// </summary>
    internal static class ThumbQueue
    {
        internal const int Side = 160;
        public static event Action Ready;

        static readonly System.Threading.Tasks.TaskFactory Worker =
            new System.Threading.Tasks.TaskFactory(new System.Threading.Tasks.ConcurrentExclusiveSchedulerPair().ExclusiveScheduler);

        static void BuildNow(ClipItem item)
        {
            if (item == null || item.ThumbPng != null) return;
            try
            {
                using (var small = ImagePreview.Create(item, Side, Side))
                {
                    if (small == null) return;
                    using (var square = new Bitmap(Side, Side))
                    {
                        using (var g = Graphics.FromImage(square))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                            g.DrawImage(small, (Side - small.Width) / 2, (Side - small.Height) / 2, small.Width, small.Height);
                        }
                        item.ThumbPng = Store.ToPng(square);
                    }
                }
            }
            catch { }
        }

        public static void Request(ClipItem item)
        {
            if (item == null || !item.TryQueueThumbnail()) return;
            Worker.StartNew(() =>
            {
                BuildNow(item);
                if (item.ThumbPng == null) return;
                var handler = Ready;
                if (handler != null) try { handler(); } catch { }
            });
        }
    }
}
