using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class PopupForm
    {
        // ---------------- Teclado ----------------
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_embedded != null)
            {
                // Esc cancela as Configurações (a não ser que esteja escolhendo um atalho)
                if ((keyData & Keys.KeyCode) == Keys.Escape && !(ActiveControl is HotkeyBox) && !(_embedded.ContainsFocus && FindFocused(_embedded) is HotkeyBox))
                { _settings.Finish(false); return true; }
                if (keyData == (Keys.Alt | Keys.Left) && _settings != null) { _settings.GoBack(); return true; } // Alt+← volta, como no Windows
                return base.ProcessCmdKey(ref msg, keyData);
            }
            int t = _tabs.Selected;
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu) return true;
            bool ctrl = (keyData & Keys.Control) != 0, shift = (keyData & Keys.Shift) != 0;
            bool searchEmpty = _search.Box.Text.Length == 0;
            bool grid = t >= TabEmoji;

            switch (key)
            {
                case Keys.Escape:
                    if (HasMulti) _history.ClearMulti();
                    else if (!searchEmpty) _search.Box.Text = "";
                    else if (t == TabHistory && IsBrowsingHistoryFolder) BackHistoryFolder();
                    return true;
                case Keys.F11:
                    ToggleMaximize();
                    return true;
                case Keys.F2:
                    if (t == TabHistory) { EditHistoryText(); return true; }
                    if (t == TabTemplates) { EditSelectedTemplate(); return true; }
                    break;
                case Keys.Tab:
                    _tabs.Selected = (t + (shift ? 3 : 1)) % 4;
                    return true;
                case Keys.Up:
                    if (grid) _grid.Step(0, -1);
                    else if (shift && t == TabHistory) _history.ExtendSelection(-1);
                    else { if (t == TabHistory) _history.ClearMulti(); Current().Step(-1); }
                    return true;
                case Keys.Down:
                    if (grid) _grid.Step(0, 1);
                    else if (shift && t == TabHistory) _history.ExtendSelection(1);
                    else { if (t == TabHistory) _history.ClearMulti(); Current().Step(1); }
                    return true;
                case Keys.Left:
                    if (grid) { _grid.Step(-1, 0); return true; }
                    if (t == TabHistory && searchEmpty && IsBrowsingHistoryFolder) { BackHistoryFolder(); return true; }
                    if (t == TabTemplates && searchEmpty && _folder.Length > 0) { OpenFolder(Store.Parent(_folder)); return true; }
                    break;
                case Keys.Right:
                    if (grid) { _grid.Step(1, 0); return true; }
                    if (t == TabHistory && searchEmpty && _history.SelectedItem is ClipItem && ((ClipItem)_history.SelectedItem).Kind == ClipKind.Files && ((ClipItem)_history.SelectedItem).HasLocalDir)
                    { OpenHistoryFolder((ClipItem)_history.SelectedItem); return true; }
                    if (t == TabTemplates && searchEmpty && _templates.SelectedItem is FolderRef) { OpenFolder(((FolderRef)_templates.SelectedItem).Path); return true; }
                    break;
                case Keys.Back:
                    if (t == TabHistory && searchEmpty && IsBrowsingHistoryFolder) { BackHistoryFolder(); return true; }
                    if (t == TabTemplates && searchEmpty && _folder.Length > 0) { OpenFolder(Store.Parent(_folder)); return true; }
                    break;
                case Keys.PageUp: if (!grid) { Current().PageMove(-1); return true; } break;
                case Keys.PageDown: if (!grid) { Current().PageMove(1); return true; } break;
                case Keys.Enter: Choose(shift ? PasteMode.CopyOnly : PasteMode.Auto); return true;
                case Keys.Apps:
                    if (t == TabHistory && _history.SelectedIndex >= 0) ShowHistoryMenu(_history.ItemScreenPoint(_history.SelectedIndex));
                    else if (t == TabTemplates && _templates.SelectedIndex >= 0) ShowTemplateMenu(_templates.ItemScreenPoint(_templates.SelectedIndex));
                    else if (t == TabEmoji) _grid.RequestVariantsForSelected();
                    return true;
                case Keys.Delete:
                    if (!grid && (searchEmpty || ctrl)) { DeleteSelected(); return true; }
                    break;
            }
            if (ctrl)
            {
                if (key == Keys.C && t == TabHistory && !(_search.Box.Focused && _search.Box.SelectionLength > 0))
                {
                    CopyHistorySelection();
                    return true;
                }
                if (key == Keys.K) { _search.Box.Focus(); _search.Box.SelectAll(); return true; }
                if (key == Keys.I) { TogglePreview(); return true; }
                if (key == Keys.Z && t == TabHistory && searchEmpty) { UndoDelete(); return true; }
                if (key == Keys.A && t == TabHistory && searchEmpty) { _history.SelectAll(); return true; }
                if (key == Keys.P && t == TabHistory) { TogglePin(); return true; }
                if (key == Keys.E && t == TabHistory) { EditHistoryText(); return true; }
                if (key == Keys.E && t == TabTemplates) { EditSelectedTemplate(); return true; }
                if (key == Keys.N && t == TabTemplates) { if (shift) NewFolder(); else EditTemplateDialog(null, null, _folder); return true; }
                if (key == Keys.S && t == TabHistory) { SaveHistoryAsTemplate(); return true; }
                if (key == Keys.M && t == TabTemplates) { MoveSelectedWithPicker(); return true; }
                if (key >= Keys.D1 && key <= Keys.D9 && !grid)
                {
                    var l = Current();
                    int i = key - Keys.D1;
                    if (i < l.Items.Count) { l.SelectedIndex = i; Choose(PasteMode.Auto); }
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        ItemList Current() { return _tabs.Selected == TabTemplates ? _templates : _history; }

        // ---------------- Pastas ----------------
        void OpenFolder(string path)
        {
            if (path.Length > 0 && !_store.Folders.Contains(path)) path = "";
            string from = _folder;
            _folder = path;
            _store.Settings.LastFolder = path;
            if (_search.Box.Text.Length > 0) _search.Box.Text = ""; // Refilter via TextChanged
            else Refilter();
            // ao voltar, seleciona a pasta de onde veio
            int idx = _templates.Items.IndexOf(new FolderRef(from));
            if (idx >= 0) _templates.SelectedIndex = idx;
            if (DataChanged != null) DataChanged();
        }

        void NewFolder()
        {
            string name = Prompt(I18n.T("Nova pasta"), _folder.Length > 0 ? I18n.F("Nome da pasta (dentro de “{0}”)", _folder.Replace("/", " › ")) : I18n.T("Nome da pasta"), "");
            if (string.IsNullOrWhiteSpace(name)) return;
            string path = Store.CleanPath(_folder.Length > 0 ? _folder + "/" + name.Replace("/", "-") : name.Replace("/", "-"));
            _store.EnsureFolder(path);
            _tabs.Selected = TabTemplates;
            Changed();
            int idx = _templates.Items.IndexOf(new FolderRef(path));
            if (idx >= 0) _templates.SelectedIndex = idx;
        }

        void RenameFolder(string path)
        {
            string name = Prompt(I18n.T("Renomear pasta"), I18n.T("Novo nome"), Store.LeafName(path));
            if (string.IsNullOrWhiteSpace(name)) return;
            string parent = Store.Parent(path);
            string np = Store.CleanPath(parent.Length > 0 ? parent + "/" + name.Replace("/", "-") : name.Replace("/", "-"));
            if (_store.Folders.Contains(np) && np != path) { Confirm(I18n.T("Já existe uma pasta com esse nome."), true); return; }
            _store.RenameFolder(path, np);
            if (_folder == path || _folder.StartsWith(path + "/")) _folder = np + _folder.Substring(path.Length);
            Changed();
        }

        void DeleteFolder(string path)
        {
            int n = _store.CountIn(path);
            string msg = n > 0
                ? I18n.F("Excluir a pasta “{0}” e os {1} modelo(s) dentro dela?", Store.LeafName(path), n)
                : I18n.F("Excluir a pasta “{0}”?", Store.LeafName(path));
            if (!Confirm(msg)) return;
            _store.DeleteFolder(path);
            if (_folder == path || _folder.StartsWith(path + "/")) _folder = Store.Parent(path);
            Changed();
        }

        void MoveTemplate(Template tp, string folder) { MoveTo(tp, folder); }

        /// <summary>Move um modelo ou uma pasta para outra pasta.</summary>
        void MoveTo(object item, string folder)
        {
            folder = folder ?? "";
            if (item is Template)
            {
                var tp = (Template)item;
                if ((tp.Folder ?? "") == folder) return;
                tp.Folder = folder;
                _store.EnsureFolder(folder);
                Changed();
                _footer.Flash(I18n.F("“{0}” movido para {1}", tp.Name, folder.Length == 0 ? I18n.T("Modelos") : folder.Replace("/", " › ")));
            }
            else if (item is FolderRef)
            {
                var path = ((FolderRef)item).Path;
                var np = _store.MoveFolder(path, folder);
                if (np == null) { Confirm(I18n.T("Não dá para mover essa pasta para lá (já existe uma pasta com esse nome ou é ela mesma)."), true); return; }
                if (_folder == path || _folder.StartsWith(path + "/")) _folder = np + _folder.Substring(path.Length);
                Changed();
                _footer.Flash(I18n.F("Pasta movida para {0}", folder.Length == 0 ? I18n.T("Modelos") : folder.Replace("/", " › ")));
            }
        }

        void MoveSelectedWithPicker()
        {
            var sel = _templates.SelectedItem;
            if (sel == null) return;
            string current = sel is Template ? ((Template)sel).Folder ?? "" : Store.Parent(((FolderRef)sel).Path);
            string exclude = sel is FolderRef ? ((FolderRef)sel).Path : null;
            string name = sel is Template ? "“" + ((Template)sel).Name + "”" : I18n.F("a pasta “{0}”", Store.LeafName(((FolderRef)sel).Path));
            string dest = RunModal(() => FolderPicker.Pick(this, _store, I18n.F("Mover {0} para…", name), current, exclude));
            if (dest != null) MoveTo(sel, dest);
        }

        // ---------------- Pastas no Histórico (hierarquia igual ao Alt+C) ----------------
        static string FolderDisplayName(string path)
        {
            var trimmed = (path ?? "").TrimEnd('\\', '/');
            var name = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? trimmed : name;
        }

        void OpenHistoryFolder(ClipItem it)
        {
            if (it == null || it.Kind != ClipKind.Files || !it.HasLocalDir) return;
            var paths = (it.Text ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (paths.Length == 0) return;
            if (!IsBrowsingHistoryFolder)
            {
                _histBrowseClip = it;
                _histStack.Clear();
                if (paths.Length == 1 && !ClipTypes.IsNetworkPath(paths[0]) && Directory.Exists(paths[0]))
                    _histStack.Add(new KeyValuePair<string, string>(FolderDisplayName(paths[0]), paths[0]));
                else
                    _histStack.Add(new KeyValuePair<string, string>(it.Preview, ""));
            }
            else if (paths.Length == 1 && !ClipTypes.IsNetworkPath(paths[0]) && Directory.Exists(paths[0]))
            {
                _histStack.Add(new KeyValuePair<string, string>(FolderDisplayName(paths[0]), paths[0]));
            }
            _history.ClearMulti();
            if (_search.Box.Text.Length > 0) _search.Box.Text = "";
            else Refilter();
        }

        void BackHistoryFolder()
        {
            if (_histStack.Count == 0) return;
            if (_histStack.Count > 1)
            {
                _histStack.RemoveAt(_histStack.Count - 1);
                if (_search.Box.Text.Length > 0) _search.Box.Text = "";
                else Refilter();
                return;
            }
            var prev = _histBrowseClip;
            _histStack.Clear();
            _histBrowseClip = null;
            if (_search.Box.Text.Length > 0) _search.Box.Text = "";
            else Refilter();
            if (prev != null)
            {
                int idx = _history.Items.IndexOf(prev);
                if (idx >= 0) _history.SelectedIndex = idx;
            }
        }

        void NavigateHistoryBreadcrumb(string relPath)
        {
            if (string.IsNullOrEmpty(relPath))
            {
                var prev = _histBrowseClip;
                _histStack.Clear();
                _histBrowseClip = null;
                if (_search.Box.Text.Length > 0) _search.Box.Text = "";
                else Refilter();
                if (prev != null)
                {
                    int idx = _history.Items.IndexOf(prev);
                    if (idx >= 0) _history.SelectedIndex = idx;
                }
                return;
            }
            int depth = relPath.Split('/').Length;
            while (_histStack.Count > depth) _histStack.RemoveAt(_histStack.Count - 1);
            if (_search.Box.Text.Length > 0) _search.Box.Text = "";
            else Refilter();
        }

        List<object> GetHistoryFolderEntries(string[] words)
        {
            var list = new List<object>();
            if (_histStack.Count == 0) return list;
            string curDir = _histStack[_histStack.Count - 1].Value;
            string[] rawPaths;
            if (string.IsNullOrEmpty(curDir))
            {
                rawPaths = ((_histBrowseClip != null ? _histBrowseClip.Text : "") ?? "")
                    .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else
            {
                try
                {
                    const int maxEntries = 400;
                    var dirs = Directory.EnumerateDirectories(curDir).Take(maxEntries).OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase);
                    var files = Directory.EnumerateFiles(curDir).Take(maxEntries).OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase);
                    rawPaths = dirs.Concat(files).Take(maxEntries).ToArray();
                }
                catch { rawPaths = new string[0]; }
            }
            foreach (var p in rawPaths)
            {
                DateTime ts = DateTime.Now;
                if (!ClipTypes.IsNetworkPath(p)) try { ts = Directory.Exists(p) ? Directory.GetLastWriteTime(p) : File.GetLastWriteTime(p); } catch { }
                var entry = new ClipItem { Kind = ClipKind.Files, Text = p, Time = ts };
                if (words.Length == 0 || words.All(w => entry.SearchText.Contains(w))) list.Add(entry);
            }
            return list;
        }

        bool PasteSelection(PasteMode mode)
        {
            var items = MultiItems();
            var combined = ClipItem.DerivedText(_store.Join(items), items);
            if (!combined.CanCopy(DateTime.Now) || PasteClip == null) return false;
            PasteClip(combined, mode);
            return true;
        }

        void CopyHistorySelection()
        {
            if (HasMulti)
            {
                if (!PasteSelection(PasteMode.CopyOnly)) return;
                Toast.Show(I18n.T("Copiado ✓"), I18n.F("{0} itens copiados.", MultiItems().Count));
                return;
            }
            var it = _history.SelectedItem as ClipItem;
            if (it == null || !it.CanCopy(DateTime.Now)) return;
            if (PasteClip != null) PasteClip(it, PasteMode.CopyOnly);
            Toast.Show(I18n.T("Copiado ✓"), it.Preview);
        }

        // ---------------- Ações ----------------
        void Choose(PasteMode mode)
        {
            int t = _tabs.Selected;
            if (t >= TabEmoji) { var e = _grid.SelectedEmoji; if (e != null) ChooseEmoji(e, mode); return; }
            if (t == TabHistory)
            {
                // emoji/símbolo injetado pela busca: cola pelo mesmo caminho da aba Emojis
                var emojiResult = _history.SelectedItem as EmojiResult;
                if (emojiResult != null && emojiResult.Entry != null && !HasMulti) { ChooseEmoji(emojiResult.Entry, mode); return; }
                if (HasMulti)
                {
                    PasteSelection(mode);
                    return;
                }
                var it = _history.SelectedItem as ClipItem;
                if (it == null) return;
                if (mode == PasteMode.Auto && it.Kind == ClipKind.Files && it.HasLocalDir)
                {
                    OpenHistoryFolder(it);
                    return;
                }
                if (PasteClip != null) PasteClip(it, mode);
                return;
            }
            var sel = _templates.SelectedItem;
            if (sel is FolderRef) { OpenFolder(((FolderRef)sel).Path); return; }
            var tp = sel as Template;
            if (tp == null) return;
            int cursorBack;
            string expanded = Store.ExpandTemplate(tp.Text, CurrentClipboardText(), out cursorBack);
            if (PasteTextWithCursor != null) PasteTextWithCursor(expanded, mode, cursorBack);
            else if (PasteText != null) PasteText(expanded, mode);
        }

        void ChooseEmoji(EmojiEntry e, PasteMode mode)
        {
            if (e.IsText) _store.Settings.RecentSymbols = PushRecent(_store.Settings.RecentSymbols, e.Char, '\u001F', 30);
            else _store.Settings.RecentEmojis = PushRecent(_store.Settings.RecentEmojis, e.Char, '|', 36);
            if (DataChanged != null) DataChanged();
            if (PasteText != null) PasteText(e.Char, mode);
        }

        static string PushRecent(string raw, string value, char sep, int max)
        {
            var list = Recents(raw, sep);
            list.Remove(value);
            list.Insert(0, value);
            return string.Join(sep.ToString(), list.Take(max));
        }

        void ShowVariants(EmojiEntry e, Point screen)
        {
            var b = e.Parent ?? e;
            if (b.IsText || b.Skins == null) return;
            using (var vp = new VariantPicker(e))
            {
                var wa = Screen.FromPoint(screen).WorkingArea;
                vp.Location = new Point(Math.Min(screen.X, wa.Right - vp.Width - 4), Math.Min(screen.Y + 4, wa.Bottom - vp.Height - 4));
                if (vp.ShowDialog(this) == DialogResult.OK && vp.Result != null)
                {
                    ChooseEmoji(vp.Result, PasteMode.Auto);
                    return;
                }
            }
            if (Visible) { Activate(); _search.Box.Focus(); }
        }

        void TogglePin()
        {
            if (IsBrowsingHistoryFolder) return;
            if (HasMulti)
            {
                var pinnable = MultiItems().Where(x => !x.Sensitive && !(x is EmojiResult)).ToList();
                bool all = pinnable.All(x => x.Pinned);
                foreach (var x in pinnable) x.Pinned = !all;
                Changed();
                return;
            }
            var it = _history.SelectedItem as ClipItem;
            if (it == null || it.Sensitive || it is EmojiResult) return;
            it.Pinned = !it.Pinned;
            Changed();
        }

        readonly List<List<KeyValuePair<int, ClipItem>>> _deleteUndo = new List<List<KeyValuePair<int, ClipItem>>>();

        void PushUndoDelete(List<KeyValuePair<int, ClipItem>> removed)
        {
            if (removed == null || removed.Count == 0) return;
            foreach (var entry in removed)
                if (entry.Value.Sensitive) entry.Value.Reveal = false;
            _deleteUndo.Add(removed);
            if (_deleteUndo.Count > 20) _deleteUndo.RemoveAt(0);
        }

        void ProtectUndo(ClipItem item)
        {
            foreach (var batch in _deleteUndo) ProtectUndoBatch(batch, item);
        }

        internal static void ProtectUndoBatch(List<KeyValuePair<int, ClipItem>> batch, ClipItem item)
        {
            foreach (var entry in batch)
                if (entry.Value.Key == item.Key) entry.Value.ProtectUntil(item.Expires);
        }

        internal static void ExpireUndoBatch(List<KeyValuePair<int, ClipItem>> batch, DateTime now)
        {
            batch.RemoveAll(entry => !entry.Value.CanCopy(now));
        }

        internal void ExpireUndoSecrets()
        {
            var now = DateTime.Now;
            foreach (var batch in _deleteUndo) ExpireUndoBatch(batch, now);
            _deleteUndo.RemoveAll(batch => batch.Count == 0);
        }

        void UndoDelete()
        {
            ExpireUndoSecrets();
            if (_deleteUndo.Count == 0) return;
            var batch = _deleteUndo[_deleteUndo.Count - 1];
            _deleteUndo.RemoveAt(_deleteUndo.Count - 1);
            foreach (var kv in batch.OrderBy(x => x.Key))
            {
                if (_store.History.Contains(kv.Value)) continue;
                if (kv.Value.Sensitive)
                    foreach (var item in _store.History)
                        if (item.Key == kv.Value.Key && !item.Sensitive) item.ProtectUntil(kv.Value.Expires);
                if (_store.History.Any(h => h.Sensitive && h.Key == kv.Value.Key)) continue;
                int pos = Math.Max(0, Math.Min(kv.Key, _store.History.Count));
                _store.History.Insert(pos, kv.Value);
            }
            Changed();
            Toast.Show(I18n.T("Restaurado ✓"), batch.Count == 1 ? I18n.T("Item devolvido ao histórico.") : I18n.F("{0} itens devolvidos ao histórico.", batch.Count));
        }

        void DeleteSelected()
        {
            if (_tabs.Selected == TabHistory)
            {
                if (IsBrowsingHistoryFolder) return;
                if (HasMulti)
                {
                    var many = MultiItems().Where(x => !(x is EmojiResult)).ToList();
                    if (many.Count == 0) return;
                    if (!Confirm(I18n.F("Excluir os {0} itens selecionados?", many.Count))) return;
                    var removed = new List<KeyValuePair<int, ClipItem>>();
                    foreach (var x in many)
                    {
                        int i = _store.History.IndexOf(x);
                        if (i >= 0) removed.Add(new KeyValuePair<int, ClipItem>(i, x));
                    }
                    foreach (var x in many) _store.History.Remove(x);
                    PushUndoDelete(removed);
                    _history.ClearMulti();
                    Changed();
                    Toast.Show(I18n.F("{0} itens excluídos", many.Count), I18n.T("Pressione Ctrl+Z para desfazer."));
                    return;
                }
                var it = _history.SelectedItem as ClipItem;
                if (it == null || it is EmojiResult) return;
                int idx = _history.SelectedIndex;
                int storeIdx = _store.History.IndexOf(it);
                if (storeIdx >= 0) PushUndoDelete(new List<KeyValuePair<int, ClipItem>> { new KeyValuePair<int, ClipItem>(storeIdx, it) });
                _store.History.Remove(it);
                Changed();
                _history.SelectedIndex = idx;
                Toast.Show(I18n.T("Item excluído"), I18n.T("Pressione Ctrl+Z para desfazer."));
            }
            else
            {
                var sel = _templates.SelectedItem;
                if (sel is FolderRef) { DeleteFolder(((FolderRef)sel).Path); return; }
                var tp = sel as Template;
                if (tp == null) return;
                if (!Confirm(I18n.F("Excluir o modelo “{0}”?", tp.Name))) return;
                int idx = _templates.SelectedIndex;
                _store.Templates.Remove(tp);
                Changed();
                _templates.SelectedIndex = idx;
            }
        }

        void Changed()
        {
            Refilter(true);
            if (DataChanged != null) DataChanged();
        }

        T RunModal<T>(Func<T> f)
        {
            try { return f(); }
            finally { if (Visible) { Activate(); _search.Box.Focus(); } }
        }

        bool Confirm(string text, bool infoOnly = false) { return RunModal(() => DarkDialog.Confirm(this, text, infoOnly)); }
        string Prompt(string title, string label, string value) { return RunModal(() => DarkDialog.Prompt(this, title, label, value)); }

        void EditSelectedTemplate()
        {
            var sel = _templates.SelectedItem;
            if (sel is FolderRef) RenameFolder(((FolderRef)sel).Path);
            else if (sel is Template) EditTemplateDialog((Template)sel, null, null);
        }

        void SaveHistoryAsTemplate()
        {
            SaveClipAsTemplate(_history.SelectedItem as ClipItem);
        }

        public void SaveClipAsTemplate(ClipItem it)
        {
            if (it != null && it.Kind != ClipKind.Image && !it.Sensitive) EditTemplateDialog(null, it.Text, _store.Settings.LastFolder ?? "");
        }

        void EditTemplateDialog(Template tp, string initialText, string folder)
        {
            RunModal(() =>
            {
                using (var f = new TemplateEditor(_store, tp, initialText, folder ?? (tp != null ? tp.Folder : _folder)))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return 0;
                    if (tp == null) { tp = new Template(); _store.Templates.Add(tp); }
                    tp.Name = f.TemplateName; tp.Text = f.TemplateText; tp.Folder = f.TemplateFolder;
                    tp.Abbrev = f.TemplateAbbrev; tp.HotMods = f.TemplateHotMods; tp.HotKey = f.TemplateHotKey;
                    _store.EnsureFolder(tp.Folder);
                    _folder = tp.Folder;
                    _store.Settings.LastFolder = _folder;
                    if (_search.Box.Text.Length > 0) _search.Box.Text = "";
                    _tabs.Selected = TabTemplates;
                    Changed();
                    _templates.SelectedIndex = _templates.Items.IndexOf(tp);
                }
                return 0;
            });
        }

        void EditHistoryText()
        {
            EditClipItem(_history.SelectedItem as ClipItem);
        }

        public void EditClipItem(ClipItem it)
        {
            if (it == null || it.Kind != ClipKind.Text || (it.Sensitive && !it.Reveal)) return;
            bool pasteNow = false;
            string edited = RunModal(() =>
            {
                using (var f = new ClipEditorDialog(it.Text))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return null;
                    pasteNow = f.PasteAfter;
                    return f.EditedText;
                }
            });
            if (edited == null) return;
            if (edited != it.Text)
            {
                it.SetText(edited);
                _store.ProtectText(it, it.Source);
                _store.ProtectDuplicates(it);
                Changed();
                _history.SelectedIndex = _history.Items.IndexOf(it);
            }
            if (pasteNow)
            {
                if (PasteClip != null) PasteClip(it, PasteMode.Auto);
            }
        }

    }
}
