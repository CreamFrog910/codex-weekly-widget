using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodexWeeklyWidget
{
    internal static class GoogleUsage
    {
        static Sample[] Empty(DateTimeOffset now, string state)
        {
            var result = new Sample[4];
            for (int i = 0; i < result.Length; i++) result[i] = new Sample(null, now, null, state);
            return result;
        }

        static Sample Bucket(Dictionary<string, object> item, DateTimeOffset now, bool required)
        {
            var invalid = new Sample(null, now, null, "error");
            object raw = Protocol.Value(item, "remaining_fraction");
            if (!(raw is decimal || raw is int || raw is long || raw is double)) return invalid;
            if (raw is decimal && ((decimal)raw < 0m || (decimal)raw > 1m)) return invalid;
            double fraction = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            if (!(fraction >= 0 && fraction <= 1)) return invalid;
            if (!required && !item.ContainsKey("reset_time")) return new Sample(fraction * 100, now);
            string stamp = Protocol.Value(item, "reset_time") as string;
            DateTimeOffset reset;
            if (stamp == null || stamp.EndsWith(".Z", StringComparison.Ordinal)) return invalid;
            // Preserve UTC precision up to a .NET tick, accepting nanosecond timestamps.
            if ((stamp.Length == 29 || stamp.Length == 30) && stamp[19] == '.' && stamp.EndsWith("Z", StringComparison.Ordinal))
            {
                for (int i = 27; i < stamp.Length - 1; i++)
                    if (stamp[i] < '0' || stamp[i] > '9') return invalid;
                stamp = stamp.Substring(0, 27) + "Z";
            }
            if (!DateTimeOffset.TryParseExact(stamp, new[] {
                "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"
            }, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out reset)) return invalid;
            if (reset <= now) return new Sample(null, now, reset, "expired");
            return new Sample(fraction * 100, now, reset);
        }

        // Gemini Carbon is the documented family label for these exact IDs.
        static readonly string[] CarbonIds = {
            "gemini-4-carbon-high", "gemini-4-carbon-medium", "gemini-4-carbon-low"
        };
        static readonly string[] GeminiNames = {
            "Gemini Neon", "Gemini Carbon", "Gemini Helium", "Gemini Hydrogen",
            "Orchestrator (Neon)", "Orchestrator (Carbon)"
        };
        static readonly string[] SharedNames = { "Claude Opus 5.5", "Claude Sonnet 5.5" };

        internal static string[] Catalog
        {
            get
            {
                var names = new List<string>(GeminiNames);
                names.AddRange(CarbonIds);
                names.AddRange(SharedNames);
                return names.ToArray();
            }
        }
        internal static bool ListedInOther(string name) => Array.IndexOf(SharedNames,name)>=0;

        internal static bool ValidModel(string name)
        {
            return Array.IndexOf(GeminiNames, name) >= 0 || Array.IndexOf(CarbonIds, name) >= 0 || ListedInOther(name);
        }

        static List<string> ModelList(string description, int start, HashSet<string> conflicts)
        {
            const string prefix = "Models within this group:";
            if (description == null || description.Length > 512 ||
                !description.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var models = new List<string>();
            bool valid = true;
            foreach (string part in description.Substring(prefix.Length).Split(','))
            {
                string name = part.Trim(' ');
                if (!ValidModel(name) || models.Contains(name)) valid = false;
                else if (start != (ListedInOther(name) ? 2 : 0))
                {
                    conflicts.Add(name);
                    if (name == "Gemini Carbon") conflicts.UnionWith(CarbonIds);
                    if (Array.IndexOf(CarbonIds, name) >= 0) conflicts.Add("Gemini Carbon");
                }
                else models.Add(name);
            }
            if (!valid) return null;
            if (models.Contains("Gemini Carbon"))
                foreach (string id in CarbonIds)
                    if (!models.Contains(id)) models.Add(id);
            return models;
        }

        internal static Sample[] Parse(string json, int exitCode, DateTimeOffset now)
        {
            var invalid = Empty(now, "error");
            if (exitCode != 0) return invalid;
            try
            {
                var root = Protocol.Decode(json);
                if ((Protocol.Value(root, "status") as string) != "SUCCESS") return invalid;
                var command = Protocol.Map(root, "command");
                if ((Protocol.Value(command, "name") as string) != "usage") return invalid;
                var groups = Protocol.Value(Protocol.Map(command, "data"), "groups") as object[];
                if (groups == null) return invalid;
                var result = Empty(now, "missing");
                var seen = new bool[2];
                var models = new List<string>[2];
                var conflicts = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in groups)
                {
                    var group = entry as Dictionary<string, object>;
                    string name = Protocol.Value(group, "name") as string;
                    int start = name == "Gemini Models" ? 0 : name == "Claude and GPT models" ? 2 : -1;
                    var listed = ModelList(Protocol.Value(group, "description") as string, start, conflicts);
                    if (start < 0) continue;
                    var buckets = Protocol.Value(group, "buckets") as object[];
                    if (seen[start / 2] || buckets == null)
                    {
                        result[start] = invalid[start];
                        result[start + 1] = invalid[start + 1];
                        seen[start / 2] = true;
                        continue;
                    }
                    seen[start / 2] = true;
                    models[start / 2] = listed;
                    var found = new bool[2];
                    foreach (var value in buckets)
                    {
                        var item = value as Dictionary<string, object>;
                        string label = Protocol.Value(item, "window") as string;
                        int slot = label == "5h" ? 0 : label == "weekly" ? 1 : -1;
                        if (slot < 0) continue;
                        int index = start + slot;
                        result[index] = found[slot] ? invalid[index] : Bucket(item, now, start == 0);
                        found[slot] = true;
                    }
                }
                // Keep the group quotas even if a model cannot be attributed safely.
                for (int i = 0; i < result.Length; i++)
                {
                    var listed = models[i / 2];
                    if (result[i].Status == "ok" && listed != null)
                        result[i].Models = listed.FindAll(name => !conflicts.Contains(name)).ToArray();
                }
                return result;
            }
            catch { return invalid; }
        }

        // The file stays locked against replacement until CreateProcess returns.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfoW
        {
            public uint Size;
            public string Path;
            public IntPtr Handle, Subject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size;
            public IntPtr Callback, Client;
            public uint UI, Revocation, Choice;
            public IntPtr File;
            public uint Action;
            public IntPtr State, URL;
            public uint Flags, Context;
            public IntPtr Signature;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr data, uint signer, int counter, uint index);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint index);

        internal static bool Trusted(FileStream file,string publisher="Google LLC")
        {
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var info = new FileInfoW { Size = (uint)Marshal.SizeOf(typeof(FileInfoW)),
                Path = file.Name, Handle = file.SafeFileHandle.DangerousGetHandle() };
            var data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                UI = 2, Choice = 1, Action = 1, Flags = 0x1000 | 0x10 }; // cache only, no online revocation
            data.File = Marshal.AllocHGlobal((int)info.Size);
            try
            {
                Marshal.StructureToPtr(info, data.File, false);
                try
                {
                    if (WinVerifyTrust(new IntPtr(-1), ref action, ref data) != 0 || data.State == IntPtr.Zero)
                        return false;
                    var provider = WTHelperProvDataFromStateData(data.State);
                    if (provider == IntPtr.Zero) return false;
                    var signer = WTHelperGetProvSignerFromChain(provider, 0, 0, 0);
                    if (signer == IntPtr.Zero) return false;
                    var cert = WTHelperGetProvCertFromChain(signer, 0);
                    if (cert == IntPtr.Zero) return false;
                    // CRYPT_PROVIDER_CERT starts with cbStruct followed by an aligned PCCERT_CONTEXT.
                    var context = Marshal.ReadIntPtr(cert, IntPtr.Size);
                    if (context == IntPtr.Zero) return false;
                    using (var leaf = new X509Certificate2(context))
                        return leaf.GetNameInfo(X509NameType.SimpleName, false) == publisher;
                }
                finally
                {
                    data.Action = 2;
                    if (data.State != IntPtr.Zero) WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                    Marshal.DestroyStructure(data.File, typeof(FileInfoW));
                }
            }
            finally { Marshal.FreeHGlobal(data.File); }
        }

        static string Drain(StreamReader reader, bool keep)
        {
            var chunk = new char[4096];
            var output = keep ? new StringBuilder() : null;
            try
            {
                int count;
                while ((count = reader.Read(chunk, 0, chunk.Length)) != 0)
                {
                    if (output == null) continue;
                    if (output.Length + count > 1024 * 1024) output = null;
                    else output.Append(chunk, 0, count);
                }
                return output == null ? null : output.ToString();
            }
            catch { return null; }
        }

        internal static Sample[] Read(CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    @"AppData\Local\agy\bin\agy.exe");
                if (!Path.IsPathRooted(path) || !File.Exists(path)) return Empty(DateTimeOffset.UtcNow, "noClient");
                using (var child = new Process())
                {
                    child.StartInfo = new ProcessStartInfo(path, "usage --json") {
                        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(path),
                        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                        StandardOutputEncoding = new UTF8Encoding(false, true)
                    };
                    using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (!Trusted(file)) return Empty(DateTimeOffset.UtcNow, "error");
                        token.ThrowIfCancellationRequested();
                        if (!child.Start()) return Empty(DateTimeOffset.UtcNow, "error");
                    }
                    try
                    {
                        var timer = Stopwatch.StartNew();
                        child.StandardInput.Close();
                        var stdout = child.StandardOutput;
                        var stderr = child.StandardError;
                        var output = Task.Run(() => Drain(stdout, true));
                        var errors = Task.Run(() => Drain(stderr, false));
                        while (!child.WaitForExit(50))
                        {
                            token.ThrowIfCancellationRequested();
                            if (timer.ElapsedMilliseconds >= 10000) throw new TimeoutException();
                        }
                        token.ThrowIfCancellationRequested();
                        int left = Math.Max(0, 10000 - (int)timer.ElapsedMilliseconds);
                        if (!Task.WaitAll(new Task[] { output, errors }, left, token)) throw new TimeoutException();
                        return Parse(output.Result, child.ExitCode, DateTimeOffset.UtcNow);
                    }
                    finally
                    {
                        if (!child.HasExited) { child.Kill(); child.WaitForExit(500); }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { return Empty(DateTimeOffset.UtcNow, "error"); }
        }
    }
}
