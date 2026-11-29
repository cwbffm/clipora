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
        readonly Label _searchCue = new Label { Tag = "searchCue" };
        readonly SearchBox _search = new SearchBox(true);
        readonly PopupHeader _header = new PopupHeader { Tag = "glass" };
        readonly TabStrip _tabs = new TabStrip();
        readonly EdgePanel _sidebar = new EdgePanel { Tag = "glass", UseBackdrop = true };
        readonly SideNav _nav = new SideNav { ShowBrand = false };
        readonly DarkButton _captureNav = new DarkButton { Text = I18n.T("Captura de tela"), Glyph = "\uE722", Tag = "surface" };
        readonly DarkButton _settingsNav = new DarkButton { Text = I18n.T("Configurações"), Glyph = Theme.GSettings, Tag = "surface" };
        readonly ToolTip _navTip = new ToolTip();
        readonly ItemList _history = new ItemList { ExtraRowGap = 2 };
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
        readonly EmojiCategoryBar _cats = new EmojiCategoryBar { Vertical = true, DrawEdge = false, Tag = "glass" };
        readonly EmojiGrid _grid = new EmojiGrid();
        readonly PreviewPane _preview;
        readonly Footer _footer = new Footer();
        readonly ContextMenuStrip _menu = new ContextMenuStrip();
        string _folder = "";

        public PopupForm(Store store)
        {
            _store = store;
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
            _search.ShowShortcutBadge = true;
            _search.SuppressNativeCue = true;
            _search.GhostBorder = true;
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
            _nav.Items = _tabs.Tabs;
            _nav.Glyphs = new[] { "clock", "folder", "emoji", "symbols" };
            _nav.ShowToggle = false; // a lateral não vira só ícones: a largura segue os nomes do idioma
            _nav.Changed += index => _tabs.Selected = index;
            _nav.ToggleRequested += () =>
            {
                _navCollapsed = !_nav.CompactIcons;
                if (!_navCollapsed && _store.Settings.SidebarW < MinNavTextWidth)
                    _store.Settings.SidebarW = 0;
                PerformLayout();
                Invalidate(true);
            };
            _captureNav.Text = I18n.T("Captura de tela");
            _settingsNav.Text = I18n.T("Configurações");
            _captureNav.Click += (sender, e) => OnFooterButton("capture");
            _settingsNav.Click += (sender, e) => OnFooterButton("settings");
            I18n.Changed += ApplyLanguage;
            _sidebar.Controls.AddRange(new Control[] { _nav, _captureNav, _settingsNav });
            Controls.Add(_sidebar);

            _history.ItemHeight = Theme.S(Theme.Compact ? 36 : 58);
            _history.EmptyTitle = I18n.T("Nada copiado ainda");
            _history.EmptyText = I18n.T("Tudo o que você copiar (Ctrl+C) aparece aqui.");
            _history.DrawItem = DrawHistoryItem;
            _history.Activated += i => Choose(PasteMode.Auto);
            _history.Clicked += i => EnsurePreview();
            _history.AllowMulti = true;
            _history.MultiChanged += () => { if (_history.Multi.Count > 1 && !PreviewOn) TogglePreview(); SyncPreview(); };
            _history.RightClicked += (i, p) => ShowHistoryMenu(_history.PointToScreen(p));
            _history.SelectionChanged += SyncPreview;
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

            _templates.ItemHeight = Theme.S(Theme.Compact ? 40 : 58);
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

            // categorias de emojis e símbolos ficam na lateral, logo abaixo das abas; o quadro mostra só a grade
            _cats.MaxColumns = 8;
            _cats.GridRowHeight = 32;
            _cats.CellWidth = 32;
            _cats.Visible = false;
            _sidebar.Controls.Add(_cats);
            _grid.Dock = DockStyle.Fill;
            _emojiPanel.Controls.Add(_grid);

            _cats.Picked += i => _grid.ScrollToSection(i);
            _grid.SectionChanged += i => _cats.Current = i;
            _grid.Chosen += e => ChooseEmoji(e, PasteMode.Auto);
            _grid.HoverChanged += e => { if (_tabs.Selected >= TabEmoji) { _preview.Item = e; _footer.Emoji = e; _footer.Invalidate(); } };
            _grid.VariantsRequested += ShowVariants;

            _preview.ToneChanged += t => { _store.Settings.SkinTone = t; Changed(); };
            _preview.ActionClicked += OnPreviewAction;
            _preview.SeparatorChanged += () => { if (DataChanged != null) DataChanged(); };
            _preview.ImageOpen += it => RunModal(() => { using (var v = new ImageViewer(it)) v.ShowDialog(this); return 0; });
            _header.CloseClicked += HidePopup;
            _header.BackClicked += () => { if (_settings != null) _settings.GoBack(); };
            _header.MinimizeClicked += HidePopup;
            _split.Dragged += dx => { if (_splitStartW == 0) _splitStartW = PreviewWidth; int maxP = MaxPreviewWidth; _store.Settings.PreviewW = Math.Max(MinPreviewWidth, Math.Min(maxP, _splitStartW - dx)); PerformLayout(); Update(); };
            _split.DragEnded += () => { _splitStartW = 0; if (DataChanged != null) DataChanged(); };
            _split.Reset += () => { _store.Settings.PreviewW = 0; PerformLayout(); Invalidate(true); if (DataChanged != null) DataChanged(); };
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
            _tabs.Visible = false;
            Controls.Add(_tabs);
            Controls.Add(_search);
            Controls.Add(_header);

            _search.Box.TextChanged += (s, e) => Refilter();
            _tabs.TabChanged += i => { _store.Settings.LastTab = i; ShowTab(); };

            _menu.Renderer = new DarkMenuRenderer();
            _menu.ShowImageMargin = false;
            _menu.Padding = new Padding(Theme.S(4));
            _menu.Font = Theme.Ui;
            _menu.HandleCreated += (s, e) => Native.ApplyFrame(_menu.Handle, Theme.IsDark, true);
            _menu.Opening += (s, e) => { if (_menu.IsHandleCreated) Native.ApplyFrame(_menu.Handle, Theme.IsDark, true); };
            _menu.Closed += (s, e) => _search.Box.Focus();

            Disposed += (sender, e) => { I18n.Changed -= ApplyLanguage; Theme.Changed -= OnThemeChanged; if (_animTimer != null) _animTimer.Dispose(); };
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
                if (_embedded != null)
                {
                    // Configurações: lateral com a mesma tinta da lateral do histórico + conteúdo sólido
                    if (_cardSettingsSide.Width > 4)
                        Theme.DrawGlassCard(g, _cardSettingsSide, Theme.Blend(Theme.Bg, Theme.Surface, 0.55f), Color.FromArgb(Theme.IsDark ? 30 : 18, 0x28, 0xC8, 0xAA), true);
                    Theme.DrawGlassCard(g, _cardEmbed, Theme.Bg, null);
                }
                else
                {
                    Theme.DrawGlassCard(g, _cardSide, Theme.Blend(Theme.Bg, Theme.Surface, 0.55f), Color.FromArgb(Theme.IsDark ? 30 : 18, 0x28, 0xC8, 0xAA), true);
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
            _history.ItemHeight = Theme.S(Theme.Compact ? 36 : 58);
            _templates.ItemHeight = Theme.S(Theme.Compact ? 40 : 58);
            _columns.Visible = Theme.Compact;
            _header.Height = Theme.S(36); _tabs.Height = Theme.S(40); _search.Height = Theme.S(SearchBox.PanelHeight);
            _search.Box.Font = Theme.Ui;
            LayoutCategoryRail(); _crumb.Height = Theme.S(36); _split.Width = Theme.S(10); _navSplit.Width = Theme.S(10);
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
            Native.ApplyFrame(Handle, Theme.IsDark, true);
        }

        bool _imagePreview;
        bool PreviewOn { get { return _store.Settings.ShowPreview || _imagePreview; } }
        public bool CanResize { get { return !_store.Settings.PopupMaximized; } }
        bool Maximized { get { return _store.Settings.PopupMaximized; } }
        public bool IsMaximized { get { return Maximized; } }

        // ---------------- Configurações embutidas ----------------
        // Os controles das Configurações são colocados num painel DENTRO desta janela
        // (sem formulário-filho), o que evita piscadas e problemas de foco.
        EdgePanel _embedded;
        SettingsForm _settings;
        Rectangle? _boundsBeforeEmbed;
        public bool HasEmbedded { get { return _embedded != null; } }

        public void ShowEmbedded(SettingsForm f)
        {
            if (_embedded != null) return;
            _settings = f;
            _header.Caption = I18n.T("Configurações — Clipora");
            _header.ShowBack = true;
            _header.Invalidate();
            f.DlgOwner = this;
            Native.FreezePaint(this, true); // troca tudo sem pintar os passos intermediários
            try {
            SuspendLayout();
            if (_animTimer != null) { _animTimer.Stop(); }
            if (Opacity < 1) Opacity = 1;
            var wa = Screen.FromControl(this).WorkingArea;
            if (!Maximized && (Width < Theme.S(860) || Height < Theme.S(600)))
            {
                _boundsBeforeEmbed = Bounds;
                _applyingSize = true;
                int w = Math.Min(wa.Width - 16, Math.Max(Width, Theme.S(880))), h = Math.Min(wa.Height - 16, Math.Max(Height, Theme.S(640)));
                Bounds = new Rectangle(Math.Max(wa.Left + 8, Math.Min(Left, wa.Right - w - 8)), Math.Max(wa.Top + 8, Math.Min(Top, wa.Bottom - h - 8)), w, h);
                _applyingSize = false;
            }
            // painel com o mesmo tamanho do formulário (para as âncoras funcionarem) e depois ajustado
            // no vidro o painel mostra o fundo (cartões desenhados pela janela); as páginas são sólidas por conta própria
            var host = new EdgePanel { Tag = Theme.Glass ? null : "opaque", UseBackdrop = Theme.Glass, BackColor = Theme.Bg, Size = f.ClientSize, Location = new Point(1, _header.Bottom) };
            f.NavResized += () => { if (IsHandleCreated) BeginInvoke((Action)(() => { if (_embedded != null) { PerformLayout(); Invalidate(true); } })); };
            var list = f.Controls.Cast<Control>().ToList();
            f.Controls.Clear();
            foreach (var c in list) host.Controls.Add(c);
            host.Resize += (s, e) => f.LayoutNav();
            f.LayoutNav();
            foreach (Control c in new Control[] { _search, _sidebar, _navSplit, _histPanel, _tplPanel, _emojiPanel, _preview, _split, _footer }) c.Visible = false;
            _embedded = host;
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
            _header.Caption = "Clipora";
            _header.ShowBack = false;
            _header.Invalidate();
            foreach (Control c in new Control[] { _search, _sidebar, _footer }) c.Visible = true;
            _preview.Visible = PreviewOn; _split.Visible = SplitWanted;
            if (_boundsBeforeEmbed.HasValue && !Maximized) { _applyingSize = true; Bounds = _boundsBeforeEmbed.Value; _applyingSize = false; }
            _boundsBeforeEmbed = null;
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
            Location = new Point(cur.X - (int)(Width * rel), cur.Y - _header.Height / 2);
        }

        public void ApplyLanguage()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke((Action)ApplyLanguage); return; }
            if (_embedded != null) { _header.Caption = I18n.T("Configurações — Clipora"); _header.Invalidate(); }
            _tabs.Tabs = new[] { I18n.T("Histórico"), I18n.T("Modelos"), I18n.T("Emojis"), I18n.T("Símbolos") };
            _nav.Items = _tabs.Tabs;
            _histCrumb.RootName = I18n.T("Histórico");
            _crumb.RootName = I18n.T("Modelos");
            if (!_nav.CompactIcons)
            {
                _captureNav.Text = I18n.T("Captura de tela");
                _settingsNav.Text = I18n.T("Configurações");
            }
            else
            {
                _navTip.SetToolTip(_captureNav, I18n.T("Captura de tela"));
                _navTip.SetToolTip(_settingsNav, I18n.T("Configurações"));
            }
            int t = _tabs.Selected;
            _search.Placeholder = I18n.T(t == TabHistory ? "Buscar no histórico…" : t == TabTemplates ? "Buscar em todos os modelos…" : t == TabEmoji ? "Buscar emoji (ex.: coração, risada, festa)…" : "Buscar símbolo (ex.: seta, grau, euro)…");
            _searchCue.Text = _search.Placeholder;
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
                int need = Math.Max(Theme.S(156), _nav.FitWidth);
                foreach (var s in _nav.Items)
                    need = Math.Max(need, TextRenderer.MeasureText(s, Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(66));
                need = Math.Max(need, TextRenderer.MeasureText(I18n.T("Captura de tela"), Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(84));
                need = Math.Max(need, TextRenderer.MeasureText(I18n.T("Configurações"), Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(84));
                return need;
            }
        }
        int MinNavWidth { get { return NavWidth; } }
        int MinListWidth { get { return Math.Max(Theme.S(250), (_chips != null ? _chips.MinIconWidth : 0) + Theme.S(16)); } }
        int MinPreviewWidth { get { return Theme.S(250); } }
        int MaxPreviewWidth
        {
            get
            {
                int avail = ClientSize.Width - NavWidth - MinListWidth - Theme.S(16);
                int cap = Math.Max(Theme.S(Maximized ? 960 : 720), (int)(ClientSize.Width * 0.62));
                return Math.Max(MinPreviewWidth, Math.Min(cap, avail));
            }
        }
        int MaxNavWidth { get { return Math.Max(MinNavTextWidth, Math.Min(Theme.S(300), ClientSize.Width - PreviewWidth - MinListWidth - Theme.S(16))); } }
        int MinW { get { return NavWidth + MinListWidth + (PreviewOn ? MinPreviewWidth : 0) + Theme.S(24); } }
        int MinH { get { return Theme.S(420); } }
        int PreviewWidth
        {
            get
            {
                if (!PreviewOn) return 0;
                // limite pela lateral recolhida: usar NavWidth aqui faria NavWidth -> CanExpandNav -> PreviewWidth em laço infinito
                int max = Math.Max(MinPreviewWidth, Math.Min(Math.Max(Theme.S(Maximized ? 960 : 720), (int)(ClientSize.Width * 0.62)),
                    ClientSize.Width - MinNavWidth - MinListWidth - Theme.S(16)));
                int w = _store.Settings.PreviewW > 0 ? _store.Settings.PreviewW
                    : (int)(ClientSize.Width * (Maximized ? 0.38 : 0.33));
                if (_store.Settings.PreviewW <= 0) w = Math.Min(Theme.S(Maximized ? 760 : 600), w);
                return Math.Max(MinPreviewWidth, Math.Min(max, w));
            }
        }
        readonly SplitterBar _split = new SplitterBar();
        readonly SplitterBar _navSplit = new SplitterBar();
        int _splitStartW, _navSplitStartW;
        bool _navCollapsed;
        bool CanExpandNav { get { return ClientSize.Width - PreviewWidth - MinListWidth - Theme.S(16) >= MinNavTextWidth; } }
        /// <summary>
        /// Lateral travada na mesma largura das Configurações: no vidro, o cartão da lateral fica do mesmo
        /// tamanho do cartão lateral das Configurações; sem vidro, a barra tem a mesma largura.
        /// </summary>
        int NavWidth
        {
            get
            {
                int inner = Math.Max(MinNavTextWidth, SidebarLock.Width);
                return Theme.Glass ? inner + Theme.S(6) * 2 + Theme.S(10) + Theme.S(10) / 2 : inner + 1;
            }
        }
        /// <summary>Divisória entre a lista e a prévia: só no Histórico e em Modelos (Emojis e Símbolos ficam sem ela).</summary>
        bool SplitWanted { get { return PreviewOn && _embedded == null && _tabs.Selected < TabEmoji; } }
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
                Math.Min(Theme.S(PreviewOn ? 1440 : 1040), (int)(area.Width * (PreviewOn ? 0.60 : 0.46)));
            int height = settings.PopupH > 0 ? settings.PopupH :
                Math.Min(Theme.S(920), (int)(area.Height * 0.72));
            return new Size(Math.Max(MinW, width), Math.Max(MinH, height));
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
                m.Result = new IntPtr(1);
                return;
            }
            if (m.Msg == Native.WM_ENDSESSION)
            {
                if (m.WParam != IntPtr.Zero) RequestExternalShutdown();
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
            if (Theme.Glass) { LayoutGlass(); return; }
            int gap = Theme.S(8), edge = 1, w = ClientSize.Width, lw = ListWidth;
            int navWidth = NavWidth;
            int listLeft = navWidth + gap;
            _header.SetBounds(edge, edge, w - edge * 2, Theme.S(34));

            int bodyTop = _header.Bottom + Theme.S(6);
            int contentW = Math.Max(0, lw - listLeft - gap);
            int searchLeft = listLeft + Theme.S(8);
            int searchW = Math.Max(Theme.S(80), contentW - Theme.S(20));
            int searchH = Theme.S(SearchBox.PanelHeight);
            _search.SetBounds(searchLeft, bodyTop, searchW, searchH);

            int top = _search.Bottom + Theme.S(6);
            bool slimNav = false;
            _sidebar.SetBounds(edge, _header.Bottom, navWidth - edge, Math.Max(0, ClientSize.Height - _header.Bottom - edge));
            int buttonHeight = Theme.S(32), navPad = slimNav ? Theme.S(8) : Theme.S(10);
            int bottom = _sidebar.Height - navPad;
            string wantCap = slimNav ? "" : I18n.T("Captura de tela");
            string wantCfg = slimNav ? "" : I18n.T("Configurações");
            if (_nav.CompactIcons != slimNav || _captureNav.Text != wantCap || _settingsNav.Text != wantCfg)
            {
                _nav.CompactIcons = slimNav;
                _captureNav.Text = wantCap;
                _settingsNav.Text = wantCfg;
                _navTip.SetToolTip(_captureNav, slimNav ? I18n.T("Captura de tela") : "");
                _navTip.SetToolTip(_settingsNav, slimNav ? I18n.T("Configurações") : "");
                _nav.Invalidate();
            }
            _settingsNav.SetBounds(navPad, bottom - buttonHeight, _sidebar.Width - navPad * 2, buttonHeight);
            _captureNav.SetBounds(navPad, _settingsNav.Top - buttonHeight - Theme.S(6), _settingsNav.Width, buttonHeight);
            _nav.CanToggle = CanExpandNav;
            _nav.SetBounds(0, 0, _sidebar.Width, Math.Max(0, _captureNav.Top - Theme.S(8)));
            LayoutCategoryRail();

            _navSplit.Visible = false; // lateral travada, igual às Configurações
            _navSplit.SetBounds(navWidth - Theme.S(3), _header.Bottom, _navSplit.Width, Math.Max(0, ClientSize.Height - _header.Bottom - edge));
            _navSplit.BringToFront();

            int fh = _tabs.Selected == TabHistory ? 0 : Theme.S(42);
            _footer.SetBounds(listLeft, ClientSize.Height - fh - edge, Math.Max(0, w - listLeft - edge), fh);
            var content = new Rectangle(listLeft, top, contentW, Math.Max(0, _footer.Top - top));
            _histPanel.Bounds = content; _tplPanel.Bounds = content; _emojiPanel.Bounds = content;
            _preview.SetBounds(lw, bodyTop, Math.Max(0, w - lw - edge), Math.Max(0, _footer.Top - bodyTop));
            if (_embedded != null) _embedded.SetBounds(edge, _header.Bottom, w - edge * 2, ClientSize.Height - _header.Bottom - edge);
            _split.Visible = SplitWanted;
            _split.SetBounds(lw - Theme.S(4), bodyTop, _split.Width, _preview.Height);
            _split.BringToFront();
        }

        /// <summary>Disposição do visual "vidro": cada área vira um cartão com respiro entre eles.</summary>
        void LayoutGlass()
        {
            int pad = Theme.S(10), gap = Theme.S(10), inset = Theme.S(6), edge = 1;
            int w = ClientSize.Width, h = ClientSize.Height, lw = ListWidth, navWidth = NavWidth;
            _header.SetBounds(edge, edge, w - edge * 2, Theme.S(34));
            int top = _header.Bottom + Theme.S(2), bottom = h - pad;
            int cardH = Math.Max(0, bottom - top);

            if (_embedded != null)
            {
                // Configurações abertas: lateral num cartão com a cor do tema e o conteúdo noutro, como no histórico
                _navSplit.Visible = false; _split.Visible = false;
                if (_settings == null)
                {
                    _cardSettingsSide = Rectangle.Empty;
                    _cardEmbed = new Rectangle(pad, top, Math.Max(0, w - pad * 2), cardH);
                    _embedded.Bounds = Rectangle.Inflate(_cardEmbed, -inset, -inset);
                }
                else
                {
                    _settings.ContentGap = gap + inset * 2;
                    for (int pass = 0; pass < 2; pass++) // a largura da lateral depende da largura disponível
                    {
                        int sideW = _settings.NavWidthPx + inset * 2;
                        _cardSettingsSide = new Rectangle(pad, top, sideW, cardH);
                        int cl = _cardSettingsSide.Right + gap;
                        _cardEmbed = new Rectangle(cl, top, Math.Max(0, w - pad - cl), cardH);
                        _embedded.Bounds = new Rectangle(_cardSettingsSide.X + inset, top + inset, Math.Max(0, _cardEmbed.Right - inset - (_cardSettingsSide.X + inset)), Math.Max(0, cardH - inset * 2));
                    }
                }
                Invalidate(false);
                return;
            }

            _cardSide = new Rectangle(pad, top, Math.Max(Theme.S(40), navWidth - pad - gap / 2), cardH);
            int listLeft = _cardSide.Right + gap;
            int listRight = PreviewOn ? lw - gap / 2 : w - pad;
            _cardList = new Rectangle(listLeft, top, Math.Max(Theme.S(60), listRight - listLeft), cardH);
            _cardPreview = PreviewOn ? new Rectangle(lw + gap / 2, top, Math.Max(0, w - pad - (lw + gap / 2)), cardH) : Rectangle.Empty;

            // barra lateral dentro do seu cartão
            bool slimNav = false;
            var side = Rectangle.Inflate(_cardSide, -inset, -inset);
            _sidebar.Bounds = side;
            int buttonHeight = Theme.S(32), navPad = slimNav ? Theme.S(8) : Theme.S(10); // mesma margem dos itens da lateral
            string wantCap = slimNav ? "" : I18n.T("Captura de tela");
            string wantCfg = slimNav ? "" : I18n.T("Configurações");
            if (_nav.CompactIcons != slimNav || _captureNav.Text != wantCap || _settingsNav.Text != wantCfg)
            {
                _nav.CompactIcons = slimNav;
                _captureNav.Text = wantCap;
                _settingsNav.Text = wantCfg;
                _navTip.SetToolTip(_captureNav, slimNav ? I18n.T("Captura de tela") : "");
                _navTip.SetToolTip(_settingsNav, slimNav ? I18n.T("Configurações") : "");
                _nav.Invalidate();
            }
            int sb = side.Height - navPad;
            _settingsNav.SetBounds(navPad, sb - buttonHeight, side.Width - navPad * 2, buttonHeight);
            _captureNav.SetBounds(navPad, _settingsNav.Top - buttonHeight - Theme.S(6), _settingsNav.Width, buttonHeight);
            _nav.CanToggle = CanExpandNav;
            _nav.SetBounds(0, 0, side.Width, Math.Max(0, _captureNav.Top - Theme.S(8)));
            LayoutCategoryRail();

            _navSplit.Visible = false; // lateral travada, igual às Configurações
            _navSplit.SetBounds(_cardSide.Right + gap / 2 - _navSplit.Width / 2, top, _navSplit.Width, cardH);
            _navSplit.BringToFront();

            // lista: busca, filtros e itens dentro do cartão
            var inner = Rectangle.Inflate(_cardList, -inset, -inset);
            int searchH = Theme.S(SearchBox.PanelHeight);
            _search.SetBounds(inner.X + Theme.S(7), inner.Y + Theme.S(4), Math.Max(Theme.S(80), inner.Width - Theme.S(10)), searchH);
            int fh = _tabs.Selected == TabHistory ? 0 : Theme.S(42);
            _footer.SetBounds(inner.X, inner.Bottom - fh, inner.Width, fh);
            int ct = _search.Bottom + Theme.S(6);
            var content = new Rectangle(inner.X, ct, inner.Width, Math.Max(0, _footer.Top - ct));
            _histPanel.Bounds = content; _tplPanel.Bounds = content; _emojiPanel.Bounds = content;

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
            g.DrawRectangle(Theme.PenOf(Theme.Border), 0, 0, Width - 1, Height - 1);
            Theme.DrawTopAccentGlow(g, Width, 0);
        }

        // ---------------- Exibição ----------------
        public void ShowAt(Point anchor, bool centered) { ShowAt(anchor, centered, true); }

        public void ShowAt(Point anchor, bool centered, bool animate0)
        {
            var st = _store.Settings;
            if (st.LastTab >= TabEmoji) { EmojiData.Load(); EmojiData.Touch(); }
            else EmojiData.Preload();
            SuspendLayout();
            _search.Box.Text = "";
            _histStack.Clear();
            _histBrowseClip = null;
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
                if (_embedded != null)
                {
                    _applyingSize = true;
                    int ew = Math.Min(wa.Width - 16, Math.Max(Width, Theme.S(880)));
                    int eh = Math.Min(wa.Height - 16, Math.Max(Height, Theme.S(640)));
                    Size = new Size(ew, eh);
                    _applyingSize = false;
                }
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
                _tabs.Selected = Math.Max(0, Math.Min(3, st.LastTab));
                ShowTab();
            }
            _header.Maximized = st.PopupMaximized;
            ResumeLayout(true);
            if (!IsHandleCreated) CreateHandle();
            if (_embedded == null) CaptureBackdrop(); // lê o fundo antes de aparecer
            if (Opacity < 1) Opacity = 1;
            Show();
            Native.SetCorners(Handle, !st.PopupMaximized);
            Activate();
            if (Native.IsWindows) Native.ForceForeground(Handle);
            if (_embedded != null) _embedded.SelectNextControl(_embedded, true, true, true, true);
            else _search.Box.Focus();
        }

        public void BringToFrontNow()
        {
            if (!Visible) return;
            Activate();
            if (Native.IsWindows) Native.ForceForeground(Handle);
            _search.Box.Focus();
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
            if (t >= TabEmoji) { EmojiData.Load(); EmojiData.Touch(); }
            _nav.Selected = t;
            _footer.Visible = t != TabHistory;
            PerformLayout();
            _histPanel.Visible = t == TabHistory;
            _tplPanel.Visible = t == TabTemplates;
            _emojiPanel.Visible = t >= TabEmoji;
            _search.Placeholder = I18n.T(t == TabHistory ? "Buscar no histórico…" : t == TabTemplates ? "Buscar em todos os modelos…" : t == TabEmoji ? "Buscar emoji (ex.: coração, risada, festa)…" : "Buscar símbolo (ex.: seta, grau, euro)…");
            _searchCue.Text = _search.Placeholder; _searchCue.Bounds = _search.Box.Bounds;
            _searchCue.BackColor = _search.Box.BackColor; _searchCue.ForeColor = Theme.SubText;
            _searchCue.Visible = !_search.Box.Focused && _search.Box.TextLength == 0;
            Refilter();
            _search.Box.Focus();
        }

        public void RefreshData() { if (Visible) Refilter(true); else UpdateBadges(); }

        void UpdateBadges()
        {
            _tabs.Badges = new string[0];
            _tabs.Invalidate();
        }

        void Refilter(bool keep = false)
        {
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
                    _chips.Visible = true;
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
                    var hist = all.Where(h => fk == "" || h.Type.Filter == fk).Cast<object>().ToList();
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
                _templates.SetItems(items, keep);
            }
            else if (t == TabEmoji) BuildEmojiSections(q, keep);
            else BuildSymbolSections(q, keep);

            UpdateBadges();
            UpdateFooter();
            SyncPreview();
        }

        bool _catsWanted;

        /// <summary>Coloca as categorias na lateral, entre as abas e os botões de baixo, em grade de ícones.</summary>
        void LayoutCategoryRail()
        {
            _cats.ShowNames = false;
            _cats.PreferTwoColumns = false;
            bool show = _catsWanted && _tabs.Selected >= TabEmoji && _embedded == null && _cats.Icons.Count > 0;
            int pad = _nav.CompactIcons ? Theme.S(4) : Theme.S(10);
            int top = Math.Min(_nav.PreferredItemsHeight, Math.Max(0, _captureNav.Top - Theme.S(60)));
            int bottom = _captureNav.Top - Theme.S(10);
            if (show && bottom - top > Theme.S(40))
            {
                _nav.Height = top;
                _cats.SetBounds(pad, top + Theme.S(4), Math.Max(Theme.S(34), _sidebar.Width - pad * 2), bottom - top - Theme.S(4));
                _cats.Visible = true;
            }
            else
            {
                _cats.Visible = false;
                _nav.Height = Math.Max(0, _captureNav.Top - Theme.S(8));
            }
            _cats.Invalidate();
        }

        void BuildEmojiSections(string q, bool keep)
        {
            var sections = new List<EmojiSection>();
            var icons = new List<EmojiEntry>();
            var names = new List<string>();
            int tone = _store.Settings.SkinTone;
            if (q.Length > 0)
            {
                sections.Add(new EmojiSection { Title = I18n.F("Resultados para “{0}”", q), Items = EmojiData.Search(q, tone) });
                _catsWanted = false;
            }
            else
            {
                _catsWanted = true;
                foreach (var section in EmojiData.Browse(_store.Settings))
                {
                    sections.Add(section);
                    icons.Add(section.SingleRow && section.Title == I18n.T("Recentes") ? null :
                        section.SingleRow ? new EmojiEntry { Char = "★", IsText = true } : section.Items.FirstOrDefault());
                    names.Add(section.Title);
                }
            }
            _cats.GroupHeadings = new Dictionary<int, string>();
            _cats.Icons = icons; _cats.Names = names; if (!keep) _cats.Current = 0; LayoutCategoryRail(); _cats.Invalidate();
            _grid.EmptyText = I18n.T("Nada encontrado");
            _grid.SetSections(sections, keep);
        }

        void BuildSymbolSections(string q, bool keep)
        {
            var sections = new List<EmojiSection>();
            var icons = new List<EmojiEntry>();
            var names = new List<string>();
            var headings = new Dictionary<int, string>();
            if (q.Length > 0)
            {
                var hits = SymbolData.Search(q);
                var plain = hits.Where(h => !SymbolData.IsKaomoji(h.Char)).ToList();
                var wide = hits.Where(h => SymbolData.IsKaomoji(h.Char)).ToList();
                if (plain.Count > 0) sections.Add(new EmojiSection { Title = I18n.T("Símbolos"), Items = plain });
                if (wide.Count > 0) sections.Add(new EmojiSection { Title = "Kaomoji", Items = wide, Wide = true });
                _catsWanted = false;
            }
            else
            {
                _catsWanted = true;
                var recent = Recents(_store.Settings.RecentSymbols, '\u001F').Select(c => SymbolData.Find(c) ?? new EmojiEntry { Char = c, IsText = true, Label = I18n.T("Recentes") }).ToList();
                var rs = recent.Where(r => !SymbolData.IsKaomoji(r.Char)).ToList();
                if (rs.Count > 0) { sections.Add(new EmojiSection { Title = I18n.T("Recentes"), Items = rs }); icons.Add(null); names.Add(I18n.T("Recentes")); }
                foreach (var s in SymbolData.GroupedSections(headings, sections.Count))
                {
                    sections.Add(s);
                    icons.Add(SymbolData.CategoryIcon(s));
                    names.Add(s.Title);
                }
            }
            _cats.GroupHeadings = new Dictionary<int, string>(); // sem títulos de grupo: todas as categorias sempre à vista
            _cats.Icons = icons; _cats.Names = names; if (!keep) _cats.Current = 0; LayoutCategoryRail(); _cats.Invalidate();
            _grid.EmptyText = I18n.T("Nenhum símbolo encontrado");
            _grid.SetSections(sections, keep);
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
            _footer.Invalidate();
        }

        void OnFooterButton(string id)
        {
            if (id == "settings") { if (OpenSettings != null) OpenSettings(); }
            else if (id == "capture" && CaptureRequested != null) CaptureRequested();
            else if (id == "newtpl") EditTemplateDialog(null, null, _folder);
            else if (id == "newfolder") NewFolder();
        }

        List<ClipItem> MultiItems() { return _history.Multi.OfType<ClipItem>().ToList(); }
        bool HasMulti { get { return _tabs.Selected == TabHistory && _history.Multi.Count > 1; } }

        /// <summary>Clique num item: garante que o painel lateral esteja aberto.</summary>
        void EnsurePreview()
        {
            SyncPreview();
            if (!PreviewOn) TogglePreview();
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

        void TogglePreview()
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
            st.ShowPreview = !st.ShowPreview;
            // ajusta a largura salva: abre/fecha o espaço do painel
            st.PopupW = st.ShowPreview ? curW + PreviewWidthFor(curW + Theme.S(330)) : Math.Max(Theme.S(360), curW - PreviewWidthFor(curW));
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
