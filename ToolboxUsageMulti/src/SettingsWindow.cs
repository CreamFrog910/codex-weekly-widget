using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CodexWeeklyWidget
{
    internal sealed class SettingsWindow : Form
    {
        static readonly Color Mint=Color.FromArgb(102,232,197), Blue=Color.FromArgb(147,198,255),
            Paper=Color.FromArgb(235,242,255), Dim=Color.FromArgb(175,191,215),
            PanelColor=Color.FromArgb(35,49,73), Card=Color.FromArgb(23,33,52),
            Ink=Color.FromArgb(15,21,38), Warning=Color.FromArgb(255,199,139);
        const int MaxRows=Prefs.Limit, WidthUnits=594, TopUnits=92, BottomUnits=115, RowUnits=70;
        static readonly string[] Models=GoogleUsage.Catalog;
        readonly Widget widget;
        readonly RowsPanel rows=new RowsPanel{Name="rows",AutoScroll=true,TabStop=false};
        readonly Editor[] editors=new Editor[MaxRows];
        readonly ToolTip tips=new ToolTip{ShowAlways=true,AutoPopDelay=15000,InitialDelay=450,ReshowDelay=150};
        readonly Timer edgeTimer=new Timer{Interval=85};
        Prefs P => widget.Options;
        string T(string ko,string en) => P.English ? en : ko;
        int count,step,from=-1,slot=-1;
        Point origin,pointer;
        bool updating,dragging;
        double scale;
        Font body,strong,headline;
        int U(int units) => (int)Math.Round(units*scale);

        // Keep stable controls at each slot. A selection change can synchronously re-enter
        // SyncRows; replacing a live combo box would destroy its native drop-down window.
        sealed class Editor
        {
            internal Panel Card;
            internal Button Grip,Remove;
            internal ComboBox Provider,Model,Period;
            internal Label Detail;
        }

        sealed class RowsPanel : Panel
        {
            internal RowsPanel(){DoubleBuffered=true;}
            internal void Wheel(int delta,int stride)
            {
                if(delta!=0 && VerticalScroll.Visible)
                    AutoScrollPosition=new Point(0,Math.Max(0,-AutoScrollPosition.Y-Math.Sign(delta)*stride));
            }
        }

        // Scroll past a closed picker without accidentally changing its selection.
        sealed class Picker : ComboBox
        {
            internal Action<int> ScrollRows;
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if(DroppedDown){base.OnMouseWheel(e);return;}
                if(e is HandledMouseEventArgs handled)handled.Handled=true;
                ScrollRows(e.Delta);
            }
        }

        internal SettingsWindow(Widget owner)
        {
            widget=owner;
            SuspendLayout();
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.Manual;
            TopMost=true;
            MinimizeBox=MaximizeBox=ShowInTaskbar=ShowIcon=false;
            BackColor=Ink;
            ForeColor=Paper;
            Caption(this,"count",Paper);
            ActionButton(this,"add",Add);
            Caption(this,"hint",Dim);
            Caption(this,"providerLabel",Dim);
            Caption(this,"modelLabel",Dim);
            Caption(this,"periodLabel",Dim);
            rows.Paint+=DrawInsertion;
            rows.Scroll+=(s,e)=>rows.Invalidate();
            edgeTimer.Tick+=(s,e)=>DragTo(pointer,true);
            Attach(this,rows);
            Caption(this,"background",Paper);
            for(int i=0;i<Prefs.Palette.Length;i++)
            {
                Color color=Prefs.Palette[i];
                ActionButton(this,"color"+i,()=>Change(p=>p.Background=color));
            }
            ActionButton(this,"custom",()=>{
                using(var d=new ColorDialog{Color=P.Background,FullOpen=true})
                    if(d.ShowDialog(this)==DialogResult.OK)Change(p=>p.Background=d.Color);
            });
            Caption(this,"note",Dim);
            ActionButton(this,"refresh",widget.Request);
            ActionButton(this,"language",()=>Change(p=>p.English=!p.English));
            ActionButton(this,"close",Close);
            var exit=ActionButton(this,"exit",widget.Close);
            exit.BackColor=Color.FromArgb(76,40,49);
            exit.ForeColor=Color.FromArgb(255,220,212);
            exit.FlatAppearance.BorderColor=Color.FromArgb(202,116,112);
            exit.FlatAppearance.MouseOverBackColor=Color.FromArgb(107,49,57);
            exit.FlatAppearance.MouseDownBackColor=Color.FromArgb(128,58,66);
            SyncRows();
            ResumeLayout(false);
        }

        static void Attach(Control parent,Control child)
        {
            child.TabIndex=parent.Controls.Count;
            parent.Controls.Add(child);
        }
        static Label Caption(Control parent,string name,Color color)
        {
            var label=new Label{Name=name,ForeColor=color,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            Attach(parent,label);
            return label;
        }
        static Button ActionButton(Control parent,string name,Action click)
        {
            var b=new Button{Name=name,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                UseMnemonic=false,UseVisualStyleBackColor=false,BackColor=PanelColor,ForeColor=Paper};
            b.FlatAppearance.BorderColor=PanelColor;
            if(click!=null)b.Click+=(s,e)=>click();
            Attach(parent,b);
            return b;
        }
        ComboBox Choice(Control parent,string name,Action<int> select)
        {
            var c=new Picker{Name=name,FlatStyle=FlatStyle.Flat,DropDownStyle=ComboBoxStyle.DropDownList,
                MaxDropDownItems=10,BackColor=PanelColor,ForeColor=Paper,DrawMode=DrawMode.OwnerDrawFixed,
                ScrollRows=delta=>rows.Wheel(delta,step)};
            c.DrawItem+=(s,e)=>{
                bool hot=(e.State & (DrawItemState.Selected|DrawItemState.ComboBoxEdit))==DrawItemState.Selected;
                using(var brush=new SolidBrush(hot?Mint:PanelColor))e.Graphics.FillRectangle(brush,e.Bounds);
                if(e.Index<0 || e.Index>=c.Items.Count)return;
                TextRenderer.DrawText(e.Graphics,(string)c.Items[e.Index],c.Font,
                    Rectangle.Inflate(e.Bounds,-U(3),0),hot?Ink:Paper,TextFormatFlags.VerticalCenter|
                    TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
            };
            c.SelectedIndexChanged+=(s,e)=>{
                if(!updating && c.SelectedIndex>=0)select(c.SelectedIndex);
            };
            Attach(parent,c);
            return c;
        }

        Editor CreateEditor(int index)
        {
            var line=new Editor{Card=new Panel{Name="row"+index,BackColor=Card,TabStop=false}};
            var b=line.Grip=ActionButton(line.Card,"grip"+index,null);
            b.Text="≡";
            b.Cursor=Cursors.SizeNS;
            b.PreviewKeyDown+=(s,e)=>{if(e.KeyCode==Keys.Up || e.KeyCode==Keys.Down)e.IsInputKey=true;};
            b.KeyDown+=(s,e)=>{
                if(e.KeyCode!=Keys.Up && e.KeyCode!=Keys.Down)return;
                e.SuppressKeyPress=true;
                MoveRow(index,index+(e.KeyCode==Keys.Up?-1:1));
            };
            b.MouseDown+=(s,e)=>{
                if(e.Button!=MouseButtons.Left || count<2)return;
                origin=b.PointToScreen(e.Location);
                from=index;
                b.Capture=true;
            };
            b.MouseMove+=(s,e)=>{
                if(from!=index)return;
                Point here=b.PointToScreen(e.Location);
                var threshold=SystemInformation.DragSize;
                if(!dragging && Math.Abs(here.Y-origin.Y)<threshold.Height/2 &&
                    Math.Abs(here.X-origin.X)<threshold.Width/2)return;
                dragging=true;
                DragTo(here,false);
            };
            b.MouseUp+=(s,e)=>{
                if(from!=index || e.Button!=MouseButtons.Left)return;
                if(dragging)DragTo(b.PointToScreen(e.Location),false);
                int destination=slot>index?slot-1:slot;
                EndDrag();
                if(destination>=0)MoveRow(index,destination);
            };
            b.MouseCaptureChanged+=(s,e)=>{if(!b.Capture && from==index)EndDrag();};
            line.Provider=Choice(line.Card,"provider"+index,n=>Change(p=>{
                var bar=p.Bars[index];
                bar.Google=n==1;
                bar.Model="";
                bar.Other=false;
            }));
            line.Provider.Items.AddRange(new object[]{"OpenAI","Google"});
            line.Model=Choice(line.Card,"model"+index,n=>Change(p=>{
                var bar=p.Bars[index];
                bar.Model=n<2?"":Models[n-2];
                bar.Other=n==1 || (n>=2 && GoogleUsage.ListedInOther(bar.Model));
            }));
            line.Period=Choice(line.Card,"period"+index,n=>Change(p=>p.Bars[index].Weekly=n==1));
            line.Remove=ActionButton(line.Card,"remove"+index,()=>{
                if(count>1 && Change(p=>p.Bars.RemoveAt(index)))Reveal(Math.Min(index,count-1));
            });
            line.Remove.Text="−";
            line.Detail=Caption(line.Card,"status"+index,Dim);
            return line;
        }

        bool Saved(bool ok)
        {
            if(!ok)
            {
                SyncRows();
                MessageBox.Show(this,T("설정을 저장하지 못했습니다.","Settings could not be saved."),Text);
            }
            return ok;
        }
        bool Change(Action<Prefs> edit)
        {
            var next=P.Copy();
            edit(next);
            return Saved(widget.Apply(next));
        }
        void Add()
        {
            if(count<MaxRows && Change(p=>p.Bars.Add(new BarSpec{Google=false,Weekly=false})))
                Reveal(count-1);
        }
        void Reveal(int index)
        {
            editors[index].Grip.Focus();
            int top=-rows.AutoScrollPosition.Y;
            int y=Math.Max((index+1)*step-rows.ClientSize.Height,Math.Min(top,index*step));
            if(top!=y)rows.AutoScrollPosition=new Point(0,y);
        }
        void MoveRow(int source,int destination)
        {
            if(destination<0 || destination>=count || source==destination)return;
            if(Saved(widget.MoveBar(source,destination)))Reveal(destination);
        }
        void EndDrag()
        {
            edgeTimer.Stop();
            int source=from;
            from=slot=-1;
            dragging=false;
            if(source>=0)
            {
                editors[source].Grip.Capture=false;
                rows.Invalidate();
            }
        }
        void DragTo(Point screen,bool scroll)
        {
            if(!dragging)return;
            pointer=screen;
            Point p=rows.PointToClient(screen);
            var area=rows.ClientRectangle;
            bool inside=area.Contains(p);
            int edge=p.Y<U(18)?-1:p.Y>=area.Bottom-U(18)?1:0;
            edgeTimer.Enabled=inside && edge!=0 && rows.VerticalScroll.Visible;
            if(scroll && edgeTimer.Enabled)rows.Wheel(-edge,step);
            // The insertion slot is a boundary in [0,count], before removing the source.
            int y=p.Y-rows.AutoScrollPosition.Y;
            int tieBreak=y<from*step?-1:0;
            int target=inside?Math.Min(count,(y+step/2+tieBreak)/step):-1;
            if(inside)
            {
                int row=Math.Min(count-1,(p.Y-rows.AutoScrollPosition.Y)/step);
                var handle=editors[row].Grip;
                if(row!=from && handle.ClientRectangle.Contains(handle.PointToClient(screen)))
                    target=row>from ? row+1 : row;
            }
            if(slot!=target || scroll){slot=target;rows.Invalidate();}
        }
        void DrawInsertion(object sender,PaintEventArgs e)
        {
            if(slot<0 || !dragging)return;
            int y=slot*step+rows.AutoScrollPosition.Y;
            int height=Math.Max(2,U(3));
            y=Math.Max(0,Math.Min(rows.ClientSize.Height-height,y-height/2));
            using(var brush=new SolidBrush(Mint))
                e.Graphics.FillRectangle(brush,0,y,editors[0].Card.Width,height);
        }

        // Place controls in one coordinate system. The list alone can scroll, so
        // language, background and both close actions are reachable at every count.
        void Arrange()
        {
            if(count==0 || IsDisposed || Disposing)return;
            EndDrag();
            var anchor=Visible?(Control)this:widget;
            int dpi=anchor.IsHandleCreated?Native.Dpi(anchor.Handle):120;
            var area=Screen.FromControl(anchor).WorkingArea;
            int maxWidth=area.Width-32, maxHeight=area.Height-(Height-ClientSize.Height)-16;
            // Preserve space alongside the widest expanded widget when feasible.
            if(area.Width>=WidthUnits+310)maxWidth=area.Width-310;
            double ratio=Math.Min(Math.Max(1,dpi/120d),
                Math.Min(maxWidth/(double)WidthUnits,maxHeight/(double)(TopUnits+BottomUnits+RowUnits)));
            ratio=Math.Max(.85,ratio);
            SuspendLayout();
            rows.SuspendLayout();
            bool wasUpdating=updating;
            updating=true;
            try
            {
                if(scale!=ratio)
                {
                    var oldBody=body; var oldStrong=strong; var oldHeadline=headline;
                    scale=ratio;
                    body=new Font("Segoe UI",U(13),GraphicsUnit.Pixel);
                    strong=new Font("Segoe UI",U(14),FontStyle.Bold,GraphicsUnit.Pixel);
                    headline=new Font("Segoe UI",U(18),FontStyle.Bold,GraphicsUnit.Pixel);
                    Font=body;
                    Controls["count"].Font=headline;
                    Controls["add"].Font=Controls["exit"].Font=strong;
                    foreach(var line in editors)
                        if(line!=null)line.Grip.Font=line.Remove.Font=headline;
                    oldBody?.Dispose();oldStrong?.Dispose();oldHeadline?.Dispose();
                }
                step=U(RowUnits);
                int show=Math.Min(Math.Min(count,4),Math.Max(1,(maxHeight-U(TopUnits)-U(BottomUnits))/step));
                int footer=U(TopUnits)+step*show;
                ClientSize=new Size(U(WidthUnits),footer+U(BottomUnits));
                void Place(string name,int x,int y,int w,int h,int offset=0)
                    => Controls[name].Bounds=new Rectangle(U(x),offset+U(y),U(w),U(h));
                Place("count",16,10,418,32);
                Place("add",458,10,120,32);
                Place("hint",16,42,562,24);
                Place("providerLabel",64,68,110,23);
                Place("modelLabel",182,68,205,23);
                Place("periodLabel",395,68,110,23);
                int scrollbar=Math.Max(SystemInformation.VerticalScrollBarWidth,(int)Math.Ceiling(17*dpi/96d));
                int listWidth=Math.Min(ClientSize.Width-U(16),Math.Max(U(562),U(540)+scrollbar));
                rows.Bounds=new Rectangle(U(16),U(TopUnits),listWidth,step*show);
                rows.AutoScrollMinSize=new Size(0,count*step);
                int scroll=rows.AutoScrollPosition.Y;
                for(int i=0;i<count;i++)
                {
                    var r=editors[i];
                    r.Card.Bounds=new Rectangle(0,scroll+i*step+U(3),U(540),step-2*U(3));
                    r.Grip.Font=r.Remove.Font=headline;
                    r.Grip.Bounds=new Rectangle(U(6),U(6),U(35),U(52));
                    r.Remove.Bounds=new Rectangle(U(497),U(6),U(36),U(30));
                    void Position(ComboBox c,int x,int w)
                    {
                        c.ItemHeight=U(23);
                        c.SetBounds(U(x),U(7),U(w),c.PreferredHeight);
                    }
                    Position(r.Provider,48,110);
                    Position(r.Model,166,205);
                    Position(r.Period,379,110);
                    r.Detail.Bounds=new Rectangle(U(48),U(37),U(483),U(23));
                }
                Place("background",16,7,106,30,footer);
                for(int i=0;i<Prefs.Palette.Length;i++)
                    Place("color"+i,124+i*37,9,29,27,footer);
                Place("custom",458,6,120,32,footer);
                Place("note",16,41,562,22,footer);
                Place("refresh",16,70,110,32,footer);
                Place("language",134,70,132,32,footer);
                Place("close",330,70,120,32,footer);
                Place("exit",458,70,120,32,footer);
            }
            finally
            {
                rows.ResumeLayout(true);
                ResumeLayout(false);
                updating=wasUpdating;
            }
        }

        internal void SyncRows()
        {
            if(Disposing || IsDisposed || updating)return;
            updating=true;
            try
            {
                EndDrag();
                int n=P.Bars.Count;
                for(int i=n;i<count;i++)
                {
                    var r=editors[i];
                    tips.Hide(r.Detail);
                    tips.SetToolTip(r.Detail,null);
                    r.Detail.Text=r.Detail.AccessibleDescription="";
                    rows.Controls.Remove(r.Card);
                }
                for(int i=count;i<n;i++)
                {
                    if(editors[i]==null)editors[i]=CreateEditor(i);
                    Attach(rows,editors[i].Card);
                }
                if(n!=count){count=n;Arrange();}
                Text=(widget.Demo?"DEMO  ·  ":"")+T("사용량 위젯 설정","Usage widget settings");
                Controls["count"].Text=T("사용량 바","Usage bars")+"    "+count+" / "+MaxRows;
                var add=(Button)Controls["add"];
                add.Text=T("+  바 추가","+  Add bar");
                add.Enabled=count<MaxRows;
                add.BackColor=add.Enabled?Mint:PanelColor;
                add.ForeColor=Ink;
                Controls["hint"].Text=T("≡를 드래그하거나 Alt + ↑ ↓ 키로 순서를 바꾸세요.",
                    "Drag ≡ or press Alt + ↑ ↓ to reorder bars.");
                rows.AccessibleName=T("사용량 바 목록","Usage bars");
                Controls["providerLabel"].Text=T("공급자","Provider");
                Controls["modelLabel"].Text=T("모델 / 그룹","Model / group");
                Controls["periodLabel"].Text=T("한도 기간","Period");
                for(int i=0;i<count;i++)SyncRow(i);
                Controls["background"].Text=T("바탕색","Background");
                for(int i=0;i<Prefs.Palette.Length;i++)
                {
                    var b=(Button)Controls["color"+i];
                    Color c=Prefs.Palette[i];
                    bool chosen=c.ToArgb()==P.Background.ToArgb();
                    string hex="#"+(c.ToArgb()&0xffffff).ToString("X6");
                    b.AccessibleName=T("바탕색 ","Background ")+hex+(chosen?T(" 선택됨"," selected"):"");
                    tips.SetToolTip(b,hex);
                    b.FlatAppearance.BorderColor=chosen?Mint:Dim;
                    b.FlatAppearance.BorderSize=chosen?2:1;
                    b.BackColor=c;
                    b.Text=chosen?"✓":"";
                    b.ForeColor=c.GetBrightness()>.55?Ink:Paper;
                }
                Controls["custom"].Text=T("직접 선택…","Custom…");
                tips.SetToolTip(Controls["custom"],T("현재 색상 ","Current color ")+"#"+(P.Background.ToArgb()&0xffffff).ToString("X6"));
                Controls["note"].Text=widget.Capsule
                    ?T("한 줄 실행 · 변경한 설정은 이 위젯을 종료할 때까지 유지됩니다.",
                        "Capsule mode · Changes apply to this widget until exit.")
                    :widget.Demo?T("모의 실행 · 예시 사용량을 표시합니다. 설정은 모의 실행에만 저장됩니다.",
                        "Demo · Sample usage only. Changes are saved separately.")
                    :T("표시만 바뀝니다. 작업 모델이나 계정 설정에는 영향을 주지 않습니다.",
                        "Display only. Your active model and account settings stay unchanged.");
                Controls["language"].Text=T("언어  ·  English","Language  ·  한국어");
                Controls["language"].AccessibleName=T("영어로 변경","Switch to Korean");
                Controls["close"].Text=T("설정 닫기","Close settings");
                Controls["exit"].Text=Controls["exit"].AccessibleName=T("위젯 종료","Exit widget");
                Controls["exit"].AccessibleDescription=T("이 위젯을 닫고 자동 조회를 중지합니다.",
                    "Close this widget and stop automatic refreshes.");
            }
            finally{updating=false;}
            UpdateDetails();
        }

        void SyncRow(int index)
        {
            var r=editors[index];
            var b=P.Bars[index];
            string label=T("바 ","Bar ")+(index+1)+"  ";
            r.Grip.AccessibleName=label+T("순서 변경","Move");
            r.Grip.AccessibleDescription=Controls["hint"].Text;
            tips.SetToolTip(r.Grip,T("드래그 또는 ↑ ↓ 키로 이동","Drag or press ↑ ↓ to move"));
            r.Provider.AccessibleName=label+Controls["providerLabel"].Text;
            r.Model.AccessibleName=label+Controls["modelLabel"].Text;
            r.Period.AccessibleName=label+Controls["periodLabel"].Text;
            r.Remove.AccessibleName=label+T("삭제","Remove");
            r.Remove.Enabled=count>1;
            tips.SetToolTip(r.Remove,r.Remove.AccessibleName);
            r.Provider.SelectedIndex=b.Google?1:0;
            if(r.Model.Items.Count!=(b.Google?Models.Length+2:1))
            {
                r.Model.Items.Clear();
                if(b.Google)
                {
                    r.Model.Items.Add("Gemini Models");
                    r.Model.Items.Add("Claude + GPT");
                    foreach(string id in Models)r.Model.Items.Add(PanelArt.ModelTitle(id));
                }
                else r.Model.Items.Add("Codex");
            }
            r.Model.SelectedIndex=b.Model!=""?2+Array.IndexOf(Models,b.Model):b.Other?1:0;
            string five=T("5시간","5 hours");
            if(r.Period.Items.Count==0 || (string)r.Period.Items[0]!=five)
            {
                r.Period.Items.Clear();
                r.Period.Items.AddRange(new object[]{five,T("주간 · 7일","Weekly · 7d")});
            }
            r.Period.SelectedIndex=b.Weekly?1:0;
        }

        internal void UpdateDetails()
        {
            if(Disposing || IsDisposed || updating || count!=P.Bars.Count)return;
            var now=DateTimeOffset.UtcNow;
            for(int i=0;i<count;i++)
            {
                var b=P.Bars[i];
                var sample=widget.Reading(i);
                var state=sample.StateAt(now);
                string status=state=="unsupported"?T("지원하지 않는 기간","Unsupported period"):
                    sample.Display(now,P.English)+(state=="ok"?T(" 남음"," left"):"");
                string scope=!b.Google?T("계정 공유","Shared account quota"):
                    b.Model!="" && state!="ok"?T("공유 그룹 미확인","Group unverified"):
                    (b.Other?"Claude + GPT":"Gemini Models")+T(" 공유"," shared quota");
                var detail=editors[i].Detail;
                detail.Text=status+"    ·    "+scope+(state=="ok"?
                    T("    ·    확인 ","    ·    Checked ")+sample.Seen.ToLocalTime().ToString("HH:mm:ss"):"");
                detail.ForeColor=state=="ok"?(b.Google?Blue:Mint):state=="busy"?Dim:Warning;
                string help=widget.RowHelp(i);
                if(detail.AccessibleDescription!=help)
                {
                    if(detail.IsHandleCreated)tips.Hide(detail);
                    detail.AccessibleDescription=help;
                    tips.SetToolTip(detail,help);
                }
            }
            Controls["refresh"].Enabled=!widget.Busy;
            Controls["refresh"].Text=widget.Busy?T("조회 중…","Checking…"):T("새로고침","Refresh");
        }

        internal static Point Beside(Rectangle widget,Rectangle area,Size size)
        {
            const int gap=8;
            // Clamp each candidate independently. A tight fit may consume some or all of the gap.
            int x=widget.Right-size.Width,y=widget.Bottom-size.Height;
            var candidates=new[]{
                new Point(widget.Left-size.Width-gap,y),new Point(widget.Right+gap,y),
                new Point(x,widget.Top-size.Height-gap),new Point(x,widget.Bottom+gap)
            };
            Point best=Point.Empty;
            int smallest=int.MaxValue;
            foreach(var candidate in candidates)
            {
                var point=new Point(Math.Max(area.Left,Math.Min(candidate.X,area.Right-size.Width)),
                    Math.Max(area.Top,Math.Min(candidate.Y,area.Bottom-size.Height)));
                var overlap=Rectangle.Intersect(widget,new Rectangle(point,size));
                int cost=overlap.Width*overlap.Height;
                if(cost==0)return point;
                if(cost<smallest){best=point;smallest=cost;}
            }
            return best;
        }

        // Only needed when no side of the current widget has space for the dialog.
        // Shift the widget by the shortest distance that makes a complete side available.
        internal static Rectangle MakeRoom(Rectangle widget,Rectangle area,Size dialog)
        {
            var best=widget;
            int distance=int.MaxValue;
            void Consider(int x,int y)
            {
                int move=Math.Abs(x-widget.X)+Math.Abs(y-widget.Y);
                if(move>=distance)return;
                best=new Rectangle(x,y,widget.Width,widget.Height);
                distance=move;
            }
            int spareX=area.Width-dialog.Width-widget.Width;
            int spareY=area.Height-dialog.Height-widget.Height;
            if(spareX>=0)
            {
                int offset=dialog.Width+Math.Min(8,spareX);
                Consider(area.Left+offset,widget.Y);
                Consider(area.Right-offset-widget.Width,widget.Y);
            }
            if(spareY>=0)
            {
                int offset=dialog.Height+Math.Min(8,spareY);
                Consider(widget.X,area.Top+offset);
                Consider(widget.X,area.Bottom-offset-widget.Height);
            }
            return best;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
            if(Owner!=null)Location=Beside(Owner.Bounds,Screen.FromControl(Owner).WorkingArea,Size);
        }
        protected override void WndProc(ref Message msg)
        {
            base.WndProc(ref msg);
            if((msg.Msg==0x02E0 || msg.Msg==0x007E) && Visible && !Disposing && !IsDisposed)
                Arrange();
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(key==Keys.Escape)
            {
                if(from>=0){EndDrag();return true;}
                foreach(var r in editors)
                    if(r!=null && (r.Provider.DroppedDown || r.Model.DroppedDown || r.Period.DroppedDown))
                        return base.ProcessCmdKey(ref msg,key);
                Close();return true;
            }
            if(key==Keys.Up || key==Keys.Down || key==(Keys.Alt|Keys.Up) || key==(Keys.Alt|Keys.Down))
            {
                for(int i=0;i<count;i++)
                {
                    var r=editors[i];
                    if(!r.Card.ContainsFocus || ((key&Keys.Alt)==0 && !r.Grip.Focused))continue;
                    if(r.Provider.DroppedDown || r.Model.DroppedDown || r.Period.DroppedDown)break;
                    MoveRow(i,i+((key&Keys.KeyCode)==Keys.Up?-1:1));
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                EndDrag();
                edgeTimer.Dispose();
                tips.Dispose();
                foreach(var r in editors)if(r!=null && r.Card.Parent==null)r.Card.Dispose();
                body?.Dispose();strong?.Dispose();headline?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}



