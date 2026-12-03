using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ClclModerno
{
    /// <summary>
    /// Tradutor 100% offline: motor Bergamot (Marian) em WebAssembly dentro de um WebView2 oculto.
    /// Nenhum dado sai do computador. Modelos locais em translator\models. Sem chave, sem servidor, sem instalação.
    /// C#5: sem interpolação, sem ?., sem out var, sem nameof.
    /// </summary>
    internal static class TranslateEngine
    {
        public const string PtEn = "pten";   // português -> inglês
        public const string EnPt = "enpt";   // inglês -> português
        public const string HostName = "clipora.local";
        public const int IdleMs = 5 * 60 * 1000;

        static readonly object _gate = new object();
        static readonly Dictionary<int, TaskCompletionSource<string>> _pending =
            new Dictionary<int, TaskCompletionSource<string>>();
        static readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        static string _baseDir;
        static string _translatorDir;
        static string _appDataDir;
        static Task _hostInit;
        static TaskCompletionSource<bool> _ready;
        static Form _host;
        static WebView2 _wv;
        static int _nextId;
        static Timer _idle;

        // ---------- disponibilidade ----------

        public static string BaseDir
        {
            get
            {
                if (_baseDir == null)
                {
                    try { _baseDir = Path.GetDirectoryName(typeof(TranslateEngine).Assembly.Location); }
                    catch { _baseDir = "."; }
                }
                return _baseDir;
            }
        }

        public static string TranslatorDir
        {
            get
            {
                if (_translatorDir == null) _translatorDir = Path.Combine(BaseDir, "translator");
                return _translatorDir;
            }
        }

        public static string ModelsDir { get { return Path.Combine(TranslatorDir, "models"); } }

        public static string AppDataDir
        {
            get
            {
                if (_appDataDir == null)
                {
                    try
                    {
                        _appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipora");
                    }
                    catch { _appDataDir = Path.Combine(Path.GetTempPath(), "Clipora"); }
                }
                return _appDataDir;
            }
        }

        /// <summary>WebView2 Runtime presente e motor local disponível.</summary>
        public static bool IsAvailable
        {
            get
            {
                try
                {
                    if (!Directory.Exists(Path.Combine(TranslatorDir, "worker"))) return false;
                    if (!File.Exists(Path.Combine(TranslatorDir, "index.html"))) return false;
                    if (!File.Exists(Path.Combine(TranslatorDir, "worker", "bergamot-translator-worker.wasm"))) return false;
                    ConfigureLoader();
                    string browser;
                    try { browser = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
                    catch { return false; }
                    return !string.IsNullOrEmpty(browser);
                }
                catch { return false; }
            }
        }

        public static bool ModelAvailable(string pair)
        {
            try { return FindModelDir(pair) != null; } catch { return false; }
        }

        public static bool CanTranslate(string from, string to)
        {
            if (!IsAvailable) return false;
            string pair = NormalizePair(from, to);
            return pair != null && ModelAvailable(pair);
        }

        // ---------- idioma ----------

        /// <summary>from/to "pt"/"en". Retorna "pten" (pt->en) ou "enpt" (en->pt).</summary>
        public static string NormalizePair(string from, string to)
        {
            string f = (from ?? "").Trim().ToLowerInvariant();
            string t = (to ?? "").Trim().ToLowerInvariant();
            if (f.StartsWith("pt")) f = "pt";
            if (f.StartsWith("en")) f = "en";
            if (t.StartsWith("pt")) t = "pt";
            if (t.StartsWith("en")) t = "en";
            if (f == "pt" && t == "en") return PtEn;
            return f == "en" && t == "pt" ? EnPt : null;
        }

        /// <summary>Palpite simples: texto com acentos típicos do português ou palavras comuns -> "pt"; senão "en".</summary>
        public static string DetectLanguage(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "en";
            string t = text.ToLowerInvariant();
            if (t.IndexOf('á') >= 0 || t.IndexOf('é') >= 0 || t.IndexOf('í') >= 0 ||
                t.IndexOf('ó') >= 0 || t.IndexOf('ú') >= 0 || t.IndexOf('ã') >= 0 ||
                t.IndexOf('õ') >= 0 || t.IndexOf('ç') >= 0 || t.IndexOf('à') >= 0 ||
                t.IndexOf('â') >= 0 || t.IndexOf('ê') >= 0 || t.IndexOf('ô') >= 0)
                return "pt";
            string[] ptWords = { " de ", " que ", " não ", " uma ", " com ", " para ", " como ", " mais ", " muito ", " então ", " está ", " são ", " ele ", " ela ", " isso ", " isto " };
            string[] enWords = { " the ", " and ", " that ", " with ", " for ", " you ", " this ", " are ", " not ", " have ", " from ", " what ", " your ", " when ", " there " };
            int pt = 0, en = 0;
            foreach (var w in ptWords) if (t.IndexOf(w, StringComparison.Ordinal) >= 0) pt++;
            foreach (var w in enWords) if (t.IndexOf(w, StringComparison.Ordinal) >= 0) en++;
            if (pt > en) return "pt";
            return "en";
        }

        // ---------- API ----------

        /// <summary>Traduz `text` de `from` ("pt"/"en") para `to`. C#5 async. Lança InvalidOperationException se indisponível.</summary>
        public static async Task<string> TranslateAsync(string text, string from, string to)
        {
            if (text == null) return "";
            if (string.IsNullOrWhiteSpace(text)) return text;
            if (!IsAvailable) throw new InvalidOperationException(I18n.T("Tradutor offline indisponível (WebView2 ou modelos ausentes)."));
            string pair = NormalizePair(from, to);
            if (pair == null) throw new ArgumentException("Only English and Portuguese translation is supported");
            string modelDir = FindModelDir(pair);
            if (modelDir == null)
                throw new InvalidOperationException(I18n.T("Modelo de tradução ausente: ") + pair);
            string srcLang = pair == PtEn ? "pt" : "en";
            string dstLang = pair == PtEn ? "en" : "pt";

            string modelFile = FindModelFile(modelDir);
            string lexFile = FindFile(modelDir, "lex");
            string vocabFile = FindFile(modelDir, "vocab");
            if (modelFile == null || lexFile == null || vocabFile == null)
                throw new InvalidOperationException(I18n.T("Modelo de tradução incompleto: ") + pair);

            await EnsureHostAsync();

            int id = ++_nextId;
            var tcs = new TaskCompletionSource<string>();
            lock (_gate) _pending[id] = tcs;

            string baseUrl = "https://" + HostName + "/models/" + pair + "/";
            var req = new Dictionary<string, object>();
            req["id"] = id;
            req["from"] = srcLang;
            req["to"] = dstLang;
            req["model"] = baseUrl + Path.GetFileName(modelFile);
            req["lex"] = baseUrl + Path.GetFileName(lexFile);
            req["vocab"] = baseUrl + Path.GetFileName(vocabFile);
            req["texts"] = new string[] { text };

            try
            {
                var wv = _wv;
                if (wv == null || wv.CoreWebView2 == null) throw new InvalidOperationException("WebView2 not ready");
                wv.CoreWebView2.PostWebMessageAsString(_json.Serialize(req));
            }
            catch (Exception ex)
            {
                lock (_gate) _pending.Remove(id);
                throw new InvalidOperationException(ex.Message, ex);
            }

            ResetIdle();
            if (await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(45))) != tcs.Task)
            {
                Unload();
                throw new TimeoutException();
            }
            return await tcs.Task;
        }

        // ---------- hospedeiro WebView2 oculto ----------

        static Task EnsureHostAsync()
        {
            lock (_gate)
            {
                if (_hostInit != null) return _hostInit;
                _ready = new TaskCompletionSource<bool>();
                _hostInit = CreateHostAsync();
                return _hostInit;
            }
        }

        static bool _loaderConfigured;

        static void ConfigureLoader()
        {
            if (_loaderConfigured) return;
            bool arm64 = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase);
            string folder = Path.Combine(TranslatorDir, arm64 ? "loader-arm64" : Environment.Is64BitProcess ? "loader-x64" : "loader-x86");
            CoreWebView2Environment.SetLoaderDllFolderPath(folder);
            _loaderConfigured = true;
        }

        static async Task CreateHostAsync()
        {
            string dir = TranslatorDir;
            ConfigureLoader();

            var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                Opacity = 0,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(-32000, -32000, 1, 1),
                Text = "Clipora Translator"
            };
            var wv = new WebView2 { Dock = DockStyle.Fill };
            form.Controls.Add(wv);
            _host = form;
            _wv = wv;
            try { form.Show(); } catch { }

            try
            {
                string userData = Path.Combine(AppDataDir, "webview2");
                try { Directory.CreateDirectory(userData); } catch { }
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                await wv.EnsureCoreWebView2Async(env);
                wv.CoreWebView2.NavigationStarting += (s, e) => e.Cancel = e.Uri != "https://" + HostName + "/index.html";
                wv.CoreWebView2.NewWindowRequested += (s, e) => e.Handled = true;
                wv.CoreWebView2.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                    CoreWebView2WebResourceRequestSourceKinds.All);
                wv.CoreWebView2.WebResourceRequested += (s, e) =>
                {
                    if (!e.Request.Uri.StartsWith("https://" + HostName + "/", StringComparison.Ordinal))
                        e.Response = env.CreateWebResourceResponse(null, 403, "Forbidden", "");
                };
                wv.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                wv.CoreWebView2.Settings.AreDevToolsEnabled = false;
                wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
                wv.CoreWebView2.SetVirtualHostNameToFolderMapping(HostName, dir, CoreWebView2HostResourceAccessKind.Allow);
                wv.CoreWebView2.WebMessageReceived += OnWebMessage;
                wv.CoreWebView2.Navigate("https://" + HostName + "/index.html");
                var readyTask = _ready.Task;
                var ok = await Task.WhenAny(readyTask, Task.Delay(TimeSpan.FromSeconds(15))) == readyTask && await readyTask;
                if (!ok) throw new InvalidOperationException("translator page not ready");
            }
            catch (Exception ex)
            {
                FailAll(ex);
                Unload();
                throw new InvalidOperationException(I18n.T("Não consegui iniciar o tradutor offline."), ex);
            }
        }

        static void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string s = null;
            try { s = e.TryGetWebMessageAsString(); } catch { }
            if (string.IsNullOrEmpty(s)) return;
            Dictionary<string, object> d;
            try { d = _json.Deserialize<Dictionary<string, object>>(s); }
            catch { return; }
            if (d == null) return;

            object v;
            if (d.TryGetValue("ready", out v))
            {
                bool ready = v is bool && (bool)v;
                var r = _ready;
                if (r != null) r.TrySetResult(ready);
                return;
            }

            object idObj;
            if (!d.TryGetValue("id", out idObj)) return;
            int id;
            try { id = Convert.ToInt32(idObj); } catch { return; }

            TaskCompletionSource<string> tcs;
            lock (_gate) { if (!_pending.TryGetValue(id, out tcs)) return; _pending.Remove(id); }

            bool ok = false;
            if (d.TryGetValue("ok", out v)) ok = v is bool && (bool)v;
            if (ok)
            {
                string result = "";
                object textsObj;
                if (d.TryGetValue("texts", out textsObj))
                {
                    var arr = textsObj as System.Collections.IList;
                    if (arr != null)
                    {
                        var parts = new List<string>();
                        foreach (var item in arr) parts.Add(item == null ? "" : item.ToString());
                        result = string.Join("\n", parts.ToArray());
                    }
                    else result = "";
                }
                tcs.TrySetResult(result);
            }
            else
            {
                string err = "translation failed";
                if (d.TryGetValue("error", out v) && v != null && !string.IsNullOrEmpty(v.ToString())) err = v.ToString();
                tcs.TrySetException(new InvalidOperationException(err));
            }
            ResetIdle();
        }

        static void FailAll(Exception ex)
        {
            List<TaskCompletionSource<string>> all;
            lock (_gate) { all = _pending.Values.ToList(); _pending.Clear(); }
            foreach (var t in all) t.TrySetException(ex);
        }

        static void ResetIdle()
        {
            try
            {
                if (_idle == null)
                {
                    _idle = new Timer { Interval = IdleMs };
                    _idle.Tick += (s, e) => Unload();
                }
                _idle.Stop();
                _idle.Start();
            }
            catch { }
        }

        /// <summary>Descarrega o WebView2 e os modelos da memória (depois de alguns minutos parado).</summary>
        public static void Unload()
        {
            try { if (_idle != null) _idle.Stop(); } catch { }
            FailAll(new InvalidOperationException("translator unloaded"));
            WebView2 wv;
            Form host;
            lock (_gate)
            {
                wv = _wv;
                host = _host;
                _wv = null;
                _host = null;
                _hostInit = null;
                _ready = null;
            }
            try { if (wv != null && wv.CoreWebView2 != null) wv.CoreWebView2.WebMessageReceived -= OnWebMessage; } catch { }
            try { if (wv != null) wv.Dispose(); } catch { }
            try { if (host != null) { host.Close(); host.Dispose(); } } catch { }
        }

        // ---------- modelos locais ----------

        static string FindModelDir(string pair)
        {
            string rel = Path.Combine("models", pair);
            string inApp = Path.Combine(TranslatorDir, rel);
            if (Directory.Exists(inApp) && FindModelFile(inApp) != null) return inApp;
            return null;
        }

        static string FindModelFile(string dir)
        {
            try
            {
                var files = Directory.GetFiles(dir, "*.bin");
                string best = null;
                foreach (var f in files)
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (n.Contains("lex")) continue;
                    if (n.Contains("model")) { best = f; break; }
                    if (best == null) best = f;
                }
                return best;
            }
            catch { return null; }
        }

        static string FindFile(string dir, string contains)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (n.Contains(contains)) return f;
                }
            }
            catch { }
            return null;
        }
    }
}
