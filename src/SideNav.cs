using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Largura única da lateral: a mesma no Histórico, Modelos, Emojis, Símbolos e nas Configurações.
    /// Segue só o idioma e a escala (cabe o nome mais longo das duas laterais) e não é arrastável.
    /// </summary>
    internal static class SidebarLock
    {
        static string _key;
        static int _width;

        public static string[] SettingsItems()
        {
            return new[] { I18n.T("Geral"), I18n.T("Aparência"), I18n.T("Menu rápido"), I18n.T("Histórico e privacidade"), I18n.T("Modelos e pastas"), I18n.T("Captura de tela"), I18n.T("Sobre") };
        }

        public static string[] SettingsGroups()
        {
            return new[] { I18n.T("PRINCIPAL"), I18n.T("PRINCIPAL"), I18n.T("PRINCIPAL"), I18n.T("RECURSOS"), I18n.T("RECURSOS"), I18n.T("RECURSOS"), I18n.T("SISTEMA") };
        }

        public static string[] MainItems()
        {
            return new[] { I18n.T("Histórico"), I18n.T("Modelos"), I18n.T("Emojis"), I18n.T("Símbolos") };
        }

        /// <summary>Largura interna da lateral (sem o cartão em volta).</summary>
        public static int Width
        {
            get
            {
                string key = I18n.ActiveLang + "|" + Theme.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + Theme.Ui.SizeInPoints.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (key == _key) return _width;
                int need = Theme.S(226);
                using (var settings = new SideNav { ShowToggle = false, VersionBadge = Updater.CurrentVersionText, Items = SettingsItems(), Groups = SettingsGroups() })
                    need = Math.Max(need, settings.FitWidth);
                using (var main = new SideNav { ShowBrand = false, ShowToggle = false, Items = MainItems() })
                    need = Math.Max(need, main.FitWidth);
                foreach (var s in MainItems())
                    need = Math.Max(need, TextRenderer.MeasureText(s, Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(66));
                foreach (var s in new[] { I18n.T("Captura de tela"), I18n.T("Configurações") })
                    need = Math.Max(need, TextRenderer.MeasureText(s, Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(84));
                _key = key;
                _width = need;
                return need;
            }
        }
    }

    /// <summary>Menu lateral das configurações (estilo Fluent Agrupado).</summary>
    internal class SideNav : PaintedControl, IMessageFilter
    {
        public bool ShowBrand = true;
        public bool CompactIcons;
        public bool CanToggle = true;
        /// <summary>Mostra o botão de recolher/expandir. Desligado: a barra fica sempre com os nomes.</summary>
        public bool ShowToggle = true;
        public event Action ToggleRequested;

        /// <summary>Largura mínima para os nomes caberem inteiros no idioma atual (marca, grupos e itens).</summary>
        public int FitWidth
        {
            get
            {
                int need = Theme.S(150);
                foreach (var s in Items ?? new string[0])
                    need = Math.Max(need, TextRenderer.MeasureText(s ?? "", Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Theme.S(86));
                foreach (var s in Groups ?? new string[0])
                    need = Math.Max(need, TextRenderer.MeasureText(s ?? "", Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(40));
                if (ShowBrand)
                {
                    int brand = Theme.S(46) + TextRenderer.MeasureText("Clipora", Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(20);
                    if (!string.IsNullOrEmpty(VersionBadge))
                        brand += TextRenderer.MeasureText(VersionBadge, Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(30) + (ShowToggle ? Theme.S(40) : 0);
                    need = Math.Max(need, brand);
                }
                return need;
            }
        }
        int _scroll;
        int NavigationTop { get { return Theme.S(ShowBrand ? 60 : ShowToggle ? 40 : 10); } }
        Rectangle ToggleBounds
        {
            get
            {
                int size = Theme.S(26);
                return new Rectangle(CompactIcons ? (Width - size) / 2 : Width - size - Theme.S(8), Theme.S(8), size, size);
            }
        }
        int RowPitch
        {
            get
            {
                if (ShowToggle || Groups.Length == 0 || Items.Length == 0) return Theme.S(36);
                int headings = 0;
                for (int i = 0; i < Items.Length; i++)
                    if (StartsGroup(i)) headings += Theme.S(i == 0 ? 20 : 30);
                return Math.Max(Theme.S(38), Math.Min(Theme.S(54), (ViewHeight - headings) / Items.Length));
            }
        }
        int ContentHeight
        {
            get
            {
                int group;
                return Items.Length == 0 ? 0 : ItemTop(Items.Length - 1, out group) - NavigationTop + RowPitch;
            }
        }
        /// <summary>Altura que mostra todos os itens sem rolar (o espaço abaixo pode ser usado por outro controle).</summary>
        public int PreferredItemsHeight { get { return NavigationTop + ContentHeight + Theme.S(4); } }
        int ViewHeight { get { return Math.Max(0, Height - NavigationTop); } }
        int ScrollLimit { get { return Math.Max(0, ContentHeight - ViewHeight); } }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            SetScroll(_scroll - e.Delta * Theme.S(76) / 120);
        }

        void SetScroll(int offset)
        {
            _scroll = Math.Max(0, Math.Min(ScrollLimit, offset));
            _hover = -1;
            _tip.SetToolTip(this, "");
            Invalidate();
        }
        public string VersionBadge = "";
        public string[] Items = new string[0];
        public string[] Glyphs = new string[0];
        public string[] Groups = new string[0];
        int _sel, _hover = -1;
        readonly ToolTip _tip = new ToolTip();
        public event Action<int> Changed, Activated;
        public int ExpandableRow = -1;
        public bool Expanded = false; // grupo expansível do cabeçalho; hoje sempre recolhido
        int _keyboardRow = -1;
        public SideNav()
        {
            Cursor = Cursors.Hand;
            Tag = "surface";
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = I18n.T("Navegação");
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End ||
                key == Keys.Enter || key == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && ShowToggle && CanToggle && ToggleRequested != null)
            {
                ToggleRequested();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (Items.Length == 0) return;
            if (Activated != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                Activated(_keyboardRow >= 0 && _keyboardRow < Items.Length ? _keyboardRow : Selected);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            int current = Activated != null && _keyboardRow >= 0 && _keyboardRow < Items.Length ? _keyboardRow : Selected;
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Items.Length - 1 :
                e.KeyCode == Keys.Up ? Math.Max(0, current - 1) :
                e.KeyCode == Keys.Down ? Math.Min(Items.Length - 1, current + 1) : -1;
            if (next < 0) return;
            if (Activated == null) Selected = next;
            else { _keyboardRow = next; Invalidate(); }
            var slot = Slot(next);
            if (slot.Top < NavigationTop) SetScroll(_scroll + slot.Top - NavigationTop);
            else if (slot.Bottom > Height) SetScroll(_scroll + slot.Bottom - Height);
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Application.AddMessageFilter(this);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Application.RemoveMessageFilter(this);
            base.OnHandleDestroyed(e);
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg != 0x020A || !Visible || !IsHandleCreated || ScrollLimit == 0 ||
                FindForm() != Form.ActiveForm || !ClientRectangle.Contains(PointToClient(Cursor.Position))) return false;
            int delta = unchecked((short)(message.WParam.ToInt64() >> 16));
            SetScroll(_scroll - delta * Theme.S(76) / 120);
            return true;
        }

        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
        public int Selected { get { return _sel; } set { if (value != _sel) { _sel = value; Invalidate(); if (Changed != null) Changed(value); } } }
        bool StartsGroup(int i)
        {
            if (CompactIcons || Groups == null || i < 0 || i >= Groups.Length) return false;
            var g = Groups[i];
            if (string.IsNullOrEmpty(g)) return false;
            return i == 0 || !string.Equals(g, Groups[i - 1], StringComparison.Ordinal);
        }
        int ItemTop(int index, out int groupTop)
        {
            int y = NavigationTop;
            groupTop = -1;
            for (int k = 0; k <= index; k++)
            {
                if (StartsGroup(k))
                {
                    if (k > 0) y += Theme.S(10);
                    groupTop = y;
                    y += Theme.S(20);
                }
                else if (k == index)
                {
                    groupTop = -1;
                }
                if (k == ExpandableRow && !CompactIcons) y += Theme.S(8);
                if (k < index) y += k >= ExpandableRow && ExpandableRow >= 0 && !CompactIcons ? Theme.S(36) : RowPitch;
            }
            return y;
        }
        Rectangle Slot(int i)
        {
            int gt;
            int pad = CompactIcons ? Theme.S(8) : Theme.S(10);
            bool settings = ExpandableRow >= 0 && i >= ExpandableRow && !CompactIcons;
            if (settings && i > ExpandableRow) pad += Theme.S(4);
            return new Rectangle(pad, ItemTop(i, out gt) - _scroll, Math.Max(Theme.S(24), Width - pad * 2), Math.Min(Theme.S(39), RowPitch - Theme.S(4)));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            if (e.Y >= NavigationTop)
                for (int i = 0; i < Items.Length; i++) if (Slot(i).Contains(e.Location)) { h = i; break; }
            if (ShowToggle && ToggleBounds.Contains(e.Location)) h = -2;
            if (h != _hover)
            {
                _hover = h;
                Invalidate();
                _tip.SetToolTip(this, h >= 0 ? Items[h] : h == -2 ? I18n.T(!CanToggle ? "Aumente a largura da janela para expandir" : CompactIcons ? "Expandir barra lateral" : "Recolher barra lateral") : "");
            }
        }
        protected override void OnMouseLeave(EventArgs e) { if (_hover != -1) { _hover = -1; _tip.SetToolTip(this, ""); Invalidate(); } }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (ShowToggle && ToggleBounds.Contains(e.Location))
            {
                if (CanToggle && ToggleRequested != null) ToggleRequested();
                return;
            }
            if (e.Y >= NavigationTop)
                for (int i = 0; i < Items.Length; i++)
                    if (Slot(i).Contains(e.Location)) { if (Activated == null) Selected = i; else { _keyboardRow = i; Activated(i); } break; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Surface);
            Theme.DrawDesktopTint(g, ClientRectangle, 90f);
            Theme.Smooth(g);
            var host = Parent as EdgePanel;
            if (ExpandableRow < 0 && (!Theme.Glass || host == null || !host.UseBackdrop)) g.DrawLine(Theme.PenOf(Theme.Border), Width - 1, 0, Width - 1, Height);
            if (ShowBrand)
            {
                int sz = Theme.S(22);
                if (CompactIcons)
                {
                    using (var ic = Theme.AppBitmap(sz)) g.DrawImage(ic, (Width - sz) / 2, Theme.S(35));
                }
                else
                {
                    using (var ic = Theme.AppBitmap(sz)) g.DrawImage(ic, Theme.S(16), Theme.S(17));
                    int badgeReserve = 0;
                    if (!string.IsNullOrEmpty(VersionBadge) && Width >= Theme.S(ShowToggle ? 214 : 170))
                    {
                        var bsz = TextRenderer.MeasureText(VersionBadge, Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding);
                        int bw = Math.Max(Theme.S(28), bsz.Width + Theme.S(12));
                        int bh = Theme.S(18);
                        var pill = new Rectangle(Width - Theme.S(ShowToggle ? 40 : 14) - bw, Theme.S(19), bw, bh);
                        Theme.FillRound(g, Theme.Surface2, pill, bh / 2f);
                        TextRenderer.DrawText(g, VersionBadge, Theme.BadgeFont, pill, Theme.SubText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        badgeReserve = bw + Theme.S(18);
                    }
                    Theme.Text1(g, "Clipora", Theme.UiBold, Theme.Text,
                        new Rectangle(Theme.S(46), Theme.S(14), Math.Max(1, Width - Theme.S(76) - badgeReserve), Theme.S(28)));
                }
            }
            if (ShowToggle)
            {
                if (_hover == -2 && CanToggle) Theme.FillRound(g, Theme.Hover, ToggleBounds, Theme.Sf(7));
                if (Focused && ShowFocusCues && CanToggle) Theme.DrawRound(g, Theme.Accent, ToggleBounds, Theme.Sf(7));
                Theme.Glyph(g, CompactIcons ? "" : "", ToggleBounds,
                    CanToggle ? Theme.SubText : Theme.Disabled);
            }
            _scroll = Math.Min(_scroll, ScrollLimit);
            var state = g.Save();
            g.SetClip(new Rectangle(0, NavigationTop, Width, ViewHeight), System.Drawing.Drawing2D.CombineMode.Intersect);
            if (Expanded && !CompactIcons && ExpandableRow >= 0 && Items.Length > ExpandableRow + 1)
            {
                var first = Slot(ExpandableRow + 1);
                var last = Slot(Items.Length - 1);
                var group = Rectangle.Inflate(Rectangle.Union(first, last), Theme.S(3), Theme.S(2));
                Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 32 : 56, Theme.Surface2), group, Theme.Sf(10));
            }
            for (int i = 0; i < Items.Length; i++)
            {
                int gt;
                ItemTop(i, out gt);

                if (gt >= 0)
                {
                    var gr = new Rectangle(Theme.S(18), gt - _scroll, Math.Max(1, Width - Theme.S(32)), Theme.S(20));
                    TextRenderer.DrawText(g, Groups[i], Theme.BadgeFont, gr, Theme.Faint,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                var r = Slot(i);
                bool sel = i == _sel, hov = i == _hover || (Focused && Activated != null && i == _keyboardRow);
                bool settingsHeader = i == ExpandableRow;
                bool nested = ExpandableRow >= 0 && i > ExpandableRow;
                if (settingsHeader && Expanded && !CompactIcons)
                    Theme.FillRound(g, hov ? Theme.Hover : Theme.Surface2, r, Theme.Sf(9));
                else if (nested && !CompactIcons)
                {
                    if (sel)
                    {
                        Theme.FillRound(g, Theme.Selected, r, Theme.Sf(8));
                        var accent = new RectangleF(r.Left + Theme.S(4), r.Top + Theme.S(8), Theme.Sf(2), r.Height - Theme.S(16));
                        Theme.FillRound(g, Theme.Accent, accent, Theme.Sf(1));
                    }
                    else if (hov) Theme.FillRound(g, Theme.Hover, r, Theme.Sf(8));
                }
                else Theme.DrawNavigationSelection(g, r, sel, hov);
                var fg = sel ? Theme.AccentText : (hov || settingsHeader) ? Theme.Text : Theme.SubText;
                int size = Theme.S(ExpandableRow >= 0 ? 28 : 18);
                int iconX = CompactIcons ? r.Left + (r.Width - size) / 2 : r.Left + Theme.S(nested ? 15 : 10);
                if (i == ExpandableRow && !CompactIcons)
                {
                    Theme.Glyph(g, Expanded ? "\uE70D" : "\uE76C",
                        new Rectangle(r.Right - Theme.S(25), r.Top, Theme.S(20), r.Height), sel ? Theme.AccentText : Theme.SubText, Theme.IconSmall);
                }
                if (i < Glyphs.Length)
                {
                    var icon = new Rectangle(iconX, r.Top + (r.Height - size) / 2, size, size);
                    if (ExpandableRow >= 0 && !CompactIcons)
                    {
                        bool active = sel || (settingsHeader && Expanded);
                        Color tint, ink;
                        Theme.NavigationIconColors(Glyphs[i], active, hov, out tint, out ink);
                        Theme.FillAndDrawRound(g, tint, Theme.Blend(tint, ink, active ? 0.34f : 0.19f), icon, Theme.Sf(8));
                        Theme.Glyph(g, Glyphs[i], Rectangle.Inflate(icon, -Theme.S(4), -Theme.S(4)), ink);
                    }
                    else Theme.Glyph(g, Glyphs[i], icon, fg);
                }
                if (!CompactIcons)
                {
                    int textX = iconX + size + Theme.S(ExpandableRow >= 0 ? 6 : 12);
                    var textBounds = new Rectangle(textX, r.Y, Math.Max(1, r.Right - textX - Theme.S(i == ExpandableRow ? 28 : 8)), r.Height);
                    TextRenderer.DrawText(g, Items[i], sel || (settingsHeader && Expanded) ? Theme.UiBold : Theme.Ui, textBounds, fg,
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            }
            if (ScrollLimit > 0 && ViewHeight > 0)
            {
                g.TranslateTransform(0, NavigationTop);
                Theme.Scrollbar(g, new Size(Width - Theme.S(3), ViewHeight), ContentHeight, _scroll);
            }
            g.Restore(state);
        }
    }
}
