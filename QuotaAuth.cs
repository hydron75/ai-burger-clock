namespace AiBurgerClock;

internal enum QuotaAuthStatus { Unknown, SignedIn, SignedOut }

internal sealed record QuotaAuth(QuotaAuthStatus Status, DateTimeOffset CheckedAtUtc,
    string? Method = null, DateTimeOffset? ExpiresNoLaterThanUtc = null)
{
    internal bool RequiresLogin(DateTimeOffset now) =>
        Status == QuotaAuthStatus.SignedOut ||
        Status == QuotaAuthStatus.SignedIn && ExpiresNoLaterThanUtc <= now;
}

internal interface IQuotaAuthProbe
{
    Task<QuotaAuth> ProbeAsync(DateTimeOffset startedAtUtc, CancellationToken cancellationToken);
}
