using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Instalador do Clipora")]
[assembly: AssemblyProduct("Clipora")]
[assembly: AssemblyDescription("Instalador universal do Clipora 1.0.0 (Usuário ou Administrador)")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace CliporaInstaller
{
    internal static class Program
    {
        public const string AppName = "Clipora";
        public const string AppVersion = "1.0.0";
        const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Clipora";
        const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        public static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            }
            catch { }
        }

        public static bool IsAdmin()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static string DefaultUserDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Clipora");
        }

        public static string DefaultMachineDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Clipora");
        }

        [STAThread]
        static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var opts = InstallOptions.Parse(args);
            if (opts.Uninstall)
            {
                if (opts.Silent) return RunUninstall(opts) ? 0 : 1;
                return RunInteractiveUninstall(opts);
            }
            if (opts.Silent)
            {
                if (opts.AllUsers && !IsAdmin()) return 2;
                return RunInstall(opts, null) ? 0 : 1;
            }
            if (opts.AutoRun)
            {
                using (var form = new SetupForm(opts, true))
                    Application.Run(form);
                return 0;
            }

            using (var form = new SetupForm(opts, false))
                Application.Run(form);
            return 0;
        }

        public static void StopRunningClipora()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("Clipora"))
                {
                    try { p.Kill(); p.WaitForExit(3000); } catch { }
                }
                Thread.Sleep(250);
            }
            catch { }
        }

        public static bool RunInstall(InstallOptions o, Action<int, string> progress)
        {
            try
            {
                Action<int, string> step = (pct, msg) => { if (progress != null) progress(pct, msg); };
                string dir = (o.TargetDir ?? "").Trim();
                if (dir.Length < 3 || dir.StartsWith(@"\\", StringComparison.Ordinal))
                    throw new InvalidOperationException("Pasta de destino inválida.");
                dir = Path.GetFullPath(dir);

                step(10, "Encerrando instâncias anteriores do Clipora…");
                StopRunningClipora();

                step(25, "Preparando pasta de instalação…");
                Directory.CreateDirectory(dir);

                step(45, "Extraindo Clipora.exe…");
                string exePath = Path.Combine(dir, "Clipora.exe");
                ExtractGzipResource("Clipora.exe.gz", exePath);

                step(65, "Copiando documentação…");
                string readmePath = Path.Combine(dir, "LEIAME.txt");
                ExtractRawResource("LEIAME.txt", readmePath);

                step(75, "Instalando desinstalador…");
                string uninstPath = Path.Combine(dir, "Desinstalar.exe");
                string selfPath = Application.ExecutablePath;
                if (!string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstPath), StringComparison.OrdinalIgnoreCase))
                    File.Copy(selfPath, uninstPath, true);

                if (o.StartMenuShortcut)
                {
                    step(82, "Criando atalho no Menu Iniciar…");
                    string smRoot = Environment.GetFolderPath(o.AllUsers
                        ? Environment.SpecialFolder.CommonPrograms
                        : Environment.SpecialFolder.Programs);
                    string smDir = Path.Combine(smRoot, AppName);
                    Directory.CreateDirectory(smDir);
                    CreateShortcut(Path.Combine(smDir, "Clipora.lnk"), exePath, dir, "Clipora — Área de transferência e captura de tela");
                    CreateShortcut(Path.Combine(smDir, "Desinstalar Clipora.lnk"), uninstPath, dir, "Desinstalar o Clipora", "--uninstall");
                }

                if (o.DesktopShortcut)
                {
                    step(88, "Criando atalho na Área de Trabalho…");
                    string desk = Environment.GetFolderPath(o.AllUsers
                        ? Environment.SpecialFolder.CommonDesktopDirectory
                        : Environment.SpecialFolder.DesktopDirectory);
                    CreateShortcut(Path.Combine(desk, "Clipora.lnk"), exePath, dir, "Clipora — Área de transferência e captura de tela");
                }

                if (o.StartWithWindows)
                {
                    step(92, "Configurando inicialização com o Windows…");
                    using (var rk = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                        if (rk != null) rk.SetValue(AppName, "\"" + exePath + "\"");
                }

                if (!o.SkipRegistry)
                {
                    step(96, "Registrando em Aplicativos Instalados…");
                    var hive = o.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;
                    using (var uk = hive.CreateSubKey(UninstallRegPath))
                    {
                        if (uk != null)
                        {
                            long kb = new FileInfo(exePath).Length / 1024;
                            uk.SetValue("DisplayName", AppName);
                            uk.SetValue("DisplayVersion", AppVersion);
                            uk.SetValue("Publisher", AppName);
                            uk.SetValue("DisplayIcon", exePath);
                            uk.SetValue("InstallLocation", dir);
                            uk.SetValue("InstallScope", o.AllUsers ? "machine" : "user");
                            uk.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                            uk.SetValue("QuietUninstallString", "\"" + uninstPath + "\" --uninstall --silent");
                            uk.SetValue("EstimatedSize", (int)Math.Max(1, kb), RegistryValueKind.DWord);
                            uk.SetValue("NoModify", 1, RegistryValueKind.DWord);
                            uk.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        }
                    }
                }

                step(100, "Instalação concluída!");
                if (o.LaunchAfter && !o.Silent)
                {
                    try { Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = dir, UseShellExecute = true }); }
                    catch { }
                }
                return true;
            }
            catch (Exception ex)
            {
                if (!o.Silent)
                    MessageBox.Show("Erro durante a instalação:\n" + ex.Message, "Instalador do Clipora", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        static int RunInteractiveUninstall(InstallOptions o)
        {
            string dir = ResolveUninstallDir(o);
            bool machineScope = IsMachineInstall(dir);
            if (machineScope && !IsAdmin())
            {
                try
                {
                    var psi = new ProcessStartInfo(Application.ExecutablePath, "--uninstall --dir \"" + dir + "\"")
                    {
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    Process.Start(psi);
                    return 0;
                }
                catch { return 1; }
            }
            if (MessageBox.Show("Deseja desinstalar o Clipora de:\n" + dir + "\n\n(Seus backups externos e dados pessoais em %AppData% são preservados.)",
                "Desinstalar Clipora", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return 0;

            o.TargetDir = dir;
            o.AllUsers = machineScope;
            bool ok = RunUninstall(o);
            if (ok) MessageBox.Show("O Clipora foi desinstalado com sucesso.", "Clipora", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return ok ? 0 : 1;
        }

        static string ResolveUninstallDir(InstallOptions o)
        {
            if (!string.IsNullOrEmpty(o.TargetDir)) return Path.GetFullPath(o.TargetDir);
            return Path.GetDirectoryName(Application.ExecutablePath);
        }

        static bool IsMachineInstall(string dir)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(UninstallRegPath))
                {
                    if (k != null)
                    {
                        var loc = k.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(loc) && string.Equals(Path.GetFullPath(loc), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
            catch { }
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return !string.IsNullOrEmpty(pf) && dir.StartsWith(pf, StringComparison.OrdinalIgnoreCase);
        }

        public static bool RunUninstall(InstallOptions o)
        {
            try
            {
                string dir = ResolveUninstallDir(o);
                StopRunningClipora();

                // Remove atalhos
                SafeDeleteFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Clipora.lnk"));
                SafeDeleteDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName));
                if (o.AllUsers || IsAdmin())
                {
                    SafeDeleteFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Clipora.lnk"));
                    SafeDeleteDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName));
                }

                // Remove registros
                if (!o.SkipRegistry)
                {
                    try { using (var rk = Registry.CurrentUser.OpenSubKey(RunRegPath, true)) if (rk != null) rk.DeleteValue(AppName, false); } catch { }
                    try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false); } catch { }
                    if (o.AllUsers || IsAdmin())
                        try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegPath, false); } catch { }
                }

                // Remove arquivos instalados
                SafeDeleteFile(Path.Combine(dir, "Clipora.exe"));
                SafeDeleteFile(Path.Combine(dir, "LEIAME.txt"));

                string uninst = Path.Combine(dir, "Desinstalar.exe");
                string self = Path.GetFullPath(Application.ExecutablePath);
                if (File.Exists(uninst) && !string.Equals(self, Path.GetFullPath(uninst), StringComparison.OrdinalIgnoreCase))
                {
                    SafeDeleteFile(uninst);
                    try { if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir, false); } catch { }
                }
                else if (File.Exists(uninst))
                {
                    // Auto-remoção segura após encerrar este processo
                    string cmd = "/c ping 127.0.0.1 -n 2 >nul & del /f /q \"" + uninst.Replace("\"", "") + "\" & rmdir \"" + dir.Replace("\"", "") + "\"";
                    Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false });
                }
                return true;
            }
            catch { return false; }
        }

        static void SafeDeleteFile(string p) { try { if (File.Exists(p)) File.Delete(p); } catch { } }
        static void SafeDeleteDir(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } }

        static void ExtractGzipResource(string resName, string destFile)
        {
            using (var rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (rs == null) throw new InvalidOperationException("Recurso ausente: " + resName);
                string tmp = destFile + ".tmp";
                using (var gz = new GZipStream(rs, CompressionMode.Decompress))
                using (var fs = File.Create(tmp))
                    gz.CopyTo(fs);
                if (File.Exists(destFile)) File.Replace(tmp, destFile, null);
                else File.Move(tmp, destFile);
            }
        }

        static void ExtractRawResource(string resName, string destFile)
        {
            using (var rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (rs == null) return;
                using (var fs = File.Create(destFile)) rs.CopyTo(fs);
            }
        }

        static void CreateShortcut(string lnkPath, string target, string workDir, string desc, string args = "")
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return;
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                if (!string.IsNullOrEmpty(args))
                    st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.ReleaseComObject(sc);
                Marshal.ReleaseComObject(shell);
            }
            catch { }
        }
    }

    internal class InstallOptions
    {
        public bool AllUsers;
        public string TargetDir = Program.DefaultUserDir();
        public bool StartMenuShortcut = true;
        public bool DesktopShortcut = true;
        public bool StartWithWindows;
        public bool LaunchAfter = true;
        public bool Silent;
        public bool Uninstall;
        public bool AutoRun;
        public bool SkipRegistry;

        public static InstallOptions Parse(string[] args)
        {
            var o = new InstallOptions();
            if (args == null) return o;
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").ToLowerInvariant();
                if (a == "--allusers" || a == "--admin") { o.AllUsers = true; o.TargetDir = Program.DefaultMachineDir(); }
                else if (a == "--user") { o.AllUsers = false; o.TargetDir = Program.DefaultUserDir(); }
                else if (a == "--dir" && i + 1 < args.Length) { o.TargetDir = args[++i]; }
                else if (a == "--silent" || a == "/s") { o.Silent = true; o.LaunchAfter = false; }
                else if (a == "--uninstall") { o.Uninstall = true; }
                else if (a == "--autorun") { o.AutoRun = true; }
                else if (a == "--no-shortcuts") { o.StartMenuShortcut = false; o.DesktopShortcut = false; }
                else if (a == "--no-desktop") { o.DesktopShortcut = false; }
                else if (a == "--no-startmenu") { o.StartMenuShortcut = false; }
                else if (a == "--startup") { o.StartWithWindows = true; }
                else if (a == "--no-launch") { o.LaunchAfter = false; }
                else if (a == "--no-reg") { o.SkipRegistry = true; }
            }
            return o;
        }

        public string ToElevatedArgs()
        {
            var sb = new StringBuilder();
            sb.Append(AllUsers ? "--allusers " : "--user ");
            sb.Append("--dir \"").Append((TargetDir ?? "").Replace("\"", "")).Append("\" ");
            if (!StartMenuShortcut) sb.Append("--no-startmenu ");
            if (!DesktopShortcut) sb.Append("--no-desktop ");
            if (StartWithWindows) sb.Append("--startup ");
            if (!LaunchAfter) sb.Append("--no-launch ");
            sb.Append("--autorun");
            return sb.ToString();
        }
    }

    internal class SetupForm : Form
    {
        static readonly Color Bg = Color.FromArgb(0x11, 0x13, 0x18);
        static readonly Color Surface = Color.FromArgb(0x18, 0x1C, 0x24);
        static readonly Color Border = Color.FromArgb(0x28, 0x2F, 0x3D);
        static readonly Color TextMain = Color.FromArgb(0xF1, 0xF5, 0xF9);
        static readonly Color TextSub = Color.FromArgb(0x94, 0xA3, 0xB8);
        static readonly Color Accent = Color.FromArgb(0x34, 0xD3, 0x99);
        static readonly Color OnAccent = Color.FromArgb(0x0F, 0x12, 0x11);

        readonly InstallOptions _opts;
        readonly RadioButton _rbUser, _rbAdmin;
        readonly TextBox _txtDir;
        readonly CheckBox _chkStartMenu, _chkDesktop, _chkStartup, _chkLaunch;
        readonly Button _btnInstall, _btnCancel, _btnBrowse;
        readonly ProgressBar _prog;
        readonly Label _lblStatus;
        bool _installing;

        public SetupForm(InstallOptions opts, bool autoStart)
        {
            _opts = opts;
            Text = "Instalador do Clipora " + Program.AppVersion;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(520, 445);
            BackColor = Bg;
            ForeColor = TextMain;
            Font = new Font("Segoe UI", 9.5f);
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch { }
            HandleCreated += (s, e) => Program.ApplyDarkTitleBar(Handle);

            var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Surface };
            header.Paint += (s, e) =>
            {
                e.Graphics.DrawLine(new Pen(Border), 0, header.Height - 1, header.Width, header.Height - 1);
                e.Graphics.FillRectangle(new SolidBrush(Accent), 0, 0, header.Width, 3);
            };
            var lblTitle = new Label { Text = "Clipora " + Program.AppVersion, Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = TextMain, AutoSize = true, Location = new Point(24, 15) };
            var lblSub = new Label { Text = "Instalador Universal para Windows (Usuário ou Administrador)", Font = new Font("Segoe UI", 9.2f), ForeColor = TextSub, AutoSize = true, Location = new Point(25, 46) };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);
            Controls.Add(header);

            int y = 94;
            var lblScope = new Label { Text = "MODO DE INSTALAÇÃO", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Accent, AutoSize = true, Location = new Point(24, y) };
            Controls.Add(lblScope); y += 22;

            _rbUser = new RadioButton { Text = "Apenas para mim (usuário atual — sem precisar de administrador)", Checked = !opts.AllUsers, AutoSize = true, ForeColor = TextMain, Location = new Point(26, y) };
            _rbUser.CheckedChanged += (s, e) => { if (_rbUser.Checked) { _opts.AllUsers = false; _txtDir.Text = Program.DefaultUserDir(); UpdateInstallLabel(); } };
            Controls.Add(_rbUser); y += 26;

            _rbAdmin = new RadioButton { Text = "Para todos os usuários do computador (requer Administrador)", Checked = opts.AllUsers, AutoSize = true, ForeColor = TextMain, Location = new Point(26, y) };
            _rbAdmin.CheckedChanged += (s, e) => { if (_rbAdmin.Checked) { _opts.AllUsers = true; _txtDir.Text = Program.DefaultMachineDir(); UpdateInstallLabel(); } };
            Controls.Add(_rbAdmin); y += 34;

            var lblDir = new Label { Text = "PASTA DE DESTINO", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Accent, AutoSize = true, Location = new Point(24, y) };
            Controls.Add(lblDir); y += 22;

            _txtDir = new TextBox { Text = opts.TargetDir, Location = new Point(24, y), Width = 382, BackColor = Surface, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle };
            _btnBrowse = new Button { Text = "Procurar…", Location = new Point(414, y - 1), Size = new Size(82, 26), FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = TextMain };
            _btnBrowse.FlatAppearance.BorderColor = Border;
            _btnBrowse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog { Description = "Escolha a pasta de instalação do Clipora", SelectedPath = _txtDir.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) _txtDir.Text = d.SelectedPath;
            };
            Controls.Add(_txtDir);
            Controls.Add(_btnBrowse);
            y += 38;

            var lblOpts = new Label { Text = "OPÇÕES", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Accent, AutoSize = true, Location = new Point(24, y) };
            Controls.Add(lblOpts); y += 22;

            _chkStartMenu = new CheckBox { Text = "Criar atalho no Menu Iniciar", Checked = opts.StartMenuShortcut, AutoSize = true, ForeColor = TextMain, Location = new Point(26, y) };
            Controls.Add(_chkStartMenu); y += 24;
            _chkDesktop = new CheckBox { Text = "Criar atalho na Área de Trabalho", Checked = opts.DesktopShortcut, AutoSize = true, ForeColor = TextMain, Location = new Point(26, y) };
            Controls.Add(_chkDesktop); y += 24;
            _chkStartup = new CheckBox { Text = "Iniciar o Clipora junto com o Windows", Checked = opts.StartWithWindows, AutoSize = true, ForeColor = TextMain, Location = new Point(26, y) };
            Controls.Add(_chkStartup); y += 24;
            _chkLaunch = new CheckBox { Text = "Abrir o Clipora ao concluir", Checked = opts.LaunchAfter, AutoSize = true, ForeColor = TextMain, Location = new Point(26, y) };
            Controls.Add(_chkLaunch); y += 34;

            _lblStatus = new Label { Text = "Pronto para instalar (100% local e offline).", ForeColor = TextSub, AutoSize = false, Bounds = new Rectangle(24, y, 472, 20) };
            Controls.Add(_lblStatus); y += 22;

            _prog = new ProgressBar { Location = new Point(24, y), Size = new Size(472, 10), Style = ProgressBarStyle.Continuous, Minimum = 0, Maximum = 100 };
            Controls.Add(_prog); y += 22;

            _btnCancel = new Button { Text = "Cancelar", Location = new Point(282, y), Size = new Size(96, 34), FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = TextMain };
            _btnCancel.FlatAppearance.BorderColor = Border;
            _btnCancel.Click += (s, e) => Close();

            _btnInstall = new Button { Text = "Instalar", Location = new Point(386, y), Size = new Size(110, 34), FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = OnAccent, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnInstall.Click += (s, e) => StartInstall();

            Controls.Add(_btnCancel);
            Controls.Add(_btnInstall);
            UpdateInstallLabel();

            if (autoStart) Shown += (s, e) => StartInstall();
        }

        void UpdateInstallLabel()
        {
            _btnInstall.Text = (_rbAdmin.Checked && !Program.IsAdmin()) ? "Instalar (Admin)" : "Instalar";
        }

        void StartInstall()
        {
            if (_installing) return;
            _opts.AllUsers = _rbAdmin.Checked;
            _opts.TargetDir = _txtDir.Text.Trim();
            _opts.StartMenuShortcut = _chkStartMenu.Checked;
            _opts.DesktopShortcut = _chkDesktop.Checked;
            _opts.StartWithWindows = _chkStartup.Checked;
            _opts.LaunchAfter = _chkLaunch.Checked;

            if (_opts.AllUsers && !Program.IsAdmin())
            {
                try
                {
                    var psi = new ProcessStartInfo(Application.ExecutablePath, _opts.ToElevatedArgs())
                    {
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    Process.Start(psi);
                    Close();
                }
                catch
                {
                    _lblStatus.Text = "Elevação de administrador cancelada.";
                }
                return;
            }

            _installing = true;
            _rbUser.Enabled = _rbAdmin.Enabled = _txtDir.Enabled = _btnBrowse.Enabled = false;
            _chkStartMenu.Enabled = _chkDesktop.Enabled = _chkStartup.Enabled = _chkLaunch.Enabled = false;
            _btnInstall.Enabled = _btnCancel.Enabled = false;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = Program.RunInstall(_opts, (pct, msg) =>
                {
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _prog.Value = Math.Max(0, Math.Min(100, pct));
                            _lblStatus.Text = msg;
                        }));
                    }
                    catch { }
                });
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _installing = false;
                        if (ok)
                        {
                            _btnInstall.Text = "Concluir";
                            _btnInstall.Enabled = true;
                            _btnInstall.Click -= (s2, e2) => StartInstall();
                            _btnInstall.Click += (s2, e2) => Close();
                            MessageBox.Show("Clipora " + Program.AppVersion + " instalado com sucesso em:\n" + _opts.TargetDir,
                                "Instalação concluída", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            Close();
                        }
                        else
                        {
                            _rbUser.Enabled = _rbAdmin.Enabled = _txtDir.Enabled = _btnBrowse.Enabled = true;
                            _chkStartMenu.Enabled = _chkDesktop.Enabled = _chkStartup.Enabled = _chkLaunch.Enabled = true;
                            _btnInstall.Enabled = _btnCancel.Enabled = true;
                        }
                    }));
                }
                catch { }
            });
        }
    }
}
