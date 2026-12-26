using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class PopupForm
    {
        // ---------------- Rodapé ----------------
        internal class FooterButton { public string Id, Text; public bool Primary; public Rectangle Bounds; }

        class Footer : PaintedControl
        {
            public event Action<string> Clicked;
            public string Hint = "";
            string _flash;
            readonly System.Windows.Forms.Timer _flashTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            public void Flash(string msg)
            {
                _flash = msg; Invalidate();
                _flashTimer.Stop();
                _flashTimer.Tick -= ClearFlash; _flashTimer.Tick += ClearFlash;
                _flashTimer.Start();
            }
            void ClearFlash(object s, EventArgs e) { _flashTimer.Stop(); _flash = null; Invalidate(); }
            public EmojiEntry Emoji;
            public bool ShowEmojiName = true;
            public readonly List<FooterButton> Buttons = new List<FooterButton>();
            int _hover = -1;

            protected override void Dispose(bool disposing)
            {
                if (disposing) _flashTimer.Dispose();
                base.Dispose(disposing);
            }

            void LayoutButtons(Graphics g)
            {
                int x = Width - Theme.S(18);
                for (int i = Buttons.Count - 1; i >= 0; i--)
                {
                    var b = Buttons[i];
                    int w = TextRenderer.MeasureText(g, b.Text, Theme.Small).Width + Theme.S(16);
                    x -= w;
                    b.Bounds = new Rectangle(x, Theme.S(6), w, Height - Theme.S(12));
                    x -= Theme.S(4);
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int h = Buttons.FindIndex(b => b.Bounds.Contains(e.Location));
                if (h != _hover)
                {
                    _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate();
                }
            }
            protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                var b = Buttons.FirstOrDefault(x => x.Bounds.Contains(e.Location));
                if (b != null && Clicked != null) Clicked(b.Id);
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                // área vazia do rodapé também arrasta a janela
                if (e.Button == MouseButtons.Left && !Buttons.Any(x => x.Bounds.Contains(e.Location)))
                {
                    var f = FindForm();
                    if (f != null) Native.DragMove(f.Handle);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                Fill.Bg(this, g, Theme.Surface);
                Theme.Smooth(g);
                using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 0, 0, Width, 0);
                LayoutButtons(g);
                // alça de redimensionar
                using (var b = new SolidBrush(Theme.Faint))
                    for (int i = 0; i < 3; i++)
                        for (int j = 0; j <= i; j++)
                        {
                            float d = Theme.Sf(2.2f), step = Theme.Sf(4);
                            g.FillEllipse(b, Width - Theme.S(5) - step * (i - j) - d, Height - Theme.S(5) - step * j - d, d, d);
                        }
                int right = Width;
                for (int i = 0; i < Buttons.Count; i++)
                {
                    var b = Buttons[i];
                    right = Math.Min(right, b.Bounds.Left - Theme.S(6));
                    if (b.Primary) Theme.FillRound(g, _hover == i ? Theme.Accent : Theme.AccentDim, b.Bounds, Theme.Sf(7));
                    else if (b.Text != null) { Theme.FillRound(g, _hover == i ? Theme.Hover : Theme.Surface2, b.Bounds, Theme.Sf(7)); }
                    TextRenderer.DrawText(g, b.Text, Theme.Small, b.Bounds, b.Primary ? Theme.OnAccent : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                int x = Theme.S(14);
                if (Emoji != null && ShowEmojiName)
                {
                    int sz = Theme.S(24);
                    EmojiData.Draw(g, Emoji, new RectangleF(x, (Height - sz) / 2f, sz, sz));
                    x += sz + Theme.S(10);
                    Theme.Text1(g, EmojiData.DisplayName(Emoji), Theme.Ui, Theme.Text, new Rectangle(x, 0, right - x, Height));
                }
                else if (_flash != null) Theme.Text1(g, "✓ " + _flash, Theme.Small, Theme.AccentText, new Rectangle(x, 0, right - x, Height));
                else if (right - x >= Theme.S(140)) Theme.Text1(g, Hint, Theme.Small, Theme.Faint, new Rectangle(x, 0, right - x, Height)); // sem espaço, a dica some em vez de ficar cortada
            }
        }
    }

    internal class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        readonly bool _trayMaterial;
        public DarkMenuRenderer(bool trayMaterial = false) : base(new DarkColors())
        {
            _trayMaterial = trayMaterial;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var material = _trayMaterial && Theme.AcrylicOn ? QuickMenu.MenuGlass.For(e.ToolStrip) : null;
            if (material != null) e.Graphics.DrawImageUnscaled(material, 0, 0);
            else e.Graphics.Clear(_trayMaterial ? Theme.Blend(Theme.Surface, Theme.Accent, Theme.IsDark ? 0.055f : 0.035f) : Theme.Surface);
            Theme.DrawTopAccentGlow(e.Graphics, e.ToolStrip.Width, 0);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            bool rounded = Native.IsRounded(e.ToolStrip.Handle);
            bool glass = rounded && _trayMaterial && Theme.AcrylicOn && QuickMenu.MenuGlass.For(e.ToolStrip) != null;
            Theme.DrawWindowRim(e.Graphics, e.ToolStrip.Size, glass, rounded ? Theme.S(8) : 0);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || !e.Item.Selected) return;
            var r = new Rectangle(Theme.S(4), Theme.S(1), Math.Max(1, e.Item.Width - Theme.S(8)), Math.Max(1, e.Item.Height - Theme.S(2)));
            var st = e.Graphics.Save();
            Theme.Smooth(e.Graphics);
            bool danger = (e.Item.Tag as string) == "danger";
            Color fill = danger ? Color.FromArgb(Theme.IsDark ? 48 : 26, Theme.Danger) : Theme.Selected;
            Color border = danger ? Color.FromArgb(145, Theme.Danger) : Color.FromArgb(155, Theme.Accent);
            Theme.FillRound(e.Graphics, fill, r, Theme.Sf(7));
            Theme.DrawRound(e.Graphics, border, r, Theme.Sf(7));
            float barH = Math.Max(Theme.S(8), r.Height - Theme.S(10));
            Theme.FillRound(e.Graphics, danger ? Theme.Danger : Theme.Accent,
                new RectangleF(r.X + Theme.S(3), r.Y + (r.Height - barH) / 2f, Theme.Sf(2.5f), barH), Theme.Sf(1.25f));
            e.Graphics.Restore(st);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Theme.Border))
                e.Graphics.DrawLine(p, Theme.S(10), y, e.Item.Width - Theme.S(10), y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool shortcut = e.Item is ToolStripMenuItem && e.Text == ((ToolStripMenuItem)e.Item).ShortcutKeyDisplayString;
            bool danger = (e.Item.Tag as string) == "danger";
            if (!e.Item.Enabled) e.TextColor = Theme.Faint;
            else if (danger) e.TextColor = Theme.Danger;
            else if (shortcut) e.TextColor = e.Item.Selected ? Theme.AccentText : Theme.Faint;
            else e.TextColor = e.Item.Selected ? Theme.AccentText : Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            var r = e.ArrowRectangle;
            float x = r.Left + r.Width / 2f, y = r.Top + r.Height / 2f;
            if (e.Direction != ArrowDirection.Left && e.Direction != ArrowDirection.Right)
            {
                e.ArrowColor = Theme.SubText;
                base.OnRenderArrow(e);
                return;
            }
            var submenu = e.Item as ToolStripDropDownItem;
            int direction = e.Direction == ArrowDirection.Left ? -1 : 1;
            if (submenu != null && submenu.HasDropDownItems && submenu.DropDown.Visible && submenu.Owner != null)
                direction = submenu.DropDown.Right <= submenu.Owner.Left + Theme.S(8) ? -1 : 1;
            Theme.DrawSubmenuChevron(e.Graphics, x, y, direction, e.Item.Selected);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            var st = e.Graphics.Save();
            Theme.Smooth(e.Graphics);
            using (var p = new Pen(Theme.Accent, Math.Max(1.6f, Theme.S(2))))
            {
                p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                e.Graphics.DrawLines(p, new[] {
                    new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f),
                    new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.74f),
                    new PointF(r.X + r.Width * 0.80f, r.Y + r.Height * 0.30f)
                });
            }
            e.Graphics.Restore(st);
        }

        class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Theme.Selected; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.Selected; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.Selected; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.Selected; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.Selected; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Border; } }
            public override Color CheckBackground { get { return Theme.Surface; } }
            public override Color CheckSelectedBackground { get { return Theme.Selected; } }
            public override Color CheckPressedBackground { get { return Theme.Selected; } }
        }
    }
}
