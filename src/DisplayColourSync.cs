using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GTBook {
    internal sealed class DisplayColourSync : IDisposable {
        public const string Zones = "Screen Sync Zones";
        public const string Full = "Screen Sync Full";
        const int ZoneCount = 4, Width = 32, Height = 16;
        const int Halftone = 4;
        const uint CopyScreen = 0x40CC0020; // SRCCOPY | CAPTUREBLT
        static readonly Color[] Example = {Color.Coral, Color.Gold, Color.DeepSkyBlue, Color.MediumPurple};
        internal const string CaptureUnavailable = "Screen Sync could not capture the primary display. Try again once the Windows desktop is visible.";
        readonly Func<Color[]> captureZones;
        Bitmap sample;
        Color[] previous;

        public DisplayColourSync() { captureZones = () => Capture() ? ReadZones(sample) : null; }
        internal DisplayColourSync(Func<Color[]> captureZones) { this.captureZones = captureZones; }

        public static bool Contains(string effect) { return effect == Zones || effect == Full; }
        public static Color[] Preview(string effect) { return ToFrame(effect, Example); }

        public static Color[] ToFrame(string effect, Color[] zones) {
            if (zones == null) return new[] {Color.Black, Color.Black, Color.Black, Color.Black};
            if (effect == Zones) return (Color[])zones.Clone();
            int red = 0, green = 0, blue = 0;
            foreach (Color colour in zones) {
                red += colour.R;
                green += colour.G;
                blue += colour.B;
            }
            Color average = Average(red, green, blue, ZoneCount);
            return new[] {average, average, average, average};
        }

        static Color Average(int red, int green, int blue, int count) {
            return Color.FromArgb((red + count / 2) / count, (green + count / 2) / count, (blue + count / 2) / count);
        }

        internal static Color[] ReadZones(Bitmap bitmap) {
            var colours = new Color[ZoneCount];
            for (int zone = 0; zone < ZoneCount; zone++) {
                int left = zone * bitmap.Width / ZoneCount, right = (zone + 1) * bitmap.Width / ZoneCount;
                int red = 0, green = 0, blue = 0;
                for (int y = 0; y < bitmap.Height; y++) {
                    for (int x = left; x < right; x++) {
                        Color colour = bitmap.GetPixel(x, y);
                        red += colour.R;
                        green += colour.G;
                        blue += colour.B;
                    }
                }
                colours[zone] = Average(red, green, blue, (right - left) * bitmap.Height);
            }
            return colours;
        }

        static int Step(int previous, int current) {
            int delta = current - previous;
            return Math.Abs(delta) <= 1 ? current : previous + (int)Math.Round(delta * .45);
        }

        internal bool EnsureSample(Request request) {
            if (!Contains(request.Effect) || request.Brightness == 0 || previous != null) return true;
            for (int attempt = 0; attempt < 3; attempt++) {
                if (attempt != 0) Thread.Sleep(40);
                previous = captureZones();
                if (previous != null) return true;
            }
            return false;
        }

        public Color[] Sample(Request request) {
            if (request.Brightness > 0) {
                if (previous == null) {
                    if (!EnsureSample(request)) throw new IOException(CaptureUnavailable);
                    return ToFrame(request.Effect, previous);
                }
                Color[] next = captureZones();
                if (next == null) return ToFrame(request.Effect, previous);
                if (previous != null) {
                    for (int z = 0; z < ZoneCount; z++) {
                        Color a = previous[z], b = next[z];
                        next[z] = Color.FromArgb(Step(a.R, b.R), Step(a.G, b.G), Step(a.B, b.B));
                    }
                }
                previous = next;
            }
            return ToFrame(request.Effect, previous);
        }

        bool Capture() {
            Size size = SystemInformation.PrimaryMonitorSize;
            if (size.Width <= 0 || size.Height <= 0) return false;
            IntPtr desktop = GetDC(IntPtr.Zero);
            if (desktop == IntPtr.Zero) return false;
            try {
                if (sample == null) sample = new Bitmap(Width, Height, PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(sample)) {
                    IntPtr target = graphics.GetHdc();
                    try {
                        return SetStretchBltMode(target, Halftone) != 0
                            && SetBrushOrgEx(target, 0, 0, IntPtr.Zero)
                            && StretchBlt(target, 0, 0, Width, Height, desktop, 0, 0, size.Width, size.Height, CopyScreen);
                    } finally { graphics.ReleaseHdc(target); }
                }
            } finally { ReleaseDC(IntPtr.Zero, desktop); }
        }

        public void Dispose() { if (sample != null) sample.Dispose(); }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr previous);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr destination, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
    }
}
