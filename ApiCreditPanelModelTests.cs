namespace AiBurgerClock;

internal static class ApiCreditPanelModelTests
{
    private static readonly DateTimeOffset Now = new(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);

    internal static int Run()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("API credit panel: " + label);
            count++;
        }

        // 1. Menu label constants
        Check(ApiCreditMenuText.MenuTitle == "API 크레딧" &&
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

        // 3. Currency and expiry formatting
        Check(ApiCreditPanelModel.FormatMoney("USD", 42.15m) == "$42.15", "USD formatting");
        Check(ApiCreditPanelModel.FormatMoney("USD", 1250m) == "$1,250.00", "USD thousands formatting");
        Check(ApiCreditPanelModel.FormatMoney("KRW", 150000m) == "₩150,000", "KRW whole formatting");
        Check(ApiCreditPanelModel.FormatMoney("KRW", 130000.75m) == "₩130,000.75", "KRW fractional formatting");
        Check(ApiCreditPanelModel.FormatShortExpiry(new DateTimeOffset(2035, 12, 31, 0, 0, 0, TimeSpan.Zero)) == "만료 12/31",
            "short expiry in KST");

        // 4. Active rows formatting, ordering, tones, and details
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
                NextCheckUtc: Now.AddHours(2)),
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
                NextCheckUtc: Now.AddHours(2)),
            new(ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Active,
                // Defensive test: even if a Reading leaked into state alongside LoginRequired, panel must hide it.
                Reading: new ApiCreditReading(ApiCreditProvider.OpenAI, null, "USD", 50m, [], null),
                CheckedAtUtc: Now,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "openai.challenge"))
        };

        var section = ApiCreditPanelModel.Section(states, Now);
        Check(section is not null && section.Heading == "API 크레딧" && section.Rows.Count == 3,
            "section renders active providers");
        Check(section!.Rows.Select(r => r.Provider).SequenceEqual(
                [ApiCreditProvider.Claude, ApiCreditProvider.OpenAI, ApiCreditProvider.GoogleAi]),
            "rows keep canonical provider order");

        var claudeRow = section.Rows[0];
        Check(claudeRow.NameText == "Claude" &&
              claudeRow.ValueText == "$42.15   만료 5/20" &&
              claudeRow.Text == "Claude   $42.15   만료 5/20" &&
              claudeRow.Tone == PanelTone.Good,
            "Claude normal row text and tone");
        Check(claudeRow.Detail.Contains("구매: $0.00", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("프로모션 (Synthetic Max Credit): $42.15 / $100.00 · 만료 2035-05-20 09:00 KST", StringComparison.Ordinal) &&
              claudeRow.Detail.Contains("자동 120분", StringComparison.Ordinal),
            "Claude detail contains purchased/promotional breakdown and schedule");

        var openAiRow = section.Rows[1];
        Check(openAiRow.NameText == "ChatGPT" &&
              openAiRow.ValueText == "로그인 필요" &&
              openAiRow.Text == "ChatGPT   로그인 필요" &&
              openAiRow.Tone == PanelTone.Danger &&
              !openAiRow.Detail.Contains("$50.00", StringComparison.Ordinal) &&
              openAiRow.Detail.Contains("진단 코드: openai.challenge", StringComparison.Ordinal),
            "LoginRequired hides balance, shows Danger tone and diagnostic rule code");

        var googleRow = section.Rows[2];
        Check(googleRow.NameText == "Google AI" &&
              googleRow.ValueText == "₩150,000   만료 12/31" &&
              googleRow.Tone == PanelTone.Good &&
              googleRow.Detail.Contains("계정: 합성 결제 계정", StringComparison.Ordinal) &&
              googleRow.Detail.Contains("Cloud 크레딧 (합성 클라우드 크레딧): ₩150,000 / ₩200,000", StringComparison.Ordinal),
            "Google AI row and detail format KRW and CloudCredit breakdown");

        // 5. Edge tones: zero balance -> Danger, expiring within 3 days -> Caution, IsPrevious -> Muted, no expiry -> amount only
        var edgeStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.Claude,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.Claude, null, "USD", 0m, [], null),
                LastSuccessfulCheckUtc: Now),
            new(ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.OpenAI, null, "USD", 15m,
                    [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 15m, 20m, soonExpiry)], soonExpiry),
                LastSuccessfulCheckUtc: Now),
            new(ApiCreditProvider.GoogleAi,
                Mode: ApiCreditSourceMode.Active,
                Reading: new ApiCreditReading(ApiCreditProvider.GoogleAi, null, "USD", 25m,
                    [new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "USD", 25m, 25m, null)], null),
                IsPrevious: true,
                LastSuccessfulCheckUtc: Now,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.Unreachable, "google.load"))
        };
        var edgeSection = ApiCreditPanelModel.Section(edgeStates, Now)!;
        Check(edgeSection.Rows[0].ValueText == "$0.00" && edgeSection.Rows[0].Tone == PanelTone.Danger,
            "zero balance uses Danger tone and omits expiry when null");
        Check(edgeSection.Rows[1].Tone == PanelTone.Caution,
            "expiry within 3 days uses Caution tone");
        Check(edgeSection.Rows[2].ValueText == "$25.00 (이전)" && edgeSection.Rows[2].Tone == PanelTone.Muted &&
              edgeSection.Rows[2].Detail.Contains("진단 코드: google.load", StringComparison.Ordinal),
            "previous reading uses (이전) suffix and Muted tone");

        // 6. Failure without reading & waiting/refreshing states
        var noReadingStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active, IsRefreshing: true),
            new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.missing-table")),
            new(ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active,
                Failure: new ApiCreditFailure(ApiCreditFailureKind.Unreachable, "google.load"))
        };
        var noReadingSection = ApiCreditPanelModel.Section(noReadingStates, Now)!;
        Check(noReadingSection.Rows[0].ValueText == "확인 중" && noReadingSection.Rows[0].Tone == PanelTone.Muted,
            "refreshing without reading shows 확인 중");
        Check(noReadingSection.Rows[1].ValueText == "형식 변경 · 조회 불가" && noReadingSection.Rows[1].Tone == PanelTone.Caution,
            "FormatChanged without reading shows caution wording");
        Check(noReadingSection.Rows[2].ValueText == "조회 실패" && noReadingSection.Rows[2].Tone == PanelTone.Caution,
            "Unreachable without reading shows caution wording");

        // 7. LayoutKey tracks active provider structure, not balance values
        Check(ApiCreditPanelModel.LayoutKey(section) == ApiCreditPanelModel.LayoutKey(edgeSection),
            "LayoutKey stays identical when only values/tones change");
        var singleSection = ApiCreditPanelModel.Section([new ApiCreditState(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active)], Now);
        Check(ApiCreditPanelModel.LayoutKey(singleSection) != ApiCreditPanelModel.LayoutKey(section),
            "LayoutKey changes when active provider count changes");

        return count;
    }
}
