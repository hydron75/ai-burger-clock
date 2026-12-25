using System.Text.Json;

namespace AiBurgerClock;

internal static class ApiCreditPageTests
{
    private static readonly DateTimeOffset Now = new(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Kst = TimeZoneInfo.CreateCustomTimeZone(
        "KST-Synthetic", TimeSpan.FromHours(9), "KST", "KST");

    private const string SyntheticGoogleBillingId = "01AAAA-BBBBBB-CCCCCC";
    private const string SyntheticGoogleUrl = "https://console.cloud.google.com/billing/01AAAA-BBBBBB-CCCCCC/credits/all?hl=en";

    private const string ClaudeKoPromo = """
        크레딧 잔액
        US$42.16

        결제
        크레딧 잔액
        구매한 크레딧은 API, Claude Code, Playground에서 사용됩니다. 프로모션 크레딧은 특정 모델 및 제품에 적용될 수 있습니다
        US$0.00
        프로모션 크레딧 US$42.15 사용 가능
        크레딧 구매

        프로모션 크레딧
        조직에 지급된 프로모션 크레딧입니다. 모든 날짜는 고객님의 시간대 기준입니다.
        이름	잔액	적용 대상

        	만료일	부여 날짜
        Synthetic API credit (Max)	
        US$42.15 / US$100.00
        	
        Agent SDK, API, 배치 API, Playground
        	2035년 5월 20일 오전 9:00 GMT+9	2035년 4월 1일
        결제 정보
        결제 수단 추가
        등록된 결제 수단이 없습니다
        청구서 내역
        날짜	청구서 유형	상태	비용	작업
        2035. 4. 1.	Synthetic API credit (Max) (US$100.00)	2035년 5월 20일 오전 9:00 GMT+9 만료 예정	무료
        """;

    private const string ClaudeEnPurchasedAndPromo = """
        Credit balance
        $65.50

        Billing
        Credit balance
        Purchased credits apply to API, Claude Code, and Playground. Promotional credits may apply to selected products.
        $15.25
        $50.25 promotional credits available
        Buy credits

        Promotional credits
        Promotional credits granted to your organization. All dates are in your local timezone.
        Name	Balance	Applies to	Expires	Date granted
        Synthetic Grant A	$30.00 / $50.00	API, Playground	May 15, 2035, 9:00 AM GMT+9	Apr 1, 2035
        Synthetic Grant B	$20.25 / $25.00	API	Jun 1, 2035, 11:30 PM UTC	Apr 10, 2035
        Billing details
        Add payment method
        """;

    private const string OpenAiGrants = """
        Billing
        Overview
        Payment methods
        Billing history
        Credit grants
        Preferences
        Promotions
        Credit Grants
        USD
        US$58.75 / US$160.00
        Received	State	Balance	Expires
        Apr 01, 2035	Available	US$91.25 / US$100.00	May 01, 2035
        Mar 01, 2035	Inactive	US$0.00 / US$50.00	-
        Feb 15, 2035	Available	US$10.00 / US$10.00	Feb 15, 2036
        """;

    private const string OpenAiAllExpired = """
        Billing
        Credit Grants
        USD
        US$75.00 / US$75.00
        Received	State	Balance	Expires
        Feb 01, 2035	Expired	US$0.00 / US$50.00	Mar 01, 2035
        Jan 10, 2035	Inactive	US$0.00 / US$25.00	-
        """;

    private const string GoogleKoCredits =
        "결제\n/\n크레딧\n/\n모든 크레딧\n크레딧\n\n여기에서 크레딧 세부정보를 확인하고 다운로드하세요.\n\n필터\nCSV 다운로드\n" +
        "크레딧 이름\n\t\n상태\n\t\n남은 비율\n\t\n잔액\n\t\n원래 값\n\t\n유형\n\t\n크레딧 ID\n\t\n사용 범위 \n\t\n시작일\n\t\n종료일\n\t\n크레딧 적용 유형\n\t\n\t\n\n\n" +
        "합성 환영 크레딧\n\t\n\u00A0사용 가능\t\n80%\n\t\n\n₩120,000.50\n\n\t₩150,000.00\t일회성\t\nSYNTH:Credit-01AAAA-BBBBBB-CCCCCC\n\t\n합성 사용 범위 안내\n\t2035년 4월 1일\t2035년 7월 1일\t순 가격\t\n\t\n\n\n" +
        "Synthetic Developer Benefit\n\t\n\u00A0사용 가능\t\n50%\n\t\n\n₩10,000.25\n\n\t₩20,000.00\t일회성\t\n00000000-0000-4000-8000-000000000001\n\t\n다음 서비스에 적용됨: 합성 클라우드 서비스\n\t2035년 4월 5일\t2036년 4월 5일\t정가\t\n\t\n";

    private const string GoogleEnCredits = """
        Billing
        /
        Credits
        /
        All credits
        Credits
        Filter
        Download CSV
        Credit name	Status	Remaining	Remaining value	Original value	Type	Credit ID	Scope	Start date	End date	Credit application type
        Synthetic Cloud Grant	Available	65%	$65.00	$100.00	One-time	SYNTH-ID-001	All Google Cloud services	Apr 1, 2035	Aug 15, 2035	List price
        Synthetic Expired Trial	Expired	0%	$0.00	$300.00	One-time	SYNTH-ID-002	Promotional scope	Jan 1, 2035	Mar 1, 2035	Net price
        """;

    private const string CloudflareChallenge = """
        Just a moment...
        Verify you are human by completing the action below.
        Checking if the site connection is secure
        """;

    internal static int Run()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("API credit parser: " + label);
            count++;
        }

        // 1. Provider metadata & display names
        Check(ApiCreditProviders.All.SequenceEqual([ApiCreditProvider.Claude, ApiCreditProvider.OpenAI, ApiCreditProvider.GoogleAi]),
            "provider list order");
        Check(ProviderNames.ApiCredit(ApiCreditProvider.Claude) == "Claude" &&
              ProviderNames.ApiCredit(ApiCreditProvider.OpenAI) == "OpenAI" &&
              ProviderNames.ApiCredit(ApiCreditProvider.GoogleAi) == "Google AI",
            "provider display names");

        // 2. Privacy: ToString() never leaks sensitive fields
        var sampleBucket = new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 12345.67m, 20000m, Now, "Secret Credit");
        var sampleReading = new ApiCreditReading(ApiCreditProvider.GoogleAi, "Secret Org", "KRW", 12345.67m, [sampleBucket], Now);
        var sampleCache = new ApiCreditCache(1, Now, sampleReading);
        var sampleSettings = new ApiCreditSettings(GoogleBillingAccountId: SyntheticGoogleBillingId);
        var sampleLoad = new ApiCreditPageLoad(SyntheticGoogleUrl, "Secret page body");
        var sampleDom = new ApiCreditPageDom(SyntheticGoogleUrl, "Secret dom body");
        var sampleResult = new ApiCreditParseResult(Reading: sampleReading);

        Check(sampleBucket.ToString() == nameof(ApiCreditBucket), "bucket ToString redacts fields");
        Check(sampleReading.ToString() == nameof(ApiCreditReading), "reading ToString redacts fields");
        Check(sampleCache.ToString() == nameof(ApiCreditCache), "cache ToString redacts fields");
        Check(sampleSettings.ToString() == nameof(ApiCreditSettings), "settings ToString redacts billing ID");
        Check(sampleLoad.ToString() == nameof(ApiCreditPageLoad), "page load ToString redacts URL and text");
        Check(sampleDom.ToString() == nameof(ApiCreditPageDom), "page dom ToString redacts URL and text");
        Check(sampleResult.ToString() == nameof(ApiCreditParseResult), "parse result ToString redacts reading");

        // 3. Source-generated JSON round-trip (no reflection)
        string cacheJson = JsonSerializer.Serialize(sampleCache, ApiCreditJsonContext.Default.ApiCreditCache);
        var cacheBack = JsonSerializer.Deserialize(cacheJson, ApiCreditJsonContext.Default.ApiCreditCache);
        Check(cacheBack is not null && cacheBack.Version == 1 && cacheBack.Reading.TotalAvailable == 12345.67m &&
              cacheBack.Reading.Buckets.Count == 1 && cacheBack.Reading.Buckets[0].RemainingAmount == 12345.67m,
            "ApiCreditCache source-generated JSON round-trip");

        string settingsJson = JsonSerializer.Serialize(
            new ApiCreditSettings(new(true, false), new(false, true), new(true, false), SyntheticGoogleBillingId),
            ApiCreditJsonContext.Default.ApiCreditSettings);
        var settingsBack = JsonSerializer.Deserialize(settingsJson, ApiCreditJsonContext.Default.ApiCreditSettings);
        Check(settingsBack is { Claude.Enabled: true, OpenAI.LogoutPending: true, GoogleAi.Enabled: true, GoogleBillingAccountId: SyntheticGoogleBillingId },
            "ApiCreditSettings source-generated JSON round-trip");

        // 4. Google Billing Account ID validation & extraction
        Check(ApiCreditPages.IsValidGoogleBillingAccountId(SyntheticGoogleBillingId), "valid Google billing account ID");
        Check(ApiCreditPages.GoogleBillingUrl(SyntheticGoogleBillingId) == SyntheticGoogleUrl, "Google billing URL builder");
        foreach (string? badId in new string?[]
                 {
                     null, "", "01aaaa-bbbbbb-cccccc", "01AAAA-BBBBBB-CCCCCG", "01AAAA-BBBBBB", "01AAAA_BBBBBB_CCCCCC",
                     "01AAAA-BBBBBB-CCCCCC/extra", "../01AAAA-BBBBBB-CCCCCC"
                 })
        {
            Check(!ApiCreditPages.IsValidGoogleBillingAccountId(badId), $"reject invalid billing ID: {badId ?? "null"}");
        }

        Check(ApiCreditPages.TryExtractGoogleBillingAccountId(SyntheticGoogleUrl, out string? extracted) &&
              extracted == SyntheticGoogleBillingId, "extract Google billing ID from credits/all URL");
        Check(ApiCreditPages.TryExtractGoogleBillingAccountId("https://console.cloud.google.com/billing/01AAAA-BBBBBB-CCCCCC", out string? extractedShort) &&
              extractedShort == SyntheticGoogleBillingId, "extract Google billing ID from billing root URL");
        foreach (string badExtractUrl in new[]
                 {
                     "https://console.cloud.google.com/billing",
                     "https://console.cloud.google.com/billing/not-valid/credits/all",
                     "http://console.cloud.google.com/billing/01AAAA-BBBBBB-CCCCCC/credits/all",
                     "https://console.cloud.google.com:8443/billing/01AAAA-BBBBBB-CCCCCC/credits/all",
                     "https://user@console.cloud.google.com/billing/01AAAA-BBBBBB-CCCCCC/credits/all",
                     "https://example.test/billing/01AAAA-BBBBBB-CCCCCC/credits/all"
                 })
        {
            Check(!ApiCreditPages.TryExtractGoogleBillingAccountId(badExtractUrl, out _), "reject unsafe extract URL");
        }

        // 5. Common URL, load-failure, empty-text, and challenge gates across all 3 providers
        foreach (var (provider, validUrl, googleId) in new (ApiCreditProvider, string, string?)[]
                 {
                     (ApiCreditProvider.Claude, ApiCreditPages.ClaudeUrl, null),
                     (ApiCreditProvider.OpenAI, ApiCreditPages.OpenAiUrl, null),
                     (ApiCreditProvider.GoogleAi, SyntheticGoogleUrl, SyntheticGoogleBillingId)
                 })
        {
            string prefix = provider == ApiCreditProvider.Claude ? "claude" : provider == ApiCreditProvider.OpenAI ? "openai" : "google";

            var loadFail = ApiCreditPages.Parse(provider, ApiCreditPageLoad.LoadFailed, Now, Kst, googleId);
            Check(loadFail.Failure == new ApiCreditFailure(ApiCreditFailureKind.Unreachable, $"{prefix}.load"),
                $"{prefix} null URL is Unreachable");

            var missingElement = ApiCreditPages.Parse(provider, new(validUrl, null), Now, Kst, googleId);
            Check(missingElement.Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, $"{prefix}.missing-element"),
                $"{prefix} null text is FormatChanged");

            var whitespaceText = ApiCreditPages.Parse(provider, new(validUrl, "   \r\n\t "), Now, Kst, googleId);
            Check(whitespaceText.Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, $"{prefix}.missing-element"),
                $"{prefix} blank text is FormatChanged");

            var challenge = ApiCreditPages.Parse(provider, new(validUrl, CloudflareChallenge), Now, Kst, googleId);
            Check(challenge.Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, $"{prefix}.challenge"),
                $"{prefix} Cloudflare challenge is LoginRequired");

            var loginWall = ApiCreditPages.Parse(provider, new(validUrl, "Sign in\nContinue with Google"), Now, Kst, googleId);
            Check(loginWall.Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, $"{prefix}.challenge"),
                $"{prefix} inline login wall is LoginRequired");

            foreach (string badUrl in new[]
                     {
                         "not-a-url",
                         validUrl.Replace("https://", "http://"),
                         validUrl.Replace("https://", "https://user:pass@"),
                         validUrl.Replace(".com/", ".com:444/"),
                         "https://accounts.google.com/signin",
                         "https://example.test/spending/billing"
                     })
            {
                var redirect = ApiCreditPages.Parse(provider, new(badUrl, "body"), Now, Kst, googleId);
                Check(redirect.Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, $"{prefix}.destination"),
                    $"{prefix} rejects bad destination");
            }
        }

        // 5b. Login-window return page: a signed-in console page on the provider's own host, never billing or sign-in.
        foreach (var (provider, billingUrl, googleId, console) in new (ApiCreditProvider, string, string?, string)[]
                 {
                     (ApiCreditProvider.Claude, ApiCreditPages.ClaudeUrl, null, "https://platform.claude.com/dashboard"),
                     (ApiCreditProvider.OpenAI, ApiCreditPages.OpenAiUrl, null, "https://platform.openai.com/dashboard"),
                     (ApiCreditProvider.GoogleAi, SyntheticGoogleUrl, SyntheticGoogleBillingId,
                         "https://console.cloud.google.com/billing/01AAAA-BBBBBB-CCCCCC/overview")
                 })
        {
            string host = new Uri(billingUrl).Host;
            string origin = "https://" + host;
            Check(ApiCreditPages.IsReturnPage(provider, console, host, googleId), $"{provider} console page returns to billing");
            Check(!ApiCreditPages.IsReturnPage(provider, billingUrl, host, googleId), $"{provider} billing is not a return page");
            foreach (string part in new[]
                     {
                         "login", "signin", "sign-in", "signup", "auth", "verify", "oauth", "callback", "sso", "check-email", "enter-code"
                     })
            {
                Check(!ApiCreditPages.IsReturnPage(provider, $"{origin}/{part}", host, googleId), $"{provider} waits on /{part}");
                Check(!ApiCreditPages.IsReturnPage(provider, $"{origin}/x/{part.ToUpperInvariant()}/y", host, googleId),
                    $"{provider} waits on /{part} in any case and position");
            }
            foreach (string bad in new[]
                     {
                         console.Replace("https://", "http://"), console.Replace("https://", "https://user:pass@"),
                         console.Replace(host, host + ":444"), console.Replace(host, host + ".example.invalid"),
                         "https://example.test/dashboard", "not-a-url", ""
                     })
            {
                Check(!ApiCreditPages.IsReturnPage(provider, bad, host, googleId), $"{provider} rejects untrusted return page");
            }
        }
        Check(ApiCreditPages.IsReturnPage(ApiCreditProvider.GoogleAi, SyntheticGoogleUrl, "console.cloud.google.com", null) &&
              ApiCreditPages.IsReturnPage(ApiCreditProvider.GoogleAi, SyntheticGoogleUrl, "console.cloud.google.com", "02AAAA-BBBBBB-CCCCCC"),
            "Google credits page of an unchosen or other account is not billing");
        Check(!ApiCreditPages.IsReturnPage(ApiCreditProvider.Claude, ApiCreditPages.OpenAiUrl, "platform.claude.com"),
            "another provider's page is not a return page");

        // Google-specific destination guards (missing ID, mismatched ID, wrong sub-path)
        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi, new(SyntheticGoogleUrl, GoogleKoCredits), Now, Kst, null)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "google.destination"),
            "Google requires configured billing ID");
        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi, new(SyntheticGoogleUrl, GoogleKoCredits), Now, Kst, "02AAAA-BBBBBB-CCCCCC")
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "google.destination"),
            "Google rejects mismatched billing ID");
        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new("https://console.cloud.google.com/billing/01AAAA-BBBBBB-CCCCCC/overview", GoogleKoCredits), Now, Kst, SyntheticGoogleBillingId)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "google.destination"),
            "Google rejects non-credits/all path");

        // 6. Claude parser tests
        var claudeKo = ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl, ClaudeKoPromo), Now, Kst);
        Check(claudeKo.IsSuccess && claudeKo.Reading is not null, "Claude KO fixture parses");
        Check(claudeKo.Reading!.Currency == "USD" && claudeKo.Reading.TotalAvailable == 42.15m,
            "Claude KO sums purchased ($0.00) + promo ($42.15) without double-counting sidebar total");
        Check(claudeKo.Reading.Buckets.Count == 2 &&
              claudeKo.Reading.Buckets[0].Kind == ApiCreditBucketKind.Purchased &&
              claudeKo.Reading.Buckets[0].RemainingAmount == 0.00m &&
              claudeKo.Reading.Buckets[0].GrantedAtUtc is null &&
              claudeKo.Reading.Buckets[1].Kind == ApiCreditBucketKind.Promotional &&
              claudeKo.Reading.Buckets[1].RemainingAmount == 42.15m &&
              claudeKo.Reading.Buckets[1].GrantedAmount == 100.00m &&
              claudeKo.Reading.Buckets[1].Name == "Synthetic API credit (Max)" &&
              claudeKo.Reading.Buckets[1].GrantedAtUtc == new DateTimeOffset(2035, 3, 31, 15, 0, 0, TimeSpan.Zero),
            "Claude KO buckets preserve purchased, promotional breakdown, and granted date in UTC");
        Check(claudeKo.Reading.SoonestExpiryUtc == new DateTimeOffset(2035, 5, 20, 0, 0, 0, TimeSpan.Zero),
            "Claude KO converts GMT+9 morning expiry to exact UTC");

        var claudeEn = ApiCreditPages.Parse(ApiCreditProvider.Claude,
            new(ApiCreditPages.ClaudeUrl + "/", ClaudeEnPurchasedAndPromo.Replace("\n", "\r\n")), Now, Kst);
        Check(claudeEn.IsSuccess && claudeEn.Reading is not null, "Claude EN fixture parses with CRLF and trailing slash");
        Check(claudeEn.Reading!.Currency == "USD" && claudeEn.Reading.TotalAvailable == 65.50m &&
              claudeEn.Reading.Buckets.Count == 3 &&
              claudeEn.Reading.Buckets[1].GrantedAtUtc == new DateTimeOffset(2035, 3, 31, 15, 0, 0, TimeSpan.Zero) &&
              claudeEn.Reading.Buckets[2].GrantedAtUtc == new DateTimeOffset(2035, 4, 9, 15, 0, 0, TimeSpan.Zero) &&
              claudeEn.Reading.SoonestExpiryUtc == new DateTimeOffset(2035, 5, 15, 0, 0, 0, TimeSpan.Zero),
            "Claude EN sums purchased + multiple promo rows, parses granted dates, and selects soonest expiry");

        const string claudePurchasedOnly = """
            Billing
            Credit balance
            $18.75
            Buy credits
            Billing details
            """;
        var claudeOnly = ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl, claudePurchasedOnly), Now, Kst);
        Check(claudeOnly.IsSuccess && claudeOnly.Reading is { TotalAvailable: 18.75m, SoonestExpiryUtc: null, Buckets.Count: 1 },
            "Claude purchased-only page parses cleanly");

        Check(ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl,
                "결제\n크레딧 잔액\nUS$0.00\n프로모션 크레딧 US$20.00 사용 가능\n크레딧 구매"), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "claude.missing-promo-table"),
            "Claude rejects positive promo summary without promo table");

        Check(ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl,
                ClaudeKoPromo.Replace("US$42.15 / US$100.00", "invalid")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "claude.invalid-amount"),
            "Claude rejects invalid promo amount instead of substituting zero");

        Check(ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl,
                ClaudeEnPurchasedAndPromo.Replace("$30.00 / $50.00", "$30.00 / €50.00")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "claude.invalid-amount"),
            "Claude rejects different currencies within one balance pair");

        Check(ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl,
                ClaudeKoPromo.Replace("2035년 5월 20일 오전 9:00 GMT+9", "next tuesday")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "claude.invalid-expiry"),
            "Claude rejects invalid promo expiry");

        Check(ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl,
                ClaudeKoPromo.Replace("US$42.15 / US$100.00", "₩42,150 / ₩100,000")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "claude.mixed-currency"),
            "Claude rejects mixed currencies across buckets");

        Check(ApiCreditPages.Parse(ApiCreditProvider.Claude, new(ApiCreditPages.ClaudeUrl,
                "결제\n크레딧 잔액\n크레딧 구매"), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "claude.missing-balance"),
            "Claude rejects missing balance");

        // 7. OpenAI parser tests
        var openAi = ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl, OpenAiGrants), Now, Kst);
        Check(openAi.IsSuccess && openAi.Reading is not null, "OpenAI grants fixture parses");
        Check(openAi.Reading!.Currency == "USD" && openAi.Reading.TotalAvailable == 101.25m &&
              openAi.Reading.Buckets.Count == 2 &&
              openAi.Reading.Buckets[0].RemainingAmount == 91.25m &&
              openAi.Reading.Buckets[0].GrantedAmount == 100.00m &&
              openAi.Reading.Buckets[0].GrantedAtUtc == new DateTimeOffset(2035, 3, 31, 15, 0, 0, TimeSpan.Zero) &&
              openAi.Reading.Buckets[1].RemainingAmount == 10.00m &&
              openAi.Reading.Buckets[1].GrantedAtUtc == new DateTimeOffset(2035, 2, 14, 15, 0, 0, TimeSpan.Zero) &&
              openAi.Reading.SoonestExpiryUtc == new DateTimeOffset(2035, 4, 30, 15, 0, 0, TimeSpan.Zero),
            "OpenAI sums only Available rows, captures Received dates, and picks soonest expiry");

        var openAiExpired = ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl, OpenAiAllExpired), Now, Kst);
        Check(openAiExpired.IsSuccess && openAiExpired.Reading is { Currency: "USD", TotalAvailable: 0m, Buckets.Count: 0, SoonestExpiryUtc: null },
            "OpenAI all-expired/inactive table returns $0.00 cleanly");

        foreach (string loading in new[]
                 {
                     "Credit Grants\nUSD\nReceived\tState\tBalance\tExpires",
                     "Credit Grants\nUSD\nUS$0.00 / US$0.00\nReceived\tState\tBalance\tExpires\n\n"
                 })
            Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl, loading), Now, Kst)
                .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.missing-rows"),
                "OpenAI table header without rows is not a zero balance");

        const string openAiZeroAvailableWithEarlierExpiry = """
            Credit Grants
            USD
            Received	State	Balance	Expires
            Apr 01, 2035	Available	$0.00 / $50.00	Apr 20, 2035
            Apr 02, 2035	Available	$15.00 / $20.00	-
            Apr 03, 2035	Available	$5.00 / $10.00	Jul 01, 2035
            """;
        var openAiZeroCheck = ApiCreditPages.Parse(ApiCreditProvider.OpenAI,
            new(ApiCreditPages.OpenAiUrl, openAiZeroAvailableWithEarlierExpiry), Now, TimeZoneInfo.Utc);
        Check(openAiZeroCheck.IsSuccess && openAiZeroCheck.Reading!.TotalAvailable == 20.00m &&
              openAiZeroCheck.Reading.SoonestExpiryUtc == new DateTimeOffset(2035, 6, 30, 15, 0, 0, TimeSpan.Zero),
            "OpenAI ignores $0.00 bucket and null expiry when computing SoonestExpiryUtc");

        // Date-only values mean 00:00 KST on every PC, so the balance stays visible for the whole expiry date.
        foreach (int offsetHours in new[] { -8, 0, 9, 14 })
        {
            var pcZone = TimeZoneInfo.CreateCustomTimeZone("PC" + offsetHours, TimeSpan.FromHours(offsetHours), "PC", "PC");
            var reading = ApiCreditPages.Parse(ApiCreditProvider.OpenAI,
                new(ApiCreditPages.OpenAiUrl, OpenAiGrants), Now, pcZone).Reading!;
            Check(reading.Buckets.SequenceEqual(openAi.Reading.Buckets) &&
                  reading.SoonestExpiryUtc == openAi.Reading.SoonestExpiryUtc,
                "OpenAI date-only values do not depend on the PC time zone: UTC" + offsetHours);
            var expiryDay = reading.SoonestExpiryUtc!.Value;
            Check(!ApiCreditPanelModel.HasExpiredActiveBucket(reading, expiryDay.AddHours(24).AddTicks(-1)) &&
                  ApiCreditPanelModel.HasExpiredActiveBucket(reading, expiryDay.AddHours(24)),
                "OpenAI balance ends with the KST expiry date: UTC" + offsetHours);
        }
        var timedOpenAi = ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
            OpenAiGrants.Replace("May 01, 2035", "May 1, 2035, 9:00 AM")), Now, TimeZoneInfo.Utc);
        Check(timedOpenAi.Reading!.SoonestExpiryUtc == new DateTimeOffset(2035, 5, 1, 9, 0, 0, TimeSpan.Zero),
            "OpenAI expiry with a time of day still uses the PC time zone");

        Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
                OpenAiGrants.Replace("Available", "MysteryState")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.unknown-state"),
            "OpenAI rejects unknown state");

        Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
                OpenAiGrants.Replace("US$91.25 / US$100.00", "US$91.25")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.invalid-amount"),
            "OpenAI rejects malformed balance pair");

        Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
                OpenAiGrants.Replace("US$91.25 / US$100.00", "US$91.25 / €100.00")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.invalid-amount"),
            "OpenAI rejects different currencies within one balance pair");

        Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
                OpenAiGrants.Replace("May 01, 2035", "soon")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.invalid-expiry"),
            "OpenAI rejects malformed expiry");

        Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
                OpenAiGrants.Replace("US$10.00 / US$10.00", "€10.00 / €10.00")), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.mixed-currency"),
            "OpenAI rejects mixed currencies");

        Check(ApiCreditPages.Parse(ApiCreditProvider.OpenAI, new(ApiCreditPages.OpenAiUrl,
                "Credit Grants\nNo table here"), Now, Kst)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "openai.missing-table"),
            "OpenAI rejects missing table header");

        // 8. Google Cloud Billing parser tests
        var googleKo = ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
            new(SyntheticGoogleUrl, GoogleKoCredits), Now, Kst, SyntheticGoogleBillingId);
        Check(googleKo.IsSuccess && googleKo.Reading is not null, "Google KO multi-line tab fixture parses");
        Check(googleKo.Reading!.Currency == "KRW" && googleKo.Reading.TotalAvailable == 130000.75m &&
              googleKo.Reading.Buckets.Count == 2 &&
              googleKo.Reading.Buckets[0].Kind == ApiCreditBucketKind.CloudCredit &&
              googleKo.Reading.Buckets[0].Name == "합성 환영 크레딧" &&
              googleKo.Reading.Buckets[0].RemainingAmount == 120000.50m &&
              googleKo.Reading.Buckets[0].GrantedAmount == 150000.00m &&
              googleKo.Reading.Buckets[0].GrantedAtUtc == new DateTimeOffset(2035, 3, 31, 15, 0, 0, TimeSpan.Zero) &&
              googleKo.Reading.Buckets[1].Name == "Synthetic Developer Benefit" &&
              googleKo.Reading.Buckets[1].RemainingAmount == 10000.25m &&
              googleKo.Reading.Buckets[1].GrantedAtUtc == new DateTimeOffset(2035, 4, 4, 15, 0, 0, TimeSpan.Zero) &&
              googleKo.Reading.SoonestExpiryUtc == new DateTimeOffset(2035, 6, 30, 15, 0, 0, TimeSpan.Zero),
            "Google KO sums all Available KRW cloud credits, parses start dates, handles NBSP, and picks soonest expiry");

        // Verify Credit ID values are never stored anywhere in the parsed reading JSON
        string googleJson = JsonSerializer.Serialize(googleKo.Reading, ApiCreditJsonContext.Default.ApiCreditReading);
        Check(!googleJson.Contains("SYNTH:Credit-", StringComparison.Ordinal) &&
              !googleJson.Contains("01AAAA-BBBBBB-CCCCCC", StringComparison.Ordinal) &&
              !googleJson.Contains("00000000-0000-4000-8000-000000000001", StringComparison.Ordinal),
            "Google parser never stores Credit ID or Billing Account ID in reading");

        var googleEn = ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
            new(SyntheticGoogleUrl, GoogleEnCredits), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId);
        Check(googleEn.IsSuccess && googleEn.Reading is not null, "Google EN single-line tab fixture parses");
        Check(googleEn.Reading!.Currency == "USD" && googleEn.Reading.TotalAvailable == 65.00m &&
              googleEn.Reading.Buckets.Count == 1 &&
              googleEn.Reading.Buckets[0].Name == "Synthetic Cloud Grant" &&
              googleEn.Reading.Buckets[0].GrantedAtUtc == new DateTimeOffset(2035, 4, 1, 0, 0, 0, TimeSpan.Zero) &&
              googleEn.Reading.SoonestExpiryUtc == new DateTimeOffset(2035, 8, 15, 0, 0, 0, TimeSpan.Zero),
            "Google EN includes Available row with start date and excludes Expired row");

        // Optional start date column absent degrades gracefully to null GrantedAtUtc without failing parse.
        const string googleNoStartCol = "Billing\nCredits\nCredit name\tStatus\tRemaining value\tOriginal value\tEnd date\n" +
            "Synthetic No Start\tAvailable\t$25.00\t$50.00\tAug 15, 2035";
        var googleNoStartRes = ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
            new(SyntheticGoogleUrl, googleNoStartCol), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId);
        Check(googleNoStartRes.IsSuccess && googleNoStartRes.Reading!.Buckets.Single().GrantedAtUtc is null,
            "Google parser tolerates missing optional Start date column");

        const string googleEmpty = """
            Billing
            Credits
            Credit name	Status	Remaining	Remaining value	Original value	Type	Credit ID	Scope	Start date	End date	Credit application type
            No credits to display
            """;
        var googleEmptyRes = ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
            new(SyntheticGoogleUrl, googleEmpty), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId);
        Check(googleEmptyRes.IsSuccess && googleEmptyRes.Reading is { TotalAvailable: 0m, Buckets.Count: 0, SoonestExpiryUtc: null },
            "Google explicit empty table returns 0 cleanly");

        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new(SyntheticGoogleUrl, GoogleEnCredits.Replace("Available", "UnknownStatus")), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "google.unknown-status"),
            "Google rejects unknown status");

        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new(SyntheticGoogleUrl, GoogleEnCredits.Replace("$65.00", "not-money")), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "google.invalid-amount"),
            "Google rejects invalid remaining amount");

        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new(SyntheticGoogleUrl, GoogleKoCredits.Replace("₩10,000.25", "$10.00").Replace("₩20,000.00", "$20.00")),
                Now, Kst, SyntheticGoogleBillingId)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "google.mixed-currency"),
            "Google rejects mixed currencies");

        Check(ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new(SyntheticGoogleUrl, "Billing\nCredits\nNo table header here"), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId)
            .Failure == new ApiCreditFailure(ApiCreditFailureKind.FormatChanged, "google.missing-table"),
            "Google rejects missing table header");

        // 9. Verify on-disk synthetic fixture files stay in sync when running inside the repository tree
        string? fixtureDir = FindFixtureDirectory();
        if (fixtureDir is not null)
        {
            string ReadFixture(string name) => File.ReadAllText(Path.Combine(fixtureDir, name));

            var diskClaudeKo = ApiCreditPages.Parse(ApiCreditProvider.Claude,
                new(ApiCreditPages.ClaudeUrl, ReadFixture("claude-ko-promo.txt")), Now, Kst);
            Check(diskClaudeKo.IsSuccess && diskClaudeKo.Reading!.TotalAvailable == 42.15m, "disk fixture claude-ko-promo.txt");

            var diskClaudeEn = ApiCreditPages.Parse(ApiCreditProvider.Claude,
                new(ApiCreditPages.ClaudeUrl, ReadFixture("claude-en-purchased-and-promo.txt")), Now, Kst);
            Check(diskClaudeEn.IsSuccess && diskClaudeEn.Reading!.TotalAvailable == 65.50m, "disk fixture claude-en-purchased-and-promo.txt");

            var diskOpenAi = ApiCreditPages.Parse(ApiCreditProvider.OpenAI,
                new(ApiCreditPages.OpenAiUrl, ReadFixture("openai-credit-grants.txt")), Now, Kst);
            Check(diskOpenAi.IsSuccess && diskOpenAi.Reading!.TotalAvailable == 101.25m, "disk fixture openai-credit-grants.txt");

            var diskOpenAiExpired = ApiCreditPages.Parse(ApiCreditProvider.OpenAI,
                new(ApiCreditPages.OpenAiUrl, ReadFixture("openai-all-expired.txt")), Now, Kst);
            Check(diskOpenAiExpired.IsSuccess && diskOpenAiExpired.Reading!.TotalAvailable == 0m, "disk fixture openai-all-expired.txt");

            var diskGoogleKo = ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new(SyntheticGoogleUrl, ReadFixture("google-ko-cloud-credits.txt")), Now, Kst, SyntheticGoogleBillingId);
            Check(diskGoogleKo.IsSuccess && diskGoogleKo.Reading!.TotalAvailable == 130000.75m, "disk fixture google-ko-cloud-credits.txt");

            var diskGoogleEn = ApiCreditPages.Parse(ApiCreditProvider.GoogleAi,
                new(SyntheticGoogleUrl, ReadFixture("google-en-cloud-credits.txt")), Now, TimeZoneInfo.Utc, SyntheticGoogleBillingId);
            Check(diskGoogleEn.IsSuccess && diskGoogleEn.Reading!.TotalAvailable == 65.00m, "disk fixture google-en-cloud-credits.txt");

            var diskChallenge = ApiCreditPages.Parse(ApiCreditProvider.OpenAI,
                new(ApiCreditPages.OpenAiUrl, ReadFixture("challenge-cloudflare.txt")), Now, Kst);
            Check(diskChallenge.Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "openai.challenge"),
                "disk fixture challenge-cloudflare.txt");
        }

        return count;
    }

    private static string? FindFixtureDirectory()
    {
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                string candidate = Path.Combine(dir.FullName, "testdata", "api-credits");
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
        }
        return null;
    }
}
