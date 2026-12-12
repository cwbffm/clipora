using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ClclModerno
{
    internal static class Measure
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int flag);
        static readonly Process ProcessInfo = Process.GetCurrentProcess();
        static readonly Dictionary<string, List<long>> Samples = new Dictionary<string, List<long>>();
        static long peakBytes;
        static int peakGdi;
        static void Resources(string stage)
        {
            ProcessInfo.Refresh();
            int gdi = GetGuiResources(ProcessInfo.Handle, 0);
            peakBytes = Math.Max(peakBytes, ProcessInfo.PrivateMemorySize64);
            peakGdi = Math.Max(peakGdi, gdi);
            if (stage != null) Console.WriteLine("{0} private_bytes={1} gdi={2} cpu_ms={3}", stage,
                ProcessInfo.PrivateMemorySize64, gdi, (long)ProcessInfo.TotalProcessorTime.TotalMilliseconds);
        }

        static void Time(string name, Action action)
        {
            var watch = Stopwatch.StartNew();
            action();
            long ms = watch.ElapsedMilliseconds;
            lock (Samples)
            {
                if (!Samples.ContainsKey(name)) Samples[name] = new List<long>();
                Samples[name].Add(ms);
            }
        }

        static T Field<T>(PopupForm form, string field)
        {
            return (T)typeof(PopupForm).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        }

        static void Render(Control view)
        {
            Application.DoEvents();
            using (var image = new Bitmap(view.Width, view.Height))
                view.DrawToBitmap(image, view.ClientRectangle);
        }

        static void Tab(PopupForm form, int tab)
        {
            Field<TabStrip>(form, "_tabs").Selected = tab;
            if (tab >= 2 && !EmojiData.Loaded)
            {
                var load = EmojiData.PrepareIndexAsync();
                while (!load.IsCompleted) { Application.DoEvents(); System.Threading.Thread.Sleep(1); }
                load.GetAwaiter().GetResult();
                typeof(PopupForm).GetMethod("Refilter", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { false });
            }
            Render(form);
            if (tab >= 2 && Field<EmojiGrid>(form, "_grid").SelectedEmoji == null) throw new InvalidOperationException("Empty catalog");
        }

        static ClipItem ImageItem(Bitmap shot, int seed)
        {
            shot.SetPixel(0, 0, Color.FromArgb(seed & 255, (seed >> 8) & 255, 0));
            using (var stream = new MemoryStream())
            {
                shot.Save(stream, ImageFormat.Png);
                return new ClipItem { Kind = ClipKind.Image, ImageW = shot.Width, ImageH = shot.Height, ImagePng = stream.ToArray() };
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            CrashLog.Muted = true;
            Native.EnableDpiAwareness();
            Theme.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Theme.GlassEnabled = false;
            Theme.Apply();
            var store = new Store(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "synthetic"));
            store.Settings.Acrylic = 0;
            store.Settings.MaxItems = 500;
            store.Settings.SyncFolder = Path.Combine(store.Dir, "sync");
            int iterations = int.Parse(args[0]), seconds = int.Parse(args[1]);
            using (var shot = new Bitmap(800, 450))
            using (var pop = new PopupForm(store))
            using (var quick = new QuickMenu(store))
            {
                using (var g = Graphics.FromImage(shot))
                using (var font = new Font("Segoe UI", 30, GraphicsUnit.Pixel))
                {
                    g.Clear(Color.White);
                    g.DrawString("TESTE OCR 2026", font, Brushes.Black, 20, 30);
                    using (var display = Graphics.FromHwnd(IntPtr.Zero))
                        Console.WriteLine("dpi={0} width={1} height={2}", display.DpiX, Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height);
                }
                for (int i = 0; i < store.Settings.MaxItems; i++)
                    store.History.Add(i % 25 == 0 ? ImageItem(shot, i) : new ClipItem { Text = "sample " + i });
                pop.Size = new Size(960, 650);
                var search = Field<SearchBox>(pop, "_search").Box;
                Resources("start");
                var elapsed = Stopwatch.StartNew();
                var heartbeat = Stopwatch.StartNew();
                long worstDelay = 0;
                using (var timer = new System.Windows.Forms.Timer { Interval = 25 })
                {
                    timer.Tick += (sender, e) => {
                        worstDelay = Math.Max(worstDelay, heartbeat.ElapsedMilliseconds - timer.Interval);
                        heartbeat.Restart();
                    };
                    timer.Start();
                    Task pending = null;
                    int n = 0;
                    do
                    {
                        if (seconds > 0)
                        {
                            Time("copies", () => {
                                for (int k = 0; k < 5; k++) store.AddClipboardItem(new ClipItem { Text = "copy " + n + " " + k });
                                store.AddClipboardItem(ImageItem(shot, n + 1000));
                            });
                        }
                        Time("popup_render", () => {
                            if (Field<TabStrip>(pop, "_tabs").Selected == 0)
                                typeof(PopupForm).GetMethod("ShowTab", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pop, null);
                            else Field<TabStrip>(pop, "_tabs").Selected = 0;
                            Render(pop);
                        });
                        if (seconds == 0)
                        {
                            Time("quick_render", () => { quick.BuildForTest(); Render(quick.MenuForTest); });
                            Time("search", () => {
                                search.Text = "sample 123";
                                Render(pop);
                                if (Field<ItemList>(pop, "_history").Items.Count != 1) throw new InvalidOperationException("Search");
                            });
                            search.Clear();
                            Time("overlay_render", () => { using (var overlay = new SnipOverlay(shot, new Rectangle(Point.Empty, shot.Size), store)) Render(overlay); });
                            if (OcrService.IsAvailable) Time("ocr", () => {
                                if (!(OcrService.ExtractText(shot) ?? "").Contains("2026")) throw new InvalidOperationException("OCR");
                            });
                            else if (n == 0) Console.WriteLine("ocr=unavailable");
                        }
                        if (pending != null) pending.Wait();
                        Action history = null;
                        Func<long> templates = null;
                        Time("prepare", () => { history = store.PrepareHistorySave(); templates = store.PrepareTemplatesSave(); });
                        pending = Task.Run(() => {
                            Time("history_write", history);
                            Time("templates_sync", () => { if (templates() == 0) throw new IOException("Sync failed"); });
                        });
                        Time("emoji", () => Tab(pop, 2));
                        Time("symbols", () => Tab(pop, 3));
                        Resources(null);
                        n++;
                        if (seconds > 0)
                        {
                            for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                        }
                    } while (seconds > 0 ? elapsed.Elapsed.TotalSeconds < seconds : n <= iterations);
                    pending.Wait();
                    Application.DoEvents();
                    Console.WriteLine("worst_message_delay_ms={0}", worstDelay);
                    Resources("end");
                    Console.WriteLine("elapsed_ms={0} peak_private_bytes={1} peak_gdi={2} cycles={3}", elapsed.ElapsedMilliseconds, peakBytes, peakGdi, n);
                    foreach (var pair in Samples)
                    {
                        var values = pair.Value;
                        long first = values[0];
                        values.RemoveAt(0);
                        values.Sort();
                        int count = values.Count;
                        if (count > 0) Console.WriteLine("{0} first_ms={1} n={2} median_ms={3} p95_ms={4} max_ms={5}",
                            pair.Key, first, count, (values[(count-1)/2] + values[count/2])/2.0, values[(int)Math.Ceiling(count*.95)-1], values[count-1]);
                    }
                }
            }
        }
    }
}
