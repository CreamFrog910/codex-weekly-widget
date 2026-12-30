using System;
using System.Drawing;
using System.Threading;
using System.Text;
using System.Windows.Forms;

namespace CodexWeeklyWidget
{
    internal sealed class Widget : Form
    {
        readonly PreviewStore store;
        internal Prefs Options {get; private set;}
        internal bool Demo {get;}
        internal bool Capsule {get;}
        readonly SnapshotHub hub;
        internal bool Busy => hub.Busy;
        internal bool AccountBusy(bool google)=>hub.AccountBusy(google);
        internal SettingsWindow Dialog => settingsWindow;
        SettingsWindow settingsWindow;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=200};
        readonly EventWaitHandle exit,refresh;
        DateTimeOffset lastTick=DateTimeOffset.UtcNow;
        long drawn=-1;
        bool dragging,pressed,canToggle,hot,atHome=true,updatingLayout,showingMenu,closing;
        bool alignRight=true,alignBottom=true;
        Point grip,initialPointer;
        int dragRow=-1,insertion=-1,hoverRow=-1,dpi=96;
        internal bool Folded {get;private set;}
        int Count=>Options.Bars.Count;
        Size ViewSize=>PanelArt.SizeAt(Folded,dpi,Count);
        Skin skin;
        readonly ToolTip hint=new ToolTip { ShowAlways=true,InitialDelay=550,ReshowDelay=200,AutoPopDelay=12000 };
        internal event Action<Bitmap> FramePresented;
        internal Widget(EventWaitHandle exit,EventWaitHandle refresh,PreviewStore store,bool demo,
            Func<CancellationToken,Sample[]> google=null,Func<CancellationToken,Sample[]> codex=null,bool capsule=false)
        {
            Capsule=Folded=capsule;
            this.store=capsule?null:store;
            Options=capsule?new Prefs():store.Load();
            if(capsule)Options.Bars.RemoveAt(1);
            skin=PanelArt.Create(Options);
            Demo=demo;
            hub=new SnapshotHub(demo,google,codex);
            this.exit = exit;
            this.refresh = refresh;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            MaximizeBox = MinimizeBox = ControlBox = false;
            Bounds = new Rectangle(StartPoint(), ViewSize);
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

        internal static Point HomeLocation(bool folded = false,int dpi=96,int count=2)
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            var size = PanelArt.SizeAt(folded,dpi,count);
            return Bound(new Point(area.Right - size.Width - 15, area.Bottom - size.Height - 228), area, folded,dpi,count);
        }

        Point StartPoint()
        {
            var home=HomeLocation(Folded,dpi,Count);
            // Leave room for the two standard widgets without asking them to move.
            home.X-=PanelArt.SizeAt(false,dpi,2).Width+12;
            if(Capsule)home.X-=ViewSize.Width+12;
            if(Demo)home.Y-=198;
            return Bound(home,Screen.PrimaryScreen.WorkingArea,Folded,dpi,Count);
        }

        internal static Point Bound(Point p, Rectangle area, bool folded = false,int dpi=96,int count=2)
        {
            var size = PanelArt.SizeAt(folded,dpi,count);
            return new Point(Math.Max(area.Left, Math.Min(p.X, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(p.Y, area.Bottom - size.Height)));
        }

        internal static Rectangle ResizeAtAnchor(Rectangle previous, Rectangle area, bool folded, bool right, bool bottom,int dpi=96,int count=2)
        {
            var size = PanelArt.SizeAt(folded,dpi,count);
            var origin = new Point(right ? previous.Right-size.Width : previous.Left,
                bottom ? previous.Bottom-size.Height : previous.Top);
            return new Rectangle(Bound(origin,area,folded,dpi,count),size);
        }

        void ToggleFold()
        {
            if (updatingLayout || Disposing || IsDisposed) return;
            CancelGesture();
            hot = false;
            hoverRow=-1;
            hint.SetToolTip(this,null);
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
                // A home move can switch monitors. WM_DPICHANGED queues a second pass.

                dpi=Native.Dpi(Handle);

                Bounds = atHome ? new Rectangle(StartPoint(), ViewSize) :
                    ResizeAtAnchor(Bounds, Screen.FromRectangle(Bounds).WorkingArea, Folded, alignRight, alignBottom,dpi,Count);
                KeepSettingsClear();
                Draw(DateTimeOffset.UtcNow, true);
            }
            finally { updatingLayout = false; }
        }

        void KeepSettingsClear()
        {
            var dialog=settingsWindow;
            if(dialog==null || dialog.IsDisposed || !dialog.Visible)return;
            // A user-positioned dialog can be anywhere, including on another monitor.
            if(!dialog.Bounds.IntersectsWith(Bounds) && Screen.FromControl(dialog).WorkingArea.Contains(dialog.Bounds))return;
            var area=Screen.FromControl(this).WorkingArea;
            var target=SettingsWindow.Beside(Bounds,area,dialog.Size);
            if(Bounds.IntersectsWith(new Rectangle(target,dialog.Size)))
            {
                var adjusted=SettingsWindow.MakeRoom(Bounds,area,dialog.Size);
                if(adjusted!=Bounds)
                {
                    Location=adjusted.Location;
                    target=SettingsWindow.Beside(Bounds,area,dialog.Size);
                }
            }
            if(dialog.Location!=target)dialog.Location=target;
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
            hub.Sync(Options,DateTimeOffset.UtcNow);
            Reposition();
            timer.Start();
        }

        internal void Wake(DateTimeOffset now)
        {
            if(closing)return;
            Draw(now,true);
            Request();
        }
        internal void Request()
        {
            if(closing)return;
            hub.Request(DateTimeOffset.UtcNow);
            settingsWindow?.UpdateDetails();
        }
        void Tick(object sender,EventArgs e)
        {
            if(closing)return;
            if(exit.WaitOne(0)){Close();return;}
            var now=DateTimeOffset.UtcNow;
            bool resumed=(now-lastTick).Duration()>TimeSpan.FromMinutes(2);
            lastTick=now;
            bool changed=hub.Tick(now);
            if(refresh.WaitOne(0)||resumed)Request();
            if(changed) InvalidatePopups();
            Draw(DateTimeOffset.UtcNow,changed);
        }
        void InvalidatePopups()
        {
            for(int i=0;i<Count;i++)if(Reading(i).InvalidatesAccount)
            {
                if(showingMenu)Native.EndMenu();
                if(i==hoverRow)hint.Hide(this);
                break;
            }
        }
        internal Sample Reading(int index)=>hub.Get(Options.Bars[index]).Value;
        string TitleFor(int i)
        {
            var b=Options.Bars[i];
            var model=!b.Google?"OpenAI / Codex":"Google / "+
                (b.Model!=""?PanelArt.ModelTitle(b.Model):b.Other?"Claude + GPT":"Gemini Models");
            return model+"  ·  "+(b.Weekly?(Options.English?"7 days":"주간 7일"):(Options.English?"5 hours":"5시간"));
        }
        internal string MenuItem(int i)
        {
            return (i+1)+". "+TitleFor(i)+"  ·  "+Reading(i).Display(DateTimeOffset.UtcNow,Options.English);
        }
        internal string RowHelp(int index)
        {
            if(index<0 || index>=Count)return "";
            var bar=Options.Bars[index];
            var slot=hub.Get(bar);
            var v=slot.Value;
            var en=Options.English;
            var now=DateTimeOffset.UtcNow;
            bool ok=v.StateAt(now)=="ok";
            var group=!bar.Google?(en?"Shared account quota":"계정 공유 한도"):
                (bar.Model!="" && !ok)?(en?"Group unverified":"그룹 연결 미확인"):
                (bar.Model!=""?(bar.Other?"Claude + GPT · ":"Gemini Models · "):"")+(en?"Shared group quota":"그룹 공유 한도");
            var info=new StringBuilder();
            if(Demo)info.Append(en?"DEMO   ":"모의 실행   ");
            info.AppendLine(TitleFor(index));
            info.Append(v.Display(now,en)).Append(ok?(en?" left":" 남음"):"").Append("  ·  ").AppendLine(group);
            info.Append(slot.Time(now,en));
            if(ok)
            {
                info.Append("  ·  ").Append(en?"Reset ":"초기화 ");
                info.Append(v.Reset.HasValue?v.Reset.Value.ToLocalTime().ToString("MM/dd HH:mm"):(en?"unknown":"시각 미확인"));
                if(!bar.Google) info.AppendLine().Append(v.AvailableResets.HasValue?
                    (en?"Available resets ":"초기화 가능 횟수 ")+v.AvailableResets.Value+(en?"":"회"):
                    (en?"Reset credits unavailable":"초기화 가능 횟수 확인 불가"));
            }
            if(!Demo) info.Append(en?"  ·  Automatic":"  ·  자동 조회");
            info.AppendLine().Append(en?"Right-click settings  ·  Shift + right-click menu":"우클릭 설정  ·  Shift + 우클릭 메뉴");
            return info.ToString();
        }

        void Draw(DateTimeOffset now,bool force=false)
        {
            if(closing || !IsHandleCreated || IsDisposed || Disposing)return;
            long stamp=now.ToUnixTimeSeconds();
            if(!force && stamp==drawn)return;
            drawn=stamp;
            var values=Options.Bars.ConvertAll(b=>hub.Get(b).Value).ToArray();
            using(var frame=PanelArt.Render(Options,Folded,hot,hoverRow,values,now,dpi,skin,insertion))
            {
                Native.Present(Handle,Location,frame);
                FramePresented?.Invoke(frame);
            }
            bool en=Options.English;
            string title="Toolbox Usage Multi"+(Capsule?" · Capsule":"")+(Demo?" · DEMO":"");
            if(Text!=title)Text=title;
            var name=new StringBuilder(title).Append(" · ").Append(Folded?(en?"Folded":"접힘"):(en?"Expanded":"펼침"));
            var details=new StringBuilder(en?"Right-click for settings and keyboard reorder":"우클릭 설정에서 키보드로 순서 변경 가능");
            for(int i=0;i<Count;i++)
            {
                name.Append(" · ").Append(MenuItem(i));
                details.AppendLine().Append(RowHelp(i));
            }
            if(AccessibleDescription!=details.ToString())AccessibleDescription=details.ToString();
            if(AccessibleName!=name.ToString())
            {
                AccessibleName=name.ToString();
                AccessibilityNotifyClients(AccessibleEvents.NameChange,-1);
            }
            if(hoverRow>=0)UpdateHint(hoverRow);
            settingsWindow?.UpdateDetails();
        }
        internal string CurrentHelp => hint.GetToolTip(this);
        void UpdateHint(int index)
        {
            string next=index<0?null:RowHelp(index);
            if(hint.GetToolTip(this)!=(next??""))hint.SetToolTip(this,next);
        }

        int Row(Point p)=>PanelArt.RowAt(Folded,Count,p.Y);
        bool ToggleTarget(Point point)=>ClientRectangle.Contains(point) &&
            (Folded || PanelArt.FoldAt(Row(point)).Contains(point));
        bool OnGrip(Point p)=>!Folded && Count>1 && ClientRectangle.Contains(p) && PanelArt.GripAt(Row(p)).Contains(p);

        void Hover(bool active,int row=-1)
        {
            if(row!=hoverRow)UpdateHint(row);
            bool redraw=hot!=active || (active && row!=hoverRow);
            hot=active;
            hoverRow=row;
            Cursor=active?Cursors.Hand:Cursors.Default;
            if(redraw && !Folded) Draw(DateTimeOffset.UtcNow,true);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if(!pressed)Hover(false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left || !ClientRectangle.Contains(e.Location))return;
            grip=e.Location;
            initialPointer=PointToScreen(grip);
            dragRow=OnGrip(grip)?Row(grip):-1;
            canToggle=dragRow<0 && ToggleTarget(grip);
            pressed=Capture=true;
            dragging=false;
        }
        int DropAt(Point p)
        {
            int y=p.Y;
            // Dropping onto a handle means moving to that row, in either direction.
            int target=Row(p);
            if(dragRow>=0 && target!=dragRow && OnGrip(p))
                return target>dragRow ? target+1 : target;
            int step=PanelArt.RowStep(false);
            int top=(ViewSize.Height-step*Count)/2;
            return Math.Max(0,Math.Min(Count,(y-top+step/2)/step));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(!pressed || !Capture)
            {
                if(ClientRectangle.Contains(e.Location))
                {
                    Hover(ToggleTarget(e.Location),Row(e.Location));
                    if(OnGrip(e.Location))Cursor=Cursors.SizeNS;
                }
                else Hover(false);
                return;
            }
            var mouse=PointToScreen(e.Location);
            if(!dragging)
            {
                if(Math.Abs(mouse.X-initialPointer.X)<4 && Math.Abs(mouse.Y-initialPointer.Y)<4)return;
                dragging=true;
                canToggle=false;
                Hover(false);
            }
            if(dragRow>=0)
            {
                Cursor=Cursors.SizeNS;
                int line=DropAt(e.Location);
                if(insertion!=line){insertion=line; Draw(DateTimeOffset.UtcNow,true);}
                return;
            }
            var area = Screen.FromPoint(mouse).WorkingArea;
            var destination = Bound(new Point(mouse.X - grip.X, mouse.Y - grip.Y), area, Folded,dpi,Count);
            if (destination != Location)
            {
                atHome = false;
                alignRight = destination.X + ViewSize.Width/2 >= area.Left + area.Width/2;
                alignBottom = destination.Y + ViewSize.Height/2 >= area.Top + area.Height/2;
                Location = destination;
            }
        }

        void CancelGesture()
        {
            bool redraw=insertion>=0;
            pressed=dragging=canToggle=false;
            insertion=dragRow=-1;
            if(Capture)Capture=false;
            if(redraw && !closing)Draw(DateTimeOffset.UtcNow,true);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(!Capture && pressed)CancelGesture();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left)
            {
                bool moved=pressed && dragging;
                bool toggle=pressed && !dragging && canToggle && ToggleTarget(e.Location)
                    && Math.Abs(e.X-grip.X)<4 && Math.Abs(e.Y-grip.Y)<4;
                int from=dragRow,line=DropAt(e.Location);
                CancelGesture();
                if(moved && from>=0)
                {
                    if(e.X>=-24 && e.X<Width+24 && !MoveBar(from,line>from?line-1:line))
                        MessageBox.Show(this,Options.English?"Settings could not be saved.":"설정을 저장하지 못했습니다.",Text);
                }
                else if(moved)KeepSettingsClear();
                else if(toggle)ToggleFold();
                return;
            }
            if(e.Button==MouseButtons.Right)
            {
                CancelGesture();
                OpenContext((ModifierKeys&Keys.Shift)!=0,PointToScreen(e.Location));
            }
        }

        internal void OpenContext(bool menu, Point cursor)
        {
            if (showingMenu || IsDisposed || Disposing) return;
            Hover(false);
            if (!menu)
            {
                if (settingsWindow == null)
                {
                    settingsWindow = new SettingsWindow(this);
                    settingsWindow.FormClosed += (s, e) => settingsWindow = null;
                    settingsWindow.Show(this);
                }
                else settingsWindow.Activate();
                KeepSettingsClear();
                return;
            }

            showingMenu = true;
            try
            {
                uint command = Native.Popup(Handle,cursor,this,Busy,Folded,Options.English?WidgetText.English:WidgetText.Korean);
                if (!IsDisposed) Choose(command);
            }
            finally { showingMenu = false; }
        }

        internal bool MoveBar(int from,int to)
        {
            if(from<0 || to<0 || from>=Count || to>=Count)return false;
            if(from==to)return true;
            var next=Options.Copy();
            var row=next.Bars[from];
            next.Bars.RemoveAt(from);
            next.Bars.Insert(to,row);
            return Apply(next);
        }

        internal bool Apply(Prefs next)
        {
            if(closing || next==null || !next.Valid())return false;
            if(!Capsule && !store.Save(next))return false;
            CancelGesture();
            Hover(false);
            bool resized=Count!=next.Bars.Count;
            if(Options.English!=next.English || Options.Background.ToArgb()!=next.Background.ToArgb())
            {
                var previous=skin;
                skin=PanelArt.Create(next);
                previous.Dispose();
            }
            Options=next.Copy();
            if(Visible)hub.Sync(Options,DateTimeOffset.UtcNow);
            InvalidatePopups();
            settingsWindow?.SyncRows();
            if(resized)Reposition();
            else Draw(DateTimeOffset.UtcNow,true);
            return true;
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
            if(disposing && !closing)
            {
                closing=true;
                timer.Stop();
                timer.Dispose();
                hub.Dispose();
                hint.Dispose();
                skin.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

