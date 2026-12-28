using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Escolher uma pasta de destino (com opção de criar nova).</summary>
    internal class FolderPicker : DarkForm
    {
        readonly ItemList _list = new ItemList();
        readonly Store _store;
        readonly string _exclude;
        public string Result;

        public static string Pick(IWin32Window owner, Store store, string title, string current, string excludeFolder = null)
        {
            using (var f = new FolderPicker(store, title, current, excludeFolder))
                return f.ShowDialog(owner) == DialogResult.OK ? f.Result : null;
        }

        FolderPicker(Store store, string title, string current, string exclude)
        {
            _store = store; _exclude = exclude;
            Text = title;
            ClientSize = new Size(Theme.S(420), Theme.S(480));
            int m = Theme.S(16);
            var hint = MakeLabel(I18n.T("Escolha a pasta de destino:"), Theme.Small, "sub");
            hint.SetBounds(m, Theme.S(12), Theme.S(380), Theme.S(20));
            _list.ItemHeight = Theme.S(38);
            _list.SetBounds(m - Theme.S(8), Theme.S(36), ClientSize.Width - m * 2 + Theme.S(16), ClientSize.Height - Theme.S(36) - Theme.S(66));
            _list.DrawItem = DrawFolder;
            _list.Activated += i => Accept();
            var ok = new DarkButton { Text = I18n.T("Mover"), Primary = true };
            var cancel = new DarkButton { Text = I18n.T("Cancelar") };
            var nova = new DarkButton { Text = I18n.T("+ Nova pasta") };
            int by = ClientSize.Height - Theme.S(50);
            ok.SetBounds(ClientSize.Width - m - Theme.S(100), by, Theme.S(100), Theme.S(34));
            cancel.SetBounds(ok.Left - Theme.S(108), by, Theme.S(100), Theme.S(34));
            nova.SetBounds(m, by, Theme.S(130), Theme.S(34));
            ok.Click += (o, e) => Accept();
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            nova.Click += (o, e) =>
            {
                var sel = _list.SelectedItem as string ?? "";
                string name = DarkDialog.Prompt(this, I18n.T("Nova pasta"), sel.Length > 0 ? I18n.F("Nome da pasta (dentro de “{0}”)", sel.Replace("/", " › ")) : I18n.T("Nome da pasta"), "");
                if (string.IsNullOrWhiteSpace(name)) return;
                string path = Store.CleanPath(sel.Length > 0 ? sel + "/" + name.Replace("/", "-") : name.Replace("/", "-"));
                _store.EnsureFolder(path);
                Fill(path);
            };
            Controls.AddRange(new Control[] { hint, _list, ok, cancel, nova });
            KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Accept(); }
                else if (e.KeyCode == Keys.Up) _list.Step(-1);
                else if (e.KeyCode == Keys.Down) _list.Step(1);
            };
            Fill(current ?? "");
        }

        void Fill(string select)
        {
            var items = new List<object> { "" };
            items.AddRange(_store.Folders.Where(f => _exclude == null || !Store.IsInside(f, _exclude)).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).Cast<object>());
            _list.SetItems(items);
            int i = items.IndexOf(select);
            if (i >= 0) _list.SelectedIndex = i;
        }

        void Accept()
        {
            if (_list.SelectedItem == null) return;
            Result = (string)_list.SelectedItem;
            DialogResult = DialogResult.OK;
            Close();
        }

        void DrawFolder(Graphics g, object o, Rectangle r, bool sel, bool hover, int index)
        {
            var path = (string)o;
            if (sel || hover) Theme.FillRound(g, sel ? Theme.Selected : Theme.Hover, r, Theme.Sf(8));
            int depth = path.Length == 0 ? 0 : path.Count(c => c == '/') + 1;
            int x = r.X + Theme.S(10) + depth * Theme.S(18);
            Theme.Glyph(g, path.Length == 0 ? Theme.GHome : Theme.GFolder, new Rectangle(x, r.Y, Theme.S(22), r.Height), path.Length == 0 ? Theme.AccentText : Theme.Pin);
            int n = path.Length == 0 ? _store.Templates.Count(t => (t.Folder ?? "") == "") : _store.Templates.Count(t => t.Folder == path);
            Theme.Text1(g, path.Length == 0 ? I18n.T("Modelos (raiz)") : Store.LeafName(path), sel ? Theme.UiBold : Theme.Ui, Theme.Text, new Rectangle(x + Theme.S(28), r.Y, r.Right - x - Theme.S(70), r.Height));
            Theme.Text1(g, n.ToString(), Theme.Small, Theme.Faint, new Rectangle(r.Right - Theme.S(40), r.Y, Theme.S(30), r.Height), TextFormatFlags.Right);
        }
    }

    internal class TemplateEditor : DarkForm
    {
        readonly TextBox _name = MakeText(false);
        readonly TextBox _text = MakeText(true);
        readonly ThemeChoice _folder = new ThemeChoice(true);
        readonly TextBox _abbrev = MakeText(false);
        readonly HotkeyBox _hot = new HotkeyBox();
        readonly Store _store;
        readonly Template _orig;
        public string TemplateAbbrev { get { return _abbrev.Text.Trim(); } }
        public int TemplateHotMods { get { return _hot.Key == 0 ? 0 : _hot.Mods; } }
        public int TemplateHotKey { get { return _hot.Key; } }
        public string TemplateName { get { return _name.Text.Trim().Length > 0 ? _name.Text.Trim() : FirstLine(_text.Text); } }
        public string TemplateText { get { return _text.Text; } }
        public string TemplateFolder
        {
            get
            {
                var s = _folder.Text.Trim();
                if (s == RootLabel) return "";
                return Store.CleanPath(s.Replace(" › ", "/"));
            }
        }
        readonly string RootLabel = I18n.T("Modelos (raiz)");

        public TemplateEditor(Store store, Template t, string initialText, string folder)
        {
            _store = store; _orig = t;
            Text = I18n.T(t == null ? "Novo modelo" : "Editar modelo");
            ClientSize = new Size(Theme.S(600), Theme.S(560));
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(Theme.S(440), Theme.S(380));
            int m = Theme.S(20);

            var l1 = MakeLabel(I18n.T("Nome"), Theme.Small, "sub");
            var lf = MakeLabel(I18n.T("Pasta (escolha ou digite uma nova; use / para subpastas)"), Theme.Small, "sub");
            var l2 = MakeLabel(I18n.T("Texto"), Theme.Small, "sub");
            var la = MakeLabel(I18n.T("Abreviação (opcional) · digite em qualquer lugar e vira o texto"), Theme.Small, "sub");
            var lh = MakeLabel(I18n.T("Atalho próprio (opcional)"), Theme.Small, "sub");
            var clearHot = new DarkButton { Text = I18n.T("Limpar"), Font = Theme.Small };
            clearHot.Click += (o, e) => _hot.SetValue(0, 0);
            _abbrev.Text = t != null ? t.Abbrev ?? "" : "";
            if (t != null && t.HotKey != 0) _hot.SetValue(t.HotMods, t.HotKey); else _hot.SetValue(0, 0);
            Native.SetCueBannerLater(_abbrev, "ex.: ;ass  ;end  ;pix");
            var preview = MakeLabel("", Theme.Small, "sub");
            var hint = MakeLabel(I18n.T("Variáveis: {data}  {hora}  {datahora}  {diasemana}  {area}  {cursor} (posição do cursor)"), Theme.Small, "faint");
            var ok = new DarkButton { Text = I18n.T("Salvar"), Primary = true };
            var cancel = new DarkButton { Text = I18n.T("Cancelar") };

            _folder.AccessibleName = I18n.T("Pasta");
            _folder.Options = new[] { RootLabel }.Concat(store.Folders.Select(f => f.Replace("/", " › "))).ToArray();
            string cur = t != null ? t.Folder : (folder ?? "");
            _folder.Text = string.IsNullOrEmpty(cur) ? RootLabel : cur.Replace("/", " › ");

            _name.Text = t != null ? t.Name : "";
            _text.Text = t != null ? t.Text : (initialText ?? "");

            Action updatePreview = () =>
            {
                string raw = _text.Text ?? "";
                bool hasVar = raw.Contains("{data}") || raw.Contains("{hora}") || raw.Contains("{datahora}") || raw.Contains("{diasemana}") || raw.Contains("{area}") || raw.Contains("{cursor}") || raw.Contains("{|}");
                preview.Visible = hasVar;
                if (!hasVar) return;
                string sample = raw.Replace("{cursor}", "│").Replace("{|}", "│");
                sample = Store.ExpandTemplate(sample, I18n.T("(área de transferência)")).Replace("\r", "").Replace("\n", " ⏎ ");
                preview.Text = I18n.F("Prévia: {0}", sample.Length > 120 ? sample.Substring(0, 120) + "…" : sample);
            };
            _text.TextChanged += (s, e) => updatePreview();

            Controls.AddRange(new Control[] { l1, _name, lf, _folder, la, _abbrev, lh, _hot, clearHot, l2, _text, preview, hint, ok, cancel });
            Action layout = () =>
            {
                int w = ClientSize.Width - m * 2;
                l1.SetBounds(m, m - Theme.S(4), w, Theme.S(20));
                _name.SetBounds(m, l1.Bottom + Theme.S(2), w, _name.PreferredHeight);
                lf.SetBounds(m, _name.Bottom + Theme.S(12), w, Theme.S(20));
                _folder.SetBounds(m, lf.Bottom + Theme.S(2), w, Theme.S(34));
                int half = (w - Theme.S(16)) / 2;
                la.SetBounds(m, _folder.Bottom + Theme.S(12), half + Theme.S(60), Theme.S(20));
                lh.SetBounds(m + half + Theme.S(16), _folder.Bottom + Theme.S(12), half, Theme.S(20));
                _abbrev.SetBounds(m, la.Bottom + Theme.S(2), half, _abbrev.PreferredHeight);
                _hot.SetBounds(m + half + Theme.S(16), la.Bottom + Theme.S(2), half - Theme.S(76), _hot.Height);
                clearHot.SetBounds(_hot.Right + Theme.S(6), _hot.Top - 1, Theme.S(70), _hot.Height + 2);
                l2.SetBounds(m, _abbrev.Bottom + Theme.S(12), w, Theme.S(20));
                int bottom = ClientSize.Height - m - Theme.S(34);
                hint.SetBounds(m, bottom - Theme.S(26), w, Theme.S(20));
                preview.SetBounds(m, hint.Top - Theme.S(22), w, Theme.S(20));
                _text.SetBounds(m, l2.Bottom + Theme.S(2), w, preview.Top - Theme.S(6) - (l2.Bottom + Theme.S(2)));
                ok.SetBounds(ClientSize.Width - m - Theme.S(100), bottom, Theme.S(100), Theme.S(34));
                cancel.SetBounds(ok.Left - Theme.S(110), bottom, Theme.S(100), Theme.S(34));
            };
            Resize += (s, e) => layout();
            layout();
            updatePreview();

            ok.Click += (s, e) => TrySave();
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && !_hot.Focused) { DialogResult = DialogResult.Cancel; Close(); }
                if (e.KeyCode == Keys.Enter && e.Control && _text.Text.Length > 0) { e.SuppressKeyPress = true; TrySave(); }
            };
            Shown += (s, e) => { if (t == null && initialText == null) _name.Focus(); else if (t == null) _name.Focus(); else _text.Focus(); };
        }

        void TrySave()
        {
            if (_text.Text.Length == 0) { _text.Focus(); return; }
            var ab = TemplateAbbrev;
            if (ab.Length > 0)
            {
                if (ab.Length < 2 || ab.Contains(" ")) { DarkDialog.Confirm(this, I18n.T("A abreviação precisa ter pelo menos 2 caracteres e não pode ter espaços. Dica: comece com ; (ex.: ;ass)."), true); _abbrev.Focus(); return; }
                var other = _store.Templates.FirstOrDefault(x => x != _orig && string.Equals(x.Abbrev, ab, StringComparison.Ordinal));
                if (other != null) { DarkDialog.Confirm(this, I18n.F("A abreviação “{0}” já é usada pelo modelo “{1}”.", ab, other.Name), true); _abbrev.Focus(); return; }
            }
            if (_hot.Key != 0)
            {
                var other = _store.Templates.FirstOrDefault(x => x != _orig && x.HotKey == _hot.Key && x.HotMods == _hot.Mods);
                if (other != null) { DarkDialog.Confirm(this, I18n.F("Esse atalho já é usado pelo modelo “{0}”.", other.Name), true); return; }
                var st = _store.Settings;
                if ((st.HotkeyMods == _hot.Mods && st.HotkeyKey == _hot.Key) || (st.PlainMods == _hot.Mods && st.PlainKey == _hot.Key) || (st.PrevMods == _hot.Mods && st.PrevKey == _hot.Key) || (st.FullMods == _hot.Mods && st.FullKey == _hot.Key) || (st.SnipMods == _hot.Mods && st.SnipKey == _hot.Key))
                { DarkDialog.Confirm(this, I18n.T("Esse atalho já é usado pelo próprio Clipora. Escolha outro."), true); return; }
            }
            DialogResult = DialogResult.OK; Close();
        }

        static string FirstLine(string s)
        {
            s = (s ?? "").Replace("\r", "").Trim();
            int i = s.IndexOf('\n');
            if (i >= 0) s = s.Substring(0, i);
            return s.Length > 40 ? s.Substring(0, 40) + "…" : s;
        }
    }
}
