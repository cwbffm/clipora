using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClclModerno
{
    /// <summary>Tipo visual de um item (etiqueta, cor e ícone).</summary>
    internal class ClipType
    {
        public string Label;   // TEXTO, LINK, PDF…
        public string Glyph;   // ícone (Segoe Fluent/MDL2)
        public Color Color;
        public string Filter;  // texto, link, imagem, arquivo, codigo
        public Color Swatch = Color.Empty; // para cores (#RRGGBB)
    }

    /// <summary>Detecta senhas, tokens, chaves e códigos de verificação.</summary>
    internal static class Secrets
    {
        static readonly Regex Jwt = new Regex(@"^eyJ[\w-]{8,}\.[\w-]{8,}\.[\w-]{8,}$", RegexOptions.Compiled);
        static readonly Regex KeyPrefix = new Regex(@"^(sk-[\w-]{16,}|sk_(live|test)_\w{10,}|rk_live_\w{10,}|gh[pous]_\w{20,}|github_pat_\w{20,}|glpat-[\w-]{16,}|npm_\w{20,}|hf_\w{20,}|xox[baprs]-[\w-]{10,}|AKIA[0-9A-Z]{16}|AIza[\w-]{35}|ya29\.[\w-]{20,}|SG\.[\w-]{16,}\.[\w-]{16,})$", RegexOptions.Compiled);
        static readonly Regex PrivateKey = new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----", RegexOptions.Compiled);
        static readonly Regex OtpSpaced = new Regex(@"^\d{3}[ -]\d{3}$", RegexOptions.Compiled);
        static readonly Regex OtpPlain = new Regex(@"^\d{4,8}$", RegexOptions.Compiled);
        static readonly Regex Guid = new Regex(@"^[0-9a-fA-F]{8}(-?[0-9a-fA-F]{4}){3}-?[0-9a-fA-F]{12}$", RegexOptions.Compiled);
        static readonly Regex HexOnly = new Regex(@"^[0-9a-fA-F]+$", RegexOptions.Compiled);

        public static bool IsSecret(string text, string source)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var t = text.Trim();
            if (PrivateKey.IsMatch(t)) return true;
            if (OtpSpaced.IsMatch(t)) return true;
            if (t.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && t.Length >= 24 && !t.Contains("\n"))
            {
                string tok = t.Substring(7).Trim();
                if (tok.Length >= 16 && !tok.Contains(" ")) return true;
            }
            // tokens têm formato próprio e costumam passar de 300 caracteres
            if (t.Length <= 8192 && !t.Contains("\n") && !t.Contains(" ") && (Jwt.IsMatch(t) || KeyPrefix.IsMatch(t))) return true;
            if (t.Length > 300 || t.Contains("\n") || t.Contains(" ")) return false;
            var src = (source ?? "").ToLowerInvariant();
            bool pwApp = src.Contains("senha") || src.Contains("password") || src.Contains("bitwarden") || src.Contains("keepass") || src.Contains("1password") || src.Contains("lastpass") || src.Contains("authenticator") || src.Contains("authy");
            if (pwApp && t.Length >= 4) return true;
            if (OtpPlain.IsMatch(t))
            {
                bool otpCtx = src.Contains("mail") || src.Contains("outlook") || src.Contains("gmail") || src.Contains("whatsapp") || src.Contains("telegram") || src.Contains("mensag") || src.Contains("chrome") || src.Contains("edge") || src.Contains("firefox") || src.Contains("brave") || src.Contains("opera") || src.Contains("navegador") || src.Contains("vincular") || src.Contains("phone") || src.Contains("verif") || src.Contains("código") || src.Contains("codigo") || src.Contains("login") || src.Contains("entrar");
                return otpCtx;
            }
            // parece senha: 8–64 caracteres com minúscula, maiúscula, número e símbolo
            if (t.Length < 8 || t.Length > 64 || Guid.IsMatch(t) || HexOnly.IsMatch(t)) return false;
            if (t.StartsWith("http") || t.Contains("@") || t.Contains("\\") || t.Contains("/")) return false;
            bool lo = t.Any(char.IsLower), up = t.Any(char.IsUpper), dg = t.Any(char.IsDigit);
            bool sym = t.Any(c => "!@#$%^&*()+=?<>{}[]~|;:,'\"`".IndexOf(c) >= 0);
            return lo && up && dg && sym;
        }
    }

    internal static class ClipTypes
    {
        static readonly Color CText = Color.FromArgb(0x8B, 0x7C, 0xF6), CLink = Color.FromArgb(0x2F, 0x8C, 0xF0), CImage = Color.FromArgb(0x14, 0xB8, 0xA6),
            CFolder = Color.FromArgb(0xF2, 0xB1, 0x2E), CPdf = Color.FromArgb(0xE5, 0x48, 0x48), CWord = Color.FromArgb(0x2B, 0x6C, 0xDB),
            CExcel = Color.FromArgb(0x1F, 0xA3, 0x5C), CPpt = Color.FromArgb(0xE8, 0x74, 0x2C), CVideo = Color.FromArgb(0xA8, 0x55, 0xF7),
            CAudio = Color.FromArgb(0xEC, 0x48, 0x99), CZip = Color.FromArgb(0xB0, 0x7D, 0x48), CExe = Color.FromArgb(0x64, 0x74, 0x8B),
            CCode = Color.FromArgb(0x10, 0xB9, 0x81), CMail = Color.FromArgb(0x06, 0xB6, 0xD4), CNum = Color.FromArgb(0xF5, 0x9E, 0x0B),
            CPath = Color.FromArgb(0xD9, 0x9A, 0x2B), CFile = Color.FromArgb(0x94, 0x9A, 0xA8),
            CEbook = Color.FromArgb(0x92, 0x40, 0x0E), CDesign = Color.FromArgb(0xD9, 0x46, 0xEF), CData = Color.FromArgb(0x0E, 0xA5, 0xE9),
            CConfig = Color.FromArgb(0xF5, 0x9E, 0x0B), CCert = Color.FromArgb(0xEF, 0x44, 0x44), C3D = Color.FromArgb(0x06, 0xB6, 0xD4);

        static readonly Dictionary<string, string[]> Ext = new Dictionary<string, string[]>
        {
            {"pdf", new[] {"pdf"}},
            {"word", new[] {"doc","docx","odt","rtf","dot","dotx","docm","pages","wpd"}},
            {"excel", new[] {"xls","xlsx","xlsm","xlsb","csv","ods","tsv","numbers"}},
            {"ppt", new[] {"ppt","pptx","odp","pps","ppsx","key"}},
            {"ebook", new[] {"epub","mobi","azw","azw3","djvu","xps","oxps"}},
            {"img", new[] {"png","apng","jpg","jpeg","jpe","jfif","gif","bmp","dib","webp","tif","tiff","ico","cur","ani","icl","icns","svg","svgz","heic","heif","hif","avif","jxl","jxr","wdp","hdp","raw","dng","cr2","cr3","crw","nef","nrw","arw","sr2","orf","rw2","raf","pef","srw","3fr","erf","x3f","psb","tga","exr","hdr","dds","jp2","j2k","pcx","pbm","pgm","ppm","pnm","wmf","emf","qoi"}},
            {"design", new[] {"psd","ai","eps","fig","sketch","xd","indd","cdr","afdesign","afphoto"}},
            {"3d", new[] {"stl","obj","glb","gltf","fbx","dae","3ds","ply","blend","dwg","dxf","step","stp","iges","igs","3mf","scad"}},
            {"data", new[] {"db","sqlite","sqlite3","db3","mdb","accdb","parquet","bak","dump","ldf","mdf","avro","orc","arrow"}},
            {"log", new[] {"har","pcap","pcapng","cap","evtx","etl","dmp","trace","stackdump"}},
            {"cert", new[] {"pem","crt","cer","der","pfx","p12","p7b","key","pub","ppk","jks","keystore","kdbx","kdb","gpg","asc"}},
            {"font", new[] {"ttf","otf","woff","woff2"}},
            {"video", new[] {"mp4","mkv","avi","mov","wmv","webm","flv","m4v","mpg","mpeg"}},
            {"audio", new[] {"mp3","wav","flac","aac","ogg","m4a","wma","opus"}},
            {"sub", new[] {"srt","vtt","ass","ssa","sub","sbv"}},
            {"zip", new[] {"zip","rar","7z","tar","gz","bz2","xz","cab","zst","zstd","lz4","lzma","tgz","tbz2","txz","deb","rpm","dmg","pkg","jar","war","ear","whl","asar"}},
            {"exe", new[] {"exe","msi","cmd","lnk","appx","msix","dll","apk"}},
            {"config", new[] {"json","jsonc","jsonl","ndjson","json5","geojson","yml","yaml","toml","ini","cfg","conf","env","properties","editorconfig","npmrc","nvmrc","prettierrc","eslintrc","babelrc","gitignore","gitattributes","gitmodules","dockerignore","npmignore","eslintignore","prettierignore","htaccess","xml","xsd","xslt","xsl","xaml","plist","rss","atom","wsdl"}},
            {"code", new[] {"cs","js","mjs","cjs","ts","mts","cts","jsx","tsx","py","java","c","cpp","h","hpp","html","htm","css","scss","less","sass","sql","psql","plsql","ddl","dml","graphql","gql","proto","vue","svelte","astro","csproj","vbproj","fsproj","sln","slnx","props","targets","nuspec","vcxproj","xcodeproj","pbxproj","php","rb","go","rs","kt","swift","sh","bash","zsh","fish","ps1","psm1","psd1","bat","tf","tfvars","vb","lua","dart","r","ipynb","wasm","zig","nim","ex","exs","erl","clj","scala","groovy","gradle","cmake","jl","hs","ml","fs","fsx","fsi","sv"}},
            {"txt", new[] {"txt","md","log","tex","nfo"}},
            {"disk", new[] {"iso","img","bin","cue","vhd","vhdx"}},
            {"torrent", new[] {"torrent","magnet"}},
        };

        static readonly Dictionary<string, string> ExtMap = BuildExtMap();

        static Dictionary<string, string> BuildExtMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in Ext)
                foreach (var ext in kv.Value)
                    map[ext] = kv.Key;
            return map;
        }

        static string Cat(string ext)
        {
            ext = (ext ?? "").TrimStart('.');
            string category;
            return ExtMap.TryGetValue(ext, out category) ? category : "";
        }

        static readonly Regex Url = new Regex(@"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex Mail = new Regex(@"^[\w.+-]+@[\w-]+(\.[\w-]+)+$", RegexOptions.Compiled);
        static readonly Regex Hex = new Regex(@"^#?([0-9a-fA-F]{6}|[0-9a-fA-F]{3})$", RegexOptions.Compiled);
        static readonly Regex Rgb = new Regex(@"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex WinPath = new Regex(@"^([a-zA-Z]:\\|\\\\)[^\r\n<>""|?*]*$", RegexOptions.Compiled);
        static readonly Regex Number = new Regex(@"^[R$€£\s]*[-+]?[\d.,\s]+%?$", RegexOptions.Compiled);
        static readonly Regex DigitsOnly = new Regex(@"^\d+$", RegexOptions.Compiled);
        static readonly Regex CodeKeywords = new Regex(@"\b(function|return|class|public|private|var|let|const|import|def|SELECT|FROM|WHERE|if|else|for|while|using|namespace|<div|<\/)\b", RegexOptions.Compiled);

        public static ClipType Of(ClipItem it)
        {
            if (it.Sensitive) return new ClipType { Label = I18n.T("SENSÍVEL"), Glyph = "\uE72E", Color = Color.FromArgb(0xE5, 0x48, 0x48), Filter = "sensivel" };
            if (it.Kind == ClipKind.Image) return new ClipType { Label = I18n.T("IMAGEM"), Glyph = Theme.GImage, Color = CImage, Filter = "imagem" };
            if (it.Kind == ClipKind.Files)
            {
                var files = (it.Text ?? "").Split('\n');
                if (files.Length > 1)
                {
                    bool allFolders = files.All(SafeIsDir);
                    if (allFolders) return new ClipType { Label = files.Length + " " + I18n.T("PASTAS"), Glyph = Theme.GFolder, Color = CFolder, Filter = "pasta" };
                    var kinds = files.Select(OfFile).ToList();
                    var f0 = kinds[0].Filter;
                    if (kinds.All(k => k.Filter == f0) && f0 != "arquivo")
                    {
                        string[] plural = { "documento", "DOCUMENTOS", "imagem", "IMAGENS", "midia", "MÍDIAS", "compactado", "COMPACTADOS", "codigo", "ARQ. DE CÓDIGO" };
                        int pi = Array.IndexOf(plural, f0);
                        string lbl = pi >= 0 ? files.Length + " " + I18n.T(plural[pi + 1]) : files.Length + " " + I18n.T("ARQUIVOS");
                        return new ClipType { Label = lbl, Glyph = kinds[0].Glyph, Color = kinds[0].Color, Filter = f0 };
                    }
                    return new ClipType { Label = files.Length + " " + I18n.T("ARQUIVOS"), Glyph = "\uE8F1", Color = CFile, Filter = "arquivo" };
                }
                return OfFile(files[0]);
            }
            var t = (it.Text ?? "").Trim();
            if (Url.IsMatch(t)) return new ClipType { Label = I18n.T("LINK"), Glyph = Theme.GLink, Color = CLink, Filter = "link" };
            if (Mail.IsMatch(t)) return new ClipType { Label = I18n.T("E-MAIL"), Glyph = "", Color = CMail, Filter = "email" };
            var sw = ParseColor(t);
            if (!sw.IsEmpty) return new ClipType { Label = I18n.T("COR"), Glyph = "", Color = sw, Swatch = sw, Filter = "cor" };
            if (WinPath.IsMatch(t))
            {
                // caminho de arquivo: classifica pela extensão (ex.: caminho de um PDF = Documentos)
                var ft = Path.HasExtension(t) ? OfFile(t) : null;
                if (ft != null && ft.Filter != "arquivo" && ft.Filter != "pasta")
                    return new ClipType { Label = I18n.T("CAMINHO") + " " + ft.Label, Glyph = ft.Glyph, Color = ft.Color, Filter = ft.Filter };
                return new ClipType { Label = I18n.T("CAMINHO"), Glyph = Theme.GFolder, Color = CPath, Filter = SafeIsDir(t) ? "pasta" : "arquivo" };
            }
            if (t.Length < 40 && Number.IsMatch(t) && t.Any(char.IsDigit)) return new ClipType { Label = I18n.T("NÚMERO"), Glyph = "", Color = CNum, Filter = "texto" };
            if (LooksLikeCode(t)) return new ClipType { Label = I18n.T("CÓDIGO"), Glyph = "", Color = CCode, Filter = "codigo" };
            return new ClipType { Label = I18n.T("TEXTO"), Glyph = Theme.GText, Color = CText, Filter = "texto" };
        }

        internal static bool IsImageExtension(string path)
        {
            string category = Cat(Path.GetExtension(path).TrimStart('.'));
            return category == "img" || category == "design";
        }

        static bool TrySpecialFile(string path, out string category, out string tag)
        {
            category = null;
            tag = null;
            string name = "";
            try { name = Path.GetFileName(path ?? ""); } catch { }
            if (string.IsNullOrEmpty(name)) return false;
            string upper = name.ToUpperInvariant();
            if (upper == "DOCKERFILE" || upper.StartsWith("DOCKERFILE.", StringComparison.Ordinal)) { category = "code"; tag = "DOCKER"; return true; }
            if (upper == "MAKEFILE" || upper == "GNUMAKEFILE") { category = "code"; tag = "MAKE"; return true; }
            if (upper == "RAKEFILE" || upper == "GEMFILE" || upper == "PODFILE" || upper == "FASTFILE" ||
                upper == "VAGRANTFILE" || upper == "JENKINSFILE" || upper == "PROCFILE" || upper == "JUSTFILE" ||
                upper == "TASKFILE" || upper == "CADDYFILE")
            {
                category = "code";
                tag = upper.Length > 6 ? upper.Substring(0, 6) : upper;
                return true;
            }
            if (upper == ".ENV" || upper.StartsWith(".ENV.", StringComparison.Ordinal)) { category = "config"; tag = "ENV"; return true; }
            if (upper == ".GITIGNORE" || upper == ".GITATTRIBUTES" || upper == ".GITMODULES") { category = "config"; tag = "GIT"; return true; }
            if (upper == ".DOCKERIGNORE") { category = "config"; tag = "DOCKER"; return true; }
            if (upper == ".EDITORCONFIG" || upper == ".NPMRC" || upper == ".NVMRC" || upper == ".PRETTIERRC" ||
                upper == ".ESLINTRC" || upper == ".BABELRC" || upper == ".NPMIGNORE" || upper == ".HTACCESS")
            {
                category = "config";
                string t = upper.TrimStart('.');
                tag = t.Length > 6 ? t.Substring(0, 6) : t;
                return true;
            }
            if (upper == "README" || upper == "LICENSE" || upper == "LICENCE" || upper == "CHANGELOG" ||
                upper == "AUTHORS" || upper == "CONTRIBUTING" || upper == "NOTICE")
            {
                category = "txt";
                tag = upper.Length > 6 ? upper.Substring(0, 6) : upper;
                return true;
            }
            return false;
        }

        public static string FileBadge(string path)
        {
            if (string.IsNullOrEmpty(path) || SafeIsDir(path)) return null;
            string cat, tag;
            if (TrySpecialFile(path, out cat, out tag)) return tag;
            string ext = "";
            try { ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant(); } catch { }
            if (string.IsNullOrEmpty(ext)) return null;
            if (ext == "GRAPHQL") return "GQL";
            if (ext == "TORRENT") return "TOR";
            if (ext == "TYPESCRIPT") return "TS";
            if (ext == "MARKDOWN") return "MD";
            return ext.Length > 6 ? ext.Substring(0, 6) : ext;
        }

        public static bool IsShellIconPath(string path)
        {
            if (string.IsNullOrEmpty(path) || IsUnc(path)) return false;
            if (SafeIsDir(path)) return true;
            string ext = "";
            try { ext = Path.GetExtension(path); } catch { }
            return string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase);
        }

        public static ClipType OfFile(string path)
        {
            if (SafeIsDir(path)) return new ClipType { Label = I18n.T("PASTA"), Glyph = Theme.GFolder, Color = CFolder, Filter = "pasta" };
            string ext = "";
            try { ext = Path.GetExtension(path ?? "").TrimStart('.').ToUpperInvariant(); } catch { }
            string cat = Cat(ext);
            string tag = ext;
            string specialCat, specialTag;
            if (TrySpecialFile(path, out specialCat, out specialTag))
            {
                cat = specialCat;
                tag = specialTag;
            }
            switch (cat)
            {
                case "pdf": return F("PDF", "\uEA90", CPdf, "documento");
                case "word": return F(ext == "RTF" || ext == "ODT" ? I18n.T("DOCUMENTO") + " " + ext : "WORD", Theme.GDoc, CWord, "documento");
                case "excel": return F(ext == "CSV" ? I18n.T("PLANILHA") + " CSV" : I18n.T("PLANILHA"), "\uE80A", CExcel, "documento");
                case "ppt": return F(I18n.T("APRESENTAÇÃO"), "\uE8A1", CPpt, "documento");
                case "txt": return F(I18n.T("TEXTO") + " " + tag, Theme.GDoc, CText, "documento");
                case "sub": return F(I18n.T("TEXTO") + " " + tag, "\uED1E", CText, "documento");
                case "ebook": return F("E-BOOK", "\uE82D", CEbook, "documento");
                case "img": return F(I18n.T("IMAGEM") + " " + ext, Theme.GImage, CImage, "imagem");
                case "design": return F("DESIGN " + ext, "\uE790", CDesign, "imagem");
                case "3d": return F("3D " + ext, "\uF158", C3D, "arquivo");
                case "video": return F(I18n.T("VÍDEO") + " " + ext, "\uE714", CVideo, "midia");
                case "audio": return F(I18n.T("ÁUDIO") + " " + ext, "\uE8D6", CAudio, "midia");
                case "zip": return F(I18n.T("COMPACTADOS") + " " + ext, "\uF012", CZip, "compactado");
                case "disk": return F("ISO", "\uE958", CZip, "compactado");
                case "config": return F(I18n.T("CÓDIGO") + " " + tag, "\uE90F", CConfig, "codigo");
                case "code": return F(I18n.T("CÓDIGO") + " " + tag, "\uE943", CCode, "codigo");
                case "data": return F("DATA " + ext, "\uE9F9", CData, "codigo");
                case "log": return F("LOG " + ext, "\uE9D9", CData, "arquivo");
                case "cert": return F("CERT " + ext, "\uE72E", CCert, "arquivo");
                case "exe": return F("APP", "\uE756", CExe, "arquivo");
                case "font": return F("FONT " + ext, "\uE8D2", CDesign, "arquivo");
                case "torrent": return F("TORRENT", "\uE896", CCode, "arquivo");
            }
            return F(ext.Length > 0 && ext.Length <= 6 ? ext : I18n.T("ARQUIVOS"), "\uE8A5", CFile, "arquivo");
        }

        static ClipType F(string l, string g, Color c, string filter) { return new ClipType { Label = l, Glyph = g, Color = c, Filter = filter }; }

        /// <summary>Filtros do histórico: chave, nome e cor.</summary>
        public static readonly string[][] Filters =
        {
            new[] { "", "Tudo" }, new[] { "texto", "Texto" }, new[] { "link", "Links" }, new[] { "imagem", "Imagens" },
            new[] { "documento", "Documentos" }, new[] { "codigo", "Código" }, new[] { "midia", "Mídia" },
            new[] { "compactado", "Compactados" }, new[] { "pasta", "Pastas" }, new[] { "arquivo", "Outros arquivos" },
            new[] { "cor", "Cores" }, new[] { "email", "E-mails" }, new[] { "sensivel", "Sensíveis" }
        };
        public static string FilterGlyph(string key)
        {
            switch (key)
            {
                case "": return "\uE8FD"; case "texto": return Theme.GText; case "link": return Theme.GLink; case "imagem": return Theme.GImage;
                case "documento": return Theme.GDoc; case "codigo": return "\uE943"; case "midia": return "\uE714"; case "compactado": return "\uF012";
                case "pasta": return Theme.GFolder; case "arquivo": return "\uE8A5"; case "cor": return "\uE790"; case "email": return "\uE715"; case "sensivel": return "\uE72E";
            }
            return null;
        }

        public static Color FilterColor(string key)
        {
            switch (key)
            {
                case "texto": return CText; case "link": return CLink; case "imagem": return CImage; case "documento": return CPdf;
                case "codigo": return CCode; case "midia": return CVideo; case "compactado": return CZip; case "pasta": return CFolder;
                case "arquivo": return CFile; case "cor": return Color.FromArgb(0xF4, 0x72, 0xB6); case "email": return CMail; case "sensivel": return Color.FromArgb(0xE5, 0x48, 0x48);
            }
            return Color.Empty;
        }

        static bool IsUnc(string p) { return Store.IsRemotePath(p); }
        /// <summary>UNC ou unidade mapeada: a interface não consulta o disco, para não travar com a rede fora do ar.</summary>
        internal static bool IsNetworkPath(string p) { return IsUnc(p) || IsNetworkDrive(p); }
        static bool SafeIsDir(string p) { if (string.IsNullOrEmpty(p) || IsNetworkPath(p)) return false; try { return Directory.Exists(p); } catch { return false; } }

        // Unidade mapeada desconectada faz cada consulta esperar a rede; o tipo da unidade é consulta local.
        internal static Func<string, DriveType> DriveTypeOf = LocalDriveType; // trocado só no selftest
        internal static DriveType LocalDriveType(string letter) { return new DriveInfo(letter).DriveType; }

        static bool IsNetworkDrive(string path)
        {
            if (path.Length < 3 || path[1] != ':') return false;
            try { return DriveTypeOf(path.Substring(0, 1)) == DriveType.Network; }
            catch (ArgumentException) { return false; }
        }

        public static Color ParseColor(string t)
        {
            var m = Hex.Match(t);
            if (m.Success && (t.StartsWith("#") || t.Length == 6) && !DigitsOnly.IsMatch(t.TrimStart('#')))
            {
                string h = m.Groups[1].Value;
                if (h.Length == 3) h = "" + h[0] + h[0] + h[1] + h[1] + h[2] + h[2];
                return Color.FromArgb(Convert.ToInt32(h.Substring(0, 2), 16), Convert.ToInt32(h.Substring(2, 2), 16), Convert.ToInt32(h.Substring(4, 2), 16));
            }
            var r = Rgb.Match(t);
            if (r.Success)
            {
                int a = int.Parse(r.Groups[1].Value), b = int.Parse(r.Groups[2].Value), c = int.Parse(r.Groups[3].Value);
                if (a < 256 && b < 256 && c < 256) return Color.FromArgb(a, b, c);
            }
            return Color.Empty;
        }

        public static bool LooksLikeCode(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 12) return false;
            string sample = s.Length > 4096 ? s.Substring(0, 4096) : s;
            int sym = 0;
            for (int i = 0; i < sample.Length; i++)
            {
                char c = sample[i];
                if (c == '{' || c == '}' || c == ';' || c == '<' || c == '>' || c == '=' || c == '(' || c == ')') sym++;
            }
            if (sym >= 4 && sym > sample.Length / 30) return true;
            return sym >= 2 && CodeKeywords.IsMatch(sample);
        }

        // ---------- Ícones reais do Windows para arquivos ----------
        static readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        const int MaxIconCache = 256;

        public static Bitmap FileIcon(string path)
        {
            if (!Native.IsWindows || string.IsNullOrEmpty(path) || IsUnc(path) || IsNetworkDrive(path)) return null;
            string ext = SafeIsDir(path) ? "<dir>" : Path.GetExtension(path);
            string key = ext;
            bool perFile = string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase);
            if (perFile && _icons.Count < MaxIconCache) key = path; // ícone próprio do programa (com limite no cache)
            Bitmap b;
            if (_icons.TryGetValue(key, out b)) return b;
            b = null;
            try
            {
                if (File.Exists(path))
                    using (var ic = Icon.ExtractAssociatedIcon(path)) if (ic != null) b = ic.ToBitmap();
            }
            catch { }
            if (b != null && _icons.Count < MaxIconCache) _icons[key] = b;
            return b;
        }

        static readonly Dictionary<string, int> _badgeW = new Dictionary<string, int>();
        static float _badgeScale;

        /// <summary>Retorna a largura em pixels do chip completo (ícone + tipo).</summary>
        public static int MeasureBadgeWidth(Graphics g, ClipType t)
        {
            var f = Theme.BadgeFont;
            if (Math.Abs(_badgeScale - Theme.Scale) > 0.01f) { _badgeW.Clear(); _badgeScale = Theme.Scale; }
            int tw;
            if (!_badgeW.TryGetValue(t.Label, out tw))
            {
                tw = System.Windows.Forms.TextRenderer.MeasureText(g, t.Label, f, Size.Empty, System.Windows.Forms.TextFormatFlags.NoPadding).Width;
                if (_badgeW.Count < 128) _badgeW[t.Label] = tw;
            }
            bool hasIcon = !t.Swatch.IsEmpty || !string.IsNullOrEmpty(t.Glyph);
            return tw + Theme.S(hasIcon ? 29 : 14);
        }

        /// <summary>Desenha o chip completo (pílula com mini-ícone + tipo) e retorna a largura usada.</summary>
        public static int DrawBadge(Graphics g, ClipType t, int x, int centerY)
        {
            var f = Theme.BadgeFont;
            int w = MeasureBadgeWidth(g, t);
            int h = Theme.S(18);
            var r = new Rectangle(x, centerY - h / 2, w, h);
            float rad = h / 2f;
            var bg = Color.FromArgb(Theme.IsDark ? 48 : 30, t.Color);
            var bd = Color.FromArgb(Theme.IsDark ? 95 : 70, t.Color);
            Theme.FillAndDrawRound(g, bg, bd, r, rad, 1f);
            var fg = Theme.IsDark ? Theme.Blend(t.Color, Color.White, 0.35f) : Theme.Blend(t.Color, Color.Black, 0.25f);
            bool hasIcon = !t.Swatch.IsEmpty || !string.IsNullOrEmpty(t.Glyph);
            if (!t.Swatch.IsEmpty)
            {
                int d = Theme.S(8);
                using (var br = new SolidBrush(t.Swatch)) g.FillEllipse(br, r.X + Theme.S(7), r.Y + (h - d) / 2, d, d);
                g.DrawEllipse(Theme.PenOf(Theme.Border), r.X + Theme.S(7), r.Y + (h - d) / 2, d, d);
            }
            else if (!string.IsNullOrEmpty(t.Glyph))
            {
                Theme.Glyph(g, t.Glyph, new Rectangle(r.X + Theme.S(6), r.Y, Theme.S(13), h), fg, Theme.IconSmall);
            }
            var tr = hasIcon ? new Rectangle(r.X + Theme.S(21), r.Y, Math.Max(1, r.Width - Theme.S(26)), h) : r;
            System.Windows.Forms.TextRenderer.DrawText(g, t.Label, f, tr, fg,
                (hasIcon ? System.Windows.Forms.TextFormatFlags.Left : System.Windows.Forms.TextFormatFlags.HorizontalCenter) |
                System.Windows.Forms.TextFormatFlags.VerticalCenter | System.Windows.Forms.TextFormatFlags.NoPadding | System.Windows.Forms.TextFormatFlags.NoPrefix);
            return r.Width;
        }

        /// <summary>Quadrado do ícone com fundo na cor do tipo (ou miniatura real para imagens e swatch para cores).</summary>
        public static void DrawIcon(Graphics g, ClipItem it, ClipType t, Rectangle box)
        {
            float rad = Theme.Sf(box.Width >= Theme.S(30) ? 8 : 6);
            if (!t.Swatch.IsEmpty)
            {
                Theme.FillRound(g, t.Swatch, box, rad);
                Theme.DrawRound(g, Theme.Border, box, rad);
                return;
            }
            if (it.Kind == ClipKind.Image)
            {
                var thumb = it.Thumb(Math.Max(16, box.Width));
                if (thumb != null)
                {
                    var st = g.Save();
                    using (var clip = Theme.Round(box, rad))
                    {
                        g.SetClip(clip);
                        g.DrawImage(thumb, box);
                    }
                    g.Restore(st);
                    Theme.DrawRound(g, Theme.Border, box, rad);
                    return;
                }
            }
            var bg = Color.FromArgb(Theme.IsDark ? 48 : 28, t.Color);
            Theme.FillRound(g, bg, box, rad);
            if (it.Kind == ClipKind.Files)
            {
                var first = (it.Text ?? "").Split('\n')[0];
                var ic = FileIcon(first);
                if (ic != null)
                {
                    int s = Math.Max(12, Math.Min(box.Width, box.Height) - Theme.S(box.Width >= Theme.S(30) ? 6 : 2));
                    g.DrawImage(ic, box.X + (box.Width - s) / 2, box.Y + (box.Height - s) / 2, s, s);
                    if (it.Text.Contains("\n")) // vários: pequeno contador
                    {
                        int n = it.Text.Split('\n').Length;
                        var c = new Rectangle(box.Right - Theme.S(15), box.Bottom - Theme.S(14), Theme.S(17), Theme.S(15));
                        Theme.FillRound(g, t.Color, c, Theme.Sf(7));
                        System.Windows.Forms.TextRenderer.DrawText(g, n > 99 ? "99" : n.ToString(), Theme.BadgeFont, c, Color.White,
                            System.Windows.Forms.TextFormatFlags.HorizontalCenter | System.Windows.Forms.TextFormatFlags.VerticalCenter | System.Windows.Forms.TextFormatFlags.NoPadding);
                    }
                    return;
                }
            }
            var fg = Theme.IsDark ? Theme.Blend(t.Color, Color.White, 0.25f) : t.Color;
            Theme.Glyph(g, t.Glyph, box, fg);
        }
    }
}
