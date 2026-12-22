using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        bool CheckDestination(string path)
        {
            if (Store.SafeLocalDir(path).Length > 0 && System.IO.Directory.Exists(path)) return true;
            DarkDialog.Confirm(DlgOwner, I18n.T("Pasta indisponível. Para rede, use uma unidade mapeada."), true);
            return false;
        }

        bool ConfirmCaptureFolder(string path)
        {
            bool isDefault = path == SnipService.DefaultFolder && Store.SafeLocalDir(path).Length > 0;
            if (!isDefault && !CheckDestination(path)) return false;
            if (!DarkDialog.Confirm(DlgOwner,
                I18n.T("Imagens sem criptografia. Quem acessa esta pasta poderá vê-las. Continuar?") + Environment.NewLine + path)) return false;
            if (isDefault && !EnsureCaptureFolder(path)) return CheckDestination(path);
            return true;
        }

        internal static bool EnsureCaptureFolder(string path)
        {
            if (Store.SafeLocalDir(path).Length == 0) return false;
            try { System.IO.Directory.CreateDirectory(path); return true; }
            catch (System.IO.IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void BuildTemplatesPage(Settings s)
        {
            var pg = _pages[4];
            int y = PageTitle(pg, "Modelos e pastas", true);
            HeroBanner heroTpl;
            y = Hero(pg, y, I18n.F("{0} modelos em {1} pastas", _store.Templates.Count, _store.Folders.Count),
                "Organize textos fixos em pastas com variáveis ({data}, {hora}, {area}) e abreviações.", s.Abbreviations ? "Abreviações" : "Modelos", out heroTpl);
            heroTpl.SummaryIcon = "templates";
            heroTpl.SummarySecondIcon = Theme.GFolder;
            Action refreshTemplateCount = () => heroTpl.Set(
                I18n.F("{0} modelos", _store.Templates.Count), heroTpl.DescText, I18n.F("{0} pastas", _store.Folders.Count));
            refreshTemplateCount();
            _rebindLang.Add(refreshTemplateCount);
            int columnsStart = y;
            var transfer = SettingsCard(pg, y, Theme.S(352));
            IllustratedHeading(transfer, "Importar e exportar", 12);
            var exp = new DarkButton { Text = I18n.T("Exportar modelos…"), Glyph = "\uE74E" };
            var imp = new DarkButton { Text = I18n.T("Importar modelos…"), Glyph = "\uE8B5" };
            exp.SetBounds(Theme.S(28), y, Theme.S(170), Theme.S(34));
            imp.SetBounds(Theme.S(208), y, Theme.S(170), Theme.S(34));
            exp.Click += (o, e) =>
            {
                using (var d = new SaveFileDialog { Filter = "Clipora XML|*.xml", FileName = "modelos-clipora.xml" })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK)
                    {
                        try { _store.ExportTemplates(d.FileName); DarkDialog.Confirm(DlgOwner, I18n.T("Modelos exportados."), true); }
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
                            if (!DarkDialog.Confirm(DlgOwner, I18n.T("Importar modelos…") + Environment.NewLine +
                                System.IO.Path.GetFileName(d.FileName) + " · " + new System.IO.FileInfo(d.FileName).Length + " bytes")) return;
                            bool clcl = string.Equals(System.IO.Path.GetExtension(d.FileName), ".dat", StringComparison.OrdinalIgnoreCase);
                            int skipped = 0;
                            var before = new System.Collections.Generic.HashSet<Template>(_store.Templates);
                            int n = clcl ? _store.ImportClclTemplates(d.FileName, out skipped) : _store.ImportTemplates(d.FileName);
                            var armed = _store.Templates.FindAll(t => !before.Contains(t) && (t.Abbrev.Length > 0 || t.HotKey != 0));
                            if (armed.Count > 0 && !DarkDialog.Confirm(DlgOwner,
                                I18n.F("{0} modelo(s) importado(s) têm abreviação ou atalho global, que colam o texto sozinhos. Mantê-los?", armed.Count)))
                                Store.Disarm(armed);
                            TemplatesImported = true;
                            refreshTemplateCount();
                            DarkDialog.Confirm(DlgOwner, clcl ? I18n.F("{0} modelo(s) de texto importado(s). {1} item(ns) ignorado(s) por formato ou duplicidade.", n, skipped) : I18n.F("{0} modelo(s) importado(s).", n), true);
                        }
                        catch (Exception ex) { DarkDialog.Confirm(DlgOwner, I18n.F("Arquivo inválido: {0}", ex.Message), true); }
                    }
            };
            imp.AccentOutline = true;
            var compat = CardLabel(transfer, "Compatível com arquivos CLCL (.dat)", 305);
            compat.Tag = "desktopCardSub";
            _rebindLang.Add(() => { exp.Text = I18n.T("Exportar modelos…"); imp.Text = I18n.T("Importar modelos…"); });
            transfer.Controls.AddRange(new Control[] { imp, exp });
            transfer.Paint += (sender, e) => PaintTemplateSample(e.Graphics, transfer.Width, false);
            Action arrangeTransfer = () =>
            {
                int pad = Theme.S(14), width = Math.Max(1, transfer.Width - pad * 2);
                imp.SetBounds(pad, Theme.S(201), width, Theme.S(38));
                exp.SetBounds(pad, Theme.S(249), width, Theme.S(38));
            };
            transfer.SizeChanged += (sender, e) => arrangeTransfer();
            arrangeTransfer();
            _abbr.Checked = s.Abbreviations;
            _syncFolder = s.SyncFolder ?? "";
            _syncPassword = s.SyncPassword;
            int syncStart = transfer.Bottom + Theme.S(8);
            var sync = SettingsCard(pg, syncStart, Theme.S(370));
            IllustratedHeading(sync, "Sincronização", 12);
            sync.Paint += (sender, e) => PaintTemplateSample(e.Graphics, sync.Width, true);
            var syncTitle = CardLabel(sync, "Pasta de sincronização", 203);
            var syncL = MakeLabel(_syncFolder.Length > 0 ? _syncFolder : I18n.T("(desligado)"), Theme.Small, "desktopCardSub");
            syncL.AutoEllipsis = true;
            Func<string> folderStatus = () => {
                if (string.IsNullOrEmpty(_syncFolder)) return I18n.T("(desligado)");
                string status = string.IsNullOrEmpty(_syncPassword) ? "XML" : "AES";
                if (!string.IsNullOrEmpty(_syncPassword) && System.IO.File.Exists(System.IO.Path.Combine(_syncFolder, Store.SyncFileName)))
                    status += " + XML";
                return status + " · " + _syncFolder;
            };
            syncL.Text = folderStatus();
            var recover = new DarkButton { Text = I18n.T("Recuperar modelos locais") };
            recover.Enabled = System.IO.File.Exists(System.IO.Path.Combine(_store.Dir, "modelos-antes-sync.dat"));
            recover.Click += (o, e) => {
                if (!DarkDialog.Confirm(DlgOwner, I18n.T("Mesclar modelos anteriores sem apagar os atuais?"))) return;
                try {
                    _store.RestoreBeforeSync();
                    TemplatesImported = true;
                    refreshTemplateCount();
                    DarkDialog.Confirm(DlgOwner, I18n.T("Modelos recuperados."), true);
                } catch { DarkDialog.Confirm(DlgOwner, I18n.T("Senha incorreta ou arquivo inválido."), true); }
            };
            _rebindLang.Add(() => { recover.Text = I18n.T("Recuperar modelos locais"); syncL.Text = folderStatus(); });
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
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK)
                    {
                        if (!CheckDestination(d.SelectedPath)) return;
                        string key = DarkDialog.Prompt(DlgOwner, I18n.T("Sincronizar modelos com uma pasta"), I18n.T("Senha de sincronização (recomendado)"), "", true);
                        if (key == null) return;
                        if (key.Length == 0 && System.IO.File.Exists(System.IO.Path.Combine(d.SelectedPath, Store.SyncName("encrypted"))))
                        { DarkDialog.Confirm(DlgOwner, I18n.T("Senha obrigatória."), true); return; }
                        if (key.Length == 0)
                        {
                            if (!DarkDialog.Confirm(DlgOwner, I18n.T("Os modelos são gravados sem criptografia. Pessoas com acesso à pasta poderão ler o conteúdo. Ativar sincronização?"))) return;
                        }
                        else
                        {
                            // Só ao criar: um arquivo que já existe continua aceitando a senha atual.
                            if (key.Length < Store.MinSyncPassword && !System.IO.File.Exists(System.IO.Path.Combine(d.SelectedPath, Store.SyncName(key))))
                            { DarkDialog.Confirm(DlgOwner, I18n.F("A senha precisa ter pelo menos {0} caracteres.", Store.MinSyncPassword), true); return; }
                            if (string.IsNullOrWhiteSpace(key) || key != DarkDialog.Prompt(DlgOwner, I18n.T("Sincronizar modelos com uma pasta"), I18n.T("Confirme a senha"), "", true))
                            { DarkDialog.Confirm(DlgOwner, I18n.T("As senhas não coincidem."), true); return; }
                            string encrypted = System.IO.Path.Combine(d.SelectedPath, Store.SyncName(key));
                            if (System.IO.File.Exists(encrypted))
                            {
                                try { BackupProtection.Decrypt(Store.ReadBounded(encrypted, BackupProtection.MaxBytes), key); }
                                catch { DarkDialog.Confirm(DlgOwner, I18n.T("Senha incorreta ou arquivo inválido."), true); return; }
                            }
                            if (System.IO.File.Exists(System.IO.Path.Combine(d.SelectedPath, Store.SyncFileName)) &&
                                !DarkDialog.Confirm(DlgOwner, I18n.T("O XML antigo continuará sem criptografia. Continuar?"))) return;
                        }
                        _syncPassword = key;
                        _syncFolder = d.SelectedPath;
                        syncL.Text = folderStatus();
                        SyncChanged = true;
                    }
            };
            offSync.Click += (o, e) => { _syncPassword = ""; _syncFolder = ""; syncL.Text = I18n.T("(desligado)"); SyncChanged = true; };
            backup.Click += (o, e) => _doExportBackup();
            pickSync.AccentOutline = true;
            sync.Controls.AddRange(new Control[] { syncL, pickSync, offSync, recover });
            Action arrangeSync = () =>
            {
                int pad = Theme.S(14), gap = Theme.S(9), width = Math.Max(1, sync.Width - pad * 2);
                int offWidth = Math.Min(Theme.S(108), width / 3);
                syncL.SetBounds(pad, syncTitle.Bottom + Theme.S(4), width, Theme.S(27));
                pickSync.SetBounds(pad, Theme.S(271), Math.Max(1, width - offWidth - gap), Theme.S(38));
                recover.SetBounds(pad, Theme.S(316), width, Theme.S(38));
                offSync.SetBounds(pickSync.Right + gap, Theme.S(271), offWidth, Theme.S(38));
            };
            sync.SizeChanged += (sender, e) => arrangeSync();
            arrangeSync();

            int abbreviationStart = sync.Bottom + Theme.S(8);
            var footer = SettingsCard(pg, abbreviationStart, Theme.S(75));
            CardSwitch(footer, "Abreviações", _abbr, 19);
            var abbrTitle = footer.Controls[footer.Controls.Count - 2];
            _abbr.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            footer.Controls.Add(backup);
            Action arrangeFooter = () =>
            {
                int pad = Theme.S(14), gap = Theme.S(12), width = Math.Max(1, footer.Width - pad * 2);
                int buttonWidth = Math.Min(Theme.S(220), width / 2);
                backup.SetBounds(footer.Width - pad - buttonWidth, Theme.S(18), buttonWidth, Theme.S(38));
                _abbr.Location = new Point(Math.Max(pad, backup.Left - gap - _abbr.Width), Theme.S(24));
                abbrTitle.Width = Math.Max(1, _abbr.Left - pad - gap);
            };
            footer.SizeChanged += (sender, e) => arrangeFooter();
            arrangeFooter();
            SettingsColumns(pg, columnsStart, syncStart, abbreviationStart, false);
        }

        static void PaintTemplateSample(Graphics g, int width, bool sync)
        {
            var scene = new Rectangle(Theme.S(14), Theme.S(49), Math.Max(1, width - Theme.S(28)), Theme.S(135));
            PaintSettingsScene(g, scene, (canvas, bounds) =>
            {
                int x = bounds.X + bounds.Width / 2, y = bounds.Y + bounds.Height / 2;
                int w = Math.Min(Theme.S(90), bounds.Width / 3), h = Theme.S(72);
                if (sync)
                {
                    Theme.FillRound(canvas, Theme.AccentDim, new Rectangle(x - w / 2, y - h / 2, w / 2, Theme.S(22)), Theme.Sf(7));
                    Theme.FillAndDrawRound(canvas, Theme.Accent, Theme.AccentText,
                        new Rectangle(x - w / 2, y - h / 3, w, h * 2 / 3), Theme.Sf(8));
                }
                else
                {
                    Theme.FillAndDrawRound(canvas, Theme.Blend(Theme.Text, Theme.Surface, .23f), Theme.Border,
                        new Rectangle(x - w * 2 / 3, y - h / 2, w, h), Theme.Sf(10));
                    Theme.FillAndDrawRound(canvas, Theme.Surface2, Theme.SubText,
                        new Rectangle(x - w / 6, y - h / 3, w, h), Theme.Sf(10));
                    for (int i = 0; i < 3; i++)
                        Theme.FillRound(canvas, Theme.Faint, new Rectangle(x, y - Theme.S(12) + i * Theme.S(13), w / 2, Theme.S(4)), Theme.Sf(2));
                }
                var badge = new Rectangle(x + w / 3, y + h / 8, Theme.S(38), Theme.S(38));
                Theme.FillAndDrawRound(canvas, Theme.Selected, Theme.Accent, badge, Theme.Sf(9));
                Theme.Glyph(canvas, sync ? "\uE72C" : "\uE896", badge, Theme.AccentText);
            });
        }
    }
}
