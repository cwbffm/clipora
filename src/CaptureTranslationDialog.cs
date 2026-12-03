using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    internal sealed class CaptureTranslationDialog : DarkForm
    {
        readonly RichTextBox _original = MakeReader();
        readonly RichTextBox _translated = MakeReader();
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
            var originalLabel = MakeLabel(I18n.T("Texto original"), Theme.Ui);
            var resultLabel = MakeLabel(I18n.T("Tradução"), Theme.Ui);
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
            _original.AccessibleName = originalLabel.Text;
            _translated.AccessibleName = resultLabel.Text;
            _original.Text = text;

            var sourceCard = MakeCard(originalLabel, _original);
            var targetCard = MakeCard(resultLabel, _translated);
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

        static RichTextBox MakeReader()
        {
            return new RichTextBox { BorderStyle = BorderStyle.None, ReadOnly = true, DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Vertical, Font = Theme.Ui, BackColor = Theme.Surface, ForeColor = Theme.Text };
        }

        static PaintedControl MakeCard(Label heading, RichTextBox reader)
        {
            var card = new PaintedControl { BackColor = Theme.Surface };
            heading.BackColor = Theme.Surface;
            card.Paint += (s, e) =>
            {
                e.Graphics.Clear(Theme.Bg);
                Theme.Smooth(e.Graphics);
                Theme.FillAndDrawRound(e.Graphics, Theme.Surface, Theme.Border,
                    new RectangleF(0.5f, 0.5f, card.Width - 1, card.Height - 1), Theme.Sf(12));
            };
            card.Controls.Add(heading);
            card.Controls.Add(reader);
            card.Resize += (s, e) =>
            {
                int m = Theme.S(13), top = Theme.S(40);
                heading.SetBounds(m, Theme.S(9), card.Width - 2 * m, Theme.S(25));
                reader.SetBounds(m, top, card.Width - 2 * m, card.Height - top - m);
            };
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
