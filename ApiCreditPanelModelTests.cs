namespace AiBurgerClock;

internal static class ApiCreditPanelModelTests
{
    // 2035-04-15 00:00 UTC = 2035-04-15 09:00 KST
    private static readonly DateTimeOffset Now = new(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);

    internal static int Run()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("API credit panel: " + label);
            count++;
        }

        // 1. Menu label constants (including manual refresh label)
        Check(ApiCreditMenuText.MenuTitle == "API 크레딧" &&
              ApiCreditMenuText.RefreshLabel == "지금 조회" &&
              ApiCreditMenuText.LoginLabel == "로그인…" &&
              ApiCreditMenuText.OffLabel == "끄기" &&
              ApiCreditMenuText.LogoutLabel == "로그아웃",
            "shared menu text constants");

        // 2. All Off / Unavailable hides section completely
        var allOff = ApiCreditProviders.All.Select(p => new ApiCreditState(p, Mode: ApiCreditSourceMode.Off)).ToArray();
        Check(ApiCreditPanelModel.Section(allOff, Now) is null && ApiCreditPanelModel.LayoutKey(null) == "0",
            "section hidden when all providers are Off");

        var allUnavailable = ApiCreditProviders.All.Select(p => new ApiCreditState(p, Mode: ApiCreditSourceMode.Unavailable)).ToArray();
        Check(ApiCreditPanelModel.Section(allUnavailable, Now) is null,
            "section hidden when all providers are Unavailable");

        // 3. Currency, expiry, and checked timestamp formatting
        Check(ApiCreditPanelModel.FormatMoney("USD", 42.15m) == "$42.15", "USD formatting");
        Check(ApiCreditPanelModel.FormatMoney("USD", 1250m) == "$1,250.00", "USD thousands formatting");
        Check(ApiCreditPanelModel.FormatMoney("KRW", 150000m) == "₩150,000", "KRW whole formatting");
        Check(ApiCreditPanelModel.FormatMoney("KRW", 130000.75m) == "₩130,000.75", "KRW fractional formatting");
        Check(ApiCreditPanelModel.FormatShortExpiry(new DateTimeOffset(2035, 12, 31, 0, 0, 0, TimeSpan.Zero)) == "만료 12/31",
            "short expiry in KST");
        Check(ApiCreditPanelModel.FormatCheckedStamp(Now) == "조회 04-15 09:00",
            "checked timestamp in KST");

        // 4. Active rows formatting, always-shown timestamp, ordering, tones, and manual-only details
        var claudeExpiry = new DateTimeOffset(2035, 5, 20, 0, 0, 0, TimeSpan.Zero); // 2035-05-20 09:00 KST
        var googleExpiry = new DateTimeOffset(2035, 12, 30, 15, 0, 0, TimeSpan.Zero); // 2035-12-31 00:00 KST
        var soonExpiry = Now.AddDays(2); // Within 3-day caution threshold

        var states = new ApiCreditState[]
        {
            // Intentionally pass out of canonical order to verify canonical ordering
            new(ApiCreditProvider.GoogleAi,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(
                    ApiCreditProvider.GoogleAi,
                    "합성 결제 계정",
                    "KRW",
                    150000m,
                    [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 150000m, 200000m, googleExpiry, "합성 CREDIT_TYPE_MONTHLY 크레딧")],
                    googleExpiry),
                CheckedAtUtc: Now,
                LastSuccessfulCheckUtc: Now,
                DailyCountDateKst: "2035-04-15",
                DailyCountUsed: 3),
            new(ApiCreditProvider.Claude,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(
                    ApiCreditProvider.Claude,
                    null,
                    "USD",
                    42.15m,
                    [
                        new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 0m, null, null),
                        new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 42.15m, 100.00m, claudeExpiry, "Synthetic Max Credit")
                    ],
                    claudeExpiry),
                CheckedAtUtc: Now,
                LastSuccessfulCheckUtc: Now,
                CooldownUntilUtc: Now.AddSeconds(45),
                DailyCountDateKst: "2035-04-15",
                DailyCountUsed: 1),
            new(ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Active,
                // Defensive test: even if a Reading leaked into state alongside LoginRequired, panel must hide it.
                Reading: new ApiCreditReading(ApiCreditProvider.OpenAI, null, "USD", 50m, [], null),
                CheckedAtUtc: Now,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "openai.challenge"),
                DailyCountDateKst: "2035-04-15",
                DailyCountUsed: ApiCreditMonitor.DailyRefreshLimit)
        };

        var section = ApiCreditPanelModel.Section(states, Now);
        Check(section is not null && section.Heading == "API 크레딧" && section.Rows.Count == 3,
            "section renders active providers");
        Check(section!.Rows.Select(r => r.Provider).SequenceEqual(
                [ApiCreditProvider.Claude, ApiCreditProvider.OpenAI, ApiCreditProvider.GoogleAi]),
            "rows keep canonical provider order");

        var claudeRow = section.Rows[0];
        Check(claudeRow.NameText == "Claude" &&
              claudeRow.ValueText == "$42.15 · 만료 5/20 · 조회 04-15 09:00" &&
              claudeRow.Text == "Claude   $42.15 · 만료 5/20 · 조회 04-15 09:00" &&
              claudeRow.Tone == PanelTone.Good &&
              !claudeRow.Refresh.CanRefresh && claudeRow.Refresh.Reason == ApiCreditRefreshBlockReason.Cooldown &&
              claudeRow.Refresh.CooldownRemainingSeconds == 45,
            "Claude row always shows checked timestamp and reports cooldown availability");
        Check(claudeRow.Detail.Contains("구매: $0.00", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("프로모션 (Synthetic Max Credit): $42.15 / $100.00 · 만료 2035-05-20 09:00 KST", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains($"오늘 조회: 1 / {ApiCreditMonitor.DailyRefreshLimit}회", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("잠시 후 다시 조회 가능 (45초)", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("매시간 자동 조회", StringComparison.Ordinal),
            "Claude detail contains breakdown, daily count, cooldown notice, and hourly auto-refresh copy");

        var openAiRow = section.Rows[1];
        Check(openAiRow.NameText == "OpenAI" &&
              openAiRow.ValueText == "로그인 필요 · 조회 04-15 09:00" &&
              openAiRow.Tone == PanelTone.Danger &&
              !openAiRow.Detail.Contains("$50.00", StringComparison.Ordinal) &&
              openAiRow.Detail.Contains("진단 코드: openai.challenge", StringComparison.Ordinal) &&
              openAiRow.Detail.Contains($"오늘 조회 한도({ApiCreditMonitor.DailyRefreshLimit}회)", StringComparison.Ordinal) &&
              openAiRow.Refresh.Reason == ApiCreditRefreshBlockReason.DailyLimitReached,
            "LoginRequired hides balance, shows Danger tone, diagnostic rule, and daily limit notice");

        // Ensure obsolete auto-polling wording is completely gone from every row detail and failure message
        foreach (var row in section.Rows)
        {
            Check(!row.Detail.Contains("자동 조회를 재개합니다", StringComparison.Ordinal) &&
                  !row.Detail.Contains("자동 120분", StringComparison.Ordinal) &&
                  !row.Detail.Contains("다음 조회", StringComparison.Ordinal),
                $"manual-only detail omits obsolete auto-polling phrases ({row.Provider})");
        }

        var googleRow = section.Rows[2];
        Check(googleRow.NameText == "Google AI" &&
              googleRow.ValueText == "₩150,000 · 만료 12/31 · 조회 04-15 09:00" &&
              googleRow.Tone == PanelTone.Good &&
              googleRow.Refresh.CanRefresh &&
              googleRow.Detail.Contains("계정: 합성 결제 계정", StringComparison.Ordinal) &&
              googleRow.Detail.Contains("Cloud 크레딧 (합성 CREDIT_TYPE_MONTHLY 크레딧): ₩150,000 / ₩200,000", StringComparison.Ordinal),
            "Google AI row and detail format KRW, timestamp, and CloudCredit breakdown");

        // 5. Expired active bucket warning: never present expired totals as current available balance, use Caution tone
        var pastExpiry = Now.AddMinutes(-1);
        var expiredState = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.Claude,
                null,
                "USD",
                52.15m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 10.00m, null, null),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 42.15m, 100.00m, pastExpiry, "Expired Promo")
                ],
                pastExpiry),
            CheckedAtUtc: Now.AddHours(-2),
            LastSuccessfulCheckUtc: Now.AddHours(-2));

        var expiredSection = ApiCreditPanelModel.Section([expiredState], Now)!;
        var expiredRow = expiredSection.Rows[0];
        Check(expiredRow.ValueText == "만료된 항목 포함 · 다시 조회 필요 · 조회 04-15 07:00" &&
              !expiredRow.ValueText.Contains("$52.15", StringComparison.Ordinal) &&
              !expiredRow.ValueText.Contains("$10.00", StringComparison.Ordinal) &&
              expiredRow.Tone == PanelTone.Caution &&
              expiredRow.Detail.Contains("임의로 다시 계산하지 않습니다", StringComparison.Ordinal) &&
              expiredRow.Detail.Contains("마지막 조회 당시 합계: $52.15", StringComparison.Ordinal) &&
              expiredRow.Detail.Contains("(만료 경과)", StringComparison.Ordinal),
            "expired active bucket shows Caution warning without recalculating or showing stale total as available");

        // A zero-balance bucket whose expiry passed does NOT trigger expired-item warning
        var zeroExpiredBucketState = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.Claude,
                null,
                "USD",
                10.00m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 10.00m, null, null),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 0.00m, 100.00m, pastExpiry, "Used Promo")
                ],
                SoonestExpiryUtc: null),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var zeroExpiredRow = ApiCreditPanelModel.Section([zeroExpiredBucketState], Now)!.Rows[0];
        Check(zeroExpiredRow.ValueText == "$10.00 · 조회 04-15 09:00" && zeroExpiredRow.Tone == PanelTone.Good,
            "zero-remaining expired bucket does not trigger expired-item warning");

        // 6. Edge tones: zero balance -> Danger, expiring within 3 days -> Caution, >=24h stale -> (이전) + Muted
        var edgeStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.Claude,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.Claude, null, "USD", 0m, [], null),
                CheckedAtUtc: Now,
                LastSuccessfulCheckUtc: Now),
            new(ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.OpenAI, null, "USD", 15m,
                    [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 15m, 20m, soonExpiry)], soonExpiry),
                CheckedAtUtc: Now,
                LastSuccessfulCheckUtc: Now),
            new(ApiCreditProvider.GoogleAi,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.GoogleAi, null, "USD", 25m,
                    [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 25m, 25m, null, "Synthetic CREDIT_TYPE_MONTHLY")], null),
                CheckedAtUtc: Now.AddHours(-24),
                LastSuccessfulCheckUtc: Now.AddHours(-24))
        };
        var edgeSection = ApiCreditPanelModel.Section(edgeStates, Now)!;
        Check(edgeSection.Rows[0].ValueText == "$0.00 · 조회 04-15 09:00" && edgeSection.Rows[0].Tone == PanelTone.Danger,
            "zero balance uses Danger tone and omits expiry when null");
        Check(edgeSection.Rows[1].Tone == PanelTone.Caution,
            "expiry within 3 days uses Caution tone");
        Check(edgeSection.Rows[2].ValueText == "$25.00 (이전) · 조회 04-14 09:00" && edgeSection.Rows[2].Tone == PanelTone.Muted,
            "reading >=24h old uses (이전) suffix and Muted tone");

        // 7. Failure without reading & waiting/refreshing states
        var noReadingStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active, IsRefreshing: true),
            new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                CheckedAtUtc: Now,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.missing-table")),
            new(ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active,
                CheckedAtUtc: Now,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.Unreachable, "google.load"))
        };
        var noReadingSection = ApiCreditPanelModel.Section(noReadingStates, Now)!;
        Check(noReadingSection.Rows[0].ValueText == "확인 중" && noReadingSection.Rows[0].Tone == PanelTone.Muted,
            "refreshing without reading shows 확인 중");
        Check(noReadingSection.Rows[1].ValueText == "형식 변경 · 조회 불가 · 조회 04-15 09:00" && noReadingSection.Rows[1].Tone == PanelTone.Caution,
            "FormatChanged without reading shows caution wording and attempt timestamp");
        Check(noReadingSection.Rows[2].ValueText == "조회 실패 · 조회 04-15 09:00" && noReadingSection.Rows[2].Tone == PanelTone.Caution,
            "Unreachable without reading shows caution wording and attempt timestamp");

        // 8. LayoutKey tracks active providers, bar counts, and overflow notice presence
        Check(ApiCreditPanelModel.LayoutKey(section) != ApiCreditPanelModel.LayoutKey(edgeSection),
            "LayoutKey differs when per-provider bar counts differ");
        var sameShapeStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.Claude,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.Claude, null, "USD", 12m,
                    [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 12m, 50m, soonExpiry, "Other Promo")], soonExpiry),
                CheckedAtUtc: Now, LastSuccessfulCheckUtc: Now),
            new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active, IsRefreshing: true),
            new(ApiCreditProvider.GoogleAi,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.GoogleAi, null, "KRW", 50000m,
                    [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 50000m, 100000m, googleExpiry, "다른 크레딧")], googleExpiry),
                CheckedAtUtc: Now, LastSuccessfulCheckUtc: Now)
        };
        Check(ApiCreditPanelModel.LayoutKey(section) == ApiCreditPanelModel.LayoutKey(ApiCreditPanelModel.Section(sameShapeStates, Now)),
            "LayoutKey stays identical when only values/tones change with same bar structure");
        var singleSection = ApiCreditPanelModel.Section([new ApiCreditState(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active)], Now);
        Check(ApiCreditPanelModel.LayoutKey(singleSection) != ApiCreditPanelModel.LayoutKey(section),
            "LayoutKey changes when active provider count changes");

        // 9. Remaining-time & overflow formatting helpers
        Check(ApiCreditPanelModel.FormatRemainingTime(Now.AddMinutes(-1), Now) == "만료 경과", "past remaining time");
        Check(ApiCreditPanelModel.FormatRemainingTime(Now.AddMinutes(45), Now) == "1시간 미만 남음", "sub-hour remaining time");
        Check(ApiCreditPanelModel.FormatRemainingTime(Now.AddHours(1), Now) == "1시간 남음", "exact 1-hour remaining time");
        Check(ApiCreditPanelModel.FormatRemainingTime(Now.AddHours(23).AddMinutes(50), Now) == "23시간 남음", "sub-day remaining time never overstates");
        Check(ApiCreditPanelModel.FormatRemainingTime(Now.AddDays(1), Now) == "1일 남음", "exact 1-day remaining time");
        Check(ApiCreditPanelModel.FormatRemainingTime(Now.AddDays(35).AddHours(10), Now) == "35일 남음", "multi-day remaining time floors days");
        Check(ApiCreditPanelModel.FormatOverflowText(0) == "" && ApiCreditPanelModel.FormatOverflowText(2) == "외 2건 · 자세히 보기",
            "overflow notice formatting");

        // 10. Single bar with GrantedAtUtc: UsedPercent, ElapsedPercent, ComparisonText, CheckedText, and Detail start date
        var startSingle = Now.AddDays(-10);
        var endSingle = Now.AddDays(30); // 40-day window, 10 days elapsed = 25.0%
        var pacedClaude = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.Claude,
                null,
                "USD",
                40m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 0m, null, null),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 40m, 100m, endSingle, "Synthetic Max", startSingle)
                ],
                endSingle),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var pacedRow = ApiCreditPanelModel.Section([pacedClaude], Now)!.Rows.Single();
        Check(pacedRow.CheckedText == "조회 04-15 09:00" &&
              pacedRow.Bars.Count == 1 &&
              pacedRow.OverflowBarCount == 0,
            "single active promo bucket creates 1 bar and populates CheckedText");
        var pacedBar = pacedRow.Bars[0];
        Check(pacedBar.BarId == "b0" &&
              pacedBar.LabelText == "Synthetic Max" &&
              pacedBar.ValueText == "$40.00 · 60% 사용 · 30일 남음" &&
              pacedBar.Text == "Synthetic Max  $40.00 · 60% 사용 · 30일 남음" &&
              Math.Abs(pacedBar.UsedPercent - 60.0) < 0.001 &&
              pacedBar.ElapsedPercent is { } singleElapsed && Math.Abs(singleElapsed - 25.0) < 0.001 &&
              pacedBar.ComparisonText is not null &&
              pacedBar.ComparisonText.Contains("시간 경과 25%", StringComparison.Ordinal) &&
              pacedBar.ComparisonText.Contains("35%p 빠름", StringComparison.Ordinal) &&
              pacedBar.ReadingText.Contains(pacedBar.ComparisonText, StringComparison.Ordinal) &&
              pacedBar.Tone == PanelTone.Good &&
              pacedBar.BucketCount == 1,
            "single bar computes exact used%, elapsed%, pacing comparison, and reading text");
        Check(pacedRow.Detail.Contains("시작 2035-04-05 KST", StringComparison.Ordinal) &&
              pacedRow.Detail.Contains("진행 비교: 시간 경과 25%", StringComparison.Ordinal),
            "detail includes start date and pacing comparison line");

        // 11. Same-name + same KST expiry date grouping (same-day grants merge; different name stays separate)
        // Welcome credit: ₩120,000 / ₩150,000 (20% used), 30d elapsed of 90d (33.33% elapsed), expires +60d
        // Monthly credit (3 stacked buckets with identical Name and same KST expiry date +30d):
        //   Bucket A: ₩5,000 / ₩10,000 (elapsed 50%: -30d to +30d)
        //   Bucket B: ₩10,000 / ₩10,000 (elapsed 25%: -10d to +30d)
        //   Bucket C: ₩10,000 / ₩10,000 (elapsed 0%: 0d to +30d)
        // Merged Monthly: remaining ₩25,000 / granted ₩30,000 (16.666...% used),
        //                 soonest expiry = +30d (so Monthly sorts BEFORE Welcome +60d!),
        //                 grant-weighted average elapsed = (50 + 25 + 0) / 3 = 25.0%.
        var googleGrouped = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                null,
                "KRW",
                145000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 120000m, 150000m,
                        Now.AddDays(60), "합성 환영 크레딧", Now.AddDays(-30)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 5000m, 10000m,
                        Now.AddDays(30), "합성 월간 크레딧", Now.AddDays(-30)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 10000m,
                        Now.AddDays(30), "합성 월간 크레딧", Now.AddDays(-10)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 10000m,
                        Now.AddDays(30), "합성 월간 크레딧", Now)
                ],
                Now.AddDays(30)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var googleGroupedSection = ApiCreditPanelModel.Section([googleGrouped], Now)!;
        var googleGroupedRow = googleGroupedSection.Rows.Single();
        Check(googleGroupedRow.Bars.Count == 2 && googleGroupedRow.OverflowBarCount == 0,
            "same-name same-expiry buckets merge into 1 bar beside distinct welcome bar");
        Check(googleGroupedRow.Bars[0].LabelText == "합성 월간 크레딧" &&
              googleGroupedRow.Bars[0].BucketCount == 3 &&
              googleGroupedRow.Bars[0].ValueText == "₩25,000 (3건) · 16.7% 사용 · 30일 남음" &&
              Math.Abs(googleGroupedRow.Bars[0].UsedPercent - (5000.0 / 30000.0 * 100.0)) < 0.001 &&
              googleGroupedRow.Bars[0].ElapsedPercent is { } mergedElapsed && Math.Abs(mergedElapsed - 25.0) < 0.001 &&
              googleGroupedRow.Bars[0].SoonestExpiryUtc == Now.AddDays(30),
            "merged same-expiry bar sorts by soonest expiry, shows (3건), combined used%, and grant-weighted average elapsed%");
        Check(googleGroupedRow.Bars[1].LabelText == "합성 환영 크레딧" &&
              googleGroupedRow.Bars[1].BucketCount == 1 &&
              googleGroupedRow.Bars[1].ValueText == "₩120,000 · 20% 사용 · 60일 남음",
            "distinct-name welcome bucket stays its own bar");

        // 11b. Same-name buckets with DIFFERENT KST expiration dates must stay separate (e.g. recurring monthly grants)
        var claudeDifferentExpiry = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.Claude,
                null,
                "USD",
                120.50m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 100.00m, 100.00m,
                        Now.AddDays(30), "Synthetic Max Credit", Now.AddDays(-1)),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 20.50m, 100.00m,
                        Now.AddDays(2), "Synthetic Max Credit", Now.AddDays(-28))
                ],
                Now.AddDays(2)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var claudeSplitRow = ApiCreditPanelModel.Section([claudeDifferentExpiry], Now)!.Rows.Single();
        Check(claudeSplitRow.Bars.Count == 2 && claudeSplitRow.OverflowBarCount == 0 &&
              claudeSplitRow.Bars[0].LabelText == "Synthetic Max Credit" &&
              claudeSplitRow.Bars[0].BucketCount == 1 &&
              claudeSplitRow.Bars[0].Tone == PanelTone.Caution &&
              claudeSplitRow.Bars[0].ValueText == "$20.50 · 79.5% 사용 · 2일 남음" &&
              claudeSplitRow.Bars[0].ElapsedPercent is { } expiringElapsed && Math.Abs(expiringElapsed - (28.0 / 30.0 * 100.0)) < 0.001 &&
              claudeSplitRow.Bars[1].LabelText == "Synthetic Max Credit" &&
              claudeSplitRow.Bars[1].BucketCount == 1 &&
              claudeSplitRow.Bars[1].Tone == PanelTone.Good &&
              claudeSplitRow.Bars[1].ValueText == "$100.00 · 0% 사용 · 30일 남음" &&
              claudeSplitRow.Bars[1].ElapsedPercent is { } freshElapsed && Math.Abs(freshElapsed - (1.0 / 31.0 * 100.0)) < 0.001,
            "same-name buckets with different expiration dates render as separate bars sorted soonest-first with accurate tones and pacing");

        // Dynamic disappearance: when welcome credit expires and is absent after re-fetch, bar count drops 2 -> 1 and LayoutKey changes.
        var googleAfterDisappear = googleGrouped with
        {
            Reading = new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                null,
                "KRW",
                25000m,
                googleGrouped.Reading!.Buckets.Skip(1).ToArray(),
                Now.AddDays(30))
        };
        var googleAfterSection = ApiCreditPanelModel.Section([googleAfterDisappear], Now)!;
        Check(googleAfterSection.Rows.Single().Bars.Count == 1 &&
              ApiCreditPanelModel.LayoutKey(googleAfterSection) != ApiCreditPanelModel.LayoutKey(googleGroupedSection),
            "disappearing bucket reduces bar count (2 -> 1) and changes LayoutKey for automatic relayout");

        // 12. Unnamed buckets (OpenAI) remain separate and receive disambiguated ordinal labels
        var openAiTwoUnnamed = new ApiCreditState(
            ApiCreditProvider.OpenAI,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.OpenAI,
                null,
                "USD",
                95m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 5m, 5m, Now.AddDays(300), null, Now.AddDays(-65)),
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 90m, 100m, Now.AddDays(2), null, Now.AddDays(-28))
                ],
                Now.AddDays(2)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var openAiUnnamedRow = ApiCreditPanelModel.Section([openAiTwoUnnamed], Now)!.Rows.Single();
        Check(openAiUnnamedRow.Bars.Count == 2 &&
              openAiUnnamedRow.Bars[0].LabelText == "구매 1" &&
              openAiUnnamedRow.Bars[0].Tone == PanelTone.Caution &&
              openAiUnnamedRow.Bars[0].ValueText == "$90.00 · 10% 사용 · 2일 남음" &&
              openAiUnnamedRow.Bars[1].LabelText == "구매 2" &&
              openAiUnnamedRow.Bars[1].Tone == PanelTone.Good &&
              openAiUnnamedRow.Bars[1].ValueText == "$5.00 · 0% 사용 · 300일 남음",
            "unnamed OpenAI grants stay separate, sort soonest-first, and get distinct labels and tones");

        // 13. Overflow safety cap (>3 distinct groups keeps 3 soonest-expiring bars and reports overflow)
        var manyBuckets = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                null,
                "USD",
                40m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 10m, 20m, null, "No Expiry"),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 10m, 20m, Now.AddDays(40), "Grant D"),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 10m, 20m, Now.AddDays(10), "Grant A"),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 10m, 20m, Now.AddDays(20), "Grant B")
                ],
                Now.AddDays(10)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var manySection = ApiCreditPanelModel.Section([manyBuckets], Now)!;
        var manyRow = manySection.Rows.Single();
        Check(manyRow.Bars.Count == ApiCreditPanelModel.MaximumVisibleBarsPerProvider &&
              manyRow.OverflowBarCount == 1 &&
              manyRow.Bars.Select(b => b.LabelText).SequenceEqual(["Grant A", "Grant B", "Grant D"]) &&
              manyRow.Detail.Contains("외 1건 · 자세히 보기", StringComparison.Ordinal),
            "more than 3 distinct groups caps visible bars to 3 soonest-expiring and sets OverflowBarCount");

        // Removing the 4th group keeps 3 bars but drops OverflowBarCount to 0 and changes LayoutKey
        var exactlyThree = manyBuckets with
        {
            Reading = new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "USD", 30m,
                manyBuckets.Reading!.Buckets.Skip(1).ToArray(), Now.AddDays(10))
        };
        var threeSection = ApiCreditPanelModel.Section([exactlyThree], Now)!;
        Check(threeSection.Rows.Single().Bars.Count == 3 &&
              threeSection.Rows.Single().OverflowBarCount == 0 &&
              ApiCreditPanelModel.LayoutKey(threeSection) != ApiCreditPanelModel.LayoutKey(manySection),
            "LayoutKey changes when overflow notice disappears");

        // 14. Pacing & bar guards: IsPrevious hides elapsed%, expired/LoginRequired/purchased-only/anomalous hide bars
        var stalePaced = pacedClaude with { IsPrevious = true };
        var stalePacedBar = ApiCreditPanelModel.Section([stalePaced], Now)!.Rows.Single().Bars.Single();
        Check(stalePacedBar.Tone == PanelTone.Muted &&
              stalePacedBar.ElapsedPercent is null &&
              stalePacedBar.ComparisonText is null &&
              stalePacedBar.ValueText.Contains("(이전)", StringComparison.Ordinal),
            "stale/previous reading keeps bar muted with (이전) and hides elapsed pacing marker");

        Check(expiredRow.Bars.Count == 0 && openAiRow.Bars.Count == 0 && zeroExpiredRow.Bars.Count == 0,
            "expired active bucket, LoginRequired, and purchased-only without GrantedAmount emit 0 bars");

        // Anomalous RemainingAmount > GrantedAmount skips bar rather than inventing denominator
        var anomalousState = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(ApiCreditProvider.Claude, null, "USD", 120m,
                [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 120m, 100m, endSingle, "Over", startSingle)], endSingle),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        Check(ApiCreditPanelModel.Section([anomalousState], Now)!.Rows.Single().Bars.Count == 0,
            "anomalous RemainingAmount > GrantedAmount suppresses bar cleanly");

        // Partial missing GrantedAtUtc in merged same-expiry group suppresses elapsed% while preserving used%
        var partialStartGroup = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "KRW", 15000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 5000m, 10000m, Now.AddDays(30), "합성 월간", Now.AddDays(-10)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 10000m, Now.AddDays(30), "합성 월간", null)
                ],
                Now.AddDays(30)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var partialBar = ApiCreditPanelModel.Section([partialStartGroup], Now)!.Rows.Single().Bars.Single();
        Check(Math.Abs(partialBar.UsedPercent - 25.0) < 0.001 &&
              partialBar.ElapsedPercent is null &&
              partialBar.ComparisonText is null,
            "merged group with missing GrantedAtUtc on any member hides elapsed marker while keeping used%");

        // 15. Unnamed buckets with opaque GroupId (remote v2 snapshot) merge only when sharing the same KST expiry date
        var remoteOpaqueGrouped = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "KRW", 55000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 20000m, 40000m, Now.AddDays(20), null, Now.AddDays(-20), GroupId: 1),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 5000m, 10000m, Now.AddDays(30), null, Now.AddDays(-30), GroupId: 2),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 10000m, Now.AddDays(30), null, Now.AddDays(-10), GroupId: 2),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 10000m, Now.AddDays(30), null, Now, GroupId: 2),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 10000m, Now.AddDays(60), null, Now, GroupId: 2)
                ],
                Now.AddDays(20)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var opaqueRow = ApiCreditPanelModel.Section([remoteOpaqueGrouped], Now)!.Rows.Single();
        Check(opaqueRow.Bars.Count == 3 &&
              opaqueRow.OverflowBarCount == 0 &&
              opaqueRow.Bars[0].LabelText == "Cloud 크레딧 1" &&
              opaqueRow.Bars[0].BucketCount == 1 &&
              opaqueRow.Bars[1].LabelText == "Cloud 크레딧 2" &&
              opaqueRow.Bars[1].BucketCount == 3 &&
              opaqueRow.Bars[1].ValueText == "₩25,000 (3건) · 16.7% 사용 · 30일 남음" &&
              opaqueRow.Bars[1].ElapsedPercent is { } opaqueElapsed && Math.Abs(opaqueElapsed - 25.0) < 0.001 &&
              opaqueRow.Bars[2].LabelText == "Cloud 크레딧 3" &&
              opaqueRow.Bars[2].BucketCount == 1 &&
              opaqueRow.Bars[2].ValueText == "₩10,000 · 0% 사용 · 60일 남음",
            "remote unnamed buckets sharing opaque GroupId merge on same KST expiry date and stay separate across different expiry dates");

        // 16. Bar & row tone thresholds: <=0% Danger, <10% Caution, <=3d Caution (worse wins), >=10% & >3d Good
        var belowTenPercentOpenAi = new ApiCreditState(
            ApiCreditProvider.OpenAI,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.OpenAI, null, "USD", 9.90m,
                [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 9.90m, 100.00m, Now.AddDays(30), null, Now.AddDays(-10))],
                Now.AddDays(30)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var belowTenRow = ApiCreditPanelModel.Section([belowTenPercentOpenAi], Now)!.Rows.Single();
        Check(belowTenRow.Tone == PanelTone.Caution && belowTenRow.Bars.Single().Tone == PanelTone.Caution,
            "remaining <10% sets both row and bar tone to Caution even when expiry is far");

        var exactTenPercentOpenAi = new ApiCreditState(
            ApiCreditProvider.OpenAI,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.OpenAI, null, "USD", 10.00m,
                [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 10.00m, 100.00m, Now.AddDays(30), null, Now.AddDays(-10))],
                Now.AddDays(30)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var exactTenRow = ApiCreditPanelModel.Section([exactTenPercentOpenAi], Now)!.Rows.Single();
        Check(exactTenRow.Tone == PanelTone.Good && exactTenRow.Bars.Single().Tone == PanelTone.Good,
            "remaining ==10% stays Good when expiry is >3 days away");

        var zeroWithSoonExpiry = new ApiCreditState(
            ApiCreditProvider.OpenAI,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.OpenAI, null, "USD", 0m,
                [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 0m, 100m, soonExpiry, null, Now.AddDays(-28))],
                null),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var zeroSoonRow = ApiCreditPanelModel.Section([zeroWithSoonExpiry], Now)!.Rows.Single();
        Check(zeroSoonRow.Tone == PanelTone.Danger,
            "zero balance takes Danger over 3-day Caution");

        var claudeLowPromoNoPurchased = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.Claude, null, "USD", 5.00m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 0m, null, null),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 5.00m, 100.00m, Now.AddDays(30), "Synthetic Promo", Now.AddDays(-5))
                ],
                Now.AddDays(30)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var claudeLowPromoRow = ApiCreditPanelModel.Section([claudeLowPromoNoPurchased], Now)!.Rows.Single();
        Check(claudeLowPromoRow.Tone == PanelTone.Caution && claudeLowPromoRow.Bars.Single().Tone == PanelTone.Caution,
            "Claude with $0 purchased and <10% promo sets both row and bar to Caution");

        var claudeLowPromoWithPurchased = new ApiCreditState(
            ApiCreditProvider.Claude,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.Claude, null, "USD", 55.00m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 50.00m, null, null),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 5.00m, 100.00m, Now.AddDays(30), "Synthetic Promo", Now.AddDays(-5))
                ],
                Now.AddDays(30)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var claudeMixedRow = ApiCreditPanelModel.Section([claudeLowPromoWithPurchased], Now)!.Rows.Single();
        Check(claudeMixedRow.Tone == PanelTone.Good && claudeMixedRow.Bars.Single().Tone == PanelTone.Caution,
            "Claude with positive purchased balance keeps row Good while <10% promo bar is Caution");

        // 17. Google monthly (CREDIT_TYPE_MONTHLY) merged bar across expiry dates + Welcome credit (Vertex 체험) + other item
        var monthlyExpSoon = Now.AddDays(20); // 2035-05-05 09:00 KST -> 만료 5/5
        var monthlyExpLater = Now.AddDays(50);
        var welcomeExpSoon = Now.AddDays(2); // Within 3d Caution, must NOT affect Google row amount/expiry/tone
        var otherExpSoon = Now.AddDays(1); // Within 3d Caution & <10% remaining, counts in the Google row
        var googleClassified = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                null,
                "KRW",
                150000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 120000m, 150000m,
                        welcomeExpSoon, "Welcome credit", Now.AddDays(-28)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 5000m, 100000m,
                        otherExpSoon, "Synthetic Bonus Grant", Now.AddDays(-29)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 15000m,
                        monthlyExpSoon, "Google Developer CREDIT_TYPE_MONTHLY A", Now.AddDays(-10)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 15000m, 15000m,
                        monthlyExpLater, "Google Developer CREDIT_TYPE_MONTHLY B", Now)
                ],
                otherExpSoon),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var googleClassifiedRow = ApiCreditPanelModel.Section([googleClassified], Now)!.Rows.Single();
        Check(googleClassifiedRow.ValueText == "₩30,000 · 만료 4/16 · 조회 04-15 09:00" &&
              googleClassifiedRow.Tone == PanelTone.Caution,
            "Google row amount, expiry, and tone use every credit except Welcome");
        Check(googleClassifiedRow.Bars.Count == 3 && googleClassifiedRow.OverflowBarCount == 0,
            "Google renders separate other bar, Vertex 체험 bar, and single merged 월 지급분 bar");
        // Sorted by soonest expiry: Synthetic Bonus Grant (+1d), Vertex 체험 (+2d), 월 지급분 (+20d)
        var otherBar = googleClassifiedRow.Bars[0];
        var welcomeBar = googleClassifiedRow.Bars[1];
        var monthlyBar = googleClassifiedRow.Bars[2];
        Check(otherBar.LabelText == "Synthetic Bonus Grant" && otherBar.Tone == PanelTone.Caution,
            "non-monthly non-welcome Google item stays a separate bar with its own tone");
        Check(welcomeBar.LabelText == "Vertex 체험" &&
              welcomeBar.Tone == PanelTone.Caution &&
              welcomeBar.ValueText == "₩120,000 · 20% 사용 · 2일 남음" &&
              welcomeBar.ElapsedPercent is not null,
            "Welcome credit renders as Vertex 체험 bar with pacing marker");
        Check(monthlyBar.LabelText == "월 지급분" &&
              monthlyBar.BucketCount == 2 &&
              monthlyBar.Tone == PanelTone.Good &&
              monthlyBar.ValueText == "₩25,000 (2건) · 16.7% 사용 · 20일 남음" &&
              Math.Abs(monthlyBar.UsedPercent - (5000.0 / 30000.0 * 100.0)) < 0.001 &&
              monthlyBar.ElapsedPercent is null &&
              monthlyBar.ComparisonText is null &&
              monthlyBar.SoonestExpiryUtc == monthlyExpSoon,
            "Google CREDIT_TYPE_MONTHLY buckets merge across expiry dates into one 월 지급분 bar with soonest expiry and no pacing marker");
        Check(googleClassifiedRow.Detail.Contains("가용 합계: ₩30,000", StringComparison.Ordinal) &&
              googleClassifiedRow.Detail.Contains("Vertex 체험 크레딧 잔액: ₩120,000", StringComparison.Ordinal) &&
              googleClassifiedRow.Detail.Contains("Vertex 체험 크레딧: ₩120,000 / ₩150,000", StringComparison.Ordinal) &&
              googleClassifiedRow.Detail.Contains("Cloud 크레딧 (Google Developer CREDIT_TYPE_MONTHLY A): ₩10,000 / ₩15,000", StringComparison.Ordinal) &&
              googleClassifiedRow.Detail.Contains("Cloud 크레딧 (Google Developer CREDIT_TYPE_MONTHLY B): ₩15,000 / ₩15,000", StringComparison.Ordinal) &&
              googleClassifiedRow.Detail.Contains("Cloud 크레딧 (Synthetic Bonus Grant): ₩5,000 / ₩100,000", StringComparison.Ordinal),
            "Google detail separates the non-trial 가용 합계, Vertex 체험 크레딧 잔액, and lists all buckets individually");

        // A named credit that is neither monthly nor the trial is available balance, not zero
        var googleOtherOnly = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "USD", 300m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 300m, 300m, Now.AddDays(60), "Synthetic Startup Grant"),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 0m, 10m, Now.AddDays(20), "Synthetic CREDIT_TYPE_MONTHLY")
                ],
                Now.AddDays(60)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var otherOnlyRow = ApiCreditPanelModel.Section([googleOtherOnly], Now)!.Rows.Single();
        Check(otherOnlyRow.ValueText == "$300.00 · 만료 6/14 · 조회 04-15 09:00" &&
              otherOnlyRow.Tone == PanelTone.Good &&
              otherOnlyRow.Detail.Contains("가용 합계: $300.00", StringComparison.Ordinal),
            "Google row counts another named credit when the monthly grant is used up");

        // Google with only Welcome credit (no monthly credits) shows ₩0 Danger row + Vertex 체험 bar
        var googleWelcomeOnly = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "KRW", 100000m,
                [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 100000m, 150000m, Now.AddDays(60), "Welcome credit", Now.AddDays(-10))],
                Now.AddDays(60)),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var welcomeOnlyRow = ApiCreditPanelModel.Section([googleWelcomeOnly], Now)!.Rows.Single();
        Check(welcomeOnlyRow.ValueText == "₩0 · 조회 04-15 09:00" &&
              welcomeOnlyRow.Tone == PanelTone.Danger &&
              welcomeOnlyRow.Bars.Single().LabelText == "Vertex 체험" &&
              welcomeOnlyRow.Detail.Contains("가용 합계: ₩0", StringComparison.Ordinal) &&
              welcomeOnlyRow.Detail.Contains("Vertex 체험 크레딧 잔액: ₩100,000", StringComparison.Ordinal),
            "Google without monthly credits shows ₩0 Danger row while keeping Vertex 체험 bar and detail");

        // Expired Welcome credit still triggers HasExpiredActiveBucket across all buckets
        var googleExpiredWelcome = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "KRW", 110000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 100000m, 150000m, pastExpiry, "Welcome credit", Now.AddDays(-91)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 15000m, monthlyExpSoon, "Google CREDIT_TYPE_MONTHLY", Now.AddDays(-10))
                ],
                pastExpiry),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var expiredWelcomeRow = ApiCreditPanelModel.Section([googleExpiredWelcome], Now)!.Rows.Single();
        Check(expiredWelcomeRow.ValueText.StartsWith(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal) &&
              expiredWelcomeRow.Tone == PanelTone.Caution &&
              expiredWelcomeRow.Bars.Count == 0,
            "HasExpiredActiveBucket still checks all Google buckets including Welcome credit");

        // Unnamed Google CloudCredit buckets (e.g. remote export v2 snapshots) fall back to total reading summary
        var googleUnnamedOnly = new ApiCreditState(
            ApiCreditProvider.GoogleAi,
            Mode: ApiCreditSourceMode.Active,
            Reading: new ApiCreditReading(
                ApiCreditProvider.GoogleAi, null, "KRW", 25000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 15000m, monthlyExpSoon, null, Now.AddDays(-10)),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 15000m, 15000m, monthlyExpLater, null, Now)
                ],
                monthlyExpSoon),
            CheckedAtUtc: Now,
            LastSuccessfulCheckUtc: Now);
        var unnamedGoogleRow = ApiCreditPanelModel.Section([googleUnnamedOnly], Now)!.Rows.Single();
        Check(unnamedGoogleRow.ValueText == "₩25,000 · 만료 5/5 · 조회 04-15 09:00" &&
              unnamedGoogleRow.Tone == PanelTone.Good &&
              unnamedGoogleRow.Tone != PanelTone.Danger &&
              unnamedGoogleRow.Detail.Contains("가용 합계: ₩25,000", StringComparison.Ordinal),
            "Google reading with only unnamed CloudCredit buckets falls back to total balance, soonest expiry, and non-Danger tone");

        // OpenAI's date-only expiry (00:00 KST) keeps the balance visible for that whole KST date
        var expiryDay = new DateTimeOffset(2035, 4, 19, 15, 0, 0, TimeSpan.Zero); // 2035-04-20 00:00 KST
        ApiCreditRowText ExpiryDayRow(ApiCreditProvider provider, DateTimeOffset expiry, DateTimeOffset at) =>
            ApiCreditPanelModel.Section([new ApiCreditState(
                provider,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(
                    provider, null, "USD", 40m,
                    [new ApiCreditBucket(
                        provider == ApiCreditProvider.GoogleAi ? ApiCreditBucketKind.CloudCredit : ApiCreditBucketKind.Purchased,
                        "USD", 40m, 100m, expiry, null, expiry.AddDays(-31))],
                    expiry),
                CheckedAtUtc: at,
                LastSuccessfulCheckUtc: at)], at)!.Rows.Single();

        var beforeExpiryDay = ExpiryDayRow(ApiCreditProvider.OpenAI, expiryDay, expiryDay.AddMinutes(-90));
        Check(beforeExpiryDay.ValueText.StartsWith("$40.00 · 만료 4/20 · ", StringComparison.Ordinal) &&
              beforeExpiryDay.Bars.Single().ValueText.EndsWith(" · 1시간 남음", StringComparison.Ordinal),
            "OpenAI countdown still ends at 00:00 KST of the expiry date");

        foreach (var at in new[] { expiryDay, expiryDay.AddHours(7), expiryDay.AddDays(1).AddTicks(-1) })
        {
            var row = ExpiryDayRow(ApiCreditProvider.OpenAI, expiryDay, at);
            Check(row.ValueText.StartsWith("$40.00 · 오늘 만료 · ", StringComparison.Ordinal) &&
                  row.Tone == PanelTone.Caution &&
                  row.Bars.Single() is { ElapsedPercent: null, ComparisonText: null, Tone: PanelTone.Caution } bar &&
                  bar.ValueText == "$40.00 · 60% 사용 · 오늘 만료" &&
                  row.Detail.Contains("가용 합계: $40.00", StringComparison.Ordinal) &&
                  row.Detail.Contains("만료 2035-04-20 00:00 KST (오늘 만료)", StringComparison.Ordinal) &&
                  !row.Detail.Contains("만료 경과", StringComparison.Ordinal),
                "OpenAI balance stays visible on the expiry date at " + at.ToString("O"));
        }

        var afterExpiryDay = ExpiryDayRow(ApiCreditProvider.OpenAI, expiryDay, expiryDay.AddDays(1));
        Check(afterExpiryDay.ValueText.StartsWith(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal) &&
              afterExpiryDay.Bars.Count == 0 &&
              afterExpiryDay.Detail.Contains("(만료 경과)", StringComparison.Ordinal),
            "OpenAI balance is hidden once the expiry date is over in KST");

        var timedExpiry = expiryDay.AddHours(7);
        Check(ExpiryDayRow(ApiCreditProvider.OpenAI, timedExpiry, timedExpiry).ValueText
                  .StartsWith(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal),
            "OpenAI expiry with a time of day still ends exactly at that time");
        foreach (var provider in new[] { ApiCreditProvider.Claude, ApiCreditProvider.GoogleAi })
        {
            Check(ExpiryDayRow(provider, expiryDay, expiryDay).ValueText
                      .StartsWith(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal),
                $"{provider} expiry at 00:00 KST is unchanged");
        }

        return count;
    }
}
