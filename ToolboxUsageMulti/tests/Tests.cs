#if WIDGET_OFFLINE_TEST
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace CodexWeeklyWidget
{
    internal static class Tests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new InvalidOperationException("FAIL " + step);
        }

        static Prefs Example(int count)
        {
            var p = new Prefs();
            p.Bars.Clear();
            for (int i = 0; i < count; i++)
            {
                int slot = i % 8;
                p.Bars.Add(new BarSpec {
                    Google = slot >= 2,
                    Weekly = (slot & 1) != 0,
                    Other = slot == 4 || slot == 5,
                    Model = slot == 6 ? "Gemini Neon" : slot == 7 ? "Gemini Helium" : ""
                });
            }
            return p;
        }

        static bool Same(Prefs a, Prefs b)
        {
            if (a.English != b.English || a.Background.ToArgb() != b.Background.ToArgb()
                || a.Bars.Count != b.Bars.Count) return false;
            for (int i = 0; i < a.Bars.Count; ++i)
            {
                var x = a.Bars[i];
                var y = b.Bars[i];
                if (x.Id != y.Id || x.Google != y.Google || x.Other != y.Other ||
                    x.Weekly != y.Weekly || x.Model != y.Model) return false;
            }
            return true;
        }

        static void Storage()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "store-" + Guid.NewGuid().ToString("N"));
            string primary = Path.Combine(dir, "settings.json"), backup = Path.Combine(dir, "settings.bak");
            Directory.CreateDirectory(dir);
            try
            {
                var store = new PreviewStore(dir);
                var fresh = store.Load();
                Check(fresh.Bars.Count == 2 && !fresh.Bars[0].Google && fresh.Bars[0].Weekly &&
                    fresh.Bars[1].Google && !fresh.Bars[1].Weekly && !fresh.Bars[1].Other &&
                    fresh.Bars[1].Model == "", "default Codex weekly + Gemini 5h");
                Check(Prefs.Palette.Length == 9 && Prefs.Palette.Distinct().Count() == 9, "nine backgrounds");
                foreach (int n in new[] { 1, 2, 5, 10 })
                {
                    var p = Example(n);
                    Check(p.Bars.All(b => b.Id != Guid.Empty) && p.Bars.Select(b => b.Id).Distinct().Count() == n,
                        "stable new ids " + n);
                    var copy = p.Copy();
                    copy.Bars[0].Weekly = !p.Bars[0].Weekly;
                    copy.Bars.RemoveAt(0);
                    Check(p.Bars.Count == n && !p.Bars[0].Weekly, "deep copy " + n);
                    p.Bars.Reverse();
                    for (int i = 0; i < Prefs.Palette.Length; i++)
                    {
                        p.English = (i & 1) != 0;
                        p.Background = Prefs.Palette[i];
                        Check(store.Save(p) && Same(p, new PreviewStore(dir).Load()), "round-trip " + n + "/" + i);
                    }
                }
                var expected = store.Load();
                Action<Prefs, string> reject = (bad, label) =>
                    Check(!store.Save(bad) && Same(expected, store.Load()), "reject without clobber: " + label);
                reject(Example(0), "zero");
                reject(Example(11), "eleven");
                var invalid = Example(2);
                invalid.Bars[1].Id = invalid.Bars[0].Id;
                reject(invalid, "duplicate id");
                invalid = Example(1);
                invalid.Bars[0].Id = Guid.Empty;
                reject(invalid, "empty id");
                invalid = Example(1);
                invalid.Bars[0].Other = true;
                reject(invalid, "wrong provider");
                invalid = Example(3);
                invalid.Bars[2].Model = "not-in-model-catalog";
                reject(invalid, "unknown model");
                invalid.Bars[2].Model = "Claude Opus 5.5";
                reject(invalid, "wrong pool");
                string good = File.ReadAllText(primary);
                File.WriteAllText(primary, good.Replace(expected.Bars[1].Id.ToString("N"), expected.Bars[0].Id.ToString("N")));
                Check(File.ReadAllText(primary) != good && Same(expected, store.Load()), "duplicate id on disk");
                File.WriteAllText(primary, "{");
                Check(Same(expected, new PreviewStore(dir).Load()), "malformed primary recovers latest mirror");
                File.WriteAllText(primary, new string('x', 1024 * 128));
                Check(Same(expected, store.Load()), "oversized primary recovers latest mirror");
                File.WriteAllText(backup, "[]");
                var safe = store.Load();
                Check(safe.Bars.Count == 2 && !safe.Bars[0].Google && safe.Bars[1].Google, "both damaged");
                Console.WriteLine("PASS store: 1/2/5/10, order/ids, 9 colors, deep copy, invalid writes, corrupt files");
            }
            finally
            {
                File.Delete(primary);
                File.Delete(backup);
                Directory.Delete(dir, false);
            }
        }

        static void Until(Func<bool> ready, string step)
        {
            var clock = Stopwatch.StartNew();
            while (!ready())
            {
                Check(clock.ElapsedMilliseconds < 5000, step);
                Thread.Sleep(4);
            }
        }

        static void Drain(SnapshotHub hub, DateTimeOffset at)
        {
            Until(() => { hub.Tick(at); return !hub.Busy; }, "snapshot completion");
            hub.Tick(at);
        }

        static void Shared()
        {
            int g = 0, c = 0;
            var now = DateTimeOffset.UtcNow;
            var p = Example(10);
            using (var gate = new ManualResetEventSlim(false))
            using (var hub = new SnapshotHub(false,
                token => {
                    Interlocked.Increment(ref g);
                    gate.Wait(token);
                    return new[] {
                        new Sample(92.4, now) { Models = new[] { "Gemini Neon" } },
                        new Sample(60, now) { Models = new[] { "Gemini Neon" } },
                        new Sample(0, now), new Sample(100, now)
                    };
                },
                token => {
                    Interlocked.Increment(ref c);
                    gate.Wait(token);
                    return new[] { new Sample(31, now), new Sample(64, now) };
                }))
            {
                hub.Sync(p, now);
                Until(() => Volatile.Read(ref g) == 1 && Volatile.Read(ref c) == 1, "both active");
                for (int i = 0; i < 10; i++)
                {
                    p.Bars.Reverse();
                    hub.Sync(p.Copy(), now);
                    hub.Request(now);
                    hub.Tick(now);
                }
                Check(hub.AccountBusy(true) && hub.AccountBusy(false), "both pending");
                gate.Set();
                Drain(hub, now);
                Check(g == 1 && c == 1, "no duplicate request while busy");
                double?[] expected = { 31, 64, 92.4, 60, 0, 100, 92.4, null, 31, 64 };
                for (int i = 0; i < expected.Length; i++)
                    Check(hub.Get(p.Bars[i]).Value.Remaining == expected[i], "mapped slot " + i);
                Check(hub.Get(p.Bars[7]).Value.Status == "unmapped", "unmapped does not inherit a group");
                for (int sec = 1; sec < 120; sec++) hub.Tick(now.AddSeconds(sec));
                Check(g == 1 && c == 1 && !hub.Busy, "no early periodic request");
                now = now.AddSeconds(121);
                Drain(hub, now);
                Check(g == 2 && c == 2, "one periodic request per provider");
                hub.Request(now);
                Drain(hub, now);
                Check(g == 3 && c == 3, "one manual request per provider");
                p.Bars.RemoveAll(b => b.Google);
                hub.Sync(p, now);
                now = now.AddSeconds(121);
                Drain(hub, now);
                Check(g == 3 && c == 4 && !hub.AccountBusy(true), "Google inactive");
                p = Example(8);
                p.Bars.RemoveAll(b => !b.Google);
                hub.Sync(p, now);
                Drain(hub, now);
                Check(g == 4 && c == 4, "enable only Google");
                hub.Request(now);
                Drain(hub, now);
                Check(g == 5 && c == 4 && !hub.AccountBusy(false), "Codex inactive");
                Console.WriteLine("PASS hub: 10 rows, 1 call/provider per cycle, 0 duplicates, mapper, active-only, manual/periodic");
            }
        }

        static void Switching()
        {
            int calls = 0, clouds = 0, active = 0, overlap = 0;
            var now = DateTimeOffset.UtcNow;
            var p = new Prefs();
            using (var started = new ManualResetEventSlim(false))
            using (var stopped = new ManualResetEventSlim(false))
            using (var release = new ManualResetEventSlim(false))
            using (var hub = new SnapshotHub(false,
                token => {
                    Interlocked.Increment(ref clouds);
                    return new[] { new Sample(78, now), new Sample(null, now, null, "missing"),
                        new Sample(23, now), new Sample(0, now) };
                },
                token => {
                    if (Interlocked.Increment(ref active) > 1) Interlocked.Increment(ref overlap);
                    try
                    {
                        if (Interlocked.Increment(ref calls) == 1)
                        {
                            started.Set();
                            if (token.WaitHandle.WaitOne(4000)) stopped.Set();
                            release.Wait(4000);
                            return new[] { new Sample(11, now), new Sample(51, now) };
                        }
                        return new[] { new Sample(22, now.AddSeconds(2)), new Sample(84, now.AddSeconds(2)) };
                    }
                    finally { Interlocked.Decrement(ref active); }
                }))
            {
                try
                {
                    hub.Sync(p, now);
                    Check(started.Wait(4000), "first provider read started");
                    var googleOnly = p.Copy();
                    googleOnly.Bars.RemoveAt(0);
                    hub.Sync(googleOnly, now.AddSeconds(1));
                    Check(stopped.Wait(4000), "hidden provider gets cancellation");
                    hub.Sync(p, now.AddSeconds(2));
                    Check(calls == 1 && !hub.Get(p.Bars[0]).Value.Remaining.HasValue, "late request kept isolated");
                }
                finally { release.Set(); }
                Drain(hub, now.AddSeconds(3));
                Check(calls == 2 && clouds == 1 && overlap == 0 && hub.Get(p.Bars[0]).Value.Remaining == 84
                    && hub.Get(p.Bars[1]).Value.Remaining == 78, "single fresh request after cancelled provider exits");
                var missing = hub.Get(new BarSpec { Google = true, Weekly = true }).Value;
                Check(missing.Status == "unsupported" && !missing.Remaining.HasValue, "missing window not zero");
                Console.WriteLine("PASS hub: cancel/reactivate while pending, late result discarded, other provider unaffected");
            }
        }

        static void TenIdenticalBars()
        {
            var p=new Prefs();
            p.Bars.Clear();
            for(int i=0;i<10;i++)p.Bars.Add(new BarSpec{Weekly=true});
            int count=0,unused=0;
            var now=DateTimeOffset.UtcNow;
            using(var hub=new SnapshotHub(false,
                t=>{ Interlocked.Increment(ref unused);return null; },
                t=>{
                    int n=Interlocked.Increment(ref count);
                    if(n==2)return new[]{new Sample(null,now,null,"changed"),new Sample(88,now)};
                    return new[]{new Sample(0,now),new Sample(64,now,now.AddSeconds(20),"ok",3)};
                }))
            {
                hub.Sync(p,now);
                Drain(hub,now);
                Check(count==1 && p.Bars.All(b=>Object.ReferenceEquals(hub.Get(p.Bars[0]),hub.Get(b))),"identical rows");
                p.Bars.Reverse();
                hub.Sync(p,now);
                now=now.AddSeconds(19);
                Drain(hub,now);
                Check(count==1,"no query on reordering");
                now=now.AddSeconds(1);
                Drain(hub,now);
                Check(count==2 && p.Bars.All(b=>hub.Get(b).Value.InvalidatesAccount &&
                    hub.Get(b).Value.Remaining==null && hub.Get(b).Value.Reset==null &&
                    hub.Get(b).Value.AvailableResets==null && hub.Get(b).Last==null),"reset and account transition");
                now=now.AddSeconds(60);
                Drain(hub,now);
                Check(count==3 && unused==0 && hub.Get(p.Bars[0]).Value.Remaining==64,"retry and recover");
                Check(hub.Get(p.Bars[0]).Value.StateAt(now.AddMinutes(5))=="expired","expiry");
                Console.WriteLine("PASS ten identical bars, single provider, reset, account invalidation, retry and expiry");
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length==2 && args[0]=="--fixture")return ProviderTests.Reply(args[1]);
            Storage();
            ProviderTests.Run();
            Shared();
            Switching();
            TenIdenticalBars();
            return 0;
        }
    }
}
#endif


