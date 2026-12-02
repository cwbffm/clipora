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
            var body = new Panel { Anchor = _presets.Anchor };
            body.SetBounds(themeCard.Left, themeCard.Bottom + Theme.S(12), themeCard.Width, Theme.S(300));
            pg.Controls.Add(body);
            var accentCard = SettingsCard(body, 0, Theme.S(300));
            var historyCard = SettingsCard(body, 0, Theme.S(300));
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
            CardLabel(accentCard, "Cor de destaque", 12);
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

            var materialTitle = CardLabel(accentCard, "Material da janela", 120);
            accentCard.Controls.Add(_acrylic);
            CardLabel(historyCard, "Estilo do histórico", 12);
            historyCard.Controls.Add(_density);
            CardSwitch(historyCard, "Animações", _anims, 128);
            CardSwitch(historyCard, "Painel de prévia", _preview, 167);

            _tone.Colors = EmojiData.ToneColors;
            _tone.Names = I18n.TA(EmojiData.ToneNames);
            _tone.Selected = s.SkinTone;
            _tone.AccessibleName = I18n.T("Tom de pele dos emojis");
            CardLabel(historyCard, "Tom de pele dos emojis", 219);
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
                int materialY = Theme.S(36) + buttonY + Theme.S(58);
                int leftHeight = materialY + Theme.S(200);
                int rightHeight = Theme.S(296);
                int sharedHeight = Math.Max(leftHeight, rightHeight);

                accentCard.SetBounds(0, 0, leftWidth, split ? sharedHeight : leftHeight);
                historyCard.SetBounds(split ? leftWidth + gap : 0, split ? 0 : leftHeight + gap,
                    rightWidth, split ? sharedHeight : rightHeight);
                accentRow.SetBounds(pad, Theme.S(36), colorWidth, buttonY + Theme.S(36));
                _accent.SetBounds(0, Theme.S(3), swatchWidth, Theme.S(28));
                systemColor.SetBounds(firstX, buttonY, firstWidth, Theme.S(34));
                rgbBtn.SetBounds(firstX + firstWidth + gap, buttonY, secondWidth, Theme.S(34));
                colorDivider.SetBounds(pad, materialY - Theme.S(12), colorWidth, 1);
                materialTitle.Top = materialY;
                _acrylic.SetBounds(pad, materialY + Theme.S(26), colorWidth, Theme.S(158));
                _density.SetBounds(pad, Theme.S(36), rightContentWidth, Theme.S(68));
                historyDivider.SetBounds(pad, Theme.S(115), rightContentWidth, 1);
                toneDivider.SetBounds(pad, Theme.S(207), rightContentWidth, 1);
                _tone.SetBounds(pad, Theme.S(249), Math.Min(Theme.S(216), rightContentWidth), Theme.S(30));
                return split ? sharedHeight : leftHeight + gap + rightHeight;
            };
            body.SizeChanged += (sender, e) => arrangeBody(body.Width);
            _autoHeight[body] = arrangeBody;
            body.Height = arrangeBody(body.Width);
        }
    }
}
