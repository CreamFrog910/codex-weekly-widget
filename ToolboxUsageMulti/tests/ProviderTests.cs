using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Reflection;
using System.Web.Script.Serialization;

namespace CodexWeeklyWidget
{
    internal static class ProviderTests
    {
        const string Five = "{\"windowDurationMins\":300,\"usedPercent\":100}";
        const string Week = "{\"windowDurationMins\":10080,\"usedPercent\":36}";
        static string Result(string first,string second)
        {
            return "{\"rateLimitsByLimitId\":{\"codex\":{\"primary\":"+first+",\"secondary\":"+second+
                "}},\"rateLimitResetCredits\":{\"availableCount\":3}}";
        }
        static Sample[] Read(string json) => AccountLimits.ParseAll(Protocol.Decode(json),DateTimeOffset.UtcNow);
        static void Assert(bool condition)
        {
            if(!condition)throw new InvalidOperationException("Provider contract mismatch");
        }

        internal static void Run()
        {
            GoogleTests.Run();
            var samples=Read(Result(Week,Five));
            Assert(samples[0].Remaining==0 && samples[1].Remaining==64 && samples[1].AvailableResets==3);
            samples=Read(Result(Five,"null"));
            Assert(samples[0].Status=="ok" && samples[1].Status=="unsupported");
            samples=Read(Result(Week,Week.Replace("36","48")));
            Assert(samples[1].Status=="error" && !samples[1].Remaining.HasValue);
            foreach(string bad in new[]{"101","-1","null","true","\"1\""})
            {
                samples=Read(Result(Week,Five.Replace("100",bad)));
                Assert(samples[0].Status=="error" && samples[1].Remaining==64);
            }
            var map=Result(Five,Week).Replace("\"codex\"","\"ignored\"");
            samples=Read("{\"rateLimits\":{\"primary\":"+Week+"},"+map.Substring(1));
            Assert(samples[0].Remaining==null && samples[1].Remaining==null);
            samples=Read("{\"rateLimits\":{\"primary\":"+Week+"}}");
            Assert(samples[1].Remaining==64 && samples[0].Status=="unsupported");
            foreach(string scenario in new[]{"ok","logout","changed"})
            {
                var info=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--fixture "+scenario);
                samples=AccountReader.ExchangeAll(info,CancellationToken.None,5000);
                if(scenario=="ok")Assert(samples[0].Remaining==0 && samples[1].Remaining==64);
                else foreach(var sample in samples)Assert(sample.Remaining==null && sample.AvailableResets==null &&
                    sample.Reset==null && sample.Status==(scenario=="logout"?"auth":"changed"));
            }
            Console.WriteLine("PASS Google groups, model membership, both Codex windows, auth changes and synthetic JSONL");
        }

        // Child fixture of the tests binary. The release never includes these handlers.
        internal static int Reply(string scenario)
        {
            bool Expect(string method) => (Protocol.Value(Protocol.Decode(Console.ReadLine()),"method") as string)==method;
            if(!Expect("initialize"))return 1;
            Console.WriteLine("{\"id\":1,\"result\":{}}");
            if(!Expect("initialized") || !Expect("account/rateLimits/read"))return 1;
            if(scenario!="ok")
                Console.WriteLine("{\"method\":\"account/updated\",\"params\":{\"authMode\":"+
                    (scenario=="logout"?"null":"\"chatgpt\"")+"}}");
            Console.WriteLine("{\"id\":2,\"result\":"+Result(Week,Five)+"}");
            return 0;
        }
    }
}
