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
    internal partial class App
    {
        internal App(Store isolated, bool measurement)
        {
            _store = isolated;
            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); SaveInBackground(); };
        }

        int syncAttempts, syncFailures;
        long ObserveSync(Func<long> write)
        {
            System.Threading.Interlocked.Increment(ref syncAttempts);
            long stamp = 0;
            try { stamp = write(); return stamp; }
            finally { if (stamp <= 0) System.Threading.Interlocked.Increment(ref syncFailures); }
        }

        internal bool CheckPreferenceFailure()
        {
            return SavePreferenceSnapshot(_store.SaveTemplates) != null;
        }

        internal void QueueSnapshot() { SaveInBackground(); }
        internal bool Saved { get { return !_saveTimer.Enabled && _historyWrite != null && _historyWrite.IsCompleted; } }
        internal void FinishMeasurement()
        {
            _saveTimer.Dispose();
            _tray.Dispose();
            Console.WriteLine("sync_attempts={0} sync_failures={1}", syncAttempts, syncFailures);
            if (syncAttempts == 0 || syncFailures > 0) throw new IOException("Sync failed");
            if (_historySaveFailed || _lastPreferenceError != null || _historyWrite.IsFaulted)
                throw new IOException("Save failed");
        }
    }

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

        static bool Windows;
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);

        static void PumpUntil(Func<bool> ready)
        {
            var timeout = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if (ready()) return;
                if (timeout.ElapsedMilliseconds > 30000) throw new TimeoutException("Window or worker timed out");
                System.Threading.Thread.Sleep(1);
            } while (true);
        }

        static void Render(Control view)
        {
            Application.DoEvents();
            if (Windows)
            {
                if (!view.Visible) throw new InvalidOperationException("Window hidden");
                view.Update();
                return;
            }
            using (var image = new Bitmap(view.Width, view.Height))
                view.DrawToBitmap(image, view.ClientRectangle);
        }

        static void Tab(PopupForm form, int tab)
        {
            Field<TabStrip>(form, "_tabs").Selected = tab;
            if (Windows && tab >= 2) PumpUntil(() => Field<EmojiGrid>(form, "_grid").SelectedEmoji != null);
            else if (tab >= 2 && !EmojiData.Loaded)
            {
                var load = EmojiData.PrepareIndexAsync();
                PumpUntil(() => load.IsCompleted);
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

        static bool TestSyncRestart(bool pullFirst, bool malformed)
        {
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "restart-" + pullFirst + "-" + malformed);
            var initial = new Store(dir);
            initial.Settings.SyncFolder = Path.Combine(dir, "sync");
            initial.Templates.Add(new Template { Name = "first", Text = "before" });
            initial.SaveTemplates();
            initial.SaveSettings();
            var unchanged = new Store(dir);
            unchanged.Load();
            if (unchanged.PullSync()) return false;
            unchanged.SaveTemplates();
            unchanged.SaveSettings();
            var stamp = File.GetLastWriteTimeUtc(initial.SyncFile);
            var reopened = new Store(dir);
            reopened.Load();
            if (reopened.Settings.SyncStamp != stamp.Ticks) return false;
            string changed = malformed ? "<clipora" : "<clipora versao='1'><modelo nome='elsewhere'>remote</modelo></clipora>";
            File.WriteAllText(initial.SyncFile, changed);
            File.SetLastWriteTimeUtc(initial.SyncFile, stamp);
            if (pullFirst && reopened.PullSync() == malformed) return false;
            reopened.Templates.Add(new Template { Name = "new", Text = "local" });
            using (var queue = new App(reopened, true))
            {
                bool failed = queue.CheckPreferenceFailure();
                if (failed != (malformed || !pullFirst)) return false;
                if (failed && File.ReadAllText(initial.SyncFile) != changed) return false;
            }
            if (malformed) return true;
            if (!pullFirst)
            {
                if (!reopened.PullSync()) return false;
                reopened.SaveTemplates();
            }
            var xml = new System.Xml.XmlDocument();
            xml.Load(initial.SyncFile);
            return xml.DocumentElement.InnerText.Contains("remote") && xml.DocumentElement.InnerText.Contains("local");
        }

        static bool TestSync()
        {
            CrashLog.Muted = true;
            if (!TestSyncRestart(true, false) || !TestSyncRestart(false, false) || !TestSyncRestart(true, true)) return false;
            Console.WriteLine("restart_same_timestamp=ok");
            var store = new Store(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "locks"));
            if (store.PrepareTemplatesSave()() != 0) return false;
            store.Settings.SyncFolder = Path.Combine(store.Dir, "sync");
            store.Templates.Add(new Template { Name = "sample", Text = "original" });
            if (store.PrepareTemplatesSave()() <= 0) return false;
            string file = store.SyncFile;
            store.Templates[0].Text = "updated";
            var snapshot = store.PrepareTemplatesSave();
            using (var held = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var save = Task.Run(snapshot);
                bool blocked = !save.Wait(180);
                held.Dispose();
                long result = save.GetAwaiter().GetResult();
                Console.WriteLine("retry_blocked={0} published={1}", blocked, result > 0);
                if (!blocked || result <= 0) return false;
            }
            var xml = new System.Xml.XmlDocument();
            xml.Load(file);
            if (xml.DocumentElement.InnerText != "updated") return false;
            store.Templates[0].Text = "newer";
            using (var queue = new App(store, true))
            using (var held = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                bool reported = queue.CheckPreferenceFailure();
                Console.WriteLine("persistent_lock_reported={0}", reported);
                if (!reported) return false;
            }
            xml.Load(file);
            if (xml.DocumentElement.InnerText != "updated" || Directory.GetFiles(store.Settings.SyncFolder, "*.tmp").Length != 0) return false;
            store.SaveTemplates();
            xml.Load(file);
            if (xml.DocumentElement.InnerText != "newer") return false;
            var second = new Store(Path.Combine(store.Dir, "other"));
            second.Settings.SyncFolder = store.Settings.SyncFolder;
            second.Templates.Add(new Template { Name = "local", Text = "second" });
            second.StartSync();
            // A pull before the delayed queue runs must not replace the merged list.
            if (second.PullSync() || second.Templates.Count != 2) return false;
            var third = new Store(Path.Combine(store.Dir, "remote"));
            third.Templates.Add(new Template { Name = "local", Text = "second", Abbrev = ";updated" });
            third.ExportTemplates(file);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(1));
            if (!second.PullSync() || second.Templates.Count != 3) return false;
            Console.WriteLine("pending_merge=ok");
            second.SaveTemplates();

            second.Templates.Add(new Template { Name = "fourth", Text = "pending" });
            var write = second.PrepareTemplatesSave();
            var stamp = File.GetLastWriteTimeUtc(file);
            using (var held = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var conflict = Task.Run(() => {
                    try { write(); return false; }
                    catch (IOException) { return true; }
                });
                if (conflict.Wait(180)) return false;
                byte[] remote = System.Text.Encoding.UTF8.GetBytes("<clipora versao='1'><modelo nome='new'>changed</modelo></clipora>");
                held.SetLength(0);
                held.Write(remote, 0, remote.Length);
                held.Dispose();
                File.SetLastWriteTimeUtc(file, stamp);
                if (!conflict.GetAwaiter().GetResult()) return false;
            }
            xml.Load(file);
            if (xml.DocumentElement.InnerText != "changed") return false;
            var recovered = new Store(second.Dir);
            recovered.Load();
            recovered.Settings.SyncFolder = second.Settings.SyncFolder;
            recovered.Settings.SyncStamp = stamp.Ticks;
            if (!recovered.PullSync() || recovered.Templates.Count != 5) return false;
            recovered.SaveTemplates();
            Console.WriteLine("lock_conflict_recovered=ok");

            const string invalid = "<clipora";
            File.WriteAllText(file, invalid);
            recovered.StartSync();
            using (var queue = new App(recovered, true))
                if (!queue.CheckPreferenceFailure() || File.ReadAllText(file) != invalid) return false;
            Console.WriteLine("invalid_xml_preserved=ok");
            third.ExportTemplates(file);
            if (!recovered.PullSync()) return false;
            recovered.SaveTemplates();
            third.Templates.Clear();
            third.ExportTemplates(file);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(2));
            return recovered.PullSync() && recovered.Templates.Count == 0;
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (args[3] == "1")
            {
                bool ok = TestSync();
                Console.WriteLine("sync_test={0}", ok ? "ok" : "failed");
                Environment.ExitCode = ok ? 0 : 1;
                return;
            }
            Windows = args[2] == "1";
            if (!Windows) { Run(args); return; }
            // Never switch the interactive desktop. Fail closed if isolation isn't available.
            var desktop = CreateDesktop("CliporaMeasure" + Guid.NewGuid().ToString("N"), IntPtr.Zero,
                IntPtr.Zero, 0, 0x0001 | 0x0002 | 0x0004 | 0x0080, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                Exception failure = null;
                var thread = new System.Threading.Thread(() => {
                    try
                    {
                        if (!SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
                        Run(args);
                    }
                    catch (Exception ex) { failure = ex; }
                });
                thread.SetApartmentState(System.Threading.ApartmentState.STA);
                thread.Start();
                thread.Join();
                if (failure != null) throw failure;
            }
            finally { CloseDesktop(desktop); }
        }

        static void Run(string[] args)
        {
            Console.WriteLine(Windows ? "mode=private_desktop" : "mode=render_microbenchmark");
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
            var anchor = new Point(Screen.PrimaryScreen.WorkingArea.Left + 80, Screen.PrimaryScreen.WorkingArea.Top + 80);
            using (var queue = new App(store, true))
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
                long worstDelay = 0, warmDelay = 0;
                int n = 0;
                using (var timer = new System.Windows.Forms.Timer { Interval = 25 })
                {
                    timer.Tick += (sender, e) => {
                        long delay = heartbeat.ElapsedMilliseconds - timer.Interval;
                        worstDelay = Math.Max(worstDelay, delay);
                        if (n > 0) warmDelay = Math.Max(warmDelay, delay);
                        heartbeat.Restart();
                    };
                    timer.Start();
                    Task pending = null;

                    do
                    {
                        if (seconds > 0)
                        {
                            Time("copies", () => {
                                for (int k = 0; k < 5; k++) store.AddClipboardItem(new ClipItem { Text = "copy " + n + " " + k });
                                store.AddClipboardItem(ImageItem(shot, n + 1000));
                            });
                        }
                        if (Windows)
                        {
                            store.Settings.LastTab = 0;
                            Time("popup_show", () => {
                                pop.ShowAt(anchor, true, false, false);
                                var list = Field<ItemList>(pop, "_history");
                                PumpUntil(() => pop.Visible && list.Visible && list.Items.Count > 0);
                                list.Update();
                            });
                        }
                        else Time("popup_render", () => {
                            if (Field<TabStrip>(pop, "_tabs").Selected == 0)
                                typeof(PopupForm).GetMethod("ShowTab", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pop, null);
                            else Field<TabStrip>(pop, "_tabs").Selected = 0;
                            Render(pop);
                        });
                        if (seconds == 0)
                        {
                            if (!Windows) Time("quick_render", () => { quick.BuildForTest(); Render(quick.MenuForTest); });
                            Time("search", () => {
                                search.Text = "sample 123";
                                Render(pop);
                                if (Field<ItemList>(pop, "_history").Items.Count != 1) throw new InvalidOperationException("Search");
                            });
                            search.Clear();
                            if (!Windows) Time("overlay_render", () => { using (var overlay = new SnipOverlay(shot, new Rectangle(Point.Empty, shot.Size), store)) Render(overlay); });
                            if (OcrService.IsAvailable) Time("ocr", () => {
                                var ocr = Task.Run(() => OcrService.ExtractText(shot));
                                PumpUntil(() => ocr.IsCompleted);
                                if (!(ocr.GetAwaiter().GetResult() ?? "").Contains("2026")) throw new InvalidOperationException("OCR");
                            });
                            else if (n == 0) Console.WriteLine("ocr=unavailable");
                        }
                        if (seconds > 0) Time("queue_submit", queue.QueueSnapshot);
                        else
                        {
                            if (pending != null) { PumpUntil(() => pending.IsCompleted); pending.GetAwaiter().GetResult(); }
                            Action history = null;
                            Func<long> templates = null;
                            Time("prepare", () => { history = store.PrepareHistorySave(); templates = store.PrepareTemplatesSave(); });
                            pending = Task.Run(() => {
                                Time("history_write", history);
                                Time("templates_sync", () => { if (templates() == 0) throw new IOException("Sync failed"); });
                            });
                        }
                        Time("emoji", () => Tab(pop, 2));
                        Time("symbols", () => Tab(pop, 3));
                        if (Windows)
                        {
                            pop.HidePopup();
                            if (seconds == 0)
                            {
                                Time("quick_show", () => {
                                    quick.Show(anchor, true);
                                    PumpUntil(() => quick.IsOpen && quick.MenuForTest.Items.Count > 0);
                                    quick.MenuForTest.Update();
                                });
                                quick.Close();
                                Time("overlay_show", () => {
                                    using (var overlay = new SnipOverlay(shot, new Rectangle(anchor, shot.Size), store))
                                    {
                                        overlay.Show();
                                        Render(overlay);
                                        overlay.Hide();
                                    }
                                });
                            }
                        }
                        Application.DoEvents();
                        Resources(null);
                        n++;
                        if (seconds > 0)
                        {
                            for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                        }
                    } while (seconds > 0 ? elapsed.Elapsed.TotalSeconds < seconds : n <= iterations);
                    if (seconds > 0)
                    {
                        PumpUntil(() => queue.Saved);
                        Application.DoEvents();
                        queue.FinishMeasurement();
                        var reopened = new Store(store.Dir);
                        reopened.Load();
                        if (reopened.History.Count != store.History.Count || reopened.History[1].Text != store.History[1].Text)
                            throw new IOException("Last copy did not persist");
                        Console.WriteLine("queue_reopen=ok");
                    }
                    else { PumpUntil(() => pending.IsCompleted); pending.GetAwaiter().GetResult(); }
                    Application.DoEvents();
                    Console.WriteLine("worst_message_delay_ms={0} warm_message_delay_ms={1}", worstDelay, warmDelay);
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
