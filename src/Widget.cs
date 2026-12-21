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
        string drawn, visibleHeading;
        Rectangle drawnMarker;
        bool dragging, pressed, canToggle, hot, atHome = true, updatingLayout, showingMenu;
        bool alignRight = true, alignBottom = true;
        Point grip, initialPointer;

        internal bool Folded { get; private set; }
        Size ViewSize => Folded ? Skin.FoldSize : Skin.FullSize;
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

        internal static Point HomeLocation(bool folded = false)
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            var size = folded ? Skin.FoldSize : Skin.FullSize;
            return Bound(new Point(area.Right - size.Width - 15, area.Bottom - size.Height - 14), area, folded);
        }

        internal static Point Bound(Point p, Rectangle area, bool folded = false)
        {
            var size = folded ? Skin.FoldSize : Skin.FullSize;
            return new Point(Math.Max(area.Left, Math.Min(p.X, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(p.Y, area.Bottom - size.Height)));
        }

        internal static Rectangle ResizeAtAnchor(Rectangle previous, Rectangle area, bool folded, bool right, bool bottom)
        {
            var size = folded ? Skin.FoldSize : Skin.FullSize;
            var origin = new Point(right ? previous.Right-size.Width : previous.Left,
                bottom ? previous.Bottom-size.Height : previous.Top);
            return new Rectangle(Bound(origin,area,folded),size);
        }

        void ToggleFold()
        {
            if (updatingLayout || Disposing || IsDisposed) return;
            if (Capture) Capture = false;
            hot = false;
            Cursor = Cursors.Default;
            Folded = !Folded;
            Reposition();
        }

        void Reposition()
        {
            if (updatingLayout || IsDisposed || Disposing) return;
            updatingLayout = true;
            try
            {
                Bounds = atHome ? new Rectangle(HomeLocation(Folded), ViewSize) :
                    ResizeAtAnchor(Bounds, Screen.FromRectangle(Bounds).WorkingArea, Folded, alignRight, alignBottom);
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
            var marker = Skin.TimeMarker(display, now, Folded);
            if (!force && description == drawn && marker == drawnMarker) return;
            // A changed countdown or reset count alone is not visible when folded.
            // Keep the menu and accessible text current without uploading a new bitmap.
            if (force || !Folded || marker != drawnMarker || visibleHeading != display.Heading)
            {
                using (var frame = skin.RenderView(display, now, Folded, hot))
                {
                    Native.Present(Handle, Location, frame);
                    FramePresented?.Invoke(frame);
                }
            }
            drawn = description;
            visibleHeading = display.Heading;
            drawnMarker = marker;
            Text = "Codex Weekly Widget — " + description;
            AccessibleName = "Codex 주간 한도 " + description;
            AccessibleDescription = Folded ? "위젯 클릭으로 펼치기" : "왼쪽 아이콘 클릭으로 접기";
        }

        bool ToggleTarget(Point point)
        {
            return Folded ? ClientRectangle.Contains(point) : Skin.FoldButton.Contains(point);
        }

        void Hover(bool active)
        {
            if (hot == active) return;
            hot = active;
            Cursor = active ? Cursors.Hand : Cursors.Default;
            if (!Folded) Draw(DateTimeOffset.UtcNow, true);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Hover(false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            grip = e.Location;
            initialPointer = PointToScreen(grip);
            canToggle = ToggleTarget(grip);
            dragging = false;
            pressed = Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed || !Capture) { Hover(ToggleTarget(e.Location)); return; }
            var mouse = PointToScreen(e.Location);
            if (!dragging)
            {
                if (Math.Abs(mouse.X-initialPointer.X)<4 && Math.Abs(mouse.Y-initialPointer.Y)<4) return;
                dragging = true;
                canToggle = false;
                Hover(false);
            }
            var area = Screen.FromPoint(mouse).WorkingArea;
            var destination = Bound(new Point(mouse.X - grip.X, mouse.Y - grip.Y), area, Folded);
            if (destination != Location)
            {
                atHome = false;
                alignRight = destination.X + ViewSize.Width/2 >= area.Left + area.Width/2;
                alignBottom = destination.Y + ViewSize.Height/2 >= area.Top + area.Height/2;
                Location = destination;
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) pressed = dragging = canToggle = false;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                bool toggle = pressed && !dragging && canToggle && ToggleTarget(e.Location)
                    && Math.Abs(e.X-grip.X)<4 && Math.Abs(e.Y-grip.Y)<4;
                pressed = dragging = canToggle = false;
                Capture = false;
                if (toggle) ToggleFold();
                return;
            }
            if (e.Button != MouseButtons.Right || showingMenu) return;
            showingMenu = true;
            try
            {
                Hover(false);
                uint command = Native.Popup(Handle, Cursor.Position, data.Current(DateTimeOffset.UtcNow), Busy, Folded);
                if (!IsDisposed) Choose(command);
            }
            finally { showingMenu = false; }
        }

        internal void Choose(uint command)
        {
            switch (command)
            {
                case Native.RefreshId: Request(); break;
                case Native.FoldId: ToggleFold(); break;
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
