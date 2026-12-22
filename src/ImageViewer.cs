using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Visualizador de imagem do histórico (ajustar / tamanho real / zoom).</summary>
    internal class ImageViewer : DarkForm
    {
        readonly Image _img;
        float _zoom; // 0 = ajustar
        Point _pan, _panFrom; bool _drag;
        readonly Label _info = new Label();

        public ImageViewer(ClipItem it)
        {
            _img = it.FullImage() ?? ImagePreview.Create(it, 2400, 2400);
            int imgW = _img != null ? _img.Width : it.ImageW;
            int imgH = _img != null ? _img.Height : it.ImageH;
            string title = it.Kind == ClipKind.Files ? System.IO.Path.GetFileName(it.Text) + " (" + imgW + " × " + imgH + ")" : I18n.T("Imagem") + " " + imgW + " × " + imgH;
            Text = title + " · Clipora";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true; MinimizeBox = true;
            var wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(wa.Width - 100, Math.Max(Theme.S(640), imgW + 40)), Math.Min(wa.Height - 100, Math.Max(Theme.S(440), imgH + 80)));
            MinimumSize = new Size(Theme.S(420), Theme.S(320));
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _info.Dock = DockStyle.Bottom; _info.Height = Theme.S(26); _info.Font = Theme.Small; _info.Tag = "sub";
            _info.TextAlign = ContentAlignment.MiddleCenter;
            _info.Text = I18n.T("Roda do mouse: zoom · arrastar: mover · duplo clique: ajustar/100% · Ctrl+C copiar · Esc fecha");
            Controls.Add(_info);
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.Control && e.KeyCode == Keys.C) { try { Clipboard.SetImage(_img); } catch { } }
            };
        }

        RectangleF ImgRect
        {
            get
            {
                var area = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height - _info.Height);
                float k = _zoom > 0 ? _zoom : Math.Min(1f, Math.Min((area.Width - 20f) / _img.Width, (area.Height - 20f) / _img.Height));
                float w = _img.Width * k, h = _img.Height * k;
                float x = w <= area.Width ? (area.Width - w) / 2 : -_pan.X;
                float y = h <= area.Height ? (area.Height - h) / 2 : -_pan.Y;
                return new RectangleF(x, y, w, h);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_img == null) return;
            float cur = ImgRect.Width / _img.Width;
            _zoom = Math.Max(0.05f, Math.Min(8f, cur * (e.Delta > 0 ? 1.25f : 0.8f)));
            Invalidate();
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { _zoom = _zoom > 0 ? 0 : 1f; _pan = Point.Empty; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { _drag = true; _panFrom = e.Location; Cursor = Cursors.SizeAll; }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Cursor = Cursors.Default; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_drag || _zoom <= 0) return;
            _pan = new Point(Math.Max(0, _pan.X - (e.X - _panFrom.X)), Math.Max(0, _pan.Y - (e.Y - _panFrom.Y)));
            _panFrom = e.Location;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.IsDark ? Color.FromArgb(0x12, 0x12, 0x16) : Color.FromArgb(0xE6, 0xE6, 0xEC));
            if (_img == null) return;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(_img, ImgRect);
        }

        protected override void Dispose(bool disposing) { if (disposing && _img != null) _img.Dispose(); base.Dispose(disposing); }
    }
}
