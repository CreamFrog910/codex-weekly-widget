using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace CodexWeeklyWidget
{
    // Offline tests exercise the parser and compositor only. No desktop window or live query.
    internal static class Tests
    {
        static int count;
        static readonly DateTimeOffset Now = new DateTimeOffset(2025, 2, 3, 1, 2, 3, TimeSpan.Zero);
        static readonly long Deadline = Now.AddDays(6).AddHours(15).AddMinutes(44).ToUnixTimeSeconds();

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("FAIL: " + label);
            ++count;
        }

        static string Window(string used = "21", int minutes = 10080, string reset = null)
        {
            return "{\"usedPercent\":" + used + ",\"windowDurationMins\":" + minutes.ToString(CultureInfo.InvariantCulture)
                + ",\"resetsAt\":" + (reset ?? Deadline.ToString(CultureInfo.InvariantCulture)) + "}";
        }

        static Quota Payload(string fields)
        {
            return Protocol.Parse(Protocol.Decode("{\"id\":2,\"result\":{" + fields + "}}"), Now);
        }

        static Quota Legacy(string primary, string secondary = "null", string id = "\"codex\"")
        {
            return Payload("\"rateLimits\":{\"limitId\":" + id + ",\"primary\":" + primary +
                ",\"secondary\":" + secondary + "}");
        }

        static void Offline()
        {
            var weekly = Window();
            var fast = Window("97", 300);
            var normal = Legacy(weekly,fast);
            Check(normal.Status == State.Available && normal.Remaining == 79, "primary weekly");
            Check(Legacy(fast,weekly).Remaining == 79, "secondary weekly");
            Check(Legacy("null",weekly).Remaining == 79, "secondary only");
            Check(Legacy(weekly,"null","null").Remaining == 79, "legacy without id");
            Check(Legacy(fast).Status == State.NoWeeklyLimit, "nonweekly only");
            Check(Legacy(weekly,"null","\"another\"").Remaining == null, "unrelated bucket");
            Check(Payload("\"rateLimits\":{\"primary\":" + weekly + "},\"rateLimitsByLimitId\":{\"codex\":{\"primary\":"
                + fast + ",\"secondary\":" + Window("61") + "}}").Remaining == 39, "multi-bucket preferred");
            Check(Payload("\"rateLimits\":{\"primary\":" + weekly + "},\"rateLimitsByLimitId\":{\"other\":{\"primary\":"
                + weekly + "}}").Remaining == null, "do not fall back across buckets");
            Check(Payload("\"rateLimits\":{\"primary\":" + weekly + "},\"rateLimitsByLimitId\":null").Remaining == 79,
                "legacy when map omitted");
            Check(Payload("\"rateLimitsByLimitId\":[]").Status == State.BadResponse, "invalid map type");
            Check(Payload("\"rateLimitsByLimitId\":{\"codex\":{\"limitId\":\"other\",\"primary\":" + weekly +
                "}}").Remaining == null, "inconsistent key");
            Check(Payload("").Remaining == null, "missing result data");
            Check(Legacy(weekly,Window("45")).Remaining == null, "conflicting weekly windows");
            Check(Legacy(weekly,weekly).Remaining == 79, "duplicate same week");
            Check(Legacy(Window("0")).Remaining == 100, "actual zero usage");
            Check(Legacy(Window("100")).Remaining == 0, "actual exhaustion");
            Check(Legacy(Window("102")).Remaining == 0, "above full usage");
            Check(Legacy(Window("-2")).Remaining == 100, "clamp negative");
            Check(Legacy(Window("null")).Remaining == null, "missing percent is not zero");
            Check(Legacy(Window("true")).Remaining == null, "boolean is not usage");
            Check(Legacy(Window("\"60\"")).Remaining == null, "string is not usage");
            Check(Legacy(Window("20.5")).Remaining == null, "unexpected precision");
            Check(Legacy(Window("12345678912345")).Remaining == null, "invalid integer size");
            Check(Legacy("{\"windowDurationMins\":10080}").Remaining == null, "missing percent");
            Check(Legacy("{\"usedPercent\":20}").Remaining == null, "missing window");
            Check(Legacy(Window(reset:"null")).Status == State.NoReset, "unknown reset time");
            Check(Legacy(Window(reset:"null")).Remaining == 79, "real percent still available");
            Check(Legacy(Window(reset:"\"bad\"")).Remaining == null, "bad timestamp type");
            Check(Legacy(Window(reset:"9223372036854775807")).Remaining == null, "timestamp overflow");
            Check(Legacy(Window(reset:"0")).Status == State.ResetDue, "outdated reset");
            Check(Legacy(Window(reset:Now.AddDays(9).ToUnixTimeSeconds().ToString())).Remaining == null,
                "impossible weekly reset");
            Check(Protocol.Parse(Protocol.Decode("{\"error\":{\"message\":\"HTTP 401 unauthorized\"}}"), Now).Status
                == State.SignIn, "login classification");
            Check(Protocol.Parse(Protocol.Decode("{\"error\":{\"message\":\"offline\"}}"), Now).Status
                == State.Unavailable, "offline classification");
            Check(Protocol.Parse(Protocol.Decode("not a packet"),Now).Remaining == null, "malformed JSON");
            Check(Protocol.Decode(new string('x',1024*1024+1)) == null, "oversize JSON rejected");
            Check(normal.TimeText(Now) == "6일 15시간 44분", "day display");
            Check(normal.TimeText(Now.AddSeconds(61)) == "6일 15시간 42분", "minute update");
            Check(normal.Current(Now.AddMinutes(5)).Remaining == null, "stale reading removed");
            Check(Quota.FromServer(0,Now.AddMinutes(80).ToUnixTimeSeconds(),Now).TimeText(Now) == "1시간 20분",
                "hour display");
            Check(Quota.FromServer(0,Now.AddMinutes(18).ToUnixTimeSeconds(),Now).TimeText(Now) == "18분",
                "minute display");
            var nearly = Quota.FromServer(95,Now.AddSeconds(59).ToUnixTimeSeconds(),Now);
            Check(nearly.TimeText(Now) == "1분 미만", "last minute");
            Check(nearly.Current(Now.AddSeconds(59)).Status == State.ResetDue &&
                nearly.Current(Now.AddSeconds(59)).Remaining == null, "no assumed reset");
            Check(normal.Reset.Value.ToOffset(TimeSpan.FromHours(9)).ToUnixTimeSeconds() == Deadline,
                "timezone conversion");
            var area = new Rectangle(-2560,0,2560,1040);
            Check(Widget.Bound(new Point(-9999,-9999),area) == new Point(-2560,0), "left monitor clamp");
            Check(Widget.Bound(new Point(9999,9999),area) == new Point(-258,946), "taskbar clamp");
        }

        static void Paint()
        {
            using (var skin = new Skin())
            using (var blank = skin.Render(Quota.Empty(State.Reading,Now),Now))
            {
                Check(blank.Size == new Size(258,94), "physical size");
                Check(blank.GetPixel(0,0).A == 0 && blank.GetPixel(129,90).A > 0, "shadow and transparency");
                Check(blank.GetPixel(120,50).ToArgb() == Color.FromArgb(64,75,102).ToArgb(), "track color");
                Check(blank.GetPixel(160,39).ToArgb() == Color.FromArgb(15,21,38).ToArgb(), "background color");
                int previous = -1;
                for (int n = 0; n <= 100; ++n)
                {
                    // Use a missing reset time here to check the underlying fill only.
                    using (var pic = skin.Render(Quota.FromServer(100-n,null,Now),Now))
                    {
                        int fill = 0, ink = 0;
                        for (int x=14; x<244; x++) if (pic.GetPixel(x,50).G > 150) ++fill;
                        for (int x=166; x<216; x++)
                        for (int y=19; y<36; y++) if (pic.GetPixel(x,y).G > 130) ++ink;
                        Check(Math.Abs(fill - 2.3*n) <= 1.05 && fill > previous, "bar length " + n);
                        Check(ink > 35, "percent glyphs " + n);
                        previous = fill;
                    }
                }
                foreach (State state in Enum.GetValues(typeof(State)))
                {
                    if (state == State.Available || state == State.NoReset) continue;
                    var q = Quota.Empty(state,Now);
                    using (var b = skin.Render(q, Now))
                    {
                        Check(q.Remaining == null && !q.Heading.Contains("%") && q.Message.Length > 0,
                            "explicit status " + state);
                        bool neutral = true;
                        for (int x=12; x<=245; x++)
                        for (int y=44; y<57; y++) neutral &= b.GetPixel(x,y) == blank.GetPixel(x,y);
                        Check(neutral, "neutral status bar " + state);
                    }
                }
                for (int n=0; n<60; n++)
                {
                    var when = Now.AddDays(n%7).AddHours(n%24).AddMinutes(n).AddSeconds(9);
                    using (var bmp = skin.Render(Quota.FromServer(50,when.ToUnixTimeSeconds(),Now),Now))
                    {
                        int ink = 0;
                        for (int y=63; y<=75; y++)
                        for (int x=142; x<=241; x++) if (bmp.GetPixel(x,y).G > 130) ++ink;
                        Check(ink > 35, "timer " + n);
                    }
                }
            }
        }

        static void CheckResetCount()
        {
            string basic = "\"rateLimitsByLimitId\":{\"codex\":{\"primary\":" + Window() + "}}";
            Quota ReadCount(string json) => Payload(basic + ",\"rateLimitResetCredits\":" + json);
            Check(Payload(basic).AvailableResets == null, "missing credits stay unknown");
            Check(ReadCount("null").AvailableResets == null, "unavailable credits stay unknown");
            Check(ReadCount("{\"availableCount\":0,\"credits\":[]}").AvailableResets == 0, "actual zero");
            Check(ReadCount("{\"availableCount\":1,\"credits\":null}").AvailableResets == 1, "count only");
            Check(ReadCount("{\"availableCount\":2,\"credits\":[{}]}").AvailableResets == 2, "count wins over capped list");
            Check(ReadCount("{\"credits\":[{},{}]}").AvailableResets == null, "do not count list items");
            Check(ReadCount("{\"availableCount\":0}").ResetCountText.Contains("0회"), "menu zero");
            Check(ReadCount("null").ResetCountText.Contains("확인 불가"), "menu unknown");
            foreach(string invalid in new[] { "null","true","-1","\"2\"","0.5","[]","{}" })
            {
                var data = ReadCount("{\"availableCount\":" + invalid + "}");
                Check(!data.AvailableResets.HasValue && data.Remaining==79 && data.Reset.HasValue,
                    "invalid count does not affect weekly value " + invalid);
            }
            var legacy = Payload("\"rateLimits\":{\"primary\":" + Window(reset:"null") +
                "},\"rateLimitResetCredits\":{\"availableCount\":1}");
            Check(legacy.Status==State.NoReset && legacy.AvailableResets==1, "reset count independent of deadline");
            Check(legacy.Current(Now.AddMinutes(5)).AvailableResets==null, "discard stale count");
            Check(Payload("\"rateLimits\":{\"primary\":" + Window(minutes:300) +
                "},\"rateLimitResetCredits\":{\"availableCount\":1}").AvailableResets==null, "no badge on error state");
            Check(Quota.FromServer(18,Now.AddSeconds(10).ToUnixTimeSeconds(),Now,1)
                .Current(Now.AddSeconds(11)).AvailableResets==null, "expired window clears count");
            using (var skin = new Skin())
            using (var missing = skin.Render(Quota.FromServer(46,Deadline,Now),Now))
            {
                var seen = new System.Collections.Generic.HashSet<string>();
                for (int i=-1; i<=100; ++i)
                {
                    long? number = i<0 ? (long?)null : i;
                    var q=Quota.FromServer(46,Deadline,Now,number);
                    using (var frame=skin.Render(q,Now))
                    {
                        var tile=new System.Text.StringBuilder();
                        int white=0, ink=0, outside=0;
                        for (int y=0; y<94; ++y)
                        for (int x=0; x<258; ++x)
                        {
                            var c=frame.GetPixel(x,y);
                            if(x>=91 && x<102 && y>=64 && y<75)
                            {
                                tile.Append(c.ToArgb().ToString("X8"));
                                if(c.R>245 && c.G>245 && c.B>245)white++;
                                if(c.R<130 && c.G<130 && Math.Abs(x-96)<=2 && Math.Abs(y-69)<=3)ink++;
                            }
                            else if(c!=missing.GetPixel(x,y))outside++;
                        }
                        Check(outside==0 && white>=35 && ink>0, "badge bounded and legible " + number);
                        Check(seen.Add(tile.ToString()), "badge unique " + number);
                        if(number.HasValue)Check(q.ResetCountText.Contains(number+"회"),"exact menu count "+number);
                    }
                }
            }
        }

        static void CheckTimeMarker()
        {
            var day = 24 * 60 * 60;
            long origin = Now.ToUnixTimeSeconds();
            Quota at(int seconds, int used=46) => Quota.FromServer(used,origin+seconds,Now);
            Check(Skin.TimeMarker(at(7*day),Now) == new Rectangle(242,45,2,10), "week begins on right");
            Check(Skin.TimeMarker(at(7*day/2),Now) == new Rectangle(128,45,2,10), "half week at center");
            Check(Skin.TimeMarker(at(1),Now) == new Rectangle(14,45,2,10), "last second on left");
            Check(Skin.TimeMarker(at(1),Now.AddSeconds(1)).IsEmpty, "reset hides marker");
            Check(Skin.TimeMarker(at(3*day),Now.AddMinutes(5)).IsEmpty, "stale reading hides marker");
            Check(Skin.TimeMarker(Quota.FromServer(10,null,Now),Now).IsEmpty, "missing reset hides marker");
            Check(Skin.TimeMarker(at(7*day+120),Now).Right==244, "small time skew stays inside");
            Check(Skin.TimeMarker(at(6*day,0),Now)==Skin.TimeMarker(at(6*day,100),Now),
                "time scale independent of usage");
            var crossing=at(7*day/2+1315);
            Check(Skin.TimeMarker(crossing,Now.AddSeconds(1)).X < Skin.TimeMarker(crossing,Now).X,
                "local clock moves the marker without a new reading");
            int previous=244;
            for (int minutes=10080; minutes>0; minutes--)
            {
                var marker=Skin.TimeMarker(at(minutes*60),Now);
                int ideal=14+(int)Math.Round(230.0*minutes/10080,MidpointRounding.AwayFromZero);
                if (marker.X > previous || marker.X<14 || marker.Right>244 ||
                    Math.Abs(marker.X+1-ideal)>1) throw new InvalidOperationException("bad marker position "+minutes);
                previous=marker.X;
            }
            Check(previous==14, "every minute of week maps monotonically");
            using (var skin = new Skin())
            {
                foreach(int used in new[]{0,46,100})
                foreach(int seconds in new[]{1,60,day,7*day/2,6*day,7*day})
                {
                    var q=at(seconds,used);
                    var marker=Skin.TimeMarker(q,Now);
                    using(var current=skin.Render(q,Now))
                    using(var baseline=skin.Render(Quota.FromServer(used,null,Now),Now))
                    {
                        int countWhite=0,unexpected=0,changed=0;
                        for(int x=10;x<248;x++) for(int y=41;y<59;y++)
                        {
                            var p=current.GetPixel(x,y);
                            if (p.ToArgb()==Color.White.ToArgb())countWhite++;
                            if (p!=baseline.GetPixel(x,y)) changed++;
                            if(!marker.Contains(x,y) && p!=baseline.GetPixel(x,y))unexpected++;
                        }
                        Check(unexpected==0 && countWhite>=2, "one white marker within bar");
                        if (marker.Left>19 && marker.Right<239)
                            Check(changed==20 && countWhite==16, "ten rows, two soft edge pixels per column");
                        else
                            Check(changed<20 && current.GetPixel(marker.X,45)==baseline.GetPixel(marker.X,45),
                                "marker clipped at rounded end");
                    }
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapHeader
        {
            public int Type, Width, Height, Pitch;
            public ushort Planes, Depth;
            public IntPtr Bits;
        }
        [DllImport("gdi32.dll",EntryPoint="GetObjectW")]
        static extern int GetHeader(IntPtr bitmap,int size,out BitmapHeader header);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

        // Inspect the actual native buffer handed to the Windows compositor.
        // Preserve all premultiplied channels including alpha-zero pixels.
        static int[] Transfer(Bitmap image)
        {
            var handle=Native.CreateLayerBitmap(image);
            try
            {
                BitmapHeader h;
                Check(GetHeader(handle,Marshal.SizeOf(typeof(BitmapHeader)),out h)>0 &&
                    h.Bits!=IntPtr.Zero && h.Depth==32 && h.Width==258 && h.Height==94 &&
                    h.Pitch==h.Width*4, "32-bit layer bitmap");
                var pixels=new int[h.Width*h.Height];
                for(int y=0;y<h.Height;++y)
                    Marshal.Copy(IntPtr.Add(h.Bits,h.Pitch*(h.Height-1-y)),pixels,y*h.Width,h.Width);
                var source=new int[pixels.Length];
                var bits=image.LockBits(new Rectangle(0,0,h.Width,h.Height),ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppPArgb);
                try
                {
                    for(int y=0;y<h.Height;++y)
                        Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),source,y*h.Width,h.Width);
                }
                finally { image.UnlockBits(bits); }
                int bad=0,wrong=0,clear=0;
                for(int i=0;i<pixels.Length;++i)
                {
                    Color c=Color.FromArgb(pixels[i]);
                    if(c.R>c.A || c.G>c.A || c.B>c.A)bad++;
                    if(pixels[i]!=source[i])wrong++;
                    if(pixels[i]==0)clear++;
                }
                Check(bad==0 && clear>1500, "premultiplied color and transparent margins");
                Check(wrong==0, "source and Windows bitmap agree byte-for-byte");
                return pixels;
            }
            finally { DeleteObject(handle); }
        }

        static void CheckRim()
        {
            using(var skin=new Skin())
            using(var valid=skin.Render(Quota.FromServer(64,Deadline,Now),Now))
            using(var missing=skin.Render(Quota.Empty(State.Unavailable,Now),Now))
            {
                var a=Transfer(valid);
                var b=Transfer(missing);
                int index(int x,int y) => y*258+x;
                int rgb(int x,int y) => a[index(x,y)] & 0x00FFFFFF;
                int peak=0,spread=0,rimChanges=0;
                for(int y=0;y<94;++y)
                for(int x=0;x<258;++x)
                {
                    if(x>=10 && x<248 && y>=11 && y<83) continue;
                    int i=index(x,y);
                    if(a[i]!=b[i])rimChanges++;
                    int g=(rgb(x,y)>>8) & 255;
                    peak=Math.Max(peak,g);
                    spread=Math.Max(spread,Math.Abs(g-((rgb(257-x,93-y)>>8) & 255)));
                }
                Check(rimChanges==0, "same edge for normal and error states");
                Check(peak<=63 && peak>=55, "no bright corner spikes on black");
                Check(spread<=1, "symmetrical rounded border");
                Check(rgb(100,6)==rgb(100,87) && rgb(100,6)==rgb(5,40) &&
                    rgb(100,6)==rgb(252,40), "same color on four sides");
                Check(rgb(100,5)!=0 && rgb(100,7)>rgb(100,8), "outer and inner coverage");
            }
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                Offline();
                Paint();
                CheckRim();
                CheckTimeMarker();
                CheckResetCount();
                Console.WriteLine("PASS {0} checks (protocol, countdown, limits, errors, graphics and native alpha)", count);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
