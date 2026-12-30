using System;

namespace CodexWeeklyWidget
{
    internal static class GoogleTests
    {
        static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        const string Gemini = "Gemini Models";
        const string Shared = "Claude and GPT models";
        const string Reset = "2026-01-01T01:00:00Z";

        static string Bucket(string window, string fraction, string reset = Reset)
        {
            return "{\"window\":\"" + window + "\",\"remaining_fraction\":" + fraction +
                (reset == null ? "" : ",\"reset_time\":\"" + reset + "\"") + "}";
        }
        static string Group(string name, params string[] buckets)
        {
            return "{\"name\":\"" + name + "\",\"buckets\":[" + String.Join(",", buckets) + "]}";
        }
        static string Envelope(params string[] groups)
        {
            return "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
                String.Join(",", groups) + "]}}}";
        }
        static Sample[] Read(params string[] groups)
        {
            return GoogleUsage.Parse(Envelope(groups), 0, Now);
        }
        static void Check(bool pass)
        {
            if (!pass) throw new InvalidOperationException("Google usage fixture failed");
        }
        static void Absent(Sample sample, string state)
        {
            Check(sample.Remaining == null && sample.Status == state);
        }
        static string Described(string group, string description)
        {
            return "{\"description\":\"" + description + "\"," + group.Substring(1);
        }
        static void Carbon(Sample sample, bool expected)
        {
            foreach (string id in new[] { "gemini-4-carbon-high", "gemini-4-carbon-medium", "gemini-4-carbon-low" })
            {
                Check(GoogleUsage.ValidModel(id) && !GoogleUsage.ListedInOther(id));
                Check(Array.FindAll(GoogleUsage.Catalog, name => name == id).Length == 1);
                Check(Array.FindAll(sample.Models, name => name == id).Length == (expected ? 1 : 0));
            }
        }
        static void GroupModels(string first, string second)
        {
            const string prefix = "Models within this group:";
            const string exact = "gemini-4-carbon-high";
            string[] names = { "Gemini Neon", "Gemini Carbon", "Gemini Helium", "Gemini Hydrogen",
                "Orchestrator (Neon)", "Orchestrator (Carbon)", "Claude Opus 5.5", "Claude Sonnet 5.5" };
            foreach (string name in names) Check(GoogleUsage.ValidModel(name));
            Check(GoogleUsage.ValidModel(exact));
            foreach (string bad in new[] { null, "", "Gemini", "Gemini Carbon ", "Gemini carbon",
                "Gemini Carbon\n", "gemini-4-carbon", "Gemini Carbon High", "GPT" })
                Check(!GoogleUsage.ValidModel(bad));

            var gemini = Described(first, prefix + " " + String.Join(", ", names, 0, 6));
            var shared = Described(second, prefix + " " + String.Join(", ", names, 6, 2));
            var samples = Read(shared, gemini);
            for (int i = 0; i < samples.Length; i++)
            {
                var listed = samples[i].Models;
                Check(listed.Length == (i < 2 ? 9 : 2));
                for (int j = 0; j < (i < 2 ? 6 : 2); j++) Check(listed[j] == names[(i < 2 ? 0 : 6) + j]);
                Carbon(samples[i], i < 2);
            }
            var explicitId = Read(Described(first, prefix + "  " + exact + " , Gemini Carbon "), shared);
            Check(explicitId[0].Models.Length == 4 && explicitId[1].Models[0] == exact);
            Carbon(explicitId[0], true);
            var idOnly = Read(Described(first, prefix + " " + exact));
            Check(idOnly[0].Models.Length == 1 && idOnly[0].Models[0] == exact);
            var family = Described(Group(Gemini, Bucket("5h", "0.23"), Bucket("weekly", "0.74")), prefix + " Gemini Carbon");
            foreach (var independent in new[] { Read(family), Read(family, second), Read(family, shared, shared),
                Read(family, Described(second, "other")), Read(Group("Other"), family) })
            {
                Carbon(independent[0], true);
                Carbon(independent[1], true);
                Check(independent[0].Remaining == 23 && independent[1].Remaining == 74);
            }
            Check(Read(shared)[2].Models.Length == 2 && Read(first, shared)[3].Models.Length == 2);
            Carbon(Read(first, shared)[0], false);
            Carbon(Read(gemini, gemini, shared)[1], false);
            Check(Read(gemini, gemini, shared)[2].Models.Length == 2);
            var conflict = Read(gemini, Described(second, prefix + " Gemini Carbon, Claude Opus 5.5"));
            Carbon(conflict[0], false);
            Carbon(conflict[1], false);
            Check(Array.IndexOf(conflict[0].Models, "Gemini Neon") >= 0 && conflict[2].Models.Length == 1);
            var one = Read(gemini, Described(second, prefix + " " + exact));
            Check(Array.IndexOf(one[0].Models, exact) < 0 && Array.IndexOf(one[0].Models, "gemini-4-carbon-low") >= 0);
            Carbon(Read(gemini, Described(second, prefix + " Gemini Neon"))[0], true);
            Carbon(Read(Described(first, prefix + " Orchestrator (Carbon)"))[0], false);
            Carbon(Read(Described(Group(Gemini, Bucket("weekly", "1")), prefix + " Gemini Carbon"))[0], false);
            Carbon(Read(Described(Group(Gemini, Bucket("5h", "1", "2026-01-01T00:00:00Z")), prefix + " Gemini Carbon"))[0], false);
            foreach (string bad in new[] { "", "Gemini Neon", "Gemini Neon, Gemini Neon", "Gemini Neon,",
                "Gemini Neon, Future Name", "Gemini Neon\\n", "gemini-4-carbon-High", "gemini-4-carbon-high-extra",
                "gemini-4-carbon-med", "gemini-4-carbon-LOW", "Gemini Carbon High", "Gemini Carbon, Gemini Carbon" })
            {
                string description = bad == "Gemini Neon" ? bad : prefix + " " + bad;
                var malformed = Described(first, description);
                Check(Read(malformed, shared)[0].Models.Length == 0 && Read(malformed, shared)[2].Models.Length == 2);
                Check(Read(malformed, shared)[0].Remaining == 25);
            }
            var partial = Read(Described(Group(Gemini, Bucket("5h", "0.2")), prefix + " Gemini Neon"), shared);
            Check(partial[0].Models.Length == 1 && partial[1].Models.Length == 0);
        }

        internal static void Run()
        {
            string five = Bucket("5h", "0.25"), week = Bucket("weekly", "1");
            string first = Group(Gemini, week, five);
            string second = Group(Shared, Bucket("weekly", "0", null), Bucket("5h", "0.5", null));
            var result = Read(second, Group("Other", week), first);
            GroupModels(first, second);
            Check(result.Length == 4 && result[0].Remaining == 25 && result[1].Remaining == 100 &&
                result[2].Remaining == 50 && result[3].Remaining == 0);
            Check(result[0].Seen == Now && result[0].Reset == Now.AddHours(1) && !result[2].Reset.HasValue);
            foreach (Sample s in result) Check(s.Status == "ok");

            Absent(Read(first)[2], "missing");
            Absent(Read(Group(Gemini, week))[0], "missing");
            Absent(Read(Group("Gemini", five))[0], "missing");
            Absent(Read(Group(Gemini, five.Replace("\"window\"", "\"name\"")))[0], "missing");
            Absent(Read(Group(Gemini, Bucket("5H", "1")))[0], "missing");
            Absent(Read(first, first)[1], "error");
            var duplicate = Read(Group(Gemini, five, Bucket("5h", "0.8"), week));
            Absent(duplicate[0], "error");
            Check(duplicate[1].Remaining == 100);
            foreach (var raw in new[] { "null", "true", "\"0.5\"", "-0.01", "1.01", "{}", "[]" })
                Absent(Read(Group(Gemini, Bucket("weekly", raw)))[1], "error");
            foreach (var stamp in new[] { null, "", "2026-01-01T02:00:00", "2026-02-31T01:00:00Z",
                "2026-01-01T02:00:00+01:00", "2026-01-01T02:00:00.Z" })
                Absent(Read(Group(Gemini, Bucket("weekly", "0.1", stamp)))[1], "error");
            Absent(Read(Group(Gemini, Bucket("5h", "1", "2026-01-01T00:00:00Z")))[0], "expired");
            Check(Read(Group(Gemini, Bucket("5h", "1", "2026-01-01T00:00:00.001Z")))[0].Remaining == 100);
            Check(Read(Group(Gemini, Bucket("5h", "1", "2026-01-01T00:00:00.001000000Z")))[0].Remaining == 100);
            string good = Envelope(first);
            foreach (var bad in new[] { null, "", "{", "{}", good.Replace("SUCCESS", "ERROR"),
                good.Replace("usage", "other"), good.Replace("command", "result"), good.Replace("groups", "other") })
                Absent(GoogleUsage.Parse(bad, 0, Now)[0], "error");
            Absent(GoogleUsage.Parse(good, 1, Now)[0], "error");
        }
    }
}
