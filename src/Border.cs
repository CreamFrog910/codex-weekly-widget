using System;
using System.Drawing;

namespace CodexWeeklyWidget
{
    // Rebuild the rim at its displayed pixel size, independently of the sharpened
    // Photoshop reduction used for the labels and icons. The center line passes
    // through the same pixel centers on all four straight sides.
    internal static class Border
    {
        internal const double Stroke = 1.30;
        const double Radius = 9.0;
        const int Samples = 16;
        static readonly Color Ink = Color.FromArgb(52, 63, 87);
        static readonly Color Fill = Color.FromArgb(15, 21, 38);

        // Signed distance to the stroke center line, negative towards the panel.
        static double Distance(double x, double y)
        {
            double dx = Math.Max(0.0, Math.Abs(x - Skin.Width / 2.0) - (Skin.Width / 2.0 - 5.5 - Radius));
            double dy = Math.Max(0.0, Math.Abs(y - Skin.Height / 2.0) - (Skin.Height / 2.0 - 6.5 - Radius));
            return Math.Sqrt(dx * dx + dy * dy) - Radius;
        }

        // A soft kernel removes the subpixel brightness jumps of a sharpened
        // raster edge. Evaluate it at subpixel centers, not at the pixel corner.
        static double Coverage(double signedDistance)
        {
            double u = Math.Min(1.0, Math.Max(0.0, 0.5 - signedDistance));
            return u * u * (3.0 - 2.0 * u);
        }

        static int Byte(double v)
        {
            return (int)Math.Min(255.0, Math.Max(0.0, Math.Floor(v + 0.5)));
        }

        internal static void Apply(Bitmap panel, Bitmap unavailable)
        {
            for (int y = 0; y < Skin.Height; ++y)
            for (int x = 0; x < Skin.Width; ++x)
            {
                double center = Distance(x + 0.5, y + 0.5);
                if (center < -2.65 || center > 2.15) continue;
                double outside = 0.0, inside = 0.0;
                for (int sy = 0; sy < Samples; ++sy)
                for (int sx = 0; sx < Samples; ++sx)
                {
                    double d = Distance(x + (sx + 0.5) / Samples, y + (sy + 0.5) / Samples);
                    outside += Coverage(d - Stroke / 2.0);
                    inside  += Coverage(d + Stroke / 2.0);
                }
                outside /= Samples * Samples;
                inside /= Samples * Samples;
                double line = outside - inside;

                // Restore the small portion of the drop shadow that intersects the
                // new edge. Outside this strip the original shadow remains intact.
                double gap = Math.Max(0.0, Distance(x + 0.5, y + 0.5 - 1.4) - Stroke / 2.0);
                double shadow = (1.0 - outside) * 0.11 * Math.Exp(-gap * gap / 3.6);
                double alpha = outside + shadow;
                Color color = alpha < 0.5 / 255.0 ? Color.FromArgb(0) : Color.FromArgb(
                    Byte(255 * alpha),
                    Byte((line * Ink.R + inside * Fill.R) / alpha),
                    Byte((line * Ink.G + inside * Fill.G) / alpha),
                    Byte((line * Ink.B + inside * Fill.B + shadow * 14) / alpha));
                panel.SetPixel(x, y, color);
                unavailable.SetPixel(x, y, color);
            }
        }
    }
}
