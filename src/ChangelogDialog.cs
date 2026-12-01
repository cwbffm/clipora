using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Visualizador offline das Notas da versão (Changelog) no tema ativo do Clipora.</summary>
    internal class ChangelogDialog : DarkForm
    {
        internal sealed class Entry
        {
            public string Version, Body;
            public override string ToString() { return "v" + Version; }
        }

        static Dictionary<string, string> ReadLocalizedNotes()
        {
            var notes = new Dictionary<string, string>(StringComparer.Ordinal);
            // pt-BR e pt-PT compartilham a coluna em português; as demais seguem a ordem de I18n.Codes.
            int column = Math.Max(1, I18n.IndexOf(I18n.ActiveLang) - 1);

            using (var resource = typeof(ChangelogDialog).Assembly.GetManifestResourceStream("release_notes.tsv.gz"))
            {
                if (resource == null) return notes;
                using (var compressed = new System.IO.Compression.GZipStream(resource, System.IO.Compression.CompressionMode.Decompress))
                using (var reader = new System.IO.StreamReader(compressed, System.Text.Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var fields = line.Split('\t');
                        if (column < fields.Length && fields[column].Length > 0)
                            notes[fields[0]] = fields[column].Replace("\u001e", Environment.NewLine);
                    }
                }
            }
            return notes;
        }

        internal static List<Entry> Entries()
        {
            var localized = ReadLocalizedNotes();
            return System.Text.RegularExpressions.Regex.Matches(LoadChangelogText(),
                @"(?ms)^Versão ([\d.]+)[ \t]*\r?\n-+[ \t]*\r?\n(.*?)(?=^Versão [\d.]+|\z)")
                .Cast<System.Text.RegularExpressions.Match>()
                .Select(match =>
                {
                    string version = match.Groups[1].Value, body;
                    return new Entry { Version = version, Body = localized.TryGetValue(version, out body) ? body : match.Groups[2].Value.Trim() };
                }).ToList();
        }

        public ChangelogDialog()
        {
            Text = I18n.T("Histórico de versões");
            ClientSize = new Size(Theme.S(720), Theme.S(480));
            MinimumSize = new Size(Theme.S(350), Theme.S(360));
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;

            var entries = Entries();
            var search = new SearchBox { Placeholder = I18n.T("Buscar por versão…") };
            search.Box.AccessibleName = search.Placeholder;
            var versions = new ItemList
            {
                ItemHeight = Theme.S(34), ExtraRowGap = 2, Tag = "desktopCard",
                AccessibleName = I18n.T("Versões"), AccessibleRole = AccessibleRole.List, TabStop = true
            };
            versions.DrawItem = (g, value, bounds, selected, hovered, index) =>
            {
                Theme.DrawNavigationSelection(g, bounds, selected, hovered);
                bounds.Inflate(-Theme.S(12), 0);
                Theme.Text1(g, value.ToString(), selected ? Theme.UiBold : Theme.Ui,
                    selected ? Theme.AccentText : hovered ? Theme.Text : Theme.SubText, bounds);
            };
            versions.KeyDown += (sender, e) =>
            {
                switch (e.KeyCode)
                {
                    case Keys.Up: versions.Step(-1); break;
                    case Keys.Down: versions.Step(1); break;
                    case Keys.PageUp: versions.PageMove(-1); break;
                    case Keys.PageDown: versions.PageMove(1); break;
                    case Keys.Home: versions.SelectedIndex = 0; break;
                    case Keys.End: versions.SelectedIndex = versions.Items.Count - 1; break;
                    default: return;
                }
                e.SuppressKeyPress = true;
            };
            var listCard = new SettingsForm.RoundedSettingPanel(false, true);
            listCard.Controls.Add(versions);
            var readCard = new SettingsForm.RoundedSettingPanel(false, true);
            var heading = MakeLabel("", Theme.UiBold, "desktopCard");
            var scroll = new ThemedScrollHost { Tag = "desktopCard" };
            scroll.Body.Tag = "desktopCard";
            var reader = MakeText(true);
            reader.BorderStyle = BorderStyle.None;
            reader.ReadOnly = true;
            reader.ScrollBars = ScrollBars.None;
            reader.Tag = "desktopCardSub";
            reader.AccessibleName = I18n.T("Notas da versão");
            scroll.Body.Controls.Add(reader);
            readCard.Controls.AddRange(new Control[] { heading, scroll });
            var close = new DarkButton { Text = I18n.T("Fechar"), Primary = true };
            close.Click += (sender, e) => Close();
            KeyDown += (sender, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
            Controls.AddRange(new Control[] { search, listCard, readCard, close });

            Action sizeText = () =>
            {
                int width = Math.Max(1, scroll.Body.ClientSize.Width - Theme.S(20));
                int height = TextRenderer.MeasureText(reader.Text, Theme.Ui, new Size(width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Theme.S(16);
                reader.SetBounds(0, Theme.S(4), width, height);
                scroll.SyncContent();
            };
            scroll.SizeChanged += (sender, e) => sizeText();
            versions.SelectionChanged += () =>
            {
                var entry = versions.SelectedItem as Entry;
                heading.Text = entry == null ? I18n.T("Notas da versão") : entry.ToString();
                reader.Text = entry == null ? I18n.T("Nenhuma versão encontrada.") : entry.Body;
                reader.Select(0, 0);
                sizeText();
                scroll.SetScroll(0);
            };
            Action filter = () =>
            {
                var current = versions.SelectedItem as Entry;
                string query = search.Box.Text.Trim().TrimStart('v', 'V');
                var matches = entries.Where(entry => entry.Version.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                versions.SetItems(matches.Cast<object>().ToList());
                int selection = matches.IndexOf(current);
                if (selection < 0) selection = matches.FindIndex(entry => entry.Version == Updater.CurrentVersionText);
                if (selection > 0) versions.SelectedIndex = selection;
            };
            search.Box.TextChanged += (sender, e) => filter();
            Action place = () =>
            {
                int pad = Theme.S(16), gap = Theme.S(12), width = Math.Max(1, ClientSize.Width - pad * 2);
                close.SetBounds(ClientSize.Width - pad - Theme.S(106), ClientSize.Height - pad - Theme.S(34), Theme.S(106), Theme.S(34));
                int bottom = close.Top - gap;
                bool stacked = ClientSize.Width < Theme.S(560);
                int listWidth = stacked ? width : Theme.S(184);
                search.SetBounds(pad, pad, listWidth, Theme.S(SearchBox.PanelHeight));
                int listTop = search.Bottom + gap;
                int listHeight = stacked ? Math.Min(Theme.S(112), Math.Max(Theme.S(44), (bottom - listTop) / 3)) : bottom - listTop;
                listCard.SetBounds(pad, listTop, listWidth, Math.Max(1, listHeight));
                versions.SetBounds(Theme.S(4), Theme.S(4), Math.Max(1, listCard.Width - Theme.S(8)), Math.Max(1, listCard.Height - Theme.S(8)));
                int readerX = stacked ? pad : listCard.Right + gap;
                int readerY = stacked ? listCard.Bottom + gap : pad;
                readCard.SetBounds(readerX, readerY, Math.Max(1, ClientSize.Width - pad - readerX), Math.Max(1, bottom - readerY));
                heading.SetBounds(pad, Theme.S(10), Math.Max(1, readCard.Width - pad * 2), Theme.S(24));
                scroll.SetBounds(pad, Theme.S(40), Math.Max(1, readCard.Width - pad - Theme.S(6)), Math.Max(1, readCard.Height - Theme.S(50)));
                sizeText();
            };
            ClientSizeChanged += (sender, e) => place();
            place();
            filter();
            Shown += (sender, e) => search.Box.Focus();
        }

        internal static string LoadChangelogText()
        {
            try
            {
                using (var s = typeof(ChangelogDialog).Assembly.GetManifestResourceStream("CHANGELOG.txt"))
                if (s != null)
                    using (var r = new System.IO.StreamReader(s, System.Text.Encoding.UTF8))
                        return r.ReadToEnd();
            }
            catch { }
            return "Clipora " + Updater.CurrentVersionText;
        }
    }
}
