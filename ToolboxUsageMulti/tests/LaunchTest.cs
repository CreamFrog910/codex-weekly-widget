using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace CodexWeeklyWidget
{
    // A disposable copy of the release binary. No CLI providers, shell changes,
    // login or existing instance control. Close only the window of our own PID.
    internal static class LaunchTest
    {
        delegate bool Visitor(IntPtr h,IntPtr ctx);
        [DllImport("user32.dll")]static extern bool EnumWindows(Visitor callback,IntPtr unused);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder title,int capacity);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Box box);
        [StructLayout(LayoutKind.Sequential)]struct Box {internal int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint PrivateExtractIcons(string path,int index,int w,int h,out IntPtr icon,out uint id,uint n,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }
        static IntPtr Find(int pid,bool capsule)
        {
            IntPtr result=IntPtr.Zero;
            EnumWindows((h,p)=>{
                int owner;
                GetWindowThreadProcessId(h,out owner);
                if(owner!=pid)return true;
                var title=new StringBuilder(120);
                GetWindowText(h,title,title.Capacity);
                if(title.ToString()!="Toolbox Usage Multi"+(capsule?" · Capsule":"")+" · DEMO")return true;
                result=h;
                return false;
            },IntPtr.Zero);
            return result;
        }
        static void Demo(string file,bool capsule,Size target)
        {
            string mutex=Program.Name+(capsule?".Capsule":"")+".Demo";
            Mutex existing;
            if(Mutex.TryOpenExisting(mutex,out existing))
            {
                existing.Dispose();
                throw new InvalidOperationException("Demo already open. Skipping launch.");
            }
            using(var child=new Process{StartInfo=new ProcessStartInfo(file,capsule?"--demo --capsule":"--demo"){
                WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false,CreateNoWindow=true}})
            {
                child.Start();
                try
                {
                    var clock=Stopwatch.StartNew();
                    IntPtr h=IntPtr.Zero;
                    while(clock.ElapsedMilliseconds<5000 && !child.HasExited &&
                        (h=Find(child.Id,capsule))==IntPtr.Zero)Thread.Sleep(20);
                    Box rect;
                    Check(h!=IntPtr.Zero,"Demo did not show");
                    Check(GetWindowRect(h,out rect) && rect.Right-rect.Left==target.Width && rect.Bottom-rect.Top==target.Height,"Demo dimensions");
                    Console.WriteLine("PASS release --demo{0} {1}x{2} at {3} dpi",capsule?" --capsule":"",target.Width,target.Height,Native.Dpi(h));
                }
                finally
                {
                    if(!child.HasExited)
                    {
                        var h=Find(child.Id,capsule);
                        if(h!=IntPtr.Zero)PostMessage(h,16,IntPtr.Zero,IntPtr.Zero);
                        if(!child.WaitForExit(4000))throw new InvalidOperationException("Close timeout");
                    }
                    Check(child.ExitCode==0,"Demo exit");
                }
            }
        }
        [STAThread]
        static int Main()
        {
            var dir=AppDomain.CurrentDomain.BaseDirectory;
            string root=Path.GetFullPath(Path.Combine(dir,".."));
            string work=Path.Combine(dir,"launch-"+Guid.NewGuid().ToString("N"));
            const string name="ToolboxUsageMulti.exe";
            string file=Path.Combine(work,name);
            try
            {
                Directory.CreateDirectory(work);
                File.Copy(Path.Combine(root,name),file);
                Check(FileVersionInfo.GetVersionInfo(file).FileVersion=="2.0.0.0","version");
                foreach(int n in new[]{16,20,24,32,40,48,60,64,72,80,96,120,128,160,192,256})
                {
                    uint id; IntPtr handle;
                    Check(PrivateExtractIcons(file,0,n,n,out handle,out id,1,0)==1 && handle!=IntPtr.Zero,"icon");
                    try
                    {
                        using(var icon=Icon.FromHandle(handle))
                        using(var b=icon.ToBitmap())
                        {
                            Check(b.Width==n && b.Height==n && b.GetPixel(0,0).A==0,"icon size and alpha");
                            if(n==128)b.Save(Path.Combine(root,"proof","icon.png"),ImageFormat.Png);
                        }
                    }
                    finally{DestroyIcon(handle);}
                }
                Demo(file,true,new Size(120,26));
                Check(!Directory.Exists(Path.Combine(work,"demo")),"capsule storage");
                Demo(file,false,new Size(258,112));
                var store=new PreviewStore(Path.Combine(work,"demo"));
                Check(File.Exists(Path.Combine(work,"demo","settings.json")),"isolated demo");
                var p=store.Load();
                while(p.Bars.Count<10)p.Bars.Add(new BarSpec{Weekly=true});
                Check(store.Save(p),"seed ten");
                Demo(file,false,new Size(258,512));
                Check(!Directory.Exists(Path.Combine(work,"data")),"no live storage");
                Console.WriteLine("PASS 16 embedded icon sizes, isolated demo, capsule, restart and exit");
                return 0;
            }
            catch(Exception e){Console.WriteLine(e.GetType().Name+" "+(e is InvalidOperationException?e.Message:"launch"));return 1;}
            finally
            {
                foreach(string f in new[]{"settings.json","settings.bak"})File.Delete(Path.Combine(work,"demo",f));
                if(Directory.Exists(Path.Combine(work,"demo")))Directory.Delete(Path.Combine(work,"demo"),false);
                File.Delete(file);
                Directory.Delete(work,false);
            }
        }
    }
}
