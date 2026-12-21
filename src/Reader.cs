using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodexWeeklyWidget
{
    internal static class DesktopApp
    {
        const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
        const int InsufficientBuffer = 122;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names,
            ref uint length, IntPtr buffer);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetPackagePathByFullName(string fullName, ref uint length, [Out] StringBuilder path);

        // Resolve the installed package for this Windows user. Never execute a PATH or project override.
        public static string Find()
        {
            uint count = 0, length = 0;
            int result = GetPackagesByPackageFamily(Family, ref count, IntPtr.Zero, ref length, IntPtr.Zero);
            if (result != InsufficientBuffer || count == 0 || count > 512 || length > 262144) return null;
            IntPtr names = IntPtr.Zero, data = IntPtr.Zero;
            string best = null;
            Version newest = null;
            try
            {
                names = Marshal.AllocHGlobal(checked((int)count * IntPtr.Size));
                data = Marshal.AllocHGlobal(checked((int)length * 2));
                if (GetPackagesByPackageFamily(Family, ref count, names, ref length, data) != 0) return null;
                for (int i = 0; i < count; ++i)
                {
                    string full = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size));
                    string[] parts = full.Split('_');
                    Version version;
                    if (parts.Length < 5 || !Version.TryParse(parts[1], out version) ||
                        (newest != null && version <= newest)) continue;
                    uint size = 0;
                    if (GetPackagePathByFullName(full, ref size, null) != InsufficientBuffer ||
                        size == 0 || size > 32768) continue;
                    var path = new StringBuilder((int)size);
                    if (GetPackagePathByFullName(full, ref size, path) != 0) continue;
                    string exe = Path.Combine(path.ToString(), "app", "resources", "codex.exe");
                    if (File.Exists(exe))
                    {
                        best = exe;
                        newest = version;
                    }
                }
                return best;
            }
            finally
            {
                if (names != IntPtr.Zero) Marshal.FreeHGlobal(names);
                if (data != IntPtr.Zero) Marshal.FreeHGlobal(data);
            }
        }
    }

    internal static class Reader
    {
        const string Initialize =
            "{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"local_codex_weekly_widget\",\"title\":\"Codex Weekly Widget\",\"version\":\"1.0.0\"}}}";
        const string Ready = "{\"method\":\"initialized\"}";
        const string ReadLimits = "{\"id\":2,\"method\":\"account/rateLimits/read\"}";

        static Dictionary<string,object> Receive(StreamReader stream, int id)
        {
            for (int i = 0; i < 128; ++i)
            {
                string line = stream.ReadLine();
                if (line == null) return null;
                var packet = Protocol.Decode(line);
                if (packet != null && !packet.ContainsKey("method") && Protocol.Number(Protocol.Value(packet, "id")) == id)
                    return packet;
            }
            return null;
        }

        static void Stop(Process child)
        {
            try { if (!child.HasExited) child.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        static Quota Query(Process child, CancellationToken stop)
        {
            // UTF-8 without BOM, one request per line, on private pipes only.
            var stdin = new StreamWriter(child.StandardInput.BaseStream, new UTF8Encoding(false))
                { AutoFlush = true, NewLine = "\n" };
            stdin.WriteLine(Initialize);
            var hello = Receive(child.StandardOutput, 1);
            if (Protocol.Map(hello, "result") == null || Protocol.Value(hello, "error") != null)
                return Quota.Empty(State.Unavailable, DateTimeOffset.UtcNow);
            stop.ThrowIfCancellationRequested();
            stdin.WriteLine(Ready);
            stdin.WriteLine(ReadLimits);
            var answer = Receive(child.StandardOutput, 2);
            if (answer == null) return Quota.Empty(State.Unavailable, DateTimeOffset.UtcNow);
            return Protocol.Parse(answer, DateTimeOffset.UtcNow);
        }

        public static Quota Read(CancellationToken stop)
        {
            try
            {
                var path = DesktopApp.Find();
                if (path == null) return Quota.Empty(State.NoClient, DateTimeOffset.UtcNow);
                stop.ThrowIfCancellationRequested();
                var info = new ProcessStartInfo(path, "app-server --listen stdio://")
                {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetDirectoryName(path), RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
                };
                using (var child = new Process { StartInfo = info })
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
                {
                    if (!child.Start()) return Quota.Empty(State.Unavailable, DateTimeOffset.UtcNow);
                    limit.CancelAfter(TimeSpan.FromSeconds(20));
                    using (limit.Token.Register(() => Stop(child)))
                    {
                        try
                        {
                            // Drain diagnostics without saving, displaying or logging any of the stream.
                            child.BeginErrorReadLine();
                            var data = Query(child, limit.Token);
                            return limit.IsCancellationRequested ? Quota.Empty(State.Timeout, DateTimeOffset.UtcNow) : data;
                        }
                        catch (Exception)
                        {
                            return Quota.Empty(limit.IsCancellationRequested ? State.Timeout : State.Unavailable,
                                DateTimeOffset.UtcNow);
                        }
                        finally
                        {
                            try { child.StandardInput.Close(); } catch (Exception) { }
                            if (!child.WaitForExit(750))
                            {
                                Stop(child);
                                child.WaitForExit(750);
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                return Quota.Empty(State.Unavailable, DateTimeOffset.UtcNow);
            }
        }
    }
}
