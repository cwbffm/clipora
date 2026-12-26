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

        static byte[] PreparePngBytes(Bitmap bmp, bool enhance)
        {
            // Uma única escala preserva as proporções, inclusive em linhas muito largas.
            int longest = Math.Max(bmp.Width, bmp.Height);
            int wanted = enhance ? (bmp.Height <= 32 ? 6 : 5) :
                bmp.Height <= 64 || bmp.Width <= 96 ? 4 :
                2; // Sem ampliar, o OCR perde acentos, cedilha e til em fontes de tela.
            int pad = wanted > 1 ? 40 : 0;
            // 6000 limita só a ampliação (cabe 1,5x de uma captura 4K): encolher uma imagem que o OCR aceita apaga o texto pequeno.
            int limit = Math.Max(6000, longest + pad * 2);
            var max = _tEngine.GetProperty("MaxImageDimension", BindingFlags.Public | BindingFlags.Static);
            if (max != null) limit = Math.Min(limit, Convert.ToInt32(max.GetValue(null, null)));
            double scale = Math.Min(wanted, (limit - pad * 2.0) / longest);
            if (scale > 1)
            {
                double area = (double)bmp.Width * bmp.Height;
                double cap = Math.Max(1, Math.Sqrt(4000000.0 / area));
                // Capturas grandes (até 4K): sem ampliar 1,5x, o OCR perde acentos em fonte pequena.
                cap = Math.Max(cap, Math.Min(1.5, Math.Sqrt(20000000.0 / area)));
                scale = Math.Min(scale, cap);
            }
            int w = Math.Max(1, (int)Math.Round(bmp.Width * scale));
            int h = Math.Max(1, (int)Math.Round(bmp.Height * scale));
            using (var ms = new MemoryStream())
            {
                if (pad == 0 && scale == 1) bmp.Save(ms, ImageFormat.Png);
                else
                using (var work = new Bitmap(w + pad * 2, h + pad * 2, PixelFormat.Format32bppArgb))
                {
                    Color corner = bmp.GetPixel(0, 0);
                    bool invert = enhance && corner.A > 127 && corner.GetBrightness() < .5f;
                    using (var g = Graphics.FromImage(work))
                    using (var attr = new ImageAttributes())
                    {
                        g.Clear(enhance || corner.A < 128 ? Color.White : corner);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        attr.SetWrapMode(WrapMode.TileFlipXY);
if (enhance)
                        {
                            // Centraliza o contraste na cor de fundo e remove franjas coloridas.
                            float gain = invert ? -2.4f : 2.4f;
                            float baseGray = (.299f * corner.R + .587f * corner.G + .114f * corner.B) / 255f;
                            float offset = 1f - gain * (corner.A < 128 ? 1f : baseGray);
                            var matrix = new ColorMatrix();
                            for (int c = 0; c < 3; c++)
                            {
                                matrix[0,c] = .299f * gain;
                                matrix[1,c] = .587f * gain;
                                matrix[2,c] = .114f * gain;
                                matrix[4,c] = offset;
                            }
                            attr.SetColorMatrix(matrix);
                        }
                        if (!enhance) g.DrawImage(bmp, pad, pad, w, h);
                        else g.DrawImage(bmp, new Rectangle(pad, pad, w, h), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, attr);
                    }
                    work.Save(ms, ImageFormat.Png);
                }
                return ms.ToArray();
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
            string exact = TinyLabel.Read(bmp);
            if (exact != null) return exact;
            string text = Recognize(PreparePngBytes(bmp, false));
            if (text == null || (bmp.Height > 32 && !string.IsNullOrWhiteSpace(text))) return text;
            // Recortes de uma linha podem perder palavras mesmo quando a primeira leitura retorna texto.
            string alternative = Recognize(PreparePngBytes(bmp, true));
            return !string.IsNullOrWhiteSpace(alternative) && alternative.Length > text.Length ? alternative : text;
        }

        /// <summary>Extrai texto de bytes PNG (retorna string vazia se nada reconhecido, ou null se OCR indisponível).</summary>
        public static string ExtractFromPng(byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length == 0) return "";
            if (!IsAvailable) return null;
            try
            {
                using (var ms = new MemoryStream(pngBytes))
                using (var bmp = new Bitmap(ms))
                    return ExtractText(bmp);
            }
            // Imagem que o GDI+ não abre ou não consegue ampliar: tenta os bytes originais.
            catch (ArgumentException) { }
            catch (System.Runtime.InteropServices.ExternalException) { }
            catch (OutOfMemoryException) { }
            return Recognize(pngBytes);
        }

        static string Recognize(byte[] pngBytes)
        {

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
