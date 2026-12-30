using System;
using System.Threading;
using System.Threading.Tasks;

namespace CodexWeeklyWidget
{
    // Only the UI thread touches slots and schedules. Worker threads return a
    // complete response, independent of which bars happen to be visible.
    internal sealed class SnapshotHub : IDisposable
    {
        readonly Provider openAI, google;
        bool disposed;

        internal SnapshotHub(bool demo, Func<CancellationToken,Sample[]> google = null,
            Func<CancellationToken,Sample[]> codex = null)
        {
            // Supplying a fixture for either reader also isolates the other reader.
#if WIDGET_OFFLINE_TEST
            if(!demo && google==null && codex==null)throw new InvalidOperationException("Supply test readers.");
#endif
            bool fixture = demo || google != null || codex != null;
            openAI = new Provider(2, codex ?? (fixture
                ? (Func<CancellationToken,Sample[]>)DemoCodex : AccountReader.ReadAll));
            this.google = new Provider(4, google ?? (fixture
                ? (Func<CancellationToken,Sample[]>)DemoGoogle : GoogleUsage.Read));
        }

        internal bool Busy => openAI.Busy || google.Busy;
        internal bool AccountBusy(bool google) => (google ? this.google : openAI).Busy;
        static int Index(BarSpec bar) => (bar.Google && bar.Other ? 2 : 0) + (bar.Weekly ? 1 : 0);

        internal void Sync(Prefs p, DateTimeOffset now)
        {
            if (disposed) return;
            int local = 0, cloud = 0;
            foreach (var bar in p.Bars)
            {
                int bit = 1 << Index(bar);
                if (bar.Google) cloud |= bit;
                else local |= bit;
            }
            openAI.Sync(local, now);
            google.Sync(cloud, now);
        }

        internal void Request(DateTimeOffset now)
        {
            if (disposed) return;
            openAI.Start();
            google.Start();
        }

        internal bool Tick(DateTimeOffset now)
        {
            // Both providers must advance, even when the first has changed.
            return !disposed && (openAI.Tick(now) | google.Tick(now));
        }

        internal Slot Get(BarSpec bar)
        {
            var slot = (bar.Google ? google : openAI).Slots[Index(bar)];
            if (String.IsNullOrEmpty(bar.Model)) return slot;
            if (!bar.Google)
                return bar.Model == "Codex" ? slot : Unmapped(slot);
            if (!GoogleUsage.ValidModel(bar.Model) || GoogleUsage.ListedInOther(bar.Model) != bar.Other)
                return Unmapped(slot);
            if (slot.Value.Status != "ok") return slot;
            return slot.Value.Models != null && Array.IndexOf(slot.Value.Models, bar.Model) >= 0
                ? slot : Unmapped(slot);
        }

        static Slot Unmapped(Slot source) => new Slot {
            Value = new Sample(null, source.Value.Seen, null, "unmapped")
        };

        static Sample[] DemoCodex(CancellationToken token)
        {
            var now = DateTimeOffset.UtcNow;
            return new[] { new Sample(86, now, now.AddHours(2), "ok", 3),
                new Sample(64, now, now.AddDays(6).AddMinutes(143), "ok", 3) };
        }

        static Sample[] DemoGoogle(CancellationToken token)
        {
            var now = DateTimeOffset.UtcNow;
            var samples = new[] { new Sample(92.4, now, now.AddMinutes(236)),
                new Sample(46, now, now.AddDays(2)), new Sample(31, now), new Sample(0, now) };
            var names = GoogleUsage.Catalog;
            samples[0].Models = samples[1].Models = Array.FindAll(names, n => !GoogleUsage.ListedInOther(n));
            samples[2].Models = samples[3].Models = Array.FindAll(names, GoogleUsage.ListedInOther);
            return samples;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            openAI.Sync(0, DateTimeOffset.UtcNow);
            google.Sync(0, DateTimeOffset.UtcNow);
            openAI.Drain(2200);
            google.Drain(1800);
        }

        sealed class Provider
        {
            internal readonly Slot[] Slots;
            readonly Func<CancellationToken,Sample[]> read;
            Task<Sample[]> pending;
            CancellationTokenSource stop;
            int mask;
            DateTimeOffset completed, due;
            internal bool Busy => pending != null;

            internal Provider(int count, Func<CancellationToken,Sample[]> read)
            {
                this.read = read;
                Slots = new Slot[count];
                for (int i = 0; i < count; i++) Slots[i] = new Slot();
            }

            internal void Sync(int next, DateTimeOffset now)
            {
                // Consume a completed account change before a visibility switch.
                Complete(now);
                if (next == mask) return;
                bool activating = mask == 0;
                mask = next;
                if (mask == 0)
                {
                    foreach (var slot in Slots)
                        if (!slot.Value.InvalidatesAccount) slot.DiscardReading(now);
                    due = DateTimeOffset.MinValue;
                    stop?.Cancel();
                }
                else if (activating) Start();
                else if (!Busy) Schedule();
            }

            internal bool Start()
            {
                if (mask == 0 || Busy) return false;
                stop = new CancellationTokenSource();
                var token = stop.Token;
                pending = Task.Run(() =>
                {
                    try { token.ThrowIfCancellationRequested(); return read(token); }
                    catch (Exception) { return null; }
                }, token);
                return true;
            }

            internal bool Tick(DateTimeOffset now)
            {
                bool changed = Complete(now);
                if (now >= due && Start()) changed = true;
                return changed;
            }

            void Schedule()
            {
                due = completed.AddSeconds(120);
                for (int i = 0; i < Slots.Length; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    var value = Slots[i].Value;
                    if (value.StateAt(completed) != "ok")
                    {
                        var retry = completed.AddSeconds(60);
                        if (retry < due) due = retry;
                    }
                    else if (value.Reset < due) due = value.Reset.Value;
                }
            }

            bool Complete(DateTimeOffset now)
            {
                if (!Busy || !pending.IsCompleted) return false;
                var samples = pending.Status == TaskStatus.RanToCompletion ? pending.Result : null;
                bool cancelled = stop.IsCancellationRequested;
                pending = null;
                stop.Dispose();
                stop = null;
                // A cancellation may race a logout notification. Never restore
                // an old percentage, and invalidate the entire provider together.
                var invalid = samples == null ? null : Array.Find(samples, s => s != null && s.InvalidatesAccount);
                if (invalid != null)
                    foreach (var slot in Slots) slot.SetAt(invalid, now);
                if (cancelled || mask == 0) return true;
                if (invalid == null)
                {
                    for (int i = 0; i < Slots.Length; i++)
                    {
                        var row = samples != null && samples.Length == Slots.Length ? samples[i] : null;
                        if (row == null) row = new Sample(null, now, null, "error");
                        else if (row.Status == "missing" || row.Status == "noWeek")
                            row = new Sample(null, row.Seen, null, "unsupported");
                        Slots[i].SetAt(row, now);
                    }
                }
                completed = now;
                Schedule();
                return true;
            }

            internal void Drain(int timeout)
            {
                if (!Busy) return;
                try { pending.Wait(timeout); } catch (AggregateException) { }
                stop.Dispose();
                stop = null;
                pending = null;
            }
        }
    }
}

