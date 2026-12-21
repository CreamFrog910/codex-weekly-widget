using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace CodexWeeklyWidget
{
    internal sealed partial class Skin
    {
        internal static readonly Size FullSize = new Size(Width, Height);
        internal static readonly Size FoldSize = new Size(120, 32);
        internal static readonly Rectangle CompactTrack = new Rectangle(14, 13, 60, 6);
        internal static readonly Rectangle FoldButton = new Rectangle(8, 12, 27, 29);
        readonly Bitmap compactPanel;

        // The original panel's four corners meet at this size. Keep the border
        // and translucent shadow at 1:1 without copying any text or icons.
        Bitmap MakeCompactPanel()
        {
            var pic = new Bitmap(FoldSize.Width, FoldSize.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(pic))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                int half = pic.Width / 2;
                for (int i=0; i<2; ++i)
                {
                    int x = (Width - half) * i;
                    int rows = pic.Height / 2;
                    Blit(g, panel, x, 0, half, rows, i * half, 0);
                    Blit(g, panel, x, Height-rows, half, rows, i * half, rows);
                }
            }
            return pic;
        }

        // Use the entire compact track as the scale for both the bar and the
        // white time marker. Compute coverage to keep the ends round at 6px.
        static void CompactBar(Bitmap surface, int left, Rectangle marker)
        {
            var track = CompactTrack;
            const int samples = 8;
            const int total = samples * samples;
            double radius = track.Height / 2.0;
            double length = track.Width * left / 100.0;
            for (int x = 0; x < track.Width; ++x)
            for (int y = 0; y < track.Height; ++y)
            {
                int coverage = 0, filled = 0;
                bool white = marker.Contains(track.X + x, track.Y + y);
                for (int sy=0; sy<samples; ++sy)
                for (int sx=0; sx<samples; ++sx)
                {
                    double px = x + (sx + 0.5) / samples;
                    double dy = y + (sy + 0.5) / samples - radius;
                    double dx = Math.Max(0, Math.Max(radius - px, px - (track.Width - radius)));
                    if (dx*dx + dy*dy > radius*radius) continue;
                    ++coverage;
                    double cap = Math.Max(0, px - length + radius);
                    if (length < track.Height ? px < length : cap*cap + dy*dy <= radius*radius) ++filled;
                }
                int Mix(int background, int trackColor, int mint)
                {
                    int value = white ? 255 * coverage : trackColor * (coverage - filled) + mint * filled;
                    return (value + background * (total - coverage) + total/2) / total;
                }
                surface.SetPixel(track.X+x,track.Y+y,Color.FromArgb(Mix(15,64,83),Mix(21,75,250),Mix(38,102,180)));
            }
        }

        Bitmap Compact(Quota data, DateTimeOffset now)
        {
            var frame = (Bitmap)compactPanel.Clone();
            if (data.Remaining.HasValue) CompactBar(frame, data.Remaining.Value, TimeMarker(data,now,true));
            using (var g = Graphics.FromImage(frame))
            {
                if (data.Remaining.HasValue)
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    int n = data.Remaining.Value;
                    int width = n == 100 ? 44 : n >= 10 ? 36 : 26;
                    int scaled = (width*3 + 2)/4;
                    var dest = new Rectangle(93-scaled/2,10,scaled,13);
                    using (var attr = new ImageAttributes())
                    {
                        attr.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(percent,dest,48-width,n*Pitch,width,17,GraphicsUnit.Pixel,attr);
                    }
                }
                else
                {
                    using (var font = new Font("Malgun Gothic", 11f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(Color.FromArgb(224,231,246)))
                    using (var fmt = new StringFormat(StringFormat.GenericTypographic))
                    {
                        fmt.Alignment = fmt.LineAlignment = StringAlignment.Center;
                        fmt.FormatFlags |= StringFormatFlags.NoWrap;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(data.Heading, font, brush, new RectangleF(10,7,100,18), fmt);
                    }
                }
            }
            return frame;
        }

        internal Bitmap RenderView(Quota reading, DateTimeOffset now, bool folded, bool hot)
        {
            var view = folded ? Compact(reading.Current(now),now) : Render(reading,now);
            if (folded || !hot) return view;
            // Give the existing terminal icon a hover indication without changing
            // the resting design or moving the title.
            const int cx = 23, cy = 27;
            using (var g=Graphics.FromImage(view))
            using (var bg=new SolidBrush(Color.FromArgb(15,21,38)))
            using (var ink=new Pen(Color.FromArgb(233,242,255),1.7f))
            {
                g.FillRectangle(bg,cx-9,cy-8,19,16);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                ink.StartCap=ink.EndCap=LineCap.Round;
                ink.LineJoin=LineJoin.Round;
                g.DrawLines(ink,new[] {new Point(cx-5,cy-2),new Point(cx,cy+2),new Point(cx+5,cy-2)});
            }
            return view;
        }
    }
}
