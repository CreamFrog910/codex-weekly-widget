using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace CodexWeeklyWidget
{
    internal enum State
    {
        Reading, Available, NoClient, SignIn, NoWeeklyLimit, BadResponse,
        NoReset, ResetDue, Timeout, Unavailable
    }

    internal sealed class Quota
    {
        internal const int WeeklyMinutes = 7 * 24 * 60;
        internal const int FiveHourMinutes = 5 * 60;
        public readonly State Status;
        public readonly int? Remaining;
        public readonly DateTimeOffset? Reset;
        public readonly long? AvailableResets;
        public readonly DateTimeOffset Checked;

        private Quota(State status, int? remaining, DateTimeOffset? reset, DateTimeOffset now, long? availableResets = null)
        {
            Status = status;
            Remaining = remaining;
            Reset = reset;
            AvailableResets = availableResets >= 0 ? availableResets : null;
            Checked = now;
        }

        public static Quota Empty(State status, DateTimeOffset now)
        {
            return new Quota(status, null, null, now);
        }

        // All reported windows are checked against the server's own duration and deadline.
        public static Quota FromServer(int used, long? seconds, DateTimeOffset now, long? availableResets = null,
            int minutes = WeeklyMinutes)
        {
            if (used < 0 || used > 100) return Empty(State.BadResponse, now);
            int left = 100 - used;
            if (!seconds.HasValue)
                return new Quota(State.NoReset, left, null, now, availableResets);
            DateTimeOffset target;
            try { target = DateTimeOffset.FromUnixTimeSeconds(seconds.Value); }
            catch (ArgumentOutOfRangeException) { return Empty(State.BadResponse, now); }
            if (target <= now) return Empty(State.ResetDue, now);
            if (target - now > TimeSpan.FromMinutes(minutes + 5)) return Empty(State.BadResponse, now);
            return new Quota(State.Available, left, target, now, availableResets);
        }

        public Quota Current(DateTimeOffset now)
        {
            if (Reset.HasValue && now >= Reset.Value) return Empty(State.ResetDue, now);
            if (Remaining.HasValue && now - Checked >= TimeSpan.FromMinutes(5))
                return Empty(State.Unavailable, now);
            return this;
        }

        // Default-language accessors for the original diagnostics and test clients.
        public string Heading => WidgetText.Korean.Heading(this);
        public string Message => WidgetText.Korean.Message(Status);
        public string ResetCountText => WidgetText.Korean.ResetCount(this);
        public string TimeText(DateTimeOffset now) => WidgetText.Korean.TimeText(this, now);
    }

    internal static class Protocol
    {
        public static Dictionary<string,object> Decode(string json)
        {
            if (String.IsNullOrEmpty(json) || json.Length > 1024 * 1024) return null;
            try
            {
                var parser = new JavaScriptSerializer { RecursionLimit = 32, MaxJsonLength = 1024 * 1024 };
                return parser.DeserializeObject(json) as Dictionary<string,object>;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
        }

        public static object Value(Dictionary<string,object> map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) ? value : null;
        }

        public static Dictionary<string,object> Map(Dictionary<string,object> data, string key)
        {
            return Value(data, key) as Dictionary<string,object>;
        }

        public static long? Number(object value)
        {
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            return null;
        }

        // Server diagnostics can contain personal data. Classify the error without retaining it.
        public static State Failure(Dictionary<string,object> error)
        {
            if (Number(Value(error, "code")) == 401) return State.SignIn;
            string message = (Value(error, "message") as string ?? "").ToLowerInvariant();
            foreach (var key in new[] { "401", "unauthorized", "authentication required",
                "not authenticated", "not logged in", "log in with", "requires chatgpt",
                "login required", "not signed in", "sign in again", "needs chatgpt", "logged out", "requires authentication", "requires a chatgpt", "not logged", "sign in to", "login with chatgpt" })
                if (message.Contains(key)) return State.SignIn;
            return State.Unavailable;
        }

        public static Quota Parse(Dictionary<string,object> packet, DateTimeOffset now)
        {
            if (packet == null) return Quota.Empty(State.BadResponse, now);
            if (Value(packet, "error") != null) return Quota.Empty(Failure(Map(packet, "error")), now);
            return ParseResult(Map(packet, "result"), now);
        }

        internal static Quota ParseResult(Dictionary<string,object> result, DateTimeOffset now,
            int minutes = Quota.WeeklyMinutes)
        {
            if (result == null) return Quota.Empty(State.BadResponse, now);
            var byId = Map(result, "rateLimitsByLimitId");
            if (byId == null && Value(result, "rateLimitsByLimitId") != null)
                return Quota.Empty(State.BadResponse, now);
            var bucket = byId == null ? Map(result, "rateLimits") : Map(byId, "codex");
            object id = Value(bucket, "limitId");
            if (bucket == null || (id != null && !Object.Equals(id, "codex")))
                return Quota.Empty(State.NoWeeklyLimit, now);

            // The service can truncate or omit individual credits. Only the
            // account-level availableCount represents the number of earned resets.
            var availableResets = Number(Value(Map(result, "rateLimitResetCredits"), "availableCount"));
            Quota selected = null;
            foreach (string key in new[] { "primary", "secondary" })
            {
                var window = Map(bucket, key);
                if (window == null && Value(bucket, key) != null) return Quota.Empty(State.BadResponse, now);
                if (Number(Value(window, "windowDurationMins")) != minutes) continue;
                long? used = Number(Value(window, "usedPercent"));
                object rawReset = Value(window, "resetsAt");
                long? seconds = Number(rawReset);
                if (!used.HasValue || used < 0 || used > 100 ||
                    (rawReset != null && !seconds.HasValue))
                    return Quota.Empty(State.BadResponse, now);
                var candidate = Quota.FromServer((int)used.Value, seconds, now, availableResets, minutes);
                if (selected != null && (candidate.Remaining != selected.Remaining ||
                    candidate.Reset != selected.Reset || selected.Status != candidate.Status))
                    return Quota.Empty(State.BadResponse, now);
                selected = candidate;
            }
            return selected ?? Quota.Empty(State.NoWeeklyLimit, now);
        }
    }
}
