namespace AiBurgerClock;

internal interface IQuotaCacheAdapter
{
    Task<QuotaCache?> ReadAsync(CancellationToken cancellationToken);
    Task WriteAsync(QuotaReading reading, DateTimeOffset at, IReadOnlyList<DateTimeOffset> anchors, CancellationToken cancellationToken);
    Task DeleteAsync(CancellationToken cancellationToken);
    bool RestoreOnStart(QuotaSourceMode mode);
    // Called once at a normal exit, after reads have ended.
    void SaveMissedDeletion();
}

internal sealed class QuotaCacheAdapter(UsageStore? store, string key, QuotaProvider provider,
    Action<QuotaCache>? validate = null) : IQuotaCacheAdapter
{
    internal const string GeminiWebKey = "AccountQuota.v1.GeminiWeb";
    internal const string AntigravityKey = "AccountQuota.v1.Antigravity";
    internal const string LegacyAntigravityWebKey = "AccountQuota.v1.AntigravityWeb";

    internal static QuotaCacheAdapter ForCli(UsageStore? store, QuotaProvider provider)
    {
        if (!QuotaNames.HasCliRoute(provider)) throw new ArgumentOutOfRangeException(nameof(provider));
        return provider == QuotaProvider.Antigravity
            ? new(store, AntigravityKey, provider, cache => ValidateFixedCache(cache, AntigravityUsageCli.IsReading))
            : new(store, "AccountQuota.v1." + provider, provider);
    }

    internal static QuotaCacheAdapter ForGeminiWeb(UsageStore? store) =>
        new(store, GeminiWebKey, QuotaProvider.Gemini, ValidateGeminiWebCache);

    internal static QuotaCacheAdapter Unavailable(QuotaProvider provider) => new(null, "", provider);

    public bool RestoreOnStart(QuotaSourceMode mode) => store is not null && mode == QuotaSourceMode.Active;

    // Logout does not wait for a read, so this gate keeps a late write from clearing the marker of a newer deletion.
    // Callers queue here under their own state lock, and waiters are released in that order.
    private readonly SemaphoreSlim order = new(1, 1);

    // Writes and deletions are numbered when requested. pendingDeletion is the latest deletion not finished yet (0 = none).
    private long sequence;
    private long pendingDeletion;

    private string MarkerPath => $"{store!.DatabasePath}.{key}.delete-pending";

    public async Task<QuotaCache?> ReadAsync(CancellationToken cancellationToken)
    {
        if (store is null) return null;
        long through = Volatile.Read(ref sequence);
        await order.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref pendingDeletion) == 0 && !DeletePendingMarker.Exists(MarkerPath))
                return await store.ReadQuotaCacheAsync(key, provider, validate, cancellationToken).ConfigureAwait(false);
            await DeleteMarkedAsync(through, cancellationToken).ConfigureAwait(false);
            return null;
        }
        finally { order.Release(); }
    }

    public async Task WriteAsync(QuotaReading reading, DateTimeOffset at, IReadOnlyList<DateTimeOffset> anchors, CancellationToken cancellationToken)
    {
        if (store is null) return;
        long request = Interlocked.Increment(ref sequence);
        await order.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await store.WriteQuotaCacheAsync(key, new(1, reading, at, anchors), validate, cancellationToken).ConfigureAwait(false);
            // A marker left behind would drop this value at the next start, so that failure is reported.
            if (CompleteThrough(request)) DeletePendingMarker.Clear(MarkerPath);
        }
        finally { order.Release(); }
    }

    public async Task DeleteAsync(CancellationToken cancellationToken)
    {
        if (store is null) return;
        // Record intent even if the caller cancels before acquiring the gate.
        long request = Interlocked.Increment(ref sequence);
        long previous;
        do
        {
            previous = Volatile.Read(ref pendingDeletion);
            if (previous > request) break;
        } while (Interlocked.CompareExchange(ref pendingDeletion, request, previous) != previous);
        // Queue under the caller's state lock, but always do file I/O off its thread.
        await order.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            DeletePendingMarker.TryCreate(MarkerPath);
            await DeleteMarkedAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally { order.Release(); }
    }

    // A failed deletion reaches the caller, because logout stays pending on it, and leaves the marker for the next start.
    private async Task DeleteMarkedAsync(long through, CancellationToken cancellationToken)
    {
        await store!.DeleteQuotaCacheAsync(key, cancellationToken).ConfigureAwait(false);
        if (!CompleteThrough(through)) return;
        try { DeletePendingMarker.Clear(MarkerPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // Nothing is left to restore.
    }

    // A later logout can be queued while SQLite is busy.
    private bool CompleteThrough(long request)
    {
        long pending = Volatile.Read(ref pendingDeletion);
        return pending <= request && Interlocked.CompareExchange(ref pendingDeletion, 0, pending) == pending;
    }

    // Only the marker is tried again, so a locked database cannot delay the exit.
    public void SaveMissedDeletion()
    {
        if (Volatile.Read(ref pendingDeletion) != 0) DeletePendingMarker.TryCreate(MarkerPath);
    }

    internal static void ValidateGeminiWebCache(QuotaCache cache) => ValidateFixedCache(cache, GeminiUsagePage.IsWebReading);

    private static void ValidateFixedCache(QuotaCache cache, Func<QuotaReading, bool> isReading)
    {
        if (!isReading(cache.Reading) || cache.ResetAnchors.Count != 0 || cache.ResetAnchorPolicyVersion != 0)
            throw new InvalidDataException("Invalid fixed-schedule quota cache.");
    }
}
