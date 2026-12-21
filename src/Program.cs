using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex 주간 한도 · 남은 초기화 횟수")]
[assembly: AssemblyProduct("Codex Weekly Widget Resets")]
[assembly: AssemblyDescription("로그인된 Codex 앱의 주간 한도와 초기화까지 남은 시간")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace CodexWeeklyWidget
{
    internal static class Program
    {
        const string Name = @"Local\CodexWeeklyWidget.Resets.8017a820-c916-4684-ad11-220276bea5e5";

        static bool Signal(string action)
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(Name + action, out signal)) return false;
            using (signal) return signal.Set();
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && String.Equals(args[0], "--exit", StringComparison.OrdinalIgnoreCase))
            {
                Signal(".Exit");
                return 0;
            }
            if (args.Length != 0) return 2;
            bool first;
            using (var single = new Mutex(false, Name, out first))
            {
                if (!first)
                {
                    Signal(".Refresh");
                    return 0;
                }
                using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Exit"))
                using (var refresh = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Refresh"))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var window = new Widget(exit, refresh)) Application.Run(window);
                }
            }
            return 0;
        }
    }
}
