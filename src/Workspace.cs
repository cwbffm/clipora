using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Peças da janela principal no estilo "área de trabalho em vidro": ícones de traço, fontes,
    /// cores derivadas do tema e os cartões (lateral, cabeçalho da lista e barra de status).
    /// </summary>
    internal static class WStyle
    {
        static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
        static float _fontScale;

        /// <summary>Fonte da interface em pixels (como no design), na escala atual.</summary>
        public static Font Font(float px, bool bold)
        {
            if (Math.Abs(_fontScale - Theme.Scale) > 0.001f)
            {
                foreach (var f in Fonts.Values) f.Dispose();
                Fonts.Clear();
                _fontScale = Theme.Scale;
            }
            string key = px.ToString(System.Globalization.CultureInfo.InvariantCulture) + (bold ? "b" : "");
            Font font;
            if (!Fonts.TryGetValue(key, out font))
            {
                var family = (bold ? Theme.UiBold : Theme.Ui).FontFamily;
                font = new Font(family, Theme.Sf(px * Theme.FontScale), FontStyle.Regular, GraphicsUnit.Pixel);
                Fonts[key] = font;
            }
            return font;
        }

        // cores do design, adaptadas ao tema (claro ou escuro)
        public static Color Muted { get { return Theme.Blend(Theme.Text, Theme.SubText, 0.55f); } }
        /// <summary>Rótulos de seção em maiúsculas pequenas: tom secundário, com contraste de pelo menos 4,5:1.</summary>
        public static Color Label { get { return Theme.SubText; } }
        public static Color HoverFill { get { return Theme.IsDark ? Color.FromArgb(13, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0); } }
        public static Color ButtonHover { get { return Theme.IsDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0); } }
        public static Color Hairline { get { return Theme.IsDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0); } }
        public static Color SoftLine { get { return Theme.IsDark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0); } }
        public static Color AccentSoft { get { return Color.FromArgb(Theme.IsDark ? 41 : 34, Theme.Accent); } }
        public static Color AccentLine { get { return Color.FromArgb(Theme.IsDark ? 77 : 90, Theme.Accent); } }
        public static Color Inset { get { return Theme.IsDark ? Color.FromArgb(115, 10, 12, 18) : Color.FromArgb(150, 255, 255, 255); } }
        /// <summary>Fundo do campo de busca da barra superior (mais escuro que o cartão, como no design).</summary>
        public static Color SearchFill { get { return Theme.IsDark ? Theme.Blend(Theme.Bg, Color.Black, 0.38f) : Color.White; } }
        public static Color Ok { get { return Color.FromArgb(0x3D, 0xDC, 0x97); } }
        public static Color Warn { get { return Color.FromArgb(0xF5, 0xB5, 0x44); } }

        /// <summary>Tom mais claro do destaque (fim do degradê dos botões principais).</summary>
        public static Color AccentLight
        {
            get
            {
                var a = Theme.Accent;
                Func<int, int> f = v => Math.Min(255, (int)Math.Round(v + (255 - v) * 0.35));
                return Color.FromArgb(f(a.R), f(a.G), f(a.B));
            }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Botão principal do design: degradê do destaque, brilho no topo e sombra colorida.</summary>
        public static void PrimaryButton(Graphics g, RectangleF r, bool hover, bool down) { PrimaryButton(g, r, hover, down, true, Theme.Sf(10)); }

        public static void PrimaryButton(Graphics g, RectangleF r, bool hover, bool down, bool withGlow, float radius)
        {
            if (withGlow && !down)
                using (var glow = Round(new RectangleF(r.X + Theme.Sf(2), r.Y + Theme.Sf(4), r.Width - Theme.Sf(4), r.Height), radius))
                using (var b = new SolidBrush(Color.FromArgb(hover ? 70 : 48, Theme.Accent))) g.FillPath(b, glow);
            using (var path = Round(r, radius))
            using (var br = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2),
                Theme.Accent, AccentLight, 35f))
            {
                if (hover && !down) br.SetSigmaBellShape(0.9f, 0.85f);
                g.FillPath(br, path);
                using (var shine = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                    g.DrawLine(shine, r.X + radius, r.Y + 0.5f, r.Right - radius, r.Y + 0.5f);
            }
        }

        /// <summary>Texto sobre o botão principal (escuro, como no design).</summary>
        public static Color OnPrimary { get { return Theme.OnAccent; } }

        /// <summary>Faixa de tinta do cartão lateral: destaque em cima, verde-água embaixo (como no design).</summary>
        public static void SideTint(Graphics g, Rectangle r, float radius)
        {
            if (r.Width < 4 || r.Height < 4) return;
            using (var path = Round(r, radius))
            using (var br = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Color.Transparent, Color.Transparent, 90f))
            {
                int top = Theme.IsDark ? 41 : 26, bottom = Theme.IsDark ? 26 : 16;
                br.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(top, Theme.Accent), Color.FromArgb(0, Theme.Accent), Color.FromArgb(0, 0x28, 0xC8, 0xAA), Color.FromArgb(bottom, 0x28, 0xC8, 0xAA) },
                    Positions = new[] { 0f, 0.45f, 0.55f, 1f }
                };
                g.FillPath(br, path);
            }
        }

        /// <summary>Bloco do tipo (34 px): fundo tingido pela cor do tipo e o símbolo dele; imagens e cores mostram a miniatura.</summary>
        public static void TypeTile(Graphics g, ClipItem it, ClipType type, Rectangle box, float radius = 10f)
        {
            string f = type.Filter ?? "";
            if (it.Kind == ClipKind.Image || !type.Swatch.IsEmpty)
            {
                ClipTypes.DrawIcon(g, it, type, box);
                return;
            }
            Color c = f == "texto" ? Theme.Text : type.Color;
            using (var path = WStyle.Round(new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1, box.Height - 1), Theme.Sf(radius)))
            {
                using (var b = new SolidBrush(f == "texto" ? (Theme.IsDark ? Color.FromArgb(15, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0)) : Color.FromArgb(Theme.IsDark ? 36 : 30, c))) g.FillPath(b, path);
                using (var pen = new Pen(WStyle.Hairline, 1f)) g.DrawPath(pen, path);
            }
            string glyph;
            switch (f)
            {
                case "texto": glyph = "Aa"; break;
                case "codigo": glyph = "</>"; break;
                case "link": glyph = "↗"; break;
                case "email": glyph = "@"; break;
                case "sensivel": glyph = "•••"; break;
                case "imagem": glyph = "▣"; break;
                default: glyph = "◧"; break;
            }
            Color ink = f == "texto" ? Theme.Blend(Theme.Text, Theme.SubText, 0.2f) : Theme.IsDark ? Theme.Blend(c, Color.White, 0.35f) : Theme.Blend(c, Color.Black, 0.25f);
            TextRenderer.DrawText(g, glyph, WStyle.Font(box.Height < Theme.S(30) ? 11f : 12f, true), box, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        public static void Dot(Graphics g, PointF c, Color color, float size)
        {
            float ring = Theme.Sf(3);
            using (var b = new SolidBrush(Color.FromArgb(56, color)))
                g.FillEllipse(b, c.X - size / 2 - ring, c.Y - size / 2 - ring, size + ring * 2, size + ring * 2);
            using (var b = new SolidBrush(color)) g.FillEllipse(b, c.X - size / 2, c.Y - size / 2, size, size);
        }

        /// <summary>Rótulo do tipo em caixa normal ("CODE" vira "Code"), como nas fichas do design.</summary>
        public static string Nice(string label)
        {
            if (string.IsNullOrEmpty(label) || label.Any(char.IsLower)) return label;
            var c = System.Globalization.CultureInfo.CurrentUICulture;
            return label.Substring(0, 1).ToUpper(c) + label.Substring(1).ToLower(c);
        }

        public static string ShortAgo(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalSeconds < 60) return I18n.T("agora");
            if (d.TotalMinutes < 60) return I18n.F("{0} min", (int)d.TotalMinutes);
            if (d.TotalHours < 24) return I18n.F("{0} h", (int)d.TotalHours);
            return t.ToString("dd/MM");
        }
    }

    /// <summary>Ícones de traço do design (grade de 24 unidades, traço 2).</summary>
    internal static class WIcons
    {
        public static void Draw(Graphics g, string name, RectangleF r, Color color, float stroke = 2f)
        {
            float size = Math.Min(r.Width, r.Height);
            if (size < 3) return;
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(r.X + (r.Width - size) / 2f, r.Y + (r.Height - size) / 2f);
                g.ScaleTransform(size / 24f, size / 24f);
                using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var fill = new SolidBrush(color))
                    Shape(g, name, pen, fill);
            }
            finally { g.Restore(state); }
        }

        internal static Color DetailInk(Color neutral, Color background)
        {
            if (SystemInformation.HighContrast) return neutral;
            return Theme.IconContrast(Theme.Accent, background) >= 3 ? Theme.Accent
                : Theme.IconContrast(Theme.AccentText, background) >= 3 ? Theme.AccentText : neutral;
        }

        internal static void DrawDuotone(Graphics g, string name, RectangleF r, Color neutral, Color detail)
        {
            float size = Math.Min(r.Width, r.Height);
            if (size < 3) return;
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(r.X + (r.Width - size) / 2f, r.Y + (r.Height - size) / 2f);
                g.ScaleTransform(size / 24f, size / 24f);
                using (var pen = new Pen(neutral, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var accent = new Pen(detail, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    NavigationShape(g, name, pen, accent);
            }
            finally { g.Restore(state); }
        }

        static void NavigationShape(Graphics g, string name, Pen pen, Pen accent)
        {
            switch (name)
            {
                case "history":
                    g.DrawArc(pen, 3, 3, 18, 18, 228, 300);
                    g.DrawLines(accent, new[] { new PointF(3, 3), new PointF(3, 8), new PointF(8, 8) });
                    g.DrawLines(pen, new[] { new PointF(12, 7), new PointF(12, 12), new PointF(15, 14) });
                    break;
                case "templates":
                    Theme.DrawRound(g, pen.Color, new RectangleF(3, 3, 13, 14), 2, 2);
                    DrawDocument(g, accent, pen, 8, 7);
                    break;
                case "emoji":
                    g.DrawEllipse(pen, 3, 3, 18, 18);
                    g.DrawArc(accent, 8, 10, 8, 6, 20, 140);
                    g.FillEllipse(pen.Brush, 8, 8, 2, 2);
                    g.FillEllipse(pen.Brush, 14, 8, 2, 2);
                    break;
                case "symbols":
                    g.FillPolygon(pen.Brush, new[] { new PointF(7, 2), new PointF(12, 7), new PointF(7, 12), new PointF(2, 7) });
                    g.DrawEllipse(accent, 15, 4, 6, 6);
                    g.DrawLine(accent, 12, 14, 12, 22);
                    g.DrawLine(accent, 8, 18, 16, 18);
                    break;
                case "settings":
                    for (int i = 0; i < 3; i++)
                    {
                        int knob = i == 1 ? 16 : i == 0 ? 10 : 7;
                        int y = 5 + i * 7;
                        g.DrawLine(pen, 3, y, knob - 2, y);
                        g.DrawLine(pen, knob + 2, y, 21, y);
                        g.FillEllipse(accent.Brush, knob - 2.5f, y - 2.5f, 5, 5);
                    }
                    break;
                case "palette":
                    using (var path = new GraphicsPath())
                    {
                        path.AddBezier(12, 3, 2, 3, 0, 15, 6, 19);
                        path.AddBezier(6, 19, 10, 22, 13, 21, 13, 18);
                        path.AddBezier(13, 18, 13, 15, 14, 14, 18, 14);
                        path.AddBezier(18, 14, 24, 14, 22, 3, 12, 3);
                        path.CloseFigure();
                        g.DrawPath(pen, path);
                    }
                    g.FillEllipse(pen.Brush, 6, 9, 3, 3);
                    g.FillEllipse(pen.Brush, 10, 6, 3, 3);
                    g.FillEllipse(accent.Brush, 15, 7, 3, 3);
                    break;
                case "menu":
                    Theme.DrawRound(g, pen.Color, new RectangleF(2, 5, 20, 14), 3, 2);
                    g.FillPolygon(accent.Brush, new[] { new PointF(12, 7), new PointF(8, 13), new PointF(12, 13),
                        new PointF(11, 17), new PointF(16, 11), new PointF(12, 11) });
                    break;
                case "privacy":
                    g.DrawPolygon(pen, new[] { new PointF(12, 2), new PointF(20, 6), new PointF(19, 15),
                        new PointF(16, 19), new PointF(12, 22), new PointF(8, 19), new PointF(5, 15), new PointF(4, 6) });
                    g.DrawArc(accent, 9.5f, 7, 5, 6, 180, 180);
                    Theme.FillRound(g, accent.Color, new RectangleF(8, 11, 8, 6), 1);
                    break;
                case "folder":
                    g.DrawLines(pen, new[] { new PointF(9, 19), new PointF(3, 19), new PointF(3, 5), new PointF(9, 5),
                        new PointF(11, 7), new PointF(20, 7), new PointF(20, 9) });
                    DrawDocument(g, accent, pen, 9, 9);
                    break;
                case "capture-settings":
                    for (int i = 0; i < 4; i++)
                    {
                        var state = g.Save();
                        g.TranslateTransform(12, 12);
                        g.RotateTransform(i * 90);
                        g.DrawLines(pen, new[] { new PointF(-9, -5), new PointF(-9, -9), new PointF(-5, -9) });
                        g.Restore(state);
                    }
                    g.FillEllipse(accent.Brush, 9, 9, 6, 6);
                    break;
                case "info":
                    g.DrawEllipse(pen, 3, 3, 18, 18);
                    g.FillEllipse(accent.Brush, 10.7f, 6.7f, 2.6f, 2.6f);
                    g.DrawLine(accent, 12, 12, 12, 17);
                    break;
            }
        }

        static void DrawDocument(Graphics g, Pen accent, Pen ink, int x, int y)
        {
            var paper = new RectangleF(x, y, 13, 13);
            Theme.FillRound(g, accent.Color, paper, 2);
            Color lines = Theme.IconContrast(Color.Black, accent.Color) >= Theme.IconContrast(Color.White, accent.Color)
                ? Color.Black : Color.White;
            using (var pen = new Pen(lines, 1.25f) { StartCap = ink.StartCap, EndCap = ink.EndCap })
                for (int i = 0; i < 2; i++) g.DrawLine(pen, x + 3, y + 4 + i * 3, x + 9 - i * 2, y + 4 + i * 3);
        }

        static void Shape(Graphics g, string name, Pen pen, Brush fill)
        {
            switch (name)
            {
                case "history":
                    g.DrawArc(pen, 3, 3, 18, 18, 213, 327);
                    g.DrawLines(pen, new[] { new PointF(3, 3), new PointF(3, 8), new PointF(8, 8) });
                    g.DrawLines(pen, new[] { new PointF(12, 7), new PointF(12, 12), new PointF(15, 14) });
                    break;
                case "templates":
                case "folder":
                    using (var p = new GraphicsPath())
                    {
                        p.AddLines(new[] { new PointF(4, 20), new PointF(20, 20) });
                        p.AddArc(18, 16, 4, 4, 90, -90);
                        p.AddLine(22, 18, 22, 8);
                        p.AddArc(18, 6, 4, 4, 0, -90);
                        p.AddLines(new[] { new PointF(20, 6), new PointF(12, 6), new PointF(10, 4), new PointF(4, 4) });
                        p.AddArc(2, 4, 4, 4, 270, -90);
                        p.AddLine(2, 6, 2, 18);
                        p.AddArc(2, 16, 4, 4, 180, -90);
                        p.CloseFigure();
                        g.DrawPath(pen, p);
                    }
                    break;
                case "emoji":
                    g.DrawEllipse(pen, 2, 2, 20, 20);
                    g.DrawArc(pen, 8, 10, 8, 6, 20, 140);
                    g.FillEllipse(fill, 8f, 8f, 2.2f, 2.2f);
                    g.FillEllipse(fill, 13.8f, 8f, 2.2f, 2.2f);
                    break;
                case "symbols":
                    g.DrawLines(pen, new[] { new PointF(7, 3), new PointF(11, 10), new PointF(3, 10), new PointF(7, 3) });
                    g.DrawEllipse(pen, 13.5f, 3, 7, 7);
                    g.DrawRectangle(pen, 3.5f, 14, 7, 7);
                    g.DrawLine(pen, 17, 14, 17, 21); g.DrawLine(pen, 13.5f, 17.5f, 20.5f, 17.5f);
                    break;
                case "pin":
                    g.DrawLine(pen, 12, 17, 12, 22);
                    g.DrawPolygon(pen, new[] { new PointF(9, 5), new PointF(15, 5), new PointF(15, 10.8f), new PointF(17.8f, 13.6f), new PointF(17.3f, 14.5f),
                        new PointF(6.7f, 14.5f), new PointF(6.2f, 13.6f), new PointF(9, 10.8f) });
                    break;
                case "moon":
                    using (var p = new GraphicsPath())
                    {
                        float r1 = 6.364f;
                        p.AddArc(16.5f - r1, 7.5f - r1, r1 * 2, r1 * 2, 225, -180);
                        p.AddArc(3, 3, 18, 18, 0, 270);
                        p.CloseFigure();
                        g.DrawPath(pen, p);
                    }
                    break;
                case "sun":
                    g.DrawEllipse(pen, 8, 8, 8, 8);
                    for (int k = 0; k < 8; k++)
                    {
                        double a = k * Math.PI / 4;
                        float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                        g.DrawLine(pen, 12 + c * 7, 12 + s * 7, 12 + c * 9.5f, 12 + s * 9.5f);
                    }
                    break;
                case "gear":
                    using (var p = new GraphicsPath())
                    {
                        var pts = new List<PointF>();
                        for (int k = 0; k < 8; k++)
                        {
                            double a = k * Math.PI / 4;
                            foreach (var t in new[] { new[] { -0.33, 7.6 }, new[] { -0.17, 10.2 }, new[] { 0.17, 10.2 }, new[] { 0.33, 7.6 } })
                                pts.Add(new PointF(12 + (float)(Math.Cos(a + t[0]) * t[1]), 12 + (float)(Math.Sin(a + t[0]) * t[1])));
                        }
                        p.AddPolygon(pts.ToArray());
                        g.DrawPath(pen, p);
                        g.DrawEllipse(pen, 9, 9, 6, 6);
                    }
                    break;
                case "camera":
                    using (var p = new GraphicsPath())
                    {
                        p.AddLines(new[] { new PointF(3, 6), new PointF(7, 6), new PointF(9, 3), new PointF(15, 3), new PointF(17, 6), new PointF(21, 6) });
                        p.AddArc(19, 6, 4, 4, 270, 90);
                        p.AddLine(23, 8, 23, 19);
                        p.AddArc(19, 17, 4, 4, 0, 90);
                        p.AddLine(21, 21, 3, 21);
                        p.AddArc(1, 17, 4, 4, 90, 90);
                        p.AddLine(1, 19, 1, 8);
                        p.AddArc(1, 6, 4, 4, 180, 90);
                        p.CloseFigure();
                        g.DrawPath(pen, p);
                    }
                    g.DrawEllipse(pen, 8, 9, 8, 8);
                    break;
                case "paste":
                    g.DrawRectangle(pen, 8, 2, 8, 4);
                    g.DrawLines(pen, new[] { new PointF(16, 4), new PointF(18, 4), new PointF(20, 6), new PointF(20, 20), new PointF(18, 22),
                        new PointF(6, 22), new PointF(4, 20), new PointF(4, 6), new PointF(6, 4), new PointF(8, 4) });
                    break;
                case "save":
                    g.DrawLines(pen, new[] { new PointF(19, 21), new PointF(5, 21), new PointF(3, 19), new PointF(3, 5), new PointF(5, 3),
                        new PointF(16, 3), new PointF(21, 8), new PointF(21, 19), new PointF(19, 21) });
                    g.DrawLines(pen, new[] { new PointF(17, 21), new PointF(17, 13), new PointF(7, 13), new PointF(7, 21) });
                    g.DrawLines(pen, new[] { new PointF(7, 3), new PointF(7, 8), new PointF(15, 8) });
                    break;
                case "trash":
                    g.DrawLine(pen, 3, 6, 21, 6);
                    g.DrawLines(pen, new[] { new PointF(8, 6), new PointF(8, 4), new PointF(16, 4), new PointF(16, 6) });
                    g.DrawLines(pen, new[] { new PointF(19, 6), new PointF(18, 20), new PointF(16, 22), new PointF(8, 22), new PointF(6, 20), new PointF(5, 6) });
                    break;
                case "search":
                    g.DrawEllipse(pen, 4, 4, 14, 14);
                    g.DrawLine(pen, 20, 20, 16.5f, 16.5f);
                    break;
                case "min":
                    g.DrawLine(pen, 5, 12, 19, 12);
                    break;
                case "max":
                    using (var p = WStyle.Round(new RectangleF(4, 4, 16, 16), 2)) g.DrawPath(pen, p);
                    break;
                case "restore":
                    using (var p = WStyle.Round(new RectangleF(4, 8, 12, 12), 2)) g.DrawPath(pen, p);
                    g.DrawLines(pen, new[] { new PointF(8, 8), new PointF(8, 5), new PointF(19, 5), new PointF(19, 16), new PointF(16, 16) });
                    break;
                case "close":
                    g.DrawLine(pen, 6, 6, 18, 18); g.DrawLine(pen, 18, 6, 6, 18);
                    break;
                case "back":
                    g.DrawLine(pen, 19, 12, 5, 12);
                    g.DrawLines(pen, new[] { new PointF(11, 6), new PointF(5, 12), new PointF(11, 18) });
                    break;
                case "clipboard":
                    g.DrawRectangle(pen, 8, 2, 8, 4);
                    g.DrawLines(pen, new[] { new PointF(16, 4), new PointF(18, 4), new PointF(20, 6), new PointF(20, 20), new PointF(18, 22),
                        new PointF(6, 22), new PointF(4, 20), new PointF(4, 6), new PointF(6, 4), new PointF(8, 4) });
                    break;
            }
        }
    }

    /// <summary>Uma linha de filtro da lateral (tipo de item copiado).</summary>
    internal class SideType
    {
        public string Key, Name;
        public Color Color;
        public int Count;
    }

    /// <summary>
    /// Lateral da janela principal: marca, Histórico/Modelos/Emojis/Símbolos com contadores, TIPOS e FIXADOS
    /// (filtros do histórico), as páginas das Configurações quando abertas, o cartão da área de transferência
    /// e, no rodapé, versão, alternância claro/escuro e o botão de Configurações.
    /// </summary>
    internal class WorkspaceSidebar : PaintedControl
    {
        public const string PinnedKey = "__fixados";
        public event Action<int> Navigate;
        public event Action<int> SettingsPageClicked;
        public event Action<string> FilterPicked;
        /// <summary>Tipo arrastado para outra posição (chave, novo índice entre os tipos visíveis).</summary>
        public event Action<string, int> TypeMoved;
        /// <summary>Botão direito num tipo (ou na seção TIPOS): menu para mover, ocultar e mostrar tipos.</summary>
        public event Action<string, Point> TypeMenuRequested;
        public event Action SettingsClicked, ThemeClicked, StatusClicked;

        public string[] Items = new string[0];
        public string[] Glyphs = { "history", "templates", "emoji", "symbols" };
        public int[] Counts = new int[0];
        public int Selected;
        public bool SettingsMode;
        public string[] SettingsPages = new string[0];
        public string[] SettingsGlyphs = new string[0];
        public int SettingsPage;
        public bool ShowFilters = true;
        public List<SideType> Types = new List<SideType>();
        public string FilterKey = "";
        public int PinnedCount;
        public bool Paused;
        public string Hotkey = "Alt+C";
        public string Version = "";

        enum Kind { Nav, Page, Type, Pinned, Status, Theme, Settings, Brand }
        class Hit { public Kind Kind; public int Index; public string Key; public Rectangle Bounds; public bool Scrolls; }
        readonly List<Hit> _hits = new List<Hit>();
        Hit _hover;
        int _scroll, _scrollMax;
        // arrastar um tipo para reordenar
        string _pressKey;
        int _pressY, _dropIndex = -1;
        bool _dragging;
        Rectangle _typesHeader;
        Rectangle _middle;
        readonly ToolTip _tip = new ToolTip();

        public WorkspaceSidebar()
        {
            Cursor = Cursors.Default;
            Tag = "glass";
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.List;
            AccessibleName = I18n.T("Navegação");
        }

        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }

        /// <summary>Largura mínima para os nomes caberem inteiros no idioma atual.</summary>
        public int FitWidth
        {
            get
            {
                int need = Theme.S(210);
                var item = WStyle.Font(13.5f, true);
                foreach (var s in Items.Concat(SettingsPages))
                    need = Math.Max(need, TextRenderer.MeasureText(s ?? "", item, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(86));
                foreach (var t in Types)
                    need = Math.Max(need, TextRenderer.MeasureText(t.Name ?? "", WStyle.Font(13f, false), Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(80));
                need = Math.Max(need, TextRenderer.MeasureText(StatusTitle, WStyle.Font(13f, true), Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(60));
                return need;
            }
        }

        string StatusTitle { get { return I18n.T(Paused ? "Pausado" : "Monitorando"); } }

        // ---------- disposição ----------
        void BuildHits()
        {
            _hits.Clear();
            int w = Width;
            int x = Theme.S(10), rw = Math.Max(Theme.S(40), w - Theme.S(20));
            _hits.Add(new Hit { Kind = Kind.Brand, Bounds = new Rectangle(0, 0, w, Theme.S(62)) });

            // rodapé fixo: versão + botões, e o cartão de status acima
            int rowH = Theme.S(32);
            int rowY = Height - Theme.S(14) - rowH;
            int btn = Theme.S(32);
            var gear = new Rectangle(w - Theme.S(14) - btn, rowY, btn, btn);
            var theme = new Rectangle(gear.Left - Theme.S(6) - btn, rowY, btn, btn);
            _hits.Add(new Hit { Kind = Kind.Settings, Bounds = gear });
            _hits.Add(new Hit { Kind = Kind.Theme, Bounds = theme });
            // Status em uma linha só (o rodapé da janela já mostra os atalhos). Nas Configurações ele some
            // para as páginas caberem.
            int middleBottom = rowY - Theme.S(8);
            if (!SettingsMode)
            {
                int cardH = Theme.S(38);
                var card = new Rectangle(Theme.S(12), rowY - Theme.S(8) - cardH, Math.Max(1, w - Theme.S(24)), cardH);
                _hits.Add(new Hit { Kind = Kind.Status, Bounds = card });
                middleBottom = card.Top - Theme.S(6);
            }

            // meio: itens, seções e filtros (rola se faltar altura)
            _middle = new Rectangle(0, Theme.S(62), w, Math.Max(0, middleBottom - Theme.S(62)));
            int y = _middle.Top;
            // A altura útil distribui o espaço entre as abas; em janelas baixas a lateral continua rolável.
            int entries = Math.Max(1, Items.Length + SettingsPages.Length);
            int settingsStep = Math.Max(Theme.S(36), Math.Min(Theme.S(55), (_middle.Height - Theme.S(34)) / entries));
            int navStep = SettingsMode ? settingsStep : Theme.S(40);
            int navH = SettingsMode ? Math.Min(Theme.S(39), navStep - Theme.S(6)) : Theme.S(36);
            for (int i = 0; i < Items.Length; i++)
            {
                _hits.Add(new Hit { Kind = Kind.Nav, Index = i, Bounds = new Rectangle(x, y, rw, navH), Scrolls = true });
                y += navStep;
            }
            if (SettingsMode)
            {
                y += Theme.S(32);
                for (int i = 0; i < SettingsPages.Length; i++)
                {
                    _hits.Add(new Hit { Kind = Kind.Page, Index = i, Bounds = new Rectangle(x, y, rw, navH), Scrolls = true });
                    y += navStep;
                }
            }
            else if (ShowFilters)
            {
                y += Theme.S(32);
                _typesHeader = new Rectangle(0, y - Theme.S(32) - _scroll, w, Theme.S(32));
                foreach (var t in Types)
                {
                    _hits.Add(new Hit { Kind = Kind.Type, Key = t.Key, Bounds = new Rectangle(x, y, rw, Theme.S(32)), Scrolls = true });
                    y += Theme.S(34);
                }
            }
            _scrollMax = Math.Max(0, y - _middle.Bottom);
            _scroll = Math.Max(0, Math.Min(_scroll, _scrollMax));
            foreach (var h in _hits) if (h.Scrolls) h.Bounds.Offset(0, -_scroll);
        }

        Hit HitAt(Point p)
        {
            foreach (var h in _hits)
            {
                if (h.Kind == Kind.Brand) continue;
                if (h.Scrolls && !_middle.Contains(p)) continue;
                if (h.Bounds.Contains(p)) return h;
            }
            return null;
        }

        // ---------- mouse ----------
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            BuildHits();
            if (_pressKey != null && e.Button == MouseButtons.Left)
            {
                if (!_dragging && Math.Abs(e.Y - _pressY) > Theme.S(5)) { _dragging = true; Capture = true; Cursor = Cursors.SizeNS; }
                if (_dragging)
                {
                    var types = _hits.Where(t => t.Kind == Kind.Type).ToList();
                    int idx = types.Count;
                    for (int i = 0; i < types.Count; i++)
                        if (e.Y < types[i].Bounds.Top + types[i].Bounds.Height / 2) { idx = i; break; }
                    if (idx != _dropIndex) { _dropIndex = idx; Invalidate(); }
                    // perto das bordas, rola a lista
                    if (e.Y < _middle.Top + Theme.S(16) && _scroll > 0) { _scroll = Math.Max(0, _scroll - Theme.S(8)); Invalidate(); }
                    else if (e.Y > _middle.Bottom - Theme.S(16) && _scroll < _scrollMax) { _scroll = Math.Min(_scrollMax, _scroll + Theme.S(8)); Invalidate(); }
                    return;
                }
            }
            var h = HitAt(e.Location);
            if (!Same(h, _hover))
            {
                _hover = h;
                Cursor = h != null ? Cursors.Hand : Cursors.Default;
                _tip.SetToolTip(this, TipFor(h));
                Invalidate();
            }
        }

        static bool Same(Hit a, Hit b)
        {
            if (a == null || b == null) return a == b;
            return a.Kind == b.Kind && a.Index == b.Index && a.Key == b.Key;
        }

        string TipFor(Hit h)
        {
            if (h == null) return "";
            switch (h.Kind)
            {
                case Kind.Theme: return I18n.T(Theme.IsDark ? "Mudar para o modo claro" : "Mudar para o modo escuro");
                case Kind.Settings: return I18n.T("Configurações");
                case Kind.Status: return I18n.T(Paused ? "Clique para retomar a captura" : "Clique para pausar a captura") + "\n" + I18n.F("{0} abre o menu rápido", Hotkey);
                case Kind.Type: return h.Key == FilterKey ? I18n.T("Clique de novo para mostrar tudo") : I18n.T("Arraste para mudar a ordem · botão direito: personalizar");
                case Kind.Pinned: return FilterKey == PinnedKey ? I18n.T("Clique de novo para mostrar tudo") : "";
            }
            return "";
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != null) { _hover = null; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            BuildHits();
            var h = HitAt(e.Location);
            if (h != null && h.Kind == Kind.Type)
            {
                _pressKey = h.Key; _pressY = e.Y; _dragging = false; _dropIndex = -1;
                return; // o filtro é aplicado ao soltar (se não foi arrastado)
            }
            if (h == null)
            {
                // área vazia do topo (marca) arrasta a janela
                if (e.Y < Theme.S(62) && e.Clicks == 1)
                {
                    var f = FindForm();
                    if (f != null && Native.IsWindows) Native.DragMove(f.Handle);
                }
                return;
            }
            switch (h.Kind)
            {
                case Kind.Nav: if (Navigate != null) Navigate(h.Index); break;
                case Kind.Page: if (SettingsPageClicked != null) SettingsPageClicked(h.Index); break;
                case Kind.Type:
                case Kind.Pinned: if (FilterPicked != null) FilterPicked(h.Key == FilterKey ? "" : h.Key); break;
                case Kind.Status: if (StatusClicked != null) StatusClicked(); break;
                case Kind.Theme: if (ThemeClicked != null) ThemeClicked(); break;
                case Kind.Settings: if (SettingsClicked != null) SettingsClicked(); break;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                BuildHits();
                var hit = HitAt(e.Location);
                bool onTypes = (hit != null && hit.Kind == Kind.Type) || (ShowFilters && !SettingsMode && _typesHeader.Contains(e.Location));
                if (onTypes && TypeMenuRequested != null) TypeMenuRequested(hit != null && hit.Kind == Kind.Type ? hit.Key : null, PointToScreen(e.Location));
                return;
            }
            if (e.Button != MouseButtons.Left || _pressKey == null) return;
            string key = _pressKey;
            bool dragged = _dragging;
            int drop = _dropIndex;
            _pressKey = null; _dragging = false; _dropIndex = -1; Capture = false; Cursor = Cursors.Default;
            Invalidate();
            if (dragged)
            {
                int from = Types.FindIndex(t => t.Key == key);
                if (from >= 0 && drop >= 0)
                {
                    int to = drop > from ? drop - 1 : drop;
                    if (to != from && TypeMoved != null) TypeMoved(key, to);
                }
                return;
            }
            if (FilterPicked != null) FilterPicked(key == FilterKey ? "" : key);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_scrollMax <= 0) return;
            _scroll = Math.Max(0, Math.Min(_scrollMax, _scroll - e.Delta * Theme.S(60) / 120));
            Invalidate();
        }

        // ---------- desenho ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Surface);
            Theme.Smooth(g);
            Theme.UseSystemTextSmoothing(g);
            BuildHits();

            // marca
            var tile = new Rectangle(Theme.S(18), Theme.S(16), Theme.S(32), Theme.S(32));
            using (var path = WStyle.Round(tile, Theme.Sf(10)))
            {
                Color top = Theme.IsDark ? Color.FromArgb(0x2A, 0x2F, 0x40) : Color.FromArgb(0xFF, 0xFF, 0xFF);
                Color bottom = Theme.IsDark ? Color.FromArgb(0x0E, 0x10, 0x18) : Color.FromArgb(0xE8, 0xEB, 0xF1);
                using (var br = new LinearGradientBrush(new Rectangle(tile.X, tile.Y - 1, tile.Width, tile.Height + 2), top, bottom, 90f)) g.FillPath(br, path);
                using (var pen = new Pen(WStyle.SoftLine, 1f)) g.DrawPath(pen, path);
            }
            WIcons.Draw(g, "clipboard", Rectangle.Inflate(tile, -Theme.S(7), -Theme.S(7)), Theme.Accent, 2.2f);
            Theme.Text1(g, "Clipora", WStyle.Font(16f, true), Theme.Text, new Rectangle(tile.Right + Theme.S(10), tile.Y, Math.Max(1, Width - tile.Right - Theme.S(20)), tile.Height));

            // meio (rola)
            var state = g.Save();
            g.SetClip(_middle);
            int sectionY = int.MinValue;
            foreach (var h in _hits)
            {
                if (!h.Scrolls) continue;
                if (h.Kind == Kind.Page && h.Index == 0) Section(g, I18n.T("CONFIGURAÇÕES"), h.Bounds.Top - Theme.S(32));
                if (h.Kind == Kind.Type && sectionY == int.MinValue) { sectionY = h.Bounds.Top; Section(g, I18n.T("TIPOS"), h.Bounds.Top - Theme.S(32)); }
                if (_dragging && h.Kind == Kind.Type && h.Key == _pressKey)
                {
                    using (var path = WStyle.Round(h.Bounds, Theme.Sf(10)))
                    using (var b = new SolidBrush(WStyle.HoverFill)) g.FillPath(b, path);
                }
                DrawRow(g, h);
            }
            if (_dragging && _dropIndex >= 0)
            {
                var types = _hits.Where(t => t.Kind == Kind.Type).ToList();
                if (types.Count > 0)
                {
                    int lineY = _dropIndex < types.Count ? types[_dropIndex].Bounds.Top - Theme.S(1) : types[types.Count - 1].Bounds.Bottom + Theme.S(1);
                    using (var b = new SolidBrush(Theme.Accent))
                        g.FillRectangle(b, Theme.S(14), lineY - Theme.S(1), Width - Theme.S(28), Theme.S(2));
                }
            }
            g.Restore(state);
            if (_scrollMax > 0)
            {
                // indica que há mais itens: barrinha à direita e um esmaecido na borda que esconde conteúdo
                float track = _middle.Height, total = track + _scrollMax;
                float thumb = Math.Max(Theme.S(24), track * track / total);
                float ty = _middle.Top + (track - thumb) * _scroll / _scrollMax;
                Theme.FillRound(g, Theme.Blend(Theme.Surface, Theme.SubText, 0.55f), new RectangleF(Width - Theme.S(6), ty, Theme.S(3), thumb), Theme.Sf(1.5f));
                int fade = Theme.S(28);
                if (_scroll < _scrollMax) FadeEdge(g, new Rectangle(0, _middle.Bottom - fade, Width - Theme.S(8), fade), false);
                if (_scroll > 0) FadeEdge(g, new Rectangle(0, _middle.Top, Width - Theme.S(8), fade), true);
            }

            foreach (var h in _hits)
            {
                if (h.Kind == Kind.Status) DrawStatus(g, h);
                else if (h.Kind == Kind.Theme) IconButton(g, h, Theme.IsDark ? "moon" : "sun", false);
                else if (h.Kind == Kind.Settings) IconButton(g, h, "gear", SettingsMode);
            }
            var themeHit = _hits.First(x => x.Kind == Kind.Theme);
            Theme.Text1(g, Version, WStyle.Font(12.5f, false), Theme.SubText,
                new Rectangle(Theme.S(18), themeHit.Bounds.Top, Math.Max(1, themeHit.Bounds.Left - Theme.S(22)), themeHit.Bounds.Height));
        }

        void FadeEdge(Graphics g, Rectangle r, bool top)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Color solid = Color.FromArgb(Theme.Glass ? 200 : 255, Theme.Surface), clear = Color.FromArgb(0, Theme.Surface);
            using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), top ? solid : clear, top ? clear : solid, 90f))
                g.FillRectangle(b, r);
        }

        void Section(Graphics g, string text, int y)
        {
            var r = new Rectangle(Theme.S(20), y + Theme.S(12), Math.Max(1, Width - Theme.S(30)), Theme.S(18));
            DrawSpaced(g, text, WStyle.Font(11f, true), WStyle.Label, r);
        }

        /// <summary>Texto em maiúsculas com espaçamento entre letras (como as seções do design).</summary>
        public static void DrawSpaced(Graphics g, string text, Font f, Color c, Rectangle r)
        {
            float x = r.X, spacing = f.Size * 0.08f;
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces })
            {
                float y = r.Y + (r.Height - f.GetHeight(g)) / 2f;
                foreach (char ch in text)
                {
                    string s = ch.ToString();
                    float cw = g.MeasureString(s, f, PointF.Empty, sf).Width;
                    if (x + cw > r.Right) break;
                    g.DrawString(s, f, b, x, y, sf);
                    x += cw + spacing;
                }
            }
        }

        void DrawRow(Graphics g, Hit h)
        {
            var r = h.Bounds;
            bool hov = Same(h, _hover);
            bool sel = (h.Kind == Kind.Nav && !SettingsMode && h.Index == Selected)
                || (h.Kind == Kind.Page && h.Index == SettingsPage)
                || ((h.Kind == Kind.Type || h.Kind == Kind.Pinned) && h.Key == FilterKey && FilterKey != "");
            float radius = Theme.Sf(10);
            if (sel)
                using (var path = WStyle.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius))
                {
                    using (var b = new SolidBrush(WStyle.AccentSoft)) g.FillPath(b, path);
                    using (var pen = new Pen(WStyle.AccentLine, 1f)) g.DrawPath(pen, path);
                }
            else if (hov)
                using (var path = WStyle.Round(r, radius))
                using (var b = new SolidBrush(WStyle.HoverFill)) g.FillPath(b, path);

            Color fg = sel ? Theme.Text : WStyle.Muted;
            if (hov && !sel) fg = Theme.Text;
            string label = null, count = null;
            int textX;
            if (h.Kind == Kind.Nav || h.Kind == Kind.Page)
            {
                int icon = Theme.S(18);
                var ir = new Rectangle(r.X + Theme.S(10), r.Y + (r.Height - icon) / 2, icon, icon);
                var icons = h.Kind == Kind.Nav ? Glyphs : SettingsGlyphs;
                Color background = sel ? Theme.Blend(Theme.Surface, Theme.Accent, WStyle.AccentSoft.A / 255f) : Theme.Surface;
                if (h.Index < icons.Length) WIcons.DrawDuotone(g, icons[h.Index], ir, fg, WIcons.DetailInk(fg, background));
                textX = r.X + Theme.S(36);
                label = h.Kind == Kind.Nav ? Items[h.Index] : SettingsPages[h.Index];
                if (h.Kind == Kind.Nav && h.Index < Counts.Length && Counts[h.Index] >= 0) count = Counts[h.Index].ToString("N0");
            }
            else if (h.Kind == Kind.Type)
            {
                var t = Types.First(x => x.Key == h.Key);
                if (t.Count == 0 && !sel && !hov) fg = Theme.Faint;
                WStyle.Dot(g, new PointF(r.X + Theme.Sf(14), r.Y + r.Height / 2f), t.Count == 0 ? Color.FromArgb(120, t.Color) : t.Color, Theme.Sf(8));
                textX = r.X + Theme.S(28);
                label = t.Name; // sem número ao lado (pedido do usuário)
            }
            else
            {
                int icon = Theme.S(14);
                var ir = new Rectangle(r.X + Theme.S(10), r.Y + (r.Height - icon) / 2, icon, icon);
                WIcons.Draw(g, "pin", ir, fg);
                textX = ir.Right + Theme.S(10);
                label = I18n.T("Itens fixados");
                count = PinnedCount.ToString("N0");
            }
            var font = h.Kind == Kind.Nav || h.Kind == Kind.Page ? WStyle.Font(13.5f, sel) : WStyle.Font(13f, sel);
            int countW = 0;
            if (count != null)
            {
                var cf = WStyle.Font(12f, false);
                countW = TextRenderer.MeasureText(g, count, cf, Size.Empty, TextFormatFlags.NoPadding).Width;
                Theme.Text1(g, count, cf, sel ? Theme.Blend(Theme.Text, Theme.SubText, 0.4f) : Theme.Faint,
                    new Rectangle(r.Right - Theme.S(10) - countW, r.Y, countW + 2, r.Height));
            }
            Theme.Text1(g, label, font, fg, new Rectangle(textX, r.Y, Math.Max(1, r.Right - textX - countW - Theme.S(16)), r.Height));
        }

        void DrawStatus(Graphics g, Hit h)
        {
            var r = h.Bounds;
            bool hov = Same(h, _hover);
            using (var path = WStyle.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(12)))
            {
                using (var b = new SolidBrush(WStyle.Inset)) g.FillPath(b, path);
                if (hov) using (var b = new SolidBrush(WStyle.HoverFill)) g.FillPath(b, path);
                using (var pen = new Pen(WStyle.Hairline, 1f)) g.DrawPath(pen, path);
            }
            int x = r.X + Theme.S(12);
            float cy = r.Y + r.Height / 2f;
            WStyle.Dot(g, new PointF(x + Theme.Sf(4), cy), Paused ? WStyle.Warn : WStyle.Ok, Theme.Sf(8));
            // à direita, o ícone do que o clique faz: pausar (‖) ou retomar (▶). Ícone em vez de texto,
            // para não disputar espaço com o estado nem ser cortado em nenhum idioma.
            int box = Theme.S(24);
            var ib = new Rectangle(r.Right - Theme.S(8) - box, (int)(cy - box / 2f), box, box);
            if (hov) Theme.FillRound(g, WStyle.ButtonHover, ib, Theme.Sf(7));
            Color ic = hov ? Theme.Text : Theme.SubText;
            float s = Theme.Sf(10), ix = ib.X + (box - s) / 2f, iy = cy - s / 2f;
            using (var b = new SolidBrush(ic))
            {
                if (Paused)
                    g.FillPolygon(b, new[] { new PointF(ix + s * 0.12f, iy), new PointF(ix + s * 0.95f, iy + s / 2f), new PointF(ix + s * 0.12f, iy + s) });
                else
                {
                    float bw = s * 0.3f;
                    Theme.FillRound(g, ic, new RectangleF(ix + s * 0.08f, iy, bw, s), Theme.Sf(1));
                    Theme.FillRound(g, ic, new RectangleF(ix + s * 0.92f - bw, iy, bw, s), Theme.Sf(1));
                }
            }
            Theme.Text1(g, StatusTitle, WStyle.Font(13f, true), Theme.Text, new Rectangle(x + Theme.S(16), r.Y, Math.Max(1, ib.Left - Theme.S(6) - x - Theme.S(16)), r.Height));
        }

        void IconButton(Graphics g, Hit h, string icon, bool active)
        {
            var r = h.Bounds;
            bool hov = Same(h, _hover);
            if (active || hov)
                using (var path = WStyle.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(9)))
                {
                    using (var b = new SolidBrush(active ? WStyle.AccentSoft : WStyle.ButtonHover)) g.FillPath(b, path);
                    if (active) using (var pen = new Pen(WStyle.AccentLine, 1f)) g.DrawPath(pen, path);
                }
            var c = active ? Theme.AccentText : hov ? Theme.Text : Theme.SubText;
            int s = Theme.S(16);
            WIcons.Draw(g, icon, new Rectangle(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s), c);
        }
    }

    /// <summary>Botão só com ícone de traço, sem moldura até passar o mouse (rodapé do Alt+C).</summary>
    internal class QuietIconButton : PaintedControl
    {
        public string Icon = "";
        public bool Danger;
        bool _hover;
        public QuietIconButton() { Cursor = Cursors.Hand; TabStop = false; }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.Smooth(g);
            bool hov = _hover && Enabled;
            if (hov)
                using (var path = WStyle.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Sf(8)))
                using (var b = new SolidBrush(Danger ? Color.FromArgb(Theme.IsDark ? 56 : 36, Theme.Danger) : WStyle.ButtonHover)) g.FillPath(b, path);
            Color c = !Enabled ? Color.FromArgb(Theme.IsDark ? 80 : 100, Theme.SubText) : hov ? (Danger ? Theme.Danger : Theme.Text) : Theme.SubText;
            int s = Theme.S(Icon == "max" ? 13 : 16);
            WIcons.Draw(g, Icon, new Rectangle((Width - s) / 2, (Height - s) / 2, s, s), c);
        }
    }

    /// <summary>Título e contagem no topo do cartão da lista (ex.: "Histórico · 60 itens · 6 fixados").</summary>
    internal class CardHeading : PaintedControl
    {
        public string Title = "", Subtitle = "";
        public CardHeading() { Height = Theme.S(58); Tag = "glass"; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            int x = Theme.S(18);
            Theme.Text1(g, Title, WStyle.Font(20f, true), Theme.Text, new Rectangle(x, Theme.S(10), Math.Max(1, Width - x - Theme.S(10)), Theme.S(28)));
            Theme.Text1(g, Subtitle, WStyle.Font(12.5f, false), Theme.SubText, new Rectangle(x, Theme.S(36), Math.Max(1, Width - x - Theme.S(10)), Theme.S(18)));
        }
    }

    /// <summary>Barra de status no rodapé da janela: histórico salvo, atalhos e proteção dos dados.</summary>
    internal class StatusStrip : PaintedControl
    {
        public string Hotkey = "Alt+C", CaptureKey = "Print Screen";
        public bool Saved = true;
        public StatusStrip() { Height = Theme.S(34); Tag = "glass"; }
        // Mede e desenha com as mesmas opções (sem a margem interna do TextRenderer): medir sem margem e
        // desenhar com margem cortava o fim de cada texto com reticências.
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.PreserveGraphicsClipping;

        static int Measure(Graphics g, string s, Font f)
        {
            return TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), Flags).Width + 1;
        }

        static void Draw(Graphics g, string s, Font f, Color c, int x, int w, int h)
        {
            TextRenderer.DrawText(g, s, f, new Rectangle(x, 0, w + 2, h), c, Flags);
        }

        struct Part { public string Key, Label; public int Width; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            var label = WStyle.Font(12f, false);
            var key = WStyle.Font(12f, true);
            int h = Height, pad = Theme.S(14), gap = Theme.S(22), inner = Theme.S(6), dot = Theme.S(16);

            var parts = new System.Collections.Generic.List<Part>();
            parts.Add(new Part { Label = I18n.T(Saved ? "Histórico salvo" : "Salvando…") });
            if (!string.IsNullOrEmpty(Hotkey)) parts.Add(new Part { Key = Compact(Hotkey), Label = I18n.T("menu rápido") });
            if (!string.IsNullOrEmpty(CaptureKey)) parts.Add(new Part { Key = Compact(CaptureKey), Label = I18n.T("captura de tela") });
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                p.Width = Measure(g, p.Label, label) + (p.Key == null ? dot : Measure(g, p.Key, key) + inner);
                parts[i] = p;
            }
            string right = I18n.T("Criptografado com sua conta do Windows");
            int rightWidth = Measure(g, right, label);

            // Sem espaço para tudo, some primeiro o aviso da direita e depois os atalhos, do último para o primeiro.
            // Nenhum texto é cortado pela metade.
            int available = Width - pad * 2;
            int used = 0;
            for (int i = 0; i < parts.Count; i++) used += parts[i].Width + (i > 0 ? gap : 0);
            bool showRight = used + gap * 2 + rightWidth <= available;
            while (parts.Count > 1 && used > available)
            {
                used -= parts[parts.Count - 1].Width + gap;
                parts.RemoveAt(parts.Count - 1);
            }

            int x = pad;
            foreach (var p in parts)
            {
                if (x + p.Width > Width - pad) break;
                if (p.Key == null)
                {
                    WStyle.Dot(g, new PointF(x + Theme.Sf(3.5f), h / 2f), Saved ? WStyle.Ok : WStyle.Warn, Theme.Sf(7));
                    Draw(g, p.Label, label, Theme.SubText, x + dot, p.Width - dot, h);
                }
                else
                {
                    int kw = Measure(g, p.Key, key);
                    Draw(g, p.Key, key, Theme.Text, x, kw, h);
                    Draw(g, p.Label, label, Theme.SubText, x + kw + inner, p.Width - kw - inner, h);
                }
                x += p.Width + gap;
            }
            if (showRight) Draw(g, right, label, Theme.SubText, Width - pad - rightWidth, rightWidth, h);
        }

        // "Alt+C" vira "Alt+C": o atalho fica num bloco só
        static string Compact(string hotkey) { return hotkey.Replace(" + ", "+").Trim(); }
    }
}
