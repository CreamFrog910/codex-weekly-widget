using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexWeeklyWidget
{
    internal sealed class Widget : Form
    {
        readonly Skin skin = new Skin();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly CancellationTokenSource stopping = new CancellationTokenSource();
        readonly EventWaitHandle exit, refresh;
        Task<Quota> pending;
        Quota data = Quota.Empty(State.Reading, DateTimeOffset.UtcNow);
        DateTimeOffset next = DateTimeOffset.MinValue;
        DateTimeOffset lastTick = DateTimeOffset.UtcNow;
        string drawn;
        Rectangle drawnMarker;
        bool dragging, atHome = true, updatingLayout, showingMenu;
        Point grip;

        internal Quota Reading { get { return data; } }
        internal bool Busy { get { return pending != null; } }
        internal event Action<Bitmap> FramePresented;

        internal Widget(EventWaitHandle exit, EventWaitHandle refresh)
        {
            this.exit = exit;
            this.refresh = refresh;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            MaximizeBox = MinimizeBox = ControlBox = false;
            Bounds = new Rectangle(HomeLocation(), new Size(Skin.Width, Skin.Height));
            AccessibleRole = AccessibleRole.Indicator;
            timer.Tick += Tick;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000; // layered, tool window, no activation
                return cp;
            }
        }

        internal static Point HomeLocation()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            return Bound(new Point(area.Right - Skin.Width - 15, area.Bottom - Skin.Height - 14), area);
        }

        internal static Point Bound(Point p, Rectangle area)
        {
            return new Point(Math.Max(area.Left, Math.Min(p.X, area.Right - Skin.Width)),
                Math.Max(area.Top, Math.Min(p.Y, area.Bottom - Skin.Height)));
        }

        void Reposition()
        {
            if (updatingLayout || IsDisposed || Disposing) return;
            updatingLayout = true;
            try
            {
                var pt = atHome ? HomeLocation() : Bound(Location, Screen.FromRectangle(Bounds).WorkingArea);
                Bounds = new Rectangle(pt, new Size(Skin.Width, Skin.Height));
                Draw(DateTimeOffset.UtcNow, true);
            }
            finally { updatingLayout = false; }
        }

        protected override void WndProc(ref Message msg)
        {
            const int WM_DPICHANGED = 0x02E0, WM_DISPLAYCHANGE = 0x007E,
                WM_SETTINGCHANGE = 0x001A, WM_POWERBROADCAST = 0x0218;
            int id = msg.Msg;
            base.WndProc(ref msg);
            if (!IsHandleCreated || Disposing || IsDisposed || !Visible) return;
            if (id == WM_DISPLAYCHANGE || id == WM_DPICHANGED || id == WM_SETTINGCHANGE)
                BeginInvoke(new Action(Reposition));
            if (id == WM_POWERBROADCAST && (msg.WParam.ToInt64() == 18 || msg.WParam.ToInt64() == 7))
                BeginInvoke(new Action(() => Wake(DateTimeOffset.UtcNow)));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Reposition();
            timer.Start();
            Request();
        }

        void Wake(DateTimeOffset now)
        {
            if (stopping.IsCancellationRequested) return;
            data = Quota.Empty(State.Reading, now);
            Draw(now);
            Request();
        }

        internal void Request()
        {
            if (Busy || stopping.IsCancellationRequested) return;
            var token = stopping.Token;
            pending = Task.Run(() => Reader.Read(token));
        }

        void Tick(object sender, EventArgs e)
        {
            if (exit.WaitOne(0)) { Close(); return; }
            DateTimeOffset now = DateTimeOffset.UtcNow;
            bool resumed = (now - lastTick).Duration() > TimeSpan.FromMinutes(2);
            lastTick = now;
            if (pending != null && pending.IsCompleted)
            {
                data = pending.Status == TaskStatus.RanToCompletion ?
                    pending.Result : Quota.Empty(State.Unavailable, now);
                pending = null;
                // Poll less often on a valid window. Retry briefly if the backend is rolling over.
                next = now.AddSeconds(data.Status == State.Available ? 120 :
                    data.Status == State.ResetDue ? 15 : 60);
            }
            var current = data.Current(now);
            if (current != data)
            {
                data = current;
                next = now;
            }
            if (resumed) Wake(now);
            if (refresh.WaitOne(0) || now >= next) Request();
            Draw(now);
        }

        void Draw(DateTimeOffset now, bool force = false)
        {
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            var display = data.Current(now);
            var description = display.Heading + " · " + display.TimeText(now);
            if (display.Remaining.HasValue) description += " · " + display.ResetCountText;
            var marker = Skin.TimeMarker(display, now);
            if (!force && description == drawn && marker == drawnMarker) return;
            using (var frame = skin.Render(display, now))
            {
                Native.Present(Handle, Location, frame);
                FramePresented?.Invoke(frame);
            }
            drawn = description;
            drawnMarker = marker;
            Text = "Codex Weekly Widget — " + description;
            AccessibleName = "Codex 주간 한도 " + description;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            grip = e.Location;
            dragging = Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging || !Capture) return;
            var mouse = Cursor.Position;
            var destination = Bound(new Point(mouse.X - grip.X, mouse.Y - grip.Y),
                Screen.FromPoint(mouse).WorkingArea);
            if (destination != Location)
            {
                atHome = false;
                Location = destination;
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) dragging = false;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) { dragging = Capture = false; }
            if (e.Button != MouseButtons.Right || showingMenu) return;
            showingMenu = true;
            try
            {
                uint command = Native.Popup(Handle, Cursor.Position, data.Current(DateTimeOffset.UtcNow), Busy);
                if (!IsDisposed) Choose(command);
            }
            finally { showingMenu = false; }
        }

        internal void Choose(uint command)
        {
            switch (command)
            {
                case Native.RefreshId: Request(); break;
                case Native.HomeId: atHome = true; Reposition(); break;
                case Native.ExitId: Close(); break;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                timer.Dispose();
                stopping.Cancel();
                if (pending != null) pending.Wait(1800);
                stopping.Dispose();
                skin.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
