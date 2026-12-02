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

            int columnsStart = y;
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
            y = Block(pg, y, "Estilo de atalho para abrir", "O padrão é Alt+C. Escolha um atalho rápido ou defina o seu sem conflitar com outros comandos.", _mHotPreset);
            y = Row(pg, y, "Tecla personalizada", "Clique no campo e pressione a combinação desejada (ex.: Alt+C, Ctrl+Q…).", _mHotkey, Theme.S(170));
            hotStatus.SetBounds(Theme.S(32), y - Theme.S(4), pg.Width - Theme.S(80), Theme.S(22));
            hotStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pg.Controls.Add(hotStatus); y += Theme.S(30);
            syncAllHotkeys(s.HotkeyMods, s.HotkeyKey);

            int itemsStart = y;
            y = SectionTitle(pg, y, "Itens exibidos");
            _mVisible.Options = new[] { "10", "20" };
            _mVisible.Selected = QuickMenu.VisibleOf(s) >= 20 ? 1 : 0;
            _mVisible.AccessibleName = I18n.T("Itens visíveis na tela inicial");
            Action syncQuickHero = () => heroQuick.Set(I18n.F("{0} visíveis · até {1} itens", _mVisible.Selected == 1 ? 20 : 10, (int)_mItems.Value), heroQuick.DescText, heroQuick.BadgeText);
            _mVisible.Changed += i => syncQuickHero();
            _mItems.Minimum = 1; _mItems.Maximum = 50; _mItems.Value = QuickMenu.ItemsOf(s);
            _mItems.ValueChanged += (o, e) => syncQuickHero();
            StyleNum(_mItems);
            y = ItemsCard(pg, y);
            var preview = SettingsCard(pg, y, Theme.S(168));
            CardLabel(preview, "Prévia do menu rápido", 10);
            preview.Paint += (sender, e) =>
            {
                var g = e.Graphics;
                int w = Math.Min(Theme.S(390), preview.Width - Theme.S(28));
                if (w < Theme.S(90)) return;
                int x = (preview.Width - w) / 2;
                string[] labels = { "Modelos", "Emojis", "Símbolos" };
                string[] icons = { Theme.GFolder, "\uE899", "\uE8D2" };
                Theme.Smooth(g);
                Theme.FillAndDrawRound(g, Theme.Bg, Theme.Border, new Rectangle(x, Theme.S(39), w, Theme.S(115)), Theme.Sf(10));
                for (int i = 0; i < labels.Length; i++)
                {
                    var row = new Rectangle(x + Theme.S(8), Theme.S(46 + i * 34), w - Theme.S(16), Theme.S(32));
                    if (i == 0) Theme.FillRound(g, Theme.Selected, row, Theme.Sf(6));
                    Theme.Glyph(g, icons[i], new Rectangle(row.X + Theme.S(4), row.Y, Theme.S(30), row.Height),
                        i == 0 ? Theme.AccentText : Theme.SubText);
                    Theme.Text1(g, I18n.T(labels[i]), Theme.Ui, Theme.Text,
                        new Rectangle(row.X + Theme.S(42), row.Y, row.Width - Theme.S(75), row.Height));
                    Theme.Glyph(g, "\uE76C", new Rectangle(row.Right - Theme.S(24), row.Y, Theme.S(18), row.Height), Theme.SubText);
                }
            };
            SettingsColumns(pg, columnsStart, itemsStart, y);

            // tamanho do menu: ajustado pela alça no canto do Alt+C (os valores salvos continuam valendo)
            _mW.Minimum = 0; _mW.Maximum = 4000; _mW.Value = s.MenuWidthPx;
            _mH.Minimum = 0; _mH.Maximum = 4000; _mH.Value = s.MenuHeightPx;
            _mFont.Minimum = 0; _mFont.Maximum = 64; _mFont.Value = s.MenuFontPx;
        }
    }
}
