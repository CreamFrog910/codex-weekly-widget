#if WIDGET_OFFLINE_TEST
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CodexWeeklyWidget
{
    // Only target handles owned by these test forms. No global input, cursor movement,
    // desktop screen capture, live data, application mutex or shared event names.
    internal static class SettingsTest
    {
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr key, IntPtr data);

        static void Check(bool ok, string phase)
        {
            if (!ok) throw new InvalidOperationException("FAIL settings: " + phase);
        }

        static void Stage(string phase) => Console.WriteLine("SETTINGS " + phase);

        static void WaitFor(Func<bool> ready, string phase)
        {
            var clock = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if (ready()) return;
                Thread.Sleep(5);
            } while (clock.ElapsedMilliseconds < 5000);
            Check(false, "timeout: " + phase);
        }

        // Dispatch only our synthetic drag plus the real WinForms timer.
        // Cursor updates from unrelated desktop movement must not substitute
        // a new position while the test holds a grip at the scrolling edge.
        sealed class HoldAtEdge : IMessageFilter, IDisposable
        {
            readonly Control grip;
            internal HoldAtEdge(Control target){grip=target;Application.AddMessageFilter(this);}
            public bool PreFilterMessage(ref Message m)=>m.Msg==0x200 && m.HWnd==grip.Handle;
            public void Dispose()=>Application.RemoveMessageFilter(this);
        }
        static void DragEdge(Control grip,Point edge,Control target,Panel panel)
        {
            using(new HoldAtEdge(grip))
            {
                Mouse(grip,0x201,1,Mid(grip.ClientRectangle));
                Mouse(grip,0x200,1,grip.PointToClient(edge));
                WaitFor(()=>{
                    Check(grip.Capture,"edge drag lost capture");
                    return panel.ClientRectangle.Contains(target.Bounds);
                },"scroll to "+target.Name);
                Mouse(grip,0x202,0,grip.PointToClient(edge));
            }
            Application.DoEvents();
        }

        static Control Item(Control root, string name)
        {
            var found = root.Controls.Find(name, true);
            Check(found.Length == 1, "unique control " + name);
            return found[0];
        }

        static void Press(SettingsWindow dialog, string name)
        {
            var button = (Button)Item(dialog, name);
            Check(button.Visible && button.Enabled, "click " + name);
            button.PerformClick();
            Application.DoEvents();
        }

        static void Select(SettingsWindow dialog, string name, int index)
        {
            var box = (ComboBox)Item(dialog, name);
            Check(box.Enabled && index >= 0 && index < box.Items.Count, "selection " + name);
            box.SelectedIndex = index;
            Application.DoEvents();
        }

        static Point Mid(Rectangle r) => new Point(r.X + r.Width / 2, r.Y + r.Height / 2);

        static void Mouse(Control target, int message, int key, Point p)
        {
            SendMessage(target.Handle, message, (IntPtr)key, (IntPtr)((p.X & 65535) | (p.Y << 16)));
        }

        static void Click(Widget w, Point p, bool right = false)
        {
            Check(!right || (Control.ModifierKeys & Keys.Shift) == 0, "right click requires released Shift");
            Mouse(w, right ? 0x204 : 0x201, right ? 2 : 1, p);
            Mouse(w, right ? 0x205 : 0x202, 0, p);
            Application.DoEvents();
        }

        static void Drag(Control target, Point from, Point to)
        {
            Mouse(target, 0x201, 1, from);
            Mouse(target, 0x200, 1, to);
            target.Update();
            Mouse(target, 0x202, 0, to);
            Application.DoEvents();
        }

        static void GripArrow(SettingsWindow f, int row, Keys key)
        {
            var grip = Item(f, "grip" + row);
            Check(grip.Focus(), "grip focus");
            // Same WM_KEYDOWN delivered to this focused grip, including preview processing.
            var m = Message.Create(grip.Handle, 0x100, (IntPtr)key, (IntPtr)1);
            if (grip.PreProcessControlMessage(ref m) != PreProcessControlState.MessageProcessed)
                SendMessage(grip.Handle, m.Msg, m.WParam, m.LParam);
            Application.DoEvents();
        }

        static Guid[] Ids(Prefs p) => p.Bars.Select(b => b.Id).ToArray();

        static void CheckRows(Widget w, PreviewStore store, int count, string phase)
        {
            Stage(phase + " rows=" + count);
            var f = w.Dialog;
            var p = w.Options;
            Check(f != null && f.Visible && !f.Bounds.IntersectsWith(w.Bounds), phase + " overlap");
            Check(p.Bars.Count == count && Ids(p).Distinct().Count() == count, phase + " rows");
            Check(w.Size == PanelArt.SizeAt(w.Folded, Native.Dpi(w.Handle), count), phase + " size");
            Check(Item(f, "add").Enabled == (count < 10), phase + " ceiling");
            Check(f.Controls.Find("grip" + count, true).Length == 0, phase + " no ghost row");
            var saved = store.Load();
            Check(Ids(saved).SequenceEqual(Ids(p)) && saved.English == p.English &&
                saved.Background.ToArgb() == p.Background.ToArgb(), phase + " saved order and appearance");
            for (int i = 0; i < count; ++i)
            {
                var b = p.Bars[i];
                var disk = saved.Bars[i];
                Check(b.Google == disk.Google && b.Other == disk.Other && b.Weekly == disk.Weekly &&
                    b.Model == disk.Model, phase + " saved values " + i);
                Check(Item(f, "remove" + i).Enabled == (count > 1), phase + " minimum " + i);
                Check(((ComboBox)Item(f, "provider" + i)).SelectedIndex == (b.Google ? 1 : 0)
                    && ((ComboBox)Item(f, "period" + i)).SelectedIndex == (b.Weekly ? 1 : 0),
                    phase + " combo synchronization " + i);
                var model = (ComboBox)Item(f, "model" + i);
                if (b.Google)
                    Check(b.Model == "" ? model.SelectedIndex == (b.Other ? 1 : 0) :
                        model.Text == PanelArt.ModelTitle(b.Model), phase + " selected model " + i);
                Check(!String.IsNullOrWhiteSpace(w.RowHelp(i)), phase + " help " + i);
            }
        }

        static Rectangle[] Footer(SettingsWindow f)
        {
            var names = new[] { "add", "refresh", "language", "close", "exit" }
                .Concat(Enumerable.Range(0, 9).Select(i => "color" + i));
            var buttons = names.Select(n => Item(f, n)).ToArray();
            foreach (var button in buttons)
                Check(button.Visible && button.Parent == f && f.ClientRectangle.Contains(button.Bounds)
                    && !Item(f, "rows").Bounds.IntersectsWith(button.Bounds)
                    && !buttons.Any(other => button != other && button.Bounds.IntersectsWith(other.Bounds)),
                    "fixed controls: " + button.Name);
            return buttons.Select(b => b.Bounds).ToArray();
        }

        static void Snap(SettingsWindow f, string name)
        {
            var output = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "proof"));
            Directory.CreateDirectory(output);
            f.Refresh();
            using (var image = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                image.Save(Path.Combine(output, name + ".png"), ImageFormat.Png);
            }
        }

        static void Toggle(Widget w, PreviewStore store, int n)
        {
            var before = Ids(w.Options);
            Click(w, Mid(PanelArt.FoldAt(n - 1)));
            Check(w.Folded, "fold last row " + n);
            CheckRows(w, store, n, "folded " + n);
            Click(w, new Point(42, 13));
            Check(!w.Folded && before.SequenceEqual(Ids(w.Options)), "expand " + n);
            CheckRows(w, store, n, "expanded " + n);
        }

        static void Reorder(Widget w, PreviewStore store)
        {
            var f = w.Dialog;
            var original = Ids(w.Options);
            var first = Item(f, "grip0");
            var next = Item(f, "grip1");
            var drop = first.PointToClient(next.PointToScreen(new Point(next.Width / 2, next.Height - 3)));
            Stage("native settings drag");
            Drag(first, Mid(first.ClientRectangle), drop);
            Check(original.Reverse().SequenceEqual(Ids(w.Options)), "settings drag");
            CheckRows(w, store, 2, "settings drag");
            Stage("grip keyboard");
            GripArrow(f, 1, Keys.Up);
            Check(original.SequenceEqual(Ids(w.Options)), "settings keyboard");
            CheckRows(w, store, 2, "settings keyboard");
            // Exact handle-to-handle drops must be symmetric.
            Drag(first, Mid(first.ClientRectangle), first.PointToClient(next.PointToScreen(Mid(next.ClientRectangle))));
            Check(original.Reverse().SequenceEqual(Ids(w.Options)), "settings center down");
            Drag(next, Mid(next.ClientRectangle), next.PointToClient(first.PointToScreen(Mid(first.ClientRectangle))));
            Check(original.SequenceEqual(Ids(w.Options)), "settings center up");
            var start = w.Location;
            Stage("widget grip");
            Click(w, Mid(PanelArt.GripAt(0)));
            Check(!w.Folded && original.SequenceEqual(Ids(w.Options)), "grip click has no action");
            Drag(w, Mid(PanelArt.GripAt(0)), Mid(PanelArt.GripAt(1)));
            Check(!w.Folded && w.Location == start && original.Reverse().SequenceEqual(Ids(w.Options)),
                "widget grip distinct from fold and move");
            CheckRows(w, store, 2, "widget down");
            Drag(w, Mid(PanelArt.GripAt(1)), Mid(PanelArt.GripAt(0)));
            Check(!w.Folded && original.SequenceEqual(Ids(w.Options)), "widget up");
            CheckRows(w, store, 2, "widget up");
            var area = Screen.FromControl(w).WorkingArea;
            int dy = w.Top - area.Top > 14 ? -12 : 12;
            Stage("window move");
            Drag(w, new Point(110, 19), new Point(110, 19 + dy));
            Check(!w.Folded && w.Location != start && original.SequenceEqual(Ids(w.Options)), "body moves window only");
        }

        static Guid[] Exercise(Widget w, PreviewStore store)
        {
            w.Show();
            WaitFor(() => w.Visible && !w.Busy, "demo ready");
            Console.WriteLine("Window DPI: " + Native.Dpi(w.Handle));
            Click(w, new Point(110, 16), true);
            var f = w.Dialog;
            CheckRows(w, store, 2, "defaults");
            Footer(f);
            Snap(f, "settings-ko");
            Reorder(w, store);
            Toggle(w, store, 2);
            Stage("add and edit");
            Press(f, "add");
            Select(f, "provider2", 1);
            Select(f, "model2", 1);
            Select(f, "period2", 1);
            Check(w.Options.Bars[2].Google && w.Options.Bars[2].Other && w.Options.Bars[2].Weekly,
                "Google other weekly");
            Press(f, "add");
            Select(f, "provider3", 1);
            Select(f, "model3", 2);
            Check(w.Options.Bars[3].Model.Length > 0, "individual shared model");
            Press(f, "add");
            Select(f, "period4", 0);
            Check(!w.Options.Bars[4].Google && !w.Options.Bars[4].Weekly, "Codex 5h");
            Press(f, "language");
            Check(w.Options.English, "language");
            CheckRows(w, store, 5, "five");
            Footer(f);
            Snap(f, "settings-en");
            Toggle(w, store, 5);
            for (int i = 5; i < 10; ++i) Press(f, "add");
            CheckRows(w, store, 10, "ten");
            var prior = Ids(w.Options);
            Drag(w, Mid(PanelArt.GripAt(0)), Mid(PanelArt.GripAt(9)));
            Check(prior.Skip(1).Concat(prior.Take(1)).SequenceEqual(Ids(w.Options)), "first to last");
            CheckRows(w, store, 10, "ten dragged");
            Drag(w, Mid(PanelArt.GripAt(9)), Mid(PanelArt.FoldAt(0)));
            Check(prior.SequenceEqual(Ids(w.Options)), "last to first");
            var panel = (Panel)Item(f, "rows");
            var fixedBounds = Footer(f);
            panel.AutoScrollPosition = Point.Empty;
            Application.DoEvents();
            Stage("drag through scrolled list");
            var startGrip=Item(f,"grip0");
            var edge=panel.PointToScreen(new Point(70,panel.ClientSize.Height-4));
            DragEdge(startGrip,edge,Item(f,"row9"),panel);
            Check(prior.Skip(1).Concat(prior.Take(1)).SequenceEqual(Ids(w.Options)),"settings first to last");
            CheckRows(w,store,10,"auto-scroll");
            var endGrip=Item(f,"grip9");
            edge=panel.PointToScreen(new Point(70,4));
            DragEdge(endGrip,edge,Item(f,"row0"),panel);
            Check(prior.SequenceEqual(Ids(w.Options)),"settings last to first");
            int top = panel.AutoScrollPosition.Y;
            panel.AutoScrollPosition = new Point(0, panel.VerticalScroll.Maximum);
            Application.DoEvents();
            Check(panel.AutoScrollPosition.Y < top && fixedBounds.SequenceEqual(Footer(f)), "scroll and fixed footer");
            Check(panel.ClientRectangle.Contains(Item(f, "row9").Bounds), "last complete row visible");
            Select(f, "period6", 1);
            Select(f, "provider7", 1);
            Select(f, "model7", 1);
            Select(f, "provider8", 1);
            Select(f, "period8", 1);
            CheckRows(w, store, 10, "edit scrolled rows");
            Snap(f, "settings-ten");
            Toggle(w, store, 10);
            Stage("color and removal");
            for (int i = 0; i < 9; i++)
            {
                Press(f, "color" + i);
                Check(w.Options.Background.ToArgb() == Prefs.Palette[i].ToArgb(), "palette " + i);
            }
            Press(f, "language");
            for (int n = 10; n > 1; --n)
            {
                var before = Ids(w.Options);
                Press(f, "remove" + (n - 1));
                Check(before.Take(n - 1).SequenceEqual(Ids(w.Options)), "remove exactly one " + n);
            }
            CheckRows(w, store, 1, "one");
            Toggle(w, store, 1);
            WaitFor(() => !w.Busy && Item(f, "refresh").Enabled, "refresh ready");
            Press(f, "refresh");
            WaitFor(() => !w.Busy, "refresh");
            Press(f, "close");
            Check(w.Visible && !w.IsDisposed && (w.Dialog == null || !w.Dialog.Visible), "close settings only");
            Click(w, new Point(110, 16), true);
            Press(w.Dialog, "add");
            CheckRows(w, store, 2, "reopen");
            var retained = Ids(w.Options);
            Press(w.Dialog, "exit");
            WaitFor(() => w.IsDisposed, "widget exit");
            return retained;
        }

        [STAThread]
        static int Main()
        {
            try { return Run(); }
            catch (Exception error)
            {
                Console.WriteLine(error.GetType().Name + " " +
                    error.Message.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "[local]"));
                return 1;
            }
        }

        static int Run()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var store = new PreviewStore(dir);
                Check(store.Save(new Prefs()), "seed demo preferences");
                using (var exit = new AutoResetEvent(false))
                using (var refresh = new AutoResetEvent(false))
                {
                    Guid[] retained;
                    using (var first = new Widget(exit, refresh, store, true)) retained = Exercise(first, store);
                    using (var restarted = new Widget(exit, refresh, new PreviewStore(dir), true))
                    {
                        restarted.Show();
                        WaitFor(() => restarted.Visible && !restarted.Busy, "reopen saved demo");
                        Check(retained.SequenceEqual(Ids(restarted.Options)), "reopen ids");
                        Click(restarted, Mid(PanelArt.FoldAt(0)));
                        Check(restarted.Folded, "fold restart");
                        Click(restarted, new Point(40, 13), true);
                        CheckRows(restarted, store, 2, "folded reopen");
                        Press(restarted.Dialog, "exit");
                        WaitFor(() => restarted.IsDisposed, "folded exit");
                    }
                }
                Console.WriteLine("PASS settings: native drag x2, keyboard, 1/2/5/10 fold, scroll, footer, KO/EN, colors, restart, exit");
                return 0;
            }
            finally
            {
                File.Delete(Path.Combine(dir, "settings.json"));
                File.Delete(Path.Combine(dir, "settings.bak"));
                Directory.Delete(dir, false);
            }
        }
    }
}
#endif



