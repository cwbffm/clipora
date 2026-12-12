using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace ClclModerno
{
    internal static class PerfProbe
    {
        static readonly bool Enabled = Environment.GetEnvironmentVariable("CLIPORA_PERF") == "1";
        static readonly Dictionary<string, Stats> Totals = new Dictionary<string, Stats>();

        sealed class Stats
        {
            public long Count, Total, Max;
        }

        internal static Stopwatch Start() { return Enabled ? Stopwatch.StartNew() : null; }

        internal static void Record(string operation, long elapsedMs)
        {
            if (Enabled) Add(Totals, operation, elapsedMs);
        }

        static void Add(Dictionary<string, Stats> target, string operation, long ms)
        {
            switch (operation)
            {
                case "prepare": case "history": case "templates": case "settings":
                case "sync": case "pull": case "message_delay": break;
                default: return;
            }
            if (ms < 0) return;
            lock (target)
            {
                Stats stats;
                if (!target.TryGetValue(operation, out stats)) target.Add(operation, stats = new Stats());
                stats.Count++;
                stats.Total += ms;
                stats.Max = Math.Max(stats.Max, ms);
            }
        }

        static string Report(Dictionary<string, Stats> target)
        {
            var text = new System.Text.StringBuilder("operation,count,total_ms,max_ms\r\n");
            lock (target)
                foreach (var row in target)
                    text.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3}\r\n",
                        row.Key, row.Value.Count, row.Value.Total, row.Value.Max);
            return text.ToString();
        }

        internal static bool CheckPrivacy(string directory)
        {
            var data = new Dictionary<string, Stats>();
            Add(data, "history", 7);
            Add(data, directory, 8);
            Add(data, "history\r\nfictional marker", 9);
            return Report(data) == "operation,count,total_ms,max_ms\r\nhistory,1,7,7\r\n";
        }

        internal static void Monitor(string profile)
        {
            if (!Enabled) return;
            var timer = new Timer { Interval = 50 };
            var watch = Stopwatch.StartNew();
            timer.Tick += (sender, e) =>
            {
                Record("message_delay", Math.Max(0, watch.ElapsedMilliseconds - timer.Interval));
                watch.Restart();
            };
            timer.Start();
            Application.ApplicationExit += (sender, e) =>
            {
                timer.Dispose();
                try { File.WriteAllText(Path.Combine(profile, "performance.csv"), Report(Totals)); }
                catch (Exception) { } // Diagnostics must never prevent shutdown.
            };
        }
    }
}
