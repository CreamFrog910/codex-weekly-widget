using System;
using System.Drawing;
using System.Globalization;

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
                    using (var pic = skin.Render(Quota.FromServer(100-n,Deadline,Now),Now))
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

        [STAThread]
        public static int Main()
        {
            try
            {
                Offline();
                Paint();
                Console.WriteLine("PASS {0} checks (offline protocol, countdown, limits, errors and graphics)", count);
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
