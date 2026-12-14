using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm : DarkForm
    {
        readonly Store _store;
        readonly SideNav _nav = new SideNav();
        readonly SplitterBar _navSplit = new SplitterBar();
        int _navSplitStartW;
        Panel _bar;
        DarkButton _ok;
        Label _pending;
        Timer _dirtyWatch;
        bool _backupBusy;
        readonly List<Panel> _pages = new List<Panel>();
        readonly Dictionary<Control, Func<int, int>> _autoHeight = new Dictionary<Control, Func<int, int>>();
        readonly List<ThemedScrollHost> _pageHosts = new List<ThemedScrollHost>();
        readonly HotkeyBox _hotkey = new HotkeyBox();
        readonly NumericUpDown _age = new NumericUpDown();
        readonly ToggleSwitch _autoPaste = new ToggleSwitch(), _images = new ToggleSwitch(), _startup = new ToggleSwitch(), _preview = new ToggleSwitch();
        readonly Segmented _pos = new Segmented();
        readonly ThemeChoice _lang = new ThemeChoice();
        readonly SwatchPicker _accent = new SwatchPicker(), _tone = new SwatchPicker();
        readonly TextBox _ignore = MakeText(true);
        readonly int _origTheme, _origAccent, _origPreset, _origCustomAccent;
        readonly string _origLang;
        Color _customAccent;
        readonly PresetPicker _presets = new PresetPicker();
        readonly Segmented _acrylic = new Segmented();
        readonly Segmented _density = new Segmented();
        readonly Segmented _textScale = new Segmented();
        readonly ToggleSwitch _autoUpdate = new ToggleSwitch();
        public Func<AutomaticUpdate.Package, bool, string> InstallUpdate;
        readonly ToggleSwitch _anims = new ToggleSwitch();
        public bool ClearRequested, TemplatesImported;
        /// <summary>Janela dona das caixas de diálogo (a janela principal, quando as Configurações estão embutidas).</summary>
        public IWin32Window DlgOwner;
        /// <summary>Terminou: true = Salvar, false = Cancelar.</summary>
        public event Action<bool> Done;
        bool _finished;
        string _openedValues;
        Settings _editableBase;
        internal bool CleanNavigation;
        public bool Saved;
        public bool BackupRestored;

        public void Finish(bool ok)
        {
            if (_finished) return;
            _finished = true;
            StopDirtyWatch();
            if (ok && !BackupRestored) Apply(_store.Settings);
            Saved = ok;
            if (!ok) { Theme.Mode = (ThemeMode)_origTheme; Theme.AccentChoice = _origAccent; Theme.Preset = _origPreset; Theme.CustomAccent = Color.FromArgb(_origCustomAccent); Theme.Apply(); I18n.SetLang(_origLang); }
            if (Done != null) Done(ok);
        }

        void StopDirtyWatch()
        {
            if (_dirtyWatch == null) return;
            _dirtyWatch.Stop();
            _dirtyWatch.Dispose();
            _dirtyWatch = null;
        }

        internal void UpdateDirtyState()
        {
            if (_finished || _openedValues == null || _ok == null || _ok.IsDisposed || _pending == null || _pending.IsDisposed) return;
            bool hostVisible = Visible || (_bar != null && !_bar.IsDisposed && _bar.TopLevelControl != null && _bar.TopLevelControl.Visible);
            if (!hostVisible) return;
            bool dirty = HasChanges;
            if (_ok.Enabled != dirty) _ok.Enabled = dirty;
            if (_pending.Visible != dirty) _pending.Visible = dirty;
        }
        public bool SyncChanged;
        readonly HotkeyBox _snipKey = new HotkeyBox();
        readonly ToggleSwitch _snipSave = new ToggleSwitch();
        string _snipFolder;
        readonly HotkeyBox _prevKey = new HotkeyBox(), _fullKey = new HotkeyBox(), _mHotkey = new HotkeyBox();
        readonly Segmented _quickMode = new Segmented(), _mVisible = new Segmented(), _mHotPreset = new Segmented();
        readonly NumericUpDown _mFont = new NumericUpDown(), _mW = new NumericUpDown(), _mH = new NumericUpDown(), _mItems = new NumericUpDown();
        readonly ToggleSwitch _secrets = new ToggleSwitch(), _abbr = new ToggleSwitch();
        readonly NumericUpDown _secretMin = new NumericUpDown();
        string _syncFolder, _syncPassword;
        readonly ToggleSwitch _cleanLinks = new ToggleSwitch(), _onTop = new ToggleSwitch(), _winC = new ToggleSwitch();
        readonly HotkeyBox _plainKey = new HotkeyBox();
        readonly List<Action> _rebindLang = new List<Action>();

        HeroBanner _heroGeral;
        Action _doExportBackup;
        Action _syncAboutClip;
        string _activeHk;

        public SettingsForm(Store store)
        {
            _store = store;
            var s = store.Settings;
            _origTheme = s.ThemeMode; _origAccent = s.AccentChoice; _origPreset = s.ThemePreset; _origCustomAccent = s.CustomAccent;
            _origLang = s.Language ?? "auto";
            _customAccent = Color.FromArgb(s.CustomAccent);
            _activeHk = s.HotkeyText;
            Text = I18n.T("Configurações · Clipora");
            ClientSize = new Size(Theme.S(940), Theme.S(680));
            ShowInTaskbar = true;
            TopMost = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = new Size(Theme.S(720), Theme.S(520));
            SuspendLayout();

            _nav.VersionBadge = Updater.CurrentVersionText;
            _nav.Items = SidebarLock.SettingsItems();
            _nav.Glyphs = new[] { "settings", "appearance", "menu", "privacy", "folder", "camera", "info" };
            _nav.Groups = SidebarLock.SettingsGroups();
            _nav.ShowToggle = false; // a lateral das configurações também segue o tamanho dos nomes
            _nav.SetBounds(0, 0, Theme.S(226), ClientSize.Height);
            _nav.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(_nav);
            _nav.ToggleRequested += () =>
            {
                _navCollapsed = !_nav.CompactIcons;
                if (!_navCollapsed && _store.Settings.SidebarW < MinNavTextWidth)
                    _store.Settings.SidebarW = 0;
                LayoutNav();
                Invalidate(true);
            };

            int cx = _nav.Right, cw = ClientSize.Width - cx;
            for (int i = 0; i < _nav.Items.Length; i++)
            {
                var host = new ThemedScrollHost
                {
                    Bounds = new Rectangle(cx, 0, cw, ClientSize.Height - Theme.S(66)),
                    Visible = i == 0,
                    Tag = "opaque", // as páginas ficam sólidas dentro do cartão de conteúdo
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
                };
                host.Body.Width = Math.Max(1, cw - Theme.S(14));
                _pageHosts.Add(host);
                _pages.Add(host.Body);
                Controls.Add(host);
            }
            _nav.Changed += i =>
            {
                for (int k = 0; k < _pageHosts.Count; k++)
                {
                    _pageHosts[k].Visible = k == i;
                    if (k == i) _pageHosts[k].SyncContent();
                }
            };

            BuildGeneralPage(s);
            BuildAppearancePage(s);
            BuildPrivacyPage(s);
            BuildTemplatesPage(s);
            BuildCapturePage(s);
            BuildQuickMenuPage(s);
            BuildAboutPage();

            // ---------- Botões ----------
            _bar = new Panel { Tag = "opaque", Bounds = new Rectangle(cx, ClientSize.Height - Theme.S(66), cw, Theme.S(66)), Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            _bar.Paint += (o, e) => e.Graphics.DrawLine(Theme.PenOf(Theme.Border), 0, 0, _bar.Width, 0);
            _ok = new DarkButton { Text = I18n.T("Salvar"), Primary = true };
            var cancel = new DarkButton { Text = I18n.T("Cancelar") };
            _ok.SetBounds(cw - Theme.S(24) - Theme.S(110), Theme.S(14), Theme.S(110), Theme.S(36));
            cancel.SetBounds(_ok.Left - Theme.S(120), Theme.S(14), Theme.S(110), Theme.S(36));
            _ok.Click += (o, e) => Complete(true);
            cancel.Click += (o, e) => Complete(false);
            _ok.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            // Salvar só fica ativo quando algo mudou; ao lado, o aviso de alterações pendentes
            _pending = MakeLabel(I18n.T("Alterações não salvas"), WStyle.Font(12.5f, false), "sub");
            _pending.TextAlign = ContentAlignment.MiddleRight;
            _pending.SetBounds(Theme.S(16), Theme.S(14), Math.Max(1, cancel.Left - Theme.S(28)), Theme.S(36));
            _pending.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _pending.Visible = false;
            _rebindLang.Add(() => _pending.Text = I18n.T("Alterações não salvas"));
            _bar.Controls.Add(_pending);
            _bar.Controls.Add(_ok); _bar.Controls.Add(cancel);
            Controls.Add(_bar);
            _ok.Enabled = false;
            _dirtyWatch = new Timer { Interval = 400 };
            _dirtyWatch.Tick += (o, e) => UpdateDirtyState();
            _dirtyWatch.Start();
            Disposed += (o, e) => StopDirtyWatch();
            _bar.Disposed += (o, e) => StopDirtyWatch();

            _navSplit.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            _navSplit.Dragged += dx =>
            {
                var host = _nav.Parent ?? (Control)this;
                if (_navSplitStartW == 0) _navSplitStartW = NavWidth;
                int maxN = Math.Max(MinNavTextWidth, Math.Min(Theme.S(300), host.ClientSize.Width - Theme.S(360)));
                _store.Settings.SidebarW = Math.Max(SlimNavWidth, Math.Min(maxN, _navSplitStartW + dx));
                LayoutNav();
                host.Update();
            };
            _navSplit.DragEnded += () => { _navSplitStartW = 0; };
            _navSplit.Reset += () => { _store.Settings.SidebarW = 0; LayoutNav(); };
            Controls.Add(_navSplit);
            Resize += (o, e) => LayoutNav();
            ResumeLayout(false);
            LayoutNav();

            // páginas em fluxo vertical: largura e altura dos cartões seguem a janela e o idioma, sem buracos nem sobreposição
            for (int i = 0; i < Math.Min(6, _pages.Count); i++) AttachFlow(i);
            _editableBase = _store.Settings.Copy();
            _openedValues = EditableValues();
            KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape && !(ActiveControl is HotkeyBox)) { Complete(false); } };
        }

        protected override void OnDpiChanged(Rectangle suggested)
        {
            MinimumSize = new Size(Theme.S(720), Theme.S(520));
            base.OnDpiChanged(suggested);
            LayoutNav();
            foreach (var act in _rebindLang) act();
        }

        int SlimNavWidth { get { return MinNavTextWidth; } }
        int MinNavTextWidth { get { return Math.Max(Theme.S(172), _nav.FitWidth); } }
        bool _navCollapsed;
        bool CanExpandNav { get { return (_nav.Parent ?? (Control)this).ClientSize.Width - Theme.S(360) >= MinNavTextWidth; } }
        /// <summary>Largura travada: a mesma da lateral do Histórico (só o idioma e a escala mudam).</summary>
        int NavWidth { get { return Math.Max(MinNavTextWidth, SidebarLock.Width); } }

        /// <summary>Largura atual da lateral (a janela principal desenha o cartão dela por trás).</summary>
        internal int NavWidthPx { get { return NavWidth; } }
        /// <summary>Espaço entre a lateral e o conteúdo quando embutidas na janela de vidro (dois cartões).</summary>
        internal int ContentGap;
        /// <summary>A lateral mudou de largura (a janela principal refaz os cartões).</summary>

        internal bool UnifiedNavigation;
        internal void SelectPage(int page) { _nav.Selected = Math.Max(0, Math.Min(_pageHosts.Count - 1, page)); }

        internal void LayoutNav()
        {
            if (_bar == null || _nav.IsDisposed) return;
            var host = _nav.Parent ?? (Control)this;
            int hostW = host.ClientSize.Width, hostH = host.ClientSize.Height;
            if (hostW <= 0 || hostH <= 0) return;
            int navW = UnifiedNavigation ? 0 : NavWidth;
            _nav.Visible = !UnifiedNavigation;
            bool slim = false;
            if (_nav.CompactIcons != slim) { _nav.CompactIcons = slim; _nav.Invalidate(); }
            _nav.CanToggle = CanExpandNav;
            _nav.SetBounds(0, 0, navW, hostH);
            // lateral travada: sem divisória para arrastar
            _navSplit.Visible = false;
            int splitX = ContentGap > 0 ? navW + ContentGap / 2 - _navSplit.Width / 2 : navW - Theme.S(3);
            _navSplit.SetBounds(splitX, 0, _navSplit.Width, hostH);
            _navSplit.BringToFront();
            int cx = navW + ContentGap;
            int cw = Math.Max(1, hostW - cx);
            int ph = Math.Max(1, hostH - Theme.S(66));
            for (int i = 0; i < _pageHosts.Count; i++)
            {
                _pageHosts[i].SetBounds(cx, 0, cw, ph);
                _pageHosts[i].SyncContent();
            }
            _bar.SetBounds(cx, ph, cw, Theme.S(66));
        }

        string HotkeyConflict(int mods, int key)
        {
            if (key == 0) return null;
            if (_fullKey.Key == key && _fullKey.Mods == mods) return I18n.T("Abrir janela completa");
            if (_plainKey.Key == key && _plainKey.Mods == mods) return I18n.T("Colar texto simples");
            if (_prevKey.Key == key && _prevKey.Mods == mods) return I18n.T("Colar item anterior");
            if (_snipKey.Key == key && _snipKey.Mods == mods) return I18n.T("Captura de tela");
            var tpl = _store.Templates.FirstOrDefault(t => t.HotKey == key && t.HotMods == mods);
            if (tpl != null) return I18n.T("Modelo") + " “" + tpl.Name + "”";
            return null;
        }

        /// <summary>Seta ← do cabeçalho: volta ao histórico guardando o que foi alterado (como no app Configurações do Windows).</summary>
        internal void GoBack() { Complete(true); }

        string EditableValues()
        {
            var values = _editableBase.Copy();
            Apply(values);
            return _store.SettingsText(values);
        }

        /// <summary>Algo mudou desde que as Configurações abriram (Salvar fica ativo).</summary>
        bool HasChanges
        {
            get
            {
                try { return BackupRestored || ClearRequested || SyncChanged || EditableValues() != _openedValues; }
                catch { return true; } // na dúvida, deixa salvar
            }
        }

        internal void LeavePage()
        {
            if (_finished || _backupBusy) return;
            if (HasChanges)
            {
                GoBack();
                return;
            }
            CleanNavigation = true;
            _finished = true;
            StopDirtyWatch();
            if (Done != null) Done(false);
        }

        void Complete(bool save)
        {
            if (_backupBusy) return;
            if (save)
            {
                string conflict = HotkeyConflict(_hotkey.Mods, _hotkey.Key);
                if (conflict != null)
                {
                    DarkDialog.Confirm(DlgOwner ?? this, I18n.F("O atalho principal conflita com “{0}”. Escolha outra combinação antes de salvar.", conflict), true);
                    return;
                }
            }
            Finish(save);
            if (DlgOwner != null) return;
            DialogResult = save ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }

        void Apply(Settings s)
        {
            if (_hotkey.Key != 0) { s.HotkeyMods = _hotkey.Mods; s.HotkeyKey = _hotkey.Key; }
            s.MaxAgeDays = (int)_age.Value;
            s.AutoPaste = _autoPaste.Checked;
            s.SaveImages = _images.Checked;
            s.StartWithWindows = _startup.Checked;
            s.ShowPreview = _preview.Checked;
            s.Language = _lang.SelectedIndex >= 0 && _lang.SelectedIndex < I18n.Codes.Length ? I18n.Codes[_lang.SelectedIndex] : "auto";
            s.ThemePreset = _presets.Selected;
            s.Compact = _density.Selected == 1;
            s.TextSize = _textScale.Selected;
            s.Acrylic = _acrylic.Selected;
            if (_autoUpdate.Enabled) s.AutoUpdate = _autoUpdate.Checked;
            s.Animations = _anims.Checked;
            s.AccentChoice = _accent.Selected;
            s.CustomAccent = _customAccent.ToArgb();
            s.SkinTone = _tone.Selected;
            if (s.PopupPos != _pos.Selected) s.PopupMoved = false;
            s.PopupPos = _pos.Selected;
            s.QuickMenu = _quickMode.Selected == 0;
            s.FullMods = _fullKey.Mods; s.FullKey = _fullKey.Key;
            s.WinCHotkey = _winC.Checked;
            s.MenuWidthPx = _mW.Value == 0 ? 0 : Math.Max(200, (int)_mW.Value); s.MenuHeightPx = _mH.Value == 0 ? 0 : Math.Max(200, (int)_mH.Value); s.MenuFontPx = _mFont.Value == 0 ? 0 : Math.Max(9, (int)_mFont.Value); s.MenuItems = (int)_mItems.Value; s.MenuVisibleItems = _mVisible.Selected == 1 ? 20 : 10;
            s.AlwaysOnTop = _onTop.Checked;
            s.CleanLinks = _cleanLinks.Checked;
            if (_prevKey.Key != 0) { s.PrevMods = _prevKey.Mods; s.PrevKey = _prevKey.Key; }
            s.ProtectSecrets = _secrets.Checked;
            s.SecretMinutes = (int)_secretMin.Value;
            s.Abbreviations = _abbr.Checked;
            if (_snipKey.Key != 0) { s.SnipMods = _snipKey.Mods; s.SnipKey = _snipKey.Key; }
            s.SnipAutoSave = _snipSave.Checked;
            s.CaptureFolder = _snipFolder == SnipService.DefaultFolder ? "" : _snipFolder;
            if (SyncChanged) { s.SyncFolder = _syncFolder; s.SyncPassword = _syncPassword; s.SyncStamp = 0; }
            if (_plainKey.Key != 0) { s.PlainMods = _plainKey.Mods; s.PlainKey = _plainKey.Key; }
            s.IgnoreApps = string.Join(";", _ignore.Lines.Select(l => l.Trim().Replace(".exe", "")).Where(l => l.Length > 0));
        }
    }
}
