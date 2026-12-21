using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CodexWeeklyWidget
{
    // Exercises the same window with the live data reader. No simulated values on screen.
    internal static class WindowTest
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Box { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box rect);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

        static bool CheckSwitch(Widget w, bool folded)
        {
            var last = w.Reading;
            w.Choose(Native.FoldId);
            Box r;
            if(!GetWindowRect(w.Handle,out r)) return false;
            var work = Screen.PrimaryScreen.WorkingArea;
            var size = folded ? new Size(120,32) : new Size(258,94);
            return IsWindowVisible(w.Handle) && w.Folded == folded && w.Reading == last &&
                !w.Busy && r.Right == work.Right-15 && r.Bottom == work.Bottom-14 &&
                r.Right-r.Left==size.Width && r.Bottom-r.Top==size.Height;
        }

        [STAThread]
        public static int Main()
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool watch = Environment.GetEnvironmentVariable("WIDGET_TEST_PERIOD") == "1";
            int stage = 0, frames = 0, oldFrames = 0;
            DateTimeOffset timeout = DateTimeOffset.UtcNow.AddSeconds(watch ? 202 : 55), checkedAt = DateTimeOffset.MinValue;
            string proof = Environment.GetEnvironmentVariable("WIDGET_TEST_FRAME");
            using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var refresh = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var w = new Widget(exit, refresh))
            using (var tick = new System.Windows.Forms.Timer { Interval = 200 })
            {
                w.FramePresented += bmp => {
                    ++frames;
                    if (w.Reading.Status == State.Available && !String.IsNullOrEmpty(proof))
                    {
                        using (var stream = new FileStream(proof, FileMode.CreateNew, FileAccess.Write))
                            bmp.Save(stream, ImageFormat.Png);
                        proof = null;
                    }
                };
                tick.Tick += (s,e) => {
                    if (DateTimeOffset.UtcNow > timeout)
                    {
                        Console.WriteLine("FAIL timeout");
                        w.Close();
                        return;
                    }
                    if (w.Busy || w.Reading.Status == State.Reading) return;
                    var reading = w.Reading;
                    if (reading.Status != State.Available)
                    {
                        Console.WriteLine("Live data unavailable: " + reading.Status);
                        w.Close();
                        return;
                    }
                    if (stage == 0)
                    {
                        Box r;
                        GetWindowRect(w.Handle, out r);
                        var work = Screen.PrimaryScreen.WorkingArea;
                        long style = GetWindowLongPtr(w.Handle, -20).ToInt64();
                        Console.WriteLine("visible={0} rect=({1},{2}) {3}x{4} workingArea={5} dpi={6} style={7:X} frames={8}",
                            IsWindowVisible(w.Handle), r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top,
                            work, GetDpiForWindow(w.Handle), style, frames);
                        Console.WriteLine("display={0} resetUnix={1} checked={2:O}", w.Text,
                            reading.Reset.Value.ToUnixTimeSeconds(), reading.Checked);
                        if (!IsWindowVisible(w.Handle) || r.Right-r.Left != 258 || r.Bottom-r.Top != 94 ||
                            r.Right+15!=work.Right || r.Bottom+14!=work.Bottom || frames<2 ||
                            (style & 0x08080088) != 0x08080088 || !w.Text.Contains(reading.Heading) ||
                            !w.Text.Contains(reading.ResetCountText))
                        { Console.WriteLine("FAIL actual bounds, transparency, topmost style or caption"); w.Close(); return; }
                        var home=w.Location;
                        w.Location = new Point(home.X - 25, home.Y - 20);
                        w.Choose(Native.HomeId);
                        if (w.Location != home) { Console.WriteLine("FAIL position"); w.Close(); return; }
                        for(int n=0;n<10;n++)
                            if (!CheckSwitch(w,true) || !CheckSwitch(w,false))
                            { Console.WriteLine("FAIL size or position drift"); w.Close(); return; }
                        if (!CheckSwitch(w,true)) { Console.WriteLine("FAIL fold"); w.Close(); return; }
                        Console.WriteLine("PASS 10 fold cycles, fixed anchor, no extra requests, folded={0}",w.Bounds);
                        // Keep the live test above the previous release until it completes.
                        if (watch) w.Top-=120;
                        checkedAt = reading.Checked;
                        w.Choose(Native.RefreshId);
                        stage = 1;
                        return;
                    }
                    if (stage == 1 && reading.Checked > checkedAt)
                    {
                        if (!w.Text.Contains(reading.ResetCountText) || !w.Folded || w.Size!=Skin.FoldSize)
                        { Console.WriteLine("FAIL stale reset count"); w.Close(); return; }
                        Console.WriteLine("PASS home, refresh at {0:O}, remaining={1}, resetUnix={2}",
                            reading.Checked, reading.Remaining, reading.Reset.Value.ToUnixTimeSeconds());
                        stage = 2;
                        checkedAt = reading.Checked;
                        oldFrames = frames;
                        if (!watch)
                        {
                            if(!CheckSwitch(w,false)) stage=-1;
                            w.Choose(Native.ExitId);
                        }
                        return;
                    }
                    if (stage == 2 && watch && reading.Checked > checkedAt)
                    {
                        var elapsed = (reading.Checked - checkedAt).TotalSeconds;
                        if (!w.Folded || elapsed < 119 || elapsed > 146 ||
                            !w.Text.Contains(reading.TimeText(DateTimeOffset.UtcNow)))
                        {
                            Console.WriteLine("FAIL time or automatic refresh");
                            stage = -1;
                        }
                        else
                        {
                            Console.WriteLine("PASS periodic refresh in {0:F1}s, redraws {1}, {2}, at {3:O}",
                                elapsed, frames - oldFrames, w.Text, reading.Checked);
                            if(!CheckSwitch(w,false)) stage=-1;
                        }
                        w.Choose(Native.ExitId);
                    }
                };
                tick.Start();
                Application.Run(w);
                tick.Stop();
                if (stage == 2 && w.IsDisposed)
                {
                    Console.WriteLine("PASS exit and dispose");
                    return 0;
                }
                return 1;
            }
        }
    }
}
