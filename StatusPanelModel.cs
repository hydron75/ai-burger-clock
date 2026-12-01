namespace AiBurgerClock;

// What a host should emphasise; each OS maps a tone to its own colors (no color values here).
internal enum PanelTone { Normal, Good, Caution, Danger, Muted }

internal sealed record ScheduleText(
    string State, PanelTone StateTone, string Countdown, string Next, string NextDetail, string TimeZone, string TimeZoneDetail);

internal sealed record ProviderCardText(
    ProviderKind Provider, Recommendation Recommendation, string Heading, PanelTone HeadingTone,
    string Official, string Reason, string Detail);

// Status panel body text shared by the WinForms window and the macOS popover.
// Wording follows Windows 2.2.3; layout, fonts, colors and click handling stay in each host.
internal static class StatusPanelModel
{
    public const string Title = "AI AGENT TRAFFIC";
    public const string WaitingCaption = "공식 상태 갱신 대기";
    public const string HolidayOption = "미국 연방 공휴일 보정";
    public const string HolidayOptionDetail =
        "미국 연방 정기 공휴일·대체휴일의 업무 구간을 제외합니다.\n기업 휴무나 실제 서비스 품질을 보장하지 않는 시간표 정책입니다.";

    public static PanelTone Tone(AgentState state) =>
        state == AgentState.FullThrottle ? PanelTone.Good : PanelTone.Danger;

    public static PanelTone Tone(Recommendation recommendation) => recommendation switch
    {
        Recommendation.Go => PanelTone.Good,
        Recommendation.Stop or Recommendation.BurgerServiceIssue => PanelTone.Danger,
        Recommendation.Hold or Recommendation.BurgerTime => PanelTone.Caution,
        _ => PanelTone.Muted
    };

    // Day names follow the current culture, as the Windows window always has.
    public static ScheduleText Schedule(ScheduleSnapshot snapshot)
    {
        string extended = (snapshot.IsWeekendExtendedFullThrottle, snapshot.IsHolidayExtendedFullThrottle) switch
        {
            (true, true) => " · 주말+공휴일",
            (true, false) => " · Weekend",
            (false, true) => " · 공휴일",
            _ => ""
        };
        string mode = snapshot.EasternIsDst == snapshot.PacificIsDst ? (snapshot.EasternIsDst ? "DST" : "Standard") : "Mixed DST";
        return new(
            "●  " + TrayPresentation.StateName(snapshot.State),
            Tone(snapshot.State),
            "전환까지  " + DisplayFormatting.FormatRemaining(snapshot.Remaining),
            $"다음: {snapshot.NextTransitionKst:ddd HH:mm} KST" + extended,
            $"다음 전환: {snapshot.NextTransitionKst:yyyy-MM-dd HH:mm:ss} KST\n공휴일 보정: {(snapshot.HolidayAdjustmentEnabled ? "켜짐" : "꺼짐")}\n연장에 반영된 공휴일: {snapshot.HolidayNames}\n주말 여부와 공휴일 연장은 독립적으로 기록됩니다.",
            $"US: {mode} · ET {DisplayFormatting.Offset(snapshot.EasternUtcOffsetMinutes)} / PT {DisplayFormatting.Offset(snapshot.PacificUtcOffsetMinutes)}",
            $"Eastern: {snapshot.EasternLocalTime:yyyy-MM-dd HH:mm zzz}\nPacific: {snapshot.PacificLocalTime:yyyy-MM-dd HH:mm zzz}\n정책: {snapshot.SchedulePolicyVersion}");
    }

    public static IReadOnlyList<ProviderCardText> Cards(IReadOnlyList<ProviderStatus> states, AgentState schedule) =>
        states.Select(status => Card(status, schedule)).ToArray();

    public static ProviderCardText Card(ProviderStatus status, AgentState schedule)
    {
        var recommendation = RecommendationPolicy.Calculate(schedule, status.Status);
        string success = status.LastSuccessfulCheckUtc is { } time ? AgentSchedule.ToKst(time).ToString("MM-dd HH:mm:ss") + " KST" : "없음";
        string attempted = status.CheckedAtUtc == DateTimeOffset.MinValue ? "없음" : AgentSchedule.ToKst(status.CheckedAtUtc).ToString("MM-dd HH:mm:ss") + " KST";
        string reason = status.Reason;
        if (status.XaiNotice is { } notice)
            reason = status.Status == OfficialStatus.Operational ? notice.Text : reason + " · " + notice.Text;
        return new(
            status.Provider,
            recommendation,
            ProviderNames.Provider(status.Provider) + "   " + RecommendationPolicy.Label(recommendation),
            Tone(recommendation),
            "Official: " + RecommendationPolicy.OfficialLabel(status.Status) + " · 마지막 확인 " +
                (status.LastSuccessfulCheckUtc is { } checkedAt ? AgentSchedule.ToKst(checkedAt).ToString("MM-dd HH:mm") + " KST" : "없음"),
            reason,
            Detail(status, attempted, success));
    }

    internal static string ProviderScope(ProviderKind provider) => provider switch
    {
        ProviderKind.OpenAI => "ChatGPT/Work·대화·Agent·Deep Research·파일·검색·로그인·Apps/연결 서비스·Codex(Web/Desktop/API/VS Code/CLI)",
        ProviderKind.Claude => "Claude.ai·Claude Code·Claude Cowork·Claude API(api.anthropic.com)",
        ProviderKind.Gemini => "Google 공식 대시보드의 Gemini 제품 기준 · Gemini 앱·Antigravity 공통 · Gemini Notebook·기타 제품 제외",
        ProviderKind.Xai => "Grok·Cursor·Grok Bot · 공식 사건 피드 기준 (Imagine 제외)",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    // Only presentation changes here. Missing incident metadata never changes the underlying assessment.
    private static string Detail(ProviderStatus status, string attempted, string success)
    {
        var lines = new List<string>
        {
            "클릭: 공식 상태 페이지 열기 · 우클릭: 사용 경험 기록",
            "현재 판정: " + (status.Status == OfficialStatus.Operational && status.XaiNotice is not null
                ? RecommendationPolicy.OfficialLabel(status.Status) : status.Reason),
            "대상: " + ProviderScope(status.Provider),
            "",
            "조회 상태",
            "최근 조회 시도: " + attempted,
            "마지막 확인(응답 수신): " + success
        };
        if (status.GoogleSources is { } google)
        {
            string studio = google.StudioStatus == OfficialStatus.Unknown ? "확인 불가" : RecommendationPolicy.OfficialLabel(google.StudioStatus);
            lines.Insert(3, "Gemini 앱: " + RecommendationPolicy.OfficialLabel(google.WorkspaceStatus) + " · " + google.WorkspaceReason);
            string studioLine = "Gemini API·AI Studio: " + studio;
            if (google.StudioReason != studio) studioLine += " · " + google.StudioReason;
            if (google.StudioCheckedAtUtc is { } studioAt)
                studioLine += " · 확인 " + AgentSchedule.ToKst(studioAt).ToString("MM-dd HH:mm:ss") + " KST";
            lines.Insert(4, studioLine);
        }
        void Optional(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) lines.Add(label + value);
        }
        if (status.LastKnownStatus is { } known)
        {
            string knownTime = status.LastKnownStatusUtc is { } knownAt
                ? knownAt == status.LastSuccessfulCheckUtc ? "" :
                    " · " + AgentSchedule.ToKst(knownAt).ToString("MM-dd HH:mm:ss") + " KST"
                : " (시각 미상)";
            lines.Add("마지막 확인 당시 상태: " + RecommendationPolicy.OfficialLabel(known) +
                knownTime);
        }
        else lines.Add("마지막 확인 당시 상태: 없음");
        if (status.CheckedAtUtc != DateTimeOffset.MinValue && status.CheckedAtUtc != status.LastSuccessfulCheckUtc)
            Optional("최근 응답 수신 실패 이유: ", status.Reason);
        if (!string.Equals(status.Reason, status.AssessmentIssue, StringComparison.Ordinal))
            Optional("최근 판정 실패 이유: ", status.AssessmentIssue);
        lines.Add("");
        lines.Add("사건");
        Optional("관련: ", status.RelevantComponent);
        if (status.XaiNotice is null &&
            new[] { status.IncidentTitle, status.IncidentId, status.UncertainIncidentTitle, status.UncertainIncidentId }.All(string.IsNullOrWhiteSpace))
            lines.Add("진행 중 사건: 없음");
        Optional("확인된 사건: ", status.IncidentTitle);
        Optional("확인된 사건 ID: ", status.IncidentId);
        Optional("범위 미확인 사건: ", status.UncertainIncidentTitle);
        Optional("범위 미확인 사건 ID: ", status.UncertainIncidentId);
        if (status.XaiNotice is { } notice)
        {
            lines.Add("공지: " + (notice.Title.Length == 0 ? notice.Scope : notice.Title));
            if (notice.Title.Length > 0) Optional("공지 관련: ", notice.Scope);
            Optional("공지 사건 ID: ", notice.IncidentId);
        }
        if (status.Provider == ProviderKind.Xai && status.XaiIncidentExpiryNote.Length > 0)
            lines.Add("과거 사건 해제: " + status.XaiIncidentExpiryNote);
        lines.Add("");
        lines.Add("출처");
        if (string.IsNullOrWhiteSpace(status.Source)) lines.Add("—");
        else
            foreach (string source in status.Source.Split(" + ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                lines.Add(source.Replace(" [응답 수신]", "", StringComparison.Ordinal));
        if (status.GoogleSources is not null) lines.Add(ProviderStatusPages.AiStudio.AbsoluteUri);
        return string.Join("\n", lines);
    }

    // Two lines under the cards: latest attempt, then the refresh in progress or the next scheduled check.
    public static string CheckedCaption(IReadOnlyList<ProviderStatus> states, bool refreshing, DateTimeOffset? nextRefreshUtc)
    {
        var last = states.Select(s => s.CheckedAtUtc).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        return (last == DateTimeOffset.MinValue ? "최근 조회 시도: —" : $"최근 조회 시도: {AgentSchedule.ToKst(last):HH:mm:ss} KST") +
            "\n" + (refreshing ? "공식 상태 확인 중…" : nextRefreshUtc is { } next ? $"다음 조회: {AgentSchedule.ToKst(next):HH:mm:ss} KST" : "다음 조회: —");
    }
}
