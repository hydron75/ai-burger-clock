using System.Globalization;
using System.Text.RegularExpressions;

namespace AiBurgerClock;

// Each host owns a single hidden read-only WebView per load, including timeout and disposal.
// Never extract cookies/tokens, call private billing endpoints, or mutate page DOM.
internal interface IApiCreditPageReader
{
    Task<ApiCreditPageLoad> LoadAsync(
        ApiCreditProvider provider,
        string url,
        string script,
        CancellationToken cancellationToken);
}

internal static partial class ApiCreditPages
{
    internal const string ClaudeUrl = "https://platform.claude.com/spending/billing";
    internal const string OpenAiUrl = "https://platform.openai.com/settings/organization/billing/credit-grants";
    internal const string GoogleBillingHomeUrl = "https://console.cloud.google.com/billing?hl=en";
    internal const string ReadScript = "JSON.stringify({ url: location.href, text: (document.body || {}).innerText ?? null })";

    private static readonly string[] BotChallengeMarkers =
    [
        "Verify you are human",
        "Just a moment",
        "Checking if the site connection is secure",
        "Enable JavaScript and cookies to continue",
        "Attention Required! | Cloudflare",
        "사람인지 확인",
        "잠시만 기다려 주세요"
    ];

    private static readonly string[] LoginWallMarkers =
    [
        "Sign in",
        "Log in",
        "Continue with Google",
        "Continue with email",
        "로그인"
    ];

    private static readonly string[] EmptyExpiryTokens = ["-", "—", "None", "Never", "N/A", "없음", "만료 없음"];

    private static readonly string[] EnglishDateOnlyFormats =
    [
        "MMM d, yyyy",
        "MMM dd, yyyy",
        "MMMM d, yyyy",
        "MMMM dd, yyyy",
        "yyyy-MM-dd"
    ];

    private static readonly string[] EnglishDateTimeFormats =
    [
        "MMM d, yyyy, h:mm tt",
        "MMM dd, yyyy, h:mm tt",
        "MMMM d, yyyy, h:mm tt",
        "MMMM dd, yyyy, h:mm tt",
        "MMM d, yyyy 'at' h:mm tt",
        "MMM dd, yyyy 'at' h:mm tt",
        "MMM d, yyyy h:mm tt",
        "MMM dd, yyyy h:mm tt"
    ];

    internal static bool IsValidGoogleBillingAccountId(string? billingAccountId) =>
        !string.IsNullOrEmpty(billingAccountId) && GoogleBillingAccountIdRegex().IsMatch(billingAccountId);

    internal static string GoogleBillingUrl(string billingAccountId) =>
        IsValidGoogleBillingAccountId(billingAccountId)
            ? $"https://console.cloud.google.com/billing/{billingAccountId}/credits/all?hl=en"
            : throw new ArgumentException("Invalid Google billing account ID.", nameof(billingAccountId));

    internal static bool TryExtractGoogleBillingAccountId(string? url, out string? billingAccountId)
    {
        billingAccountId = null;
        if (!TryParseSecureHttpsUri(url, out var uri) ||
            !uri.Host.Equals("console.cloud.google.com", StringComparison.OrdinalIgnoreCase))
            return false;

        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !segments[0].Equals("billing", StringComparison.Ordinal))
            return false;

        string candidate = segments[1];
        if (!IsValidGoogleBillingAccountId(candidate)) return false;
        billingAccountId = candidate;
        return true;
    }

    // Path parts of sign-in, sign-up and verification pages. The login window waits on these instead of reopening billing.
    private static readonly string[] SignInPathParts =
        ["login", "signin", "sign-in", "signup", "auth", "verify", "oauth", "callback", "sso", "check-email", "enter-code"];

    // A signed-in console page other than billing on the provider's own host: the login window opens billing once more
    // from there. Sign-in pages are waited on. host is the billing page's host; Google passes the chosen billing account.
    internal static bool IsReturnPage(ApiCreditProvider provider, string? url, string host,
        string? expectedGoogleBillingAccountId = null) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host == host && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        !IsAllowedUrl(provider, url, expectedGoogleBillingAccountId) &&
        !SignInPathParts.Any(part => uri.AbsolutePath.Contains(part, StringComparison.OrdinalIgnoreCase));

    internal static bool IsAllowedUrl(ApiCreditProvider provider, string? url, string? expectedGoogleBillingAccountId = null)
    {
        if (!TryParseSecureHttpsUri(url, out var uri)) return false;
        string path = uri.AbsolutePath.TrimEnd('/');
        return provider switch
        {
            ApiCreditProvider.Claude =>
                uri.Host.Equals("platform.claude.com", StringComparison.OrdinalIgnoreCase) &&
                path.Equals("/spending/billing", StringComparison.Ordinal),
            ApiCreditProvider.OpenAI =>
                uri.Host.Equals("platform.openai.com", StringComparison.OrdinalIgnoreCase) &&
                path.Equals("/settings/organization/billing/credit-grants", StringComparison.Ordinal),
            ApiCreditProvider.GoogleAi =>
                IsValidGoogleBillingAccountId(expectedGoogleBillingAccountId) &&
                uri.Host.Equals("console.cloud.google.com", StringComparison.OrdinalIgnoreCase) &&
                path.Equals($"/billing/{expectedGoogleBillingAccountId}/credits/all", StringComparison.Ordinal),
            _ => false
        };
    }

    internal static ApiCreditParseResult Parse(
        ApiCreditProvider provider,
        ApiCreditPageLoad load,
        DateTimeOffset now,
        TimeZoneInfo timeZone,
        string? expectedGoogleBillingAccountId = null)
    {
        _ = now;
        string prefix = RulePrefix(provider);
        if (load.FinalUrl is null)
            return Fail(ApiCreditFailureKind.Unreachable, $"{prefix}.load");
        if (!IsAllowedUrl(provider, load.FinalUrl, expectedGoogleBillingAccountId))
            return Fail(ApiCreditFailureKind.LoginRequired, $"{prefix}.destination");
        if (load.Text is null)
            return Fail(ApiCreditFailureKind.FormatChanged, $"{prefix}.missing-element");
        if (IsBotChallenge(load.Text))
            return Fail(ApiCreditFailureKind.LoginRequired, $"{prefix}.challenge");
        if (string.IsNullOrWhiteSpace(load.Text))
            return Fail(ApiCreditFailureKind.FormatChanged, $"{prefix}.missing-element");
        if (IsLoginWallWithoutAnchor(provider, load.Text))
            return Fail(ApiCreditFailureKind.LoginRequired, $"{prefix}.challenge");

        string normalized = NormalizeNewlines(load.Text);
        return provider switch
        {
            ApiCreditProvider.Claude => ParseClaude(normalized, timeZone),
            ApiCreditProvider.OpenAI => ParseOpenAi(normalized, timeZone),
            ApiCreditProvider.GoogleAi => ParseGoogleAi(normalized, timeZone),
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };
    }

    private static string RulePrefix(ApiCreditProvider provider) => provider switch
    {
        ApiCreditProvider.Claude => "claude",
        ApiCreditProvider.OpenAI => "openai",
        ApiCreditProvider.GoogleAi => "google",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    private static ApiCreditParseResult Fail(ApiCreditFailureKind kind, string rule) =>
        new(Failure: new(kind, rule));

    private static ApiCreditParseResult Ok(ApiCreditReading reading) => new(Reading: reading);

    private static bool TryParseSecureHttpsUri(string? url, out Uri uri)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var parsed) &&
            parsed.Scheme == Uri.UriSchemeHttps &&
            parsed.IsDefaultPort &&
            parsed.UserInfo.Length == 0)
        {
            uri = parsed;
            return true;
        }
        uri = null!;
        return false;
    }

    private static bool IsBotChallenge(string text)
    {
        foreach (string marker in BotChallengeMarkers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsLoginWallWithoutAnchor(ApiCreditProvider provider, string text)
    {
        bool hasAnchor = provider switch
        {
            ApiCreditProvider.Claude =>
                text.Contains("크레딧 잔액", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Credit balance", StringComparison.OrdinalIgnoreCase),
            ApiCreditProvider.OpenAI =>
                text.Contains("Credit Grants", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Received\tState\tBalance\tExpires", StringComparison.OrdinalIgnoreCase),
            ApiCreditProvider.GoogleAi =>
                text.Contains("크레딧 이름", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Credit name", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (hasAnchor) return false;

        foreach (string marker in LoginWallMarkers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string NormalizeNewlines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    // ---------------- Claude (platform.claude.com/spending/billing) ----------------

    private static ApiCreditParseResult ParseClaude(string text, TimeZoneInfo timeZone)
    {
        string[] lines = text.Split('\n');
        int billingStart = FindExactLine(lines, 0, "결제", "Billing");
        int balanceHeading = billingStart >= 0
            ? FindExactLine(lines, billingStart + 1, "크레딧 잔액", "Credit balance")
            : FindExactLine(lines, 0, "크레딧 잔액", "Credit balance");
        if (balanceHeading < 0)
            return Fail(ApiCreditFailureKind.FormatChanged, "claude.missing-balance");

        string? purchasedCurrency = null;
        decimal? purchasedAmount = null;
        decimal? promoSummaryAmount = null;

        int cursor = balanceHeading + 1;
        for (; cursor < lines.Length; cursor++)
        {
            string trimmed = lines[cursor].Trim();
            if (trimmed.Length == 0) continue;
            if (IsExactAny(trimmed, "크레딧 구매", "Buy credits", "프로모션 크레딧", "Promotional credits",
                    "결제 정보", "Billing details", "Payment methods", "청구서 내역", "Invoices", "Invoice history"))
                break;

            if (TryParseMoney(trimmed, out string currency, out decimal amount))
            {
                if (purchasedAmount is not null)
                    return Fail(ApiCreditFailureKind.FormatChanged, "claude.duplicate-balance");
                purchasedCurrency = currency;
                purchasedAmount = amount;
                continue;
            }

            if (TryExtractClaudePromoSummary(trimmed, out decimal summaryAmount))
                promoSummaryAmount = summaryAmount;
        }

        if (purchasedCurrency is null || purchasedAmount is null)
            return Fail(ApiCreditFailureKind.FormatChanged, "claude.missing-balance");

        var buckets = new List<ApiCreditBucket>
        {
            new(ApiCreditBucketKind.Purchased, purchasedCurrency, purchasedAmount.Value, null, null)
        };

        int promoSectionLine = FindExactLine(lines, cursor, "프로모션 크레딧", "Promotional credits");
        if (promoSectionLine >= 0)
        {
            int promoEndLine = FindExactLine(lines, promoSectionLine + 1,
                "결제 정보", "Billing details", "Payment methods", "청구서 내역", "Invoices", "Invoice history");
            if (promoEndLine < 0) promoEndLine = lines.Length;

            string promoSection = string.Join('\n', lines[(promoSectionLine + 1)..promoEndLine]);
            var promoError = ParseClaudePromotionalSection(promoSection, timeZone, buckets, out bool sawTable);
            if (promoError is not null) return promoError;

            if (!sawTable && promoSummaryAmount is > 0m &&
                !promoSection.Contains("없습니다", StringComparison.OrdinalIgnoreCase) &&
                !promoSection.Contains("No promotional credits", StringComparison.OrdinalIgnoreCase))
            {
                return Fail(ApiCreditFailureKind.FormatChanged, "claude.missing-promo-table");
            }
        }
        else if (promoSummaryAmount is > 0m)
        {
            return Fail(ApiCreditFailureKind.FormatChanged, "claude.missing-promo-table");
        }

        foreach (var bucket in buckets)
        {
            if (!bucket.Currency.Equals(purchasedCurrency, StringComparison.Ordinal))
                return Fail(ApiCreditFailureKind.FormatChanged, "claude.mixed-currency");
        }

        decimal total = 0m;
        foreach (var bucket in buckets) total += bucket.RemainingAmount;

        return Ok(new ApiCreditReading(
            ApiCreditProvider.Claude,
            AccountLabel: null,
            Currency: purchasedCurrency,
            TotalAvailable: total,
            Buckets: Array.AsReadOnly(buckets.ToArray()),
            SoonestExpiryUtc: ComputeSoonestExpiry(buckets)));
    }

    private static bool TryExtractClaudePromoSummary(string line, out decimal amount)
    {
        amount = 0m;
        if (!line.Contains("프로모션 크레딧", StringComparison.OrdinalIgnoreCase) &&
            !line.Contains("promotional credit", StringComparison.OrdinalIgnoreCase))
            return false;

        var match = EmbeddedMoneyRegex().Match(line);
        return match.Success && TryParseMoney(match.Value, out _, out amount);
    }

    private static ApiCreditParseResult? ParseClaudePromotionalSection(
        string section, TimeZoneInfo timeZone, List<ApiCreditBucket> buckets, out bool sawTable)
    {
        sawTable = false;
        int headerIndex = FindClaudePromoHeaderStart(section);
        if (headerIndex < 0) return null;

        sawTable = true;
        string table = section[headerIndex..];

        // Claude promotional table has 5 tab-separated columns (Name, Balance, Applies to, Expires, Date granted),
        // sometimes with line breaks between header/body cells.
        int pos = 0;
        var headerCells = new List<string>();
        while (headerCells.Count < 5)
        {
            if (!TryReadCell(table, ref pos, isLastColumn: headerCells.Count == 4, out string cell))
                return Fail(ApiCreditFailureKind.FormatChanged, "claude.missing-promo-columns");
            headerCells.Add(cell);
        }

        int nameCol = -1, balanceCol = -1, expiresCol = -1, grantedCol = -1;
        for (int i = 0; i < headerCells.Count; i++)
        {
            string h = headerCells[i];
            if (IsExactAny(h, "이름", "Name")) nameCol = i;
            else if (IsExactAny(h, "잔액", "Balance")) balanceCol = i;
            else if (IsExactAny(h, "만료일", "Expires", "Expiration", "Expiration date")) expiresCol = i;
            else if (IsExactAny(h, "부여 날짜", "Date granted", "Granted", "Granted date")) grantedCol = i;
        }
        if (nameCol < 0 || balanceCol < 0 || expiresCol < 0)
            return Fail(ApiCreditFailureKind.FormatChanged, "claude.missing-promo-columns");

        int rowCount = 0;
        while (pos < table.Length)
        {
            SkipWhitespace(table, ref pos);
            if (pos >= table.Length) break;

            string[] row = new string[headerCells.Count];
            for (int col = 0; col < row.Length; col++)
            {
                if (!TryReadCell(table, ref pos, isLastColumn: col == row.Length - 1, out string cell))
                    return Fail(ApiCreditFailureKind.FormatChanged, "claude.invalid-promo-row");
                row[col] = cell;
            }

            if (!TryParseMoneyPair(row[balanceCol], out string currency, out decimal remaining, out decimal granted))
                return Fail(ApiCreditFailureKind.FormatChanged, "claude.invalid-amount");
            if (!TryParseOptionalExpiry(row[expiresCol], timeZone, out DateTimeOffset? expiresUtc))
                return Fail(ApiCreditFailureKind.FormatChanged, "claude.invalid-expiry");
            DateTimeOffset? grantedAtUtc = grantedCol >= 0 &&
                TryParseOptionalExpiry(row[grantedCol], timeZone, out DateTimeOffset? parsedGranted)
                ? parsedGranted
                : null;

            string? name = string.IsNullOrWhiteSpace(row[nameCol]) ? null : row[nameCol];
            buckets.Add(new ApiCreditBucket(
                ApiCreditBucketKind.Promotional, currency, remaining, granted, expiresUtc, name, grantedAtUtc));
            rowCount++;
        }

        if (rowCount == 0)
            return Fail(ApiCreditFailureKind.FormatChanged, "claude.invalid-promo-row");
        return null;
    }

    private static int FindClaudePromoHeaderStart(string section)
    {
        int offset = 0;
        while (offset < section.Length)
        {
            int lineEnd = section.IndexOf('\n', offset);
            if (lineEnd < 0) lineEnd = section.Length;
            string line = section[offset..lineEnd];
            int tab = line.IndexOf('\t');
            if (tab > 0)
            {
                string first = line[..tab].Trim();
                if (IsExactAny(first, "이름", "Name"))
                    return offset;
            }
            offset = lineEnd + 1;
        }
        return -1;
    }

    private static bool TryReadCell(string text, ref int pos, bool isLastColumn, out string value)
    {
        value = "";
        if (pos >= text.Length) return false;

        if (!isLastColumn)
        {
            int tab = text.IndexOf('\t', pos);
            if (tab < 0) return false;
            value = text[pos..tab].Trim();
            pos = tab + 1;
            return true;
        }

        // Last column in a row: skip any leading blank lines before the cell value, then read to newline or EOF.
        while (pos < text.Length && (text[pos] == '\n' || text[pos] == ' ' || text[pos] == '\u00A0'))
            pos++;
        if (pos >= text.Length) return false;

        int nl = text.IndexOf('\n', pos);
        if (nl < 0)
        {
            value = text[pos..].Trim();
            pos = text.Length;
        }
        else
        {
            value = text[pos..nl].Trim();
            pos = nl + 1;
        }
        return value.Length > 0;
    }

    private static void SkipWhitespace(string text, ref int pos)
    {
        while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
    }

    // ---------------- OpenAI (platform.openai.com/settings/organization/billing/credit-grants) ----------------

    // The page shows dates without a time. They are stored as 00:00 KST on every PC, which is how
    // ApiCreditPanelModel recognizes a date-only expiry and keeps its balance visible on that date.
    private static readonly TimeZoneInfo OpenAiDateZone = TimeZoneInfo.CreateCustomTimeZone(
        "OpenAI date-only KST", TimeSpan.FromHours(9), "KST", "KST");

    private static ApiCreditParseResult ParseOpenAi(string text, TimeZoneInfo timeZone)
    {
        string[] lines = text.Split('\n');
        int headerLine = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].Contains('\t')) continue;
            string[] cols = lines[i].Split('\t');
            if (cols.Length != 4) continue;
            if (IsExactAny(cols[0].Trim(), "Received", "수령일") &&
                IsExactAny(cols[1].Trim(), "State", "상태") &&
                IsExactAny(cols[2].Trim(), "Balance", "잔액") &&
                IsExactAny(cols[3].Trim(), "Expires", "만료일"))
            {
                headerLine = i;
                break;
            }
        }
        if (headerLine < 0)
            return Fail(ApiCreditFailureKind.FormatChanged, "openai.missing-table");

        bool hasHeading = false;
        string? fallbackCurrency = null;
        for (int i = 0; i < headerLine; i++)
        {
            string trimmed = lines[i].Trim();
            if (IsExactAny(trimmed, "Credit Grants", "Credit grants")) hasHeading = true;
            if (i >= headerLine - 4)
            {
                if (IsIsoCurrencyCode(trimmed)) fallbackCurrency = trimmed.ToUpperInvariant();
                else if (TryParseMoneyPair(trimmed, out string summaryCurrency, out _, out _))
                    fallbackCurrency ??= summaryCurrency;
            }
        }
        if (!hasHeading)
            return Fail(ApiCreditFailureKind.FormatChanged, "openai.missing-heading");

        var activeBuckets = new List<ApiCreditBucket>();
        bool hasRows = false;
        for (int i = headerLine + 1; i < lines.Length; i++)
        {
            string raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;
            hasRows = true;

            string[] cols = raw.Split('\t');
            if (cols.Length != 4)
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.invalid-row");

            string received = cols[0].Trim();
            string state = cols[1].Trim();
            string balance = cols[2].Trim();
            string expires = cols[3].Trim();

            if (!TryParseDateOnly(received, OpenAiDateZone, out DateTimeOffset receivedUtc))
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.invalid-date");
            if (!TryParseMoneyPair(balance, out string currency, out decimal remaining, out decimal granted))
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.invalid-amount");

            fallbackCurrency ??= currency;

            if (IsExactAny(state, "Available", "사용 가능"))
            {
                if (!TryParseOptionalExpiry(expires, timeZone, out DateTimeOffset? expiresUtc, OpenAiDateZone))
                    return Fail(ApiCreditFailureKind.FormatChanged, "openai.invalid-expiry");
                activeBuckets.Add(new ApiCreditBucket(
                    ApiCreditBucketKind.Purchased, currency, remaining, granted, expiresUtc, GrantedAtUtc: receivedUtc));
            }
            else if (IsExactAny(state, "Expired", "Inactive", "Used", "Voided", "만료됨", "비활성"))
            {
                continue;
            }
            else
            {
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.unknown-state");
            }
        }

        if (activeBuckets.Count == 0)
        {
            // A header without rows may be a table that is still loading, so it is never read as a zero balance.
            if (!hasRows)
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.missing-rows");
            if (fallbackCurrency is null)
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.missing-currency");
            return Ok(new ApiCreditReading(
                ApiCreditProvider.OpenAI,
                AccountLabel: null,
                Currency: fallbackCurrency,
                TotalAvailable: 0m,
                Buckets: Array.AsReadOnly(Array.Empty<ApiCreditBucket>()),
                SoonestExpiryUtc: null));
        }

        string primaryCurrency = activeBuckets[0].Currency;
        decimal total = 0m;
        foreach (var bucket in activeBuckets)
        {
            if (!bucket.Currency.Equals(primaryCurrency, StringComparison.Ordinal))
                return Fail(ApiCreditFailureKind.FormatChanged, "openai.mixed-currency");
            total += bucket.RemainingAmount;
        }

        return Ok(new ApiCreditReading(
            ApiCreditProvider.OpenAI,
            AccountLabel: null,
            Currency: primaryCurrency,
            TotalAvailable: total,
            Buckets: Array.AsReadOnly(activeBuckets.ToArray()),
            SoonestExpiryUtc: ComputeSoonestExpiry(activeBuckets)));
    }

    // ---------------- Google AI (console.cloud.google.com/billing/{id}/credits/all) ----------------

    private static ApiCreditParseResult ParseGoogleAi(string text, TimeZoneInfo timeZone)
    {
        int headerStart = FindGoogleHeaderStart(text);
        if (headerStart < 0)
            return Fail(ApiCreditFailureKind.FormatChanged, "google.missing-table");

        string tableText = text[headerStart..];
        if (!TryReadGoogleTable(tableText, out var headers, out var rows, out bool sawEmptyNotice))
            return Fail(ApiCreditFailureKind.FormatChanged, "google.invalid-row");

        int nameCol = -1, statusCol = -1, remainingCol = -1, originalCol = -1, startDateCol = -1, endDateCol = -1;
        for (int i = 0; i < headers.Count; i++)
        {
            string h = headers[i];
            if (IsExactAny(h, "크레딧 이름", "Credit name", "Name")) nameCol = i;
            else if (IsExactAny(h, "상태", "Status")) statusCol = i;
            else if (IsExactAny(h, "잔액", "Remaining value", "Current value", "Balance")) remainingCol = i;
            else if (IsExactAny(h, "원래 값", "Original value")) originalCol = i;
            else if (IsExactAny(h, "시작일", "Start date")) startDateCol = i;
            else if (IsExactAny(h, "종료일", "End date", "Expiration date")) endDateCol = i;
            // Credit ID column is intentionally ignored so account/credit identifiers are never stored.
        }

        if (nameCol < 0 || statusCol < 0 || remainingCol < 0 || endDateCol < 0)
            return Fail(ApiCreditFailureKind.FormatChanged, "google.missing-columns");

        var activeBuckets = new List<ApiCreditBucket>();
        string? fallbackCurrency = null;

        foreach (string[] row in rows)
        {
            string status = row[statusCol];
            string remainingText = row[remainingCol];

            if (IsExactAny(status, "사용 가능", "Available", "Active"))
            {
                if (!TryParseMoney(remainingText, out string currency, out decimal remaining))
                    return Fail(ApiCreditFailureKind.FormatChanged, "google.invalid-amount");

                decimal? original = null;
                if (originalCol >= 0 && !IsEmptyToken(row[originalCol]))
                {
                    if (!TryParseMoney(row[originalCol], out string origCurrency, out decimal origAmount) ||
                        !origCurrency.Equals(currency, StringComparison.Ordinal))
                        return Fail(ApiCreditFailureKind.FormatChanged, "google.invalid-amount");
                    original = origAmount;
                }

                if (!TryParseOptionalExpiry(row[endDateCol], timeZone, out DateTimeOffset? expiresUtc))
                    return Fail(ApiCreditFailureKind.FormatChanged, "google.invalid-expiry");
                DateTimeOffset? grantedAtUtc = startDateCol >= 0 &&
                    TryParseOptionalExpiry(row[startDateCol], timeZone, out DateTimeOffset? parsedStart)
                    ? parsedStart
                    : null;

                string? name = string.IsNullOrWhiteSpace(row[nameCol]) ? null : row[nameCol];
                activeBuckets.Add(new ApiCreditBucket(
                    ApiCreditBucketKind.CloudCredit, currency, remaining, original, expiresUtc, name, grantedAtUtc));
                fallbackCurrency ??= currency;
            }
            else if (IsExactAny(status, "만료됨", "Expired", "소진됨", "Exhausted", "Depleted", "Used",
                         "취소됨", "Canceled", "Cancelled", "Inactive", "비활성", "Pending", "대기 중"))
            {
                if (!IsEmptyToken(remainingText))
                {
                    if (!TryParseMoney(remainingText, out string rowCurrency, out _))
                        return Fail(ApiCreditFailureKind.FormatChanged, "google.invalid-amount");
                    fallbackCurrency ??= rowCurrency;
                }
            }
            else
            {
                return Fail(ApiCreditFailureKind.FormatChanged, "google.unknown-status");
            }
        }

        if (activeBuckets.Count == 0)
        {
            if (rows.Count == 0 && !sawEmptyNotice)
                return Fail(ApiCreditFailureKind.FormatChanged, "google.missing-rows");
            return Ok(new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                AccountLabel: null,
                Currency: fallbackCurrency ?? "USD",
                TotalAvailable: 0m,
                Buckets: Array.AsReadOnly(Array.Empty<ApiCreditBucket>()),
                SoonestExpiryUtc: null));
        }

        string primaryCurrency = activeBuckets[0].Currency;
        decimal total = 0m;
        foreach (var bucket in activeBuckets)
        {
            if (!bucket.Currency.Equals(primaryCurrency, StringComparison.Ordinal))
                return Fail(ApiCreditFailureKind.FormatChanged, "google.mixed-currency");
            total += bucket.RemainingAmount;
        }

        return Ok(new ApiCreditReading(
            ApiCreditProvider.GoogleAi,
            AccountLabel: null,
            Currency: primaryCurrency,
            TotalAvailable: total,
            Buckets: Array.AsReadOnly(activeBuckets.ToArray()),
            SoonestExpiryUtc: ComputeSoonestExpiry(activeBuckets)));
    }

    private static int FindGoogleHeaderStart(string text)
    {
        int offset = 0;
        while (offset < text.Length)
        {
            int lineEnd = text.IndexOf('\n', offset);
            if (lineEnd < 0) lineEnd = text.Length;
            string line = text[offset..lineEnd];
            int tab = line.IndexOf('\t');
            string first = (tab >= 0 ? line[..tab] : line).Trim();
            if (IsExactAny(first, "크레딧 이름", "Credit name"))
                return offset;
            offset = lineEnd + 1;
        }
        return -1;
    }

    private static bool TryReadGoogleTable(
        string tableText, out List<string> headers, out List<string[]> rows, out bool sawEmptyNotice)
    {
        headers = [];
        rows = [];
        sawEmptyNotice = false;

        int firstNewline = tableText.IndexOf('\n');
        string firstLine = firstNewline < 0 ? tableText : tableText[..firstNewline];

        // Layout B: standard single-line tab-delimited rows (common in English / simple DOM tables).
        if (firstLine.Contains('\t'))
        {
            string[] rawHeaders = firstLine.Split('\t');
            int nonEmpty = 0;
            foreach (string cell in rawHeaders)
            {
                if (!string.IsNullOrWhiteSpace(cell)) nonEmpty++;
            }
            if (nonEmpty >= 4)
            {
                int lastNonEmpty = rawHeaders.Length - 1;
                while (lastNonEmpty >= 0 && string.IsNullOrWhiteSpace(rawHeaders[lastNonEmpty])) lastNonEmpty--;
                for (int i = 0; i <= lastNonEmpty; i++)
                    headers.Add(rawHeaders[i].Trim());

                if (firstNewline < 0) return true;
                string[] bodyLines = tableText[(firstNewline + 1)..].Split('\n');
                foreach (string rawLine in bodyLines)
                {
                    string trimmedLine = rawLine.Trim();
                    if (trimmedLine.Length == 0) continue;
                    if (IsGoogleEmptyNotice(trimmedLine))
                    {
                        sawEmptyNotice = true;
                        continue;
                    }
                    string[] rawCells = rawLine.Split('\t');
                    if (rawCells.Length < headers.Count) return false;
                    for (int extra = headers.Count; extra < rawCells.Length; extra++)
                    {
                        if (!string.IsNullOrWhiteSpace(rawCells[extra])) return false;
                    }
                    string[] row = new string[headers.Count];
                    for (int i = 0; i < headers.Count; i++) row[i] = rawCells[i].Trim();
                    rows.Add(row);
                }
                return true;
            }
        }

        // Layout A: Chromium Angular/MDC table where cells contain line breaks around '\t' and trailing empty action cells.
        string[] chunks = tableText.Split('\t');
        int idx = 0;
        while (idx < chunks.Length)
        {
            string cell = chunks[idx].Trim();
            if (cell.Length == 0) break;
            headers.Add(cell);
            idx++;
        }
        if (headers.Count < 4) return false;

        int colCount = headers.Count;
        while (idx < chunks.Length)
        {
            // Skip trailing empty separator cells between rows.
            while (idx < chunks.Length && string.IsNullOrWhiteSpace(chunks[idx])) idx++;
            if (idx >= chunks.Length) break;

            if (IsGoogleEmptyNotice(chunks[idx].Trim()))
            {
                sawEmptyNotice = true;
                idx++;
                continue;
            }

            if (idx + colCount > chunks.Length) return false;
            string[] row = new string[colCount];
            for (int c = 0; c < colCount; c++)
                row[c] = chunks[idx + c].Trim();
            rows.Add(row);
            idx += colCount;
        }

        return true;
    }

    private static bool IsGoogleEmptyNotice(string text) =>
        text.Contains("표시할 크레딧이 없습니다", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("표시할 행이 없습니다", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("No credits to display", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("No rows to display", StringComparison.OrdinalIgnoreCase);

    // ---------------- Shared Money / Date / Helpers ----------------

    internal static bool TryParseMoney(string text, out string currency, out decimal amount)
    {
        currency = "";
        amount = 0m;
        string trimmed = text.Trim();
        var match = MoneyRegex().Match(trimmed);
        if (!match.Success) return false;

        string symbol = match.Groups["prefix"].Value.Trim();
        string number = match.Groups["amount"].Value;
        string? normalizedCurrency = symbol.ToUpperInvariant() switch
        {
            "$" or "US$" or "USD" => "USD",
            "₩" or "KRW" => "KRW",
            "€" or "EUR" => "EUR",
            "£" or "GBP" => "GBP",
            "¥" or "JPY" => "JPY",
            _ => null
        };
        if (normalizedCurrency is null) return false;

        if (!decimal.TryParse(number, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal parsed) || parsed < 0m)
            return false;

        currency = normalizedCurrency;
        amount = parsed;
        return true;
    }

    internal static bool TryParseMoneyPair(string text, out string currency, out decimal remaining, out decimal granted)
    {
        currency = "";
        remaining = 0m;
        granted = 0m;
        string[] parts = text.Split('/');
        if (parts.Length != 2) return false;
        if (!TryParseMoney(parts[0], out string leftCurrency, out decimal leftAmount) ||
            !TryParseMoney(parts[1], out string rightCurrency, out decimal rightAmount))
            return false;
        if (!leftCurrency.Equals(rightCurrency, StringComparison.Ordinal)) return false;

        currency = leftCurrency;
        remaining = leftAmount;
        granted = rightAmount;
        return true;
    }

    internal static bool TryParseOptionalExpiry(string text, TimeZoneInfo timeZone, out DateTimeOffset? expiresAtUtc,
        TimeZoneInfo? dateOnlyZone = null)
    {
        expiresAtUtc = null;
        string trimmed = text.Trim();
        if (IsEmptyToken(trimmed)) return true;

        if (TryParseKoreanDateTime(trimmed, timeZone, out var koDt))
        {
            expiresAtUtc = koDt;
            return true;
        }
        if (TryParseEnglishDateTime(trimmed, timeZone, out var enDt))
        {
            expiresAtUtc = enDt;
            return true;
        }
        if (TryParseDateOnly(trimmed, dateOnlyZone ?? timeZone, out var dateOnly))
        {
            expiresAtUtc = dateOnly;
            return true;
        }
        return false;
    }

    private static bool TryParseKoreanDateTime(string text, TimeZoneInfo timeZone, out DateTimeOffset utc)
    {
        utc = default;
        var match = KoreanDateTimeRegex().Match(text);
        if (!match.Success) return false;

        if (!int.TryParse(match.Groups["y"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
            !int.TryParse(match.Groups["m"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int month) ||
            !int.TryParse(match.Groups["d"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int day) ||
            !int.TryParse(match.Groups["h"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int hour12) ||
            !int.TryParse(match.Groups["min"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int minute))
            return false;

        if (hour12 < 1 || hour12 > 12 || minute < 0 || minute > 59) return false;
        bool isPm = match.Groups["ampm"].Value == "오후";
        int hour24 = (hour12 % 12) + (isPm ? 12 : 0);

        if (!TryBuildDateTime(year, month, day, hour24, minute, out var local)) return false;

        string tz = match.Groups["tz"].Value.Trim();
        if (tz.Length > 0)
        {
            if (!TryParseGmtOffset(tz, out var offset)) return false;
            utc = new DateTimeOffset(local, offset).ToUniversalTime();
            return true;
        }

        utc = ConvertLocalToUtc(local, timeZone);
        return true;
    }

    private static bool TryParseEnglishDateTime(string text, TimeZoneInfo timeZone, out DateTimeOffset utc)
    {
        utc = default;
        string body = text;
        TimeSpan? explicitOffset = null;

        var tzMatch = TrailingGmtOffsetRegex().Match(text);
        if (tzMatch.Success)
        {
            if (!TryParseGmtOffset(tzMatch.Groups["tz"].Value, out var offset)) return false;
            explicitOffset = offset;
            body = text[..tzMatch.Index].Trim();
        }

        if (!DateTime.TryParseExact(body, EnglishDateTimeFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local))
            return false;

        utc = explicitOffset is { } parsedOffset
            ? new DateTimeOffset(local, parsedOffset).ToUniversalTime()
            : ConvertLocalToUtc(local, timeZone);
        return true;
    }

    private static bool TryParseDateOnly(string text, TimeZoneInfo timeZone, out DateTimeOffset utc)
    {
        utc = default;
        string trimmed = text.Trim();

        var koMatch = KoreanDateOnlyRegex().Match(trimmed);
        if (koMatch.Success)
        {
            if (!int.TryParse(koMatch.Groups["y"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
                !int.TryParse(koMatch.Groups["m"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int month) ||
                !int.TryParse(koMatch.Groups["d"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int day) ||
                !TryBuildDateTime(year, month, day, 0, 0, out var koLocal))
                return false;
            utc = ConvertLocalToUtc(koLocal, timeZone);
            return true;
        }

        if (DateTime.TryParseExact(trimmed, EnglishDateOnlyFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var enLocal))
        {
            utc = ConvertLocalToUtc(enLocal, timeZone);
            return true;
        }

        return false;
    }

    private static bool TryBuildDateTime(int year, int month, int day, int hour, int minute, out DateTime value)
    {
        value = default;
        if (year < 1970 || year > 9000 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
            return false;
        value = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return true;
    }

    private static DateTimeOffset ConvertLocalToUtc(DateTime local, TimeZoneInfo zone)
    {
        DateTime adjusted = local;
        if (zone.IsInvalidTime(adjusted))
        {
            // Advance past a spring-forward gap deterministically.
            for (int minutes = 1; minutes <= 180 && zone.IsInvalidTime(adjusted); minutes++)
                adjusted = local.AddMinutes(minutes);
        }
        TimeSpan offset = zone.IsAmbiguousTime(adjusted)
            ? zone.GetAmbiguousTimeOffsets(adjusted).Max()
            : zone.GetUtcOffset(adjusted);
        return new DateTimeOffset(adjusted, offset).ToUniversalTime();
    }

    private static bool TryParseGmtOffset(string token, out TimeSpan offset)
    {
        offset = TimeSpan.Zero;
        string trimmed = token.Trim().ToUpperInvariant();
        if (trimmed is "UTC" or "GMT" or "Z") return true;

        var match = GmtOffsetRegex().Match(trimmed);
        if (!match.Success) return false;
        int sign = match.Groups["sign"].Value == "-" ? -1 : 1;
        if (!int.TryParse(match.Groups["h"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int hours))
            return false;
        int minutes = 0;
        if (match.Groups["m"].Success &&
            !int.TryParse(match.Groups["m"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out minutes))
            return false;
        if (hours > 14 || minutes > 59 || (hours == 14 && minutes > 0)) return false;

        offset = new TimeSpan(sign * hours, sign * minutes, 0);
        return true;
    }

    private static DateTimeOffset? ComputeSoonestExpiry(IReadOnlyList<ApiCreditBucket> buckets)
    {
        DateTimeOffset? soonest = null;
        foreach (var bucket in buckets)
        {
            if (bucket.RemainingAmount <= 0m || bucket.ExpiresAtUtc is not { } expiry) continue;
            if (soonest is null || expiry < soonest.Value) soonest = expiry;
        }
        return soonest;
    }

    private static int FindExactLine(string[] lines, int startIndex, params ReadOnlySpan<string> candidates)
    {
        for (int i = Math.Max(0, startIndex); i < lines.Length; i++)
        {
            if (IsExactAny(lines[i].AsSpan().Trim(), candidates)) return i;
        }
        return -1;
    }

    private static bool IsExactAny(ReadOnlySpan<char> value, params ReadOnlySpan<string> candidates)
    {
        foreach (string candidate in candidates)
        {
            if (value.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsEmptyToken(string value)
    {
        ReadOnlySpan<char> trimmed = value.AsSpan().Trim();
        return trimmed.Length == 0 || IsExactAny(trimmed, EmptyExpiryTokens);
    }

    private static bool IsIsoCurrencyCode(string value) =>
        value.Length == 3 &&
        (value.Equals("USD", StringComparison.OrdinalIgnoreCase) ||
         value.Equals("KRW", StringComparison.OrdinalIgnoreCase) ||
         value.Equals("EUR", StringComparison.OrdinalIgnoreCase) ||
         value.Equals("GBP", StringComparison.OrdinalIgnoreCase) ||
         value.Equals("JPY", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"^[0-9A-F]{6}-[0-9A-F]{6}-[0-9A-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleBillingAccountIdRegex();

    [GeneratedRegex(@"^(?<prefix>US\$|\$|₩|€|£|¥|(?:USD|KRW|EUR|GBP|JPY)\s+)\s*(?<amount>(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d{1,4})?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MoneyRegex();

    [GeneratedRegex(@"(?:US\$|\$|₩|€|£|¥|(?:USD|KRW|EUR|GBP|JPY)\s+)\s*(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d{1,4})?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmbeddedMoneyRegex();

    [GeneratedRegex(@"^(?<y>\d{4})년\s*(?<m>\d{1,2})월\s*(?<d>\d{1,2})일\s+(?<ampm>오전|오후)\s+(?<h>\d{1,2}):(?<min>\d{2})(?:\s+(?<tz>(?:GMT|UTC)(?:[+-]\d{1,2}(?::\d{2})?)?))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KoreanDateTimeRegex();

    [GeneratedRegex(@"^(?<y>\d{4})(?:년\s*(?<m>\d{1,2})월\s*(?<d>\d{1,2})일|\.\s*(?<m>\d{1,2})\.\s*(?<d>\d{1,2})\.?)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex KoreanDateOnlyRegex();

    [GeneratedRegex(@"\s+(?<tz>(?:GMT|UTC)(?:[+-]\d{1,2}(?::\d{2})?)?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrailingGmtOffsetRegex();

    [GeneratedRegex(@"^(?:GMT|UTC)(?<sign>[+-])(?<h>\d{1,2})(?::(?<m>\d{2}))?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex GmtOffsetRegex();
}
