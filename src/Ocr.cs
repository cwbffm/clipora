using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace ClclModerno
{
    /// <summary>
    /// OCR 100% offline via Windows.Media.Ocr (WinRT nativo do Windows 10/11).
    /// Usa reflexão pura sem dependências externas ou referências .winmd em tempo de compilação.
    /// </summary>
    internal static class OcrService
    {
        static readonly object _initLock = new object();
        static volatile bool _checked;
        static volatile bool _available;
        static Type _tEngine, _tDecoder, _tStream, _tWriter, _tAsyncExt;
        static MethodInfo _mAsTask;

        public static bool IsAvailable
        {
            get
            {
                EnsureInit();
                return _available;
            }
        }

        static void EnsureInit()
        {
            if (_checked) return;
            lock (_initLock)
            {
                if (_checked) return;
                try
                {
                    var asmRt = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                    if (asmRt == null) return;
                    _tAsyncExt = asmRt.GetType("System.WindowsRuntimeSystemExtensions");
                    _tEngine = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows, ContentType=WindowsRuntime");
                    _tDecoder = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows, ContentType=WindowsRuntime");
                    _tStream = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows, ContentType=WindowsRuntime");
                    _tWriter = Type.GetType("Windows.Storage.Streams.DataWriter, Windows, ContentType=WindowsRuntime");
                    if (_tAsyncExt == null || _tEngine == null || _tDecoder == null || _tStream == null || _tWriter == null) return;

                    foreach (var m in _tAsyncExt.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetGenericArguments().Length == 1
                            && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                        {
                            _mAsTask = m;
                            break;
                        }
                    }
                    _available = _mAsTask != null;
                }
                catch { _available = false; }
                finally { _checked = true; }
            }
        }

        static object AwaitOp(object asyncOp, Type resultType)
        {
            if (asyncOp == null || resultType == null) return null;
            var task = (Task)_mAsTask.MakeGenericMethod(resultType).Invoke(null, new[] { asyncOp });
            if (!task.Wait(15000)) return null;
            var prop = task.GetType().GetProperty("Result");
            return prop != null ? prop.GetValue(task, null) : null;
        }

        static Type OpResultType(MethodInfo m)
        {
            return m != null && m.ReturnType.IsGenericType ? m.ReturnType.GetGenericArguments()[0] : null;
        }

        static byte[] PreparePngBytes(Bitmap bmp)
        {
            // Imagens pequenas de UI ganham muita precisão de OCR com upscale 2x
            bool up = bmp.Width < 500 || bmp.Height < 140;
            Bitmap work = bmp;
            if (up)
            {
                int nw = Math.Min(2400, bmp.Width * 2);
                int nh = Math.Min(2400, bmp.Height * 2);
                var scaled = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(bmp, 0, 0, nw, nh);
                }
                work = scaled;
            }
            try
            {
                using (var ms = new MemoryStream())
                {
                    work.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
            finally
            {
                if (up && !ReferenceEquals(work, bmp)) work.Dispose();
            }
        }

        public static async void CopyRecognizedText(Func<string> recognize)
        {
            await CopyRecognizedTextAsync(recognize);
        }

        public static async System.Threading.Tasks.Task CopyRecognizedTextAsync(Func<string> recognize)
        {
            string text;
            try { text = await System.Threading.Tasks.Task.Run(recognize); }
            catch (Exception ex) { Toast.Show("OCR", ex.Message); return; }
            if (text == null) { Toast.Show("OCR", I18n.T("OCR indisponível neste Windows.")); return; }
            if (text.Length == 0) { Toast.Show("OCR", I18n.T("Nenhum texto encontrado na imagem.")); return; }
            try { System.Windows.Forms.Clipboard.SetText(text, System.Windows.Forms.TextDataFormat.UnicodeText); }
            catch (System.Runtime.InteropServices.ExternalException ex) { Toast.Show("OCR", ex.Message); return; }
            string preview = text.Replace("\r", "").Replace("\n", " ");
            if (preview.Length > 80) preview = preview.Substring(0, 80) + "…";
            Toast.Show(I18n.T("Texto extraído (OCR) ✓"), preview);
        }

        /// <summary>Extrai texto de um Bitmap (retorna string vazia se nada reconhecido, ou null se OCR indisponível).</summary>
        public static string ExtractText(Bitmap bmp)
        {
            if (bmp == null) return "";
            if (!IsAvailable) return null;
            byte[] png = PreparePngBytes(bmp);
            return ExtractFromPng(png);
        }

        /// <summary>Extrai texto de bytes PNG (retorna string vazia se nada reconhecido, ou null se OCR indisponível).</summary>
        public static string ExtractFromPng(byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length == 0) return "";
            if (!IsAvailable) return null;

            object stream = null;
            object writer = null;
            object softBmp = null;
            try
            {
                stream = Activator.CreateInstance(_tStream);
                writer = Activator.CreateInstance(_tWriter, new[] { stream });
                _tWriter.GetMethod("WriteBytes", new[] { typeof(byte[]) }).Invoke(writer, new object[] { pngBytes });
                var storeOp = _tWriter.GetMethod("StoreAsync").Invoke(writer, null);
                AwaitOp(storeOp, typeof(uint));
                _tWriter.GetMethod("DetachStream").Invoke(writer, null);

                _tStream.GetMethod("Seek", new[] { typeof(ulong) }).Invoke(stream, new object[] { (ulong)0 });

                // BitmapDecoder.CreateAsync(IRandomAccessStream)
                MethodInfo mCreate = null;
                foreach (var m in _tDecoder.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    if (m.Name == "CreateAsync" && m.GetParameters().Length == 1) { mCreate = m; break; }
                if (mCreate == null) return null;

                var decoder = AwaitOp(mCreate.Invoke(null, new[] { stream }), OpResultType(mCreate));
                if (decoder == null) return "";

                MethodInfo mGetBmp = null;
                foreach (var m in _tDecoder.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                    if (m.Name == "GetSoftwareBitmapAsync" && m.GetParameters().Length == 0) { mGetBmp = m; break; }
                if (mGetBmp == null) return "";

                softBmp = AwaitOp(mGetBmp.Invoke(decoder, null), OpResultType(mGetBmp));
                if (softBmp == null) return "";

                // OcrEngine.TryCreateFromUserProfileLanguages() com fallback para o primeiro idioma instalado
                var engine = _tEngine.GetMethod("TryCreateFromUserProfileLanguages", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
                if (engine == null)
                {
                    var langs = _tEngine.GetProperty("AvailableRecognizerLanguages", BindingFlags.Public | BindingFlags.Static).GetValue(null, null) as IEnumerable;
                    if (langs != null)
                    {
                        foreach (var l in langs)
                        {
                            engine = _tEngine.GetMethod("TryCreateFromLanguage", BindingFlags.Public | BindingFlags.Static).Invoke(null, new[] { l });
                            if (engine != null) break;
                        }
                    }
                }
                if (engine == null) return null;

                var mRec = _tEngine.GetMethod("RecognizeAsync");
                var tRes = OpResultType(mRec);
                var recOp = mRec.Invoke(engine, new[] { softBmp });
                var result = AwaitOp(recOp, tRes);
                if (result == null) return "";

                var tLine = Type.GetType("Windows.Media.Ocr.OcrLine, Windows, ContentType=WindowsRuntime");
                var linesProp = tRes.GetProperty("Lines");
                var lines = linesProp != null ? linesProp.GetValue(result, null) as IEnumerable : null;
                if (lines != null && tLine != null)
                {
                    var lineTextProp = tLine.GetProperty("Text");
                    var sb = new StringBuilder();
                    foreach (var line in lines)
                    {
                        var txt = lineTextProp.GetValue(line, null) as string;
                        if (!string.IsNullOrWhiteSpace(txt))
                        {
                            if (sb.Length > 0) sb.AppendLine();
                            sb.Append(txt.Trim());
                        }
                    }
                    return sb.ToString();
                }

                var rawProp = tRes.GetProperty("Text");
                var raw = rawProp != null ? rawProp.GetValue(result, null) as string : null;
                return (raw ?? "").Trim();
            }
            catch
            {
                return null;
            }
            finally
            {
                var d1 = softBmp as IDisposable; if (d1 != null) try { d1.Dispose(); } catch { }
                var d2 = writer as IDisposable; if (d2 != null) try { d2.Dispose(); } catch { }
                var d3 = stream as IDisposable; if (d3 != null) try { d3.Dispose(); } catch { }
            }
        }
    }
}
