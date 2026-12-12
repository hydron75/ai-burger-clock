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
                    [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 150000m, 200000m, googleExpiry, "합성 클라우드 크레딧")],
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
                DailyCountUsed: 20)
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
              claudeRow.Detail.Contains("오늘 조회: 1 / 20회", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("잠시 후 다시 조회 가능 (45초)", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("수동 조회 전용", StringComparison.Ordinal),
            "Claude detail contains breakdown, daily count, cooldown notice, and manual-only copy");

        var openAiRow = section.Rows[1];
        Check(openAiRow.NameText == "ChatGPT" &&
              openAiRow.ValueText == "로그인 필요 · 조회 04-15 09:00" &&
              openAiRow.Tone == PanelTone.Danger &&
              !openAiRow.Detail.Contains("$50.00", StringComparison.Ordinal) &&
              openAiRow.Detail.Contains("진단 코드: openai.challenge", StringComparison.Ordinal) &&
              openAiRow.Detail.Contains("오늘 조회 한도(20회)", StringComparison.Ordinal) &&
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
              googleRow.Detail.Contains("Cloud 크레딧 (합성 클라우드 크레딧): ₩150,000 / ₩200,000", StringComparison.Ordinal),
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
                    [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 25m, 25m, null)], null),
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

        // 8. LayoutKey tracks active provider structure, not balance values
        Check(ApiCreditPanelModel.LayoutKey(section) == ApiCreditPanelModel.LayoutKey(edgeSection),
            "LayoutKey stays identical when only values/tones change");
        var singleSection = ApiCreditPanelModel.Section([new ApiCreditState(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active)], Now);
        Check(ApiCreditPanelModel.LayoutKey(singleSection) != ApiCreditPanelModel.LayoutKey(section),
            "LayoutKey changes when active provider count changes");

        return count;
    }
}
