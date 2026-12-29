using System.Globalization;

namespace AiBurgerClock;

internal sealed record ApiCreditState(
    ApiCreditProvider Provider,
    ApiCreditSourceMode Mode = ApiCreditSourceMode.Off,
    ApiCreditReading? Reading = null,
    DateTimeOffset? CheckedAtUtc = null,
    DateTimeOffset? LastSuccessfulCheckUtc = null,
    bool IsRefreshing = false,
    bool IsPrevious = false,
    ApiCreditFailure? Failure = null,
    string CacheError = "",
    DateTimeOffset? CooldownUntilUtc = null,
    string? DailyCountDateKst = null,
    int DailyCountUsed = 0)
{
    public override string ToString() => nameof(ApiCreditState);
}

internal interface IApiCreditStore
{
    string DatabasePath { get; }
    Task<ApiCreditCache?> ReadCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken);
    Task WriteCacheAsync(ApiCreditCache cache, CancellationToken cancellationToken);
    Task DeleteCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken);
    Task<ApiCreditDailyCount?> ReadDailyCountAsync(ApiCreditProvider provider, CancellationToken cancellationToken);
    Task WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount dailyCount, CancellationToken cancellationToken);
}

internal enum ApiCreditRefreshKind
{
    Manual,
    Auto,
    LoginInitial
}

internal sealed class ApiCreditMonitor : IDisposable
{
    internal static readonly TimeSpan ManualRefreshCooldown = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan StaleThreshold = TimeSpan.FromHours(24);
    internal const int WindowsAutoRefreshMinute = 11;
    internal const int MacAutoRefreshMinute = 32;
    internal const int DailyRefreshLimit = 30;
    internal const string DailyCountReadErrorText = "조회 횟수 확인 실패 · 잠시 후 다시 시도";
    internal const string DailyCountCorruptErrorText = "저장된 API 크레딧 조회 횟수가 손상되어 오늘은 조회를 제한합니다.";

    internal enum DailyCountLoadStatus { Loaded, Corrupt, TransientFailure }

    // Shared by ApiCreditMonitor and MacOpenAiRemoteCredits so daily-count merge and
    // corrupt-counter capping stay identical across both hosts.
    internal static bool MergeStoredDailyCount(
        ApiCreditDailyCount? stored, ref string? dateKst, ref int used)
    {
        if (stored is null) return false;
        if (dateKst is null || string.CompareOrdinal(stored.DateKst, dateKst) > 0)
        {
            dateKst = stored.DateKst;
            used = stored.Count;
            return true;
        }
        if (string.Equals(stored.DateKst, dateKst, StringComparison.Ordinal) && stored.Count > used)
        {
            used = stored.Count;
            return true;
        }
        return false;
    }

    internal static ApiCreditState ApplyDailyCountCorruptCap(
        ApiCreditState state, DateTimeOffset nowUtc, out ApiCreditDailyCount cap)
    {
        cap = new(UsageStore.ApiCreditDailyCountVersion, KstDateKey(nowUtc.ToUniversalTime()), DailyRefreshLimit);
        return state with
        {
            DailyCountDateKst = cap.DateKst,
            DailyCountUsed = cap.Count,
            CacheError = state.CacheError == DailyCountReadErrorText ? "" : state.CacheError
        };
    }

    // Keep the recorded day across a one-day clock rollback.
    internal static bool DailyCountApplies(string? recordedKst, string todayKst) =>
        recordedKst == todayKst ||
        DateOnly.TryParseExact(recordedKst, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var recorded) &&
        recorded.DayNumber == DateOnly.ParseExact(todayKst, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber + 1;

    // A corrupt count or failed count write lasts only for its KST day, independent of balance saves.
    internal static string EffectiveCacheError(string cacheError, string dailyCountError, bool countApplies)
    {
        if (!countApplies || dailyCountError.Length == 0) return cacheError;
        return cacheError.Length == 0 ? dailyCountError : cacheError + "\n" + dailyCountError;
    }

    private sealed class UsageStoreApiCreditAdapter(UsageStore usageStore) : IApiCreditStore
    {
        public string DatabasePath => usageStore.DatabasePath;
        public Task<ApiCreditCache?> ReadCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken) =>
            usageStore.ReadApiCreditCacheAsync(provider, cancellationToken);
        public Task WriteCacheAsync(ApiCreditCache cache, CancellationToken cancellationToken) =>
            usageStore.WriteApiCreditCacheAsync(cache, cancellationToken);
        public Task DeleteCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken) =>
            usageStore.DeleteApiCreditCacheAsync(provider, cancellationToken);
        public Task<ApiCreditDailyCount?> ReadDailyCountAsync(ApiCreditProvider provider, CancellationToken cancellationToken) =>
            usageStore.ReadApiCreditDailyCountAsync(provider, cancellationToken);
        public Task WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount dailyCount, CancellationToken cancellationToken) =>
            usageStore.WriteApiCreditDailyCountAsync(provider, dailyCount, cancellationToken);
    }

    private sealed class ProviderRun(ApiCreditProvider provider, ApiCreditSourceMode mode)
    {
        internal readonly ApiCreditProvider Provider = provider;
        internal ApiCreditState State = new(provider, Mode: mode);
        internal readonly SemaphoreSlim Wake = new(0, 1);
        internal readonly SemaphoreSlim Gate = new(1, 1);
        internal long Generation;
        internal long CooldownResetGeneration;
        internal ApiCreditRefreshKind? PendingKind;
        internal bool DailyCountLoaded;
        internal string? DailyCountDateKst;
        internal int DailyCountUsed;
        internal string DailyCountError = "";
        // Neither the marker nor the SQLite deletion of a signed-out balance succeeded.
        internal volatile bool InvalidationUnsaved;
        internal DateTimeOffset? CooldownUntilUtc;
        internal CancellationTokenSource? ActiveRead;
        internal Task? ReadCancellation;
    }

    private readonly IApiCreditPageReader? reader;
    private readonly IApiCreditStore? store;
    private readonly Func<DateTimeOffset> utcNow;
    private readonly TimeZoneInfo timeZone;
    private readonly int? autoRefreshMinute;
    private readonly Func<SemaphoreSlim, TimeSpan, CancellationToken, Task<bool>> waitForWake;
    private readonly object sync = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<ApiCreditProvider, ProviderRun> runs;
    private string? googleBillingAccountId;
    private string? lastReadGoogleAccountId;
    private Task? runner;
    private Task? lifetimeCancellation;
    private int activeHolders;
    private bool disposed;
    private bool handlesDisposed;

    public event Action? Changed;
    internal event Action<ApiCreditProvider, ApiCreditRefreshKind>? ReadCompleted;

    public ApiCreditMonitor(
        IApiCreditPageReader? reader,
        UsageStore? store = null,
        ApiCreditSettings? initialSettings = null,
        Func<DateTimeOffset>? utcNow = null,
        TimeZoneInfo? timeZone = null,
        int? autoRefreshMinute = null)
        : this(reader, store is null ? null : new UsageStoreApiCreditAdapter(store), initialSettings, utcNow, timeZone, autoRefreshMinute)
    { }

    internal ApiCreditMonitor(
        IApiCreditPageReader? reader,
        IApiCreditStore? creditStore,
        ApiCreditSettings? initialSettings = null,
        Func<DateTimeOffset>? utcNow = null,
        TimeZoneInfo? timeZone = null,
        int? autoRefreshMinute = null,
        Func<SemaphoreSlim, TimeSpan, CancellationToken, Task<bool>>? waitForWake = null)
    {
        if (autoRefreshMinute is < 0 or > 59)
            throw new ArgumentOutOfRangeException(nameof(autoRefreshMinute));
        this.reader = reader;
        store = creditStore;
        this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        this.timeZone = timeZone ?? TimeZoneInfo.Local;
        this.autoRefreshMinute = autoRefreshMinute;
        this.waitForWake = waitForWake ?? ((wake, delay, token) => wake.WaitAsync(delay, token));

        string? initialGoogleId = initialSettings?.GoogleBillingAccountId;
        googleBillingAccountId = ApiCreditPages.IsValidGoogleBillingAccountId(initialGoogleId)
            ? initialGoogleId : null;

        runs = ApiCreditProviders.All.ToDictionary(
            provider => provider,
            provider => new ProviderRun(provider, InitialMode(provider, reader, initialSettings, googleBillingAccountId)));
    }

    internal static string KstDateKey(DateTimeOffset utc) =>
        AgentSchedule.ToKst(utc).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static DateTimeOffset NextScheduledRefreshUtc(DateTimeOffset nowUtc, int minuteOfHour)
    {
        if (minuteOfHour is < 0 or > 59)
            throw new ArgumentOutOfRangeException(nameof(minuteOfHour));
        DateTimeOffset kst = AgentSchedule.ToKst(nowUtc.ToUniversalTime());
        DateTimeOffset candidate = new(kst.Year, kst.Month, kst.Day, kst.Hour, minuteOfHour, 0, kst.Offset);
        if (candidate <= kst)
            candidate = candidate.AddHours(1);
        return candidate.ToUniversalTime();
    }

    internal static ApiCreditRefreshAvailability EvaluateRefreshAvailability(ApiCreditState state, DateTimeOffset nowUtc)
    {
        string todayKst = KstDateKey(nowUtc);
        int used = DailyCountApplies(state.DailyCountDateKst, todayKst) ? state.DailyCountUsed : 0;

        if (state.Mode != ApiCreditSourceMode.Active)
            return new(false, ApiCreditRefreshBlockReason.Inactive, 0, used, DailyRefreshLimit);
        if (state.IsRefreshing)
            return new(false, ApiCreditRefreshBlockReason.Busy, 0, used, DailyRefreshLimit);
        if (used >= DailyRefreshLimit)
            return new(false, ApiCreditRefreshBlockReason.DailyLimitReached, 0, used, DailyRefreshLimit);
        if (state.CooldownUntilUtc is { } cooldownUntil && cooldownUntil > nowUtc)
        {
            int remainingSeconds = Math.Max(1, (int)Math.Ceiling((cooldownUntil - nowUtc).TotalSeconds));
            return new(false, ApiCreditRefreshBlockReason.Cooldown, remainingSeconds, used, DailyRefreshLimit);
        }
        return new(true, ApiCreditRefreshBlockReason.None, 0, used, DailyRefreshLimit);
    }

    private static ApiCreditSourceMode InitialMode(
        ApiCreditProvider provider,
        IApiCreditPageReader? reader,
        ApiCreditSettings? settings,
        string? validatedGoogleId)
    {
        if (reader is null) return ApiCreditSourceMode.Unavailable;
        var providerSettings = provider switch
        {
            ApiCreditProvider.Claude => settings?.Claude,
            ApiCreditProvider.OpenAI => settings?.OpenAI,
            ApiCreditProvider.GoogleAi => settings?.GoogleAi,
            _ => null
        };
        if (providerSettings is not { Enabled: true, LogoutPending: false })
            return ApiCreditSourceMode.Off;
        if (provider == ApiCreditProvider.GoogleAi && validatedGoogleId is null)
            return ApiCreditSourceMode.Off;
        return ApiCreditSourceMode.Active;
    }

    internal bool HasGoogleBillingAccountId
    {
        get { lock (sync) return googleBillingAccountId is not null; }
    }

    public IReadOnlyList<ApiCreditState> Snapshot()
    {
        lock (sync)
        {
            var now = utcNow().ToUniversalTime();
            string todayKst = KstDateKey(now);
            return ApiCreditProviders.All.Select(provider =>
            {
                var entry = runs[provider];
                var state = entry.State;
                bool countApplies = DailyCountApplies(entry.DailyCountDateKst, todayKst);
                int usedToday = countApplies ? entry.DailyCountUsed : 0;
                DateTimeOffset? activeCooldown = entry.CooldownUntilUtc is { } cd && cd > now ? cd : null;
                bool stale = state.Reading is not null && (
                    state.IsPrevious ||
                    state.LastSuccessfulCheckUtc is not { } success ||
                    now - success >= StaleThreshold ||
                    now < success.AddMinutes(-5));
                string cacheError = EffectiveCacheError(state.CacheError, entry.DailyCountError, countApplies);

                return state with
                {
                    IsPrevious = stale,
                    CacheError = cacheError,
                    CooldownUntilUtc = activeCooldown,
                    DailyCountDateKst = todayKst,
                    DailyCountUsed = usedToday
                };
            }).ToArray();
        }
    }

    public ApiCreditRefreshAvailability GetRefreshAvailability(ApiCreditProvider provider)
    {
        var now = utcNow().ToUniversalTime();
        var state = Snapshot().Single(item => item.Provider == provider);
        return EvaluateRefreshAvailability(state, now);
    }

    internal IReadOnlyList<ApiCreditProvider> StartedProviders { get; private set; } = [];

    public void Start(ApiCreditProvider? only = null)
    {
        lock (sync)
        {
            if (disposed || reader is null || runner is not null) return;
            StartedProviders = only is { } provider ? [provider] : ApiCreditProviders.All;
            var tasks = new List<Task>(StartedProviders.Count);
            foreach (var id in StartedProviders)
            {
                var entry = runs[id];
                activeHolders++;
                tasks.Add(Task.Run(() => RunAsync(entry)));
            }
            runner = Task.WhenAll(tasks);
        }
    }

    // Manual-only per-provider refresh. Never polls all providers at once.
    public ApiCreditRefreshBlockReason RequestProviderRefresh(ApiCreditProvider provider)
    {
        lock (sync)
        {
            if (disposed || lifetime.IsCancellationRequested)
                return ApiCreditRefreshBlockReason.Inactive;

            var entry = runs[provider];
            var now = utcNow().ToUniversalTime();
            var effectiveState = entry.State with
            {
                CooldownUntilUtc = entry.CooldownUntilUtc,
                DailyCountDateKst = entry.DailyCountDateKst,
                DailyCountUsed = entry.DailyCountUsed
            };

            var availability = EvaluateRefreshAvailability(effectiveState, now);
            if (!availability.CanRefresh) return availability.Reason;

            entry.PendingKind = ApiCreditRefreshKind.Manual;
            SignalLocked(entry);
            return ApiCreditRefreshBlockReason.None;
        }
    }

    internal void SetProviderActive(
        ApiCreditProvider provider,
        string? billingAccountId = null,
        bool triggerInitialRead = true)
    {
        lock (sync)
        {
            var entry = runs[provider];
            if (entry.State.Mode == ApiCreditSourceMode.Unavailable)
                throw new InvalidOperationException("API credit reader is unavailable.");
            if (provider == ApiCreditProvider.GoogleAi)
            {
                string? candidate = billingAccountId ?? googleBillingAccountId;
                if (!ApiCreditPages.IsValidGoogleBillingAccountId(candidate))
                    throw new ArgumentException("A valid Google billing account ID is required.", nameof(billingAccountId));
                googleBillingAccountId = candidate;
            }
            if (disposed || lifetime.IsCancellationRequested) return;

            bool recoveringFromLoginRequired = entry.State.Failure?.Kind == ApiCreditFailureKind.LoginRequired;
            entry.Generation++;
            if (recoveringFromLoginRequired)
            {
                entry.CooldownUntilUtc = null;
                entry.CooldownResetGeneration = entry.Generation;
            }
            entry.State = new(
                provider,
                Mode: ApiCreditSourceMode.Active,
                CooldownUntilUtc: entry.CooldownUntilUtc,
                DailyCountDateKst: entry.DailyCountDateKst,
                DailyCountUsed: entry.DailyCountUsed);
            entry.PendingKind = triggerInitialRead ? ApiCreditRefreshKind.LoginInitial : null;
            entry.ReadCancellation ??= entry.ActiveRead?.CancelAsync();
            SignalLocked(entry);
        }
        RaiseChanged();
    }

    internal void SetProviderOff(ApiCreditProvider provider, bool clearGoogleBillingAccountId = false)
    {
        lock (sync)
        {
            var entry = runs[provider];
            if (entry.State.Mode == ApiCreditSourceMode.Unavailable) return;
            if (provider == ApiCreditProvider.GoogleAi && clearGoogleBillingAccountId)
                googleBillingAccountId = null;
            if (disposed || lifetime.IsCancellationRequested) return;

            // Preserve daily lookup count and cooldown across Off/Logout.
            entry.Generation++;
            entry.State = new(
                provider,
                Mode: ApiCreditSourceMode.Off,
                CooldownUntilUtc: entry.CooldownUntilUtc,
                DailyCountDateKst: entry.DailyCountDateKst,
                DailyCountUsed: entry.DailyCountUsed);
            entry.PendingKind = null;
            entry.ReadCancellation ??= entry.ActiveRead?.CancelAsync();
            SignalLocked(entry);
        }
        RaiseChanged();
    }

    internal Task ClearCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        lock (sync)
        {
            var entry = runs[provider];
            if (entry.State.Mode == ApiCreditSourceMode.Active)
                throw new InvalidOperationException("Disable the API credit source before clearing its cache.");
            if (provider == ApiCreditProvider.GoogleAi)
                googleBillingAccountId = null;
        }
        // Only the cached reading is deleted; the KST daily counter stays persisted.
        return store is null ? Task.CompletedTask : DeleteCachedReadingAsync(provider, cancellationToken);
    }

    internal async Task WaitReadAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        if (!TryEnterHolder()) return;
        try
        {
            var entry = runs[provider];
            await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            entry.Gate.Release();
        }
        finally { ExitHolder(); }
    }

    private void SignalLocked(ProviderRun entry)
    {
        if (!handlesDisposed && entry.Wake.CurrentCount == 0)
            entry.Wake.Release();
    }

    private bool TryEnterHolder()
    {
        lock (sync)
        {
            if (disposed || handlesDisposed) return false;
            activeHolders++;
            return true;
        }
    }

    private void ExitHolder()
    {
        bool shouldDisposeHandles = false;
        lock (sync)
        {
            activeHolders--;
            if (disposed && activeHolders == 0 && !handlesDisposed)
            {
                handlesDisposed = true;
                shouldDisposeHandles = true;
            }
        }
        if (shouldDisposeHandles) DisposeHandles();
    }

    private void DisposeHandles()
    {
        lifetime.Dispose();
        foreach (var entry in runs.Values)
        {
            entry.Wake.Dispose();
            entry.Gate.Dispose();
        }
    }

    internal async Task RestoreCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        var entry = runs[provider];
        if (store is null) return;

        await EnsureDailyCountLoadedAsync(entry, cancellationToken).ConfigureAwait(false);

        lock (sync)
            if (entry.Generation != 0 || entry.State.Mode != ApiCreditSourceMode.Active) return;

        ApiCreditCache? cache = null;
        string error = "";
        bool pendingDelete = false;
        try
        {
            pendingDelete = DeletePendingMarker.Exists(PendingDeletePath(provider));
            if (pendingDelete)
                error = await DeleteCacheOnLoginRequiredAsync(provider).ConfigureAwait(false);
            else
                cache = await store.ReadCacheAsync(provider, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { error = "저장된 API 크레딧 정보 확인 실패"; }

        bool updated = false;
        lock (sync)
        {
            var state = entry.State;
            if (entry.Generation != 0 || state.Mode != ApiCreditSourceMode.Active ||
                state.IsRefreshing || state.CheckedAtUtc is not null)
                return;
            if (pendingDelete)
            {
                entry.State = state with
                {
                    Failure = new(ApiCreditFailureKind.LoginRequired, "cache.loginRequired"),
                    CacheError = error.Length > 0 ? error : state.CacheError
                };
                updated = true;
            }
            else if (cache is not null)
            {
                entry.State = state with
                {
                    Reading = cache.Reading,
                    LastSuccessfulCheckUtc = cache.SuccessfulAtUtc,
                    IsPrevious = true,
                    CacheError = error.Length > 0 ? error : state.CacheError
                };
                updated = true;
            }
            else if (error.Length > 0)
            {
                entry.State = state with { CacheError = error };
                updated = true;
            }
        }
        if (updated) RaiseChanged();
    }

    private async Task<DailyCountLoadStatus> EnsureDailyCountLoadedAsync(ProviderRun entry, CancellationToken cancellationToken)
    {
        if (store is null) return DailyCountLoadStatus.Loaded;
        lock (sync)
            if (entry.DailyCountLoaded) return DailyCountLoadStatus.Loaded;

        ApiCreditDailyCount? stored;
        try
        {
            stored = await store.ReadDailyCountAsync(entry.Provider, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
        {
            ApiCreditDailyCount cap;
            lock (sync)
            {
                if (entry.DailyCountLoaded) return DailyCountLoadStatus.Loaded;
                entry.DailyCountLoaded = true;
                entry.State = ApplyDailyCountCorruptCap(entry.State, utcNow(), out cap);
                entry.DailyCountDateKst = cap.DateKst;
                entry.DailyCountUsed = cap.Count;
                entry.DailyCountError = DailyCountCorruptErrorText;
            }
            RaiseChanged();
            // Best effort: a restart must not extend today's cap to another KST day.
            await WriteDailyCountAsync(entry.Provider, cap).ConfigureAwait(false);
            return DailyCountLoadStatus.Corrupt;
        }
        catch
        {
            // Transient storage error: leave DailyCountLoaded = false so the next manual request retries reading,
            // and block the current lookup without incrementing or starting cooldown.
            bool updatedError = false;
            lock (sync)
            {
                if (entry.State.CacheError != DailyCountReadErrorText)
                {
                    entry.State = entry.State with { CacheError = DailyCountReadErrorText };
                    updatedError = true;
                }
            }
            if (updatedError) RaiseChanged();
            return DailyCountLoadStatus.TransientFailure;
        }

        bool updated = false;
        lock (sync)
        {
            if (entry.DailyCountLoaded) return DailyCountLoadStatus.Loaded;
            entry.DailyCountLoaded = true;
            updated = MergeStoredDailyCount(stored, ref entry.DailyCountDateKst, ref entry.DailyCountUsed);
            bool clearedReadError = entry.State.CacheError == DailyCountReadErrorText;
            if (updated || clearedReadError)
            {
                entry.State = entry.State with
                {
                    DailyCountDateKst = entry.DailyCountDateKst,
                    DailyCountUsed = entry.DailyCountUsed,
                    CacheError = clearedReadError ? "" : entry.State.CacheError
                };
                updated = true;
            }
        }
        if (updated) RaiseChanged();
        return DailyCountLoadStatus.Loaded;
    }

    private async Task RunAsync(ProviderRun entry)
    {
        try
        {
            await RestoreCacheAsync(entry.Provider, lifetime.Token).ConfigureAwait(false);
            while (!lifetime.IsCancellationRequested)
            {
                await RefreshProviderIfRequestedAsync(entry.Provider, lifetime.Token).ConfigureAwait(false);
                bool hasPending;
                bool canAutoSchedule;
                lock (sync)
                {
                    hasPending = entry.State.Mode == ApiCreditSourceMode.Active && entry.PendingKind is not null;
                    canAutoSchedule = autoRefreshMinute.HasValue &&
                        entry.State.Mode == ApiCreditSourceMode.Active &&
                        entry.State.Failure?.Kind != ApiCreditFailureKind.LoginRequired;
                }
                if (hasPending) continue;
                if (!canAutoSchedule)
                {
                    await entry.Wake.WaitAsync(lifetime.Token).ConfigureAwait(false);
                    continue;
                }

                DateTimeOffset now = utcNow().ToUniversalTime();
                DateTimeOffset nextUtc = NextScheduledRefreshUtc(now, autoRefreshMinute!.Value);
                TimeSpan delay = nextUtc - now;
                if (delay < TimeSpan.FromMilliseconds(1)) delay = TimeSpan.FromMilliseconds(1);
                bool signaled = await waitForWake(entry.Wake, delay, lifetime.Token).ConfigureAwait(false);
                if (!signaled)
                {
                    lock (sync)
                    {
                        if (entry.State.Mode == ApiCreditSourceMode.Active &&
                            entry.State.Failure?.Kind != ApiCreditFailureKind.LoginRequired &&
                            entry.PendingKind is null)
                        {
                            entry.PendingKind = ApiCreditRefreshKind.Auto;
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally { ExitHolder(); }
    }

    internal async Task RefreshProviderIfRequestedAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        if (reader is null || !TryEnterHolder()) return;
        bool gateAcquired = false;
        var entry = runs[provider];
        try
        {
            lock (sync)
                if (entry.State.Mode != ApiCreditSourceMode.Active || entry.PendingKind is null) return;

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            if (!await entry.Gate.WaitAsync(0, linked.Token).ConfigureAwait(false)) return;
            gateAcquired = true;

            bool started = false;
            bool readCompleted = false;
            ApiCreditRefreshKind kind = ApiCreditRefreshKind.Manual;
            long generation = 0;
            string? url = null;
            string? googleId = null;
            ApiCreditDailyCount? countToPersist = null;

            try
            {
                var loadStatus = await EnsureDailyCountLoadedAsync(entry, linked.Token).ConfigureAwait(false);
                if (loadStatus != DailyCountLoadStatus.Loaded)
                {
                    // Clear PendingKind so RunAsync sleeps until the next explicit or scheduled request
                    // instead of spinning, and skip cooldown/counter increment.
                    lock (sync) entry.PendingKind = null;
                    return;
                }

                lock (sync)
                {
                    if (disposed || entry.State.Mode != ApiCreditSourceMode.Active || entry.PendingKind is null)
                        return;

                    var startNow = utcNow().ToUniversalTime();
                    string todayKst = KstDateKey(startNow);
                    bool countApplies = DailyCountApplies(entry.DailyCountDateKst, todayKst);
                    int usedToday = countApplies ? entry.DailyCountUsed : 0;

                    // The cooldown of another Google billing account must not drop the first read of the new one.
                    // Signing in to the same account again keeps the cooldown, and the daily limit always applies.
                    bool accountChanged = provider == ApiCreditProvider.GoogleAi &&
                        googleBillingAccountId != lastReadGoogleAccountId;
                    var effectiveState = entry.State with
                    {
                        CooldownUntilUtc = accountChanged ? null : entry.CooldownUntilUtc,
                        DailyCountDateKst = todayKst,
                        DailyCountUsed = usedToday
                    };
                    if (!EvaluateRefreshAvailability(effectiveState, startNow).CanRefresh)
                    {
                        entry.PendingKind = null;
                        return;
                    }

                    if (provider == ApiCreditProvider.GoogleAi)
                    {
                        if (!ApiCreditPages.IsValidGoogleBillingAccountId(googleBillingAccountId))
                        {
                            entry.PendingKind = null;
                            return;
                        }
                        googleId = googleBillingAccountId;
                        url = ApiCreditPages.GoogleBillingUrl(googleId!);
                        lastReadGoogleAccountId = googleId;
                    }
                    else
                    {
                        url = provider == ApiCreditProvider.Claude
                            ? ApiCreditPages.ClaudeUrl
                            : ApiCreditPages.OpenAiUrl;
                    }

                    // Increment daily count at lookup start so failures and cancellations still count.
                    usedToday++;
                    if (!countApplies)
                    {
                        // Errors about yesterday's count must not come back once the date matches again.
                        entry.DailyCountError = "";
                        entry.DailyCountDateKst = todayKst;
                    }
                    entry.DailyCountUsed = usedToday;
                    countToPersist = new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, entry.DailyCountDateKst!, usedToday);

                    generation = entry.Generation;
                    kind = entry.PendingKind.Value;
                    entry.ActiveRead = linked;
                    entry.PendingKind = null;
                    entry.State = entry.State with
                    {
                        IsRefreshing = true,
                        DailyCountDateKst = todayKst,
                        DailyCountUsed = usedToday
                    };
                    started = true;
                }
                RaiseChanged();

                if (store is not null && countToPersist is not null)
                {
                    string countError = await WriteDailyCountAsync(provider, countToPersist).ConfigureAwait(false);
                    lock (sync)
                    {
                        entry.DailyCountError = countError;
                        if (generation == entry.Generation && countError.Length == 0 &&
                            entry.State.CacheError == DailyCountReadErrorText)
                            entry.State = entry.State with { CacheError = "" };
                    }
                }

                linked.Token.ThrowIfCancellationRequested();

                ApiCreditPageLoad load;
                try
                {
                    load = await reader.LoadAsync(provider, url!, ApiCreditPages.ReadScript, linked.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested) { throw; }
                catch
                {
                    load = ApiCreditPageLoad.LoadFailed;
                }

                linked.Token.ThrowIfCancellationRequested();
                var now = utcNow().ToUniversalTime();
                var parsed = ApiCreditPages.Parse(provider, load, now, timeZone, googleId);

                Task<string>? storeTask = null;
                bool invalidateCache = false;
                lock (sync)
                {
                    if (generation != entry.Generation) return;
                    linked.Token.ThrowIfCancellationRequested();

                    var old = entry.State;
                    if (parsed.Reading is { } reading)
                    {
                        entry.State = old with
                        {
                            Reading = reading,
                            CheckedAtUtc = now,
                            LastSuccessfulCheckUtc = now,
                            IsPrevious = false,
                            Failure = null
                        };
                        if (store is not null)
                            storeTask = WriteCacheAsync(reading, now, linked.Token);
                    }
                    else
                    {
                        var failure = parsed.Failure ?? new ApiCreditFailure(ApiCreditFailureKind.Unreachable, "unknown.load");
                        bool loginRequired = failure.Kind == ApiCreditFailureKind.LoginRequired;
                        entry.State = old with
                        {
                            Reading = loginRequired ? null : old.Reading,
                            CheckedAtUtc = now,
                            LastSuccessfulCheckUtc = loginRequired ? null : old.LastSuccessfulCheckUtc,
                            IsPrevious = !loginRequired && old.Reading is not null,
                            // A failed retry cannot confirm that the user has signed in again.
                            Failure = old.Failure?.Kind == ApiCreditFailureKind.LoginRequired ? old.Failure : failure
                        };
                        invalidateCache = loginRequired && store is not null;
                    }
                    readCompleted = true;
                }

                if (invalidateCache)
                    storeTask = DeleteCacheOnLoginRequiredAsync(provider);
                if (storeTask is not null)
                {
                    string cacheError = await storeTask.ConfigureAwait(false);
                    lock (sync)
                        if (generation == entry.Generation) entry.State = entry.State with { CacheError = cacheError };
                }
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
            finally
            {
                Task? readCancellation = null;
                if (started)
                {
                    var finishedAt = utcNow().ToUniversalTime();
                    var cooldownUntil = finishedAt + ManualRefreshCooldown;
                    lock (sync)
                    {
                        if (ReferenceEquals(entry.ActiveRead, linked))
                        {
                            entry.ActiveRead = null;
                            readCancellation = entry.ReadCancellation;
                            entry.ReadCancellation = null;
                        }
                        // A cancelled retry must not undo a newer login recovery's cooldown reset.
                        if (generation >= entry.CooldownResetGeneration) entry.CooldownUntilUtc = cooldownUntil;
                        if (generation == entry.Generation)
                            entry.State = entry.State with { IsRefreshing = false, CooldownUntilUtc = cooldownUntil };
                    }
                }
                if (readCancellation is not null)
                {
                    try { await readCancellation.ConfigureAwait(false); }
                    catch { }
                }
                if (gateAcquired)
                {
                    entry.Gate.Release();
                    gateAcquired = false;
                }
                if (started) RaiseChanged();
                if (readCompleted) RaiseReadCompleted(provider, kind);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (gateAcquired) entry.Gate.Release();
            ExitHolder();
        }
    }

    private async Task<string> WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount dailyCount)
    {
        try
        {
            await store!.WriteDailyCountAsync(provider, dailyCount, CancellationToken.None).ConfigureAwait(false);
            return "";
        }
        catch { return ApiCreditRemotePolicy.DailyCountWriteErrorText; }
    }

    private async Task<string> WriteCacheAsync(ApiCreditReading reading, DateTimeOffset successfulAtUtc, CancellationToken token)
    {
        try
        {
            await store!.WriteCacheAsync(
                new ApiCreditCache(UsageStore.ApiCreditCacheVersion, successfulAtUtc, reading), token).ConfigureAwait(false);
            runs[reading.Provider].InvalidationUnsaved = false;
            DeletePendingMarker.Clear(PendingDeletePath(reading.Provider));
            return "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return "저장된 API 크레딧 정보 저장 실패"; }
    }

    // An SQLite write lock must not prevent invalidation. The empty marker contains no account data.
    private string PendingDeletePath(ApiCreditProvider provider) =>
        $"{store!.DatabasePath}.api-credit-{provider}.delete-pending";

    private async Task DeleteCachedReadingAsync(ApiCreditProvider provider, CancellationToken token)
    {
        await store!.DeleteCacheAsync(provider, token).ConfigureAwait(false);
        runs[provider].InvalidationUnsaved = false;
        DeletePendingMarker.Clear(PendingDeletePath(provider));
    }

    private async Task<string> DeleteCacheOnLoginRequiredAsync(ApiCreditProvider provider)
    {
        // Invalidate before waiting for SQLite. A successful delete alone does not prove a new login.
        bool marked = DeletePendingMarker.TryCreate(PendingDeletePath(provider));
        try
        {
            await store!.DeleteCacheAsync(provider, CancellationToken.None).ConfigureAwait(false);
            runs[provider].InvalidationUnsaved = false;
            return "";
        }
        catch
        {
            runs[provider].InvalidationUnsaved = !marked;
            return "저장된 API 크레딧 정보 삭제 실패";
        }
    }

    // Last chance before the old balance could be restored at the next start. SQLite is not tried again.
    private void SaveMissedInvalidations()
    {
        foreach (var entry in runs.Values)
            if (entry.InvalidationUnsaved && DeletePendingMarker.TryCreate(PendingDeletePath(entry.Provider)))
                entry.InvalidationUnsaved = false;
    }

    private void RaiseChanged()
    {
        var handlers = Changed;
        if (handlers is null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch { }
        }
    }

    private void RaiseReadCompleted(ApiCreditProvider provider, ApiCreditRefreshKind kind)
    {
        var handlers = ReadCompleted;
        if (handlers is null) return;
        foreach (Action<ApiCreditProvider, ApiCreditRefreshKind> handler in handlers.GetInvocationList())
        {
            try { handler(provider, kind); }
            catch { }
        }
    }

    public async Task StopAsync()
    {
        Task? run;
        Task? cancel;
        bool entered = false;
        lock (sync)
        {
            if (handlesDisposed) return;
            activeHolders++;
            entered = true;
            lifetimeCancellation ??= lifetime.CancelAsync();
            cancel = lifetimeCancellation;
            run = runner;
        }
        try
        {
            try { await cancel.ConfigureAwait(false); }
            catch { }
            if (run is not null)
            {
                try { await run.ConfigureAwait(false); }
                catch { }
            }
            SaveMissedInvalidations();
        }
        finally
        {
            if (entered) ExitHolder();
        }
    }

    public void Dispose()
    {
        bool shouldCancel = false;
        bool entered = false;
        bool shouldDisposeHandles = false;
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            if (!handlesDisposed)
            {
                if (lifetimeCancellation is null)
                {
                    activeHolders++;
                    entered = true;
                    shouldCancel = true;
                }
                else if (activeHolders == 0)
                {
                    handlesDisposed = true;
                    shouldDisposeHandles = true;
                }
            }
        }
        if (shouldCancel)
        {
            try { lifetime.Cancel(); }
            catch (ObjectDisposedException) { }
            finally
            {
                if (entered) ExitHolder();
            }
            return;
        }
        if (shouldDisposeHandles) DisposeHandles();
    }
}
