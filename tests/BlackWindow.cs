using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace CodexWeeklyWidget
{
    // A transient, local comparison window. Only its own rendering buffers are saved.
    // Both panes use the same live reading, black backdrop and premultiplied transfer.
    internal sealed class BlackWindow : Form
    {
        const int W = Skin.Width, H = Skin.Height;
        static readonly Point A = new Point(20,20), B = new Point(302,20), Fold = new Point(371,51);

        readonly EventWaitHandle exit = new EventWaitHandle(false, EventResetMode.AutoReset);
        readonly EventWaitHandle refresh = new EventWaitHandle(false, EventResetMode.AutoReset);
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 300 };
        readonly DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(78);
        readonly bool interactive = Environment.GetEnvironmentVariable("WIDGET_FOLD_INPUT") == "1";
        readonly OldPane before = new OldPane();
        readonly Widget after;
        readonly string folder;
        DateTimeOffset closeAt = DateTimeOffset.MaxValue;
        bool saved, ready, reopened;
        Bitmap expanded;
        int result = 1;

        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr handle);

        sealed class OldPane : Form
        {
            public OldPane()
            {
                AutoScaleMode=AutoScaleMode.None;
                FormBorderStyle=FormBorderStyle.None;
                ShowInTaskbar=false;
                StartPosition=FormStartPosition.Manual;
                TopMost=true;
                Size=new Size(W,H);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { var cp=base.CreateParams; cp.ExStyle |= 0x08080080; return cp; }
            }
        }

        // Use only the previously verified local v1.3 renderer. There is no second
        // account query and no modification of the existing application.
        static Bitmap Previous(Quota reading, DateTimeOffset now)
        {
            const string expected="4CE675BDF185D28705460D563E015FEA6F9A0C30DEC8827A258134FCB46833A5";
            byte[] bytes=File.ReadAllBytes(@"..\CodexWeeklyWidget-Resets\CodexWeeklyWidget.Resets.exe");
            using(var hash=SHA256.Create())
                if(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","")!=expected)
                    throw new InvalidDataException("The v1.3 reference has changed.");
            var v1=Assembly.Load(bytes);
            var q=v1.GetType("CodexWeeklyWidget.Quota",true);
            var s=v1.GetType("CodexWeeklyWidget.Skin",true);
            object original=q.GetMethod("FromServer").Invoke(null,new object[] {
                100-reading.Remaining.Value,reading.Reset.Value.ToUnixTimeSeconds(),reading.Checked,reading.AvailableResets });
            using(var skin=(IDisposable)Activator.CreateInstance(s))
                return (Bitmap)s.GetMethod("Render").Invoke(skin,new object[]{original,now});
        }

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr bitmap);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr dc,int x,int y,int w,int h,uint op);
        [DllImport("msimg32.dll")]
        static extern bool AlphaBlend(IntPtr dest,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,uint blend);

        // The same HBITMAP and AC_SRC_ALPHA settings as UpdateLayeredWindow.
        // Draw onto a solid black Windows device context without reading the desktop.
        static void CopyOnBlack(IntPtr target, Bitmap image, Point pos)
        {
            var dc=CreateCompatibleDC(target);
            var h=Native.CreateLayerBitmap(image);
            var old=SelectObject(dc,h);
            try
            {
                if(!AlphaBlend(target,pos.X,pos.Y,image.Width,image.Height,dc,0,0,image.Width,image.Height,0x01FF0000))
                    throw new InvalidOperationException("Windows AlphaBlend failed.");
            }
            finally { SelectObject(dc,old); DeleteObject(h); DeleteDC(dc); }
        }

        void Save(Bitmap bmp,string name)
        {
            using(var file=new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write))
                bmp.Save(file,ImageFormat.Png);
        }

        void Export(Bitmap original,Bitmap current)
        {
            if(current.Size!=Skin.FoldSize)throw new InvalidDataException("Fold size");
            using(var proof=new Bitmap(B.X+Skin.FoldSize.Width+20,ClientSize.Height,PixelFormat.Format24bppRgb))
            {
                using(var g=Graphics.FromImage(proof))
                {
                    var dc=g.GetHdc();
                    try
                    {
                        if(!PatBlt(dc,0,0,proof.Width,proof.Height,0x42)) throw new InvalidOperationException("Black fill failed.");
                        CopyOnBlack(dc,original,A);
                        CopyOnBlack(dc,current,new Point(B.X,Fold.Y));
                    }
                    finally { g.ReleaseHdc(dc); }
                }
                int bad=0;
                for(int y=0;y<current.Height;y++) for(int x=0;x<current.Width;x++)
                {
                    var v=proof.GetPixel(B.X+x,Fold.Y+y);
                    var p=current.GetPixel(x,y);
                    if(Math.Abs(v.R-(p.R*p.A+127)/255)>1 || Math.Abs(v.G-(p.G*p.A+127)/255)>1
                        || Math.Abs(v.B-(p.B*p.A+127)/255)>1) bad++;
                }
                Console.WriteLine("Compact black mismatch={0}",bad);
                if(bad!=0) throw new InvalidDataException("Frame mismatch.");
                Save(proof,"Fold-Compare.png");
                Save(original,"Expanded-258x94.png");
                Save(current,"Folded-120x32.png");

            }
        }

        public BlackWindow(string dir)
        {
            folder=dir;
            Text="Weekly Widget - Fold preview";
            BackColor=Color.Black;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=true;
            TopMost=true;
            var area=Screen.PrimaryScreen.WorkingArea;
            Bounds=new Rectangle(area.Right-620,area.Bottom-310,580,134);
            after=new Widget(exit,refresh);
            after.FramePresented+=Presented;
            timer.Tick+=Check;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            before.Location=PointToScreen(A);
            before.Show(this);
            after.Location=PointToScreen(B);
            after.Show(this);
            timer.Start();
        }

        void Presented(Bitmap frame)
        {
            after.Location=PointToScreen(after.Folded ? Fold : B);
            if(after.Reading.Status!=State.Available) return;
            try
            {
                var reading=after.Reading;
                var now=DateTimeOffset.UtcNow;
                if (!ready && !after.Folded)
                {
                    using(var prior=Previous(reading,now))
                    {
                        int changes=0;
                        for(int y=0;y<H;++y)for(int x=0;x<W;++x)
                            if(prior.GetPixel(x,y)!=frame.GetPixel(x,y))changes++;
                        Console.WriteLine("Unfolded v1.3 vs v1.4, changed pixels={0}",changes);
                        if(changes!=0)throw new InvalidDataException("Expanded view differs");
                        Native.Present(before.Handle,PointToScreen(A),prior);
                        expanded=(Bitmap)frame.Clone();
                    }
                    ready=true;
                }
                else if(ready && !saved && after.Folded)
                {
                    DwmFlush();
                    Export(expanded,frame);
                    Console.WriteLine("Folded at {0:O}, reading {1} {2}, {3}",now,reading.Heading,
                        reading.TimeText(now),reading.ResetCountText);
                    saved=true;
                    if(!interactive)closeAt=now.AddSeconds(9);
                }
                else if(saved && !reopened && !after.Folded)
                {
                    reopened=true;
                    Console.WriteLine("Expanded by click, size={0}, visible={1}",after.Size,after.Visible);
                    closeAt=now.AddSeconds(3);
                }
            }
            catch(Exception ex)
            {
                Console.WriteLine("Render check failed: "+ex.GetType().Name+" "+ex.Message);
                closeAt=DateTimeOffset.MinValue;
                result=1;
            }
        }

        void Check(object sender,EventArgs e)
        {
            if (ready && !interactive && !saved && closeAt==DateTimeOffset.MaxValue) after.Choose(Native.FoldId);
            if(saved && result!=0)
            {
                var left=new Rectangle(PointToScreen(A),new Size(W,H));
                var right=new Rectangle(PointToScreen(Fold),Skin.FoldSize);
                bool visible=IsWindowVisible(Handle) && IsWindowVisible(before.Handle) && IsWindowVisible(after.Handle);
                Console.WriteLine("Black backing={0}, expanded={1}, folded={2}, dpi={3}, visible={4}, caption={5}",
                    Bounds,before.Bounds,after.Bounds,GetDpiForWindow(after.Handle),visible,after.Text);
                if(!visible || before.Bounds!=left || after.Bounds!=right || BackColor!=Color.Black)
                {
                    Console.WriteLine("Unexpected test window layout.");
                    Close(); return;
                }
                result=0;
            }
            if(DateTimeOffset.UtcNow>=closeAt || DateTimeOffset.UtcNow>=deadline ||
                (!after.Busy && after.Reading.Status!=State.Reading && after.Reading.Status!=State.Available))
            {
                if(interactive && !reopened) result=1;
                Close();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                timer.Dispose();
                before.Dispose(); after.Dispose(); expanded?.Dispose();
                exit.Dispose(); refresh.Dispose();
            }
            base.Dispose(disposing);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            if(args.Length!=1 || !Directory.Exists(args[0]))return 2;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var window=new BlackWindow(args[0]))
            {
                Application.Run(window);
                return window.result;
            }
        }
    }
}
