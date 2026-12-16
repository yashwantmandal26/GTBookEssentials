using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace GTBook {
    internal sealed class GpuRestartDialog : Form {
        internal const int CountdownMilliseconds = 3000;
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly Timer timer = new Timer { Interval = 50 };
        private readonly RaisedButton restart;
        private readonly ProgressBar progress;

        internal GpuRestartDialog(string current, int target, bool alreadySaved = false) {
            Text = "GPU mode restart";
            Font = new Font("Segoe UI", 10f);
            BackColor = Theme.Ivory;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            HandleCreated += (sender, args) => Theme.ApplyChrome(this);

            float scale;
            using (var desktop = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1f, desktop.DpiX / 96f);
            Func<int, int> size = value => (int)Math.Round(value * scale);
            int width = size(470);
            int inset = size(24);
            int contentWidth = width - 2 * inset;
            string selected = GpuModes.Names[target];

            var title = Copy("Restart required", 21f, Theme.Ink, true);
            title.SetBounds(inset, size(19), contentWidth, size(37));
            var subtitle = Copy(alreadySaved
                ? selected + " is ready to apply after restart."
                : "Switch to " + selected + " when Windows restarts.", 10.5f, Theme.Muted);
            subtitle.SetBounds(inset, title.Bottom + size(3), contentWidth, size(25));
            Controls.AddRange(new Control[] { title, subtitle });

            var card = new SoftPanel();
            card.SetBounds(inset, subtitle.Bottom + size(15), contentWidth, size(118));
            var before = Copy("CURRENT", 8f, Theme.Muted, true);
            var after = Copy("AFTER RESTART", 8f, Theme.OrangeInk, true);
            var currentMode = Copy(current, 12f, Theme.Ink, true);
            var targetMode = Copy(selected, 12f, Theme.OrangeInk, true);
            int columnWidth = (contentWidth - size(42)) / 2;
            before.SetBounds(size(16), size(13), columnWidth, size(19));
            after.SetBounds(contentWidth / 2 + size(5), before.Top, columnWidth, before.Height);
            currentMode.SetBounds(before.Left, before.Bottom, columnWidth, size(27));
            targetMode.SetBounds(after.Left, after.Bottom, columnWidth, currentMode.Height);
            var detail = Copy(GpuModes.Describe(target), 9.5f, Theme.Muted);
            detail.SetBounds(before.Left, currentMode.Bottom + size(8), contentWidth - size(32), size(41));
            card.Controls.AddRange(new Control[] { before, after, currentMode, targetMode, detail });
            Controls.Add(card);

            var message = Copy("Save your work before restarting. Select Cancel to keep the current mode.", 9.5f, Theme.Muted);
            message.SetBounds(inset, card.Bottom + size(13), contentWidth, size(34));
            progress = new ProgressBar { Maximum = CountdownMilliseconds, Visible = false, AccessibleName = "Restart countdown" };
            progress.SetBounds(inset, message.Bottom + size(2), contentWidth, size(6));
            Controls.AddRange(new Control[] { message, progress });

            int buttonY = progress.Bottom + size(10);
            restart = new RaisedButton {
                Text = "Restart", Primary = true, Accent = Theme.OrangeEnd,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            var cancel = new RaisedButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            restart.SetBounds(width - inset - size(116), buttonY, size(116), size(38));
            cancel.SetBounds(restart.Left - size(112), buttonY, size(102), size(38));
            Controls.AddRange(new Control[] { cancel, restart });
            ClientSize = new Size(width, restart.Bottom + size(19));
            CancelButton = cancel;
            AcceptButton = cancel;
            Shown += (sender, args) => cancel.Focus();
            restart.Click += (sender, args) => BeginCountdown();
            timer.Tick += (sender, args) => UpdateCountdown(elapsed.ElapsedMilliseconds);
            FormClosing += (sender, args) => timer.Stop();
            Disposed += (sender, args) => timer.Dispose();
        }

        private static Label Copy(string text, float points, Color color, bool bold = false) {
            return new Label {
                Text = text, Font = new Font("Segoe UI", points, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = color, BackColor = Color.Transparent, UseMnemonic = false
            };
        }

        internal void BeginCountdown() {
            if (elapsed.IsRunning) return;
            restart.Enabled = false;
            ActiveControl = (Control)CancelButton;
            progress.Visible = true;
            elapsed.Start();
            UpdateCountdown(0);
            timer.Start();
        }

        internal void UpdateCountdown(long milliseconds) {
            if (!elapsed.IsRunning || DialogResult != DialogResult.None) return;
            if (milliseconds >= CountdownMilliseconds) {
                timer.Stop();
                elapsed.Stop();
                DialogResult = DialogResult.OK;
                return;
            }
            progress.Value = (int)milliseconds;
        }
    }
}
