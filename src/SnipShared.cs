using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Funções do Windows usadas pela captura (coordenadas físicas, multi-monitor).</summary>
    internal static class CapNative
    {
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        delegate bool EnumProc(IntPtr hwnd, IntPtr lp);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lp);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, int flags);
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public Native.RECT rcMonitor, rcWork; public int dwFlags; }
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

        /// <summary>Ativa "DPI por monitor" só nesta thread durante a captura. Retorna o contexto anterior.</summary>
        public static IntPtr EnterPerMonitor()
        {
            if (!Native.IsWindows) return IntPtr.Zero;
            try { return SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { return IntPtr.Zero; }
        }

        public static void Leave(IntPtr prev)
        {
            if (!Native.IsWindows || prev == IntPtr.Zero) return;
            try { SetThreadDpiAwarenessContext(prev); } catch { }
        }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll", SetLastError = true)] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

        /// <summary>Copia uma área da tela (coordenadas físicas) para um bitmap, incluindo janelas transparentes.</summary>
        public static void CopyScreen(Graphics target, Rectangle area)
        {
            if (!Native.IsWindows) { target.CopyFromScreen(area.X, area.Y, 0, 0, area.Size); return; }
            IntPtr screen = GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) throw new InvalidOperationException(I18n.T("O Windows não disponibilizou a área de captura."));
            try
            {
                IntPtr dst = target.GetHdc();
                try
                {
                    if (!BitBlt(dst, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020 | 0x40000000))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), I18n.T("O Windows não conseguiu copiar a tela."));
                }
                finally { target.ReleaseHdc(dst); }
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
        }

        public static Rectangle VirtualScreen()
        {
            if (!Native.IsWindows) return Screen.PrimaryScreen.Bounds;
            return new Rectangle(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
        }

        public static Point CursorPos()
        {
            if (!Native.IsWindows) return Cursor.Position;
            POINT p; GetCursorPos(out p); return new Point(p.X, p.Y);
        }

        public static Rectangle MonitorAt(Point screen)
        {
            if (!Native.IsWindows) return Screen.PrimaryScreen.Bounds;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            var h = MonitorFromPoint(new POINT { X = screen.X, Y = screen.Y }, 2);
            if (!GetMonitorInfo(h, ref mi)) return VirtualScreen();
            return Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
        }

        /// <summary>Janelas visíveis, da frente para trás, com a borda real (sem sombra).</summary>
        public static List<Rectangle> VisibleWindows(IntPtr exclude)
        {
            var list = new List<Rectangle>();
            if (!Native.IsWindows) return list;
            EnumWindows((h, lp) =>
            {
                if (h == exclude || !IsWindowVisible(h) || Native.IsIconic(h)) return true;
                int ex = GetWindowLong(h, -20);
                if ((ex & 0x80) != 0) return true; // janela de ferramenta
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                Native.RECT r;
                if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(Native.RECT))) != 0) GetWindowRect(h, out r);
                var rc = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                if (rc.Width > 20 && rc.Height > 20 && Native.GetWindowTitle(h).Length > 0) list.Add(rc);
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    internal enum Tool { Pen, Highlighter, Line, Arrow, Rect, Ellipse, Text, Number, Blur, Crop, Eraser }

    internal class Shape
    {
        public Tool Kind;
        public Color Color;
        public float Width;
        public List<PointF> Pts = new List<PointF>();
        public RectangleF Rect;
        public string Text;
        public int Number;
        public SizeF TextSize;

        public void Draw(Graphics g, Bitmap baseImg)
        {
            switch (Kind)
            {
                case Tool.Pen:
                case Tool.Highlighter:
                    if (Pts.Count == 1) { using (var b = new SolidBrush(Color)) g.FillEllipse(b, Pts[0].X - Width / 2, Pts[0].Y - Width / 2, Width, Width); return; }
                    using (var pen = new Pen(Color, Width) { LineJoin = LineJoin.Round })
                    {
                        pen.StartCap = pen.EndCap = Kind == Tool.Highlighter ? LineCap.Square : LineCap.Round;
                        g.DrawLines(pen, Pts.ToArray());
                    }
                    break;
                case Tool.Line:
                case Tool.Arrow:
                    if (Pts.Count < 2) return;
                    using (var pen = new Pen(Color, Width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        if (Kind == Tool.Arrow) pen.CustomEndCap = new AdjustableArrowCap(3.2f, 3.6f, true);
                        g.DrawLine(pen, Pts[0], Pts[Pts.Count - 1]);
                    }
                    break;
                case Tool.Rect:
                    using (var p = Theme.Round(Norm(Rect), Width * 1.5f)) using (var pen = new Pen(Color, Width)) g.DrawPath(pen, p);
                    break;
                case Tool.Ellipse:
                    using (var pen = new Pen(Color, Width)) g.DrawEllipse(pen, Norm(Rect));
                    break;
                case Tool.Text:
                    using (var f = new Font("Segoe UI Semibold", Width, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(Color))
                    {
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(Text ?? "", f, b, Pts[0]);
                    }
                    break;
                case Tool.Number:
                    {
                        float d = Width;
                        var c = new RectangleF(Pts[0].X - d / 2, Pts[0].Y - d / 2, d, d);
                        using (var b = new SolidBrush(Color)) g.FillEllipse(b, c);
                        using (var pen = new Pen(Color.White, Math.Max(1.5f, d / 14))) g.DrawEllipse(pen, c);
                        using (var f = new Font("Segoe UI", d * 0.52f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var tb = new SolidBrush(Color.GetBrightness() > 0.7f ? Color.Black : Color.White))
                            g.DrawString(Number.ToString(), f, tb, new RectangleF(c.X, c.Y + d * 0.03f, c.Width, c.Height), sf);
                    }
                    break;
                case Tool.Blur:
                    var r = Rectangle.Round(Norm(Rect));
                    r.Intersect(new Rectangle(0, 0, baseImg.Width, baseImg.Height));
                    if (r.Width < 2 || r.Height < 2) return;
                    int block = Math.Max(6, Math.Min(r.Width, r.Height) / 8);
                    using (var small = new Bitmap(Math.Max(1, r.Width / block), Math.Max(1, r.Height / block)))
                    {
                        using (var sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                            sg.DrawImage(baseImg, new Rectangle(0, 0, small.Width, small.Height), r, GraphicsUnit.Pixel);
                        }
                        var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(small, r);
                        g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
                    }
                    break;
            }
        }

        /// <summary>O ponto (em coordenadas da imagem) acerta esta anotação?</summary>
        public bool Hit(PointF p, float tol)
        {
            switch (Kind)
            {
                case Tool.Pen: case Tool.Highlighter: case Tool.Line: case Tool.Arrow:
                    for (int i = 0; i < Pts.Count; i++)
                    {
                        var a = Pts[i]; var b = i + 1 < Pts.Count ? Pts[i + 1] : a;
                        if (DistSeg(p, a, b) <= Width / 2 + tol) return true;
                    }
                    return false;
                case Tool.Text: return new RectangleF(Pts[0], TextSize).Contains(p);
                case Tool.Number: return Dist(p, Pts[0]) <= Width / 2 + tol;
                default:
                    var r = Norm(Rect); r.Inflate(Width / 2 + tol, Width / 2 + tol);
                    return r.Contains(p);
            }
        }

        static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }
        static float DistSeg(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy;
            if (l < 0.001f) return Dist(p, a);
            float t = Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l));
            return Dist(p, new PointF(a.X + t * dx, a.Y + t * dy));
        }

        public static RectangleF Norm(RectangleF r)
        {
            return RectangleF.FromLTRB(Math.Min(r.Left, r.Right), Math.Min(r.Top, r.Bottom), Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom));
        }
    }

    /// <summary>Ícones das ferramentas desenhados em vetor (não dependem de fonte).</summary>
    internal static class ToolIcons
    {
        public static void Draw(Graphics g, Tool t, RectangleF r, Color c)
        {
            float s = Math.Min(r.Width, r.Height) * 0.62f;
            var b = new RectangleF(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s);
            float w = Math.Max(1.5f, s / 11);
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var br = new SolidBrush(c))
            {
                switch (t)
                {
                    case Tool.Pen:
                        g.DrawLines(pen, new[] { new PointF(b.X + s * .15f, b.Bottom - s * .15f), new PointF(b.X + s * .3f, b.Bottom - s * .38f), new PointF(b.Right - s * .2f, b.Y + s * .12f), new PointF(b.Right - s * .05f, b.Y + s * .27f), new PointF(b.X + s * .38f, b.Bottom - s * .3f), new PointF(b.X + s * .15f, b.Bottom - s * .15f) });
                        break;
                    case Tool.Highlighter:
                        using (var hp = new Pen(Color.FromArgb(150, c), s * .28f) { StartCap = LineCap.Square, EndCap = LineCap.Square })
                            g.DrawLine(hp, b.X + s * .1f, b.Y + s * .62f, b.Right - s * .1f, b.Y + s * .62f);
                        g.DrawLine(pen, b.X + s * .25f, b.Y + s * .45f, b.X + s * .55f, b.Y + s * .1f);
                        g.DrawLine(pen, b.X + s * .55f, b.Y + s * .1f, b.X + s * .78f, b.Y + s * .32f);
                        g.DrawLine(pen, b.X + s * .78f, b.Y + s * .32f, b.X + s * .48f, b.Y + s * .62f);
                        break;
                    case Tool.Line: g.DrawLine(pen, b.X + s * .1f, b.Bottom - s * .1f, b.Right - s * .1f, b.Y + s * .1f); break;
                    case Tool.Arrow:
                        g.DrawLine(pen, b.X + s * .12f, b.Bottom - s * .12f, b.Right - s * .12f, b.Y + s * .12f);
                        g.DrawLines(pen, new[] { new PointF(b.Right - s * .5f, b.Y + s * .12f), new PointF(b.Right - s * .12f, b.Y + s * .12f), new PointF(b.Right - s * .12f, b.Y + s * .5f) });
                        break;
                    case Tool.Rect: using (var p = Theme.Round(new RectangleF(b.X + s * .08f, b.Y + s * .18f, s * .84f, s * .64f), s * .1f)) g.DrawPath(pen, p); break;
                    case Tool.Ellipse: g.DrawEllipse(pen, b.X + s * .06f, b.Y + s * .16f, s * .88f, s * .68f); break;
                    case Tool.Text:
                        using (var f = new Font("Segoe UI", s * .9f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString("A", f, br, b, sf);
                        break;
                    case Tool.Number:
                        g.FillEllipse(br, b.X + s * .1f, b.Y + s * .1f, s * .8f, s * .8f);
                        using (var f = new Font("Segoe UI", s * .48f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var wb = new SolidBrush(Theme.IsDark ? Color.Black : Color.White))
                            g.DrawString("1", f, wb, new RectangleF(b.X, b.Y + s * .03f, s, s), sf);
                        break;
                    case Tool.Blur:
                        float q = s / 4;
                        for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++)
                                if ((i + j) % 2 == 0) g.FillRectangle(br, b.X + i * q, b.Y + j * q, q, q);
                        using (var p2 = new Pen(c, 1)) g.DrawRectangle(p2, b.X, b.Y, s, s);
                        break;
                    case Tool.Crop:
                        g.DrawLines(pen, new[] { new PointF(b.X + s * .25f, b.Y), new PointF(b.X + s * .25f, b.Bottom - s * .25f), new PointF(b.Right, b.Bottom - s * .25f) });
                        g.DrawLines(pen, new[] { new PointF(b.X, b.Y + s * .25f), new PointF(b.Right - s * .25f, b.Y + s * .25f), new PointF(b.Right - s * .25f, b.Bottom) });
                        break;
                    case Tool.Eraser:
                        var st = g.Save();
                        g.TranslateTransform(b.X + s / 2, b.Y + s / 2); g.RotateTransform(-40);
                        using (var p = Theme.Round(new RectangleF(-s * .42f, -s * .2f, s * .84f, s * .4f), s * .07f)) g.DrawPath(pen, p);
                        g.DrawLine(pen, -s * .05f, -s * .2f, -s * .05f, s * .2f);
                        g.Restore(st);
                        break;
                }
            }
        }
    }

}
