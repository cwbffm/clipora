using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClclModerno
{
    /// <summary>
    /// Mantém o ícone dos atalhos do Clipora (área de trabalho e Menu Iniciar) na cor do tema.
    /// O ícone de dentro do Clipora.exe não pode mudar com o programa aberto, então o Clipora grava um .ico do tema
    /// na pasta de dados e aponta para ele só os atalhos que abrem este mesmo Clipora.exe.
    /// </summary>
    internal static class AppIconSync
    {
        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

        /// <summary>Atualiza os atalhos se o tema mudou desde a última vez. Silencioso: qualquer falha só é registrada.</summary>
        public static void Apply(Store store)
        {
            if (!Native.IsWindows || store == null) return;
            try
            {
                string key = Theme.AppIconKey;
                string dir = store.Dir;
                // nome muda com o tema: o Windows guarda ícones em cache pelo caminho do arquivo
                string iconPath = Path.Combine(dir, "icone-" + key + ".ico");
                Directory.CreateDirectory(dir);
                if (!File.Exists(iconPath)) Theme.SaveAppIcon(iconPath, Theme.Accent, Theme.IsDark);
                string exe = Application.ExecutablePath;
                int changed = 0;
                foreach (var lnk in Shortcuts())
                    if (Point(lnk, exe, iconPath)) changed++;
                // Atalhos de outros usuários podem continuar apontando para ícones anteriores.
                if (changed > 0) SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED: o Explorer redesenha os ícones
            }
            catch (Exception ex) { CrashLog.Write("ERRO ao atualizar o ícone dos atalhos", ex); }
        }

        static IEnumerable<string> Shortcuts()
        {
            var roots = new[]
            {
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                string folder;
                try { folder = Environment.GetFolderPath(root); } catch { continue; }
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                bool deep = root == Environment.SpecialFolder.Programs || root == Environment.SpecialFolder.CommonPrograms;
                IEnumerable<string> files;
                try
                {
                    // no Menu Iniciar o atalho fica na pasta "Clipora"; procura só nomes com "Clipora" para não abrir todos os atalhos
                    files = Directory.GetFiles(folder, "*Clipora*.lnk", SearchOption.TopDirectoryOnly)
                        .Concat(deep ? Directory.GetDirectories(folder, "*Clipora*").SelectMany(d => Directory.GetFiles(d, "*.lnk")) : Enumerable.Empty<string>())
                        .ToList();
                }
                catch { continue; }
                foreach (var f in files) if (seen.Add(f)) yield return f;
            }
        }

        /// <summary>Aponta o ícone do atalho para o .ico do tema, se o atalho abre este Clipora.exe.</summary>
        static bool Point(string lnkPath, string exe, string iconPath)
        {
            object shell = null, link = null;
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                var lt = link.GetType();
                string target = (string)lt.InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null);
                if (!string.Equals(Path.GetFullPath(target ?? ""), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) return false;
                string want = iconPath + ",0";
                string current = (string)lt.InvokeMember("IconLocation", BindingFlags.GetProperty, null, link, null);
                if (string.Equals(current, want, StringComparison.OrdinalIgnoreCase)) return false;
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { want });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                return true;
            }
            catch (UnauthorizedAccessException) { return false; } // atalho de todos os usuários sem permissão de administrador
            catch (TargetInvocationException) { return false; }
            catch (ArgumentException) { return false; }
            finally
            {
                if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }
    }
    /// <summary>
    /// Ícone dos avisos do Windows (os balões da bandeja viram notificações). O Windows mostra no cabeçalho do
    /// aviso o ícone do "aplicativo" dono da janela da bandeja e guarda esse ícone em cache. Para ele acompanhar o
    /// tema, a janela da bandeja ganha uma identidade própria por tema (Clipora.Avisos.<tema>), registrada em
    /// HKCU\Software\Classes\AppUserModelId com o nome "Clipora" e um PNG na cor do tema. Ao trocar de tema,
    /// a identidade antiga é apagada: só existe uma por vez.
    /// </summary>
    internal static class NotificationIdentity
    {
        const string Prefix = "Clipora.Avisos.";
        const string Root = @"Software\Classes\AppUserModelId";

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PropertyKey { public Guid FormatId; public int PropertyId; }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr Pointer; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll")]
        static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, out IPropertyStore store);

        static string _applied;

        /// <summary>Ajusta a identidade da janela da bandeja ao tema atual. Silencioso: falhas só vão para o log.</summary>
        public static void Apply(NotifyIcon tray, Store store)
        {
            if (!Native.IsWindows || tray == null || store == null) return;
            try
            {
                string key = Theme.AppIconKey;
                string id = Prefix + key;
                if (id == _applied) return;
                IntPtr hwnd = TrayWindow(tray);
                if (hwnd == IntPtr.Zero) return;

                Directory.CreateDirectory(store.Dir);
                string png = Path.Combine(store.Dir, "aviso-" + key + ".png");
                if (!File.Exists(png))
                    using (var bmp = Theme.AppBitmap(256, Theme.Accent, Theme.IsDark)) bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);

                using (var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Root))
                {
                    if (root == null) return;
                    foreach (var old in root.GetSubKeyNames())
                        if (old.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(old, id, StringComparison.OrdinalIgnoreCase))
                            try { root.DeleteSubKeyTree(old); } catch (Exception ex) { CrashLog.Write("Avisos: apagar identidade antiga", ex); }
                    using (var app = root.CreateSubKey(id))
                    {
                        app.SetValue("DisplayName", "Clipora");
                        app.SetValue("IconUri", png);
                    }
                }
                SetWindowAppId(hwnd, id);
                _applied = id;

                foreach (var f in Directory.GetFiles(store.Dir, "aviso-*.png")) // PNGs de temas anteriores
                    if (!string.Equals(f, png, StringComparison.OrdinalIgnoreCase))
                        try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            catch (Exception ex) { CrashLog.Write("ERRO ao ajustar o ícone dos avisos", ex); }
        }

        static IntPtr TrayWindow(NotifyIcon tray)
        {
            var field = typeof(NotifyIcon).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance);
            var window = field == null ? null : field.GetValue(tray) as NativeWindow;
            return window == null ? IntPtr.Zero : window.Handle;
        }

        static void SetWindowAppId(IntPtr hwnd, string id)
        {
            var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
            IPropertyStore props;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out props) != 0 || props == null) return;
            var pkey = new PropertyKey { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 }; // PKEY_AppUserModel_ID
            var value = new PropVariant { Type = 31 /* VT_LPWSTR */, Pointer = Marshal.StringToCoTaskMemUni(id) };
            try
            {
                props.SetValue(ref pkey, ref value);
                props.Commit();
            }
            finally
            {
                Marshal.FreeCoTaskMem(value.Pointer);
                Marshal.ReleaseComObject(props);
            }
        }
    }
}
