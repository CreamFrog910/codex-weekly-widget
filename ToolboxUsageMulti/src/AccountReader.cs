using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodexWeeklyWidget
{
    internal static class AccountReader
    {
        const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
        const int MoreData = 122;
        const int MaxMs = 20000;
        const string Initialize = "{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"toolbox_usage_multi\",\"title\":\"Toolbox Usage Multi\",\"version\":\"2.0.0\"}}}";
        const string Ready = "{\"method\":\"initialized\"}";
        const string Limits = "{\"id\":2,\"method\":\"account/rateLimits/read\"}";
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names,
            ref uint length, IntPtr buffer);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetPackagePathByFullName(string name, ref uint length, StringBuilder buffer);

        static string RegisteredPath()
        {
            uint count = 0, length = 0;
            if (GetPackagesByPackageFamily(Family, ref count, IntPtr.Zero, ref length, IntPtr.Zero) != MoreData ||
                count == 0 || count > 512 || length == 0 || length > 262144) return null;
            IntPtr names = IntPtr.Zero, data = IntPtr.Zero;
            try
            {
                names = Marshal.AllocHGlobal((int)count * IntPtr.Size);
                data = Marshal.AllocHGlobal((int)length * 2);
                if (GetPackagesByPackageFamily(Family, ref count, names, ref length, data) != 0) return null;
                string best = null;
                Version newest = null;
                for (int i = 0; i < count; i++)
                {
                    string full = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size));
                    var parts = full.Split('_');
                    Version version;
                    if (parts.Length != 5 || parts[0] + "_" + parts[4] != Family || parts[3] != "" ||
                        !Version.TryParse(parts[1], out version) || (newest != null && version <= newest)) continue;
                    uint size = 0;
                    if (GetPackagePathByFullName(full, ref size, null) != MoreData || size == 0 || size > 32768) continue;
                    var path = new StringBuilder((int)size);
                    if (GetPackagePathByFullName(full, ref size, path) != 0) continue;
                    string file = Path.Combine(path.ToString(), "app", "resources", "codex.exe");
                    if (!LocalFile(file) || !File.Exists(file)) continue;
                    newest = version;
                    best = file;
                }
                return best;
            }
            finally
            {
                Marshal.FreeHGlobal(data);
                Marshal.FreeHGlobal(names);
            }
        }

        static bool LocalFile(string file) => !String.IsNullOrEmpty(file) && file.Length > 3 &&
            Char.IsLetter(file[0]) && file[1] == ':' && file[2] == '\\' && Path.GetFullPath(file) == file;

        static FileStream OpenTrusted(out string path)
        {
            path = null;
            FileStream file = null;
            try
            {
                path = RegisteredPath();
                if (path == null) return null;
                file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (GoogleUsage.Trusted(file, "OpenAI OpCo, LLC")) return file;
            }
            catch (Exception) { path = null; }
            file?.Dispose();
            return null;
        }

        internal static string TrustedPath()
        {
            try
            {
                string path;
                using (var file = OpenTrusted(out path)) return file == null ? null : path;
            }
            catch (Exception) { return null; }
        }

        static Sample Fail(string status) => new Sample(null, DateTimeOffset.UtcNow, null, status);

        static Sample[] Both(Sample failure) => new[] { failure, failure };

        internal static Sample[] ReadAll(CancellationToken token)
        {
            return Timed(token, MaxMs, stop =>
            {
                string path;
                using (var file = OpenTrusted(out path))
                {
                    if (file == null) return Both(Fail("noClient"));
                    stop.ThrowIfCancellationRequested();
                    var start = new ProcessStartInfo(path, "app-server --listen stdio://")
                    {
                        WorkingDirectory = Path.GetDirectoryName(path)
                    };
                    return Run(start, stop);
                }
            });
        }

#if WIDGET_OFFLINE_TEST
        // In-process fixture seam. The production entry point never takes a path,
        // command line, environment override or transport from widget arguments.
        internal static Sample[] ExchangeAll(ProcessStartInfo start, CancellationToken token, int timeoutMs)
            => Timed(token, timeoutMs, stop => Run(start, stop));

#endif
        static Sample[] Timed(CancellationToken token, int timeoutMs, Func<CancellationToken, Sample[]> work)
        {
            if (token.IsCancellationRequested || timeoutMs <= 0) return Both(Fail("timeout"));
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                var stop = deadline.Token;
                deadline.CancelAfter(Math.Min(timeoutMs, MaxMs));
                var job = Task.Factory.StartNew(() =>
                {
                    try { stop.ThrowIfCancellationRequested(); return work(stop); }
                    catch (OperationCanceledException) { return Both(Fail("timeout")); }
                    catch (Exception) { return Both(Fail("unavailable")); }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                try
                {
                    job.Wait(stop);
                    if(!stop.IsCancellationRequested || job.Result[0].InvalidatesAccount)return job.Result;
                    return Both(Fail("timeout"));
                }
                catch (OperationCanceledException)
                {
                    // Give the registered child cancellation time to finish before
                    // releasing the linked token or allowing another request.
                    if(job.Wait(750) && job.Result[0].InvalidatesAccount)return job.Result;
                    return Both(Fail("timeout"));
                }
            }
        }

        static void Stop(Process child)
        {
            try { if (!child.HasExited) child.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        static Sample Receive(StreamReader stream, int expected, CancellationToken token, out object result)
        {
            result = null;
            int budget = 1024 * 1024;
            for (int i = 0; i < 128; ++i)
            {
                token.ThrowIfCancellationRequested();
                var line = new StringBuilder();
                for (;;)
                {
                    if (--budget < 0) return Fail("error");
                    int c = stream.Read();
                    if (c < 0) return Fail("unavailable");
                    if (c == '\n') break;
                    line.Append((char)c);
                }
                var packet = new JsonLine(line.ToString()).Packet();
                // After the read is sent, an account transition invalidates its
                // pending result. Do not wait for or apply the old account's data.
                if (expected == 2 && Protocol.Value(packet, "id") == null &&
                    (Protocol.Value(packet, "method") as string) == "account/updated")
                {
                    var parameters = Protocol.Map(packet, "params");
                    object mode;
                    bool signedOut = parameters != null && parameters.TryGetValue("authMode", out mode) && mode == null;
                    return Fail(signedOut ? "auth" : "changed");
                }
                if (packet.ContainsKey("method") || Protocol.Number(Protocol.Value(packet, "id")) != expected) continue;
                if (packet.ContainsKey("jsonrpc") && Protocol.Value(packet, "jsonrpc") as string != "2.0")
                    return Fail("error");
                if (packet.ContainsKey("error"))
                {
                    if (packet.ContainsKey("result")) return Fail("error");
                    var error = Protocol.Map(packet, "error");
                    bool auth = Protocol.Number(Protocol.Value(error, "code")) == 403 ||
                        Protocol.Failure(error) == State.SignIn;
                    return Fail(auth ? "auth" : "error");
                }
                result = Protocol.Map(packet, "result");
                return result == null ? Fail("error") : null;
            }
            return Fail("unavailable");
        }

        // Parse the bounded JSONL record without JavaScript extensions, type
        // metadata, duplicate keys or the coercion of quoted numbers.
        sealed class JsonLine
        {
            readonly string text;
            int pos, items;
            internal JsonLine(string text) { this.text = text; }
            char Current => pos < text.Length ? text[pos] : '\0';
            bool Take(char c) { if (Current != c) return false; pos++; return true; }
            void Require(char c) { if (!Take(c)) throw new FormatException(); }
            void Space() { while (Current == ' ' || Current == '\t' || Current == '\r') pos++; }
            internal Dictionary<string, object> Packet()
            {
                var value = Value(0) as Dictionary<string, object>;
                Space();
                if (value == null || pos != text.Length) throw new FormatException();
                return value;
            }
            object Value(int depth)
            {
                if (depth > 48 || ++items > 65536) throw new FormatException();
                Space();
                if (Take('{'))
                {
                    var map = new Dictionary<string, object>(StringComparer.Ordinal);
                    Space();
                    if (Take('}')) return map;
                    do
                    {
                        Space();
                        string key = Quoted();
                        if (map.ContainsKey(key)) throw new FormatException();
                        Space();
                        Require(':');
                        map.Add(key, Value(depth + 1));
                        Space();
                    } while (Take(','));
                    Require('}');
                    return map;
                }
                if (Take('['))
                {
                    var values = new List<object>();
                    Space();
                    if (Take(']')) return values.ToArray();
                    do { values.Add(Value(depth + 1)); Space(); } while (Take(','));
                    Require(']');
                    return values.ToArray();
                }
                if (Current == '"') return Quoted();
                if (Current == 't') { Literal("true"); return true; }
                if (Current == 'f') { Literal("false"); return false; }
                if (Current == 'n') { Literal("null"); return null; }
                return Numeric();
            }
            void Literal(string word) { foreach (char c in word) Require(c); }
            string Quoted()
            {
                Require('"');
                var s = new StringBuilder();
                while (!Take('"'))
                {
                    if (Current < 32) throw new FormatException();
                    char c = text[pos++];
                    if (c == '\\')
                    {
                        if (Take('u'))
                        {
                            ushort code;
                            if (pos + 4 > text.Length || !UInt16.TryParse(text.Substring(pos, 4),
                                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
                                throw new FormatException();
                            pos += 4;
                            c = (char)code;
                        }
                        else
                        {
                            int i = "\"\\/bfnrt".IndexOf(Current);
                            if (i < 0) throw new FormatException();
                            c = "\"\\/\b\f\n\r\t"[i];
                            pos++;
                        }
                    }
                    if (Char.IsLowSurrogate(c) != (s.Length > 0 && Char.IsHighSurrogate(s[s.Length - 1])))
                        throw new FormatException();
                    s.Append(c);
                }
                if (s.Length > 0 && Char.IsHighSurrogate(s[s.Length - 1])) throw new FormatException();
                return s.ToString();
            }
            void Digits()
            {
                int start = pos;
                while (Current >= '0' && Current <= '9') pos++;
                if (pos == start) throw new FormatException();
            }
            object Numeric()
            {
                int start = pos;
                Take('-');
                if (!Take('0')) Digits();
                bool floating = Take('.');
                if (floating) Digits();
                if (Take('e') || Take('E'))
                {
                    floating = true;
                    if (!Take('-')) Take('+');
                    Digits();
                }
                string value = text.Substring(start, pos - start);
                if (floating)
                {
                    double d;
                    if (!Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ||
                        Double.IsInfinity(d) || Double.IsNaN(d)) throw new FormatException();
                    return d;
                }
                long n;
                if (!Int64.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n))
                    throw new FormatException();
                if (n >= Int32.MinValue && n <= Int32.MaxValue) return (int)n;
                return n;
            }
        }

        static Sample[] Run(ProcessStartInfo start, CancellationToken stop)
        {
            if (start == null || !LocalFile(start.FileName)) return Both(Fail("unavailable"));
            start.CreateNoWindow = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
            start.UseShellExecute = false;
            start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
            start.StandardOutputEncoding = Utf8;
            using (var child = new Process { StartInfo = start })
            {
                stop.ThrowIfCancellationRequested();
                if (!child.Start()) return Both(Fail("unavailable"));
                try
                {
                    using (stop.Register(() => Stop(child)))
                    {
                        // Never collect diagnostics or echo protocol data.
                        child.StandardError.BaseStream.CopyToAsync(Stream.Null)
                            .ContinueWith(t => t.Exception.Handle(e => true), TaskContinuationOptions.OnlyOnFaulted);
                        using (var input = new StreamWriter(child.StandardInput.BaseStream, Utf8, 1024, true)
                            { AutoFlush = true, NewLine = "\n" })
                        using (var output = new StreamReader(child.StandardOutput.BaseStream, Utf8, false, 4096, true))
                        {
                            stop.ThrowIfCancellationRequested();
                            input.WriteLine(Initialize);
                            object result;
                            var error = Receive(output, 1, stop, out result);
                            if (error != null) return Both(error);
                            stop.ThrowIfCancellationRequested();
                            input.WriteLine(Ready);
                            stop.ThrowIfCancellationRequested();
                            input.WriteLine(Limits);
                            error = Receive(output, 2, stop, out result);
                            if (error != null) return Both(error);
                            return AccountLimits.ParseAll(result, DateTimeOffset.UtcNow);
                        }
                    }
                }
                catch (DecoderFallbackException) { return Both(Fail("error")); }
                catch (FormatException) { return Both(Fail("error")); }
                finally
                {
                    try { child.StandardInput.BaseStream.Close(); } catch (Exception) { }
                    if (stop.IsCancellationRequested || !child.WaitForExit(250))
                    {
                        Stop(child);
                        child.WaitForExit(250);
                    }
                }
            }
        }
    }
}

