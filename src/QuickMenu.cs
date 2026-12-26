using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Menu compacto do atalho (Alt+C), no estilo do CLCL: histórico numerado, Modelos em pastas,
    /// Emojis e Símbolos em submenus, e o tamanho ajustável (Pequeno…Extra grande, largura e quantidade de itens).
    /// </summary>
    internal partial class QuickMenu : IDisposable
    {
        readonly Store _store;
        public Action<ClipItem> PickClip, TogglePinClip, DeleteClip, SaveAsTemplate, ToggleRevealClip, EditClip;
        public Action<string> PickText, PickEmojiText;
        public Action<string, int> PickTemplateText;
        public Func<string> ClipboardText;
        public Action OpenFull, OpenSettings, StartCapture, SettingsChanged, ClearHistory;

        MenuHost _host;
        DarkMenu _menu;
        TextBox _search;
        PreviewTip _tip;
        Font _font, _small;
        Point _at;
        Action _pending;
        bool _reopening;
        DarkMenu _pasteMenu;
        readonly List<Image> _owned = new List<Image>();

        public QuickMenu(Store store)
        {
            _store = store;
            Theme.Changed += ClearGlyphCache;
        }

        public bool IsOpen { get { return (_menu != null && _menu.Visible) || (_pasteMenu != null && _pasteMenu.Visible); } }

        // ---------- tamanho (em pixels) ----------
        public static int DefaultFontPx { get { return Theme.S(15); } }
        public static int DefaultWidthPx { get { return Theme.S(460); } }
        public static int DefaultHeightPx { get { return 0; } } // 0 = sem limite (só a quantidade de itens manda)
        public static int FontPxOf(Settings s) { return s.MenuFontPx > 0 ? Math.Max(9, Math.Min(64, s.MenuFontPx)) : DefaultFontPx; }
        public static int WidthPxOf(Settings s) { return s.MenuWidthPx > 0 ? Math.Max(200, Math.Min(4000, s.MenuWidthPx)) : DefaultWidthPx; }
        public static int HeightPxOf(Settings s) { return s.MenuHeightPx > 0 ? Math.Max(200, Math.Min(4000, s.MenuHeightPx)) : 0; }
        public static int ItemsOf(Settings s) { return Math.Max(1, Math.Min(50, s.MenuItems)); }
        public static int VisibleOf(Settings s) { return s.MenuVisibleItems >= 20 ? 20 : 10; }

        int FontPx
        {
            get
            {
                if (_store.Settings.MenuFontPx > 0) return FontPxOf(_store.Settings);
                var screen = Screen.FromPoint(_at);
                float dpi = Native.ScaleAt(_at);
                float logicalHeight = screen.Bounds.Height / Math.Max(1f, dpi);
                float proportion = Math.Max(0.98f, Math.Min(1.10f, logicalHeight / 1080f));
                return (int)Math.Round(15 * dpi * proportion * Theme.FontScale);
            }
        }
        int MenuW
        {
            get
            {
                int w = Math.Max(Theme.S(204), WidthPxOf(_store.Settings));
                try
                {
                    var wa = Screen.FromPoint(_at).WorkingArea;
                    int cap = Math.Max(Theme.S(260), (int)(wa.Width * 0.44));
                    if (_store.Settings.MenuWidthPx <= 0) w = Math.Min(w, cap);
                    else w = Math.Min(w, wa.Width - Theme.S(24));
                }
                catch { }
                return w;
            }
        }
        int MenuH
        {
            get
            {
                int h = HeightPxOf(_store.Settings), wa = 4000;
                try { wa = Screen.FromPoint(_at).WorkingArea.Height - Theme.S(8); } catch { }
                return h > 0 ? Math.Min(h, wa) : wa;
            }
        }
        float Sc { get { return FontPx / Math.Max(1f, Theme.Ui.Size); } }
        int _shrink;
        int TextWidth { get { return Math.Max(Px(60), MenuW - Px(18) - Px(78) - _shrink); } }
        int Px(float v) { return Theme.S((int)Math.Round(v * Sc)); }
        int _count = 30;
        readonly Dictionary<Tuple<string, Color>, Image> _glyphs = new Dictionary<Tuple<string, Color>, Image>();
        int _glyphCacheKey;

        void EnsureGlyphCache()
        {
            int key = Theme.Bg.ToArgb() ^ (Theme.Accent.ToArgb() * 31) ^ (FontPx * 17) ^ (Theme.IsDark ? 1 : 0);
            if (key == _glyphCacheKey) return;
            foreach (var im in _glyphs.Values) im.Dispose();
            _glyphs.Clear();
            _glyphCacheKey = key;
        }

        public void Close()
        {
            CloseMenuTree(_pasteMenu);
            CloseMenuTree(_menu);
        }

        static void CloseMenuTree(ToolStripDropDown menu)
        {
            if (menu == null || menu.IsDisposed) return;
            foreach (var item in menu.Items.OfType<ToolStripDropDownItem>().Where(i => i.HasDropDownItems).ToArray())
                if (item.DropDown.Visible) CloseMenuTree(item.DropDown);
            if (menu.Visible) menu.Close(ToolStripDropDownCloseReason.CloseCalled);
        }

        public void Show(Point at, bool centered = false)
        {
            ShowAt(at, centered);
        }

        bool _centered;

        void ShowAt(Point at, bool centered)
        {
            _at = at;
            _centered = centered;
            if (_host == null) _host = new MenuHost();
            if (_tip == null) _tip = new PreviewTip();
            Build();
            Native.MaskMenuKey();
            var wa = Screen.FromPoint(at).WorkingArea;
            _host.Location = new Point(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2);
            if (!_host.Visible) _host.Show();
            Native.ForceForeground(_host.Handle);
            _menu.Show(_host, Point.Empty, ToolStripDropDownDirection.BelowRight);
            if (_menu.Visible)
            {
                PositionMenu(wa);
                _search.Focus();
            }
        }

        void PositionMenu(Rectangle area)
        {
            Point location = _centered
                ? new Point(area.Left + (area.Width - _menu.Width) / 2, area.Top + (area.Height - _menu.Height) / 2)
                : _at;
            var position = FitPosition(location, _menu.Size, area);
            if (_menu.Location != position)
            {
                _menu.Location = position;
                _menu.RefreshGlass();
            }
        }

        /// <summary>Lado e largura de um submenu para não cobrir o menu nem passar para outro monitor.
        /// Prefere a direita, encolhendo até <paramref name="min"/>; senão usa a esquerda (ou o lado maior).</summary>
        internal static int PlaceSubmenu(Rectangle menu, Rectangle area, int wanted, int min, out bool openRight)
        {
            int right = area.Right - menu.Right, left = menu.Left - area.Left;
            openRight = wanted <= right || right >= min || (wanted > left && right >= left);
            // Sem espaço útil em nenhum lado, cobrir o menu é melhor que um submenu espremido.
            return Math.Max(Math.Min(wanted, min * 2 / 3), Math.Min(wanted, openRight ? right : left));
        }

        static Point FitPosition(Point point, Size size, Rectangle area)
        {
            return new Point(Math.Max(area.Left, Math.Min(point.X, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(point.Y, area.Bottom - size.Height)));
        }

        void Build()
        {
            if (_panelHost != null && _panelHost.Owner != null) _panelHost.Owner.Items.Remove(_panelHost);
            if (_menu != null) { var old = _menu; _menu = null; old.Dispose(); }
            foreach (var im in _owned) im.Dispose();
            _owned.Clear();
            EnsureGlyphCache();
            if (_font != null) _font.Dispose();
            if (_small != null) _small.Dispose();
            _font = new Font(Theme.Ui.FontFamily, FontPx, FontStyle.Regular, GraphicsUnit.Pixel);
            _small = new Font(Theme.Ui.FontFamily, Theme.Small.Size * Sc, FontStyle.Regular, GraphicsUnit.Pixel);

            _historyDirty = false;
            _lastClips = null;
            _lastTemplates = null;
            _menu = NewMenu();
            _menu.AllowResize = true;
            _menu.RowWidth = Math.Max(Theme.S(180), MenuW - Theme.S(8));
            _menu.MoveFinished += position =>
            {
                _menu.RefreshGlass();
                _store.Settings.MenuPosition = position;
                _at = position;
                _centered = false;
                if (SettingsChanged != null) SettingsChanged();
            };
            var footer = CreateFooter(_store.Settings);
            _menu.Padding = new Padding(Theme.S(4), Theme.S(4), Theme.S(4), Theme.S(8));
            _menu.SetFooter(footer);
            _menu.DragEnded += QueueHistoryRefresh;
            _menu.ResizeFinished += size =>
            {
                var settings = _store.Settings;
                settings.MenuWidthPx = size.Width;
                settings.MenuHeightPx = size.Height;
                if (SettingsChanged != null) SettingsChanged();
                var anchor = _at;
                string query = _search.Text;
                _host.BeginInvoke((Action)(() =>
                {
                    _reopening = true;
                    try { Close(); ShowAt(anchor, _centered); _search.Text = query; }
                    finally { _reopening = false; }
                }));
            };
            Guard(_menu);
            _menu.Closed += (s, e) =>
            {
                _tip.Hide();
                if (_reopening) return;
                _host.BeginInvoke((Action)(() =>
                {
                    if (_menu != null && _menu.Visible) return;
                    var act = _pending; _pending = null;
                    StopClickWatch();
                    _host.Hide();
                    if (act != null) act();
                }));
            };
            _menu.LetterTyped += c =>
            {
                if (_search == null) return;
                _search.Focus();
                _search.Text += c;
                _search.SelectionStart = _search.Text.Length;
            };
            _menu.Shortcut += OpenShortcut;

            var search = new SearchBox(true) { Placeholder = I18n.T("Buscar no histórico, emojis e símbolos…"), SuppressNativeCue = true };
            _search = search.Box;
            _search.Font = _font;
            _search.AccessibleName = search.Placeholder;
            search.Size = new Size(Math.Max(Px(80), MenuW - Px(43)), Math.Max(Theme.S(SearchBox.PanelHeight), _search.PreferredHeight + Theme.S(8)));
            var hint = new ClickThroughLabel { Text = search.Placeholder, AutoSize = false, AutoEllipsis = true, Font = _font, ForeColor = Theme.SubText,
                BackColor = _search.BackColor, TextAlign = ContentAlignment.MiddleLeft };
            // a dica nativa é cinza demais no tema escuro: este rótulo a substitui, 2 px adiante para o cursor aparecer
            // usa também a margem da direita do campo, para o texto caber
            Action syncHint = () => hint.Bounds = new Rectangle(_search.Left + 2, _search.Top, Math.Max(1, search.Width - _search.Left - Theme.S(6)), _search.Height);
            syncHint();
            search.Resize += (sender, e) => syncHint();
            _search.SizeChanged += (sender, e) => syncHint();
            _search.LocationChanged += (sender, e) => syncHint();
            search.Controls.Add(hint);
            hint.BringToFront();
            search.Box.TextChanged += (sender, e) => hint.Visible = search.Box.TextLength == 0;
            // IME (chinês, japonês): o texto em composição não conta em TextLength e ficaria atrás da dica
            _search.KeyDown += (sender, e) => { if (e.KeyCode == Keys.ProcessKey) hint.Visible = false; };
            _search.TextChanged += (s, e) => BuildBody();
            _search.KeyDown += (s, e) =>
            {
                if (e.Control && !e.Alt && (e.KeyCode == Keys.M || e.KeyCode == Keys.E || e.KeyCode == Keys.S))
                {
                    e.SuppressKeyPress = true;
                    OpenShortcut(e.KeyCode);
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    // Enter segue a ordem visível: histórico, emoji, modelo
                    var first = _menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Enabled && (x.Tag is ClipItem || x.Tag is EmojiEntry || x.Tag is Template));
                    if (first != null) first.PerformClick();
                }
                else if (e.KeyCode == Keys.Down)
                {
                    e.SuppressKeyPress = true;
                    var first = _menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Enabled);
                    if (first != null) { _menu.Focus(); first.Select(); }
                }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _menu.EscPressed = true; Close(); }
            };
            var searchWrap = new EdgePanel { BackColor = Theme.Surface, UseBackdrop = Theme.Glass, Size = new Size(Math.Max(Px(80), MenuW - Px(36)), search.Height + Theme.S(4)) };
            searchWrap.Controls.Add(search);
            var searchHost = new ToolStripControlHost(searchWrap) { AutoSize = false, Size = searchWrap.Size,
                Margin = new Padding(0, Theme.S(4), 0, Theme.S(4)), Padding = Padding.Empty };
            _menu.Items.Add(searchHost);
            _menu.SetSearch(searchWrap, search);

            FitBody();
        }

        void FitBody()
        {
            // quantos itens cabem na altura escolhida
            _count = Math.Max(1, Math.Min(ItemsOf(_store.Settings), Math.Max(1, _store.History.Count)));
            _shrink = 0;
            BuildBody();
            // largura mínima = a escolhida; nunca corta as setas dos submenus
            int screenHeight = Screen.FromPoint(_at).WorkingArea.Height - Theme.S(8);
            int preferredHeight = _menu.GetPreferredSize(Size.Empty).Height;
            int H = Math.Min(screenHeight, Math.Max(MenuH, preferredHeight));
            _menu.MinimumSize = new Size(MenuW, 0);
            _menu.MaximumSize = new Size(0, H);
        }

        bool _historyDirty;
        bool _refreshQueued;

        public void RefreshHistory()
        {
            if (_menu == null || !_menu.Visible) return;
            _historyDirty = true;
            QueueHistoryRefresh();
        }

        void QueueHistoryRefresh()
        {
            if (_refreshQueued || !_historyDirty || _menu == null || !_menu.Visible) return;
            _refreshQueued = true;
            _host.BeginInvoke((Action)(() =>
            {
                _refreshQueued = false;
                if (!_historyDirty || _menu == null || !_menu.Visible || _menu.Dragging ||
                    _menu.Items.OfType<ToolStripDropDownItem>().Any(item => item.HasDropDownItems && item.DropDown.Visible)) return;
                _historyDirty = false;
                UpdateClearButton();
                FitBody();
                var wa = Screen.FromPoint(_at).WorkingArea;
                PositionMenu(wa);
            }));
        }

        void OpenShortcut(Keys k)
        {
            string name = k == Keys.M ? "Modelos" : "Emojis";
            if (k == Keys.E) _emojiFilter = 1; else if (k == Keys.S) _emojiFilter = 2;
            if (_panel != null) _panel.SetFilter(_emojiFilter);
            var it = _menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(x => (x.Tag as string) == name);
            if (it != null) { _menu.Focus(); it.Select(); it.ShowDropDown(); }
        }

        int RowHeight { get { return Math.Max(Theme.S(36), Math.Max(_font.Height, Px(18)) + Theme.S(12)); } }

        /// <summary>Rótulo que deixa o mouse passar para o campo embaixo (cursor de texto e menu de colar).</summary>
        sealed class ClickThroughLabel : Label
        {
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; } // WM_NCHITTEST → HTTRANSPARENT
                base.WndProc(ref m);
            }
        }

        sealed class MenuRow : ToolStripMenuItem
        {
            readonly int _rowHeight;
            public int MaxWidth;
            public string ClipKey;
            private string _clipLabel;
            public string ClipLabel
            {
                get
                {
                    var item = Tag as ClipItem;
                    return item != null && item.Sensitive ? QuickLabel(item.Preview) : _clipLabel;
                }
                set { _clipLabel = value; }
            }
            public ClipType ClipType;
            public bool ClipPinned, IsDanger;
            /// <summary>Número discreto à direita (ex.: quantos itens a mais no histórico).</summary>
            public string Badge;
            public Color ClipColor { get; set; }
            public bool PointerOver { get; private set; }

            public void SetPointerOver(bool value)
            {
                if (PointerOver == value) return;
                PointerOver = value;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                SetPointerOver(true);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                SetPointerOver(false);
            }
            public MenuRow(int rowHeight, string text, Image image = null) : base(text, image)
            {
                _rowHeight = rowHeight;
            }

            public override Size GetPreferredSize(Size constrainingSize)
            {
                var dm = Owner as DarkMenu;
                if (dm != null && dm.AllowResize && dm.RowWidth > 0)
                    return new Size(dm.RowWidth, _rowHeight);
                var preferred = base.GetPreferredSize(constrainingSize);
                if (!string.IsNullOrEmpty(Badge))
                    preferred.Width += Theme.S(Badge.Length * 7 + 20);
                int pw = MaxWidth > 0 ? Math.Min(preferred.Width, MaxWidth) : preferred.Width;
                return new Size(pw, _rowHeight);
            }
        }

        DarkMenu NewMenu()
        {
            var m = new DarkMenu { Renderer = new MenuRenderer(), Font = _font, ShowItemToolTips = true, ShowImageMargin = true,
                BackColor = Theme.Surface, ForeColor = Theme.Text,
                ImageScalingSize = new Size(Px(18), Px(18)), Padding = new Padding(Px(4)), DropShadowEnabled = true };
            return m;
        }

        // ---------- corpo (muda com o filtro) ----------
        List<ClipItem> _lastClips;
        List<Template> _lastTemplates;
        string _lastQuery;

        void BuildBody()
        {
            var s = _store.Settings;
            int n = _count;
            var allHistory = new List<ClipItem>(_store.History.Count);
            for (int i = 0; i < _store.History.Count; i++) { var h = _store.History[i]; if (h.Pinned && !h.IsEmojiOrSymbol) allHistory.Add(h); }
            for (int i = 0; i < _store.History.Count; i++) { var h = _store.History[i]; if (!h.Pinned && !h.IsEmojiOrSymbol) allHistory.Add(h); }
            var history = allHistory.Count <= n ? allHistory : allHistory.GetRange(0, n);
            string q = (_search.Text ?? "").Trim();

            List<ClipItem> clips = null;
            List<Template> tps = null;
            if (q.Length > 0 && !q.StartsWith(":"))
            {
                var words = EmojiData.Normalize(q).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                clips = allHistory.Where(h => !h.Sensitive && words.All(w => h.SearchText.Contains(w)))
                    .Take(Math.Max(n, 15)).ToList();
                tps = _store.Templates.Where(t => words.All(w => t.SearchText.Contains(w))).Take(8).ToList();
                if (_lastClips != null && _lastQuery == q && clips.SequenceEqual(_lastClips) && tps.SequenceEqual(_lastTemplates)) return;
            }
            _lastClips = clips;
            _lastTemplates = tps;
            _lastQuery = q;
            _menu.SuspendLayout();
            if (_tip != null) _tip.Hide();
            _menu.DetachFooter();
            while (_menu.Items.Count > 1) { var it = _menu.Items[1]; _menu.Items.RemoveAt(1); it.Dispose(); }
            foreach (var image in _owned) image.Dispose();
            _owned.Clear();
            EnsureGlyphCache();
            if (q.StartsWith(":"))
            {
                var term = q.Substring(1).Trim();
                if (term.Length == 0) { _menu.Items.Add(new MenuRow(RowHeight, I18n.T("Digite o nome do emoji ou símbolo depois dos dois-pontos")) { Enabled = false }); _menu.AttachFooter(); _menu.ResumeLayout(); return; }
                EmojiData.Load(); EmojiData.Touch();
                var hits = EmojiData.Search(term, s.SkinTone).Take(Math.Max(5, n)).ToList();
                hits.AddRange(SymbolData.Search(term).Where(x => x.Char.Length <= 2).Take(6));
                if (hits.Count == 0) _menu.Items.Add(new MenuRow(RowHeight, I18n.T("Nada encontrado")) { Enabled = false });
                foreach (var e in hits)
                {
                    var em = e;
                    var mi = new MenuRow(RowHeight, Fit(EmojiData.DisplayName(em).Replace("&", "&&"), TextWidth), EmojiIcon(em)) { Tag = em, ImageScaling = ToolStripItemImageScaling.None };
                            mi.Click += (o, a) =>
                    {
                        var st = _store.Settings;
                        if (em.IsText) st.RecentSymbols = PushRecent(st.RecentSymbols, em.Char, '\u001F', 30);
                        else st.RecentEmojis = PushRecent(st.RecentEmojis, em.Char, '|', 36);
                        if (SettingsChanged != null) SettingsChanged();
                        Pick(() => { if (PickText != null) PickText(em.Char); });
                    };
                    _menu.Items.Add(mi);
                }
                _menu.AttachFooter(); _menu.ResumeLayout();
                return;
            }
            if (q.Length > 0)
            {
                int k = 1;
                foreach (var c in clips) _menu.Items.Add(ClipEntry(c, k++));

                bool moreEmoji;
                var emojiHits = EmojiSymbolMenuHits(q, s.SkinTone, out moreEmoji);
                if (emojiHits.Count > 0)
                {
                    _menu.Items.Add(Caption(I18n.T("Emojis e símbolos")));
                    foreach (var em in emojiHits) _menu.Items.Add(EmojiHitItem(em));
                    if (moreEmoji) _menu.Items.Add(MoreEmojiItem(q));
                }

                if (tps.Count > 0)
                {
                    _menu.Items.Add(Caption(I18n.T("Modelos")));
                    foreach (var t in tps) _menu.Items.Add(TemplateEntry(t, true));
                }
                if (clips.Count == 0 && tps.Count == 0 && emojiHits.Count == 0) _menu.Items.Add(new MenuRow(RowHeight, I18n.T("Nada encontrado")) { Enabled = false });
                _menu.AttachFooter(); _menu.ResumeLayout();
                return;
            }

            if (history.Count == 0)
                _menu.Items.Add(new MenuRow(RowHeight, I18n.T("O histórico está vazio · copie algo com Ctrl+C")) { Enabled = false });
            int visibleCap = Math.Min(VisibleOf(s), history.Count);
            for (int i = 0; i < visibleCap; i++) _menu.Items.Add(ClipEntry(history[i], i + 1));
            if (history.Count > visibleCap)
            {
                var overflow = history.GetRange(visibleCap, history.Count - visibleCap);
                var more = (MenuRow)Sub(I18n.T("Mais histórico"), Theme.GClock);
                more.Badge = overflow.Count.ToString();
                more.Image = Glyph(Theme.GClock, Theme.Accent, true);
                more.ClipColor = Theme.Accent;
                more.DropDownItems.Add(new MenuRow(RowHeight, I18n.T("Carregando…")) { Enabled = false });
                bool built = false;
                more.DropDownOpening += (o, ev) =>
                {
                    if (built) { FitSubmenu(more); return; }
                    built = true;
                    var dd = (ToolStripDropDownMenu)more.DropDown;
                    dd.SuspendLayout();
                    dd.Items.Clear();
                    int maxH = Screen.FromPoint(_at).WorkingArea.Height - Theme.S(16);
                    dd.MaximumSize = new Size(0, maxH);
                    for (int j = 0; j < overflow.Count; j++)
                        dd.Items.Add(ClipEntry(overflow[j], visibleCap + j + 1));
                    dd.ResumeLayout();
                    FitSubmenu(more);
                };
                _menu.Items.Add(more);
            }
            _menu.Items.Add(new MenuRow(Theme.S(11), "") { Enabled = false, Tag = "sep" });
            _menu.Items.Add(TemplatesMenu());
            _menu.Items.Add(EmojiMenu(""));
            _menu.AttachFooter(); _menu.ResumeLayout();
        }

        Control _clearButton;

        void UpdateClearButton()
        {
            if (_clearButton != null) _clearButton.Enabled = _store.History.Count > 0;
        }

        Panel CreateFooter(Settings settings)
        {
            var actions = new[]
            {
                new { Hint = I18n.T("Captura de tela"), Key = Settings.HotkeyToText(settings.SnipMods, settings.SnipKey), Glyph = "\uE722", Run = StartCapture, Enabled = true, Danger = false },
                new { Hint = I18n.T("Abrir janela completa"), Key = settings.FullKey == 0 ? "" : Settings.HotkeyToText(settings.FullMods, settings.FullKey), Glyph = "\uE8A7", Run = OpenFull, Enabled = true, Danger = false },
                new { Hint = I18n.T("Limpar todo o histórico"), Key = "", Glyph = "\uE74D", Run = ClearHistory, Enabled = _store.History.Count > 0, Danger = true },
                new { Hint = I18n.T("Configurações"), Key = "", Glyph = Theme.GSettings, Run = OpenSettings, Enabled = true, Danger = false }
            };
            int height = Theme.S(30);
            int gap = Theme.S(8), buttonWidth = Theme.S(34);
            int width = buttonWidth * actions.Length + gap * (actions.Length - 1);
            var panel = new FooterPanel { BackColor = Theme.Bg, Size = new Size(width, height) };
            var tip = new ToolTip();
            panel.Disposed += (sender, e) => tip.Dispose();
            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                // ícones de traço sem moldura, todos na mesma cor; o vermelho da lixeira só aparece ao passar o mouse
                string icon = action.Glyph == "\uE722" ? "camera" : action.Glyph == "\uE8A7" ? "max" : action.Glyph == "\uE74D" ? "trash" : "gear";
                var button = new QuietIconButton
                {
                    AccessibleName = action.Hint,
                    Icon = icon,
                    Danger = action.Danger,
                    Enabled = action.Enabled
                };
                if (action.Glyph == "\uE74D") _clearButton = button;
                button.SetBounds(i * (buttonWidth + gap), 0, buttonWidth, height);
                button.Click += (sender, e) => { if (action.Run != null) Pick(action.Run); };
                tip.SetToolTip(button, action.Hint + (string.IsNullOrEmpty(action.Key) ? "" : " (" + action.Key + ")"));
                panel.Controls.Add(button);
            }
            return panel;
        }

        static string QuickLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int take = Math.Min(s.Length, 160);
            var sub = s.Substring(0, take).Replace('\n', ' ').Replace('\r', ' ');
            return s.Length > take ? sub.TrimEnd() + "…" : sub;
        }

        // ---------- itens ----------
        ToolStripMenuItem ClipEntry(ClipItem it, int number)
        {
            var t = it.Type;
            string num = number <= 9 ? "&" + number : number == 10 ? "&0" : number.ToString();
            // Never cache revealed text in the native menu or its accessibility label.
            string label = it.Sensitive ? I18n.T("Conteúdo oculto") : QuickLabel(it.Preview);
            var paths = it.Kind == ClipKind.Files
                ? (it.Text ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                : null;
            string badge = null;
            if (paths != null && paths.Length > 1) badge = paths.Length + "×";
            else if (paths != null && paths.Length == 1) badge = ClipTypes.FileBadge(paths[0]);
            var mi = new MenuRow(RowHeight, num + "   " + (label.Length > 48 ? label.Substring(0, 48) : label).Replace("&", "&&")) {
                Tag = it, ClipLabel = label, ClipKey = number.ToString(), ClipType = it.Type, ClipPinned = it.Pinned,
                Badge = badge,
                ClipColor = !t.Swatch.IsEmpty ? t.Swatch : t.Color,
                MaxWidth = Math.Max(Theme.S(180), MenuW - Px(12))
            };
            mi.Image = !t.Swatch.IsEmpty ? SwatchIcon(t.Swatch)
                : it.Kind == ClipKind.Image ? ImageThumbIcon(it)
                : paths != null && paths.Length == 1 && ClipTypes.IsShellIconPath(paths[0]) ? ClipTypes.FileIcon(paths[0])
                : null;
            mi.Image = mi.Image ?? Glyph(t.Glyph, t.Color, true);
            mi.ImageScaling = ToolStripItemImageScaling.SizeToFit;
            if (it.Kind == ClipKind.Text || ImagePreview.CanShow(it))
            {
                mi.AutoToolTip = false;
                mi.MouseEnter += (sender, e) => _tip.Queue(it, mi, () => OwnerBounds(mi), true);
                mi.MouseLeave += (sender, e) => _tip.Hide();
            }
            else if (it.Kind == ClipKind.Files) mi.ToolTipText = it.Text;
            if (it.Kind == ClipKind.Files && it.HasLocalDir)
            {
                ConfigureDropDown(mi);
                    mi.Click += (sender, e) => { _menu.Focus(); mi.ShowDropDown(); };
                    PopulateOnOpening(mi, () =>
                    {
                        mi.DropDownItems.Add(Cmd(I18n.T(paths.Length == 1 ? "Colar pasta" : "Colar itens copiados"), Theme.GFolder, "",
                            () => { if (PickClip != null) PickClip(it); }));
                        mi.DropDownItems.Add(new ToolStripSeparator());
                        if (paths.Length == 1) PopulateFolder(mi, paths[0]);
                        else AddFileEntries(mi, paths);
                    });
                    return mi;
            }
            bool right = false;
            mi.MouseDown += (s, e) => { right = e.Button == MouseButtons.Right; if (right) ShowPasteAs(it); };
            mi.Click += (s, e) => { if (right) { right = false; return; } Pick(() => { if (PickClip != null) PickClip(it); }); };
            return mi;
        }

        void PopulateFolder(ToolStripMenuItem menu, string path)
        {
            try
            {
                var entries = Directory.EnumerateFileSystemEntries(path).Take(200).OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase).ToArray();
                if (entries.Length == 0) menu.DropDownItems.Add(new MenuRow(RowHeight, I18n.T("Pasta vazia")) { Enabled = false });
                else AddFileEntries(menu, entries);
            }
            catch (IOException) { menu.DropDownItems.Add(new MenuRow(RowHeight, I18n.T("Pasta indisponível")) { Enabled = false }); }
            catch (UnauthorizedAccessException) { menu.DropDownItems.Add(new MenuRow(RowHeight, I18n.T("Pasta sem acesso")) { Enabled = false }); }
        }

        void AddFileEntries(ToolStripMenuItem menu, string[] paths)
        {
            const int pageSize = 20;
            if (paths.Length <= pageSize)
            {
                foreach (string path in paths) menu.DropDownItems.Add(FileEntry(path));
                return;
            }
            for (int start = 0; start < paths.Length; start += pageSize)
            {
                int first = start, end = Math.Min(start + pageSize, paths.Length);
                var group = Sub(I18n.F("Itens {0} a {1}", first + 1, end), Theme.GFolder);
                PopulateOnOpening(group, () =>
                {
                    for (int i = first; i < end; i++) group.DropDownItems.Add(FileEntry(paths[i]));
                });
                menu.DropDownItems.Add(group);
            }
        }

        ToolStripMenuItem FileEntry(string path)
        {
            var clip = new ClipItem { Kind = ClipKind.Files, Text = path };
            string label = Fit(clip.Preview, TextWidth).Replace("&", "&&");
            var type = clip.Type;
            if (!ClipTypes.IsNetworkPath(path) && Directory.Exists(path))
            {
                var folder = Sub(label, Theme.GFolder);
                folder.ToolTipText = path;
                PopulateOnOpening(folder, () =>
                {
                    folder.DropDownItems.Add(Cmd(I18n.T("Colar pasta"), Theme.GFolder, "", () => { if (PickClip != null) PickClip(clip); }));
                    folder.DropDownItems.Add(new ToolStripSeparator());
                    PopulateFolder(folder, path);
                });
                return folder;
            }
            var file = (MenuRow)Cmd(label, type.Glyph, "", () => { if (PickClip != null) PickClip(clip); });
            file.ClipColor = type.Color;
            file.Badge = ClipTypes.FileBadge(path);
            file.Image = (ClipTypes.IsShellIconPath(path) ? ClipTypes.FileIcon(path) : null) ?? Glyph(type.Glyph, type.Color, true);
            file.ImageScaling = ToolStripItemImageScaling.SizeToFit;
            if (ImagePreview.CanShow(clip))
            {
                file.AutoToolTip = false;
                file.MouseEnter += (sender, e) => _tip.Queue(clip, file, () => OwnerBounds(file), true);
                file.MouseLeave += (sender, e) => _tip.Hide();
            }
            else file.ToolTipText = path;
            return file;
        }

        Rectangle OwnerBounds(ToolStripItem mi)
        {
            var o = mi.Owner;
            if (o == null) return new Rectangle(Cursor.Position, Size.Empty);
            var b = mi.Bounds;
            var p = o.PointToScreen(b.Location);
            return new Rectangle(o.Bounds.X, p.Y, o.Bounds.Width, b.Height);
        }

        Rectangle TemplateBounds(ToolStripItem mi)
        {
            var o = mi.Owner;
            if (o == null || o.IsDisposed) return new Rectangle(Cursor.Position, Size.Empty);
            try
            {
                var p = o.PointToScreen(mi.Bounds.Location);
                return new Rectangle(p, mi.Bounds.Size);
            }
            catch { return new Rectangle(Cursor.Position, Size.Empty); }
        }

        ToolStripMenuItem TemplateEntry(Template t, bool showFolder)
        {
            string name = string.IsNullOrEmpty(t.Name) ? t.Text.Split('\n')[0] : t.Name;
            if (showFolder && !string.IsNullOrEmpty(t.Folder)) name = t.Folder.Replace("/", " › ") + " › " + name;
            string shortcut = !string.IsNullOrEmpty(t.Abbrev) ? t.Abbrev : t.HotKey != 0 ? Settings.HotkeyToText(t.HotMods, t.HotKey) : "";
            int shortcutWidth = string.IsNullOrEmpty(shortcut) ? 0 : TextRenderer.MeasureText(shortcut, _small).Width + Theme.S(8);
            var mi = new MenuRow(RowHeight, Fit(name, Math.Max(Theme.S(36), TextWidth - shortcutWidth)).Replace("&", "&&"), Glyph(Theme.GDoc, Theme.AccentText, true)) { Tag = t };
            mi.ImageScaling = ToolStripItemImageScaling.None;
            if (shortcut.Length > 0) mi.ShortcutKeyDisplayString = shortcut;
            // mesmo pop-up do histórico, não o tooltip nativo
            mi.AutoToolTip = false;
            mi.ToolTipText = null;
            string tipText = t.Text ?? "";
            mi.MouseEnter += (s, e) => _tip.QueueText(tipText, mi, () => TemplateBounds(mi));
            mi.MouseLeave += (s, e) => _tip.Hide();
            mi.Click += (s, e) =>
            {
                var clip = ClipboardText != null ? ClipboardText() : "";
                int cursorBack;
                var text = Store.ExpandTemplate(t.Text, clip, out cursorBack);
                Pick(() =>
                {
                    if (PickTemplateText != null) PickTemplateText(text, cursorBack);
                    else if (PickText != null) PickText(text);
                });
            };
            return mi;
        }

        ToolStripMenuItem TemplatesMenu()
        {
            var root = (MenuRow)Sub(I18n.T("Modelos"), Theme.GFolder);
            root.Image = Glyph(Theme.GFolder, Theme.AccentText, true);
            root.ClipColor = Theme.Accent;
            root.Tag = "Modelos";
            root.ShortcutKeyDisplayString = "Ctrl+M";
            PopulateOnOpening(root, () => PopulateTemplates(root));
            root.DropDownOpening += (s, e) => FitSubmenu(root); // depois de preenchido
            return root;
        }

        void PopulateOnOpening(ToolStripMenuItem menu, Action populate)
        {
            var placeholder = new MenuRow(RowHeight, I18n.T("Carregando…")) { Enabled = false };
            menu.DropDownItems.Add(placeholder);
            menu.DropDownOpening += (sender, args) =>
            {
                if (placeholder.Owner == null) return;
                menu.DropDownItems.Remove(placeholder);
                placeholder.Dispose();
                populate();
            };
        }

        void PopulateTemplates(ToolStripMenuItem root)
        {
            var tps = _store.Templates;
            if (tps.Count == 0) { root.DropDownItems.Add(new MenuRow(RowHeight, I18n.T("Nenhum modelo · crie na janela completa")) { Enabled = false }); return; }
            var paths = tps.Select(t => new KeyValuePair<string, Template>((t.Folder ?? "").Trim('/'), t));
            PopulateTemplateFolder(root, paths);
        }

        void PopulateTemplateFolder(ToolStripMenuItem root, IEnumerable<KeyValuePair<string, Template>> entries)
        {
            var folders = new Dictionary<string, List<KeyValuePair<string, Template>>>(StringComparer.OrdinalIgnoreCase);
            var direct = new List<Template>();
            foreach (var entry in entries)
            {
                if (entry.Key.Length == 0) { direct.Add(entry.Value); continue; }
                int separator = entry.Key.IndexOf('/');
                string name = separator < 0 ? entry.Key : entry.Key.Substring(0, separator);
                List<KeyValuePair<string, Template>> children;
                if (!folders.TryGetValue(name, out children))
                {
                    children = new List<KeyValuePair<string, Template>>();
                    folders.Add(name, children);
                    var folder = Sub(name, Theme.GFolder);
                    // pasta com o mesmo quadradinho de ícone dos modelos e do histórico (antes era só o traço)
                    folder.Image = Glyph(Theme.GFolder, Theme.AccentText, true);
                    folder.ImageScaling = ToolStripItemImageScaling.None;
                    root.DropDownItems.Add(folder);
                    var branch = children;
                    PopulateOnOpening(folder, () => PopulateTemplateFolder(folder, branch));
                }
                children.Add(new KeyValuePair<string, Template>(separator < 0 ? "" : entry.Key.Substring(separator + 1), entry.Value));
            }
            foreach (var template in direct) root.DropDownItems.Add(TemplateEntry(template, false));
        }

        EmojiPanel _panel;
        ToolStripControlHost _panelHost;
        float _panelSc;
        int _panelThemeKey;
        string _panelLang;
        Size _panelScreen;
        int _emojiFilter;

        static Point EmojiPopupPosition(Rectangle menu, int rowTop, Size popup, Rectangle area)
        {
            int rightRoom = area.Right - menu.Right;
            int leftRoom = menu.Left - area.Left;
            bool useRight = rightRoom >= popup.Width || (leftRoom < popup.Width && rightRoom >= leftRoom);
            int x = useRight ? menu.Right : menu.Left - popup.Width;
            return FitPosition(new Point(x, rowTop), popup, area);
        }

        ToolStripMenuItem EmojiMenu(string glyph)
        {
            var root = (MenuRow)Sub(I18n.T("Emojis e símbolos"), glyph);
            root.Image = Glyph(glyph, Theme.Pin, true);
            root.ClipColor = Theme.Pin;
            root.Tag = "Emojis";
            root.ShortcutKeyDisplayString = "Ctrl+E";
            _emojiFilter = 0;
            var dd = new ToolStripDropDown
            {
                AutoSize = true,
                Padding = new Padding(1),
                Margin = Padding.Empty,
                BackColor = Theme.Border,
                Renderer = new DarkMenuRenderer()
            };
            dd.HandleCreated += (s, e) => Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true);
            dd.Opening += (s, e) => { dd.BackColor = Theme.Border; if (dd.IsHandleCreated) Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true); };
            root.DropDown = dd;
            root.DropDownItems.Add(new MenuRow(RowHeight, I18n.T("Carregando…")) { Enabled = false });
            root.DropDownOpening += (s, e) =>
            {
                int themeKey = Theme.Bg.ToArgb() ^ (Theme.Surface.ToArgb() * 17) ^ (Theme.Selected.ToArgb() * 23) ^ (Theme.Accent.ToArgb() * 31) ^ (Theme.IsDark ? 1 : 0);
                var screenSz = Screen.FromRectangle(root.Owner.Bounds).WorkingArea.Size;
                bool needNew = _panel == null || _panel.IsDisposed || Math.Abs(_panelSc - Sc) > 0.01f || _panelThemeKey != themeKey || _panelLang != I18n.ActiveLang || _panelScreen != screenSz;
                if (needNew)
                {
                    if (_panelHost != null) { if (_panelHost.Owner != null) _panelHost.Owner.Items.Remove(_panelHost); _panelHost.Dispose(); _panelHost = null; }
                    if (_panel != null && !_panel.IsDisposed) _panel.Dispose();
                    _panel = new EmojiPanel(_store, Sc, _emojiFilter, screenSz);
                    _panelSc = Sc;
                    _panelThemeKey = themeKey;
                    _panelLang = I18n.ActiveLang;
                    _panelScreen = screenSz;
                    _panel.ToneChanged += () => { if (SettingsChanged != null) SettingsChanged(); };
                    _panel.Insert += text =>
                    {
                        if (SettingsChanged != null) SettingsChanged();
                        var insert = PickEmojiText ?? PickText;
                        Close();
                        if (insert != null) _host.BeginInvoke((Action)(() => insert(text)));
                    };
                    _panel.CloseRequested += () => { _menu.EscPressed = true; Close(); };
                    _panelHost = new ToolStripControlHost(_panel) { AutoSize = false, Size = _panel.Size, Margin = Padding.Empty, Padding = Padding.Empty };
                }
                else
                {
                    _panel.SetFilter(_emojiFilter);
                    _panel.SelectTone(_store.Settings.SkinTone);
                    _panel.SetQuery("");
                }
                if (_panelHost.Owner != root.DropDown)
                {
                    if (_panelHost.Owner != null) _panelHost.Owner.Items.Remove(_panelHost);
                    root.DropDownItems.Clear();
                    root.DropDownItems.Add(_panelHost);
                }
                dd.AutoSize = true;
                // O lado precisa ser decidido antes de abrir: mover depois de aberto é ignorado pelo Windows Forms.
                var menuBounds = root.Owner.Bounds;
                var side = EmojiPopupPosition(menuBounds, menuBounds.Top, _panel.Size, SubmenuArea(menuBounds));
                root.DropDownDirection = side.X < menuBounds.Left ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.Right;
            };
            dd.Opened += (s, e) =>
            {
                var owner = root.Owner;
                if (owner == null) return;
                var menuBounds = owner.Bounds;
                var area = Screen.FromRectangle(menuBounds).WorkingArea;
                dd.Location = EmojiPopupPosition(menuBounds, owner.PointToScreen(root.Bounds.Location).Y, dd.Size, area);
                _host.BeginInvoke((Action)(() => { if (dd.Visible && _panel != null) _panel.FocusSearch(); }));
            };
            return root;
        }

        static string PushRecent(string raw, string value, char sep, int max)
        {
            var list = (raw ?? "").Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries).ToList();
            list.Remove(value);
            list.Insert(0, value);
            return string.Join(sep.ToString(), list.Take(max));
        }

        void ShowPasteAs(ClipItem it)
        {
            var m = NewMenu();
            m.Items.Add(Caption(I18n.T("Opções do item")));
            if (it.Kind == ClipKind.Text)
            {
                m.Items.Add(Cmd(I18n.T("Colar texto simples"), Theme.GText, "", () => { if (PickClip != null) PickClip(it); }));
                if (!it.Sensitive || it.Reveal)
                {
                    var pasteAs = Sub(I18n.T("Colar como…"), "\uE8AC");
                    foreach (var kv in Transforms.All)
                    {
                        if (kv.Value == null) { pasteAs.DropDownItems.Add(new ToolStripSeparator()); continue; }
                        var f = kv.Value;
                        pasteAs.DropDownItems.Add(Cmd(I18n.T(kv.Key), null, "", () => { string r; try { r = f(it.Text); } catch { r = it.Text; } if (PickClip != null) PickClip(ClipItem.DerivedText(r, new[] { it })); }));
                    }
                    m.Items.Add(pasteAs);
                }
            }
            else m.Items.Add(Cmd(I18n.T("Colar"), null, "", () => { if (PickClip != null) PickClip(it); }));

            m.Items.Add(new ToolStripSeparator());
            if (TogglePinClip != null && !it.Sensitive)
                m.Items.Add(Cmd(I18n.T(it.Pinned ? "Desafixar" : "Fixar no topo"), Theme.GPin, "", () => TogglePinClip(it)));
            if (it.Sensitive && ToggleRevealClip != null)
                m.Items.Add(Cmd(I18n.T(it.Reveal ? "Ocultar segredo" : "Mostrar segredo"), "\uE72E", "", () => ToggleRevealClip(it)));
            if (it.Kind == ClipKind.Text && (!it.Sensitive || it.Reveal) && EditClip != null)
                m.Items.Add(Cmd(I18n.T("Editar texto…"), "\uE70F", "F2", () => EditClip(it)));
            if (it.Kind != ClipKind.Image && !it.Sensitive && SaveAsTemplate != null)
                m.Items.Add(Cmd(I18n.T("Salvar em Modelos…"), Theme.GDoc, "", () => SaveAsTemplate(it)));
            var txt = (it.Text ?? "").Trim();
            if (!it.Sensitive && it.Kind == ClipKind.Text && (txt.StartsWith("http://") || txt.StartsWith("https://") || txt.StartsWith("www.")) && !txt.Contains("\n"))
                m.Items.Add(Cmd(I18n.T("Abrir link no navegador"), Theme.GLink, "", () =>
                {
                    try
                    {
                        Uri u;
                        string url = txt.StartsWith("www.") ? "https://" + txt : txt;
                        if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
                            System.Diagnostics.Process.Start(u.AbsoluteUri);
                    }
                    catch { }
                }));
            if (ImagePreview.CanShow(it))
                m.Items.Add(Cmd(I18n.T("Extrair texto (OCR)"), "\uE8C1", "", () =>
                {
                    if (it.ImagePng != null) OcrService.CopyRecognizedText(() => OcrService.ExtractFromPng(it.ImagePng));
                    else OcrService.CopyRecognizedText(() =>
                    {
                        using (var bmp = ImagePreview.Create(it, 2400, 2400))
                            return bmp != null ? OcrService.ExtractText(bmp) : "";
                    });
                }));
            if (it.Kind == ClipKind.Files)
                m.Items.Add(Cmd(I18n.T("Mostrar na pasta"), Theme.GFolder, "", () => { try { var first = (it.Text ?? "").Split('\n')[0].Trim().Replace("\"", ""); if (first.Length > 0 && !Store.IsRemotePath(first)) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + first + "\""); } catch { } }));
            if (DeleteClip != null)
            {
                m.Items.Add(new ToolStripSeparator());
                var del = (MenuRow)Cmd(I18n.T("Excluir do histórico"), "\uE74D", "", () => DeleteClip(it));
                del.IsDanger = true;
                del.Image = Glyph("\uE74D", Theme.Danger);
                m.Items.Add(del);
            }

            m.Closed += (s, e) => _host.BeginInvoke((Action)(() =>
            {
                if (_menu != null && _menu.Visible) return;
                var act = _pending; _pending = null;
                _pasteMenu = null;
                StopClickWatch();
                _host.Hide();
                if (act != null) act();
                m.Dispose();
            }));
            Guard(m);
            var at = Cursor.Position;
            _reopening = true;
            _menu.Close(ToolStripDropDownCloseReason.CloseCalled);
            _reopening = false;
            Native.ForceForeground(_host.Handle);
            _host.Location = at;
            _pasteMenu = m;
            m.Show(_host, Point.Empty);
        }

        // O menu fica parado até: escolher um item, Esc, Alt+C de novo ou um clique em qualquer lugar fora dele.
        // Trocas de foco do Windows (soltar o Alt, outro programa piscando) são ignoradas.
        // O "clique fora" é percebido por um gancho de mouse, que funciona mesmo quando o foco foi para outro programa.
        bool _allowClose;
        ClickOutsideHook _clickHook;

        void Guard(DarkMenu m)
        {
            m.Closing += (s, e) =>
            {
                if (_reopening || _allowClose) return;
                if (e.CloseReason == ToolStripDropDownCloseReason.Keyboard && !m.EscPressed) e.Cancel = true;
                else if (e.CloseReason == ToolStripDropDownCloseReason.AppFocusChange) e.Cancel = true;
            };
            m.Opened += (s, e) => { m.EscPressed = false; StartClickWatch(); };
        }

        void StartClickWatch()
        {
            if (_clickHook == null)
            {
                _clickHook = new ClickOutsideHook(_host);
                _clickHook.Clicked = p =>
                {
                    if (!IsOpen || MenuContains(_menu, p) || MenuContains(_pasteMenu, p)) return;
                    _allowClose = true;
                    try { _pending = null; Close(); }
                    finally { _allowClose = false; }
                };
            }
            _clickHook.Start();
        }

        void StopClickWatch() { if (_clickHook != null && !IsOpen) _clickHook.Stop(); }

        static bool MenuContains(ToolStripDropDown menu, Point point)
        {
            if (menu == null || menu.IsDisposed || !menu.Visible) return false;
            if (menu.Bounds.Contains(point)) return true;
            return menu.Items.OfType<ToolStripDropDownItem>().Any(item => item.HasDropDownItems && MenuContains(item.DropDown, point));
        }

        // ---------- utilidades ----------
        void Pick(Action action)
        {
            _pending = action;
            Close();
        }

        ToolStripMenuItem Cmd(string text, string glyph, string shortcut, Action a)
        {
            var mi = new MenuRow(RowHeight, text, glyph != null ? Glyph(glyph, Theme.SubText) : null);
            mi.ImageScaling = ToolStripItemImageScaling.None;
            if (!string.IsNullOrEmpty(shortcut)) mi.ShortcutKeyDisplayString = shortcut;
            mi.Click += (s, e) => Pick(a);
            return mi;
        }

        // Trocável só para simular telas menores nos testes.
        internal static Func<Rectangle, Rectangle> SubmenuArea = menu => Screen.FromRectangle(menu).WorkingArea;

        // A cada abertura: o menu pode ter sido arrastado ou redimensionado desde a anterior.
        void FitSubmenu(ToolStripMenuItem item)
        {
            var dd = item.DropDown;
            var menu = item.Owner.Bounds;
            int rowMax = Math.Max(Theme.S(180), MenuW - Px(12)), maxHeight = dd.MaximumSize.Height;
            foreach (var row in dd.Items.OfType<MenuRow>()) row.MaxWidth = rowMax;
            dd.MaximumSize = new Size(0, maxHeight);
            dd.PerformLayout();
            int wanted = dd.GetPreferredSize(Size.Empty).Width;
            bool right;
            int width = PlaceSubmenu(menu, SubmenuArea(menu), wanted, Theme.S(360), out right);
            if (width < wanted) // só mexe na largura quando não cabe
            {
                foreach (var row in dd.Items.OfType<MenuRow>()) row.MaxWidth = Math.Max(1, Math.Min(rowMax, width - dd.Padding.Horizontal));
                dd.MaximumSize = new Size(width, maxHeight);
                dd.PerformLayout();
            }
            item.DropDownDirection = right ? ToolStripDropDownDirection.Right : ToolStripDropDownDirection.Left;
        }

        ToolStripMenuItem Sub(string text, string glyph)
        {
            var mi = new MenuRow(RowHeight, text, glyph != null ? Glyph(glyph, Theme.SubText) : null);
            mi.ImageScaling = ToolStripItemImageScaling.SizeToFit;
            ConfigureDropDown(mi);
            return mi;
        }

        void ConfigureDropDown(ToolStripMenuItem mi)
        {
            var dd = (ToolStripDropDownMenu)mi.DropDown;
            dd.Renderer = new MenuRenderer();
            dd.Font = _font;
            dd.BackColor = Theme.Surface;
            dd.ForeColor = Theme.Text;
            dd.ShowItemToolTips = true;
            dd.ImageScalingSize = new Size(Px(18), Px(18));
            dd.Padding = new Padding(Px(4));
            dd.HandleCreated += (s, e) => Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true);
            dd.Opening += (s, e) => { dd.BackColor = Theme.Surface; dd.ForeColor = Theme.Text; if (dd.IsHandleCreated) Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true); };
            dd.Opened += (s, e) => { if (dd.IsHandleCreated) Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true); };
            dd.Closed += (sender, e) => QueueHistoryRefresh();
            // Submenus (Mais histórico, Modelos, pastas) seguem a mesma regra do menu principal: troca de foco do
            // Windows não os fecha. Sem isto, o pop-up de prévia ao passar o mouse derrubava o submenu e o usuário
            // voltava para o menu principal.
            dd.Closing += (sender, e) =>
            {
                if (_reopening || _allowClose || !IsOpen) return;
                if (e.CloseReason == ToolStripDropDownCloseReason.AppFocusChange) e.Cancel = true;
            };
        }

        ToolStripLabel Caption(string text)
        {
            return new ToolStripLabel(text) { Font = _small, ForeColor = Theme.SubText, Margin = new Padding(Px(8), Px(4), 0, Px(1)), Tag = "caption" };
        }

        Image Glyph(string glyph, Color c, bool tile = false, int size = 0)
        {
            int sz = size > 0 ? size : Px(18);
            var key = Tuple.Create((tile ? "tile:" : "") + sz + ":" + glyph, c);
            Image cached;
            if (_glyphs.TryGetValue(key, out cached)) return cached;
            var b = new Bitmap(sz, sz);
            using (var g = Graphics.FromImage(b))
            using (var f = new Font(Theme.Icon.FontFamily, Math.Max(10f, sz * 0.62f), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var bounds = new Rectangle(0, 0, sz, sz);
                if (tile)
                {
                    Theme.Smooth(g);
                    Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 48 : 30, c), bounds, Math.Max(3, sz / 4));
                    using (var scaled = new Font(f.FontFamily, f.Size * 0.85f, GraphicsUnit.Pixel))
                        Theme.Glyph(g, glyph, bounds, Theme.Blend(c, Theme.Text, Theme.IsDark ? 0.23f : 0.36f), scaled);
                }
                else Theme.Glyph(g, glyph, bounds, c, f);
            }
            _glyphs.Add(key, b);
            return b;
        }

        Image SwatchIcon(Color c, int size = 0)
        {
            int sz = size > 0 ? size : Px(18);
            var b = new Bitmap(sz, sz);
            using (var g = Graphics.FromImage(b))
            {
                Theme.Smooth(g);
                var r = new RectangleF(0.5f, 0.5f, sz - 1, sz - 1);
                Theme.FillRound(g, c, r, Math.Max(3, sz / 4));
                Theme.DrawRound(g, Theme.Border, r, Math.Max(3, sz / 4));
            }
            _owned.Add(b);
            return b;
        }

        Image ImageThumbIcon(ClipItem it, int size = 0)
        {
            int sz = size > 0 ? size : Px(18);
            var th = it.Thumb(sz);
            if (th == null) return null;
            var b = new Bitmap(sz, sz);
            using (var g = Graphics.FromImage(b))
            {
                Theme.Smooth(g);
                var r = new RectangleF(0.5f, 0.5f, sz - 1, sz - 1);
                float rad = Math.Max(3, sz / 4);
                using (var clip = Theme.Round(r, rad))
                {
                    g.SetClip(clip);
                    g.DrawImage(th, new Rectangle(0, 0, sz, sz));
                }
                g.ResetClip();
                Theme.DrawRound(g, Theme.Border, r, rad);
            }
            _owned.Add(b);
            return b;
        }

        List<EmojiEntry> EmojiSymbolMenuHits(string term, int tone, out bool more)
        {
            more = false;
            var hits = new List<EmojiEntry>();
            if (string.IsNullOrWhiteSpace(term)) return hits;
            try
            {
                EmojiData.Load();
                var emoji = EmojiData.Search(term, tone);
                var symbols = SymbolData.Search(term);
                more = emoji.Count > 6 || symbols.Count > 6;
                hits.AddRange(emoji.Take(6));
                hits.AddRange(symbols.Take(6));
            }
            catch { }
            return hits;
        }

        ToolStripMenuItem MoreEmojiItem(string query)
        {
            var more = EmojiMenu("");
            more.Text = I18n.T("Mais emojis e símbolos");
            more.ShortcutKeyDisplayString = "";
            more.Tag = "more-emoji";
            more.DropDownOpening += (s, e) => { if (_panel != null) _panel.SetQuery(query); };
            return more;
        }

        ToolStripMenuItem EmojiHitItem(EmojiEntry em)
        {
            var mi = new MenuRow(RowHeight, Fit(EmojiData.DisplayName(em).Replace("&", "&&"), TextWidth), EmojiIcon(em)) { Tag = em, ImageScaling = ToolStripItemImageScaling.None };
            mi.Click += (o, a) =>
            {
                var st = _store.Settings;
                if (em.IsText) st.RecentSymbols = PushRecent(st.RecentSymbols, em.Char, '\u001F', 30);
                else st.RecentEmojis = PushRecent(st.RecentEmojis, em.Char, '|', 36);
                if (SettingsChanged != null) SettingsChanged();
                Pick(() => { if (PickText != null) PickText(em.Char); });
            };
            return mi;
        }

        Image EmojiIcon(EmojiEntry e)
        {
            int sz = Px(18);
            var b = new Bitmap(sz, sz);
            try
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    if (e.Index >= 0 && EmojiData.Atlas != null)
                    {
                        var atlas = EmojiData.Atlas;
                        g.DrawImage(atlas, new Rectangle(0, 0, sz, sz), EmojiData.Src(e), GraphicsUnit.Pixel);
                    }
                    else
                    {
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        TextRenderer.DrawText(g, e.Char, _font, new Rectangle(0, 0, sz, sz), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                }
            }
            catch { }
            _owned.Add(b);
            return b;
        }

        string Fit(string s, int width)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('\n', ' ').Replace('\r', ' ');
            if (TextRenderer.MeasureText(s, _font).Width <= width) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (TextRenderer.MeasureText(s.Substring(0, mid) + "…", _font).Width <= width) lo = mid; else hi = mid - 1;
            }
            return s.Substring(0, lo).TrimEnd() + "…";
        }


        void ClearGlyphCache()
        {
            foreach (var img in _glyphs.Values)
            {
                try { img.Dispose(); } catch { }
            }
            _glyphs.Clear();
            _panelThemeKey = 0;
        }

        bool _disposed;

        /// <summary>Usado pela prévia/teste: monta e mostra o menu num ponto da tela.</summary>
        internal ContextMenuStrip MenuForTest { get { return _menu; } }
        internal void BuildForTest() { _at = new Point(100, 100); Build(); }
        internal void SearchForTest(string q) { if (_search != null) _search.Text = q ?? ""; }
        internal void DisposeForTest() { Dispose(); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Theme.Changed -= ClearGlyphCache;
            ClearGlyphCache();
            foreach (var img in _owned)
            {
                try { img.Dispose(); } catch { }
            }
            _owned.Clear();
            _search = null;
            if (_menu != null) { _menu.Dispose(); _menu = null; }
            if (_pasteMenu != null) { _pasteMenu.Dispose(); _pasteMenu = null; }
            if (_tip != null) { _tip.Dispose(); _tip = null; }
            if (_host != null) { _host.Dispose(); _host = null; }
            if (_font != null) { _font.Dispose(); _font = null; }
            if (_small != null) { _small.Dispose(); _small = null; }
        }

    }
}
