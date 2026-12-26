using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal enum PasteMode { Auto, CopyOnly }

    /// <summary>Janela rápida (Alt+C): Histórico, Modelos (com pastas), Emojis e Símbolos.</summary>
    internal partial class PopupForm : Form, IResizableBorderless, IBackdropHost
    {
        public event Action<ClipItem, PasteMode> PasteClip;
        public event Action<string, PasteMode> PasteText;
        public event Action<string, PasteMode, int> PasteTextWithCursor;
        public event Action OpenSettings;
        public event Action CaptureRequested;
        public event Action DataChanged;
        public Func<string> CurrentClipboardText = () => "";

        const int TabHistory = 0, TabTemplates = 1, TabEmoji = 2, TabSymbols = 3;

        readonly Store _store;
        readonly Label _searchCue = new Label { Tag = "searchCueInset" };
        readonly SearchBox _search = new SearchBox(true);
        readonly DarkButton _newFolder = new DarkButton { Glyph = Theme.GFolder };
        readonly DarkButton _newTemplate = new DarkButton { Glyph = Theme.GDoc, Primary = true };
        readonly PopupHeader _header = new PopupHeader { Tag = "glass" };
        readonly TabStrip _tabs = new TabStrip();
        bool _settingsExpanded;
        int _settingsPage;
        const int SettingsRow = 4, FirstSettingsRow = 5;
        readonly EdgePanel _sidebar = new EdgePanel { Tag = "glass", UseBackdrop = true };
        readonly SideNav _nav = new SideNav { ShowBrand = false };
        readonly WorkspaceSidebar _side = new WorkspaceSidebar();
        readonly CardHeading _heading = new CardHeading();
        readonly StatusStrip _status = new StatusStrip();
        Rectangle _cardTool, _cardStatus;
        public event Action ThemeToggleRequested, PauseToggleRequested;
        readonly ItemList _history = new ItemList { ExtraRowGap = 0 };
        readonly EdgePanel _histPanel = new EdgePanel { Tag = "opaque" };
        readonly EdgePanel _columns = new EdgePanel();
        readonly FilterChips _chips = new FilterChips();
        readonly Breadcrumb _histCrumb = new Breadcrumb { RootName = "Histórico", Dock = DockStyle.Top, Visible = false };
        readonly List<KeyValuePair<string, string>> _histStack = new List<KeyValuePair<string, string>>();
        ClipItem _histBrowseClip;
        bool IsBrowsingHistoryFolder { get { return _histStack.Count > 0; } }
        string _filterKey = ""; // "" = Tudo
        List<string> _chipKeys = new List<string> { "" };

        readonly EdgePanel _tplPanel = new EdgePanel();
        readonly Breadcrumb _crumb = new Breadcrumb();
        readonly ItemList _templates = new ItemList();
        readonly EdgePanel _emojiPanel = new EdgePanel();
        readonly EmojiCategoryBar _cats = new EmojiCategoryBar { DrawEdge = false, HighlightRecent = true };
        readonly EmojiGrid _grid = new EmojiGrid();
        readonly PreviewPane _preview;
        readonly Footer _footer = new Footer();
        readonly ContextMenuStrip _menu = new ContextMenuStrip();
        string _folder = "";

        public PopupForm(Store store)
        {
            _store = store;
            _store.ProtectedItem += ProtectUndo;
            Disposed += (s, e) => _store.ProtectedItem -= ProtectUndo;
            _preview = new PreviewPane(store);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = store.Settings.AlwaysOnTop;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Clipora";
            _folder = store.Settings.LastFolder ?? "";

            _search.Placeholder = "Buscar…";
            _search.Box.AccessibleName = _search.Placeholder;
            _header.AccessibleName = _header.Caption;
            _tabs.AccessibleName = I18n.T("Navegação");
            _chips.AccessibleName = I18n.T("Tudo");
            _histCrumb.AccessibleName = I18n.T("Histórico");
            _crumb.AccessibleName = I18n.T("Modelos");
            _history.AccessibleName = I18n.T("Histórico");
            _templates.AccessibleName = I18n.T("Modelos");
            _grid.AccessibleName = I18n.T("Emojis");
            _cats.AccessibleName = I18n.T("Emojis");
            _preview.AccessibleName = I18n.T("PRÉVIA");
            _search.ShowShortcutBadge = true;
            _search.SuppressNativeCue = false;
            _search.GhostBorder = true;
            _search.ToolbarStyle = true;
            _searchCue.AutoEllipsis = true;
            _searchCue.TextAlign = ContentAlignment.MiddleLeft;
            _searchCue.Font = Theme.Ui;
            _searchCue.Click += (sender, e) => _search.Box.Focus();
            _search.Controls.Add(_searchCue);
            _searchCue.BringToFront();
            _search.Resize += (sender, e) => _searchCue.Bounds = _search.Box.Bounds;
            _search.Box.SizeChanged += (sender, e) => _searchCue.Bounds = _search.Box.Bounds;
            _search.Box.LocationChanged += (sender, e) => _searchCue.Bounds = _search.Box.Bounds;
            _search.Box.GotFocus += (sender, e) => _searchCue.Visible = false;
            _search.Box.LostFocus += (sender, e) => _searchCue.Visible = _search.Box.TextLength == 0;
            _search.Box.TextChanged += (sender, e) => _searchCue.Visible = !_search.Box.Focused && _search.Box.TextLength == 0;
            _tabs.Tabs = new[] { I18n.T("Histórico"), I18n.T("Modelos"), I18n.T("Emojis"), I18n.T("Símbolos") };
            _nav.ShowToggle = false;
            _nav.ShowBrand = false;
            _side.Navigate += NavigateSidebar;
            _side.SettingsPageClicked += page =>
            {
                _settingsPage = page;
                if (_settings == null) OnFooterButton("settings");
                else { _settings.SelectPage(page); UpdateSidebar(); }
            };
            _side.SettingsClicked += () => { if (_settings != null) _settings.LeavePage(); else OnFooterButton("settings"); };
            _side.FilterPicked += key =>
            {
                if (_tabs.Selected != TabHistory) _tabs.Selected = TabHistory;
                _filterKey = key ?? "";
                Refilter();
            };
            _side.TypeMoved += MoveSideType;
            _side.TypeMenuRequested += ShowSideTypeMenu;
            _side.ThemeClicked += () => { if (ThemeToggleRequested != null) ThemeToggleRequested(); };
            _side.StatusClicked += () => { if (PauseToggleRequested != null) PauseToggleRequested(); UpdateSidebar(); };
            UpdateSidebar();
            I18n.Changed += ApplyLanguage;
            _sidebar.Controls.Add(_side);
            Controls.Add(_sidebar);

            _history.ItemHeight = Theme.S(Theme.Compact ? 42 : 60);
            _history.EmptyTitle = I18n.T("Nada copiado ainda");
            _history.EmptyText = I18n.T("Tudo o que você copiar (Ctrl+C) aparece aqui.");
            _history.DrawItem = DrawHistoryItem;
            _history.Activated += i => Choose(PasteMode.Auto);
            _history.Clicked += i => EnsurePreview();
            _history.AllowMulti = true;
            _history.MultiChanged += () => { if (_history.Multi.Count > 1 && !PreviewWanted) TogglePreview(); SyncPreview(); };
            _history.RightClicked += (i, p) => ShowHistoryMenu(_history.PointToScreen(p));
            _history.SelectionChanged += SyncPreview;
            _newFolder.Click += (sender, e) => OnFooterButton("newfolder");
            _newTemplate.Click += (sender, e) => OnFooterButton("newtpl");
            _heading.Controls.AddRange(new Control[] { _newFolder, _newTemplate });
            _grid.WorkspaceStyle = true;
            _grid.CellLogical = 52;
            _chips.Labels = new[] { "Tudo" };
            _chips.Colors = new[] { Color.Empty };
            _chips.Dock = DockStyle.Top;
            _chips.Visible = true;
            _chips.Changed += i => { _filterKey = i >= 0 && i < _chipKeys.Count ? _chipKeys[i] : ""; Refilter(); };
            _history.Dock = DockStyle.Fill;
            _histPanel.Controls.Add(_history);
            _columns.Dock = DockStyle.Top;
            _columns.Height = Theme.S(24);
            _columns.Visible = Theme.Compact;
            _columns.Paint += (sender, ev) => {
                Fill.Bg(_columns, ev.Graphics, Theme.Bg);
                var row = new Rectangle(Theme.S(8), 0, Math.Max(1, _columns.Width - Theme.S(20)), _columns.Height - 1);
                HistoryColumns(ev.Graphics, row, null);
                ev.Graphics.DrawLine(Theme.PenOf(Theme.Blend(Theme.Bg, Theme.Border, Theme.IsDark ? 0.65f : 0.75f)), row.Left, _columns.Height - 1, row.Right, _columns.Height - 1);
            };
            _columns.Resize += (sender, ev) => _columns.Invalidate();
            _histPanel.Controls.Add(_columns);
            _histCrumb.Navigate += NavigateHistoryBreadcrumb;
            _histPanel.Controls.Add(_histCrumb);
            _histPanel.Controls.Add(_chips);

            _templates.ItemHeight = Theme.S(Theme.Compact ? 42 : 60);
            _templates.DrawItem = DrawTemplateItem;
            _templates.Activated += i => Choose(PasteMode.Auto);
            _templates.Clicked += i => EnsurePreview();
            _templates.DropHint = I18n.T("Mover para cá");
            _templates.CanDrop = (src, dst) =>
            {
                var target = _templates.Items[dst] as FolderRef;
                if (target == null) return false;
                var sf = _templates.Items[src] as FolderRef;
                return sf == null || !Store.IsInside(target.Path, sf.Path);
            };
            _templates.DroppedOnItem += (src, dst) => MoveTo(_templates.Items[src], ((FolderRef)_templates.Items[dst]).Path);
            _templates.DroppedOutside += (src, pt) => { var p = _crumb.PathAt(pt); if (p != null) MoveTo(_templates.Items[src], p); };
            _templates.DragMoving += pt => _crumb.SetDropHover(pt);
            _templates.RightClicked += (i, p) => ShowTemplateMenu(_templates.PointToScreen(p));
            _templates.SelectionChanged += SyncPreview;
            _crumb.Dock = DockStyle.Top;
            _crumb.Navigate += p => OpenFolder(p);
            _templates.Dock = DockStyle.Fill;
            _tplPanel.Controls.Add(_templates);
            _tplPanel.Controls.Add(_crumb);

            _cats.Dock = DockStyle.Top;
            _cats.Visible = false;
            _grid.Dock = DockStyle.Fill;
            _emojiPanel.Controls.Add(_grid);
            _emojiPanel.Controls.Add(_cats);
            _cats.Picked += SelectCategory;
            _grid.Chosen += e => ChooseEmoji(e, PasteMode.Auto);
            _grid.HoverChanged += e => { if (_tabs.Selected >= TabEmoji) { _preview.Item = e; _footer.Emoji = e; _footer.Invalidate(); } };
            _grid.VariantsRequested += ShowVariants;

            _preview.ToneChanged += t => { _store.Settings.SkinTone = t; Changed(); };
            _preview.ActionClicked += OnPreviewAction;
            _preview.SeparatorChanged += () => { if (DataChanged != null) DataChanged(); };
            _preview.ImageOpen += it => RunModal(() => { using (var v = new ImageViewer(it)) v.ShowDialog(this); return 0; });
            _header.CloseClicked += HidePopup;
            _header.CaptureClicked += () => OnFooterButton("capture");
            _header.ToolClicked += OnToolbar;
            _header.BackClicked += () => { if (_settings != null) _settings.LeavePage(); };
            _header.MinimizeClicked += HidePopup;
            _split.Dragged += dx =>
            {
                if (_splitStartW == 0) _splitStartW = PreviewWidth;
                int width = Math.Max(MinPreviewWidth, Math.Min(MaxPreviewWidth, _splitStartW - dx));
                if (_tabs.Selected == TabEmoji) _emojiPreviewWidth = width;
                else if (_tabs.Selected == TabSymbols) _symbolPreviewWidth = width;
                else _store.Settings.PreviewW = width;
                PerformLayout();
                Update();
            };
            _split.DragEnded += () => { _splitStartW = 0; if (DataChanged != null) DataChanged(); };
            _split.Reset += () => { if (_tabs.Selected == TabEmoji) _emojiPreviewWidth = 0; else if (_tabs.Selected == TabSymbols) _symbolPreviewWidth = 0; else _store.Settings.PreviewW = 0; PerformLayout(); Invalidate(true); if (DataChanged != null) DataChanged(); };
            _navSplit.Dragged += dx => { if (_navSplitStartW == 0) _navSplitStartW = NavWidth; int maxN = MaxNavWidth; _store.Settings.SidebarW = Math.Max(MinNavWidth, Math.Min(maxN, _navSplitStartW + dx)); PerformLayout(); Update(); };
            _navSplit.DragEnded += () => { _navSplitStartW = 0; if (DataChanged != null) DataChanged(); };
            _navSplit.Reset += () => { _store.Settings.SidebarW = 0; PerformLayout(); Invalidate(true); if (DataChanged != null) DataChanged(); };
            _header.MaximizeClicked += ToggleMaximize;
            _header.DragStarting += RestoreForDrag;

            _footer.Clicked += OnFooterButton;

            Controls.Add(_histPanel);
            Controls.Add(_tplPanel);
            Controls.Add(_emojiPanel);
            Controls.Add(_navSplit);
            Controls.Add(_split);
            Controls.Add(_preview);
            Controls.Add(_footer);
            Controls.Add(_heading);
            Controls.Add(_status);
            _tabs.Visible = false;
            Controls.Add(_tabs);
            Controls.Add(_search);
            Controls.Add(_header);

            _search.Box.TextChanged += (s, e) => { if (!_preparingOpen) Refilter(); };
            _tabs.TabChanged += i => { _store.Settings.LastTab = i; if (!_preparingOpen) ShowTab(); };

            _menu.Renderer = new DarkMenuRenderer();
            _menu.ShowImageMargin = false;
            _menu.Padding = new Padding(Theme.S(4));
            _menu.Font = Theme.Ui;
            _menu.HandleCreated += (s, e) => Native.ApplyFrame(_menu.Handle, Theme.IsDark, true, true);
            _menu.Opening += (s, e) => { if (_menu.IsHandleCreated) Native.ApplyFrame(_menu.Handle, Theme.IsDark, true, true); };
            _menu.Closed += (s, e) => _search.Box.Focus();

            Disposed += (sender, e) =>
            {
                I18n.Changed -= ApplyLanguage;
                Theme.Changed -= OnThemeChanged;
                if (_animTimer != null) _animTimer.Dispose();
                DropBackdrop();
                if (_scene != null) { _scene.Dispose(); _scene = null; }
                _sceneBase = null;
            };
            Theme.Changed += OnThemeChanged;
            ApplySize();
            Theme.Restyle(this);
        }

        // ---------------- Fundo acrílico ----------------
        Bitmap _blur, _backdrop;
        public Bitmap Backdrop { get { return Theme.Glass ? Scene() : _backdrop; } }

        // ---------- Visual "vidro": fundo com manchas de cor e cartões flutuantes ----------
        Bitmap _scene, _sceneBase;
        Size _sceneSize;
        int _sceneKey;
        Rectangle _cardSide, _cardList, _cardPreview, _cardEmbed, _cardSettingsSide;

        int SceneKey()
        {
            unchecked
            {
                int k = Theme.Bg.ToArgb() * 31 + Theme.Accent.ToArgb();
                k = k * 31 + _cardSide.GetHashCode(); k = k * 31 + _cardList.GetHashCode(); k = k * 31 + _cardPreview.GetHashCode();
                k = k * 31 + _cardTool.GetHashCode(); k = k * 31 + _cardStatus.GetHashCode();
                k = k * 31 + (_embedded != null ? _cardEmbed.GetHashCode() * 31 + _cardSettingsSide.GetHashCode() : 0) + (Theme.IsDark ? 7 : 0);
                k = k * 31 + AcrylicLevel;
                return k * 31 + (PreviewOn ? 1 : 0);
            }
        }

        /// <summary>Monta (só quando algo muda) a imagem de fundo da janela: base, manchas de cor e os cartões.</summary>
        Bitmap Scene()
        {
            var size = ClientSize;
            if (size.Width < 8 || size.Height < 8) return _backdrop;
            Theme.AcrylicLevel = AcrylicLevel;
            int key = SceneKey();
            if (_scene != null && _sceneSize == size && _sceneKey == key && ReferenceEquals(_sceneBase, _backdrop)) return _scene;
            var b = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                bool behind = _backdrop != null && _backdrop.Width >= size.Width && _backdrop.Height >= size.Height;
                if (behind) g.DrawImageUnscaled(_backdrop, 0, 0); // o que está atrás da janela, desfocado
                else g.Clear(Theme.GlassBase);
                // manchas de cor: com o desfoque da tela atrás elas ficam mais leves, para a tela aparecer
                Theme.DrawMesh(g, new Rectangle(Point.Empty, size), behind ? 0.7f : 1f);
                // lateral com a tinta do design (destaque em cima, verde-água embaixo)
                if (_cardSide.Width > 4)
                {
                    Theme.DrawGlassCard(g, _cardSide, Theme.Blend(Theme.Bg, Theme.Surface, 0.55f), null, true);
                    Theme.Smooth(g);
                    WStyle.SideTint(g, _cardSide, Theme.Sf(14));
                }
                if (_cardTool.Width > 4) Theme.DrawGlassCard(g, _cardTool, Theme.Bg, null, true);
                if (_cardStatus.Width > 4) Theme.DrawGlassCard(g, _cardStatus, Theme.Bg, null, true);
                if (_embedded != null) Theme.DrawGlassCard(g, _cardEmbed, Theme.Bg, null);
                else
                {
                    Theme.DrawGlassCard(g, _cardList, Theme.Bg, null, true);
                    if (PreviewOn && _cardPreview.Width > 4)
                        Theme.DrawGlassCard(g, new Rectangle(_cardPreview.X, _cardPreview.Y, _cardPreview.Width - 1, _cardPreview.Height - 1), Theme.Bg, null, true);
                }
            }
            if (_scene != null) _scene.Dispose();
            _scene = b; _sceneSize = size; _sceneKey = key; _sceneBase = _backdrop;
            return _scene;
        }
        int AcrylicLevel { get { return _store.Settings.Acrylic; } }
        DateTime _lastBackdrop;

        /// <summary>Lê o que está atrás da janela, desfoca e monta o fundo.</summary>
        void CaptureBackdrop()
        {
            if (AcrylicLevel == 0 || !Native.IsWindows || SystemInformation.HighContrast || SystemInformation.TerminalServerSession || Width < 10 || Height < 10) { DropBackdrop(); return; }
            bool visible = Visible && IsHandleCreated;
            if (visible && !Native.ExcludeFromCapture(Handle, true)) return; // Windows antigo: mantém o fundo atual
            Bitmap raw = null;
            try
            {
                raw = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(raw)) CapNative.CopyScreen(g, Bounds);
            }
            catch { if (raw != null) { raw.Dispose(); raw = null; } }
            finally { if (visible) Native.ExcludeFromCapture(Handle, false); }
            _lastBackdrop = DateTime.Now;
            if (raw == null) return;
            if (!visible) DropBackdrop(); // fundo antigo é de outro lugar da tela: começa liso e o acrílico entra em seguida
            // o desfoque é pesado: faz em segundo plano e a janela aparece na hora (o fundo entra logo em seguida)
            int ticket = ++_backdropTicket;
            int level = AcrylicLevel;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                Bitmap nb = null, comp = null;
                try { nb = Acrylic.Blur(raw); comp = Acrylic.Compose(nb, level); }
                catch { }
                finally { raw.Dispose(); }
                if (nb == null || comp == null) { if (nb != null) nb.Dispose(); if (comp != null) comp.Dispose(); return; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (ticket != _backdropTicket || IsDisposed) { nb.Dispose(); comp.Dispose(); return; }
                        if (_blur != null) _blur.Dispose();
                        if (_backdrop != null) _backdrop.Dispose();
                        _blur = nb; _backdrop = comp;
                        Invalidate(true);
                    }));
                }
                catch { nb.Dispose(); comp.Dispose(); }
            });
        }
        int _backdropTicket;

        /// <summary>Só para a prévia: usa uma imagem como "o que está atrás".</summary>
        internal void PreviewBackdrop(Bitmap behind, int level)
        {
            _store.Settings.Acrylic = level;
            if (_blur != null) _blur.Dispose();
            _blur = Acrylic.Blur(behind);
            ComposeBackdrop();
        }

        void ComposeBackdrop()
        {
            if (_blur == null || AcrylicLevel == 0) { DropBackdrop(); return; }
            var old = _backdrop;
            _backdrop = Acrylic.Compose(_blur, AcrylicLevel);
            if (old != null) old.Dispose();
            Invalidate(true);
        }

        void DropBackdrop()
        {
            ++_backdropTicket;
            if (_backdrop != null) { _backdrop.Dispose(); _backdrop = null; }
            if (_blur != null) { _blur.Dispose(); _blur = null; }
        }

        // ---------------- Escala por monitor (nitidez) ----------------
        /// <summary>Reaplica tamanhos e fontes depois de mudar a escala (DPI) ou o tamanho do texto.</summary>
        public void Rescale()
        {
            _history.ItemHeight = Theme.S(Theme.Compact ? 42 : 60);
            _templates.ItemHeight = Theme.S(Theme.Compact ? 42 : 60);
            _columns.Visible = Theme.Compact;
            _header.Height = Theme.S(54); _status.Height = Theme.S(34); _heading.Height = Theme.S(58); _tabs.Height = Theme.S(40); _search.Height = Theme.S(SearchBox.PanelHeight);
            _search.Box.Font = Theme.Ui;
            _cats.RefreshHorizontalLayout(); _crumb.Height = Theme.S(36); _split.Width = Theme.S(10); _navSplit.Width = Theme.S(10);
            _menu.Font = Theme.Ui;
            _preview.Rescale();
            MinimumSize = new Size(MinW, MinH);
            _chips.UpdateHeight();
            PerformLayout();
            Invalidate(true);
        }

        /// <summary>Depois de mudar aparência nas Configurações (acrílico etc.).</summary>
        public void AfterLook()
        {
            if (Visible) CaptureBackdrop(); else DropBackdrop();
            Theme.Restyle(this);
            Invalidate(true);
        }

        void OnThemeChanged()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke((Action)OnThemeChanged); return; }
            Theme.Restyle(this);
            _menu.Invalidate();
            ComposeBackdrop();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.ApplyFrame(Handle, Theme.IsDark, true, true);
        }

        bool _imagePreview;
        internal bool PreviewShown { get { return PreviewOn; } }
        internal int ListCardWidth { get { return _cardList.Width; } }
        internal int MinimumWidthNeeded { get { return MinW; } }
        bool PreviewWanted { get { return _store.Settings.ShowPreview || _imagePreview; } }
        // a imagem abre a prévia mesmo desligada (e alarga a janela); a prévia normal só aparece se couber
        bool PreviewForced { get { return _imagePreview && !_store.Settings.ShowPreview; } }
        bool PreviewOn { get { return PreviewForced || (_store.Settings.ShowPreview && PreviewFits); } }
        /// <summary>Largura em que a lista ainda mostra os títulos com a prévia ao lado.</summary>
        int ComfortListWidth { get { return Math.Max(Theme.S(520), MinListWidth); } }
        int PreviewFitWidth { get { return NavWidth + ComfortListWidth + MinPreviewWidth + Theme.S(24); } }
        // em tela menor que isso, a janela na largura toda ainda mostra a prévia
        bool PreviewFits { get { return ClientSize.Width >= PreviewFitWidth || ClientSize.Width >= Screen.FromControl(this).WorkingArea.Width; } }
        bool _previewWasOn;
        public bool CanResize { get { return !_store.Settings.PopupMaximized; } }
        bool Maximized { get { return _store.Settings.PopupMaximized; } }
        public bool IsMaximized { get { return Maximized; } }

        // ---------------- Configurações embutidas ----------------
        // Os controles das Configurações são colocados num painel DENTRO desta janela
        // (sem formulário-filho), o que evita piscadas e problemas de foco.
        EdgePanel _embedded;
        SettingsForm _settings;
        public bool HasEmbedded { get { return _embedded != null; } }

        void UpdateSidebar()
        {
            var settingsItems = SidebarLock.SettingsItems();
            settingsItems[5] = I18n.T("Opções de captura");
            _side.Items = _tabs.Tabs;
            _side.Selected = _tabs.Selected;
            _side.SettingsMode = _embedded != null;
            _side.SettingsPages = settingsItems;
            _side.SettingsGlyphs = new[] { "settings", "palette", "menu", "privacy", "folder", "capture-settings", "info" };
            _side.SettingsPage = _settingsPage;
            _side.ShowFilters = _tabs.Selected == TabHistory && !IsBrowsingHistoryFolder;
            _side.Counts = new[] { -1, -1, -1, -1 }; // sem números ao lado dos itens
            _side.PinnedCount = _store.History.Count(h => h.Pinned && !h.IsEmojiOrSymbol);
            _side.FilterKey = _filterKey;
            _side.Paused = _store.Settings.Paused;
            _side.Hotkey = _store.Settings.HotkeyText;
            _side.Version = "v" + Updater.CurrentVersionText;
            _side.Invalidate();
            _status.Hotkey = _store.Settings.HotkeyText;
            _status.Invalidate();
            _header.ShowBack = _embedded != null;
            _header.Caption = I18n.T("Configurações");
            _header.AccessibleName = _header.Caption;
            _header.Invalidate();
        }

        // ---------- tipos da lateral: ordem alfabética por padrão, personalizável ----------
        static string SideTypeName(string key) { return I18n.T(ClipTypes.Filters.First(f => f[0] == key)[1]); }

        /// <summary>Todos os tipos na ordem da lateral; Value = oculto.</summary>
        List<KeyValuePair<string, bool>> SideTypeOrder()
        {
            var keys = ClipTypes.Filters.Select(f => f[0]).Where(k => k != "").ToList();
            var result = new List<KeyValuePair<string, bool>>();
            foreach (var token in (_store.Settings.SideTypes ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                bool hidden = token.StartsWith("-");
                string key = hidden ? token.Substring(1) : token;
                if (keys.Contains(key) && !result.Any(r => r.Key == key)) result.Add(new KeyValuePair<string, bool>(key, hidden));
            }
            // tipos ainda não personalizados entram em ordem alfabética (no idioma atual)
            var cmp = StringComparer.Create(System.Globalization.CultureInfo.CurrentUICulture, true);
            foreach (var key in keys.Where(k => !result.Any(r => r.Key == k)).OrderBy(SideTypeName, cmp))
                result.Add(new KeyValuePair<string, bool>(key, false));
            return result;
        }

        void SaveSideTypeOrder(List<KeyValuePair<string, bool>> order)
        {
            _store.Settings.SideTypes = string.Join(",", order.Select(o => (o.Value ? "-" : "") + o.Key).ToArray());
            if (DataChanged != null) DataChanged();
            Refilter(true);
        }

        /// <summary>Arrastou um tipo: muda a posição dele entre os visíveis.</summary>
        void MoveSideType(string key, int visibleIndex)
        {
            var order = SideTypeOrder();
            var item = order.FirstOrDefault(o => o.Key == key);
            if (item.Key == null) return;
            order.Remove(item);
            var visible = order.Where(o => !o.Value).ToList();
            int insertAt = visibleIndex >= visible.Count ? order.Count : order.IndexOf(visible[Math.Max(0, visibleIndex)]);
            order.Insert(insertAt, item);
            SaveSideTypeOrder(order);
        }

        void ShowSideTypeMenu(string key, Point screen)
        {
            _menu.Items.Clear();
            var order = SideTypeOrder();
            var visible = order.Where(o => !o.Value).ToList();
            int pos = key == null ? -1 : visible.FindIndex(o => o.Key == key);
            if (key != null)
            {
                Add(_menu.Items, I18n.T("Mover para cima"), () => MoveSideType(key, pos - 1));
                _menu.Items[_menu.Items.Count - 1].Enabled = pos > 0;
                Add(_menu.Items, I18n.T("Mover para baixo"), () => MoveSideType(key, pos + 1));
                _menu.Items[_menu.Items.Count - 1].Enabled = pos >= 0 && pos < visible.Count - 1;
                Add(_menu.Items, I18n.F("Ocultar “{0}”", SideTypeName(key)), () =>
                {
                    var o = SideTypeOrder();
                    int i = o.FindIndex(x => x.Key == key);
                    if (i >= 0) o[i] = new KeyValuePair<string, bool>(key, true);
                    if (_filterKey == key) _filterKey = "";
                    SaveSideTypeOrder(o);
                });
                _menu.Items.Add(new ToolStripSeparator());
            }
            var show = new ToolStripMenuItem(I18n.T("Tipos exibidos"));
            foreach (var o in order)
            {
                var k = o.Key;
                var mi = new ToolStripMenuItem(SideTypeName(k)) { Checked = !o.Value, CheckOnClick = false };
                mi.Click += (s, e) =>
                {
                    var cur = SideTypeOrder();
                    int i = cur.FindIndex(x => x.Key == k);
                    if (i >= 0) cur[i] = new KeyValuePair<string, bool>(k, !cur[i].Value);
                    if (cur[i].Value && _filterKey == k) _filterKey = "";
                    SaveSideTypeOrder(cur);
                };
                show.DropDownItems.Add(mi);
            }
            StyleDropDown(show);
            _menu.Items.Add(show);
            Add(_menu.Items, I18n.T("Ordem alfabética (mostrar todos)"), () =>
            {
                _store.Settings.SideTypes = "";
                if (DataChanged != null) DataChanged();
                Refilter(true);
            });
            _menu.Show(screen);
        }

        /// <summary>Ferramentas da barra superior para o item selecionado.</summary>
        void UpdateToolbar()
        {
            _header.Enabled.Clear();
            int t = _tabs.Selected;
            var clip = t == TabHistory ? _history.SelectedItem as ClipItem : null;
            bool multi = HasMulti;
            if (t == TabHistory && (clip != null || multi))
            {
                _header.Enabled.Add("paste");
                if (!IsBrowsingHistoryFolder)
                {
                    _header.Enabled.Add("pin");
                    _header.Enabled.Add("delete");
                    if (clip != null && !multi && clip.Kind != ClipKind.Image && !clip.Sensitive) _header.Enabled.Add("save");
                }
                _header.PinActive = multi ? MultiItems().All(x => x.Pinned) : clip != null && clip.Pinned;
            }
            else if (t == TabTemplates && _templates.SelectedItem != null)
            {
                _header.Enabled.Add("paste");
                _header.Enabled.Add("delete");
                _header.PinActive = false;
            }
            else if (t >= TabEmoji && _grid.SelectedEmoji != null)
            {
                _header.Enabled.Add("paste");
                _header.PinActive = false;
            }
            _header.Invalidate();
        }

        void OnToolbar(string id)
        {
            switch (id)
            {
                case "paste":
                    if (_tabs.Selected >= TabEmoji) { if (_grid.SelectedEmoji != null) ChooseEmoji(_grid.SelectedEmoji, PasteMode.Auto); }
                    else Choose(PasteMode.Auto);
                    break;
                case "pin": TogglePin(); break;
                case "save": SaveHistoryAsTemplate(); break;
                case "delete": DeleteSelected(); break;
            }
            UpdateToolbar();
            if (Visible && _embedded == null) _search.Box.Focus();
        }

        void NavigateSidebar(int index)
        {
            if (index == SettingsRow)
            {
                if (_settings != null) _settings.LeavePage();
                else if (_settingsExpanded)
                {
                    _settingsExpanded = false;
                    UpdateSidebar();
                    PerformLayout();
                }
                else OnFooterButton("settings");
                return;
            }
            if (index >= FirstSettingsRow)
            {
                _settingsPage = index - FirstSettingsRow;
                if (_settings == null) OnFooterButton("settings");
                else { _settings.SelectPage(_settingsPage); UpdateSidebar(); }
                return;
            }
            if (_settings != null)
            {
                int previous = _tabs.Selected;
                _settingsExpanded = false;
                _tabs.Selected = index; // ShowTab espera até sair de Configurações.
                _settings.LeavePage();
                if (_settings != null)
                {
                    _settingsExpanded = true;
                    _tabs.Selected = previous;
                }
                return;
            }
            _settingsExpanded = false;
            if (_tabs.Selected != index) _tabs.Selected = index;
            else { UpdateSidebar(); PerformLayout(); }
        }

        public void ShowEmbedded(SettingsForm f)
        {
            if (_embedded != null) return;
            _settings = f;
            _settingsExpanded = true;
            f.UnifiedNavigation = true;
            f.ContentGap = 0;
            f.SelectPage(_settingsPage);
            f.DlgOwner = this;
            Native.FreezePaint(this, true); // troca tudo sem pintar os passos intermediários
            try {
            SuspendLayout();
            if (_animTimer != null) { _animTimer.Stop(); }
            if (Opacity < 1) Opacity = 1;
            // painel com o mesmo tamanho do formulário (para as âncoras funcionarem) e depois ajustado
            // no vidro o painel mostra o fundo (cartões desenhados pela janela); as páginas são sólidas por conta própria
            var host = new EdgePanel { Tag = Theme.Glass ? null : "opaque", UseBackdrop = Theme.Glass, BackColor = Theme.Bg, Size = f.ClientSize, Location = new Point(1, _header.Bottom) };

            var list = f.Controls.Cast<Control>().ToList();
            f.Controls.Clear();
            foreach (var c in list) host.Controls.Add(c);
            host.Resize += (s, e) => f.LayoutNav();
            f.LayoutNav();
            foreach (Control c in new Control[] { _search, _navSplit, _histPanel, _tplPanel, _emojiPanel, _preview, _split, _footer, _heading }) c.Visible = false;
            _embedded = host;
            UpdateSidebar();
            Controls.Add(host);
            host.BringToFront();
            Theme.Restyle(host);
            host.BackColor = Theme.Bg;
            f.Done += ok => CloseEmbedded();
            ResumeLayout(true);
            PerformLayout();
            Invalidate(true);
            host.SelectNextControl(host, true, true, true, true);
            }
            finally { Native.FreezePaint(this, false); }
        }

        void CloseEmbedded()
        {
            if (_embedded == null) return;
            var host = _embedded; var f = _settings;
            Native.FreezePaint(this, true);
            try {
            SuspendLayout();
            Controls.Remove(host);
            _embedded = null; _settings = null;
            UpdateSidebar();
            _header.Caption = "Clipora";
            _header.ShowBack = false;
            _header.Invalidate();
            foreach (Control c in new Control[] { _search, _sidebar, _footer, _heading }) c.Visible = true;
            _preview.Visible = PreviewOn; _split.Visible = SplitWanted;

            ResumeLayout(true);
            ShowTab();
            PerformLayout();
            Invalidate(true);
            }
            finally { Native.FreezePaint(this, false); }
            if (Visible) { Activate(); _search.Box.Focus(); }
            if (SettingsClosed != null) SettingsClosed(f);
            BeginInvoke((Action)(() => { host.Dispose(); f.Dispose(); }));
        }

        public event Action<SettingsForm> SettingsClosed;

        static Control FindFocused(Control c)
        {
            foreach (Control ch in c.Controls) { if (ch.Focused) return ch; var f = FindFocused(ch); if (f != null) return f; }
            return null;
        }


        /// <summary>Depois das Configurações: mantém tamanho/posição, só reorganiza o conteúdo.</summary>
        public void AfterSettings(bool previewChanged)
        {
            if (!Visible) return;
            // ligada nas Configurações: a janela estreita alarga para mostrá-la, como no Ctrl+I
            if (previewChanged && !Maximized && _store.Settings.ShowPreview && !PreviewFits) _store.Settings.PopupW = PreviewFitWidth;
            if (previewChanged && !Maximized) ApplySize();
            _preview.Visible = PreviewOn;
            PerformLayout();
            UpdateFooter();
            Refilter(true);
            Invalidate(true);
        }

        /// <summary>Maximiza ocupando a tela inteira (área de trabalho) ou restaura.</summary>
        public void ToggleMaximize()
        {
            var st = _store.Settings;
            if (_animTimer != null) { _animTimer.Stop(); }
            if (Opacity < 1) Opacity = 1;
            var wa = Screen.FromControl(this).WorkingArea;
            SuspendLayout();
            _applyingSize = true;
            if (!st.PopupMaximized)
            {
                st.PopupMaximized = true;
                MaximumSize = Size.Empty;
                Bounds = wa;
            }
            else
            {
                st.PopupMaximized = false;
                var size = LauncherSize(wa);
                int x = st.PopupX != int.MinValue ? st.PopupX : wa.Left + (wa.Width - size.Width) / 2;
                int y = st.PopupY != int.MinValue ? st.PopupY : wa.Top + (wa.Height - size.Height) / 2;
                var restore = new Rectangle(new Point(x, y), size);
                if (!wa.IntersectsWith(restore)) restore.Location = new Point(wa.Left + (wa.Width - size.Width) / 2, wa.Top + (wa.Height - size.Height) / 2);
                FitToMonitor(wa, restore);
            }
            _applyingSize = false;
            _header.Maximized = st.PopupMaximized;
            _header.Invalidate();
            Native.SetCorners(Handle, !st.PopupMaximized);
            ResumeLayout(true);
            CaptureBackdrop();
            if (DataChanged != null) DataChanged();
        }

        /// <summary>Arrastar a barra com a janela maximizada: restaura e segue o mouse (como no Windows).</summary>
        void RestoreForDrag()
        {
            if (!Maximized) return;
            var cur = Cursor.Position;
            float rel = (float)(cur.X - Left) / Math.Max(1, Width);
            ToggleMaximize();
            Location = new Point(cur.X - (int)(Width * rel), cur.Y - _header.Top - _header.Height / 2);
        }

        public void ApplyLanguage()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke((Action)ApplyLanguage); return; }
            _tabs.Tabs = new[] { I18n.T("Histórico"), I18n.T("Modelos"), I18n.T("Emojis"), I18n.T("Símbolos") };
            _tabs.AccessibleName = I18n.T("Navegação");
            UpdateSidebar();
            _histCrumb.RootName = I18n.T("Histórico");
            _histCrumb.AccessibleName = _histCrumb.RootName;
            _crumb.RootName = I18n.T("Modelos");
            _crumb.AccessibleName = _crumb.RootName;
            _history.AccessibleName = I18n.T("Histórico");
            _templates.AccessibleName = I18n.T("Modelos");
            _chips.AccessibleName = I18n.T("Tudo");
            _preview.AccessibleName = I18n.T("PRÉVIA");
            int t = _tabs.Selected;
            _grid.AccessibleName = I18n.T(t == TabSymbols ? "Símbolos" : "Emojis");
            _cats.AccessibleName = _grid.AccessibleName;
            _newFolder.Text = I18n.T("Nova pasta");
            _newTemplate.Text = I18n.T("Novo modelo");
            _search.Placeholder = I18n.T(t == TabHistory ? "Buscar no histórico…" : t == TabTemplates ? "Buscar em todos os modelos…" : t == TabEmoji ? "Buscar emoji (ex.: coração, risada, festa)…" : "Buscar símbolo (ex.: seta, grau, euro)…");
            _search.Box.AccessibleName = _search.Placeholder;
            _searchCue.Text = _search.Placeholder; if (_search.Box.IsHandleCreated) Native.SetCueBanner(_search.Box.Handle, _search.Placeholder);
            MinimumSize = new Size(MinW, MinH);
            Refilter(true);
            _preview.Rescale();
            PerformLayout();
            Invalidate(true);
        }

        // sem modo só-ícones: o mínimo da lateral é o que os nomes precisam no idioma atual
        int SlimNavWidth { get { return MinNavTextWidth; } }
        int MinNavTextWidth
        {
            get
            {
                return Math.Max(Theme.S(244), _side.FitWidth);
            }
        }
        int MinNavWidth { get { return NavWidth; } }
        int MinListWidth { get { return Math.Max(Theme.S(360), (_chips != null ? _chips.MinIconWidth : 0) + Theme.S(16)); } }
        int MinPreviewWidth { get { return Theme.S(250); } }
        int MaxPreviewWidth
        {
            get
            {
                int avail = ClientSize.Width - NavWidth - ComfortListWidth - Theme.S(16);
                int cap = Math.Max(Theme.S(Maximized ? 960 : 720), (int)(ClientSize.Width * 0.62));
                return Math.Max(MinPreviewWidth, Math.Min(cap, avail));
            }
        }
        int MaxNavWidth { get { return Math.Max(MinNavTextWidth, Math.Min(Theme.S(300), ClientSize.Width - PreviewWidth - MinListWidth - Theme.S(16))); } }
        int MinW { get { return NavWidth + ComfortListWidth + (PreviewForced ? MinPreviewWidth : 0) + Theme.S(24); } }
        int MinH { get { return Theme.S(420); } }
        int _emojiPreviewWidth, _symbolPreviewWidth;
        int PreviewWidth
        {
            get
            {
                if (!PreviewOn) return 0;
                if (_tabs.Selected >= TabEmoji)
                {
                    int customWidth = _tabs.Selected == TabSymbols ? _symbolPreviewWidth : _emojiPreviewWidth;
                    return customWidth > 0 ? Math.Min(MaxPreviewWidth, customWidth)
                        : Math.Max(MinPreviewWidth, Math.Min(Theme.S(320), ClientSize.Width / 4));
                }
                // limite pela lateral recolhida: usar NavWidth aqui faria NavWidth -> CanExpandNav -> PreviewWidth em laço infinito
                int max = Math.Max(MinPreviewWidth, Math.Min(Math.Max(Theme.S(Maximized ? 960 : 720), (int)(ClientSize.Width * 0.62)),
                    ClientSize.Width - MinNavWidth - ComfortListWidth - Theme.S(16)));
                int w = _store.Settings.PreviewW > 0 ? _store.Settings.PreviewW
                    : (int)(ClientSize.Width * (Maximized ? 0.38 : 0.33));
                if (_store.Settings.PreviewW <= 0) w = Math.Min(Theme.S(Maximized ? 760 : 600), w);
                return Math.Max(MinPreviewWidth, Math.Min(max, w));
            }
        }
        readonly SplitterBar _split = new SplitterBar();
        readonly SplitterBar _navSplit = new SplitterBar();
        int _splitStartW, _navSplitStartW;
        bool CanExpandNav { get { return ClientSize.Width - PreviewWidth - MinListWidth - Theme.S(16) >= MinNavTextWidth; } }
        /// <summary>
        /// Lateral travada na mesma largura das Configurações: no vidro, o cartão da lateral fica do mesmo
        /// tamanho do cartão lateral das Configurações; sem vidro, a barra tem a mesma largura.
        /// </summary>
        int NavWidth
        {
            get { return Theme.S(10) + MinNavTextWidth + Theme.S(10) / 2; } // margem + cartão da lateral + meio espaço
        }
        /// <summary>Divisória entre a lista e a prévia: só no Histórico e em Modelos (Emojis e Símbolos ficam sem ela).</summary>
        bool SplitWanted { get { return PreviewOn && _embedded == null; } }
        int ListWidth { get { return ClientSize.Width - PreviewWidth; } }
        bool _applyingSize;

        internal static Rectangle FitWithinWorkingArea(Rectangle area, Rectangle desired, Size minimum)
        {
            int width = Math.Min(area.Width, Math.Max(desired.Width, minimum.Width));
            int height = Math.Min(area.Height, Math.Max(desired.Height, minimum.Height));
            return new Rectangle(Math.Max(area.Left, Math.Min(desired.Left, area.Right - width)),
                Math.Max(area.Top, Math.Min(desired.Top, area.Bottom - height)), width, height);
        }

        Size LauncherSize(Rectangle area)
        {
            var settings = _store.Settings;
            int width = settings.PopupW > 0 ? settings.PopupW :
                Math.Max(PreviewWanted ? PreviewFitWidth : 0, Math.Min(Theme.S(PreviewWanted ? 1440 : 1040), (int)(area.Width * (PreviewWanted ? 0.60 : 0.46))));
            int height = settings.PopupH > 0 ? settings.PopupH :
                Math.Min(Theme.S(920), (int)(area.Height * 0.72));
            return new Size(Math.Max(MinW, Math.Min(width, area.Width)), Math.Max(MinH, height));
        }

        void FitToMonitor(Rectangle area, Rectangle desired)
        {
            bool wasApplying = _applyingSize;
            _applyingSize = true;
            MinimumSize = new Size(Math.Min(MinW, area.Width), Math.Min(MinH, area.Height));
            Bounds = FitWithinWorkingArea(area, desired, MinimumSize);
            _applyingSize = wasApplying;
            PerformLayout();
        }

        void ApplySize(Rectangle? workingArea = null)
        {
            _preview.Visible = PreviewOn && _embedded == null;
            if (Maximized && Visible) { PerformLayout(); return; }
            var area = workingArea ?? Screen.FromControl(this).WorkingArea;
            FitToMonitor(area, new Rectangle(Location, LauncherSize(area)));
            Invalidate(true);
        }

        int PreviewWidthFor(int w) { return Math.Max(Theme.S(240), Math.Min(Theme.S(560), (int)(w * 0.42))); }

        Point _moveStartLoc;
        Size _moveStartSize;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_QUERYENDSESSION)
            {
                if (SessionEnding != null) SessionEnding();
                m.Result = new IntPtr(1);
                return;
            }
            if (m.Msg == Native.WM_ENDSESSION)
            {
                if (m.WParam != IntPtr.Zero) RequestExternalShutdown();
                else if (SessionEndCancelled != null) SessionEndCancelled();
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == 0x0112 && ((int)m.WParam.ToInt64() & 0xFFF0) == 0xF020)
            {
                HidePopup();
                m.Result = IntPtr.Zero;
                return;
            }
            // Bloqueia ativação de menu do sistema ao pressionar Alt sozinho (SC_KEYMENU), evitando travamento/foco perdido
            if (m.Msg == 0x0112 && ((int)m.WParam.ToInt64() & 0xFFF0) == 0xF100) { m.Result = IntPtr.Zero; return; }
            if (CanResize && ResizeEdge.Handle(this, ref m)) return;
            if (m.Msg == 0x0231) { _moveStartLoc = Location; _moveStartSize = Size; }      // WM_ENTERSIZEMOVE
            if (m.Msg == 0x02E0)                                                          // WM_DPICHANGED: foi para outro monitor
            {
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                var rc = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Theme.SetScale(dpi / 96f);
                _applyingSize = true;
                var suggested = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
                var target = Screen.FromRectangle(suggested).WorkingArea;
                bool sizeUnchanged = Size == _moveStartSize;
                Rescale();
                FitToMonitor(target, Maximized ? target : suggested);
                if (sizeUnchanged) _moveStartSize = Size;
                _applyingSize = false;
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == 0x0232)
            {
                var area = Screen.FromControl(this).WorkingArea;
                bool resized = Size != _moveStartSize;
                var desired = Bounds;
                if (!resized && _store.Settings.PopupW == 0 && _store.Settings.PopupH == 0)
                    desired.Size = LauncherSize(area);
                FitToMonitor(area, Maximized ? area : desired);
                RememberBounds(resized);
                CaptureBackdrop();
            }                // WM_EXITSIZEMOVE
            else if (m.Msg == 0x0003 && Visible && _backdrop != null && (_animTimer == null || !_animTimer.Enabled)
                     && (DateTime.Now - _lastBackdrop).TotalMilliseconds > 90) CaptureBackdrop(); // WM_MOVE (arrastando)
        }

        /// <summary>Guarda tamanho e posição escolhidos pelo usuário (arrastar/redimensionar).</summary>
        void RememberBounds(bool resized)
        {
            if (_applyingSize || !Visible || Maximized) return;
            var st = _store.Settings;
            if (resized) { st.PopupW = Width; st.PopupH = Height; }
            if (Location != _moveStartLoc)
            {
                st.PopupMoved = true;
                st.PopupX = Left; st.PopupY = Top;
            }
            if (st.PopupPos == 3) { st.PopupX = Left; st.PopupY = Top; }
            if (DataChanged != null) DataChanged();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Tag = Theme.Glass ? "glass" : null;
            _histPanel.Tag = Theme.Glass ? null : "opaque"; // no vidro a lista deixa o acrílico do cartão aparecer
            LayoutWorkspace();
        }

        /// <summary>
        /// Disposição em cartões (estilo da área de trabalho): lateral inteira à esquerda; à direita a barra
        /// superior, a lista e a prévia lado a lado e a barra de status embaixo.
        /// </summary>
        void LayoutWorkspace()
        {
            int w = ClientSize.Width, h = ClientSize.Height, lw = ListWidth, navWidth = NavWidth;
            // Keep workspace rhythm steady while allowing more breathing room on wide windows.
            int density = Math.Max(0, Math.Min(4, (w - Theme.S(900)) / Theme.S(240)));
            int pad = Theme.S(10 + density), gap = Theme.S(10 + density);
            _cardSide = new Rectangle(pad, pad, Math.Max(Theme.S(40), navWidth - pad - gap / 2), Math.Max(0, h - pad * 2));
            int mainX = _cardSide.Right + gap, mainW = Math.Max(Theme.S(60), w - pad - mainX);
            _cardTool = new Rectangle(mainX, pad, mainW, Theme.S(54));
            _cardStatus = new Rectangle(mainX, h - pad - Theme.S(34), mainW, Theme.S(34));
            int top = _cardTool.Bottom + gap, bottom = _cardStatus.Top - gap;
            int cardH = Math.Max(0, bottom - top);

            _header.Bounds = _cardTool;
            _status.Bounds = _cardStatus;
            _sidebar.Bounds = _cardSide;
            _side.SetBounds(0, 0, _sidebar.Width, _sidebar.Height);
            _navSplit.Visible = false;
            if (_embedded != null)
            {
                _cardSettingsSide = _cardSide;
                _cardList = _cardPreview = Rectangle.Empty;
                _cardEmbed = new Rectangle(mainX, top, mainW, cardH);
                _embedded.Bounds = Rectangle.Inflate(_cardEmbed, -Theme.S(6), -Theme.S(6));
                _split.Visible = false;
                _search.Visible = false;
                Invalidate(false);
                return;
            }
            _search.Visible = true;
            _search.BringToFront();

            int listRight = PreviewOn ? lw - gap / 2 : w - pad;
            _cardList = new Rectangle(mainX, top, Math.Max(Theme.S(60), listRight - mainX), cardH);
            _cardPreview = PreviewOn ? new Rectangle(lw + gap / 2, top, Math.Max(0, w - pad - (lw + gap / 2)), cardH) : Rectangle.Empty;

            // lista: título e contagem no topo do cartão, depois os itens
            var inner = Rectangle.Inflate(_cardList, -Theme.S(6), -Theme.S(6));
            _heading.SetBounds(_cardList.X + 1, _cardList.Y + Theme.S(4), Math.Max(1, _cardList.Width - 2), Theme.S(58));
            bool templates = _tabs.Selected == TabTemplates;
            bool topActions = templates && _heading.Width >= Theme.S(380);
            _newFolder.Visible = _newTemplate.Visible = topActions;
            int actionWidth = Math.Min(Theme.S(155), Math.Max(Theme.S(108), (_heading.Width - Theme.S(117)) / 2));
            _newTemplate.SetBounds(_heading.Width - actionWidth - Theme.S(12), Theme.S(11), actionWidth, Theme.S(34));
            _newFolder.SetBounds(_newTemplate.Left - actionWidth - Theme.S(8), Theme.S(11), actionWidth, Theme.S(34));
            _heading.TrailingInset = topActions ? actionWidth * 2 + Theme.S(24) : 0;
            _heading.Invalidate();
            int fh = _tabs.Selected == TabHistory || topActions ? 0 : Theme.S(42);
            _footer.SetBounds(inner.X, inner.Bottom - fh, inner.Width, fh);
            int searchInset = Theme.S(10);
            _search.SetBounds(inner.X + searchInset, _heading.Bottom, Math.Max(1, inner.Width - searchInset * 2), Theme.S(38));
            int ct = _search.Bottom + gap;
            var content = new Rectangle(inner.X, ct, inner.Width, Math.Max(0, _footer.Top - ct));
            _histPanel.Bounds = content; _tplPanel.Bounds = content; _emojiPanel.Bounds = content;

            _preview.Visible = PreviewOn && _embedded == null;
            if (_previewWasOn != PreviewOn) { _previewWasOn = PreviewOn; if (_embedded == null) UpdateFooter(); }
            if (PreviewOn) _preview.Bounds = new Rectangle(_cardPreview.X, _cardPreview.Y, _cardPreview.Width, _cardPreview.Height + Theme.S(4)); // + espaço da sombra
            _split.Visible = SplitWanted;
            _split.SetBounds(lw - _split.Width / 2, top, _split.Width, cardH);
            _split.BringToFront();
            Invalidate(false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            if (!Theme.Glass)
            {
                if (_cardSide.Width > 4 && _cardSide.Height > 4)
                    Theme.FillAndDrawRound(g, Theme.Surface, Theme.Border, _cardSide, Theme.Sf(12));
                foreach (var card in new[] { _cardTool, _cardStatus, _embedded == null ? _cardList : _cardEmbed, _embedded == null ? _cardPreview : Rectangle.Empty })
                    if (card.Width > 4 && card.Height > 4) Theme.FillAndDrawRound(g, Theme.Bg, Theme.Border, card, Theme.Sf(12));
            }
            Theme.DrawWindowRim(g, Size, Theme.AcrylicOn && Native.IsRounded(Handle), Native.IsRounded(Handle) ? Theme.S(8) : 0);
        }

        // ---------------- Exibição ----------------
        bool _preparingOpen;
        bool _workspaceLoaded;
        int _openSequence;

        public void ShowAt(Point anchor, bool centered) { ShowAt(anchor, centered, true); }

        public void ShowAt(Point anchor, bool centered, bool animate0) { ShowAt(anchor, centered, animate0, true); }

        internal void ShowAt(Point anchor, bool centered, bool animate0, bool attachInput)
        {
            var st = _store.Settings;
            int sequence = ++_openSequence;
            bool deferContent = !_workspaceLoaded && _embedded == null;
            SuspendLayout();
            _preparingOpen = true;
            try
            {
                _search.Box.Clear();
                _histStack.Clear();
                _histBrowseClip = null;
                if (_embedded == null)
                    _tabs.Selected = Math.Max(0, Math.Min(3, st.LastTab));
            }
            finally { _preparingOpen = false; }
            var savedPosition = new Point(st.PopupX, st.PopupY);
            var savedArea = Rectangle.Empty;
            if ((st.PopupMoved || st.PopupPos == 3) && st.PopupX != int.MinValue && st.PopupY != int.MinValue)
            {
                var headerPoint = new Point(st.PopupX + 40, st.PopupY + 20);
                var screen = Screen.AllScreens.FirstOrDefault(monitor => monitor.WorkingArea.Contains(headerPoint));
                if (screen != null) savedArea = screen.WorkingArea;
            }
            {
                // nitidez: usa a escala do monitor onde a janela vai abrir
                var probe = savedArea.IsEmpty ? anchor : new Point(savedPosition.X + 40, savedPosition.Y + 20);
                float sc = Native.ScaleAt(probe);
                if (Math.Abs(sc - Theme.Scale) > 0.01f) { Theme.SetScale(sc); Rescale(); }
            }
            if (st.PopupMaximized)
            {
                var swa = savedArea.IsEmpty ? Screen.FromPoint(anchor).WorkingArea : savedArea;
                _applyingSize = true;
                MaximumSize = Size.Empty;
                MinimumSize = new Size(MinW, MinH);
                _preview.Visible = PreviewOn;
                Bounds = swa;
                _applyingSize = false;
            }
            else
            {
                var wa = savedArea.IsEmpty ? Screen.FromPoint(anchor).WorkingArea : savedArea;
                ApplySize(wa);
                int x, y;
                if (!savedArea.IsEmpty)
                {
                    x = Math.Max(savedArea.Left, Math.Min(savedPosition.X, savedArea.Right - Width));
                    y = Math.Max(savedArea.Top, Math.Min(savedPosition.Y, savedArea.Bottom - Height));
                }
                else if (centered) { x = wa.Left + (wa.Width - Width) / 2; y = wa.Top + (wa.Height - Height) / 2; }
                else
                {
                    x = Math.Max(wa.Left + 8, Math.Min(anchor.X - Theme.S(60), wa.Right - Width - 8));
                    y = anchor.Y + 12;
                    if (y + Height > wa.Bottom - 8) y = Math.Max(wa.Top + 8, anchor.Y - Height - 24);
                }
                FitToMonitor(wa, new Rectangle(new Point(x, y), Size));
            }
            if (_embedded == null)
            {
                if (!_store.Folders.Contains(_folder)) _folder = "";
                if (!deferContent) ShowTab();
            }
            _header.Maximized = st.PopupMaximized;
            ResumeLayout(true);
            if (!IsHandleCreated) CreateHandle();
            if (_embedded == null) CaptureBackdrop(); // lê o fundo antes de aparecer
            if (Opacity < 1) Opacity = 1;
            Show();
            Native.SetCorners(Handle, !st.PopupMaximized);
            Activate();
            ActivateForeground(attachInput);
            if (_embedded != null) _embedded.SelectNextControl(_embedded, true, true, true, true);
            else _search.Box.Focus();
            if (deferContent)
            {
                // Desenha a janela antes de montar a primeira lista na thread da interface.
                Update();
                BeginInvoke(new Action(() =>
                {
                    if (sequence == _openSequence && Visible && !_workspaceLoaded && _embedded == null)
                        ShowTab();
                }));
            }
        }

        void ActivateForeground(bool attachInput)
        {
            if (!Native.IsWindows || Native.GetForegroundWindow() == Handle) return;
            if (!Native.SetForegroundWindow(Handle) && attachInput) Native.ForceForeground(Handle);
        }

        public void BringToFrontNow(bool attachInput = true)
        {
            if (!Visible) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            ActivateForeground(attachInput);
            if (_embedded == null) _search.Box.Focus();
        }

        public void ApplyWindowOptions() { TopMost = _store.Settings.AlwaysOnTop; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.CloseReason != CloseReason.UserClosing || _allowExternalClose) return;
            e.Cancel = true;
            HidePopup();
        }

        bool _allowExternalClose;
        public event Action ExternalShutdownRequested;
        /// <summary>Windows perguntando se pode desligar (ainda dá tempo de salvar) e desligamento cancelado.</summary>
        public event Action SessionEnding, SessionEndCancelled;

        internal static string SearchSummary(int shown, int total, string filter)
        {
            return filter != null ? I18n.F(total == 1 ? "{0} de {1} item · {2}" : "{0} de {1} itens · {2}", shown, total, filter)
                : I18n.F(total == 1 ? "{0} de {1} item" : "{0} de {1} itens", shown, total);
        }

        internal static string HistorySummary(int total, int pinned)
        {
            return I18n.F(total == 1 ? "{0} item" : "{0} itens", total) + " · " + I18n.F(pinned == 1 ? "{0} fixado" : "{0} fixados", pinned);
        }

        void RequestExternalShutdown()
        {
            if (_allowExternalClose) return;
            _allowExternalClose = true;
            if (ExternalShutdownRequested != null) ExternalShutdownRequested();
        }

        public void HidePopup()
        {
            if (!Visible) return;
            if (_settings != null) _settings.Finish(false);
            Hide();
            DropBackdrop();                 // o fundo acrílico é refeito ao abrir de novo
            EmojiData.Touch();              // emojis saem da memória se a janela ficar fechada
        }

        System.Windows.Forms.Timer _animTimer;
        /// <summary>Abre com esmaecer + leve deslize para cima (~140 ms).</summary>
        void AnimateIn(int finalTop)
        {
            if (_animTimer != null) { _animTimer.Stop(); _animTimer.Dispose(); }
            var start = DateTime.Now;
            int fromTop = Top;
            _animTimer = new System.Windows.Forms.Timer { Interval = 10 };
            _animTimer.Tick += (s, e) =>
            {
                double t = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / 140.0);
                double ease = 1 - Math.Pow(1 - t, 3);
                Opacity = ease;
                Top = fromTop + (int)Math.Round((finalTop - fromTop) * ease);
                if (t >= 1) { _animTimer.Stop(); Opacity = 1; Top = finalTop; }
            };
            _animTimer.Start();
        }

        void ShowTab()
        {
            if (_embedded != null) return;
            int t = _tabs.Selected;
            if (t >= TabEmoji)
            {
                EmojiData.Prewarm();
                EmojiData.Touch();
            }
            UpdateSidebar();
            _footer.Visible = t != TabHistory;
            PerformLayout();
            _histPanel.Visible = t == TabHistory;
            _tplPanel.Visible = t == TabTemplates;
            _emojiPanel.Visible = t >= TabEmoji;
            _newFolder.Text = I18n.T("Nova pasta");
            _newTemplate.Text = I18n.T("Novo modelo");
            _search.Placeholder = I18n.T(t == TabHistory ? "Buscar no histórico…" : t == TabTemplates ? "Buscar em todos os modelos…" : t == TabEmoji ? "Buscar emoji (ex.: coração, risada, festa)…" : "Buscar símbolo (ex.: seta, grau, euro)…");
            _search.Box.AccessibleName = _search.Placeholder;
            _grid.AccessibleName = I18n.T(t == TabSymbols ? "Símbolos" : "Emojis");
            _cats.AccessibleName = _grid.AccessibleName;
            _searchCue.Text = _search.Placeholder; if (_search.Box.IsHandleCreated) Native.SetCueBanner(_search.Box.Handle, _search.Placeholder); _searchCue.Bounds = _search.Box.Bounds;
            _searchCue.BackColor = _search.Box.BackColor; _searchCue.ForeColor = Theme.SubText;
            _searchCue.Visible = !_search.Box.Focused && _search.Box.TextLength == 0;
            Refilter();
            _workspaceLoaded = true;
            _search.Box.Focus();
        }

        public void RefreshData() { if (Visible) Refilter(true); else UpdateBadges(); }

        void UpdateBadges()
        {
            _tabs.Badges = new string[0];
            _tabs.Invalidate();
        }

        bool _waitingForEmojiIndex;
        async void FinishCatalogLoad()
        {
            _waitingForEmojiIndex = true;
            try { await EmojiData.PrepareIndexAsync(); }
            catch
            {
                if (!IsDisposed && _tabs.Selected >= TabEmoji)
                {
                    _grid.EmptyText = I18n.T("Nada encontrado");
                    _grid.Invalidate();
                }
                return;
            }
            finally { _waitingForEmojiIndex = false; }
            if (!IsDisposed && Visible && _embedded == null && _tabs.Selected >= TabEmoji) Refilter();
        }

        void Refilter(bool keep = false)
        {
            if (_tabs.Selected >= TabEmoji && !EmojiData.Loaded)
            {
                _cats.Visible = false;
                _grid.EmptyText = I18n.T("Carregando…");
                if (!_waitingForEmojiIndex)
                {
                    _grid.SetSections(new List<EmojiSection>());
                    FinishCatalogLoad();
                }
                return;
            }
            string q = _search.Box.Text.Trim();
            var words = EmojiData.Normalize(q).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Func<string, bool> match = s => { var n = EmojiData.Normalize(s ?? ""); return words.All(w => n.Contains(w)); };
            int t = _tabs.Selected;

            if (t == TabHistory)
            {
                if (IsBrowsingHistoryFolder)
                {
                    _chips.Visible = false;
                    _histCrumb.Visible = true;
                    _histCrumb.Path = string.Join("/", _histStack.Select(x => x.Key).ToArray());
                    _histCrumb.Invalidate();
                    var entries = GetHistoryFolderEntries(words);
                    _history.EmptyTitle = I18n.T(words.Length > 0 ? "Nada encontrado nesta pasta" : "Pasta vazia");
                    _history.EmptyText = words.Length > 0 ? "" : I18n.T("Pressione Backspace ou clique em “Histórico” para voltar.");
                    _history.SetItems(entries, keep);
                }
                else
                {
                    _histCrumb.Visible = false;
                    _chips.Visible = false; // os tipos ficam na lateral
                    var all = _store.History.Where(h => h.Pinned).Concat(_store.History.Where(h => !h.Pinned))
                        .Where(h => !h.IsEmojiOrSymbol)
                        .Where(h => words.Length == 0 || words.All(w => h.SearchText.Contains(w))).ToList();
                    // só mostra os filtros que têm itens (mais o "Tudo" e o filtro atual)
                    var counts = all.GroupBy(h => h.Type.Filter).ToDictionary(gr => gr.Key, gr => gr.Count());
                    _chipKeys = ClipTypes.Filters.Select(f => f[0]).Where(k => k == "" || k == _filterKey || counts.ContainsKey(k)).ToList();
                    _chips.Labels = _chipKeys.Select(k => I18n.T(ClipTypes.Filters.First(f => f[0] == k)[1])).ToArray();
                    _chips.Colors = _chipKeys.Select(ClipTypes.FilterColor).ToArray();
                    _chips.Glyphs = _chipKeys.Select(ClipTypes.FilterGlyph).ToArray();
                    _chips.Counts = _chipKeys.Select(k => k == "" ? all.Count : (counts.ContainsKey(k) ? counts[k] : 0)).ToArray();
                    _chips.SetSelectedSilently(Math.Max(0, _chipKeys.IndexOf(_filterKey)));
                    _chips.UpdateHeight();
                    string fk = _filterKey;
                    var order = SideTypeOrder();
                    if (fk != "" && fk != WorkspaceSidebar.PinnedKey && order.Any(o => o.Key == fk && o.Value)) fk = _filterKey = ""; // tipo oculto: volta a mostrar tudo
                    _side.Types = order.Where(o => !o.Value)
                        .Select(o => new SideType { Key = o.Key, Name = SideTypeName(o.Key), Color = ClipTypes.FilterColor(o.Key), Count = counts.ContainsKey(o.Key) ? counts[o.Key] : 0 }).ToList();
                    var hist = all.Where(h => fk == "" || (fk == WorkspaceSidebar.PinnedKey ? h.Pinned : h.Type.Filter == fk)).Cast<object>().ToList();
                    int historyCount = hist.Count;
                    // busca também emojis e símbolos: entram depois dos primeiros itens, visíveis sem rolar até o fim
                    if (words.Length > 0)
                    {
                        var hits = EmojiSymbolHits(q).Cast<object>().ToList();
                        if (hits.Count > 0) hist.InsertRange(Math.Min(hist.Count, 6), hits);
                    }
                    int total = _store.History.Count(h => !h.IsEmojiOrSymbol), pinned = _store.History.Count(h => h.Pinned && !h.IsEmojiOrSymbol);
                    _heading.Title = I18n.T("Histórico");
                    string filterName = fk == "" ? null : fk == WorkspaceSidebar.PinnedKey ? I18n.T("Itens fixados") : I18n.T(ClipTypes.Filters.First(f => f[0] == fk)[1]);
                    _heading.Subtitle = filterName != null || words.Length > 0 ? SearchSummary(historyCount, total, filterName)
                        : HistorySummary(total, pinned);
                    _history.EmptyTitle = I18n.T(words.Length > 0 || fk != "" ? "Nada encontrado" : "Nada copiado ainda");
                    _history.EmptyText = words.Length > 0 || fk != "" ? "" : I18n.T("Tudo o que você copiar (Ctrl+C) aparece aqui.");
                    _history.SetItems(hist, keep);
                }
            }
            else if (t == TabTemplates)
            {
                List<object> items;
                if (words.Length > 0)
                {
                    items = _store.Folders.Where(f => match(Store.LeafName(f))).Select(f => (object)new FolderRef(f))
                        .Concat(_store.Templates.Where(x => words.All(w => x.SearchText.IndexOf(w, StringComparison.Ordinal) >= 0)).Cast<object>()).ToList();
                    _crumb.Visible = false;
                }
                else
                {
                    items = _store.ChildFolders(_folder).Select(f => (object)new FolderRef(f))
                        .Concat(_store.Templates.Where(x => (x.Folder ?? "") == _folder).Cast<object>()).ToList();
                    _crumb.Visible = true;
                    _crumb.Path = _folder;
                    _crumb.Invalidate();
                }
                _templates.EmptyTitle = I18n.T(words.Length > 0 ? "Nada encontrado" : (_folder.Length > 0 ? "Pasta vazia" : "Nenhum modelo"));
                _templates.EmptyText = words.Length > 0 ? "" : I18n.T("Modelos são textos fixos que você cola com um clique. Use “+ Modelo” ou “+ Pasta” aqui embaixo.");
                _heading.Title = I18n.T("Modelos");
                _heading.Subtitle = I18n.F("{0} modelos · {1} pastas", _store.Templates.Count, _store.Folders.Count);
                _templates.SetItems(items, keep);
            }
            else if (t == TabEmoji) { BuildEmojiSections(q, keep); _heading.Title = I18n.T("Emojis"); _heading.Subtitle = I18n.T("Clique para inserir · botão direito: tons de pele"); }
            else { BuildSymbolSections(q, keep); _heading.Title = I18n.T("Símbolos"); _heading.Subtitle = I18n.T("Setas, matemática, moedas, marcas e mais"); }
            if (t != TabHistory) _side.Types = new List<SideType>();
            _heading.Invalidate();
            UpdateSidebar();

            UpdateBadges();
            UpdateFooter();
            SyncPreview();
        }

        /// <summary>Emojis e símbolos que casam com o termo, como itens injetados na busca.</summary>
        List<EmojiResult> EmojiSymbolHits(string q)
        {
            var result = new List<EmojiResult>();
            if (string.IsNullOrWhiteSpace(q)) return result;
            int tone = _store.Settings.SkinTone;
            try
            {
                EmojiData.Load();
                foreach (var e in EmojiData.Search(q, tone))
                    result.Add(new EmojiResult { Kind = ClipKind.Text, Text = e.Char, Source = e.Label ?? "", Entry = e, IsSymbol = false, Time = DateTime.Now });
                foreach (var e in SymbolData.Search(q))
                    result.Add(new EmojiResult { Kind = ClipKind.Text, Text = e.Char, Source = e.Label ?? "", Entry = e, IsSymbol = true, Time = DateTime.Now });
            }
            catch { }
            return result;
        }

        List<EmojiSection> _catalogSections = new List<EmojiSection>();
        int _emojiCategory = -1, _symbolCategory = -1;

        void SelectCategory(int index)
        {
            if (index < 0 || index >= _catalogSections.Count) return;
            if (_tabs.Selected == TabEmoji) _emojiCategory = index;
            else _symbolCategory = index;
            RenderCategory(index, false);
            _search.Box.Focus();
        }

        void RenderCategory(int index, bool keep)
        {
            var current = _catalogSections[index];
            var result = new List<EmojiSection>();
            var recent = _catalogSections[0];
            if (_tabs.Selected == TabSymbols && index == 0)
            {
                _grid.SetSections(_catalogSections.Where(section => section.Items.Count > 0).ToList(), keep);
                return;
            }
            if (index > 0 && recent.Items.Count > 0 && !recent.Wide) result.Add(recent);
            result.Add(current.SingleRow ? new EmojiSection { Title = current.Title, Items = current.Items, Wide = current.Wide } : current);
            _grid.SetSections(result, keep);
        }

        void SetCatalog(List<EmojiSection> sections, List<EmojiSection> searchResults, bool symbols, bool keep)
        {
            _cats.Visible = searchResults == null && sections.Count > 0;
            _grid.EmptyText = I18n.T(symbols ? "Nenhum símbolo encontrado" : "Nada encontrado");
            if (searchResults != null || sections.Count == 0)
            {
                _grid.SetSections(searchResults ?? sections, keep);
                return;
            }
            _catalogSections = sections;
            int index = symbols ? _symbolCategory : _emojiCategory;
            if (index < 0 || index >= sections.Count) index = symbols ? 0 : Math.Min(1, sections.Count - 1);
            _cats.Names = sections.Select(section => section.Title).ToList();
            _cats.Icons = sections.Select((section, i) => i == 0 ? null :
                symbols ? SymbolData.CategoryIcon(section) : section.Items.FirstOrDefault()).ToList();
            _cats.AllCategoriesFirst = symbols;
            if (symbols) _cats.Names[0] = I18n.T("Todos");
            _cats.WorkspaceStyle = true;
            _cats.WrapHorizontal = symbols;
            _cats.RefreshHorizontalLayout();
            _cats.Current = index;
            _cats.Invalidate();
            RenderCategory(index, keep);
        }

        void BuildEmojiSections(string q, bool keep)
        {
            if (q.Length > 0)
                SetCatalog(null, new List<EmojiSection> { new EmojiSection { Title = I18n.F("Resultados para “{0}”", q), Items = EmojiData.Search(q, _store.Settings.SkinTone) } }, false, keep);
            else SetCatalog(EmojiData.Browse(_store.Settings, true).Where((section, index) => index != 1).ToList(), null, false, keep);
        }

        void BuildSymbolSections(string q, bool keep)
        {
            if (q.Length > 0)
            {
                var hits = SymbolData.Search(q);
                var sections = new List<EmojiSection>();
                var plain = hits.Where(h => !SymbolData.IsKaomoji(h.Char)).ToList();
                var wide = hits.Where(h => SymbolData.IsKaomoji(h.Char)).ToList();
                if (plain.Count > 0) sections.Add(new EmojiSection { Title = I18n.T("Símbolos"), Items = plain });
                if (wide.Count > 0) sections.Add(new EmojiSection { Title = "Kaomoji", Items = wide, Wide = true });
                SetCatalog(null, sections, true, keep);
                return;
            }
            var catalog = new List<EmojiSection> { SymbolData.RecentSection(_store.Settings) };
            catalog.AddRange(SymbolData.GroupedSections(new Dictionary<int, string>(), catalog.Count));
            SetCatalog(catalog, null, true, keep);
        }

        static List<string> Recents(string raw, char sep)
        {
            return (raw ?? "").Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        void SyncPreview()
        {
            int t = _tabs.Selected;
            object item = t == TabHistory ? (_history.Multi.Count > 1 ? new MultiSel(MultiItems()) : _history.SelectedItem) : t == TabTemplates ? _templates.SelectedItem : (object)_grid.SelectedEmoji;
            bool wasOn = PreviewOn;
            var image = t == TabHistory ? item as ClipItem : null;
            _imagePreview = ImagePreview.CanShow(image);
            _preview.Item = item;
            bool show = _embedded == null && PreviewOn;
            _preview.Visible = show;
            if (wasOn != PreviewOn && _embedded == null)
            {
                if (Maximized) PerformLayout();
                else FitToMonitor(Screen.FromControl(this).WorkingArea, Bounds);
                UpdateFooter();
            }
            if (t >= TabEmoji) { _footer.Emoji = _grid.SelectedEmoji; _footer.Invalidate(); }
            UpdateToolbar();
        }

        void UpdateFooter()
        {
            int t = _tabs.Selected;
            _footer.Emoji = t >= TabEmoji && !PreviewOn ? _grid.SelectedEmoji : null;
            _footer.ShowEmojiName = !PreviewOn;
            _footer.Buttons.Clear();
            if (t == TabTemplates)
            {
                _footer.Buttons.Add(new FooterButton { Id = "newtpl", Text = I18n.T("+ Modelo"), Primary = true });
                _footer.Buttons.Add(new FooterButton { Id = "newfolder", Text = I18n.T("+ Pasta") });
            }
            if (t == TabHistory) _footer.Hint = I18n.T("Duplo clique/Enter colar · Ctrl+clique seleciona vários");
            else if (t == TabTemplates) _footer.Hint = I18n.T(_search.Box.Text.Length > 0 ? "Duplo clique ou Enter: colar/abrir · Ctrl+M mover" : "Arraste um modelo para uma pasta · Ctrl+M mover · ⌫ voltar");
            else if (t == TabEmoji) _footer.Hint = I18n.T("Enter inserir · botão direito: tons de pele");
            else _footer.Hint = I18n.T("Enter inserir · Tab trocar aba");
            _footer.AccessibleName = _footer.Hint;
            _footer.Invalidate();
        }

        void OnFooterButton(string id)
        {
            if (id == "settings") { if (OpenSettings != null) OpenSettings(); }
            else if (id == "capture" && CaptureRequested != null) CaptureRequested();
            else if (id == "newtpl") EditTemplateDialog(null, null, _folder);
            else if (id == "newfolder") NewFolder();
        }

        List<ClipItem> MultiItems() { return _history.Multi.OfType<ClipItem>().Where(x => !(x is EmojiResult)).ToList(); }
        bool HasMulti { get { return _tabs.Selected == TabHistory && _history.Multi.Count > 1 && MultiItems().Count > 1; } }

        /// <summary>Clique num item: garante que o painel lateral esteja aberto.</summary>
        void EnsurePreview()
        {
            SyncPreview();
            if (!PreviewWanted) TogglePreview(); // janela estreita não alarga a cada clique
            _search.Box.Focus();
        }

        void OnPreviewAction(string id)
        {
            switch (id)
            {
                case "paste": Choose(PasteMode.Auto); break;
                case "copy": Choose(PasteMode.CopyOnly); break;
                case "pin": TogglePin(); break;
                case "fav":
                {
                    var em = _preview.Item as EmojiEntry;
                    if (em != null && !em.IsText)
                    {
                        var key = (em.Parent ?? em).Char;
                        var favs = Recents(_store.Settings.FavEmojis, '|');
                        if (!favs.Remove(key)) favs.Insert(0, key);
                        _store.Settings.FavEmojis = string.Join("|", favs.Take(24));
                        if (DataChanged != null) DataChanged();
                        Refilter(true);
                        _preview.Item = em;
                    }
                    break;
                }
                case "plain": { var it = _history.SelectedItem as ClipItem; if (it != null && it.Kind == ClipKind.Text && PasteClip != null) PasteClip(it, PasteMode.Auto); } break;
                case "pasteas":
                {
                    var it = _history.SelectedItem as ClipItem;
                    if (it == null) break;
                    // "Colar como…": as transformações de texto (maiúsculas, sem acentos, uma linha…) num menu
                    _menu.Items.Clear();
                    var transforms = TransformMenu(() => it.Text, it);
                    var items = transforms.DropDownItems.Cast<ToolStripItem>().ToList();
                    foreach (var mi in items) _menu.Items.Add(mi);
                    _menu.Show(Cursor.Position);
                    return;
                }
                case "clearsel": _history.ClearMulti(); break;
                case "reveal": { var it = _history.SelectedItem as ClipItem; if (it != null) { it.Reveal = !it.Reveal; Refilter(true); } } break;
                case "delete": DeleteSelected(); break;
                case "edit": if (_tabs.Selected == TabHistory) EditHistoryText(); else EditSelectedTemplate(); break;
                case "open": Choose(PasteMode.Auto); break;
                case "move": MoveSelectedWithPicker(); break;
                case "view": if (_history.SelectedItem is ClipItem) RunModal(() => { using (var v = new ImageViewer((ClipItem)_history.SelectedItem)) v.ShowDialog(this); return 0; }); break;
                case "more":
                    if (_tabs.Selected == TabHistory && _history.SelectedIndex >= 0) ShowHistoryMenu(Cursor.Position);
                    else if (_tabs.Selected == TabTemplates && _templates.SelectedIndex >= 0) ShowTemplateMenu(Cursor.Position);
                    break;
            }
            if (Visible) _search.Box.Focus();
        }

        internal void TogglePreview()
        {
            var st = _store.Settings;
            int curW = Width;
            if (Maximized)
            {
                st.ShowPreview = !st.ShowPreview;
                _preview.Visible = PreviewOn; PerformLayout(); Invalidate(true);
                UpdateFooter(); SyncPreview();
                if (DataChanged != null) DataChanged();
                return;
            }
            // ligada mas escondida por falta de espaço: só alarga
            if (st.ShowPreview && !PreviewFits) st.PopupW = PreviewFitWidth;
            else
            {
                st.ShowPreview = !st.ShowPreview;
                // ajusta a largura salva: abre/fecha o espaço do painel
                st.PopupW = st.ShowPreview ? Math.Max(PreviewFitWidth, curW + PreviewWidthFor(curW + Theme.S(330))) : Math.Max(Theme.S(360), curW - PreviewWidthFor(curW));
            }
            ApplySize();
            if (_animTimer != null) { _animTimer.Stop(); }
            if (Opacity < 1) Opacity = 1;
            var wa = Screen.FromControl(this).WorkingArea;
            if (Right > wa.Right - 8) Left = Math.Max(wa.Left + 8, wa.Right - 8 - Width);
            UpdateFooter();
            SyncPreview();
            if (DataChanged != null) DataChanged();
        }

    }
}
