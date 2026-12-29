using System.Text.Json.Serialization;

namespace AiBurgerClock;

internal enum ApiCreditProvider { Claude, OpenAI, GoogleAi }

internal enum ApiCreditBucketKind { Purchased, Promotional, CloudCredit }

internal enum ApiCreditGoogleCategory { Monthly, VertexTrial, Other }

internal enum ApiCreditFailureKind { LoginRequired, Unreachable, FormatChanged }

internal enum ApiCreditSourceMode { Active, Off, Unavailable }

internal static class ApiCreditProviders
{
    internal static IReadOnlyList<ApiCreditProvider> All { get; } =
        Array.AsReadOnly([ApiCreditProvider.Claude, ApiCreditProvider.OpenAI, ApiCreditProvider.GoogleAi]);
}

internal sealed record ApiCreditFailure(ApiCreditFailureKind Kind, string Rule);

internal sealed record ApiCreditBucket(
    ApiCreditBucketKind Kind,
    string Currency,
    decimal RemainingAmount,
    decimal? GrantedAmount,
    DateTimeOffset? ExpiresAtUtc,
    string? Name = null,
    DateTimeOffset? GrantedAtUtc = null,
    int? GroupId = null,
    ApiCreditGoogleCategory? GoogleCategory = null)
{
    // Never include balances, currency or credit names in diagnostics or exception messages.
    public override string ToString() => nameof(ApiCreditBucket);
}

internal sealed record ApiCreditReading(
    ApiCreditProvider Provider,
    string? AccountLabel,
    string Currency,
    decimal TotalAvailable,
    IReadOnlyList<ApiCreditBucket> Buckets,
    DateTimeOffset? SoonestExpiryUtc)
{
    // Never include account labels, balances or bucket details in diagnostics.
    public override string ToString() => nameof(ApiCreditReading);
}

internal readonly record struct ApiCreditPageLoad(string? FinalUrl, string? Text)
{
    public static ApiCreditPageLoad LoadFailed => default;

    // Neither the navigation destination nor the rendered document belongs in diagnostics.
    public override string ToString() => nameof(ApiCreditPageLoad);
}

internal sealed record ApiCreditPageDom(string? Url, string? Text)
{
    public override string ToString() => nameof(ApiCreditPageDom);
}

internal sealed record ApiCreditParseResult(
    ApiCreditReading? Reading = null,
    ApiCreditFailure? Failure = null)
{
    public bool IsSuccess => Reading is not null && Failure is null;
    public override string ToString() => nameof(ApiCreditParseResult);
}

internal sealed record ApiCreditCache(
    int Version,
    DateTimeOffset SuccessfulAtUtc,
    ApiCreditReading Reading)
{
    public override string ToString() => nameof(ApiCreditCache);
}

internal sealed record ApiCreditProviderSettings(
    bool Enabled = false,
    bool LogoutPending = false);

internal sealed record ApiCreditSettings(
    ApiCreditProviderSettings? Claude = null,
    ApiCreditProviderSettings? OpenAI = null,
    ApiCreditProviderSettings? GoogleAi = null,
    string? GoogleBillingAccountId = null)
{
    // Never expose the stored Google billing account ID in logs or exception messages.
    public override string ToString() => nameof(ApiCreditSettings);
}

internal sealed record ApiCreditDailyCount(
    int Version,
    string DateKst,
    [property: JsonRequired] int Count);

internal enum ApiCreditRefreshBlockReason
{
    None,
    Inactive,
    Busy,
    Cooldown,
    DailyLimitReached
}

internal readonly record struct ApiCreditRefreshAvailability(
    bool CanRefresh,
    ApiCreditRefreshBlockReason Reason,
    int CooldownRemainingSeconds = 0,
    int DailyCountUsed = 0,
    int DailyLimit = ApiCreditMonitor.DailyRefreshLimit);
