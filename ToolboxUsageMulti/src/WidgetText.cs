using System;
using System.Globalization;

namespace CodexWeeklyWidget
{
    internal sealed class WidgetText
    {
        internal static readonly WidgetText Korean = new WidgetText(false);
        internal static readonly WidgetText English = new WidgetText(true);
        internal readonly bool IsEnglish;

        WidgetText(bool english) { IsEnglish = english; }

        internal string Pick(string korean, string english) => IsEnglish ? english : korean;
        internal string Title => Pick("Codex 주간 한도", "Codex weekly limit");
        internal string SettingsTitle => Pick("위젯 설정", "Widget settings");
        internal string ResetsIn => Pick("초기화까지", "Resets in");

        internal string Heading(Quota data)
        {
            switch (data.Status)
            {
                case State.Reading: return Pick("조회 중", "Checking…");
                case State.NoClient: return Pick("앱 확인 필요", "App missing");
                case State.SignIn: return Pick("로그인 필요", "Sign in");
                case State.NoWeeklyLimit: return Pick("주간 정보 없음", "No weekly data");
                case State.BadResponse: return Pick("응답 확인 필요", "Invalid reply");
                case State.ResetDue: return Pick("갱신 대기", "Reset pending");
                case State.Timeout: return Pick("응답 지연", "Timed out");
                case State.Unavailable: return Pick("조회 실패", "Unavailable");
                default: return data.Remaining.Value.ToString(CultureInfo.InvariantCulture) + Pick("% 남음", "% left");
            }
        }

        internal string Message(State status)
        {
            switch (status)
            {
                case State.Reading: return Pick("Codex 한도를 확인하고 있습니다", "Checking your Codex quota");
                case State.NoClient: return Pick("Codex 앱을 찾을 수 없습니다", "Codex desktop app not found");
                case State.SignIn: return Pick("Codex 앱의 로그인 상태를 확인하세요", "Sign in to the Codex desktop app");
                case State.NoWeeklyLimit: return Pick("주간 한도 정보가 제공되지 않았습니다", "Weekly limit unavailable");
                case State.BadResponse: return Pick("한도 응답을 확인할 수 없습니다", "Could not verify the quota");
                case State.NoReset: return Pick("시간 정보 없음", "Time unavailable");
                case State.ResetDue: return Pick("새 주간 한도를 기다리고 있습니다", "Waiting for the new weekly limit");
                case State.Timeout: return Pick("응답이 늦어 다시 시도합니다", "No response yet. Retrying soon");
                case State.Unavailable: return Pick("한도를 가져오지 못했습니다", "Could not retrieve the quota");
                default: return "";
            }
        }

        internal string ResetCount(Quota data) => Pick("사용 가능한 초기화  ", "Available resets  ") +
            (data.AvailableResets.HasValue ? data.AvailableResets.Value.ToString(CultureInfo.InvariantCulture)
                + Pick("회", "") : Pick("확인 불가", "Unknown"));

        internal string TimeText(Quota data, DateTimeOffset now)
        {
            if (!data.Reset.HasValue) return Message(data.Status);
            var left = data.Reset.Value - now;
            if (left <= TimeSpan.Zero) return Pick("갱신 대기", "Reset pending");
            if (left.TotalMinutes < 1) return Pick("1분 미만", "<1m");
            var result = left.Minutes.ToString(CultureInfo.InvariantCulture) + Pick("분", "m");
            if (left.Days > 0 || left.Hours > 0)
                result = left.Hours.ToString(CultureInfo.InvariantCulture) + Pick("시간 ", "h ") + result;
            if (left.Days > 0)
                result = left.Days.ToString(CultureInfo.InvariantCulture) + Pick("일 ", "d ") + result;
            return result;
        }
    }
}
