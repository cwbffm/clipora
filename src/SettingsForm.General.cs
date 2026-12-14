using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildGeneralPage(Settings s)
        {
            var pg = _pages[0];
            int y = PageTitle(pg, "Geral");
            y = Hero(pg, y, s.QuickMenu ? "Menu rápido ativo" : "Janela completa ativa",
                I18n.F("Atalho principal: {0} · Janela completa: {1}", s.HotkeyText, Settings.HotkeyToText(s.FullMods, s.FullKey)),
                s.HotkeyText, out _heroGeral);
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
            y = Row(pg, y, "Idioma", "Escolha o idioma do Clipora. Automático segue o idioma do Windows.", _lang, Theme.S(190));
            int columnsStart = y;
            y = SectionTitle(pg, y, "Atalhos");
            _hotkey.SetValue(s.HotkeyMods, s.HotkeyKey);
            y = Row(pg, y, "Atalho para abrir", "Clique no campo e pressione a combinação desejada.", _hotkey, Theme.S(190));
            _quickMode.Options = I18n.TA(new[] { "Menu compacto (recomendado)", "Janela completa" });
            _quickMode.Selected = s.QuickMenu ? 0 : 1;
            _quickMode.Changed += i => _heroGeral.Set(I18n.T(i == 0 ? "Menu rápido ativo" : "Janela completa ativa"), _heroGeral.DescText, _heroGeral.BadgeText);
            y = Block(pg, y, "Modo de abertura", "Menu compacto: lista numerada no cursor, com Modelos, Emojis e Símbolos em submenus. Escolheu, colou.", _quickMode);
            _fullKey.SetValue(s.FullMods, s.FullKey);
            y = Row(pg, y, "Abrir a janela completa", "Atalho para a janela grande (histórico com prévia, edição, pastas).", _fullKey, Theme.S(190));
            _plainKey.SetValue(s.PlainMods, s.PlainKey);
            y = Row(pg, y, "Colar como texto simples", "Em qualquer programa: cola o que está copiado sem formatação (negrito, cores, tabelas).", _plainKey, Theme.S(190));
            _prevKey.SetValue(s.PrevMods, s.PrevKey);
            y = Row(pg, y, "Colar o item anterior", "Em qualquer programa: cola o penúltimo item copiado. Aperte de novo para voltar mais um.", _prevKey, Theme.S(190));
            _winC.Checked = s.WinCHotkey;
            y = Row(pg, y, "Atalho extra Win+C", "Quando ligado, Win+C abre o Clipora. Ao desligar, o atalho volta ao Windows.", _winC, 0);
            int windowStart = y;
            y = SectionTitle(pg, y, "Comportamento da janela");
            _pos.Options = I18n.TA(new[] { "Mouse", "Cursor de texto", "Centro", "Onde deixei" });
            _pos.Selected = s.PopupPos;
            y = Block(pg, y, "Posição da janela", "Perto do mouse, do cursor de texto, no centro, ou no último lugar para onde você arrastou a janela.", _pos);
            _autoPaste.Checked = s.AutoPaste;
            y = Row(pg, y, "Colar automaticamente", "Ao escolher um item, cola direto no programa em que você estava.", _autoPaste, 0);
            _onTop.Checked = s.AlwaysOnTop;
            y = Row(pg, y, "Manter a janela sempre por cima", "Fica na frente das outras janelas.", _onTop, 0);
            _startup.Checked = s.StartWithWindows;
            y = Row(pg, y, "Iniciar com o Windows", "Abre o Clipora automaticamente ao ligar o PC.", _startup, 0);

            int backupStart = y;
            y = SectionTitle(pg, y, "Backup de configurações e modelos");
            var bkDesc = MakeLabel(I18n.T("Salve ou restaure todas as configurações, temas, atalhos, favoritos, pastas e modelos em um único arquivo."), Theme.Small, "sub");
            _rebindLang.Add(() => bkDesc.Text = I18n.T("Salve ou restaure todas as configurações, temas, atalhos, favoritos, pastas e modelos em um único arquivo."));
            bkDesc.SetBounds(Theme.S(28), y, Theme.S(490), Theme.S(34)); pg.Controls.Add(bkDesc); y += Theme.S(36);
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
            _doExportBackup = async () =>
            {
                if (_backupBusy) return;
                string password = DarkDialog.Prompt(DlgOwner, I18n.T("Exportar backup…"), I18n.T("Senha do backup"), "", true);
                if (password == null) return;
                if (string.IsNullOrWhiteSpace(password)) { DarkDialog.Confirm(DlgOwner, I18n.T("Senha obrigatória."), true); return; }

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
                            var write = _store.PrepareBackupExport(d.FileName, password, snapshot);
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
                            backupBusy(false);
                            if (!DarkDialog.Confirm(DlgOwner, I18n.T("Restaurar este backup? Suas configurações e modelos atuais serão substituídos.") +
                                Environment.NewLine + System.IO.Path.GetFileName(d.FileName) + Environment.NewLine +
                                I18n.T("Sincronização e captura automática serão desligadas."))) return;
                            int n = _store.ImportBackup(document);
                            TemplatesImported = true;
                            BackupRestored = true;
                            var ns = _store.Settings;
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
            expBk.Click += (o, e) => _doExportBackup();
            impBk.Click += (o, e) => doImportBackup();
            ActionRow(pg, y, expBk, impBk);
            SettingsColumns(pg, columnsStart, windowStart, backupStart);
        }
    }
}
