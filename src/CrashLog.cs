using System;
using System.IO;
using System.Text;

namespace ClclModerno
{
    /// <summary>
    /// Registro de falhas do Clipora (erros.log, na pasta de dados).
    /// Guarda o erro completo com a pilha, inclusive os fatais que fecham o programa,
    /// e percebe na abertura seguinte quando a sessão anterior terminou sem passar pela saída normal.
    /// </summary>
    internal static class CrashLog
    {
        static readonly object Gate = new object();
        static string _dir;
        static DateTime _sessionStart;

        /// <summary>Sessão anterior terminou sem a saída normal (crash, processo encerrado ou queda de energia).</summary>
        public static bool PreviousSessionEndedAbruptly { get; private set; }
        /// <summary>Um erro fatal da sessão anterior ficou registrado no erros.log.</summary>
        public static bool PreviousSessionHadFatal { get; private set; }

        static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipora");
            }
        }

        public static string LogPath { get { return Path.Combine(Dir, "erros.log"); } }
        static string MarkerPath { get { return Path.Combine(Dir, "sessao.ativa"); } }

        /// <summary>Usa a pasta de dados do Clipora (instalado ou portátil) e marca o início da sessão.</summary>
        public static void BeginSession(string dataDir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dataDir)) _dir = dataDir;
                _keepMarker = false;
                Directory.CreateDirectory(Dir);
                _sessionStart = DateTime.Now;
                if (File.Exists(MarkerPath))
                {
                    PreviousSessionEndedAbruptly = true;
                    DateTime started = File.GetLastWriteTime(MarkerPath);
                    PreviousSessionHadFatal = FatalSince(started);
                    Append("Encerramento inesperado da sessão iniciada em " + started.ToString("yyyy-MM-dd HH:mm:ss") +
                        (PreviousSessionHadFatal ? " (erro fatal registrado acima)." : " (sem erro registrado: estouro de pilha, falha nativa, processo encerrado ou desligamento)."));
                }
                File.WriteAllText(MarkerPath, Updater.CurrentVersionText + " " + System.Diagnostics.Process.GetCurrentProcess().Id);
            }
            catch { }
        }

        /// <summary>Saída normal: apaga a marca da sessão.</summary>
        public static void EndSession()
        {
            if (_keepMarker) return;
            try { if (File.Exists(MarkerPath)) File.Delete(MarkerPath); } catch { }
        }

        static bool _keepMarker;
        /// <summary>Encerrou sem salvar tudo: a marca fica, e a próxima abertura registra o problema.</summary>
        public static void KeepSessionMarker() { _keepMarker = true; }

        /// <summary>Horários dos desligamentos do Windows (desligamento.log), sem conteúdo copiado.</summary>
        public static void ShutdownTrace(string step)
        {
            try
            {
                string path = Path.Combine(Dir, "desligamento.log");
                string line = DateTimeOffset.Now.ToString("o") + "  " + Updater.CurrentVersionText + "  " + step + Environment.NewLine;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 32 * 1024) // guarda a metade mais recente
                {
                    var lines = File.ReadAllLines(path, Encoding.UTF8);
                    var recent = new string[lines.Length - lines.Length / 2];
                    Array.Copy(lines, lines.Length / 2, recent, 0, recent.Length);
                    File.WriteAllLines(path, recent, Encoding.UTF8);
                }
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch { }
        }

        static bool FatalSince(DateTime when)
        {
            try
            {
                if (!File.Exists(LogPath)) return false;
                var info = new FileInfo(LogPath);
                if (info.LastWriteTime < when) return false;
                string text;
                using (var fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long start = Math.Max(0, fs.Length - 64 * 1024);
                    fs.Seek(start, SeekOrigin.Begin);
                    using (var r = new StreamReader(fs, Encoding.UTF8)) text = r.ReadToEnd();
                }
                foreach (var line in text.Split('\n'))
                {
                    int sep = line.IndexOf("  FATAL", StringComparison.Ordinal);
                    DateTimeOffset at;
                    if (sep > 0 && DateTimeOffset.TryParse(line.Substring(0, sep), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out at) && at.LocalDateTime >= when) return true;
                }
                return false;
            }
            catch { return false; }
        }

        /// <summary>Grava um erro com tipo, versão, thread e pilha completa.</summary>
        static string _lastSignature;
        static DateTime _lastAt;

        /// <summary>Nos testes internos os erros simulados não vão para o erros.log do usuário.</summary>
        public static bool Muted;

        public static void Write(string kind, Exception error)
        {
            if (Muted) return;
            // o mesmo erro repetido (por exemplo a cada pintura) entra uma vez a cada 30 segundos
            string signature = kind + "|" + (error == null ? "" : error.GetType().FullName + "|" + error.HResult.ToString());
            lock (Gate)
            {
                if (signature == _lastSignature && (DateTime.Now - _lastAt).TotalSeconds < 30 && kind != "FATAL") return;
                _lastSignature = signature; _lastAt = DateTime.Now;
            }
            var sb = new StringBuilder();
            sb.Append(kind).Append(" · Clipora ").Append(Updater.CurrentVersionText)
              .Append(" · thread ").Append(System.Threading.Thread.CurrentThread.ManagedThreadId)
              .Append(System.Threading.Thread.CurrentThread.IsThreadPoolThread ? " (pool)" : "")
              .Append(" · sessão desde ").Append(_sessionStart.ToString("HH:mm:ss"))
              .AppendLine();
            sb.Append(error != null ? error.GetType().Name + " HRESULT " + error.HResult.ToString("X8") : "(sem detalhes)");
            Append(sb.ToString());
        }

        static void Append(string text)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Dir);
                    // o arquivo não cresce sem limite
                    var info = new FileInfo(LogPath);
                    if (info.Exists && info.Length > 2 * 1024 * 1024)
                    {
                        string old = LogPath + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(LogPath, old);
                    }
                    File.AppendAllText(LogPath, DateTimeOffset.Now.ToString("o") + "  " + text + Environment.NewLine + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}
