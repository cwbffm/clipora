using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClclModerno
{
    internal class App : ApplicationContext
    {
        public static Icon AppIcon;
        const int HOTKEY_ID = 0xC1C1, PLAIN_ID = 0xC1C3, PREV_ID = 0xC1C4, SNIP_ID = 0xC1C5, FULL_ID = 0xC1C6;
        SnipService _snip;
        KeyboardShortcutOverride _prtHook, _winCHook;
        QuickMenu _quick;
        bool _snipOk = true;
        string _snipNote;
        bool _prevOk = true;
        Expander _expander;
        readonly System.Windows.Forms.Timer _secretTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        readonly System.Windows.Forms.Timer _syncTimer = new System.Windows.Forms.Timer { Interval = 60000 };
        bool _plainOk = true;
        bool _accumulate;
        ClipItem _accum;
        DateTime _pausedUntil = DateTime.MaxValue;
        readonly System.Windows.Forms.Timer _resumeTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        ToolStripMenuItem _miAccum, _miSnip;

        readonly Store _store;
        readonly MessageWindow _msg;
        readonly NotifyIcon _tray = new NotifyIcon();
        readonly PopupForm _popup;
        readonly System.Windows.Forms.Timer _saveTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        readonly ToolStripMenuItem _miOpen, _miPause, _miTemplates;
        IntPtr _prevWindow;
        string _ignoreKey;
        DateTime _ignoreUntil;
        bool _hotkeyOk;
        bool _historySaveFailed;
        string _lastPreferenceError;
        readonly System.Windows.Forms.Timer _updateTimer = new System.Windows.Forms.Timer { Interval = 60000 };
        DateTime _nextUpdateCheck;

        bool _downloadingUpdate;
        AutomaticUpdate.Package _pendingAutomaticUpdate;
        bool _exiting, _trayOpenPosted;
        int _thumbRefreshPosted;

        // Exercise the real shutdown barrier without registering hotkeys or listening to the clipboard.
        App(Store isolated) { _store = isolated; }

        internal static bool CheckPendingSave(string directory)
        {
            var store = new Store(directory);
            store.AddClipboardItem(new ClipItem { Text = "first synthetic copy" });
            var first = store.PrepareHistorySave();
            using (var app = new App(store))
            using (var entered = new ManualResetEventSlim())
            {
                var pending = System.Threading.Tasks.Task.Run(() =>
                {
                    entered.Set();
                    Thread.Sleep(100);
                    first();
                });
                app._historyWrite = pending;
                entered.Wait();
                store.AddClipboardItem(new ClipItem { Text = "last synthetic copy" });
                var error = app.SaveAll();
                pending.Wait();
                app._tray.Dispose();
                var reopened = new Store(directory);
                reopened.Load();
                return error == null && !app._historySaveFailed && reopened.History.Count == 2
                    && reopened.History[0].Text == "last synthetic copy";
            }
        }

        // Aviso de desligamento: a última cópia é salva já no primeiro aviso, e a marca de sessão só sai com tudo salvo.
        internal static bool CheckSessionEndSave(string directory)
        {
            var store = new Store(directory);
            CrashLog.BeginSession(directory);
            var marker = System.IO.Path.Combine(directory, "sessao.ativa");
            using (var app = new App(store))
            {
                store.AddClipboardItem(new ClipItem { Text = "copied before shutdown" });
                app.OnSessionEnding();
                var reopened = new Store(directory);
                reopened.Load();
                bool savedOnFirstNotice = reopened.History.Count == 1 && System.IO.File.Exists(marker);
                app.PrepareShutdown();
                app._tray.Dispose();
                return savedOnFirstNotice && !System.IO.File.Exists(marker);
            }
        }

        internal static bool CheckSessionEndFailure(string directory)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "historico.dat")); // força a falha da gravação
            var store = new Store(directory);
            CrashLog.BeginSession(directory);
            var marker = System.IO.Path.Combine(directory, "sessao.ativa");
            using (var app = new App(store))
            {
                store.AddClipboardItem(new ClipItem { Text = "cannot be written" });
                app.PrepareShutdown();
                CrashLog.EndSession(); // a saída normal que vem depois não pode apagar a marca
                app._tray.Dispose();
                return System.IO.File.Exists(marker);
            }
        }

        internal static bool CheckSessionEndUnreadHistory(string directory)
        {
            var seed = new Store(directory);
            seed.AddClipboardItem(new ClipItem { Text = "already on disk" });
            seed.PrepareHistorySave()();
            var store = new Store(directory);
            // arquivo preso: não dá para ler nem renomear, então a gravação fica bloqueada
            using (new System.IO.FileStream(System.IO.Path.Combine(directory, "historico.dat"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
                store.Load();
            CrashLog.BeginSession(directory);
            var marker = System.IO.Path.Combine(directory, "sessao.ativa");
            using (var app = new App(store))
            {
                store.AddClipboardItem(new ClipItem { Text = "cannot be written" });
                app.OnSessionEnding();
                app.PrepareShutdown();
                app._tray.Dispose();
                return store.HistoryReadFailed && System.IO.File.Exists(marker);
            }
        }

        // imagem ainda na fila: o salvamento do aviso a grava sem deixar o timer religado
        internal static bool CheckSessionEndTimer(string directory)
        {
            var store = new Store(directory);
            CrashLog.BeginSession(directory);
            using (var app = new App(store))
            {
                // como no programa real, a continuação da captura volta para esta linha, não para uma de fundo
                var previous = System.Threading.SynchronizationContext.Current;
                System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                try { app.CaptureImage(new Bitmap(8, 8), new ClipItem { Kind = ClipKind.Image, ImageW = 8, ImageH = 8 }); }
                finally { System.Threading.SynchronizationContext.SetSynchronizationContext(previous); }
                app.OnSessionEnding();
                bool stopped = !app._saveTimer.Enabled && store.History.Count == 1;
                app.PrepareShutdown();
                app._tray.Dispose();
                return stopped;
            }
        }

        bool _sessionSaved; // salvo no aviso de desligamento e nada mudou depois

        /// <summary>O Windows pergunta antes de desligar: é o momento mais seguro para gravar, pois ninguém foi encerrado ainda.</summary>
        internal void OnSessionEnding()
        {
            if (_exiting) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            CrashLog.ShutdownTrace("aviso do Windows recebido");
            _saveTimer.Stop();
            _sessionSaved = TrySaveAll();
            _saveTimer.Stop(); // o SaveAll pode religar o timer ao levar imagens ao histórico
            CrashLog.ShutdownTrace("gravação: ok=" + _sessionSaved + " em " + watch.ElapsedMilliseconds + " ms");
        }

        /// <summary>Grava o que faltar e só então apaga a marca de sessão, antes da limpeza de atalhos e bandeja.</summary>
        internal void PrepareShutdown()
        {
            bool writing = _historyWrite != null && !_historyWrite.IsCompleted;
            bool saved = (_sessionSaved && _images.Count == 0 && !writing) || TrySaveAll();
            if (saved) CrashLog.EndSession();
            else CrashLog.KeepSessionMarker();
            CrashLog.ShutdownTrace("encerrando: salvo=" + saved);
        }

        bool TrySaveAll()
        {
            // histórico não lido não é gravado: mesma condição do "Sair"
            try { return SaveAll() == null && !_historySaveFailed && !(_store.HistoryReadFailed && _store.History.Count > 0); }
            catch (Exception ex) { CrashLog.Write("SaveAll ao fechar", ex); return false; }
        }

        public App()
        {
            _store = new Store();
            PerfProbe.Monitor(_store.Dir);
            CrashLog.BeginSession(_store.Dir);
            _store.Load();
            _store.Trim();
            ApplyLook(false);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            AppIcon = MakeIcon(Math.Max(16, Theme.S(16)));
            _iconKey = Theme.AppIconKey;
            _popup = new PopupForm(_store);
            _popup.PasteClip += OnPasteClip;
            _popup.FlushImages = () => CommitImages(true);
            _popup.PasteText += (text, mode) => OnPasteText(text, mode);
            _popup.PasteTextWithCursor += (text, mode, back) => OnPasteText(text, mode, default(IntPtr), back);
            _popup.OpenSettings += ShowSettings;
            _popup.ThemeToggleRequested += ToggleLightDark;
            _popup.PauseToggleRequested += TogglePause;
            _popup.VisibleChanged += (s, e) => ScheduleWarmSettings(); // Configurações prontas antes do clique (montadas sem atrapalhar o uso)
            HotkeyBox.EditingChanged += OnHotkeyEditingChanged;
            _popup.DataChanged += ScheduleSave;
            // avisado pelo Windows quando a janela ativa muda, em vez de verificar 4 vezes por segundo
            _fgHook = Native.WatchForeground(TrackForeground);
            if (_fgHook == IntPtr.Zero) { _fgTimer.Tick += (s2, e2) => TrackForeground(); _fgTimer.Start(); }
            _popup.Icon = AppIcon;
            Theme.Changed += OnThemeChangedIcon;
            _popup.ExternalShutdownRequested += ShutdownForInstaller;
            _popup.SessionEnding += OnSessionEnding;
            _popup.SessionEndCancelled += ScheduleSave; // religa a gravação automática parada no aviso
            _popup.CurrentClipboardText = () => { try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { return ""; } };
            var _ = _popup.Handle; // cria a janela agora (para BeginInvoke)
            Toast.Ui = _popup;

            _msg = new MessageWindow(this);
            Native.AddClipboardFormatListener(_msg.Handle);
            _snip = new SnipService(_store, CopyImage);
            EmojiData.AtlasReady += () => { if (!_popup.IsDisposed && _popup.Visible) _popup.Invalidate(true); };
            ThumbQueue.Ready += () =>
            {
                if (_popup.IsDisposed || !_popup.IsHandleCreated) return;
                if (System.Threading.Interlocked.Exchange(ref _thumbRefreshPosted, 1) != 0) return;
                try
                {
                    _popup.BeginInvoke(new Action(() =>
                    {
                        System.Threading.Interlocked.Exchange(ref _thumbRefreshPosted, 0);
                        if (_exiting) return;
                        ScheduleSave();
                        if (_popup.Visible) _popup.Invalidate(true);
                        if (_quick.IsOpen) _quick.RefreshHistory();
                    }));
                }
                catch (InvalidOperationException) { System.Threading.Interlocked.Exchange(ref _thumbRefreshPosted, 0); }
            };
            EmojiData.InUse = () => _popup.Visible || _quick.IsOpen;
            _quick = new QuickMenu(_store)
            {
                PickClip = it => OnPasteClip(it, PasteMode.Auto),
                PickText = t => OnPasteText(t, PasteMode.Auto),
                PickTemplateText = (t, back) => OnPasteText(t, PasteMode.Auto, default(IntPtr), back),
                PickEmojiText = t => OnPasteText(t, PasteMode.Auto, _prevWindow),
                ClipboardText = () => SafeClipboardText(),
                OpenFull = () => OpenPopup(false, true),
                OpenSettings = ShowSettings,
                StartCapture = () => _snip.Begin(),
                SettingsChanged = ScheduleSave,
                ClearHistory = ClearQuickHistory,
                TogglePinClip = it => { if (it.Sensitive) return; it.Pinned = !it.Pinned; ScheduleSave(); _popup.RefreshData(); _quick.RefreshHistory(); },
                DeleteClip = it => { _store.History.Remove(it); ScheduleSave(); _popup.RefreshData(); _quick.RefreshHistory(); },
                ToggleRevealClip = it => { it.Reveal = !it.Reveal; _popup.RefreshData(); _quick.RefreshHistory(); },
                SaveAsTemplate = it => { OpenPopup(false, true); _popup.SaveClipAsTemplate(it); },
                EditClip = it => { bool wasHidden = !_popup.Visible; if (wasHidden) OpenPopup(false, true); _popup.EditClipItem(it); },
            };
            _winCHook = new KeyboardShortcutOverride(_popup, 0x43) { Mods = Native.MOD_WIN, Pressed = () => { Native.MaskMenuKey(); OpenPopup(true); } };
            _prtHook = new KeyboardShortcutOverride(_popup, 0x2C) { Pressed = CaptureFromHotkey };
            _popup.CaptureRequested += () => Delay(200, () => _snip.Begin());
            RegisterHotkey();

            _expander = new Expander(_popup) { Expand = OnExpand };
            uint myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            _expander.Enabled = () =>
            {
                if (!_store.Settings.Abbreviations) return false;
                uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
                return pid != myPid; // não expande dentro do próprio CLCL
            };
            Delay(100, RequestSync);
            RefreshTemplateFeatures();
            _popup.DataChanged += RefreshTemplateFeatures;
            if (_store.Settings.StartWithWindows) ApplyStartup(); // atualiza a entrada (nome novo / caminho)
            _prevRestore.Tick += (s, e) => EndPreviousCycle();
            _secretTimer.Tick += (s, e) => ExpireSecrets();
            _secretTimer.Start();
            _syncTimer.Tick += (s, e) => RequestSync();
            _syncTimer.Start();
            _updateTimer.Tick += (sender, args) => CheckAutomaticUpdate();
            _updateTimer.Start();

            var menu = new ContextMenuStrip { ShowImageMargin = false, Padding = new Padding(Theme.S(4)) };
            StyleTrayDropDown(menu);
            _miOpen = new ToolStripMenuItem(I18n.T("Abrir janela completa"), null, (s, e) => QueueTrayOpen()) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            _miOpen.Font = Theme.UiBold;
            _miPause = new ToolStripMenuItem(I18n.T("Pausar captura")) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            menu.Items.Add(_miOpen);
            _miTemplates = new ToolStripMenuItem(I18n.T("Modelos")) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            menu.Items.Add(_miTemplates);
            menu.Items.Add(new ToolStripSeparator());
            _miSnip = new ToolStripMenuItem(I18n.T("Capturar tela"), null, (s, e) => Delay(250, () => _snip.Begin())) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            menu.Items.Add(_miSnip);
            var miDelay = new ToolStripMenuItem(I18n.T("Capturar com atraso")) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            foreach (int sec in new[] { 3, 5, 10 }) { int d = sec; miDelay.DropDownItems.Add(new ToolStripMenuItem(I18n.F("{0} segundos", sec), null, (s, e) => _snip.Begin(d)) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)), Tag = d }); }
            var delayDd = (ToolStripDropDownMenu)miDelay.DropDown;
            delayDd.ShowImageMargin = false;
            delayDd.Padding = new Padding(Theme.S(4));
            StyleTrayDropDown(delayDd);

            menu.Items.Add(miDelay);
            menu.Items.Add(new ToolStripSeparator());
            _miAccum = new ToolStripMenuItem(I18n.T("Modo acumular (juntar cópias)"), null, (s, e) => ToggleAccumulate()) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            menu.Items.Add(_miAccum);
            menu.Items.Add(_miPause);
            var miCfg = new ToolStripMenuItem(I18n.T("Configurações…"), null, (s, e) => ShowSettings()) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            var miExit = new ToolStripMenuItem(I18n.T("Sair"), null, (s, e) => Exit()) { Tag = "danger", Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            menu.Opening += (s, e) =>
            {

                _miOpen.Text = I18n.T("Abrir janela completa");
                _miTemplates.Text = I18n.T("Modelos");
                _miSnip.Text = I18n.T("Capturar tela");
                miDelay.Text = I18n.T("Capturar com atraso");
                foreach (ToolStripItem di in miDelay.DropDownItems) if (di.Tag is int) di.Text = I18n.F("{0} segundos", (int)di.Tag);
                _miAccum.Text = I18n.T("Modo acumular (juntar cópias)");
                miCfg.Text = I18n.T("Configurações…");
                miExit.Text = I18n.T("Sair");
                BuildTemplatesMenu(); BuildPauseMenu();
            };
            _resumeTimer.Tick += (s, e) => { if (_store.Settings.Paused && DateTime.Now >= _pausedUntil) SetPaused(false, 0); };
            RestoreTimedPause();
            menu.Items.Add(miCfg);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);
            menu.ShowCheckMargin = true;
            _tray.ContextMenuStrip = menu;
            _tray.Icon = AppIcon;
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) QueueTrayOpen(); };
            UpdateTray();
            _tray.Visible = true;
            NotificationIdentity.Apply(_tray, _store); // avisos com o ícone do tema
            if (_store.HistoryQuarantine != null)
                _tray.ShowBalloonTip(8000, I18n.T("Clipora · Histórico"),
                    I18n.F("O histórico anterior não pôde ser aberto. Ele foi guardado como {0} e um histórico novo foi iniciado.", System.IO.Path.GetFileName(_store.HistoryQuarantine)), ToolTipIcon.Warning);
            else if (_store.HistoryReadFailed)
                _tray.ShowBalloonTip(8000, I18n.T("Clipora · Histórico"),
                    I18n.T("O histórico não pôde ser aberto e foi preservado. Os novos itens ficam só nesta sessão (veja o LEIAME)."), ToolTipIcon.Warning);

            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); SaveInBackground(); };
            EmojiData.Preload();
            Delay(4000, ScheduleWarmSettings); // primeira abertura das Configurações já pronta
            Delay(6000, () => AppIconSync.Apply(_store)); // atalhos com o ícone do tema

            if (_store.Settings.FirstRun)
            {
                _store.Settings.FirstRun = false;
                ScheduleSave();
                _tray.ShowBalloonTip(5000, I18n.T("Clipora está rodando"),
                    I18n.F("Copie à vontade. Pressione {0} para abrir o histórico, modelos e emojis.", _store.Settings.HotkeyText), ToolTipIcon.Info);
            }
            if (_hotkeyOk && _snipNote != null)
                _tray.ShowBalloonTip(6000, I18n.T("Captura de tela") + ": " + _snipNote,
                    I18n.T("O Print Screen está com a Ferramenta de Captura do Windows. Use Ctrl+Print Screen, ou libere o Print Screen nas Configurações do Windows (Acessibilidade › Teclado)."), ToolTipIcon.Info);
            if (!_hotkeyOk)
                _tray.ShowBalloonTip(6000, I18n.T("Atalho indisponível"),
                    I18n.F("{0} já é usado por outro programa. Escolha outro em Configurações.", _store.Settings.HotkeyText), ToolTipIcon.Warning);
            else if (CrashLog.PreviousSessionHadFatal)
                _tray.ShowBalloonTip(8000, I18n.T("Clipora"),
                    I18n.F("O Clipora fechou inesperadamente da última vez. Os detalhes ficaram em {0}.", CrashLog.LogPath), ToolTipIcon.Warning);
        }

        // ---------- ícone que acompanha o tema ----------
        string _iconKey;
        System.Windows.Forms.Timer _iconSyncTimer;

        /// <summary>Tema mudou: troca na hora o ícone da bandeja e das janelas; os atalhos são atualizados logo depois.</summary>
        void OnThemeChangedIcon()
        {
            if (_popup == null || _popup.IsDisposed) return;
            if (_popup.InvokeRequired) { _popup.BeginInvoke((Action)OnThemeChangedIcon); return; }
            string key = Theme.AppIconKey;
            if (key == _iconKey) return;
            _iconKey = key;
            var old = AppIcon;
            AppIcon = MakeIcon(Math.Max(16, Theme.S(16)));
            try
            {
                if (_tray != null) _tray.Icon = AppIcon;
                _popup.Icon = AppIcon;
                foreach (Form f in Application.OpenForms) if (f.ShowIcon || f == _popup) f.Icon = AppIcon;
            }
            catch { }
            if (old != null) old.Dispose();
            // espera um pouco: nas Configurações o tema muda a cada clique até salvar
            if (_iconSyncTimer == null)
            {
                _iconSyncTimer = new System.Windows.Forms.Timer { Interval = 4000 };
                _iconSyncTimer.Tick += (s, e) =>
                {
                    _iconSyncTimer.Stop();
                    if (_settingsOpen) { _iconSyncTimer.Start(); return; }
                    AppIconSync.Apply(_store);
                    NotificationIdentity.Apply(_tray, _store);
                };
            }
            _iconSyncTimer.Stop();
            _iconSyncTimer.Start();
        }

        static Icon MakeIcon(int size)
        {
            using (var b = Theme.AppBitmap(size))
            {
                IntPtr h = b.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
                }
                finally { Native.DestroyIcon(h); }
            }
        }

        static void Delay(int ms, Action a)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); a(); };
            t.Start();
        }

        void ClearQuickHistory()
        {
            if (MessageBox.Show(I18n.T("Limpar todo o histórico, incluindo os itens fixados?"), I18n.T("Clipora · Histórico"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            CommitImages(true);
            _store.History.Clear();
            _popup.RefreshData();
            SaveAll();
        }

        void CaptureFromHotkey()
        {
            if (_quick.IsOpen)
            {
                // Preserve the visible menu in the image, then release its keyboard and mouse hooks.
                _snip.Begin(afterSnapshot: _quick.Close);
                return;
            }
            _snip.Begin();
        }

        const string CaptureTokenFormat = "Clipora.CaptureToken";
        byte[] _captureToken;
        ClipItem _lastCapture;

        async System.Threading.Tasks.Task<bool> CopyImage(Bitmap bitmap, byte[] pngBytes)
        {
            try
            {
                var token = Guid.NewGuid().ToByteArray();
                using (var marker = new MemoryStream(token, false))
                using (var pngStream = new MemoryStream(pngBytes, false))
                {
                    var data = new DataObject();
                    data.SetImage(bitmap);
                    data.SetData("PNG", false, pngStream);
                    data.SetData(CaptureTokenFormat, false, marker);
                    for (int attempt = 0; ; attempt++)
                    {
                        try
                        {
                            Clipboard.SetDataObject(data, true, 1, 0);
                            _captureToken = token;
                            _lastCapture = new ClipItem { Kind = ClipKind.Image, ImagePng = pngBytes, ImageW = bitmap.Width, ImageH = bitmap.Height };
                            return true;
                        }
                        catch (System.Runtime.InteropServices.ExternalException)
                        {
                            if (attempt >= 7) throw;
                        }
                        await System.Threading.Tasks.Task.Delay(60);
                        pngStream.Position = 0;
                        marker.Position = 0;
                    }
                }
            }
            catch (Exception ex) { Warn(I18n.F("Não consegui copiar a imagem: {0}", ex.Message)); return false; }
        }

        void UpdateTray()
        {
            string hk = _store.Settings.HotkeyText;
            _miOpen.Text = I18n.T("Abrir janela completa");
            _miOpen.ShortcutKeyDisplayString = _store.Settings.FullKey != 0 ? Settings.HotkeyToText(_store.Settings.FullMods, _store.Settings.FullKey) : hk;
            if (_miAccum != null) _miAccum.Checked = _accumulate;
            if (_miSnip != null) _miSnip.ShortcutKeyDisplayString = _snipNote ?? Settings.HotkeyToText(_store.Settings.SnipMods, _store.Settings.SnipKey);
            _miPause.Checked = _store.Settings.Paused;
            string t = "Clipora · " + (_store.Settings.Paused ? I18n.T("pausado") : hk);
            _tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        /// <summary>Aplica tema, tema pronto e animações.</summary>
        void ApplyLook(bool rescale)
        {
            var st = _store.Settings;
            I18n.SetLang(st.Language);
            Theme.Mode = (ThemeMode)st.ThemeMode;
            Theme.AccentChoice = st.AccentChoice;
            Theme.CustomAccent = Color.FromArgb(st.CustomAccent);
            Theme.Preset = st.ThemePreset;
            if (Theme.TextSize != st.TextSize)
            {
                Theme.TextSize = st.TextSize;
                Theme.ResetFonts();
            }
            Theme.Compact = st.Compact;
            Theme.Animations = st.Animations;
            Theme.AcrylicLevel = st.Acrylic;
            Theme.Apply();
            if (rescale && _popup != null) { _popup.Rescale(); _popup.AfterLook(); }
        }

        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.VisualStyle) return;
            Anim.ResetCache();
            try { _popup.BeginInvoke((Action)Theme.Apply); } catch { }
        }

        /// <summary>Menu "Modelos" no ícone da bandeja, com as pastas em submenus (como no CLCL).</summary>
        void BuildTemplatesMenu()
        {
            _miTemplates.DropDownItems.Clear();
            Fill(_miTemplates, "");
            if (_miTemplates.DropDownItems.Count == 0) _miTemplates.DropDownItems.Add(new ToolStripMenuItem(I18n.T("(nenhum modelo)")) { Enabled = false });
            StyleTree(_miTemplates);
        }

        void Fill(ToolStripMenuItem parent, string folder)
        {
            foreach (var f in _store.ChildFolders(folder))
            {
                var mi = new ToolStripMenuItem(Store.LeafName(f));
                Fill(mi, f);
                if (mi.DropDownItems.Count == 0) mi.DropDownItems.Add(new ToolStripMenuItem(I18n.T("(vazia)")) { Enabled = false });
                parent.DropDownItems.Add(mi);
            }
            foreach (var t in _store.Templates.Where(x => (x.Folder ?? "") == folder))
            {
                var tp = t;
                var mi = new ToolStripMenuItem(t.Name.Length > 50 ? t.Name.Substring(0, 50) + "…" : t.Name);
                mi.ToolTipText = I18n.T("Clique para copiar");
                mi.Click += (s, e) => { _prevWindow = IntPtr.Zero; OnPasteText(Store.ExpandTemplate(tp.Text, _popup.CurrentClipboardText()), PasteMode.CopyOnly); _tray.ShowBalloonTip(1500, I18n.T("Copiado"), tp.Name, ToolTipIcon.None); };
                parent.DropDownItems.Add(mi);
            }
        }

        static readonly DarkMenuRenderer TrayRenderer = new DarkMenuRenderer(true);

        static void StyleTrayDropDown(ToolStripDropDown menu)
        {
            if (ReferenceEquals(menu.Renderer, TrayRenderer)) return;
            menu.Renderer = TrayRenderer;
            Action refresh = () =>
            {
                menu.BackColor = Theme.Surface;
                menu.ForeColor = Theme.Text;
                menu.Font = Theme.Ui;
                if (menu.IsHandleCreated) Native.ApplyFrame(menu.Handle, Theme.IsDark, true, true);
                menu.Invalidate();
            };
            menu.HandleCreated += (sender, e) => refresh();
            menu.Opening += (sender, e) => refresh();
            refresh();
        }

        static void StyleTree(ToolStripMenuItem mi)
        {
            var dd = (ToolStripDropDownMenu)mi.DropDown;
            dd.ShowImageMargin = false;
            dd.Padding = new Padding(Theme.S(4));
            StyleTrayDropDown(dd);
            foreach (var c in mi.DropDownItems.OfType<ToolStripMenuItem>()) if (c.HasDropDownItems) StyleTree(c);
        }

        /// <summary>
        /// Liga/desliga a opção do Windows "Usar a tecla Print Screen para abrir a Ferramenta de Captura".
        /// Ao assumir o Print Screen, desliga (guardando o valor anterior); ao deixar de usar, restaura.
        /// </summary>
        void WindowsPrintScreen(bool restore)
        {
            if (!Native.IsWindows) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard", true))
                {
                    if (k == null) return;
                    var st = _store.Settings;
                    if (!restore)
                    {
                        var cur = k.GetValue("PrintScreenKeyForSnippingEnabled");
                        if (!st.WinPrtScnSaved)
                        {
                            lock (_prefLock)
                            {
                                st.WinPrtScnPrev = cur is int ? (int)cur : -1;
                                st.WinPrtScnSaved = true;
                                try { _store.SaveSettings(); }
                                catch { st.WinPrtScnSaved = false; throw; }
                            }
                        }
                        if (!(cur is int) || (int)cur != 0) k.SetValue("PrintScreenKeyForSnippingEnabled", 0, RegistryValueKind.DWord);
                    }
                    else if (st.WinPrtScnSaved)
                    {
                        if (st.WinPrtScnPrev >= 0) k.SetValue("PrintScreenKeyForSnippingEnabled", st.WinPrtScnPrev, RegistryValueKind.DWord);
                        else k.DeleteValue("PrintScreenKeyForSnippingEnabled", false);
                        lock (_prefLock)
                        {
                            st.WinPrtScnSaved = false;
                            try { _store.SaveSettings(); }
                            catch { st.WinPrtScnSaved = true; throw; }
                        }
                    }
                }
            }
            catch (Exception ex) { LogPreferenceFailure("WindowsPrintScreen", ex); }
        }

        /// <summary>Enquanto o usuário escolhe um atalho, os atalhos globais ficam desligados (senão o Print Screen dispararia a captura).</summary>
        void UnregisterAllHotkeys()
        {
            foreach (var id in new[] { HOTKEY_ID, PLAIN_ID, PREV_ID, SNIP_ID, FULL_ID }) Native.UnregisterHotKey(_msg.Handle, id);
        }

        void RegisterHotkey()
        {

            Native.UnregisterHotKey(_msg.Handle, HOTKEY_ID);
            var s = _store.Settings;
            _hotkeyOk = Native.RegisterHotKey(_msg.Handle, HOTKEY_ID, s.HotkeyMods | Native.MOD_NOREPEAT, s.HotkeyKey);
            Native.UnregisterHotKey(_msg.Handle, PLAIN_ID);
            _plainOk = s.PlainKey == 0 || Native.RegisterHotKey(_msg.Handle, PLAIN_ID, s.PlainMods | Native.MOD_NOREPEAT, s.PlainKey);
            Native.UnregisterHotKey(_msg.Handle, FULL_ID);
            if (s.QuickMenu && s.FullKey != 0 && !(s.FullMods == s.HotkeyMods && s.FullKey == s.HotkeyKey))
                Native.RegisterHotKey(_msg.Handle, FULL_ID, s.FullMods | Native.MOD_NOREPEAT, s.FullKey);
            Native.UnregisterHotKey(_msg.Handle, PREV_ID);
            _prevOk = s.PrevKey == 0 || Native.RegisterHotKey(_msg.Handle, PREV_ID, s.PrevMods | Native.MOD_NOREPEAT, s.PrevKey);
            Native.UnregisterHotKey(_msg.Handle, SNIP_ID);
            _snipNote = null;
            if (s.SnipKey == 0x2C)
            {
                // Print Screen: assume a tecla no lugar do Windows (gancho de teclado)
                _prtHook.Mods = s.SnipMods;
                _snipOk = _prtHook.Start();

                if (!_snipOk) _snipOk = Native.RegisterHotKey(_msg.Handle, SNIP_ID, s.SnipMods | Native.MOD_NOREPEAT, s.SnipKey);
                WindowsPrintScreen(!_snipOk || s.SnipMods != 0);
            }
            else
            {
                _prtHook.Stop();
                WindowsPrintScreen(true);
                _snipOk = s.SnipKey == 0 || Native.RegisterHotKey(_msg.Handle, SNIP_ID, s.SnipMods | Native.MOD_NOREPEAT, s.SnipKey);
            }
            if (s.WinCHotkey)
            {
                if (!_winCHook.Start() && _tray != null) Warn(I18n.T("Não foi possível assumir Win+C. O atalho do Windows continua ativo."));
            }
            else _winCHook.Stop();
        }

        void TogglePause() { SetPaused(!_store.Settings.Paused, 0); }

        /// <summary>Alterna entre os modos explícitos claro e escuro.</summary>
        void ToggleLightDark()
        {
            _store.Settings.ThemePreset = Theme.IsDark ? 3 : 2;
            ApplyLook(true);
            ScheduleSave();
        }

        /// <summary>Pausa a captura (minutes = 0: até retomar).</summary>
        void SetPaused(bool paused, int minutes)
        {
            _store.Settings.Paused = paused;
            _pausedUntil = paused && minutes > 0 ? DateTime.Now.AddMinutes(minutes) : DateTime.MaxValue;
            _store.Settings.PausedUntil = paused && minutes > 0 ? _pausedUntil.ToUniversalTime().Ticks : 0;
            if (paused && minutes > 0) _resumeTimer.Start(); else _resumeTimer.Stop();
            UpdateTray();
            ScheduleSave();
            if (!paused) _tray.ShowBalloonTip(1500, "Clipora", I18n.T("Captura retomada."), ToolTipIcon.None);
        }

        /// <summary>Retoma a contagem de uma pausa temporizada interrompida pelo fechamento do app.</summary>
        void RestoreTimedPause()
        {
            var st = _store.Settings;
            if (!st.Paused || st.PausedUntil <= 0) return;
            if (st.PausedUntil <= DateTime.UtcNow.Ticks) { st.Paused = false; st.PausedUntil = 0; return; }
            _pausedUntil = new DateTime(st.PausedUntil, DateTimeKind.Utc).ToLocalTime();
            _resumeTimer.Start();
        }

        void BuildPauseMenu()
        {
            _miPause.DropDownItems.Clear();
            if (_store.Settings.Paused)
            {
                _miPause.Text = _pausedUntil != DateTime.MaxValue ? I18n.F("Pausado até {0}", _pausedUntil.ToString("HH:mm")) : I18n.T("Captura pausada");
                _miPause.DropDownItems.Add(new ToolStripMenuItem(I18n.T("Retomar agora"), null, (s, e) => SetPaused(false, 0)));
            }
            else
            {
                _miPause.Text = I18n.T("Pausar captura");
                foreach (var m in new[] { 5, 15, 60 })
                {
                    int min = m;
                    _miPause.DropDownItems.Add(new ToolStripMenuItem(m == 60 ? I18n.T("Por 1 hora") : I18n.F("Por {0} minutos", m), null, (s, e) => SetPaused(true, min)));
                }
                _miPause.DropDownItems.Add(new ToolStripMenuItem(I18n.T("Até eu retomar"), null, (s, e) => SetPaused(true, 0)));
            }
            var dd = (ToolStripDropDownMenu)_miPause.DropDown;
            dd.ShowImageMargin = false; dd.Padding = new Padding(Theme.S(4)); StyleTrayDropDown(dd);
        }

        void ToggleAccumulate()
        {
            _accumulate = !_accumulate;
            _accum = null;
            _miAccum.Checked = _accumulate;
            _tray.ShowBalloonTip(3500, I18n.T(_accumulate ? "Modo acumular ligado" : "Modo acumular desligado"),
                I18n.T(_accumulate ? "Cada texto copiado agora é somado ao anterior (um por linha). Cole tudo de uma vez com Ctrl+V." : "As cópias voltam a ser itens separados."), ToolTipIcon.Info);
        }

        /// <summary>Atalho global: cola o que está copiado como texto simples (sem formatação).</summary>
        void PastePlain()
        {
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
            if (string.IsNullOrEmpty(text)) { _tray.ShowBalloonTip(1500, "Clipora", I18n.T("Não há texto copiado."), ToolTipIcon.None); return; }
            try
            {
                var data = new DataObject();
                data.SetText(text, TextDataFormat.UnicodeText);
                SetClipboard(data, ClipItem.TextKey(text));
            }
            catch { return; }
            Delay(60, Native.SendCtrlV);
        }

        // ---------------- Popup ----------------
        void QueueTrayOpen()
        {
            if (_trayOpenPosted || _exiting || _popup.IsDisposed) return;
            Point anchor = Cursor.Position;
            _trayOpenPosted = true;
            _popup.BeginInvoke((Action)(() =>
            {
                _trayOpenPosted = false;
                if (_exiting || _popup.IsDisposed) return;
                if (_popup.Visible) _popup.BringToFrontNow(false);
                else
                {
                    // A sincronização de modelos já roda no temporizador. Abrir pela bandeja não espera pelo disco.
                    _prevWindow = IntPtr.Zero;
                    _popup.ShowAt(anchor, _store.Settings.PopupPos == 2, true, false);
                }
            }));
        }

        void OpenPopup(bool fromHotkey) { OpenPopup(fromHotkey, false); }

        void OpenPopup(bool fromHotkey, bool forceWindow)
        {
            var fg = Native.GetForegroundWindow();
            if (fromHotkey && !forceWindow && _store.Settings.QuickMenu) { OpenQuickMenu(fg); return; }
            if (!_popup.Visible) RequestSync();
            if (forceWindow && !fromHotkey)
            {
                // veio do menu compacto: abre a janela completa sem perder o programa de destino
                var s0 = _store.Settings;
                Point a0 = Cursor.Position;
                if (s0.PopupPos == 1 && _prevWindow != IntPtr.Zero) { var c0 = Native.CaretPosition(_prevWindow); if (c0.HasValue) a0 = c0.Value; }
                if (_popup.Visible) _popup.BringToFrontNow(); else _popup.ShowAt(a0, s0.PopupPos == 2);
                return;
            }
            if (_popup.Visible)
            {
                // Uma janela já aberta só precisa voltar ao primeiro plano.
                if (fromHotkey && !IsOurWindow(fg)) _prevWindow = fg;
                _popup.BringToFrontNow();
                return;
            }
            _prevWindow = fromHotkey && !IsOurWindow(fg) ? fg : IntPtr.Zero;
            var s = _store.Settings;
            Point anchor = Cursor.Position;
            if (s.PopupPos == 1 && _prevWindow != IntPtr.Zero)
            {
                var caret = Native.CaretPosition(_prevWindow);
                if (caret.HasValue) anchor = caret.Value;
            }
            _popup.ShowAt(anchor, s.PopupPos == 2);
        }

        void OpenQuickMenu(IntPtr fg)
        {
            if (_quick.IsOpen) { _quick.Close(); return; }
            if (!IsOurWindow(fg)) { _prevWindow = fg; _lastExternal = fg; }
            var s = _store.Settings;
            Point at = Cursor.Position;
            if (s.PopupPos == 1 && _prevWindow != IntPtr.Zero)
            {
                var caret = Native.CaretPosition(_prevWindow);
                if (caret.HasValue) at = caret.Value;
            }
            else if (s.PopupPos == 3 && s.MenuPosition.HasValue)
            {
                var saved = s.MenuPosition.Value;
                if (Screen.AllScreens.Any(screen => screen.WorkingArea.Contains(saved))) at = saved;
            }
            try { _quick.Show(at, s.PopupPos == 2); }
            catch (Exception ex) { Warn(I18n.F("Não consegui abrir o menu: {0}", ex.Message)); OpenPopup(true, true); }
        }

        void OpenFullFromHotkey()
        {
            _quick.Close();
            var fg = Native.GetForegroundWindow();
            if (!IsOurWindow(fg)) _prevWindow = fg;
            OpenPopup(false, true);
        }

        void OnPasteClip(ClipItem item, PasteMode mode)
        {
            if (!item.CanCopy(DateTime.Now)) return;
            try
            {
                SetClipboardItem(item);
                _store.MoveToTop(item);
                ScheduleSave();
                _popup.RefreshData();
            }
            catch (Exception ex) { Warn(I18n.F("Não consegui copiar: {0}", ex.Message)); return; }
            AfterCopy(mode);
        }

        void SetClipboardItem(ClipItem item)
        {
            Image ownedImage = null;
            try { SetClipboard(DataFor(item, out ownedImage), item.Key, item); }
            finally { if (ownedImage != null) ownedImage.Dispose(); }
        }

        // The clipboard may outlive a history entry or contain a transformed selection.
        ProtectedCopy _protectedCopy;
        internal sealed class ProtectedCopy
        {
            internal readonly uint Sequence;
            internal readonly DateTime Expires;
            readonly byte[] _hash;

            static byte[] Hash(string text)
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return sha.ComputeHash(System.Text.Encoding.Unicode.GetBytes(text));
            }

            internal ProtectedCopy(uint sequence, ClipItem item)
            {
                Sequence = sequence;
                Expires = item.Expires;
                _hash = Hash(item.Text);
            }

            internal bool Matches(uint sequence, string text)
            {
                return sequence != 0 && sequence == Sequence && _hash.SequenceEqual(Hash(text));
            }

            internal bool Due(uint sequence, string text, DateTime now)
            {
                return now >= Expires && Matches(sequence, text);
            }
        }

        void TrackCopy(uint sequence, ClipItem item)
        {
            _protectedCopy = item != null && item.Sensitive && item.Kind == ClipKind.Text
                ? new ProtectedCopy(sequence, item) : null;
        }

        internal static DataObject DataFor(ClipItem item, out Image ownedImage)
        {
            ownedImage = null;
            var data = new DataObject();
            if (item.Kind == ClipKind.Image)
            {
                var image = item.FullImage();
                if (image == null) throw new InvalidDataException(I18n.T("Imagem inválida ou grande demais para abrir."));
                ownedImage = image;
                data.SetImage(image);
            }
            else if (item.Kind == ClipKind.Files)
            {
                var sc = new StringCollection();
                sc.AddRange(item.Text.Split('\n'));
                data.SetFileDropList(sc);
            }
            else data.SetText(item.Text, TextDataFormat.UnicodeText);
            return data;
        }

        // ---------------- Colar "de passagem" (abreviações e atalhos de modelo) ----------------
        /// <summary>Cola um texto no programa em foco sem trocar de vez o que está copiado.</summary>
        /// <summary>Área de transferência do usuário guardada enquanto um texto temporário está nela.</summary>
        class SavedClipboard
        {
            public DataObject Data;
            public string Key;
            public Image Image;
            public ClipItem Secret;
            public uint Transient;
            public void Dispose() { if (Image != null) { Image.Dispose(); Image = null; } }
        }
        SavedClipboard _pendingRestore;
        int _transientCount;

        SavedClipboard SnapshotClipboard()
        {
            var saved = new SavedClipboard();
            try
            {
                if (Clipboard.ContainsText())
                {
                    var t = Clipboard.GetText();
                    saved.Data = new DataObject();
                    saved.Data.SetText(t, TextDataFormat.UnicodeText);
                    saved.Key = ClipItem.TextKey(t);
                    if (_protectedCopy != null && _protectedCopy.Matches(Native.GetClipboardSequenceNumber(), t))
                    {
                        saved.Secret = new ClipItem { Text = t };
                        saved.Secret.ProtectUntil(_protectedCopy.Expires);
                    }
                }
                else if (Clipboard.ContainsFileDropList()) { saved.Data = new DataObject(); saved.Data.SetFileDropList(Clipboard.GetFileDropList()); saved.Key = "files"; }
                else if (Clipboard.ContainsImage()) { saved.Image = Clipboard.GetImage(); if (saved.Image != null) { saved.Data = new DataObject(); saved.Data.SetImage(saved.Image); saved.Key = "I:"; } }
            }
            catch { saved.Data = null; saved.Dispose(); }
            return saved;
        }

        void PasteTransient(string text, int cursorBack = 0)
        {
            // Duas colagens seguidas: a área de transferência ainda tem o texto temporário anterior,
            // então o conteúdo original continua sendo o que foi guardado da primeira vez.
            var pending = _pendingRestore;
            var saved = pending != null && Native.GetClipboardSequenceNumber() == pending.Transient ? pending : SnapshotClipboard();
            try
            {
                var data = new DataObject();
                data.SetText(text, TextDataFormat.UnicodeText);
                SetClipboard(data, ClipItem.TextKey(text));
                saved.Transient = Native.GetClipboardSequenceNumber();
            }
            catch { if (saved != pending) saved.Dispose(); return; }
            if (pending != null && pending != saved) pending.Dispose();
            _pendingRestore = saved.Data != null ? saved : null;
            int count = ++_transientCount;
            Delay(40, () =>
            {
                Native.SendCtrlV();
                if (cursorBack > 0) Delay(55, () => Native.SendKey(0x25 /* VK_LEFT */, false, cursorBack));
                if (saved.Data != null)
                    Delay(700, () =>
                    {
                        if (count != _transientCount) return; // uma colagem mais nova fará a restauração
                        try
                        {
                            if (!CanRestore(saved.Transient, Native.GetClipboardSequenceNumber(), saved.Secret, DateTime.Now)) return;
                            _restoring = true;
                            SetClipboard(saved.Data, saved.Key == "files" ? null : saved.Key, saved.Secret);
                        }
                        catch { }
                        finally { saved.Dispose(); _pendingRestore = null; Delay(300, () => _restoring = false); }
                    });
            });
        }
        internal static bool CanRestore(uint transient, uint current, ClipItem savedSecret, DateTime now)
        {
            return transient != 0 && transient == current && (savedSecret == null || savedSecret.CanCopy(now));
        }

        bool _restoring;

        void OnExpand(Template tp, int erase)
        {
            if (erase > 0) Native.SendKey(0x08, false, erase); // Backspace
            int cursorBack;
            string text = Store.ExpandTemplate(tp.Text, SafeClipboardText(), out cursorBack);
            Delay(30, () => PasteTransient(text, cursorBack));
        }

        string SafeClipboardText() { try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { return ""; } }

        // ---------------- Atalhos próprios dos modelos ----------------
        readonly Dictionary<int, Template> _tplHot = new Dictionary<int, Template>();
        string _lastHotFail = "";

        void RegisterTemplateHotkeys()
        {
            foreach (var id in _tplHot.Keys.ToList()) Native.UnregisterHotKey(_msg.Handle, id);
            _tplHot.Clear();
            var fails = new List<string>();
            int next = 0xD000;
            foreach (var t in _store.Templates.Where(x => x.HotKey != 0))
            {
                int id = next++;
                if (Native.RegisterHotKey(_msg.Handle, id, t.HotMods | Native.MOD_NOREPEAT, t.HotKey)) _tplHot[id] = t;
                else fails.Add(t.Name + " (" + Settings.HotkeyToText(t.HotMods, t.HotKey) + ")");
            }
            string f = string.Join(", ", fails);
            if (f.Length > 0 && f != _lastHotFail) Warn(I18n.F("Atalho já usado por outro programa: {0}", f));
            _lastHotFail = f;
        }

        void RefreshTemplateFeatures()
        {
            RegisterTemplateHotkeys();
            _expander.Load(_store.Templates);
            if (_store.Settings.Abbreviations && _expander.Count > 0) _expander.Start(); else _expander.Stop();
        }

        // ---------------- Colar o item anterior (Alt+Shift+V) ----------------
        int _prevIdx;
        DateTime _prevLast;
        uint _prevSeq; // sequência da área de transferência após a última colagem do ciclo
        readonly System.Windows.Forms.Timer _prevRestore = new System.Windows.Forms.Timer { Interval = 3500 };

        void PastePrevious()
        {
            var list = _store.History;
            if (list.Count < 2) { Toast.Show(I18n.T("Nada anterior"), I18n.T("O histórico ainda não tem um item anterior.")); return; }
            bool cycling = _prevIdx > 0 && (DateTime.Now - _prevLast).TotalSeconds < 3.5;
            if (cycling) { Native.SendKey(0x5A, true); _prevIdx++; } // Ctrl+Z desfaz a colagem anterior
            else _prevIdx = 1;
            if (_prevIdx >= list.Count) _prevIdx = 1;
            var item = list[_prevIdx];
            if (!item.CanCopy(DateTime.Now)) return;
            try { SetClipboardItem(item); } catch { return; }
            _prevSeq = Native.GetClipboardSequenceNumber();
            Delay(cycling ? 90 : 40, Native.SendCtrlV);
            Toast.Show(_prevIdx == 1 ? I18n.T("Colado o item anterior") : I18n.F("Colado o {0}º item", _prevIdx + 1), I18n.F("{0}   ·   aperte de novo para voltar mais um", item.Preview));
            _prevLast = DateTime.Now;
            _prevRestore.Stop(); _prevRestore.Start();
        }

        void EndPreviousCycle()
        {
            _prevRestore.Stop();
            _prevIdx = 0;
            // volta a área de transferência para o item mais recente, se nada foi copiado nesse intervalo
            if (_store.History.Count > 0 && Native.GetClipboardSequenceNumber() == _prevSeq)
            {
                var top = _store.History[0];
                if (!top.CanCopy(DateTime.Now)) return;
                try { SetClipboardItem(top); } catch { }
            }
        }

        void OnPasteText(string text, PasteMode mode, IntPtr preferredTarget = default(IntPtr), int cursorBack = 0)
        {
            try
            {
                var data = new DataObject();
                data.SetText(text, TextDataFormat.UnicodeText);
                SetClipboard(data, ClipItem.TextKey(text));
            }
            catch (Exception ex) { Warn(I18n.F("Não consegui copiar: {0}", ex.Message)); return; }
            AfterCopy(mode, preferredTarget, cursorBack);
        }

        bool ContainsCurrentSecret(string text, uint sequence)
        {
            string current = SafeClipboardText();
            return current.Length > 0 && _protectedCopy != null && _protectedCopy.Matches(sequence, current)
                && text.Contains(current);
        }

        internal static void ExcludeProtectedCopy(DataObject data)
        {
            data.SetData("CanIncludeInClipboardHistory", false, new MemoryStream(new byte[4]));
            data.SetData("CanUploadToCloudClipboard", false, new MemoryStream(new byte[4]));
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", false, new MemoryStream(new byte[4]));
        }

        void SetClipboard(DataObject data, string key, ClipItem source = null)
        {
            if (source == null && _protectedCopy != null && data.ContainsText())
            {
                string text = data.GetText();
                uint sequence = Native.GetClipboardSequenceNumber();
                // Plain-text paste and templates using {area} may copy the active secret again.
                if (_protectedCopy.Matches(sequence, text) ||
                    (sequence == _protectedCopy.Sequence && ContainsCurrentSecret(text, sequence)))
                {
                    source = new ClipItem { Text = text };
                    source.ProtectUntil(_protectedCopy.Expires);
                }
            }
            if (source != null && !source.CanCopy(DateTime.Now)) throw new InvalidOperationException(I18n.T("Conteúdo oculto"));
            _ignoreKey = key;
            _ignoreUntil = DateTime.Now.AddSeconds(2);
            if (source != null && source.Sensitive) ExcludeProtectedCopy(data);
            Clipboard.SetDataObject(data, true, 8, 60);
            TrackCopy(Native.GetClipboardSequenceNumber(), source);
        }

        // ---------------- Último programa usado (destino da colagem) ----------------
        IntPtr _lastExternal;
        readonly uint _myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        readonly System.Windows.Forms.Timer _fgTimer = new System.Windows.Forms.Timer { Interval = 250 };
        IntPtr _fgHook;

        bool IsOurWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return true;
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            return pid == _myPid;
        }

        void TrackForeground()
        {
            var fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || IsOurWindow(fg)) return;
            var cls = Native.ClassName(fg);
            if (cls == "Shell_TrayWnd" || cls == "Progman" || cls == "WorkerW" || cls == "Shell_SecondaryTrayWnd" || cls == "NotifyIconOverflowWindow") return;
            _lastExternal = fg;
        }

        void AfterCopy(PasteMode mode, IntPtr preferredTarget = default(IntPtr), int cursorBack = 0)
        {
            if (mode != PasteMode.Auto || !_store.Settings.AutoPaste) return;
            // cola no último programa usado (antes de clicar no Clipora)
            var target = preferredTarget != IntPtr.Zero && Native.IsWindow(preferredTarget) ? preferredTarget :
                _lastExternal != IntPtr.Zero && Native.IsWindow(_lastExternal) ? _lastExternal : _prevWindow;
            if (target == IntPtr.Zero || !Native.IsWindow(target)) { Toast.Show(I18n.T("Copiado ✓"), I18n.T("Cole com Ctrl+V onde quiser.")); return; }
            Native.ForceForeground(target);
            var t = new System.Windows.Forms.Timer { Interval = 90 };
            t.Tick += (s, e) =>
            {
                t.Stop(); t.Dispose();
                if (Native.GetForegroundWindow() != target) Native.ForceForeground(target);
                Native.SendCtrlV();
                if (cursorBack > 0) Delay(55, () => Native.SendKey(0x25 /* VK_LEFT */, false, cursorBack));
            };
            t.Start();
        }

        // ---------------- Captura da área de transferência ----------------
        int _clipSeq;

        internal void OnClipboardUpdate()
        {
            if (_store.Settings.Paused || _restoring) return;
            int seq = ++_clipSeq;
            var owner = Native.GetClipboardOwner();
            var fgw = Native.GetForegroundWindow();
            TryCaptureClipboard(seq, 0, owner, fgw);
        }

        void TryCaptureClipboard(int seq, int attempt, IntPtr owner, IntPtr fgw)
        {
            if (seq != _clipSeq || _store.Settings.Paused || _restoring) return;
            uint sequence = Native.GetClipboardSequenceNumber();
            ClipItem item = null;
            string fullSource = null;
            Bitmap picture = null;
            try { item = ReadClipboard(owner, fgw, out fullSource, out picture); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                if (attempt < 5) Delay(45, () => TryCaptureClipboard(seq, attempt + 1, owner, fgw));
                return;
            }
            catch { return; }
            if (item == null) return;
            if (sequence != Native.GetClipboardSequenceNumber())
            {
                if (picture != null) picture.Dispose();
                if (attempt < 5) Delay(45, () => TryCaptureClipboard(seq, attempt + 1, owner, fgw));
                return;
            }
            if (picture != null)
            {
                // a chave da imagem só existe depois de codificada: não consultar item.Key aqui
                if (_ignoreKey != null && DateTime.Now < _ignoreUntil && _ignoreKey.StartsWith("I:")) { picture.Dispose(); return; }
                _ignoreKey = null;
                TrackCopy(sequence, null);
                CaptureImage(picture, item);
                return;
            }
            if (_ignoreKey != null && DateTime.Now < _ignoreUntil &&
                (item.Key == _ignoreKey || (item.Kind == ClipKind.Image && _ignoreKey.StartsWith("I:")))) return;
            _ignoreKey = null;
            if (item.IsEmojiOrSymbol) return;

            var original = item;
            // Links: tira parâmetros de rastreamento (utm_, fbclid…) também do que será colado
            if (item.Kind == ClipKind.Text && _store.Settings.CleanLinks)
            {
                var clean = Transforms.CleanUrl((item.Text ?? "").Trim());
                if (clean != null)
                {
                    item = new ClipItem { Kind = ClipKind.Text, Text = clean, Source = item.Source };
                    ReplaceClipboardText(item, sequence);
                }
            }

            // Senhas, tokens e códigos: ficam ocultos e somem sozinhos
            _store.ProtectText(item, fullSource ?? item.Source);
            if (original != item && item.Sensitive) original.ProtectUntil(item.Expires);
            TrackCopy(sequence, original);

            // Modo acumular: soma o texto ao item anterior (nunca mistura segredos)
            if (_accumulate && item.Kind == ClipKind.Text && !item.Sensitive)
            {
                if (_accum != null && !_accum.Sensitive && _store.History.Contains(_accum))
                {
                    _accum.SetText(_accum.Text.TrimEnd('\r', '\n') + "\r\n" + item.Text);
                    _store.ProtectText(_accum, _accum.Source);
                    _store.ProtectDuplicates(_accum);
                    _store.MoveToTop(_accum);
                    ReplaceClipboardText(_accum, sequence);
                    ScheduleSave(); _popup.RefreshData(); _quick.RefreshHistory();
                    return;
                }
                _accum = item;
            }

            if (_store.AddClipboardItem(item)) { ScheduleSave(); _popup.RefreshData(); _quick.RefreshHistory(); }
        }

        // ---------------- Imagens: PNG em segundo plano ----------------
        // Codificar 4K leva ~110 ms: fora da interface, em fila, na ordem das cópias.
        const int MaxImageBytes = 25 * 1024 * 1024;
        readonly Queue<KeyValuePair<System.Threading.Tasks.Task<byte[]>, ClipItem>> _images =
            new Queue<KeyValuePair<System.Threading.Tasks.Task<byte[]>, ClipItem>>();
        System.Threading.Tasks.Task _imageTail = System.Threading.Tasks.Task.FromResult(0);

        async void CaptureImage(Bitmap picture, ClipItem item)
        {
            if (_images.Count >= 4) CommitImages(true); // cada bitmap 4K ocupa ~33 MB
            var encode = _imageTail.ContinueWith(previous =>
            {
                try { using (picture) return Store.ToPng(picture); }
                catch (Exception ex) { CrashLog.Write("Imagem copiada", ex); return null; }
            }, System.Threading.Tasks.TaskScheduler.Default);
            _imageTail = encode;
            _images.Enqueue(new KeyValuePair<System.Threading.Tasks.Task<byte[]>, ClipItem>(encode, item));
            await encode;
            if (!_exiting) CommitImages(false);
        }

        /// <summary>Leva para o histórico as imagens prontas; antes de salvar ou limpar, espera as que faltam.</summary>
        void CommitImages(bool wait)
        {
            bool changed = false;
            while (_images.Count > 0 && (wait || _images.Peek().Key.IsCompleted))
            {
                var next = _images.Dequeue();
                var png = next.Key.Result;
                if (png == null || png.Length > MaxImageBytes) continue;
                next.Value.ImagePng = png;
                changed |= _store.AddCapturedImage(next.Value);
            }
            if (!changed) return;
            ScheduleSave();
            if (_popup == null) return;
            _popup.RefreshData(); _quick.RefreshHistory();
        }

        /// <summary>Selftest: imagem ainda na fila é salva e não passa à frente de um texto copiado depois.</summary>
        internal static bool CheckPendingImage(string directory)
        {
            var store = new Store(directory);
            using (var app = new App(store))
            {
                var image = new ClipItem { Kind = ClipKind.Image, ImageW = 8, ImageH = 8, Time = DateTime.Now.AddSeconds(-1) };
                app._exiting = true; // sem laço de mensagens: só o SaveAll leva a imagem ao histórico
                app.CaptureImage(new Bitmap(8, 8), image);
                store.AddClipboardItem(new ClipItem { Text = "copied after the image" });
                var error = app.SaveAll();
                app._tray.Dispose();
                var reopened = new Store(directory);
                reopened.Load();
                return error == null && reopened.History.Count == 2 && reopened.History[0].Kind == ClipKind.Text
                    && reopened.History[1].Kind == ClipKind.Image && reopened.History[1].ImagePng != null;
            }
        }

        void ExpireSecrets()
        {
            _popup.ExpireUndoSecrets();
            var gone = _store.ExpireSecrets();
            if (gone.Count > 0)
            {
                _popup.RefreshData();
                _quick.RefreshHistory();
            }
            var pending = _protectedCopy;
            if (pending == null || DateTime.Now < pending.Expires) return;
            try
            {
                uint sequence = Native.GetClipboardSequenceNumber();
                if (sequence != pending.Sequence) { _protectedCopy = null; return; }
                if (Clipboard.ContainsText() && pending.Due(sequence, Clipboard.GetText(), DateTime.Now)
                    && Native.OpenClipboard(IntPtr.Zero))
                {
                    // No other writer can change the clipboard between comparison and clear.
                    try
                    {
                        if (sequence == Native.GetClipboardSequenceNumber() && Native.EmptyClipboard())
                            _protectedCopy = null;
                    }
                    finally { Native.CloseClipboard(); }
                }
            }
            catch { } // Retry on the next timer tick if the clipboard is busy.
        }

        void ReplaceClipboardText(ClipItem item, uint sequence)
        {
            string text = item.Text;
            // feito logo depois, fora do aviso atual; o próximo aviso (o nosso) é ignorado pela chave
            Delay(30, () =>
            {
                try
                {
                    if (sequence != Native.GetClipboardSequenceNumber() || item.Text != text || !item.CanCopy(DateTime.Now)) return;
                    var d = new DataObject();
                    d.SetText(text, TextDataFormat.UnicodeText);
                    SetClipboard(d, ClipItem.TextKey(text), item);
                }
                catch { }
            });
        }

        string _ignoreAppsRaw;
        HashSet<string> _ignoreAppsSet;
        /// <summary>Nome de processo sem a extensão, em qualquer caixa (".exe", ".EXE").</summary>
        internal static string StripExe(string name)
        {
            name = (name ?? "").Trim();
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4).Trim() : name;
        }

        HashSet<string> GetIgnoreApps()
        {
            string raw = _store.Settings.IgnoreApps ?? "";
            if (_ignoreAppsSet != null && _ignoreAppsRaw == raw) return _ignoreAppsSet;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (raw.Length > 0)
            {
                var parts = raw.Split(';');
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = StripExe(parts[i]);
                    if (p.Length > 0) set.Add(p);
                }
            }
            _ignoreAppsRaw = raw;
            _ignoreAppsSet = set;
            return set;
        }

        ClipItem ReadClipboard(IntPtr owner, IntPtr fgw, out string fullSource, out Bitmap picture)
        {
            fullSource = null;
            picture = null;
            var obj = Clipboard.GetDataObject();
            if (obj == null) return null;
            // Respeita gerenciadores de senha e apps que pedem para não registrar
            if (obj.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || obj.GetDataPresent("Clipboard Viewer Ignore")) return null;
            if (obj.GetDataPresent("CanIncludeInClipboardHistory"))
            {
                var ms = obj.GetData("CanIncludeInClipboardHistory") as MemoryStream;
                if (ms != null && ms.Length >= 4) { var b = ms.ToArray(); if (BitConverter.ToInt32(b, 0) == 0) return null; }
            }

            if (owner == IntPtr.Zero) owner = Native.GetClipboardOwner();
            if (fgw == IntPtr.Zero) fgw = Native.GetForegroundWindow();
            var ignore = GetIgnoreApps();
            if (ignore.Count > 0)
            {
                string p1 = Native.ProcessName(owner), p2 = Native.ProcessName(fgw);
                if ((p1.Length > 0 && ignore.Contains(p1)) || (p2.Length > 0 && ignore.Contains(p2))) return null;
            }
            fullSource = Native.GetWindowTitle(fgw);
            string source = fullSource;
            int dash = source.LastIndexOf(" - ");
            if (dash > 0 && dash < source.Length - 3) source = source.Substring(dash + 3);
            if (source.Length > 40) source = source.Substring(0, 40) + "…";

            if (obj.GetDataPresent(DataFormats.FileDrop))
            {
                var files = obj.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                    return new ClipItem { Kind = ClipKind.Files, Text = string.Join("\n", files), Source = source };
            }
            if (obj.GetDataPresent(DataFormats.UnicodeText))
            {
                var text = obj.GetData(DataFormats.UnicodeText) as string;
                if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return null;
                if (text.Length > 2000000) text = text.Substring(0, 2000000);
                return new ClipItem { Kind = ClipKind.Text, Text = text, Source = source };
            }
            if (_lastCapture != null && obj.GetDataPresent(CaptureTokenFormat, false))
            {
                var marker = obj.GetData(CaptureTokenFormat, false) as MemoryStream;
                if (marker != null && marker.Length == _captureToken.Length && marker.ToArray().SequenceEqual(_captureToken))
                {
                    var capture = _lastCapture;
                    if (!_store.Settings.SaveImages || capture.ImagePng.Length > 25 * 1024 * 1024) return null;
                    return new ClipItem { Kind = ClipKind.Image, ImagePng = capture.ImagePng, ImageW = capture.ImageW, ImageH = capture.ImageH, Source = source };
                }
            }
            _lastCapture = null;
            _captureToken = null;

            if (_store.Settings.SaveImages && Clipboard.ContainsImage())
            {
                var img = Clipboard.GetImage();
                if (img == null) return null;
                picture = img as Bitmap ?? new Bitmap(img);
                if (!ReferenceEquals(picture, img)) img.Dispose();
                return new ClipItem { Kind = ClipKind.Image, ImageW = picture.Width, ImageH = picture.Height, Source = source };
            }
            return null;
        }

        // ---------------- Configurações ----------------
        bool _settingsOpen;
        SettingsForm _warmSettings;
        string _warmKey;
        System.Windows.Forms.Timer _warmTimer;

        /// <summary>O que, se mudar, deixa umas Configurações já montadas desatualizadas.</summary>
        string SettingsKey()
        {
            var lines = _store.SettingsText().Split('\n').Where(l => !(l.StartsWith("LastTab=") || l.StartsWith("Recent") || l.StartsWith("Fav") ||
                l.StartsWith("Popup") || l.StartsWith("LastFolder") || l.StartsWith("Paused") || l.StartsWith("Preview") || l.StartsWith("Sidebar") || l.StartsWith("SyncStamp") || l.StartsWith("Settings") || l.StartsWith("SkinTone")));
            return string.Join("\n", lines) + "|" + I18n.ActiveLang + "|" + _store.Templates.Count + "|" + _store.Folders.Count + "|" + Theme.Scale;
        }

        /// <summary>
        /// Monta as Configurações em segundo plano (quando a janela está parada) para abrirem na hora.
        /// Se algo mudar antes do clique, a versão pronta é descartada e montada de novo.
        /// </summary>
        void ScheduleWarmSettings()
        {
            if (_warmTimer == null)
            {
                _warmTimer = new System.Windows.Forms.Timer { Interval = 1500 };
                _warmTimer.Tick += (s, e) =>
                {
                    _warmTimer.Stop();
                    if (_settingsOpen || _popup == null || _popup.IsDisposed || _exiting) return;
                    try
                    {
                        string key = SettingsKey();
                        if (_warmSettings != null && _warmKey == key) return;
                        // montar as Configurações ocupa a janela por um instante: com a janela aberta, só quando a pessoa está parada
                        if (Native.IdleMilliseconds < 2500) { _warmTimer.Start(); return; }
                        if (_warmSettings != null) { _warmSettings.Dispose(); _warmSettings = null; }
                        var f = new SettingsForm(_store) { InstallUpdate = InstallUpdate };
                        f.CreateControl();
                        _warmSettings = f; _warmKey = key;
                    }
                    catch { _warmSettings = null; }
                };
            }
            _warmTimer.Stop();
            _warmTimer.Start();
        }

        /// <summary>Abre as Configurações DENTRO da janela principal (não em janela separada).</summary>
        void ShowSettings()
        {
            if (_settingsOpen) { _popup.BringToFrontNow(); return; }
            _settingsOpen = true;
            if (_warmTimer != null) _warmTimer.Stop();
            bool wasHidden = !_popup.Visible;
            bool previewBefore = _store.Settings.ShowPreview;
            SettingsForm f;
            if (_warmSettings != null && !_warmSettings.IsDisposed && _warmKey == SettingsKey()) f = _warmSettings;
            else
            {
                if (_warmSettings != null) _warmSettings.Dispose();
                f = new SettingsForm(_store) { InstallUpdate = InstallUpdate };
            }
            _warmSettings = null;
            Action<SettingsForm> onClosed = null;
            onClosed = done =>
            {
                _popup.SettingsClosed -= onClosed;
                try
                {
                    if (done.TemplatesImported) { ScheduleSave(); _popup.RefreshData(); }
                    if (done.Saved)
                    {
                        if (done.ClearRequested) { CommitImages(true); _store.History.RemoveAll(h => !h.Pinned); }
                        ApplyLook(true);
                        _popup.ApplyWindowOptions();
                        _store.Trim();
                        RegisterHotkey();
                        RefreshTemplateFeatures();
                        if (done.SyncChanged) { _store.StartSync(); _popup.RefreshData(); }
                        ApplyStartup();
                        UpdateTray();
                        // The normal save queue serializes writes and reports failures.
                        if (!_hotkeyOk) Warn(I18n.F("{0} já é usado por outro programa. Escolha outro atalho.", _store.Settings.HotkeyText));
                        else if (!_snipOk) Warn(I18n.F("{0} (captura de tela) já é usado por outro programa.", Settings.HotkeyToText(_store.Settings.SnipMods, _store.Settings.SnipKey)));
                        else if (!_prevOk) Warn(I18n.F("{0} (colar item anterior) já é usado por outro programa.", Settings.HotkeyToText(_store.Settings.PrevMods, _store.Settings.PrevKey)));
                        else if (!_plainOk) Warn(I18n.F("{0} (colar texto simples) já é usado por outro programa.", Settings.HotkeyToText(_store.Settings.PlainMods, _store.Settings.PlainKey)));
                    }
                    else RegisterHotkey();
                }
                finally
                {
                    _settingsOpen = false;
                    ScheduleSave();
                    if (!done.CleanNavigation) _popup.AfterSettings(previewBefore != _store.Settings.ShowPreview);
                    ScheduleWarmSettings();
                }
            };
            _popup.SettingsClosed += onClosed;
            _popup.ShowEmbedded(f);
            if (wasHidden) { _prevWindow = IntPtr.Zero; _popup.ShowAt(Cursor.Position, true, false); }
            else _popup.BringToFrontNow();
        }

        void ApplyStartup()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (k == null) return;
                    if (k.GetValue("CLCL Moderno") != null) k.DeleteValue("CLCL Moderno", false); // nome antigo
                    if (_store.Settings.StartWithWindows) k.SetValue("Clipora", "\"" + Application.ExecutablePath + "\"");
                    else if (k.GetValue("Clipora") != null) k.DeleteValue("Clipora", false);
                }
            }
            catch (Exception ex) { Warn(I18n.F("Não consegui configurar a inicialização: {0}", ex.Message)); }
        }

        void Warn(string text) { _tray.ShowBalloonTip(5000, "Clipora", text, ToolTipIcon.Warning); }

        // ---------------- Salvar / sair ----------------
        bool _pulling;
        async void RequestSync()
        {
            if (_pulling || _exiting || _settingsOpen || _store.SyncFile == null ||
                _saveTimer.Enabled || (_historyWrite != null && !_historyWrite.IsCompleted)) return;
            _pulling = true;
            try
            {
                var read = _store.PreparePull();
                var apply = await System.Threading.Tasks.Task.Run(() => { lock (_prefLock) return read(); });
                if (apply == null) return;
                bool accept = !_exiting && !_settingsOpen && !_saveTimer.Enabled &&
                    (_historyWrite == null || _historyWrite.IsCompleted);
                if (!apply(accept)) return;
                RefreshTemplateFeatures();
                _popup.RefreshData();
                ScheduleSave();
            }
            finally { _pulling = false; }
        }

        void ScheduleSave() { _sessionSaved = false; _saveTimer.Stop(); _saveTimer.Start(); }

        System.Threading.Tasks.Task _historyWrite;

        readonly object _prefLock = new object();

        void OnHotkeyEditingChanged(bool editing)
        {
            _prtHook.Paused = editing;
            _winCHook.Paused = editing;
            if (editing) UnregisterAllHotkeys();
            else RegisterHotkey();
        }

        async void SaveInBackground()
        {
            if (_historyWrite != null && !_historyWrite.IsCompleted) { ScheduleSave(); return; }
            var preparation = PerfProbe.Start();
            var write = _store.PrepareHistorySave();
            var writeTemplates = _store.PrepareTemplatesSave();
            if (preparation != null) PerfProbe.Record("prepare", preparation.ElapsedMilliseconds);
            Exception historyFailure = null;
            long syncStamp = 0;
            var task = System.Threading.Tasks.Task.Run(() =>
            {
                var writing = PerfProbe.Start();
                try { write(); } catch (Exception ex) { historyFailure = ex; }
                finally { if (writing != null) PerfProbe.Record("history", writing.ElapsedMilliseconds); }
                lock (_prefLock) return SavePreferenceSnapshot(() => { syncStamp = writeTemplates(); });
            });
            _historyWrite = task;
            string preferenceError = await task;
            if (syncStamp > _store.Settings.SyncStamp) _store.Settings.SyncStamp = syncStamp;
            if (_historyWrite != task) return;
            ReportHistorySave(historyFailure);
            if (preferenceError != null && preferenceError != _lastPreferenceError) Warn(preferenceError);
            _lastPreferenceError = preferenceError;
        }

        string SaveAll()
        {
            CommitImages(true);
            var previous = _historyWrite;
            _historyWrite = null;
            if (previous != null) { try { previous.Wait(); } catch (AggregateException) { } }
            try { _store.PrepareHistorySave()(); ReportHistorySave(null); }
            catch (Exception ex) { ReportHistorySave(ex); }
            lock (_prefLock)
            {
                _lastPreferenceError = SavePreferences();
                return _lastPreferenceError;
            }
        }

        void ReportHistorySave(Exception failure)
        {
            if (failure == null) _historySaveFailed = false;
            else
            {
                if (!_historySaveFailed)
                {
                    _historySaveFailed = true;
                    CrashLog.Write("SaveHistory", failure);
                    _tray.ShowBalloonTip(6000, I18n.T("Clipora · Histórico"),
                        I18n.T("Falha ao salvar o histórico. Verifique o espaço em disco e as permissões da pasta de dados.") +
                            "\n" + Shorten(failure.Message, 140),
                        ToolTipIcon.Warning);
                }
            }
        }

        static string Shorten(string s, int max) { s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim(); return s.Length <= max ? s : s.Substring(0, max - 1) + "…"; }

        string SavePreferences() { return SavePreferenceSnapshot(_store.SaveTemplates); }

        string SavePreferenceSnapshot(Action saveTemplates)
        {
            bool templatesFailed = false, settingsFailed = false;
            try { saveTemplates(); } catch (Exception ex) { templatesFailed = true; LogPreferenceFailure("SaveTemplates", ex); }
            var writing = PerfProbe.Start();
            try { _store.SaveSettings(); } catch (Exception ex) { settingsFailed = true; LogPreferenceFailure("SaveSettings", ex); }
            finally { if (writing != null) PerfProbe.Record("settings", writing.ElapsedMilliseconds); }
            if (templatesFailed && settingsFailed) return I18n.T("Não foi possível salvar os modelos e as configurações.");
            if (templatesFailed) return I18n.T("Não foi possível salvar os modelos.");
            if (settingsFailed) return I18n.T("Não foi possível salvar as configurações.");
            return null;
        }

        void LogPreferenceFailure(string operation, Exception failure)
        {
            CrashLog.Write(operation, failure);
        }

        bool UpdateIdle
        {
            get { return !_popup.Visible && !_quick.IsOpen && !_settingsOpen && !_snip.IsBusy && Native.IdleMilliseconds >= 60000; }
        }

        async void CheckAutomaticUpdate()
        {
            if (_exiting) return;
            if (!_store.Settings.AutoUpdate)
            {
                if (_pendingAutomaticUpdate != null)
                {
                    _pendingAutomaticUpdate.Dispose();
                    _pendingAutomaticUpdate = null;
                }
                _nextUpdateCheck = DateTime.MinValue;
                return;
            }
            if (_downloadingUpdate || _settingsOpen) return;
            if (_pendingAutomaticUpdate == null)
            {
                if (DateTime.UtcNow < _nextUpdateCheck) return;
                _nextUpdateCheck = DateTime.UtcNow.AddHours(6);
                _downloadingUpdate = true;
                try
                {
                    var update = await System.Threading.Tasks.Task.Run(() => Updater.CheckLatest());
                    if (_exiting || !_store.Settings.AutoUpdate || !update.HasUpdate) return;
                    if (!AutomaticUpdate.Supports(Application.ExecutablePath))
                    {
                        _tray.ShowBalloonTip(5000, "Clipora",
                            I18n.T("Nova versão disponível em Configurações → Sobre."), ToolTipIcon.Info);
                        return;
                    }
                    string failure = null;
                    var package = await System.Threading.Tasks.Task.Run(() => AutomaticUpdate.Download(null, out failure));
                    if (_exiting || !_store.Settings.AutoUpdate)
                    {
                        if (package != null) package.Dispose();
                        return;
                    }
                    _pendingAutomaticUpdate = package;
                    if (package == null)
                    {
                        // bloqueio da rede (antivírus do proxy) não muda em minutos: tenta de novo só no dia seguinte
                        _nextUpdateCheck = DateTime.UtcNow.AddMinutes(failure == AutomaticUpdate.BlockedByNetwork ? 24 * 60 : 30);
                        LogPreferenceFailure("AutomaticUpdateDownload", new IOException(failure));
                    }
                }
                catch (Exception ex) { LogPreferenceFailure("AutomaticUpdateCheck", ex); }
                finally { _downloadingUpdate = false; }
            }
            if (_pendingAutomaticUpdate == null || !UpdateIdle) return;
            var ready = _pendingAutomaticUpdate;
            _pendingAutomaticUpdate = null;
            using (ready)
            {
                string error = InstallUpdate(ready, true);
                if (error != null)
                {
                    _nextUpdateCheck = DateTime.UtcNow.AddMinutes(30);
                    LogPreferenceFailure("AutomaticUpdate", new IOException(error));
                }
            }
        }

        string InstallUpdate(AutomaticUpdate.Package package, bool notifyUpdates)
        {
            if (_snip.IsBusy) return I18n.T("Conclua a captura antes de instalar.");
            bool previous = _store.Settings.AutoUpdate;
            _store.Settings.AutoUpdate = notifyUpdates;
            string preferenceError = SaveAll();
            if (preferenceError != null)
            {
                _store.Settings.AutoUpdate = previous;
                return preferenceError + " " + I18n.T("A instalação foi adiada.");
            }
            if (_historySaveFailed || _store.HistoryReadFailed)
                return I18n.T("O Clipora não pôde confirmar o salvamento do histórico. A instalação foi adiada.");
            if (!package.Launch(Application.ExecutablePath))
                return I18n.T("Não foi possível iniciar o instalador.");
            Shutdown();
            return null;
        }

        void Exit()
        {
            string preferenceError = SaveAll();
            if (preferenceError != null && MessageBox.Show(preferenceError + " " + I18n.T("Deseja sair mesmo assim?"),
                "Clipora", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if ((_historySaveFailed || (_store.HistoryReadFailed && _store.History.Count > 0)) && MessageBox.Show(
                I18n.T("O histórico ainda não foi salvo. Deseja sair mesmo assim?"),
                I18n.T("Clipora · Histórico"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Shutdown();
        }

        void ShutdownForInstaller()
        {
            if (_exiting) return;
            PrepareShutdown();
            Shutdown();
        }

        void Shutdown()
        {
            _exiting = true;
            _updateTimer.Stop();
            _updateTimer.Dispose();
            if (_pendingAutomaticUpdate != null) _pendingAutomaticUpdate.Dispose();
            Native.UnwatchForeground(_fgHook); _fgHook = IntPtr.Zero;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            HotkeyBox.EditingChanged -= OnHotkeyEditingChanged;
            Native.RemoveClipboardFormatListener(_msg.Handle);
            UnregisterAllHotkeys();
            _winCHook.Stop();
            _prtHook.Stop();
            WindowsPrintScreen(true); // ao sair, devolve o Print Screen para o Windows
            foreach (var id in _tplHot.Keys) Native.UnregisterHotKey(_msg.Handle, id);
            _expander.Stop();
            var disposableQuick = _quick as IDisposable;
            if (disposableQuick != null) disposableQuick.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _msg.DestroyHandle();
            CrashLog.EndSession();
            ExitThread();
        }

        class MessageWindow : NativeWindow
        {
            readonly App _app;
            public MessageWindow(App app)
            {
                _app = app;
                CreateHandle(new CreateParams { Caption = "CLCLModernoMsg", Parent = new IntPtr(-3) }); // HWND_MESSAGE
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Native.WM_QUERYENDSESSION) { m.Result = new IntPtr(1); return; }
                if (m.Msg == Native.WM_ENDSESSION) { if (m.WParam != IntPtr.Zero) _app.ShutdownForInstaller(); m.Result = IntPtr.Zero; return; }
                if (m.Msg == Native.WM_CLOSE) { _app.ShutdownForInstaller(); m.Result = IntPtr.Zero; return; }
                if (m.Msg == Native.WM_CLIPBOARDUPDATE) { try { _app.OnClipboardUpdate(); } catch (Exception ex) { CrashLog.Write("Leitura da área de transferência", ex); } }
                else if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID) _app.OpenPopup(true);
                else if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == FULL_ID) _app.OpenFullFromHotkey();
                else if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == PLAIN_ID) _app.PastePlain();
                else if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == PREV_ID) _app.PastePrevious();
                else if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == SNIP_ID) _app.CaptureFromHotkey();
                else if (m.Msg == Native.WM_HOTKEY && _app._tplHot.ContainsKey(m.WParam.ToInt32()))
                {
                    var tp = _app._tplHot[m.WParam.ToInt32()];
                    int cursorBack;
                    var text = Store.ExpandTemplate(tp.Text, _app.SafeClipboardText(), out cursorBack);
                    _app.PasteTransient(text, cursorBack);
                }
                base.WndProc(ref m);
            }
        }
    }
}
