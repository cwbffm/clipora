using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildQuickMenuPage(Settings s)
        {
            var pg = _pages[2];
            int y = PageTitle(pg, "Menu rápido");
            HeroBanner heroQuick;
            y = Hero(pg, y, I18n.F("{0} visíveis · até {1} itens", QuickMenu.VisibleOf(s), QuickMenu.ItemsOf(s)),
                "Itens extras entram automaticamente no submenu lateral “Mais histórico ›”.", s.HotkeyText, out heroQuick);

            var preset = new ThemeChoice();
            string[] presetKeys = { "Alt+C (padrão)", "Ctrl+Shift+V", "Alt+V", "Personalizado" };
            preset.Options = I18n.TA(presetKeys);
            _rebindLang.Add(() => { preset.Options = I18n.TA(presetKeys); preset.Invalidate(); });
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
            preset.SelectedIndex = matchHotPreset(s.HotkeyMods, s.HotkeyKey);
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
                    preset.SelectedIndex = matchHotPreset(mods, key);
                    string hkTxt = Settings.HotkeyToText(mods, key);
                    _activeHk = hkTxt;
                    if (_syncAboutClip != null) _syncAboutClip();
                    heroQuick.Set(heroQuick.TitleText, heroQuick.DescText, hkTxt);
                    _heroGeral.Set(_heroGeral.TitleText, I18n.F("Atalho principal: {0} · Janela completa: {1}", hkTxt, Settings.HotkeyToText(_fullKey.Mods, _fullKey.Key)), hkTxt);
                    string conflict = HotkeyConflict(mods, key);
                    if (conflict != null) { hotStatus.Tag = "statusErr"; hotStatus.Text = I18n.F("⚠ Conflito com: {0}. Escolha outra combinação.", conflict); hotStatus.ForeColor = Theme.Danger; }
                    else { hotStatus.Tag = "statusOk"; hotStatus.Text = I18n.F("✓ Atalho “{0}” livre (sem conflito com outros comandos do Clipora).", hkTxt); hotStatus.ForeColor = Theme.AccentText; }
                }
                finally { syncingHot = false; }
            };
            preset.SelectedIndexChanged += (sender, e) =>
            {
                int i = preset.SelectedIndex;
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
            var controls = new Panel { Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            controls.SetBounds(Theme.S(28), y, Math.Max(1, pg.Width - Theme.S(76)), Theme.S(216));
            pg.Controls.Add(controls);
            var shortcutCard = SettingsCard(controls, 0, Theme.S(216));
            var itemsCard = SettingsCard(controls, 0, Theme.S(216));
            shortcutCard.Anchor = itemsCard.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            CardLabel(shortcutCard, "Atalho de abertura", 12);
            var presetLabel = CardLabel(shortcutCard, "Estilo de atalho para abrir", 48);
            var customLabel = CardLabel(shortcutCard, "Tecla personalizada", 113);
            preset.AccessibleName = presetLabel.Text;
            _mHotkey.AccessibleName = customLabel.Text;
            shortcutCard.Controls.AddRange(new Control[] { preset, _mHotkey, hotStatus });
            syncAllHotkeys(s.HotkeyMods, s.HotkeyKey);

            CardLabel(itemsCard, "Itens exibidos", 12);
            int[] limits = { 10, 15, 20, 25, 30 };
            var limitChoices = new Segmented { Options = Array.ConvertAll(limits, n => n.ToString()),
                TileGlyphs = new[] { "", "", "", "", "" }, Selected = -1, AccessibleName = I18n.T("Itens exibidos") };
            var visibleLabel = CardLabel(itemsCard, "Na tela inicial", 125);
            var limitLabel = CardLabel(itemsCard, "Máximo (1 a 50)", 125);
            _mVisible.Options = new[] { "10", "20" };
            _mVisible.Selected = QuickMenu.VisibleOf(s) >= 20 ? 1 : 0;
            _mVisible.AccessibleName = visibleLabel.Text;
            _mItems.Minimum = 1;
            _mItems.Maximum = 50;
            _mItems.Value = QuickMenu.ItemsOf(s);
            _mItems.AccessibleName = limitLabel.Text;
            StyleNum(_mItems);
            itemsCard.Controls.AddRange(new Control[] { limitChoices, _mVisible });
            var numeric = FrameSettingField(itemsCard, _mItems);
            Action syncLimit = () =>
            {
                limitChoices.Selected = Array.IndexOf(limits, (int)_mItems.Value);
                heroQuick.Set(I18n.F("{0} visíveis · até {1} itens", Math.Min(_mVisible.Selected == 1 ? 20 : 10, (int)_mItems.Value), (int)_mItems.Value),
                    heroQuick.DescText, heroQuick.BadgeText);
            };
            limitChoices.Changed += i => { if (i >= 0) _mItems.Value = limits[i]; };
            _mItems.ValueChanged += (sender, e) => syncLimit();
            _mVisible.Changed += i => syncLimit();
            _rebindLang.Add(syncLimit);
            syncLimit();

            Func<int, int> arrange = width =>
            {
                int gap = Theme.S(12), pad = Theme.S(14), h = Theme.S(216);
                bool split = width >= Theme.S(650);
                int left = split ? (width - gap) / 2 : width;
                int right = split ? width - gap - left : width;
                shortcutCard.SetBounds(0, 0, left, h);
                itemsCard.SetBounds(split ? left + gap : 0, split ? 0 : h + gap, right, h);
                int shortcutWidth = Math.Max(1, left - 2 * pad);
                preset.SetBounds(pad, Theme.S(73), shortcutWidth, Theme.S(34));
                _mHotkey.SetBounds(pad, Theme.S(138), shortcutWidth, Theme.S(34));
                hotStatus.AutoEllipsis = true;
                hotStatus.SetBounds(pad, Theme.S(177), shortcutWidth, Theme.S(33));
                int itemWidth = Math.Max(1, right - 2 * pad);
                limitChoices.SetBounds(pad, Theme.S(46), itemWidth, Theme.S(64));
                int fieldWidth = Math.Max(1, (itemWidth - gap) / 2);
                visibleLabel.SetBounds(pad, Theme.S(125), fieldWidth, Theme.S(25));
                limitLabel.SetBounds(pad + fieldWidth + gap, Theme.S(125), fieldWidth, Theme.S(25));
                _mVisible.SetBounds(pad, Theme.S(157), fieldWidth, Theme.S(34));
                numeric.SetBounds(pad + fieldWidth + gap, Theme.S(157), fieldWidth, Theme.S(34));
                return split ? h : h * 2 + gap;
            };
            controls.SizeChanged += (sender, e) => arrange(controls.Width);
            _autoHeight[controls] = arrange;
            controls.Height = arrange(controls.Width);
            var preview = SettingsCard(pg, controls.Bottom + Theme.S(12), Theme.S(294));
            CardLabel(preview, "Prévia do menu rápido", 10);
            preview.Paint += (sender, e) => PaintQuickMenuSample(e.Graphics, preview.Width);

            // tamanho do menu: ajustado pela alça no canto do Alt+C (os valores salvos continuam valendo)
            _mW.Minimum = 0; _mW.Maximum = 4000; _mW.Value = s.MenuWidthPx;
            _mH.Minimum = 0; _mH.Maximum = 4000; _mH.Value = s.MenuHeightPx;
            _mFont.Minimum = 0; _mFont.Maximum = 64; _mFont.Value = s.MenuFontPx;
        }

        static void PaintQuickMenuSample(Graphics g, int width)
        {
            int w = Math.Min(Theme.S(420), width - Theme.S(28));
            if (w < Theme.S(120)) return;
            int x = (width - w) / 2;
            Theme.Smooth(g);
            Theme.FillAndDrawRound(g, Theme.Bg, Theme.Accent, new Rectangle(x, Theme.S(41), w, Theme.S(237)), Theme.Sf(12));
            Theme.Glyph(g, "\uE77F", new Rectangle(x + Theme.S(11), Theme.S(47), Theme.S(30), Theme.S(30)), Theme.Accent);
            Theme.Text1(g, "Clipora", Theme.UiBold, Theme.Text, new Rectangle(x + Theme.S(51), Theme.S(47), w - Theme.S(125), Theme.S(30)));
            Theme.Glyph(g, "\uE718", new Rectangle(x + w - Theme.S(67), Theme.S(47), Theme.S(26), Theme.S(30)), Theme.SubText);
            Theme.Glyph(g, "\uE711", new Rectangle(x + w - Theme.S(36), Theme.S(47), Theme.S(26), Theme.S(30)), Theme.SubText);

            string[] labels = { "Colar o item anterior", "Modelos", "Emojis", "Símbolos", "Pastas" };
            string[] icons = { Theme.GDoc, Theme.GFolder, "\uE899", "\uE8D2", Theme.GFolder };
            for (int i = 0; i < labels.Length; i++)
            {
                var row = new Rectangle(x + Theme.S(8), Theme.S(87 + i * 36), w - Theme.S(16), Theme.S(34));
                if (i == 0) Theme.FillRound(g, Theme.Selected, row, Theme.Sf(7));
                else g.DrawLine(Theme.PenOf(Theme.Border), row.X + Theme.S(7), row.Bottom, row.Right - Theme.S(7), row.Bottom);
                Theme.Text1(g, (i + 1).ToString(), Theme.Small, Theme.SubText,
                    new Rectangle(row.X + Theme.S(8), row.Y, Theme.S(22), row.Height));
                Theme.Glyph(g, icons[i], new Rectangle(row.X + Theme.S(31), row.Y, Theme.S(26), row.Height), Theme.AccentText);
                Theme.Text1(g, I18n.T(labels[i]), Theme.Ui, Theme.Text,
                    new Rectangle(row.X + Theme.S(67), row.Y, Math.Max(1, row.Width - Theme.S(127)), row.Height));
                if (i == 0)
                    Theme.Text1(g, "Enter", Theme.Small, Theme.SubText, new Rectangle(row.Right - Theme.S(48), row.Y, Theme.S(40), row.Height));
                else
                    Theme.Glyph(g, "\uE76C", new Rectangle(row.Right - Theme.S(28), row.Y, Theme.S(22), row.Height), Theme.SubText);
            }
        }
    }
}
