using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace ClclModerno
{
    internal partial class QuickMenu
    {
        // ---------- classes internas ----------
        sealed class FooterPanel : EdgePanel
        {
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                Fill.Bg(this, e.Graphics, Theme.Bg);
            }
        }

        internal class DarkMenu : ContextMenuStrip, IBackdropHost
        {
            readonly GlassSurface _glass = new GlassSurface();
            /// <summary>Fundo de acrílico do menu (null fora do visual de vidro).</summary>
            public Bitmap Backdrop { get { return Theme.Glass ? _glass.Get(this) : null; } }

            readonly Timer _hoverTimer = new Timer { Interval = 30 };
            Point _lastHoverScreen = new Point(int.MinValue, int.MinValue);

            public DarkMenu()
            {
                _hoverTimer.Tick += (sender, e) =>
                {
                    if (!Visible || Dragging) return;
                    var screenPos = Cursor.Position;
                    if (screenPos == _lastHoverScreen) return;
                    _lastHoverScreen = screenPos;
                    var point = PointToClient(screenPos);
                    UpdateHover(ClientRectangle.Contains(point) ? point : new Point(-1, -1));
                };
                HandleCreated += (sender, e) => Native.ApplyFrame(Handle, Theme.IsDark, true);
                Opening += (sender, e) => Tag = Theme.Glass ? "glass" : null;
                Opened += (sender, e) => { _lastHoverScreen = new Point(int.MinValue, int.MinValue); if (IsHandleCreated) Native.ApplyFrame(Handle, Theme.IsDark, true); PositionFooter(); _hoverTimer.Start(); _glass.Capture(this); };
                Closed += (sender, e) => { _hoverTimer.Stop(); _glass.Drop(); };
                Disposed += (sender, e) => { _hoverTimer.Dispose(); _glass.Dispose(); };
            }

            public event Action<char> LetterTyped;
            public event Action<Keys> Shortcut;
            public bool EscPressed;

            public bool AllowResize;
            public int RowWidth;
            public event Action<Size> ResizeFinished;
            public event Action DragEnded;
            public bool Dragging { get { return _moving || _resizing; } }
            public void RefreshGlass() { _glass.Capture(this); Invalidate(true); }
            public event Action<Point> MoveFinished;
            int FooterBarH { get { return Theme.S(42); } }
            int FooterBarTop { get { return Math.Max(0, ClientSize.Height - FooterBarH); } }
            int GripY { get { return FooterBarTop + (FooterBarH - Theme.S(28)) / 2; } }

            bool _moving;
            Point _moveOrigin;
            Rectangle MoveGrip { get { int size = Theme.S(28); return new Rectangle(Theme.S(8), GripY, size, size); } }
            bool _resizing;
            Point _dragStart;
            Size _dragSize, _desiredSize;
            Rectangle Grip { get { int size = Theme.S(28); return new Rectangle(Width - size - Theme.S(8), GripY, size, size); } }

            Control _footer, _searchWrap, _searchControl;
            MenuRow _hoverRow;
            public int FooterTop { get { return _footer == null ? Height : FooterBarTop; } }
            public bool HasHoveredRow { get { return _hoverRow != null && !_hoverRow.IsDisposed && _hoverRow.PointerOver; } }
            ToolStripControlHost _footerHost;

            public void SetSearch(Control wrap, Control search)
            {
                _searchWrap = wrap;
                _searchControl = search;
                PositionFooter();
            }

            public void SetFooter(Control footer)
            {
                _footer = footer;
                _footerHost = new ToolStripControlHost(footer) { AutoSize = false, Size = footer.Size, Margin = new Padding(0, Theme.S(14), 0, Theme.S(4)), Padding = Padding.Empty };
                PositionFooter();
            }

            public void DetachFooter()
            {
                if (_footerHost != null && _footerHost.Owner == this) Items.Remove(_footerHost);
            }

            public void AttachFooter()
            {
                if (_footerHost != null && _footerHost.Owner == null) Items.Add(_footerHost);
            }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                PositionFooter();
            }

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                PositionFooter();
            }

            void PositionFooter()
            {
                if (AllowResize && ClientSize.Width > Theme.S(80))
                {
                    int fullW = ClientSize.Width;
                    for (int i = 0; i < Items.Count; i++)
                    {
                        var mr = Items[i] as MenuRow;
                        if (mr != null && (mr.AutoSize || mr.Width != fullW))
                        {
                            mr.AutoSize = false;
                            mr.Size = new Size(fullW, mr.GetPreferredSize(Size.Empty).Height);
                        }
                    }
                }
                if (_searchWrap != null && _searchControl != null && !_searchWrap.IsDisposed && !_searchControl.IsDisposed)
                {
                    // busca na largura do menu, como no design (o contêiner começa depois da margem de ícones: puxa para a borda)
                    // largura fixa (não depende do tamanho do menu, para não realimentar o layout)
                    var host = Items.OfType<ToolStripControlHost>().FirstOrDefault(h => h.Control == _searchWrap);
                    if (host != null && _searchWrap.Parent == this)
                    {
                        int natural = _searchWrap.Left - host.Margin.Left;
                        int marginLeft = Theme.S(4) - natural;
                        if (marginLeft < 0 && host.Margin.Left != marginLeft)
                            host.Margin = new Padding(marginLeft, host.Margin.Top, 0, host.Margin.Bottom);
                    }
                    int localX = Theme.S(4);
                    _searchControl.SetBounds(localX, Theme.S(2), Math.Max(Theme.S(80), _searchWrap.Width - localX * 2), _searchControl.Height);
                }
                if (_footer == null) return;
                int y = FooterBarTop + (FooterBarH - _footer.Height) / 2;
                _footer.Location = new Point(Math.Max(0, (ClientSize.Width - _footer.Width) / 2), Math.Max(0, y));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (!AllowResize) return;
                var state = e.Graphics.Save();
                Theme.Smooth(e.Graphics);
                if (_footer != null)
                {
                    int barTop = FooterBarTop;
                    if (Backdrop == null) e.Graphics.FillRectangle(Theme.BrushOf(Theme.Bg), 1, barTop, Width - 2, Height - barTop - 1);
                    e.Graphics.DrawLine(Theme.PenOf(Backdrop == null ? Theme.Border : Color.FromArgb(Theme.IsDark ? 34 : 60, Theme.IsDark ? Color.White : Color.Black)), 1, barTop, Width - 2, barTop);
                }
                var r = Grip;
                // alças de mover e redimensionar só com o ícone (sem caixa), como os botões do rodapé
                Theme.Glyph(e.Graphics, "\uE7C2", MoveGrip, Theme.Faint, Theme.IconSmall);
                using (var pen = new Pen(Theme.Faint, Theme.Sf(1.6f)))
                {
                    pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    int x = r.Right - Theme.S(8), y = r.Bottom - Theme.S(8), arm = Theme.S(9);
                    e.Graphics.DrawLine(pen, x - arm, y - arm, x, y);
                    e.Graphics.DrawLines(pen, new[] { new Point(x - arm + Theme.S(2), y), new Point(x, y), new Point(x, y - arm + Theme.S(2)) });
                }
                e.Graphics.Restore(state);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (AllowResize && e.Button == MouseButtons.Left && MoveGrip.Contains(e.Location))
                {
                    _moving = true;
                    _dragStart = Control.MousePosition;
                    _moveOrigin = Location;
                    Capture = true;
                    return;
                }
                if (AllowResize && e.Button == MouseButtons.Left && Grip.Contains(e.Location))
                {
                    _resizing = true;
                    _dragStart = Control.MousePosition;
                    _desiredSize = _dragSize = Size;
                    Capture = true;
                    return;
                }
                base.OnMouseDown(e);
            }

            void UpdateHover(Point point)
            {
                var row = point.Y < FooterTop ? GetItemAt(point) as MenuRow : null;
                if (_hoverRow == row) return;
                if (_hoverRow != null) _hoverRow.SetPointerOver(false);
                _hoverRow = row;
                if (row != null) row.SetPointerOver(true);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                UpdateHover(new Point(-1, -1));
                base.OnMouseLeave(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (!Dragging) UpdateHover(e.Location);
                if (!AllowResize) { base.OnMouseMove(e); return; }
                if (_moving)
                {
                    var pointer = Control.MousePosition;
                    Location = FitPosition(new Point(_moveOrigin.X + pointer.X - _dragStart.X, _moveOrigin.Y + pointer.Y - _dragStart.Y),
                        Size, Screen.FromPoint(pointer).WorkingArea);
                    return;
                }
                Cursor = _resizing || Grip.Contains(e.Location) ? Cursors.SizeNWSE :
                    MoveGrip.Contains(e.Location) ? Cursors.SizeAll : Cursors.Default;
                if (!_resizing)
                {
                    var next = GetItemAt(e.Location) as ToolStripDropDownItem;
                    if (next != null)
                    {
                        var previous = Items.OfType<ToolStripDropDownItem>()
                            .FirstOrDefault(item => item != next && item.HasDropDownItems && item.DropDown.Visible);
                        if (previous != null)
                        {
                            CloseMenuTree(previous.DropDown);
                            if (next.HasDropDownItems)
                            {
                                next.Select();
                                next.ShowDropDown();
                            }
                        }
                    }
                    base.OnMouseMove(e);
                    return;
                }
                var mouse = Control.MousePosition;
                var area = Screen.FromControl(this).WorkingArea;
                int maxWidth = Math.Max(200, Math.Min(4000, area.Right - Left));
                int maxHeight = Math.Max(200, Math.Min(4000, area.Bottom - Top));
                _desiredSize = new Size(Math.Max(200, Math.Min(maxWidth, _dragSize.Width + mouse.X - _dragStart.X)),
                    Math.Max(200, Math.Min(maxHeight, _dragSize.Height + mouse.Y - _dragStart.Y)));
                SuspendLayout();
                AutoSize = false;
                MinimumSize = Size.Empty;
                MaximumSize = Size.Empty;
                // Keep the current rows and footer clear while dragging. The requested size is applied after reflow.
                Size = new Size(Math.Max(_dragSize.Width, _desiredSize.Width), Math.Max(_dragSize.Height, _desiredSize.Height));
                ResumeLayout(true);
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (_moving)
                {
                    _moving = false;
                    Capture = false;
                    if (Location != _moveOrigin && MoveFinished != null) MoveFinished(Location);
                    if (DragEnded != null) DragEnded();
                    return;
                }
                if (!_resizing) { base.OnMouseUp(e); return; }
                _resizing = false;
                Capture = false;
                if (_desiredSize != _dragSize && ResizeFinished != null) ResizeFinished(_desiredSize);
                else if (DragEnded != null) DragEnded();
            }


            protected override bool ProcessDialogKey(Keys keyData)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.Escape) EscPressed = true;
                if (k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu) return true;
                return base.ProcessDialogKey(keyData);
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.Escape) EscPressed = true;
                if (k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu) return true;
                return base.ProcessCmdKey(ref msg, keyData);
            }

            /// <summary>Caracteres que não são letras nem números (":", acentos, "@"...) também vão para o filtro.</summary>
            protected override bool ProcessDialogChar(char c)
            {
                if (TypeChar(c)) return true;
                return base.ProcessDialogChar(c);
            }

            protected override bool ProcessMnemonic(char c)
            {
                if (TypeChar(c)) return true;
                return base.ProcessMnemonic(c);
            }

            bool TypeChar(char c)
            {
                if (char.IsControl(c) || char.IsDigit(c) || c == ' ') return false;
                if (LetterTyped != null) LetterTyped(c);
                return true;
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.Control && !e.Alt && (e.KeyCode == Keys.M || e.KeyCode == Keys.E || e.KeyCode == Keys.S))
                {
                    e.SuppressKeyPress = true; e.Handled = true;
                    if (Shortcut != null) Shortcut(e.KeyCode);
                    return;
                }
                if (!e.Control && !e.Alt && e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z)
                {
                    e.SuppressKeyPress = true; e.Handled = true;
                    char c = (char)('a' + (e.KeyCode - Keys.A));
                    if (e.Shift ^ Control.IsKeyLocked(Keys.CapsLock)) c = char.ToUpperInvariant(c);
                    if (LetterTyped != null) LetterTyped(c);
                    return;
                }
                base.OnKeyDown(e);
            }
        }

        /// <summary>Acrílico dos menus do Alt+C, inclusive os submenus que o Windows Forms cria sozinho.</summary>
        internal static class MenuGlass
        {
            static readonly Dictionary<ToolStrip, GlassSurface> _surfaces = new Dictionary<ToolStrip, GlassSurface>();

            public static Bitmap For(ToolStrip strip)
            {
                if (!Theme.Glass || !(strip is ToolStripDropDown)) return null;
                var host = strip as IBackdropHost;
                if (host != null) return host.Backdrop;
                GlassSurface glass;
                if (!_surfaces.TryGetValue(strip, out glass))
                {
                    glass = new GlassSurface();
                    _surfaces[strip] = glass;
                    var dd = (ToolStripDropDown)strip;
                    dd.Opened += (sender, e) => glass.Capture(dd);
                    dd.Closed += (sender, e) => glass.Drop();
                    dd.Disposed += (sender, e) => { glass.Dispose(); _surfaces.Remove(dd); };
                    if (dd.Visible) glass.Capture(dd);
                }
                return glass.Get(strip);
            }
        }

        internal class MenuRenderer : ToolStripProfessionalRenderer
        {
            Font _shortcutFont;
            float _shortcutFontSrcSize;
            int _keyWidthCache;
            float _keyWidthFontSize;

            public MenuRenderer() : base(new Colors()) { RoundedEdges = false; }

            class Colors : ProfessionalColorTable
            {
                public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
                public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
                public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
                public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
                public override Color MenuBorder { get { return Theme.Border; } }
                public override Color MenuItemBorder { get { return Color.Transparent; } }
                public override Color MenuItemSelected { get { return Theme.Hover; } }
                public override Color SeparatorDark { get { return Theme.Border; } }
                public override Color SeparatorLight { get { return Theme.Border; } }
                public override Color CheckBackground { get { return Theme.Surface; } }
                public override Color CheckSelectedBackground { get { return Theme.Hover; } }
                public override Color CheckPressedBackground { get { return Theme.Hover; } }
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                var bd = MenuGlass.For(e.ToolStrip);
                if (bd == null) { e.Graphics.Clear(Theme.Surface); return; }
                // acrílico: o que está atrás, desfocado, com a placa translúcida
                e.Graphics.DrawImage(bd, new Rectangle(0, 0, bd.Width, bd.Height), new Rectangle(0, 0, bd.Width, bd.Height), GraphicsUnit.Pixel);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                if (MenuGlass.For(e.ToolStrip) != null) Theme.DrawAcrylicRim(e.Graphics, r);
                else e.Graphics.DrawRectangle(Theme.PenOf(Theme.Border), r);
            }

            protected override void OnRenderItemBackground(ToolStripItemRenderEventArgs e)
            {
                // no acrílico, áreas como a busca e o rodapé não pintam faixa sólida por trás
                if (e.Item.Owner != null && MenuGlass.For(e.Item.Owner) != null) return;
                base.OnRenderItemBackground(e);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                string tag = e.Item.Tag as string;
                if (tag == "spacer") return;
                if (tag == "sep")
                {
                    int y = e.Item.Height / 2;
                    using (var pen = new Pen(WStyle.Hairline, 1f)) e.Graphics.DrawLine(pen, Theme.S(14), y, e.Item.Width - Theme.S(14), y);
                    return;
                }
                var item = e.Item as MenuRow;
                bool hovered = item != null && item.PointerOver;
                var owner = e.Item.Owner as DarkMenu;
                bool active = e.Item.Enabled && (hovered || (e.Item.Selected && (owner == null || !owner.HasHoveredRow)));
                bool isClipCard = item != null && !item.ClipColor.IsEmpty;
                if (!active && (!isClipCard || Theme.Glass)) return; // no vidro, linhas lisas: só a escolhida ganha destaque

                var bounds = new Rectangle(Point.Empty, e.Item.Bounds.Size);
                int inset = Math.Max(1, Theme.S(3));
                if (owner != null) bounds.Height = Math.Min(bounds.Height, Math.Max(0, owner.FooterTop - e.Item.Bounds.Top));
                var row = Rectangle.Inflate(bounds, -Theme.S(6), -Math.Max(1, Theme.S(1)));
                if (row.Width <= 0 || row.Height <= 0) return;

                var state = e.Graphics.Save();
                Theme.Smooth(e.Graphics);
                e.Graphics.SetClip(bounds, CombineMode.Intersect);
                float radius = Math.Min(Theme.Sf(10), row.Height / 2f);
                bool danger = item != null && item.IsDanger;

                if (active)
                {
                    // seleção do design: tinta do destaque (16%) com contorno fino (38%)
                    Color fill = danger ? Color.FromArgb(Theme.IsDark ? 48 : 26, Theme.Danger) : Theme.Glass ? Color.FromArgb(41, Theme.Accent) : Theme.Selected;
                    Color border = danger ? Color.FromArgb(145, Theme.Danger) : Color.FromArgb(hovered ? 110 : 97, Theme.Accent);
                    Theme.FillAndDrawRound(e.Graphics, fill, border, row, radius);
                }
                else
                {
                    Color fill = Theme.IsDark ? Color.FromArgb(9, 255, 255, 255) : Color.FromArgb(8, 0, 0, 0);
                    Color border = Color.FromArgb(Theme.IsDark ? 120 : 110, Theme.Border);
                    Theme.FillAndDrawRound(e.Graphics, fill, border, row, radius);
                }

                if (isClipCard && !Theme.Glass)
                {
                    float stripH = Math.Max(Theme.S(10), row.Height - Theme.S(8));
                    float stripY = row.Y + (row.Height - stripH) / 2f;
                    Color stripCol = Color.FromArgb(active ? 255 : 210, item.ClipColor);
                    Theme.FillRound(e.Graphics, stripCol, new RectangleF(row.X + Theme.Sf(1f), stripY, Theme.Sf(3.5f), stripH), Theme.Sf(2f));
                }
                e.Graphics.Restore(state);
            }

            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
            {
                var row = e.Item as MenuRow;
                if (row == null || e.Image == null) { base.OnRenderItemImage(e); return; }
                if (row.ClipLabel != null) return; // linhas do histórico: número e bloco do tipo desenhados com o texto
                var icon = e.ImageRectangle;
                icon.X = Theme.S(19);
                icon.Y = (e.Item.Height - icon.Height) / 2;
                // bloco de 26 px atrás do ícone (submenus e comandos), como no design
                int tile = Math.Min(Theme.S(26), e.Item.Height - Theme.S(6));
                var tr = new RectangleF(icon.X + (icon.Width - tile) / 2f, (e.Item.Height - tile) / 2f, tile, tile);
                var st = e.Graphics.Save();
                Theme.Smooth(e.Graphics);
                using (var path = WStyle.Round(tr, Theme.Sf(8)))
                using (var b = new SolidBrush(Theme.IsDark ? Color.FromArgb(15, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0))) e.Graphics.FillPath(b, path);
                e.Graphics.Restore(st);
                base.OnRenderItemImage(new ToolStripItemImageRenderEventArgs(e.Graphics, e.Item, e.Image, icon));
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var mi = e.Item as ToolStripMenuItem;
                bool isShortcut = mi != null && !string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) && e.Text == mi.ShortcutKeyDisplayString;
                var row = mi as MenuRow;
                bool activeRow = row != null && (row.Selected || row.PointerOver);
                if ((e.Item.Tag as string) == "caption" && !(e.Item is ToolStripMenuItem))
                {
                    // título de seção em maiúsculas espaçadas (HISTÓRICO, MODELOS…)
                    WorkspaceSidebar.DrawSpaced(e.Graphics, e.Text.ToUpper(System.Globalization.CultureInfo.CurrentUICulture), WStyle.Font(10.5f, true), Theme.Faint,
                        new Rectangle(Theme.S(10), 0, Math.Max(1, e.Item.Width - Theme.S(14)), e.Item.Height));
                    return;
                }
                if ((e.Item.Tag as string) == "caption" || isShortcut) e.TextColor = activeRow ? Theme.AccentText : Theme.SubText;
                else if (row != null && row.IsDanger) e.TextColor = Theme.Danger;
                else e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
                if (row != null && row.ClipLabel != null && row.Tag is ClipItem)
                {
                    // linha do design: número (20 px), bloco do tipo (26 px), texto e fixado
                    var clip = (ClipItem)row.Tag;
                    var g = e.Graphics;
                    var st = g.Save();
                    Theme.Smooth(g);
                    int h = e.Item.Height;
                    var badge = new RectangleF(Theme.S(16), (h - Theme.S(20)) / 2f, Theme.S(20), Theme.S(20));
                    bool lit = activeRow && Theme.Glass;
                    using (var path = WStyle.Round(badge, Theme.Sf(6)))
                    using (var b = new SolidBrush(lit ? Theme.Accent : Theme.IsDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(14, 0, 0, 0))) g.FillPath(b, path);
                    TextRenderer.DrawText(g, row.ClipKey, WStyle.Font(11f, true), Rectangle.Round(badge), lit ? Theme.OnAccent : Theme.SubText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    int tileSize = Theme.S(26);
                    var tileBox = new Rectangle((int)badge.Right + Theme.S(10), (h - tileSize) / 2, tileSize, tileSize);
                    WStyle.TypeTile(g, clip, clip.Type, tileBox, 8f);
                    g.Restore(st);
                    int textX = tileBox.Right + Theme.S(10);
                    int reserve = Theme.S(row.HasDropDownItems ? 26 : 12) + (row.ClipPinned ? Theme.S(20) : 0);
                    var tb = new Rectangle(textX, 0, Math.Max(0, e.Item.Width - textX - reserve), h);
                    TextRenderer.DrawText(g, row.ClipLabel, WStyle.Font(13f, false), tb, e.TextColor,
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    if (row.ClipPinned)
                    {
                        int ps = Theme.S(13);
                        WIcons.Draw(g, "pin", new Rectangle(e.Item.Width - Theme.S(row.HasDropDownItems ? 40 : 26), (h - ps) / 2, ps, ps), Theme.Accent);
                    }
                    return;
                }
                if (row != null && row.ClipLabel != null)
                {
                    var bounds = e.TextRectangle;
                    int imageWidth = e.Item.Owner == null ? Theme.S(18) : e.Item.Owner.ImageScalingSize.Width;
                    bounds.X = Theme.S(27) + imageWidth;
                    bounds.Y = 0;
                    bounds.Height = e.Item.Height;
                    if (Math.Abs(_keyWidthFontSize - e.TextFont.Size) > 0.05f || _keyWidthCache <= 0)
                    {
                        _keyWidthCache = Math.Max(Theme.S(20), TextRenderer.MeasureText("00", Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(8));
                        _keyWidthFontSize = e.TextFont.Size;
                    }
                    int keyWidth = _keyWidthCache;
                    int gap = Theme.S(8);
                    int capH = Theme.S(18);
                    var capRect = new Rectangle(bounds.X, (bounds.Height - capH) / 2, keyWidth, capH);
                    var stCap = e.Graphics.Save();
                    Theme.Smooth(e.Graphics);
                    bool solidCap = activeRow && Theme.Glass;
                    Theme.FillRound(e.Graphics, solidCap ? Theme.Accent : activeRow ? Color.FromArgb(Theme.IsDark ? 55 : 34, Theme.Accent) : Theme.Glass ? Color.FromArgb(18, 255, 255, 255) : Theme.Surface2, capRect, Theme.Sf(5));
                    if (!Theme.Glass) Theme.DrawRound(e.Graphics, activeRow ? Color.FromArgb(145, Theme.Accent) : Theme.Border, capRect, Theme.Sf(5));
                    e.Graphics.Restore(stCap);
                    var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                    TextRenderer.DrawText(e.Graphics, row.ClipKey, Theme.BadgeFont, capRect, solidCap ? Theme.OnAccent : activeRow ? Theme.AccentText : Theme.SubText, flags | TextFormatFlags.HorizontalCenter);
                    bounds.X += keyWidth + gap;
                    int rightReserve = Theme.S(row.HasDropDownItems ? 26 : 12) + (row.ClipPinned ? Theme.S(18) : 0);
                    bounds.Width = Math.Max(0, e.Item.Width - bounds.X - rightReserve);
                    TextRenderer.DrawText(e.Graphics, row.ClipLabel, e.TextFont, bounds, e.TextColor, flags | TextFormatFlags.EndEllipsis);
                    if (row.ClipPinned)
                    {
                        int px = e.Item.Width - Theme.S(row.HasDropDownItems ? 40 : 24);
                        Theme.Glyph(e.Graphics, Theme.GPin, new Rectangle(px, 0, Theme.S(16), e.Item.Height), Theme.Pin, Theme.IconSmall);
                    }
                    return;
                }
                if (row != null)
                {
                    var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                    if (isShortcut)
                    {
                        var original = e.TextFont;
                        if (_shortcutFont == null || Math.Abs(_shortcutFontSrcSize - original.Size) > 0.05f)
                        {
                            if (_shortcutFont != null) _shortcutFont.Dispose();
                            _shortcutFont = new Font(original.FontFamily, original.Size * 0.88f, GraphicsUnit.Pixel);
                            _shortcutFontSrcSize = original.Size;
                        }
                        int rightPad = Theme.S(row.HasDropDownItems ? 28 : 14);
                        var sr = new Rectangle(Theme.S(20), 0, Math.Max(0, e.Item.Width - Theme.S(20) - rightPad), row.Height);
                        TextRenderer.DrawText(e.Graphics, e.Text, _shortcutFont, sr, e.TextColor, flags | TextFormatFlags.Right);
                        return;
                    }
                    int iconWidth = row.Owner == null ? Theme.S(18) : row.Owner.ImageScalingSize.Width;
                    int left = row.Image != null ? Theme.S(27) + iconWidth : Theme.S(18);
                    int rightReserve = Theme.S(row.HasDropDownItems ? 32 : 18);
                    if (!string.IsNullOrEmpty(row.ShortcutKeyDisplayString)) rightReserve += Theme.S(58);
                    var tr = new Rectangle(left, 0, Math.Max(0, e.Item.Width - left - rightReserve), row.Height);
                    TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, tr, e.TextColor, flags | TextFormatFlags.EndEllipsis);
                    return;
                }
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                if (e.Direction != ArrowDirection.Right && e.Direction != ArrowDirection.Left)
                {
                    e.ArrowColor = Theme.SubText;
                    base.OnRenderArrow(e);
                    return;
                }
                var r = e.ArrowRectangle;
                var submenu = e.Item as ToolStripDropDownItem;
                int direction = e.Direction == ArrowDirection.Right ? 1 : -1;
                if (submenu != null && submenu.HasDropDownItems && submenu.DropDown.Visible && submenu.Owner != null)
                    direction = submenu.DropDown.Right <= submenu.Owner.Left + Theme.S(8) ? -1 : 1;
                float x = e.Item is MenuRow ? e.Item.Width - Theme.S(20) : r.Left + r.Width / 2f;
                float y = e.Item is MenuRow ? e.Item.Height / 2f : r.Top + r.Height / 2f;
                var entry = e.Item as MenuRow;
                Theme.DrawSubmenuChevron(e.Graphics, x, y, direction, e.Item.Selected || (entry != null && entry.PointerOver));
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(WStyle.Hairline, 1f)) e.Graphics.DrawLine(pen, Theme.S(8), y, e.Item.Width - Theme.S(8), y);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var r = e.ImageRectangle;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = new Pen(Theme.Accent, Math.Max(1.6f, Theme.S(2))))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    float x = r.X + r.Width * 0.2f, y = r.Y + r.Height * 0.52f;
                    e.Graphics.DrawLines(p, new[] { new PointF(x, y), new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.74f), new PointF(r.X + r.Width * 0.82f, r.Y + r.Height * 0.3f) });
                }
                e.Graphics.SmoothingMode = SmoothingMode.Default;
            }
        }

        /// <summary>Janela invisível que recebe o foco para o menu poder abrir por cima de qualquer programa.</summary>
        class MenuHost : Form
        {
            public MenuHost()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
                Size = new Size(1, 1); Opacity = 0.01; TopMost = true; Text = "Clipora";
            }
            protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; } } // WS_EX_TOOLWINDOW
            protected override void SetVisibleCore(bool value) { base.SetVisibleCore(value); }
        }

        /// <summary>Prévia de imagem ao passar o mouse num item do menu.</summary>
        class PreviewTip : Form
        {
            Image _img;
            string _caption, _text;
            ClipItem _clip;
            bool _mono;
            readonly Timer _hoverDelay = new Timer { Interval = 550 };
            Action _pendingPreview;
            Action _nextImagePreview;
            bool _decodingImage;
            int _previewGeneration;
            const TextFormatFlags BodyFlags = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                if (Width < 2 || Height < 2) return;
                var oldRegion = Region;
                using (var outline = Theme.Round(new RectangleF(0, 0, Width, Height), Theme.S(12)))
                    Region = new Region(outline);
                if (oldRegion != null) oldRegion.Dispose();
            }
            public PreviewTip()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
                _hoverDelay.Tick += (sender, e) =>
                {
                    _hoverDelay.Stop();
                    var action = _pendingPreview;
                    _pendingPreview = null;
                    if (action != null) action();
                };
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x8; return cp; } } // toolwindow, noactivate, topmost

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; } // WM_NCHITTEST: deixa o mouse chegar ao menu.
                base.WndProc(ref m);
            }

            public void Queue(ClipItem item, ToolStripItem row, Func<Rectangle> rowBounds)
            {
                Hide();
                if (item.Sensitive && !item.Reveal) return;
                Func<Rectangle> hoveredBounds = () =>
                {
                    if (row.IsDisposed || row.Owner == null || !row.Owner.Visible || item.Sensitive && !item.Reveal)
                        return Rectangle.Empty;
                    var bounds = rowBounds();
                    return bounds.Contains(Cursor.Position) ? bounds : Rectangle.Empty;
                };
                _pendingPreview = () =>
                {
                    if (ImagePreview.CanShow(item))
                    {
                        ShowImage(item, row, hoveredBounds);
                        return;
                    }
                    var near = hoveredBounds();
                    if (!near.IsEmpty && !string.IsNullOrWhiteSpace(item.Text)) ShowText(item, near);
                };
                _hoverDelay.Start();
            }

            int ChipsH { get { return Theme.S(22) + Theme.S(10); } }
            int HintH { get { return Theme.S(10) + Theme.S(16); } }
            Font BodyFont { get { return _mono ? Theme.Mono : WStyle.Font(12.5f, false); } }

            void ShowText(ClipItem item, Rectangle near)
            {
                _clip = item;
                _mono = item.Type.Filter == "codigo";
                string value = item.Text;
                int length = Math.Min(260, value.Length);
                if (length < value.Length && char.IsHighSurrogate(value[length - 1])) length--;
                _text = value.Substring(0, length).Replace("\r\n", "\n").Replace("\r", "\n").Trim();
                if (length < value.Length) _text += "…";
                var area = Screen.FromRectangle(near).WorkingArea;
                int gap = Theme.S(8);
                int leftRoom = near.Left - area.Left - gap, rightRoom = area.Right - near.Right - gap;
                bool right = rightRoom >= Theme.S(280) || rightRoom >= leftRoom;
                int width = Math.Min(Theme.S(320), right ? rightRoom : leftRoom);
                if (width < Theme.S(155)) return;
                int textWidth = width - Theme.S(28) - Theme.S(24);
                int measured = TextRenderer.MeasureText(_text, BodyFont, new Size(textWidth, int.MaxValue), BodyFlags).Height;
                int box = Math.Max(Theme.S(40), Math.Min(Theme.S(150), measured + Theme.S(24)));
                int height = Math.Min(area.Height, Theme.S(14) * 2 + ChipsH + box + HintH);
                if (height <= Theme.S(24)) return;
                Bounds = new Rectangle(right ? near.Right + gap : near.Left - gap - width,
                    Math.Max(area.Top, Math.Min(near.Top, area.Bottom - height)), width, height);
                Invalidate();
                if (!Visible) Show();
            }

            async void ShowImage(ClipItem item, ToolStripItem row, Func<Rectangle> hoveredBounds)
            {
                if (IsDisposed) return;
                if (_decodingImage)
                {
                    _nextImagePreview = () => ShowImage(item, row, hoveredBounds);
                    return;
                }
                var near = hoveredBounds();
                if (near.IsEmpty) return;
                var area = Screen.FromRectangle(near).WorkingArea;
                int gap = Theme.S(8), pad = Theme.S(12), footer = Theme.S(26);
                Rectangle menus = near;
                for (ToolStrip owner = row.Owner; owner != null;)
                {
                    if (owner.Visible) menus = Rectangle.Union(menus, owner.RectangleToScreen(owner.ClientRectangle));
                    var dropdown = owner as ToolStripDropDown;
                    owner = dropdown != null && dropdown.OwnerItem != null ? dropdown.OwnerItem.Owner : null;
                }
                int leftRoom = menus.Left - area.Left - gap;
                int rightRoom = area.Right - menus.Right - gap;
                int minRoom = Theme.S(96) + pad * 2;
                bool right = rightRoom >= minRoom;
                bool lateral = right || leftRoom >= minRoom;
                int below = area.Bottom - menus.Bottom - gap;
                int above = menus.Top - area.Top - gap;
                if (!lateral && Math.Max(below, above) < pad * 2 + footer + Theme.S(48))
                {
                    below = area.Bottom - near.Bottom - gap;
                    above = near.Top - area.Top - gap;
                }
                bool down = below >= above;
                int roomWidth = lateral ? (right ? rightRoom : leftRoom) : area.Width;
                int roomHeight = lateral ? area.Height : Math.Max(below, above);
                int maxWidth = Math.Min(Theme.S(280), roomWidth - pad * 2);
                int maxHeight = Math.Min(Theme.S(280), roomHeight - pad * 2 - footer);
                if (maxWidth < 1 || maxHeight < 1) return;

                int generation = _previewGeneration;
                _decodingImage = true;
                try
                {
                    var thumbnail = await Task.Run(() => ImagePreview.Create(item, maxWidth, maxHeight));
                    if (thumbnail == null) return;
                    if (IsDisposed || generation != _previewGeneration || hoveredBounds() != near)
                    {
                        thumbnail.Dispose();
                        return;
                    }
                    _img = thumbnail;

                    _caption = item.Kind == ClipKind.Files ? Path.GetFileName(item.Text) :
                        item.ImageW + " × " + item.ImageH + (string.IsNullOrEmpty(item.Source) ? "" : " · " + item.Source);
                    var size = new Size(Math.Max(Math.Min(Theme.S(120), maxWidth), _img.Width) + pad * 2, _img.Height + pad * 2 + footer);
                    int x = lateral ? (right ? menus.Right + gap : menus.Left - gap - size.Width) : near.Right - size.Width;
                    int y = lateral ? near.Top : (down ? area.Bottom - below : area.Top + above - size.Height);
                    Bounds = PopupForm.FitWithinWorkingArea(area, new Rectangle(new Point(x, y), size), Size.Empty);
                    Invalidate();
                    Show();
                }
                catch (ArgumentException) { }
                catch (ExternalException) { }
                finally
                {
                    _decodingImage = false;
                    var next = _nextImagePreview;
                    _nextImagePreview = null;
                    if (next != null && !IsDisposed) next();
                }
            }

            public new void Hide()
            {
                _hoverDelay.Stop();
                _previewGeneration++;
                _nextImagePreview = null;
                _pendingPreview = null;
                _text = null;
                _clip = null;
                if (Visible) base.Hide();
                if (_img != null) { _img.Dispose(); _img = null; }
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _pendingPreview = null;
                    _nextImagePreview = null;
                    _hoverDelay.Dispose();
                    if (_img != null) { _img.Dispose(); _img = null; }
                }
                base.Dispose(disposing);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(WStyle.SoftLine, 1f))
                using (var path = WStyle.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Sf(14))) g.DrawPath(pen, path);
                if (_text != null)
                {
                    int tpad = Theme.S(14);
                    int x = tpad, y = tpad, ch = Theme.S(22);
                    if (_clip != null)
                    {
                        // ficha do tipo e, ao lado, programa · quando
                        string type = WStyle.Nice(_clip.Type.Label);
                        var tf = WStyle.Font(11.5f, true);
                        int tw = TextRenderer.MeasureText(g, type, tf, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(18);
                        var chip = new RectangleF(x, y, tw, ch);
                        Color c = _clip.Type.Filter == "texto" ? Theme.SubText : _clip.Type.Color;
                        using (var path = WStyle.Round(chip, ch / 2f))
                        using (var b = new SolidBrush(Color.FromArgb(Theme.IsDark ? 41 : 30, c))) g.FillPath(b, path);
                        TextRenderer.DrawText(g, type, tf, Rectangle.Round(chip), Theme.IsDark ? Theme.Blend(c, Color.White, 0.45f) : Theme.Blend(c, Color.Black, 0.3f),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        string meta = (string.IsNullOrEmpty(_clip.Source) ? "" : _clip.Source + " · ") + WStyle.ShortAgo(_clip.Time);
                        Theme.Text1(g, meta, WStyle.Font(11.5f, false), Theme.SubText, new Rectangle(x + tw + Theme.S(8), y, Math.Max(1, Width - tpad - x - tw - Theme.S(8)), ch));
                    }
                    y += ChipsH;
                    var tbox = new Rectangle(tpad, y, Width - tpad * 2, Height - y - tpad - HintH);
                    using (var path = WStyle.Round(new RectangleF(tbox.X + 0.5f, tbox.Y + 0.5f, tbox.Width - 1, tbox.Height - 1), Theme.Sf(10)))
                    {
                        using (var b = new SolidBrush(Theme.IsDark ? Theme.Blend(Theme.Surface, Color.Black, 0.45f) : Theme.Blend(Theme.Surface, Theme.Bg, 0.6f))) g.FillPath(b, path);
                        using (var pen = new Pen(WStyle.Hairline, 1f)) g.DrawPath(pen, path);
                    }
                    TextRenderer.DrawText(g, _text, BodyFont, Rectangle.Inflate(tbox, -Theme.S(12), -Theme.S(12)), Theme.Blend(Theme.Text, Theme.SubText, 0.12f), BodyFlags);
                    Theme.Text1(g, I18n.T("Enter cola · botão direito: Colar como…"), WStyle.Font(11.5f, false), Theme.SubText,
                        new Rectangle(tpad, Height - tpad - Theme.S(16), Width - tpad * 2, Theme.S(16)));
                    return;
                }
                if (_img == null) return;
                int pad = Theme.S(12);
                var box = new Rectangle(pad, pad, Width - pad * 2, _img.Height);
                g.DrawImageUnscaled(_img, box.X + (box.Width - _img.Width) / 2, box.Y);
                int divider = box.Bottom + Theme.S(6);
                g.DrawLine(Theme.PenOf(Theme.Border), pad, divider, Width - pad, divider);
                TextRenderer.DrawText(g, _caption, Theme.Small, new Rectangle(pad, Height - pad - Theme.S(20), Width - pad * 2, Theme.S(20)), Theme.SubText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
        }
    }
}
