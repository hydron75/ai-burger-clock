namespace AiBurgerClock;

internal sealed partial class AccountQuotaMonitor
{
    private enum AuthRequest { None, QuotaFailure, Immediate }

    private sealed class AuthRun(IQuotaAuthProbe probe)
    {
        internal readonly IQuotaAuthProbe Probe = probe;
        internal readonly SemaphoreSlim Wake = new(0, 1);
        internal AuthRequest Pending;
        internal QuotaAuth? Latest;
        internal QuotaAuth? LastRecoveryRequest;
    }

    private static readonly TimeSpan AuthPollInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan AuthFailureMinimumInterval = TimeSpan.FromMinutes(15);

    internal static bool AuthIsDue(DateTimeOffset now, DateTimeOffset? lastAttemptUtc, bool afterQuotaFailure) =>
        lastAttemptUtc is null || now - lastAttemptUtc >= (afterQuotaFailure ? AuthFailureMinimumInterval : AuthPollInterval);

    internal QuotaAuth? LatestAuth(QuotaProvider provider)
    {
        lock (sync)
            return sources.TryGetValue(provider, out var entry) ? entry.Auth?.Latest ?? entry.State.Auth : null;
    }

    private void RequestAuthAfterQuota(AuthRun auth, QuotaObservation? success)
    {
        lock (sync)
        {
            if (success is null)
            {
                QueueAuthCheck(auth, AuthRequest.QuotaFailure);
                return;
            }
            var latest = auth.Latest;
            if (latest is null || ReferenceEquals(latest, auth.LastRecoveryRequest) ||
                (latest.Status != QuotaAuthStatus.Unknown && !latest.RequiresLogin(success.CheckedAtUtc))) return;
            auth.LastRecoveryRequest = latest;
            QueueAuthCheck(auth, AuthRequest.Immediate);
        }
    }

    // Callers hold sync. A throttled failure must not replace a pending immediate check.
    private void QueueAuthCheck(AuthRun auth, AuthRequest request)
    {
        if (disposed || lifetime.IsCancellationRequested) return;
        if (request > auth.Pending) auth.Pending = request;
        if (auth.Wake.CurrentCount == 0) auth.Wake.Release();
    }

    private async Task RunAuthAsync(AuthRun auth)
    {
        CancellationToken cancellationToken = lifetime.Token;
        DateTimeOffset? lastAttemptUtc = null;
        var request = AuthRequest.None;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                DateTimeOffset now = utcNow().ToUniversalTime();
                if (request == AuthRequest.Immediate ||
                    AuthIsDue(now, lastAttemptUtc, request == AuthRequest.QuotaFailure))
                {
                    lastAttemptUtc = now;
                    request = AuthRequest.None;
                    QuotaAuth result;
                    try { result = await auth.Probe.ProbeAsync(now, cancellationToken).ConfigureAwait(false); }
                    catch (Exception) when (!cancellationToken.IsCancellationRequested) { result = new(QuotaAuthStatus.Unknown, now); }
                    // A CLI check can see the credentials at launch. A quota success during
                    // that check is newer evidence even if the CLI returns after the quota.
                    lock (sync)
                    {
                        if (disposed || cancellationToken.IsCancellationRequested) return;
                        auth.Latest = result with { CheckedAtUtc = now };
                    }
                    RaiseChanged();
                    continue;
                }
                TimeSpan delay = AuthPollInterval - (now - lastAttemptUtc!.Value);
                bool signaled = await auth.Wake.WaitAsync(
                    delay <= AuthPollInterval ? delay : AuthPollInterval, cancellationToken).ConfigureAwait(false);
                lock (sync)
                {
                    request = signaled ? auth.Pending : AuthRequest.None;
                    if (signaled) auth.Pending = AuthRequest.None;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }
}
