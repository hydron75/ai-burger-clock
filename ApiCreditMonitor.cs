namespace AiBurgerClock;

internal sealed record ApiCreditState(
    ApiCreditProvider Provider,
    ApiCreditSourceMode Mode = ApiCreditSourceMode.Off,
    ApiCreditReading? Reading = null,
    DateTimeOffset? CheckedAtUtc = null,
    DateTimeOffset? LastSuccessfulCheckUtc = null,
    DateTimeOffset? NextCheckUtc = null,
    bool IsRefreshing = false,
    bool IsPrevious = false,
    ApiCreditFailure? Failure = null,
    string CacheError = "")
{
    public override string ToString() => nameof(ApiCreditState);
}

internal sealed class ApiCreditMonitor : IDisposable
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(ApiCreditPages.PollMinutes);

    private sealed class ProviderRun(ApiCreditProvider provider, ApiCreditSourceMode mode)
    {
        internal readonly ApiCreditProvider Provider = provider;
        internal ApiCreditState State = new(provider, Mode: mode);
        internal readonly SemaphoreSlim Wake = new(0, 1);
        internal readonly SemaphoreSlim Gate = new(1, 1);
        internal long Generation;
        internal bool ManualRequested;
        internal CancellationTokenSource? ActiveRead;
        internal Task? ReadCancellation;
    }

    private readonly IApiCreditPageReader? reader;
    private readonly UsageStore? store;
    private readonly Func<DateTimeOffset> utcNow;
    private readonly TimeZoneInfo timeZone;
    private readonly object sync = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<ApiCreditProvider, ProviderRun> runs;
    private string? googleBillingAccountId;
    private Task? runner;
    private Task? lifetimeCancellation;
    private bool disposed;

    public event Action? Changed;

    public ApiCreditMonitor(
        IApiCreditPageReader? reader,
        UsageStore? store = null,
        ApiCreditSettings? initialSettings = null,
        Func<DateTimeOffset>? utcNow = null,
        TimeZoneInfo? timeZone = null)
    {
        this.reader = reader;
        this.store = store;
        this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        this.timeZone = timeZone ?? TimeZoneInfo.Local;

        string? initialGoogleId = initialSettings?.GoogleBillingAccountId;
        googleBillingAccountId = ApiCreditPages.IsValidGoogleBillingAccountId(initialGoogleId)
            ? initialGoogleId : null;

        runs = ApiCreditProviders.All.ToDictionary(
            provider => provider,
            provider => new ProviderRun(provider, InitialMode(provider, reader, initialSettings, googleBillingAccountId)));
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
            return ApiCreditProviders.All.Select(provider =>
            {
                var state = runs[provider].State;
                if (state.Reading is null) return state;
                bool stale = state.IsPrevious ||
                    (state.NextCheckUtc is { } next && now > next.AddMinutes(5)) ||
                    (state.LastSuccessfulCheckUtc is { } success && now < success.AddMinutes(-5));
                return stale == state.IsPrevious ? state : state with { IsPrevious = stale };
            }).ToArray();
        }
    }

    public void Start()
    {
        lock (sync)
        {
            if (disposed || reader is null) return;
            runner ??= Task.WhenAll(runs.Values.Select(entry => Task.Run(() => RunAsync(entry))));
        }
    }

    public void RequestRefresh()
    {
        lock (sync)
        {
            if (disposed || lifetime.IsCancellationRequested) return;
            foreach (var entry in runs.Values)
            {
                if (entry.State.Mode != ApiCreditSourceMode.Active || entry.State.IsRefreshing) continue;
                entry.ManualRequested = true;
                Signal(entry);
            }
        }
    }

    internal void RequestProviderRefresh(ApiCreditProvider provider)
    {
        lock (sync)
        {
            var entry = runs[provider];
            if (disposed || lifetime.IsCancellationRequested ||
                entry.State.Mode != ApiCreditSourceMode.Active || entry.State.IsRefreshing)
                return;
            entry.ManualRequested = true;
            Signal(entry);
        }
    }

    internal void SetProviderActive(ApiCreditProvider provider, string? billingAccountId = null)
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

            entry.Generation++;
            entry.State = new(provider, Mode: ApiCreditSourceMode.Active);
            entry.ManualRequested = true;
            entry.ReadCancellation ??= entry.ActiveRead?.CancelAsync();
            Signal(entry);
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

            entry.Generation++;
            entry.State = new(provider, Mode: ApiCreditSourceMode.Off);
            entry.ManualRequested = false;
            entry.ReadCancellation ??= entry.ActiveRead?.CancelAsync();
            Signal(entry);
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
        return store is null ? Task.CompletedTask : store.DeleteApiCreditCacheAsync(provider, cancellationToken);
    }

    internal async Task WaitReadAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        var entry = runs[provider];
        await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        entry.Gate.Release();
    }

    private static void Signal(ProviderRun entry)
    {
        if (entry.Wake.CurrentCount == 0) entry.Wake.Release();
    }

    private TimeSpan? Delay(ProviderRun entry)
    {
        var state = entry.State;
        if (state.Mode != ApiCreditSourceMode.Active) return null;
        if (entry.ManualRequested) return TimeSpan.Zero;
        if (state.NextCheckUtc is { } next) return next - utcNow().ToUniversalTime();
        return state.Failure?.Kind == ApiCreditFailureKind.LoginRequired ? null : TimeSpan.Zero;
    }

    internal async Task RestoreCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        var entry = runs[provider];
        if (store is null) return;
        lock (sync)
            if (entry.Generation != 0 || entry.State.Mode != ApiCreditSourceMode.Active) return;

        ApiCreditCache? cache = null;
        string error = "";
        try { cache = await store.ReadApiCreditCacheAsync(provider, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { error = "저장된 API 크레딧 정보 확인 실패"; }

        bool updated = false;
        lock (sync)
        {
            var state = entry.State;
            if (entry.Generation != 0 || state.Mode != ApiCreditSourceMode.Active ||
                state.IsRefreshing || state.CheckedAtUtc is not null)
                return;
            if (cache is not null)
            {
                entry.State = state with
                {
                    Reading = cache.Reading,
                    LastSuccessfulCheckUtc = cache.SuccessfulAtUtc,
                    IsPrevious = true,
                    CacheError = error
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

    private async Task RunAsync(ProviderRun entry)
    {
        try
        {
            await RestoreCacheAsync(entry.Provider, lifetime.Token).ConfigureAwait(false);
            while (!lifetime.IsCancellationRequested)
            {
                await RefreshProviderIfDueAsync(entry.Provider, lifetime.Token).ConfigureAwait(false);
                TimeSpan? delay;
                lock (sync) delay = Delay(entry);
                if (delay is { } due)
                    await entry.Wake.WaitAsync(due > TimeSpan.Zero ? due : TimeSpan.FromSeconds(1), lifetime.Token).ConfigureAwait(false);
                else
                    await entry.Wake.WaitAsync(lifetime.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    internal async Task RefreshProviderIfDueAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default)
    {
        if (reader is null) return;
        var entry = runs[provider];
        lock (sync)
            if (entry.State.Mode != ApiCreditSourceMode.Active) return;

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        if (!await entry.Gate.WaitAsync(0, linked.Token).ConfigureAwait(false)) return;

        bool started = false;
        long generation = 0;
        string? url;
        string? googleId = null;

        try
        {
            lock (sync)
            {
                if (disposed || entry.State.Mode != ApiCreditSourceMode.Active ||
                    Delay(entry) is not { } due || due > TimeSpan.Zero)
                    return;

                if (provider == ApiCreditProvider.GoogleAi)
                {
                    if (!ApiCreditPages.IsValidGoogleBillingAccountId(googleBillingAccountId))
                        return;
                    googleId = googleBillingAccountId;
                    url = ApiCreditPages.GoogleBillingUrl(googleId!);
                }
                else
                {
                    url = provider == ApiCreditProvider.Claude
                        ? ApiCreditPages.ClaudeUrl
                        : ApiCreditPages.OpenAiUrl;
                }

                generation = entry.Generation;
                entry.ActiveRead = linked;
                entry.ManualRequested = false;
                entry.State = entry.State with { IsRefreshing = true, NextCheckUtc = null };
                started = true;
            }
            RaiseChanged();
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

            Task<string>? cacheWrite = null;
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
                        NextCheckUtc = now + PollInterval,
                        IsPrevious = false,
                        Failure = null
                    };
                    if (store is not null)
                        cacheWrite = WriteCacheAsync(reading, now, linked.Token);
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
                        NextCheckUtc = loginRequired ? null : now + PollInterval,
                        IsPrevious = !loginRequired && old.Reading is not null,
                        Failure = failure
                    };
                }
            }

            if (cacheWrite is not null)
            {
                string cacheError = await cacheWrite.ConfigureAwait(false);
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
                lock (sync)
                {
                    if (ReferenceEquals(entry.ActiveRead, linked))
                    {
                        entry.ActiveRead = null;
                        readCancellation = entry.ReadCancellation;
                        entry.ReadCancellation = null;
                    }
                    if (generation == entry.Generation)
                        entry.State = entry.State with { IsRefreshing = false };
                }
            }
            if (readCancellation is not null)
            {
                try { await readCancellation.ConfigureAwait(false); }
                catch { }
            }
            entry.Gate.Release();
            if (started) RaiseChanged();
        }
    }

    private async Task<string> WriteCacheAsync(ApiCreditReading reading, DateTimeOffset successfulAtUtc, CancellationToken token)
    {
        try
        {
            await store!.WriteApiCreditCacheAsync(
                new ApiCreditCache(UsageStore.ApiCreditCacheVersion, successfulAtUtc, reading), token).ConfigureAwait(false);
            return "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return "저장된 API 크레딧 정보 저장 실패"; }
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

    public async Task StopAsync()
    {
        Task? run;
        Task? cancel;
        lock (sync)
        {
            if (disposed) return;
            lifetimeCancellation ??= lifetime.CancelAsync();
            cancel = lifetimeCancellation;
            run = runner;
        }
        try { await cancel.ConfigureAwait(false); }
        catch { }
        if (run is not null)
        {
            try { await run.ConfigureAwait(false); }
            catch { }
        }
    }

    public void Dispose()
    {
        Task? cancel;
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            lifetimeCancellation ??= lifetime.CancelAsync();
            cancel = lifetimeCancellation;
        }
        try { cancel.GetAwaiter().GetResult(); }
        catch { }
        lifetime.Dispose();
        foreach (var entry in runs.Values)
        {
            entry.Wake.Dispose();
            entry.Gate.Dispose();
        }
    }
}
