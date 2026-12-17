using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace GTBook {
    internal sealed class TemperatureChart : Control {
        internal static readonly TimeSpan Retention = TimeSpan.FromMinutes(30);
        internal struct Reading {
            public DateTime Time;
            public int? Cpu, Gpu;
        }
        readonly List<Reading> readings;

        public TemperatureChart(List<Reading> readings) {
            this.readings = readings;
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "CPU and GPU temperature history";
        }

        internal static int? Parse(string value) {
            int result;
            return value != null && value.EndsWith(" °C", StringComparison.Ordinal)
                && int.TryParse(value.Substring(0, value.Length - 3), NumberStyles.None, CultureInfo.InvariantCulture, out result)
                && result >= 1 && result <= 125 ? (int?)result : null;
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var now = DateTime.UtcNow;
            var samples = readings.Where(item => now - item.Time <= Retention).ToArray();
            var area = Rectangle.FromLTRB(54, 35, Width - 16, Height - 40);
            if (area.Width < 40 || area.Height < 40) return;
            using (var grid = new Pen(Theme.Edge))
            using (var text = new SolidBrush(Theme.Ink))
            using (var cpu = new Pen(Theme.OrangeEnd, 2))
            using (var gpu = new Pen(Color.DeepSkyBlue, 2)) {
                e.Graphics.Clear(Theme.White);
                e.Graphics.DrawString("CPU", Font, cpu.Brush, 12, 8);
                e.Graphics.DrawString("GPU", Font, gpu.Brush, 68, 8);
                for (int level = 0; level <= 125; level += 25) {
                    int y = area.Bottom - area.Height * level / 125;
                    e.Graphics.DrawLine(grid, area.Left, y, area.Right, y);
                    e.Graphics.DrawString(level + " °C", Font, text, 5, y - 9);
                }
                var span = samples.Length == 0 ? Retention :
                    TimeSpan.FromSeconds(Math.Min(Retention.TotalSeconds, Math.Max(60, Math.Ceiling((now - samples[0].Time).TotalMinutes) * 60)));
                e.Graphics.DrawString((int)span.TotalMinutes + " min ago", Font, text, area.Left, area.Bottom + 8);
                e.Graphics.DrawString("Now", Font, text, area.Right - 32, area.Bottom + 8);
                if (!samples.Any(item => item.Cpu.HasValue || item.Gpu.HasValue))
                    e.Graphics.DrawString("Waiting for temperature readings", Font, text, area.Left + 12, area.Top + 10);
                DrawSeries(e.Graphics, cpu, area, now, span, samples, item => item.Cpu);
                DrawSeries(e.Graphics, gpu, area, now, span, samples, item => item.Gpu);
            }
        }

        static void DrawSeries(Graphics graphics, Pen pen, Rectangle area, DateTime now, TimeSpan span,
            IEnumerable<Reading> samples, Func<Reading, int?> temperature) {
            PointF? previous = null;
            DateTime last = DateTime.MinValue;
            foreach (var sample in samples) {
                int? value = temperature(sample);
                if (!value.HasValue) { previous = null; continue; }
                var point = new PointF(area.Right - (float)((now - sample.Time).TotalSeconds / span.TotalSeconds) * area.Width,
                    area.Bottom - area.Height * value.Value / 125f);
                if (previous.HasValue && (sample.Time - last).TotalSeconds <= 20) graphics.DrawLine(pen, previous.Value, point);
                else graphics.FillEllipse(pen.Brush, point.X - 2, point.Y - 2, 4, 4);
                previous = point;
                last = sample.Time;
            }
        }
    }

    internal sealed class AppResourceMeter {
        static readonly ConcurrentDictionary<int, DateTime> Workers = new ConcurrentDictionary<int, DateTime>();
        readonly Stopwatch interval = Stopwatch.StartNew();
        Dictionary<int, TimeSpan> previous = new Dictionary<int, TimeSpan>();

        internal static Process Track(Process process) {
            if (process == null) return null;
            try {
                int id = process.Id;
                Workers[id] = process.StartTime;
                process.Exited += delegate { DateTime removed; Workers.TryRemove(id, out removed); };
                process.EnableRaisingEvents = true;
            } catch (InvalidOperationException) {}
            catch (System.ComponentModel.Win32Exception) {}
            return process;
        }

        public string Sample() {
            int ownId;
            using (var current = Process.GetCurrentProcess()) ownId = current.Id;
            var active = new Dictionary<int, TimeSpan>();
            long memory = 0;
            double cpu = 0;
            var elapsed = interval.Elapsed.TotalSeconds;
            interval.Restart();
            foreach (int id in Workers.Keys.Concat(new[] { ownId }).Distinct()) {
                try {
                    using (var process = Process.GetProcessById(id)) {
                        DateTime started;
                        if (id != ownId && (!Workers.TryGetValue(id, out started) || process.StartTime != started)) continue;
                        var used = process.TotalProcessorTime;
                        TimeSpan last;
                        if (previous.TryGetValue(id, out last)) cpu += Math.Max(0, (used - last).TotalSeconds);
                        active.Add(id, used);
                        memory += process.PrivateMemorySize64;
                    }
                } catch (ArgumentException) {}
                catch (InvalidOperationException) {}
                catch (System.ComponentModel.Win32Exception) {}
            }
            string usage = previous.Count == 0 || elapsed <= 0 ? "Measuring…" :
                Math.Min(100, cpu * 100 / elapsed / Environment.ProcessorCount).ToString("0.0") + "%";
            previous = active;
            return string.Format("CPU  {0}     Private memory  {1:0.0} MB     Processes  {2}",
                usage, memory / 1048576d, active.Count);
        }
    }
}
