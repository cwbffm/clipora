using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Editor rápido de item do histórico (F2 / Ctrl+E / Alt+C): permite editar antes de colar, com contador e Ctrl+Enter.</summary>
    internal class ClipEditorDialog : DarkForm
    {
        public string EditedText { get { return _box.Text; } }
        public bool PasteAfter { get; private set; }
        readonly TextBox _box;
        readonly Label _stats;

        public ClipEditorDialog(string initialText)
        {
            Text = I18n.T("Editar item do histórico");
            ClientSize = new Size(Theme.S(580), Theme.S(380));
            MinimumSize = new Size(Theme.S(420), Theme.S(260));
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;

            _box = MakeText(true);
            _box.Text = initialText ?? "";
            _box.AcceptsTab = true;
            _box.SetBounds(Theme.S(18), Theme.S(16), ClientSize.Width - Theme.S(36), ClientSize.Height - Theme.S(86));
            _box.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_box);

            _stats = MakeLabel("", Theme.Small, "sub");
            _stats.SetBounds(Theme.S(18), ClientSize.Height - Theme.S(52), Theme.S(220), Theme.S(22));
            _stats.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(_stats);

            Action updateStats = () =>
            {
                string t = _box.Text ?? "";
                int lines = 1;
                for (int i = 0; i < t.Length; i++) if (t[i] == '\n') lines++;
                _stats.Text = I18n.F("{0} caracteres · {1} linhas", t.Length, lines);
            };
            _box.TextChanged += (s, e) => updateStats();
            updateStats();

            var btnPaste = new DarkButton { Text = I18n.T("Salvar e colar"), Primary = true };
            var btnSave = new DarkButton { Text = I18n.T("Salvar") };
            var btnCancel = new DarkButton { Text = I18n.T("Cancelar") };
            btnPaste.SetBounds(ClientSize.Width - Theme.S(18) - Theme.S(136), ClientSize.Height - Theme.S(54), Theme.S(136), Theme.S(36));
            btnSave.SetBounds(btnPaste.Left - Theme.S(102), btnPaste.Top, Theme.S(94), Theme.S(36));
            btnCancel.SetBounds(btnSave.Left - Theme.S(104), btnPaste.Top, Theme.S(96), Theme.S(36));
            btnPaste.Anchor = btnSave.Anchor = btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnPaste.Click += (s, e) => { PasteAfter = true; DialogResult = DialogResult.OK; Close(); };
            btnSave.Click += (s, e) => { PasteAfter = false; DialogResult = DialogResult.OK; Close(); };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.AddRange(new Control[] { btnPaste, btnSave, btnCancel });

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; PasteAfter = true; DialogResult = DialogResult.OK; Close(); }
            };
            Shown += (s, e) => { _box.Focus(); _box.SelectionStart = _box.TextLength; _box.SelectionLength = 0; };
        }
    }
}
