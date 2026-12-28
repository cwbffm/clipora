using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ClclModerno
{
    internal static class HookNative
    {
        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr hMod, uint thread);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern IntPtr GetModuleHandle(string name);
    }

    /// <summary>
    /// Linha de execução só dos ganchos globais de teclado e mouse. O Windows chama o gancho a cada tecla e
    /// a cada movimento do mouse, no laço de mensagens de quem o instalou. Se fosse a janela do Clipora,
    /// qualquer pausa dela (sincronização numa pasta de rede, pintura pesada) travaria o mouse e o teclado
    /// do sistema inteiro e, passado o limite, o Windows desligaria o gancho sem avisar.
    /// Aqui o laço só atende os ganchos; o trabalho de verdade vai para a janela por BeginInvoke.
    /// </summary>
    internal static class HookThread
    {
        static readonly object Gate = new object();
        static Control _host;
        static bool _failed;

        static Control Host
        {
            get
            {
                lock (Gate)
                {
                    if (_host != null || _failed) return _host;
                    var ready = new System.Threading.Tasks.TaskCompletionSource<Control>();
                    try
                    {
                        var thread = new System.Threading.Thread(() =>
                        {
                            Control created = null;
                            try
                            {
                                var control = new Control();
                                var handle = control.Handle; // cria a janela nesta linha de execução
                                created = control;
                            }
                            catch (Exception ex) { CrashLog.Write("Linha dos ganchos", ex); }
                            ready.TrySetResult(created);
                            if (created != null) Application.Run();
                        });
                        thread.IsBackground = true;
                        thread.Name = "Clipora - ganchos de teclado e mouse";
                        thread.Priority = System.Threading.ThreadPriority.AboveNormal;
                        thread.SetApartmentState(System.Threading.ApartmentState.STA);
                        thread.Start();
                        if (ready.Task.Wait(5000)) _host = ready.Task.Result;
                    }
                    catch (Exception ex) { CrashLog.Write("Linha dos ganchos", ex); }
                    _failed = _host == null; // sem a linha própria, os ganchos ficam na janela como antes
                    return _host;
                }
            }
        }

        /// <summary>Executa na linha dos ganchos e espera o resultado (no máximo 3 segundos).</summary>
        public static T Run<T>(Func<T> work)
        {
            var host = Host;
            if (host == null || !host.InvokeRequired) return work();
            try
            {
                var pending = host.BeginInvoke(work);
                if (!pending.AsyncWaitHandle.WaitOne(3000)) return default(T);
                return (T)host.EndInvoke(pending);
            }
            catch (ObjectDisposedException) { return work(); }
            catch (InvalidOperationException) { return work(); }
        }
    }

    /// <summary>
    /// Expansor de abreviações: observa o que é digitado (em qualquer programa) e, quando o fim do texto
    /// bate com a abreviação de um modelo, apaga a abreviação e cola o modelo.
    /// Usa ToUnicodeEx com a opção "não alterar o estado do teclado", para não estragar acentos (ABNT2).
    /// </summary>
    internal class Expander : IDisposable
    {
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder buf, int bufSize, uint flags, IntPtr hkl);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern short GetKeyState(int vk);

        const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
        const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207;

        readonly HookNative.HookProc _kbProc, _mouseProc; // mantidos vivos (não podem ser coletados)
        volatile IntPtr _kbHook, _mouseHook;
        readonly StringBuilder _buf = new StringBuilder(64);
        readonly byte[] _kbState = new byte[256];
        readonly StringBuilder _charBuf = new StringBuilder(8);
        readonly Control _ui;
        volatile Dictionary<string, Template> _abbr = new Dictionary<string, Template>(StringComparer.Ordinal);
        public Action<Template, int> Expand; // (modelo, quantos caracteres apagar)
        public Func<bool> Enabled = () => true;

        public Expander(Control uiThread)
        {
            _ui = uiThread;
            _kbProc = KeyboardProc;
            _mouseProc = MouseProc;
        }

        public bool Active { get { return _kbHook != IntPtr.Zero; } }

        public void Start()
        {
            if (!Native.IsWindows || _kbHook != IntPtr.Zero) return;
            HookThread.Run(() =>
            {
                var mod = HookNative.GetModuleHandle(null);
                _kbHook = HookNative.SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
                _mouseHook = HookNative.SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, mod, 0);
                return true;
            });
        }

        public void Stop()
        {
            if (_kbHook == IntPtr.Zero && _mouseHook == IntPtr.Zero) return;
            HookThread.Run(() =>
            {
                if (_kbHook != IntPtr.Zero) { HookNative.UnhookWindowsHookEx(_kbHook); _kbHook = IntPtr.Zero; }
                if (_mouseHook != IntPtr.Zero) { HookNative.UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
                _buf.Clear(); // o texto digitado só é mexido na linha dos ganchos
                return true;
            });
        }

        public void Dispose() { Stop(); }

        /// <summary>Atualiza a lista de abreviações a partir dos modelos.</summary>
        public void Load(IEnumerable<Template> templates)
        {
            var d = new Dictionary<string, Template>(StringComparer.Ordinal);
            foreach (var t in templates)
                if (!string.IsNullOrEmpty(t.Abbrev) && t.Abbrev.Length >= 2 && !d.ContainsKey(t.Abbrev)) d[t.Abbrev] = t;
            _abbr = d;
        }

        public int Count { get { return _abbr.Count; } }

        IntPtr MouseProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0)
                {
                    int m = w.ToInt32();
                    if (m == WM_LBUTTONDOWN || m == WM_RBUTTONDOWN || m == WM_MBUTTONDOWN) _buf.Clear(); // clicou em outro lugar
                }
            }
            catch { } // um erro aqui dentro (gancho do Windows) fecharia o programa
            return HookNative.CallNextHookEx(_mouseHook, code, w, l);
        }

        IntPtr KeyboardProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0 && _abbr.Count > 0 && (w.ToInt32() == WM_KEYDOWN || w.ToInt32() == WM_SYSKEYDOWN))
                {
                    var k = (HookNative.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(HookNative.KBDLLHOOKSTRUCT));
                    if ((k.flags & 0x10) == 0 && Enabled()) // ignora teclas que nós mesmos enviamos
                    {
                        if (Handle(k)) return (IntPtr)1; // engole a última tecla da abreviação
                    }
                }
            }
            catch { }
            return HookNative.CallNextHookEx(_kbHook, code, w, l);
        }

        bool Down(int vk) { return (GetKeyState(vk) & 0x8000) != 0 || Native.GetAsyncKeyStateSafe(vk); }

        bool Handle(HookNative.KBDLLHOOKSTRUCT k)
        {
            var vk = (Keys)k.vkCode;
            switch (vk)
            {
                case Keys.ShiftKey: case Keys.LShiftKey: case Keys.RShiftKey:
                case Keys.ControlKey: case Keys.LControlKey: case Keys.RControlKey:
                case Keys.Menu: case Keys.LMenu: case Keys.RMenu: case Keys.Capital:
                    return false;
                case Keys.Back:
                    // Ctrl+Backspace apaga a palavra inteira na tela: o que estava no buffer deixa de valer
                    if (Down(0x11)) _buf.Clear();
                    else if (_buf.Length > 0) _buf.Length--;
                    return false;
                case Keys.Enter: case Keys.Tab: case Keys.Escape: case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Delete: case Keys.Insert:
                case Keys.LWin: case Keys.RWin:
                    _buf.Clear();
                    return false;
            }
            bool ctrl = Down(0x11), alt = Down(0x12);
            if ((ctrl && !alt) || (alt && !ctrl)) { _buf.Clear(); return false; } // atalhos; Ctrl+Alt = AltGr (gera caracteres)

            Array.Clear(_kbState, 0, 256);
            if (Down(0x10)) { _kbState[0x10] = 0x80; _kbState[0xA0] = 0x80; }
            if (ctrl && alt) { _kbState[0x11] = 0x80; _kbState[0x12] = 0x80; _kbState[0xA2] = 0x80; _kbState[0xA5] = 0x80; }
            if ((GetKeyState(0x14) & 1) != 0) _kbState[0x14] = 0x01;
            uint pid;
            var hkl = GetKeyboardLayout(Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid));
            _charBuf.Clear();
            int n = ToUnicodeEx(k.vkCode, k.scanCode, _kbState, _charBuf, _charBuf.Capacity, 4 /* não mexe no estado (acentos) */, hkl);
            if (n <= 0) return false; // tecla morta (´ ~ ^) ou sem caractere
            for (int i = 0; i < n; i++)
            {
                if (char.IsControl(_charBuf[i])) { _buf.Clear(); return false; }
            }
            for (int i = 0; i < n; i++) _buf.Append(_charBuf[i]);
            if (_buf.Length > 64) _buf.Remove(0, _buf.Length - 64);

            int bufLen = _buf.Length;
            char lastCh = _buf[bufLen - 1];
            var abbr = _abbr;
            foreach (var kv in abbr)
            {
                var ab = kv.Key;
                int abLen = ab.Length;
                if (abLen > bufLen || ab[abLen - 1] != lastCh || !EndsWithBuf(_buf, ab)) continue;
                // abreviação que começa com letra/número precisa estar no início de uma palavra
                int start = bufLen - abLen;
                if (char.IsLetterOrDigit(ab[0]) && start > 0 && char.IsLetterOrDigit(_buf[start - 1])) continue;
                var tp = kv.Value;
                int erase = abLen - n; // a última tecla é engolida; o resto foi digitado
                _buf.Clear();
                _ui.BeginInvoke((Action)(() => { if (Expand != null) Expand(tp, erase); }));
                return true;
            }
            return false;
        }

        static bool EndsWithBuf(StringBuilder sb, string suffix)
        {
            int offset = sb.Length - suffix.Length;
            for (int i = 0; i < suffix.Length; i++)
                if (sb[offset + i] != suffix[i]) return false;
            return true;
        }
    }

    /// <summary>Aviso flutuante discreto perto do cursor (não rouba o foco).</summary>
    internal class Toast : Form
    {
        static Toast _current;
        readonly string _title, _text;
        readonly Timer _timer = new Timer();

        Toast(string title, string text, int ms)
        {
            _title = title; _text = text;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            BackColor = Theme.Surface;
            using (var g = CreateGraphics())
            {
                int w = Math.Max(TextRenderer.MeasureText(g, title, Theme.UiBold).Width, TextRenderer.MeasureText(g, text, Theme.Small).Width);
                Size = new Size(Math.Min(Theme.S(460), w + Theme.S(30)), Theme.S(text.Length > 0 ? 56 : 36));
            }
            _timer.Interval = ms;
            _timer.Tick += (s, e) => { _timer.Stop(); Close(); };
        }

        protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/ | 0x20 /*TRANSPARENT*/; cp.ClassStyle |= Native.CS_DROPSHADOW; return cp; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Surface);
            Theme.Smooth(g);
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Accent, new RectangleF(Theme.S(6), Theme.S(8), Theme.S(3), Height - Theme.S(16)), Theme.Sf(1.5f));
            Theme.Text1(g, _title, Theme.UiBold, Theme.Text, new Rectangle(Theme.S(16), Theme.S(6), Width - Theme.S(22), Theme.S(22)));
            if (_text.Length > 0) Theme.Text1(g, _text, Theme.Small, Theme.SubText, new Rectangle(Theme.S(16), Theme.S(28), Width - Theme.S(22), Theme.S(20)));
        }

        internal static Control Ui;

        public static void Show(string title, string text, int ms = 1800)
        {
            try
            {
                var ui = Ui;
                if (ui == null && Application.OpenForms.Count > 0) ui = Application.OpenForms[0];
                if (ui != null && ui.InvokeRequired)
                {
                    if (!ui.IsDisposed && ui.IsHandleCreated)
                        ui.BeginInvoke((Action)(() => Show(title, text, ms)));
                    return;
                }
                if (ui == null && System.Threading.Thread.CurrentThread.GetApartmentState() != System.Threading.ApartmentState.STA)
                    return;
                if (_current != null && !_current.IsDisposed) _current.Close();
                var t = new Toast(title, text ?? "", ms);
                var c = Cursor.Position;
                var wa = Screen.FromPoint(c).WorkingArea;
                t.Location = new Point(Math.Min(c.X + 16, wa.Right - t.Width - 8), Math.Min(c.Y + 20, wa.Bottom - t.Height - 8));
                t.Show();
                t._timer.Start();
                _current = t;
            }
            catch { }
        }
    }

    /// <summary>
    /// Assume a tecla Print Screen no lugar do Windows: intercepta a tecla em baixo nível
    /// (funciona com o programa minimizado/na bandeja) e impede que o Windows a use.
    /// </summary>
    internal class KeyboardShortcutOverride : IDisposable
    {
        readonly HookNative.HookProc _proc;
        volatile IntPtr _hook;
        readonly Control _ui;
        bool _swallowUp;
        readonly uint _key;
        public int Mods;
        public volatile bool Paused; // enquanto o usuário escolhe um atalho
        public Action Pressed;

        public KeyboardShortcutOverride(Control ui, uint key) { _ui = ui; _key = key; _proc = Proc; }
        public bool Active { get { return _hook != IntPtr.Zero; } }

        public bool Start()
        {
            if (!Native.IsWindows) return false;
            if (_hook != IntPtr.Zero) return true;
            return HookThread.Run(() =>
            {
                if (_hook == IntPtr.Zero) _hook = HookNative.SetWindowsHookEx(13, _proc, HookNative.GetModuleHandle(null), 0);
                return _hook != IntPtr.Zero;
            });
        }

        public void Stop()
        {
            if (_hook == IntPtr.Zero) { _swallowUp = false; return; }
            HookThread.Run(() =>
            {
                _swallowUp = false;
                if (_hook != IntPtr.Zero) { HookNative.UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
                return true;
            });
        }
        public void Dispose() { Stop(); }

        int CurrentMods()
        {
            int m = 0;
            if (Native.GetAsyncKeyStateSafe(0x11)) m |= Native.MOD_CONTROL;
            if (Native.GetAsyncKeyStateSafe(0x12)) m |= Native.MOD_ALT;
            if (Native.GetAsyncKeyStateSafe(0x10)) m |= Native.MOD_SHIFT;
            if (Native.GetAsyncKeyStateSafe(0x5B) || Native.GetAsyncKeyStateSafe(0x5C)) m |= Native.MOD_WIN;
            return m;
        }

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0 && !Paused)
                {
                    var k = (HookNative.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(HookNative.KBDLLHOOKSTRUCT));
                    if (k.vkCode == _key && (k.flags & 0x10) == 0)
                    {
                        int msg = w.ToInt32();
                        bool down = msg == 0x100 || msg == 0x104, up = msg == 0x101 || msg == 0x105;
                        if (down && _swallowUp) return (IntPtr)1;
                        if (down && CurrentMods() == Mods)
                        {
                            _swallowUp = true;
                            _ui.BeginInvoke((Action)(() => { if (Active && !Paused && Pressed != null) Pressed(); }));
                            return (IntPtr)1; // o Windows não recebe a tecla
                        }
                        if (up && _swallowUp) { _swallowUp = false; return (IntPtr)1; }
                    }
                }
            }
            catch { }
            return HookNative.CallNextHookEx(_hook, code, w, l);
        }
    }

    /// <summary>
    /// Percebe um clique do mouse fora da janela do Clipora (mesmo quando ela não está em foco,
    /// por exemplo depois de colar um emoji em outro programa). Fica ligado só enquanto a janela está aberta.
    /// </summary>
    internal class ClickOutsideHook : IDisposable
    {
        readonly HookNative.HookProc _proc;
        volatile IntPtr _hook;
        readonly Control _ui;
        public Action<Point> Clicked;

        public ClickOutsideHook(Control ui) { _ui = ui; _proc = Proc; }

        public void Start()
        {
            if (!Native.IsWindows || _hook != IntPtr.Zero) return;
            HookThread.Run(() =>
            {
                if (_hook == IntPtr.Zero) _hook = HookNative.SetWindowsHookEx(14, _proc, HookNative.GetModuleHandle(null), 0);
                return true;
            });
        }

        public void Stop()
        {
            if (_hook == IntPtr.Zero) return;
            HookThread.Run(() =>
            {
                if (_hook != IntPtr.Zero) { HookNative.UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
                return true;
            });
        }
        public void Dispose() { Stop(); }

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                int msg = w.ToInt32();
                if (code >= 0 && (msg == 0x201 || msg == 0x204 || msg == 0x207)) // botão esquerdo, direito, meio
                {
                    var k = (HookNative.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(HookNative.MSLLHOOKSTRUCT));
                    var p = new Point(k.pt.X, k.pt.Y);
                    _ui.BeginInvoke((Action)(() => { if (Clicked != null) Clicked(p); }));
                }
            }
            catch { }
            return HookNative.CallNextHookEx(_hook, code, w, l);
        }
    }
}
