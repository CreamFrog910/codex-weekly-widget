using System;
using System.Collections.Generic;

namespace CodexWeeklyWidget
{
    // Both slots are projections of a single response, never positional guesses.
    internal static class AccountLimits
    {
        internal static Sample[] ParseAll(object result, DateTimeOffset now)
        {
            var data = result as Dictionary<string, object>;
            return new[] {
                Window(data, now, Quota.FiveHourMinutes),
                Window(data, now, Quota.WeeklyMinutes)
            };
        }

        static Sample Window(Dictionary<string, object> result, DateTimeOffset now, int minutes)
        {
            var q = Protocol.ParseResult(result, now, minutes);
            switch(q.Status)
            {
                case State.Available:
                case State.NoReset:
                    return new Sample(q.Remaining, now, q.Reset, "ok", q.AvailableResets);
                case State.NoWeeklyLimit: return new Sample(null, now, null, "unsupported");
                case State.ResetDue: return new Sample(null, now, null, "expired");
                default: return new Sample(null, now, null, "error");
            }
        }
    }
}
