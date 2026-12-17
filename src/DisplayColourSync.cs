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
        const int ZoneCount = 4, Width = 64, Height = 32, HueBins = 12, MinimumChroma = 3;
        const int ColourOnColour = 3;
        const int DarkScreenLevel = 32, DarkKeyboardBrightness = 10;
        const double CaptureInterval = .10;
        const uint CopyScreen = 0x00CC0020; // SRCCOPY avoids DWM CAPTUREBLT composition stalls.
        static readonly Palette Example = new Palette(new[] {Color.OrangeRed, Color.Gold, Color.DeepSkyBlue, Color.Magenta}, Color.DeepSkyBlue);
        internal const string CaptureUnavailable = "Screen Sync could not capture the primary display. Try again once the Windows desktop is visible.";
        readonly Func<Palette> capturePalette;
        Bitmap sample;
        Fade[] zones;
        Fade full;
        double nextCapture = double.NaN;
        string displayName = "";

        public DisplayColourSync() { capturePalette = () => Capture(displayName) ? ReadPalette(sample) : null; }
        internal DisplayColourSync(Func<Palette> capturePalette) { this.capturePalette = capturePalette; }

        internal sealed class Palette {
            public readonly Color[] Zones;
            public readonly Color Full;

            public Palette(Color[] zones, Color full) { Zones = zones; Full = full; }
        }

        public static bool Contains(string effect) { return effect == Zones || effect == Full; }
        public static Color[] Preview(string effect) { return ToFrame(effect, Example); }

        internal static byte[] Packet(int command, Color colour, int brightness) {
            // Neutral samples encode the brightness of white LEDs between the dark and bright endpoints.
            if (IsNeutral(colour)) {
                int dim = Math.Min(brightness, DarkKeyboardBrightness);
                brightness = dim + (int)Math.Round((brightness - dim) * colour.R / 255.0);
                colour = Color.White;
            } else {
                // Send fully saturated RGB and carry the fade in the brightness byte.
                int peak = Math.Max(colour.R, Math.Max(colour.G, colour.B));
                brightness = Math.Max(Math.Min(brightness, DarkKeyboardBrightness),
                    (int)Math.Round(brightness * peak / 255.0));
                colour = LightingColour.Vivid(colour);
            }
            return Protocol.Keyboard(command, LightingColour.Hex(colour), brightness);
        }

        static bool IsNeutral(Color colour) { return colour.R == colour.G && colour.G == colour.B; }

        static Color[] ToFrame(string effect, Palette palette) {
            if (effect == Zones && palette != null) return (Color[])palette.Zones.Clone();
            Color colour = palette == null ? Color.Black : palette.Full;
            return new[] {colour, colour, colour, colour};
        }

        struct HueBin {
            public int Weight, Red, Green, Blue;

            public void Add(Color colour, int low, int chroma) {
                Weight += chroma;
                Red += colour.R - low;
                Green += colour.G - low;
                Blue += colour.B - low;
            }
        }

        internal static Palette ReadPalette(Bitmap bitmap) {
            var full = new HueBin[HueBins];
            var colours = new Color[ZoneCount];
            int fullLight = 0;
            int width = bitmap.Width, height = bitmap.Height;
            int bytesPerPixel = bitmap.PixelFormat == PixelFormat.Format24bppRgb ? 3 :
                (bitmap.PixelFormat == PixelFormat.Format32bppArgb || bitmap.PixelFormat == PixelFormat.Format32bppPArgb || bitmap.PixelFormat == PixelFormat.Format32bppRgb) ? 4 : 0;
            if (bytesPerPixel > 0) {
                var rect = new Rectangle(0, 0, width, height);
                BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try {
                    int stride = Math.Abs(data.Stride);
                    byte[] buffer = new byte[stride * height];
                    if (data.Stride > 0) {
                        Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                    } else {
                        for (int y = 0; y < height; y++) {
                            Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buffer, y * stride, stride);
                        }
                    }
                    for (int zone = 0; zone < ZoneCount; zone++) {
                        int left = zone * width / ZoneCount, right = (zone + 1) * width / ZoneCount;
                        var bins = new HueBin[HueBins];
                        int zoneLight = 0;
                        for (int y = 0; y < height; y++) {
                            int rowOffset = y * stride;
                            for (int x = left; x < right; x++) {
                                int offset = rowOffset + x * bytesPerPixel;
                                int b = buffer[offset], g = buffer[offset + 1], r = buffer[offset + 2];
                                zoneLight += (54 * r + 183 * g + 19 * b) / 256;
                                int low = Math.Min(r, Math.Min(g, b));
                                int high = Math.Max(r, Math.Max(g, b));
                                int chroma = high - low;
                                if (chroma < MinimumChroma) continue;
                                double hue = ColorHueDegrees(r, g, b, high, chroma);
                                int bin = (int)(hue * HueBins / 360 + .5) % HueBins;
                                bins[bin].Add(Color.FromArgb(r, g, b), low, chroma);
                                full[bin].Add(Color.FromArgb(r, g, b), low, chroma);
                            }
                        }
                        colours[zone] = Dominant(bins, (right - left) * height, zoneLight);
                        fullLight += zoneLight;
                    }
                    return new Palette(colours, Dominant(full, width * height, fullLight));
                } finally { bitmap.UnlockBits(data); }
            }
            for (int zone = 0; zone < ZoneCount; zone++) {
                int left = zone * width / ZoneCount, right = (zone + 1) * width / ZoneCount;
                var bins = new HueBin[HueBins];
                int zoneLight = 0;
                for (int y = 0; y < height; y++) {
                    for (int x = left; x < right; x++) {
                        Color colour = bitmap.GetPixel(x, y);
                        zoneLight += (54 * colour.R + 183 * colour.G + 19 * colour.B) / 256;
                        int low = Math.Min(colour.R, Math.Min(colour.G, colour.B));
                        int chroma = Math.Max(colour.R, Math.Max(colour.G, colour.B)) - low;
                        if (chroma < MinimumChroma) continue;
                        int bin = (int)(colour.GetHue() * HueBins / 360 + .5) % HueBins;
                        bins[bin].Add(colour, low, chroma);
                        full[bin].Add(colour, low, chroma);
                    }
                }
                colours[zone] = Dominant(bins, (right - left) * height, zoneLight);
                fullLight += zoneLight;
            }
            return new Palette(colours, Dominant(full, width * height, fullLight));
        }

        static double ColorHueDegrees(int r, int g, int b, int high, int chroma) {
            if (chroma == 0) return 0;
            double hue;
            if (high == r) hue = ((g - b) / (double)chroma) % 6.0;
            else if (high == g) hue = ((b - r) / (double)chroma) + 2.0;
            else hue = ((r - g) / (double)chroma) + 4.0;
            hue *= 60.0;
            if (hue < 0) hue += 360.0;
            return hue;
        }

        static Color Dominant(HueBin[] bins, int pixels, int light) {
            // Group nearby hues so a gradient stays together and opposing colours cannot cancel to grey.
            int strongest = 0, score = 0;
            for (int i = 0; i < HueBins; i++) {
                int weighted = bins[(i + HueBins - 1) % HueBins].Weight + 2 * bins[i].Weight + bins[(i + 1) % HueBins].Weight;
                if (weighted > score) { strongest = i; score = weighted; }
            }
            HueBin left = bins[(strongest + HueBins - 1) % HueBins], middle = bins[strongest], right = bins[(strongest + 1) % HueBins];
            int weight = left.Weight + middle.Weight + right.Weight;
            // Require enough matching pixels to pick up a pale tint without following isolated noise.
            if (weight < Math.Max(1, 2 * pixels)) return light < DarkScreenLevel * pixels ? Color.Black : Color.White;
            Color hue = Color.FromArgb(255 * (left.Red + middle.Red + right.Red) / weight,
                255 * (left.Green + middle.Green + right.Green) / weight,
                255 * (left.Blue + middle.Blue + right.Blue) / weight);
            return LightingColour.Vivid(hue);
        }

        sealed class Fade {
            Color from, target;
            double started, duration;

            public Fade(Color colour) { from = target = colour; }

            public void Retarget(Color colour, double seconds, int fadeMs) {
                if (Math.Abs(target.R - colour.R) <= 8 && Math.Abs(target.G - colour.G) <= 8 &&
                    Math.Abs(target.B - colour.B) <= 8) return;
                from = At(seconds);
                target = colour;
                started = seconds;
                duration = fadeMs / 1000.0;
            }

            public Color At(double seconds) {
                if (from.ToArgb() == target.ToArgb() || seconds - started >= duration) return target;
                double progress = Math.Max(0, (seconds - started) / duration);
                return Blend(from, target, progress * progress * (3 - 2 * progress));
            }
        }

        internal static Color Blend(Color from, Color to, double amount) {
            if (IsNeutral(from) && IsNeutral(to)) {
                int level = (int)Math.Round(from.R + (to.R - from.R) * amount);
                return Color.FromArgb(level, level, level);
            }
            // White and colour meet at the dark-screen level, keeping intermediate hues saturated.
            if ((IsNeutral(from) && from.R > 0) || (IsNeutral(to) && to.R > 0))
                return amount < .5 ? LightingColour.Dim(from, 1 - 2 * amount) : LightingColour.Dim(to, 2 * amount - 1);
            if (from.ToArgb() == Color.Black.ToArgb()) return LightingColour.Dim(to, amount);
            if (to.ToArgb() == Color.Black.ToArgb()) return LightingColour.Dim(from, 1 - amount);
            return LightingColour.MixHue(from, to, amount);
        }

        internal bool EnsureSample(Request request) {
            if (!Contains(request.Effect) || request.Brightness == 0 || full != null) return true;
            displayName = request.SyncDisplay;
            for (int attempt = 0; attempt < 3; attempt++) {
                if (attempt != 0) Thread.Sleep(40);
                Palette initial = capturePalette();
                if (initial == null) continue;
                full = new Fade(LightingColour.Vivid(initial.Full));
                zones = Array.ConvertAll(initial.Zones, colour => new Fade(LightingColour.Vivid(colour)));
                return true;
            }
            return false;
        }

        public Color[] Sample(Request request, double seconds) {
            if (request.Brightness > 0) {
                if (!EnsureSample(request)) throw new IOException(CaptureUnavailable);
                displayName = request.SyncDisplay;
                if (double.IsNaN(nextCapture)) {
                    nextCapture = seconds + CaptureInterval;
                } else if (seconds >= nextCapture) {
                    nextCapture = seconds + CaptureInterval;
                    Palette next = capturePalette();
                    if (next != null) {
                        for (int z = 0; z < ZoneCount; z++)
                            zones[z].Retarget(LightingColour.Vivid(next.Zones[z]), seconds, request.SyncFadeMs);
                        full.Retarget(LightingColour.Vivid(next.Full), seconds, request.SyncFadeMs);
                    }
                }
            }
            if (request.Effect == Zones && zones != null) return Array.ConvertAll(zones, fade => fade.At(seconds));
            Color colour = full == null ? Color.Black : full.At(seconds);
            return new[] { colour, colour, colour, colour };
        }

        bool Capture(string deviceName) {
            var screen = string.IsNullOrEmpty(deviceName) ? Screen.PrimaryScreen :
                Array.Find(Screen.AllScreens, item => item.DeviceName == deviceName) ?? Screen.PrimaryScreen;
            if (screen == null) return false;
            Rectangle bounds = screen.Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0) return false;
            IntPtr desktop = GetDC(IntPtr.Zero);
            if (desktop == IntPtr.Zero) return false;
            try {
                if (sample == null) sample = new Bitmap(Width, Height, PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(sample)) {
                    IntPtr target = graphics.GetHdc();
                    try {
                        // Sample original pixel colours so rendering does not blend unrelated hues before analysis.
                        return SetStretchBltMode(target, ColourOnColour) != 0
                            && StretchBlt(target, 0, 0, Width, Height, desktop, bounds.X, bounds.Y, bounds.Width, bounds.Height, CopyScreen);
                    } finally { graphics.ReleaseHdc(target); }
                }
            } finally { ReleaseDC(IntPtr.Zero, desktop); }
        }

        public void Dispose() { if (sample != null) sample.Dispose(); }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr destination, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
    }
}
