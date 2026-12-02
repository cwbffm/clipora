using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildAppearancePage(Settings s)
        {
            var pg = _pages[1];
            int y = PageTitle(pg, "Aparência");
            _presets.Choices = new[] { 3, 2, 0 };
            _presets.Selected = s.ThemePreset;
            HeroBanner summary;
            y = Hero(pg, y, "", "", "", out summary);
            var body = new Panel { Anchor = _presets.Anchor };
            body.SetBounds(Theme.S(28), y, Math.Max(1, pg.Width - Theme.S(76)), Theme.S(300));
            pg.Controls.Add(body);
            var accentCard = SettingsCard(body, 0, Theme.S(300));
            var historyCard = SettingsCard(body, 0, Theme.S(300));
            var materialCard = SettingsCard(body, 0, Theme.S(300));
            materialCard.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            CardLabel(accentCard, "Tema", 12);
            accentCard.Controls.Add(_presets);
            accentCard.Anchor = historyCard.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            accentCard.Width = historyCard.Width = body.Width;
            _accent.Colors = new[]
            {
                Theme.PresetPreviewAccent(s.ThemePreset), Theme.WindowsAccent(),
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
            var colorTitle = CardLabel(accentCard, "Cor de destaque", 120);
            accentCard.Controls.Add(accentRow);
            var rgbBtn = new DarkButton { Text = I18n.T("Cor RGB…"), Glyph = "\uE790" };
            var systemColor = new DarkButton { Text = I18n.T("Cor do Windows") };
            systemColor.Click += (o, e) => _accent.Selected = 1;
            rgbBtn.Click += (o, e) => pickRgb();
            accentRow.Controls.AddRange(new Control[] { _accent, systemColor, rgbBtn });
            Action<int> activatePreset = index =>
            {
                Theme.Preset = index;
                Theme.Apply();
                _accent.Colors[0] = Theme.PresetPreviewAccent(index);
                _accent.Invalidate();
            };
            _presets.Changed += activatePreset;
            activatePreset(s.ThemePreset);

            _density.Options = I18n.TA(new[] { "Cartões", "Lista compacta" });
            _density.Selected = s.Compact ? 1 : 0;
            _density.TileGlyphs = new[] { Theme.GDoc, "menu" };
            _acrylic.Options = I18n.TA(new[] { "Desligado", "Vidro suave", "Acrílico", "Vidro líquido" });
            _acrylic.ShowMaterialTiles = true;
            _acrylic.Selected = s.Acrylic;
            _anims.Checked = s.Animations;
            _preview.Checked = s.ShowPreview;

            CardLabel(materialCard, "Material da janela", 12);
            materialCard.Controls.Add(_acrylic);
            Action refreshSummary = () => summary.Set(I18n.T(Theme.PresetNames[_presets.Selected]), I18n.T("Tema"),
                _acrylic.Options[_acrylic.Selected]);
            _presets.Changed += i => refreshSummary();
            _acrylic.Changed += i => refreshSummary();
            _rebindLang.Add(refreshSummary);
            refreshSummary();
            var densityTitle = CardLabel(historyCard, "Estilo do histórico", 12);
            historyCard.Controls.Add(_density);
            CardSwitch(historyCard, "Animações", _anims, 128);
            var animationsTitle = historyCard.Controls[historyCard.Controls.Count - 2];
            CardSwitch(historyCard, "Painel de prévia", _preview, 167);
            var previewTitle = historyCard.Controls[historyCard.Controls.Count - 2];

            _tone.Colors = EmojiData.ToneColors;
            _tone.Names = I18n.TA(EmojiData.ToneNames);
            _tone.Selected = s.SkinTone;
            _tone.AccessibleName = I18n.T("Tom de pele dos emojis");
            var toneTitle = CardLabel(historyCard, "Tom de pele dos emojis", 219);
            historyCard.Controls.Add(_tone);

            var colorDivider = new Panel { Tag = "settingDivider" };
            var historyDivider = new Panel { Tag = "settingDivider" };
            var toneDivider = new Panel { Tag = "settingDivider" };
            accentCard.Controls.Add(colorDivider);
            historyCard.Controls.AddRange(new Control[] { historyDivider, toneDivider });

            Func<int, int> arrangeBody = width =>
            {
                int pad = Theme.S(14), gap = Theme.S(12);
                bool split = width >= Theme.S(700);
                int leftWidth = split ? (int)((width - gap) * .56) : width;
                int rightWidth = split ? width - gap - leftWidth : width;
                int colorWidth = Math.Max(1, leftWidth - 2 * pad);
                int rightContentWidth = Math.Max(1, rightWidth - 2 * pad);
                int swatchWidth = Math.Min(Theme.S(282), colorWidth);
                int systemWidth = TextRenderer.MeasureText(systemColor.Text, Theme.Ui).Width + Theme.S(24);
                int rgbWidth = TextRenderer.MeasureText(rgbBtn.Text, Theme.Ui).Width + Theme.S(44);
                bool inline = colorWidth >= swatchWidth + systemWidth + rgbWidth + 2 * gap;
                int buttonY = inline ? 0 : Theme.S(38);
                int firstX = inline ? swatchWidth + gap : 0;
                int buttonSpace = Math.Max(2, colorWidth - firstX - gap);
                int firstWidth = Math.Min(systemWidth, Math.Max(buttonSpace / 2, buttonSpace - rgbWidth));
                int secondWidth = Math.Min(rgbWidth, buttonSpace - firstWidth);
                int themeTiles = _presets.HeightFor(colorWidth);
                int colorY = Theme.S(54) + themeTiles;
                int leftHeight = colorY + buttonY + Theme.S(78);
                int materialHeight = Theme.S(218);
                int sharedHeight = Math.Max(leftHeight, materialHeight);

                accentCard.SetBounds(0, 0, leftWidth, split ? sharedHeight : leftHeight);
                materialCard.SetBounds(split ? leftWidth + gap : 0, split ? 0 : leftHeight + gap,
                    rightWidth, split ? sharedHeight : materialHeight);
                int footerY = split ? sharedHeight + gap : leftHeight + materialHeight + 2 * gap;
                historyCard.SetBounds(0, footerY, width, Theme.S(split ? 120 : 296));
                _presets.SetBounds(pad, Theme.S(36), colorWidth, themeTiles);
                colorTitle.Top = colorY;
                accentRow.SetBounds(pad, colorY + Theme.S(28), colorWidth, buttonY + Theme.S(36));
                _accent.SetBounds(0, Theme.S(3), swatchWidth, Theme.S(28));
                systemColor.SetBounds(firstX, buttonY, firstWidth, Theme.S(34));
                rgbBtn.SetBounds(firstX + firstWidth + gap, buttonY, secondWidth, Theme.S(34));
                colorDivider.SetBounds(pad, colorY - Theme.S(10), colorWidth, 1);
                _acrylic.SetBounds(pad, Theme.S(36), rightContentWidth, Theme.S(168));
                int footerWidth = Math.Max(1, width - 2 * pad);
                int group = split ? footerWidth / 3 : footerWidth;
                int toggleRight = split ? pad + 2 * group - gap : pad + footerWidth;
                int toggleX = split ? pad + group + gap : pad;
                int toneX = split ? pad + group * 2 + gap : pad;
                densityTitle.SetBounds(pad, Theme.S(12), group - gap, Theme.S(22));
                _density.SetBounds(pad, Theme.S(36), Math.Min(Theme.S(430), group - gap), Theme.S(68));
                animationsTitle.SetBounds(toggleX, Theme.S(split ? 24 : 128), Math.Max(1, toggleRight - toggleX - _anims.Width - pad), Theme.S(22));
                previewTitle.SetBounds(toggleX, Theme.S(split ? 65 : 167), Math.Max(1, toggleRight - toggleX - _preview.Width - pad), Theme.S(22));
                _anims.Location = new Point(toggleRight - _anims.Width, animationsTitle.Top);
                _preview.Location = new Point(toggleRight - _preview.Width, previewTitle.Top);
                historyDivider.SetBounds(split ? pad + group : pad, Theme.S(split ? 14 : 115), split ? 1 : footerWidth, split ? Theme.S(90) : 1);
                toneDivider.SetBounds(split ? pad + group * 2 : pad, Theme.S(split ? 14 : 207), split ? 1 : footerWidth, split ? Theme.S(90) : 1);
                toneTitle.SetBounds(toneX, Theme.S(split ? 24 : 219), Math.Max(1, pad + footerWidth - toneX), Theme.S(22));
                _tone.SetBounds(toneX, Theme.S(split ? 56 : 249), Math.Min(Theme.S(216), Math.Max(1, pad + footerWidth - toneX)), Theme.S(30));
                return historyCard.Bottom;
            };
            body.SizeChanged += (sender, e) => arrangeBody(body.Width);
            _autoHeight[body] = arrangeBody;
            body.Height = arrangeBody(body.Width);
        }
    }
}
