using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>Base para controles desenhados à mão.</summary>
    internal class PaintedControl : Control
    {
        public PaintedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == ResizeEdge.WM_NCHITTEST && ResizeEdge.IsOnEdge(this, m.LParam)) { m.Result = (IntPtr)ResizeEdge.HTTRANSPARENT; return; }
            base.WndProc(ref m);
        }
    }

    /// <summary>Painel que deixa as bordas da janela livres para redimensionar.</summary>
    internal class EdgePanel : Panel
    {
        public EdgePanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public bool UseBackdrop { get; set; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (UseBackdrop) Fill.Bg(this, e.Graphics, Theme.Surface);
            else base.OnPaintBackground(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == ResizeEdge.WM_NCHITTEST && ResizeEdge.IsOnEdge(this, m.LParam)) { m.Result = (IntPtr)ResizeEdge.HTTRANSPARENT; return; }
            base.WndProc(ref m);
        }
    }

    /// <summary>Redimensionar janelas sem moldura arrastando as bordas.</summary>
    internal static class ResizeEdge
    {
        public const int WM_NCHITTEST = 0x84, HTTRANSPARENT = -1, HTCLIENT = 1,
            HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        public static int Grip { get { return Theme.S(7); } }

        static Point FromLParam(IntPtr lp)
        {
            long v = lp.ToInt64();
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }

        public static bool IsOnEdge(Control c, IntPtr lParam)
        {
            var f = c.FindForm() as IResizableBorderless;
            if (f == null || !f.CanResize) return false;
            return Hit((Form)f, FromLParam(lParam)) != HTCLIENT;
        }

        public static int Hit(Form f, Point screen)
        {
            var p = f.PointToClient(screen);
            int g = Grip, w = f.ClientSize.Width, h = f.ClientSize.Height;
            // canto inferior direito tem área maior (alça)
            if (p.X >= w - g * 2 && p.Y >= h - g * 2) return HTBOTTOMRIGHT;
            bool l = p.X < g, r = p.X >= w - g, t = p.Y < g, b = p.Y >= h - g;
            if (t && l) return HTTOPLEFT;
            if (t && r) return HTTOPRIGHT;
            if (b && l) return HTBOTTOMLEFT;
            if (b && r) return HTBOTTOMRIGHT;
            if (l) return HTLEFT;
            if (r) return HTRIGHT;
            if (t) return HTTOP;
            if (b) return HTBOTTOM;
            return HTCLIENT;
        }

        public static bool Handle(Form f, ref Message m)
        {
            if (m.Msg != WM_NCHITTEST) return false;
            m.Result = (IntPtr)Hit(f, FromLParam(m.LParam));
            return true;
        }
    }

    internal interface IResizableBorderless { bool CanResize { get; } }

    /// <summary>Lista virtual (rolagem suave, seleção, hover).</summary>
    internal class ItemList : PaintedControl
    {
        public delegate void DrawItemFn(Graphics g, object item, Rectangle bounds, bool selected, bool hover, int index);
        public DrawItemFn DrawItem;
        public event Action<int> Activated;   // duplo clique
        public event Action<int> Clicked;     // clique simples
        public event Action<int, Point> RightClicked;
        public event Action SelectionChanged;

        public List<object> Items = new List<object>();
        public Func<object, string> ItemText = null;
        public int ItemHeight = 44;
        public int ExtraRowGap;
        // seleção múltipla (Ctrl/Shift+clique), na ordem em que foi feita
        public bool AllowMulti;
        public readonly List<object> Multi = new List<object>();
        public event Action MultiChanged;
        int _anchor = -1;
        public bool IsMultiSelected(object o) { return Multi.Count > 1 && Multi.Contains(o); }
        public void ClearMulti() { if (Multi.Count > 0) { Multi.Clear(); Invalidate(); if (MultiChanged != null) MultiChanged(); } }
        public void SelectAll()
        {
            if (!AllowMulti || Items.Count == 0) return;
            Multi.Clear(); Multi.AddRange(Items); Invalidate();
            if (MultiChanged != null) MultiChanged();
        }
        /// <summary>Shift+seta: estende a seleção.</summary>
        public void ExtendSelection(int d)
        {
            if (!AllowMulti || Items.Count == 0) return;
            if (_anchor < 0) _anchor = Math.Max(0, _sel);
            int target = Math.Max(0, Math.Min(Items.Count - 1, _sel + d));
            SelectRange(_anchor, target);
            _sel = target; EnsureVisible(target); Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }
        void SelectRange(int a, int b)
        {
            Multi.Clear();
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            if (a <= b) for (int i = lo; i <= hi; i++) Multi.Add(Items[i]);
            else for (int i = hi; i >= lo; i--) Multi.Add(Items[i]);
            if (MultiChanged != null) MultiChanged();
        }
        public Func<int, int, bool> CanDrop;
        public event Action<int, int> DroppedOnItem;
        public event Action<int, Point> DroppedOutside;
        public event Action<Point?> DragMoving;
        public string DropHint = I18n.T("Soltar aqui");
        int _dragSrc = -1, _dropTarget = -1;
        Point _dragStart;
        bool _dragging, _suppressClick;
        public bool IsDragging { get { return _dragging; } }
        public object DragItem { get { return _dragging && _dragSrc >= 0 && _dragSrc < Items.Count ? Items[_dragSrc] : null; } }
        public string EmptyTitle = "", EmptyText = "";
        int _scroll, _hover = -1, _sel = -1;
        bool _sbHover, _sbDrag;
        float _sbDragOffset;
        // animação: rolagem suave
        float _scrollF; int _target;
        readonly Timer _anim = new Timer { Interval = 15 };
        bool _animHooked;
        void StartAnim()
        {
            if (!_animHooked) { _anim.Tick += (s, e) => AnimTick(); _animHooked = true; }
            if (!_anim.Enabled) _anim.Start();
        }
        void AnimTick()
        {
            bool moving = false;
            if (_scroll != _target)
            {
                moving |= Anim.Step(ref _scrollF, _target, 0.35f);
                _scroll = (int)Math.Round(_scrollF);
                if (!moving) _scroll = _target;
            }
            Invalidate();
            if (!moving) _anim.Stop();
        }
        void InvalidateItem(int i)
        {
            if (i < 0 || i >= Items.Count) return;
            var r = ItemRect(i);
            r.Inflate(2, 2);
            if (r.Bottom >= 0 && r.Top <= Height) Invalidate(r);
        }
        void SetHover(int h)
        {
            if (h == _hover) return;
            int prev = _hover;
            _hover = h;
            InvalidateItem(prev);
            InvalidateItem(h);
        }
        void ScrollTo(int target)
        {
            _target = Math.Max(0, Math.Min(target, Math.Max(0, Total - Height)));
            if (Anim.On) { _scrollF = _scroll; StartAnim(); }
            else { _scroll = _target; Invalidate(); }
        }

        public ItemList() { SetStyle(ControlStyles.Selectable, true); AccessibleRole = AccessibleRole.List; }

        int Gap { get { return Theme.S((ItemHeight >= Theme.S(48) ? 5 : 3) + ExtraRowGap); } }
        int Pad { get { return Theme.S(8); } }
        int Total { get { return Items.Count * (ItemHeight + Gap) + Pad * 2; } }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                int v = Items.Count == 0 ? -1 : Math.Max(0, Math.Min(Items.Count - 1, value));
                if (v != _sel)
                {
                    int prev = _sel;
                    int prevTarget = _target;
                    _sel = v;
                    EnsureVisible(v);
                    if (_target == prevTarget) { InvalidateItem(prev); InvalidateItem(v); }
                    else Invalidate();
                    if (SelectionChanged != null) SelectionChanged();
                    if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, v);
                }
            }
        }

        public object SelectedItem { get { return _sel >= 0 && _sel < Items.Count ? Items[_sel] : null; } }

        public void SetItems(List<object> items, bool keepSelection = false)
        {
            object prev = SelectedItem;
            if (!keepSelection) { Multi.Clear(); _anchor = -1; }
            else Multi.RemoveAll(o => !items.Contains(o));
            Items = items;
            _hover = -1;
            int idx = keepSelection && prev != null ? Items.IndexOf(prev) : -1;
            _sel = idx >= 0 ? idx : (Items.Count > 0 ? 0 : -1);
            if (!keepSelection) { _scroll = 0; _target = 0; _scrollF = 0; }
            Clamp();
            if (_sel >= 0) EnsureVisible(_sel);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
        }

        bool HasScrollbar { get { return Total > Height && Height > Theme.S(16); } }
        Rectangle ScrollbarZone { get { int w = Theme.S(16); return new Rectangle(Width - w, 0, w, Height); } }
        Rectangle ItemRect(int i)
        {
            int rightReserve = HasScrollbar ? Theme.S(12) : Theme.S(4);
            return new Rectangle(Pad, Pad + i * (ItemHeight + Gap) - _scroll, Math.Max(1, Width - Pad * 2 - rightReserve), ItemHeight);
        }
        void Clamp()
        {
            int max = Math.Max(0, Total - Height);
            _scroll = Math.Max(0, Math.Min(_scroll, max));
            _target = Math.Max(0, Math.Min(_target, max));
        }

        public void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = Pad + i * (ItemHeight + Gap), bottom = top + ItemHeight;
            int t = _target;
            if (top - Pad < t) t = top - Pad;
            else if (bottom + Pad > t + Height) t = bottom + Pad - Height;
            if (t != _target) ScrollTo(t);
        }

        public void Step(int d) { if (Items.Count > 0) SelectedIndex = (_sel < 0 ? 0 : _sel) + d; }
        public void PageMove(int dir) { Step(dir * Math.Max(1, Height / (ItemHeight + Gap) - 1)); }

        int HitTest(Point p)
        {
            int step = ItemHeight + Gap;
            if (step <= 0 || Items.Count == 0) return -1;
            int y = p.Y + _scroll - Pad;
            if (y < 0) return -1;
            int i = y / step;
            return i >= 0 && i < Items.Count && ItemRect(i).Contains(p) ? i : -1;
        }

        public Point ItemScreenPoint(int i) { var r = ItemRect(i); return PointToScreen(new Point(r.Left + Theme.S(40), r.Bottom)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_sbDrag)
            {
                if (HasScrollbar)
                {
                    var thumb = Theme.ScrollbarThumbRect(ClientSize, Total, _scroll, true);
                    float pad = Theme.S(4);
                    float travel = Math.Max(1f, Height - pad * 2f - thumb.Height);
                    float ratio = Math.Max(0f, Math.Min(1f, (e.Y - pad - _sbDragOffset) / travel));
                    int pos = (int)Math.Round(ratio * Math.Max(0, Total - Height));
                    if (pos != _scroll) { _scroll = _target = pos; _scrollF = pos; Invalidate(); }
                }
                return;
            }
            bool overSb = HasScrollbar && ScrollbarZone.Contains(e.Location);
            if (overSb != _sbHover)
            {
                _sbHover = overSb;
                if (overSb) SetHover(-1);
                Invalidate(ScrollbarZone);
            }
            if (overSb) return;

            int h = HitTest(e.Location);
            if (_dragSrc >= 0 && e.Button == MouseButtons.Left && CanDrop != null)
            {
                if (!_dragging && (Math.Abs(e.X - _dragStart.X) > Theme.S(6) || Math.Abs(e.Y - _dragStart.Y) > Theme.S(6)))
                {
                    _dragging = true; Capture = true; Cursor = Cursors.Hand;
                }
                if (_dragging)
                {
                    // rolagem automática perto das bordas
                    if (e.Y < Theme.S(24)) { _scroll -= Theme.S(12); _target = _scroll; Clamp(); }
                    else if (e.Y > Height - Theme.S(24)) { _scroll += Theme.S(12); _target = _scroll; Clamp(); }
                    h = HitTest(e.Location);
                    int t = h >= 0 && h != _dragSrc && CanDrop(_dragSrc, h) ? h : -1;
                    if (t != _dropTarget) _dropTarget = t;
                    if (DragMoving != null) DragMoving(ClientRectangle.Contains(e.Location) ? (Point?)null : PointToScreen(e.Location));
                    Invalidate();
                    return;
                }
            }
            if (h != _hover) SetHover(h);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (_sbHover && !_sbDrag) { _sbHover = false; Invalidate(ScrollbarZone); }
            if (!_dragging) SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && HasScrollbar && ScrollbarZone.Contains(e.Location))
            {
                var thumb = Theme.ScrollbarThumbRect(ClientSize, Total, _scroll, true);
                if (e.Y >= thumb.Top - Theme.S(4) && e.Y <= thumb.Bottom + Theme.S(4))
                {
                    _sbDrag = true;
                    _sbDragOffset = e.Y - thumb.Top;
                    Capture = true;
                    _suppressClick = true;
                    Invalidate(ScrollbarZone);
                }
                else
                {
                    float pad = Theme.S(4);
                    float travel = Math.Max(1f, Height - pad * 2f - thumb.Height);
                    float ratio = Math.Max(0f, Math.Min(1f, (e.Y - pad - thumb.Height / 2f) / travel));
                    ScrollTo((int)Math.Round(ratio * Math.Max(0, Total - Height)));
                    _suppressClick = true;
                }
                return;
            }
            int h = HitTest(e.Location);
            if (h < 0) return;
            if (AllowMulti && e.Button == MouseButtons.Left && (ModifierKeys & (Keys.Control | Keys.Shift)) != 0)
            {
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    if (_anchor < 0) _anchor = Math.Max(0, _sel);
                    SelectRange(_anchor, h);
                }
                else
                {
                    if (Multi.Count == 0 && _sel >= 0 && _sel != h) Multi.Add(Items[_sel]);
                    if (Multi.Contains(Items[h])) Multi.Remove(Items[h]); else Multi.Add(Items[h]);
                    _anchor = h;
                    if (MultiChanged != null) MultiChanged();
                }
                _sel = h; Invalidate();
                if (SelectionChanged != null) SelectionChanged();
                _suppressClick = false;
                return;
            }
            if (AllowMulti && e.Button == MouseButtons.Left && Multi.Count > 0) { Multi.Clear(); if (MultiChanged != null) MultiChanged(); }
            if (e.Button == MouseButtons.Left) _anchor = h;
            SelectedIndex = h;
            if (e.Button == MouseButtons.Left) { _dragSrc = h; _dragStart = e.Location; }
            if (e.Button == MouseButtons.Right && RightClicked != null) RightClicked(h, e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_sbDrag)
            {
                _sbDrag = false;
                Capture = false;
                _sbHover = HasScrollbar && ScrollbarZone.Contains(e.Location);
                Invalidate(ScrollbarZone);
                return;
            }
            if (_dragging)
            {
                int src = _dragSrc, target = _dropTarget;
                _dragging = false; _dragSrc = -1; _dropTarget = -1; Capture = false; Cursor = Cursors.Default;
                _suppressClick = true;
                if (DragMoving != null) DragMoving(null);
                Invalidate();
                if (target >= 0) { if (DroppedOnItem != null) DroppedOnItem(src, target); }
                else if (!ClientRectangle.Contains(e.Location) && DroppedOutside != null) DroppedOutside(src, PointToScreen(e.Location));
                return;
            }
            _dragSrc = -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (_suppressClick) { _suppressClick = false; return; }
            int h = HitTest(e.Location);
            if (h >= 0 && e.Button == MouseButtons.Left && Clicked != null) Clicked(h);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            if (h >= 0 && e.Button == MouseButtons.Left && Activated != null) Activated(h);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollTo(_target - e.Delta * (ItemHeight + Gap) * 3 / 120);
            SetHover(HitTest(PointToClient(Cursor.Position)));
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Clamp(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            if (Items.Count == 0)
            {
                var r = ClientRectangle;
                TextRenderer.DrawText(g, EmptyTitle, Theme.UiBold, new Rectangle(0, r.Height / 2 - Theme.S(26), r.Width, Theme.S(24)), Theme.Text, TextFormatFlags.HorizontalCenter);
                TextRenderer.DrawText(g, EmptyText, Theme.Small, new Rectangle(Theme.S(30), r.Height / 2, r.Width - Theme.S(60), Theme.S(60)), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
                return;
            }
            var clip = e.ClipRectangle;
            int step = Math.Max(1, ItemHeight + Gap);
            int first = Math.Max(0, (_scroll + clip.Top - Pad) / step);
            for (int i = first; i < Items.Count; i++)
            {
                var r = ItemRect(i);
                if (r.Top > clip.Bottom) break;
                if (r.Bottom < clip.Top) continue;
                bool inMulti = Multi.Count > 1 && Multi.Contains(Items[i]);
                bool isHovered = !_dragging && i == _hover && i != _sel && !inMulti;
                if (DrawItem != null) DrawItem(g, Items[i], r, i == _sel || inMulti, isHovered, i);
                if (inMulti)
                {
                    // número da ordem de seleção
                    int n = Multi.IndexOf(Items[i]) + 1;
                    var c = new Rectangle(r.X + Theme.S(4), r.Y + Theme.S(4), Theme.S(18), Theme.S(18));
                    g.FillEllipse(Theme.BrushOf(Theme.Accent), c);
                    TextRenderer.DrawText(g, n.ToString(), Theme.BadgeFont, c, Theme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                if (_dragging && i == _dragSrc)
                    using (var b = new SolidBrush(Color.FromArgb(110, Theme.Bg))) g.FillRectangle(b, r);
                if (_dragging && i == _dropTarget)
                {
                    Theme.DrawRound(g, Theme.Accent, new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), Theme.Sf(10), Theme.Sf(2));
                    var lbl = new Rectangle(r.Right - Theme.S(130), r.Y + (r.Height - Theme.S(22)) / 2, Theme.S(118), Theme.S(22));
                    Theme.FillRound(g, Theme.Accent, lbl, Theme.Sf(11));
                    TextRenderer.DrawText(g, DropHint, Theme.Small, lbl, Theme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            Theme.Scrollbar(g, ClientSize, Total, _scroll, _sbHover, _sbDrag);
        }

        /// <summary>Texto anunciado por leitores de tela para o item.</summary>
        string LabelFor(int index)
        {
            if (index < 0 || index >= Items.Count) return "";
            object item = Items[index];
            if (ItemText != null)
            {
                try { string custom = ItemText(item); if (!string.IsNullOrEmpty(custom)) return custom; }
                catch { }
            }
            var clip = item as ClipItem;
            if (clip != null) return clip.Preview;
            var folder = item as FolderRef;
            if (folder != null) return folder.Path;
            var template = item as Template;
            if (template != null) return template.Name;
            return item == null ? "" : item.ToString();
        }

        internal void ActivateItem(int index)
        {
            SelectedIndex = index;
            if (Activated != null) Activated(index);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new ListAccessible(this); }

        sealed class ListAccessible : Control.ControlAccessibleObject
        {
            readonly ItemList _owner;
            public ListAccessible(ItemList owner) : base(owner) { _owner = owner; }
            public override AccessibleRole Role { get { return AccessibleRole.List; } }
            public override string Name
            {
                get { return string.IsNullOrEmpty(_owner.AccessibleName) ? I18n.T("Lista") : _owner.AccessibleName; }
                set { _owner.AccessibleName = value; }
            }
            public override int GetChildCount() { return _owner.Items.Count; }
            public override AccessibleObject GetChild(int index)
            {
                if (index < 0 || index >= _owner.Items.Count) return null;
                return new ItemAccessible(_owner, index);
            }
            public override AccessibleObject GetFocused() { return _owner.Focused ? GetChild(_owner.SelectedIndex) : null; }
            public override AccessibleObject GetSelected() { return GetChild(_owner.SelectedIndex); }
            public override AccessibleObject HitTest(int x, int y)
            {
                var p = _owner.PointToClient(new Point(x, y));
                int index = _owner.HitTest(p);
                return index >= 0 ? GetChild(index) : null;
            }
        }

        sealed class ItemAccessible : AccessibleObject
        {
            readonly ItemList _owner;
            readonly int _index;
            public ItemAccessible(ItemList owner, int index) { _owner = owner; _index = index; }
            public override AccessibleRole Role { get { return AccessibleRole.ListItem; } }
            public override string Name { get { return _owner.LabelFor(_index); } }
            public override string DefaultAction { get { return I18n.T("Colar"); } }
            public override AccessibleObject Parent { get { return _owner.AccessibilityObject; } }
            public override Rectangle Bounds { get { return _owner.RectangleToScreen(_owner.ItemRect(_index)); } }
            public override AccessibleStates State
            {
                get
                {
                    if (_index < 0 || _index >= _owner.Items.Count) return AccessibleStates.Unavailable;
                    var state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    bool selected = _index == _owner.SelectedIndex || _owner.IsMultiSelected(_owner.Items[_index]);
                    if (selected) state |= AccessibleStates.Selected;
                    if (_owner.Focused && _index == _owner.SelectedIndex) state |= AccessibleStates.Focused;
                    return state;
                }
            }
            public override void DoDefaultAction() { _owner.ActivateItem(_index); }
            public override void Select(AccessibleSelection flags)
            {
                if ((flags & AccessibleSelection.TakeFocus) == AccessibleSelection.TakeFocus) _owner.Focus();
                if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) _owner.SelectedIndex = _index;
            }
        }

        protected override bool IsInputKey(Keys k) { return true; }
        protected override void Dispose(bool disposing) { if (disposing) _anim.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Abas com sublinhado de destaque e contadores.</summary>
    internal class TabStrip : PaintedControl
    {
        public event Action<int> TabChanged;
        static readonly string[] Icons = { Theme.GClock, Theme.GDoc, "", "" };
        public string[] Tabs = new string[0];
        public string[] Badges = new string[0];
        int _sel, _hover = -1;
        float _ulX = -1, _ulW;
        readonly Timer _anim = new Timer { Interval = 15 };
        bool _hooked;

        public TabStrip() { Height = Theme.S(40); }
        protected override void Dispose(bool disposing) { if (disposing) _anim.Dispose(); base.Dispose(disposing); }

        public int Selected
        {
            get { return _sel; }
            set { if (value != _sel && value >= 0 && value < Tabs.Length) { _sel = value; Invalidate(); if (TabChanged != null) TabChanged(value); } }
        }

        Rectangle Slot(int i)
        {
            int w = (Width - Theme.S(16)) / Math.Max(1, Tabs.Length);
            return new Rectangle(Theme.S(8) + i * w, 0, w, Height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            for (int i = 0; i < Tabs.Length; i++) if (Slot(i).Contains(e.Location)) h = i;
            if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { for (int i = 0; i < Tabs.Length; i++) if (Slot(i).Contains(e.Location)) Selected = i; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            g.DrawLine(Theme.PenOf(Theme.Border), 0, Height - 1, Width, Height - 1);
            for (int i = 0; i < Tabs.Length; i++)
            {
                var r = Slot(i);
                bool sel = i == _sel;
                string badge = i < Badges.Length ? Badges[i] : null;
                var f = sel ? Theme.UiBold : Theme.Ui;
                var sz = TextRenderer.MeasureText(g, Tabs[i], f, Size.Empty, TextFormatFlags.NoPadding);
                int bw = string.IsNullOrEmpty(badge) ? 0 : TextRenderer.MeasureText(g, badge, Theme.Small, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(12);
                int total = Theme.S(22) + sz.Width + (bw > 0 ? bw + Theme.S(6) : 0);
                int x = r.X + (r.Width - total) / 2;
                if (i == _hover && !sel) Theme.FillRound(g, Theme.Hover, new RectangleF(r.X + Theme.S(4), Theme.S(5), r.Width - Theme.S(8), Height - Theme.S(11)), Theme.Sf(7));
                if (i < Icons.Length) Theme.Glyph(g, Icons[i], new Rectangle(x, 0, Theme.S(18), Height), sel ? Theme.Accent : Theme.SubText);
                x += Theme.S(22);
                TextRenderer.DrawText(g, Tabs[i], f, new Rectangle(x, 0, sz.Width + 2, Height - Theme.S(2)), sel ? Theme.AccentText : Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (bw > 0)
                {
                    var br = new RectangleF(x + sz.Width + Theme.S(6), Height / 2f - Theme.S(9), bw, Theme.S(17));
                    Theme.FillRound(g, sel ? Theme.Selected : Theme.Surface2, br, Theme.Sf(8.5f));
                    TextRenderer.DrawText(g, badge, Theme.Small, Rectangle.Round(br), sel ? Theme.AccentText : Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                if (sel)
                {
                    // sublinhado desliza até a aba escolhida
                    int uw = r.Width - Theme.S(6);
                    float tx = r.X + (r.Width - uw) / 2f;
                    if (_ulX < 0 || !Anim.On) { _ulX = tx; _ulW = uw; }
                    else if (Math.Abs(_ulX - tx) > 0.5f || Math.Abs(_ulW - uw) > 0.5f)
                    {
                        if (!_hooked) { _anim.Tick += (s2, e2) => Invalidate(); _hooked = true; }
                        _anim.Start();
                        Anim.Step(ref _ulX, tx, 0.3f); Anim.Step(ref _ulW, uw, 0.3f);
                    }
                    else _anim.Stop();
                    Theme.FillRound(g, Theme.Accent, new RectangleF(_ulX, Height - Theme.S(3), _ulW, Theme.S(3)), Theme.Sf(1.5f));
                }
            }
        }
    }

    /// <summary>Caixa de busca arredondada com lupa.</summary>
    internal class SearchBox : PaintedControl
    {
        public const int PanelHeight = 37;
        readonly bool _panelStyle;
        public readonly TextBox Box = new TextBox();
        public string Placeholder = "Buscar…";
        public bool ShowShortcutBadge;
        public bool SuppressNativeCue;
        public bool GhostBorder;
        bool _toolbar;
        /// <summary>Estilo da barra superior: campo escuro de 34 px, borda fina e atalho "Ctrl K".</summary>
        public bool ToolbarStyle
        {
            get { return _toolbar; }
            set { _toolbar = value; Box.Tag = value ? "searchInset" : (_panelStyle ? "searchInput" : null); Box.BackColor = value ? WStyle.SearchFill : (_panelStyle ? Theme.Surface2 : Theme.Surface); LayoutBox(); Invalidate(); }
        }

        public SearchBox(bool panelStyle = false)
        {
            _panelStyle = panelStyle;
            Height = Theme.S(panelStyle ? PanelHeight : 40);
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = panelStyle ? Theme.Surface2 : Theme.Surface;
            if (panelStyle) Box.Tag = "searchInput";
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.Ui;
            Controls.Add(Box);
            MouseDown += (s, e) => Box.Focus();
            Box.HandleCreated += (s, e) => { if (!SuppressNativeCue) Native.SetCueBanner(Box.Handle, Placeholder); };
            Box.TextChanged += (s, e) => { LayoutBox(); Invalidate(); };
            Box.GotFocus += (s, e) => { LayoutBox(); Invalidate(); };
            Box.LostFocus += (s, e) => { LayoutBox(); Invalidate(); };
        }

        void LayoutBox()
        {
            int left = Theme.S(_toolbar ? 33 : 40);
            int right = Theme.S(14);
            if (_panelStyle && ShowShortcutBadge && (_toolbar || !Box.Focused) && Box.TextLength == 0 && Width > Theme.S(_toolbar ? 200 : 260))
                right = Theme.S(_toolbar ? 72 : 64);
            Box.SetBounds(left, (Height - Box.PreferredHeight) / 2, Math.Max(1, Width - left - right), Box.PreferredHeight);
        }

        protected override void OnResize(EventArgs e)
        {
            LayoutBox();
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var outer = Parent != null ? Parent.BackColor : Theme.Bg;
            Fill.Bg(this, g, outer);
            Theme.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillRound(g, Box.BackColor, r, Theme.Sf(10));
            if (_toolbar)
            {
                using (var pen = new Pen(Box.Focused ? WStyle.AccentLine : Theme.Blend(Box.BackColor, Theme.Text, Theme.IsDark ? 0.12f : 0.16f), Box.Focused ? Theme.Sf(1.5f) : 1f))
                using (var path = WStyle.Round(r, Theme.Sf(10))) g.DrawPath(pen, path);
                int icon = Theme.S(15);
                WIcons.Draw(g, "search", new Rectangle(Theme.S(11), (Height - icon) / 2, icon, icon), Theme.Faint);
                if (!Native.IsWindows && Box.Text.Length == 0)
                    Theme.Text1(g, Placeholder, Theme.Ui, Theme.Faint, new Rectangle(Theme.S(33), 0, Width, Height));
                if (ShowShortcutBadge && Box.Text.Length == 0 && Width > Theme.S(200))
                {
                    string key = "Ctrl+K";
                    var kf = WStyle.Font(11f, false);
                    int kw = TextRenderer.MeasureText(g, key, kf, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(12);
                    var kr = new RectangleF(Width - kw - Theme.S(10), (Height - Theme.S(20)) / 2f, kw, Theme.S(20));
                    using (var pen = new Pen(Theme.Blend(Box.BackColor, Theme.Text, Theme.IsDark ? 0.16f : 0.2f), 1f))
                    using (var path = WStyle.Round(kr, Theme.Sf(6)))
                    {
                        g.FillPath(Theme.BrushOf(WStyle.ButtonHover), path);
                        g.DrawPath(pen, path);
                    }
                    TextRenderer.DrawText(g, key, kf, Rectangle.Round(kr), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                return;
            }
            if (Box.Focused)
                Theme.DrawRound(g, Theme.Accent, r, Theme.Sf(10), Theme.Sf(1.8f));
            else if (!GhostBorder)
                Theme.DrawRound(g, Theme.Border, r, Theme.Sf(10), 1f);
            else if (!Theme.IsDark)
                Theme.DrawRound(g, Color.FromArgb(95, Theme.Border), r, Theme.Sf(10), 1f);
            float cx = Theme.Sf(20), cy = Height / 2f - Theme.Sf(1.5f), rad = Theme.Sf(5.5f);
            using (var pen = new Pen(Theme.SubText, Theme.Sf(1.7f)))
            {
                g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
                pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                g.DrawLine(pen, cx + rad * 0.72f, cy + rad * 0.72f, cx + rad * 1.55f, cy + rad * 1.55f);
            }
            if (!Native.IsWindows && Box.Text.Length == 0)
                Theme.Text1(g, Placeholder, Theme.Ui, Theme.Faint, new Rectangle(Theme.S(40), 0, Width, Height));
            if (_panelStyle && ShowShortcutBadge && !Box.Focused && Box.Text.Length == 0 && Width > Theme.S(260))
            {
                string tag = "Ctrl+K";
                int kw = TextRenderer.MeasureText(g, tag, Theme.BadgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(12);
                var kr = new Rectangle(Width - kw - Theme.S(10), (Height - Theme.S(20)) / 2, kw, Theme.S(20));
                Theme.FillRound(g, Theme.Surface, kr, Theme.Sf(5));
                Theme.DrawRound(g, Theme.Border, kr, Theme.Sf(5));
                TextRenderer.DrawText(g, tag, Theme.BadgeFont, kr, Theme.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    /// <summary>Trilha de pastas (Modelos › Trabalho › E-mails).</summary>
    internal class Breadcrumb : PaintedControl
    {
        public event Action<string> Navigate;
        public string Path = "";
        public string RootName = I18n.T("Modelos");
        readonly List<KeyValuePair<Rectangle, string>> _hits = new List<KeyValuePair<Rectangle, string>>();
        int _hover = -1;

        public Breadcrumb() { Height = Theme.S(36); }

        /// <summary>Caminho da pasta sob o ponto (para soltar itens arrastados), ou null.</summary>
        public string PathAt(Point screen)
        {
            if (!Visible) return null;
            var p = PointToClient(screen);
            if (!ClientRectangle.Contains(p)) return null;
            int h = _hits.FindIndex(x => x.Key.Contains(p));
            return h >= 0 ? _hits[h].Value : null;
        }

        string _dropPath;
        public void SetDropHover(Point? screen)
        {
            string p = screen.HasValue ? PathAt(screen.Value) : null;
            if (p != _dropPath) { _dropPath = p; Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = _hits.FindIndex(x => x.Key.Contains(e.Location));
            if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = _hits.FindIndex(x => x.Key.Contains(e.Location));
            if (h >= 0 && Navigate != null) Navigate(_hits[h].Value);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            _hits.Clear();
            int x = Theme.S(14), h = Height - Theme.S(8), y = Theme.S(4);
            // botão "voltar"
            var back = new Rectangle(x, y, h, h);
            bool canUp = Path.Length > 0;
            if (canUp) _hits.Add(new KeyValuePair<Rectangle, string>(back, Store.Parent(Path)));
            if (canUp && _dropPath != null && _dropPath == Store.Parent(Path) && _hits.Count == 1) Theme.FillRound(g, Theme.Selected, back, Theme.Sf(6));
            else if (canUp && _hover == 0) Theme.FillRound(g, Theme.Hover, back, Theme.Sf(6));
            Theme.Glyph(g, Theme.GUp, back, canUp ? Theme.Text : Theme.Disabled, Theme.IconSmall);
            x = back.Right + Theme.S(6);
            var parts = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(RootName, "") };
            string acc = "";
            foreach (var p in Path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                acc = acc.Length == 0 ? p : acc + "/" + p;
                parts.Add(new KeyValuePair<string, string>(p, acc));
            }
            for (int i = 0; i < parts.Count; i++)
            {
                bool last = i == parts.Count - 1;
                var f = last ? Theme.UiBold : Theme.Ui;
                int w = Math.Min(Theme.S(160), TextRenderer.MeasureText(g, parts[i].Key, f, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(12));
                var r = new Rectangle(x, y, w, h);
                if (!last)
                {
                    _hits.Add(new KeyValuePair<Rectangle, string>(r, parts[i].Value));
                    if (_dropPath != null && _dropPath == parts[i].Value) { Theme.FillRound(g, Theme.Selected, r, Theme.Sf(6)); Theme.DrawRound(g, Theme.Accent, r, Theme.Sf(6), Theme.Sf(1.5f)); }
                    else if (_hover == _hits.Count - 1) Theme.FillRound(g, Theme.Hover, r, Theme.Sf(6));
                }
                TextRenderer.DrawText(g, parts[i].Key, f, r, last ? Theme.Text : Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                x = r.Right;
                if (!last)
                {
                    Theme.Glyph(g, Theme.GChevron, new Rectangle(x, y, Theme.S(14), h), Theme.Faint, Theme.IconSmall);
                    x += Theme.S(14);
                }
                if (x > Width - Theme.S(20)) break;
            }
        }
    }

    /// <summary>Barra do topo da janela rápida: arraste para mover, maximize ou feche.</summary>
    /// <summary>
    /// Barra superior da janela (cartão de vidro): "Capturar tela", ações do item selecionado, espaço da busca
    /// e os botões da janela. Com as Configurações abertas mostra a seta Voltar e o título. A área vazia arrasta a janela.
    /// </summary>
    internal class PopupHeader : PaintedControl
    {
        public string Caption = "Clipora";
        public event Action CloseClicked, MaximizeClicked, MinimizeClicked, DragStarting, BackClicked, CaptureClicked;
        public event Action<string> ToolClicked;
        bool _showBack;
        /// <summary>Configurações abertas: seta Voltar e título no lugar das ferramentas.</summary>
        public bool ShowBack { get { return _showBack; } set { if (_showBack == value) return; _showBack = value; _hover = null; Invalidate(); } }
        public bool Maximized;
        /// <summary>Ferramentas disponíveis para o item selecionado (paste, pin, save, delete).</summary>
        public new readonly HashSet<string> Enabled = new HashSet<string>();
        public bool PinActive;
        string _hover, _down;
        readonly ToolTip _tip = new ToolTip();

        static readonly string[] Tools = { "paste", "pin", "save", "delete" };

        public PopupHeader() { Height = Theme.S(54); Tag = "glass"; }
        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }

        int Btn { get { return Theme.S(32); } }
        int Pad { get { return Theme.S(12); } }
        Rectangle Box(int x, int w) { return new Rectangle(x, (Height - Theme.S(34)) / 2, w, Theme.S(34)); }
        Rectangle Icon(int x) { return new Rectangle(x, (Height - Btn) / 2, Btn, Btn); }
        Rectangle CloseRect { get { return Icon(Width - Pad - Btn); } }
        Rectangle MaxRect { get { return Icon(CloseRect.Left - Theme.S(4) - Btn); } }
        Rectangle MinRect { get { return Icon(MaxRect.Left - Theme.S(4) - Btn); } }
        Rectangle BackRect { get { return Icon(Pad); } }

        string CaptureText { get { return I18n.T("Capturar tela"); } }
        int CaptureFullWidth { get { return TextRenderer.MeasureText(CaptureText, WStyle.Font(12.5f, true), Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(44); } }
        /// <summary>Janela estreita: "Capturar tela" vira só o ícone para a busca continuar cabendo.</summary>
        bool CaptureCompact
        {
            get
            {
                // a busca precisa de uns 240 px para mostrar a dica e o Ctrl+K; antes disso o botão vira só ícone
                int need = Pad + CaptureFullWidth + Theme.S(25) + Tools.Length * Btn + (Tools.Length - 1) * Theme.S(8) + DeleteGap + Theme.S(16)
                    + Theme.S(240) + Theme.S(16) + Btn * 3 + Theme.S(8) + Pad;
                return Width < need;
            }
        }
        // mesma altura e cantos dos botões de ícone ao lado, para a barra ficar alinhada
        Rectangle CaptureRect { get { return Icon(Pad).Width == Btn ? new Rectangle(Pad, (Height - Btn) / 2, CaptureCompact ? Btn : CaptureFullWidth, Btn) : Rectangle.Empty; } }
        int SeparatorX { get { return CaptureRect.Right + Theme.S(12); } }
        // Excluir fica afastado de Salvar, com uma divisória, para não ser clicado por engano
        int DeleteGap { get { return Theme.S(17); } }
        Rectangle ToolRect(int i) { return Icon(SeparatorX + Theme.S(13) + i * (Btn + Theme.S(8)) + (Tools[i] == "delete" ? DeleteGap : 0)); }

        /// <summary>Espaço reservado à busca (à direita, antes dos botões da janela).</summary>
        public Rectangle SearchSlot
        {
            get
            {
                if (_showBack) return Rectangle.Empty;
                // centralizada no espaço livre entre as ferramentas e os botões da janela
                int right = MinRect.Left - Theme.S(16);
                int left = ToolRect(Tools.Length - 1).Right + Theme.S(16);
                int avail = right - left;
                int w = Math.Min(Theme.S(520), avail);
                if (w < Theme.S(110)) return Rectangle.Empty;
                return Box(left + (avail - w) / 2, w);
            }
        }

        string Hit(Point p)
        {
            if (CloseRect.Contains(p)) return "close";
            if (MaxRect.Contains(p)) return "max";
            if (MinRect.Contains(p)) return "min";
            if (_showBack) return BackRect.Contains(p) ? "back" : null;
            if (CaptureRect.Contains(p)) return "capture";
            for (int i = 0; i < Tools.Length; i++) if (ToolRect(i).Contains(p)) return Tools[i];
            return null;
        }

        string Tip(string h)
        {
            switch (h)
            {
                case "close": return I18n.T("Fechar para a bandeja");
                case "max": return I18n.T(Maximized ? "Restaurar (F11)" : "Maximizar (F11)");
                case "min": return I18n.T("Minimizar para a bandeja (Esc)");
                case "back": return I18n.T("Voltar");
                case "capture": return I18n.T("Capturar tela");
                case "paste": return I18n.T("Colar") + " (Enter)";
                case "pin": return I18n.T(PinActive ? "Desafixar" : "Fixar") + " (Ctrl+P)";
                case "save": return I18n.T("Salvar em Modelos") + " (Ctrl+S)";
                case "delete": return I18n.T("Excluir") + " (Del)";
            }
            return I18n.T("Arraste para mover · duplo clique maximiza");
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string h = Hit(e.Location);
            if (h != _hover)
            {
                _hover = h;
                bool usable = h != null && (Array.IndexOf(Tools, h) < 0 || Enabled.Contains(h));
                Cursor = h == null ? Cursors.SizeAll : usable ? Cursors.Hand : Cursors.Default;
                _tip.SetToolTip(this, Tip(h));
                Invalidate();
            }
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = null; _down = null; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_down != null) { _down = null; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.Clicks > 1) return;
            string h = Hit(e.Location);
            switch (h)
            {
                case "close": if (CloseClicked != null) CloseClicked(); return;
                case "max": if (MaximizeClicked != null) MaximizeClicked(); return;
                case "min": if (MinimizeClicked != null) MinimizeClicked(); return;
                case "back": if (BackClicked != null) BackClicked(); return;
                case "capture": _down = h; Invalidate(); if (CaptureClicked != null) CaptureClicked(); return;
                case null: break;
                default:
                    if (Enabled.Contains(h) && ToolClicked != null) ToolClicked(h);
                    return;
            }
            if (DragStarting != null) DragStarting();
            var f = FindForm();
            if (f != null) Native.DragMove(f.Handle);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Hit(e.Location) == null && MaximizeClicked != null) MaximizeClicked();
        }

        void IconButton(Graphics g, Rectangle r, string icon, string id, bool enabled, bool danger = false, bool active = false)
        {
            bool hov = _hover == id && enabled;
            if (hov || active)
                using (var path = WStyle.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(9)))
                using (var b = new SolidBrush(hov && danger ? Theme.Danger : active ? WStyle.AccentSoft : WStyle.ButtonHover)) g.FillPath(b, path);
            Color c = !enabled ? Color.FromArgb(Theme.IsDark ? 90 : 110, Theme.SubText) : hov && danger ? Color.White : active ? Theme.AccentText : hov ? Theme.Text : Theme.SubText;
            int s = Theme.S(id == "max" || id == "restore" ? 13 : 16);
            WIcons.Draw(g, icon, new Rectangle(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s), c);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            if (_showBack)
            {
                IconButton(g, BackRect, "back", "back", true);
                Theme.Text1(g, Caption, WStyle.Font(15f, true), Theme.Text,
                    new Rectangle(BackRect.Right + Theme.S(10), 0, Math.Max(1, MinRect.Left - BackRect.Right - Theme.S(20)), Height));
            }
            else
            {
                // Capturar é ação secundária: contorno na cor de destaque. O verde cheio fica só para Colar.
                var cr = CaptureRect;
                using (var path = WStyle.Round(new RectangleF(cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1, cr.Height - 1), Theme.Sf(9)))
                {
                    Color fill = _down == "capture" ? Color.FromArgb(Theme.IsDark ? 70 : 52, Theme.Accent)
                        : _hover == "capture" ? WStyle.AccentSoft : Color.FromArgb(Theme.IsDark ? 18 : 12, Theme.Accent);
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (var pen = new Pen(_hover == "capture" ? Theme.Accent : WStyle.AccentLine, 1f)) g.DrawPath(pen, path);
                }
                var ink = Theme.AccentText;
                int icon = Theme.S(14);
                if (CaptureCompact) WIcons.Draw(g, "camera", new Rectangle(cr.X + (cr.Width - icon) / 2, cr.Y + (cr.Height - icon) / 2, icon, icon), ink, 2.2f);
                else
                {
                    WIcons.Draw(g, "camera", new Rectangle(cr.X + Theme.S(12), cr.Y + (cr.Height - icon) / 2, icon, icon), ink, 2.2f);
                    Theme.Text1(g, CaptureText, WStyle.Font(12.5f, true), ink, new Rectangle(cr.X + Theme.S(32), cr.Y, cr.Width - Theme.S(34), cr.Height));
                }
                using (var pen = new Pen(WStyle.SoftLine, 1f))
                    g.DrawLine(pen, SeparatorX, Height / 2 - Theme.S(10), SeparatorX, Height / 2 + Theme.S(10));
                var del = ToolRect(Tools.Length - 1);
                int delSep = del.Left - Theme.S(4) - DeleteGap / 2;
                using (var pen = new Pen(WStyle.SoftLine, 1f))
                    g.DrawLine(pen, delSep, Height / 2 - Theme.S(10), delSep, Height / 2 + Theme.S(10));
                string[] icons = { "paste", "pin", "save", "trash" };
                for (int i = 0; i < Tools.Length; i++)
                    IconButton(g, ToolRect(i), icons[i], Tools[i], Enabled.Contains(Tools[i]), Tools[i] == "delete", Tools[i] == "pin" && PinActive && Enabled.Contains("pin"));
            }
            IconButton(g, MinRect, "min", "min", true);
            IconButton(g, MaxRect, Maximized ? "restore" : "max", "max", true);
            IconButton(g, CloseRect, "close", "close", true, true);
        }
    }

    /// <summary>Divisória arrastável (vertical) entre a lista e o painel lateral.</summary>
    internal class SplitterBar : PaintedControl
    {
        public event Action<int> Dragged;   // delta em pixels desde o início
        public event Action DragEnded, Reset;
        bool _down, _hover;
        int _startX;
        readonly ToolTip _tip = new ToolTip();
        public SplitterBar() { Cursor = Cursors.VSplit; Width = Theme.S(10); UpdateTip(); I18n.Changed += UpdateTip; }
        void UpdateTip() { if (!IsDisposed) _tip.SetToolTip(this, I18n.T("Arraste para redimensionar · duplo clique volta ao padrão")); }
        protected override void Dispose(bool disposing) { if (disposing) { I18n.Changed -= UpdateTip; _tip.Dispose(); } base.Dispose(disposing); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && e.Clicks == 1) { _down = true; _startX = Cursor.Position.X; Capture = true; } }
        protected override void OnMouseMove(MouseEventArgs e) { if (_down && Dragged != null) Dragged(Cursor.Position.X - _startX); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_down) { _down = false; Capture = false; Invalidate(); if (DragEnded != null) DragEnded(); } }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (Reset != null) Reset(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Fill.Bg(this, g, Theme.Bg);
            Theme.Smooth(g);
            float cx = Width / 2f, cy = Height / 2f;
            if (_hover || _down)
            {
                Theme.FillRound(g, _down ? Theme.Accent : Color.FromArgb(Theme.IsDark ? 120 : 140, Theme.Accent), new RectangleF(cx - Theme.Sf(1.5f), Theme.S(6), Theme.Sf(3), Height - Theme.S(12)), Theme.Sf(1.5f));
            }
            // cápsula central de redimensionamento com pontos/setas para deixar óbvio onde puxar
            float pillW = Theme.Sf(8), pillH = Theme.Sf(_hover || _down ? 44 : 36);
            var pill = new RectangleF(cx - pillW / 2f, cy - pillH / 2f, pillW, pillH);
            Theme.FillAndDrawRound(g, _down ? Theme.Selected : (_hover ? Theme.Hover : Theme.Surface2),
                _down || _hover ? Theme.Accent : Theme.Border, pill, pillW / 2f, 1f);
            var dotBrush = Theme.BrushOf(_down ? Theme.AccentText : (_hover ? Theme.Text : Theme.SubText));
            for (int i = -2; i <= 2; i++)
                g.FillEllipse(dotBrush, cx - Theme.Sf(1.4f), cy + i * Theme.Sf(5.2f) - Theme.Sf(1.4f), Theme.Sf(2.8f), Theme.Sf(2.8f));
        }
    }

    /// <summary>Contêiner com rolagem suave e barra de rolagem personalizada na cor do tema (sem barra nativa do Windows).</summary>
    internal class ThemedScrollHost : Panel, IMessageFilter
    {
        public readonly Panel Body;
        readonly ScrollStrip _strip;
        int _scroll, _contentH;
        bool _filterAdded;

        public ThemedScrollHost()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            AutoScroll = false;
            BackColor = Theme.Bg;
            Body = new Panel { Location = Point.Empty, BackColor = Theme.Bg };
            _strip = new ScrollStrip(this) { Dock = DockStyle.Right, Width = Theme.S(14) };
            Controls.Add(Body);
            Controls.Add(_strip);
            VisibleChanged += (s, e) => SyncFilter();
            HandleCreated += (s, e) => SyncFilter();
            HandleDestroyed += (s, e) => RemoveFilter();
        }

        void SyncFilter()
        {
            if (Visible && IsHandleCreated && !_filterAdded) { Application.AddMessageFilter(this); _filterAdded = true; }
            else if ((!Visible || !IsHandleCreated) && _filterAdded) RemoveFilter();
        }
        void RemoveFilter() { if (_filterAdded) { Application.RemoveMessageFilter(this); _filterAdded = false; } }

        protected override void Dispose(bool disposing) { if (disposing) RemoveFilter(); base.Dispose(disposing); }

        public void SyncContent()
        {
            int maxB = 0;
            for (int i = 0; i < Body.Controls.Count; i++)
            {
                var c = Body.Controls[i];
                if (c.Visible && c.Bottom > maxB) maxB = c.Bottom;
            }
            _contentH = Math.Max(ClientSize.Height, maxB + Theme.S(28));
            int bw = Math.Max(1, ClientSize.Width - _strip.Width);
            if (Body.Width != bw || Body.Height != _contentH) Body.Size = new Size(bw, _contentH);
            SetScroll(_scroll);
        }

        public void SetScroll(int value)
        {
            int max = Math.Max(0, _contentH - ClientSize.Height);
            _scroll = Math.Max(0, Math.Min(value, max));
            if (Body.Top != -_scroll) Body.Top = -_scroll;
            _strip.UpdateState(_contentH, ClientSize.Height, _scroll);
        }

        public void ScrollBy(int delta) { SetScroll(_scroll + delta); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncContent();
        }

        static bool IsInside(Control root, Control target)
        {
            for (var c = target; c != null; c = c.Parent) if (c == root) return true;
            return false;
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || !Visible || IsDisposed) return false; // WM_MOUSEWHEEL
            var top = FindForm();
            if (top == null || Form.ActiveForm != top) return false;
            var pt = Cursor.Position;
            if (!RectangleToScreen(ClientRectangle).Contains(pt)) return false;
            var under = Control.FromHandle(m.HWnd);
            if (under != null && !IsInside(this, under)) return false;
            if (under is TextBox && ((TextBox)under).Multiline && ((TextBox)under).ScrollBars != ScrollBars.None) return false;
            if (under is ComboBox && ((ComboBox)under).DroppedDown) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            ScrollBy(-delta * Theme.S(48) / 120);
            return true;
        }

        sealed class ScrollStrip : PaintedControl
        {
            readonly ThemedScrollHost _host;
            int _contentH, _viewH, _scroll;
            bool _hover, _drag;
            float _dragOff;

            public ScrollStrip(ThemedScrollHost host) { _host = host; BackColor = Theme.Bg; }

            public void UpdateState(int contentH, int viewH, int scroll)
            {
                _contentH = contentH; _viewH = viewH; _scroll = scroll;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { if (!_drag) { _hover = false; Invalidate(); } }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || _contentH <= _viewH) return;
                var thumb = Theme.ScrollbarThumbRect(ClientSize, _contentH, _scroll, true);
                if (e.Y >= thumb.Top - Theme.S(4) && e.Y <= thumb.Bottom + Theme.S(4))
                {
                    _drag = true;
                    _dragOff = e.Y - thumb.Top;
                    Capture = true;
                    Invalidate();
                }
                else
                {
                    float pad = Theme.S(4);
                    float travel = Math.Max(1f, Height - pad * 2f - thumb.Height);
                    float ratio = Math.Max(0f, Math.Min(1f, (e.Y - pad - thumb.Height / 2f) / travel));
                    _host.SetScroll((int)Math.Round(ratio * Math.Max(0, _contentH - _viewH)));
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (!_drag || _contentH <= _viewH) return;
                var thumb = Theme.ScrollbarThumbRect(ClientSize, _contentH, _scroll, true);
                float pad = Theme.S(4);
                float travel = Math.Max(1f, Height - pad * 2f - thumb.Height);
                float ratio = Math.Max(0f, Math.Min(1f, (e.Y - pad - _dragOff) / travel));
                _host.SetScroll((int)Math.Round(ratio * Math.Max(0, _contentH - _viewH)));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (!_drag) return;
                _drag = false;
                Capture = false;
                _hover = ClientRectangle.Contains(e.Location);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Bg);
                Theme.Smooth(e.Graphics);
                Theme.Scrollbar(e.Graphics, ClientSize, _contentH, _scroll, _hover, _drag);
            }
        }
    }
}
