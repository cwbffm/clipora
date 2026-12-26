using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildCapturePage(Settings s)
        {
            var pg = _pages[5];
            int y = PageTitle(pg, "Opções de captura");
            HeroBanner heroSnip;
            y = Hero(pg, y, I18n.F("{0} configurado", Settings.HotkeyToText(s.SnipMods, s.SnipKey)),
                "Um clique captura a janela; arraste para escolher uma área e fazer anotações.", "", out heroSnip);
            heroSnip.SummaryIcon = "\uE765";
            heroSnip.SummarySecondIcon = "\uE896";
            _snipKey.SetValue(s.SnipMods, s.SnipKey);
            int columnsStart = y;
            var shortcut = SettingsCard(pg, y, Theme.S(168));
            IllustratedHeading(shortcut, "Atalho de captura", 12);
            var editKey = new DarkButton { Glyph = "\uE70F", AccessibleName = I18n.T("Atalho de captura") };
            editKey.Click += (sender, e) => _snipKey.Focus();
            var usePrt = new DarkButton { Text = I18n.T("Usar Print Screen"), Glyph = "\uE91F" };
            usePrt.Click += (o, e) => _snipKey.SetValue(0, 0x2C);
            var restorePrt = new DarkButton { Text = I18n.T("Restaurar no Windows"), Glyph = "\uE7A7" };
            Action markPrt = () => { usePrt.Glyph = _snipKey.Mods == 0 && _snipKey.Key == 0x2C ? "\uE91F" : "\uECCA"; usePrt.Invalidate(); };
            _snipKey.ValueChanged += (o, e) => markPrt();
            markPrt();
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
            shortcut.Controls.AddRange(new Control[] { _snipKey, editKey, usePrt, restorePrt });
            _snipKey.AccessibleName = I18n.T("Atalho de captura");
            Action placeShortcut = () =>
            {
                int pad = Theme.S(14), width = Math.Max(1, shortcut.Width - pad * 2), editWidth = Theme.S(40);
                int keyWidth = Math.Min(Theme.S(265), Math.Max(1, width - editWidth - pad));
                int x = Math.Max(pad, (shortcut.Width - keyWidth - editWidth - pad) / 2);
                _snipKey.SetBounds(x, Theme.S(49), keyWidth, Theme.S(57));
                editKey.SetBounds(x + keyWidth + pad, Theme.S(58), editWidth, Theme.S(39));
                int half = (width - Theme.S(8)) / 2;
                usePrt.SetBounds(pad, Theme.S(120), half, Theme.S(34));
                restorePrt.SetBounds(pad + half + Theme.S(8), Theme.S(120), width - half - Theme.S(8), Theme.S(34));
            };
            shortcut.SizeChanged += (sender, e) => placeShortcut();
            placeShortcut();
            y = shortcut.Bottom + Theme.S(8);
            _snipSave.Checked = s.SnipAutoSave;
            Action summarize = () => heroSnip.Set(I18n.F("Atalho: {0}", Settings.HotkeyToText(_snipKey.Mods, _snipKey.Key)),
                heroSnip.DescText, I18n.F("Salvamento automático: {0}", I18n.T(_snipSave.Checked ? "Ligado" : "Desligado")));
            _snipSave.CheckedChanged += (sender, e) => {
                if (_snipSave.Checked && !ConfirmCaptureFolder(_snipFolder)) _snipSave.Checked = false;
                summarize();
            };
            _snipKey.ValueChanged += (sender, e) => summarize();
            _rebindLang.Add(summarize);
            summarize();
            y = Row(pg, y, "Salvar automaticamente", "Além de copiar, guarda cada captura como PNG na pasta abaixo.", _snipSave, 0);
            _snipFolder = string.IsNullOrEmpty(s.CaptureFolder) ? SnipService.DefaultFolder : s.CaptureFolder;
            var captureFolder = SettingsCard(pg, y + Theme.S(6), Theme.S(80));
            IllustratedHeading(captureFolder, "Pasta de salvamento", 10);
            var sfl = MakeLabel(_snipFolder, Theme.Small, "desktopCardSub");
            sfl.AutoEllipsis = true;
            var sfb = new DarkButton { Text = I18n.T("Escolher pasta…"), Glyph = Theme.GFolder };
            sfb.Click += (o, e) =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = _snipFolder, Description = I18n.T("Captura de tela") })
                    if (d.ShowDialog(DlgOwner) == DialogResult.OK && CheckDestination(d.SelectedPath) && (!_snipSave.Checked || ConfirmCaptureFolder(d.SelectedPath))) { _snipFolder = d.SelectedPath; sfl.Text = _snipFolder; }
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
            string guideText = I18n.T("Na captura: arraste para selecionar · um clique captura a janela realçada · F = tela inteira · C = copiar a cor · alças movem e redimensionam · ferramentas ao lado da seleção (lápis, linha, seta, retângulo, elipse, marca-texto, texto, numeração, pixelar, borracha, cores) · roda do mouse = espessura · Ctrl+Z desfaz · Ctrl+Y refaz · Enter/Ctrl+C copia · Ctrl+S salva · P fixa na tela · Esc cancela.\n\nCom o Print Screen como atalho, o Clipora assume a tecla no lugar do Windows (mesmo minimizado na bandeja). Ao sair do Clipora, o Print Screen volta para o Windows.");
            int guideStart = y;
            var diagram = SettingsCard(pg, y, Theme.S(356));
            IllustratedHeading(diagram, "Como usar a captura", 12);
            diagram.Paint += (sender, e) => PaintCaptureSample(e.Graphics,
                new Rectangle(Theme.S(14), Theme.S(48), Math.Max(1, diagram.Width - Theme.S(28)), diagram.Height - Theme.S(64)));
            var guide = new ToolTip { AutoPopDelay = 18000 };
            diagram.AccessibleDescription = guideText;
            guide.SetToolTip(diagram, guideText);
            Disposed += (sender, e) => guide.Dispose();
            SettingsColumns(pg, columnsStart, guideStart, int.MaxValue, false);
        }

        static void PaintCaptureSample(Graphics g, Rectangle scene)
        {
            PaintSettingsScene(g, scene, (canvas, bounds) =>
            {
                var selection = Rectangle.FromLTRB(bounds.X + bounds.Width / 8, bounds.Y + bounds.Height / 6,
                    bounds.Right - bounds.Width / 8, bounds.Y + bounds.Height * 2 / 3);
                using (var outline = new Pen(Theme.Accent, Theme.Sf(2)))
                    canvas.DrawRectangle(outline, selection);
                int handle = Theme.S(10);
                foreach (int x in new[] { selection.Left, selection.Left + selection.Width / 2, selection.Right })
                    foreach (int y in new[] { selection.Top, selection.Top + selection.Height / 2, selection.Bottom })
                    {
                        if (x == selection.Left + selection.Width / 2 && y == selection.Top + selection.Height / 2) continue;
                        Theme.FillAndDrawRound(canvas, Theme.Accent, Theme.OnAccent,
                            new Rectangle(x - handle / 2, y - handle / 2, handle, handle), Theme.Sf(2), 2f);
                    }

                // Pílula de tamanho: numerais tabulares + unidade discreta.
                string num = "1280 × 720", unit = " px";
                var numSz = TextRenderer.MeasureText(canvas, num, Theme.Mono);
                var unitSz = TextRenderer.MeasureText(canvas, unit, Theme.Small);
                int pillH = Math.Max(numSz.Height, unitSz.Height) + Theme.S(8);
                int pillW = numSz.Width + unitSz.Width + Theme.S(20);
                var pill = new Rectangle(selection.Left, selection.Top - pillH - Theme.S(8), pillW, pillH);
                if (pill.Y < bounds.Top) pill.Y = selection.Bottom + Theme.S(8);
                Theme.FillAndDrawRound(canvas, Theme.Surface, Theme.Border, pill, pillH / 2f);
                TextRenderer.DrawText(canvas, num, Theme.Mono,
                    new Rectangle(pill.X + Theme.S(8), pill.Y, numSz.Width + 1, pill.Height), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(canvas, unit, Theme.Small,
                    new Rectangle(pill.X + Theme.S(8) + numSz.Width + Theme.S(2), pill.Y, unitSz.Width + 1, pill.Height), Theme.SubText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                // Barra única com destaque para a ferramenta ativa.
                string[] tools = { "\uE762", "\uE70F", "\uE91A", "\uEA3A", "\uE89F", "\uE8D2", "\uE790", "\uE74E" };
                int pad = Theme.S(6);
                int step = Math.Min(Theme.S(36), Math.Max(1, (bounds.Width - Theme.S(28)) / tools.Length));
                int w = step * tools.Length, x0 = bounds.X + (bounds.Width - w) / 2;
                int y0 = bounds.Y + bounds.Height * 3 / 4, h = Theme.S(38);
                Theme.FillAndDrawRound(canvas, Theme.Surface, Theme.Border, new Rectangle(x0, y0, w, h), Theme.Sf(8));
                var content = Rectangle.Inflate(new Rectangle(x0, y0, w, h), -pad, -pad);
                int cell = Math.Max(1, content.Width / tools.Length);
                for (int i = 0; i < tools.Length; i++)
                {
                    var cellRect = new Rectangle(content.X + i * cell, content.Y, i == tools.Length - 1 ? content.Right - (content.X + i * cell) : cell, content.Height);
                    var inner = Rectangle.Inflate(cellRect, -Theme.S(3), -Theme.S(3));
                    if (i == 0)
                        Theme.FillAndDrawRound(canvas, Theme.Blend(Theme.Surface, Theme.Accent, 0.20f), Theme.Accent, inner, Theme.Sf(5), Theme.Sf(1.5f));
                    Theme.Glyph(canvas, tools[i], cellRect, i == 0 ? Theme.AccentText : Theme.Text);
                }
            });
        }
    }
}
