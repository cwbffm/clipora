using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Aviso de estado no topo de cada aba das Configurações. É só informação (não é clicável), por isso não
    /// usa a barra de destaque das linhas selecionadas: um ponto de status, título, descrição em até 2 linhas
    /// e, quando ajuda, uma etiqueta neutra (ex.: o atalho).
    /// </summary>
    internal class HeroBanner : PaintedControl
    {
        public string TitleText = "", DescText = "", BadgeText = "";
        public string SummaryIcon, SummarySecondIcon;
        public HeroBanner() { Height = Theme.S(54); }
        /// <summary>Onde fica o traço entre os dois resumos: só aperta o primeiro quando os dois não cabem.</summary>
        internal static int SummaryDivider(int first, int second, int available)
        {
            return first + second <= available ? first : Math.Min(first, available / 2 + Theme.S(16));
        }

        public void Set(string title, string desc, string badge)
        {
            TitleText = title ?? ""; DescText = desc ?? ""; BadgeText = badge ?? "";
            Invalidate();
        }

        const TextFormatFlags DescFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl;
        int PadX { get { return Theme.S(38); } }

        int BadgeWidth(Graphics g)
        {
            if (string.IsNullOrEmpty(BadgeText)) return 0;
            var sz = g == null ? TextRenderer.MeasureText(BadgeText, Theme.Small, Size.Empty, TextFormatFlags.NoPadding)
                : TextRenderer.MeasureText(g, BadgeText, Theme.Small, Size.Empty, TextFormatFlags.NoPadding);
            return Math.Max(Theme.S(46), sz.Width + Theme.S(18));
        }

        int TextWidth(int width, Graphics g)
        {
            int bw = BadgeWidth(g);
            return Math.Max(Theme.S(80), width - PadX - Theme.S(16) - (bw > 0 ? bw + Theme.S(14) : 0));
        }

        int DescHeight(int width, Graphics g)
        {
            if (string.IsNullOrEmpty(DescText)) return 0;
            int line = TextRenderer.MeasureText("Ag", Theme.Small, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix).Height;
            int h = TextRenderer.MeasureText(DescText, Theme.Small, new Size(TextWidth(width, g), int.MaxValue), DescFlags).Height;
            return Math.Min(h, line * 2);
        }

        /// <summary>Altura para a descrição caber em até duas linhas na largura dada.</summary>
        public int PreferredHeight(int width)
        {
            if (SummaryIcon != null) return Theme.S(45);
            return Math.Max(Theme.S(54), Theme.S(10) + Theme.S(20) + Theme.S(2) + DescHeight(width, null) + Theme.S(10));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Smooth(g);
            if (SummaryIcon != null)
            {
                int first = TextRenderer.MeasureText(TitleText, Theme.Ui).Width + Theme.S(54);
                int second = TextRenderer.MeasureText(BadgeText, Theme.Ui).Width + Theme.S(52);
                int strip = Math.Min(Width - 1, first + second);
                int divider = SummaryDivider(first, second, Width - 1);
                if (strip < Theme.S(60)) return;
                Theme.FillAndDrawRound(g, Theme.DesktopCard, Theme.Border, new Rectangle(0, 0, strip, Height - 1), Theme.Sf(11));
                Theme.Glyph(g, SummaryIcon, new Rectangle(Theme.S(11), 0, Theme.S(27), Height), Theme.Accent);
                Theme.Text1(g, TitleText, Theme.Ui, Theme.Text, new Rectangle(Theme.S(42), 0, Math.Max(1, divider - Theme.S(47)), Height));
                g.DrawLine(Theme.PenOf(Theme.Border), divider, Theme.S(9), divider, Height - Theme.S(9));
                Theme.Glyph(g, SummarySecondIcon, new Rectangle(divider + Theme.S(8), 0, Theme.S(26), Height), Theme.Accent);
                Theme.Text1(g, BadgeText, Theme.Ui, Theme.Text,
                    new Rectangle(divider + Theme.S(38), 0, Math.Max(1, strip - divider - Theme.S(44)), Height));
                return;
            }
            var r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            Theme.FillRound(g, Theme.Blend(Theme.Bg, Theme.Surface, 0.6f), r, Theme.Sf(11));
            Theme.DrawRound(g, Theme.Blend(Theme.Bg, Theme.Border, 0.8f), r, Theme.Sf(11));

            int descH = DescHeight(Width, g);
            int block = Theme.S(20) + (descH > 0 ? Theme.S(2) + descH : 0);
            int top = Math.Max(Theme.S(6), (Height - block) / 2);
            // ponto de status alinhado ao título
            float dot = Theme.Sf(8), cx = Theme.Sf(19), cy = top + Theme.S(20) / 2f;
            using (var halo = new SolidBrush(Color.FromArgb(Theme.IsDark ? 50 : 40, Theme.Accent)))
                g.FillEllipse(halo, cx - dot, cy - dot, dot * 2, dot * 2);
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx - dot / 2, cy - dot / 2, dot, dot);

            int bw = BadgeWidth(g);
            if (bw > 0)
            {
                int bh = Theme.S(24);
                var pill = new Rectangle(Width - Theme.S(16) - bw, (Height - bh) / 2, bw, bh);
                Theme.FillRound(g, Theme.Blend(Theme.Bg, Theme.Surface2, 0.9f), pill, Theme.Sf(7));
                Theme.DrawRound(g, Theme.Border, pill, Theme.Sf(7));
                TextRenderer.DrawText(g, BadgeText, Theme.Small, pill, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            int tw = TextWidth(Width, g);
            Theme.Text1(g, TitleText, Theme.UiBold, Theme.Text, new Rectangle(PadX, top, tw, Theme.S(20)));
            if (descH > 0)
                TextRenderer.DrawText(g, DescText, Theme.Small, new Rectangle(PadX, top + Theme.S(22), tw, descH), Theme.SubText, DescFlags);
        }
    }

    /// <summary>Linha divisória sutil para a Lista Limpa das Configurações.</summary>
    internal class SettingsDivider : PaintedControl
    {
        public SettingsDivider() { Height = 1; TabStop = false; }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Theme.Blend(Theme.Bg, Theme.Border, Theme.IsDark ? 0.62f : 0.72f)); }
    }
}
