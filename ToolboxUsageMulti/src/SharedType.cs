using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace CodexWeeklyWidget
{
    internal enum TextRole { Title, Time, Value, Mini, Status }

    // One physical pixel grid for measurement and painting, including the layered
    // window's alpha channel. Never rasterize with ClearType on this surface.
    internal sealed class SharedType : IDisposable
    {
        readonly Font[] fonts = new Font[5];
        readonly Rectangle[] lines = new Rectangle[5];
        readonly Dictionary<string, Rectangle>[] bounds = new Dictionary<string, Rectangle>[5];
        readonly StringFormat format = new StringFormat(StringFormat.GenericTypographic);

        internal SharedType()
        {
            format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            int[] sizes = { 13, 12, 15, 12, 12 };
            for (int i = 0; i < fonts.Length; i++)
            {
                fonts[i] = new Font("Malgun Gothic", sizes[i], FontStyle.Bold, GraphicsUnit.Pixel);
                bounds[i] = new Dictionary<string, Rectangle>(StringComparer.Ordinal);
                // A common baseline, including Korean strokes and Latin descenders.
                // A changing percentage must not recenter itself on each new digit.
                lines[i] = Measure("한글계정초기화잔여량조회중없음 AgyjpQ 0123456789:<>. %", fonts[i]);
            }
        }

        static void Configure(Graphics g)
        {
            g.PageUnit = GraphicsUnit.Pixel;
            g.PageScale = 1;
            g.CompositingMode = CompositingMode.SourceOver;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        // Measure actual coverage, including the outer antialiased pixels.
        // Advance widths include side bearings, which otherwise shift the '%' edge.
        Rectangle Measure(string text, Font font)
        {
            int pad = (int)font.Size;
            int width = checked((text.Length + 2) * pad * 2);
            using (var probe = new Bitmap(width, pad * 4, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(probe))
                {
                    Configure(g);
                    g.DrawString(text, font, Brushes.White, pad, pad, format);
                }
                int left = width, top = probe.Height, right = -1, bottom = -1;
                var row = new int[width];
                var data = probe.LockBits(new Rectangle(Point.Empty, probe.Size),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < data.Height; ++y)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, width);
                        for (int x = 0; x < width; ++x)
                        {
                            if ((row[x] >> 24) == 0) continue;
                            if (x < left) left = x;
                            if (x > right) right = x;
                            if (y < top) top = y;
                            bottom = y;
                        }
                    }
                }
                finally { probe.UnlockBits(data); }
                return right < 0 ? Rectangle.Empty :
                    new Rectangle(left - pad, top - pad, right - left + 1, bottom - top + 1);
            }
        }

        Rectangle Ink(string text, TextRole role)
        {
            if (String.IsNullOrEmpty(text)) return Rectangle.Empty;
            var cache = bounds[(int)role];
            Rectangle ink;
            if (!cache.TryGetValue(text, out ink))
            {
                ink = Measure(text, fonts[(int)role]);
                if (cache.Count >= 128) cache.Clear();
                cache.Add(text, ink);
            }
            return ink;
        }

        internal int Width(string text, TextRole role) => Ink(text, role).Width;
        internal int Height(TextRole role) => lines[(int)role].Height;

        internal Rectangle Placement(string text, Rectangle box, TextRole role, bool right)
        {
            if (string.IsNullOrEmpty(text)) return Rectangle.Empty;
            var glyphs = Ink(text, role);
            var line = lines[(int)role];
            // GDI can trim the first bearing of a run (notably 2 and 5). The
            // mask must contain every whole cell even when that bearing is absent.
            if (text.EndsWith("%",StringComparison.Ordinal))
            {
                int total=0;
                foreach(char c in text) total+=CellWidth(c,role==TextRole.Mini);
                glyphs.Width=total;
            }
            // The 14-pixel folded line uses the lower of the two possible integer baselines.
            return new Rectangle(right ? box.Right - glyphs.Width : box.Left,
                box.Top + (box.Height - line.Height) / 2 - line.Top + glyphs.Top + (role==TextRole.Mini?1:0),
                glyphs.Width, glyphs.Height);
        }

        // Use the original 1:1 hinted extents for layout. Only the glyph mask
        // is sampled at higher resolution. No window or frame is rescaled.
        const int Scale = 6;
        readonly Dictionary<Tuple<string,TextRole,int>,Bitmap> cache =
            new Dictionary<Tuple<string,TextRole,int>,Bitmap>();

        internal void Draw(Graphics g, string text, Rectangle box, TextRole role, Color ink, bool right = false)
        {
            if (box.Width <= 0 || box.Height <= 0 || string.IsNullOrEmpty(text)) return;
            var placement = Placement(text,box,role,right);
            if (placement.IsEmpty) return;
            var key = Tuple.Create(text,role,ink.ToArgb());
            Bitmap image;
            if (!cache.TryGetValue(key,out image))
            {
                if (cache.Count >= 128) ClearCache();
                image = Raster(text,role,ink,placement.Size);
                cache.Add(key,image);
            }
            if (box.Contains(placement)) g.DrawImageUnscaled(image,placement.Location);
            else
            {
                var state=g.Save();
                try
                {
                    g.SetClip(box,CombineMode.Intersect);
                    g.DrawImageUnscaled(image,placement.Location);
                }
                finally { g.Restore(state); }
            }
        }

        static void Outline(Graphics g,FontFamily family,Font font,StringFormat format,
                            string text,RectangleF cell,float padX,float padY)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(text,family,(int)font.Style,font.Size*Scale,Point.Empty,format);
                var bounds = path.GetBounds();
                if (bounds.IsEmpty) return;
                float sx = (cell.Width-2*padX)*Scale/bounds.Width;
                float sy = (cell.Height-2*padY)*Scale/bounds.Height;
                using (var matrix = new Matrix(sx,0,0,sy,
                    (cell.X+padX)*Scale-bounds.X*sx,(cell.Y+padY)*Scale-bounds.Y*sy))
                    path.Transform(matrix);
                g.FillPath(Brushes.White,path);
            }
        }

        static int CellWidth(char c,bool mini)
        {
            if (c=='%')return mini?10:13;
            if (c=='.')return mini?3:4;
            if (c=='<' || c=='>')return mini?8:9;
            return mini?7:9;
        }

        void PaintMask(Graphics g,string text,TextRole role,Size size)
        {
            var font = fonts[(int)role];
            using (var family=new FontFamily(font.Name))
            {
                if (role==TextRole.Time)
                {
                    var target=Ink(text,role);
                    int cursor=-target.Left;
                    using(var advances=(StringFormat)format.Clone())
                    {
                        advances.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                        foreach(char c in text)
                        {
                            string s=c.ToString();
                            var r=Ink(s,role);
                            r.Offset(cursor,-target.Top);
                            if (r.Width>0 && r.Height>0)
                                Outline(g,family,font,format,s,r,char.IsDigit(c)?.39f:c==':'?.55f:.20f,.10f);
                            cursor+=(int)Math.Round(g.MeasureString(s,font,PointF.Empty,advances).Width);
                        }
                    }
                    return;
                }
                if (!text.EndsWith("%",StringComparison.Ordinal))
                {
                    Outline(g,family,font,format,text,new RectangleF(Point.Empty,size),.14f,.10f);
                    return;
                }
                // Align the suffix and lay out tabular numbers from the right.
                // Each digit retains its own outline regardless of its neighbours.
                bool mini=role==TextRole.Mini;
                int x=size.Width;
                for(int i=text.Length-1;i>=0;--i)
                {
                    char c=text[i];
                    int width=CellWidth(c,mini);
                    x-=width;
                    if(c=='.')
                    {
                        float d=mini?1.8f:2.25f;
                        g.FillEllipse(Brushes.White,(x+(width-d)/2)*Scale,(size.Height-d)*Scale,d*Scale,d*Scale);
                        continue;
                    }
                    float pad=c=='%'?.24f:c=='1'?(mini?1.65f:2.1f):c=='4'?.46f:.61f;
                    var rect=new RectangleF(x,0,width,size.Height);
                    if(c=='<' || c=='>'){rect.Y+=1;rect.Height-=2;pad=1;}
                    Outline(g,family,font,format,c.ToString(),rect,pad,.11f);
                }
            }
        }

        Bitmap Raster(string text,TextRole role,Color ink,Size size)
        {
            int w=size.Width,h=size.Height;
            var pixels=new int[w*h];
            // Tiny numbers need a little more weight than the mixed-script
            // captions. Transfer is applied to coverage, never to the background.
            double gamma=(role==TextRole.Mini || role==TextRole.Value) ? .74 : .81;
            using (var high=new Bitmap(w*Scale,h*Scale,PixelFormat.Format32bppPArgb))
            {
                using (var g=Graphics.FromImage(high))
                {
                    Configure(g);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    PaintMask(g,text,role,size);
                }
                var data=high.LockBits(new Rectangle(Point.Empty,high.Size),ImageLockMode.ReadOnly,high.PixelFormat);
                try
                {
                    var row=new int[high.Width];
                    var coverage=new int[w];
                    for(int y=0;y<h;++y)
                    {
                        Array.Clear(coverage,0,w);
                        for(int j=0;j<Scale;++j)
                        {
                            Marshal.Copy(IntPtr.Add(data.Scan0,(y*Scale+j)*data.Stride),row,0,row.Length);
                            for(int x=0;x<row.Length;++x)coverage[x/Scale]+=(int)((uint)row[x]>>24);
                        }
                        for(int x=0;x<w;++x)
                        {
                            double alpha=coverage[x]/(255.0*Scale*Scale);
                            int a=(int)Math.Round(255*Math.Pow(alpha,gamma));
                            pixels[y*w+x]=a<<24 | (ink.R*a+127)/255<<16 |
                                (ink.G*a+127)/255<<8 | (ink.B*a+127)/255;
                        }
                    }
                }
                finally { high.UnlockBits(data); }
            }
            var result=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            var bits=result.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.WriteOnly,result.PixelFormat);
            try { Marshal.Copy(pixels,0,bits.Scan0,pixels.Length); }
            finally { result.UnlockBits(bits); }
            return result;
        }

        void ClearCache()
        {
            foreach(var image in cache.Values)image.Dispose();
            cache.Clear();
        }

        public void Dispose()
        {
            foreach (var font in fonts) font?.Dispose();
            ClearCache();
            format.Dispose();
        }
    }
}
