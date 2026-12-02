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
            var accentCard = SettingsCard(pg, themeCard.Bottom + Theme.S(10), Theme.S(90));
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
            accentRow.SetBounds(Theme.S(10), Theme.S(34), Math.Max(1, accentCard.Width - Theme.S(20)), Theme.S(48));
            accentRow.Anchor = _presets.Anchor;
            accentCard.Controls.Add(accentRow);
            _accent.Location = new Point(0, Theme.S(5));
            var rgbBtn = new DarkButton { Text = I18n.T("Cor RGB…"), Glyph = "" };
            // largura pelo texto no idioma atual (sem cortar "Cor RGB…")
            rgbBtn.SetBounds(_accent.Right + Theme.S(10), Theme.S(10), Math.Max(Theme.S(106), TextRenderer.MeasureText(rgbBtn.Text, Theme.Ui).Width + Theme.S(52)), Theme.S(34));
            var systemColor = new DarkButton { Text = I18n.T("Cor do Windows") };
            int systemWidth = TextRenderer.MeasureText(systemColor.Text, Theme.Ui).Width + Theme.S(32);
            systemColor.Click += (o, e) => _accent.Selected = 1;
            rgbBtn.Click += (o, e) => pickRgb();
            accentRow.Controls.AddRange(new Control[] { _accent, systemColor, rgbBtn });
            int rgbWidth = rgbBtn.Width;
            int swatchWidth = Theme.S(282);
            int accentGap = Theme.S(10);
            _autoHeight[accentCard] = width => width >= Theme.S(20) + swatchWidth + 2 * accentGap + systemWidth + rgbWidth
                ? Theme.S(90) : Theme.S(122);
            Action arrangeAccent = () =>
            {
                bool inline = accentRow.ClientSize.Width >= swatchWidth + 2 * accentGap + systemWidth + rgbWidth;
                accentRow.Height = inline ? Theme.S(48) : Theme.S(80);
                int slotGap = Theme.S(6);
                int swatchSize = Math.Max(Theme.S(12), Math.Min(Theme.S(30),
                    (accentRow.ClientSize.Width - slotGap * (_accent.Colors.Length - 1)) / _accent.Colors.Length));
                _accent.Size = new Size(swatchSize * _accent.Colors.Length + slotGap * (_accent.Colors.Length - 1), swatchSize);
                rgbBtn.Location = inline ? new Point(_accent.Right + accentGap, Theme.S(3))
                    : new Point(0, Theme.S(42));
                systemColor.SetBounds(rgbBtn.Right + accentGap, rgbBtn.Top, systemWidth, rgbBtn.Height);
            };
            accentRow.SizeChanged += (sender, args) => arrangeAccent();
            accentCard.Height = _autoHeight[accentCard](accentCard.Width);
            arrangeAccent();
            Action<int> activatePreset = index =>
            {
                Theme.Preset = index;
                Theme.Apply();
                _accent.Colors[0] = Theme.PresetPreviewAccent(index);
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
            Block(pg, layout.Bottom + Theme.S(16), "Tom de pele dos emojis", "Aplicado aos emojis de pessoas e mãos.", _tone);
        }
    }
}
