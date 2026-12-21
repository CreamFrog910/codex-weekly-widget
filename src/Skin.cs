using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;

namespace CodexWeeklyWidget
{
    // All coordinates are physical pixels in v2. No layout or font scaling is applied.
    internal sealed partial class Skin : IDisposable
    {
        internal const int Width = 258;
        internal const int Height = 94;
        const int Pitch = 47;
        const int TrackLeft = 14, TrackWidth = 230;

        readonly Bitmap panel = Load("Panel");
        readonly Bitmap full = Load("Full");
        readonly Bitmap bar = Load("Bar");
        readonly Bitmap empty = Load("Unavailable");
        readonly Bitmap percent = Load("Percent");
        readonly Bitmap duration = Load("Duration");
        readonly Bitmap resetBadge = Load("ResetBadge");
        readonly int[] widths = new int[93];

        public Skin()
        {
            // Only the two base plates reach the window's outside edge. Keep all
            // foreground sprites and every enabled/disabled state on the same rim.
            Border.Apply(panel, empty);
            compactPanel = MakeCompactPanel();
            // The original font uses proportional numerals. Measure the ink of each word.
            for (int row = 0; row < widths.Length; row++)
            {
                for (int x = 0; x < duration.Width && widths[row] == 0; x++)
                    for (int y = 0; y < 14; y++)
                        if (duration.GetPixel(x, row * Pitch + y).G > 55)
                        {
                            widths[row] = duration.Width - x;
                            break;
                        }
            }
        }

        static Bitmap Load(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".png"))
            using (var source = new Bitmap(stream))
                return source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppPArgb);
        }

        static void Blit(Graphics g, Bitmap image, int sx, int sy, int width, int height, int x, int y)
        {
            if (width > 0)
                g.DrawImage(image, new Rectangle(x, y, width, height), sx, sy, width, height, GraphicsUnit.Pixel);
        }

        void DrawBar(Graphics g, int remaining)
        {
            const int left = TrackLeft, span = TrackWidth, top = 44, height = 13;
            int length = (int)Math.Round(span * remaining / 100.0, MidpointRounding.AwayFromZero);
            if (length == 0) return;
            if (length >= span)
            {
                Blit(g, full, 12, top, 234, height, 12, top);
                return;
            }
            // In the source strip the rounded tip ends at x=200, exclusive. Both ends
            // retain their Photoshop anti-aliasing. Clip exceptionally short/long fills.
            int end = left + length;
            if (length < 12 || span - length < 7)
            {
                int capStart = Math.Max(12, end - 6);
                Blit(g, full, 12, top, capStart - 12, height, 12, top);
                for (int y = 0; y < height; ++y)
                for (int x = capStart; x < end; ++x)
                {
                    int offset = end - x;
                    if (x < left + 5)
                        Blit(g, full, x, top + y, 1, 1, x, top + y);
                    else
                    {
                        var tip = bar.GetPixel(200 - offset, y);
                        var track = panel.GetPixel(x, top + y);
                        var filled = full.GetPixel(x, top + y);
                        if (filled.G - track.G < 8 || tip.G > filled.G)
                            Blit(g, full, x, top + y, 1, 1, x, top + y);
                        else if (tip.G > track.G)
                            Blit(g, bar, 200 - offset, y, 1, 1, x, top + y);
                    }
                }
                return;
            }
            Blit(g, bar, 0, 0, 10, height, 10, top);
            Blit(g, full, 20, top, end - 26, height, 20, top);
            Blit(g, bar, 194, 0, 10, height, end - 6, top);
        }

        // Both indicators share the whole 0–100% track. Elapsed time and quota
        // usage are independent, so the tick may sit on green or on the empty track.
        internal static Rectangle TimeMarker(Quota reading, DateTimeOffset now)
        {
            return TimeMarker(reading, now, false);
        }

        internal static Rectangle TimeMarker(Quota reading, DateTimeOffset now, bool folded)
        {
            var current = reading.Current(now);
            if (current.Status != State.Available || !current.Reset.HasValue) return Rectangle.Empty;
            double fraction = (current.Reset.Value - now).TotalMinutes / Quota.WeeklyMinutes;
            if (fraction <= 0) return Rectangle.Empty;
            Rectangle track = folded ? CompactTrack : new Rectangle(TrackLeft,45,TrackWidth,10);
            int center = (int)Math.Round(track.Width * Math.Min(1.0, fraction), MidpointRounding.AwayFromZero);
            center = Math.Max(1, Math.Min(track.Width - 1, center));
            return new Rectangle(track.Left + center - 1, track.Top, 2, track.Height);
        }

        void DrawTimeMarker(Graphics g, Rectangle marker)
        {
            // The empty and full plates differ only by the bar. Their difference
            // gives the original antialiased coverage, including both rounded ends.
            // Use the same coverage for white and never paint into the bar shadow.
            int solid = full.GetPixel(129, 50).G - panel.GetPixel(129, 50).G;
            Color baseColor = panel.GetPixel(129, 39);
            using (var ink = new SolidBrush(Color.White))
            for (int y = marker.Top; y < marker.Bottom; ++y)
            for (int x = marker.Left; x < marker.Right; ++x)
            {
                double coverage = (full.GetPixel(x, y).G - panel.GetPixel(x, y).G) / (double)solid;
                if (coverage < 0.08) continue;
                if (coverage > 0.95) coverage = 1;
                int channel(int c) => (int)Math.Round(c + (255 - c) * coverage);
                ink.Color = Color.FromArgb(channel(baseColor.R), channel(baseColor.G), channel(baseColor.B));
                g.FillRectangle(ink, x, y, 1, 1);
            }
        }

        // The 11px badge has one tile per count, plus unknown and overflow.
        // Larger counts are shown in full in the read-only context menu.
        static int BadgeRow(long? count)
        {
            if (!count.HasValue) return 100;
            return count.Value <= 99 ? (int)count.Value : 101;
        }

        int Word(Graphics g, int row, int right)
        {
            int width = Math.Min(widths[row] + 2, duration.Width);
            Blit(g, duration, duration.Width - width, row * Pitch, width, 14, right - width, 62);
            // The original time line has different optical gaps before hours and minutes.
            return right - widths[row] - (row < 60 ? 2 : 3);
        }

        void DrawTime(Graphics g, TimeSpan delta)
        {
            if (delta.TotalMinutes < 1)
            {
                Word(g, 92, 242);
                return;
            }
            int right = Word(g, delta.Minutes, 242);
            if (delta.Hours > 0 || delta.Days > 0) right = Word(g, 60 + delta.Hours, right);
            if (delta.Days > 0) Word(g, 84 + delta.Days, right);
        }

        static void StatusLine(Graphics g, string text, bool upper)
        {
            using (var font = new Font("Malgun Gothic", upper ? 12f : 11f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(upper ? Color.FromArgb(101, 250, 187) : Color.FromArgb(224, 231, 246)))
            using (var format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags |= StringFormatFlags.NoWrap;
                format.Alignment = StringAlignment.Far;
                format.LineAlignment = StringAlignment.Center;
                g.CompositingMode = CompositingMode.SourceOver;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(text, font, brush, upper
                    ? new RectangleF(133, 16, 108, 21) : new RectangleF(32, 59, 209, 21), format);
            }
        }

        public Bitmap Render(Quota data, DateTimeOffset now)
        {
            data = data.Current(now);
            var result = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                if (data.Remaining.HasValue)
                {
                    Blit(g, panel, 0, 0, Width, Height, 0, 0);
                    int left = data.Remaining.Value;
                    DrawBar(g, left);
                    Rectangle marker = TimeMarker(data, now);
                    if (!marker.IsEmpty) DrawTimeMarker(g, marker);
                    Blit(g, percent, 0, left * Pitch, 48, 17, 168, 19);
                    if (data.Reset.HasValue) DrawTime(g, data.Reset.Value - now);
                    else StatusLine(g, data.Message, false);
                    Blit(g, resetBadge, 0, BadgeRow(data.AvailableResets) * 11, 11, 11, 91, 64);
                }
                else
                {
                    Blit(g, empty, 0, 0, Width, Height, 0, 0);
                    StatusLine(g, data.Heading, true);
                    StatusLine(g, data.Message, false);
                }
            }
            return result;
        }

        public void Dispose()
        {
            foreach (var bmp in new[] { panel, full, bar, empty, percent, duration, resetBadge, compactPanel }) bmp.Dispose();
        }
    }
}
