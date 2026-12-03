using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    internal sealed class CaptureTranslationDialog : DarkForm
    {
        readonly TextBox _original = MakeText(true);
        readonly TextBox _translated = MakeText(true);
        readonly ComboBox _direction = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Label _status = MakeLabel("", Theme.Small, "sub");
        readonly DarkButton _copy = new DarkButton { Text = I18n.T("Copiar"), Primary = true, Enabled = false };
        int _request;

        internal CaptureTranslationDialog(string text, Point nearSelection)
        {
            Text = I18n.T("Traduzir");
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.Sizable;
            var area = Screen.FromPoint(nearSelection).WorkingArea;
            ClientSize = new Size(Math.Min(Theme.S(690), area.Width - Theme.S(36)),
                Math.Min(Theme.S(375), area.Height - Theme.S(60)));
            MinimumSize = new Size(Math.Min(Width, Theme.S(420)), Math.Min(Height, Theme.S(300)));
            Location = new Point(
                Math.Max(area.Left, Math.Min(nearSelection.X + Theme.S(12), area.Right - Width)),
                Math.Max(area.Top, Math.Min(nearSelection.Y + Theme.S(12), area.Bottom - Height)));

            var source = MakeLabel(I18n.T("Texto original"), Theme.Ui);
            var target = MakeLabel(I18n.T("Tradução"), Theme.Ui);
            var close = new DarkButton { Text = I18n.T("Fechar") };
            close.Click += (s, e) => Close();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            _direction.AccessibleName = I18n.T("Idiomas da tradução");
            _direction.Items.AddRange(new object[] { "EN → PT-BR", "PT-BR → EN" });
            _direction.SelectedIndex = TranslateEngine.DetectLanguage(text) == "pt" ? 1 : 0;
            _original.ReadOnly = _translated.ReadOnly = true;
            _original.AccessibleName = source.Text;
            _translated.AccessibleName = target.Text;
            _original.Text = text;
            Controls.AddRange(new Control[] { _direction, _status, source, target, _original, _translated, _copy, close });
            Action layout = () =>
            {
                int margin = Theme.S(16), gap = Theme.S(12), top = Theme.S(74);
                int half = (ClientSize.Width - 2 * margin - gap) / 2, right = margin + half + gap;
                int buttonsY = ClientSize.Height - Theme.S(48);
                _direction.SetBounds(margin, margin, Theme.S(130), Theme.S(30));
                _status.SetBounds(_direction.Right + gap, margin, Width - _direction.Right - 3 * margin, Theme.S(38));
                source.SetBounds(margin, top - Theme.S(22), half, Theme.S(22));
                target.SetBounds(right, top - Theme.S(22), half, Theme.S(22));
                _original.SetBounds(margin, top, half, buttonsY - top - gap);
                _translated.SetBounds(right, top, half, buttonsY - top - gap);
                close.SetBounds(ClientSize.Width - margin - Theme.S(100), buttonsY, Theme.S(100), Theme.S(32));
                _copy.SetBounds(close.Left - Theme.S(110), buttonsY, Theme.S(100), Theme.S(32));
            };
            Resize += (s, e) => layout();
            layout();
            _copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(_translated.Text); }
                catch (ExternalException ex) { Toast.Show(Text, ex.Message); }
            };
            Shown += async (s, e) => await RefreshTranslation();
            _direction.SelectedIndexChanged += async (s, e) => await RefreshTranslation();
        }

        async System.Threading.Tasks.Task RefreshTranslation()
        {
            int request = ++_request;
            _direction.Enabled = false;
            _copy.Enabled = false;
            _translated.Clear();
            _status.Text = I18n.T("Traduzindo…");
            try
            {
                bool toEnglish = _direction.SelectedIndex == 1;
                var translated = await TranslateEngine.TranslateAsync(_original.Text, toEnglish ? "pt" : "en", toEnglish ? "en" : "pt");
                if (IsDisposed || request != _request) return;
                _translated.Text = translated;
                _copy.Enabled = !string.IsNullOrWhiteSpace(translated);
                _status.Text = "";
            }
            catch (Exception)
            {
                if (!IsDisposed && request == _request) _status.Text = I18n.T("Tradução indisponível. Verifique o WebView2 e os modelos instalados.");
            }
            finally
            {
                if (!IsDisposed && request == _request) _direction.Enabled = true;
            }
        }
    }
}
