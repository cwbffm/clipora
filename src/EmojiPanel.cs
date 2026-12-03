using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Painel de emojis e símbolos do menu compacto (Alt+C) — Conceito 1 (Trilho Direito Inteligente):
    /// - Trilho esquerdo: categorias
    /// - Centro: barra de busca de fora a fora + grade quadrada limpa
    /// - Trilho direito contínuo (pintado direto no painel, sem recortes escuros):
    ///   Emojis / Símbolos no topo + 6 tons de pele diretos (1 clique) + ★ Favoritos na base
    /// - Rodapé limpo apenas com a descrição do emoji/símbolo
    /// </summary>
    internal class EmojiPanel : Control, IBackdropHost
    {
        readonly GlassSurface _glass = new GlassSurface();
        /// <summary>No Alt+C o painel é a própria superfície de acrílico (fundo desfocado + placa translúcida).</summary>
        public Bitmap Backdrop { get { return Theme.Glass ? _glass.Get(this) : null; } }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            Tag = Theme.Glass ? "glass" : null;
            _category.BackColor = Theme.Glass ? Color.Transparent : Theme.Surface;
            if (Visible && IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed && Visible) _glass.Capture(this); }));
            else _glass.Drop();
        }

        internal static Color Graphite { get { return Theme.Surface; } }
        internal static Color Ink { get { return Theme.Text; } }
        internal static Color Muted { get { return Theme.SubText; } }
        internal static Color FocusColor { get { return Theme.Accent; } }
        readonly Store _store;
        readonly SearchBox _search = new SearchBox(true) { Placeholder = I18n.T("Buscar emoji ou símbolo…"), SuppressNativeCue = true };
        readonly EmojiCategoryBar _cats = new EmojiCategoryBar { Vertical = true };
        readonly EmojiGrid _grid = new EmojiGrid();
        readonly Label _category = new Label { AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        readonly Label _prompt;
        readonly ToolTip _railTip = new ToolTip();
        List<int> _catToSection = new List<int>();
        string _basket = "";
        EmojiEntry _hovered;
        int _filter; // 0 = Emojis, 1 = Símbolos
        int _tone;
        int _categoryWidth;
        bool _showCategories;
        int _headerH, _footerH, _rightRailW;
        string _railHover = "";
        readonly List<KeyValuePair<Rectangle, string>> _railHits = new List<KeyValuePair<Rectangle, string>>();

        /// <summary>Texto escolhido para colar (um ou vários emojis/símbolos).</summary>
        public event Action<string> Insert;
        /// <summary>Pede para fechar o menu inteiro (Esc).</summary>
        public event Action CloseRequested;
        public event Action ToneChanged;

        public EmojiPanel(Store store, float sc, int filter, Size workingSize)
        {
            _store = store;
            _filter = filter == 2 ? 1 : 0;
            _tone = Math.Max(0, Math.Min(EmojiData.ToneColors.Length - 1, _store.Settings.SkinTone));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Graphite;
            sc = Math.Max(0.85f, Math.Min(1.15f, sc));
            Func<float, int> px = v => Theme.S((int)Math.Round(v * sc));

            int panelW = Math.Max(Theme.S(390), Math.Min(px(450), (int)(workingSize.Width * 0.36)));
            int panelH = Math.Max(Theme.S(360), Math.Min(px(475), (int)(workingSize.Height * 0.68)));
            Size = new Size(panelW, panelH);

            _grid.CellLogical = panelW < Theme.S(410) ? 38 : 42;
            _grid.PickerStyle = true;
            _grid.ShowHeaders = true;
            _grid.BackColor = Theme.Surface;

            int pad = Theme.S(8);
            _headerH = _search.Height + pad * 2;
            _footerH = Theme.S(34);
            _rightRailW = Theme.S(46);

            _search.Placeholder = I18n.T("Buscar emoji ou símbolo…");
            _prompt = new Label { Text = _search.Placeholder, Tag = "searchCue", AutoSize = false, BackColor = _search.Box.BackColor, ForeColor = Muted, Font = Theme.Ui, TextAlign = ContentAlignment.MiddleLeft };
            _search.Controls.Add(_prompt);
            _prompt.BringToFront();
            _prompt.Bounds = _search.Box.Bounds;
            _search.Resize += (o, e) => _prompt.Bounds = _search.Box.Bounds;
            _prompt.Click += (o, e) => FocusSearch();
            _search.MouseDown += (o, e) => FocusSearch();
            _search.Box.GotFocus += (o, e) => _prompt.Visible = false;
            _search.Box.LostFocus += (o, e) => _prompt.Visible = _search.Box.TextLength == 0;
            _search.Box.TextChanged += (o, e) => _prompt.Visible = !_search.Box.Focused && _search.Box.TextLength == 0;

            _category.Font = Theme.Small;
            _category.ForeColor = Theme.SubText;
            _category.BackColor = Theme.Surface;
            Controls.AddRange(new Control[] { _search, _cats, _grid, _category });

            _search.Box.TextChanged += (s, e) => Rebuild(false);
            _search.Box.KeyDown += OnKey;
            _categoryWidth = Theme.S(46);
            _cats.ResizeRequested += width =>
            {
                _categoryWidth = EmojiCategoryBar.RequestedWidth(width, Width - _rightRailW - Theme.S(146));
                LayoutCatalog();
            };
            _cats.Picked += i => { if (i < _catToSection.Count) _grid.ScrollToSection(_catToSection[i]); UpdateCategory(); FocusSearch(); };
            _grid.SectionChanged += s =>
            {
                int c = 0;
                for (int i = 0; i < _catToSection.Count; i++) if (_catToSection[i] <= s) c = i;
                _cats.Current = c;
                UpdateCategory();
            };
            _grid.HoverChanged += em => { _hovered = em; Invalidate(new Rectangle(0, Height - _footerH, Width, _footerH)); };
            _grid.Chosen += PickEmoji;
            EmojiData.AtlasReady += RefreshAtlas;
            Rebuild(false);
        }

        void RefreshAtlas() { if (!IsDisposed && Visible) Invalidate(true); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                EmojiData.AtlasReady -= RefreshAtlas;
                _railTip.Dispose();
                _glass.Dispose();
            }
            base.Dispose(disposing);
        }

        string HitRail(Point p)
        {
            for (int i = 0; i < _railHits.Count; i++)
                if (_railHits[i].Key.Contains(p)) return _railHits[i].Value;
            return "";
        }

        string TipForRail(string id)
        {
            if (id == "mode:0") return I18n.T("Emojis");
            if (id == "mode:1") return I18n.T("Símbolos");
            if (id == "fav") return I18n.T("Favoritos");
            if (id.StartsWith("tone:"))
            {
                int idx = int.Parse(id.Substring(5));
                if (idx >= 0 && idx < EmojiData.ToneNames.Length) return I18n.T(EmojiData.ToneNames[idx]);
            }
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = HitRail(e.Location);
            if (h != _railHover)
            {
                _railHover = h;
                Cursor = h.Length > 0 ? Cursors.Hand : Cursors.Default;
                _railTip.SetToolTip(this, TipForRail(h));
                Invalidate(new Rectangle(Width - _rightRailW, 0, _rightRailW, Height));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_railHover.Length > 0)
            {
                _railHover = "";
                Cursor = Cursors.Default;
                Invalidate(new Rectangle(Width - _rightRailW, 0, _rightRailW, Height));
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            string id = HitRail(e.Location);
            if (id == "mode:0" || id == "mode:1")
            {
                int next = id == "mode:1" ? 1 : 0;
                if (_filter != next) { _filter = next; Rebuild(false); }
                FocusSearch();
            }
            else if (id.StartsWith("tone:"))
            {
                ApplyTone(int.Parse(id.Substring(5)));
            }
            else if (id == "fav")
            {
                ToggleOrJumpFavorite();
            }
        }

        void ToggleOrJumpFavorite()
        {
            if (_filter != 0) { _filter = 0; Rebuild(false); FocusSearch(); return; }
            var st = _store.Settings;
            var sel = _hovered ?? _grid.SelectedEmoji;
            if (!string.IsNullOrEmpty(st.FavEmojis) && _catToSection.Count > 0 && (sel == null || sel.IsText))
            {
                int favorites = _cats.Names.IndexOf(I18n.T("Favoritos"));
                if (favorites >= 0) _grid.ScrollToSection(_catToSection[favorites]);
                FocusSearch();
                return;
            }
            if (sel != null && !sel.IsText)
            {
                var key = (sel.Parent ?? sel).Char;
                var favs = (st.FavEmojis ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if (!favs.Remove(key)) favs.Insert(0, key);
                st.FavEmojis = string.Join("|", favs.Take(24));
                if (ToneChanged != null) ToneChanged();
                Rebuild(true);
            }
            FocusSearch();
        }

        void PickEmoji(EmojiEntry entry)
        {
            if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) AddToBasket(entry);
            else Commit(entry);
        }

        internal void SelectTone(int tone)
        {
            _tone = Math.Max(0, Math.Min(EmojiData.ToneColors.Length - 1, tone));
            Invalidate(new Rectangle(Width - _rightRailW, 0, _rightRailW, Height));
        }

        void ApplyTone(int tone)
        {
            _tone = Math.Max(0, Math.Min(EmojiData.ToneColors.Length - 1, tone));
            _store.Settings.SkinTone = _tone;
            if (ToneChanged != null) ToneChanged();
            Rebuild(true);
            FocusSearch();
        }

        public void FocusSearch()
        {
            if (!_search.Box.Focused) _search.Box.Focus();
            _search.Box.SelectionStart = _search.Box.Text.Length;
        }

        public void SetFilter(int f)
        {
            int next = f == 2 ? 1 : 0;
            if (_filter != next) { _filter = next; Rebuild(false); }
        }

        public void SetQuery(string q) { _search.Box.Text = q; FocusSearch(); }

        void OnKey(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: if (_search.Box.Text.Length > 0 && !e.Alt) return; _grid.Step(-1, 0); break;
                case Keys.Right: if (_search.Box.Text.Length > 0 && !e.Alt) return; _grid.Step(1, 0); break;
                case Keys.Up: _grid.Step(0, -1); break;
                case Keys.Down: _grid.Step(0, 1); break;
                case Keys.Tab: _filter = 1 - _filter; Rebuild(false); break;
                case Keys.Escape:
                    if (_search.Box.Text.Length > 0) _search.Box.Text = "";
                    else if (CloseRequested != null) CloseRequested();
                    break;
                case Keys.Enter:
                    var sel = _grid.SelectedEmoji;
                    if (e.Shift) { if (sel != null) AddToBasket(sel); }
                    else if (sel != null || _basket.Length > 0) Commit(sel);
                    break;
                default: return;
            }
            e.Handled = true; e.SuppressKeyPress = true;
        }

        void AddToBasket(EmojiEntry e)
        {
            Remember(e);
            _basket += e.Char;
            Invalidate(new Rectangle(0, Height - _footerH, Width, _footerH));
            FocusSearch();
        }

        void Commit(EmojiEntry e)
        {
            if (e != null) Remember(e);
            var text = _basket + (e != null ? e.Char : "");
            _basket = "";
            if (text.Length > 0 && Insert != null) Insert(text);
        }

        void Remember(EmojiEntry e)
        {
            var st = _store.Settings;
            if (e.IsText) st.RecentSymbols = Push(st.RecentSymbols, e.Char, '\u001F', 30);
            else st.RecentEmojis = Push(st.RecentEmojis, e.Char, '|', 36);
        }

        static string Push(string raw, string value, char sep, int max)
        {
            var list = (raw ?? "").Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries).ToList();
            list.Remove(value);
            list.Insert(0, value);
            return string.Join(sep.ToString(), list.Take(max));
        }

        bool _waitingForEmojiIndex;
        async void FinishCatalogLoad()
        {
            _waitingForEmojiIndex = true;
            try { await EmojiData.PrepareIndexAsync(); }
            catch
            {
                if (!IsDisposed)
                {
                    _grid.EmptyText = I18n.T("Nada encontrado");
                    _grid.Invalidate();
                }
                return;
            }
            finally { _waitingForEmojiIndex = false; }
            if (!IsDisposed) Rebuild(false);
        }

        /// <summary>Monta as seções da grade conforme a busca e o filtro.</summary>
        void Rebuild(bool keep)
        {
            EmojiData.Prewarm();
            EmojiData.Touch();
            if (!EmojiData.Loaded)
            {
                _showCategories = false;
                _cats.Visible = false;
                _grid.EmptyText = I18n.T("Carregando…");
                LayoutCatalog();
                if (!_waitingForEmojiIndex) FinishCatalogLoad();
                return;
            }
            var st = _store.Settings;
            _tone = Math.Max(0, Math.Min(EmojiData.ToneColors.Length - 1, st.SkinTone));
            bool wantE = _filter == 0, wantS = _filter == 1;

            string q = (_search.Box.Text ?? "").Trim();
            var sections = new List<EmojiSection>();
            var icons = new List<EmojiEntry>();
            var names = new List<string>();
            var headings = new Dictionary<int, string>();
            _catToSection = new List<int>();

            if (q.Length > 0)
            {
                if (wantE) { var h = EmojiData.Search(q, _tone, true); if (h.Count > 0) sections.Add(new EmojiSection { Title = "Emojis", Items = h }); }
                if (wantS)
                {
                    var hits = SymbolData.Search(q);
                    var plain = hits.Where(x => !SymbolData.IsKaomoji(x.Char)).ToList();
                    var wide = hits.Where(x => SymbolData.IsKaomoji(x.Char)).ToList();
                    if (plain.Count > 0) sections.Add(new EmojiSection { Title = I18n.T("Símbolos"), Items = plain });
                    if (wide.Count > 0) sections.Add(new EmojiSection { Title = "Kaomoji", Items = wide, Wide = true });
                }
            }
            else
            {
                if (wantE)
                {
                    foreach (var section in EmojiData.Browse(st))
                    {
                        var icon = section.SingleRow && section.Title == I18n.T("Recentes") ? null :
                            section.SingleRow ? new EmojiEntry { Char = "★", IsText = true } : section.Items.FirstOrDefault();
                        Cat(sections, icons, names, icon, section.Title);
                        sections.Add(section);
                    }
                    var variants = EmojiData.All.Where(e => e.Skins != null)
                        .SelectMany(e => new[] { e }.Concat(e.Skins)).GroupBy(e => e.Char).Select(g => g.First()).ToList();
                    if (variants.Count > 0) sections.Add(new EmojiSection { Title = I18n.T("Variações de tom"), Items = variants });
                }
                if (wantS)
                {
                    var recent = SymbolData.RecentSection(st);
                    recent.SingleRow = false;
                    Cat(sections, icons, names, null, recent.Title);
                    sections.Add(recent);
                    foreach (var s in SymbolData.GroupedSections(headings, sections.Count))
                    {
                        Cat(sections, icons, names, SymbolData.CategoryIcon(s), s.Title);
                        sections.Add(s);
                    }
                }
            }

            _showCategories = q.Length == 0 && icons.Count > 0;
            _cats.Visible = _showCategories;
            _cats.Icons = icons;
            _cats.Names = names;
            _cats.GroupHeadings = new Dictionary<int, string>(); // sem títulos de grupo: todas as categorias sempre à vista
            if (!keep) _cats.Current = 0;
            LayoutCatalog();
            _grid.BackColor = Theme.Surface;
            _grid.EmptyText = I18n.T("Nada encontrado");
            _grid.SetSections(sections, keep);
        }

        void LayoutCatalog()
        {
            bool showCats = _showCategories;
            int pad = Theme.S(8);
            int contentBottom = Math.Max(_headerH + Theme.S(80), Height - _footerH);
            _cats.ShowNames = _categoryWidth >= Theme.S(146);
            _cats.PreferTwoColumns = _filter == 1;
            int railW = _categoryWidth;
            if (!_cats.ShowNames) railW = Math.Min(Math.Max(Theme.S(46), Width - _rightRailW - Theme.S(200)), _cats.CompactWidthFor(contentBottom, true)); // recolhida: todos os ícones à vista
            int centerX = showCats ? railW : 0;
            int centerW = Math.Max(1, Width - _rightRailW - centerX);
            _cats.SetBounds(0, 0, centerX, contentBottom);
            _cats.Invalidate();
            _search.SetBounds(centerX + pad, pad, Math.Max(1, centerW - pad * 2), _search.Height);
            int gridTop = _headerH;
            _category.Visible = showCats && !_cats.ShowNames;
            if (_category.Visible)
            {
                _category.SetBounds(centerX + pad, gridTop, Math.Max(1, centerW - pad * 2), Theme.S(22));
                gridTop += _category.Height;
                UpdateCategory();
            }
            _grid.SetBounds(centerX, gridTop, centerW, Math.Max(Theme.S(60), contentBottom - gridTop));
            Invalidate();
        }

        void UpdateCategory()
        {
            int i = _cats.Current;
            _category.Text = i >= 0 && i < _cats.Names.Count ? _cats.Names[i] : "";
        }

        void Cat(List<EmojiSection> sections, List<EmojiEntry> icons, List<string> names, EmojiEntry icon, string name)
        {
            icons.Add(icon); names.Add(name); _catToSection.Add(sections.Count);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            bool acrylic = Fill.HasBackdrop(this); // no vidro: o acrílico aparece por trás
            if (acrylic) Fill.Bg(this, g, Theme.Surface); else g.Clear(Theme.Surface);
            Theme.DrawDesktopTint(g, ClientRectangle, 90f);
            Theme.Smooth(g);
            int contentBottom = Math.Max(_headerH + Theme.S(80), Height - _footerH);
            int railX = Width - _rightRailW;
            int leftX = _cats.Width > 0 && _cats.Visible ? _cats.Right : 0;

            // 1. Trilho direito contínuo (sem caixas pretas recortadas) seguindo o tema aplicado
            var railRect = new Rectangle(railX, 0, _rightRailW, contentBottom);
            if (railRect.Width > 0 && railRect.Height > 0)
            {
                Color topTint = Theme.Blend(Theme.Surface, Theme.Accent, Theme.IsDark ? 0.08f : 0.06f);
                using (var br = new LinearGradientBrush(railRect, topTint, Theme.Surface, 90f))
                    g.FillRectangle(br, railRect);
            }

            _railHits.Clear();
            int cx = railX + _rightRailW / 2;
            int btnSz = Theme.S(32);
            int y = Theme.S(10);

            // Botão Emojis + Símbolos (empilhados no topo do trilho direito)
            string[] modeGlyphs = { "", "" };
            for (int m = 0; m < 2; m++)
            {
                string id = "mode:" + m;
                var r = new Rectangle(cx - btnSz / 2, y, btnSz, btnSz);
                _railHits.Add(new KeyValuePair<Rectangle, string>(r, id));
                bool active = _filter == m, hov = _railHover == id;
                Theme.DrawNavigationSelection(g, r, active, hov);

                Theme.Glyph(g, modeGlyphs[m], r, active ? Theme.AccentText : (hov ? Theme.Text : Theme.SubText));
                y += btnSz + Theme.S(6);
            }

            // Tons de pele diretos (1 clique) + ★ Favoritos no fundo (no modo Emojis)
            if (_filter == 0)
            {
                y += Theme.S(4);
                g.DrawLine(Theme.PenOf(Theme.Border), railX + Theme.S(11), y, Width - Theme.S(11), y);
                y += Theme.S(12);

                int dotSz = Theme.S(15);
                int hitSz = Theme.S(24);
                int step = Theme.S(25);
                for (int i = 0; i < EmojiData.ToneColors.Length; i++)
                {
                    string id = "tone:" + i;
                    var hr = new Rectangle(cx - hitSz / 2, y - (hitSz - dotSz) / 2, hitSz, hitSz);
                    _railHits.Add(new KeyValuePair<Rectangle, string>(hr, id));
                    var dr = new RectangleF(cx - dotSz / 2f, y, dotSz, dotSz);
                    if (i == _tone)
                    {
                        var ring = RectangleF.Inflate(dr, Theme.Sf(3f), Theme.Sf(3f));
                        using (var p = new Pen(Theme.Accent, Theme.Sf(2.2f))) g.DrawEllipse(p, ring);
                    }
                    else if (_railHover == id)
                    {
                        var ring = RectangleF.Inflate(dr, Theme.Sf(2.5f), Theme.Sf(2.5f));
                        using (var p = new Pen(Theme.Border, Theme.Sf(1.5f))) g.DrawEllipse(p, ring);
                    }
                    g.FillEllipse(Theme.BrushOf(EmojiData.ToneColors[i]), dr);
                    g.DrawEllipse(Theme.PenOf(Color.FromArgb(Theme.IsDark ? 55 : 70, Theme.IsDark ? Color.White : Color.Black)), dr);
                    y += step;
                }

                // ★ Favoritos na base do trilho direito
                int favSz = Theme.S(28);
                var fr = new Rectangle(cx - favSz / 2, contentBottom - favSz - Theme.S(8), favSz, favSz);
                if (fr.Top > y)
                {
                    _railHits.Add(new KeyValuePair<Rectangle, string>(fr, "fav"));
                    bool fhov = _railHover == "fav";
                    bool hasFav = !string.IsNullOrEmpty(_store.Settings.FavEmojis);
                    if (fhov) Theme.FillRound(g, Theme.Hover, fr, Theme.Sf(7));
                    TextRenderer.DrawText(g, "★", Theme.Ui, fr, fhov || hasFav ? Theme.Pin : Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }

            // 2. Divisórias limpas
            g.DrawLine(Theme.PenOf(Theme.Border), leftX, _headerH - 1, railX, _headerH - 1);
            g.DrawLine(Theme.PenOf(Theme.Border), railX, 0, railX, contentBottom);

            // 3. Rodapé limpo no estilo do Alt+C (apenas descrição do emoji/símbolo)
            var foot = new Rectangle(0, contentBottom, Width, Height - contentBottom);
            if (!acrylic) g.FillRectangle(Theme.BrushOf(Theme.Bg), foot);
            g.DrawLine(Theme.PenOf(Theme.Border), 0, foot.Top, Width, foot.Top);

            int fx = Theme.S(10);
            var show = _hovered ?? _grid.SelectedEmoji;
            if (_basket.Length > 0)
            {
                Theme.Text1(g, _basket, Theme.Ui, Theme.Text, new Rectangle(fx, foot.Top, Width - fx * 2, foot.Height));
            }
            else if (show != null)
            {
                int isz = Theme.S(18);
                EmojiData.Draw(g, show, new RectangleF(fx, foot.Top + (foot.Height - isz) / 2f, isz, isz));
                string dn = EmojiData.DisplayName(show); string lbl = string.IsNullOrEmpty(dn) ? show.Char : char.ToUpper(dn[0]) + dn.Substring(1);
                Theme.Text1(g, lbl, Theme.Small, Theme.Text, new Rectangle(fx + isz + Theme.S(8), foot.Top, Math.Max(40, Width - fx - isz - Theme.S(16)), foot.Height));
            }

            Theme.DrawTopAccentGlow(g, Width, 0);
        }
    }
}
