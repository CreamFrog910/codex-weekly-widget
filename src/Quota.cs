using System;
using System.Collections.Generic;
using System.Globalization;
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
        public static Quota FromServer(int used, long? seconds, DateTimeOffset now, long? availableResets = null)
        {
            int left = (int)Math.Max(0L, Math.Min(100L, 100L - used));
            if (!seconds.HasValue)
                return new Quota(State.NoReset, left, null, now, availableResets);
            DateTimeOffset target;
            try { target = DateTimeOffset.FromUnixTimeSeconds(seconds.Value); }
            catch (ArgumentOutOfRangeException) { return Empty(State.BadResponse, now); }
            if (target <= now) return Empty(State.ResetDue, now);
            if (target > now.AddMinutes(WeeklyMinutes + 5)) return Empty(State.BadResponse, now);
            return new Quota(State.Available, left, target, now, availableResets);
        }

        public string ResetCountText => "사용 가능한 초기화  " + (AvailableResets.HasValue
            ? AvailableResets.Value.ToString(CultureInfo.InvariantCulture) + "회" : "확인 불가");

        public Quota Current(DateTimeOffset now)
        {
            if (Reset.HasValue && now >= Reset.Value) return Empty(State.ResetDue, now);
            if (Remaining.HasValue && now - Checked >= TimeSpan.FromMinutes(5))
                return Empty(State.Unavailable, now);
            return this;
        }

        public string Heading
        {
            get
            {
                switch (Status)
                {
                    case State.Reading: return "조회 중";
                    case State.NoClient: return "앱 확인 필요";
                    case State.SignIn: return "로그인 필요";
                    case State.NoWeeklyLimit: return "주간 정보 없음";
                    case State.BadResponse: return "응답 확인 필요";
                    case State.ResetDue: return "갱신 대기";
                    case State.Timeout: return "응답 지연";
                    case State.Unavailable: return "조회 실패";
                    default: return Remaining.Value.ToString(CultureInfo.InvariantCulture) + "% 남음";
                }
            }
        }

        public string Message
        {
            get
            {
                switch (Status)
                {
                    case State.Reading: return "Codex 한도를 확인하고 있습니다";
                    case State.NoClient: return "Codex 앱을 찾을 수 없습니다";
                    case State.SignIn: return "Codex 앱의 로그인 상태를 확인하세요";
                    case State.NoWeeklyLimit: return "주간 한도 정보가 제공되지 않았습니다";
                    case State.BadResponse: return "한도 응답을 확인할 수 없습니다";
                    case State.NoReset: return "시간 정보 없음";
                    case State.ResetDue: return "새 주간 한도를 기다리고 있습니다";
                    case State.Timeout: return "응답이 늦어 다시 시도합니다";
                    case State.Unavailable: return "한도를 가져오지 못했습니다";
                    default: return "";
                }
            }
        }

        public string TimeText(DateTimeOffset now)
        {
            if (!Reset.HasValue) return Message;
            var left = Reset.Value - now;
            if (left <= TimeSpan.Zero) return "갱신 대기";
            if (left.TotalMinutes < 1) return "1분 미만";
            var result = left.Minutes.ToString(CultureInfo.InvariantCulture) + "분";
            if (left.Days > 0 || left.Hours > 0)
                result = left.Hours.ToString(CultureInfo.InvariantCulture) + "시간 " + result;
            if (left.Days > 0)
                result = left.Days.ToString(CultureInfo.InvariantCulture) + "일 " + result;
            return result;
        }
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
            string message = (Value(error, "message") as string ?? "").ToLowerInvariant();
            foreach (var key in new[] { "401", "unauthorized", "authentication required",
                "not authenticated", "not logged in", "log in with", "requires chatgpt",
                "login required", "not signed in", "sign in again", "needs chatgpt", "logged out" })
                if (message.Contains(key)) return State.SignIn;
            return State.Unavailable;
        }

        public static Quota Parse(Dictionary<string,object> packet, DateTimeOffset now)
        {
            if (packet == null) return Quota.Empty(State.BadResponse, now);
            if (Value(packet, "error") != null) return Quota.Empty(Failure(Map(packet, "error")), now);
            var result = Map(packet, "result");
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
                if (Number(Value(window, "windowDurationMins")) != Quota.WeeklyMinutes) continue;
                long? used = Number(Value(window, "usedPercent"));
                object rawReset = Value(window, "resetsAt");
                long? seconds = Number(rawReset);
                if (!used.HasValue || used < Int32.MinValue || used > Int32.MaxValue ||
                    (rawReset != null && !seconds.HasValue))
                    return Quota.Empty(State.BadResponse, now);
                var candidate = Quota.FromServer((int)used.Value, seconds, now, availableResets);
                if (selected != null && (candidate.Remaining != selected.Remaining ||
                    candidate.Reset != selected.Reset || selected.Status != candidate.Status))
                    return Quota.Empty(State.BadResponse, now);
                selected = candidate;
            }
            return selected ?? Quota.Empty(State.NoWeeklyLimit, now);
        }
    }
}
