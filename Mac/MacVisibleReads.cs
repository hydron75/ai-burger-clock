namespace AiBurgerClock;

// Puts off a provider's hourly read while its page cannot be drawn (screen off or locked) and reads once when the screen
// is visible again. It is the wait of the shared monitor, so a read that is put off is not started and not counted, and
// the monitor's own rules (sign-in needed, 30 a day, 60 s) still decide when it is due. "지금 조회" is not held back.
// A read that failed because the screen went off meanwhile is repeated once in the same way.
internal sealed class MacVisibleReads(IApiCreditPageReader web, Func<bool> visible, Func<ApiCreditState> state,
    Func<DateTimeOffset>? utcNow = null, Func<SemaphoreSlim, TimeSpan, CancellationToken, Task<bool>>? wait = null)
    : IApiCreditPageReader
{
    // The screen is looked at only while a read is owed. Two looks in a row must see it, so the network has a moment
    // after a wake and a screen that is on for an instant starts nothing.
    internal static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(5);

    private readonly Func<DateTimeOffset> utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    private readonly Func<SemaphoreSlim, TimeSpan, CancellationToken, Task<bool>> wait =
        wait ?? ((wake, delay, token) => wake.WaitAsync(delay, token));
    // Used by the provider's one monitor loop only, which never waits and reads at the same time.
    private bool owed;
    private bool repeat;
    private bool interrupted;

    public async Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken cancellationToken)
    {
        bool repeating = repeat;
        owed = repeat = interrupted = false;
        bool shown = visible();
        ApiCreditPageLoad page = await web.LoadAsync(provider, url, script, cancellationToken).ConfigureAwait(false);
        interrupted = !repeating && !(shown && visible());
        return page;
    }

    // True: woken by a request or a setting. False: the automatic read is due.
    internal async Task<bool> WaitAsync(SemaphoreSlim wake, TimeSpan delay, CancellationToken cancellationToken)
    {
        if (interrupted && state().Failure is not null) owed = repeat = true;
        interrupted = false;
        if (!owed)
        {
            // A repeat the monitor refused (30 a day) is over; the next hour's read has its own.
            repeat = false;
            if (await wait(wake, delay, cancellationToken).ConfigureAwait(false)) return true;
            if (visible()) return false;
            owed = true;
        }
        for (bool seen = false; ;)
        {
            bool ready = visible() && !(state().CooldownUntilUtc > utcNow());
            if (ready && seen)
            {
                owed = false;
                return false;
            }
            seen = ready;
            if (await wait(wake, LookAgain, cancellationToken).ConfigureAwait(false)) return true;
        }
    }
}

// The shared monitor takes its wait only together with a store interface.
internal sealed class MacApiCreditStore(UsageStore store) : IApiCreditStore
{
    public string DatabasePath => store.DatabasePath;
    public Task<ApiCreditCache?> ReadCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken) =>
        store.ReadApiCreditCacheAsync(provider, cancellationToken);
    public Task WriteCacheAsync(ApiCreditCache cache, CancellationToken cancellationToken) =>
        store.WriteApiCreditCacheAsync(cache, cancellationToken);
    public Task DeleteCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken) =>
        store.DeleteApiCreditCacheAsync(provider, cancellationToken);
    public Task<ApiCreditDailyCount?> ReadDailyCountAsync(ApiCreditProvider provider, CancellationToken cancellationToken) =>
        store.ReadApiCreditDailyCountAsync(provider, cancellationToken);
    public Task WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount dailyCount, CancellationToken cancellationToken) =>
        store.WriteApiCreditDailyCountAsync(provider, dailyCount, cancellationToken);
}
