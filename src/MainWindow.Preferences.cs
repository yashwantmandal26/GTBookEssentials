using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GTBook {
    public sealed partial class MainWindow {
        internal static bool RestartAfterImport;
        bool followWindowsTheme;
        CheckBox followThemeBox;
        Form dashboard;
        readonly List<TemperatureChart.Reading> temperatures = new List<TemperatureChart.Reading>();

        static bool WindowsUsesDarkTheme() {
            try {
                return Equals(Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1), 0);
            } catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void WatchWindowsTheme() {
            var timer = new Timer { Interval = 2000 };
            timer.Tick += delegate {
                if (followWindowsTheme) themeMotion.SetDark(WindowsUsesDarkTheme());
            };
            timer.Start();
            Disposed += delegate { timer.Dispose(); };
        }

        void ChooseScreenSyncDisplay(Button button) {
            var menu = new ContextMenuStrip();
            Action<string, string> add = (label, device) => {
                var item = new ToolStripMenuItem(label) { Checked = keyboard.SyncDisplay == device };
                item.Click += delegate {
                    keyboard.SyncDisplay = device;
                    button.Text = ScreenSyncDisplayLabel();
                    QueueKeyboardInstant();
                };
                menu.Items.Add(item);
            };
            add("Follow primary display", "");
            var screens = Screen.AllScreens;
            foreach (var screen in screens)
                add(DisplayLabel(screen) + " · " + screen.Bounds.Width + " × " + screen.Bounds.Height +
                    (screen.Primary ? " (primary)" : ""), screen.DeviceName);
            if (!string.IsNullOrEmpty(keyboard.SyncDisplay) && !screens.Any(screen => screen.DeviceName == keyboard.SyncDisplay))
                menu.Items.Add(new ToolStripMenuItem("Saved display disconnected · using primary") { Enabled = false });
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(button, new Point(0, button.Height));
        }

        static string DisplayLabel(Screen screen) {
            return screen.DeviceName.Replace(@"\\.\DISPLAY", "Display ");
        }

        string ScreenSyncDisplayLabel() {
            if (string.IsNullOrEmpty(keyboard.SyncDisplay)) return "Display · Primary";
            var screen = Screen.AllScreens.FirstOrDefault(item => item.DeviceName == keyboard.SyncDisplay);
            return screen == null ? "Display · Primary fallback" : DisplayLabel(screen);
        }

        async void ExportSettings() {
            using (var dialog = new SaveFileDialog { Filter = "GTBOOK settings backup|*.json", FileName = "GTBOOK-settings.json" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try {
                    await themePreferenceSave;
                    Store.ExportPreferences(dialog.FileName);
                    status.Text = "Settings backup saved.";
                } catch (Exception error) { status.Text = error.Message; }
            }
        }

        void ImportSettings() {
            using (var dialog = new OpenFileDialog { Filter = "GTBOOK settings backup|*.json" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (MessageBox.Show(this, "Replace saved preferences with this backup and restart Essentials?",
                    "Import settings", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                try {
                    Store.StagePreferences(dialog.FileName);
                    RestartAfterImport = true;
                    ExitApplication();
                } catch (Exception error) { status.Text = error.Message; }
            }
        }

        bool DashboardOpen { get { return dashboard != null && !dashboard.IsDisposed && dashboard.Visible; } }

        void RecordTemperatures(Reply reply) {
            var now = DateTime.UtcNow;
            string cpu, gpu;
            reply.Data.TryGetValue("cpu", out cpu);
            reply.Data.TryGetValue("gpu", out gpu);
            temperatures.RemoveAll(item => now - item.Time > TemperatureChart.Retention);
            temperatures.Add(new TemperatureChart.Reading {
                Time = now, Cpu = TemperatureChart.Parse(cpu), Gpu = TemperatureChart.Parse(gpu)
            });
        }

        async void ShowPerformanceDashboard() {
            if (DashboardOpen) { dashboard.Activate(); return; }
            dashboard = new Form {
                Text = "Performance history", ClientSize = new Size(S(610), S(365)),
                MinimumSize = new Size(S(415), S(295)), StartPosition = FormStartPosition.CenterParent,
                ShowInTaskbar = false, BackColor = Theme.White, ForeColor = Theme.Ink
            };
            dashboard.HandleCreated += delegate { Theme.ApplyChrome(dashboard); };
            var chart = new TemperatureChart(temperatures) { Dock = DockStyle.Fill, Font = dashboard.Font };
            var readings = new Label {
                Dock = DockStyle.Bottom, Height = S(44), TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(S(12), 0, S(8), 0), AccessibleName = "Essentials CPU and private memory"
            };
            var heading = new Label {
                Text = "GTBook temperatures · this session", Dock = DockStyle.Top, Height = S(36),
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(12), 0, 0, 0)
            };
            var meter = new AppResourceMeter();
            var timer = new Timer { Interval = 2000 };
            timer.Tick += delegate { readings.Text = "Essentials · " + meter.Sample(); chart.Invalidate(); };
            dashboard.Controls.Add(chart);
            dashboard.Controls.Add(readings);
            dashboard.Controls.Add(heading);
            dashboard.FormClosed += delegate { timer.Dispose(); dashboard = null; if (!IsDisposed) UpdateUiPolling(); };
            readings.Text = "Essentials · " + meter.Sample();
            dashboard.Show(this);
            timer.Start();
            UpdateUiPolling();
            await RefreshReadings();
        }
    }
}
