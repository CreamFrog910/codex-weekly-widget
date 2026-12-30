using System;
using System.Reflection;
using System.IO;
using System.Threading;
using System.Windows.Forms;
[assembly: AssemblyTitle("Toolbox Usage Multi")]
[assembly: AssemblyProduct("Toolbox Usage Multi")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace CodexWeeklyWidget
{
    internal static class Program
    {
        internal const string Name = @"Local\ToolboxUsageMulti.638e112b-a01e-4c30-bc0d-070be6d25340";
        static void Signal(string name)
        {
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(name, out signal))
                using (signal) signal.Set();
        }

        internal static void IsolateTest()
        {
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            Environment.SetEnvironmentVariable("TMP",dir);
            Environment.SetEnvironmentVariable("TEMP",dir);
            foreach(string key in new[]{"WIDGET_TEST_FRAME","WIDGET_SETTINGS_PROOF","WIDGET_TEST_PERIOD","WIDGET_FOLD_INPUT"})
                Environment.SetEnvironmentVariable(key,null);
        }
        [STAThread]
        static int Main(string[] args)
        {
            bool demo = Array.IndexOf(args,"--demo") >= 0;
            bool quit = Array.IndexOf(args,"--exit") >= 0;
            bool capsule = Array.IndexOf(args,"--capsule") >= 0;
            if (args.Length != (demo ? 1 : 0) + (quit ? 1 : 0) + (capsule ? 1 : 0)) return 2;
            string name = Name + (capsule ? ".Capsule" : "") + (demo ? ".Demo" : ".Live");
            if (quit) { Signal(name+".Exit"); return 0; }
            bool first;
            using (var single = new Mutex(false,name,out first))
            {
                if (!first) { if(!capsule) Signal(name+".Refresh"); return 0; }
                using (var exit = new EventWaitHandle(false,EventResetMode.AutoReset,name+".Exit"))
                using (var refresh = new EventWaitHandle(false,EventResetMode.AutoReset,name+".Refresh"))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    var store = capsule ? null : new PreviewStore(
                        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, demo ? "demo" : "data"));
                    using (var window = new Widget(exit,refresh,store,demo,capsule:capsule))
                        Application.Run(window);
                }
            }
            return 0;
        }
    }
}



