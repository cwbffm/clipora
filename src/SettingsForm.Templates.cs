using System;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildTemplatesPage(Settings s)
        {
            var pg = _pages[4];
            int y = PageTitle(pg, "Modelos e pastas");
            HeroBanner heroTpl;
            y = Hero(pg, y, I18n.F("{0} modelos em {1} pastas", _store.Templates.Count, _store.Folders.Count),
                "Organize textos fixos em pastas com variáveis ({data}, {hora}, {area}) e abreviações.", s.Abbreviations ? "Abreviações" : "Modelos", out heroTpl);
            Action refreshTemplateCount = () => heroTpl.Set(
                I18n.F("{0} modelos em {1} pastas", _store.Templates.Count, _store.Folders.Count), heroTpl.DescText, heroTpl.BadgeText);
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
                            bool clcl = string.Equals(System.IO.Path.GetExtension(d.FileName), ".dat", StringComparison.OrdinalIgnoreCase);
                            int skipped = 0;
                            int n = clcl ? _store.ImportClclTemplates(d.FileName, out skipped) : _store.ImportTemplates(d.FileName);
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
            backup.Click += (o, e) => _doExportBackup();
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
        }
    }
}
