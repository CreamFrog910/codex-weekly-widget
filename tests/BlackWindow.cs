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
        static readonly Point A = new Point(20,20), B = new Point(302,20);

        readonly EventWaitHandle exit = new EventWaitHandle(false, EventResetMode.AutoReset);
        readonly EventWaitHandle refresh = new EventWaitHandle(false, EventResetMode.AutoReset);
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 300 };
        readonly DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        readonly OldPane before = new OldPane();
        readonly Widget after;
        readonly string folder;
        DateTimeOffset closeAt = DateTimeOffset.MaxValue;
        bool saved;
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

        // Use only the previously verified local v1.0 renderer. There is no second
        // account query and no modification of the existing application.
        static Bitmap Previous(Quota reading, DateTimeOffset now)
        {
            const string expected="793D39A4916C1191B15BF72490667DE5930D484DD827404E4A4172C743787708";
            byte[] bytes=File.ReadAllBytes(@"..\CodexWeeklyWidget\CodexWeeklyWidget.exe");
            using(var hash=SHA256.Create())
                if(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","")!=expected)
                    throw new InvalidDataException("The v1.0 reference has changed.");
            var v1=Assembly.Load(bytes);
            var q=v1.GetType("CodexWeeklyWidget.Quota",true);
            var s=v1.GetType("CodexWeeklyWidget.Skin",true);
            object original=q.GetMethod("FromServer").Invoke(null,new object[] {
                100-reading.Remaining.Value,reading.Reset.Value.ToUnixTimeSeconds(),reading.Checked });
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
                if(!AlphaBlend(target,pos.X,pos.Y,W,H,dc,0,0,W,H,0x01FF0000))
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
            using(var proof=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format24bppRgb))
            {
                using(var g=Graphics.FromImage(proof))
                {
                    var dc=g.GetHdc();
                    try
                    {
                        if(!PatBlt(dc,0,0,proof.Width,proof.Height,0x42)) throw new InvalidOperationException("Black fill failed.");
                        CopyOnBlack(dc,original,A);
                        CopyOnBlack(dc,current,B);
                    }
                    finally { g.ReleaseHdc(dc); }
                }
                int changes=0, inner=0, bad=0;
                for(int y=0;y<H;y++) for(int x=0;x<W;x++)
                {
                    var v=proof.GetPixel(B.X+x,B.Y+y);
                    var u=proof.GetPixel(A.X+x,A.Y+y);
                    var p=current.GetPixel(x,y);
                    if(v!=u) {
                        changes++;
                        if(x>=10 && x<W-10 && y>=11 && y<H-11)inner++;
                    }
                    if(Math.Abs(v.R-(p.R*p.A+127)/255)>1 || Math.Abs(v.G-(p.G*p.A+127)/255)>1
                        || Math.Abs(v.B-(p.B*p.A+127)/255)>1) bad++;
                }
                Console.WriteLine("Changed edge pixels={0}, changed interior pixels={1}, black mismatch={2}",changes,inner,bad);
                if(changes==0 || inner!=0 || bad!=0) throw new InvalidDataException("Frame mismatch.");
                Save(proof,"Black-Compare.png");
                Save(current,"Live-258x94.png");
                using(var zoom=new Bitmap(proof.Width,200,PixelFormat.Format24bppRgb))
                {
                    foreach(var pos in new[]{A,B})
                        for(int y=0;y<24;y++)for(int x=0;x<32;x++)
                        {
                            Color pixel=proof.GetPixel(pos.X+x,pos.Y+y);
                            for(int j=0;j<8;j++) for(int i=0;i<8;i++)
                                zoom.SetPixel(pos.X+x*8+i,4+y*8+j,pixel);
                        }
                    Save(zoom,"Black-Corners-8x.png");
                }
            }
        }

        public BlackWindow(string dir)
        {
            folder=dir;
            Text="Weekly Widget - Black comparison";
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
            after.Location=PointToScreen(B);
            if(saved || after.Reading.Status!=State.Available) return;
            try
            {
                var reading=after.Reading;
                var now=DateTimeOffset.UtcNow;
                using(var prior=Previous(reading,now))
                {
                    Native.Present(before.Handle,PointToScreen(A),prior);
                    DwmFlush();
                    Export(prior,frame);
                }
                Console.WriteLine("Observed {0} {1}, reset={2}, now={3:O}",reading.Heading,reading.TimeText(now),
                    reading.Reset.Value.ToUnixTimeSeconds(),now);
                saved=true;
                closeAt=now.AddSeconds(25);
            }
            catch(Exception ex)
            {
                Console.WriteLine("Render check failed: "+ex.GetType().Name+" "+ex.Message);
                closeAt=DateTimeOffset.MinValue;
            }
        }

        void Check(object sender,EventArgs e)
        {
            if(saved && result!=0)
            {
                var left=new Rectangle(PointToScreen(A),new Size(W,H));
                var right=new Rectangle(PointToScreen(B),new Size(W,H));
                bool visible=IsWindowVisible(Handle) && IsWindowVisible(before.Handle) && IsWindowVisible(after.Handle);
                Console.WriteLine("Black backing={0}, legacy={1}, updated={2}, dpi={3}, visible={4}, caption={5}",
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
                Close();
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                timer.Dispose();
                before.Dispose(); after.Dispose();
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
