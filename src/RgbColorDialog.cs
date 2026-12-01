using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Seletor de cor RGB moderno seguindo o tema do Clipora (espectro 2D + matiz + HEX + R/G/B).</summary>
    internal class RgbColorDialog : DarkForm
    {
        public Color SelectedColor { get; private set; }
        float _h, _s, _v;
        bool _syncing;
        readonly SvCanvas _sv;
        readonly HueBar _hue;
        readonly PaintedControl _preview = new PaintedControl();
        readonly TextBox _hex = MakeText(false);
        readonly NumericUpDown _nr = new NumericUpDown(), _ng = new NumericUpDown(), _nb = new NumericUpDown();
        readonly SwatchPicker _quick = new SwatchPicker();

        static readonly Color[] QuickPalette =
        {
            Color.FromArgb(0x34, 0xD3, 0x99), Color.FromArgb(0xF9, 0x73, 0x16), Color.FromArgb(0x3B, 0x82, 0xF6),
            Color.FromArgb(0x8B, 0x5C, 0xF6), Color.FromArgb(0xEC, 0x48, 0x99), Color.FromArgb(0xEF, 0x44, 0x44),
            Color.FromArgb(0x06, 0xB6, 0xD4), Color.FromArgb(0xFA, 0xCC, 0x15)
        };

        public static Color? Pick(IWin32Window owner, Color initial)
        {
            using (var d = new RgbColorDialog(initial))
                return d.ShowDialog(owner) == DialogResult.OK ? (Color?)d.SelectedColor : null;
        }

        RgbColorDialog(Color initial)
        {
            Text = I18n.T("Escolher cor RGB · Clipora");
            ClientSize = new Size(Theme.S(364), Theme.S(372));
            SelectedColor = initial.IsEmpty ? QuickPalette[0] : Color.FromArgb(255, initial);
            RgbToHsv(SelectedColor, out _h, out _s, out _v);

            int m = Theme.S(16), svH = Theme.S(172), hueW = Theme.S(24), gap = Theme.S(10);
            int svW = ClientSize.Width - m * 2 - hueW - gap;

            _sv = new SvCanvas { Bounds = new Rectangle(m, m, svW, svH) };
            _sv.Changed += (s, v) => { _s = s; _v = v; UpdateFromHsv(); };
            _hue = new HueBar { Bounds = new Rectangle(_sv.Right + gap, m, hueW, svH) };
            _hue.Changed += h => { _h = h; _sv.SetHue(_h); UpdateFromHsv(); };
            Controls.Add(_sv);
            Controls.Add(_hue);

            int y = _sv.Bottom + Theme.S(14);
            _preview.SetBounds(m, y, Theme.S(46), Theme.S(46));
            _preview.Paint += (o, e) =>
            {
                e.Graphics.Clear(Theme.Bg);
                Theme.Smooth(e.Graphics);
                Theme.FillAndDrawRound(e.Graphics, SelectedColor, Theme.Border, new RectangleF(0.5f, 0.5f, _preview.Width - 1, _preview.Height - 1), Theme.Sf(10), 1f);
            };
            Controls.Add(_preview);

            int rx = _preview.Right + Theme.S(12);
            var hexLbl = MakeLabel("HEX", Theme.BadgeFont, "faint");
            hexLbl.SetBounds(rx, y, Theme.S(82), Theme.S(16));
            _hex.Font = Theme.Mono;
            _hex.MaxLength = 7;
            _hex.SetBounds(rx, y + Theme.S(18), Theme.S(86), Theme.S(26));
            _hex.TextChanged += (o, e) =>
            {
                if (_syncing) return;
                var txt = (_hex.Text ?? "").Trim().TrimStart('#');
                int rgb;
                if (txt.Length == 6 && int.TryParse(txt, System.Globalization.NumberStyles.HexNumber, null, out rgb))
                    SetColor(Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255), false);
            };
            Controls.Add(hexLbl); Controls.Add(_hex);

            var nums = new[] { _nr, _ng, _nb };
            var nLabels = new[] { "R", "G", "B" };
            int nx = _hex.Right + Theme.S(10), nw = (ClientSize.Width - m - nx - Theme.S(12)) / 3;
            for (int i = 0; i < 3; i++)
            {
                var nl = MakeLabel(nLabels[i], Theme.BadgeFont, "faint");
                nl.SetBounds(nx + i * (nw + Theme.S(6)), y, nw, Theme.S(16));
                var num = nums[i];
                num.Minimum = 0; num.Maximum = 255; num.Font = Theme.Small; num.BorderStyle = BorderStyle.FixedSingle; num.TextAlign = HorizontalAlignment.Center;
                num.SetBounds(nx + i * (nw + Theme.S(6)), y + Theme.S(18), nw, Theme.S(26));
                num.ValueChanged += (o, e) => { if (!_syncing) SetColor(Color.FromArgb((int)_nr.Value, (int)_ng.Value, (int)_nb.Value), true); };
                Controls.Add(nl); Controls.Add(num);
            }

            int qy = _preview.Bottom + Theme.S(16);
            var qLbl = MakeLabel(I18n.T("CORES RÁPIDAS"), Theme.BadgeFont, "faint");
            qLbl.SetBounds(m, qy, ClientSize.Width - m * 2, Theme.S(16));
            Controls.Add(qLbl);
            _quick.Colors = QuickPalette;
            _quick.Names = I18n.TA(new[] { "Verde Menta", "Laranja", "Azul", "Roxo", "Rosa", "Vermelho", "Ciano", "Amarelo" });
            _quick.Height = Theme.S(26);
            _quick.SetBounds(m, qy + Theme.S(20), ClientSize.Width - m * 2, Theme.S(26));
            _quick.Selected = -1;
            _quick.Clicked += idx => { if (idx >= 0 && idx < QuickPalette.Length) SetColor(QuickPalette[idx], true); };
            Controls.Add(_quick);

            int by = ClientSize.Height - m - Theme.S(34);
            var ok = new DarkButton { Text = I18n.T("Aplicar"), Primary = true };
            var cancel = new DarkButton { Text = I18n.T("Cancelar") };
            ok.SetBounds(ClientSize.Width - m - Theme.S(104), by, Theme.S(104), Theme.S(34));
            cancel.SetBounds(ok.Left - Theme.S(112), by, Theme.S(104), Theme.S(34));
            ok.Click += (o, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel);
            KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } else if (e.KeyCode == Keys.Enter && !(ActiveControl is NumericUpDown)) { DialogResult = DialogResult.OK; Close(); } };

            _sv.SetHue(_h);
            _sv.SetSV(_s, _v);
            _hue.SetHue(_h);
            SyncInputs(true);
        }

        void UpdateFromHsv()
        {
            SelectedColor = HsvToRgb(_h, _s, _v);
            SyncInputs(true);
            _preview.Invalidate();
        }

        void SetColor(Color c, bool updateHex)
        {
            SelectedColor = Color.FromArgb(255, c);
            RgbToHsv(SelectedColor, out _h, out _s, out _v);
            _sv.SetHue(_h);
            _sv.SetSV(_s, _v);
            _hue.SetHue(_h);
            SyncInputs(updateHex);
            _preview.Invalidate();
        }

        void SyncInputs(bool updateHex)
        {
            _syncing = true;
            try
            {
                if (updateHex) _hex.Text = string.Format("#{0:X2}{1:X2}{2:X2}", SelectedColor.R, SelectedColor.G, SelectedColor.B);
                _nr.Value = SelectedColor.R;
                _ng.Value = SelectedColor.G;
                _nb.Value = SelectedColor.B;
            }
            finally { _syncing = false; }
        }

        static Color HsvToRgb(float h, float s, float v)
        {
            float c = v * s, x = c * (1f - Math.Abs((h / 60f) % 2f - 1f)), m = v - c;
            float r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, (int)Math.Round((r + m) * 255))),
                Math.Max(0, Math.Min(255, (int)Math.Round((g + m) * 255))),
                Math.Max(0, Math.Min(255, (int)Math.Round((b + m) * 255))));
        }

        static void RgbToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max;
            s = max == 0 ? 0 : d / max;
            if (d == 0) h = 0;
            else if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * (((b - r) / d) + 2f);
            else h = 60f * (((r - g) / d) + 4f);
            if (h < 0) h += 360f;
        }

        sealed class SvCanvas : PaintedControl
        {
            float _h, _s = 1, _v = 1;
            bool _drag;
            Bitmap _bmp;
            public event Action<float, float> Changed;
            public SvCanvas() { Cursor = Cursors.Cross; }
            protected override void Dispose(bool disposing) { if (disposing && _bmp != null) { _bmp.Dispose(); _bmp = null; } base.Dispose(disposing); }
            public void SetHue(float h) { _h = h; Rebuild(); Invalidate(); }
            public void SetSV(float s, float v) { _s = s; _v = v; Invalidate(); }
            void Rebuild()
            {
                if (_bmp != null) { _bmp.Dispose(); _bmp = null; }
                int w = 96, h = 64;
                _bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                for (int y = 0; y < h; y++)
                {
                    float val = 1f - (float)y / (h - 1);
                    for (int x = 0; x < w; x++)
                        _bmp.SetPixel(x, y, HsvToRgb(_h, (float)x / (w - 1), val));
                }
            }
            void Pick(Point p)
            {
                _s = Math.Max(0f, Math.Min(1f, (float)p.X / Math.Max(1, Width - 1)));
                _v = Math.Max(0f, Math.Min(1f, 1f - (float)p.Y / Math.Max(1, Height - 1)));
                Invalidate();
                if (Changed != null) Changed(_s, _v);
            }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _drag = true; Capture = true; Pick(e.Location); } }
            protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Pick(e.Location); }
            protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.Smooth(g);
                var r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using (var path = Theme.Round(r, Theme.Sf(8)))
                {
                    var st = g.Save();
                    g.SetClip(path);
                    if (_bmp == null) Rebuild();
                    g.DrawImage(_bmp, new Rectangle(0, 0, Width, Height));
                    g.Restore(st);
                }
                Theme.DrawRound(g, Theme.Border, r, Theme.Sf(8), 1f);
                float cx = _s * (Width - 1), cy = (1f - _v) * (Height - 1);
                float rad = Theme.Sf(6);
                g.DrawEllipse(Theme.PenOf(Color.Black, 2.5f), cx - rad, cy - rad, rad * 2, rad * 2);
                g.DrawEllipse(Theme.PenOf(Color.White, 1.5f), cx - rad, cy - rad, rad * 2, rad * 2);
            }
        }

        sealed class HueBar : PaintedControl
        {
            float _h;
            bool _drag;
            Bitmap _bmp;
            public event Action<float> Changed;
            public HueBar() { Cursor = Cursors.Hand; }
            protected override void Dispose(bool disposing) { if (disposing && _bmp != null) { _bmp.Dispose(); _bmp = null; } base.Dispose(disposing); }
            public void SetHue(float h) { _h = h; Invalidate(); }
            void Pick(int y)
            {
                _h = Math.Max(0f, Math.Min(359.9f, (float)y / Math.Max(1, Height - 1) * 360f));
                Invalidate();
                if (Changed != null) Changed(_h);
            }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _drag = true; Capture = true; Pick(e.Y); } }
            protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Pick(e.Y); }
            protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.Smooth(g);
                if (_bmp == null)
                {
                    _bmp = new Bitmap(1, 180, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    for (int y = 0; y < 180; y++) _bmp.SetPixel(0, y, HsvToRgb(y * 2f, 1f, 1f));
                }
                var r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using (var path = Theme.Round(r, Theme.Sf(7)))
                {
                    var st = g.Save();
                    g.SetClip(path);
                    g.DrawImage(_bmp, new Rectangle(0, 0, Width, Height));
                    g.Restore(st);
                }
                Theme.DrawRound(g, Theme.Border, r, Theme.Sf(7), 1f);
                float ty = (_h / 360f) * (Height - Theme.S(6)) + Theme.S(3);
                var thumb = new RectangleF(2, ty - Theme.Sf(3), Width - 4, Theme.Sf(6));
                Theme.FillAndDrawRound(g, Color.White, Color.Black, thumb, Theme.Sf(3), 1.2f);
            }
        }
    }
}
