using System;
using System.Globalization;
namespace CodexWeeklyWidget
{
    internal sealed class Sample
    {
        internal readonly double? Remaining;
        internal readonly DateTimeOffset Seen;
        internal readonly DateTimeOffset? Reset;
        internal readonly string Status;
        internal readonly long? AvailableResets;
        internal Sample(double? remaining, DateTimeOffset seen, DateTimeOffset? reset, string status, long? count)
            : this(remaining,seen,reset,status)
        {
            if(count>=0 && status=="ok") AvailableResets=count;
        }
        internal string[] Models = new string[0];
        internal Sample(double? remaining, DateTimeOffset seen, DateTimeOffset? reset=null, string status="ok")
        {
            Remaining=remaining; Seen=seen; Reset=reset; Status=status;
        }
        internal bool InvalidatesAccount => Status=="changed" || Status=="auth";
        internal static Sample InvalidFuture() => new Sample(null, DateTimeOffset.MinValue, null, "expired");
        internal string StateAt(DateTimeOffset now)
        {
            if(Status!="ok") return Status;
            if(!(Remaining >= 0 && Remaining <= 100) || Seen > now) return "error";
            if(now-Seen >= TimeSpan.FromMinutes(5) || Reset <= now) return "expired";
            return "ok";
        }
        internal string Display(DateTimeOffset now, bool english, bool mini=false)
        {
            switch(StateAt(now))
            {
                case "ok":
                    double n=Remaining.Value;
                    if(n>0 && n<0.1) return "<0.1%";
                    if(n<100 && n>99.9) return ">99.9%";
                    return n.ToString("0.#",CultureInfo.InvariantCulture)+"%";
                case "changed": return english ? "Account changed" : "계정 변경";
                case "auth": return english ? "Sign in" : "로그인 필요";
                case "timeout": return english ? "Timed out" : "응답 지연";
                case "noWeek": return english ? "No weekly data" : "주간 정보 없음";
                case "noClient": return english ? "Check app" : "앱 확인 필요";
                case "busy": return english ? (mini?"…":"Checking") : "조회 중";
                case "expired": return english ? (mini?"Old":"Expired") : "만료";
                case "error": return english ? (mini?"Err":"Read error") : (mini?"오류":"조회 오류");
                case "unmapped": return english ? (mini?"N/A":"Unverified") : (mini?"미확인":"연결 미확인");
                case "unsupported": return english ? (mini?"N/S":"Unsupported") : "미지원";
                default: return english ? (mini?"N/A":"Unavailable") : (mini?"불가":"확인 불가");
            }
        }
    }

    // Each slot always identifies one pool and period, independent of the visible selection.
    internal sealed class Slot
    {
        internal Sample Value = new Sample(null, DateTimeOffset.MinValue,null,"busy");
        internal DateTimeOffset? Last;
        // A failed refresh replaces the visible state, not the last observation's identity.
        double? lastRemaining;
        DateTimeOffset? lastReset, blockedThrough;
        internal void Set(Sample s) => SetAt(s, DateTimeOffset.UtcNow);

        internal void DiscardReading(DateTimeOffset now, string status="busy")
        {
            Last=null;
            lastRemaining=null;
            lastReset=null;
            blockedThrough=now;
            Value=new Sample(null,now,null,status);
        }

        internal void SetAt(Sample s, DateTimeOffset now)
        {
            if(s.InvalidatesAccount)
            {
                // A late notice from a superseded request must not erase a newer success.
                if(s.Seen<Last)return;
                DiscardReading(now,s.Status);
                return;
            }
            if(s.Status!="ok" && s.Status!="conflict")
            {
                Value=s;
                return;
            }
            // Neither a future percentage nor a future conflict may advance either watermark.
            if(s.Seen>now)
            {
                Value=Sample.InvalidFuture();
                return;
            }
            if(s.Seen<Last || s.Seen<=blockedThrough) return;
            if(s.Status=="ok" && !(s.Remaining>=0 && s.Remaining<=100))
            {
                Value=new Sample(null,s.Seen,null,"error");
                return;
            }
            if(s.Status=="conflict" || (s.Seen==Last && (lastRemaining!=s.Remaining || lastReset!=s.Reset)))
            {
                blockedThrough=s.Seen;
                Value=new Sample(null,s.Seen,null,"missing");
                return;
            }
            // Accept identical retries, keeping the source timestamp for expiry.
            Value=s;
            Last=s.Seen;
            lastRemaining=s.Remaining;
            lastReset=s.Reset;
            blockedThrough=null;
        }
        internal string Time(DateTimeOffset now,bool en)
        {
            if(Value.StateAt(now)=="ok")
                return (en?"At ":"확인 ")+Value.Seen.ToLocalTime().ToString("HH:mm:ss");
            if(Last.HasValue) return (en?"Last ":"최근 성공 ")+Last.Value.ToLocalTime().ToString("HH:mm");
            if(Value.Status=="busy") return en?"Checking":"조회 중";
            if(Value.Status=="expired") return en?"Expired":"만료됨";
            return en?"No reading":"확인값 없음";
        }
    }
}

