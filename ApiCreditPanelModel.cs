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

internal sealed record ApiCreditBarText(
    string BarId,
    string LabelText,
    string ValueText,
    string Text,
    string ReadingText,
    double UsedPercent,
    double? ElapsedPercent,
    string? ComparisonText,
    PanelTone Tone,
    int BucketCount = 1,
    DateTimeOffset? SoonestExpiryUtc = null);

internal sealed record ApiCreditRowText(
    ApiCreditProvider Provider,
    string NameText,
    string ValueText,
    string Text,
    PanelTone Tone,
    string Detail,
    ApiCreditRefreshAvailability Refresh,
    IReadOnlyList<ApiCreditBarText> Bars,
    int OverflowBarCount = 0,
    string CheckedText = "");

internal sealed record ApiCreditSectionText(
    string Heading,
    IReadOnlyList<ApiCreditRowText> Rows);

// Shared API credit presentation. Hosts own layout, fonts, palette and tooltip widgets, not wording or tones.
internal static class ApiCreditPanelModel
{
    public const string SectionHeading = "API 크레딧";
    public const string LoginRequiredValue = "로그인 필요";
    public const string ExpiredItemValue = "만료된 항목 포함 · 다시 조회 필요";
    public const string ExpiresTodayText = "오늘 만료";
    public const string UnreachableValue = "조회 실패";
    public const string FormatChangedValue = "형식 변경 · 조회 불가";
    public const string RefreshingValue = "확인 중";
    public const string WaitingValue = "조회 대기";
    public const int MaximumVisibleBarsPerProvider = 3;
    internal const string GoogleMonthlyCreditMarker = "CREDIT_TYPE_MONTHLY";
    internal const string GoogleMonthlyBarLabel = "월 지급분";
    internal const string GoogleWelcomeCreditName = "Welcome credit";
    internal const string GoogleWelcomeBarLabel = "Vertex 체험";
    internal const string GoogleWelcomeDetailLabel = "Vertex 체험 크레딧";

    private static readonly TimeSpan ExpiryCautionWindow = TimeSpan.FromDays(3);

    private readonly record struct RowSummary(
        decimal TotalAvailable,
        decimal? TotalGranted,
        DateTimeOffset? SoonestExpiryUtc,
        bool HasWelcomeCredit,
        decimal WelcomeTotalAvailable);

    // Shared classification for both local named Google CloudCredit buckets and remote v3 categorized snapshots.
    internal static ApiCreditGoogleCategory? ClassifyGoogleBucket(ApiCreditProvider provider, ApiCreditBucket bucket)
    {
        if (provider != ApiCreditProvider.GoogleAi || bucket.Kind != ApiCreditBucketKind.CloudCredit)
            return null;
        if (!string.IsNullOrWhiteSpace(bucket.Name))
        {
            string trimmed = bucket.Name.Trim();
            if (string.Equals(trimmed, GoogleWelcomeCreditName, StringComparison.OrdinalIgnoreCase))
                return ApiCreditGoogleCategory.VertexTrial;
            if (trimmed.Contains(GoogleMonthlyCreditMarker, StringComparison.OrdinalIgnoreCase))
                return ApiCreditGoogleCategory.Monthly;
            return ApiCreditGoogleCategory.Other;
        }
        return bucket.GoogleCategory;
    }

    private static RowSummary SummarizeRow(ApiCreditReading reading)
    {
        if (reading.Provider != ApiCreditProvider.GoogleAi)
        {
            return new(
                reading.TotalAvailable,
                ComputeRowGranted(reading.Buckets),
                reading.SoonestExpiryUtc,
                HasWelcomeCredit: false,
                WelcomeTotalAvailable: 0m);
        }

        bool hasClassifiedCloudCredit = false;
        foreach (var bucket in reading.Buckets)
        {
            if (ClassifyGoogleBucket(reading.Provider, bucket) is not null)
            {
                hasClassifiedCloudCredit = true;
                break;
            }
        }
        if (!hasClassifiedCloudCredit)
        {
            return new(
                reading.TotalAvailable,
                ComputeRowGranted(reading.Buckets),
                reading.SoonestExpiryUtc,
                HasWelcomeCredit: false,
                WelcomeTotalAvailable: 0m);
        }

        // The row covers every credit except the Vertex trial, which keeps its own bar and detail line.
        decimal rowTotal = 0m;
        decimal welcomeTotal = 0m;
        bool hasWelcome = false;
        DateTimeOffset? rowSoonest = null;
        var rowBuckets = new List<ApiCreditBucket>();

        foreach (var bucket in reading.Buckets)
        {
            if (ClassifyGoogleBucket(reading.Provider, bucket) == ApiCreditGoogleCategory.VertexTrial)
            {
                hasWelcome = true;
                welcomeTotal += bucket.RemainingAmount;
                continue;
            }
            rowBuckets.Add(bucket);
            rowTotal += bucket.RemainingAmount;
            if (bucket.RemainingAmount > 0m && bucket.ExpiresAtUtc is { } exp &&
                (rowSoonest is null || exp < rowSoonest.Value))
            {
                rowSoonest = exp;
            }
        }

        return new(
            rowTotal,
            ComputeRowGranted(rowBuckets),
            rowSoonest,
            hasWelcome,
            welcomeTotal);
    }

    private static decimal? ComputeRowGranted(IReadOnlyList<ApiCreditBucket> buckets)
    {
        decimal grantedSum = 0m;
        bool hasUngrantedRemaining = false;
        foreach (var bucket in buckets)
        {
            if (bucket.GrantedAmount is { } granted && granted > 0m)
                grantedSum += granted;
            else if (bucket.RemainingAmount > 0m)
                hasUngrantedRemaining = true;
        }
        return !hasUngrantedRemaining && grantedSum > 0m ? grantedSum : null;
    }

    private static PanelTone ToneForAmountsAndExpiry(
        decimal remaining,
        decimal? granted,
        DateTimeOffset? soonestExpiryUtc,
        bool isPrevious,
        DateTimeOffset now)
    {
        if (isPrevious) return PanelTone.Muted;
        if (remaining <= 0m) return PanelTone.Danger;
        if (granted is { } totalGranted && totalGranted > 0m && remaining * 10m < totalGranted)
            return PanelTone.Caution;
        if (soonestExpiryUtc is { } soonest && soonest <= now + ExpiryCautionWindow)
            return PanelTone.Caution;
        return PanelTone.Good;
    }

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

    // Tracks structural UI shape (active providers, visible bar count per provider, and overflow notice presence)
    // so hosts automatically relayout when buckets appear, merge, or disappear without flickering on value updates.
    internal static string LayoutKey(ApiCreditSectionText? section)
    {
        if (section is null) return "0";
        var key = new StringBuilder();
        key.Append(section.Rows.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var row in section.Rows)
        {
            key.Append(':')
                .Append(((int)row.Provider).ToString(CultureInfo.InvariantCulture))
                .Append('/')
                .Append(row.Bars.Count.ToString(CultureInfo.InvariantCulture))
                .Append('/')
                .Append(row.OverflowBarCount > 0 ? '1' : '0');
        }
        return key.ToString();
    }

    internal static bool HasExpiredActiveBucket(ApiCreditReading reading, DateTimeOffset now)
    {
        if (reading.SoonestExpiryUtc is { } soonest && ExpiredFromUtc(reading.Provider, soonest) <= now) return true;
        foreach (var bucket in reading.Buckets)
        {
            if (bucket.RemainingAmount > 0m && bucket.ExpiresAtUtc is { } exp &&
                ExpiredFromUtc(reading.Provider, exp) <= now)
                return true;
        }
        return false;
    }

    // OpenAI shows only an expiry date, stored as 00:00 KST, and the credit ends at an unknown time on that date.
    // Keep its balance visible until the KST date is over. The countdown still ends at 00:00 so it never overstates.
    private static DateTimeOffset ExpiredFromUtc(ApiCreditProvider provider, DateTimeOffset expiresAtUtc) =>
        provider == ApiCreditProvider.OpenAI && AgentSchedule.ToKst(expiresAtUtc).TimeOfDay == TimeSpan.Zero
            ? expiresAtUtc.AddDays(1)
            : expiresAtUtc;

    private static bool IsExpiryDay(ApiCreditProvider provider, DateTimeOffset expiresAtUtc, DateTimeOffset now) =>
        expiresAtUtc <= now && now < ExpiredFromUtc(provider, expiresAtUtc);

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

    internal static string FormatRemainingTime(DateTimeOffset expiresAtUtc, DateTimeOffset now)
    {
        TimeSpan remaining = expiresAtUtc - now;
        if (remaining <= TimeSpan.Zero) return "만료 경과";
        if (remaining < TimeSpan.FromHours(1)) return "1시간 미만 남음";
        if (remaining < TimeSpan.FromDays(1))
            return $"{(int)remaining.TotalHours}시간 남음";
        return $"{(int)remaining.TotalDays}일 남음";
    }

    internal static string FormatOverflowText(int overflowCount) =>
        overflowCount > 0 ? $"외 {overflowCount}건 · 자세히 보기" : "";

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

        string valueText;
        string checkedText;
        PanelTone tone;
        IReadOnlyList<ApiCreditBarText> bars = Array.Empty<ApiCreditBarText>();
        int overflowBarCount = 0;

        if (loginRequired)
        {
            checkedText = visibleState.CheckedAtUtc is { } checkedAt
                ? FormatCheckedStamp(checkedAt)
                : "";
            valueText = checkedText.Length > 0 ? $"{LoginRequiredValue} · {checkedText}" : LoginRequiredValue;
            tone = PanelTone.Danger;
        }
        else if (visibleState.Reading is { } reading)
        {
            checkedText = (visibleState.LastSuccessfulCheckUtc ?? visibleState.CheckedAtUtc) is { } stamp
                ? FormatCheckedStamp(stamp)
                : "조회 시각 미상";

            if (HasExpiredActiveBucket(reading, now))
            {
                // Never recalculate or present stale totals that include expired items as currently available.
                valueText = $"{ExpiredItemValue} · {checkedText}";
                tone = PanelTone.Caution;
            }
            else
            {
                var summary = SummarizeRow(reading);
                string amount = FormatMoney(reading.Currency, summary.TotalAvailable);
                string prevSuffix = visibleState.IsPrevious ? " (이전)" : "";
                string expirySuffix = summary.SoonestExpiryUtc is { } soonest
                    ? " · " + (IsExpiryDay(reading.Provider, soonest, now) ? ExpiresTodayText : FormatShortExpiry(soonest))
                    : "";
                valueText = $"{amount}{prevSuffix}{expirySuffix} · {checkedText}";
                tone = ToneForReading(summary, visibleState.IsPrevious, now);
                (bars, overflowBarCount) = BuildBars(reading, visibleState.LastSuccessfulCheckUtc, visibleState.IsPrevious, now);
            }
        }
        else if (visibleState.Failure is { } failure)
        {
            string baseFailure = failure.Kind == ApiCreditFailureKind.FormatChanged
                ? FormatChangedValue
                : UnreachableValue;
            checkedText = visibleState.CheckedAtUtc is { } checkedAt
                ? FormatCheckedStamp(checkedAt)
                : "";
            valueText = checkedText.Length > 0 ? $"{baseFailure} · {checkedText}" : baseFailure;
            tone = PanelTone.Caution;
        }
        else
        {
            checkedText = "";
            valueText = visibleState.IsRefreshing ? RefreshingValue : WaitingValue;
            tone = PanelTone.Muted;
        }

        string detail = BuildDetail(visibleState, now, refresh, bars, overflowBarCount);
        string text = $"{name}   {valueText}";
        return new(visibleState.Provider, name, valueText, text, tone, detail, refresh, bars, overflowBarCount, checkedText);
    }

    private sealed class BucketGroup
    {
        public required ApiCreditBucketKind Kind { get; init; }
        public required string Currency { get; init; }
        public string? Name { get; init; }
        public required int FirstIndex { get; init; }
        public bool SuppressPacing { get; init; }
        public List<ApiCreditBucket> Buckets { get; } = [];
        public DateTimeOffset? SoonestExpiryUtc { get; set; }
    }

    // Google monthly CloudCredit buckets (name containing CREDIT_TYPE_MONTHLY) merge into one bar labeled "월 지급분"
    // across different expiration dates with soonest expiry and no pacing marker; "Welcome credit" renders as "Vertex 체험".
    // All other named/opaque buckets keep per-KST-expiry-date grouping (#322) so expiring cohorts and pacing stay accurate.
    private static (IReadOnlyList<ApiCreditBarText> Bars, int OverflowCount) BuildBars(
        ApiCreditReading reading,
        DateTimeOffset? lastSuccessfulCheckUtc,
        bool isPrevious,
        DateTimeOffset now)
    {
        var groups = new List<BucketGroup>();
        var namedIndex = new Dictionary<(ApiCreditBucketKind Kind, string Name, string Currency, DateTime? ExpiryDateKst), BucketGroup>();
        var opaqueIndex = new Dictionary<(ApiCreditBucketKind Kind, int GroupId, string Currency, DateTime? ExpiryDateKst), BucketGroup>();
        var googleMonthlyIndex = new Dictionary<string, BucketGroup>(StringComparer.Ordinal);

        for (int i = 0; i < reading.Buckets.Count; i++)
        {
            var bucket = reading.Buckets[i];
            if (bucket.RemainingAmount <= 0m ||
                bucket.GrantedAmount is not { } granted ||
                granted <= 0m ||
                bucket.RemainingAmount > granted)
            {
                continue;
            }

            DateTime? expiryDateKst = bucket.ExpiresAtUtc is { } bucketExp
                ? AgentSchedule.ToKst(bucketExp).Date
                : null;

            BucketGroup group;
            ApiCreditGoogleCategory? googleCategory = ClassifyGoogleBucket(reading.Provider, bucket);

            if (googleCategory == ApiCreditGoogleCategory.Monthly)
            {
                if (!googleMonthlyIndex.TryGetValue(bucket.Currency, out group!))
                {
                    group = new BucketGroup
                    {
                        Kind = bucket.Kind,
                        Currency = bucket.Currency,
                        Name = GoogleMonthlyBarLabel,
                        FirstIndex = i,
                        SuppressPacing = true
                    };
                    googleMonthlyIndex[bucket.Currency] = group;
                    groups.Add(group);
                }
            }
            else if (googleCategory == ApiCreditGoogleCategory.VertexTrial)
            {
                var key = (bucket.Kind, GoogleWelcomeBarLabel, bucket.Currency, expiryDateKst);
                if (!namedIndex.TryGetValue(key, out group!))
                {
                    group = new BucketGroup
                    {
                        Kind = bucket.Kind,
                        Currency = bucket.Currency,
                        Name = GoogleWelcomeBarLabel,
                        FirstIndex = i
                    };
                    namedIndex[key] = group;
                    groups.Add(group);
                }
            }
            else if (!string.IsNullOrWhiteSpace(bucket.Name))
            {
                string displayName = bucket.Name.Trim();
                var key = (bucket.Kind, displayName, bucket.Currency, expiryDateKst);
                if (!namedIndex.TryGetValue(key, out group!))
                {
                    group = new BucketGroup
                    {
                        Kind = bucket.Kind,
                        Currency = bucket.Currency,
                        Name = displayName,
                        FirstIndex = i
                    };
                    namedIndex[key] = group;
                    groups.Add(group);
                }
            }
            else if (bucket.GroupId is { } groupId and >= 1)
            {
                var key = (bucket.Kind, groupId, bucket.Currency, expiryDateKst);
                if (!opaqueIndex.TryGetValue(key, out group!))
                {
                    group = new BucketGroup
                    {
                        Kind = bucket.Kind,
                        Currency = bucket.Currency,
                        Name = null,
                        FirstIndex = i
                    };
                    opaqueIndex[key] = group;
                    groups.Add(group);
                }
            }
            else
            {
                group = new BucketGroup
                {
                    Kind = bucket.Kind,
                    Currency = bucket.Currency,
                    Name = null,
                    FirstIndex = i
                };
                groups.Add(group);
            }

            group.Buckets.Add(bucket);
            if (bucket.ExpiresAtUtc is { } exp &&
                (group.SoonestExpiryUtc is null || exp < group.SoonestExpiryUtc.Value))
            {
                group.SoonestExpiryUtc = exp;
            }
        }

        if (groups.Count == 0)
            return (Array.Empty<ApiCreditBarText>(), 0);

        groups.Sort((a, b) =>
        {
            bool aHasExp = a.SoonestExpiryUtc.HasValue;
            bool bHasExp = b.SoonestExpiryUtc.HasValue;
            if (aHasExp != bHasExp) return aHasExp ? -1 : 1;
            if (aHasExp && bHasExp)
            {
                int cmp = a.SoonestExpiryUtc!.Value.CompareTo(b.SoonestExpiryUtc!.Value);
                if (cmp != 0) return cmp;
            }
            return a.FirstIndex.CompareTo(b.FirstIndex);
        });

        int visibleCount = Math.Min(groups.Count, MaximumVisibleBarsPerProvider);
        int overflowCount = groups.Count - visibleCount;

        var unnamedKindTotals = new Dictionary<ApiCreditBucketKind, int>();
        for (int i = 0; i < visibleCount; i++)
        {
            if (groups[i].Name is null)
                unnamedKindTotals[groups[i].Kind] = unnamedKindTotals.GetValueOrDefault(groups[i].Kind) + 1;
        }
        var unnamedKindOrdinal = new Dictionary<ApiCreditBucketKind, int>();

        var result = new ApiCreditBarText[visibleCount];
        for (int i = 0; i < visibleCount; i++)
        {
            var group = groups[i];
            decimal totalRemaining = 0m;
            decimal totalGranted = 0m;
            foreach (var bucket in group.Buckets)
            {
                totalRemaining += bucket.RemainingAmount;
                totalGranted += bucket.GrantedAmount!.Value;
            }

            double usedPercent = Math.Clamp(
                (double)((totalGranted - totalRemaining) / totalGranted * 100m),
                0.0,
                100.0);

            var (elapsedPercent, comparisonText) = group.SuppressPacing
                ? (null, null)
                : CalculateGroupPacing(group.Buckets, usedPercent, lastSuccessfulCheckUtc, isPrevious, now);

            PanelTone barTone = ToneForAmountsAndExpiry(
                totalRemaining, totalGranted, group.SoonestExpiryUtc, isPrevious, now);

            string labelText;
            if (group.Name is not null)
            {
                labelText = group.Name;
            }
            else if (unnamedKindTotals.GetValueOrDefault(group.Kind) > 1)
            {
                int ordinal = unnamedKindOrdinal.GetValueOrDefault(group.Kind) + 1;
                unnamedKindOrdinal[group.Kind] = ordinal;
                labelText = $"{BucketKindLabel(group.Kind)} {ordinal}";
            }
            else
            {
                labelText = BucketKindLabel(group.Kind);
            }

            string money = FormatMoney(group.Currency, totalRemaining);
            string countSuffix = group.Buckets.Count > 1 ? $" ({group.Buckets.Count}건)" : "";
            string prevSuffix = isPrevious ? " (이전)" : "";
            string usedText = Math.Round(usedPercent, 1, MidpointRounding.AwayFromZero)
                .ToString("0.#", CultureInfo.InvariantCulture) + "% 사용";
            string remainingSuffix = group.SoonestExpiryUtc is { } barExpiry
                ? " · " + (IsExpiryDay(reading.Provider, barExpiry, now) ? ExpiresTodayText : FormatRemainingTime(barExpiry, now))
                : "";
            string barValueText = $"{money}{countSuffix}{prevSuffix} · {usedText}{remainingSuffix}";
            string barText = $"{labelText}  {barValueText}";
            string readingText = comparisonText is null ? barText : barText + ". " + comparisonText;

            result[i] = new ApiCreditBarText(
                BarId: "b" + i.ToString(CultureInfo.InvariantCulture),
                LabelText: labelText,
                ValueText: barValueText,
                Text: barText,
                ReadingText: readingText,
                UsedPercent: usedPercent,
                ElapsedPercent: elapsedPercent,
                ComparisonText: comparisonText,
                Tone: barTone,
                BucketCount: group.Buckets.Count,
                SoonestExpiryUtc: group.SoonestExpiryUtc);
        }

        return (Array.AsReadOnly(result), overflowCount);
    }

    // Display-only period elapsed reference pinned to the successful lookup time.
    // For a merged group, computes the grant-weighted average elapsed ratio across member buckets
    // so the marker matches uniform spend over the combined granted denominator.
    private static (double? ElapsedPercent, string? ComparisonText) CalculateGroupPacing(
        IReadOnlyList<ApiCreditBucket> buckets,
        double usedPercent,
        DateTimeOffset? lastSuccessfulCheckUtc,
        bool isPrevious,
        DateTimeOffset now)
    {
        if (isPrevious || lastSuccessfulCheckUtc is not { } success || success > now)
            return (null, null);

        double weightedElapsedSum = 0.0;
        double totalWeight = 0.0;
        foreach (var bucket in buckets)
        {
            if (bucket.GrantedAmount is not { } granted || granted <= 0m ||
                bucket.GrantedAtUtc is not { } start ||
                bucket.ExpiresAtUtc is not { } end ||
                start >= end ||
                end <= now ||
                success < start ||
                success > end)
            {
                return (null, null);
            }

            double elapsed = 100.0 * (success - start).Ticks / (end - start).Ticks;
            double weight = (double)granted;
            weightedElapsedSum += weight * elapsed;
            totalWeight += weight;
        }

        if (!(totalWeight > 0.0))
            return (null, null);

        double groupElapsed = Math.Clamp(weightedElapsedSum / totalWeight, 0.0, 100.0);
        double difference = usedPercent - groupElapsed;
        double shownDifference = Math.Round(difference, 1, MidpointRounding.AwayFromZero);
        string comparison = shownDifference == 0
            ? "균등 사용 기준과 비슷함"
            : "균등 사용 기준보다 " + Math.Abs(shownDifference).ToString("0.#", CultureInfo.InvariantCulture) +
              "%p " + (shownDifference > 0 ? "빠름" : "느림");
        string detail = "시간 경과 " + Math.Round(groupElapsed, 1, MidpointRounding.AwayFromZero)
            .ToString("0.#", CultureInfo.InvariantCulture) + "% · " + comparison +
            " · " + QuotaPacing.ReferenceAge(success, now);
        return (groupElapsed, detail);
    }

    private static PanelTone ToneForReading(RowSummary summary, bool isPrevious, DateTimeOffset now) =>
        ToneForAmountsAndExpiry(
            summary.TotalAvailable,
            summary.TotalGranted,
            summary.SoonestExpiryUtc,
            isPrevious,
            now);

    private static string BuildDetail(
        ApiCreditState state,
        DateTimeOffset now,
        ApiCreditRefreshAvailability refresh,
        IReadOnlyList<ApiCreditBarText> bars,
        int overflowBarCount)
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
            var summary = SummarizeRow(reading);
            if (hasExpired)
            {
                lines.Add(ExpiredItemValue + " (임의로 다시 계산하지 않습니다)");
                lines.Add("마지막 조회 당시 합계: " + FormatMoney(reading.Currency, summary.TotalAvailable));
            }
            else
            {
                string prevSuffix = state.IsPrevious ? " (이전 조회값)" : "";
                lines.Add("가용 합계: " + FormatMoney(reading.Currency, summary.TotalAvailable) + prevSuffix);
                if (summary.HasWelcomeCredit)
                {
                    lines.Add($"{GoogleWelcomeDetailLabel} 잔액: " +
                        FormatMoney(reading.Currency, summary.WelcomeTotalAvailable) + prevSuffix);
                }
            }

            if (reading.Buckets.Count == 0)
            {
                lines.Add("활성 크레딧 항목 없음");
            }
            else
            {
                foreach (var bucket in reading.Buckets)
                {
                    bool isGoogleWelcome = ClassifyGoogleBucket(reading.Provider, bucket) == ApiCreditGoogleCategory.VertexTrial;
                    string kind = BucketKindLabel(bucket.Kind);
                    string label = isGoogleWelcome
                        ? GoogleWelcomeDetailLabel
                        : string.IsNullOrWhiteSpace(bucket.Name)
                            ? kind
                            : $"{kind} ({bucket.Name})";
                    string amount = bucket.GrantedAmount is { } granted
                        ? $"{FormatMoney(bucket.Currency, bucket.RemainingAmount)} / {FormatMoney(bucket.Currency, granted)}"
                        : FormatMoney(bucket.Currency, bucket.RemainingAmount);
                    string expiry = bucket.ExpiresAtUtc is { } exp
                        ? " · 만료 " + AgentSchedule.ToKst(exp).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " KST" +
                          (bucket.RemainingAmount <= 0m || exp > now ? ""
                              : IsExpiryDay(reading.Provider, exp, now) ? $" ({ExpiresTodayText})" : " (만료 경과)")
                        : "";
                    string started = bucket.GrantedAtUtc is { } grantedAt
                        ? " · 시작 " + AgentSchedule.ToKst(grantedAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " KST"
                        : "";
                    lines.Add($"{label}: {amount}{expiry}{started}");
                }
            }

            foreach (var bar in bars)
            {
                if (bar.ComparisonText is null) continue;
                string prefix = bars.Count == 1 ? "진행 비교: " : $"{bar.LabelText} 진행 비교: ";
                lines.Add(prefix + bar.ComparisonText);
            }
            if (overflowBarCount > 0)
                lines.Add($"표시 제한: 상위 {MaximumVisibleBarsPerProvider}건 표시 ({FormatOverflowText(overflowBarCount)})");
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
        lines.Add($"매시간 자동 조회 · 수동 조회 쿨다운 {(int)ApiCreditMonitor.ManualRefreshCooldown.TotalSeconds}초 · 하루 최대 {ApiCreditMonitor.DailyRefreshLimit}회(KST 자정 초기화)");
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
