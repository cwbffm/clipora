using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// </summary>
    internal class FilterChips : PaintedControl
    {
        public string[] Labels = new string[0];
        public Color[] Colors = new Color[0];
        public string[] Glyphs = new string[0];
        public int[] Counts = new int[0];
        int _sel, _hover = -1, _scroll, _mode;
        bool _layoutDirty = true;
        readonly List<Rectangle> _r = new List<Rectangle>();
        Rectangle _left, _right;
        readonly ToolTip _tip = new ToolTip();
        public event Action<int> Changed;
        public FilterChips()
        {
            Height = Theme.S(34);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }
        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End ||
                key == Keys.Space || key == Keys.Enter || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Labels.Length == 0) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (_sel >= 0 && _sel < Labels.Length && Changed != null) Changed(_sel);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Labels.Length - 1 :
                e.KeyCode == Keys.Left ? Math.Max(0, _sel - 1) :
                e.KeyCode == Keys.Right ? Math.Min(Labels.Length - 1, _sel + 1) : -1;
            if (next < 0) return;
            Selected = next;
            AccessibleDescription = Labels[next];
            e.Handled = e.SuppressKeyPress = true;
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
        public int MinIconWidth
        {
            get
            {
                int n = Math.Min(6, Math.Max(1, Labels.Length));
                return Theme.S(8) + Theme.S(12) + n * Theme.S(30) + Math.Max(0, n - 1) * Theme.S(4);
            }
        }
        public bool IconOnly;
        Rectangle _toggleRect;
        public int Selected { get { return _sel; } set { if (value != _sel) { _sel = value; _layoutDirty = true; EnsureVisible(value); Invalidate(); if (Changed != null) Changed(value); } } }
        public void SetSelectedSilently(int i) { if (_sel != i) { _sel = i; _layoutDirty = true; } }
        public void UpdateHeight() { _layoutDirty = true; if (Height != Theme.S(34)) Height = Theme.S(34); Invalidate(); }

        string ChipText(int i, int mode) { return Labels[i] + (mode <= 1 && i < Counts.Length && Counts[i] > 0 ? "  " + Counts[i] : ""); }

        // modo 0: ícone+nome+contador · 1: ícone+nome · 2: só ícone+contador · 3: só ícone com rolagem
        const TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int LeftPart(int i, int mode)
        {
            if (mode >= 2) return Theme.S(23);
            if (i < Glyphs.Length && Glyphs[i] != null) return Theme.S(25);
            if (i > 0 && i < Colors.Length && !Colors[i].IsEmpty) return Theme.S(18);
            return Theme.S(9);
        }
        int CountW(Graphics g, int i, int mode)
        {
            if ((mode != 0 && mode != 2) || i >= Counts.Length || Counts[i] <= 0) return 0;
            return TextRenderer.MeasureText(g, Counts[i].ToString(), Theme.Small, Size.Empty, TF).Width + Theme.S(6);
        }
        int ChipW(Graphics g, int i, int mode)
        {
            if (mode == 2)
            {
                int cw = CountW(g, i, 2);
                return cw > 0 ? Theme.S(23) + cw + Theme.S(5) : Theme.S(32);
            }
            if (mode >= 3) return Theme.S(30);
            int tw = TextRenderer.MeasureText(g, Labels[i], i == _sel ? Theme.SmallBold : Theme.Small, Size.Empty, TF).Width;
            return LeftPart(i, mode) + tw + CountW(g, i, mode) + Theme.S(8);
        }

        void Arrange(Graphics g)
        {
            _r.Clear();
            int padL = Theme.S(8), padR = Theme.S(12), gap = Theme.S(4), h = Theme.S(26), y = (Height - h) / 2;
            int toggleW = Theme.S(26);
            _toggleRect = new Rectangle(Width - padR - toggleW, y, toggleW, h);
            int avail = Math.Max(Theme.S(60), _toggleRect.Left - padL - Theme.S(6));
            _mode = IconOnly ? 2 : 0;
            for (; _mode < 3; _mode++)
            {
                int total = 0;
                for (int i = 0; i < Labels.Length; i++) total += ChipW(g, i, _mode);
                total += gap * Math.Max(0, Labels.Length - 1);
                if (total <= avail) break;
            }
            bool scroll = _mode == 3;
            int m = _mode;
            int arrow = scroll ? Theme.S(26) : 0;
            int n = Labels.Length;
            int sumNat = 0;
            var nat = new int[n];
            for (int i = 0; i < n; i++) { nat[i] = ChipW(g, i, m); sumNat += nat[i]; }
            int extra = (!scroll && n > 1) ? Math.Max(0, avail - sumNat - gap * (n - 1)) : 0;
            int per = n > 0 ? extra / n : 0;
            int rem = n > 0 ? extra - per * n : 0;
            int x = padL + arrow - (scroll ? _scroll : 0);
            for (int i = 0; i < n; i++)
            {
                int w = nat[i] + per + (i < rem ? 1 : 0);
                _r.Add(new Rectangle(x, y, w, h));
                x += w + gap;
            }
            int content = x - gap + arrow + (scroll ? _scroll : 0);
            int areaW = _toggleRect.Left - Theme.S(4);
            if (scroll)
            {
                int max = Math.Max(0, content - areaW);
                if (_scroll > max) { _scroll = max; Arrange(g); return; }
                _left = _scroll > 0 ? new Rectangle(0, 0, arrow + Theme.S(4), Height) : Rectangle.Empty;
                _right = _scroll < max ? new Rectangle(areaW - arrow - Theme.S(4), 0, arrow + Theme.S(4), Height) : Rectangle.Empty;
            }
            else { _scroll = 0; _left = _right = Rectangle.Empty; }
        }

        void EnsureVisible(int i)
        {
            if (i < 0 || i >= _r.Count || _mode != 3) return;
            var r = _r[i];
            int rightLimit = _toggleRect.Left - Theme.S(34);
            if (r.Left < Theme.S(30)) _scroll -= Theme.S(30) - r.Left;
            else if (r.Right > rightLimit) _scroll += r.Right - rightLimit;
            _scroll = Math.Max(0, _scroll);
        }

        void ScrollBy(int d) { _scroll = Math.Max(0, _scroll + d); _layoutDirty = true; Invalidate(); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); _layoutDirty = true; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (_mode == 3) ScrollBy(-e.Delta / 2); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = _toggleRect.Contains(e.Location) ? -4 : _left.Contains(e.Location) ? -2 : _right.Contains(e.Location) ? -3 : _r.FindIndex(r => r.Contains(e.Location));
            if (h != _hover)
            {
                _hover = h;
                Cursor = h != -1 ? Cursors.Hand : Cursors.Default;
                Invalidate();
                string tipText = "";
                if (h == -4) tipText = I18n.T(IconOnly ? "Mostrar nomes dos filtros" : "Compactar filtros (só ícones)");
                else if (h >= 0 && h < Labels.Length && _mode >= 1)
                    tipText = Labels[h] + (h < Counts.Length && Counts[h] > 0 ? " (" + Counts[h] + ")" : "");
                _tip.SetToolTip(this, tipText);
            }
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; _tip.SetToolTip(this, ""); Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (_toggleRect.Contains(e.Location)) { IconOnly = !IconOnly; _layoutDirty = true; Invalidate(); return; }
            if (_left.Contains(e.Location)) { ScrollBy(-Width / 2); return; }
            if (_right.Contains(e.Location)) { ScrollBy(Width / 2); return; }
            int h = _r.FindIndex(r => r.Contains(e.Location));
            if (h >= 0) Selected = h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            if (_layoutDirty) { Arrange(g); _layoutDirty = false; }
            int m = _mode;
            int clipRight = _toggleRect.IsEmpty ? Width : _toggleRect.Left - Theme.S(4);
            var stClip = g.Save();
            g.SetClip(new Rectangle(0, 0, clipRight, Height));
            for (int i = 0; i < _r.Count; i++)
            {
                var r = _r[i];
                if (r.Right < 0 || r.Left > clipRight) continue;
                bool sel = i == _sel, hov = i == _hover;
                float rad = Theme.Sf(8);
                Color col = i < Colors.Length ? Colors[i] : Color.Empty;
                if (sel)
                {
                    Color fill = col.IsEmpty ? Theme.Selected : Theme.Blend(Theme.Bg, col, Theme.IsDark ? 0.26f : 0.16f);
                    Theme.FillRound(g, fill, r, rad);
                }
                else if (hov)
                {
                    Theme.FillRound(g, Theme.Hover, r, rad);
                }
                if (m >= 3)
                {
                    string glyph = i < Glyphs.Length && !string.IsNullOrEmpty(Glyphs[i]) ? Glyphs[i] : "\uE8FD";
                    Color icCol = col.IsEmpty ? (sel ? Theme.AccentText : (hov ? Theme.Text : Theme.SubText)) : col;
                    Theme.Glyph(g, glyph, r, icCol, Theme.IconSmall);
                    continue;
                }
                if (m == 2)
                {
                    int natW2 = ChipW(g, i, 2);
                    int cx2 = r.X + Math.Max(0, (r.Width - natW2) / 2);
                    string glyph = i < Glyphs.Length && !string.IsNullOrEmpty(Glyphs[i]) ? Glyphs[i] : "\uE8FD";
                    Color icCol = col.IsEmpty ? (sel ? Theme.AccentText : (hov ? Theme.Text : Theme.SubText)) : col;
                    int cwid2 = CountW(g, i, 2);
                    if (cwid2 > 0)
                    {
                        Theme.Glyph(g, glyph, new Rectangle(cx2 + Theme.S(5), r.Y, Theme.S(16), r.Height), icCol, Theme.IconSmall);
                        Color textCol2 = sel ? (col.IsEmpty ? Theme.AccentText : Theme.Text) : (hov ? Theme.Text : Theme.Faint);
                        TextRenderer.DrawText(g, Counts[i].ToString(), sel ? Theme.SmallBold : Theme.Small, new Rectangle(cx2 + Theme.S(21), r.Y, cwid2, r.Height), textCol2, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TF);
                    }
                    else Theme.Glyph(g, glyph, r, icCol, Theme.IconSmall);
                    continue;
                }
                int natW = ChipW(g, i, m);
                int cx = r.X + Math.Max(0, (r.Width - natW) / 2);
                int lp = LeftPart(i, m);
                if (i < Glyphs.Length && Glyphs[i] != null)
                    Theme.Glyph(g, Glyphs[i], new Rectangle(cx + Theme.S(7), r.Y, Theme.S(16), r.Height), col.IsEmpty ? (sel ? Theme.AccentText : Theme.SubText) : col, Theme.IconSmall);
                else if (i > 0 && !col.IsEmpty)
                    g.FillEllipse(Theme.BrushOf(col), cx + Theme.S(8), r.Y + r.Height / 2f - Theme.S(3), Theme.S(6), Theme.S(6));
                int cwid = CountW(g, i, m);
                var lr = new Rectangle(cx + lp, r.Y, Math.Max(1, natW - lp - cwid - Theme.S(6)), r.Height);
                Color textCol = sel ? (col.IsEmpty ? Theme.AccentText : Theme.Text) : (hov ? Theme.Text : Theme.SubText);
                TextRenderer.DrawText(g, Labels[i], sel ? Theme.SmallBold : Theme.Small, lr, textCol, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TF);
                if (cwid > 0)
                    TextRenderer.DrawText(g, Counts[i].ToString(), Theme.Small, new Rectangle(cx + natW - cwid - Theme.S(4), r.Y, cwid, r.Height), sel ? textCol : Theme.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TF);
            }
            if (Focused && ShowFocusCues && _sel >= 0 && _sel < _r.Count)
                Theme.DrawRound(g, Theme.Accent, _r[_sel], Theme.Sf(8), Theme.Sf(1.5f));
            // setas de rolagem (quando não cabe)
            foreach (var pair in new[] { new { R = _left, G = "\uE76B", Id = -2 }, new { R = _right, G = "\uE76C", Id = -3 } })
            {
                if (pair.R.IsEmpty) continue;
                using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(pair.R, pair.Id == -2 ? Theme.Bg : Color.FromArgb(0, Theme.Bg), pair.Id == -2 ? Color.FromArgb(0, Theme.Bg) : Theme.Bg, 0f))
                    g.FillRectangle(lg, pair.R);
                var c = new Rectangle(pair.Id == -2 ? pair.R.X + Theme.S(2) : pair.R.Right - Theme.S(24), (Height - Theme.S(22)) / 2, Theme.S(22), Theme.S(22));
                Theme.FillRound(g, _hover == pair.Id ? Theme.Hover : Theme.Surface, c, Theme.S(11));
                Theme.DrawRound(g, Theme.Border, c, Theme.S(11));
                Theme.Glyph(g, pair.G, c, Theme.Text, Theme.IconSmall);
            }
            g.Restore(stClip);
            if (!_toggleRect.IsEmpty)
            {
                bool hovT = _hover == -4;
                if (IconOnly || hovT)
                    Theme.FillRound(g, IconOnly ? Theme.Selected : Theme.Hover, _toggleRect, Theme.Sf(7));
                Theme.Glyph(g, IconOnly ? "\uE8A9" : "\uE8EC", _toggleRect, IconOnly ? Theme.AccentText : (hovT ? Theme.Text : Theme.Faint), Theme.IconSmall);
            }
        }
    }

    /// <summary>Cartões com miniaturas dos temas prontos.</summary>
    internal class PresetPicker : PaintedControl
    {
        int _sel, _hover = -1;
        readonly List<Rectangle> _r = new List<Rectangle>();
        public event Action<int> Changed;
        public int[] Choices;
        public PresetPicker()
        {
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }
        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                key == Keys.Home || key == Keys.End || key == Keys.Space || key == Keys.Enter || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Choices == null || Choices.Length == 0) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (Changed != null) Changed(_sel);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            int idx = Array.IndexOf(Choices, _sel);
            if (idx < 0) idx = 0;
            int cols = ColumnsFor(Width);
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Choices.Length - 1 :
                e.KeyCode == Keys.Left ? Math.Max(0, idx - 1) :
                e.KeyCode == Keys.Right ? Math.Min(Choices.Length - 1, idx + 1) :
                e.KeyCode == Keys.Up ? Math.Max(0, idx - cols) :
                e.KeyCode == Keys.Down ? Math.Min(Choices.Length - 1, idx + cols) : -1;
            if (next < 0) return;
            Selected = Choices[next];
            AccessibleDescription = I18n.T(Theme.PresetNames[Choices[next]]);
            e.Handled = e.SuppressKeyPress = true;
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        public int Selected { get { return _sel; } set { if (value != _sel) { _sel = value; Invalidate(); if (Changed != null) Changed(value); } } }
        public int PreviewHeight = 46;
        int ColumnsFor(int width) { return Math.Max(1, Math.Min(Choices.Length, width / Theme.S(106))); }

        public int HeightFor(int width)
        {
            if (Choices == null) return 0;
            int columns = ColumnsFor(width);
            return (Choices.Length + columns - 1) / columns * Theme.S(PreviewHeight + 42);
        }

        void Arrange()
        {
            _r.Clear();
            if (Choices == null || Choices.Length == 0) return;
            int gap = Theme.S(8);
            int columns = ColumnsFor(Width);
            int width = Math.Max(1, (Width - gap * (columns - 1)) / columns);
            for (int i = 0; i < Choices.Length; i++)
                _r.Add(new Rectangle(i % columns * (width + gap), i / columns * Theme.S(PreviewHeight + 42), width, Theme.S(PreviewHeight + 35)));
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = _r.FindIndex(r => r.Contains(e.Location)); if (h != _hover) { _hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { int h = _r.FindIndex(r => r.Contains(e.Location)); if (h >= 0) Selected = Choices[h]; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.Smooth(g);
            Arrange();
            for (int i = 0; i < _r.Count; i++)
            {
                var r = _r[i];
                int preset = Choices[i];
                bool sel = preset == _sel;
                var mini = new Rectangle(r.X + Theme.S(6), r.Y + Theme.S(6), r.Width - Theme.S(12), Theme.S(PreviewHeight));
                if (mini.Width < Theme.S(34)) continue;
                Theme.FillAndDrawRound(g, sel ? Theme.Selected : (i == _hover ? Theme.Hover : Theme.Surface), sel ? Theme.Accent : Theme.Border, r, Theme.Sf(10), sel ? Theme.Sf(1.8f) : 1f);
                if (preset == Theme.DefaultPreset)
                {
                    DrawPreview(g, mini, 2);
                    var state = g.Save();
                    using (var lit = new System.Drawing.Drawing2D.GraphicsPath())
                    {
                        lit.AddPolygon(new[] { mini.Location, new Point(mini.X + mini.Width * 3 / 4, mini.Y),
                            new Point(mini.X + mini.Width / 3, mini.Bottom), new Point(mini.Left, mini.Bottom) });
                        g.SetClip(lit, System.Drawing.Drawing2D.CombineMode.Intersect);
                        DrawPreview(g, mini, 3);
                    }
                    g.Restore(state);
                }
                else DrawPreview(g, mini, preset);

                if (sel)
                {
                    int dot = Theme.S(12);
                    var chk = new Rectangle(mini.Right - dot - Theme.S(3), mini.Y + Theme.S(3), dot, dot);
                    g.FillEllipse(Theme.BrushOf(Theme.Accent), chk);
                    Theme.Glyph(g, "\uE73E", chk, Theme.OnAccent, Theme.IconSmall);
                }

                int labelX = r.X + Theme.S(4);
                TextRenderer.DrawText(g, I18n.T(Theme.PresetNames[preset]), WStyle.Font(12.5f, sel),
                    new Rectangle(labelX, mini.Bottom + Theme.S(2), Math.Max(1, r.Right - labelX - Theme.S(4)), r.Bottom - mini.Bottom - Theme.S(3)),
                    sel ? Theme.AccentText : Theme.SubText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (Focused && ShowFocusCues && sel)
                    Theme.DrawRound(g, Theme.Accent, RectangleF.Inflate(r, -2f, -2f), Theme.Sf(8), Theme.Sf(1.5f));
            }
        }

        static void DrawPreview(Graphics g, Rectangle mini, int preset)
        {
            if (mini.Width < Theme.S(34)) return;
            Color bg = Theme.PresetPreviewBg(preset), sf = Theme.PresetPreviewSurface(preset), bd = Theme.PresetPreviewBorder(preset), ac = Theme.PresetPreviewAccent(preset), tx = Theme.PresetPreviewText(preset);
            Theme.FillAndDrawRound(g, bg, bd, mini, Theme.Sf(6), 1f);

            // mini sidebar esquerda + área principal fiel ao layout do Clipora
            Func<int, int> sy = n => n * mini.Height / 46;
            int sideW = Math.Max(Theme.S(20), mini.Width / 4);
            var sideR = new RectangleF(mini.X + 1, mini.Y + 1, sideW, mini.Height - 2);
            Theme.FillRound(g, sf, sideR, Theme.Sf(5));
            g.DrawLine(Theme.PenOf(bd), mini.X + sideW, mini.Y + 1, mini.X + sideW, mini.Bottom - 1);
            Theme.FillRound(g, ac, new RectangleF(mini.X + Theme.S(4), mini.Y + sy(8), sideW - Theme.S(8), Theme.S(4)), Theme.Sf(2));
            Theme.FillRound(g, Color.FromArgb(95, tx), new RectangleF(mini.X + Theme.S(4), mini.Y + sy(16), sideW - Theme.S(10), Theme.S(3)), Theme.Sf(1.5f));
            Theme.FillRound(g, Color.FromArgb(70, tx), new RectangleF(mini.X + Theme.S(4), mini.Y + sy(23), sideW - Theme.S(9), Theme.S(3)), Theme.Sf(1.5f));

            int rx = mini.X + sideW + Theme.S(5), rw = Math.Max(Theme.S(12), mini.Right - rx - Theme.S(5));
            Theme.FillAndDrawRound(g, sf, bd, new RectangleF(rx, mini.Y + sy(5), rw, Theme.S(8)), Theme.Sf(3), 1f);
            var selRow = new RectangleF(rx, mini.Y + sy(17), rw, Theme.S(11));
            Theme.FillRound(g, Theme.Blend(bg, ac, 0.26f), selRow, Theme.Sf(3));
            Theme.FillRound(g, ac, new RectangleF(selRow.X + 1, selRow.Y + Theme.S(2), Theme.Sf(2.2f), selRow.Height - Theme.S(4)), Theme.Sf(1));
            Theme.FillRound(g, Color.FromArgb(185, tx), new RectangleF(selRow.X + Theme.S(6), selRow.Y + Theme.S(4), Math.Max(Theme.S(8), rw * 0.52f), Theme.S(3)), Theme.Sf(1.5f));
            Theme.FillRound(g, sf, new RectangleF(rx, mini.Y + sy(31), rw, Theme.S(9)), Theme.Sf(3));
            Theme.FillRound(g, Color.FromArgb(110, tx), new RectangleF(rx + Theme.S(5), mini.Y + sy(34), Math.Max(Theme.S(8), rw * 0.42f), Theme.S(3)), Theme.Sf(1.5f));
        }
    }

    /// <summary>Interruptor liga/desliga.</summary>
    internal class ToggleSwitch : PaintedControl
    {
        bool _on;
        public event EventHandler CheckedChanged;
        public ToggleSwitch()
        {
            Size = new Size(Theme.S(42), Theme.S(32)); // área de clique 32px; o desenho continua com 22px
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }
        public bool Checked { get { return _on; } set { if (_on != value) { _on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } } }
        protected override void OnClick(EventArgs e) { Checked = !Checked; }
        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Space || key == Keys.Enter || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                Checked = !Checked;
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.Smooth(g);
            float vh = Math.Min(Height - 2f, Theme.S(22));
            float top = (Height - vh) / 2f;
            var r = new RectangleF(0.5f, top, Width - 1, vh - 1);
            Theme.FillRound(g, _on ? Theme.Accent : Theme.Surface2, r, r.Height / 2);
            if (!_on) Theme.DrawRound(g, Theme.Border, r, r.Height / 2);
            if (Focused && ShowFocusCues) Theme.DrawRound(g, Theme.Accent, RectangleF.Inflate(r, 2f, 2f), (r.Height + 4) / 2);
            float d = vh - Theme.S(8);
            float x = _on ? Width - d - Theme.S(4) : Theme.S(4);
            g.FillEllipse(Theme.BrushOf(_on ? Theme.OnAccent : Theme.SubText), x, top + Theme.S(4), d, d);
        }
    }

    /// <summary>Botão arredondado.</summary>
    internal class DarkButton : PaintedControl
    {
        public bool Primary, Danger, AccentOutline;
        /// <summary>Estilo da janela principal: principal em degradê do destaque, secundário translúcido com borda fina.</summary>
        public bool DesignStyle;
        public string Glyph;
        bool _hover, _down;
        public DarkButton()
        {
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
            Font = Theme.Ui;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
        }
        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Space || key == Keys.Enter || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                OnClick(EventArgs.Empty);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            if (DesignStyle && Enabled)
            {
                if (Primary) WStyle.PrimaryButton(g, new RectangleF(0.5f, 0.5f, Width - 1, Height - Theme.S(4)), _hover, _down);
                else
                    using (var path = WStyle.Round(r, Theme.Sf(10)))
                    {
                        using (var b = new SolidBrush(_hover ? WStyle.ButtonHover : (Theme.IsDark ? Color.FromArgb(15, 255, 255, 255) : Color.FromArgb(10, 0, 0, 0)))) g.FillPath(b, path);
                        using (var pen = new Pen(Danger && _hover ? Color.FromArgb(150, Theme.Danger) : WStyle.SoftLine, 1f)) g.DrawPath(pen, path);
                    }
                Color dink = Primary ? WStyle.OnPrimary : Danger ? Theme.Danger : Theme.Text;
                var tr = Primary ? new Rectangle(0, 0, Width, Height - Theme.S(4)) : ClientRectangle;
                var font = Primary ? WStyle.Font(13f, true) : WStyle.Font(12.5f, false);
                var textBounds = Rectangle.Inflate(tr, -Theme.S(4), 0);
                if (!string.IsNullOrEmpty(Glyph))
                {
                    int icon = Theme.S(16), gap = Theme.S(7);
                    int textWidth = TextRenderer.MeasureText(g, Text, font, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (icon + gap + textWidth <= textBounds.Width)
                    {
                        int left = textBounds.Left + (textBounds.Width - icon - gap - textWidth) / 2;
                        Theme.Glyph(g, Glyph, new Rectangle(left, tr.Top + (tr.Height - icon) / 2, icon, icon), dink);
                        int start = left + icon + gap;
                        textBounds = new Rectangle(start, tr.Top, textWidth + Theme.S(2), tr.Height);
                    }
                }
                TextRenderer.DrawText(g, Text, font, textBounds, dink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                if (Focused && ShowFocusCues)
                    Theme.DrawRound(g, Theme.Accent, RectangleF.Inflate(r, -1.5f, -1.5f), Theme.Sf(8.5f), Theme.Sf(1.5f));
                return;
            }
            Color bg = !Enabled ? Theme.Surface2 : Primary ? (_hover ? Theme.Accent : Theme.AccentDim) : (_hover ? Theme.Hover : Theme.Surface);
            if (Enabled && _down) bg = Theme.Blend(bg, Theme.IsDark ? Color.Black : Color.Gray, 0.12f);
            Theme.FillRound(g, bg, r, Theme.Sf(8));
            if (!Primary) Theme.DrawRound(g, AccentOutline && Enabled ? Theme.Accent : _hover && Enabled
                ? Color.FromArgb(145, Danger ? Theme.Danger : Theme.Accent) : Theme.Border, r, Theme.Sf(8));
            Color ink = !Enabled ? Theme.Disabled : Danger ? Theme.Danger : (Primary ? Theme.InkFor(bg) : Theme.Text);
            if (string.IsNullOrEmpty(Glyph)) TextRenderer.DrawText(g, Text, Font, Rectangle.Inflate(ClientRectangle, -Theme.S(4), 0), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            else if (string.IsNullOrEmpty(Text) || Width < Theme.S(64)) Theme.Glyph(g, Glyph, ClientRectangle, ink);
            else
            {
                int icon = Theme.S(20), gap = Theme.S(7);
                int text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int x = Math.Max(Theme.S(4), (Width - icon - gap - text) / 2);
                Theme.Glyph(g, Glyph, new Rectangle(x, 0, icon, Height), ink);
                x += icon + gap;
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Math.Max(0, Width - x - Theme.S(4)), Height), ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (Focused && ShowFocusCues && Enabled)
                Theme.DrawRound(g, Theme.Accent, RectangleF.Inflate(r, -1.5f, -1.5f), Theme.Sf(6.5f), Theme.Sf(1.5f));
        }
    }

    internal sealed class ThemeChoice : PaintedControl
    {
        readonly ContextMenuStrip _menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false };
        public string[] Options = new string[0];
        public event EventHandler SelectedIndexChanged;
        int _selectedIndex = -1;
        readonly TextBox _editor;

        public ThemeChoice(bool editable = false)
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.ComboBox;
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
            if (editable)
            {
                _editor = new TextBox { BorderStyle = BorderStyle.None, Font = Theme.Ui, BackColor = Theme.Surface, ForeColor = Theme.Text };
                _editor.GotFocus += (sender, e) => Invalidate();
                _editor.LostFocus += (sender, e) => Invalidate();
                _editor.KeyDown += (sender, e) =>
                {
                    if (e.KeyCode != Keys.Down || !e.Alt) return;
                    e.Handled = e.SuppressKeyPress = true;
                    ShowOptions();
                };
                Controls.Add(_editor);
            }
        }

        public override string Text
        {
            get { return _editor != null ? _editor.Text : SelectedIndex >= 0 ? Options[SelectedIndex] : ""; }
            set { if (_editor != null) _editor.Text = value; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_editor != null)
                _editor.SetBounds(Theme.S(11), Math.Max(0, (Height - _editor.PreferredHeight) / 2),
                    Math.Max(1, Width - Theme.S(40)), _editor.PreferredHeight);
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value < 0 || value >= Options.Length) return;
                if (_editor != null) _editor.Text = Options[value];
                if (value == _selectedIndex) return;
                _selectedIndex = value;
                AccessibleDescription = Options[value];
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        void ShowOptions()
        {
            if (_editor != null) _editor.Focus(); else Focus();
            while (_menu.Items.Count > 0) _menu.Items[0].Dispose();
            for (int i = 0; i < Options.Length; i++)
            {
                int index = i;
                var option = new ToolStripMenuItem(Options[i]) { Checked = _editor != null ? string.Equals(_editor.Text, Options[i], StringComparison.OrdinalIgnoreCase) : i == SelectedIndex, ForeColor = Theme.Text };
                option.Click += (sender, e) => SelectedIndex = index;
                _menu.Items.Add(option);
            }
            _menu.Font = Theme.Ui;
            _menu.Show(this, new Point(0, Height));
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); ShowOptions(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override bool IsInputKey(Keys keys) { var key = keys & Keys.KeyCode; return key == Keys.Down || key == Keys.Enter || key == Keys.Space || base.IsInputKey(keys); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down)
            {
                e.Handled = e.SuppressKeyPress = true;
                ShowOptions();
            }
            else base.OnKeyDown(e);
        }
        protected override void Dispose(bool disposing) { if (disposing) _menu.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Theme.Bg : Parent.BackColor);
            Theme.Smooth(g);
            Theme.FillAndDrawRound(g, Theme.Surface, ContainsFocus ? Theme.Accent : Theme.Border,
                new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Sf(8));
            if (_editor == null) Theme.Text1(g, Text, Theme.Ui, Theme.Text,
                new Rectangle(Theme.S(11), 0, Math.Max(1, Width - Theme.S(39)), Height));
            if (_editor != null) { _editor.BackColor = Theme.Surface; _editor.ForeColor = Theme.Text; }
            Theme.Glyph(g, "", new Rectangle(Width - Theme.S(29), 0, Theme.S(24), Height), Theme.SubText);
        }
    }

    /// <summary>Seletor segmentado (ex.: Automático | Claro | Escuro).</summary>
    internal class Segmented : PaintedControl
    {
        public bool Underline { get; set; }
        public bool Vertical { get; set; }
        public string[] Options = new string[0];
        public string[] Glyphs = null;
        public bool ShowMaterialTiles;
        public bool RadioTiles, HistoryTiles;
        int _sel, _hover = -1;
        readonly ToolTip _tip = new ToolTip();
        public event Action<int> Changed;
        public Segmented()
        {
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                key == Keys.Home || key == Keys.End || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Options.Length == 0) return;
            int verticalStep = ShowMaterialTiles ? 2 : 1;
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Options.Length - 1 :
                e.KeyCode == Keys.Left ? Math.Max(0, Selected - 1) :
                e.KeyCode == Keys.Right ? Math.Min(Options.Length - 1, Selected + 1) :
                e.KeyCode == Keys.Up ? Math.Max(0, Selected - verticalStep) :
                e.KeyCode == Keys.Down ? Math.Min(Options.Length - 1, Selected + verticalStep) : -1;
            if (next < 0) return;
            Selected = next;
            AccessibleDescription = Options[next];
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
        public int Selected { get { return _sel; } set { if (value != _sel) { _sel = value; Invalidate(); if (Changed != null) Changed(value); } } }
        Rectangle Slot(int i)
        {
            if (ShowMaterialTiles && Options.Length == 4)
            {
                int gap = Theme.S(6);
                int tileWidth = (Width - gap) / 2;
                int h = (Height - gap) / 2;
                return new Rectangle(i % 2 * (tileWidth + gap), i / 2 * (h + gap), tileWidth, h);
            }
            if (Vertical)
            {
                int gap = Theme.S(5);
                int n = Math.Max(1, Options.Length);
                int h = Math.Max(Theme.S(24), (Height - gap * (n - 1)) / n);
                return new Rectangle(0, i * (h + gap), Width, h);
            }
            int w = (Width - Theme.S(6)) / Math.Max(1, Options.Length);
            return new Rectangle(Theme.S(3) + i * w, Theme.S(3), w, Height - Theme.S(6));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1; for (int i = 0; i < Options.Length; i++) if (Slot(i).Contains(e.Location)) h = i;
            if (h != _hover)
            {
                _hover = h; Invalidate();
                _tip.SetToolTip(this, h >= 0 && h < Options.Length ? Options[h] : "");
            }
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { for (int i = 0; i < Options.Length; i++) if (Slot(i).Contains(e.Location)) Selected = i; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Vertical) Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Surface);
            else if (Underline) g.Clear(EmojiPanel.Graphite);
            else Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.Smooth(g);
            if (Vertical)
            {
                for (int i = 0; i < Options.Length; i++)
                {
                    var r = Slot(i);
                    bool sel = i == _sel;
                    bool iconOnly = Glyphs != null && i < Glyphs.Length && !string.IsNullOrEmpty(Glyphs[i]);
                    Color fill = sel ? Theme.Selected : (i == _hover ? Theme.Hover : (iconOnly ? Color.Transparent : Theme.Bg));
                    if (fill != Color.Transparent) Theme.FillRound(g, fill, r, Theme.Sf(7));
                    if (sel || !iconOnly) Theme.DrawRound(g, sel ? Color.FromArgb(165, Theme.Accent) : Theme.Border, r, Theme.Sf(7));
                    if (iconOnly)
                    {
                        Theme.Glyph(g, Glyphs[i], r, sel ? Theme.AccentText : (i == _hover ? Theme.Text : Theme.SubText));
                    }
                    else
                    {
                        if (sel) Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + Theme.S(2), r.Y + Theme.S(6), Theme.Sf(2.5f), Math.Max(Theme.S(6), r.Height - Theme.S(12))), Theme.Sf(1.25f));
                        TextRenderer.DrawText(g, Options[i], sel ? Theme.SmallBold : Theme.Small, r, sel ? Theme.AccentText : Theme.SubText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    }
                }
                return;
            }
            if (RadioTiles || HistoryTiles || ShowMaterialTiles)
            {
                for (int i = 0; i < Options.Length; i++)
                {
                    var r = Rectangle.Inflate(Slot(i), ShowMaterialTiles ? 0 : -Theme.S(4), 0);
                    if (r.Width < 8 || r.Height < 12) continue;
                    bool selected = i == _sel;
                    Theme.FillAndDrawRound(g, selected ? Theme.Selected : i == _hover ? Theme.Hover : Theme.Surface,
                        selected ? Theme.Accent : Theme.Border, r, Theme.Sf(9), selected ? Theme.Sf(1.5f) : 1f);
                    var sample = new Rectangle(r.X + Theme.S(8), r.Y + Theme.S(7), r.Width - Theme.S(16), r.Height - Theme.S(31));
                    if (sample.Width > 0 && sample.Height > 0)
                    {
                        if (ShowMaterialTiles)
                            SettingsForm.PaintMaterialSample(g, sample, i);
                        else if (HistoryTiles)
                            PaintHistoryStyle(g, sample, i);
                    }
                    if (RadioTiles || HistoryTiles)
                    {
                        int size = Theme.S(12);
                        int cx = r.X + Theme.S(12);
                        int cy = RadioTiles ? r.Top + (r.Height - size) / 2 : r.Bottom - Theme.S(18);
                        g.DrawEllipse(Theme.PenOf(selected ? Theme.Accent : Theme.SubText), cx, cy, size, size);
                        if (selected) g.FillEllipse(Theme.BrushOf(Theme.Accent), cx + Theme.S(3), cy + Theme.S(3), Theme.S(6), Theme.S(6));
                        if (RadioTiles)
                        {
                            Theme.Text1(g, Options[i], Theme.Ui, Theme.Text,
                                new Rectangle(cx + size + Theme.S(5), r.Y, Math.Max(1, r.Right - cx - size - Theme.S(8)), r.Height));
                            continue;
                        }
                    }
                    Theme.Text1(g, Options[i], selected ? Theme.UiBold : Theme.Ui, selected ? Theme.AccentText : Theme.Text,
                        new Rectangle(r.X, r.Bottom - Theme.S(23), r.Width, Theme.S(21)), TextFormatFlags.HorizontalCenter);
                }
                return;
            }
            if (!Underline) Theme.FillRound(g, Theme.Surface2, new RectangleF(0, 0, Width - 1, Height - 1), Theme.Sf(9));
            for (int i = 0; i < Options.Length; i++)
            {
                var r = Slot(i);
                bool sel = i == _sel;
                bool iconOnly = Glyphs != null && i < Glyphs.Length && !string.IsNullOrEmpty(Glyphs[i]);
                if (Underline && sel) g.FillRectangle(Theme.BrushOf(EmojiPanel.FocusColor), r.Left, Height - Theme.S(3), r.Width, Theme.S(2));
                else if (sel) { Theme.FillAndDrawRound(g, Enabled ? Theme.Selected : Theme.Surface, Focused && ShowFocusCues ? Theme.Accent : Enabled ? Theme.Blend(Theme.Border, Theme.Accent, 0.40f) : Theme.Border, r, Theme.Sf(7)); }
                else if (Enabled && i == _hover) Theme.FillRound(g, Theme.Hover, r, Theme.Sf(7));
                if (iconOnly)
                    Theme.Glyph(g, Glyphs[i], r, !Enabled ? Theme.Disabled : sel ? Theme.AccentText : (i == _hover ? Theme.Text : Theme.SubText));
                else
                    TextRenderer.DrawText(g, Options[i], sel ? Theme.UiBold : Theme.Ui, r, !Enabled ? Theme.Disabled : Underline ? (sel ? EmojiPanel.Ink : EmojiPanel.Muted) : sel ? Theme.Text : Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
        static void PaintHistoryStyle(Graphics g, Rectangle sample, int style)
        {
            int width = Math.Min(sample.Width, Theme.S(122));
            int x = sample.X + (sample.Width - width) / 2;
            int height = Math.Max(1, (sample.Height - Theme.S(10)) / 3);
            for (int line = 0; line < 3; line++)
            {
                int y = sample.Y + line * (height + Theme.S(4));
                if (style == 0)
                    Theme.FillRound(g, Theme.Surface2, new Rectangle(x, y, width, height), Theme.Sf(4));
                g.FillEllipse(Theme.BrushOf(Theme.Faint), x + Theme.S(6), y + height / 2 - Theme.S(2), Theme.S(4), Theme.S(4));
                Theme.FillRound(g, Theme.SubText, new RectangleF(x + Theme.S(18), y + height / 2f - 1, Math.Max(1, width * .65f), Theme.Sf(3)), Theme.Sf(1.5f));
            }
        }
    }

    /// <summary>Linha de bolinhas de cor (cor de destaque, tom de pele).</summary>
    internal class SwatchPicker : PaintedControl
    {
        public bool Vertical = false;
        public bool SquareSwatches;
        /// <summary>Índice que não aparece na linha (tem controle próprio), sem mudar os índices salvos.</summary>
        public int Hidden = -1;
        public Color[] Colors = new Color[0];
        public string[] Names = new string[0];
        public string Label = "";
        int _sel, _hover = -1;
        readonly ToolTip _tip = new ToolTip();
        public event Action<int> Changed;
        public event Action<int> Clicked;
        public SwatchPicker()
        {
            Height = Theme.S(30);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }
        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                key == Keys.Home || key == Keys.End || key == Keys.Space || key == Keys.Enter || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Colors == null || Colors.Length == 0) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (Clicked != null) Clicked(_sel);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Colors.Length - 1 :
                e.KeyCode == Keys.Left || e.KeyCode == Keys.Up ? Math.Max(0, _sel - 1) :
                e.KeyCode == Keys.Right || e.KeyCode == Keys.Down ? Math.Min(Colors.Length - 1, _sel + 1) : -1;
            if (next < 0) return;
            if (next == Hidden) next += next > _sel ? 1 : -1;
            if (next < 0 || next >= Colors.Length) return;
            Selected = next;
            if (next < Names.Length) AccessibleDescription = Names[next];
            if (Clicked != null) Clicked(next);
            e.Handled = e.SuppressKeyPress = true;
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
        public int Selected { get { return _sel; } set { if (value != _sel) { _sel = value; Invalidate(); if (Changed != null) Changed(value); } } }
        Rectangle Slot(int i)
        {
            int size = Vertical ? Width : Height;
            if (i == Hidden) return Rectangle.Empty;
            int offset = (Hidden >= 0 && i > Hidden ? i - 1 : i) * (size + Theme.S(6));
            return new Rectangle(Vertical ? 0 : offset, Vertical ? offset : 0, size, size);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1; for (int i = 0; i < Colors.Length; i++) if (Slot(i).Contains(e.Location)) h = i;
            if (h != _hover) { _hover = h; Invalidate(); _tip.SetToolTip(this, h >= 0 && h < Names.Length ? Names[h] : ""); }
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { for (int i = 0; i < Colors.Length; i++) if (Slot(i).Contains(e.Location)) { Selected = i; if (Clicked != null) Clicked(i); break; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.Smooth(g);
            for (int i = 0; i < Colors.Length; i++)
            {
                var r = Slot(i);
                if (r.IsEmpty) continue;
                if (SquareSwatches)
                {
                    Color color = Colors[i].IsEmpty ? Theme.Accent : Colors[i];
                    var tile = Rectangle.Inflate(r, -2, -2);
                    Theme.FillAndDrawRound(g, color, i == _sel ? Theme.Accent : Theme.Border, tile, Theme.Sf(7), i == _sel ? 2f : 1f);
                    if (i == _sel)
                    {
                        Color ink = Theme.Contrast(color, Color.White) >= 4.5 ? Color.White : Color.Black;
                        Theme.Glyph(g, "\uE73E", tile, ink);
                        Theme.DrawRound(g, Theme.Accent, r, Theme.Sf(8), 2f);
                    }
                    continue;
                }
                if (Enabled && i == _sel) using (var p = new Pen(Theme.Accent, Theme.Sf(2))) g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                else if (i == _hover) using (var p = new Pen(Theme.Border, Theme.Sf(2))) g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                int inset = Theme.S(5);
                var c = Colors[i];
                if (!Enabled) c = Theme.Blend(Theme.Surface, c.IsEmpty ? Theme.SubText : c, 0.35f);
                if (c.IsEmpty)
                {
                    // "cor do Windows": arco-íris simplificado
                    using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(0x2F, 0x80, 0xED), Color.FromArgb(0xE0, 0x4F, 0x9A), 45f))
                        g.FillEllipse(br, r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2);
                }
                else g.FillEllipse(Theme.BrushOf(c), r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2);
                if (Focused && ShowFocusCues && Enabled && i == _sel)
                    using (var p = new Pen(Theme.Accent, Theme.Sf(1.5f))) g.DrawEllipse(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
        }
    }

    /// <summary>Campo que captura uma combinação de teclas.</summary>
    internal class HotkeyBox : PaintedControl
    {
        public int Mods, Key;
        public bool ShowKeycaps;
        public event EventHandler ValueChanged;
        /// <summary>true quando algum campo de atalho está sendo editado.</summary>
        public static event Action<bool> EditingChanged;
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); if (EditingChanged != null) EditingChanged(true); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); if (EditingChanged != null) EditingChanged(false); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleDescription = Text; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Focus(); }
        public HotkeyBox()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Text;
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Theme.Bg : Parent.BackColor);
            Theme.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillAndDrawRound(g, Focused ? Theme.Selected : Theme.Surface,
                Focused ? Theme.Accent : Theme.Border, r, Theme.Sf(8));
            if (ShowKeycaps && Key != 0 && Text == Settings.HotkeyToText(Mods, Key))
            {
                string[] keys = Text.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
                int x = Theme.S(9);
                int capHeight = Math.Min(Theme.S(31), Height - Theme.S(8));
                foreach (string key in keys)
                {
                    int capWidth = Math.Max(Theme.S(36), TextRenderer.MeasureText(key, Theme.Ui).Width + Theme.S(16));
                    if (x + capWidth > Width - Theme.S(8)) break;
                    if (x > Theme.S(9))
                        Theme.Text1(g, "+", Theme.Ui, Theme.SubText, new Rectangle(x - Theme.S(17), 0, Theme.S(16), Height));
                    var cap = new Rectangle(x, (Height - capHeight) / 2, capWidth, capHeight);
                    Theme.FillAndDrawRound(g, Theme.Surface2, Theme.Border, cap, Theme.Sf(6));
                    Theme.Text1(g, key, Theme.Ui, Theme.Text, cap, TextFormatFlags.HorizontalCenter);
                    x += capWidth + Theme.S(20);
                }
                return;
            }
            Theme.Text1(g, Text, Theme.Ui, Enabled ? Theme.Text : Theme.Disabled,
                new Rectangle(Theme.S(10), 0, Math.Max(1, Width - Theme.S(20)), Height), TextFormatFlags.HorizontalCenter);
        }

        public void SetValue(int mods, int key)
        {
            bool changed = Mods != mods || Key != key;
            Mods = mods; Key = key; Text = Settings.HotkeyToText(mods, key);
            if (changed && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
        protected override bool IsInputKey(Keys keyData) { return (keyData & Keys.KeyCode) != Keys.Tab; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true; e.Handled = true;
            var k = e.KeyCode;
            if (k == Keys.ControlKey || k == Keys.Menu || k == Keys.ShiftKey || k == Keys.LWin || k == Keys.RWin) return;
            int m = 0;
            if (e.Control) m |= Native.MOD_CONTROL;
            if (e.Alt) m |= Native.MOD_ALT;
            if (e.Shift) m |= Native.MOD_SHIFT;
            if (Native.GetAsyncKeyStateSafe(0x5B) || Native.GetAsyncKeyStateSafe(0x5C)) m |= Native.MOD_WIN;
            bool standalone = k == Keys.PrintScreen || (k >= Keys.F13 && k <= Keys.F24) || k == Keys.Pause || k == Keys.Scroll;
            if (m == 0 && !standalone) { Text = I18n.T("Use Ctrl, Alt, Shift ou Win+tecla"); return; }
            SetValue(m, (int)k);
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            // Print Screen costuma chegar só no KeyUp
            if (e.KeyCode == Keys.PrintScreen)
            {
                int m = 0;
                if (e.Control) m |= Native.MOD_CONTROL;
                if (e.Alt) m |= Native.MOD_ALT;
                if (e.Shift) m |= Native.MOD_SHIFT;
                SetValue(m, (int)Keys.PrintScreen);
                e.Handled = true;
            }
            base.OnKeyUp(e);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.Alt) == Keys.Alt) { OnKeyDown(new KeyEventArgs(keyData)); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
