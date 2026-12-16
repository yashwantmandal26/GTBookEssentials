using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GTBook {
    internal sealed class GpuModePicker : Button {
        private readonly ToolStripDropDownMenu menu;
        private readonly ToolStripMenuItem[] options;
        private int selectedIndex = -1;
        private bool hovered;

        internal GpuModePicker() {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = new Font("Segoe UI", 10f);
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ButtonDropDown;
            AccessibleDescription = "Choose a GPU mode. Selecting a different mode opens a restart confirmation.";
            UpdateCaption();

            menu = new ToolStripDropDownMenu {
                AutoSize = false, ShowImageMargin = false, ShowCheckMargin = false,
                Renderer = new PickerMenuRenderer()
            };
            options = new ToolStripMenuItem[GpuModes.Names.Length];
            for (int i = 0; i < options.Length; i++) {
                int selection = i;
                var option = new ToolStripMenuItem(GpuModes.Names[i]) { AutoSize = false };
                option.Click += (sender, args) => {
                    menu.Close(ToolStripDropDownCloseReason.ItemClicked);
                    if (SelectedIndex == selection) return;
                    SelectedIndex = selection;
                    var committed = SelectionChangeCommitted;
                    if (committed != null) committed(this, EventArgs.Empty);
                };
                options[i] = option;
                menu.Items.Add(option);
            }
            menu.Closed += (sender, args) => Invalidate();
        }

        public event EventHandler SelectionChangeCommitted;
        public bool DroppedDown { get { return menu.Visible; } }
        public int SelectedIndex {
            get { return selectedIndex; }
            set {
                if (value < -1 || value >= GpuModes.Names.Length) throw new ArgumentOutOfRangeException("value");
                if (selectedIndex == value) return;
                selectedIndex = value;
                UpdateCaption();
                Invalidate();
            }
        }

        private void UpdateCaption() {
            Text = selectedIndex < 0 ? "GPU mode" : GpuModes.Names[selectedIndex];
            AccessibleName = selectedIndex < 0 ? Text : "GPU mode: " + Text;
        }

        private int ScalePixels(int value) { return (int)Math.Round(value * DeviceDpi / 96f); }

        private void ShowChoices() {
            if (!Enabled || menu.Visible) return;
            int inset = ScalePixels(5);
            int itemHeight = ScalePixels(33);
            menu.Padding = new Padding(inset);
            menu.Font = Font;
            for (int i = 0; i < options.Length; i++) {
                options[i].Checked = i == selectedIndex;
                options[i].Size = new Size(Math.Max(1, Width - 2 * inset), itemHeight);
            }
            menu.Size = new Size(Width, itemHeight * options.Length + 2 * inset);
            var previousRegion = menu.Region;
            using (var outline = Theme.Round(new RectangleF(0, 0, menu.Width, menu.Height), ScalePixels(11)))
                menu.Region = new Region(outline);
            if (previousRegion != null) previousRegion.Dispose();
            menu.Show(this, new Point(0, Height + ScalePixels(4)));
            options[Math.Max(0, selectedIndex)].Select();
            Invalidate();
        }

        protected override void OnClick(EventArgs e) {
            if (menu.Visible) menu.Close();
            else ShowChoices();
            base.OnClick(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (Enabled && (keyData == Keys.F4 || keyData == (Keys.Alt | Keys.Down))) {
                ShowChoices();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { Theme.PaintUnder(this, e.Graphics); }
        protected override void OnPaint(PaintEventArgs e) {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool expanded = DroppedDown;
            bool highlight = Enabled && (hovered || expanded || Focused);
            var surface = new RectangleF(1, 1, Width - 2, Height - 2);
            using (var outline = Theme.Round(surface, ScalePixels(10)))
            using (var fill = new SolidBrush(highlight ? Theme.Pearl : Theme.White))
            using (var border = new Pen(highlight ? Theme.OrangeEnd : Theme.Edge)) {
                graphics.FillPath(fill, outline);
                graphics.DrawPath(border, outline);
            }
            Color ink = Enabled && selectedIndex >= 0 ? Theme.Ink : Theme.Muted;
            var label = new Rectangle(ScalePixels(12), 0, Math.Max(1, Width - ScalePixels(43)), Height);
            TextRenderer.DrawText(graphics, Text, Font, label, ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            int x = Width - ScalePixels(17), y = Height / 2, step = ScalePixels(4);
            int direction = expanded ? -1 : 1;
            using (var pen = new Pen(highlight ? Theme.OrangeInk : Theme.Muted, ScalePixels(2))) {
                pen.StartCap = pen.EndCap = LineCap.Round;
                graphics.DrawLines(pen, new[] { new Point(x - step, y - direction * 2),
                    new Point(x, y + direction * 2), new Point(x + step, y - direction * 2) });
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing) menu.Dispose();
            base.Dispose(disposing);
        }

        private sealed class PickerMenuRenderer : ToolStripRenderer {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
                e.Graphics.Clear(Theme.White);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var bounds = e.ToolStrip.ClientRectangle;
                float scale = e.ToolStrip.DeviceDpi / 96f;
                using (var outline = Theme.Round(new RectangleF(.5f, .5f, bounds.Width - 1, bounds.Height - 1), 11 * scale))
                using (var border = new Pen(Theme.Edge)) e.Graphics.DrawPath(border, outline);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
                var item = (ToolStripMenuItem)e.Item;
                if (!item.Selected && !item.Checked) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float scale = item.Owner.DeviceDpi / 96f;
                using (var outline = Theme.Round(new RectangleF(1, 1, item.Width - 2, item.Height - 2), 7 * scale))
                using (var fill = new SolidBrush(Theme.Pearl)) e.Graphics.FillPath(fill, outline);
                if (item.Checked) {
                    float x = item.Width - 17 * scale, y = item.Height / 2f;
                    using (var pen = new Pen(Theme.OrangeInk, 2 * scale)) {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        e.Graphics.DrawLines(pen, new[] { new PointF(x - 4 * scale, y), new PointF(x - scale, y + 3 * scale),
                            new PointF(x + 5 * scale, y - 4 * scale) });
                    }
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
                var item = (ToolStripMenuItem)e.Item;
                int pad = (int)Math.Round(10 * item.Owner.DeviceDpi / 96f);
                var bounds = new Rectangle(pad, 0, Math.Max(1, item.Width - 3 * pad), item.Height);
                TextRenderer.DrawText(e.Graphics, item.Text, e.TextFont, bounds, item.Checked ? Theme.OrangeInk : Theme.Ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
