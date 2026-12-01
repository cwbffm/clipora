using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Linq;

namespace ClclModerno
{
    internal enum ThemeMode { Auto = 0, Light = 1, Dark = 2 }

    /// <summary>Paleta dinâmica: segue o tema do Windows (claro/escuro) ou a escolha do usuário.</summary>
    internal static class Theme
    {
        public static Color Bg, Surface, Surface2, Hover, Selected, Border, Accent, AccentDim, AccentText, Text, SubText, Faint, Disabled, Pin, Danger, Scroll;
        public static bool IsDark = true;
        public static event Action Changed;

        public static ThemeMode Mode = ThemeMode.Auto;
        public static int AccentChoice = 0; // 0 do tema, 1 Windows, 2 verde menta, 3 laranja, 4 azul, 5 roxo, 6 rosa, 7 personalizada (RGB)
        public static Color CustomAccent = Color.FromArgb(0x06, 0xB6, 0xD4);
        public static readonly string[] AccentNames = { "Do tema (padrão)", "Cor do Windows", "Verde Menta", "Laranja", "Azul", "Roxo", "Rosa", "Personalizada (RGB)" };

        // ---------- Temas padronizados ----------
        public const int DefaultPreset = 0;
        public static int Preset = DefaultPreset;
        public static readonly System.Collections.Generic.Dictionary<int, string> PresetNames = new System.Collections.Generic.Dictionary<int, string>
        {
            { 0, "Verde Menta" }, { 4, "Grafite Âmbar" }, { 2, "Preto" }, { 3, "Branco" }
        };
        class Pal
        {
            public bool Dark;
            public bool Adaptive;
            public Color Bg, Surface, Surface2, Hover, Selected, Border, Text, Sub, Faint, Disabled, Accent, AccentText, Pin, Danger;
            public Pal LightAlt;
        }
        static Color H(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static readonly Pal[] Presets =
        {
            // 0: Verde Menta (padrão)
            new Pal
            {
                Dark = true, Adaptive = true,
                Bg = H(0x0E1014), Surface = H(0x14171F), Surface2 = H(0x1C202B), Hover = H(0x1F2533), Selected = H(0x162C27),
                Border = H(0x252B38), Text = H(0xF2F4F8), Sub = H(0x98A2B3), Faint = H(0x8590A2), Disabled = H(0x626C7E),
                Accent = H(0x34D399), AccentText = H(0x6EE7B7), Pin = H(0xFBBF24), Danger = H(0xF87171),
                LightAlt = new Pal
                {
                    Dark = false, Bg = H(0xF4F6F8), Surface = H(0xFFFFFF), Surface2 = H(0xEAEFF4), Hover = H(0xEDF2F7), Selected = H(0xE2F7EF),
                    Border = H(0xD7DFE8), Text = H(0x11161F), Sub = H(0x526071), Faint = H(0x5F6A78), Disabled = H(0x8593A5),
                    Accent = H(0x047454), AccentText = H(0x03664A), Pin = H(0xD97706), Danger = H(0xC81E1E)
                }
            },
            null, // ID 1 reservado para configurações antigas
            // 2: Preto (sempre escuro)
            new Pal
            {
                Dark = true, Adaptive = false,
                Bg = H(0x08080A), Surface = H(0x111114), Surface2 = H(0x1A1A1F), Hover = H(0x222229), Selected = H(0x23232B),
                Border = H(0x292932), Text = H(0xF5F5F7), Sub = H(0xA1A1AA), Faint = H(0x8B8B95), Disabled = H(0x696973),
                Accent = H(0xE4E4E7), AccentText = H(0xFFFFFF), Pin = H(0xFBBF24), Danger = H(0xF87171)
            },
            // 3: Branco (sempre claro)
            new Pal
            {
                Dark = false, Adaptive = false,
                Bg = H(0xF4F6F9), Surface = H(0xFFFFFF), Surface2 = H(0xE9EDF2), Hover = H(0xEFF2F6), Selected = H(0xE0ECFF),
                Border = H(0xD5DCE6), Text = H(0x11161F), Sub = H(0x526071), Faint = H(0x5F6A78), Disabled = H(0x8593A5),
                Accent = H(0x1D54D4), AccentText = H(0x1744B5), Pin = H(0xD97706), Danger = H(0xC41C1C)
            },
            // 4: Grafite Âmbar
            new Pal
            {
                Dark = true, Adaptive = true,
                Bg = H(0x101116), Surface = H(0x191B24), Surface2 = H(0x232632), Hover = H(0x262934), Selected = H(0x342A1C),
                Border = H(0x313440), Text = H(0xF3F4F8), Sub = H(0xABB0C1), Faint = H(0x9399AC), Disabled = H(0x6E6A78),
                Accent = H(0xF5BA55), AccentText = H(0xFFD78A), Pin = H(0xFBBF24), Danger = H(0xF87171),
                LightAlt = new Pal
                {
                    Dark = false, Bg = H(0xF4F2EF), Surface = H(0xFFFCF8), Surface2 = H(0xEEEAE5), Hover = H(0xEFE9E0), Selected = H(0xF7E6C8),
                    Border = H(0xDDD6CC), Text = H(0x242228), Sub = H(0x57545D), Faint = H(0x68636C), Disabled = H(0x8A858F),
                    Accent = H(0x9B570A), AccentText = H(0x794004), Pin = H(0xA45D0A), Danger = H(0xB42331)
                }
            }
        };
        public static int NormalizePreset(int i) { return PresetNames.ContainsKey(i) ? i : DefaultPreset; }

        static Pal ResolvePreset(int i)
        {
            i = NormalizePreset(i);
            var p = Presets[i];
            if (p != null && !PresetIsFixed(i) && p.Adaptive && !IsDarkMode() && p.LightAlt != null) return p.LightAlt;
            return p;
        }
        public static bool PresetIsFixed(int i) { return i == 0 || i == 4; }
        public static Color PresetPreviewBg(int i) { var p = ResolvePreset(i); return p == null ? (IsDarkMode() ? H(0x1A1A20) : H(0xF7F7FA)) : p.Bg; }
        public static Color PresetPreviewSurface(int i) { var p = ResolvePreset(i); return p == null ? (IsDarkMode() ? H(0x23232B) : Color.White) : p.Surface; }
        public static Color PresetPreviewBorder(int i) { var p = ResolvePreset(i); return p == null ? (IsDarkMode() ? H(0x363642) : H(0xD5DCE6)) : p.Border; }
        public static Color PresetPreviewAccent(int i) { var p = ResolvePreset(i); return p == null ? H(0x7C6CF6) : p.Accent; }
        public static Color PresetPreviewText(int i) { var p = ResolvePreset(i); return p == null ? (IsDarkMode() ? H(0xEEEEF3) : H(0x1A1A22)) : p.Text; }
        static bool IsDarkMode() { return Mode == ThemeMode.Dark || (Mode == ThemeMode.Auto && !(Native.IsWindows && WindowsUsesLight())); }

        // ---------- Conforto ----------
        public static int TextSize = 1;     // 0 pequeno, 1 normal, 2 grande
        public static bool Compact;         // densidade da lista
        public static bool Animations = true;
        public static float FontScale { get { return TextSize == 0 ? 0.92f : TextSize == 2 ? 1.12f : 1f; } }
        public static int RowH { get { return S(Compact ? 46 : 56); } }
        public static event Action ScaleChanged;

        /// <summary>Troca a escala (DPI do monitor ou tamanho do texto) e recria as fontes.</summary>
        public static void SetScale(float scale)
        {
            if (scale < 1f) scale = 1f;
            Scale = scale;
            var oldFonts = DetachFonts();
            if (ScaleChanged != null) ScaleChanged();
            DisposeFontsDeferred(oldFonts);
        }

        public static void ResetFonts()
        {
            var oldFonts = DetachFonts();
            DisposeFontsDeferred(oldFonts);
        }

        static Font[] DetachFonts()
        {
            var old = new[] { _ui, _uiBold, _small, _title, _icon, _iconSmall, _big, _mono, _badge, _smallBold };
            _ui = _uiBold = _small = _title = _icon = _iconSmall = _big = _mono = _badge = _smallBold = null;
            return old;
        }

        static void DisposeFontsDeferred(Font[] fonts)
        {
            if (fonts == null || fonts.Length == 0) return;
            Form host = null;
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    if (f != null && !f.IsDisposed && f.IsHandleCreated) { host = f; break; }
                }
            }
            catch { }
            if (host != null)
            {
                try
                {
                    host.BeginInvoke((Action)(() => DisposeUnusedFonts(fonts)));
                    return;
                }
                catch { }
            }
            DisposeUnusedFonts(fonts);
        }

        static void DisposeUnusedFonts(Font[] fonts)
        {
            var inUse = new System.Collections.Generic.HashSet<Font>();
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    if (f != null && !f.IsDisposed) CollectUsedFonts(f, inUse);
                }
            }
            catch { }
            for (int i = 0; i < fonts.Length; i++)
            {
                var font = fonts[i];
                if (font != null && !inUse.Contains(font))
                {
                    try { font.Dispose(); } catch { }
                }
            }
        }

        static void CollectUsedFonts(Control c, System.Collections.Generic.HashSet<Font> inUse)
        {
            if (c.Font != null) inUse.Add(c.Font);
            foreach (Control child in c.Controls)
            {
                if (child != null && !child.IsDisposed) CollectUsedFonts(child, inUse);
            }
        }
        static readonly Color[] AccentPresets =
        {
            Color.FromArgb(0x34, 0xD3, 0x99), Color.Empty,
            Color.FromArgb(0x34, 0xD3, 0x99), Color.FromArgb(0xF9, 0x73, 0x16),
            Color.FromArgb(0x3B, 0x82, 0xF6), Color.FromArgb(0x8B, 0x5C, 0xF6),
            Color.FromArgb(0xEC, 0x48, 0x99), Color.FromArgb(0x06, 0xB6, 0xD4)
        };

        static Theme() { Apply(); }

        public static float Scale = 1f;

        public static void Init()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f; }
            catch { Scale = 1f; }
            if (Scale < 1f) Scale = 1f;
        }

        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static float Sf(float v) { return v * Scale; }

        // ---------------- Detecção do Windows ----------------
        public static bool WindowsUsesLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int) return (int)v != 0;
                }
            }
            catch { }
            return false;
        }

        public static Color WindowsAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    var v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int)
                    {
                        uint abgr = unchecked((uint)(int)v);
                        return Color.FromArgb((int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF));
                    }
                }
            }
            catch { }
            return AccentPresets[0];
        }

        /// <summary>Recalcula a paleta; dispara Changed se algo mudou.</summary>
        public static void Apply()
        {
            bool dark = IsDarkMode();
            var pal = ResolvePreset(Preset);
            if (pal != null) dark = pal.Dark;
            int choice = PresetIsFixed(Preset) ? 0 : AccentChoice;
            Color acc = choice == 1 ? WindowsAccent()
                : choice == 7 ? (CustomAccent.IsEmpty ? AccentPresets[7] : CustomAccent)
                : choice == 0 ? (pal != null ? pal.Accent : AccentPresets[0])
                : AccentPresets[Math.Max(0, Math.Min(AccentPresets.Length - 1, choice))];
            if (choice == 1 && acc.IsEmpty) acc = AccentPresets[0];

            Color oldBg = Bg, oldSurf = Surface, oldSel = Selected, oldAcc = Accent, oldText = Text;
            bool oldDark = IsDark;
            IsDark = dark;
            if (pal != null)
            {
                Bg = pal.Bg; Surface = pal.Surface; Surface2 = pal.Surface2; Hover = pal.Hover; Border = pal.Border;
                Text = pal.Text; SubText = pal.Sub; Faint = pal.Faint; Disabled = pal.Disabled; Pin = pal.Pin; Danger = pal.Danger;
                Scroll = dark ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(70, 0, 0, 0);
                if (choice == 0 && !pal.Selected.IsEmpty)
                {
                    Accent = pal.Accent;
                    AccentDim = pal.Accent;
                    AccentText = pal.AccentText.IsEmpty ? pal.Accent : pal.AccentText;
                    Selected = pal.Selected;
                }
                else if (dark) { Accent = Lighten(acc, 0.12f); AccentDim = acc; Selected = Blend(Bg, acc, 0.24f); AccentText = Lighten(acc, 0.38f); }
                else { Accent = acc; AccentDim = Darken(acc, 0.08f); Selected = Blend(Bg, acc, 0.14f); AccentText = Darken(acc, 0.22f); }
            }
            else if (dark)
            {
                Bg = Color.FromArgb(0x1A, 0x1A, 0x20);
                Surface = Color.FromArgb(0x23, 0x23, 0x2B);
                Surface2 = Color.FromArgb(0x2D, 0x2D, 0x37);
                Hover = Color.FromArgb(0x2A, 0x2A, 0x34);
                Border = Color.FromArgb(0x36, 0x36, 0x42);
                Text = Color.FromArgb(0xEE, 0xEE, 0xF3);
                SubText = Color.FromArgb(0xA0, 0xA0, 0xAE);
                Faint = Color.FromArgb(0x8A, 0x8A, 0x9A);
                Disabled = Color.FromArgb(0x6E, 0x6E, 0x7C);
                Pin = Color.FromArgb(0xFF, 0xC8, 0x57);
                Danger = Color.FromArgb(0xF2, 0x6D, 0x6D);
                Scroll = Color.FromArgb(80, 255, 255, 255);
                Accent = Lighten(acc, 0.18f);
                AccentDim = acc;
                Selected = Blend(Bg, acc, 0.24f);
                AccentText = Lighten(acc, 0.45f);
            }
            else
            {
                Bg = Color.FromArgb(0xF7, 0xF7, 0xFA);
                Surface = Color.White;
                Surface2 = Color.FromArgb(0xEC, 0xEC, 0xF2);
                Hover = Color.FromArgb(0xEC, 0xEC, 0xF3);
                Border = Color.FromArgb(0xDC, 0xDC, 0xE5);
                Text = Color.FromArgb(0x1A, 0x1A, 0x22);
                SubText = Color.FromArgb(0x5C, 0x5C, 0x6C);
                Faint = Color.FromArgb(0x63, 0x63, 0x6F);
                Disabled = Color.FromArgb(0x8E, 0x8E, 0x9C);
                Pin = Color.FromArgb(0xD8, 0x95, 0x00);
                Danger = Color.FromArgb(0xD0, 0x3E, 0x3E);
                Scroll = Color.FromArgb(70, 0, 0, 0);
                Accent = acc;
                AccentDim = Darken(acc, 0.08f);
                Selected = Blend(Bg, acc, 0.14f);
                AccentText = Darken(acc, 0.25f);
            }
            if ((oldBg != Bg || oldSurf != Surface || oldSel != Selected || oldAcc != Accent || oldText != Text || oldDark != IsDark) && Changed != null) Changed();
        }

        /// <summary>Contraste WCAG entre duas cores (1 = iguais, 21 = preto e branco).</summary>
        internal static double Contrast(Color a, Color b) { return IconContrast(a, b); }

        /// <summary>Pior contraste do texto secundário (Faint) contra o fundo, entre todos os temas.</summary>
        internal static double WorstFaintContrast()
        {
            double worst = 21;
            foreach (var pal in Presets)
            {
                if (pal == null) continue;
                worst = Math.Min(worst, Contrast(pal.Faint, pal.Bg));
                if (pal.LightAlt != null) worst = Math.Min(worst, Contrast(pal.LightAlt.Faint, pal.LightAlt.Bg));
            }
            return worst;
        }

        /// <summary>Cor do texto sobre a cor de destaque (escuro em destaques claros/vibrantes como Verde Menta, amarelo e cinza claro).</summary>
        public static Color OnAccent { get { var c = AccentDim; double l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; return l > 0.56 ? Color.FromArgb(0x0F, 0x12, 0x11) : Color.White; } }

        public static bool AmberDesktop { get { return IsDark && Preset == 4; } }
        /// <summary>Visual "vidro": painéis flutuantes sobre um fundo com manchas de cor (Grafite Âmbar escuro).</summary>
        public static bool Glass { get { return GlassEnabled && !SystemInformation.HighContrast; } }

        /// <summary>Cor de fundo atrás dos cartões (sem o fundo translúcido): um pouco mais escura que os cartões.</summary>
        public static Color GlassBase { get { return IsDark ? Blend(Bg, Color.Black, 0.35f) : Blend(Bg, H(0x5A6070), 0.10f); } }
        public static bool GlassEnabled = true;
        public static Color DesktopCard { get { return AmberDesktop ? H(0x191B23) : Surface; } }
        public static Color DesktopBorder { get { return AmberDesktop ? H(0x303340) : Border; } }

        public static void DrawDesktopTint(Graphics g, Rectangle bounds, float angle)
        {
            if (!AmberDesktop || Glass || bounds.Width < 2 || bounds.Height < 2) return;
            var graphite = H(0x1B1D26);
            using (var tint = new LinearGradientBrush(bounds, graphite, graphite, angle))
            {
                tint.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(205, Blend(graphite, Accent, 0.055f)),
                        Color.FromArgb(213, graphite), Color.FromArgb(223, H(0x15161E)) },
                    Positions = new[] { 0f, 0.38f, 1f }
                };
                g.FillRectangle(tint, bounds);
            }
        }

        /// <summary>Manchas de cor desfocadas atrás do vidro (âmbar em cima à esquerda, violeta à direita, verde-água embaixo).</summary>
        public static void DrawMesh(Graphics g, Rectangle r)
        {
            if (r.Width < 4 || r.Height < 4) return;
            DrawMesh(g, r, 1f);
        }

        public static void DrawMesh(Graphics g, Rectangle r, float strength)
        {
            if (r.Width < 4 || r.Height < 4 || AcrylicLevel == 0) return; // material desligado: fundo liso
            if (!IsDark) strength *= 0.55f; // nos temas claros as manchas são mais suaves
            Func<int, int> a = v => Math.Max(0, Math.Min(255, (int)(v * strength)));
            Blob(g, new RectangleF(r.X - r.Width * 0.35f, r.Y - r.Height * 0.55f, r.Width * 0.95f, r.Height * 1.25f), Color.FromArgb(a(120), Accent));
            Blob(g, new RectangleF(r.X + r.Width * 0.55f, r.Y - r.Height * 0.6f, r.Width * 0.75f, r.Height * 1.1f), Color.FromArgb(a(80), 0x8C, 0x6E, 0xFF));
            Blob(g, new RectangleF(r.X + r.Width * 0.05f, r.Y + r.Height * 0.55f, r.Width * 0.9f, r.Height * 0.9f), Color.FromArgb(a(72), 0x28, 0xC8, 0xAA));
        }

        static void Blob(Graphics g, RectangleF e, Color c)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(e);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterColor = c;
                    pg.SurroundColors = new[] { Color.FromArgb(0, c) };
                    pg.FocusScales = new PointF(0.05f, 0.05f);
                    g.FillPath(pg, path);
                }
            }
        }

        /// <summary>Nível do acrílico escolhido em Aparência (0 desligado, 1 vidro suave, 2 acrílico).</summary>
        public static int AcrylicLevel = 1;
        /// <summary>Material translúcido ligado (Vidro suave ou Acrílico). Desligado: tudo sólido, sem manchas nem granulado.</summary>
        public static bool AcrylicOn { get { return Glass && AcrylicLevel > 0; } }
        /// <summary>Vidro líquido: transparente, sem granulado, com reflexos fortes e borda que pega luz dos dois lados.</summary>
        public static bool Liquid { get { return Glass && AcrylicLevel >= 3; } }

        /// <summary>
        /// Reflexos do vidro líquido dentro de uma forma: brilho diagonal vindo de cima à esquerda, luz refletida
        /// embaixo e uma faixa clara rente à borda (a "espessura" do vidro curvando a luz).
        /// </summary>
        static void DrawLiquidLight(Graphics g, GraphicsPath path, Rectangle r)
        {
            var st = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            // brilho diagonal
            using (var lg = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.White, Color.White, 35f))
            {
                lg.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(IsDark ? 34 : 120, 255, 255, 255), Color.FromArgb(IsDark ? 8 : 34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) },
                    Positions = new[] { 0f, 0.22f, 0.45f, 1f }
                };
                g.FillRectangle(lg, r);
            }
            // luz refletida na base
            int bh = Math.Max(2, Math.Min(r.Height / 4, S(90)));
            using (var lg = new LinearGradientBrush(new Rectangle(r.X, r.Bottom - bh - 1, r.Width, bh + 2), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(IsDark ? 14 : 50, 255, 255, 255), 90f))
                g.FillRectangle(lg, r.X, r.Bottom - bh, r.Width, bh);
            // espessura: faixa clara por dentro da borda
            using (var edge = new Pen(Color.FromArgb(IsDark ? 12 : 40, 255, 255, 255), Sf(7))) g.DrawPath(edge, path);
            using (var edge = new Pen(Color.FromArgb(IsDark ? 14 : 46, 255, 255, 255), Sf(2.5f))) g.DrawPath(edge, path);
            g.Restore(st);
        }

        /// <summary>Borda do vidro líquido: clara em cima à esquerda e embaixo à direita, como luz contornando a peça.</summary>
        static void DrawLiquidRim(Graphics g, GraphicsPath path, Rectangle r)
        {
            using (var rim = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.White, Color.White, 45f))
            {
                rim.InterpolationColors = new ColorBlend
                {
                    Colors = IsDark
                        ? new[] { Color.FromArgb(120, 255, 255, 255), Color.FromArgb(18, 255, 255, 255), Color.FromArgb(18, 255, 255, 255), Color.FromArgb(70, 255, 255, 255) }
                        : new[] { Color.FromArgb(255, 255, 255, 255), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(70, 40, 50, 80), Color.FromArgb(200, 255, 255, 255) },
                    Positions = new[] { 0f, 0.4f, 0.65f, 1f }
                };
                using (var pen = new Pen(rim, Sf(1.3f))) g.DrawPath(pen, path);
            }
        }

        /// <summary>Opacidade dos cartões de vidro: quanto maior o nível, mais do fundo aparece.</summary>
        public static int GlassCardAlpha
        {
            get
            {
                int lv = Math.Max(0, Math.Min(3, AcrylicLevel));
                if (lv == 0) return 255; // material desligado: cartões sólidos
                if (lv == 3) return IsDark ? 108 : 118; // vidro líquido: o mais transparente
                if (IsDark) return lv == 2 ? 150 : 182;
                return lv == 2 ? 158 : 188;
            }
        }

        static Bitmap _grain;
        /// <summary>Granulado do acrílico: ruído fino que dá textura de material fosco.</summary>
        static Bitmap Grain
        {
            get
            {
                if (_grain != null) return _grain;
                var rnd = new Random(11);
                var b = new Bitmap(128, 128, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                for (int y = 0; y < 128; y++)
                    for (int x = 0; x < 128; x++)
                    {
                        int v = rnd.Next(2) == 0 ? 0 : 255;
                        b.SetPixel(x, y, Color.FromArgb(rnd.Next(0, 9), v, v, v));
                    }
                return _grain = b;
            }
        }

        /// <summary>Placa de acrílico que cobre toda a área: tinta translúcida, granulado e brilho no topo.</summary>
        public static void DrawAcrylicPlate(Graphics g, Rectangle r, Color fill)
        {
            if (r.Width < 2 || r.Height < 2) return;
            using (var b = new SolidBrush(Color.FromArgb(GlassCardAlpha, fill))) g.FillRectangle(b, r);
            if (Liquid)
            {
                using (var path = new GraphicsPath()) { path.AddRectangle(r); DrawLiquidLight(g, path, r); }
                return;
            }
            using (var tb = new TextureBrush(Grain, WrapMode.Tile)) g.FillRectangle(tb, r);
            int h = Math.Max(2, Math.Min(r.Height / 3, S(160)));
            using (var lg = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, h + 2), Color.FromArgb(IsDark ? 16 : 60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(lg, r.X, r.Y, r.Width, h);
        }

        /// <summary>Borda de acrílico num retângulo reto (menus): clara em cima, sumindo para baixo.</summary>
        public static void DrawAcrylicRim(Graphics g, Rectangle r)
        {
            if (r.Width < 2 || r.Height < 2) return;
            if (Liquid) { using (var path = new GraphicsPath()) { path.AddRectangle(r); DrawLiquidRim(g, path, r); } return; }
            using (var rim = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Color.White, Color.White, 90f))
            {
                rim.InterpolationColors = new ColorBlend
                {
                    Colors = IsDark
                        ? new[] { Color.FromArgb(80, 255, 255, 255), Color.FromArgb(28, 255, 255, 255), Color.FromArgb(18, 255, 255, 255) }
                        : new[] { Color.FromArgb(255, 255, 255, 255), Color.FromArgb(140, 255, 255, 255), Color.FromArgb(55, 30, 40, 70) },
                    Positions = new[] { 0f, 0.3f, 1f }
                };
                using (var pen = new Pen(rim, 1f)) g.DrawRectangle(pen, r);
            }
        }

        /// <summary>Um cartão de vidro (opaco): cantos arredondados, borda sutil e o reflexo de 1 px no topo.</summary>
        public static void DrawGlassCard(Graphics g, Rectangle r, Color fill, Color? bottomTint)
        {
            DrawGlassCard(g, r, fill, bottomTint, false);
        }

        /// <summary>
        /// Cartão de vidro. Com <paramref name="acrylic"/>, o preenchimento é translúcido: o fundo desfocado e as
        /// manchas de cor aparecem através dele, com granulado, brilho no topo e borda clara como acrílico.
        /// </summary>
        public static void DrawGlassCard(Graphics g, Rectangle r, Color fill, Color? bottomTint, bool acrylic)
        {
            if (r.Width < 4 || r.Height < 4) return;
            if (AcrylicLevel == 0) acrylic = false; // material desligado: cartão sólido
            float rad = Sf(14);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, rad))
            {
                // sombra só por fora do cartão (num cartão translúcido ela não pode escurecer o miolo)
                var clip = g.Clip;
                if (acrylic) g.SetClip(path, CombineMode.Exclude);
                using (var shadow = new SolidBrush(Color.FromArgb(IsDark ? 70 : 22, 0, 0, 0)))
                using (var sp = Round(new Rectangle(r.X, r.Y + S(3), r.Width, r.Height), rad))
                    g.FillPath(shadow, sp);
                if (acrylic) { g.Clip = clip; }
                clip.Dispose();

                using (var b = new SolidBrush(acrylic ? Color.FromArgb(GlassCardAlpha, fill) : fill)) g.FillPath(b, path);
                if (bottomTint.HasValue)
                    using (var lg = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(0, bottomTint.Value), bottomTint.Value, 90f))
                    {
                        var top = Color.FromArgb(IsDark ? 34 : 22, Accent);
                        lg.InterpolationColors = new ColorBlend { Colors = new[] { top, Color.FromArgb(0, top), Color.FromArgb(0, bottomTint.Value), bottomTint.Value }, Positions = new[] { 0f, 0.42f, 0.6f, 1f } };
                        g.FillPath(lg, path);
                    }
                if (acrylic && Liquid)
                {
                    DrawLiquidLight(g, path, r);
                    DrawLiquidRim(g, path, r);
                }
                else if (acrylic)
                {
                    using (var tb = new TextureBrush(Grain, WrapMode.Tile)) g.FillPath(tb, path);
                    // brilho difuso no terço de cima, como luz batendo no acrílico
                    var sheen = new Rectangle(r.X, r.Y, r.Width, Math.Max(2, r.Height / 3));
                    using (var lg = new LinearGradientBrush(new Rectangle(sheen.X, sheen.Y - 1, sheen.Width, sheen.Height + 2),
                        Color.FromArgb(IsDark ? 16 : 60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    {
                        var st = g.Save();
                        g.SetClip(path, CombineMode.Intersect);
                        g.FillRectangle(lg, sheen);
                        g.Restore(st);
                    }
                    // borda: mais clara em cima, sumindo para baixo (aresta do vidro pegando luz)
                    var rimRect = new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2);
                    using (var rim = new LinearGradientBrush(rimRect, Color.White, Color.White, 90f))
                    {
                        rim.InterpolationColors = new ColorBlend
                        {
                            Colors = IsDark
                                ? new[] { Color.FromArgb(70, 255, 255, 255), Color.FromArgb(22, 255, 255, 255), Color.FromArgb(14, 255, 255, 255) }
                                : new[] { Color.FromArgb(240, 255, 255, 255), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(40, 30, 40, 70) },
                            Positions = new[] { 0f, 0.35f, 1f }
                        };
                        using (var pen = new Pen(rim, 1f)) g.DrawPath(pen, path);
                    }
                }
                else
                    using (var pen = new Pen(IsDark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(30, 20, 30, 60), 1f)) g.DrawPath(pen, path);
            }
            if (!acrylic)
                using (var hl = new Pen(IsDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(230, 255, 255, 255), 1f))
                    g.DrawLine(hl, r.X + rad, r.Y + 1, r.Right - rad, r.Y + 1);
            g.SmoothingMode = old;
        }

        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        static Color Lighten(Color c, float t) { return Blend(c, Color.White, t); }
        static Color Darken(Color c, float t) { return Blend(c, Color.Black, t); }

        /// <summary>Aplica cores do tema atual nos controles nativos (TextBox, Label...).</summary>
        public static void Restyle(Control root)
        {
            foreach (Control c in root.Controls) Restyle(c);
            string role = root.Tag as string;
            if (root is TextBoxBase || root is NumericUpDown || root is ComboBox || root is ListBox)
            {
                root.BackColor = role == "searchInset" ? WStyle.SearchFill : role == "searchInput" ? Surface2 : role == "desktopCardSub" ? DesktopCard : Surface; root.ForeColor = role == "desktopCardSub" ? SubText : Text;
            }
            else if (root is Label)
            {
                root.BackColor = role == "searchCueInset" ? WStyle.SearchFill : role == "searchCue" ? Surface2 : (role == "desktopCard" || role == "desktopCardSub") ? DesktopCard : role == "surface" ? Surface : Bg;
                root.ForeColor = role == "statusOk" ? AccentText : role == "statusErr" ? Danger : role == "sub" || role == "searchCue" || role == "desktopCardSub" ? SubText : role == "searchCueInset" ? SubText : role == "faint" ? Faint : Text;
            }
            else root.BackColor = (role == "desktopCard" || role == "desktopCardSub") ? DesktopCard : role == "surface" ? Surface : Bg;
            if (root is Form) { root.ForeColor = Text; Native.ApplyFrame(root.Handle, IsDark, root is PopupForm && !((PopupForm)root).IsMaximized); }
            root.Invalidate(true);
        }

        // ---------------- Fontes ----------------
        static Font _ui, _uiBold, _small, _title, _icon, _iconSmall, _big;
        static string _fam, _famBold, _famTitle;
        static void PickFamilies()
        {
            if (_fam != null) return;
            var names = new System.Collections.Generic.HashSet<string>(FontFamily.Families.Select(f => f.Name));
            // Windows 11: fonte "Segoe UI Variable" (mais fina e nítida)
            if (names.Contains("Segoe UI Variable Text"))
            {
                _fam = "Segoe UI Variable Text";
                _famBold = names.Contains("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold" : "Segoe UI Semibold";
                _famTitle = names.Contains("Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib" : (names.Contains("Segoe UI Variable Display") ? "Segoe UI Variable Display" : _famBold);
            }
            else { _fam = "Segoe UI"; _famBold = "Segoe UI Semibold"; _famTitle = "Segoe UI Semibold"; }
        }
        static Font F(string fam, float px, FontStyle st = FontStyle.Regular) { PickFamilies(); return new Font(fam, Sf(px * FontScale), st, GraphicsUnit.Pixel); }
        public static Font Ui { get { PickFamilies(); return _ui ?? (_ui = F(_fam, 13.5f)); } }
        public static Font UiBold { get { PickFamilies(); return _uiBold ?? (_uiBold = F(_famBold, 13.5f)); } }
        public static Font Small { get { PickFamilies(); return _small ?? (_small = new Font(_fam, Sf(Math.Max(11.5f, 12f * FontScale)), FontStyle.Regular, GraphicsUnit.Pixel)); } }
        public static Font Title { get { PickFamilies(); return _title ?? (_title = F(_famTitle, 18f)); } }
        public static Font Big { get { PickFamilies(); return _big ?? (_big = F(_fam, 22f)); } }
        public static Font Mono { get { return _mono ?? (_mono = new Font(HasFont("Cascadia Mono") ? "Cascadia Mono" : "Consolas", Sf(12.5f * FontScale), FontStyle.Regular, GraphicsUnit.Pixel)); } }
        static Font _mono, _badge, _smallBold;
        public static Font SmallBold { get { PickFamilies(); return _smallBold ?? (_smallBold = new Font(_famBold, Sf(Math.Max(11.5f, 12f * FontScale)), FontStyle.Regular, GraphicsUnit.Pixel)); } }
        public static Font BadgeFont { get { return _badge ?? (_badge = new Font("Segoe UI", Sf(Math.Max(10f, 10f * FontScale)), FontStyle.Bold, GraphicsUnit.Pixel)); } }
        static bool HasFont(string n) { foreach (var f in FontFamily.Families) if (f.Name == n) return true; return false; }

        static string IconFamily()
        {
            foreach (var f in FontFamily.Families)
                if (f.Name == "Segoe Fluent Icons") return f.Name;
            return "Segoe MDL2 Assets";
        }
        public static Font Icon { get { return _icon ?? (_icon = new Font(IconFamily(), Sf(14f), FontStyle.Regular, GraphicsUnit.Pixel)); } }
        public static Font IconSmall { get { return _iconSmall ?? (_iconSmall = new Font(IconFamily(), Sf(11f), FontStyle.Regular, GraphicsUnit.Pixel)); } }

        // Glifos (Segoe Fluent Icons / MDL2)
        public const string GText = "", GLink = "", GFolder = "", GFolderOpen = "", GDoc = "",
            GSettings = "", GPin = "", GClock = "", GUp = "", GChevron = "", GAdd = "",
            GImage = "", GFiles = "", GHome = "", GPause = "", GSearch = "";

        // ---------------- Desenho (com cache de Brush/Pen para zero gargalo no GDI+) ----------------
        static readonly System.Collections.Generic.Dictionary<int, SolidBrush> _brushes = new System.Collections.Generic.Dictionary<int, SolidBrush>();
        static readonly System.Collections.Generic.Dictionary<long, Pen> _pens = new System.Collections.Generic.Dictionary<long, Pen>();

        public static SolidBrush BrushOf(Color c)
        {
            int key = c.ToArgb();
            SolidBrush b;
            if (!_brushes.TryGetValue(key, out b))
            {
                if (_brushes.Count >= 96) { foreach (var v in _brushes.Values) v.Dispose(); _brushes.Clear(); }
                _brushes[key] = b = new SolidBrush(c);
            }
            return b;
        }

        public static Pen PenOf(Color c, float width = 1f)
        {
            long key = ((long)(uint)c.ToArgb() << 16) | (uint)Math.Max(1, (int)Math.Round(width * 10f));
            Pen p;
            if (!_pens.TryGetValue(key, out p))
            {
                if (_pens.Count >= 96) { foreach (var v in _pens.Values) v.Dispose(); _pens.Clear(); }
                _pens[key] = p = new Pen(c, width);
            }
            return p;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            if (d <= 0 || r.Width <= 0 || r.Height <= 0) { p.AddRectangle(r); return p; }
            d = Math.Min(d, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            using (var p = Round(r, radius)) g.FillPath(BrushOf(c), p);
        }

        public static void DrawRound(Graphics g, Color c, RectangleF r, float radius, float width = 1f)
        {
            using (var p = Round(r, radius)) g.DrawPath(PenOf(c, width), p);
        }

        public static void FillAndDrawRound(Graphics g, Color fill, Color border, RectangleF r, float radius, float width = 1f)
        {
            using (var p = Round(r, radius))
            {
                g.FillPath(BrushOf(fill), p);
                g.DrawPath(PenOf(border, width), p);
            }
        }

        /// <summary>Linha luminosa sutil no topo (estética Linear / Raycast no tema escuro).</summary>
        internal static void DrawSubmenuChevron(Graphics graphics, float x, float y, int direction, bool active)
        {
            var state = graphics.Save();
            Smooth(graphics);
            if (active)
                FillRound(graphics, Color.FromArgb(IsDark ? 42 : 28, Accent),
                    new RectangleF(x - Sf(8), y - Sf(8), Sf(16), Sf(16)), Sf(5));
            float dx = Sf(2.4f), dy = Sf(3.7f);
            using (var pen = new Pen(active ? AccentText : SubText, Sf(1.6f))
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                graphics.DrawLines(pen, new[] {
                    new PointF(x - direction * dx, y - dy), new PointF(x + direction * dx, y),
                    new PointF(x - direction * dx, y + dy)
                });
            graphics.Restore(state);
        }

        static double LinearColor(int component)
        {
            double value = component / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color color)
        {
            return 0.2126 * LinearColor(color.R) + 0.7152 * LinearColor(color.G) + 0.0722 * LinearColor(color.B);
        }

        internal static double IconContrast(Color ink, Color background)
        {
            double a = Luminance(ink), b = Luminance(background);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        internal static void NavigationIconColors(string glyph, bool active, bool hover, out Color tile, out Color ink)
        {
            if (SystemInformation.HighContrast)
            {
                tile = active ? SystemColors.Highlight : SystemColors.Window;
                ink = active ? SystemColors.HighlightText : SystemColors.WindowText;
                return;
            }

            int hue;
            switch (glyph)
            {
                case "history": case "capture-settings": hue = 0x559DFC; break;
                case "templates": case "folder": hue = 0xE3A857; break;
                case "emoji": hue = 0xF0BE52; break;
                case "symbols": case "palette": hue = 0xAE89EF; break;
                case "privacy": case "info": hue = 0x42B8A4; break;
                default: hue = 0; break;
            }

            Color shade = Accent;
            if (hue != 0 && Preset != 2 && Preset != 3) shade = Blend(H(hue), Accent, 0.46f);
            if (active) shade = Accent;
            tile = Blend(hover ? Hover : Surface2, shade, active ? 0.26f : hover ? 0.20f : 0.14f);
            ink = active ? AccentText : Blend(shade, Text, IsDark ? 0.42f : 0.58f);
            if (IconContrast(ink, tile) < 3)
                ink = IconContrast(Color.Black, tile) > IconContrast(Color.White, tile) ? Color.Black : Color.White;
        }

        internal static void DrawNavigationSelection(Graphics graphics, RectangleF bounds, bool selected, bool hovered)
        {
            if (selected)
                FillAndDrawRound(graphics, Selected, Blend(DesktopBorder, Accent, 0.38f), bounds, Sf(7));
            else if (hovered)
                FillRound(graphics, Hover, bounds, Sf(8));
        }

        public static void DrawTopAccentGlow(Graphics g, int width, int y = 0)
        {
            if (!IsDark || width < 40) return;
            var r = new Rectangle(1, y, width - 2, Math.Max(1, S(2)));
            using (var br = new LinearGradientBrush(r, Color.Transparent, Color.Transparent, 0f))
            {
                var cb = new ColorBlend(3);
                cb.Colors = new[] { Color.FromArgb(0, Accent), Color.FromArgb(145, Accent), Color.FromArgb(0, Accent) };
                cb.Positions = new[] { 0f, 0.5f, 1f };
                br.InterpolationColors = cb;
                g.FillRectangle(br, r);
            }
        }

        public static void Text1(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags extra = 0)
        {
            TextRenderer.DrawText(g, s, f, r, c,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.PreserveGraphicsClipping | extra);
        }

        public static void Glyph(Graphics g, string glyph, Rectangle r, Color c, Font f = null)
        {
            if (DrawOutlineIcon(g, glyph, r, c, f ?? Icon)) return;
            TextRenderer.DrawText(g, glyph, f ?? Icon, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        static bool DrawOutlineIcon(Graphics g, string glyph, Rectangle bounds, Color color, Font font)
        {
            switch (glyph)
            {
                case GFolder: case GFolderOpen: glyph = "folder"; break;
                case "\uE76E": case "\uE899": glyph = "emoji"; break;
                case GClock: glyph = "clock"; break;
                case GSettings: glyph = "settings"; break;
                case "\uE722": glyph = "camera"; break;
                case GDoc: glyph = "notes"; break;
                case GImage: glyph = "image"; break;
                case "\uE74D": glyph = "trash"; break;
                case "\uE8A7": glyph = "window"; break;
                case "clock": case "folder": case "emoji": case "symbols": case "appearance":
                case "menu": case "privacy": case "camera": case "notes": case "info": case "settings": case "gear":
                case "history": case "templates": case "palette": case "capture-settings": break;
                default: return false;
            }

            float size = Math.Min(Math.Min(bounds.Width - 1, bounds.Height - 1), font.Height);
            if (size < 2) return true;
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(bounds.X + (bounds.Width - size) / 2f, bounds.Y + (bounds.Height - size) / 2f);
                g.ScaleTransform(size / 20f, size / 20f);
                using (var pen = new Pen(color, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    switch (glyph)
                    {
                        case "folder":
                            g.DrawPolygon(pen, new[] { new Point(2,5), new Point(8,5), new Point(10,7), new Point(18,7), new Point(18,16), new Point(2,16) }); break;
                        case "emoji":
                            g.DrawEllipse(pen, 2, 2, 16, 16);
                            g.DrawArc(pen, 5.7f, 8, 8.6f, 6.5f, 18, 144);
                            using (var pupils = new SolidBrush(color))
                            {
                                g.FillEllipse(pupils, 6, 6, 2, 2);
                                g.FillEllipse(pupils, 12, 6, 2, 2);
                            }
                            break;
                        case "history":
                            g.DrawArc(pen, 2.4f, 2.4f, 15.2f, 15.2f, 199, 307);
                            g.DrawLines(pen, new[] { new PointF(2, 4), new PointF(2, 8), new PointF(6, 8) });
                            g.DrawLines(pen, new[] { new PointF(10, 5.4f), new PointF(10, 10), new PointF(13.3f, 12) });
                            break;
                        case "templates":
                            g.DrawLines(pen, new[] { new Point(6, 3), new Point(16, 3), new Point(18, 5), new Point(18, 14) });
                            g.DrawRectangle(pen, 2.5f, 6, 12.5f, 11.5f);
                            g.DrawLine(pen, 5.2f, 10, 12, 10);
                            g.DrawLine(pen, 5.2f, 13.5f, 9.5f, 13.5f);
                            break;
                        case "palette":
                            using (var outline = new GraphicsPath())
                            {
                                outline.AddBezier(9, 2, 2, 2, 0, 10, 4, 15);
                                outline.AddBezier(4, 15, 7, 19, 13, 18, 12, 14);
                                outline.AddBezier(12, 14, 11, 11, 17, 13, 18, 9);
                                outline.AddBezier(18, 9, 19, 5, 14, 2, 9, 2);
                                outline.CloseFigure();
                                g.DrawPath(pen, outline);
                            }
                            g.DrawEllipse(pen, 5, 6.5f, 1, 1);
                            g.DrawEllipse(pen, 9, 4.5f, 1, 1);
                            g.DrawEllipse(pen, 13, 6, 1, 1);
                            break;
                        case "capture-settings":
                            g.DrawLines(pen, new[] { new Point(2, 7), new Point(2, 2), new Point(7, 2) });
                            g.DrawLines(pen, new[] { new Point(13, 2), new Point(18, 2), new Point(18, 7) });
                            g.DrawLines(pen, new[] { new Point(2, 13), new Point(2, 18), new Point(7, 18) });
                            g.DrawLines(pen, new[] { new Point(13, 18), new Point(18, 18), new Point(18, 13) });
                            g.DrawEllipse(pen, 6.5f, 6.5f, 7, 7);
                            break;
                        case "clock":
                            g.DrawEllipse(pen, 2, 2, 16, 16);
                            g.DrawLines(pen, new[] { new Point(10,5), new Point(10,10), new Point(14,10) }); break;
                        case "symbols":
                            g.DrawEllipse(pen, 2.6f, 2.6f, 5.4f, 5.4f);
                            g.DrawPolygon(pen, new[] { new Point(14, 2), new Point(18, 6), new Point(14, 10), new Point(10, 6) });
                            g.DrawPolygon(pen, new[] { new Point(5, 11), new Point(9, 17), new Point(2, 17) });
                            g.DrawLine(pen, 11.7f, 14.6f, 17.7f, 14.6f);
                            g.DrawLine(pen, 14.7f, 11.6f, 14.7f, 17.6f);
                            break;
                        case "appearance":
                            g.DrawEllipse(pen, 2, 2, 16, 16); g.DrawArc(pen, 6, 6, 8, 8, -90, 180);
                            g.DrawLine(pen, 10, 6, 10, 14); break;
                        case "menu":
                            for (int y = 5; y <= 15; y += 5) { g.DrawLine(pen, 3, y, 4, y); g.DrawLine(pen, 7, y, 17, y); } break;
                        case "privacy":
                            g.DrawPolygon(pen, new[] { new Point(10,2), new Point(17,5), new Point(16,12), new Point(10,18), new Point(4,12), new Point(3,5) });
                            g.DrawLines(pen, new[] { new Point(7,10), new Point(9,12), new Point(13,8) }); break;
                        case "camera":
                            g.DrawPolygon(pen, new[] { new Point(2,6), new Point(6,6), new Point(8,4), new Point(12,4), new Point(14,6), new Point(18,6), new Point(18,16), new Point(2,16) });
                            g.DrawEllipse(pen, 7, 7.5f, 6, 6); break;
                        case "notes":
                            g.DrawPolygon(pen, new[] { new Point(4,2), new Point(12,2), new Point(16,6), new Point(16,18), new Point(4,18) });
                            g.DrawLines(pen, new[] { new Point(12,2), new Point(12,6), new Point(16,6) });
                            g.DrawLine(pen, 7, 10, 13, 10); g.DrawLine(pen, 7, 14, 13, 14); break;
                        case "info":
                            g.DrawEllipse(pen, 2, 2, 16, 16);
                            g.DrawLine(pen, 10, 6, 10, 6.4f); g.DrawLine(pen, 10, 9, 10, 14); break;
                        case "gear":
                            var teeth = new PointF[32];
                            for (int i = 0; i < teeth.Length; i++)
                            {
                                double angle = (i + 0.5) * Math.PI / 16;
                                float radius = i % 4 == 0 || i % 4 == 3 ? 7f : 9f;
                                teeth[i] = new PointF(10 + (float)Math.Cos(angle) * radius, 10 + (float)Math.Sin(angle) * radius);
                            }
                            g.DrawPolygon(pen, teeth);
                            g.DrawEllipse(pen, 7, 7, 6, 6);
                            break;
                        case "settings":
                            for (int y = 5; y <= 15; y += 5)
                            {
                                int x = y == 10 ? 13 : 7;
                                g.DrawLine(pen, 2, y, x - 2, y); g.DrawLine(pen, x + 2, y, 18, y);
                                g.DrawEllipse(pen, x - 2, y - 2, 4, 4);
                            }
                            break;
                        case "image":
                            g.DrawRectangle(pen, 2, 3, 16, 14); g.DrawEllipse(pen, 5, 6, 3, 3);
                            g.DrawLines(pen, new[] { new Point(3,15), new Point(8,11), new Point(11,13), new Point(14,9), new Point(17,12) }); break;
                        case "trash":
                            g.DrawLines(pen, new[] { new Point(5,6), new Point(6,17), new Point(14,17), new Point(15,6) });
                            g.DrawLine(pen, 3, 6, 17, 6); g.DrawLine(pen, 8, 3, 12, 3);
                            g.DrawLine(pen, 9, 9, 9, 14); g.DrawLine(pen, 11, 9, 11, 14); break;
                        case "window":
                            g.DrawRectangle(pen, 2, 4, 16, 12); g.DrawLine(pen, 2, 8, 18, 8); break;
                    }
                }
            }
            finally { g.Restore(state); }
            return true;
        }

        public static void Smooth(Graphics g)
        {
            if (Native.IsWindows && SystemInformation.FontSmoothingType == 2)
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        }

        public static RectangleF ScrollbarThumbRect(Size client, int content, int scroll, bool expanded)
        {
            if (content <= client.Height || client.Height <= S(16)) return RectangleF.Empty;
            float pad = S(4);
            float trackH = Math.Max(1f, client.Height - pad * 2f);
            float thumbH = Math.Max(S(32), trackH * client.Height / content);
            float maxScroll = Math.Max(1f, content - client.Height);
            float ratio = Math.Max(0f, Math.Min(1f, scroll / maxScroll));
            float y = pad + (trackH - thumbH) * ratio;
            float w = expanded ? S(8) : S(6);
            return new RectangleF(client.Width - w - S(3), y, w, thumbH);
        }

        public static void Scrollbar(Graphics g, Size client, int content, int scroll)
        {
            Scrollbar(g, client, content, scroll, false, false);
        }

        public static void Scrollbar(Graphics g, Size client, int content, int scroll, bool hover, bool dragging)
        {
            if (content <= client.Height || client.Height <= S(16)) return;
            bool active = hover || dragging;
            var thumb = ScrollbarThumbRect(client, content, scroll, active);
            if (thumb.IsEmpty) return;
            float pad = S(4);
            float tw = active ? S(8) : S(6);
            var track = new RectangleF(client.Width - tw - S(3), pad, tw, Math.Max(1f, client.Height - pad * 2f));
            Color trackCol = Color.FromArgb(active ? (IsDark ? 55 : 42) : (IsDark ? 26 : 20), Blend(Border, Accent, 0.25f));
            FillRound(g, trackCol, track, tw / 2f);
            Color thumbCol = dragging ? Accent
                : hover ? Color.FromArgb(225, Accent)
                : Blend(Scroll, Accent, IsDark ? 0.48f : 0.40f);
            FillRound(g, thumbCol, thumb, tw / 2f);
        }

        /// <summary>
        /// Ícone do app: prancheta em traço sobre um quadrado arredondado, nas cores do tema atual
        /// (Verde Menta, Grafite Âmbar, Preto, Branco ou o destaque escolhido). Vetor, nítido em qualquer tamanho.
        /// </summary>
        public static Bitmap AppBitmap(int size) { return AppBitmap(size, Accent, IsDark); }

        /// <summary>Chave que muda quando o ícone muda (cor do destaque e claro/escuro).</summary>
        public static string AppIconKey { get { return Accent.ToArgb().ToString("X8") + (IsDark ? "d" : "l"); } }

        public static Bitmap AppBitmap(int size, Color accent, bool dark)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            Color bg1 = dark ? Blend(H(0x1E2028), accent, 0.14f) : Color.White;
            Color bg2 = dark ? Blend(H(0x0A0B0F), accent, 0.05f) : H(0xE6EBF2);
            Color acc = accent;
            Color acc2 = dark ? Blend(accent, Color.White, 0.55f) : Blend(accent, Color.White, 0.45f);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                bool tiny = size <= 24;
                // grade de 64 unidades; nos tamanhos pequenos o quadrado ocupa tudo e o traço engrossa para continuar legível
                float s = size / 64f;
                var tile = tiny ? new RectangleF(0, 0, size, size) : new RectangleF(4 * s, 4 * s, 56 * s, 56 * s);
                float radius = tiny ? size * 0.26f : 16 * s;
                using (var p = Round(tile, radius))
                {
                    using (var br = new LinearGradientBrush(new RectangleF(tile.X, tile.Y - 1, tile.Width, tile.Height + 2), bg1, bg2, 90f)) g.FillPath(br, p);
                    if (!tiny || !dark)
                        using (var pen = new Pen(Color.FromArgb(dark ? 90 : 120, acc), Math.Max(1f, s))) g.DrawPath(pen, p);
                }
                float k = tiny ? size / 52f : s; // nos pequenos o desenho cresce um pouco dentro do quadrado
                float ox = tiny ? (size - 64 * k) / 2f : 0, oy = tiny ? (size - 64 * k) / 2f + k * 1.5f : 0;
                Func<float, float> X = v => ox + v * k, Y = v => oy + v * k;
                float stroke = Math.Max(tiny ? 1.6f : 1.2f, 3.5f * k);
                // prancheta
                using (var p = Round(new RectangleF(X(18), Y(17), 28 * k, 33 * k), 6 * k))
                using (var pen = new Pen(acc, stroke) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, p);
                // presilha
                using (var p = Round(new RectangleF(X(25), Y(12.5f), 14 * k, 8 * k), 3 * k))
                using (var b = new SolidBrush(acc)) g.FillPath(b, p);
                // linhas de texto
                using (var pen = new Pen(acc2, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, X(24), Y(31), X(40), Y(31));
                    g.DrawLine(pen, X(24), Y(39), X(34), Y(39));
                }
            }
            return bmp;
        }

        static void WriteDib(System.IO.Stream ms, Bitmap b)
        {
            int w = b.Width, h = b.Height;
            var w8 = new System.IO.BinaryWriter(ms);
            w8.Write(40); w8.Write(w); w8.Write(h * 2); w8.Write((short)1); w8.Write((short)32);
            w8.Write(0); w8.Write(w * h * 4); w8.Write(0); w8.Write(0); w8.Write(0); w8.Write(0);
            for (int y = h - 1; y >= 0; y--)
                for (int x = 0; x < w; x++)
                {
                    var c = b.GetPixel(x, y);
                    w8.Write(c.B); w8.Write(c.G); w8.Write(c.R); w8.Write(c.A);
                }
            int maskRow = ((w + 31) / 32) * 4;
            w8.Write(new byte[maskRow * h]);
            w8.Flush();
        }

        /// <summary>Grava um .ico com vários tamanhos (PNG por dentro, aceito pelo Windows Vista em diante).</summary>
        public static void SaveAppIcon(string path, Color accent, bool dark)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            var parts = new System.Collections.Generic.List<byte[]>();
            foreach (int sz in sizes)
                using (var b = AppBitmap(sz, accent, dark))
                using (var ms = new System.IO.MemoryStream())
                {
                    if (sz >= 256) b.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    else WriteDib(ms, b); // tamanhos menores no formato clássico (aceito por qualquer ferramenta)
                    parts.Add(ms.ToArray());
                }
            using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Create, System.IO.FileAccess.Write))
            using (var w = new System.IO.BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(parts[i].Length); w.Write(offset);
                    offset += parts[i].Length;
                }
                foreach (var png in parts) w.Write(png);
            }
        }
    }
}
