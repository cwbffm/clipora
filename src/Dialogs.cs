using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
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

        protected static Label MakeLabel(string text, Font f, string role = null)
        {
            return new Label { Text = text, Font = f, AutoSize = false, Tag = role, UseMnemonic = false };
        }

        protected static TextBox MakeText(bool multiline)
        {
            return new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Ui,
                Multiline = multiline,
                AcceptsReturn = multiline,
                AcceptsTab = multiline,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                WordWrap = true
            };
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

    /// <summary>Visualizador de imagem do histórico (ajustar / tamanho real / zoom).</summary>
    internal class ImageViewer : DarkForm
    {
        readonly Image _img;
        float _zoom; // 0 = ajustar
        Point _pan, _panFrom; bool _drag;
        readonly Label _info = new Label();

        public ImageViewer(ClipItem it)
        {
            _img = it.FullImage() ?? ImagePreview.Create(it, 2400, 2400);
            int imgW = _img != null ? _img.Width : it.ImageW;
            int imgH = _img != null ? _img.Height : it.ImageH;
            string title = it.Kind == ClipKind.Files ? System.IO.Path.GetFileName(it.Text) + " (" + imgW + " × " + imgH + ")" : I18n.T("Imagem") + " " + imgW + " × " + imgH;
            Text = title + " · Clipora";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true; MinimizeBox = true;
            var wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(wa.Width - 100, Math.Max(Theme.S(640), imgW + 40)), Math.Min(wa.Height - 100, Math.Max(Theme.S(440), imgH + 80)));
            MinimumSize = new Size(Theme.S(420), Theme.S(320));
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _info.Dock = DockStyle.Bottom; _info.Height = Theme.S(26); _info.Font = Theme.Small; _info.Tag = "sub";
            _info.TextAlign = ContentAlignment.MiddleCenter;
            _info.Text = I18n.T("Roda do mouse: zoom · arrastar: mover · duplo clique: ajustar/100% · Ctrl+C copiar · Esc fecha");
            Controls.Add(_info);
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.Control && e.KeyCode == Keys.C) { try { Clipboard.SetImage(_img); } catch { } }
            };
        }

        RectangleF ImgRect
        {
            get
            {
                var area = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height - _info.Height);
                float k = _zoom > 0 ? _zoom : Math.Min(1f, Math.Min((area.Width - 20f) / _img.Width, (area.Height - 20f) / _img.Height));
                float w = _img.Width * k, h = _img.Height * k;
                float x = w <= area.Width ? (area.Width - w) / 2 : -_pan.X;
                float y = h <= area.Height ? (area.Height - h) / 2 : -_pan.Y;
                return new RectangleF(x, y, w, h);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            float cur = ImgRect.Width / _img.Width;
            _zoom = Math.Max(0.05f, Math.Min(8f, cur * (e.Delta > 0 ? 1.25f : 0.8f)));
            Invalidate();
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { _zoom = _zoom > 0 ? 0 : 1f; _pan = Point.Empty; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { _drag = true; _panFrom = e.Location; Cursor = Cursors.SizeAll; }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Cursor = Cursors.Default; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_drag || _zoom <= 0) return;
            _pan = new Point(Math.Max(0, _pan.X - (e.X - _panFrom.X)), Math.Max(0, _pan.Y - (e.Y - _panFrom.Y)));
            _panFrom = e.Location;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.IsDark ? Color.FromArgb(0x12, 0x12, 0x16) : Color.FromArgb(0xE6, 0xE6, 0xEC));
            if (_img == null) return;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(_img, ImgRect);
        }

        protected override void Dispose(bool disposing) { if (disposing && _img != null) _img.Dispose(); base.Dispose(disposing); }
    }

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
                if ((st.HotkeyMods == _hot.Mods && st.HotkeyKey == _hot.Key) || (st.PlainMods == _hot.Mods && st.PlainKey == _hot.Key) || (st.PrevMods == _hot.Mods && st.PrevKey == _hot.Key) || (st.FullMods == _hot.Mods && st.FullKey == _hot.Key))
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

    /// <summary>
    /// Largura única da lateral: a mesma no Histórico, Modelos, Emojis, Símbolos e nas Configurações.
    /// Segue só o idioma e a escala (cabe o nome mais longo das duas laterais) e não é arrastável.
    /// </summary>
    internal static class SidebarLock
    {
        static string _key;
        static int _width;

        public static string[] SettingsItems()
        {
            return new[] { I18n.T("Geral"), I18n.T("Aparência"), I18n.T("Menu rápido"), I18n.T("Histórico e privacidade"), I18n.T("Modelos e pastas"), I18n.T("Captura de tela"), I18n.T("Sobre") };
        }

        public static string[] SettingsGroups()
        {
            return new[] { I18n.T("PRINCIPAL"), I18n.T("PRINCIPAL"), I18n.T("PRINCIPAL"), I18n.T("RECURSOS"), I18n.T("RECURSOS"), I18n.T("RECURSOS"), I18n.T("SISTEMA") };
        }

        public static string[] MainItems()
        {
            return new[] { I18n.T("Histórico"), I18n.T("Modelos"), I18n.T("Emojis"), I18n.T("Símbolos") };
        }

        /// <summary>Largura interna da lateral (sem o cartão em volta).</summary>
        public static int Width
        {
            get
            {
                string key = I18n.ActiveLang + "|" + Theme.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + Theme.Ui.SizeInPoints.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (key == _key) return _width;
                int need = Theme.S(226);
                using (var settings = new SideNav { ShowToggle = false, VersionBadge = Updater.CurrentVersionText, Items = SettingsItems(), Groups = SettingsGroups() })
                    need = Math.Max(need, settings.FitWidth);
                using (var main = new SideNav { ShowBrand = false, ShowToggle = false, Items = MainItems() })
                    need = Math.Max(need, main.FitWidth);
                foreach (var s in MainItems())
                    need = Math.Max(need, TextRenderer.MeasureText(s, Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(66));
                foreach (var s in new[] { I18n.T("Captura de tela"), I18n.T("Configurações") })
                    need = Math.Max(need, TextRenderer.MeasureText(s, Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(84));
                _key = key;
                _width = need;
                return need;
            }
        }
    }

    /// <summary>Menu lateral das configurações (estilo Fluent Agrupado).</summary>
    internal class SideNav : PaintedControl, IMessageFilter
    {
        public bool ShowBrand = true;
        public bool CompactIcons;
        public bool CanToggle = true;
        /// <summary>Mostra o botão de recolher/expandir. Desligado: a barra fica sempre com os nomes.</summary>
        public bool ShowToggle = true;
        public event Action ToggleRequested;

        /// <summary>Largura mínima para os nomes caberem inteiros no idioma atual (marca, grupos e itens).</summary>
        public int FitWidth
        {
            get
            {
                int need = Theme.S(150);
                foreach (var s in Items ?? new string[0])
                    need = Math.Max(need, TextRenderer.MeasureText(s ?? "", Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Theme.S(86));
                foreach (var s in Groups ?? new string[0])
                    need = Math.Max(need, TextRenderer.MeasureText(s ?? "", Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(40));
                if (ShowBrand)
                {
                    int brand = Theme.S(46) + TextRenderer.MeasureText("Clipora", Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(20);
                    if (!string.IsNullOrEmpty(VersionBadge))
                        brand += TextRenderer.MeasureText(VersionBadge, Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(30) + (ShowToggle ? Theme.S(40) : 0);
                    need = Math.Max(need, brand);
                }
                return need;
            }
        }
        int _scroll;
        int NavigationTop { get { return Theme.S(ShowBrand ? 60 : ShowToggle ? 40 : 10); } }
        Rectangle ToggleBounds
        {
            get
            {
                int size = Theme.S(26);
                return new Rectangle(CompactIcons ? (Width - size) / 2 : Width - size - Theme.S(8), Theme.S(8), size, size);
            }
        }
        int ContentHeight
        {
            get
            {
                int group;
                return Items.Length == 0 ? 0 : ItemTop(Items.Length - 1, out group) - NavigationTop + Theme.S(44);
            }
        }
        /// <summary>Altura que mostra todos os itens sem rolar (o espaço abaixo pode ser usado por outro controle).</summary>
        public int PreferredItemsHeight { get { return NavigationTop + ContentHeight + Theme.S(4); } }
        int ViewHeight { get { return Math.Max(0, Height - NavigationTop); } }
        int ScrollLimit { get { return Math.Max(0, ContentHeight - ViewHeight); } }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            SetScroll(_scroll - e.Delta * Theme.S(76) / 120);
        }

        void SetScroll(int offset)
        {
            _scroll = Math.Max(0, Math.Min(ScrollLimit, offset));
            _hover = -1;
            _tip.SetToolTip(this, "");
            Invalidate();
        }
        public string VersionBadge = "";
        public string[] Items = new string[0];
        public string[] Glyphs = new string[0];
        public string[] Groups = new string[0];
        int _sel, _hover = -1;
        readonly ToolTip _tip = new ToolTip();
        public event Action<int> Changed, Activated;
        public int ExpandableRow = -1;
        public bool Expanded = false; // grupo expansível do cabeçalho; hoje sempre recolhido
        int _keyboardRow = -1;
        public SideNav()
        {
            Cursor = Cursors.Hand;
            Tag = "surface";
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = I18n.T("Navegação");
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End ||
                key == Keys.Enter || key == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && ShowToggle && CanToggle && ToggleRequested != null)
            {
                ToggleRequested();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (Items.Length == 0) return;
            if (Activated != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                Activated(_keyboardRow >= 0 && _keyboardRow < Items.Length ? _keyboardRow : Selected);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            int current = Activated != null && _keyboardRow >= 0 && _keyboardRow < Items.Length ? _keyboardRow : Selected;
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Items.Length - 1 :
                e.KeyCode == Keys.Up ? Math.Max(0, current - 1) :
                e.KeyCode == Keys.Down ? Math.Min(Items.Length - 1, current + 1) : -1;
            if (next < 0) return;
            if (Activated == null) Selected = next;
            else { _keyboardRow = next; Invalidate(); }
            var slot = Slot(next);
            if (slot.Top < NavigationTop) SetScroll(_scroll + slot.Top - NavigationTop);
            else if (slot.Bottom > Height) SetScroll(_scroll + slot.Bottom - Height);
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Application.AddMessageFilter(this);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Application.RemoveMessageFilter(this);
            base.OnHandleDestroyed(e);
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg != 0x020A || !Visible || !IsHandleCreated || ScrollLimit == 0 ||
                FindForm() != Form.ActiveForm || !ClientRectangle.Contains(PointToClient(Cursor.Position))) return false;
            int delta = unchecked((short)(message.WParam.ToInt64() >> 16));
            SetScroll(_scroll - delta * Theme.S(76) / 120);
            return true;
        }

        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
        public int Selected { get { return _sel; } set { if (value != _sel) { _sel = value; Invalidate(); if (Changed != null) Changed(value); } } }
        bool StartsGroup(int i)
        {
            if (CompactIcons || Groups == null || i < 0 || i >= Groups.Length) return false;
            var g = Groups[i];
            if (string.IsNullOrEmpty(g)) return false;
            return i == 0 || !string.Equals(g, Groups[i - 1], StringComparison.Ordinal);
        }
        int ItemTop(int index, out int groupTop)
        {
            int y = NavigationTop;
            groupTop = -1;
            for (int k = 0; k <= index; k++)
            {
                if (StartsGroup(k))
                {
                    if (k > 0) y += Theme.S(10);
                    groupTop = y;
                    y += Theme.S(20);
                }
                else if (k == index)
                {
                    groupTop = -1;
                }
                if (k == ExpandableRow && !CompactIcons) y += Theme.S(8);
                if (k < index) y += Theme.S(k >= ExpandableRow && ExpandableRow >= 0 && !CompactIcons ? 38 : 42);
            }
            return y;
        }
        Rectangle Slot(int i)
        {
            int gt;
            int pad = CompactIcons ? Theme.S(8) : Theme.S(10);
            bool settings = ExpandableRow >= 0 && i >= ExpandableRow && !CompactIcons;
            if (settings && i > ExpandableRow) pad += Theme.S(4);
            return new Rectangle(pad, ItemTop(i, out gt) - _scroll, Math.Max(Theme.S(24), Width - pad * 2), Theme.S(settings ? 36 : 40));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            if (e.Y >= NavigationTop)
                for (int i = 0; i < Items.Length; i++) if (Slot(i).Contains(e.Location)) { h = i; break; }
            if (ShowToggle && ToggleBounds.Contains(e.Location)) h = -2;
            if (h != _hover)
            {
                _hover = h;
                Invalidate();
                _tip.SetToolTip(this, h >= 0 ? Items[h] : h == -2 ? I18n.T(!CanToggle ? "Aumente a largura da janela para expandir" : CompactIcons ? "Expandir barra lateral" : "Recolher barra lateral") : "");
            }
        }
        protected override void OnMouseLeave(EventArgs e) { if (_hover != -1) { _hover = -1; _tip.SetToolTip(this, ""); Invalidate(); } }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (ShowToggle && ToggleBounds.Contains(e.Location))
            {
                if (CanToggle && ToggleRequested != null) ToggleRequested();
                return;
            }
            if (e.Y >= NavigationTop)
                for (int i = 0; i < Items.Length; i++)
                    if (Slot(i).Contains(e.Location)) { if (Activated == null) Selected = i; else { _keyboardRow = i; Activated(i); } break; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Surface);
            Theme.DrawDesktopTint(g, ClientRectangle, 90f);
            Theme.Smooth(g);
            var host = Parent as EdgePanel;
            if (ExpandableRow < 0 && (!Theme.Glass || host == null || !host.UseBackdrop)) g.DrawLine(Theme.PenOf(Theme.Border), Width - 1, 0, Width - 1, Height);
            if (ShowBrand)
            {
                int sz = Theme.S(22);
                if (CompactIcons)
                {
                    using (var ic = Theme.AppBitmap(sz)) g.DrawImage(ic, (Width - sz) / 2, Theme.S(35));
                }
                else
                {
                    using (var ic = Theme.AppBitmap(sz)) g.DrawImage(ic, Theme.S(16), Theme.S(17));
                    int badgeReserve = 0;
                    if (!string.IsNullOrEmpty(VersionBadge) && Width >= Theme.S(ShowToggle ? 214 : 170))
                    {
                        var bsz = TextRenderer.MeasureText(VersionBadge, Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding);
                        int bw = Math.Max(Theme.S(28), bsz.Width + Theme.S(12));
                        int bh = Theme.S(18);
                        var pill = new Rectangle(Width - Theme.S(ShowToggle ? 40 : 14) - bw, Theme.S(19), bw, bh);
                        Theme.FillRound(g, Theme.Surface2, pill, bh / 2f);
                        TextRenderer.DrawText(g, VersionBadge, Theme.BadgeFont, pill, Theme.SubText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        badgeReserve = bw + Theme.S(18);
                    }
                    Theme.Text1(g, "Clipora", Theme.UiBold, Theme.Text,
                        new Rectangle(Theme.S(46), Theme.S(14), Math.Max(1, Width - Theme.S(76) - badgeReserve), Theme.S(28)));
                }
            }
            if (ShowToggle)
            {
                if (_hover == -2 && CanToggle) Theme.FillRound(g, Theme.Hover, ToggleBounds, Theme.Sf(7));
                if (Focused && ShowFocusCues && CanToggle) Theme.DrawRound(g, Theme.Accent, ToggleBounds, Theme.Sf(7));
                Theme.Glyph(g, CompactIcons ? "" : "", ToggleBounds,
                    CanToggle ? Theme.SubText : Theme.Disabled);
            }
            _scroll = Math.Min(_scroll, ScrollLimit);
            var state = g.Save();
            g.SetClip(new Rectangle(0, NavigationTop, Width, ViewHeight), System.Drawing.Drawing2D.CombineMode.Intersect);
            if (Expanded && !CompactIcons && ExpandableRow >= 0 && Items.Length > ExpandableRow + 1)
            {
                var first = Slot(ExpandableRow + 1);
                var last = Slot(Items.Length - 1);
                var group = Rectangle.Inflate(Rectangle.Union(first, last), Theme.S(3), Theme.S(2));
                Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 32 : 56, Theme.Surface2), group, Theme.Sf(10));
            }
            for (int i = 0; i < Items.Length; i++)
            {
                int gt;
                ItemTop(i, out gt);

                if (gt >= 0)
                {
                    var gr = new Rectangle(Theme.S(18), gt - _scroll, Math.Max(1, Width - Theme.S(32)), Theme.S(20));
                    TextRenderer.DrawText(g, Groups[i], Theme.BadgeFont, gr, Theme.Faint,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                var r = Slot(i);
                bool sel = i == _sel, hov = i == _hover || (Focused && Activated != null && i == _keyboardRow);
                bool settingsHeader = i == ExpandableRow;
                bool nested = ExpandableRow >= 0 && i > ExpandableRow;
                if (settingsHeader && Expanded && !CompactIcons)
                    Theme.FillRound(g, hov ? Theme.Hover : Theme.Surface2, r, Theme.Sf(9));
                else if (nested && !CompactIcons)
                {
                    if (sel)
                    {
                        Theme.FillRound(g, Theme.Selected, r, Theme.Sf(8));
                        var accent = new RectangleF(r.Left + Theme.S(4), r.Top + Theme.S(8), Theme.Sf(2), r.Height - Theme.S(16));
                        Theme.FillRound(g, Theme.Accent, accent, Theme.Sf(1));
                    }
                    else if (hov) Theme.FillRound(g, Theme.Hover, r, Theme.Sf(8));
                }
                else Theme.DrawNavigationSelection(g, r, sel, hov);
                var fg = sel ? Theme.AccentText : (hov || settingsHeader) ? Theme.Text : Theme.SubText;
                int size = Theme.S(ExpandableRow >= 0 ? 28 : 18);
                int iconX = CompactIcons ? r.Left + (r.Width - size) / 2 : r.Left + Theme.S(nested ? 15 : 10);
                if (i == ExpandableRow && !CompactIcons)
                {
                    Theme.Glyph(g, Expanded ? "\uE70D" : "\uE76C",
                        new Rectangle(r.Right - Theme.S(25), r.Top, Theme.S(20), r.Height), sel ? Theme.AccentText : Theme.SubText, Theme.IconSmall);
                }
                if (i < Glyphs.Length)
                {
                    var icon = new Rectangle(iconX, r.Top + (r.Height - size) / 2, size, size);
                    if (ExpandableRow >= 0 && !CompactIcons)
                    {
                        bool active = sel || (settingsHeader && Expanded);
                        Color tint, ink;
                        Theme.NavigationIconColors(Glyphs[i], active, hov, out tint, out ink);
                        Theme.FillAndDrawRound(g, tint, Theme.Blend(tint, ink, active ? 0.34f : 0.19f), icon, Theme.Sf(8));
                        Theme.Glyph(g, Glyphs[i], Rectangle.Inflate(icon, -Theme.S(4), -Theme.S(4)), ink);
                    }
                    else Theme.Glyph(g, Glyphs[i], icon, fg);
                }
                if (!CompactIcons)
                {
                    int textX = iconX + size + Theme.S(ExpandableRow >= 0 ? 6 : 12);
                    var textBounds = new Rectangle(textX, r.Y, Math.Max(1, r.Right - textX - Theme.S(i == ExpandableRow ? 28 : 8)), r.Height);
                    TextRenderer.DrawText(g, Items[i], sel || (settingsHeader && Expanded) ? Theme.UiBold : Theme.Ui, textBounds, fg,
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            }
            if (ScrollLimit > 0 && ViewHeight > 0)
            {
                g.TranslateTransform(0, NavigationTop);
                Theme.Scrollbar(g, new Size(Width - Theme.S(3), ViewHeight), ContentHeight, _scroll);
            }
            g.Restore(state);
        }
    }

    /// <summary>Seletor de cor RGB moderno seguindo o tema do Clipora (espectro 2D + matiz + HEX + R/G/B).</summary>
    internal class RgbColorDialog : DarkForm
    {
        public Color SelectedColor { get; private set; }
        float _h, _s, _v;
        bool _syncing;
        readonly SvCanvas _sv;
        readonly HueBar _hue;
        readonly PaintedControl _preview = new PaintedControl();
        readonly TextBox _hex = MakeText(false);
        readonly NumericUpDown _nr = new NumericUpDown(), _ng = new NumericUpDown(), _nb = new NumericUpDown();
        readonly SwatchPicker _quick = new SwatchPicker();

        static readonly Color[] QuickPalette =
        {
            Color.FromArgb(0x34, 0xD3, 0x99), Color.FromArgb(0xF9, 0x73, 0x16), Color.FromArgb(0x3B, 0x82, 0xF6),
            Color.FromArgb(0x8B, 0x5C, 0xF6), Color.FromArgb(0xEC, 0x48, 0x99), Color.FromArgb(0xEF, 0x44, 0x44),
            Color.FromArgb(0x06, 0xB6, 0xD4), Color.FromArgb(0xFA, 0xCC, 0x15)
        };

        public static Color? Pick(IWin32Window owner, Color initial)
        {
            using (var d = new RgbColorDialog(initial))
                return d.ShowDialog(owner) == DialogResult.OK ? (Color?)d.SelectedColor : null;
        }

        RgbColorDialog(Color initial)
        {
            Text = I18n.T("Escolher cor RGB · Clipora");
            ClientSize = new Size(Theme.S(364), Theme.S(372));
            SelectedColor = initial.IsEmpty ? QuickPalette[0] : Color.FromArgb(255, initial);
            RgbToHsv(SelectedColor, out _h, out _s, out _v);

            int m = Theme.S(16), svH = Theme.S(172), hueW = Theme.S(24), gap = Theme.S(10);
            int svW = ClientSize.Width - m * 2 - hueW - gap;

            _sv = new SvCanvas { Bounds = new Rectangle(m, m, svW, svH) };
            _sv.Changed += (s, v) => { _s = s; _v = v; UpdateFromHsv(); };
            _hue = new HueBar { Bounds = new Rectangle(_sv.Right + gap, m, hueW, svH) };
            _hue.Changed += h => { _h = h; _sv.SetHue(_h); UpdateFromHsv(); };
            Controls.Add(_sv);
            Controls.Add(_hue);

            int y = _sv.Bottom + Theme.S(14);
            _preview.SetBounds(m, y, Theme.S(46), Theme.S(46));
            _preview.Paint += (o, e) =>
            {
                e.Graphics.Clear(Theme.Bg);
                Theme.Smooth(e.Graphics);
                Theme.FillAndDrawRound(e.Graphics, SelectedColor, Theme.Border, new RectangleF(0.5f, 0.5f, _preview.Width - 1, _preview.Height - 1), Theme.Sf(10), 1f);
            };
            Controls.Add(_preview);

            int rx = _preview.Right + Theme.S(12);
            var hexLbl = MakeLabel("HEX", Theme.BadgeFont, "faint");
            hexLbl.SetBounds(rx, y, Theme.S(82), Theme.S(16));
            _hex.Font = Theme.Mono;
            _hex.MaxLength = 7;
            _hex.SetBounds(rx, y + Theme.S(18), Theme.S(86), Theme.S(26));
            _hex.TextChanged += (o, e) =>
            {
                if (_syncing) return;
                var txt = (_hex.Text ?? "").Trim().TrimStart('#');
                int rgb;
                if (txt.Length == 6 && int.TryParse(txt, System.Globalization.NumberStyles.HexNumber, null, out rgb))
                    SetColor(Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255), false);
            };
            Controls.Add(hexLbl); Controls.Add(_hex);

            var nums = new[] { _nr, _ng, _nb };
            var nLabels = new[] { "R", "G", "B" };
            int nx = _hex.Right + Theme.S(10), nw = (ClientSize.Width - m - nx - Theme.S(12)) / 3;
            for (int i = 0; i < 3; i++)
            {
                var nl = MakeLabel(nLabels[i], Theme.BadgeFont, "faint");
                nl.SetBounds(nx + i * (nw + Theme.S(6)), y, nw, Theme.S(16));
                var num = nums[i];
                num.Minimum = 0; num.Maximum = 255; num.Font = Theme.Small; num.BorderStyle = BorderStyle.FixedSingle; num.TextAlign = HorizontalAlignment.Center;
                num.SetBounds(nx + i * (nw + Theme.S(6)), y + Theme.S(18), nw, Theme.S(26));
                num.ValueChanged += (o, e) => { if (!_syncing) SetColor(Color.FromArgb((int)_nr.Value, (int)_ng.Value, (int)_nb.Value), true); };
                Controls.Add(nl); Controls.Add(num);
            }

            int qy = _preview.Bottom + Theme.S(16);
            var qLbl = MakeLabel(I18n.T("CORES RÁPIDAS"), Theme.BadgeFont, "faint");
            qLbl.SetBounds(m, qy, ClientSize.Width - m * 2, Theme.S(16));
            Controls.Add(qLbl);
            _quick.Colors = QuickPalette;
            _quick.Names = I18n.TA(new[] { "Verde Menta", "Laranja", "Azul", "Roxo", "Rosa", "Vermelho", "Ciano", "Amarelo" });
            _quick.Height = Theme.S(26);
            _quick.SetBounds(m, qy + Theme.S(20), ClientSize.Width - m * 2, Theme.S(26));
            _quick.Selected = -1;
            _quick.Clicked += idx => { if (idx >= 0 && idx < QuickPalette.Length) SetColor(QuickPalette[idx], true); };
            Controls.Add(_quick);

            int by = ClientSize.Height - m - Theme.S(34);
            var ok = new DarkButton { Text = I18n.T("Aplicar"), Primary = true };
            var cancel = new DarkButton { Text = I18n.T("Cancelar") };
            ok.SetBounds(ClientSize.Width - m - Theme.S(104), by, Theme.S(104), Theme.S(34));
            cancel.SetBounds(ok.Left - Theme.S(112), by, Theme.S(104), Theme.S(34));
            ok.Click += (o, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel);
            KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } else if (e.KeyCode == Keys.Enter && !(ActiveControl is NumericUpDown)) { DialogResult = DialogResult.OK; Close(); } };

            _sv.SetHue(_h);
            _sv.SetSV(_s, _v);
            _hue.SetHue(_h);
            SyncInputs(true);
        }

        void UpdateFromHsv()
        {
            SelectedColor = HsvToRgb(_h, _s, _v);
            SyncInputs(true);
            _preview.Invalidate();
        }

        void SetColor(Color c, bool updateHex)
        {
            SelectedColor = Color.FromArgb(255, c);
            RgbToHsv(SelectedColor, out _h, out _s, out _v);
            _sv.SetHue(_h);
            _sv.SetSV(_s, _v);
            _hue.SetHue(_h);
            SyncInputs(updateHex);
            _preview.Invalidate();
        }

        void SyncInputs(bool updateHex)
        {
            _syncing = true;
            try
            {
                if (updateHex) _hex.Text = string.Format("#{0:X2}{1:X2}{2:X2}", SelectedColor.R, SelectedColor.G, SelectedColor.B);
                _nr.Value = SelectedColor.R;
                _ng.Value = SelectedColor.G;
                _nb.Value = SelectedColor.B;
            }
            finally { _syncing = false; }
        }

        static Color HsvToRgb(float h, float s, float v)
        {
            float c = v * s, x = c * (1f - Math.Abs((h / 60f) % 2f - 1f)), m = v - c;
            float r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, (int)Math.Round((r + m) * 255))),
                Math.Max(0, Math.Min(255, (int)Math.Round((g + m) * 255))),
                Math.Max(0, Math.Min(255, (int)Math.Round((b + m) * 255))));
        }

        static void RgbToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max;
            s = max == 0 ? 0 : d / max;
            if (d == 0) h = 0;
            else if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * (((b - r) / d) + 2f);
            else h = 60f * (((r - g) / d) + 4f);
            if (h < 0) h += 360f;
        }

        sealed class SvCanvas : PaintedControl
        {
            float _h, _s = 1, _v = 1;
            bool _drag;
            Bitmap _bmp;
            public event Action<float, float> Changed;
            public SvCanvas() { Cursor = Cursors.Cross; }
            protected override void Dispose(bool disposing) { if (disposing && _bmp != null) { _bmp.Dispose(); _bmp = null; } base.Dispose(disposing); }
            public void SetHue(float h) { _h = h; Rebuild(); Invalidate(); }
            public void SetSV(float s, float v) { _s = s; _v = v; Invalidate(); }
            void Rebuild()
            {
                if (_bmp != null) { _bmp.Dispose(); _bmp = null; }
                int w = 96, h = 64;
                _bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                for (int y = 0; y < h; y++)
                {
                    float val = 1f - (float)y / (h - 1);
                    for (int x = 0; x < w; x++)
                        _bmp.SetPixel(x, y, HsvToRgb(_h, (float)x / (w - 1), val));
                }
            }
            void Pick(Point p)
            {
                _s = Math.Max(0f, Math.Min(1f, (float)p.X / Math.Max(1, Width - 1)));
                _v = Math.Max(0f, Math.Min(1f, 1f - (float)p.Y / Math.Max(1, Height - 1)));
                Invalidate();
                if (Changed != null) Changed(_s, _v);
            }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _drag = true; Capture = true; Pick(e.Location); } }
            protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Pick(e.Location); }
            protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.Smooth(g);
                var r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using (var path = Theme.Round(r, Theme.Sf(8)))
                {
                    var st = g.Save();
                    g.SetClip(path);
                    if (_bmp == null) Rebuild();
                    g.DrawImage(_bmp, new Rectangle(0, 0, Width, Height));
                    g.Restore(st);
                }
                Theme.DrawRound(g, Theme.Border, r, Theme.Sf(8), 1f);
                float cx = _s * (Width - 1), cy = (1f - _v) * (Height - 1);
                float rad = Theme.Sf(6);
                g.DrawEllipse(Theme.PenOf(Color.Black, 2.5f), cx - rad, cy - rad, rad * 2, rad * 2);
                g.DrawEllipse(Theme.PenOf(Color.White, 1.5f), cx - rad, cy - rad, rad * 2, rad * 2);
            }
        }

        sealed class HueBar : PaintedControl
        {
            float _h;
            bool _drag;
            Bitmap _bmp;
            public event Action<float> Changed;
            public HueBar() { Cursor = Cursors.Hand; }
            protected override void Dispose(bool disposing) { if (disposing && _bmp != null) { _bmp.Dispose(); _bmp = null; } base.Dispose(disposing); }
            public void SetHue(float h) { _h = h; Invalidate(); }
            void Pick(int y)
            {
                _h = Math.Max(0f, Math.Min(359.9f, (float)y / Math.Max(1, Height - 1) * 360f));
                Invalidate();
                if (Changed != null) Changed(_h);
            }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _drag = true; Capture = true; Pick(e.Y); } }
            protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Pick(e.Y); }
            protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.Smooth(g);
                if (_bmp == null)
                {
                    _bmp = new Bitmap(1, 180, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    for (int y = 0; y < 180; y++) _bmp.SetPixel(0, y, HsvToRgb(y * 2f, 1f, 1f));
                }
                var r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using (var path = Theme.Round(r, Theme.Sf(7)))
                {
                    var st = g.Save();
                    g.SetClip(path);
                    g.DrawImage(_bmp, new Rectangle(0, 0, Width, Height));
                    g.Restore(st);
                }
                Theme.DrawRound(g, Theme.Border, r, Theme.Sf(7), 1f);
                float ty = (_h / 360f) * (Height - Theme.S(6)) + Theme.S(3);
                var thumb = new RectangleF(2, ty - Theme.Sf(3), Width - 4, Theme.Sf(6));
                Theme.FillAndDrawRound(g, Color.White, Color.Black, thumb, Theme.Sf(3), 1.2f);
            }
        }
    }

    /// <summary>
    /// Aviso de estado no topo de cada aba das Configurações. É só informação (não é clicável), por isso não
    /// usa a barra de destaque das linhas selecionadas: um ponto de status, título, descrição em até 2 linhas
    /// e, quando ajuda, uma etiqueta neutra (ex.: o atalho).
    /// </summary>
    internal class HeroBanner : PaintedControl
    {
        public string TitleText = "", DescText = "", BadgeText = "";
        public HeroBanner() { Height = Theme.S(62); }
        public void Set(string title, string desc, string badge)
        {
            TitleText = title ?? ""; DescText = desc ?? ""; BadgeText = badge ?? "";
            Invalidate();
        }

        const TextFormatFlags DescFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl;
        int PadX { get { return Theme.S(38); } }

        int BadgeWidth(Graphics g)
        {
            if (string.IsNullOrEmpty(BadgeText)) return 0;
            var sz = g == null ? TextRenderer.MeasureText(BadgeText, Theme.Small, Size.Empty, TextFormatFlags.NoPadding)
                : TextRenderer.MeasureText(g, BadgeText, Theme.Small, Size.Empty, TextFormatFlags.NoPadding);
            return Math.Max(Theme.S(46), sz.Width + Theme.S(18));
        }

        int TextWidth(int width, Graphics g)
        {
            int bw = BadgeWidth(g);
            return Math.Max(Theme.S(80), width - PadX - Theme.S(16) - (bw > 0 ? bw + Theme.S(14) : 0));
        }

        int DescHeight(int width, Graphics g)
        {
            if (string.IsNullOrEmpty(DescText)) return 0;
            int line = TextRenderer.MeasureText("Ag", Theme.Small, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix).Height;
            int h = TextRenderer.MeasureText(DescText, Theme.Small, new Size(TextWidth(width, g), int.MaxValue), DescFlags).Height;
            return Math.Min(h, line * 2);
        }

        /// <summary>Altura para a descrição caber em até duas linhas na largura dada.</summary>
        public int PreferredHeight(int width)
        {
            return Math.Max(Theme.S(62), Theme.S(12) + Theme.S(21) + Theme.S(2) + DescHeight(width, null) + Theme.S(12));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            Theme.FillRound(g, Theme.Blend(Theme.Bg, Theme.Surface, 0.6f), r, Theme.Sf(11));
            Theme.DrawRound(g, Theme.Blend(Theme.Bg, Theme.Border, 0.8f), r, Theme.Sf(11));

            int descH = DescHeight(Width, g);
            int block = Theme.S(21) + (descH > 0 ? Theme.S(2) + descH : 0);
            int top = Math.Max(Theme.S(8), (Height - block) / 2);
            // ponto de status alinhado ao título
            float dot = Theme.Sf(8), cx = Theme.Sf(19), cy = top + Theme.S(21) / 2f;
            using (var halo = new SolidBrush(Color.FromArgb(Theme.IsDark ? 50 : 40, Theme.Accent)))
                g.FillEllipse(halo, cx - dot, cy - dot, dot * 2, dot * 2);
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx - dot / 2, cy - dot / 2, dot, dot);

            int bw = BadgeWidth(g);
            if (bw > 0)
            {
                int bh = Theme.S(24);
                var pill = new Rectangle(Width - Theme.S(16) - bw, (Height - bh) / 2, bw, bh);
                Theme.FillRound(g, Theme.Blend(Theme.Bg, Theme.Surface2, 0.9f), pill, Theme.Sf(7));
                Theme.DrawRound(g, Theme.Border, pill, Theme.Sf(7));
                TextRenderer.DrawText(g, BadgeText, Theme.Small, pill, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            int tw = TextWidth(Width, g);
            Theme.Text1(g, TitleText, Theme.UiBold, Theme.Text, new Rectangle(PadX, top, tw, Theme.S(21)));
            if (descH > 0)
                TextRenderer.DrawText(g, DescText, Theme.Small, new Rectangle(PadX, top + Theme.S(23), tw, descH), Theme.SubText, DescFlags);
        }
    }

    /// <summary>Linha divisória sutil para a Lista Limpa das Configurações.</summary>
    internal class SettingsDivider : PaintedControl
    {
        public SettingsDivider() { Height = 1; TabStop = false; }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Theme.Blend(Theme.Bg, Theme.Border, Theme.IsDark ? 0.62f : 0.72f)); }
    }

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
            int column = I18n.IndexOf(I18n.ActiveLang) - 1;
            if (column < 1) return notes;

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
