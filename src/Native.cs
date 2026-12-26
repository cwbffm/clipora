using System;
using System.Runtime.InteropServices;

namespace ClclModerno
{
    internal static class Native
    {
        public static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;

        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool EmptyClipboard();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool CloseClipboard();

        public const int WM_CLOSE = 0x0010;
        public const int WM_QUERYENDSESSION = 0x0011;
        public const int WM_ENDSESSION = 0x0016;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_CLIPBOARDUPDATE = 0x031D;
        public const int MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;
        public const int EM_SETCUEBANNER = 0x1501;
        public const int CS_DROPSHADOW = 0x00020000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);
        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("shcore.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int SetProcessDpiAwareness(int v);
        [DllImport("shcore.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint dx, out uint dy);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr MonitorFromPoint(System.Drawing.Point p, int flags);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int SetWindowTheme(IntPtr hWnd, string subApp, string subIdList);

        /// <summary>Texto nítido em cada monitor: pede ao Windows "DPI por monitor (V2)".</summary>
        public static void EnableDpiAwareness()
        {
            if (!IsWindows) return;
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        /// <summary>Escala (1.0 = 100%) do monitor que contém o ponto.</summary>
        public static float ScaleAt(System.Drawing.Point p)
        {
            if (!IsWindows) return Theme.Scale;
            try
            {
                uint dx, dy;
                if (GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out dx, out dy) == 0 && dx > 0) return dx / 96f;
            }
            catch { }
            return Theme.Scale;
        }

        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
        [DllImport("dwmapi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int DwmFlush();
        /// <summary>Esconde (ou mostra) a janela das capturas de tela — usado para ler o que está atrás dela.</summary>
        public static bool ExcludeFromCapture(IntPtr hwnd, bool exclude)
        {
            if (!IsWindows) return false;
            try { bool ok = SetWindowDisplayAffinity(hwnd, exclude ? 0x11u : 0u); if (ok) DwmFlush(); return ok; } catch { return false; }
        }
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern short GetAsyncKeyState(int vKey);
        public static bool GetAsyncKeyStateSafe(int vk)
        {
            if (!IsWindows) return false;
            try { return (GetAsyncKeyState(vk) & 0x8000) != 0; } catch { return false; }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder sb, int max);

        [DllImport("dwmapi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public int type; public InputUnion u; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [DllImport("user32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint SendInput(uint n, INPUT[] inputs, int size);

        private const uint KEYEVENTF_KEYUP = 0x0002;

        private static INPUT Key(ushort vk, bool up)
        {
            var i = new INPUT();
            i.type = 1;
            i.u.ki.wVk = vk;
            i.u.ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
            return i;
        }

        /// <summary>Solta modificadores ainda pressionados e envia Ctrl+V.</summary>
        public static void SendCtrlV()
        {
            if (!IsWindows) return;
            var list = new System.Collections.Generic.List<INPUT>();
            foreach (ushort vk in new ushort[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }) // Shift, Ctrl, Alt, LWin, RWin
                if ((GetAsyncKeyState(vk) & 0x8000) != 0) list.Add(Key(vk, true));
            list.Add(Key(0x11, false));
            list.Add(Key(0x56, false));
            list.Add(Key(0x56, true));
            list.Add(Key(0x11, true));
            var arr = list.ToArray();
            SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>Envia uma tecla (com Ctrl opcional), soltando antes os modificadores ainda pressionados.</summary>
        public static void SendKey(ushort vk, bool ctrl = false, int times = 1)
        {
            if (!IsWindows || times <= 0) return;
            var list = new System.Collections.Generic.List<INPUT>();
            foreach (ushort m in new ushort[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
                if ((GetAsyncKeyState(m) & 0x8000) != 0) list.Add(Key(m, true));
            if (ctrl) list.Add(Key(0x11, false));
            for (int i = 0; i < times; i++) { list.Add(Key(vk, false)); list.Add(Key(vk, true)); }
            if (ctrl) list.Add(Key(0x11, true));
            var arr = list.ToArray();
            SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>
        /// Com Alt/Win ainda apertado (atalho Alt+C), envia uma tecla "vazia" (0xE8) para o Windows não tratar
        /// o soltar do Alt como "abrir/fechar menu" — era isso que fechava o menu sozinho.
        /// </summary>
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr WindowFromPoint(System.Drawing.Point p);
        public static IntPtr RootOf(IntPtr h) { if (!IsWindows || h == IntPtr.Zero) return h; try { var r = GetAncestor(h, 2); return r == IntPtr.Zero ? h : r; } catch { return h; } }
        public static IntPtr WindowAt(System.Drawing.Point p) { if (!IsWindows) return IntPtr.Zero; try { return WindowFromPoint(p); } catch { return IntPtr.Zero; } }

        // ----- leveza -----
        [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr GetCurrentProcess();
        /// <summary>Devolve ao Windows a memória que o Clipora não está usando (fica leve parado na bandeja).</summary>
        public static void TrimMemory()
        {
            if (!IsWindows) return;
            try { SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1)); } catch { }
        }

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern bool UnhookWinEvent(IntPtr hook);
        static WinEventProc _fgProc; // mantém vivo enquanto o gancho existir

        /// <summary>O Windows avisa quando a janela em primeiro plano muda (sem precisar ficar verificando).</summary>
        public static IntPtr WatchForeground(Action changed)
        {
            if (!IsWindows) return IntPtr.Zero;
            try
            {
                _fgProc = (h, ev, hwnd, o, c, t, tm) => { try { changed(); } catch { } };
                return SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, _fgProc, 0, 0, 0); // EVENT_SYSTEM_FOREGROUND, fora do processo
            }
            catch { return IntPtr.Zero; }
        }

        public static void UnwatchForeground(IntPtr hook) { if (hook != IntPtr.Zero) try { UnhookWinEvent(hook); } catch { } }

        public static void MaskMenuKey()
        {
            if (!IsWindows) return;
            try
            {
                bool alt = (GetAsyncKeyState(0x12) & 0x8000) != 0, win = (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;
                if (!alt && !win) return;
                var arr = new[] { Key(0xE8, false), Key(0xE8, true) };
                SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            }
            catch { }
        }

        public static void ForceForeground(IntPtr hwnd)
        {
            if (!IsWindows || hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
            uint pid;
            uint target = GetWindowThreadProcessId(hwnd, out pid);
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            uint me = GetCurrentThreadId();
            bool a1 = false, a2 = false;
            if (fgThread != 0 && fgThread != me) a1 = AttachThreadInput(me, fgThread, true);
            if (target != 0 && target != me && target != fgThread) a2 = AttachThreadInput(me, target, true);
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
            if (a1) AttachThreadInput(me, fgThread, false);
            if (a2) AttachThreadInput(me, target, false);
        }

        // Janelas cujo canto o Windows arredondou (só o 11 aceita): nelas o Clipora desenha o contorno e o do sistema sai.
        static readonly System.Collections.Generic.HashSet<IntPtr> _rounded = new System.Collections.Generic.HashSet<IntPtr>();
        const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
        public static bool IsRounded(IntPtr hwnd) { return _rounded.Contains(hwnd); }

        static void SetRounded(IntPtr hwnd, bool round)
        {
            int v = round ? 2 : 1; // DWMWCP_ROUND / DWMWCP_DONOTROUND
            if (DwmSetWindowAttribute(hwnd, 33, ref v, 4) == 0 && round) _rounded.Add(hwnd);
            else _rounded.Remove(hwnd);
        }

        static void SetBorderColor(IntPtr hwnd, bool ownRim)
        {
            var b = Theme.Border;
            int border = ownRim && IsRounded(hwnd) ? DWMWA_COLOR_NONE : b.R | (b.G << 8) | (b.B << 16);
            DwmSetWindowAttribute(hwnd, 34, ref border, 4);
        }

        public static void ApplyFrame(IntPtr hwnd, bool dark, bool roundCorners, bool ownRim = false)
        {
            if (!IsWindows || hwnd == IntPtr.Zero) return;
            try
            {
                int on = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4);
                if (roundCorners) SetRounded(hwnd, true);
                SetBorderColor(hwnd, ownRim);
            }
            catch { }
        }

        /// <summary>Cantos arredondados (Windows 11) ligados/desligados.</summary>
        public static void SetCorners(IntPtr hwnd, bool round)
        {
            if (!IsWindows || hwnd == IntPtr.Zero) return;
            try { SetRounded(hwnd, round); SetBorderColor(hwnd, true); } catch { } // só a janela principal usa, e ela desenha o contorno
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO
        {
            public int cbSize, flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO info);
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);

        /// <summary>Posição do cursor de texto (caret) da janela em foco, se houver.</summary>
        public static System.Drawing.Point? CaretPosition(IntPtr window)
        {
            if (!IsWindows || window == IntPtr.Zero) return null;
            try
            {
                uint pid;
                uint tid = GetWindowThreadProcessId(window, out pid);
                var gi = new GUITHREADINFO();
                gi.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                if (!GetGUIThreadInfo(tid, ref gi) || gi.hwndCaret == IntPtr.Zero) return null;
                var p = new POINT { X = gi.rcCaret.Left, Y = gi.rcCaret.Bottom };
                ClientToScreen(gi.hwndCaret, ref p);
                if (p.X == 0 && p.Y == 0) return null;
                return new System.Drawing.Point(p.X, p.Y);
            }
            catch { return null; }
        }

        [DllImport("kernel32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint flags, System.Text.StringBuilder name, ref int size);
        [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool CloseHandle(IntPtr handle);

        /// <summary>Nome do executável (sem .exe) dono da janela.</summary>
        public static string ProcessName(IntPtr hwnd)
        {
            if (!IsWindows || hwnd == IntPtr.Zero) return "";
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";
                // Process.ProcessName lista todos os processos do sistema; isto consulta só o dono.
                IntPtr process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
                if (process != IntPtr.Zero)
                    try
                    {
                        var name = new System.Text.StringBuilder(1024);
                        int size = name.Capacity;
                        if (QueryFullProcessImageName(process, 0, name, ref size))
                            return System.IO.Path.GetFileNameWithoutExtension(name.ToString());
                    }
                    finally { CloseHandle(process); }
                // sem nome, a lista de apps ignorados deixaria de valer: tenta o caminho antigo
                using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.ProcessName;
            }
            catch { return ""; }
        }

        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr region, uint flags);
        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        /// <summary>
        /// Congela a pintura da janela enquanto muitos controles mudam de lugar e depois redesenha tudo de uma vez
        /// (evita a janela "piscar" e travar pintando cada passo intermediário).
        /// </summary>
        public static void FreezePaint(System.Windows.Forms.Control c, bool freeze)
        {
            if (!IsWindows || c == null || c.IsDisposed || !c.IsHandleCreated) return;
            try
            {
                SendMessage(c.Handle, 0x000B /*WM_SETREDRAW*/, freeze ? IntPtr.Zero : (IntPtr)1, IntPtr.Zero);
                if (!freeze) RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW|FRAME
            }
            catch { }
        }

        /// <summary>Milissegundos desde a última tecla ou movimento do mouse (em qualquer programa).</summary>
        public static int IdleMilliseconds
        {
            get
            {
                if (!IsWindows) return int.MaxValue;
                try
                {
                    var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
                    if (!GetLastInputInfo(ref info)) return 0;
                    return (int)unchecked((uint)Environment.TickCount - info.dwTime);
                }
                catch { return 0; }
            }
        }

        /// <summary>Começa a arrastar a janela como se fosse pela barra de título.</summary>
        public static void DragMove(IntPtr hwnd)
        {
            if (!IsWindows) return;
            ReleaseCapture();
            SendMessage(hwnd, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
        }

        public static void SetCueBanner(IntPtr editHwnd, string text)
        {
            if (!IsWindows) return;
            try { SendMessage(editHwnd, EM_SETCUEBANNER, (IntPtr)1, text); } catch { }
        }

        public static void SetCueBannerLater(System.Windows.Forms.TextBox tb, string text)
        {
            if (tb.IsHandleCreated) SetCueBanner(tb.Handle, text);
            else tb.HandleCreated += (s, e) => SetCueBanner(tb.Handle, text);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max);
        public static string ClassName(IntPtr hwnd)
        {
            if (!IsWindows || hwnd == IntPtr.Zero) return "";
            var sb = new System.Text.StringBuilder(128);
            GetClassName(hwnd, sb, 128);
            return sb.ToString();
        }

        public static string GetWindowTitle(IntPtr hwnd)
        {
            if (!IsWindows || hwnd == IntPtr.Zero) return "";
            var sb = new System.Text.StringBuilder(256);
            GetWindowText(hwnd, sb, 256);
            return sb.ToString();
        }
    }
}
