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
        // ---------------- Menus ----------------
        void ShowHistoryMenu(Point screen)
        {
            var it = _history.SelectedItem as ClipItem;
            if (it == null) return;
            _menu.Items.Clear();
            bool isDir = it.Kind == ClipKind.Files && it.HasLocalDir;
            if (isDir)
            {
                Add(_menu.Items, I18n.T("Abrir conteúdo da pasta"), () => OpenHistoryFolder(it), "Enter");
                Add(_menu.Items, I18n.T("Copiar pasta inteira"), CopyHistorySelection, "Ctrl+C");
                Add(_menu.Items, I18n.T("Colar pasta"), () => { if (PasteClip != null) PasteClip(it, PasteMode.Auto); });
            }
            else
            {
                Add(_menu.Items, I18n.T("Colar"), () => Choose(PasteMode.Auto), "Enter");
                Add(_menu.Items, I18n.T("Só copiar"), CopyHistorySelection, "Ctrl+C");
            }
            if (it.Sensitive)
                Add(_menu.Items, I18n.T(it.Reveal ? "Ocultar segredo" : "Mostrar segredo"), () => { it.Reveal = !it.Reveal; Refilter(true); });
            if (it.Kind == ClipKind.Text && (!it.Sensitive || it.Reveal))
                _menu.Items.Add(TransformMenu(() => it.Text, it));
            if (!IsBrowsingHistoryFolder)
            {
                if (!it.Sensitive) Add(_menu.Items, I18n.T(it.Pinned ? "Desafixar" : "Fixar no topo"), TogglePin, "Ctrl+P");
                if (it.Kind == ClipKind.Text && (!it.Sensitive || it.Reveal)) Add(_menu.Items, I18n.T("Editar texto…"), EditHistoryText, "F2");
                if (it.Kind != ClipKind.Image && !it.Sensitive) Add(_menu.Items, I18n.T("Salvar em Modelos…"), SaveHistoryAsTemplate, "Ctrl+S");
            }
            var txt = (it.Text ?? "").Trim();
            if (it.Kind == ClipKind.Text && !it.Sensitive && (txt.StartsWith("http://") || txt.StartsWith("https://") || txt.StartsWith("www.")) && !txt.Contains("\n"))
                Add(_menu.Items, I18n.T("Abrir link no navegador"), () =>
                {
                    Uri u;
                    string url = txt.StartsWith("www.") ? "https://" + txt : txt;
                    if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
                        Open(u.AbsoluteUri);
                });
            if (it.Kind == ClipKind.Files)
                Add(_menu.Items, I18n.T("Mostrar na pasta"), () => { var f = it.Text.Split('\n')[0].Trim().Replace("\"", ""); if (f.Length > 0 && !Store.IsRemotePath(f)) Open("explorer.exe", "/select,\"" + f + "\""); });
            if (ImagePreview.CanShow(it))
            {
                Add(_menu.Items, I18n.T("Ampliar"), () => RunModal(() => { using (var viewer = new ImageViewer(it)) viewer.ShowDialog(this); return 0; }));
                Add(_menu.Items, I18n.T("Extrair texto (OCR)"), () => RunOcrOnClip(it));
            }
            if (it.Kind == ClipKind.Image)
                Add(_menu.Items, I18n.T("Salvar imagem como…"), () => SaveImage(it));
            if (!IsBrowsingHistoryFolder)
            {
                Add(_menu.Items, I18n.T("Excluir"), DeleteSelected, "Del", true);
                _menu.Items.Add(new ToolStripSeparator());
                Add(_menu.Items, I18n.T("Limpar histórico (mantém fixados)"), () =>
                {
                    if (!Confirm(I18n.T("Apagar todo o histórico, exceto os itens fixados?"))) return;
                    if (FlushImages != null) FlushImages();
                    var removed = new List<KeyValuePair<int, ClipItem>>();
                    for (int i = 0; i < _store.History.Count; i++)
                        if (!_store.History[i].Pinned) removed.Add(new KeyValuePair<int, ClipItem>(i, _store.History[i]));
                    _store.History.RemoveAll(h => !h.Pinned);
                    PushUndoDelete(removed);
                    Changed();
                    if (removed.Count > 0) Toast.Show(I18n.T("Histórico limpo"), I18n.T("Pressione Ctrl+Z para desfazer."));
                }, null, true);
            }
            _menu.Show(screen);
        }

        void ShowTemplateMenu(Point screen)
        {
            var sel = _templates.SelectedItem;
            _menu.Items.Clear();
            if (sel is FolderRef)
            {
                var path = ((FolderRef)sel).Path;
                Add(_menu.Items, I18n.T("Abrir"), () => OpenFolder(path), "Enter");
                Add(_menu.Items, I18n.T("Renomear…"), () => RenameFolder(path), "Ctrl+E");
                Add(_menu.Items, I18n.T("Mover para…"), MoveSelectedWithPicker, "Ctrl+M");
                Add(_menu.Items, I18n.T("Excluir pasta…"), () => DeleteFolder(path), "Del", true);
            }
            else if (sel is Template)
            {
                var tp = (Template)sel;
                Add(_menu.Items, I18n.T("Colar"), () => Choose(PasteMode.Auto), "Enter");
                Add(_menu.Items, I18n.T("Só copiar"), () => Choose(PasteMode.CopyOnly), "Shift+Enter");
                _menu.Items.Add(TransformMenu(() => Store.ExpandTemplate(tp.Text, CurrentClipboardText())));
                Add(_menu.Items, I18n.T("Editar…"), () => EditTemplateDialog(tp, null, null), "Ctrl+E");
                Add(_menu.Items, I18n.T("Mover para pasta…"), MoveSelectedWithPicker, "Ctrl+M");
                var move = new ToolStripMenuItem(I18n.T("Mover rápido"));
                foreach (var f in new[] { "" }.Concat(_store.Folders))
                {
                    string target = f;
                    var mi = new ToolStripMenuItem(f.Length == 0 ? I18n.T("Modelos (raiz)") : f.Replace("/", " › ")) { Checked = (tp.Folder ?? "") == f };
                    mi.Click += (s, e) => BeginInvoke((Action)(() => MoveTemplate(tp, target)));
                    move.DropDownItems.Add(mi);
                }
                StyleDropDown(move);
                _menu.Items.Add(move);
                Add(_menu.Items, I18n.T("Duplicar"), () =>
                {
                    var c = new Template { Name = tp.Name + I18n.T(" (cópia)"), Text = tp.Text, Folder = tp.Folder };
                    _store.Templates.Insert(_store.Templates.IndexOf(tp) + 1, c);
                    Changed();
                });
                Add(_menu.Items, I18n.T("Excluir"), DeleteSelected, "Del", true);
            }
            _menu.Items.Add(new ToolStripSeparator());
            Add(_menu.Items, I18n.T("Novo modelo aqui…"), () => EditTemplateDialog(null, null, _folder), "Ctrl+N");
            Add(_menu.Items, I18n.T("Nova pasta aqui…"), NewFolder, "Ctrl+Shift+N");
            _menu.Show(screen);
        }

        internal Action FlushImages; // imagens ainda em codificação entram antes de limpar

        ToolStripMenuItem TransformMenu(Func<string> getText, ClipItem source = null)
        {
            var root = new ToolStripMenuItem(I18n.T("Colar como"));
            foreach (var t in Transforms.All)
            {
                if (t.Value == null) { root.DropDownItems.Add(new ToolStripSeparator()); continue; }
                var fn = t.Value;
                var mi = new ToolStripMenuItem(I18n.T(t.Key));
                mi.Click += (s, e) => BeginInvoke((Action)(() =>
                {
                    string result = fn(getText() ?? "");

                    if (source != null)
                    {
                        if (PasteClip != null) PasteClip(ClipItem.DerivedText(result, new[] { source }), PasteMode.Auto);
                    }
                    else if (PasteText != null) PasteText(result, PasteMode.Auto);
                }));
                root.DropDownItems.Add(mi);
            }
            StyleDropDown(root);
            return root;
        }

        static void StyleDropDown(ToolStripMenuItem mi)
        {
            var dd = (ToolStripDropDownMenu)mi.DropDown;
            dd.ShowImageMargin = false;
            dd.ShowCheckMargin = mi.DropDownItems.OfType<ToolStripMenuItem>().Any(x => x.Checked);
            dd.Padding = new Padding(Theme.S(4));
            dd.Renderer = new DarkMenuRenderer();
            dd.Font = Theme.Ui;
            dd.BackColor = Theme.Surface;
            dd.ForeColor = Theme.Text;
            dd.HandleCreated += (s, e) => Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true);
            dd.Opening += (s, e) => { dd.BackColor = Theme.Surface; dd.ForeColor = Theme.Text; if (dd.IsHandleCreated) Native.ApplyFrame(dd.Handle, Theme.IsDark, true, true); };
        }

        void Add(ToolStripItemCollection items, string text, Action a, string shortcut = null, bool danger = false)
        {
            var mi = new ToolStripMenuItem(text) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
            if (danger) mi.Tag = "danger";
            if (shortcut != null) mi.ShortcutKeyDisplayString = shortcut;
            mi.Click += (s, e) => BeginInvoke(a);
            items.Add(mi);
        }

        void Open(string target, string args = null)
        {
            try { if (args == null) Process.Start(target); else Process.Start(target, args); }
            catch (Exception ex) { Confirm(I18n.F("Não foi possível abrir: {0}", ex.Message), true); }
        }

        void RunOcrOnClip(ClipItem it)
        {
            if (it == null) return;
            if (it.ImagePng != null)
            {
                OcrService.CopyRecognizedText(() => OcrService.ExtractFromPng(it.ImagePng));
                return;
            }
            if (ImagePreview.CanShow(it))
            {
                OcrService.CopyRecognizedText(() =>
                {
                    using (var bmp = ImagePreview.Create(it, 2400, 2400))
                        return bmp != null ? OcrService.ExtractText(bmp) : "";
                });
            }
        }

        void SaveImage(ClipItem it)
        {
            RunModal(() =>
            {
                using (var d = new SaveFileDialog { Filter = I18n.T("Imagem PNG") + "|*.png", FileName = "imagem-" + it.Time.ToString("yyyy-MM-dd-HHmmss") + ".png" })
                    if (d.ShowDialog(this) == DialogResult.OK) File.WriteAllBytes(d.FileName, it.ImagePng);
                return 0;
            });
        }

        // ---------------- Desenho dos itens ----------------
        static string CardMeta(ClipItem it, ClipType type)
        {
            if (it.Sensitive)
            {
                int mins = Math.Max(0, (int)Math.Ceiling((it.Expires - DateTime.Now).TotalMinutes));
                return (string.IsNullOrEmpty(it.Source) ? "" : it.Source + " · ") + (it.Pinned ? I18n.T("fixado") : I18n.F("some em {0} min", mins)) + " · " + I18n.T("só na memória");
            }
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(it.Source)) parts.Add(it.Source);
            if (it.Kind == ClipKind.Image) parts.Add(it.ImageW + " × " + it.ImageH);
            else if (!type.Swatch.IsEmpty) parts.Add(string.Format("rgb({0}, {1}, {2})", type.Swatch.R, type.Swatch.G, type.Swatch.B));
            else if (it.Kind == ClipKind.Files)
            {
                var files = (it.Text ?? "").Split('\n');
                string dir = Path.GetDirectoryName(files[0]);
                if (!string.IsNullOrEmpty(dir)) parts.Add(dir);
            }
            else
            {
                int lines = it.LineCount;
                if (lines > 1) parts.Add(I18n.F("{0} linhas", lines));
            }
            parts.Add(TimeAgo(it.Time));
            return string.Join(" · ", parts);
        }

        void DrawHistoryItem(Graphics g, object o, Rectangle r, bool sel, bool hover, int index)
        {
            var it = (ClipItem)o;
            var type = it.Type;
            DrawListRow(g, r, sel, hover);
            var emojiResult = it as EmojiResult;
            if (emojiResult != null) { DrawEmojiResultRow(g, r, emojiResult, sel); return; }
            if (Theme.Compact)
            {
                Theme.Text1(g, (index + 1).ToString(), WStyle.Font(11.5f, false), Theme.SubText,
                    new Rectangle(r.Left + Theme.S(7), r.Top, Theme.S(23), r.Height), TextFormatFlags.Right);
                int compactTile = Math.Min(Theme.S(24), r.Height - Theme.S(4));
                if (compactTile > 0)
                    DrawHistoryTypeTile(g, it, type,
                        new Rectangle(r.Left + Theme.S(38), r.Top + (r.Height - compactTile) / 2, compactTile, compactTile),
                        r.Width >= Theme.S(540));
                HistoryColumns(g, r, it);
                return;
            }
            // linha do design: número, bloco do tipo, título e origem, fixado e há quanto tempo
            int x = r.Left + Theme.S(8);
            Theme.Text1(g, (index + 1).ToString(), WStyle.Font(12f, false), Theme.Faint, new Rectangle(x, r.Top, Theme.S(20), r.Height), TextFormatFlags.Right);
            x += Theme.S(30);
            int tile = Theme.S(34);
            var tileBox = new Rectangle(x, r.Top + (r.Height - tile) / 2, tile, tile);
            DrawHistoryTypeTile(g, it, type, tileBox, r.Width >= Theme.S(540));
            x = tileBox.Right + Theme.S(12);
            if (it.Kind == ClipKind.Image && !it.Sensitive && r.Width >= Theme.S(540))
            {
                var thumb = it.Thumb(Theme.S(56));
                if (thumb != null)
                {
                    var thumbBox = new Rectangle(x, r.Y + Theme.S(5), Theme.S(68), r.Height - Theme.S(10));
                    DrawHistoryThumb(g, thumb, thumbBox);
                    x = thumbBox.Right + Theme.S(10);
                }
            }

            string when = WStyle.ShortAgo(it.Time);
            var tf = WStyle.Font(12f, false);
            int timeW = TextRenderer.MeasureText(g, when, tf, Size.Empty, TextFormatFlags.NoPadding).Width;
            int right = r.Right - Theme.S(12);
            Theme.Text1(g, when, tf, Theme.SubText, new Rectangle(right - timeW - Theme.S(3), r.Top, timeW + Theme.S(6), r.Height), TextFormatFlags.NoPadding);
            right -= timeW + Theme.S(12);
            bool isDir = it.Kind == ClipKind.Files && it.HasLocalDir;
            if (isDir)
            {
                Theme.Glyph(g, "\uE76C", new Rectangle(right - Theme.S(14), r.Top, Theme.S(14), r.Height), Theme.SubText, Theme.IconSmall);
                right -= Theme.S(22);
            }
            if (it.Pinned)
            {
                int pin = Theme.S(14);
                WIcons.Draw(g, "pin", new Rectangle(right - pin, r.Top + (r.Height - pin) / 2, pin, pin), Theme.Accent);
                right -= pin + Theme.S(12);
            }
            int textW = Math.Max(1, right - x);
            int mid = r.Top + r.Height / 2;
            Theme.Text1(g, it.Preview, WStyle.Font(13.5f, sel), Theme.Text, new Rectangle(x, mid - Theme.S(19), textW, Theme.S(19)));
            Theme.Text1(g, RowMeta(it, type), WStyle.Font(12f, false), Theme.SubText, new Rectangle(x, mid + Theme.S(1), textW, Theme.S(18)));
        }

        /// <summary>Linha de emoji/símbolo injetado pela busca do histórico.</summary>
        void DrawEmojiResultRow(Graphics g, Rectangle r, EmojiResult it, bool sel)
        {
            int x = r.Left + Theme.S(8);
            int tile = Theme.S(34);
            var tileBox = new Rectangle(x + Theme.S(22), r.Top + (r.Height - tile) / 2, tile, tile);
            int right = r.Right - Theme.S(12);
            int mid = r.Top + r.Height / 2;
            string kind = I18n.T(it.IsSymbol ? "Símbolo" : "Emoji");
            var kf = WStyle.Font(12f, false);
            int kindW = TextRenderer.MeasureText(g, kind, kf, Size.Empty, TextFormatFlags.NoPadding).Width;
            Theme.Text1(g, kind, kf, Theme.SubText, new Rectangle(right - kindW - Theme.S(3), r.Top, kindW + Theme.S(6), r.Height), TextFormatFlags.NoPadding);
            right -= kindW + Theme.S(12);
            if (it.Entry != null) EmojiData.Draw(g, it.Entry, tileBox);
            else Theme.Text1(g, it.Text, WStyle.Font(16f, false), Theme.Text, tileBox, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int textW = Math.Max(1, right - tileBox.Right - Theme.S(12));
            int textX = tileBox.Right + Theme.S(12);
            string label = string.IsNullOrEmpty(it.Source) ? it.Text : it.Source;
            Theme.Text1(g, label, WStyle.Font(13.5f, sel), Theme.Text, new Rectangle(textX, mid - Theme.S(19), textW, Theme.S(19)));
            Theme.Text1(g, it.Text, WStyle.Font(12f, false), Theme.SubText, new Rectangle(textX, mid + Theme.S(1), textW, Theme.S(18)), TextFormatFlags.NoPadding);
        }

        /// <summary>Origem e detalhe do item (sem o horário, que fica à direita).</summary>
        static string RowMeta(ClipItem it, ClipType type)
        {
            if (it.Sensitive)
            {
                int mins = Math.Max(0, (int)Math.Ceiling((it.Expires - DateTime.Now).TotalMinutes));
                return (string.IsNullOrEmpty(it.Source) ? "" : it.Source + " · ") + (it.Pinned ? I18n.T("fixado") : I18n.F("some em {0} min", mins));
            }
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(it.Source)) parts.Add(it.Source);
            if (it.Kind == ClipKind.Image) parts.Add(it.ImageW + " × " + it.ImageH);
            else if (!type.Swatch.IsEmpty) parts.Add(string.Format("rgb({0}, {1}, {2})", type.Swatch.R, type.Swatch.G, type.Swatch.B));
            else if (it.Kind == ClipKind.Files)
            {
                var files = (it.Text ?? "").Split('\n');
                parts.Add(files.Length > 1 ? I18n.F("{0} arquivos", files.Length) : WStyle.Nice(type.Label));
            }
            else
            {
                parts.Add(WStyle.Nice(type.Label));
                int lines = it.LineCount;
                if (lines > 1) parts.Add(I18n.F("{0} linhas", lines));
            }
            return string.Join(" · ", parts);
        }

        static void DrawHistoryTypeTile(Graphics g, ClipItem it, ClipType type, Rectangle box, bool separateThumbnail)
        {
            if (it.Kind == ClipKind.Image && separateThumbnail)
            {
                Theme.FillRound(g, Theme.Surface2, box, Theme.Sf(7));
                Theme.Glyph(g, Theme.GImage, box, Theme.AccentText);
            }
            else WStyle.TypeTile(g, it, type, box);
        }

        void HistoryColumns(Graphics g, Rectangle r, ClipItem it)
        {
            int name = r.Left + Theme.S(71), time = r.Right - Theme.S(59);
            bool pinned = it != null && it.Pinned;
            bool isDir = it != null && it.Kind == ClipKind.Files && it.HasLocalDir;
            int end = time - Theme.S((pinned ? 22 : 8) + (isDir ? 18 : 0));
            bool showSource = r.Width >= Theme.S(540);
            int sourceX = end - Theme.S(142);
            if (showSource)
            {
                Theme.Text1(g, it == null ? I18n.T("Origem") : it.Source ?? "", Theme.Small, Theme.SubText,
                    new Rectangle(sourceX, r.Y, Theme.S(130), r.Height));
                end = sourceX - Theme.S(10);
            }
            if (it == null)
            {
                Theme.Text1(g, I18n.T("NOME"), Theme.BadgeFont, Theme.Faint, new Rectangle(name, r.Y, Math.Max(1, end - name), r.Height));
                Theme.Text1(g, I18n.T("HORA"), Theme.BadgeFont, Theme.Faint, new Rectangle(time, r.Y, Theme.S(52), r.Height), TextFormatFlags.Right);
                return;
            }
            if (showSource && it.Kind == ClipKind.Image && !it.Sensitive)
            {
                var thumb = it.Thumb(Theme.S(40));
                if (thumb != null)
                {
                    var box = new Rectangle(name, r.Y + Theme.S(5), Theme.S(51), r.Height - Theme.S(10));
                    DrawHistoryThumb(g, thumb, box);
                    name = box.Right + Theme.S(10);
                }
            }
            Theme.Text1(g, it.Preview, Theme.Ui, Theme.Text, new Rectangle(name, r.Y, Math.Max(1, end - name), r.Height));
            Theme.Text1(g, it.Time.ToString("HH:mm"), Theme.Small, Theme.SubText, new Rectangle(time, r.Y, Theme.S(52), r.Height), TextFormatFlags.Right);
            if (isDir) Theme.Glyph(g, "\uE76C", new Rectangle(time - Theme.S(18), r.Y, Theme.S(14), r.Height), Theme.SubText, Theme.IconSmall);
            if (pinned) Theme.Glyph(g, Theme.GPin, new Rectangle(time - Theme.S(isDir ? 34 : 18), r.Y, Theme.S(14), r.Height), Theme.Pin);
        }

        static void DrawHistoryThumb(Graphics g, Image thumb, Rectangle box)
        {
            var state = g.Save();
            try
            {
                using (var shape = Theme.Round(box, Theme.Sf(5)))
                {
                    g.SetClip(shape, CombineMode.Intersect);
                    g.DrawImage(thumb, box);
                }
            }
            finally { g.Restore(state); }
        }

        /// <summary>Fundo da linha: seleção com tinta do destaque e contorno fino, com divisórias discretas nas linhas inativas.</summary>
        static void DrawListRow(Graphics g, Rectangle r, bool sel, bool hover)
        {
            var row = new RectangleF(r.X + 1.5f, r.Y + 2.5f, r.Width - 3f, r.Height - 5f);
            if (row.Width <= 3 || row.Height <= 3) return;
            Color fill = sel ? Theme.Selected : hover ? Theme.Hover : Theme.Surface;
            Theme.FillAndDrawRound(g, fill, sel ? Theme.Accent : Theme.Border, row, Theme.Sf(9), sel ? Theme.Sf(1.4f) : 1f);
        }

        /// <summary>Cartão de cada linha de modelos: fundo suave sempre visível, destaque ao passar e ao selecionar.</summary>
        static void DrawTemplateCard(Graphics g, Rectangle r, bool sel, bool hover)
        {
            if (sel || hover)
            {
                var row = new RectangleF(r.X + 1.5f, r.Y + 1.5f, r.Width - 3f, r.Height - 3f);
                Theme.FillAndDrawRound(g, sel ? Theme.Selected : Theme.Hover, sel ? Theme.Accent : Theme.Border, row, Theme.Sf(7));
            }
            else if (r.Width > Theme.S(32))
                g.DrawLine(Theme.PenOf(Theme.Border), r.Left + Theme.S(8), r.Bottom - 1, r.Right - Theme.S(8), r.Bottom - 1);
        }

        /// <summary>"3 modelos · 1 pasta" para uma pasta (conta tudo que está dentro dela).</summary>
        string FolderSummary(string path)
        {
            string prefix = path + "/";
            int templates = _store.Templates.Count(t => t.Folder == path || (t.Folder ?? "").StartsWith(prefix, StringComparison.Ordinal));
            int folders = _store.ChildFolders(path).Count;
            if (templates == 0 && folders == 0) return I18n.T("Vazia");
            var parts = new List<string>();
            parts.Add(templates == 1 ? I18n.T("1 modelo") : I18n.F("{0} modelos", templates));
            if (folders > 0) parts.Add(folders == 1 ? I18n.T("1 pasta") : I18n.F("{0} pastas", folders));
            return string.Join(" · ", parts);
        }

        static string FirstLine(string text)
        {
            foreach (var line in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string t = line.Trim();
                if (t.Length > 0) return t.Length > 160 ? t.Substring(0, 160) : t;
            }
            return "";
        }

        void DrawTemplateItem(Graphics g, object o, Rectangle r, bool sel, bool hover, int index)
        {
            DrawTemplateCard(g, r, sel, hover);
            bool twoLines = r.Height >= Theme.S(48);
            int icon = Theme.S(twoLines ? 32 : 26);
            var box = new Rectangle(r.Left + Theme.S(12), r.Top + (r.Height - icon) / 2, icon, icon);
            int x = box.Right + Theme.S(12), right = r.Right - Theme.S(14);
            int lineH = Theme.S(20);
            var titleRect = twoLines ? new Rectangle(x, r.Y + r.Height / 2 - lineH, 0, lineH) : new Rectangle(x, r.Y, 0, r.Height);
            var subRect = new Rectangle(x, r.Y + r.Height / 2, 0, lineH);
            var folder = o as FolderRef;
            if (r.Width >= Theme.S(495))
            {
                int typeWidth = Theme.S(114);
                Theme.Text1(g, I18n.T(folder == null ? "Modelo" : "Pasta"), Theme.Small, Theme.SubText,
                    new Rectangle(right - typeWidth, r.Top, typeWidth - Theme.S(17), r.Height));
                right -= typeWidth;
            }
            if (folder != null)
            {
                Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 48 : 30, Theme.Pin), box, Theme.Sf(8));
                Theme.Glyph(g, Theme.GFolder, box, Theme.Pin);
                Theme.Glyph(g, Theme.GChevron, new Rectangle(right - Theme.S(16), r.Y, Theme.S(16), r.Height), sel || hover ? Theme.Text : Theme.Faint, Theme.IconSmall);
                int w = Math.Max(1, right - x - Theme.S(24));
                titleRect.Width = w; subRect.Width = w;
                Theme.Text1(g, Store.LeafName(folder.Path), Theme.UiBold, Theme.Text, titleRect);
                if (twoLines) Theme.Text1(g, FolderSummary(folder.Path), Theme.Small, Theme.SubText, subRect);
                return;
            }

            var template = (Template)o;
            Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 42 : 24, Theme.Accent), box, Theme.Sf(8));
            Theme.Glyph(g, Theme.GDoc, box, Theme.AccentText);
            string shortcut = template.HotKey == 0 ? "" : Settings.HotkeyToText(template.HotMods, template.HotKey);
            string hints = string.Join(" · ", new[] { shortcut, template.Abbrev }.Where(h => !string.IsNullOrEmpty(h)));
            if (hints.Length > 0 && right - x >= Theme.S(180))
            {
                int width = Math.Min((right - x) / 2, TextRenderer.MeasureText(hints, Theme.Small).Width + Theme.S(14));
                right -= width;
                var pr = new Rectangle(right, r.Y + (r.Height - Theme.S(24)) / 2, width, Theme.S(24));
                Theme.FillRound(g, Theme.Surface2, pr, Theme.Sf(7));
                Theme.DrawRound(g, Theme.Border, pr, Theme.Sf(7));
                TextRenderer.DrawText(g, hints, Theme.Small, pr, Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                right -= Theme.S(12);
            }
            string name = template.Name;
            if (_search.Box.Text.Length > 0 && !string.IsNullOrEmpty(template.Folder))
                name = template.Folder.Replace("/", " › ") + " · " + name;
            int tw = Math.Max(1, right - x);
            titleRect.Width = tw; subRect.Width = tw;
            Theme.Text1(g, name, sel ? Theme.UiBold : Theme.Ui, Theme.Text, titleRect);
            if (twoLines) Theme.Text1(g, FirstLine(template.Text), Theme.Small, Theme.SubText, subRect);
        }

        public static string TimeAgo(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalSeconds < 60) return I18n.T("agora");
            if (d.TotalMinutes < 60) return I18n.F("há {0} min", (int)d.TotalMinutes);
            if (d.TotalHours < 24 && t.Date == DateTime.Today) return I18n.F("há {0} h", (int)d.TotalHours);
            if (t.Date == DateTime.Today.AddDays(-1)) return I18n.F("ontem, {0}", t.ToString("HH:mm"));
            return t.ToString("dd/MM HH:mm");
        }
    }
}
