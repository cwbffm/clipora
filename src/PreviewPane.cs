using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace ClclModerno
{
    internal class FolderRef
    {
        public string Path;
        public FolderRef(string p) { Path = p; }
        public override bool Equals(object o) { var f = o as FolderRef; return f != null && f.Path == Path; }
        public override int GetHashCode() { return Path.GetHashCode(); }
    }

    internal class MultiSel
    {
        public List<ClipItem> Items;
        public MultiSel(List<ClipItem> i) { Items = i; }
    }

    /// <summary>Painel lateral que mostra o conteúdo completo do item selecionado.</summary>
    internal class PreviewPane : PaintedControl
    {
        public event Action<int> ToneChanged;
        public event Action<string> ActionClicked;
        public event Action<ClipItem> ImageOpen;
        Rectangle _imageRect, _zoomPillRect;
        bool _zoomHover;
        readonly List<DarkButton> _buttons = new List<DarkButton>();
        readonly Segmented _sep = new Segmented();
        public event Action SeparatorChanged;
        readonly SwatchPicker _tones = new SwatchPicker { Visible = false };
        object _item;
        Store _store;
        Image _full;
        ClipItem _fullFor;
        bool _loadingPreview;

        async void LoadImagePreview()
        {
            if (_loadingPreview || IsDisposed || !IsHandleCreated) return;
            var clip = _item as ClipItem;
            if (!ImagePreview.CanShow(clip) || ReferenceEquals(clip, _fullFor)) return;
            _fullFor = clip;
            _loadingPreview = true;
            try
            {
                var image = await Task.Run(() => ImagePreview.Create(clip, 1200, 1200));
                if (IsDisposed || !ReferenceEquals(_item, clip))
                {
                    if (image != null) image.Dispose();
                    _fullFor = null;
                    return;
                }
                _full = image;
                Invalidate();
            }
            finally
            {
                _loadingPreview = false;
                if (!ReferenceEquals(_item, clip)) LoadImagePreview();
            }
        }

        public PreviewPane(Store store)
        {
            _store = store;
            _tones.Colors = EmojiData.ToneColors;
            _tones.Names = I18n.TA(EmojiData.ToneNames);
            _tones.Height = Theme.S(28);
            _tones.Width = Theme.S(28 * 6 + 6 * 5);
            _tones.Tag = "surface";
            _tones.Changed += i => { if (ToneChanged != null) ToneChanged(i); };
            Controls.Add(_tones);
            _sep.Options = I18n.TA(new[] { "Linha", "2 linhas", "Espaço", ",", ";" });
            _sep.Tag = "surface";
            _sep.Visible = false;
            _sep.Changed += i => { _store.Settings.JoinSep = i; Invalidate(); if (SeparatorChanged != null) SeparatorChanged(); };
            Controls.Add(_sep);
            BackColor = Theme.Bg;
            I18n.Changed += OnLanguageChanged;
        }

        void OnLanguageChanged()
        {
            if (IsDisposed) return;
            _tones.Names = I18n.TA(EmojiData.ToneNames);
            _sep.Options = I18n.TA(new[] { "Linha", "2 linhas", "Espaço", ",", ";" });
            BuildActions(true);
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                I18n.Changed -= OnLanguageChanged;
                if (_full != null) { _full.Dispose(); _full = null; }
            }
            base.Dispose(disposing);
        }

        string _actionSig = "";

        public object Item
        {
            get { return _item; }
            set
            {
                bool same = ReferenceEquals(_item, value);
                _item = value;
                if (!same)
                {
                    if (_full != null) { _full.Dispose(); _full = null; }
                    _fullFor = null;
                    _imageRect = Rectangle.Empty;
                    _zoomPillRect = Rectangle.Empty;
                    _zoomHover = false;
                    LoadImagePreview();
                }
                var entry = value as EmojiEntry;
                var variants = entry == null ? null : (entry.Parent ?? entry).Skins;
                bool showTones = entry != null && !entry.IsText && variants != null && variants.Count > 0;
                _tones.Visible = showTones;
                bool isMulti = value is MultiSel;
                if (_sep.Visible != isMulti) _sep.Visible = isMulti;
                if (isMulti) _sep.Selected = _store.Settings.JoinSep;
                if (showTones) _tones.Selected = _store.Settings.SkinTone;
                BuildActions(false);
                if (!same || value is ClipItem || value is MultiSel) Invalidate();
            }
        }

        bool SingleActionRow { get { return (_item is ClipItem && !((ClipItem)_item).Sensitive) || _item is Template || (_item is EmojiEntry && ((EmojiEntry)_item).IsText); } }

        int ActionsHeight { get { return _buttons.Count == 0 ? 0 : (SingleActionRow ? Theme.S(42) : _buttons.Count > 1 ? Theme.S(42) + Theme.S(8) + Theme.S(34) : Theme.S(42)) + Theme.S(8); } }

        public void Rescale()
        {
            _tones.Height = Theme.S(28); _tones.Width = Theme.S(28 * 6 + 6 * 5);
            _bigIcon = null; _symBig = null; _symWide = null;
            BuildActions(true);
            Invalidate();
        }

        void BuildActions(bool force)
        {
            var spec = new List<string[]>();
            if (_item is MultiSel)
            {
                spec.Add(new[] { "paste", "Colar juntos", "p" });
                spec.Add(new[] { "copy", "Copiar juntos" });
                spec.Add(new[] { "pin", "Fixar" });
                spec.Add(new[] { "clearsel", "Limpar seleção" });
                spec.Add(new[] { "delete", "Excluir", "d" });
            }
            else if (SingleActionRow && _item is ClipItem)
            {
                spec.Add(new[] { "copy", "Copiar", "p" });
                spec.Add(new[] { "paste", "Colar" });
                spec.Add(new[] { "more", "⋯" });
            }
            else if (_item is ClipItem)
            {
                // como no design: Colar · Enter; embaixo Texto simples e Colar como… (fixar e excluir ficam na barra superior)
                var it = (ClipItem)_item;
                spec.Add(new[] { "paste", "Colar", "p" });
                if (it.Sensitive && !it.Reveal) { spec.Add(new[] { "reveal", "Mostrar" }); spec.Add(new[] { "more", "Mais…" }); }
                else if (it.Kind == ClipKind.Text) { spec.Add(new[] { "plain", "Texto simples" }); spec.Add(new[] { "pasteas", "Colar como…" }); }
                else if (ImagePreview.CanShow(it)) { spec.Add(new[] { "view", "Ampliar" }); spec.Add(new[] { "more", "Mais…" }); }
                else { spec.Add(new[] { "copy", "Copiar" }); spec.Add(new[] { "more", "Mais…" }); }
            }
            else if (_item is Template)
            {
                spec.Add(new[] { "edit", "Editar" });
                spec.Add(new[] { "paste", "Inserir", "p" });
                spec.Add(new[] { "more", "⋯" });
            }
            else if (_item is FolderRef)
            {
                spec.Add(new[] { "open", "Abrir pasta", "p" });
                spec.Add(new[] { "edit", "Renomear" });
                spec.Add(new[] { "move", "Mover…" });
                spec.Add(new[] { "delete", "Excluir", "d" });
            }
            else if (_item is EmojiEntry)
            {
                spec.Add(new[] { "paste", "Inserir", "p" });
                spec.Add(new[] { "copy", "Copiar" });
            }

            string sig = (SingleActionRow ? "1|" : "0|") + string.Join(";", spec.Select(s => s[0] + ":" + s[1]));
            if (!force && sig == _actionSig)
            {
                LayoutActions();
                return;
            }
            _actionSig = sig;
            SuspendLayout();
            foreach (var b in _buttons) { Controls.Remove(b); b.Dispose(); }
            _buttons.Clear();
            foreach (var sp in spec)
            {
                bool primary = sp.Length > 2 && sp[2] == "p";
                string label = I18n.T(sp[1]) + (primary && sp[0] == "paste" && !(_item is EmojiEntry) && !(_item is Template) ? "  ·  Enter" : "");
                var b = new DarkButton { Text = label, Primary = primary, Danger = sp.Length > 2 && sp[2] == "d", Font = Theme.Small, Tag = "surface", DesignStyle = true, Glyph = sp[0] == "paste" ? "\uE77F" : sp[0] == "plain" ? Theme.GDoc : sp[0] == "pasteas" ? "\uE81E" : "" };
                string id = sp[0];
                if (id == "copy") b.Glyph = "\uE8C8";
                if (id == "edit") b.Glyph = "\uE70F";
                if (id == "more") b.AccessibleName = I18n.T("Mais opções do item");
                b.Click += (s, e) => { if (ActionClicked != null) ActionClicked(id); };
                _buttons.Add(b);
                Controls.Add(b);
            }
            LayoutActions();
            ResumeLayout(false);
        }

        Rectangle CardRect()
        {
            if (Theme.Glass) return new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - Theme.S(4) - 1));
            int padR = Theme.S(10), padL = Theme.S(6);
            return new Rectangle(padL, 0, Math.Max(1, Width - padL - padR), Math.Max(1, Height - Theme.S(8)));
        }

        void LayoutActions()
        {
            var card = CardRect();
            int pad = Theme.S(16), mLeft = card.Left + pad, w = Math.Max(1, card.Width - pad * 2), h = Theme.S(34), gap = Theme.S(6);
            if (_buttons.Count == 0) { _tones.Location = new Point(mLeft, card.Bottom - pad - Theme.S(28)); return; }
            int y2 = card.Bottom - pad - h;
            var clip = _item as ClipItem;
            if (SingleActionRow && ImagePreview.CanShow(clip))
                y2 = Math.Min(y2, card.Top + Theme.S(88) + ImageBoxHeight(w));
            var character = _item as EmojiEntry;
            if (character != null)
                y2 = Math.Min(y2, card.Top + Theme.S(character.IsText ? 284 : 365));
            if (SingleActionRow)
            {
                int more = _buttons.Count == 3 ? Theme.S(32) : 0;
                int action = Math.Max(1, (w - more - gap * (_buttons.Count - 1)) / 2);
                _buttons[0].SetBounds(mLeft, y2, action, h);
                _buttons[1].SetBounds(mLeft + action + gap, y2, action, h);
                if (more > 0) _buttons[2].SetBounds(card.Right - pad - more, y2, more, h);
            }
            else if (_buttons.Count == 1) { _buttons[0].SetBounds(mLeft, card.Bottom - pad - Theme.S(42), w, Theme.S(42)); }
            else
            {
                int y1 = y2 - Theme.S(42) - Theme.S(8);
                // linha 1: ação principal (com o brilho embaixo); linha 2: as demais
                _buttons[0].SetBounds(mLeft, y1, w, Theme.S(42));
                var rest = _buttons.Skip(1).ToList();
                int bw = (w - gap * (rest.Count - 1)) / rest.Count;
                for (int i = 0; i < rest.Count; i++) rest[i].SetBounds(mLeft + i * (bw + gap), y2, i == rest.Count - 1 ? w - i * (bw + gap) : bw, h);
            }
            _tones.Width = Math.Min(w, Theme.S(198));
            int tonesY = character == null ? card.Bottom - pad - ActionsHeight - Theme.S(32)
                : y2 - Theme.S(42 + 8 + 34);
            _tones.Location = new Point(mLeft + (w - _tones.Width) / 2, Math.Max(card.Top + Theme.S(18), tonesY));
            _sep.SetBounds(mLeft, card.Bottom - pad - ActionsHeight - Theme.S(34) - Theme.S(6), w, Theme.S(32));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutActions();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var it = _item as ClipItem;
            bool overImg = ImagePreview.CanShow(it) && (_imageRect.Contains(e.Location) || _zoomPillRect.Contains(e.Location));
            Cursor = overImg ? Cursors.Hand : Cursors.Default;
            if (overImg != _zoomHover) { _zoomHover = overImg; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_zoomHover) { _zoomHover = false; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var it = _item as ClipItem;
            if (e.Button == MouseButtons.Left && ImagePreview.CanShow(it) && _zoomPillRect.Contains(e.Location) && ImageOpen != null)
                ImageOpen(it);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            var it = _item as ClipItem;
            if (ImagePreview.CanShow(it) && _imageRect.Contains(e.Location) && ImageOpen != null) ImageOpen(it);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            var card = CardRect();
            if (Theme.Glass) { if (!(FindForm() is IBackdropHost)) Theme.DrawGlassCard(g, card, Theme.Bg, null); } // na janela, o cartão translúcido é pintado no fundo (os botões ficam por cima dele)
            else Theme.FillAndDrawRound(g, Theme.Surface, Theme.Border, card, Theme.Sf(11), 1f);
            int pad = Theme.S(16);
            int divGap = _buttons.Count > 0 ? Theme.S(10) : 0;
            var area = new Rectangle(card.Left + pad, card.Top + pad, Math.Max(1, card.Width - pad * 2),
                Math.Max(1, card.Height - pad * 2 - ActionsHeight - divGap - (_tones.Visible ? Theme.S(60) : 0) - (_sep.Visible ? Theme.S(66) : 0)));

            if (_item == null)
            {
                int icSz = Theme.S(28);
                Theme.Glyph(g, "\uE890", new Rectangle(area.X, area.Y + area.Height / 2 - icSz - Theme.S(6), area.Width, icSz), Theme.Faint);
                TextRenderer.DrawText(g, I18n.T("Selecione um item para visualizar"), Theme.Small,
                    new Rectangle(area.X, area.Y + area.Height / 2 + Theme.S(2), area.Width, Theme.S(34)),
                    Theme.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
                return;
            }
            if (_item is MultiSel) DrawMulti(g, (MultiSel)_item, area);
            else if (_item is ClipItem) DrawClip(g, (ClipItem)_item, area);
            else if (_item is Template) DrawTemplate(g, (Template)_item, area);
            else if (_item is FolderRef) DrawFolder(g, ((FolderRef)_item).Path, area);
            else if (_item is EmojiEntry)
            {
                DrawEmoji(g, (EmojiEntry)_item, area);
                if (_tones.Visible) Theme.Text1(g, I18n.T("TOM DE PELE"), Theme.BadgeFont, Theme.Faint, new Rectangle(_tones.Left, _tones.Top - Theme.S(22), card.Width - pad * 2, Theme.S(18)));
            }
        }

        int Heading(Graphics g, string kicker, string title, Rectangle a)
        {
            string kText = kicker.ToUpperInvariant();
            var ksz = TextRenderer.MeasureText(g, kText, Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding);
            int kw = Math.Min(a.Width, ksz.Width + Theme.S(14));
            int kh = Theme.S(20);
            var kr = new Rectangle(a.X, a.Y, kw, kh);
            Theme.FillAndDrawRound(g, Theme.Selected, Color.FromArgb(130, Theme.Accent), kr, kh / 2f, 1f);
            TextRenderer.DrawText(g, kText, Theme.BadgeFont, kr, Theme.AccentText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int y = kr.Bottom + Theme.S(8);
            if (!string.IsNullOrEmpty(title))
            {
                TextRenderer.DrawText(g, title, Theme.UiBold, new Rectangle(a.X, y, a.Width, Theme.S(40)), Theme.Text,
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                y += Math.Min(Theme.S(40), TextRenderer.MeasureText(g, title, Theme.UiBold, new Size(a.Width, 0), TextFormatFlags.WordBreak).Height) + Theme.S(4);
            }
            return y + Theme.S(6);
        }

        void Body(Graphics g, string text, Rectangle r, bool mono)
        {
            if (r.Height < Theme.S(20)) return;
            using (var path = WStyle.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(12)))
            {
                using (var b = new SolidBrush(Theme.IsDark ? Color.FromArgb(150, 6, 8, 12) : Color.FromArgb(235, 248, 249, 251))) g.FillPath(b, path);
                using (var pen = new Pen(WStyle.Hairline, 1f)) g.DrawPath(pen, path);
            }
            var inner = Rectangle.Inflate(r, -Theme.S(14), -Theme.S(14));
            var ink = Theme.Blend(Theme.Text, Theme.SubText, 0.12f);
            if (mono && r.Width >= Theme.S(400))
            {
                // código não quebra no meio da expressão: cada linha fica numa linha, e a que não cabe termina em "…"
                // (na prévia estreita ele quebra, senão quase nada aparece)
                int lineH = TextRenderer.MeasureText(g, "Ag", Theme.Mono, Size.Empty, TextFormatFlags.NoPadding).Height;
                int y = inner.Y;
                var lines = text.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    bool last = y + lineH * 2 > inner.Bottom && i < lines.Length - 1;
                    string line = last ? "…" : lines[i];
                    TextRenderer.DrawText(g, line, Theme.Mono, new Rectangle(inner.X, y, inner.Width, lineH), ink,
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.ExpandTabs | TextFormatFlags.NoPadding);
                    y += lineH;
                    if (last || y + lineH > inner.Bottom) break;
                }
                return;
            }
            TextRenderer.DrawText(g, text, mono ? Theme.Mono : WStyle.Font(13f, false), inner, ink,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl | TextFormatFlags.ExpandTabs);
        }

        static bool LooksLikeCode(string s)
        {
            if (s == null) return false;
            int sym = s.Count(c => c == '{' || c == '}' || c == ';' || c == '<' || c == '>' || c == '=' || c == '(');
            return sym > 3 && sym > s.Length / 40;
        }

        void Meta(Graphics g, string text, Rectangle a)
        {
            TextRenderer.DrawText(g, text, WStyle.Font(12f, false), new Rectangle(a.X, a.Bottom - Theme.S(36), a.Width, Theme.S(36)), Theme.SubText,
                TextFormatFlags.WordBreak | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        /// <summary>Topo da prévia no estilo do design: "PRÉVIA", fichas (tipo, programa, quando) e um título opcional.</summary>
        int Chips(Graphics g, ClipItem it, string typeLabel, string title, Rectangle a)
        {
            WorkspaceSidebar.DrawSpaced(g, I18n.T("PRÉVIA"), WStyle.Font(11f, true), WStyle.Label, new Rectangle(a.X, a.Y, a.Width, Theme.S(16)));
            int x = a.X, y = a.Y + Theme.S(26), h = Theme.S(22);
            var f = WStyle.Font(11.5f, false);
            var chips = new List<KeyValuePair<string, Color>>();
            chips.Add(new KeyValuePair<string, Color>(WStyle.Nice(typeLabel), it.Type.Filter == "texto" ? Theme.Accent : it.Type.Color));
            if (!string.IsNullOrEmpty(it.Source)) chips.Add(new KeyValuePair<string, Color>(it.Source, Color.Empty));
            // o mesmo formato de tempo da lista ("50 min", "3 h")
            string when = WStyle.ShortAgo(it.Time);
            chips.Add(new KeyValuePair<string, Color>(when, Color.Empty));
            foreach (var chip in chips)
            {
                bool tinted = !chip.Value.IsEmpty;
                var cf = tinted ? WStyle.Font(11.5f, true) : f;
                int w = TextRenderer.MeasureText(g, chip.Key, cf, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(18);
                if (x + w > a.Right && x > a.X)
                {
                    if (ReferenceEquals(chip.Key, when)) break; // o tempo já aparece na lista: não ganha uma linha só para ele
                    x = a.X; y += h + Theme.S(6);
                }
                w = Math.Min(w, a.Width);
                var r = new RectangleF(x, y, w, h);
                using (var path = WStyle.Round(r, h / 2f))
                using (var b = new SolidBrush(tinted ? Color.FromArgb(Theme.IsDark ? 41 : 30, chip.Value) : (Theme.IsDark ? Color.FromArgb(15, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0))))
                    g.FillPath(b, path);
                Color ink = tinted ? (Theme.IsDark ? Theme.Blend(chip.Value, Color.White, 0.45f) : Theme.Blend(chip.Value, Color.Black, 0.3f)) : Theme.SubText;
                TextRenderer.DrawText(g, chip.Key, cf, Rectangle.Round(r), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                x += w + Theme.S(6);
            }
            y += h + Theme.S(12);
            if (!string.IsNullOrEmpty(title))
            {
                TextRenderer.DrawText(g, title, Theme.UiBold, new Rectangle(a.X, y, a.Width, Theme.S(40)), Theme.Text,
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                y += Math.Min(Theme.S(40), TextRenderer.MeasureText(g, title, Theme.UiBold, new Size(a.Width, 0), TextFormatFlags.WordBreak).Height) + Theme.S(8);
            }
            return y;
        }

        static int ImageBoxHeight(int width) { return Math.Max(Theme.S(72), (int)(width * .62)); }

        void DrawClip(Graphics g, ClipItem it, Rectangle a)
        {
            _imageRect = Rectangle.Empty;
            _zoomPillRect = Rectangle.Empty;
            string meta = I18n.F("Copiado em {0}", it.Time.ToString("dd/MM/yyyy HH:mm"));
            if (ImagePreview.CanShow(it))
            {
                LoadImagePreview();
                bool bitmap = it.Kind == ClipKind.Image;
                if (bitmap || _loadingPreview || _full != null)
                {
                    string dimText = bitmap ? it.ImageW + " × " + it.ImageH + " px"
                        : (_full != null ? it.Type.Label + " · " + _full.Width + " × " + _full.Height + " px" : it.Type.Label);
                    int y = a.Y + Theme.S(60);
                    string name = bitmap ? I18n.T("Imagem") : Path.GetFileName(it.Text);
                    Theme.Glyph(g, Theme.GImage, new Rectangle(a.X, a.Y, Theme.S(30), Theme.S(42)), Theme.AccentText);
                    Theme.Text1(g, name, WStyle.Font(18f, true), Theme.Text, new Rectangle(a.X + Theme.S(39), a.Y, Math.Max(1, a.Width - Theme.S(39)), Theme.S(27)));
                    Theme.Text1(g, dimText, Theme.Small, Theme.SubText, new Rectangle(a.X + Theme.S(39), a.Y + Theme.S(28), Math.Max(1, a.Width - Theme.S(39)), Theme.S(16)));
                    if (_full != null)
                    {
                        int boxH = Math.Min(ImageBoxHeight(a.Width), a.Bottom - y);
                        if (boxH >= Theme.S(36))
                        {
                            var box = new Rectangle(a.X, y, a.Width, boxH);
                            Theme.FillAndDrawRound(g, Theme.Bg, _zoomHover ? Theme.Accent : Theme.Border, box, Theme.Sf(9), 1f);
                            int innerW = Math.Max(1, box.Width - Theme.S(12)), innerH = Math.Max(1, box.Height - Theme.S(12));
                            float k = Math.Min((float)innerW / _full.Width, (float)innerH / _full.Height);
                            // permite ampliar imagens pequenas até 1.5x na prévia para melhor visualização
                            k = Math.Min(k, 1.5f);
                            int w = Math.Max(1, (int)(_full.Width * k)), h = Math.Max(1, (int)(_full.Height * k));
                            _imageRect = new Rectangle(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
                            var oldMode = g.InterpolationMode;
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(_full, _imageRect);
                            g.InterpolationMode = oldMode;
                            int pillSz = Theme.S(28);
                            _zoomPillRect = new Rectangle(box.Right - pillSz - Theme.S(8), box.Top + Theme.S(8), pillSz, pillSz);
                            Theme.FillAndDrawRound(g, Color.FromArgb(_zoomHover ? 225 : 175, Theme.Surface),
                                _zoomHover ? Theme.Accent : Theme.Border, _zoomPillRect, Theme.Sf(7), 1f);
                            Theme.Glyph(g, "\uE740", _zoomPillRect, _zoomHover ? Theme.AccentText : Theme.Text, Theme.IconSmall);
                        }
                    }
                    return;
                }
            }
            if (it.Kind == ClipKind.Files)
            {
                var files = it.Text.Split('\n');
                if (files.Length == 1)
                {
                    var file = files[0];
                    int iconSize = Theme.S(40);
                    ClipTypes.DrawIcon(g, it, it.Type, new Rectangle(a.X, a.Y, iconSize, iconSize));
                    int tx = a.X + iconSize + Theme.S(10), tw = Math.Max(1, a.Width - iconSize - Theme.S(10));
                    Theme.Text1(g, Path.GetFileName(file.TrimEnd('\\', '/')), Theme.UiBold, Theme.Text, new Rectangle(tx, a.Y + Theme.S(2), tw, Theme.S(20)));
                    ClipTypes.DrawBadge(g, it.Type, tx, a.Y + Theme.S(31));
                    int fieldY = a.Y + iconSize + Theme.S(14);
                    var infoBox = new Rectangle(a.X, fieldY, a.Width, Math.Max(Theme.S(60), a.Bottom - Theme.S(44) - fieldY));
                    Theme.FillAndDrawRound(g, Theme.Bg, Theme.Border, infoBox, Theme.Sf(9), 1f);
                    int iy = infoBox.Y + Theme.S(10), ix = infoBox.X + Theme.S(12), iw = Math.Max(1, infoBox.Width - Theme.S(24));
                    foreach (var field in new[] { new[] { I18n.T("LOCAL"), Path.GetDirectoryName(file) ?? file }, new[] { I18n.T("TIPO"), it.Type.Label + (Path.HasExtension(file) ? "  (" + Path.GetExtension(file) + ")" : "") } })
                    {
                        if (iy + Theme.S(40) > infoBox.Bottom) break;
                        Theme.Text1(g, field[0], Theme.BadgeFont, Theme.Faint, new Rectangle(ix, iy, iw, Theme.S(16)));
                        TextRenderer.DrawText(g, field[1], Theme.Small, new Rectangle(ix, iy + Theme.S(18), iw, Theme.S(34)), Theme.SubText, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                        iy += Theme.S(56);
                    }
                    Meta(g, meta, a);
                    return;
                }
                int y = Chips(g, it, files.Length == 1 ? it.Type.Label : I18n.F("{0} arquivos", files.Length), null, a);
                foreach (var f in files.Take(12))
                {
                    var ft = ClipTypes.OfFile(f);
                    var ic = ClipTypes.FileIcon(f);
                    if (ic != null) g.DrawImage(ic, a.X, y + Theme.S(4), Theme.S(20), Theme.S(20));
                    else Theme.Glyph(g, ft.Glyph, new Rectangle(a.X, y, Theme.S(20), Theme.S(28)), ft.Color);
                    Theme.Text1(g, Path.GetFileName(f.TrimEnd('\\')), Theme.Ui, Theme.Text, new Rectangle(a.X + Theme.S(26), y, a.Width - Theme.S(26), Theme.S(20)));
                    int bw = ClipTypes.DrawBadge(g, ft, a.X + Theme.S(26), y + Theme.S(27));
                    Theme.Text1(g, Path.GetDirectoryName(f) ?? "", Theme.Small, Theme.SubText, new Rectangle(a.X + Theme.S(32) + bw, y + Theme.S(18), a.Width - Theme.S(32) - bw, Theme.S(18)), TextFormatFlags.PathEllipsis);
                    y += Theme.S(42);
                    if (y > a.Bottom - Theme.S(80)) break;
                }
                Meta(g, meta, a);
                return;
            }
            var t = it.Text ?? "";
            if (it.Sensitive)
            {
                int mins = Math.Max(0, (int)Math.Ceiling((it.Expires - DateTime.Now).TotalMinutes));
                int ys = Chips(g, it, it.Pinned ? I18n.T("Sensível · fixado (não some)") : I18n.F("Sensível · some em {0} min", mins), I18n.T("Senha, token ou código"), a);
                Body(g, it.Reveal ? t : new string('•', Math.Min(24, Math.Max(8, t.Length))), new Rectangle(a.X, ys, a.Width, Theme.S(60)), true);
                Meta(g, I18n.T("Não é gravado em disco. Clique em Mostrar para ver."), a);
                return;
            }
            int lines = t.Split('\n').Length;
            var ty = it.Type;
            if (!ty.Swatch.IsEmpty)
            {
                int y0 = Chips(g, it, I18n.T("Cor"), t.Trim(), a);
                var sw = new Rectangle(a.X, y0, a.Width, Theme.S(120));
                Theme.FillRound(g, ty.Swatch, sw, Theme.Sf(10));
                Theme.DrawRound(g, Theme.Border, sw, Theme.Sf(10));
                var c = ty.Swatch;
                TextRenderer.DrawText(g, string.Format("HEX  #{0:X2}{1:X2}{2:X2}\nRGB  {0}, {1}, {2}", c.R, c.G, c.B), Theme.Mono, new Rectangle(a.X, sw.Bottom + Theme.S(12), a.Width, Theme.S(50)), Theme.Text, TextFormatFlags.NoPrefix);
                Meta(g, meta, a);
                return;
            }
            int top = Chips(g, it, ty.Label, null, a);
            Body(g, t.Length > 6000 ? t.Substring(0, 6000) : t, new Rectangle(a.X, top, a.Width, a.Bottom - Theme.S(30) - top), ty.Filter == "codigo");
            Meta(g, I18n.F("{0} linhas · {1} caracteres", lines, t.Length.ToString("N0")), a);
        }

        void DrawMulti(Graphics g, MultiSel ms, Rectangle a)
        {
            int imgs = ms.Items.Count(i => i.Kind == ClipKind.Image);
            int y = Heading(g, I18n.F("{0} itens selecionados", ms.Items.Count), I18n.T("Juntos, na ordem em que você selecionou"), a);
            string joined = _store.Join(ms.Items, true);
            Body(g, joined.Length > 6000 ? joined.Substring(0, 6000) : joined, new Rectangle(a.X, y, a.Width, a.Bottom - Theme.S(30) - y), false);
            Meta(g, (imgs > 0 ? imgs + " img · " : "") + I18n.T("Ctrl/Shift+clique ajusta a seleção"), a);
            if (_sep.Visible) Theme.Text1(g, I18n.T("SEPARADOR"), Theme.Small, Theme.SubText, new Rectangle(_sep.Left, _sep.Top - Theme.S(22), Width, Theme.S(20)));
        }

        void DrawTemplate(Graphics g, Template t, Rectangle a)
        {
            int y = Heading(g, I18n.T("Modelo") + (string.IsNullOrEmpty(t.Folder) ? "" : " · " + t.Folder.Replace("/", " › ")), t.Name, a);
            int footer = string.IsNullOrEmpty(t.Abbrev) ? Theme.S(48) : Theme.S(82);
            Body(g, t.Text ?? "", new Rectangle(a.X, y, a.Width, a.Bottom - footer - y), LooksLikeCode(t.Text));
            if (!string.IsNullOrEmpty(t.Abbrev))
            {
                var abr = new Rectangle(a.X, a.Bottom - Theme.S(72), a.Width, Theme.S(35));
                Theme.FillAndDrawRound(g, Theme.Surface2, Theme.Border, abr, Theme.Sf(8));
                Theme.Text1(g, I18n.T("Abreviação") + "  ·  " + t.Abbrev, Theme.Ui, Theme.Text, Rectangle.Inflate(abr, -Theme.S(10), 0));
            }
            bool vars = (t.Text ?? "").Contains("{");
            Meta(g, I18n.T(vars ? "Variáveis como {data}, {hora} e {area} são trocadas na hora de colar." : "Arraste o modelo até uma pasta, ou use Mover…"), a);
        }

        void DrawFolder(Graphics g, string path, Rectangle a)
        {
            int y = Heading(g, I18n.T("Pasta"), Store.LeafName(path), a);
            // cabeçalho: ícone em bloco + totais (contando o que está em subpastas)
            int tile = Theme.S(56);
            var tr = new Rectangle(a.X, y + Theme.S(8), tile, tile);
            Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 48 : 30, Theme.Pin), tr, Theme.Sf(14));
            if (_bigIcon == null) _bigIcon = new Font(Theme.Icon.FontFamily, Theme.Sf(30), GraphicsUnit.Pixel);
            TextRenderer.DrawText(g, Theme.GFolder, _bigIcon, tr, Theme.Pin, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var subs = _store.ChildFolders(path);
            var direct = _store.Templates.Where(t => (t.Folder ?? "") == path).ToList();
            int total = _store.CountIn(path);
            int tx = tr.Right + Theme.S(14), tw = Math.Max(1, a.Right - tx);
            string line1 = total == 1 ? I18n.T("1 modelo") : I18n.F("{0} modelos", total);
            string line2 = subs.Count == 0 ? I18n.T("Sem subpastas") : subs.Count == 1 ? I18n.T("1 pasta") : I18n.F("{0} pastas", subs.Count);
            TextRenderer.DrawText(g, line1, Theme.UiBold, new Rectangle(tx, tr.Y + Theme.S(8), tw, Theme.S(22)), Theme.Text, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, line2, Theme.Small, new Rectangle(tx, tr.Y + Theme.S(32), tw, Theme.S(20)), Theme.SubText, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            y = tr.Bottom + Theme.S(18);

            // conteúdo: subpastas e modelos em linhas, até onde couber
            int bottom = a.Bottom - Theme.S(44), rowH = Theme.S(34);
            if (subs.Count + direct.Count == 0)
            {
                TextRenderer.DrawText(g, I18n.T("Pasta vazia. Arraste modelos para cá."), Theme.Small, new Rectangle(a.X, y, a.Width, Theme.S(40)), Theme.Faint, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, I18n.T("CONTEÚDO"), Theme.BadgeFont, new Rectangle(a.X, y, a.Width, Theme.S(18)), Theme.Faint, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                y += Theme.S(22);
                var rows = subs.Select(f => new { Folder = true, Name = Store.LeafName(f), Hint = _store.CountIn(f).ToString() })
                    .Concat(direct.Select(t => new { Folder = false, Name = t.Name, Hint = "" })).ToList();
                int fit = Math.Max(1, (bottom - y) / rowH);
                bool more = rows.Count > fit;
                int shown = more ? Math.Max(0, fit - 1) : rows.Count;
                for (int i = 0; i < shown; i++)
                {
                    var rr = new Rectangle(a.X, y, a.Width, rowH - Theme.S(4));
                    Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 12 : 140, Theme.IsDark ? Color.White : Theme.DesktopCard), rr, Theme.Sf(8));
                    var ic = new Rectangle(rr.X + Theme.S(8), rr.Y, Theme.S(18), rr.Height);
                    Theme.Glyph(g, rows[i].Folder ? Theme.GFolder : Theme.GDoc, ic, rows[i].Folder ? Theme.Pin : Theme.AccentText, Theme.IconSmall);
                    int hx = rr.Right - Theme.S(10);
                    if (rows[i].Hint.Length > 0)
                    {
                        int hw = TextRenderer.MeasureText(rows[i].Hint, Theme.Small).Width;
                        hx -= hw;
                        TextRenderer.DrawText(g, rows[i].Hint, Theme.Small, new Rectangle(hx, rr.Y, hw, rr.Height), Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                        hx -= Theme.S(8);
                    }
                    Theme.Text1(g, rows[i].Name, Theme.Ui, Theme.Text, new Rectangle(ic.Right + Theme.S(8), rr.Y, Math.Max(1, hx - ic.Right - Theme.S(8)), rr.Height));
                    y += rowH;
                }
                if (more)
                    TextRenderer.DrawText(g, I18n.F("e mais {0}…", rows.Count - shown), Theme.Small, new Rectangle(a.X + Theme.S(8), y, a.Width, rowH - Theme.S(4)), Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            Meta(g, I18n.T("Duplo clique abre · solte modelos aqui para mover"), a);
        }

        void DrawEmoji(Graphics g, EmojiEntry e, Rectangle a)
        {
            int actionTop = _buttons.Count > 0 ? _buttons.Min(button => button.Top) : a.Bottom;
            int glyphSpace = Math.Min(a.Height, actionTop - a.Top - (_tones.Visible ? Theme.S(64) : 0));
            int size = Math.Max(1, Math.Min(Math.Min(Theme.S(150), a.Width), Math.Max(Theme.S(36), glyphSpace - Theme.S(72))));
            var r = new RectangleF(a.X + (a.Width - size) / 2f, a.Y + Theme.S(16), size, size);
            if (e.IsText)
            {
                Theme.FillAndDrawRound(g, Theme.Surface2, Theme.Border, new Rectangle(a.X, a.Y, a.Width, size + Theme.S(22)), Theme.Sf(10));
                bool wide = e.Char.Length > 2;
                if (_symBig == null) { _symBig = new Font("Segoe UI Symbol", Theme.Sf(72), GraphicsUnit.Pixel); _symWide = new Font("Segoe UI Symbol", Theme.Sf(26), GraphicsUnit.Pixel); }
                var f = wide ? _symWide : _symBig;
                TextRenderer.DrawText(g, e.Char, f, new Rectangle(a.X, (int)r.Y, a.Width, size), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            }
            else EmojiData.Draw(g, e, r);
            int y = (int)r.Bottom + Theme.S(16);
            TextRenderer.DrawText(g, Capital(EmojiData.DisplayName(e)), WStyle.Font(19f, true), new Rectangle(a.X, y, a.Width, Theme.S(44)), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            y += Theme.S(46);
            if (e.IsText)
            {
                int codeWidth = Math.Min(a.Width, TextRenderer.MeasureText(e.CodePoints, Theme.Small).Width + Theme.S(20));
                var code = new Rectangle(a.X + (a.Width - codeWidth) / 2, y, codeWidth, Theme.S(24));
                Theme.FillRound(g, Theme.Surface2, code, Theme.Sf(7));
                Theme.Text1(g, e.CodePoints, Theme.Small, Theme.SubText, code, TextFormatFlags.HorizontalCenter);
            }

        }

        static Font _bigIcon, _symBig, _symWide;

        static string Capital(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }
    }
}
