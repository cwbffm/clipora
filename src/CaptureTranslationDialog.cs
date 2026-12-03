using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Janela de tradução da captura. Segue o visual do Clipora: cartões de vidro do tema
    /// (RoundedSettingPanel) e rolagem desenhada com a cor do tema (ThemedScrollHost).
    /// </summary>
    internal sealed class CaptureTranslationDialog : DarkForm
    {
        readonly TextBox _original = MakeReader();
        readonly TextBox _translated = MakeReader();
        readonly ThemedScrollHost _originalScroll = new ThemedScrollHost();
        readonly ThemedScrollHost _translatedScroll = new ThemedScrollHost();
        readonly ThemeChoice _source = new ThemeChoice();
        readonly ThemeChoice _target = new ThemeChoice();
        readonly Label _status = MakeLabel("", Theme.Small, "sub");
        readonly DarkButton _copy = new DarkButton { Text = I18n.T("Copiar"), Glyph = "\uE8C8", Primary = true, Enabled = false };
        readonly string _detected;
        readonly string[] _languages = TranslateEngine.Languages;

        internal CaptureTranslationDialog(string text, Point nearSelection)
        {
            Text = I18n.T("Traduzir");
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.Sizable;
            var area = Screen.FromPoint(nearSelection).WorkingArea;
            ClientSize = new Size(Math.Min(Theme.S(730), area.Width - Theme.S(36)),
                Math.Min(Theme.S(416), area.Height - Theme.S(60)));
            MinimumSize = new Size(Math.Min(Width, Theme.S(450)), Math.Min(Height, Theme.S(320)));
            Location = new Point(
                Math.Max(area.Left, Math.Min(nearSelection.X + Theme.S(12), area.Right - Width)),
                Math.Max(area.Top, Math.Min(nearSelection.Y + Theme.S(12), area.Bottom - Height)));

            var srcLabel = MakeLabel(I18n.T("Idioma de origem"), Theme.Small, "sub");
            var dstLabel = MakeLabel(I18n.T("Traduzir para"), Theme.Small, "sub");
            var arrow = MakeLabel("→", Theme.Ui, "sub");
            arrow.TextAlign = ContentAlignment.MiddleCenter;
            var close = new DarkButton { Text = I18n.T("Fechar") };
            close.Click += (s, e) => Close();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };

            _detected = TranslateEngine.DetectLanguage(text);
            _source.AccessibleName = srcLabel.Text;
            _target.AccessibleName = dstLabel.Text;
            _target.Options = _languages.Select(LanguageName).ToArray();
            string auto = I18n.T("Automático");
            if (_detected != null) auto += " · " + LanguageName(_detected);
            _source.Options = new[] { auto }.Concat(_target.Options).ToArray();
            _source.SelectedIndex = 0;
            _target.SelectedIndex = 0;
            _original.AccessibleName = I18n.T("Texto original");
            _translated.AccessibleName = I18n.T("Tradução");
            _original.Text = text;

            var sourceCard = MakeCard(I18n.T("Texto original"), _original, _originalScroll);
            var targetCard = MakeCard(I18n.T("Tradução"), _translated, _translatedScroll);
            Controls.AddRange(new Control[] { srcLabel, dstLabel, _source, arrow, _target, sourceCard, targetCard, _status, _copy, close });
            Action layout = () =>
            {
                int m = Theme.S(16), gap = Theme.S(12);
                int width = ClientSize.Width - m * 2;
                int half = (width - gap) / 2;
                int directionWidth = Math.Min(Theme.S(230), (width - Theme.S(36)) / 2);
                int directionsY = Theme.S(35), cardsY = Theme.S(85);
                int buttonsY = ClientSize.Height - Theme.S(50);
                int statusY = buttonsY - Theme.S(31);
                srcLabel.SetBounds(m, m, directionWidth, Theme.S(18));
                _source.SetBounds(m, directionsY, directionWidth, Theme.S(36));
                arrow.SetBounds(_source.Right, directionsY, Theme.S(36), _source.Height);
                dstLabel.SetBounds(arrow.Right, m, directionWidth, Theme.S(18));
                _target.SetBounds(arrow.Right, directionsY, directionWidth, _source.Height);
                sourceCard.SetBounds(m, cardsY, half, statusY - cardsY - Theme.S(5));
                targetCard.SetBounds(sourceCard.Right + gap, cardsY, width - half - gap, sourceCard.Height);
                _status.SetBounds(m, statusY, width, Theme.S(27));
                close.SetBounds(ClientSize.Width - m - Theme.S(100), buttonsY, Theme.S(100), Theme.S(34));
                _copy.SetBounds(close.Left - Theme.S(132), buttonsY, Theme.S(120), close.Height);
            };
            Resize += (s, e) => layout();
            layout();

            _copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(_translated.Text); }
                catch (ExternalException ex) { Toast.Show(Text, ex.Message); }
            };
            Shown += async (s, e) => await RefreshTranslation();
            _source.SelectedIndexChanged += async (s, e) => await RefreshTranslation();
            _target.SelectedIndexChanged += async (s, e) => await RefreshTranslation();
        }

        static string LanguageName(string lang)
        {
            switch (lang)
            {
                case "pt": return I18n.T("Português (Brasil)");
                case "en": return I18n.T("Inglês");
                case "es": return I18n.T("Espanhol");
                default: return I18n.T("Francês");
            }
        }

        static TextBox MakeReader()
        {
            var box = MakeText(true);
            box.BorderStyle = BorderStyle.None;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.None;
            box.BackColor = Theme.DesktopCard;
            box.ForeColor = Theme.Text;
            return box;
        }

        /// <summary>Cartão do tema com título e leitura rolável (mesmo padrão do ChangelogDialog).</summary>
        static Control MakeCard(string title, TextBox reader, ThemedScrollHost scroll)
        {
            var card = new SettingsForm.RoundedSettingPanel(false, true);
            var heading = MakeLabel(title, Theme.UiBold, "desktopCard");
            scroll.Tag = "desktopCard";
            scroll.Body.Tag = "desktopCard";
            scroll.Body.Controls.Add(reader);
            card.Controls.Add(heading);
            card.Controls.Add(scroll);

            Action sizeText = () =>
            {
                int width = scroll.Body.ClientSize.Width;
                if (width < Theme.S(20) || reader.IsDisposed) return;
                int height = TextRenderer.MeasureText(reader.Text, Theme.Ui, new Size(width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Theme.S(10);
                reader.SetBounds(0, 0, width, Math.Min(200000, Math.Max(1, height)));
                scroll.SyncContent();
            };
            reader.TextChanged += (s, e) => sizeText();
            scroll.SizeChanged += (s, e) => sizeText();
            card.Resize += (s, e) =>
            {
                int m = Theme.S(16), top = Theme.S(44);
                heading.SetBounds(m, Theme.S(14), Math.Max(1, card.Width - 2 * m), Theme.S(24));
                scroll.SetBounds(m, top, Math.Max(1, card.Width - 2 * m), Math.Max(1, card.Height - top - m));
            };
            sizeText();
            return card;
        }

        async System.Threading.Tasks.Task RefreshTranslation()
        {
            _copy.Enabled = false;
            _translated.Clear();
            string from = _source.SelectedIndex == 0 ? _detected : _languages[_source.SelectedIndex - 1];
            if (from == null)
            {
                _status.Text = I18n.T("Escolha o idioma de origem.");
                return;
            }
            string to = _languages[_target.SelectedIndex];
            if (from == to)
            {
                _translated.Text = _original.Text;
                _copy.Enabled = true;
                _status.Text = I18n.T("O texto já está no idioma de destino.");
                return;
            }
            _source.Enabled = _target.Enabled = false;
            _status.Text = I18n.T("Traduzindo…");
            try
            {
                string result = await TranslateEngine.TranslateAsync(CaptureLanguageDetector.ReflowOcr(_original.Text), from, to);
                if (IsDisposed) return;
                _translated.Text = result;
                _translatedScroll.SetScroll(0);
                _copy.Enabled = !string.IsNullOrWhiteSpace(result);
                _status.Text = "";
            }
            catch (Exception)
            {
                if (!IsDisposed) _status.Text = I18n.T("Tradução indisponível. Verifique o WebView2 e os modelos instalados.");
            }
            finally
            {
                if (!IsDisposed) _source.Enabled = _target.Enabled = true;
            }
        }
    }
}
