using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace CodexWeeklyWidget
{
    internal static class Visual
    {
        static readonly DateTimeOffset Now = new DateTimeOffset(2026,1,1,8,0,0,TimeSpan.Zero);
        static readonly string Dir=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","proof"));
        static int frames,labels,checks;
        static void Verify(bool ok,string reason)
        {
            checks++;
            if(!ok)throw new InvalidOperationException(reason);
        }

        static Prefs Layout(int count,bool en,Color bg)
        {
            var p=new Prefs{English=en,Background=bg};
            p.Bars=new List<BarSpec>{
                new BarSpec{Weekly=true},new BarSpec{Google=true},
                new BarSpec(),new BarSpec{Google=true,Weekly=true},
                new BarSpec{Google=true,Other=true},
                new BarSpec{Google=true,Other=true,Weekly=true},
                new BarSpec{Google=true,Model="Gemini Neon"},
                new BarSpec{Google=true,Model="gemini-4-carbon-high",Weekly=true},
                new BarSpec{Google=true,Other=true,Model="Claude Sonnet 5.5"},
                new BarSpec{Google=true,Model="Orchestrator (Carbon)"}
            }.GetRange(0,count);
            return p;
        }
        static Sample[] Values(int n)
        {
            var week=new Sample(64,Now,Now.AddDays(6).AddMinutes(143),"ok",3);
            var gemini=new Sample(92.4,Now,Now.AddMinutes(236));
            var cloudWeek=new Sample(46,Now,Now.AddDays(2));
            var other=new Sample(31,Now);
            return new List<Sample>{week,gemini,new Sample(86,Now,Now.AddHours(2)),cloudWeek,other,
                new Sample(0,Now),gemini,cloudWeek,other,gemini}.GetRange(0,n).ToArray();
        }
        static void Bounds(string t,Rectangle box,RectangleF ink)
        {
            labels++;
            Verify(((RectangleF)box).Contains(ink),"clipped "+t+" "+box+" "+ink);
            if(t.EndsWith("%"))Verify(box.Right==ink.Right,"percent alignment");
        }
        static void SizeAndBars(Bitmap b,Prefs p,bool mini,Sample[] values)
        {
            int count=p.Bars.Count,step=mini?16:50;
            Verify(b.Size==new Size(mini?120:258,(mini?26:62)+(count-1)*step),"size");
            Verify(b.GetPixel(0,0).A<60,"corner");
            for(int r=0;r<count;r++)
            {
                int y=r*step;
                Verify(PanelArt.RowAt(mini,count,y+step/2)==r,"row");
                if(r>0)
                {
                    int line=y+PanelArt.Edge(mini);
                    Verify(b.GetPixel(20,line).A==255 && b.GetPixel(20,line).ToArgb()!=p.Background.ToArgb(),"separator");
                    Verify(b.GetPixel(7,line).A==255,"continuous");
                }
                if(!mini)Verify(!PanelArt.FoldAt(r).IntersectsWith(PanelArt.GripAt(r)),"hit areas");
                var track=mini?Skin.CompactTrack:count==1?Skin.SoloTrack:Skin.FullTrack;
                track.Offset(0,y);
                var marker=Skin.Marker(track,values[r],p.Bars[r].Weekly,Now);
                if(values[r].Reset.HasValue)
                {
                    Verify(marker.Width==2 && track.Contains(marker),"marker bounds");
                    Verify(b.GetPixel(marker.X,marker.Y+track.Height/2).ToArgb()==Color.White.ToArgb(),"marker fill");
                }
                for(int x=track.Left;x<track.Right;x++)
                for(int h=0;h<track.Height/2;h++)
                    Verify(b.GetPixel(x,track.Top+h)==b.GetPixel(x,track.Bottom-1-h),"bar symmetry");
            }
        }
        static void Save(Bitmap b,string file)=>b.Save(Path.Combine(Dir,file+".png"),ImageFormat.Png);
        static void Matrix()
        {
            foreach(bool en in new[]{false,true})
            foreach(var bg in Prefs.Palette)
            using(var skin=PanelArt.Create(new Prefs{English=en,Background=bg}))
            {
                foreach(TextRole role in Enum.GetValues(typeof(TextRole)))
                foreach(bool google in new[]{false,true})
                {
                    double ratio=(Skin.Luminance(skin.Ink(role,google))+.05)/(Skin.Luminance(bg)+.05);
                    Verify(Math.Max(ratio,1/ratio)>=4.5,"contrast");
                }
                foreach(int n in new[]{1,2,5,10})
                foreach(int dpi in new[]{96,120,144,192})
                foreach(bool mini in new[]{false,true})
                {
                    var p=Layout(n,en,bg);
                    var samples=Values(n);
                    using(var b=PanelArt.Render(p,mini,false,-1,samples,Now,dpi,skin))
                    {
                        frames++;
                        SizeAndBars(b,p,mini,samples);
                        if(dpi==120 && (bg==Prefs.Palette[0] || n==10 && bg==Prefs.Palette[4]))
                            Save(b,(en?"en":"ko")+"-"+n+(mini?"-folded":"-expanded")+(bg==Prefs.Palette[0]?"":"-light"));
                    }
                    if(n==5 && dpi==120 && !mini && !en && bg==Prefs.Palette[0])
                    {
                        using(var b=PanelArt.Render(p,false,false,-1,samples,Now,dpi,skin,3))Save(b,"insertion");
                    }
                }
            }
        }
        static void Cases()
        {
            foreach(bool en in new[]{false,true})
            using(var skin=PanelArt.Create(new Prefs{English=en}))
            {
                var p=Layout(10,en,Prefs.Palette[0]);
                int idx=0;
                foreach(string model in GoogleUsage.Catalog)
                foreach(bool week in new[]{false,true})
                {
                    p.Bars[0]=new BarSpec{Google=true,Model=model,Other=GoogleUsage.ListedInOther(model),Weekly=week};
                    var samples=Values(10);
                    samples[0]=new Sample(new[]{0d,0.01,9.9,99.9,99.99,100}[idx++%6],Now,Now.AddMinutes(week?10079:299));
                    foreach(bool mini in new[]{false,true})
                    using(var b=PanelArt.Render(p,mini,false,-1,samples,Now,120,skin))SizeAndBars(b,p,mini,samples);
                }
                var states=Array.ConvertAll(new[]{"auth","changed","noClient","busy","unsupported","unmapped","timeout","expired","error","unavailable"},
                    s=>new Sample(null,Now,null,s));
                foreach(bool mini in new[]{false,true})
                using(var b=PanelArt.Render(p,mini,false,-1,states,Now,120,skin))
                    Save(b,(en?"en":"ko")+"-states"+(mini?"-folded":""));
            }
        }
        [STAThread]
        static int Main()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                Skin.InspectLabel=Bounds;
                Matrix(); Cases();
                Console.WriteLine("PASS Visual: {0} frames, {1} label bounds, {2} checks",frames,labels,checks);
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
            finally {Skin.InspectLabel=null;}
        }
    }
}
