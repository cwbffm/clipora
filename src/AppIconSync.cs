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
                // remove os ícones de temas antigos
                foreach (var old in Directory.GetFiles(dir, "icone-*.ico"))
                    if (!string.Equals(old, iconPath, StringComparison.OrdinalIgnoreCase))
                        try { File.Delete(old); } catch { }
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
}
