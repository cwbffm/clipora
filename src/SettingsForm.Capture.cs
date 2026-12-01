using System;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildCapturePage(Settings s)
        {
            var pg = _pages[5];
            int y = PageTitle(pg, "Captura de tela");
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
        }
    }
}
