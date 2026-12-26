using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        static void StyleNum(NumericUpDown n)
        {
            n.BorderStyle = BorderStyle.None; n.Font = Theme.Ui; n.TextAlign = HorizontalAlignment.Center;
            // as setas nativas são claras e não seguem o tema: desenha por cima delas (Controls[0])
            var arrows = n.Controls[0];
            arrows.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.Clear(n.BackColor);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float cx = arrows.Width / 2f, half = arrows.Height / 2f, w = Theme.Sf(3.5f), h = Theme.Sf(2f);
                using (var pen = new Pen(Theme.SubText, Theme.Sf(1.4f)))
                {
                    g.DrawLines(pen, new[] { new PointF(cx - w, half / 2 + h), new PointF(cx, half / 2 - h), new PointF(cx + w, half / 2 + h) });
                    g.DrawLines(pen, new[] { new PointF(cx - w, half * 1.5f - h), new PointF(cx, half * 1.5f + h), new PointF(cx + w, half * 1.5f - h) });
                }
            };
        }

        // As mesmas colunas passam a uma pilha quando a janela fica estreita.
        Panel SettingsColumns(Panel page, int first, int second, int end, bool frame = true)
        {
            var left = page.Controls.Cast<Control>().Where(c => c.Top >= first && c.Top < second).OrderBy(c => c.Top).ToArray();
            var right = page.Controls.Cast<Control>().Where(c => c.Top >= second && c.Top < end).OrderBy(c => c.Top).ToArray();
            int x = Theme.S(28), width = Math.Max(1, page.ClientSize.Width - Theme.S(76));
            var body = new Panel { Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            body.SetBounds(x, left[0].Top, width, end == int.MaxValue
                ? right[right.Length - 1].Bottom - left[0].Top : Math.Max(1, end - left[0].Top - Theme.S(8)));
            Panel leftCard = frame ? (Panel)new RoundedSettingPanel(false) : new Panel();
            Panel rightCard = frame ? (Panel)new RoundedSettingPanel(false) : new Panel();
            body.Controls.AddRange(new Control[] { leftCard, rightCard });

            Func<Panel, Control[], int, int> place = (card, controls, cardWidth) =>
            {
                int pad = frame ? Theme.S(12) : 0, gap = frame ? Theme.S(8) : SettingsSpacing(cardWidth), y = pad;
                card.Width = cardWidth;
                foreach (var control in controls)
                {
                    int inset = control is Label ? pad + Theme.S(4) : pad;
                    int contentWidth = Math.Max(1, cardWidth - pad - inset);
                    control.Width = contentWidth;
                    Func<int, int> measure;
                    if (_autoHeight.TryGetValue(control, out measure)) control.Height = measure(contentWidth);
                    control.Location = new Point(inset, y);
                    y += control.Height + gap;
                }
                return y + pad - gap;
            };
            foreach (var control in left.Concat(right))
            {
                control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                if (control is Label) control.Tag = "desktopCardSub";
                (left.Contains(control) ? leftCard : rightCard).Controls.Add(control);
            }
            page.Controls.Add(body);
            bool arranging = false;
            Func<int, int> arrange = w =>
            {
                if (arranging || w < Theme.S(100)) return body.Height;
                arranging = true;
                try
                {
                    int gap = SettingsSpacing(w);
                    bool wide = w >= Theme.S(780);
                    int lw = wide ? (w - gap) / 2 : w;
                    int rw = wide ? w - gap - lw : w;
                    int lh = place(leftCard, left, lw);
                    int rh = place(rightCard, right, rw);
                    int height = Math.Max(lh, rh);
                    leftCard.SetBounds(0, 0, lw, wide ? height : lh);
                    rightCard.SetBounds(wide ? lw + gap : 0, wide ? 0 : lh + gap, rw, wide ? height : rh);
                    return wide ? height : lh + gap + rh;
                }
                finally { arranging = false; }
            };
            _autoHeight[body] = arrange;
            return body;
        }

        static int SettingsSpacing(int width)
        {
            return Theme.S(width >= Theme.S(1000) ? 16 : width >= Theme.S(700) ? 14 : 10);
        }

        static void PaintSettingsScene(Graphics g, Rectangle bounds, Action<Graphics, Rectangle> foreground)
        {
            if (bounds.Width < Theme.S(56) || bounds.Height < Theme.S(32)) return;
            Theme.Smooth(g);
            var state = g.Save();
            try
            {
                using (var outline = Theme.Round(bounds, Theme.Sf(12)))
                {
                    g.SetClip(outline, CombineMode.Intersect);
                    using (var fill = new LinearGradientBrush(bounds, Theme.Bg, Theme.Blend(Theme.Surface2, Theme.Accent, .18f), 0f))
                        g.FillRectangle(fill, bounds);
                    float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
                    for (int layer = 0; layer < 2; layer++)
                    {
                        float offset = h * layer * .25f;
                        using (var wave = new GraphicsPath())
                        using (var tint = new LinearGradientBrush(bounds, Color.FromArgb(12, Theme.Accent),
                            Color.FromArgb(layer == 0 ? 180 : 100, Theme.Accent), 0f))
                        {
                            wave.AddBezier(x, y + h * .72f + offset, x + w * .52f, y + h * .55f + offset,
                                x + w * .48f, y + offset, x + w, y + h * .07f + offset);
                            wave.AddLine(x + w, y + h * .07f + offset, x + w, y + h);
                            wave.AddLine(x + w, y + h, x, y + h);
                            wave.CloseFigure();
                            g.FillPath(tint, wave);
                        }
                    }
                    foreground(g, bounds);
                }
            }
            finally { g.Restore(state); }
            Theme.DrawRound(g, Theme.Border, bounds, Theme.Sf(12));
        }

        int PageTitle(Panel p, string title)
        {
            var t = MakeLabel(I18n.T(title), WStyle.Font(29, true));
            _rebindLang.Add(() => t.Text = I18n.T(title));
            int titleHeight = Theme.S(47);
            t.SetBounds(Theme.S(28), Theme.S(20), p.ClientSize.Width - Theme.S(76), titleHeight);
            t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(t);
            return t.Bottom;
        }

        int Hero(Panel p, int y, string title, string desc, string badge, out HeroBanner hero)
        {
            int w = p.Width - Theme.S(56) - Theme.S(20);
            var h = new HeroBanner { TitleText = I18n.T(title), DescText = I18n.T(desc), BadgeText = I18n.T(badge) };
            hero = h;
            _rebindLang.Add(() => h.Set(I18n.T(title), I18n.T(desc), I18n.T(badge)));
            h.SetBounds(Theme.S(28), y, w, h.PreferredHeight(w));
            h.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(h);
            _autoHeight[h] = h.PreferredHeight; // descrição em até 2 linhas, sem corte
            return h.Bottom + Theme.S(8);
        }

        int SectionTitle(Panel page, int y, string title)
        {
            var label = MakeLabel(I18n.T(title).ToUpperInvariant(), WStyle.Font(11f, true), "sub");
            _rebindLang.Add(() => label.Text = I18n.T(title).ToUpperInvariant());
            label.SetBounds(Theme.S(28), y + Theme.S(18), page.ClientSize.Width - Theme.S(76), Theme.S(20));
            label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(label);
            return label.Bottom + Theme.S(8);
        }

        /// <summary>Altura que o texto de descrição ocupa na largura dada (para os cartões terem o tamanho do conteúdo).</summary>
        static int DescHeight(string text, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int h = TextRenderer.MeasureText(text, Theme.Small, new Size(Math.Max(1, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            int line = TextRenderer.MeasureText("Ag", Theme.Small, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix).Height;
            return Math.Min(h, line * 3);
        }

        /// <summary>
        /// Mantém um cartão com a altura do seu conteúdo quando a largura ou o idioma mudam:
        /// o cartão cresce ou encolhe e tudo que está abaixo dele na página anda junto.
        /// </summary>
        static Action AutoGrow(Control card, Func<int, int> heightFor)
        {
            bool busy = false;
            Action fit = () =>
            {
                if (busy || card.Parent == null || card.Width < 10) return;
                int delta = heightFor(card.Width) - card.Height;
                if (delta == 0) return;
                busy = true;
                int oldBottom = card.Bottom;
                card.Parent.SuspendLayout();
                foreach (Control other in card.Parent.Controls)
                    if (other != card && other.Top >= oldBottom - 1) other.Top += delta;
                card.Height += delta;
                card.Parent.ResumeLayout(false);
                busy = false;
            };
            card.SizeChanged += (sender, e) => fit();
            return fit;
        }

        int Row(Panel page, int y, string title, string desc, Control control, int controlWidth)
        {
            int pad = Theme.S(16), padY = Theme.S(10);
            if (controlWidth > 0) control.Width = controlWidth;
            int preferredWidth = control.Width;
            int height = control is NumericUpDown ? Theme.S(34) : control.Height;
            Func<int, int> fieldWidth = cw => Math.Max(1, Math.Min(preferredWidth, cw / 2 - pad));
            Func<int, int> textWidth = cw => Math.Max(Theme.S(80), cw - fieldWidth(cw) - pad * 3);
            // altura pelo texto na largura real do cartão (muda com o idioma e com a janela)
            Func<int, int> heightFor = cw => Math.Max(height + padY * 2, padY + Theme.S(22) + Theme.S(2) + DescHeight(I18n.T(desc), textWidth(cw)) + padY);
            int cardW = Math.Max(1, page.Width - Theme.S(76));
            var card = SettingsCard(page, y, heightFor(cardW));
            var labels = AddSettingLabels(card, title, desc, control);
            var field = FrameSettingField(card, control);
            Action layout = () =>
            {
                int width = fieldWidth(card.Width);
                int tw = Math.Max(1, card.Width - width - pad * 3);
                int descH = DescHeight(I18n.T(desc), tw);
                int block = Theme.S(22) + (descH > 0 ? Theme.S(2) + descH : 0);
                int top = Math.Max(padY, (card.Height - block) / 2);
                labels.Item1.SetBounds(pad, top, tw, Theme.S(22));
                labels.Item2.SetBounds(pad, top + Theme.S(24), tw, Math.Max(1, card.Height - top - Theme.S(24) - Theme.S(6)));
                field.SetBounds(card.Width - pad - width, (card.Height - height) / 2, width, height);
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            _autoHeight[card] = heightFor; // a página refaz a altura quando a largura ou o idioma mudam
            return card.Bottom + Theme.S(6);
        }

        int Block(Panel page, int y, string title, string desc, Control control)
        {
            int pad = Theme.S(16), padY = Theme.S(10);
            int controlHeight = control.Height;
            int preferredWidth = control.Width;
            Func<int, int> descFor = cw => DescHeight(I18n.T(desc), cw - pad * 2);
            Func<int, int> controlTopFor = cw => { int d = descFor(cw); return padY + Theme.S(22) + (d > 0 ? Theme.S(2) + d : 0) + Theme.S(8); };
            Func<int, int> heightFor = cw => controlTopFor(cw) + controlHeight + padY;
            int cardW = Math.Max(1, page.Width - Theme.S(76));
            var card = SettingsCard(page, y, heightFor(cardW));
            var labels = AddSettingLabels(card, title, desc, control);
            var field = FrameSettingField(card, control);
            Action layout = () =>
            {
                int available = Math.Max(1, card.Width - pad * 2);
                int width = control is Segmented ? Math.Min(available, Theme.S(500))
                    : control is TextBoxBase || control is PresetPicker ? available : Math.Min(available, preferredWidth);
                labels.Item1.SetBounds(pad, padY, available, Theme.S(22));
                labels.Item2.SetBounds(pad, padY + Theme.S(24), available, Math.Max(1, descFor(card.Width) + Theme.S(2)));
                field.SetBounds(pad, controlTopFor(card.Width), width, controlHeight);
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            _autoHeight[card] = heightFor; // a página refaz a altura quando a largura ou o idioma mudam
            return card.Bottom + Theme.S(6);
        }

        Tuple<Label, Label> AddSettingLabels(Panel card, string title, string desc, Control control)
        {
            var heading = MakeLabel(I18n.T(title), Theme.UiBold, "desktopCard");
            var description = MakeLabel(I18n.T(desc), Theme.Small, "desktopCardSub");
            Action bind = () =>
            {
                heading.Text = I18n.T(title);
                description.Text = I18n.T(desc);
                control.AccessibleName = heading.Text;
            };
            bind();
            _rebindLang.Add(bind);
            card.Controls.AddRange(new Control[] { heading, description });
            return Tuple.Create(heading, description);
        }

        static void PaintSettingsSurface(Graphics g, Rectangle bounds, Color fill, Color border, float radius)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            Theme.Smooth(g);
            Theme.FillAndDrawRound(g, fill, border,
                new RectangleF(0.5f, 0.5f, bounds.Width - 1, bounds.Height - 1), Theme.Sf(radius));
        }

        internal sealed class RoundedSettingPanel : Panel
        {
            readonly bool _field, _material;

            public RoundedSettingPanel(bool field, bool material = false)
            {
                _field = field;
                _material = material;
                Tag = field ? "surface" : "desktopCard";
                BackColor = field ? Theme.Surface : Theme.DesktopCard;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent == null ? Theme.Bg : Parent.BackColor);
                if (_material && Theme.AcrylicOn && Width > 2 && Height > 2)
                {
                    Theme.DrawGlassCard(e.Graphics, ClientRectangle, BackColor, Theme.Accent, true);
                    return;
                }
                PaintSettingsSurface(e.Graphics, ClientRectangle, BackColor,
                    _field && ContainsFocus ? Theme.Accent : Theme.DesktopBorder, _field ? 9 : 14);
            }
        }

        static Control FrameSettingField(Panel card, Control control)
        {
            if (!(control is TextBoxBase) && !(control is NumericUpDown))
            {
                card.Controls.Add(control);
                return control;
            }

            var frame = new RoundedSettingPanel(true);
            var text = control as TextBoxBase;
            if (text != null) text.BorderStyle = BorderStyle.None;
            frame.Controls.Add(control);
            frame.Resize += (sender, e) =>
            {
                int pad = Theme.S(8);
                bool multiline = text != null && text.Multiline;
                int height = multiline ? Math.Max(1, frame.Height - pad * 2) : control.PreferredSize.Height;
                control.SetBounds(pad, Math.Max(0, (frame.Height - height) / 2),
                    Math.Max(1, frame.Width - pad * 2), height);
            };
            frame.MouseDown += (sender, e) => { if (e.Button == MouseButtons.Left) control.Focus(); };
            frame.Enter += (sender, e) => frame.Invalidate();
            frame.Leave += (sender, e) => frame.Invalidate();
            card.Controls.Add(frame);
            return frame;
        }

        int ActionRow(Panel page, int y, params DarkButton[] buttons)
        {
            var card = SettingsCard(page, y, Theme.S(48));
            var widths = buttons.Select(button => Math.Max(Theme.S(100), button.Width)).ToArray();
            card.Controls.AddRange(buttons);
            Action place = () =>
            {
                int pad = Theme.S(6), gap = Theme.S(6);
                int available = Math.Max(1, card.Width - pad * 2 - gap * (buttons.Length - 1));
                int desired = widths.Sum(), x = pad;
                for (int i = 0; i < buttons.Length; i++)
                {
                    int width = Math.Max(1, Math.Min(widths[i], available * widths[i] / desired));
                    buttons[i].SetBounds(x, pad, width, Theme.S(36));
                    x += width + gap;
                }
            };
            card.SizeChanged += (sender, e) => place();
            place();
            return card.Bottom + Theme.S(6);
        }

        /// <summary>
        /// Troca de idioma sem reabrir: percorre todos os controles da página e retraduz textos, opções e nomes
        /// (botões, seletores, tons, cores) que não têm uma ação própria de troca de idioma.
        /// </summary>
        static void RetranslateTree(Control root, string fromLang)
        {
            if (root == null) return;
            foreach (Control c in root.Controls)
            {
                if (!(c is TextBoxBase) && !(c is NumericUpDown) && !string.IsNullOrEmpty(c.Text)) c.Text = I18n.Retranslate(c.Text, fromLang);
                if (!string.IsNullOrEmpty(c.AccessibleName)) c.AccessibleName = I18n.Retranslate(c.AccessibleName, fromLang);
                foreach (var name in new[] { "Options", "Names" })
                {
                    var f = c.GetType().GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    var p = f == null ? c.GetType().GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance) : null;
                    var arr = (f != null ? f.GetValue(c) : p != null && p.CanRead && p.CanWrite ? p.GetValue(c, null) : null) as string[];
                    if (arr == null) continue;
                    var next = arr.Select(t => I18n.Retranslate(t, fromLang)).ToArray();
                    if (f != null) f.SetValue(c, next); else p.SetValue(c, next, null);
                }
                c.Invalidate();
                RetranslateTree(c, fromLang);
            }
        }

        /// <summary>
        /// Guarda a ordem e os espaços originais dos controles da página e, a cada mudança de largura ou idioma,
        /// reposiciona tudo de cima para baixo: cartões esticados ocupam a largura toda, cartões com texto ganham
        /// a altura do texto e cada linha mantém o mesmo espaço da anterior.
        /// </summary>
        void AttachFlow(int index)
        {
            var page = _pages[index];
            var host = _pageHosts[index];
            int pageW0 = page.Width;
            var items = page.Controls.Cast<Control>().OrderBy(c => c.Top).ThenBy(c => c.Left).ToList();
            if (items.Count == 0) return;
            // linhas: controles lado a lado (mesma faixa vertical) andam juntos
            var rows = new List<List<Control>>();
            var gaps = new List<int>();
            var offsets = new Dictionary<Control, int>();
            var stretch = new Dictionary<Control, int>(); // margem direita original dos controles esticados
            int rowTop = 0, rowBottom = int.MinValue, prevBottom = 0;
            foreach (var c in items)
            {
                if (rows.Count == 0 || c.Top >= rowBottom)
                {
                    gaps.Add(rows.Count == 0 ? c.Top : c.Top - prevBottom);
                    rows.Add(new List<Control>());
                    rowTop = c.Top;
                    if (rowBottom != int.MinValue) prevBottom = rowBottom;
                    rowBottom = c.Bottom;
                }
                rows[rows.Count - 1].Add(c);
                offsets[c] = c.Top - rowTop;
                rowBottom = Math.Max(rowBottom, c.Bottom);
                if ((c.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right))
                    stretch[c] = pageW0 - c.Right;
            }
            // recalcula os espaços entre linhas com a base certa (fundo da linha anterior)
            gaps.Clear();
            int lastBottom = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                int top = rows[r].Min(c => c.Top);
                gaps.Add(r == 0 ? top : top - lastBottom);
                lastBottom = rows[r].Max(c => c.Bottom);
            }
            int lastWidth = -1;
            bool busy = false;
            Action flow = () =>
            {
                if (busy || page.Width < Theme.S(100)) return;
                busy = true;
                page.SuspendLayout();
                try
                {
                    int y = 0;
                    for (int r = 0; r < rows.Count; r++)
                    {
                        int space = r == 0 || gaps[r] < Theme.S(4) ? Math.Max(0, gaps[r])
                            : Math.Max(gaps[r], SettingsSpacing(page.Width));
                        int top = (r == 0 ? 0 : y) + space;
                        int bottom = top;
                        foreach (var c in rows[r])
                        {
                            int margin;
                            if (stretch.TryGetValue(c, out margin)) c.Width = Math.Max(Theme.S(60), page.Width - c.Left - margin);
                            Func<int, int> hf;
                            if (_autoHeight.TryGetValue(c, out hf)) c.Height = hf(c.Width);
                            c.Top = top + offsets[c];
                            bottom = Math.Max(bottom, c.Bottom);
                        }
                        y = bottom;
                    }
                }
                finally { page.ResumeLayout(false); busy = false; }
                host.SyncContent();
            };
            page.SizeChanged += (sender, e) => { if (page.Width != lastWidth) { lastWidth = page.Width; flow(); } };
            _rebindLang.Add(() => { lastWidth = -1; flow(); });
            flow();
        }

        /// <summary>Um cartão só para os itens do Alt+C: quantos na tela inicial e o total, lado a lado.</summary>
        Panel SettingsCard(Panel parent, int y, int height)
        {
            var card = new RoundedSettingPanel(false);
            card.SetBounds(Theme.S(28), y, Math.Max(1, parent.Width - Theme.S(76)), height);
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            parent.Controls.Add(card);
            return card;
        }

        Panel SettingsNotice(Panel page, int y, Label text)
        {
            var card = SettingsCard(page, y, Theme.S(44));
            text.Tag = "desktopCardSub";
            card.Controls.Add(text);
            Action layout = () =>
            {
                int pad = Theme.S(12);
                int width = Math.Max(1, card.Width - pad * 2);
                int height = TextRenderer.MeasureText(text.Text, text.Font, new Size(width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                text.SetBounds(pad, pad, width, height + Theme.S(4));
                card.Height = text.Bottom + pad;
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            return card;
        }

        Label CardLabel(Panel card, string text, int y)
        {
            var label = MakeLabel(I18n.T(text), Theme.UiBold, "desktopCard");
            label.SetBounds(Theme.S(12), Theme.S(y), card.Width - Theme.S(24), Theme.S(22));
            label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _rebindLang.Add(() => label.Text = I18n.T(text));
            card.Controls.Add(label);
            return label;
        }

        Label IllustratedHeading(Panel panel, string title, int y)
        {
            var heading = CardLabel(panel, title, y);
            heading.Font = WStyle.Font(19f, true);
            heading.Height = Theme.S(28);
            return heading;
        }

        void CardSwitch(Panel card, string text, ToggleSwitch toggle, int y)
        {
            var label = CardLabel(card, text, y);
            label.Width -= toggle.Width + Theme.S(12);
            toggle.AccessibleName = label.Text;
            toggle.Location = new Point(card.Width - toggle.Width - Theme.S(12), Theme.S(y));
            toggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Controls.Add(toggle);
        }

        sealed class AboutCard : PaintedControl
        {
            readonly string _glyph;
            string _title, _desc;
            public AboutCard(string glyph, string title, string desc) { _glyph = glyph; _title = title; _desc = desc; }
            public void Set(string title, string desc) { _title = title; _desc = desc; Invalidate(); }

            static int TextLeft { get { return Theme.S(14) + Theme.S(36) + Theme.S(14); } }

            /// <summary>Altura para mostrar título e descrição inteiros (sem cortar com "…").</summary>
            public int HeightFor(int width)
            {
                int tw = Math.Max(1, width - TextLeft - Theme.S(16));
                int dh = string.IsNullOrEmpty(_desc) ? 0 : TextRenderer.MeasureText(_desc, Theme.Small, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                return Math.Max(Theme.S(64), Theme.S(12) + Theme.S(22) + Theme.S(2) + dh + Theme.S(14));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                PaintSettingsSurface(g, ClientRectangle, Theme.DesktopCard, Theme.DesktopBorder, 14);
                int tileSz = Theme.S(36);
                var tile = new Rectangle(Theme.S(14), Theme.S(14), tileSz, tileSz);
                Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 38 : 24, Theme.Accent), tile, Theme.Sf(9));
                Theme.Glyph(g, _glyph, tile, Theme.AccentText);
                int tx = TextLeft;
                int tw = Math.Max(1, Width - tx - Theme.S(16));
                Theme.Text1(g, _title, Theme.UiBold, Theme.Text, new Rectangle(tx, Theme.S(12), tw, Theme.S(22)));
                var dr = new Rectangle(tx, Theme.S(36), tw, Math.Max(1, Height - Theme.S(40)));
                TextRenderer.DrawText(g, _desc, Theme.Small, dr, Theme.SubText,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }

        /// <summary>Novidades de uma versão: título e cada item numa linha própria com marcador e respiro entre eles.</summary>
        sealed class NotesCard : PaintedControl
        {
            string _title = "";
            string[] _items = new string[0];

            public void Set(string title, string body)
            {
                _title = title ?? "";
                _items = (body ?? "").Replace("\r", "").Split('\n')
                    .Select(l => l.Trim()).Where(l => l.Length > 0)
                    .Select(l => l.TrimStart('\u2022', '-', '*', ' ')).ToArray();
                Invalidate();
            }

            static int TextWidth(int width) { return Math.Max(1, width - Theme.S(20) * 2 - Theme.S(18)); }
            static int Gap { get { return Theme.S(10); } }
            static int HeaderH { get { return Theme.S(18) + Theme.S(26) + Theme.S(14); } }

            public int HeightFor(int width)
            {
                int h = HeaderH;
                foreach (var it in _items)
                    h += TextRenderer.MeasureText(it, Theme.Ui, new Size(TextWidth(width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Gap;
                return h + Theme.S(8);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                PaintSettingsSurface(g, ClientRectangle, Theme.DesktopCard, Theme.DesktopBorder, 14);
                int x = Theme.S(20);
                Theme.Text1(g, _title, Theme.UiBold, Theme.Text, new Rectangle(x, Theme.S(18), Width - x * 2, Theme.S(26)));
                int y = HeaderH;
                g.DrawLine(Theme.PenOf(Theme.DesktopBorder), x, y - Theme.S(8), Width - x, y - Theme.S(8));
                int tw = TextWidth(Width);
                int lineH = TextRenderer.MeasureText("Ag", Theme.Ui).Height;
                Theme.Smooth(g);
                foreach (var it in _items)
                {
                    int h = TextRenderer.MeasureText(it, Theme.Ui, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                    float d = Theme.Sf(6);
                    using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, x + Theme.S(2), y + lineH / 2f - d / 2f, d, d);
                    TextRenderer.DrawText(g, it, Theme.Ui, new Rectangle(x + Theme.S(18), y, tw, h), Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    y += h + Gap;
                }
            }
        }
    }
}
