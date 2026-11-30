using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Janela que tem fundo acrílico (desfoque do que está atrás).</summary>
    internal interface IBackdropHost { Bitmap Backdrop { get; } }

    /// <summary>Fundo acrílico: desfoque + tinta do tema + granulado sutil (como no Windows 11).</summary>
    internal static class Acrylic
    {
        static Bitmap _noise;

        /// <summary>Textura de granulado bem leve, que dá o aspecto de "material".</summary>
        static Bitmap Noise
        {
            get
            {
                if (_noise != null) return _noise;
                var rnd = new Random(7);
                _noise = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
                for (int y = 0; y < 96; y++)
                    for (int x = 0; x < 96; x++)
                    {
                        int v = rnd.Next(256);
                        _noise.SetPixel(x, y, Color.FromArgb(rnd.Next(0, 5), v, v, v));
                    }
                return _noise;
            }
        }

        /// <summary>Desfoca uma imagem (reduz muito e amplia com suavização, em duas etapas).</summary>
        public static Bitmap Blur(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            using (var mid = Resize(src, Math.Max(1, w / 6), Math.Max(1, h / 6)))
            using (var small = Resize(mid, Math.Max(1, w / 24), Math.Max(1, h / 24)))
            using (var up = Resize(small, Math.Max(1, w / 6), Math.Max(1, h / 6)))
                return Resize(up, w, h);
        }

        static Bitmap Resize(Bitmap src, int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY); // evita bordas escuras
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return b;
        }

        /// <summary>Monta o fundo final: desfoque + tinta + granulado + brilho no topo.</summary>
        static readonly object _composeLock = new object();
        public static Bitmap Compose(Bitmap blurred, int level)
        {
            lock (_composeLock) return ComposeCore(blurred, level);
        }

        static Bitmap ComposeCore(Bitmap blurred, int level)
        {
            var b = new Bitmap(blurred.Width, blurred.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.DrawImageUnscaled(blurred, 0, 0);
                // aumenta um pouco a saturação/escurece levemente o que está atrás
                int alpha = Theme.IsDark ? (level >= 2 ? 186 : 218) : (level >= 2 ? 180 : 210);
                if (Theme.Glass) alpha = level >= 3 ? (Theme.IsDark ? 92 : 78) : level >= 2 ? 120 : 150; // no vidro os cartões já dão a tinta: deixa a tela aparecer mais
                using (var tint = new SolidBrush(Color.FromArgb(alpha, Theme.Bg))) g.FillRectangle(tint, 0, 0, b.Width, b.Height);
                if (level < 3) using (var tb = new TextureBrush(Noise, WrapMode.Tile)) g.FillRectangle(tb, 0, 0, b.Width, b.Height); // vidro líquido: liso, sem granulado
                if (Theme.IsDark)
                    using (var lg = new LinearGradientBrush(new Rectangle(0, 0, b.Width, Math.Max(2, b.Height / 3)), Color.FromArgb(level >= 2 ? 12 : 7, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillRectangle(lg, 0, 0, b.Width, Math.Max(2, b.Height / 3));
            }
            return b;
        }
    }

    internal static class Fill
    {
        /// <summary>Janela (ou menu) de vidro mais próxima que tem fundo pronto para os controles dentro dela.</summary>
        public static IBackdropHost HostOf(Control c, out Control hostControl)
        {
            for (var p = c; p != null; p = p.Parent)
            {
                var h = p as IBackdropHost;
                if (h != null) { hostControl = p; return h; }
            }
            hostControl = null;
            return null;
        }

        /// <summary>Verdadeiro quando o controle está dentro de uma superfície de vidro acrílico.</summary>
        public static bool HasBackdrop(Control c)
        {
            if (!Theme.Glass) return false;
            Control hc;
            var h = HostOf(c, out hc);
            return h != null && h.Backdrop != null;
        }

        /// <summary>
        /// Pinta o fundo de um controle. Dentro da janela rápida com acrílico, desenha o pedaço
        /// correspondente do fundo desfocado (e uma camada de "superfície" quando for o caso).
        /// </summary>
        public static void Bg(Control c, Graphics g, Color tint)
        {
            // áreas marcadas como opacas (ex.: Configurações) não usam o fundo translúcido
            bool glass = false;
            for (var p = c; p != null; p = p.Parent)
            {
                if ((p.Tag as string) == "opaque") { g.Clear(tint); return; }
                if ((p.Tag as string) == "glass") glass = true;
            }
            if (!glass) { g.Clear(tint); return; }
            Control hostControl;
            var host = HostOf(c, out hostControl);
            var bd = host != null ? host.Backdrop : null;
            bool isBg = tint.ToArgb() == Theme.Bg.ToArgb(), isSurface = tint.ToArgb() == Theme.Surface.ToArgb();
            if (bd == null || (!isBg && !isSurface)) { g.Clear(tint); return; }
            var off = c == hostControl ? Point.Empty : hostControl.PointToClient(c.PointToScreen(Point.Empty));
            if (bd.Width < off.X + c.Width || bd.Height < off.Y + c.Height) g.Clear(Theme.Bg);
            var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(bd, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(off.X, off.Y, c.Width, c.Height), GraphicsUnit.Pixel);
            g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
            if (isSurface && !Theme.Glass) using (var b = new SolidBrush(Color.FromArgb(Theme.IsDark ? 110 : 150, Theme.Surface))) g.FillRectangle(b, 0, 0, c.Width, c.Height);
        }
    }

    /// <summary>
    /// Fundo de acrílico para menus e painéis soltos (Alt+C): o que está atrás desfocado, manchas de cor
    /// e uma placa translúcida com granulado e brilho. É montado só quando o tamanho, o tema ou o fundo mudam.
    /// </summary>
    internal sealed class GlassSurface : IDisposable
    {
        Bitmap _blur, _scene;
        Size _size;
        int _key, _ticket;
        Bitmap _sceneBlur;

        /// <summary>Imagem pronta do tamanho do controle (null quando o vidro está desligado).</summary>
        public Bitmap Get(Control owner)
        {
            if (!Theme.AcrylicOn) return null; // material desligado: menu e painel sólidos, como antes
            var size = owner.ClientSize;
            if (size.Width < 8 || size.Height < 8) return null;
            int key;
            unchecked { key = (Theme.Bg.ToArgb() * 31 + Theme.Surface.ToArgb()) * 31 + Theme.Accent.ToArgb() + Theme.AcrylicLevel * 7 + (Theme.IsDark ? 3 : 0); }
            if (_scene != null && _size == size && _key == key && ReferenceEquals(_sceneBlur, _blur)) return _scene;
            var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                var all = new Rectangle(Point.Empty, size);
                bool behind = _blur != null && _blur.Width >= size.Width && _blur.Height >= size.Height;
                if (behind)
                {
                    g.DrawImageUnscaled(_blur, 0, 0);
                    using (var tint = new SolidBrush(Color.FromArgb(Theme.Liquid ? (Theme.IsDark ? 90 : 70) : (Theme.IsDark ? 120 : 110), Theme.GlassBase))) g.FillRectangle(tint, all);
                }
                else g.Clear(Theme.GlassBase);
                Theme.DrawMesh(g, all, behind ? 0.7f : 1f);
                Theme.DrawAcrylicPlate(g, all, Theme.Surface);
            }
            if (_scene != null) _scene.Dispose();
            _scene = b; _size = size; _key = key; _sceneBlur = _blur;
            return _scene;
        }

        static readonly object CaptureLock = new object();

        public void Capture(Control owner)
        {
            Drop();
            if (!Theme.AcrylicOn || !Native.IsWindows || SystemInformation.HighContrast ||
                SystemInformation.TerminalServerSession || !owner.IsHandleCreated || !owner.Visible) return;

            int ticket = _ticket;
            // O WinForms ainda pode reposicionar o menu durante o evento Opened.
            owner.BeginInvoke((Action)(() => CaptureAfterLayout(owner, ticket)));
        }

        async void CaptureAfterLayout(Control owner, int ticket)
        {
            if (ticket != _ticket || owner.IsDisposed || !owner.Visible) return;
            var top = owner.TopLevelControl ?? owner;
            if (!top.IsHandleCreated) return;
            var handle = top.Handle;
            var bounds = owner.RectangleToScreen(owner.ClientRectangle);
            if (bounds.Width < 8 || bounds.Height < 8) return;

            Bitmap blurred;
            try
            {
                blurred = await System.Threading.Tasks.Task.Run(() =>
                {
                    if (ticket != System.Threading.Volatile.Read(ref _ticket)) return null;
                    using (var raw = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
                    {
                        lock (CaptureLock)
                        {
                            if (ticket != System.Threading.Volatile.Read(ref _ticket) || !Native.ExcludeFromCapture(handle, true)) return null;
                            try
                            {
                                using (var graphics = Graphics.FromImage(raw)) CapNative.CopyScreen(graphics, bounds);
                            }
                            finally { Native.ExcludeFromCapture(handle, false); }
                        }
                        return Acrylic.Blur(raw);
                    }
                });
            }
            catch (Exception) { return; } // o material usa as cores do tema se a captura falhar

            if (blurred == null) return;
            if (ticket != _ticket || owner.IsDisposed || !owner.Visible || !Theme.AcrylicOn ||
                owner.RectangleToScreen(owner.ClientRectangle) != bounds)
            {
                blurred.Dispose();
                return;
            }
            _blur = blurred;
            owner.Invalidate(true);
        }

        /// <summary>Esquece o fundo de trás (a janela foi para outro lugar ou o acrílico foi desligado).</summary>
        public void Drop()
        {
            System.Threading.Interlocked.Increment(ref _ticket);
            if (_blur != null) { _blur.Dispose(); _blur = null; }
        }

        public void Dispose()
        {
            Drop();
            if (_scene != null) { _scene.Dispose(); _scene = null; }
        }
    }

    /// <summary>Ajuda com animações curtas (respeita a opção do usuário e a do Windows).</summary>
    internal static class Anim
    {
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, out bool value, uint winIni);
        static int _winAnimCache = -1; // -1 desconhecido, 0 desligado, 1 ligado
        public static void ResetCache() { _winAnimCache = -1; }

        public static bool On
        {
            get
            {
                if (!Theme.Animations || Theme.UsesSolidMaterial(Theme.Preset)) return false;
                if (!Native.IsWindows) return true;
                if (_winAnimCache >= 0) return _winAnimCache == 1;
                try { bool v; if (SystemParametersInfo(0x1042 /*SPI_GETCLIENTAREAANIMATION*/, 0, out v, 0)) { _winAnimCache = v ? 1 : 0; return v; } } catch { }
                _winAnimCache = 1;
                return true;
            }
        }

        /// <summary>Aproxima um valor do alvo (suavização exponencial). Retorna true se ainda está se movendo.</summary>
        public static bool Step(ref float value, float target, float speed = 0.28f)
        {
            float d = target - value;
            if (Math.Abs(d) < 0.6f) { value = target; return false; }
            value += d * speed;
            return true;
        }
    }
}
