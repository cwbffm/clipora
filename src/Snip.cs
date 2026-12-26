using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Captura no estilo Lightshot: a tela congela, você seleciona a área e edita ali mesmo,
    /// com as ferramentas grudadas na seleção.
    /// </summary>
    internal class SnipOverlay : Form
    {
        public Bitmap Result;
        public string SavedPath;
        public bool SaveAsJpeg;
        public bool Ocr;

        readonly Bitmap _shot;

        readonly Rectangle _vs;
        readonly Store _store;
        Rectangle _sel = Rectangle.Empty;          // seleção (coordenadas da sobreposição)
        readonly List<Shape> _shapes = new List<Shape>();
        readonly Stack<List<Shape>> _undo = new Stack<List<Shape>>();
        readonly Stack<List<Shape>> _redo = new Stack<List<Shape>>();

        enum Drag { None, Creating, Moving, Resizing, Drawing, Erasing }
        Drag _drag;
        int _handle = -1;            // 0..7 (cantos e lados)
        Point _down;
        Rectangle _selAtDown;
        Shape _live;
        Shape _editing;              // texto sendo digitado
        Tool? _tool;                 // null = mover/redimensionar
        Color _color = Color.FromArgb(0xE5, 0x3E, 0x3E);
        float _width = 4;
        bool _palette;
        Point _cur;
        string _hint; DateTime _hintUntil;
        readonly Timer _blink = new Timer { Interval = 500 };
        bool _caret = true;

        static readonly Tool[] Tools = { Tool.Pen, Tool.Line, Tool.Arrow, Tool.Rect, Tool.Ellipse, Tool.Highlighter, Tool.Text, Tool.Number, Tool.Blur, Tool.Eraser };
        static readonly string[] ToolTips = { "Lápis (1)", "Linha (2)", "Seta (3)", "Retângulo (4)", "Elipse (5)", "Marca-texto (6)", "Texto (7)", "Numeração (8)", "Pixelar (9)", "Borracha (0)" };
        static readonly Color[] Palette =
        {
            Color.FromArgb(0xE5, 0x3E, 0x3E), Color.FromArgb(0xF9, 0x73, 0x16), Color.FromArgb(0xFF, 0xD6, 0x0A), Color.FromArgb(0x22, 0xB5, 0x73), Color.FromArgb(0x06, 0xB6, 0xD4),
            Color.FromArgb(0x2F, 0x80, 0xED), Color.FromArgb(0x8B, 0x5C, 0xF6), Color.FromArgb(0xEC, 0x48, 0x99), Color.Black, Color.White
        };

        static readonly int[] StrokeSizes = { 2, 4, 7 };

        // botões calculados a cada pintura
        readonly List<KeyValuePair<Rectangle, string>> _btns = new List<KeyValuePair<Rectangle, string>>();
        Rectangle _vbarRect;
        Rectangle _hbarRect;
        int _hoverBtn = -1;
        string _focusedAction;
        int _actionStart;
        int _announcedActionCount;

        readonly List<Rectangle> _windows;   // janelas visíveis (coordenadas da sobreposição)
        public bool Pin;                     // usuário pediu "Fixar na tela"

        public SnipOverlay(Bitmap shot, Rectangle vs, Store store, List<Rectangle> windows = null)
        {
            _shot = shot; _vs = vs; _store = store;

            _windows = (windows ?? new List<Rectangle>()).Select(w => { w.Offset(-vs.X, -vs.Y); return Rectangle.Intersect(w, new Rectangle(0, 0, vs.Width, vs.Height)); }).Where(w => w.Width > 20 && w.Height > 20).ToList();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = vs;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            var c = CapNative.CursorPos();
            _cur = new Point(c.X - vs.X, c.Y - vs.Y);
            _blink.Tick += (s, e) => { _caret = !_caret; if (_editing != null) Invalidate(); };
            _blink.Start();
        }

        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW; return cp; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = _vs;
            Activate();
            if (Native.IsWindows) Native.ForceForeground(Handle);
        }

        protected override void Dispose(bool disposing) { if (disposing) { _blink.Dispose(); } base.Dispose(disposing); }

        int Px(float v) { return (int)Math.Round(v * Theme.Scale); }

        Rectangle Monitor(Point p)
        {
            var m = CapNative.MonitorAt(new Point(p.X + _vs.X, p.Y + _vs.Y));
            m.Offset(-_vs.X, -_vs.Y);
            return m;
        }

        /// <summary>Janela sob o cursor (para capturar com um clique).</summary>
        Rectangle WindowAt(Point p)
        {
            foreach (var w in _windows) if (w.Contains(p)) return w;
            return Monitor(p);
        }

        Color PixelAt(Point p)
        {
            if (p.X < 0 || p.Y < 0 || p.X >= _shot.Width || p.Y >= _shot.Height) return Color.Black;
            return _shot.GetPixel(p.X, p.Y);
        }

        void CopyColor()
        {
            var c = PixelAt(_cur);
            string hex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
            try { Clipboard.SetText(hex); } catch { }
            Hint(I18n.F("Cor copiada: {0}", hex));
        }

        void Hint(string s) { _hint = s; _hintUntil = DateTime.Now.AddSeconds(1.2); Invalidate(); }

        // ---------------- Alças da seleção ----------------
        Rectangle[] Handles()
        {
            var r = _sel; int h = Px(9);
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            var pts = new[] { new Point(r.Left, r.Top), new Point(cx, r.Top), new Point(r.Right, r.Top), new Point(r.Right, cy),
                              new Point(r.Right, r.Bottom), new Point(cx, r.Bottom), new Point(r.Left, r.Bottom), new Point(r.Left, cy) };
            return pts.Select(p => new Rectangle(p.X - h / 2, p.Y - h / 2, h, h)).ToArray();
        }

        int HandleAt(Point p)
        {
            if (_sel.IsEmpty) return -1;
            var hs = Handles();
            for (int i = 0; i < hs.Length; i++) { var r = hs[i]; r.Inflate(Px(4), Px(4)); if (r.Contains(p)) return i; }
            return -1;
        }

        static Cursor HandleCursor(int i)
        {
            switch (i) { case 0: case 4: return Cursors.SizeNWSE; case 2: case 6: return Cursors.SizeNESW; case 1: case 5: return Cursors.SizeNS; default: return Cursors.SizeWE; }
        }

        // ---------------- Mouse ----------------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (_editing != null) { CommitText(); return; }
                if (_tool != null) { _tool = null; Invalidate(); return; }
                if (!_sel.IsEmpty) { _sel = Rectangle.Empty; _shapes.Clear(); Invalidate(); return; }
                Close(); return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (_focusedAction != null) { _focusedAction = null; Invalidate(); }
            var btn = _btns.FirstOrDefault(b => b.Key.Contains(e.Location));
            if (btn.Value != null) { OnButton(btn.Value); return; }
            if (_palette) { _palette = false; Invalidate(); }
            if (_editing != null) CommitText();
            _down = e.Location; _selAtDown = _sel;

            int h = HandleAt(e.Location);
            if (h >= 0) { _drag = Drag.Resizing; _handle = h; return; }

            if (_tool != null && !_sel.IsEmpty)
            {
                var p = new PointF(e.X, e.Y);
                if (_tool == Tool.Eraser)
                {
                    EraseAt(p);
                    _drag = Drag.Erasing;
                    Invalidate();
                    return;
                }
                if (_tool == Tool.Text)
                {
                    PushUndo();
                    _editing = new Shape { Kind = Tool.Text, Color = _color, Width = Math.Max(14, _width * 4.5f), Text = "" };
                    _editing.Pts.Add(p);
                    _shapes.Add(_editing);
                    Invalidate();
                    return;
                }
                if (_tool == Tool.Number)
                {
                    PushUndo();
                    var s = new Shape { Kind = Tool.Number, Color = _color, Width = Math.Max(22, _width * 6), Number = _shapes.Count(x => x.Kind == Tool.Number) + 1 };
                    s.Pts.Add(p);
                    _shapes.Add(s);
                    Invalidate();
                    return;
                }
                _live = new Shape { Kind = _tool.Value, Color = _tool == Tool.Highlighter ? Color.FromArgb(110, _color) : _color, Width = _tool == Tool.Highlighter ? _width * 4 : _width };
                _live.Pts.Add(p);
                _live.Rect = new RectangleF(p, SizeF.Empty);
                _drag = Drag.Drawing;
                return;
            }
            if (!_sel.IsEmpty && _sel.Contains(e.Location)) { _drag = Drag.Moving; return; }
            // nova seleção
            _sel = new Rectangle(e.Location, Size.Empty);
            _shapes.Clear(); _undo.Clear(); _redo.Clear();
            _drag = Drag.Creating;
        }

        bool EraseAt(PointF p)
        {
            float tol = Math.Max(8f, _width * 1.5f);
            for (int i = _shapes.Count - 1; i >= 0; i--)
            {
                if (_shapes[i].Hit(p, tol))
                {
                    PushUndo();
                    _shapes.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            _cur = e.Location;
            int hb = _btns.FindIndex(b => b.Key.Contains(e.Location));
            bool hoverChanged = hb != _hoverBtn;
            _hoverBtn = hb;
            switch (_drag)
            {
                case Drag.Creating:
                    _sel = Rectangle.FromLTRB(Math.Min(_down.X, e.X), Math.Min(_down.Y, e.Y), Math.Max(_down.X, e.X), Math.Max(_down.Y, e.Y));
                    break;
                case Drag.Moving:
                    {
                        var r = _selAtDown; r.Offset(e.X - _down.X, e.Y - _down.Y);
                        r.X = Math.Max(0, Math.Min(r.X, Width - r.Width)); r.Y = Math.Max(0, Math.Min(r.Y, Height - r.Height));
                        _sel = r;
                        break;
                    }
                case Drag.Resizing:
                    {
                        int l = _selAtDown.Left, t = _selAtDown.Top, rr = _selAtDown.Right, b = _selAtDown.Bottom;
                        int dx = e.X - _down.X, dy = e.Y - _down.Y;
                        if (_handle == 0 || _handle == 6 || _handle == 7) l += dx;
                        if (_handle == 2 || _handle == 3 || _handle == 4) rr += dx;
                        if (_handle == 0 || _handle == 1 || _handle == 2) t += dy;
                        if (_handle == 4 || _handle == 5 || _handle == 6) b += dy;
                        _sel = Rectangle.FromLTRB(Math.Min(l, rr), Math.Min(t, b), Math.Max(l, rr), Math.Max(t, b));
                        break;
                    }
                case Drag.Drawing:
                    {
                        var p = new PointF(e.X, e.Y);
                        bool shift = (ModifierKeys & Keys.Shift) != 0;
                        if (_live.Kind == Tool.Pen || _live.Kind == Tool.Highlighter)
                        {
                            if (shift) p = new PointF(p.X, _live.Pts[0].Y);
                            _live.Pts.Add(p);
                        }
                        else if (_live.Kind == Tool.Line || _live.Kind == Tool.Arrow)
                        {
                            if (_live.Pts.Count > 1) _live.Pts[1] = p; else _live.Pts.Add(p);
                        }
                        else
                        {
                            if (shift && (_live.Kind == Tool.Rect || _live.Kind == Tool.Ellipse))
                            {
                                float d = Math.Max(Math.Abs(p.X - _down.X), Math.Abs(p.Y - _down.Y));
                                p = new PointF(_down.X + Math.Sign(p.X - _down.X) * d, _down.Y + Math.Sign(p.Y - _down.Y) * d);
                            }
                            _live.Rect = RectangleF.FromLTRB(_down.X, _down.Y, p.X, p.Y);
                        }
                        break;
                    }
                case Drag.Erasing:
                    EraseAt(new PointF(e.X, e.Y));
                    break;
                default:
                    int handle = hb < 0 ? HandleAt(e.Location) : -1;
                    if (hb >= 0) Cursor = Cursors.Hand;
                    else if (handle >= 0) Cursor = HandleCursor(handle);
                    else if (_tool != null && _sel.Contains(e.Location)) Cursor = _tool == Tool.Text ? Cursors.IBeam : (_tool == Tool.Eraser ? Cursors.Hand : Cursors.Cross);
                    else Cursor = _tool == null && _sel.Contains(e.Location) ? Cursors.SizeAll : Cursors.Cross;
                    if (!_sel.IsEmpty && !hoverChanged && _hint == null) return;
                    break;
            }
            if (_hint != null && DateTime.Now >= _hintUntil) _hint = null;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (_drag == Drag.Drawing && _live != null)
            {
                var n = Shape.Norm(_live.Rect);
                bool ok = !((_live.Kind == Tool.Rect || _live.Kind == Tool.Ellipse || _live.Kind == Tool.Blur) && (n.Width < 3 || n.Height < 3))
                          && !((_live.Kind == Tool.Line || _live.Kind == Tool.Arrow) && _live.Pts.Count < 2);
                if (ok) { PushUndo(); _shapes.Add(_live); }
                _live = null;
            }
            if (_drag == Drag.Creating && (_sel.Width < 4 || _sel.Height < 4))
            {
                // clique simples: seleciona a janela sob o cursor (ou a tela, se não houver)
                _sel = WindowAt(e.Location);
            }
            _drag = Drag.None;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _width = Math.Max(1, Math.Min(40, _width + (e.Delta > 0 ? 1 : -1)));
            Hint(I18n.F("Espessura: {0}", (int)_width));
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (_tool == null && !_sel.IsEmpty && _sel.Contains(e.Location) && HandleAt(e.Location) < 0) Finish(false);
        }

        // ---------------- Teclado ----------------
        internal static string RemoveLastElement(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var starts = System.Globalization.StringInfo.ParseCombiningCharacters(text);
            int i = starts.Length - 1;
            // Framework 4.8 splits skin modifiers, joined emoji and regional indicators.
            while (i > 0)
            {
                int pos = starts[i];
                int cp = char.IsSurrogatePair(text, pos) ? char.ConvertToUtf32(text, pos) : text[pos];
                if (cp >= 0x1F3FB && cp <= 0x1F3FF || cp >= 0xE0020 && cp <= 0xE007F) { i--; continue; }
                if (i >= 2 && text[starts[i - 1]] == '\u200D') { i -= 2; continue; }
                if (cp >= 0x1F1E6 && cp <= 0x1F1FF)
                {
                    int count = 1;
                    for (int j = i - 1; j >= 0 && char.IsSurrogatePair(text, starts[j]); j--)
                    {
                        int previous = char.ConvertToUtf32(text, starts[j]);
                        if (previous < 0x1F1E6 || previous > 0x1F1FF) break;
                        count++;
                    }
                    if (count % 2 == 0) i--;
                }
                break;
            }
            return text.Substring(0, starts[i]);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (_editing == null) return;
            if (e.KeyChar == '\b') { if (_editing.Text.Length > 0) _editing.Text = RemoveLastElement(_editing.Text); }
            else if (e.KeyChar == '\r') { if ((ModifierKeys & Keys.Shift) != 0) _editing.Text += "\n"; else CommitText(); }
            else if (!char.IsControl(e.KeyChar)) _editing.Text += e.KeyChar;
            e.Handled = true;
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) != 0;
            if (key == Keys.Escape) { if (_editing != null) { CommitText(); return true; } Close(); return true; }
            if (ctrl && key == Keys.V && _editing != null)
            {
                try { if (Clipboard.ContainsText()) { _editing.Text += Clipboard.GetText(); Invalidate(); } } catch { }
                return true;
            }
            if (_editing != null) return base.ProcessCmdKey(ref msg, keyData); // digitando texto
            var modifiers = keyData & Keys.Modifiers;
            if (!_sel.IsEmpty && _drag == Drag.None && key == Keys.Tab &&
                (modifiers == Keys.None || modifiers == Keys.Shift) && MoveActionFocus(modifiers == Keys.Shift))
                return true;
            if (!_sel.IsEmpty && _focusedAction != null && modifiers == Keys.None &&
                (key == Keys.Enter || key == Keys.Space))
            {
                OnButton(_focusedAction);
                return true;
            }
            if (ctrl && key == Keys.C) { Finish(false); return true; }
            if (ctrl && key == Keys.S) { Finish(true); return true; }
            if (ctrl && (key == Keys.Y || (key == Keys.Z && (keyData & Keys.Shift) != 0))) { Redo(); return true; }
            if (ctrl && key == Keys.Z) { Undo(); return true; }
            if (ctrl && key == Keys.A) { _sel = Monitor(_cur); Invalidate(); return true; }
            if (!ctrl && key == Keys.F) { _sel = Monitor(_cur); Invalidate(); return true; }
            if (!ctrl && key == Keys.C) { CopyColor(); return true; }
            if (!ctrl && key == Keys.P && !_sel.IsEmpty) { Pin = true; Finish(false); return true; }
            if (!ctrl && !_sel.IsEmpty && ((key >= Keys.D1 && key <= Keys.D9) || key == Keys.D0))
            {
                int idx = key == Keys.D0 ? 9 : (key - Keys.D1);
                if (idx >= 0 && idx < Tools.Length)
                {
                    _tool = _tool == Tools[idx] ? (Tool?)null : Tools[idx];
                    _palette = false;
                    Hint(_tool.HasValue ? I18n.T(ToolTips[idx]) : I18n.T("Mover / redimensionar"));
                    return true;
                }
            }
            if (key == Keys.O && !_sel.IsEmpty && (keyData & Keys.Modifiers) == Keys.None) { Ocr = true; Finish(false); return true; }
            if (key == Keys.Enter) { if (_sel.IsEmpty) _sel = Monitor(_cur); Finish(false); return true; }
            if (!_sel.IsEmpty && (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down))
            {
                int step = (keyData & Keys.Shift) != 0 ? 10 : 1;
                int dx = key == Keys.Left ? -step : key == Keys.Right ? step : 0, dy = key == Keys.Up ? -step : key == Keys.Down ? step : 0;
                if ((keyData & Keys.Alt) != 0) _sel = new Rectangle(_sel.X, _sel.Y, Math.Max(4, _sel.Width + dx), Math.Max(4, _sel.Height + dy));
                else _sel.Offset(dx, dy);
                Invalidate();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool MoveActionFocus(bool backwards)
        {
            var actions = _btns.Skip(_actionStart).ToList();
            if (actions.Count == 0) return false;
            int index = actions.FindIndex(button => button.Value == _focusedAction);
            int next = index < 0 ? (backwards ? actions.Count - 1 : 0) :
                (index + (backwards ? -1 : 1) + actions.Count) % actions.Count;
            FocusAction(next);
            return true;
        }

        int ActionCount { get { return _sel.IsEmpty || _drag != Drag.None ? 0 : Math.Max(0, _btns.Count - _actionStart); } }

        void NotifyActionCount()
        {
            int count = ActionCount;
            if (count == _announcedActionCount) return;
            _announcedActionCount = count;
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
        }

        void FocusAction(int index)
        {
            if (index < 0 || index >= ActionCount) return;
            _focusedAction = _btns[_actionStart + index].Value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, index);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new CaptureAccessible(this); }

        sealed class CaptureAccessible : Control.ControlAccessibleObject
        {
            readonly SnipOverlay _owner;
            public CaptureAccessible(SnipOverlay owner) : base(owner) { _owner = owner; }
            public override int GetChildCount() { return _owner.ActionCount; }
            public override AccessibleObject GetChild(int index)
            {
                return index >= 0 && index < GetChildCount() ? new ActionAccessible(_owner, _owner._btns[_owner._actionStart + index].Value) : null;
            }
            public override AccessibleObject GetFocused()
            {
                int index = _owner.ActionIndex(_owner._focusedAction);
                return _owner.Focused && index >= 0 ? GetChild(index) : base.GetFocused();
            }
            public override AccessibleObject HitTest(int x, int y)
            {
                Point point = _owner.PointToClient(new Point(x, y));
                for (int i = 0; i < GetChildCount(); i++)
                    if (_owner._btns[_owner._actionStart + i].Key.Contains(point)) return GetChild(i);
                return base.HitTest(x, y);
            }
        }

        int ActionIndex(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < ActionCount; i++)
                if (_btns[_actionStart + i].Value == id) return i;
            return -1;
        }

        sealed class ActionAccessible : AccessibleObject
        {
            readonly SnipOverlay _owner;
            readonly string _id;
            public ActionAccessible(SnipOverlay owner, string id) { _owner = owner; _id = id; }
            public override AccessibleObject Parent { get { return _owner.AccessibilityObject; } }
            public override AccessibleRole Role { get { return AccessibleRole.PushButton; } }
            public override string Name
            {
                get
                {
                    string tip = _owner.TipForButton(_id);
                    int shortcut = tip.LastIndexOf(" (", StringComparison.Ordinal);
                    return shortcut >= 0 ? tip.Substring(0, shortcut) : tip;
                }
                set { }
            }
            public override string Description { get { return _owner.TipForButton(_id); } }
            public override string DefaultAction { get { return Name; } }
            public override Rectangle Bounds
            {
                get
                {
                    int index = _owner.ActionIndex(_id);
                    return index < 0 || !_owner.IsHandleCreated ? Rectangle.Empty :
                        _owner.RectangleToScreen(_owner._btns[_owner._actionStart + index].Key);
                }
            }
            public override AccessibleStates State
            {
                get
                {
                    if (_owner.ActionIndex(_id) < 0) return AccessibleStates.Invisible | AccessibleStates.Unavailable;
                    return AccessibleStates.Focusable | (_owner.Focused && _owner._focusedAction == _id ? AccessibleStates.Focused : AccessibleStates.None);
                }
            }
            public override AccessibleObject Navigate(AccessibleNavigation direction)
            {
                int index = _owner.ActionIndex(_id);
                if (index < 0) return null;
                if (direction == AccessibleNavigation.Next || direction == AccessibleNavigation.Right) return Parent.GetChild(index + 1);
                if (direction == AccessibleNavigation.Previous || direction == AccessibleNavigation.Left) return Parent.GetChild(index - 1);
                return base.Navigate(direction);
            }
            public override void Select(AccessibleSelection flags)
            {
                if ((flags & AccessibleSelection.TakeFocus) == 0 || !_owner.IsHandleCreated) return;
                _owner.Focus();
                _owner.FocusAction(_owner.ActionIndex(_id));
            }
            public override void DoDefaultAction()
            {
                if (!_owner.IsHandleCreated || _owner.ActionIndex(_id) < 0) return;
                _owner.BeginInvoke((Action)(() =>
                {
                    if (!_owner.IsDisposed && _owner.ActionIndex(_id) >= 0) _owner.OnButton(_id);
                }));
            }
        }

        void CommitText()
        {
            if (_editing != null && string.IsNullOrEmpty(_editing.Text)) { _shapes.Remove(_editing); if (_undo.Count > 0) _undo.Pop(); }
            else if (_editing != null)
                using (var bmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(bmp)) using (var f = new Font("Segoe UI Semibold", _editing.Width, GraphicsUnit.Pixel))
                    _editing.TextSize = g.MeasureString(_editing.Text, f);
            _editing = null;
            Invalidate();
        }

        void PushUndo() { _undo.Push(_shapes.ToList()); _redo.Clear(); }
        void Undo()
        {
            if (_editing != null) CommitText();
            if (_undo.Count == 0) return;
            _redo.Push(_shapes.ToList());
            var s = _undo.Pop(); _shapes.Clear(); _shapes.AddRange(s);
            Invalidate();
        }
        void Redo()
        {
            if (_editing != null) CommitText();
            if (_redo.Count == 0) return;
            _undo.Push(_shapes.ToList());
            var s = _redo.Pop(); _shapes.Clear(); _shapes.AddRange(s);
            Invalidate();
        }

        // ---------------- Botões ----------------
        void OnButton(string id)
        {
            if (id.StartsWith("tool:"))
            {
                var t = (Tool)Enum.Parse(typeof(Tool), id.Substring(5));
                _tool = _tool == t ? (Tool?)null : t;
                _palette = false;
            }
            else if (id == "color") _palette = !_palette;
            else if (id.StartsWith("pick:")) { _color = Palette[int.Parse(id.Substring(5))]; _palette = false; }
            else if (id == "pickrgb")
            {
                _palette = false;
                TopMost = false;
                var picked = RgbColorDialog.Pick(this, _color);
                TopMost = true;
                if (picked.HasValue) _color = picked.Value;
            }
            else if (id.StartsWith("size:")) { _width = int.Parse(id.Substring(5)); Hint(I18n.F("Espessura: {0}", (int)_width + "px")); }
            else if (id == "clear") { if (_shapes.Count > 0) { PushUndo(); _shapes.Clear(); _editing = null; Hint(I18n.T("Anotações limpas")); } }
            else if (id == "eyedrop") { CopyColor(); }
            else if (id == "undo") Undo();
            else if (id == "redo") Redo();
            else if (id == "copy") Finish(false);
            else if (id == "ocr") { Ocr = true; Finish(false); }
            else if (id == "save") Finish(true);
            else if (id == "pin") { Pin = true; Finish(false); }
            else if (id == "close") Close();
            Invalidate();
        }

        Bitmap Render()
        {
            var r = Rectangle.Intersect(_sel, new Rectangle(0, 0, _shot.Width, _shot.Height));
            if (r.Width < 1 || r.Height < 1) return null;
            var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawImage(_shot, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(-r.X, -r.Y);
                foreach (var s in _shapes) s.Draw(g, _shot);
            }
            return bmp;
        }

        void Finish(bool save)
        {
            if (_editing != null) CommitText();
            if (_sel.IsEmpty) return;
            var bmp = Render();
            if (bmp == null) return;
            if (save)
            {
                string dir = string.IsNullOrEmpty(_store.Settings.CaptureFolder) ? SnipService.DefaultFolder : _store.Settings.CaptureFolder;
                using (var d = new SaveFileDialog { Filter = I18n.T("PNG (sem perda)|*.png|JPEG (menor)|*.jpg"), FileName = I18n.F("Captura {0}", DateTime.Now.ToString("yyyy-MM-dd HHmmss")), InitialDirectory = Directory.Exists(dir) ? dir : "" })
                {
                    TopMost = false;
                    if (d.ShowDialog(this) != DialogResult.OK) { TopMost = true; bmp.Dispose(); return; }

                    SavedPath = d.FileName; SaveAsJpeg = d.FilterIndex == 2;
                }
            }
            Result = bmp;
            DialogResult = DialogResult.OK;
            Close();
        }

        // ---------------- Desenho ----------------
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImage(_shot, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            var hoveredWindow = _sel.IsEmpty && _drag == Drag.None ? WindowAt(_cur) : Rectangle.Empty;
            var bright = !_sel.IsEmpty ? _sel : hoveredWindow;
            var shade = g.Save();
            if (!bright.IsEmpty) g.ExcludeClip(bright);
            g.FillRectangle(Theme.BrushOf(Color.FromArgb(130, 0, 0, 0)), e.ClipRectangle);
            g.Restore(shade);
            Theme.Smooth(g);
            _btns.Clear();
            _actionStart = 0;

            if (_sel.IsEmpty)
            {
                NotifyActionCount();
                // realça a janela sob o cursor (um clique captura ela)
                var win = hoveredWindow;
                if (!win.IsEmpty) g.DrawRectangle(Theme.PenOf(Theme.Accent, 2), win.X + 1, win.Y + 1, win.Width - 3, win.Height - 3);
                using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(pen, 0, _cur.Y, Width, _cur.Y);
                    g.DrawLine(pen, _cur.X, 0, _cur.X, Height);
                }
                var mon = Monitor(_cur);
                Badge(g, I18n.T("Arraste para selecionar · clique captura a janela realçada · F = tela inteira · C = copiar cor · Esc cancela"), new Point(mon.X + mon.Width / 2, mon.Y + Px(24)), true);
                if (_hint != null && DateTime.Now < _hintUntil) Badge(g, _hint, new Point(_cur.X + Px(16), _cur.Y - Px(34)));
                return;
            }

            // anotações (recortadas à seleção)
            var st = g.Save();
            g.SetClip(_sel);
            foreach (var s in _shapes) s.Draw(g, _shot);
            if (_live != null) _live.Draw(g, _shot);
            if (_editing != null && _caret)
            {
                using (var f = new Font("Segoe UI Semibold", _editing.Width, GraphicsUnit.Pixel))
                {
                    var sz = g.MeasureString(_editing.Text.Length == 0 ? " " : _editing.Text, f);
                    float x = _editing.Pts[0].X + (_editing.Text.Length == 0 ? 2 : sz.Width - 4), y = _editing.Pts[0].Y + 2;
                    using (var pen = new Pen(_editing.Color, 2)) g.DrawLine(pen, x, y, x, y + _editing.Width * 1.25f);
                }
            }
            g.Restore(st);

            // borda dual-contrast e alças modernas
            var outerContrast = Theme.IsDark ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(140, 255, 255, 255);
            g.DrawRectangle(Theme.PenOf(outerContrast, 1f), _sel.X - 1, _sel.Y - 1, _sel.Width + 1, _sel.Height + 1);
            g.DrawRectangle(Theme.PenOf(Theme.Accent, Math.Max(1.5f, Px(1.5f))), _sel.X, _sel.Y, _sel.Width - 1, _sel.Height - 1);
            if (_drag != Drag.Creating)
            {
                float rimW = Math.Max(1.5f, Px(1.5f));
                foreach (var h in Handles())
                {
                    var sh = h; sh.Offset(0, 1);
                    Theme.FillRound(g, Color.FromArgb(85, 0, 0, 0), sh, Px(2));
                    Theme.FillAndDrawRound(g, Color.White, Theme.Accent, h, Px(2), rimW);
                }
            }

            _vbarRect = Rectangle.Empty;
            _hbarRect = Rectangle.Empty;
            var monitor = Monitor(_sel.Location);
            if (_drag == Drag.None) DrawToolbars(g);
            NotifyActionCount();

            DrawSizeBadge(g, monitor);

            if (_drag == Drag.None) DrawHoverTooltip(g, Monitor(new Point(_sel.X + _sel.Width / 2, _sel.Y + _sel.Height / 2)));

            if (_hint != null && DateTime.Now < _hintUntil) Badge(g, _hint, new Point(_cur.X + Px(16), _cur.Y + Px(16)));
        }

        void DrawSizeBadge(Graphics g, Rectangle monitor)
        {
            string text = _sel.Width + " × " + _sel.Height;
            string unit = " px";
            var sz = TextRenderer.MeasureText(g, text, Theme.Mono);
            var usz = TextRenderer.MeasureText(g, unit, Theme.Small);
            int bw = sz.Width + usz.Width + Px(20), bh = Math.Max(sz.Height, usz.Height) + Px(8);
            int pad = Px(8);
            var candidates = new[]
            {
                new Rectangle(_sel.Left, _sel.Top - bh - pad, bw, bh),
                new Rectangle(_sel.Left + pad, _sel.Top + pad, bw, bh),
                new Rectangle(_sel.Left, _sel.Bottom + pad, bw, bh),
                new Rectangle(_sel.Left + pad, _sel.Bottom - bh - pad, bw, bh),
                new Rectangle(_sel.Right - bw, _sel.Top - bh - pad, bw, bh)
            };
            var monArea = new Rectangle(monitor.Left + Px(4), monitor.Top + Px(4), Math.Max(1, monitor.Width - Px(8)), Math.Max(1, monitor.Height - Px(8)));
            var vGuard = _vbarRect.IsEmpty ? Rectangle.Empty : Rectangle.Inflate(_vbarRect, Px(4), Px(4));
            var hGuard = _hbarRect.IsEmpty ? Rectangle.Empty : Rectangle.Inflate(_hbarRect, Px(4), Px(4));
            Rectangle r = candidates[0];
            bool found = false;
            foreach (var c in candidates)
            {
                if (!monArea.Contains(c)) continue;
                if (!vGuard.IsEmpty && c.IntersectsWith(vGuard)) continue;
                if (!hGuard.IsEmpty && c.IntersectsWith(hGuard)) continue;
                r = c; found = true; break;
            }
            if (!found)
            {
                r.X = Math.Max(monArea.Left, Math.Min(r.X, monArea.Right - r.Width));
                r.Y = Math.Max(monArea.Top, Math.Min(r.Y, monArea.Bottom - r.Height));
            }
            float rad = bh / 2f;
            Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 110 : 42, 0, 0, 0), new RectangleF(r.X, r.Y + 2, r.Width, r.Height), rad);
            Theme.FillRound(g, Theme.Surface, r, rad);
            Theme.DrawRound(g, Theme.Border, r, rad);
            int tx = r.X + Px(8);
            var nr = new Rectangle(tx, r.Y, sz.Width + 1, r.Height);
            TextRenderer.DrawText(g, text, Theme.Mono, nr, Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            var ur = new Rectangle(nr.Right + Px(2), r.Y, usz.Width + 1, r.Height);
            TextRenderer.DrawText(g, unit, Theme.Small, ur, Theme.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void DrawToolbars(Graphics g)
        {
            var mon = Monitor(new Point(_sel.X + _sel.Width / 2, _sel.Y + _sel.Height / 2));
            int gap = Px(4), pad = Px(7);

            // A seleção alta usa uma coluna; áreas baixas mantêm todas as ferramentas em duas colunas.
            int sepH = Px(9);
            int availableHeight = Math.Max(1, mon.Height - Px(8) - Px(50));
            bool tall = Math.Min(availableHeight, _sel.Height - Px(12)) >= Px(475) && _sel.Width >= Px(150);
            int columns = tall ? 1 : 2;
            int toolRows = (Tools.Length + columns - 1) / columns;
            int maxToolSize = (availableHeight - 6 * gap - sepH * 3 - pad * 2) / (toolRows + 4);
            if (tall) maxToolSize = Math.Min(maxToolSize, (_sel.Height - Px(12) - 6 * gap - sepH * 3 - pad * 2) / (toolRows + 4));
            int minTool = Math.Min(Px(24), Math.Max(12, maxToolSize));
            int b = Math.Max(minTool, Math.Min(Px(tall ? 40 : 34), maxToolSize));
            int sizeH = Math.Max(12, Math.Min(b, Px(26)));
            int toolWidth = columns * b + (columns - 1) * gap;
            int controlsWidth = Math.Max(toolWidth, Px(tall ? 56 : 48));
            int vw = controlsWidth + pad * 2;
            int vh = toolRows * (b + gap) + b * 3 + sizeH + 6 * gap + sepH * 3 + pad * 2;
            int edge = Px(4), separation = Px(10);
            int vx = _sel.Right + separation;
            int vy = Math.Max(mon.Top + edge, Math.Min(_sel.Top + Px(6), mon.Bottom - vh - edge));
            if (vx + vw > mon.Right - edge)
            {
                vx = _sel.Left - separation - vw;
                if (vx < mon.Left + edge)
                {
                    vx = Math.Max(mon.Left + edge, Math.Min(_sel.Right - vw - Px(6), mon.Right - vw - edge));
                    if (_sel.Top - separation - vh >= mon.Top + edge)
                        vy = _sel.Top - separation - vh;
                    else if (_sel.Bottom + separation + vh <= mon.Bottom - edge)
                        vy = _sel.Bottom + separation;
                }
            }
            var vbar = new Rectangle(vx, vy, vw, vh);
            _vbarRect = vbar;
            Panel(g, vbar, Px(8));

            int toolsX = vbar.X + pad + (controlsWidth - toolWidth) / 2;
            int y = vbar.Y + pad;

            for (int i = 0; i < Tools.Length; i++)
            {
                int col = i % columns, row = i / columns;
                int extraSep = i >= 6 ? sepH - gap : 0;
                if (i == 6)
                {
                    int groupDivY = y + (6 / columns) * (b + gap) + (sepH - gap) / 2;
                    g.DrawLine(Theme.PenOf(Theme.Border), vbar.Left + Px(10), groupDivY, vbar.Right - Px(10), groupDivY);
                }
                var r = new Rectangle(toolsX + col * (b + gap), y + row * (b + gap) + extraSep, b, b);
                bool active = _tool == Tools[i];
                Btn(g, r, "tool:" + Tools[i], active);
                ToolIcons.Draw(g, Tools[i], r, active ? ActiveInk(ActiveFill()) : Theme.Text);
            }

            int toolsBottom = y + toolRows * (b + gap) + (sepH - gap);
            int divY = toolsBottom + (sepH - gap) / 2;
            g.DrawLine(Theme.PenOf(Theme.Border), vbar.X + Px(10), divY, vbar.Right - Px(10), divY);

            // estilo: cor + seletor de espessura (3 pontos)
            int yStyle = toolsBottom + sepH - gap + gap;
            var cr = new Rectangle(vbar.X + pad, yStyle, controlsWidth, b);
            Btn(g, cr, "color", _palette);
            int d = Math.Max(8, Math.Min(Px(18), b - Px(10)));
            int dotX = cr.X + (cr.Width - d) / 2, dotY = cr.Y + (b - d) / 2;
            using (var br = new SolidBrush(_color)) g.FillEllipse(br, dotX, dotY, d, d);
            g.DrawEllipse(Theme.PenOf(Theme.IsDark ? Color.FromArgb(180, 255, 255, 255) : Color.FromArgb(120, 0, 0, 0), 1f), dotX, dotY, d, d);

            int ySize = yStyle + b + gap;
            int slotGap = Px(2);
            int totalW = controlsWidth;
            int slotW = (totalW - slotGap * 2) / 3;
            for (int i = 0; i < StrokeSizes.Length; i++)
            {
                int sz = StrokeSizes[i];
                int sx = vbar.X + pad + i * (slotW + slotGap);
                int sw = i == 2 ? (vbar.X + pad + totalW - sx) : slotW;
                var sr = new Rectangle(sx, ySize, sw, sizeH);
                bool activeSz = Math.Abs(_width - sz) < 0.6f;
                Btn(g, sr, "size:" + sz, activeSz);
                float dotD = Math.Max(3f, Math.Min(sizeH - Px(6), Px(i == 0 ? 5f : i == 1 ? 8.5f : 12.5f)));
                var dr = new RectangleF(sr.X + (sr.Width - dotD) / 2f, sr.Y + (sr.Height - dotD) / 2f, dotD, dotD);
                using (var br = new SolidBrush(activeSz ? Theme.Accent : Theme.SubText)) g.FillEllipse(br, dr);
                if (activeSz) g.DrawEllipse(Theme.PenOf(Theme.IsDark ? Color.White : Theme.Text, 1f), dr);
            }

            // histórico (desfazer / refazer) e utilitários (conta-gotas / limpar)
            int histDivY = ySize + sizeH + (gap + sepH) / 2;
            g.DrawLine(Theme.PenOf(Theme.Border), vbar.X + Px(10), histDivY, vbar.Right - Px(10), histDivY);
            int yUndo = ySize + sizeH + gap + sepH;
            bool canUndo = _undo.Count > 0, canRedo = _redo.Count > 0, canClear = _shapes.Count > 0;
            int half = Math.Max(1, (controlsWidth - gap) / 2);
            var ur = new Rectangle(vbar.X + pad, yUndo, half, b);
            Btn(g, ur, "undo", false, canUndo);
            Theme.Glyph(g, "\uE7A7", ur, canUndo ? Theme.Text : Theme.Disabled);
            var rr = new Rectangle(vbar.X + pad + half + gap, yUndo, half, b);
            Btn(g, rr, "redo", false, canRedo);
            Theme.Glyph(g, "\uE7A6", rr, canRedo ? Theme.Text : Theme.Disabled);

            int yUtil = yUndo + b + gap;
            var er = new Rectangle(vbar.X + pad, yUtil, half, b);
            Btn(g, er, "eyedrop", false, true);
            Theme.Glyph(g, "\uEF3C", er, Theme.Text);
            var clr = new Rectangle(vbar.X + pad + half + gap, yUtil, half, b);
            Btn(g, clr, "clear", false, canClear);
            Theme.Glyph(g, "\uE74D", clr, canClear ? (clr.Contains(_cur) ? Theme.Danger : Theme.Text) : Theme.Disabled);

            // paleta de cores + botão RGB personalizado
            if (_palette)
            {
                int cols = 5, rgbH = Px(26);
                int pd = Math.Max(12, Math.Min(Px(26), (mon.Width - Px(8) - (cols - 1) * gap - pad * 2) / cols));
                int pw = cols * (pd + gap) - gap + pad * 2, ph = 2 * (pd + gap) + rgbH + pad * 2 + Px(4);
                int px = vbar.X - pw - Px(8) >= mon.Left + Px(4) ? vbar.X - pw - Px(8) : vbar.Right + Px(8);
                px = Math.Max(mon.Left + Px(4), Math.Min(px, mon.Right - pw - Px(4)));
                int py = Math.Max(mon.Top + Px(4), Math.Min(cr.Y + b / 2 - ph / 2, mon.Bottom - ph - Px(4)));
                var pr = new Rectangle(px, py, pw, ph);
                Panel(g, pr, Px(8));
                for (int i = 0; i < Palette.Length; i++)
                {
                    var r = new Rectangle(pr.X + pad + (i % cols) * (pd + gap), pr.Y + pad + (i / cols) * (pd + gap), pd, pd);
                    _btns.Add(new KeyValuePair<Rectangle, string>(r, "pick:" + i));
                    using (var br = new SolidBrush(Palette[i])) g.FillEllipse(br, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
                    using (var p = new Pen(Palette[i] == _color ? Theme.Accent : Theme.Border, Palette[i] == _color ? 2.5f : 1)) g.DrawEllipse(p, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
                }
                var rgbR = new Rectangle(pr.X + pad, pr.Bottom - pad - rgbH, pr.Width - pad * 2, rgbH);
                bool rgbHov = rgbR.Contains(_cur);
                _btns.Add(new KeyValuePair<Rectangle, string>(rgbR, "pickrgb"));
                Theme.FillAndDrawRound(g, rgbHov ? Theme.Hover : Theme.Surface2, Theme.Border, rgbR, Px(7), 1f);
                TextRenderer.DrawText(g, I18n.T("Cor RGB…"), Theme.Small, rgbR, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            // Barra de ações alinhada à direita, preferencialmente abaixo da seleção.
            int ab = Px(34), hpad = Px(6);
            var acts = new[] { new[] { "copy", I18n.T("Copiar"), "Ctrl+C" }, new[] { "save", I18n.T("Salvar"), "Ctrl+S" }, new[] { "ocr", I18n.T("OCR"), "O" }, new[] { "pin", I18n.T("Fixar"), "P" }, new[] { "close", I18n.T("Cancelar"), "Esc" } };
            var widths = acts.Select(a => a[0] == "close" ? ab :
                TextRenderer.MeasureText(g, a[1], a[0] == "copy" ? Theme.UiBold : Theme.Ui).Width + Px(38)).ToList();
            int closeGap = Px(6);
            int hw = widths.Sum() + gap * (acts.Length - 1) + hpad * 2 + closeGap, hh = ab + hpad * 2;
            bool iconsOnly = hw > mon.Width - Px(8);
            if (iconsOnly)
            {
                int fit = (mon.Width - Px(8) - gap * (acts.Length - 1) - hpad * 2 - closeGap) / acts.Length;
                int minAb = Math.Min(Px(28), Math.Max(12, fit));
                ab = Math.Max(minAb, Math.Min(ab, fit));
                for (int i = 0; i < widths.Count; i++) widths[i] = ab;
                hw = widths.Sum() + gap * (acts.Length - 1) + hpad * 2 + closeGap;
                hh = ab + hpad * 2;
            }
            int hx = Math.Max(mon.Left + edge, Math.Min(_sel.Right - hw, mon.Right - hw - edge));
            var hbar = PositionActions(mon, vbar, hx, hw, hh, edge, separation);
            _hbarRect = hbar;
            _actionStart = _btns.Count;
            Panel(g, hbar, Px(8));
            int x = hbar.X + hpad;
            for (int i = 0; i < acts.Length; i++)
            {
                if (acts[i][0] == "close")
                {
                    int divider = x + closeGap / 2;
                    g.DrawLine(Theme.PenOf(Theme.Border), divider, hbar.Top + Px(10), divider, hbar.Bottom - Px(10));
                    x += closeGap;
                }
                var r = new Rectangle(x, hbar.Y + hpad, widths[i], ab);
                bool primary = acts[i][0] == "copy";
                _btns.Add(new KeyValuePair<Rectangle, string>(r, acts[i][0]));
                bool hov = r.Contains(_cur);
                float br = Math.Min(Px(9), r.Height / 2f);
                if (primary)
                {
                    Theme.FillRound(g, hov ? Theme.Accent : Theme.AccentDim, r, br);
                    Theme.DrawRound(g, Color.FromArgb(Theme.IsDark ? 45 : 30, 255, 255, 255), new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), Math.Max(2f, br - 1f), 1f);
                }
                else if (hov)
                {
                    bool isClose = acts[i][0] == "close";
                    Theme.FillRound(g, isClose ? Theme.Danger : Theme.Hover, r, br);
                    if (!isClose) Theme.DrawRound(g, Theme.Blend(Theme.Border, Theme.Accent, .52f), r, br);
                }
                bool close = acts[i][0] == "close";
                Color ink = primary ? Theme.InkFor(hov ? Theme.Accent : Theme.AccentDim) : close && hov ? Theme.InkFor(Theme.Danger) : Theme.Text;
                string glyph = close ? "\uE711" : acts[i][0] == "copy" ? "\uE8C8" :
                    acts[i][0] == "ocr" ? "\uE8C1" : acts[i][0] == "pin" ? Theme.GPin : "\uE74E";
                Theme.Glyph(g, glyph, iconsOnly || close ? r : new Rectangle(r.X + Px(7), r.Y, Px(20), r.Height), ink);
                if (!iconsOnly && !close) Theme.Text1(g, acts[i][1], primary ? Theme.UiBold : Theme.Ui, ink,
                    new Rectangle(r.X + Px(28), r.Y, r.Width - Px(33), r.Height));
                if (acts[i][0] == _focusedAction)
                    Theme.DrawRound(g, ink, RectangleF.Inflate(r, -2, -2), Px(6), Theme.Sf(1.5f));
                x += widths[i] + gap;
            }
        }

        Rectangle PositionActions(Rectangle monitor, Rectangle tools, int preferredX, int width, int height, int edge, int gap)
        {
            var area = Rectangle.Inflate(monitor, -edge, -edge);
            int below = _sel.Bottom + gap, above = _sel.Top - gap - height;
            int innerBottom = Math.Max(area.Top, Math.Min(_sel.Bottom - height - Px(6), area.Bottom - height));
            foreach (int y in new[] { below, above, innerBottom, tools.Bottom + edge, tools.Top - height - edge })
            {
                var aligned = new Rectangle(preferredX, y, width, height);
                if (!area.Contains(aligned)) continue;
                if (!aligned.IntersectsWith(tools)) return aligned;
                var left = new Rectangle(tools.Left - width - edge, y, width, height);
                if (area.Contains(left)) return left;
                var right = new Rectangle(tools.Right + edge, y, width, height);
                if (area.Contains(right)) return right;
            }
            return new Rectangle(preferredX, innerBottom, width, height);
        }

        string TipForButton(string id)
        {
            if (id.StartsWith("tool:"))
            {
                var t = (Tool)Enum.Parse(typeof(Tool), id.Substring(5));
                int idx = Array.IndexOf(Tools, t);
                return idx >= 0 && idx < ToolTips.Length ? I18n.T(ToolTips[idx]) : null;
            }
            if (id.StartsWith("size:")) return id.Substring(5) + "px";
            switch (id)
            {
                case "color": return I18n.T("Cor");
                case "eyedrop": return I18n.T("Cor") + " (C)";
                case "clear": return I18n.T("Limpar todas as anotações");
                case "undo": return "Ctrl+Z";
                case "redo": return "Ctrl+Y";
                case "copy": return I18n.T("Copiar") + " (Enter / Ctrl+C)";
                case "ocr": return I18n.T("Extrair texto (OCR)") + " (O)";
                case "save": return I18n.T("Salvar") + " (Ctrl+S)";
                case "pin": return I18n.T("Fixar") + " (P)";
                case "close": return I18n.T("Cancelar") + " (Esc)";
                default: return null;
            }
        }

        void DrawHoverTooltip(Graphics g, Rectangle mon)
        {
            var hit = _focusedAction != null ? _btns.FirstOrDefault(button => button.Value == _focusedAction) :
                _hoverBtn >= 0 && _hoverBtn < _btns.Count ? _btns[_hoverBtn] : default(KeyValuePair<Rectangle, string>);
            if (hit.Value == null) return;
            string tip = TipForButton(hit.Value);
            if (string.IsNullOrEmpty(tip)) return;

            string label = tip, shortcut = null;
            if (tip.EndsWith(")"))
            {
                int open = tip.LastIndexOf(" (");
                if (open > 0)
                {
                    label = tip.Substring(0, open);
                    shortcut = tip.Substring(open + 2, tip.Length - open - 3);
                }
            }

            var lsz = TextRenderer.MeasureText(g, label, Theme.Small);
            Size ssz = shortcut != null ? TextRenderer.MeasureText(g, shortcut, Theme.Mono) : Size.Empty;
            int keyPad = Px(10), innerGap = Px(6);
            int w = lsz.Width + Px(16) + (shortcut != null ? ssz.Width + keyPad + innerGap : 0);
            int h = Math.Max(lsz.Height, ssz.Height) + Px(10);

            int tx = hit.Key.Left + (hit.Key.Width - w) / 2;
            int ty = hit.Key.Top - h - Px(8);
            if (hit.Value.StartsWith("tool:") || hit.Value.StartsWith("size:") || hit.Value == "color" || hit.Value == "undo" || hit.Value == "redo" || hit.Value == "eyedrop" || hit.Value == "clear")
            {
                tx = _vbarRect.Left - w - Px(10);
                if (tx < mon.Left + Px(4)) tx = _vbarRect.Right + Px(10);
                ty = hit.Key.Top + (hit.Key.Height - h) / 2;
            }
            tx = Math.Max(mon.Left + Px(4), Math.Min(tx, mon.Right - w - Px(4)));
            ty = Math.Max(mon.Top + Px(4), Math.Min(ty, mon.Bottom - h - Px(4)));

            var r = new Rectangle(tx, ty, w, h);
            float rad = h / 2f;
            Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 110 : 42, 0, 0, 0), new RectangleF(r.X, r.Y + 2, r.Width, r.Height), rad);
            Theme.FillRound(g, Theme.Surface, r, rad);
            if (Theme.IsDark)
                Theme.DrawRound(g, Color.FromArgb(30, 255, 255, 255), new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), Math.Max(2f, rad - 1f), 1f);
            Theme.DrawRound(g, Theme.Border, r, rad);

            if (shortcut == null)
            {
                TextRenderer.DrawText(g, label, Theme.Small, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }

            int lx = r.X + Px(8);
            var lr = new Rectangle(lx, r.Y, lsz.Width + Px(2), r.Height);
            TextRenderer.DrawText(g, label, Theme.Small, lr, Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            int kw = ssz.Width + keyPad, kh = ssz.Height + Px(4);
            var kr = new Rectangle(r.Right - Px(6) - kw, r.Y + (r.Height - kh) / 2, kw, kh);
            Theme.FillAndDrawRound(g, Theme.Surface2, Theme.Border, kr, Math.Max(3f, Px(5)), 1f);
            var keyInk = Theme.Contrast(Theme.AccentText, Theme.Surface2) >= 4.5 ? Theme.AccentText : Theme.Text;
            TextRenderer.DrawText(g, shortcut, Theme.Mono, kr, keyInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void Panel(Graphics g, Rectangle r, float radius = -1)
        {
            float rad = radius > 0 ? radius : Px(8);
            // Sombra dura (sem desfoque) para separar a bandeja da captura.
            Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 115 : 45, 0, 0, 0), new RectangleF(r.X, r.Y + 2, r.Width, r.Height), rad);
            Theme.FillRound(g, Theme.Surface, r, rad);
            if (Theme.IsDark)
                Theme.DrawRound(g, Color.FromArgb(30, 255, 255, 255), new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), Math.Max(2f, rad - 1f), 1f);
            Theme.DrawRound(g, Theme.Border, r, rad);
        }

        Color ActiveFill()
        {
            return Theme.Blend(Theme.Surface, Theme.Accent, Theme.IsDark ? 0.22f : 0.16f);
        }

        Color ActiveInk(Color fill)
        {
            var ink = Theme.AccentText;
            return Theme.Contrast(ink, fill) >= 4.5 ? ink : Theme.Text;
        }

        void Btn(Graphics g, Rectangle r, string id, bool active, bool enabled = true)
        {
            _btns.Add(new KeyValuePair<Rectangle, string>(r, id));
            if (active)
            {
                Theme.FillRound(g, ActiveFill(), r, Px(7));
                Theme.DrawRound(g, Theme.Accent, r, Px(7), 1.5f);
            }
            else if (enabled && r.Contains(_cur))
            {
                Theme.FillRound(g, Theme.Hover, r, Px(7));
            }
        }

        void Badge(Graphics g, string text, Point at, bool centered = false, Rectangle? bounds = null)
        {
            var sz = TextRenderer.MeasureText(g, text, Theme.Small);
            var r = new Rectangle(at.X, at.Y, sz.Width + Px(14), sz.Height + Px(8));
            if (centered) r.X -= r.Width / 2;
            if (bounds.HasValue)
            {
                var area = bounds.Value;
                r.X = Math.Max(area.Left, Math.Min(r.X, area.Right - r.Width));
                r.Y = Math.Max(area.Top, Math.Min(r.Y, area.Bottom - r.Height));
            }
            Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 110 : 42, 0, 0, 0), new RectangleF(r.X, r.Y + 2, r.Width, r.Height), Px(6));
            Theme.FillRound(g, Theme.Surface, r, Px(6));
            Theme.DrawRound(g, Theme.Border, r, Px(6));
            TextRenderer.DrawText(g, text, Theme.Small, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        public Point SelectionScreen { get { return new Point(_sel.X + _vs.X, _sel.Y + _vs.Y); } }

        internal void DemoHover(Point p) { _cur = p; }

        /// <summary>Para a prévia: simula uma seleção com anotações.</summary>
        internal void DemoState(Rectangle sel)
        {
            _sel = sel;
            var a = new Shape { Kind = Tool.Arrow, Color = _color, Width = 5 };
            a.Pts.Add(new PointF(sel.X + sel.Width * 0.75f, sel.Y + sel.Height * 0.2f)); a.Pts.Add(new PointF(sel.X + sel.Width * 0.45f, sel.Y + sel.Height * 0.45f));
            _shapes.Add(a);
            _shapes.Add(new Shape { Kind = Tool.Rect, Color = _color, Width = 4, Rect = new RectangleF(sel.X + 30, sel.Y + 40, sel.Width * 0.38f, 60) });
            _tool = Tool.Arrow;
            _cur = new Point(sel.Right - 40, sel.Bottom - 30);
        }
    }

    /// <summary>Faz a captura: congela a tela (todos os monitores) e abre a sobreposição.</summary>
    internal class SnipService
    {
        readonly Store _store;
        readonly Func<Bitmap, byte[], System.Threading.Tasks.Task<bool>> _copy;
        bool _busy;

        public bool IsBusy { get { return _busy; } }

        public SnipService(Store store, Func<Bitmap, byte[], System.Threading.Tasks.Task<bool>> copyToClipboard) { _store = store; _copy = copyToClipboard; }

        public static string DefaultFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Capturas de tela"); } }

        public static void SaveImage(Bitmap bmp, string path, bool jpeg)
        {
            if (!jpeg) { bmp.Save(path, ImageFormat.Png); return; }
            using (var rgb = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(rgb)) { g.Clear(Color.White); g.DrawImageUnscaled(bmp, 0, 0); }
                var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                var ps = new EncoderParameters(1); ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                rgb.Save(path, enc, ps);
            }
        }

        /// <summary>Salvamento pedido pelo menu da imagem fixada: a falha aparece na tela em vez de sumir no log.</summary>
        internal static bool TrySaveImage(Bitmap bmp, string path, bool jpeg)
        {
            try { SaveImage(bmp, path, jpeg); return true; }
            catch (Exception ex) { Toast.Show(I18n.T("Não foi possível salvar a captura."), ex.Message); return false; }
        }

        public void Begin(int delaySeconds = 0, Action afterSnapshot = null)
        {
            if (_busy) return;
            _busy = true;
            if (delaySeconds > 0)
            {
                Toast.Show(I18n.F("Capturando em {0} s…", delaySeconds), "");
                var t = new Timer { Interval = delaySeconds * 1000 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); Run(afterSnapshot); };
                t.Start();
                return;
            }
            Run(afterSnapshot);
        }

        async void Run(Action afterSnapshot)
        {
            try { await RunCapture(afterSnapshot); }
            catch (Exception ex) { Toast.Show(I18n.T("Captura de tela"), ex.Message); }
            finally { _busy = false; }
        }

        async System.Threading.Tasks.Task RunCapture(Action afterSnapshot)
        {
            IntPtr prev = IntPtr.Zero;
            Bitmap result = null; string savedPath = null; bool saveAsJpeg = false, pin = false, ocr = false; Point pinAt = Point.Empty;
            try
            {
                var snapshot = await System.Threading.Tasks.Task.Run(() =>
                {
                    var context = CapNative.EnterPerMonitor();
                    try
                    {
                        var area = CapNative.VirtualScreen();
                        var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
                        try
                        {
                            using (var g = Graphics.FromImage(shot)) CapNative.CopyScreen(g, area);
                            return Tuple.Create(shot, area, CapNative.VisibleWindows(IntPtr.Zero));
                        }
                        catch { shot.Dispose(); throw; }
                    }
                    finally { CapNative.Leave(context); }
                });
                prev = CapNative.EnterPerMonitor();
                using (var shot = snapshot.Item1)
                {
                    var vs = snapshot.Item2;
                    var windows = snapshot.Item3;
                    if (afterSnapshot != null) afterSnapshot();
                    using (var ov = new SnipOverlay(shot, vs, _store, windows))
                    {
                        ov.ShowDialog();
                        result = ov.Result; savedPath = ov.SavedPath; saveAsJpeg = ov.SaveAsJpeg; pin = ov.Pin; ocr = ov.Ocr;
                        pinAt = ov.Result != null ? ov.SelectionScreen : Point.Empty;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(I18n.F("Não foi possível capturar a tela: {0}", ex.Message), "Clipora", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                CapNative.Leave(prev);

            }
            if (result == null) return;
            if (ocr)
            {
                using (result)
                    await OcrService.CopyRecognizedTextAsync(() => OcrService.ExtractText(result));
                return;
            }
            using (result)
            {
                byte[] png = await System.Threading.Tasks.Task.Run(() => Store.ToPng(result));
                bool copied = await _copy(result, png);
                if (savedPath != null)
                {
                    string path = savedPath;
                    try
                    {
                        await System.Threading.Tasks.Task.Run(() =>
                        {
                            if (saveAsJpeg) SaveImage(result, path, true);
                            else File.WriteAllBytes(path, png);
                        });
                    }
                    catch (Exception ex)
                    {
                        savedPath = null;
                        Toast.Show(I18n.T("Não foi possível salvar a captura."), ex.Message);
                    }
                }
                else if (_store.Settings.SnipAutoSave)
                {
                    try
                    {
                        string dir = string.IsNullOrEmpty(_store.Settings.CaptureFolder) ? DefaultFolder : _store.Settings.CaptureFolder;
                        savedPath = Path.Combine(dir, I18n.F("Captura {0}", DateTime.Now.ToString("yyyy-MM-dd HHmmssfff")) + ".png");
                        string path = savedPath;
                        await System.Threading.Tasks.Task.Run(() =>
                        {
                            Directory.CreateDirectory(dir);
                            File.WriteAllBytes(path, png);
                        });
                    }
                    catch { savedPath = null; }
                }
                if (pin) { new PinnedImage(new Bitmap(result), pinAt).Show(); }
                else if (copied)
                    Toast.Show(I18n.T("Captura copiada ✓"), result.Width + " × " + result.Height + (savedPath != null ? I18n.F(" · salva em {0}", Path.GetFileName(Path.GetDirectoryName(savedPath))) : I18n.T(" · está no histórico")));
            }
        }
    }

    /// <summary>Imagem "fixada na tela": fica por cima de tudo, dá para mover, ampliar (roda) e fechar (Esc/duplo clique).</summary>
    internal class PinnedImage : Form
    {
        readonly Bitmap _img;
        float _zoom = 1f;
        Point _down; bool _drag;
        readonly ContextMenuStrip _menu = new ContextMenuStrip();

        public PinnedImage(Bitmap img, Point at)
        {
            _img = img;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            Location = at;
            ClientSize = new Size(img.Width + 2, img.Height + 2);
            Cursor = Cursors.SizeAll;
            _menu.Renderer = new DarkMenuRenderer(); _menu.ShowImageMargin = false; _menu.Font = Theme.Ui;
            _menu.Items.Add(I18n.T("Copiar"), null, (s, e) => { try { Clipboard.SetImage(_img); } catch { } });
            _menu.Items.Add(I18n.T("Salvar…"), null, (s, e) =>
            {
                using (var d = new SaveFileDialog { Filter = "PNG|*.png|JPEG|*.jpg", FileName = I18n.F("Captura {0}", DateTime.Now.ToString("yyyy-MM-dd HHmmss")) })
                    if (d.ShowDialog(this) == DialogResult.OK) SnipService.TrySaveImage(_img, d.FileName, d.FilterIndex == 2);
            });
            _menu.Items.Add(I18n.T("Tamanho original"), null, (s, e) => SetZoom(1f));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(I18n.T("Fechar"), null, (s, e) => Close());
            ContextMenuStrip = _menu;
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); else if (e.Control && e.KeyCode == Keys.C) { try { Clipboard.SetImage(_img); } catch { } } };
        }

        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= Native.CS_DROPSHADOW; cp.ExStyle |= Native.WS_EX_TOOLWINDOW; return cp; } }

        void SetZoom(float z)
        {
            var c = new Point(Left + Width / 2, Top + Height / 2);
            _zoom = Math.Max(0.1f, Math.Min(5f, z));
            ClientSize = new Size((int)(_img.Width * _zoom) + 2, (int)(_img.Height * _zoom) + 2);
            Location = new Point(c.X - Width / 2, c.Y - Height / 2);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e) { SetZoom(_zoom * (e.Delta > 0 ? 1.1f : 0.9f)); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _drag = true; _down = e.Location; } }
        protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Location = new Point(Left + e.X - _down.X, Top + e.Y - _down.Y); }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { Close(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = _zoom < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_img, new Rectangle(1, 1, Width - 2, Height - 2));
            g.DrawRectangle(Theme.PenOf(Theme.Accent), 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing) { if (disposing) { _img.Dispose(); _menu.Dispose(); } base.Dispose(disposing); }
    }
}
