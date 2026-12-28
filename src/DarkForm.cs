using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Base para janelas que seguem o tema (barra de título clara/escura).</summary>
    internal class DarkForm : Form
    {
        public DarkForm()
        {
            Font = Theme.Ui;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            try { if (App.AppIcon != null) Icon = App.AppIcon; } catch { }
            Theme.Changed += OnTheme;
            Load += (s, e) => Theme.Restyle(this);
        }

        void OnTheme() { if (!IsDisposed && IsHandleCreated) Theme.Restyle(this); }

        protected override void Dispose(bool disposing) { Theme.Changed -= OnTheme; base.Dispose(disposing); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.ApplyFrame(Handle, Theme.IsDark, false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) // WM_DPICHANGED: foi para outro monitor
            {
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                var rc = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Theme.SetScale(dpi / 96f);
                var suggested = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
                OnDpiChanged(suggested);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Reaplica fonte, tema e limites sugeridos pelo Windows ao mudar para outro monitor.</summary>
        protected virtual void OnDpiChanged(Rectangle suggested)
        {
            Font = Theme.Ui;
            if (WindowState == FormWindowState.Normal)
            {
                var target = Screen.FromRectangle(suggested).WorkingArea;
                int w = Math.Min(suggested.Width, target.Width);
                int h = Math.Min(suggested.Height, target.Height);
                int x = Math.Max(target.Left, Math.Min(suggested.Left, target.Right - w));
                int y = Math.Max(target.Top, Math.Min(suggested.Top, target.Bottom - h));
                Bounds = new Rectangle(x, y, w, h);
            }
            Theme.Restyle(this);
            PerformLayout();
            Invalidate(true);
        }

        protected static Label MakeLabel(string text, Font f, string role = null)
        {
            return new Label { Text = text, Font = f, AutoSize = false, Tag = role, UseMnemonic = false };
        }

        protected static TextBox MakeText(bool multiline)
        {
            var box = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Ui,
                Multiline = multiline,
                AcceptsReturn = multiline,
                AcceptsTab = multiline,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                WordWrap = true
            };
            if (multiline) box.MaxLength = 0; // sem o limite padrão de 32.767 caracteres
            return box;
        }
    }

    internal class DarkDialog : DarkForm
    {
        public static bool Confirm(IWin32Window owner, string text, bool infoOnly = false)
        {
            using (var d = new DarkDialog(text, infoOnly)) return d.ShowDialog(owner) == DialogResult.OK;
        }

        public static string Prompt(IWin32Window owner, string title, string label, string value, bool password = false)
        {
            using (var d = new DarkForm())
            {
                d.Text = title;
                d.ClientSize = new Size(Theme.S(400), Theme.S(150));
                var l = MakeLabel(label, Theme.Small, "sub");
                l.SetBounds(Theme.S(20), Theme.S(16), Theme.S(360), Theme.S(20));
                var t = MakeText(false);
                t.UseSystemPasswordChar = password;
                t.Text = value ?? "";
                t.SetBounds(Theme.S(20), Theme.S(40), Theme.S(360), t.PreferredHeight);
                var ok = new DarkButton { Text = "OK", Primary = true };
                var cancel = new DarkButton { Text = I18n.T("Cancelar") };
                ok.SetBounds(Theme.S(280), Theme.S(98), Theme.S(100), Theme.S(34));
                cancel.SetBounds(Theme.S(170), Theme.S(98), Theme.S(100), Theme.S(34));
                ok.Click += (s, e) => { d.DialogResult = DialogResult.OK; d.Close(); };
                cancel.Click += (s, e) => { d.DialogResult = DialogResult.Cancel; d.Close(); };
                d.Controls.AddRange(new Control[] { l, t, ok, cancel });
                d.AcceptButton = null;
                d.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; d.DialogResult = DialogResult.OK; d.Close(); }
                    if (e.KeyCode == Keys.Escape) { d.DialogResult = DialogResult.Cancel; d.Close(); }
                };
                d.Shown += (s, e) => { t.Focus(); t.SelectAll(); };
                return d.ShowDialog(owner) == DialogResult.OK ? t.Text.Trim() : null;
            }
        }

        public static string EditText(IWin32Window owner, string title, string value)
        {
            using (var d = new DarkForm())
            {
                d.Text = title;
                d.FormBorderStyle = FormBorderStyle.Sizable;
                d.ClientSize = new Size(Theme.S(560), Theme.S(420));
                var t = MakeText(true);
                t.Text = value;
                var ok = new DarkButton { Text = I18n.T("Salvar"), Primary = true };
                var cancel = new DarkButton { Text = I18n.T("Cancelar") };
                d.Controls.AddRange(new Control[] { t, ok, cancel });
                Action lay = () =>
                {
                    int m = Theme.S(16), bottom = d.ClientSize.Height - m - Theme.S(34);
                    t.SetBounds(m, m, d.ClientSize.Width - m * 2, bottom - m * 2);
                    ok.SetBounds(d.ClientSize.Width - m - Theme.S(100), bottom, Theme.S(100), Theme.S(34));
                    cancel.SetBounds(ok.Left - Theme.S(110), bottom, Theme.S(100), Theme.S(34));
                };
                d.Resize += (s, e) => lay();
                lay();
                ok.Click += (s, e) => { d.DialogResult = DialogResult.OK; d.Close(); };
                cancel.Click += (s, e) => { d.DialogResult = DialogResult.Cancel; d.Close(); };
                d.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Escape) { d.DialogResult = DialogResult.Cancel; d.Close(); }
                    if (e.KeyCode == Keys.Enter && e.Control) { e.SuppressKeyPress = true; d.DialogResult = DialogResult.OK; d.Close(); }
                };
                return d.ShowDialog(owner) == DialogResult.OK ? t.Text : null;
            }
        }

        DarkDialog(string text, bool infoOnly)
        {
            Text = "Clipora";
            ClientSize = new Size(Theme.S(400), Theme.S(156));
            var lbl = MakeLabel(text, Theme.Ui);
            lbl.SetBounds(Theme.S(22), Theme.S(22), Theme.S(356), Theme.S(66));
            var ok = new DarkButton { Text = infoOnly ? "OK" : I18n.T("Confirmar"), Primary = true };
            ok.SetBounds(Theme.S(280), Theme.S(104), Theme.S(100), Theme.S(34));
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.AddRange(new Control[] { lbl, ok });
            if (!infoOnly)
            {
                var cancel = new DarkButton { Text = I18n.T("Cancelar") };
                cancel.SetBounds(Theme.S(170), Theme.S(104), Theme.S(100), Theme.S(34));
                cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
                Controls.Add(cancel);
            }
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
        }
    }
}
