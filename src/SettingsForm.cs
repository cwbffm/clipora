using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal class SettingsForm : DarkForm
    {
        readonly Store _store;
        readonly SideNav _nav = new SideNav();
        readonly SplitterBar _navSplit = new SplitterBar();
        int _navSplitStartW;
        Panel _bar;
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
            if (ok && !BackupRestored) Apply(_store.Settings);
            Saved = ok;
            if (!ok) { Theme.Mode = (ThemeMode)_origTheme; Theme.AccentChoice = _origAccent; Theme.Preset = _origPreset; Theme.CustomAccent = Color.FromArgb(_origCustomAccent); Theme.Apply(); I18n.SetLang(_origLang); }
            if (Done != null) Done(ok);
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
        string _syncFolder;
        readonly ToggleSwitch _cleanLinks = new ToggleSwitch(), _onTop = new ToggleSwitch(), _winC = new ToggleSwitch();
        readonly HotkeyBox _plainKey = new HotkeyBox();
        readonly List<Action> _rebindLang = new List<Action>();

        public SettingsForm(Store store)
        {
            _store = store;
            var s = store.Settings;
            _origTheme = s.ThemeMode; _origAccent = s.AccentChoice; _origPreset = s.ThemePreset; _origCustomAccent = s.CustomAccent;
            _origLang = s.Language ?? "auto";
            _customAccent = Color.FromArgb(s.CustomAccent);
            Text = I18n.T("Configurações · Clipora");
            ClientSize = new Size(Theme.S(940), Theme.S(680));
            ShowInTaskbar = true;
            TopMost = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = new Size(Theme.S(720), Theme.S(520));
            SuspendLayout();


            string activeHk = s.HotkeyText;
            Action syncAboutClip = null;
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

            // ---------- Geral ----------
            var pg = _pages[0]; int y = PageTitle(pg, "Geral");
            HeroBanner heroGeral;
            y = Hero(pg, y, s.QuickMenu ? "Menu rápido ativo" : "Janela completa ativa",
                I18n.F("Atalho principal: {0} · Janela completa: {1}", s.HotkeyText, Settings.HotkeyToText(s.FullMods, s.FullKey)),
                s.HotkeyText, out heroGeral);
            _lang.Options = I18n.LanguageOptions();
            _rebindLang.Add(() => { _lang.Options = I18n.LanguageOptions(); _lang.Invalidate(); });
            _lang.SelectedIndex = I18n.IndexOf(s.Language);
            _lang.SelectedIndexChanged += (o, e) =>
            {
                int i = _lang.SelectedIndex;
                if (i >= 0 && i < I18n.Codes.Length)
                {
                    string fromLang = I18n.ActiveLang;
                    I18n.SetLang(I18n.Codes[i]);
                    RetranslateTree(_nav.Parent ?? (Control)this, fromLang);
                    Text = I18n.T("Configurações · Clipora");
                    _nav.Items = SidebarLock.SettingsItems();
                    _nav.Groups = SidebarLock.SettingsGroups();
                    foreach (var act in _rebindLang) act();
                    LayoutNav(); // a lateral acompanha o tamanho dos nomes no novo idioma
                    _nav.Invalidate();
                    Invalidate(true);
                }
            };
            y = SectionTitle(pg, y, "Idioma");
            y = GroupCard(pg, y, GField("Idioma", "Escolha o idioma do Clipora. Automático segue o idioma do Windows.", _lang, Theme.S(195)));

            y = SectionTitle(pg, y, "Atalhos");
            _hotkey.SetValue(s.HotkeyMods, s.HotkeyKey);
            _quickMode.Options = I18n.TA(new[] { "Menu compacto (como no CLCL)", "Janela completa" });
            _quickMode.Selected = s.QuickMenu ? 0 : 1;
            _quickMode.Changed += i => heroGeral.Set(I18n.T(i == 0 ? "Menu rápido ativo" : "Janela completa ativa"), heroGeral.DescText, heroGeral.BadgeText);
            _fullKey.SetValue(s.FullMods, s.FullKey);
            _plainKey.SetValue(s.PlainMods, s.PlainKey);
            _prevKey.SetValue(s.PrevMods, s.PrevKey);
            _winC.Checked = s.WinCHotkey;
            y = GroupCard(pg, y,
                GField("Atalho para abrir", "Clique no campo e pressione a combinação desejada.", _hotkey, Theme.S(170)),
                GFull("O atalho abre", "Menu compacto: lista numerada no cursor, com Modelos, Emojis e Símbolos em submenus. Escolheu, colou.", _quickMode),
                GField("Abrir a janela completa", "Atalho para a janela grande (histórico com prévia, edição, pastas).", _fullKey, Theme.S(170)),
                GField("Colar como texto simples", "Em qualquer programa: cola o que está copiado sem formatação (negrito, cores, tabelas).", _plainKey, Theme.S(170)),
                GField("Colar o item anterior", "Em qualquer programa: cola o penúltimo item copiado. Aperte de novo para voltar mais um.", _prevKey, Theme.S(170)),
                GSwitch("Atalho extra Win+C", "Quando ligado, Win+C abre o Clipora. Ao desligar, o atalho volta ao Windows.", _winC));

            y = SectionTitle(pg, y, "Comportamento da janela");
            _pos.Options = I18n.TA(new[] { "Mouse", "Cursor de texto", "Centro", "Onde deixei" });
            _pos.Selected = s.PopupPos;
            _autoPaste.Checked = s.AutoPaste;
            _onTop.Checked = s.AlwaysOnTop;
            _startup.Checked = s.StartWithWindows;
            y = GroupCard(pg, y,
                GFull("Onde abrir a janela", "Perto do mouse, do cursor de texto, no centro, ou no último lugar para onde você arrastou a janela.", _pos),
                GSwitch("Colar automaticamente", "Ao escolher um item, cola direto no programa em que você estava.", _autoPaste),
                GSwitch("Manter a janela sempre por cima", "Fica na frente das outras janelas.", _onTop),
                GSwitch("Iniciar com o Windows", "Abre o Clipora automaticamente ao ligar o PC.", _startup));

            y = SectionTitle(pg, y, "Backup de configurações e modelos");
            var expBk = new DarkButton { Text = I18n.T("Exportar backup…"), Glyph = "\uE74E" };
            var impBk = new DarkButton { Text = I18n.T("Importar backup…"), Glyph = "\uE8E5" };
            _rebindLang.Add(() => { expBk.Text = I18n.T("Exportar backup…"); impBk.Text = I18n.T("Importar backup…"); });
            expBk.SetBounds(Theme.S(28), y, Theme.S(185), Theme.S(34));
            impBk.SetBounds(expBk.Right + Theme.S(10), y, Theme.S(185), Theme.S(34));
            Action<bool> backupBusy = busy =>
            {
                _backupBusy = busy;
                UseWaitCursor = busy;
                expBk.Enabled = impBk.Enabled = !busy;
            };
            Action doExportBackup = async () =>
            {
                if (_backupBusy) return;
                string password = DarkDialog.Prompt(DlgOwner, I18n.T("Exportar backup…"), I18n.T("Senha do backup (opcional)"), "", true);
                if (password == null) return;
                if (password.Length == 0 && !DarkDialog.Confirm(DlgOwner, I18n.T("O backup inclui configurações e modelos em um arquivo sem criptografia. O histórico da área de transferência fica fora do arquivo. Deseja exportar?"))) return;
                if (password.Length > 0)
                {
                    string confirm = DarkDialog.Prompt(DlgOwner, I18n.T("Exportar backup…"), I18n.T("Confirme a senha do backup"), "", true);
                    if (confirm == null) return;
                    if (confirm != password) { DarkDialog.Confirm(DlgOwner, I18n.T("As senhas não coincidem."), true); return; }
                }
                var snapshot = _store.Settings.Copy();
                Apply(snapshot);
                using (var d = new SaveFileDialog { Filter = I18n.T("Backup do Clipora") + "|*.clipora;*.xml", FileName = "clipora-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".clipora" })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK)
                    {
                        backupBusy(true);
                        try
                        {
                            var write = store.PrepareBackupExport(d.FileName, password, snapshot);
                            await System.Threading.Tasks.Task.Run(write);
                            if (!IsDisposed) DarkDialog.Confirm(DlgOwner, I18n.T("Backup completo exportado com sucesso!"), true);
                        }
                        catch (Exception ex) { if (!IsDisposed) DarkDialog.Confirm(DlgOwner, I18n.F("Erro no backup: {0}", ex.Message), true); }
                        finally { if (!IsDisposed) backupBusy(false); }
                    }
            };
            Action doImportBackup = async () =>
            {
                if (_backupBusy) return;
                using (var d = new OpenFileDialog { Filter = I18n.T("Backup do Clipora") + "|*.clipora;*.xml|" + I18n.T("Todos os arquivos") + "|*.*" })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK)
                    {
                        if (!DarkDialog.Confirm(DlgOwner, I18n.T("Restaurar este backup? Suas configurações e modelos atuais serão substituídos."))) return;
                        try
                        {
                            string password = null;
                            if (BackupProtection.IsEncryptedFile(d.FileName))
                            {
                                password = DarkDialog.Prompt(DlgOwner, I18n.T("Importar backup…"), I18n.T("Senha do backup"), "", true);
                                if (password == null) return;
                            }
                            backupBusy(true);
                            var document = await System.Threading.Tasks.Task.Run(() => Store.ReadBackup(d.FileName, password));
                            if (IsDisposed) return;
                            int n = store.ImportBackup(document);
                            TemplatesImported = true;
                            BackupRestored = true;
                            var ns = store.Settings;
                            Theme.Mode = (ThemeMode)ns.ThemeMode;
                            Theme.Preset = ns.ThemePreset;
                            Theme.AccentChoice = ns.AccentChoice;
                            Theme.CustomAccent = Color.FromArgb(ns.CustomAccent);
                            Theme.Compact = ns.Compact;
                            Theme.Apply();
                            I18n.SetLang(ns.Language);
                            DarkDialog.Confirm(DlgOwner, I18n.F("Backup restaurado com sucesso! ({0} modelo(s) e todas as configurações aplicadas.)", n), true);
                            backupBusy(false);
                            Complete(true);
                        }
                        catch (Exception ex) { if (!IsDisposed) DarkDialog.Confirm(DlgOwner, I18n.F("Arquivo inválido: {0}", ex.Message), true); }
                        finally { if (!IsDisposed) backupBusy(false); }
                    }
            };
            expBk.Click += (o, e) => doExportBackup();
            impBk.Click += (o, e) => doImportBackup();
            y = BackupCard(pg, y,
                "Salve ou restaure todas as configurações, temas, atalhos, favoritos, pastas e modelos em um único arquivo.",
                expBk, impBk);

            // ---------- Aparência ----------
            pg = _pages[1]; y = PageTitle(pg, "Aparência");
            _presets.Choices = new[] { 0, 4, 2, 3 };
            _presets.Selected = s.ThemePreset;
            int themePadding = Theme.S(24);
            Func<int, int> themeHeight = w => Theme.S(44) + _presets.HeightFor(w - themePadding);
            var themeCard = SettingsCard(pg, y, themeHeight(pg.Width - Theme.S(76)));
            _autoHeight[themeCard] = themeHeight;
            CardLabel(themeCard, "Tema", 12);
            _presets.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            themeCard.Controls.Add(_presets);
            Action arrangePresets = () =>
            {
                int width = Math.Max(1, themeCard.Width - themePadding);
                _presets.SetBounds(Theme.S(12), Theme.S(36), width, _presets.HeightFor(width));
            };
            themeCard.SizeChanged += (sender, args) => arrangePresets();
            arrangePresets();
            var accentCard = SettingsCard(pg, themeCard.Bottom + Theme.S(10), Theme.S(90));
            _accent.Colors = new[]
            {
                Theme.PresetPreviewAccent(s.ThemePreset), Color.Empty,
                Color.FromArgb(0x34, 0xD3, 0x99), Color.FromArgb(0xF9, 0x73, 0x16),
                Color.FromArgb(0x3B, 0x82, 0xF6), Color.FromArgb(0x8B, 0x5C, 0xF6),
                Color.FromArgb(0xEC, 0x48, 0x99), _customAccent
            };
            _accent.Names = I18n.TA(Theme.AccentNames);
            _accent.Width = Theme.S(8 * 36);
            _accent.Selected = s.AccentChoice;
            Action pickRgb = () =>
            {
                var picked = RgbColorDialog.Pick(DlgOwner ?? this, _customAccent);
                if (picked.HasValue)
                {
                    _customAccent = picked.Value;
                    Theme.CustomAccent = _customAccent;
                    _accent.Colors[7] = _customAccent;
                    _accent.Selected = 7;
                    Theme.AccentChoice = 7;
                    Theme.Apply();
                    _accent.Invalidate();
                }
            };
            _accent.Changed += i => { Theme.AccentChoice = i; Theme.CustomAccent = _customAccent; Theme.Apply(); };
            _accent.Clicked += i => { if (i == 7) pickRgb(); };
            var accentRow = new Panel { Tag = "desktopCard" };
            var accentTitle = CardLabel(accentCard, "Cor de destaque", 12);
            accentRow.SetBounds(Theme.S(10), Theme.S(34), Math.Max(1, accentCard.Width - Theme.S(20)), Theme.S(48));
            accentRow.Anchor = _presets.Anchor;
            accentCard.Controls.Add(accentRow);
            _accent.Location = new Point(0, Theme.S(5));
            var rgbBtn = new DarkButton { Text = I18n.T("Cor RGB…"), Glyph = "" };
            // largura pelo texto no idioma atual (sem cortar "Cor RGB…")
            rgbBtn.SetBounds(_accent.Right + Theme.S(10), Theme.S(10), Math.Max(Theme.S(106), TextRenderer.MeasureText(rgbBtn.Text, Theme.Ui).Width + Theme.S(52)), Theme.S(34));
            rgbBtn.Click += (o, e) => pickRgb();
            accentRow.Controls.AddRange(new Control[] { _accent, rgbBtn });
            int rgbWidth = rgbBtn.Width;
            int swatchWidth = Theme.S(282);
            int accentGap = Theme.S(10);
            _autoHeight[accentCard] = width => width >= Theme.S(20) + swatchWidth + accentGap + rgbWidth
                ? Theme.S(90) : Theme.S(122);
            Action arrangeAccent = () =>
            {
                bool inline = accentRow.ClientSize.Width >= swatchWidth + accentGap + rgbWidth;
                accentRow.Height = inline ? Theme.S(48) : Theme.S(80);
                int slotGap = Theme.S(6);
                int swatchSize = Math.Max(Theme.S(12), Math.Min(Theme.S(30),
                    (accentRow.ClientSize.Width - slotGap * (_accent.Colors.Length - 1)) / _accent.Colors.Length));
                _accent.Size = new Size(swatchSize * _accent.Colors.Length + slotGap * (_accent.Colors.Length - 1), swatchSize);
                rgbBtn.Location = inline ? new Point(_accent.Right + accentGap, Theme.S(3))
                    : new Point(0, Theme.S(42));
            };
            accentRow.SizeChanged += (sender, args) => arrangeAccent();
            accentCard.Height = _autoHeight[accentCard](accentCard.Width);
            arrangeAccent();
            Action<int> activatePreset = index =>
            {
                Theme.Preset = index;
                Theme.Apply();
                _accent.Colors[0] = Theme.PresetPreviewAccent(index);
                bool editable = !Theme.PresetIsFixed(index);
                _accent.Enabled = rgbBtn.Enabled = editable;
                accentTitle.Tag = editable ? "desktopCard" : "desktopCardSub";
                Theme.Restyle(accentTitle);
                _accent.Invalidate();
            };
            _presets.Changed += activatePreset;
            activatePreset(s.ThemePreset);
            y = accentCard.Bottom + Theme.S(10);

            _density.Options = I18n.TA(new[] { "Cartões", "Lista compacta" });
            _density.Selected = s.Compact ? 1 : 0;
            _density.TileGlyphs = new[] { Theme.GDoc, "menu" };
            _acrylic.Options = I18n.TA(new[] { "Desligado", "Vidro suave", "Acrílico", "Vidro líquido" });
            _acrylic.ShowMaterialTiles = true;
            _acrylic.Selected = s.Acrylic;
            _anims.Checked = s.Animations;
            _preview.Checked = s.ShowPreview;

            var material = SettingsCard(pg, y, Theme.S(128));
            CardLabel(material, "Material da janela", 12);
            _acrylic.SetBounds(Theme.S(12), Theme.S(36), Math.Max(1, material.Width - Theme.S(24)), Theme.S(80));
            _acrylic.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            material.Controls.Add(_acrylic);

            var historyStyle = SettingsCard(pg, material.Bottom + Theme.S(10), Theme.S(115));
            CardLabel(historyStyle, "Estilo do histórico", 12);
            _density.SetBounds(Theme.S(12), Theme.S(36), Math.Max(1, Math.Min(Theme.S(420), historyStyle.Width - Theme.S(24))), Theme.S(66));
            historyStyle.Controls.Add(_density);
            historyStyle.SizeChanged += (sender, e) => _density.Width = Math.Max(1, Math.Min(Theme.S(420), historyStyle.Width - Theme.S(24)));

            var layout = SettingsCard(pg, historyStyle.Bottom + Theme.S(10), Theme.S(88));
            CardSwitch(layout, "Animações", _anims, 12);
            CardSwitch(layout, "Painel de prévia", _preview, 49);

            _tone.Colors = EmojiData.ToneColors;
            _tone.Names = I18n.TA(EmojiData.ToneNames);
            _tone.Width = Theme.S(6 * 36);
            _tone.Selected = s.SkinTone;
            y = Block(pg, layout.Bottom + Theme.S(16), "Tom de pele dos emojis", "Aplicado aos emojis de pessoas e mãos.", _tone);

            // ---------- Histórico ----------
            pg = _pages[3]; y = PageTitle(pg, "Histórico e privacidade");
            HeroBanner heroPriv;
            y = Hero(pg, y, s.ProtectSecrets ? "Proteção de segredos ativa" : "Histórico criptografado",
                "Salvo só neste computador, criptografado com a sua conta do Windows.", "", out heroPriv);
            _age.Minimum = 0; _age.Maximum = 3650; _age.Value = Math.Max(0, Math.Min(3650, s.MaxAgeDays));
            StyleNum(_age);
            y = SectionTitle(pg, y, "Retenção");
            y = GroupCard(pg, y,
                GField("Apagar itens depois de (dias)", "0 = nunca. Itens fixados nunca são apagados.", _age, Theme.S(90)));

            y = SectionTitle(pg, y, "Privacidade");
            _cleanLinks.Checked = s.CleanLinks;
            _secrets.Checked = s.ProtectSecrets;
            _secrets.CheckedChanged += (o, e) => heroPriv.Set(I18n.T(_secrets.Checked ? "Proteção de segredos ativa" : "Histórico criptografado"), heroPriv.DescText, heroPriv.BadgeText);
            _secretMin.Minimum = 1; _secretMin.Maximum = 120; _secretMin.Value = Math.Max(1, Math.Min(120, s.SecretMinutes));
            StyleNum(_secretMin);
            _images.Checked = s.SaveImages;
            _ignore.Text = string.Join("\r\n", (s.IgnoreApps ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            _ignore.Height = Theme.S(122);
            y = GroupCard(pg, y,
                GSwitch("Limpar links de rastreamento", "Ao copiar um link, remove utm_, fbclid, gclid e similares (também do que você cola).", _cleanLinks),
                GSwitch("Proteger senhas, tokens e códigos", "Ficam ocultos no histórico, não são gravados em disco e somem sozinhos.", _secrets),
                GField("Apagar itens sensíveis depois de (min)", "Também limpa a área de transferência se ainda estiverem copiados.", _secretMin, Theme.S(90)),
                GSwitch("Guardar imagens", "Inclui imagens e prints no histórico.", _images),
                GFull("Programas ignorados", "Um por linha, nome do executável sem .exe (ex.: KeePass). Nada copiado neles entra no histórico.", _ignore, true));
            var lock1 = MakeLabel(I18n.T("🔒  O histórico é salvo criptografado com a sua conta do Windows. Conteúdo marcado como privado por gerenciadores de senha é sempre ignorado."), Theme.Small, "sub");
            var privacyNotice = SettingsNotice(pg, y + Theme.S(8), lock1);
            y = privacyNotice.Bottom + Theme.S(16);
            var clear = new DarkButton { Text = I18n.T("Limpar histórico"), Danger = true };
            clear.SetBounds(Theme.S(28), y, Theme.S(160), Theme.S(34));
            clear.Click += (o, e) => { if (DarkDialog.Confirm(DlgOwner, I18n.T("Apagar todo o histórico, exceto os itens fixados?"))) { ClearRequested = true; clear.Text = I18n.T("Será limpo ✓"); } };
            ActionRow(pg, y, clear);
            privacyNotice.SizeChanged += (sender, e) => clear.Parent.Top = privacyNotice.Bottom + Theme.S(16);

            // ---------- Modelos ----------
            pg = _pages[4]; y = PageTitle(pg, "Modelos e pastas");
            HeroBanner heroTpl;
            y = Hero(pg, y, I18n.F("{0} modelos em {1} pastas", store.Templates.Count, store.Folders.Count),
                "Organize textos fixos em pastas com variáveis ({data}, {hora}, {area}) e abreviações.", s.Abbreviations ? "Abreviações" : "Modelos", out heroTpl);
            Action refreshTemplateCount = () => heroTpl.Set(
                I18n.F("{0} modelos em {1} pastas", store.Templates.Count, store.Folders.Count), heroTpl.DescText, heroTpl.BadgeText);
            _rebindLang.Add(refreshTemplateCount);
            y = SectionTitle(pg, y, "Importar e exportar");
            var exp = new DarkButton { Text = I18n.T("Exportar modelos…"), Glyph = "\uE74E" };
            var imp = new DarkButton { Text = I18n.T("Importar modelos…"), Glyph = "\uE8B5" };
            exp.SetBounds(Theme.S(28), y, Theme.S(170), Theme.S(34));
            imp.SetBounds(Theme.S(208), y, Theme.S(170), Theme.S(34));
            exp.Click += (o, e) =>
            {
                using (var d = new SaveFileDialog { Filter = "Clipora XML|*.xml", FileName = "modelos-clipora.xml" })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK)
                    {
                        try { store.ExportTemplates(d.FileName); DarkDialog.Confirm(DlgOwner, I18n.T("Modelos exportados."), true); }
                        catch (Exception ex) { DarkDialog.Confirm(DlgOwner, I18n.F("Erro ao exportar: {0}", ex.Message), true); }
                    }
            };
            imp.Click += (o, e) =>
            {
                using (var d = new OpenFileDialog { Filter = I18n.T("Modelos compatíveis") + "|*.xml;*.dat|Clipora XML|*.xml|CLCL DAT|*.dat" })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK)
                    {
                        try
                        {
                            bool clcl = string.Equals(System.IO.Path.GetExtension(d.FileName), ".dat", StringComparison.OrdinalIgnoreCase);
                            int skipped = 0;
                            int n = clcl ? store.ImportClclTemplates(d.FileName, out skipped) : store.ImportTemplates(d.FileName);
                            TemplatesImported = true;
                            refreshTemplateCount();
                            DarkDialog.Confirm(DlgOwner, clcl ? I18n.F("{0} modelo(s) de texto importado(s). {1} item(ns) ignorado(s) por formato ou duplicidade.", n, skipped) : I18n.F("{0} modelo(s) importado(s).", n), true);
                        }
                        catch (Exception ex) { DarkDialog.Confirm(DlgOwner, I18n.F("Arquivo inválido: {0}", ex.Message), true); }
                    }
            };
            y = ActionRow(pg, y, exp, imp);
            var vars = MakeLabel(I18n.T("Use {data}, {hora} e {diasemana} para inserir a data ou a hora. Use {area} para inserir o texto copiado. No Histórico, Ctrl+S salva o item em Modelos."), Theme.Small, "desktopCardSub");
            var variablesCard = SettingsNotice(pg, y, vars);
            y = variablesCard.Bottom + Theme.S(12);
            _abbr.Checked = s.Abbreviations;
            y = Row(pg, y, "Abreviações", "Digite a abreviação de um modelo (ex.: ;ass) em qualquer programa e ela vira o texto. Defina no editor do modelo.", _abbr, 0);
            _syncFolder = s.SyncFolder ?? "";
            y = SectionTitle(pg, y, "Sincronização");
            var syncL = MakeLabel(_syncFolder.Length > 0 ? _syncFolder : I18n.T("(desligado)"), Theme.Small, "desktopCardSub");
            syncL.AutoEllipsis = true;
            syncL.Height = Theme.S(26);
            syncL.Width = Theme.S(650);
            y = Block(pg, y, "Pasta de sincronização", "Escolha uma pasta compartilhada para usar os mesmos modelos em outro computador.", syncL);
            var pickSync = new DarkButton { Text = I18n.T("Escolher pasta…"), Glyph = Theme.GFolder };
            var offSync = new DarkButton { Text = I18n.T("Desligar") };
            var backup = new DarkButton { Text = I18n.T("Exportar backup…") };
            _rebindLang.Add(() => { pickSync.Text = I18n.T("Escolher pasta…"); offSync.Text = I18n.T("Desligar"); backup.Text = I18n.T("Exportar backup…"); });
            pickSync.SetBounds(Theme.S(28), y, Theme.S(150), Theme.S(34));
            offSync.SetBounds(Theme.S(186), y, Theme.S(100), Theme.S(34));
            backup.SetBounds(Theme.S(294), y, Theme.S(180), Theme.S(34));
            pickSync.Click += (o, e) =>
            {
                using (var d = new FolderBrowserDialog { Description = I18n.T("Sincronizar modelos com uma pasta"), SelectedPath = _syncFolder })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK &&
                        !string.Equals(d.SelectedPath, _syncFolder, StringComparison.OrdinalIgnoreCase) &&
                        DarkDialog.Confirm(DlgOwner, I18n.T("Os modelos são gravados sem criptografia. Pessoas com acesso à pasta poderão ler o conteúdo. Ativar sincronização?")))
                    {
                        _syncFolder = d.SelectedPath;
                        syncL.Text = _syncFolder;
                        SyncChanged = true;
                    }
            };
            offSync.Click += (o, e) => { _syncFolder = ""; syncL.Text = I18n.T("(desligado)"); SyncChanged = true; };
            backup.Click += (o, e) => doExportBackup();
            ActionRow(pg, y, pickSync, offSync, backup);
            var belowVariables = pg.Controls.Cast<Control>().Where(control => control.Top >= variablesCard.Bottom).ToArray();
            int variablesHeight = variablesCard.Height;
            variablesCard.SizeChanged += (sender, e) =>
            {
                int delta = variablesCard.Height - variablesHeight;
                variablesHeight = variablesCard.Height;
                if (delta == 0) return;
                foreach (var control in belowVariables) control.Top += delta;
                _pageHosts[4].SyncContent();
            };

            // ---------- Captura de tela ----------
            pg = _pages[5]; y = PageTitle(pg, "Captura de tela");
            HeroBanner heroSnip;
            y = Hero(pg, y, I18n.F("{0} configurado", Settings.HotkeyToText(s.SnipMods, s.SnipKey)),
                "Um clique captura a janela; arraste para escolher uma área e fazer anotações.", "", out heroSnip);
            _snipKey.SetValue(s.SnipMods, s.SnipKey);
            y = Row(pg, y, "Atalho de captura", "Clique no campo e pressione a tecla desejada.", _snipKey, Theme.S(170));
            // botões com a mesma fonte do resto da tela e largura pelo texto (no idioma atual)
            var buttonFont = WStyle.Font(12.5f, false);
            var usePrt = new DarkButton { Text = I18n.T("Usar Print Screen"), Font = buttonFont };
            usePrt.SetBounds(Theme.S(28), y, Math.Max(Theme.S(150), TextRenderer.MeasureText(usePrt.Text, buttonFont).Width + Theme.S(28)), Theme.S(34));
            usePrt.Click += (o, e) => _snipKey.SetValue(0, 0x2C);

            var restorePrt = new DarkButton { Text = I18n.T("Restaurar no Windows"), AccessibleName = I18n.T("Restaurar Print Screen do Windows"), Font = buttonFont };
            restorePrt.SetBounds(usePrt.Right + Theme.S(10), y, Math.Max(Theme.S(150), TextRenderer.MeasureText(restorePrt.Text, buttonFont).Width + Theme.S(28)), Theme.S(34));
            restorePrt.Click += (o, e) =>
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard", true))
                    {
                        if (k != null) k.SetValue("PrintScreenKeyForSnippingEnabled", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    }
                    _store.Settings.WinPrtScnSaved = false;
                    DarkDialog.Confirm(DlgOwner, I18n.T("Configuração do Print Screen no Windows restaurada."), true);
                }
                catch (Exception ex) { DarkDialog.Confirm(DlgOwner, I18n.F("Não foi possível restaurar: {0}", ex.Message), true); }
            };
            y = ActionRow(pg, y, usePrt, restorePrt);
            _snipSave.Checked = s.SnipAutoSave;
            y = Row(pg, y, "Salvar automaticamente", "Além de copiar, guarda cada captura como PNG na pasta abaixo.", _snipSave, 0);
            _snipFolder = string.IsNullOrEmpty(s.CaptureFolder) ? SnipService.DefaultFolder : s.CaptureFolder;
            var captureFolder = SettingsCard(pg, y + Theme.S(6), Theme.S(80));
            CardLabel(captureFolder, "Pasta de salvamento", 10);
            var sfl = MakeLabel(_snipFolder, Theme.Small, "desktopCardSub");
            sfl.AutoEllipsis = true;
            var sfb = new DarkButton { Text = I18n.T("Escolher pasta…"), Glyph = Theme.GFolder };
            sfb.Click += (o, e) =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = _snipFolder, Description = I18n.T("Captura de tela") })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK) { _snipFolder = d.SelectedPath; sfl.Text = _snipFolder; }
            };
            captureFolder.Controls.AddRange(new Control[] { sfl, sfb });
            Action placeFolder = () =>
            {
                int pad = Theme.S(12);
                int buttonWidth = Math.Min(Theme.S(150), captureFolder.Width / 2);
                int buttonX = captureFolder.Width - buttonWidth - pad;
                sfb.SetBounds(buttonX, Theme.S(38), buttonWidth, Theme.S(32));
                sfl.SetBounds(pad, Theme.S(38), Math.Max(1, buttonX - pad * 2), Theme.S(30));
            };
            captureFolder.SizeChanged += (sender, e) => placeFolder();
            placeFolder();
            y = captureFolder.Bottom + Theme.S(16);
            var how = MakeLabel(I18n.T("Na captura: arraste para selecionar · um clique captura a janela realçada · F = tela inteira · C = copiar a cor · alças movem e redimensionam · ferramentas ao lado da seleção (lápis, linha, seta, retângulo, elipse, marca-texto, texto, numeração, pixelar, borracha, cores) · roda do mouse = espessura · Ctrl+Z desfaz · Ctrl+Y refaz · Enter/Ctrl+C copia · Ctrl+S salva · P fixa na tela · Esc cancela.\n\nCom o Print Screen como atalho, o Clipora assume a tecla no lugar do Windows (mesmo minimizado na bandeja). Ao sair do Clipora, o Print Screen volta para o Windows."), Theme.Small, "faint");
            y = SectionTitle(pg, y, "Como usar a captura");
            SettingsNotice(pg, y, how);

            // ---------- Menu rápido ----------
            pg = _pages[2]; y = PageTitle(pg, "Menu rápido");
            HeroBanner heroQuick;
            y = Hero(pg, y, I18n.F("{0} visíveis · até {1} itens", QuickMenu.VisibleOf(s), QuickMenu.ItemsOf(s)),
                "Itens extras entram automaticamente no submenu lateral “Mais histórico ›”.", s.HotkeyText, out heroQuick);

            y = SectionTitle(pg, y, "Atalho de abertura");
            _mHotPreset.Options = I18n.TA(new[] { "Alt+C (padrão)", "Ctrl+Shift+V", "Alt+V", "Personalizado" });
            var hotPresets = new[]
            {
                new[] { Native.MOD_ALT, 0x43 },
                new[] { Native.MOD_CONTROL | Native.MOD_SHIFT, 0x56 },
                new[] { Native.MOD_ALT, 0x56 }
            };
            Func<int, int, int> matchHotPreset = (mods, key) =>
            {
                for (int pi = 0; pi < hotPresets.Length; pi++)
                    if (hotPresets[pi][0] == mods && hotPresets[pi][1] == key) return pi;
                return 3;
            };
            _mHotkey.SetValue(s.HotkeyMods, s.HotkeyKey);
            _mHotPreset.Selected = matchHotPreset(s.HotkeyMods, s.HotkeyKey);
            var hotStatus = MakeLabel("", Theme.Small, "sub");
            bool syncingHot = false;
            Action<int, int> syncAllHotkeys = (mods, key) =>
            {
                if (syncingHot) return;
                syncingHot = true;
                try
                {
                    if (_hotkey.Mods != mods || _hotkey.Key != key) _hotkey.SetValue(mods, key);
                    if (_mHotkey.Mods != mods || _mHotkey.Key != key) _mHotkey.SetValue(mods, key);
                    _mHotPreset.Selected = matchHotPreset(mods, key);
                    string hkTxt = Settings.HotkeyToText(mods, key);
                    activeHk = hkTxt;
                    if (syncAboutClip != null) syncAboutClip();
                    heroQuick.Set(heroQuick.TitleText, heroQuick.DescText, hkTxt);
                    heroGeral.Set(heroGeral.TitleText, I18n.F("Atalho principal: {0} · Janela completa: {1}", hkTxt, Settings.HotkeyToText(_fullKey.Mods, _fullKey.Key)), hkTxt);
                    string conflict = HotkeyConflict(mods, key);
                    if (conflict != null) { hotStatus.Tag = "statusErr"; hotStatus.Text = I18n.F("⚠ Conflito com: {0}. Escolha outra combinação.", conflict); hotStatus.ForeColor = Theme.Danger; }
                    else { hotStatus.Tag = "statusOk"; hotStatus.Text = I18n.F("✓ Atalho “{0}” livre (sem conflito com outros comandos do Clipora).", hkTxt); hotStatus.ForeColor = Theme.AccentText; }
                }
                finally { syncingHot = false; }
            };
            _mHotPreset.Changed += i =>
            {
                if (syncingHot) return;
                if (i >= 0 && i < hotPresets.Length) syncAllHotkeys(hotPresets[i][0], hotPresets[i][1]);
                else _mHotkey.Focus();
            };
            _mHotkey.ValueChanged += (o, e) => syncAllHotkeys(_mHotkey.Mods, _mHotkey.Key);
            _hotkey.ValueChanged += (o, e) => syncAllHotkeys(_hotkey.Mods, _hotkey.Key);
            _fullKey.ValueChanged += (o, e) => syncAllHotkeys(_hotkey.Mods, _hotkey.Key);
            _plainKey.ValueChanged += (o, e) => syncAllHotkeys(_hotkey.Mods, _hotkey.Key);
            _prevKey.ValueChanged += (o, e) => syncAllHotkeys(_hotkey.Mods, _hotkey.Key);
            _snipKey.ValueChanged += (o, e) => syncAllHotkeys(_hotkey.Mods, _hotkey.Key);
            _rebindLang.Add(() => syncAllHotkeys(_hotkey.Mods, _hotkey.Key)); // textos montados com o atalho seguem o idioma novo
            y = GroupCard(pg, y,
                GFull("Estilo de atalho para abrir", "O padrão é Alt+C. Escolha um atalho rápido ou defina o seu sem conflitar com outros comandos.", _mHotPreset),
                GField("Tecla personalizada", "Clique no campo e pressione a combinação desejada (ex.: Alt+C, Ctrl+Q…).", _mHotkey, Theme.S(170)),
                GNote(hotStatus));
            syncAllHotkeys(s.HotkeyMods, s.HotkeyKey);

            y = SectionTitle(pg, y, "Itens exibidos");
            _mVisible.Options = new[] { "10", "20" };
            _mVisible.Selected = QuickMenu.VisibleOf(s) >= 20 ? 1 : 0;
            _mVisible.AccessibleName = I18n.T("Itens visíveis na tela inicial");
            Action syncQuickHero = () => heroQuick.Set(I18n.F("{0} visíveis · até {1} itens", _mVisible.Selected == 1 ? 20 : 10, (int)_mItems.Value), heroQuick.DescText, heroQuick.BadgeText);
            _mVisible.Changed += i => syncQuickHero();
            _mItems.Minimum = 1; _mItems.Maximum = 50; _mItems.Value = QuickMenu.ItemsOf(s);
            _mItems.ValueChanged += (o, e) => syncQuickHero();
            StyleNum(_mItems);
            y = GroupCard(pg, y,
                GField("Na tela inicial", "Os mais recentes aparecem aqui; o restante vai para “Mais histórico ›”.", _mVisible, Theme.S(150)),
                GField("Máximo de itens", "Quantos itens o Alt+C guarda no total (1 a 50).", _mItems, Theme.S(110)));

            // tamanho do menu: ajustado pela alça no canto do Alt+C (os valores salvos continuam valendo)
            _mW.Minimum = 0; _mW.Maximum = 4000; _mW.Value = s.MenuWidthPx;
            _mH.Minimum = 0; _mH.Maximum = 4000; _mH.Value = s.MenuHeightPx;
            _mFont.Minimum = 0; _mFont.Maximum = 64; _mFont.Value = s.MenuFontPx;

            // ---------- Sobre ----------
            pg = _pages[6]; y = PageTitle(pg, "Sobre");
            var aboutPage = pg;
            EmojiData.Load();
            int aw = pg.Width - Theme.S(56) - Theme.S(20);
            HeroBanner heroAbout;
            y = Hero(pg, y, I18n.F("Clipora {0} · Fork moderno do CLCL + Lightshot", Updater.CurrentVersionText),
                "Histórico da área de transferência e captura de tela com anotações.", "", out heroAbout);
            _rebindLang.Add(() => heroAbout.Set(I18n.F("Clipora {0} · Fork moderno do CLCL + Lightshot", Updater.CurrentVersionText), heroAbout.DescText, heroAbout.BadgeText));

            var currentNotes = ChangelogDialog.Entries().FirstOrDefault(entry => entry.Version == Updater.CurrentVersionText);
            if (currentNotes != null)
            {
                // novidades da versão instalada: cartão do tamanho do texto, cada novidade numa linha
                var notesCard = new NotesCard();
                Action setNotes = () =>
                {
                    var entry = ChangelogDialog.Entries().FirstOrDefault(note => note.Version == currentNotes.Version) ?? currentNotes;
                    notesCard.Set(I18n.F("Novidades da versão {0}", entry.Version), entry.Body);
                };
                setNotes();
                _rebindLang.Add(setNotes);
                notesCard.SetBounds(Theme.S(28), y, aw, notesCard.HeightFor(aw));
                notesCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                pg.Controls.Add(notesCard);

                var history = new DarkButton { Text = I18n.T("Ver histórico de versões"), Glyph = Theme.GClock };
                history.SetBounds(Theme.S(28), notesCard.Bottom + Theme.S(10), Theme.S(230), Theme.S(36));
                history.Click += (sender, e) => { using (var dialog = new ChangelogDialog()) dialog.ShowDialog(DlgOwner ?? this); };
                _rebindLang.Add(() => history.Text = I18n.T("Ver histórico de versões"));
                pg.Controls.Add(history);
                y = history.Bottom + Theme.S(18);
            }

            y = SectionTitle(pg, y, "O que está incluído");
            Func<string, string, Func<string>, AboutCard> addAboutCard = (glyph, titleKey, descFn) =>
            {
                var card = new AboutCard(glyph, I18n.T(titleKey), descFn());
                card.SetBounds(Theme.S(28), y, aw, card.HeightFor(aw));
                card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _rebindLang.Add(() => card.Set(I18n.T(titleKey), descFn()));
                pg.Controls.Add(card);

                y = card.Bottom + Theme.S(10);
                return card;
            };
            var abClipCard = addAboutCard(Theme.GClock, "Área de transferência (CLCL)",
                () => I18n.F("Menu rápido ({0}), janela completa com cards ricos, busca instantânea, modelos em pastas, variáveis e abreviações.", activeHk));
            syncAboutClip = () => abClipCard.Set(I18n.T("Área de transferência (CLCL)"),
                I18n.F("Menu rápido ({0}), janela completa com cards ricos, busca instantânea, modelos em pastas, variáveis e abreviações.", activeHk));
            addAboutCard("\uE722", "Captura de tela e OCR offline", () => I18n.T("Seleção livre ou de janela, 10 ferramentas de anotação, conta-gotas, fixar na tela e extração de texto (OCR) 100% offline."));
            addAboutCard("\uE899", "Emojis e símbolos", () => I18n.F("{0} itens, com nomes de emojis no idioma da interface, tons de pele, favoritos ★ e 30 categorias de símbolos.", EmojiData.TotalCount.ToString("N0")));
            addAboutCard("\uE72E", "Privacidade, backup e visual", () => I18n.T("Histórico criptografado, proteção de senhas e tokens, backup completo (.clipora), 4 temas + RGB e 10 idiomas."));
            y = SectionTitle(pg, y, "Atualizações");
            _autoUpdate.Checked = s.AutoUpdate;
            var actions = SettingsCard(pg, y, Theme.S(60));
            var data = new DarkButton { Text = I18n.T("Abrir pasta de dados"), Glyph = Theme.GFolder };
            data.Click += (o, e) => { try { Process.Start(store.Dir); } catch { } };
            _rebindLang.Add(() => data.Text = I18n.T("Abrir pasta de dados"));
            var checkUpd = new DarkButton { Text = I18n.T("Verificar atualizações"), Glyph = "\uE72C", Primary = true };
            var installedLabel = MakeLabel(I18n.F("Versão instalada: {0}", "v" + Updater.CurrentVersionText), Theme.UiBold, "desktopCard");
            var updateStatus = MakeLabel("", Theme.Small, "desktopCardSub");
            var installUpd = new DarkButton { Text = I18n.T("Atualizar agora"), Glyph = "", Primary = true, Visible = false };
            var githubUpd = new DarkButton { Text = I18n.T("Baixar pelo GitHub"), Visible = false };
            var autoLabel = CardLabel(actions, "Atualizar automaticamente", 12);
            var autoTip = new ToolTip();
            var separator = new Panel { Height = Theme.S(1) };
            separator.Paint += (sender, e) => e.Graphics.DrawLine(Theme.PenOf(Theme.Border), 0, 0, separator.Width, 0);
            Action updateAutoHelp = () =>
            {
                string description = I18n.T("Baixa a atualização em segundo plano e reinicia o Clipora quando o computador está ocioso.");
                autoTip.SetToolTip(autoLabel, description);
                autoTip.SetToolTip(_autoUpdate, description);
                _autoUpdate.AccessibleName = autoLabel.Text;
                _autoUpdate.AccessibleDescription = description;
            };
            _rebindLang.Add(updateAutoHelp);
            updateAutoHelp();
            Disposed += (o, e) => autoTip.Dispose();
            actions.Controls.AddRange(new Control[] { installedLabel, updateStatus, checkUpd, installUpd, githubUpd, separator, _autoUpdate, data });

            bool arrangingUpdates = false;
            Action layoutActions = () =>
            {
                if (arrangingUpdates) return;
                arrangingUpdates = true;
                try
                {
                    int pad = Theme.S(16), gap = Theme.S(8), height = Theme.S(36);
                    int width = Math.Max(1, actions.ClientSize.Width - 2 * pad);
                    var buttons = new List<DarkButton> { checkUpd };
                    if (installUpd.Visible) buttons.Add(installUpd);
                    if (githubUpd.Visible) buttons.Add(githubUpd);
                    var widths = buttons.Select(button => Math.Min(width, Math.Max(Theme.S(126),
                        TextRenderer.MeasureText(button.Text, Theme.Ui).Width + Theme.S(!string.IsNullOrEmpty(button.Glyph) ? 42 : 24)))).ToArray();
                    int buttonStrip = widths.Sum() + gap * (widths.Length - 1);
                    bool beside = width >= Theme.S(230) + gap * 2 + buttonStrip;
                    int infoWidth = beside ? width - buttonStrip - gap * 2 : width;

                    installedLabel.SetBounds(pad, pad, infoWidth, Theme.S(22));
                    installedLabel.AutoEllipsis = true;
                    bool hasStatus = !string.IsNullOrWhiteSpace(updateStatus.Text);
                    updateStatus.Visible = hasStatus;
                    int infoBottom = installedLabel.Bottom;
                    if (hasStatus)
                    {
                        int statusHeight = TextRenderer.MeasureText(updateStatus.Text, Theme.Small, new Size(infoWidth, int.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Theme.S(5);
                        updateStatus.SetBounds(pad, infoBottom + Theme.S(2), infoWidth, statusHeight);
                        infoBottom = updateStatus.Bottom;
                    }

                    int top = beside ? pad + Math.Max(0, (infoBottom - pad - height) / 2) : infoBottom + gap;
                    int x = beside ? pad + width - buttonStrip : pad;
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        if (x > pad && x + widths[i] > pad + width) { x = pad; top += height + gap; }
                        buttons[i].SetBounds(x, top, widths[i], height);
                        x += widths[i] + gap;
                    }

                    int dividerY = Math.Max(top + height, infoBottom) + Theme.S(12);
                    separator.SetBounds(pad, dividerY, width, Theme.S(1));
                    int footerY = separator.Bottom + gap;
                    int switchW = Math.Min(width, Theme.S(42));
                    int autoW = Math.Min(width, TextRenderer.MeasureText(autoLabel.Text, Theme.UiBold).Width + gap + switchW);
                    autoLabel.AutoSize = false;
                    autoLabel.AutoEllipsis = true;
                    autoLabel.TextAlign = ContentAlignment.MiddleLeft;
                    autoLabel.SetBounds(pad, footerY, Math.Max(1, autoW - switchW - gap), height);
                    _autoUpdate.SetBounds(pad + autoW - switchW, footerY + Theme.S(7), switchW, Theme.S(22));
                    int dataWidth = Math.Min(width, Math.Max(Theme.S(145), TextRenderer.MeasureText(data.Text, Theme.Ui).Width + Theme.S(42)));
                    bool footerBeside = autoW + gap + dataWidth <= width;
                    data.SetBounds(footerBeside ? pad + width - dataWidth : pad,
                        footerBeside ? footerY : footerY + height + gap, dataWidth, height);
                    actions.Height = data.Bottom + pad;
                    _pageHosts[6].SyncContent();
                }
                finally { arrangingUpdates = false; }
            };
            actions.ClientSizeChanged += (sender, e) => layoutActions();
            actions.VisibleChanged += (sender, e) => layoutActions();
            updateStatus.TextChanged += (sender, e) => layoutActions();
            installUpd.VisibleChanged += (sender, e) => layoutActions();
            githubUpd.VisibleChanged += (sender, e) => layoutActions();
            installUpd.TextChanged += (sender, e) => layoutActions();
            layoutActions();

            AutomaticUpdate.Package ready = null;
            bool supported = AutomaticUpdate.Supports(Application.ExecutablePath);
            string releaseUrl = Updater.ReleasesUrl;
            Disposed += (o, e) => { if (ready != null) ready.Dispose(); };
            githubUpd.Click += (o, e) =>
            {
                try { Process.Start(releaseUrl); }
                catch { updateStatus.Text = I18n.T("Não foi possível abrir o GitHub."); }
            };
            checkUpd.Click += async (o, e) =>
            {
                checkUpd.Enabled = installUpd.Enabled = false;
                checkUpd.Primary = true;
                installUpd.Visible = githubUpd.Visible = false;
                if (ready != null) { ready.Dispose(); ready = null; }
                installUpd.Text = I18n.T("Atualizar agora");
                updateStatus.Text = I18n.T("Verificando…");
                var result = await System.Threading.Tasks.Task.Run(() => Updater.CheckLatest());
                if (IsDisposed || Disposing) return;
                checkUpd.Enabled = installUpd.Enabled = true;
                if (!result.Ok)
                    updateStatus.Text = I18n.T("Falha ao consultar o GitHub. Tente novamente.");
                else if (!result.HasUpdate)
                    updateStatus.Text = I18n.F("Você já está usando a versão mais recente ({0}).", Updater.CurrentVersionText);
                else
                {
                    releaseUrl = result.DownloadUrl;
                    updateStatus.Text = I18n.F("Versão disponível: {0}.", result.LatestTag);
                    installUpd.Visible = supported && InstallUpdate != null;
                    checkUpd.Primary = !installUpd.Visible;
                    checkUpd.Invalidate();
                    githubUpd.Visible = true;
                }
            };
            installUpd.Click += async (o, e) =>
            {
                if (ready != null)
                {
                    string error = InstallUpdate(ready, _autoUpdate.Checked);
                    if (error != null) updateStatus.Text = error;
                    return;
                }
                checkUpd.Enabled = installUpd.Enabled = false;
                updateStatus.Text = I18n.T("Preparando download…");
                string failure = null;
                var progress = new Progress<int>(percent =>
                {
                    if (!IsDisposed && !Disposing && !installUpd.Enabled)
                        updateStatus.Text = percent == 100 ? I18n.T("Verificando o instalador…") : I18n.F("Baixando atualização… {0}%", percent);
                });
                var package = await System.Threading.Tasks.Task.Run(() => AutomaticUpdate.Download(((IProgress<int>)progress).Report, out failure));
                if (IsDisposed || Disposing)
                {
                    if (package != null) package.Dispose();
                    return;
                }
                checkUpd.Enabled = installUpd.Enabled = true;
                ready = package;
                installUpd.Text = I18n.T(ready == null ? "Tentar novamente" : "Reiniciar e instalar");
                if (ready == null && failure == AutomaticUpdate.BlockedByNetwork) githubUpd.Visible = true;
                updateStatus.Text = ready == null
                    ? (failure == AutomaticUpdate.BlockedByNetwork
                        ? I18n.T("A rede bloqueou o download (antivírus do proxy ou firewall da empresa). Baixe pelo GitHub em outra rede ou peça ao TI para liberar o Clipora.")
                        : I18n.F("Falha na etapa de {0}. Tente novamente ou baixe pelo GitHub.", I18n.T(failure ?? "")))
                    : I18n.T("Instalador verificado. Salve outras alterações em Configurações antes de reiniciar.");
            };
            _rebindLang.Add(() => { checkUpd.Text = I18n.T("Verificar atualizações"); installedLabel.Text = I18n.F("Versão instalada: {0}", "v" + Updater.CurrentVersionText); githubUpd.Text = I18n.T("Baixar pelo GitHub"); layoutActions(); });
            // Ordem da página: título, resumo, Atualizações (o que mais se usa aqui), o que está incluído
            // em grade de 2 colunas e, por último, as novidades. Assim, em Full HD, as atualizações
            // aparecem sem precisar rolar.
            var created = aboutPage.Controls.Cast<Control>().OrderBy(control => control.Top).ToList();
            int firstNotes = created.FindIndex(c => c is NotesCard);
            int lastFeature = created.FindLastIndex(c => c is AboutCard);
            int featuresLabel = created.FindLastIndex(lastFeature, c => !(c is AboutCard));
            var head = created.Take(firstNotes >= 0 ? firstNotes : featuresLabel).ToList();
            var notesBlock = firstNotes >= 0 ? created.Skip(firstNotes).Take(featuresLabel - firstNotes).ToList() : new List<Control>();
            var featureBlock = created.Skip(featuresLabel).Take(lastFeature - featuresLabel + 1).ToList();
            var updatesBlock = created.Skip(lastFeature + 1).ToList();
            var aboutItems = head.Concat(updatesBlock).Concat(featureBlock).Concat(notesBlock).ToArray();
            foreach (var feature in featureBlock.OfType<AboutCard>()) feature.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            bool layingOutAbout = false;
            Action layoutAbout = () =>
            {
                if (layingOutAbout) return;
                layingOutAbout = true;
                try
                {
                    int top = Theme.S(20), gap = Theme.S(10);
                    int left = Theme.S(28), full = Math.Max(1, aboutPage.ClientSize.Width - Theme.S(76));
                    bool twoColumns = full >= Theme.S(640);
                    int column = twoColumns ? (full - gap) / 2 : full;
                    for (int i = 0; i < aboutItems.Length; i++)
                    {
                        var item = aboutItems[i];
                        var notes = item as NotesCard;
                        var feature = item as AboutCard;
                        if (notes != null) item.Height = notes.HeightFor(item.Width);
                        if (feature != null)
                        {
                            var pair = twoColumns && i + 1 < aboutItems.Length ? aboutItems[i + 1] as AboutCard : null;
                            int h = feature.HeightFor(column);
                            if (pair != null) h = Math.Max(h, pair.HeightFor(column));
                            feature.SetBounds(left, top, column, h);
                            if (pair != null) { pair.SetBounds(left + column + gap, top, full - column - gap, h); i++; }
                            top += h + gap;
                            continue;
                        }
                        item.Top = top;
                        top = item.Bottom + gap;
                    }
                }
                finally { layingOutAbout = false; }
                _pageHosts[6].SyncContent();
            };
            aboutPage.SizeChanged += (sender, e) => layoutAbout();
            aboutPage.VisibleChanged += (sender, e) => layoutAbout();
            actions.SizeChanged += (sender, e) => layoutAbout();
            layoutAbout();

            // ---------- Botões ----------
            _bar = new Panel { Tag = "opaque", Bounds = new Rectangle(cx, ClientSize.Height - Theme.S(66), cw, Theme.S(66)), Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            _bar.Paint += (o, e) => e.Graphics.DrawLine(Theme.PenOf(Theme.Border), 0, 0, _bar.Width, 0);
            var ok = new DarkButton { Text = I18n.T("Salvar"), Primary = true };
            var cancel = new DarkButton { Text = I18n.T("Cancelar") };
            ok.SetBounds(cw - Theme.S(24) - Theme.S(110), Theme.S(14), Theme.S(110), Theme.S(36));
            cancel.SetBounds(ok.Left - Theme.S(120), Theme.S(14), Theme.S(110), Theme.S(36));
            ok.Click += (o, e) => Complete(true);
            cancel.Click += (o, e) => Complete(false);
            ok.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            // Salvar só fica ativo quando algo mudou; ao lado, o aviso de alterações pendentes
            var pending = MakeLabel(I18n.T("Alterações não salvas"), WStyle.Font(12.5f, false), "sub");
            pending.TextAlign = ContentAlignment.MiddleRight;
            pending.SetBounds(Theme.S(16), Theme.S(14), Math.Max(1, cancel.Left - Theme.S(28)), Theme.S(36));
            pending.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pending.Visible = false;
            _rebindLang.Add(() => pending.Text = I18n.T("Alterações não salvas"));
            _bar.Controls.Add(pending);
            _bar.Controls.Add(ok); _bar.Controls.Add(cancel);
            Controls.Add(_bar);
            ok.Enabled = false;
            var dirtyWatch = new Timer { Interval = 400 };
            dirtyWatch.Tick += (o, e) =>
            {
                if (_finished || _openedValues == null || !Visible) return;
                bool dirty = HasChanges;
                if (ok.Enabled != dirty) ok.Enabled = dirty;
                if (pending.Visible != dirty) pending.Visible = dirty;
            };
            dirtyWatch.Start();
            Disposed += (o, e) => dirtyWatch.Dispose();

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

        static void StyleNum(NumericUpDown n) { n.BorderStyle = BorderStyle.None; n.Font = Theme.Ui; n.TextAlign = HorizontalAlignment.Center; }

        int PageTitle(Panel p, string title)
        {
            var t = MakeLabel(I18n.T(title), Theme.Title);
            _rebindLang.Add(() => t.Text = I18n.T(title));
            t.SetBounds(Theme.S(28), Theme.S(20), p.ClientSize.Width - Theme.S(76), Theme.S(32));
            t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(t);
            return Theme.S(52);
        }

        int Hero(Panel p, int y, string title, string desc, string badge, out HeroBanner hero)
        {
            int w = p.Width - Theme.S(56) - Theme.S(20);
            var h = new HeroBanner { TitleText = I18n.T(title), DescText = I18n.T(desc), BadgeText = I18n.T(badge) };
            hero = h;
            _rebindLang.Add(() => h.Set(I18n.T(title), I18n.T(desc), I18n.T(badge)));
            h.SetBounds(Theme.S(28), y, w, h.PreferredHeight(w));
            h.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(h);
            _autoHeight[h] = h.PreferredHeight; // descrição em até 2 linhas, sem corte
            return h.Bottom + Theme.S(8);
        }

        int SectionTitle(Panel page, int y, string title)
        {
            var label = MakeLabel(I18n.T(title).ToUpperInvariant(), WStyle.Font(11f, true), "sub");
            _rebindLang.Add(() => label.Text = I18n.T(title).ToUpperInvariant());
            label.SetBounds(Theme.S(28), y + Theme.S(2), page.ClientSize.Width - Theme.S(76), Theme.S(20));
            label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(label);
            return label.Bottom + Theme.S(8);
        }

        /// <summary>Altura que o texto de descrição ocupa na largura dada (para os cartões terem o tamanho do conteúdo).</summary>
        static int DescHeight(string text, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int h = TextRenderer.MeasureText(text, Theme.Small, new Size(Math.Max(1, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            int line = TextRenderer.MeasureText("Ag", Theme.Small, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix).Height;
            return Math.Min(h, line * 3);
        }

        /// <summary>
        /// Mantém um cartão com a altura do seu conteúdo quando a largura ou o idioma mudam:
        /// o cartão cresce ou encolhe e tudo que está abaixo dele na página anda junto.
        /// </summary>
        static Action AutoGrow(Control card, Func<int, int> heightFor)
        {
            bool busy = false;
            Action fit = () =>
            {
                if (busy || card.Parent == null || card.Width < 10) return;
                int delta = heightFor(card.Width) - card.Height;
                if (delta == 0) return;
                busy = true;
                int oldBottom = card.Bottom;
                card.Parent.SuspendLayout();
                foreach (Control other in card.Parent.Controls)
                    if (other != card && other.Top >= oldBottom - 1) other.Top += delta;
                card.Height += delta;
                card.Parent.ResumeLayout(false);
                busy = false;
            };
            card.SizeChanged += (sender, e) => fit();
            return fit;
        }

        int Row(Panel page, int y, string title, string desc, Control control, int controlWidth)
        {
            int pad = Theme.S(14);
            if (controlWidth > 0) control.Width = controlWidth;
            int preferredWidth = control.Width;
            int height = control is NumericUpDown ? Theme.S(34) : control.Height;
            Func<int, int> fieldWidth = cw => Math.Max(1, Math.Min(preferredWidth, cw / 2 - pad));
            Func<int, int> textWidth = cw => Math.Max(Theme.S(80), cw - fieldWidth(cw) - pad * 3);
            // altura pelo texto na largura real do cartão (muda com o idioma e com a janela)
            Func<int, int> heightFor = cw => Math.Max(height + pad * 2, Theme.S(12) + Theme.S(22) + Theme.S(2) + DescHeight(I18n.T(desc), textWidth(cw)) + Theme.S(12));
            int cardW = Math.Max(1, page.Width - Theme.S(76));
            var card = SettingsCard(page, y, heightFor(cardW));
            var labels = AddSettingLabels(card, title, desc, control);
            var field = FrameSettingField(card, control);
            Action layout = () =>
            {
                int width = fieldWidth(card.Width);
                int tw = Math.Max(1, card.Width - width - pad * 3);
                int descH = DescHeight(I18n.T(desc), tw);
                int block = Theme.S(22) + (descH > 0 ? Theme.S(2) + descH : 0);
                int top = Math.Max(Theme.S(8), (card.Height - block) / 2);
                labels.Item1.SetBounds(pad, top, tw, Theme.S(22));
                labels.Item2.SetBounds(pad, top + Theme.S(24), tw, Math.Max(1, card.Height - top - Theme.S(24) - Theme.S(6)));
                field.SetBounds(card.Width - pad - width, (card.Height - height) / 2, width, height);
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            _autoHeight[card] = heightFor; // a página refaz a altura quando a largura ou o idioma mudam
            return card.Bottom + Theme.S(12);
        }

        int Block(Panel page, int y, string title, string desc, Control control)
        {
            int pad = Theme.S(14);
            int controlHeight = control.Height;
            int preferredWidth = control.Width;
            Func<int, int> descFor = cw => DescHeight(I18n.T(desc), cw - pad * 2);
            Func<int, int> controlTopFor = cw => { int d = descFor(cw); return Theme.S(12) + Theme.S(22) + (d > 0 ? Theme.S(2) + d : 0) + Theme.S(10); };
            Func<int, int> heightFor = cw => controlTopFor(cw) + controlHeight + Theme.S(14);
            int cardW = Math.Max(1, page.Width - Theme.S(76));
            var card = SettingsCard(page, y, heightFor(cardW));
            var labels = AddSettingLabels(card, title, desc, control);
            var field = FrameSettingField(card, control);
            Action layout = () =>
            {
                int available = Math.Max(1, card.Width - pad * 2);
                int width = control is Segmented ? Math.Min(available, Theme.S(500))
                    : control is TextBoxBase || control is PresetPicker ? available : Math.Min(available, preferredWidth);
                labels.Item1.SetBounds(pad, Theme.S(12), available, Theme.S(22));
                labels.Item2.SetBounds(pad, Theme.S(36), available, Math.Max(1, descFor(card.Width) + Theme.S(2)));
                field.SetBounds(pad, controlTopFor(card.Width), width, controlHeight);
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            _autoHeight[card] = heightFor; // a página refaz a altura quando a largura ou o idioma mudam
            return card.Bottom + Theme.S(8);
        }

        // ---------- cartões agrupados (uma seção = um cartão, linhas separadas por fio) ----------

        enum GroupKind { Field, Full, Switch, Note }

        sealed class GroupRow
        {
            public string Title = "", Desc = "";
            public Control Control;
            public int Width;
            public GroupKind Kind = GroupKind.Field;
            public bool Stretch;
        }

        static GroupRow GField(string title, string desc, Control control, int width)
        {
            return new GroupRow { Title = title, Desc = desc, Control = control, Width = width, Kind = GroupKind.Field };
        }

        static GroupRow GFull(string title, string desc, Control control, bool stretch = false)
        {
            return new GroupRow { Title = title, Desc = desc, Control = control, Kind = GroupKind.Full, Stretch = stretch };
        }

        static GroupRow GSwitch(string title, string desc, ToggleSwitch toggle)
        {
            return new GroupRow { Title = title, Desc = desc, Control = toggle, Kind = GroupKind.Switch };
        }

        static GroupRow GNote(Label label)
        {
            return new GroupRow { Control = label, Kind = GroupKind.Note };
        }

        /// <summary>
        /// Cartão único para uma seção inteira: título e descrição à esquerda, campo à direita (ou embaixo,
        /// no caso de seletores), interruptor na ponta e fios finos entre as linhas. Altura acompanha o texto.
        /// </summary>
        int GroupCard(Panel page, int y, params GroupRow[] rows)
        {
            int pad = Theme.S(16), padY = Theme.S(12), gap = Theme.S(12);
            int cardW = Math.Max(1, page.Width - Theme.S(76));
            var card = new RoundedSettingPanel(false);
            card.SetBounds(Theme.S(28), y, cardW, Theme.S(56));
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(card);

            int n = rows.Length;
            var labels = new Tuple<Label, Label>[n];
            var fields = new Control[n];
            for (int i = 0; i < n; i++)
            {
                var r = rows[i];
                if (r.Kind == GroupKind.Note)
                {
                    fields[i] = r.Control;
                    card.Controls.Add(r.Control);
                    continue;
                }
                labels[i] = AddSettingLabels(card, r.Title, r.Desc, r.Control);
                if (r.Control is ToggleSwitch)
                {
                    fields[i] = r.Control;
                    card.Controls.Add(r.Control);
                }
                else fields[i] = FrameSettingField(card, r.Control);
            }

            Func<GroupRow, int> controlHeight = r => r.Control is NumericUpDown ? Theme.S(34) : Math.Max(Theme.S(22), r.Control.Height);
            Func<GroupRow, int, int> fieldWidth = (r, cw) =>
                Math.Max(Theme.S(72), Math.Min(r.Width > 0 ? r.Width : Theme.S(180), (cw - pad * 2) / 2 - gap));
            Func<GroupRow, int, int> textWidth = (r, cw) =>
            {
                int avail = cw - pad * 2;
                if (r.Kind == GroupKind.Field) return Math.Max(Theme.S(80), avail - fieldWidth(r, cw) - gap);
                if (r.Kind == GroupKind.Switch) return Math.Max(Theme.S(80), avail - r.Control.Width - gap);
                return avail;
            };
            Func<GroupRow, int, int> rowHeight = (r, cw) =>
            {
                if (r.Kind == GroupKind.Note) return Math.Max(Theme.S(20), r.Control.Height) + Theme.S(6);
                int ch = controlHeight(r);
                int dh = DescHeight(I18n.T(r.Desc), textWidth(r, cw));
                int block = Theme.S(22) + (dh > 0 ? Theme.S(2) + dh : 0);
                if (r.Kind == GroupKind.Full) return padY * 2 + block + gap + ch;
                return padY * 2 + Math.Max(ch, block);
            };
            Func<int, int> heightFor = cw =>
            {
                int h = 0;
                for (int i = 0; i < n; i++) h += rowHeight(rows[i], cw) + (i < n - 1 ? 1 : 0);
                return Math.Max(Theme.S(48), h);
            };

            Action layout = () =>
            {
                int cw = card.Width;
                int avail = Math.Max(1, cw - pad * 2);
                card.SuspendLayout();
                card.Lines.Clear();
                int cy = 0;
                for (int i = 0; i < n; i++)
                {
                    var r = rows[i];
                    int rh = rowHeight(r, cw);
                    int ch = controlHeight(r);
                    if (r.Kind == GroupKind.Note)
                    {
                        fields[i].SetBounds(pad, cy + Theme.S(2), avail, Math.Max(Theme.S(18), ch));
                    }
                    else if (r.Kind == GroupKind.Full)
                    {
                        int dh = DescHeight(I18n.T(r.Desc), avail);
                        labels[i].Item1.SetBounds(pad, cy + padY, avail, Theme.S(22));
                        labels[i].Item2.SetBounds(pad, cy + padY + Theme.S(24), avail, Math.Max(1, dh));
                        int fy = cy + padY + Theme.S(22) + (dh > 0 ? Theme.S(2) + dh : 0) + gap;
                        int fw = r.Stretch || r.Control is TextBoxBase ? avail
                            : r.Control is Segmented || r.Control is ThemeChoice ? Math.Min(avail, Theme.S(520))
                            : Math.Min(avail, r.Width > 0 ? r.Width : avail);
                        fields[i].SetBounds(pad, fy, Math.Max(Theme.S(80), fw), ch);
                    }
                    else
                    {
                        int tw = textWidth(r, cw);
                        int dh = DescHeight(I18n.T(r.Desc), tw);
                        int block = Theme.S(22) + (dh > 0 ? Theme.S(2) + dh : 0);
                        int top = cy + Math.Max(padY, (rh - block) / 2);
                        labels[i].Item1.SetBounds(pad, top, tw, Theme.S(22));
                        labels[i].Item2.SetBounds(pad, top + Theme.S(24), tw, Math.Max(1, dh));
                        int fw = r.Kind == GroupKind.Switch ? r.Control.Width : fieldWidth(r, cw);
                        fields[i].SetBounds(pad + avail - fw, cy + (rh - ch) / 2, fw, ch);
                    }
                    cy += rh;
                    if (i < n - 1) { card.Lines.Add(cy); cy += 1; }
                }
                card.ResumeLayout(false);
            };
            card.SizeChanged += (sender, e) => layout();
            _autoHeight[card] = heightFor;
            card.Height = heightFor(cardW);
            layout();
            return card.Bottom + Theme.S(12);
        }

        /// <summary>Cartão do backup: descrição e os dois botões lado a lado.</summary>
        int BackupCard(Panel page, int y, string desc, DarkButton export, DarkButton import)
        {
            int pad = Theme.S(16), gap = Theme.S(12);
            int cardW = Math.Max(1, page.Width - Theme.S(76));
            var card = new RoundedSettingPanel(false);
            card.SetBounds(Theme.S(28), y, cardW, Theme.S(96));
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(card);
            var text = MakeLabel(I18n.T(desc), Theme.Small, "desktopCardSub");
            _rebindLang.Add(() => text.Text = I18n.T(desc));
            card.Controls.AddRange(new Control[] { text, export, import });

            Func<int, int> heightFor = cw =>
            {
                int dh = Math.Max(Theme.S(18), DescHeight(I18n.T(desc), cw - pad * 2));
                return pad + dh + gap + Theme.S(36) + pad;
            };
            Action layout = () =>
            {
                int avail = Math.Max(1, card.Width - pad * 2);
                int dh = Math.Max(Theme.S(18), DescHeight(I18n.T(desc), avail));
                text.SetBounds(pad, pad, avail, dh);
                int by = pad + dh + gap;
                int bw = Math.Max(Theme.S(96), Math.Min(Theme.S(190), (avail - gap) / 2));
                export.SetBounds(pad, by, bw, Theme.S(36));
                import.SetBounds(pad + bw + gap, by, bw, Theme.S(36));
            };
            card.SizeChanged += (sender, e) => layout();
            _autoHeight[card] = heightFor;
            card.Height = heightFor(cardW);
            layout();
            return card.Bottom + Theme.S(12);
        }

        Tuple<Label, Label> AddSettingLabels(Panel card, string title, string desc, Control control)
        {
            var heading = MakeLabel(I18n.T(title), Theme.UiBold, "desktopCard");
            var description = MakeLabel(I18n.T(desc), Theme.Small, "desktopCardSub");
            Action bind = () =>
            {
                heading.Text = I18n.T(title);
                description.Text = I18n.T(desc);
                control.AccessibleName = heading.Text;
            };
            bind();
            _rebindLang.Add(bind);
            card.Controls.AddRange(new Control[] { heading, description });
            return Tuple.Create(heading, description);
        }

        static void PaintSettingsSurface(Graphics g, Rectangle bounds, Color fill, Color border, float radius)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            Theme.Smooth(g);
            Theme.FillAndDrawRound(g, fill, border,
                new RectangleF(0.5f, 0.5f, bounds.Width - 1, bounds.Height - 1), Theme.Sf(radius));
        }

        internal sealed class RoundedSettingPanel : Panel
        {
            readonly bool _field, _material;
            /// <summary>Posições (em Y) dos fios que separam as linhas de um cartão agrupado.</summary>
            public readonly List<int> Lines = new List<int>();

            public RoundedSettingPanel(bool field, bool material = false)
            {
                _field = field;
                _material = material;
                Tag = field ? "surface" : "desktopCard";
                BackColor = field ? Theme.Surface : Theme.DesktopCard;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent == null ? Theme.Bg : Parent.BackColor);
                if (_material && Theme.AcrylicOn && Width > 2 && Height > 2)
                {
                    Theme.DrawGlassCard(e.Graphics, ClientRectangle, BackColor, Theme.Accent, true);
                    return;
                }
                PaintSettingsSurface(e.Graphics, ClientRectangle, BackColor,
                    _field && ContainsFocus ? Theme.Accent : Theme.DesktopBorder, _field ? 9 : 14);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Lines.Count == 0) return;
                int pad = Theme.S(16);
                using (var pen = new Pen(Theme.DesktopBorder))
                    foreach (int y in Lines)
                        if (y > 0 && y < Height - 1) e.Graphics.DrawLine(pen, pad, y, Width - pad, y);
            }
        }

        static Control FrameSettingField(Panel card, Control control)
        {
            if (!(control is TextBoxBase) && !(control is NumericUpDown))
            {
                card.Controls.Add(control);
                return control;
            }

            var frame = new RoundedSettingPanel(true);
            var text = control as TextBoxBase;
            if (text != null) text.BorderStyle = BorderStyle.None;
            frame.Controls.Add(control);
            frame.Resize += (sender, e) =>
            {
                int pad = Theme.S(8);
                bool multiline = text != null && text.Multiline;
                int height = multiline ? Math.Max(1, frame.Height - pad * 2) : control.PreferredSize.Height;
                control.SetBounds(pad, Math.Max(0, (frame.Height - height) / 2),
                    Math.Max(1, frame.Width - pad * 2), height);
            };
            frame.MouseDown += (sender, e) => { if (e.Button == MouseButtons.Left) control.Focus(); };
            frame.Enter += (sender, e) => frame.Invalidate();
            frame.Leave += (sender, e) => frame.Invalidate();
            card.Controls.Add(frame);
            return frame;
        }

        int ActionRow(Panel page, int y, params DarkButton[] buttons)
        {
            var card = SettingsCard(page, y, Theme.S(52));
            var widths = buttons.Select(button => Math.Max(Theme.S(100), button.Width)).ToArray();
            card.Controls.AddRange(buttons);
            Action place = () =>
            {
                int pad = Theme.S(8), gap = Theme.S(6);
                int available = Math.Max(1, card.Width - pad * 2 - gap * (buttons.Length - 1));
                int desired = widths.Sum(), x = pad;
                for (int i = 0; i < buttons.Length; i++)
                {
                    int width = Math.Max(1, Math.Min(widths[i], available * widths[i] / desired));
                    buttons[i].SetBounds(x, pad, width, Theme.S(36));
                    x += width + gap;
                }
            };
            card.SizeChanged += (sender, e) => place();
            place();
            return card.Bottom + Theme.S(8);
        }

        /// <summary>
        /// Troca de idioma sem reabrir: percorre todos os controles da página e retraduz textos, opções e nomes
        /// (botões, seletores, tons, cores) que não têm uma ação própria de troca de idioma.
        /// </summary>
        static void RetranslateTree(Control root, string fromLang)
        {
            if (root == null) return;
            foreach (Control c in root.Controls)
            {
                if (!(c is TextBoxBase) && !(c is NumericUpDown) && !string.IsNullOrEmpty(c.Text)) c.Text = I18n.Retranslate(c.Text, fromLang);
                if (!string.IsNullOrEmpty(c.AccessibleName)) c.AccessibleName = I18n.Retranslate(c.AccessibleName, fromLang);
                foreach (var name in new[] { "Options", "Names" })
                {
                    var f = c.GetType().GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    var p = f == null ? c.GetType().GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance) : null;
                    var arr = (f != null ? f.GetValue(c) : p != null && p.CanRead && p.CanWrite ? p.GetValue(c, null) : null) as string[];
                    if (arr == null) continue;
                    var next = arr.Select(t => I18n.Retranslate(t, fromLang)).ToArray();
                    if (f != null) f.SetValue(c, next); else p.SetValue(c, next, null);
                }
                c.Invalidate();
                RetranslateTree(c, fromLang);
            }
        }

        /// <summary>
        /// Guarda a ordem e os espaços originais dos controles da página e, a cada mudança de largura ou idioma,
        /// reposiciona tudo de cima para baixo: cartões esticados ocupam a largura toda, cartões com texto ganham
        /// a altura do texto e cada linha mantém o mesmo espaço da anterior.
        /// </summary>
        void AttachFlow(int index)
        {
            var page = _pages[index];
            var host = _pageHosts[index];
            int pageW0 = page.Width;
            var items = page.Controls.Cast<Control>().OrderBy(c => c.Top).ThenBy(c => c.Left).ToList();
            if (items.Count == 0) return;
            // linhas: controles lado a lado (mesma faixa vertical) andam juntos
            var rows = new List<List<Control>>();
            var gaps = new List<int>();
            var offsets = new Dictionary<Control, int>();
            var stretch = new Dictionary<Control, int>(); // margem direita original dos controles esticados
            int rowTop = 0, rowBottom = int.MinValue, prevBottom = 0;
            foreach (var c in items)
            {
                if (rows.Count == 0 || c.Top >= rowBottom)
                {
                    gaps.Add(rows.Count == 0 ? c.Top : c.Top - prevBottom);
                    rows.Add(new List<Control>());
                    rowTop = c.Top;
                    if (rowBottom != int.MinValue) prevBottom = rowBottom;
                    rowBottom = c.Bottom;
                }
                rows[rows.Count - 1].Add(c);
                offsets[c] = c.Top - rowTop;
                rowBottom = Math.Max(rowBottom, c.Bottom);
                if ((c.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right))
                    stretch[c] = pageW0 - c.Right;
            }
            // recalcula os espaços entre linhas com a base certa (fundo da linha anterior)
            gaps.Clear();
            int lastBottom = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                int top = rows[r].Min(c => c.Top);
                gaps.Add(r == 0 ? top : top - lastBottom);
                lastBottom = rows[r].Max(c => c.Bottom);
            }
            int lastWidth = -1;
            bool busy = false;
            Action flow = () =>
            {
                if (busy || page.Width < Theme.S(100)) return;
                busy = true;
                page.SuspendLayout();
                try
                {
                    int y = 0;
                    for (int r = 0; r < rows.Count; r++)
                    {
                        int top = (r == 0 ? 0 : y) + Math.Max(0, gaps[r]);
                        int bottom = top;
                        foreach (var c in rows[r])
                        {
                            int margin;
                            if (stretch.TryGetValue(c, out margin)) c.Width = Math.Max(Theme.S(60), page.Width - c.Left - margin);
                            Func<int, int> hf;
                            if (_autoHeight.TryGetValue(c, out hf)) c.Height = hf(c.Width);
                            c.Top = top + offsets[c];
                            bottom = Math.Max(bottom, c.Bottom);
                        }
                        y = bottom;
                    }
                }
                finally { page.ResumeLayout(false); busy = false; }
                host.SyncContent();
            };
            page.SizeChanged += (sender, e) => { if (page.Width != lastWidth) { lastWidth = page.Width; flow(); } };
            _rebindLang.Add(() => { lastWidth = -1; flow(); });
            flow();
        }

        Panel SettingsCard(Panel parent, int y, int height)
        {
            var card = new RoundedSettingPanel(false);
            card.SetBounds(Theme.S(28), y, Math.Max(1, parent.Width - Theme.S(76)), height);
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            parent.Controls.Add(card);
            return card;
        }

        Panel SettingsNotice(Panel page, int y, Label text)
        {
            var card = SettingsCard(page, y, Theme.S(48));
            text.Tag = "desktopCardSub";
            card.Controls.Add(text);
            Action layout = () =>
            {
                int pad = Theme.S(14);
                int width = Math.Max(1, card.Width - pad * 2);
                int height = TextRenderer.MeasureText(text.Text, text.Font, new Size(width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                text.SetBounds(pad, pad, width, height + Theme.S(4));
                card.Height = text.Bottom + pad;
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            return card;
        }

        Label CardLabel(Panel card, string text, int y)
        {
            var label = MakeLabel(I18n.T(text), Theme.UiBold, "desktopCard");
            label.SetBounds(Theme.S(12), Theme.S(y), card.Width - Theme.S(24), Theme.S(22));
            label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _rebindLang.Add(() => label.Text = I18n.T(text));
            card.Controls.Add(label);
            return label;
        }

        void CardSwitch(Panel card, string text, ToggleSwitch toggle, int y)
        {
            var label = CardLabel(card, text, y);
            label.Width -= toggle.Width + Theme.S(12);
            toggle.AccessibleName = label.Text;
            toggle.Location = new Point(card.Width - toggle.Width - Theme.S(12), Theme.S(y));
            toggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Controls.Add(toggle);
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
            if (SyncChanged) { s.SyncFolder = _syncFolder; s.SyncStamp = 0; }
            if (_plainKey.Key != 0) { s.PlainMods = _plainKey.Mods; s.PlainKey = _plainKey.Key; }
            s.IgnoreApps = string.Join(";", _ignore.Lines.Select(l => l.Trim().Replace(".exe", "")).Where(l => l.Length > 0));
        }

        sealed class AboutCard : PaintedControl
        {
            readonly string _glyph;
            string _title, _desc;
            public AboutCard(string glyph, string title, string desc) { _glyph = glyph; _title = title; _desc = desc; }
            public void Set(string title, string desc) { _title = title; _desc = desc; Invalidate(); }

            static int TextLeft { get { return Theme.S(14) + Theme.S(36) + Theme.S(14); } }

            /// <summary>Altura para mostrar título e descrição inteiros (sem cortar com "…").</summary>
            public int HeightFor(int width)
            {
                int tw = Math.Max(1, width - TextLeft - Theme.S(16));
                int dh = string.IsNullOrEmpty(_desc) ? 0 : TextRenderer.MeasureText(_desc, Theme.Small, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                return Math.Max(Theme.S(64), Theme.S(12) + Theme.S(22) + Theme.S(2) + dh + Theme.S(14));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                PaintSettingsSurface(g, ClientRectangle, Theme.DesktopCard, Theme.DesktopBorder, 14);
                int tileSz = Theme.S(36);
                var tile = new Rectangle(Theme.S(14), Theme.S(14), tileSz, tileSz);
                Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 38 : 24, Theme.Accent), tile, Theme.Sf(9));
                Theme.Glyph(g, _glyph, tile, Theme.AccentText);
                int tx = TextLeft;
                int tw = Math.Max(1, Width - tx - Theme.S(16));
                Theme.Text1(g, _title, Theme.UiBold, Theme.Text, new Rectangle(tx, Theme.S(12), tw, Theme.S(22)));
                var dr = new Rectangle(tx, Theme.S(36), tw, Math.Max(1, Height - Theme.S(40)));
                TextRenderer.DrawText(g, _desc, Theme.Small, dr, Theme.SubText,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }

        /// <summary>Novidades de uma versão: título e cada item numa linha própria com marcador e respiro entre eles.</summary>
        sealed class NotesCard : PaintedControl
        {
            string _title = "";
            string[] _items = new string[0];

            public void Set(string title, string body)
            {
                _title = title ?? "";
                _items = (body ?? "").Replace("\r", "").Split('\n')
                    .Select(l => l.Trim()).Where(l => l.Length > 0)
                    .Select(l => l.TrimStart('\u2022', '-', '*', ' ')).ToArray();
                Invalidate();
            }

            static int TextWidth(int width) { return Math.Max(1, width - Theme.S(20) * 2 - Theme.S(18)); }
            static int Gap { get { return Theme.S(10); } }
            static int HeaderH { get { return Theme.S(18) + Theme.S(26) + Theme.S(14); } }

            public int HeightFor(int width)
            {
                int h = HeaderH;
                foreach (var it in _items)
                    h += TextRenderer.MeasureText(it, Theme.Ui, new Size(TextWidth(width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Gap;
                return h + Theme.S(8);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                PaintSettingsSurface(g, ClientRectangle, Theme.DesktopCard, Theme.DesktopBorder, 14);
                int x = Theme.S(20);
                Theme.Text1(g, _title, Theme.UiBold, Theme.Text, new Rectangle(x, Theme.S(18), Width - x * 2, Theme.S(26)));
                int y = HeaderH;
                g.DrawLine(Theme.PenOf(Theme.DesktopBorder), x, y - Theme.S(8), Width - x, y - Theme.S(8));
                int tw = TextWidth(Width);
                int lineH = TextRenderer.MeasureText("Ag", Theme.Ui).Height;
                Theme.Smooth(g);
                foreach (var it in _items)
                {
                    int h = TextRenderer.MeasureText(it, Theme.Ui, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                    float d = Theme.Sf(6);
                    using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, x + Theme.S(2), y + lineH / 2f - d / 2f, d, d);
                    TextRenderer.DrawText(g, it, Theme.Ui, new Rectangle(x + Theme.S(18), y, tw, h), Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    y += h + Gap;
                }
            }
        }
    }
}
