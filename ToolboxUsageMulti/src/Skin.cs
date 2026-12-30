using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;

namespace CodexWeeklyWidget
{
    // All coordinates refer to physical pixels. Native-size masks, no DPI resampling.
    internal sealed class Skin : IDisposable
    {
        internal const int Width=258, Height=62;
        internal static readonly Size FullSize=new Size(Width,Height), FoldSize=new Size(120,26);
        internal static readonly Rectangle CompactTrack=new Rectangle(12,10,52,6),
            SoloTrack=new Rectangle(14,36,230,8), FullTrack=new Rectangle(34,36,210,8);
        internal static Action<string,Rectangle,RectangleF> InspectLabel {get;set;}
        readonly SharedType type=new SharedType();
        readonly Bitmap[] plates=new Bitmap[2];
        readonly Color bg,rim,rule,rail,primary,secondary;
        readonly Color[] number,fill;
        internal Skin():this(WidgetSettings.Default){}
        internal Skin(WidgetSettings settings)
        {
            bg=settings.Background;
            bool light=Luminance(bg)>.179;
            var foreground=light?Color.Black:Color.White;
            primary=Contrast(bg,light?Color.FromArgb(25,35,52):Color.FromArgb(237,242,253));
            secondary=Contrast(bg,light?Color.FromArgb(61,74,95):Color.FromArgb(174,190,215));
            rim=Blend(bg,foreground,light?.32:.18);
            rule=Blend(bg,foreground,.135);
            rail=Blend(bg,light?Color.FromArgb(24,48,90):Color.FromArgb(169,189,232),.32);
            number=new[]{Contrast(bg,light?Color.FromArgb(0,83,56):Color.FromArgb(101,250,187)),
                         Contrast(bg,light?Color.FromArgb(17,64,150):Color.FromArgb(134,184,255))};
            fill=light?number:new[]{Contrast(bg,Color.FromArgb(83,250,180)),Contrast(bg,Color.FromArgb(126,176,255))};
        }
        static Color Blend(Color a,Color b,double part)
        {
            int Channel(int f,int t)=>(int)Math.Round(f+(t-f)*part);
            return Color.FromArgb(Channel(a.R,b.R),Channel(a.G,b.G),Channel(a.B,b.B));
        }
        internal static double Luminance(Color c)
        {
            double Linear(double v)=>v<=10?v/3294.6:Math.Pow((v/255+.055)/1.055,2.4);
            return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);
        }
        static Color Contrast(Color bg,Color wanted)
        {
            double b=Luminance(bg)+.05;
            var end=b>.229?Color.Black:Color.White;
            for(int i=0;i<20;i++)
            {
                var c=Blend(wanted,end,i/20.0);
                double ratio=(Luminance(c)+.05)/b;
                if(ratio>=4.5 || ratio<=1/4.5)return c;
            }
            return end;
        }
        internal Color Ink(TextRole role,bool google)=>role==TextRole.Value || role==TextRole.Mini?
            number[google?1:0]:role==TextRole.Time?secondary:primary;

        // One contiguous contour for every row count. Keep only the last size per view.
        Bitmap Plate(bool mini,int count)
        {
            int key=mini?1:0;
            var size=PanelArt.SizeAt(mini,96,count);
            if(plates[key]!=null && plates[key].Size==size)return plates[key];
            int w=size.Width,h=size.Height,r=mini?8:10;
            var b=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(b))
            using(var brush=new SolidBrush(bg))g.FillRectangle(brush,5,4,w-10,h-8);
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int dx=Math.Min(x,w-1-x),dy=Math.Min(y,h-1-y);
                if(dx>=6+r && dy>=6)continue;
                double u=Math.Max(0,r+5-dx-.5),v=Math.Max(0,r+4-dy-.5);
                double depth=r-Math.Sqrt(u*u+v*v);
                if(depth<=-.5) b.SetPixel(x,y,Color.FromArgb((int)Math.Max(0,22+depth*6),0,0,0));
                else if(depth<.5)b.SetPixel(x,y,Color.FromArgb((int)Math.Round(255*(depth+.5)),rim));
                else if(depth<1.7)b.SetPixel(x,y,Blend(bg,rim,Math.Min(1,1.7-depth)));
            }
            using(var g=Graphics.FromImage(b))
            using(var brush=new SolidBrush(rule))
                for(int i=1;i<count;i++)
                    g.FillRectangle(brush,14,PanelArt.Edge(mini)+i*PanelArt.RowStep(mini),w-28,1);
            plates[key]?.Dispose();
            return plates[key]=b;
        }
        internal static Rectangle Marker(Rectangle track,Sample v,bool weekly,DateTimeOffset now)
        {
            if(v.StateAt(now)!="ok" || !v.Reset.HasValue)return Rectangle.Empty;
            double fraction=Math.Min(1,(v.Reset.Value-now).TotalMinutes/(weekly?10080:300));
            return new Rectangle(track.X+(int)Math.Round(fraction*(track.Width-2)),track.Y,2,track.Height);
        }
        // Sample the horizontal intersection of a pixel with a circular cap.
        // All straight sections are exact, and only curved ends need subdivision.
        static double Cap(double x,int y,int r)
        {
            if(x>=r)return 1;
            if(x<=-1)return 0;
            double sum=0;
            const int samples=24;
            for(int n=0;n<samples;++n)
            {
                double dy=y+(n+.5)/samples-r;
                double inset=r-Math.Sqrt(r*r-dy*dy);
                sum+=Math.Min(1,Math.Max(0,x+1-inset));
            }
            return sum/samples;
        }

        // Separate row caches prevent ten readings on one provider from evicting
        // each other every frame. Reordering may change both the ink and the width.
        readonly Bitmap[] bars=new Bitmap[2*Prefs.Limit];
        readonly int[] tick=new int[2*Prefs.Limit];
        readonly double[] lengths=new double[2*Prefs.Limit];
        readonly bool[] googleInk=new bool[2*Prefs.Limit];
        void Bar(Graphics g,int row,Rectangle track,Sample value,bool weekly,bool google,DateTimeOffset now)
        {
            int index=row+(track.Size==CompactTrack.Size?Prefs.Limit:0);
            int w=track.Width,h=track.Height,r=h/2;
            int mark=Marker(track,value,weekly,now).Left-track.Left;
            double length=value.StateAt(now)=="ok"?w*value.Remaining.Value/100:0;
            var strip=bars[index];
            if(strip!=null && strip.Size!=track.Size)
            {
                strip.Dispose();
                bars[index]=strip=null;
            }
            if(strip==null || lengths[index]!=length || tick[index]!=mark || googleInk[index]!=google)
            {
                if(strip==null)strip=bars[index]=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                var pixels=new int[w*h];
                Color accent=fill[google?1:0];
                for(int y=0;y<r;y++)
                for(int x=0;x<w;x++)
                {
                    double edge=Cap(Math.Min(x,w-1-x),y,r);
                    Color color;
                    if(x==mark || x==mark+1)color=Color.White;
                    else if(x>=length)color=rail;
                    else if(x+r+1<=length || length>=w)color=accent;
                    else
                    {
                        // Keep the short end inside the rail, even below one diameter.
                        double a=Cap(length-x-1,y,r);
                        if(length<h)a=Math.Max(0,a+edge-1);
                        color=Blend(rail,accent,edge==0?0:Math.Min(1,a/edge));
                    }
                    // The rail and ink share an edge. Composite it only once to avoid halos.
                    pixels[y*w+x]=pixels[(h-1-y)*w+x]=(edge<1?Blend(bg,color,edge):color).ToArgb();
                }
                var bits=strip.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,strip.PixelFormat);
                try { System.Runtime.InteropServices.Marshal.Copy(pixels,0,bits.Scan0,pixels.Length); }
                finally { strip.UnlockBits(bits); }
                tick[index]=mark;
                lengths[index]=length;
                googleInk[index]=google;
            }
            g.DrawImageUnscaled(strip,track.Location);
        }
        void Label(Graphics g,string text,Rectangle box,TextRole role,Color color,bool right=false)
        {
            InspectLabel?.Invoke(text,box,type.Placement(text,box,role,right));
            type.Draw(g,text,box,role,color,right);
        }
        static string ShortName(BarSpec p)
        {
            if(!p.Google || String.IsNullOrEmpty(p.Model))return PanelArt.Name(p).Replace(" + ","+");
            switch(p.Model)
            {
                case "gemini-4-carbon-high": return "Carbon H";
                case "gemini-4-carbon-medium": return "Carbon M";
                case "gemini-4-carbon-low": return "Carbon L";
                case "Orchestrator (Neon)": return "Orch. N";
                case "Orchestrator (Carbon)": return "Orch. C";
                default:return p.Model.Replace("Gemini ","").Replace("Claude ","");
            }
        }
        static string Countdown(TimeSpan span,bool en)
        {
            if(span.TotalMinutes<1)return en?"<1m":"<1분";
            if(span.Days>99)return en?">99d":">99일";
            if(span.Days>9)return span.Days.ToString(CultureInfo.InvariantCulture)+(en?"d":"일");
            string clock=span.ToString(@"hh\:mm",CultureInfo.InvariantCulture);
            return span.Days==0?clock:span.Days+(en?"d ":"일 ")+clock;
        }
        // Cached physical-size masks. Integrate the union of strokes before compositing,
        // so adjacent joins do not darken twice.
        readonly Bitmap[] symbols=new Bitmap[6];
        static bool Stroke(double x,double y,double ax,double ay,double bx,double by,double radius)
        {
            double u=bx-ax,v=by-ay;
            x-=ax;y-=ay;
            double t=Math.Min(1,Math.Max(0,(x*u+y*v)/(u*u+v*v)));
            x-=t*u;y-=t*v;
            return x*x+y*y<=radius*radius;
        }
        static bool Shape(double x,double y,int kind)
        {
            // A linked pair marks a model that draws from a shared Google pool.
            if(kind==5)
            {
                bool Link(double cx,double cy)=>
                    Stroke(x,y,cx-1,cy+1,cx+1,cy-1,3.15) &&
                    !Stroke(x,y,cx-1,cy+1,cx+1,cy-1,1.8);
                return Link(18.5,23.5) || Link(23.5,18.5) || Stroke(x,y,19,23,23,19,.7);
            }
            if(kind==4)
            {
                double a=x-126,b=y-21;
                double d=a*a+b*b;
                return d>=3.96*3.96 && d<=5.04*5.04 ||
                    Stroke(x,y,126,18.6,126,21,.57) || Stroke(x,y,126,21,128.1,22.5,.57);
            }
            if(kind>=2)
                return Stroke(x,y,15.5,23.5,20.5,18.5,.8) || Stroke(x,y,20.5,18.5,25.5,23.5,.8);
            double dx=Math.Max(0,Math.Abs(x-21)-4),dy=Math.Max(0,Math.Abs(y-21)-3);
            double corner=dx*dx+dy*dy;
            return corner>=1.83*1.83 && corner<=3.17*3.17 ||
                Stroke(x,y,17.5,18.5,19.5,20.5,.72) || Stroke(x,y,19.5,20.5,17.5,22.5,.72) ||
                Stroke(x,y,21.5,23.5,24.4,23.5,.65);
        }
        void Symbol(Graphics g,int y,Color ink,int kind)
        {
            int left=kind==4?120:13;
            var mask=symbols[kind];
            if(mask==null)
            {
                mask=symbols[kind]=new Bitmap(kind==4?12:16,14,PixelFormat.Format32bppPArgb);
                const int n=12;
                for(int j=0;j<mask.Height;j++)
                for(int i=0;i<mask.Width;i++)
                {
                    int hits=0;
                    for(int b=0;b<n;b++)
                    for(int a=0;a<n;a++)
                        if(Shape(left+i+(a+.5)/n,14+j+(b+.5)/n,kind))hits++;
                    if(hits>0)mask.SetPixel(i,j,Color.FromArgb((255*hits+n*n/2)/(n*n),ink));
                }
            }
            g.DrawImageUnscaled(mask,left,y+14);
        }
        void Grip(Graphics g,int y)
        {
            // Pixel-aligned rails, centered under the collapse button.
            using(var brush=new SolidBrush(secondary))
                for(int i=-1;i<=1;i++)g.FillRectangle(brush,16,y+40+i*3,10,1);
        }
        void Time(Graphics g,string text,int y)
        {
            Label(g,text,new Rectangle(135,y+9,55,24),TextRole.Time,secondary);
            Symbol(g,y,secondary,4);
        }
        void Row(Graphics g,Prefs p,bool mini,bool hot,int row,Sample v,DateTimeOffset now)
        {
            int y=row*PanelArt.RowStep(mini);
            BarSpec spec=p.Bars[row];
            bool google=spec.Google, weekly=spec.Weekly, many=p.Bars.Count>1;
            string state=v.StateAt(now);
            bool valid=state=="ok";
            // Use the full status in an empty capsule for ambiguous selections.
            string amount=v.Display(now,p.English,mini && state!="unsupported" && state!="unmapped");
            if(!mini || valid)
            {
                var track=mini?CompactTrack:many?FullTrack:SoloTrack;
                track.Offset(0,y);
                Bar(g,row,track,v,weekly,google,now);
            }
            var ink=number[google?1:0];
            if(mini)
            {
                if(valid)Label(g,amount,new Rectangle(65,y+6,45,14),TextRole.Mini,ink,true);
                else
                {
                    if(p.English && state=="changed")amount="Acct. changed";
                    int left=(FoldSize.Width-type.Width(amount,TextRole.Mini))/2;
                    Label(g,amount,new Rectangle(left,y+6,108-left,14),TextRole.Mini,ink);
                }
                return;
            }
            bool shared=valid && google && !String.IsNullOrEmpty(spec.Model);
            Symbol(g,y,ink,shared && !hot ? 5 : (hot?2:0)+(google?1:0));
            if(many)Grip(g,y);
            string name=ShortName(spec);
            string shortPeriod=weekly?"7d":"5h";
            string title=name+" "+(p.English?shortPeriod:weekly?"주간":"5시간");
            string time=valid && v.Reset.HasValue?Countdown(v.Reset.Value-now,p.English):null;
            const int end=116;
            if(type.Width(title,TextRole.Title)>end-34)title=name+" "+shortPeriod;
            if(type.Width(title,TextRole.Title)>end-34)
            {
                // Keep the selected variant distinct at a fixed point size. The hover
                // and accessibility labels retain the full catalog entry and pool.
                switch(name)
                {
                    case "Claude+GPT":name="C+GPT";break;
                    case "Sonnet 5.5":name="Sonnet";break;
                    case "Hydrogen":name="Hydrog.";break;
                    default:name=name.Replace(" ","");break;
                }
                title=name+" "+shortPeriod;
            }
            Label(g,title,new Rectangle(34,y+9,end-34,24),TextRole.Title,primary);
            if(time!=null)
            {
                if(type.Width(time,TextRole.Time)+type.Width(amount,TextRole.Value)>104)
                    time=time.Replace(" ","");
                Time(g,time,y);
            }
            if(valid)Label(g,amount,new Rectangle(190,y+9,54,24),TextRole.Value,ink,true);
            else Label(g,amount,new Rectangle(125,y+9,119,24),TextRole.Status,primary,true);
        }
        internal Bitmap DrawView(Prefs p,bool mini,bool hot,int hoverRow,Sample[] samples,DateTimeOffset now,int insertion)
        {
            int count=p.Bars.Count;
            var frame=(Bitmap)Plate(mini,count).Clone();
            using(var g=Graphics.FromImage(frame))
            {
                for(int row=0;row<count;row++)
                    Row(g,p,mini,hot && hoverRow==row,row,samples[row],now);
                if(!mini && count>1 && insertion>=0 && insertion<=count)
                {
                    int line=PanelArt.Edge(false)+insertion*PanelArt.RowStep(false);
                    if(insertion==0)line+=2;
                    if(insertion==count)line-=2;
                    using(var brush=new SolidBrush(primary))
                        g.FillRectangle(brush,14,line-1,Width-28,2);
                }
            }
            return frame;
        }
        public void Dispose()
        {
            type.Dispose();
            foreach(var strip in bars)strip?.Dispose();
            foreach(var symbol in symbols)symbol?.Dispose();
            foreach(var plate in plates)plate?.Dispose();
        }
    }
}
