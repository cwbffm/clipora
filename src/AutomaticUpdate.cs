using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ClclModerno
{
    internal static class AutomaticUpdate
    {
        const int MaxPackage = 100 * 1024 * 1024;
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F6E3C21-5B4A-4D7E-9A1C-4C1B0FA10001}_is1";

        public sealed class Release
        {
            public string tag_name { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
            public Asset[] assets { get; set; }
        }

        public sealed class Asset
        {
            public string name { get; set; }
            public string state { get; set; }
            public string browser_download_url { get; set; }
            public string digest { get; set; }
            public long size { get; set; }
        }

        public static Asset FindPackage(string json, Version installed, out Version version)
        {
            version = null;
            var release = new JavaScriptSerializer().Deserialize<Release>(json);
            if (release == null || release.draft || release.prerelease ||
                !Regex.IsMatch(release.tag_name ?? "", @"^v\d+\.\d+\.\d+$") ||
                !Updater.TryParseVersion(release.tag_name, out version) || version <= installed ||
                release.assets == null) return null;
            string name = "Clipora-" + version + "-Setup.exe";
            string url = "https://github.com/" + Updater.Repo + "/releases/download/" + release.tag_name + "/" + name;
            return release.assets.FirstOrDefault(a => a != null && a.name == name && a.state == "uploaded" &&
                a.browser_download_url == url && a.size > 0 && a.size <= MaxPackage &&
                Regex.IsMatch(a.digest ?? "", @"^sha256:[a-fA-F0-9]{64}$"));
        }

        /// <summary>
        /// Valor de erro quando a rede entrega outra coisa no lugar do instalador: o antivírus de um proxy ou
        /// firewall de empresa bloqueia o download e devolve uma página HTML de aviso.
        /// </summary>
        public const string BlockedByNetwork = "network-blocked";

        sealed class BlockedDownloadException : IOException
        {
            public BlockedDownloadException(string message) : base(message) { }
        }

        static HttpWebRequest Request(string url, int timeout = 10000)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "Clipora/" + Updater.CurrentVersionText;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            return request;
        }

        /// <summary>Baixa o instalador para um arquivo .part e só o renomeia para Setup.exe quando chega inteiro.</summary>
        static void DownloadSetup(Asset asset, string setup, Action<int> progress)
        {
            string part = setup + ".part";
            try
            {
                using (var response = (HttpWebResponse)Request(asset.browser_download_url, 30000).GetResponse())
                {
                    string type = response.ContentType ?? "";
                    if (type.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
                        (response.ContentLength > 0 && response.ContentLength != asset.size))
                        throw new BlockedDownloadException("A rede devolveu " + (type.Length > 0 ? type : "outro conteúdo") +
                            " (" + response.ContentLength + " bytes) no lugar do instalador (" + asset.size + " bytes), via " + response.ResponseUri.Host + ".");
                    using (var input = response.GetResponseStream())
                    using (var output = File.Create(part))
                    {
                        var buffer = new byte[65536];
                        long total = 0;
                        int lastPercent = -1;
                        int n;
                        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += n;
                            if (total > asset.size) throw new BlockedDownloadException("Tamanho inesperado.");
                            output.Write(buffer, 0, n);
                            int percent = (int)(total * 100 / asset.size);
                            if (progress != null && percent != lastPercent) progress(percent);
                            lastPercent = percent;
                        }
                        if (total != asset.size) throw new IOException("Download incompleto (" + total + " de " + asset.size + " bytes).");
                    }
                }
                File.Move(part, setup);
            }
            finally
            {
                try { if (File.Exists(part)) File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        public static Package Download(Action<int> progress, out string error)
        {
            string dir = null;
            error = null;
            string stage = I18n.T("consulta ao GitHub");
            try
            {
                var request = Request(Updater.ApiUrl);
                request.Accept = "application/vnd.github+json";
                string json;
                using (var response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    var buffer = new char[262145];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length == buffer.Length) throw new IOException("Resposta muito grande.");
                    json = new string(buffer, 0, length);
                }
                Version version;
                var asset = FindPackage(json, Updater.CurrentVersion, out version);
                if (asset == null) throw new IOException(I18n.T("Pacote compatível indisponível."));
                string hash = asset.digest.Substring(7);
                stage = I18n.T("Verificação da assinatura da atualização");
                byte[] signature = VerifyReleaseSignature(asset.browser_download_url, version, hash);
                stage = I18n.T("download do instalador");
                dir = Path.Combine(Path.GetTempPath(), "Clipora-update-" + Guid.NewGuid().ToString("N"));
                CreatePrivateDirectory(dir);
                if (signature != null) File.WriteAllBytes(Path.Combine(dir, "Setup.sig"), signature);
                string setup = Path.Combine(dir, "Setup.exe");
                // até 3 tentativas para quedas de conexão; bloqueio da rede não adianta repetir
                for (int attempt = 1; ; attempt++)
                {
                    try { DownloadSetup(asset, setup, progress); break; }
                    catch (BlockedDownloadException) { throw; }
                    catch (Exception ex)
                    {
                        if (attempt >= 3 || !(ex is WebException || ex is IOException)) throw;
                        CrashLog.Write("Atualização: tentativa " + attempt + " de download falhou", ex);
                        System.Threading.Thread.Sleep(1500 * attempt);
                    }
                }
                stage = I18n.T("verificação SHA-256");
                if (!Verify(setup, hash)) throw new IOException("SHA-256 divergente.");
                return new Package(dir, hash, version);
            }
            catch (BlockedDownloadException ex)
            {
                CrashLog.Write("Atualização: download bloqueado pela rede", ex);
                error = BlockedByNetwork;
                if (dir != null) Clean(dir);
                return null;
            }
            catch (Exception ex)
            {
                CrashLog.Write("Atualização: falha na etapa de " + stage, ex);
                error = stage;
                if (dir != null) Clean(dir);
                return null;
            }
        }

        static byte[] VerifyReleaseSignature(string assetUrl, Version version, string hash)
        {
            using (var key = typeof(AutomaticUpdate).Assembly.GetManifestResourceStream("Clipora.UpdatePublicKey"))
            {
                if (key == null)
                {
#if ALLOW_UNSIGNED_UPDATES
                    return null;
#else
                    throw new InvalidDataException("Chave pública de atualização ausente.");
#endif
                }
                string publicKey;
                using (var reader = new StreamReader(key)) publicKey = reader.ReadToEnd();
                byte[] signature = new byte[1025];
                int length = 0;
                using (var response = Request(assetUrl + ".sig").GetResponse())
                using (var input = response.GetResponseStream())
                    while (length < signature.Length)
                    {
                        int count = input.Read(signature, length, signature.Length - length);
                        if (count == 0) break;
                        length += count;
                    }
                if (length < 256 || length > 1024) throw new InvalidDataException("Assinatura de atualização inválida.");
                Array.Resize(ref signature, length);
                if (!VerifyReleaseSignature(publicKey, version, hash, signature))
                    throw new InvalidDataException("Assinatura de atualização inválida.");
                return signature;
            }
        }

        static void VerifyPackageSignature(string sigPath, Version version, string hash)
        {
            using (var key = typeof(AutomaticUpdate).Assembly.GetManifestResourceStream("Clipora.UpdatePublicKey"))
            {
                if (key == null)
                {
#if ALLOW_UNSIGNED_UPDATES
                    return;
#else
                    throw new InvalidDataException("Chave pública de atualização ausente.");
#endif
                }
                if (!File.Exists(sigPath)) throw new InvalidDataException("Assinatura de atualização ausente.");
                string publicKey;
                using (var reader = new StreamReader(key)) publicKey = reader.ReadToEnd();
                byte[] signature = new byte[1025];
                int length = 0;
                using (var input = File.OpenRead(sigPath))
                    while (length < signature.Length)
                    {
                        int count = input.Read(signature, length, signature.Length - length);
                        if (count == 0) break;
                        length += count;
                    }
                if (length < 256 || length > 1024) throw new InvalidDataException("Assinatura de atualização inválida.");
                Array.Resize(ref signature, length);
                if (!VerifyReleaseSignature(publicKey, version, hash, signature))
                    throw new InvalidDataException("Assinatura de atualização inválida.");
            }
        }

        internal static byte[] ReleaseManifest(Version version, string hash)
        {
            return System.Text.Encoding.ASCII.GetBytes("Clipora update v1\n" + version + "\n" + hash.ToLowerInvariant() + "\n");
        }

        internal static bool VerifyReleaseSignature(string publicKey, Version version, string hash, byte[] signature)
        {
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(publicKey);
                return rsa.PublicOnly && rsa.KeySize >= 2048 &&
                    rsa.VerifyData(ReleaseManifest(version, hash), CryptoConfig.MapNameToOID("SHA256"), signature);
            }
        }

        static void CreatePrivateDirectory(string dir)
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(true, false);
            using (var identity = WindowsIdentity.GetCurrent())
                security.AddAccessRule(new FileSystemAccessRule(identity.User, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            Directory.CreateDirectory(dir, security);
        }

        internal static FileStream OpenInstallerReadOnly(string file)
        {
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        public static bool Verify(string file, string expected)
        {
            using (var stream = OpenInstallerReadOnly(file))
                return Verify(stream, expected);
        }

        internal static bool Verify(Stream stream, string expected)
        {
            using (var sha = SHA256.Create())
                return string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                    expected, StringComparison.OrdinalIgnoreCase);
        }

        enum InstallScope { Unknown, Portable, User, Machine }
        const int InstallerTimedOut = 80;

        static bool MatchesInstallation(RegistryKey root, string dir)
        {
            using (var key = root.OpenSubKey(UninstallKey))
            {
                var location = key == null ? null : key.GetValue("InstallLocation") as string;
                return !string.IsNullOrEmpty(location) &&
                    string.Equals(location.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
        }

        static InstallScope DetectScope(string exe)
        {
            var dir = Path.GetDirectoryName(exe);
            if (File.Exists(Path.Combine(dir, "portable.flag")) || File.Exists(Path.Combine(dir, "Clipora.portable")))
                return InstallScope.Portable;
            if (MatchesInstallation(Registry.CurrentUser, dir)) return InstallScope.User;
            if (MatchesInstallation(Registry.LocalMachine, dir)) return InstallScope.Machine;
            if (Environment.Is64BitOperatingSystem)
            {
                using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
                    Environment.Is64BitProcess ? RegistryView.Registry32 : RegistryView.Registry64))
                    if (MatchesInstallation(machine, dir)) return InstallScope.Machine;
            }
            return InstallScope.Unknown;
        }

        public static bool Supports(string exe)
        {
            try
            {
                var scope = DetectScope(exe);
                if (scope == InstallScope.Machine)
                    using (var user = WindowsIdentity.GetCurrent())
                        return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
                return scope != InstallScope.Unknown;
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            return "\"" + Regex.Replace(value, @"(\\+)$", "$1$1") + "\"";
        }

        public sealed class Package : IDisposable
        {
            readonly string _dir, _hash;
            readonly Version _version;
            bool _launched;

            public Package(string dir, string hash, Version version)
            {
                _dir = dir; _hash = hash; _version = version;
            }

            public bool Launch(string exe)
            {
                try
                {
                    string helper = Path.Combine(_dir, "Update.exe");
                    File.Copy(exe, helper, true);
                    string token = Guid.NewGuid().ToString("N");
                    using (var ready = new EventWaitHandle(false, EventResetMode.AutoReset, "Clipora_Update_" + token))
                    using (var owner = Process.GetCurrentProcess())
                    using (var process = Process.Start(new ProcessStartInfo(helper,
                        "--apply-update " + owner.Id.ToString(CultureInfo.InvariantCulture) + " " +
                        owner.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) + " " +
                        Quote(exe) + " " + _hash + " " + _version + " " + token)
                    { UseShellExecute = false, CreateNoWindow = true }))
                        {
                        if (process == null) return false;
                        var wait = Stopwatch.StartNew();
                        while (wait.ElapsedMilliseconds < 5000 && !process.HasExited)
                            if (ready.WaitOne(50)) return _launched = !process.HasExited;
                        return false;
                    }
                }
                catch { return false; }
            }

            public void Dispose() { if (!_launched) Clean(_dir); }
        }

        static void Clean(string dir)
        {
            try { File.Delete(Path.Combine(dir, "Setup.exe")); } catch { }
            try { File.Delete(Path.Combine(dir, "Setup.sig")); } catch { }
            try { File.Delete(Path.Combine(dir, "Update.exe")); } catch { }
            try { Directory.Delete(dir); } catch { }
        }

        public static int Install(string setup, string hash, string exe, Version version, bool portable)
        {
            string dir = Path.GetDirectoryName(exe);
            var before = FileVersionInfo.GetVersionInfo(exe);
            if (version <= new Version(before.FileMajorPart, before.FileMinorPart, before.FileBuildPart)) return 3;
            string mode = !portable && DetectScope(exe) == InstallScope.Machine ? "/ALLUSERS" : "/CURRENTUSER";
            string args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTEXITCODE=3010 " + mode + " /NOFORCECLOSEAPPLICATIONS /DIR=" +
                Quote(dir) + " /CLIPORAUPDATE" + (portable ? " /PORTABLE" : "");
            Process installer;
            using (var stream = OpenInstallerReadOnly(setup))
            {
                if (!Verify(stream, hash)) return 2;
                installer = Process.Start(new ProcessStartInfo(setup, args) { UseShellExecute = false, CreateNoWindow = true });
            }
            using (var process = installer)
            {
                if (process == null) return 4;
                if (!process.WaitForExit(5 * 60 * 1000)) return InstallerTimedOut;
                if (process.ExitCode != 0) return process.ExitCode;
            }
            var installed = FileVersionInfo.GetVersionInfo(exe);
            return version == new Version(installed.FileMajorPart, installed.FileMinorPart, installed.FileBuildPart) ? 0 : 5;
        }

        public static int Apply(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            string name = Path.GetFileName(baseDir);
            string parent = Path.GetDirectoryName(baseDir);
            if (args.Length != 7 || !Regex.IsMatch(args[6], @"^[a-f0-9]{32}$") || !Regex.IsMatch(name, @"^Clipora-update-[a-f0-9]{32}$") ||
                !string.Equals(parent, Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location),
                    "Update.exe", StringComparison.OrdinalIgnoreCase)) return 1;
            string setup = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Setup.exe");
            bool ownerExited = false;
            try
            {
                int pid; long started; Version version;
                string exe = args[3];
                if (!int.TryParse(args[1], out pid) || !long.TryParse(args[2], out started) ||
                    !Version.TryParse(args[5], out version) || !Supports(exe)) return 1;
                VerifyPackageSignature(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Setup.sig"), version, args[4]);
                if (!Verify(setup, args[4])) return 2;
                using (var owner = Process.GetProcessById(pid))
                using (var ready = EventWaitHandle.OpenExisting("Clipora_Update_" + args[6]))
                {
                    if (owner.StartTime.ToUniversalTime().Ticks != started) return 1;
                    ready.Set();
                    if (!owner.WaitForExit(30000)) return 6;
                }
                ownerExited = true;
                string dir = Path.GetDirectoryName(exe);
                bool portable = File.Exists(Path.Combine(dir, "portable.flag")) || File.Exists(Path.Combine(dir, "Clipora.portable"));
                int result = Install(setup, args[4], exe, version, portable);
                if (File.Exists(exe) && result != 3010 && result != InstallerTimedOut) Process.Start(exe);
                if (result != 0) System.Windows.Forms.MessageBox.Show(I18n.F("A atualização do Clipora não foi concluída. Código: {0}", result), "Clipora");
                return result;
            }
            catch
            {
                if (!ownerExited) return 7;
                try { if (File.Exists(args[3])) Process.Start(args[3]); } catch { }
                System.Windows.Forms.MessageBox.Show(I18n.T("O Clipora não conseguiu concluir a instalação da atualização."), "Clipora");
                return 7;
            }
            finally { Clean(AppDomain.CurrentDomain.BaseDirectory); }
        }
    }
}
