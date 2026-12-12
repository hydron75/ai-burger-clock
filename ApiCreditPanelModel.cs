using System.Globalization;
using System.Text;

namespace AiBurgerClock;

// Shared menu labels for tray / menu-bar API credit submenus.
// Hosts decide menu placement, order and feedback wording.
internal static class ApiCreditMenuText
{
    public const string MenuTitle = "API 크레딧";
    public const string RefreshLabel = "지금 조회";
    public const string LoginLabel = "로그인…";
    public const string OffLabel = "끄기";
    public const string LogoutLabel = "로그아웃";
}

internal sealed record ApiCreditRowText(
    ApiCreditProvider Provider,
    string NameText,
    string ValueText,
    string Text,
    PanelTone Tone,
    string Detail,
    ApiCreditRefreshAvailability Refresh);

internal sealed record ApiCreditSectionText(
    string Heading,
    IReadOnlyList<ApiCreditRowText> Rows);

// Shared API credit presentation. Hosts own layout, fonts, palette and tooltip widgets, not wording or tones.
internal static class ApiCreditPanelModel
{
    public const string SectionHeading = "API 크레딧";
    public const string LoginRequiredValue = "로그인 필요";
    public const string ExpiredItemValue = "만료된 항목 포함 · 다시 조회 필요";
    public const string UnreachableValue = "조회 실패";
    public const string FormatChangedValue = "형식 변경 · 조회 불가";
    public const string RefreshingValue = "확인 중";
    public const string WaitingValue = "조회 대기";

    private static readonly TimeSpan ExpiryCautionWindow = TimeSpan.FromDays(3);

    public static ApiCreditSectionText? Section(IReadOnlyList<ApiCreditState> states, DateTimeOffset now)
    {
        var rows = new List<ApiCreditRowText>();
        foreach (var provider in ApiCreditProviders.All)
        {
            var state = states.FirstOrDefault(item => item.Provider == provider);
            if (state is null || state.Mode != ApiCreditSourceMode.Active) continue;
            rows.Add(Row(state, now));
        }
        return rows.Count == 0 ? null : new(SectionHeading, Array.AsReadOnly(rows.ToArray()));
    }

    internal static string LayoutKey(ApiCreditSectionText? section)
    {
        if (section is null) return "0";
        var key = new StringBuilder();
        key.Append(section.Rows.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var row in section.Rows)
            key.Append(':').Append(((int)row.Provider).ToString(CultureInfo.InvariantCulture));
        return key.ToString();
    }

    internal static bool HasExpiredActiveBucket(ApiCreditReading reading, DateTimeOffset now)
    {
        if (reading.SoonestExpiryUtc is { } soonest && soonest <= now) return true;
        foreach (var bucket in reading.Buckets)
        {
            if (bucket.RemainingAmount > 0m && bucket.ExpiresAtUtc is { } exp && exp <= now)
                return true;
        }
        return false;
    }

    internal static string FormatMoney(string currency, decimal amount)
    {
        string normalized = (currency ?? "").Trim().ToUpperInvariant();
        bool whole = Math.Truncate(amount) == amount;
        return normalized switch
        {
            "USD" => "$" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture),
            "KRW" => "₩" + (whole
                ? amount.ToString("#,##0", CultureInfo.InvariantCulture)
                : amount.ToString("#,##0.00", CultureInfo.InvariantCulture)),
            "EUR" => "€" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture),
            "GBP" => "£" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture),
            "JPY" => "¥" + (whole
                ? amount.ToString("#,##0", CultureInfo.InvariantCulture)
                : amount.ToString("#,##0.00", CultureInfo.InvariantCulture)),
            _ => $"{normalized} {amount.ToString("#,##0.00", CultureInfo.InvariantCulture)}"
        };
    }

    internal static string FormatShortExpiry(DateTimeOffset expiresAtUtc) =>
        "만료 " + AgentSchedule.ToKst(expiresAtUtc).ToString("M/d", CultureInfo.InvariantCulture);

    internal static string FormatCheckedStamp(DateTimeOffset checkedAtUtc) =>
        "조회 " + AgentSchedule.ToKst(checkedAtUtc).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);

    internal static string FailureMessage(ApiCreditFailureKind kind) => kind switch
    {
        ApiCreditFailureKind.LoginRequired => "로그인 필요 · 다시 로그인한 뒤 조회하세요.",
        ApiCreditFailureKind.Unreachable => "조회 실패 · 네트워크와 로그인 상태를 확인하세요.",
        ApiCreditFailureKind.FormatChanged => "형식 변경 · 결제 페이지 구조를 읽을 수 없습니다.",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal static string RefreshBlockMessage(ApiCreditRefreshAvailability availability) => availability.Reason switch
    {
        ApiCreditRefreshBlockReason.None => "",
        ApiCreditRefreshBlockReason.Inactive => "로그인한 뒤 조회할 수 있습니다.",
        ApiCreditRefreshBlockReason.Busy => "조회 중입니다.",
        ApiCreditRefreshBlockReason.Cooldown => $"잠시 후 다시 조회 가능 ({availability.CooldownRemainingSeconds}초)",
        ApiCreditRefreshBlockReason.DailyLimitReached =>
            $"오늘 조회 한도({availability.DailyLimit}회)에 도달했습니다. 자정(KST) 이후 다시 조회할 수 있습니다.",
        _ => ""
    };

    private static ApiCreditRowText Row(ApiCreditState state, DateTimeOffset now)
    {
        bool loginRequired = state.Failure?.Kind == ApiCreditFailureKind.LoginRequired;
        // Defensive guard: never display a previous balance when re-login is required.
        var visibleState = loginRequired && state.Reading is not null
            ? state with { Reading = null, LastSuccessfulCheckUtc = null, IsPrevious = false }
            : state;

        bool isPrevious = visibleState.Reading is not null && (
            visibleState.IsPrevious ||
            visibleState.LastSuccessfulCheckUtc is not { } success ||
            now - success >= ApiCreditMonitor.StaleThreshold ||
            now < success.AddMinutes(-5));

        if (isPrevious != visibleState.IsPrevious)
            visibleState = visibleState with { IsPrevious = isPrevious };

        var refresh = ApiCreditMonitor.EvaluateRefreshAvailability(visibleState, now);
        string name = ProviderNames.ApiCredit(visibleState.Provider);
        string detail = BuildDetail(visibleState, now, refresh);

        string valueText;
        PanelTone tone;

        if (loginRequired)
        {
            string checkedSuffix = visibleState.CheckedAtUtc is { } checkedAt
                ? " · " + FormatCheckedStamp(checkedAt)
                : "";
            valueText = LoginRequiredValue + checkedSuffix;
            tone = PanelTone.Danger;
        }
        else if (visibleState.Reading is { } reading)
        {
            string checkedStamp = (visibleState.LastSuccessfulCheckUtc ?? visibleState.CheckedAtUtc) is { } stamp
                ? FormatCheckedStamp(stamp)
                : "조회 시각 미상";

            if (HasExpiredActiveBucket(reading, now))
            {
                // Never recalculate or present stale totals that include expired items as currently available.
                valueText = $"{ExpiredItemValue} · {checkedStamp}";
                tone = PanelTone.Caution;
            }
            else
            {
                string amount = FormatMoney(reading.Currency, reading.TotalAvailable);
                string prevSuffix = visibleState.IsPrevious ? " (이전)" : "";
                string expirySuffix = reading.SoonestExpiryUtc is { } soonest
                    ? " · " + FormatShortExpiry(soonest)
                    : "";
                valueText = $"{amount}{prevSuffix}{expirySuffix} · {checkedStamp}";
                tone = ToneForReading(reading, visibleState.IsPrevious, now);
            }
        }
        else if (visibleState.Failure is { } failure)
        {
            string baseFailure = failure.Kind == ApiCreditFailureKind.FormatChanged
                ? FormatChangedValue
                : UnreachableValue;
            string checkedSuffix = visibleState.CheckedAtUtc is { } checkedAt
                ? " · " + FormatCheckedStamp(checkedAt)
                : "";
            valueText = baseFailure + checkedSuffix;
            tone = PanelTone.Caution;
        }
        else
        {
            valueText = visibleState.IsRefreshing ? RefreshingValue : WaitingValue;
            tone = PanelTone.Muted;
        }

        string text = $"{name}   {valueText}";
        return new(visibleState.Provider, name, valueText, text, tone, detail, refresh);
    }

    private static PanelTone ToneForReading(ApiCreditReading reading, bool isPrevious, DateTimeOffset now)
    {
        if (isPrevious) return PanelTone.Muted;
        if (reading.TotalAvailable <= 0m) return PanelTone.Danger;
        if (reading.SoonestExpiryUtc is { } soonest && soonest <= now + ExpiryCautionWindow)
            return PanelTone.Caution;
        return PanelTone.Good;
    }

    private static string BuildDetail(ApiCreditState state, DateTimeOffset now, ApiCreditRefreshAvailability refresh)
    {
        string name = ProviderNames.ApiCredit(state.Provider);
        var lines = new List<string>
        {
            $"{name} API 크레딧 · 모든 시각 KST"
        };

        if (!string.IsNullOrWhiteSpace(state.Reading?.AccountLabel))
            lines.Add("계정: " + state.Reading.AccountLabel);

        lines.Add("");
        lines.Add("잔액 세부");
        if (state.Reading is { } reading)
        {
            bool hasExpired = HasExpiredActiveBucket(reading, now);
            if (hasExpired)
            {
                lines.Add(ExpiredItemValue + " (임의로 다시 계산하지 않습니다)");
                lines.Add("마지막 조회 당시 합계: " + FormatMoney(reading.Currency, reading.TotalAvailable));
            }
            else
            {
                lines.Add("가용 합계: " + FormatMoney(reading.Currency, reading.TotalAvailable) +
                    (state.IsPrevious ? " (이전 조회값)" : ""));
            }

            if (reading.Buckets.Count == 0)
            {
                lines.Add("활성 크레딧 항목 없음");
            }
            else
            {
                foreach (var bucket in reading.Buckets)
                {
                    string kind = BucketKindLabel(bucket.Kind);
                    string label = string.IsNullOrWhiteSpace(bucket.Name) ? kind : $"{kind} ({bucket.Name})";
                    string amount = bucket.GrantedAmount is { } granted
                        ? $"{FormatMoney(bucket.Currency, bucket.RemainingAmount)} / {FormatMoney(bucket.Currency, granted)}"
                        : FormatMoney(bucket.Currency, bucket.RemainingAmount);
                    string expiry = bucket.ExpiresAtUtc is { } exp
                        ? " · 만료 " + AgentSchedule.ToKst(exp).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " KST" +
                          (bucket.RemainingAmount > 0m && exp <= now ? " (만료 경과)" : "")
                        : "";
                    lines.Add($"{label}: {amount}{expiry}");
                }
            }
        }
        else
        {
            lines.Add("조회 값 없음");
        }

        string Stamp(DateTimeOffset? at, string format) => at is { } value
            ? AgentSchedule.ToKst(value).ToString(format, CultureInfo.InvariantCulture) : "—";

        lines.Add("");
        lines.Add("조회 상태");
        lines.Add("마지막 성공: " + Stamp(state.LastSuccessfulCheckUtc, "MM-dd HH:mm"));
        lines.Add("최근 시도: " + Stamp(state.CheckedAtUtc, "MM-dd HH:mm:ss"));
        lines.Add($"오늘 조회: {refresh.DailyCountUsed} / {refresh.DailyLimit}회 (KST 자정 초기화)");
        if (refresh.Reason is ApiCreditRefreshBlockReason.Cooldown or ApiCreditRefreshBlockReason.DailyLimitReached)
            lines.Add(RefreshBlockMessage(refresh));
        if (state.Failure is { } failure)
        {
            lines.Add(FailureMessage(failure.Kind));
            lines.Add("진단 코드: " + failure.Rule);
        }
        if (!string.IsNullOrWhiteSpace(state.CacheError))
            lines.Add(state.CacheError);

        lines.Add("");
        lines.Add("조회 방식");
        lines.Add($"수동 조회 전용 · 자동 조회 없음 · 쿨다운 {(int)ApiCreditMonitor.ManualRefreshCooldown.TotalSeconds}초 · 하루 최대 {ApiCreditMonitor.DailyRefreshLimit}회(KST 자정 초기화)");
        lines.Add("공식 웹 결제 페이지를 읽기 전용으로 확인합니다. 세션이 만료되면 저장된 캐시를 삭제하고 재로그인을 안내합니다.");
        return string.Join('\n', lines);
    }

    private static string BucketKindLabel(ApiCreditBucketKind kind) => kind switch
    {
        ApiCreditBucketKind.Purchased => "구매",
        ApiCreditBucketKind.Promotional => "프로모션",
        ApiCreditBucketKind.CloudCredit => "Cloud 크레딧",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
