using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

internal static class ApiCreditMonitorTests
{
    private const string SyntheticGoogleId = "01AAAA-BBBBBB-CCCCCC";
    private static readonly TimeZoneInfo Kst = TimeZoneInfo.CreateCustomTimeZone(
        "KST-Synthetic", TimeSpan.FromHours(9), "KST", "KST");

    private const string ClaudeOkText = """
        결제
        크레딧 잔액
        US$12.00
        크레딧 구매
        결제 정보
        """;

    private const string OpenAiOkText = """
        Credit Grants
        USD
        US$10.00 / US$100.00
        Received	State	Balance	Expires
        Apr 01, 2035	Available	US$90.00 / US$100.00	May 01, 2035
        """;

    private const string GoogleOkText = """
        Billing
        Credits
        Credit name	Status	Remaining	Remaining value	Original value	Type	Credit ID	Scope	Start date	End date	Credit application type
        Synthetic Grant	Available	65%	$65.00	$100.00	One-time	SYNTH-001	All	Apr 1, 2035	Aug 15, 2035	List price
        """;

    private sealed class FakePageReader(Func<ApiCreditProvider, string, CancellationToken, Task<ApiCreditPageLoad>> handler)
        : IApiCreditPageReader
    {
        public int Calls;
        public async Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return await handler(provider, url, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class FaultyApiCreditStore(UsageStore inner) : IApiCreditStore
    {
        public string? DatabasePathOverride;
        public string DatabasePath => DatabasePathOverride ?? inner.DatabasePath;
        public bool FailCacheDelete;
        public bool FailCacheWrite;
        public Func<Task>? AfterCacheRead;
        public Action? BeforeDelete;
        public volatile bool FailDailyCountRead;
        public bool FailDailyCountWrite;
        public Action? BeforeDailyCountWrite;
        public int ReadDailyCountCalls;
        public int WriteDailyCountCalls;
        public Action<ApiCreditProvider>? OnReadDailyCountAttempt;

        public async Task<ApiCreditCache?> ReadCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken)
        {
            var cache = await inner.ReadApiCreditCacheAsync(provider, cancellationToken).ConfigureAwait(false);
            if (AfterCacheRead is { } afterRead) await afterRead().ConfigureAwait(false);
            return cache;
        }
        public Task WriteCacheAsync(ApiCreditCache cache, CancellationToken cancellationToken) => FailCacheWrite
            ? Task.FromException(new IOException("Simulated cache write failure."))
            : inner.WriteApiCreditCacheAsync(cache, cancellationToken);
        public Task DeleteCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken)
        {
            BeforeDelete?.Invoke();
            if (FailCacheDelete) throw new IOException("Simulated cache delete failure.");
            return inner.DeleteApiCreditCacheAsync(provider, cancellationToken);
        }

        public Task<ApiCreditDailyCount?> ReadDailyCountAsync(ApiCreditProvider provider, CancellationToken cancellationToken)
        {
            if (provider == ApiCreditProvider.Claude) Interlocked.Increment(ref ReadDailyCountCalls);
            OnReadDailyCountAttempt?.Invoke(provider);
            if (FailDailyCountRead) throw new IOException("Simulated transient storage error.");
            return inner.ReadApiCreditDailyCountAsync(provider, cancellationToken);
        }

        public Task WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount dailyCount, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref WriteDailyCountCalls);
            BeforeDailyCountWrite?.Invoke();
            if (FailDailyCountWrite) throw new IOException("Simulated daily count write failure.");
            return inner.WriteApiCreditDailyCountAsync(provider, dailyCount, cancellationToken);
        }
    }

    internal static async Task<int> RunAsync(string directory)
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("API credit monitor: " + label);
            count++;
        }

        // 2035-04-15 01:00 UTC = 2035-04-15 10:00 KST
        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        DateTimeOffset Clock() => now;

        // 1. Default modes: Off when reader exists, Unavailable when reader is null
        using (var unavailable = new ApiCreditMonitor(reader: null))
        {
            Check(unavailable.Snapshot().All(s => s.Mode == ApiCreditSourceMode.Unavailable),
                "null reader marks all providers Unavailable");
            Check(unavailable.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.Inactive,
                "Unavailable provider rejects manual refresh");
        }

        var noopReader = new FakePageReader((_, _, _) => Task.FromResult(ApiCreditPageLoad.LoadFailed));
        using (var defaultOff = new ApiCreditMonitor(noopReader, utcNow: Clock, timeZone: Kst))
        {
            Check(defaultOff.Snapshot().All(s => s.Mode == ApiCreditSourceMode.Off),
                "all providers default to Off");
            Check(defaultOff.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.Inactive,
                "Off provider rejects manual refresh");
            await defaultOff.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(noopReader.Calls == 0, "Off provider is never polled");
        }

        // 2. Manual-only guarantee: Enabled startup (without cache AND with cache) performs 0 automatic LoadAsync calls
        string noAutoDbPath = Path.Combine(directory, "api-credit-no-auto.db");
        var noAutoStore = new UsageStore(noAutoDbPath);
        await noAutoStore.InitializeAsync();

        var noAutoReader = new FakePageReader((_, _, _) =>
            Task.FromResult(new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, ClaudeOkText)));

        // 2a. Enabled startup WITHOUT cache: advance clock far forward -> 0 calls
        using (var enabledNoCache = new ApiCreditMonitor(
                   noAutoReader, noAutoStore,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            enabledNoCache.Start();
            Check(enabledNoCache.StartedProviders.SequenceEqual(ApiCreditProviders.All),
                "parameterless startup still runs every provider");
            await Task.Delay(50);
            now = now.AddHours(12);
            await enabledNoCache.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            await Task.Delay(50);
            Check(noAutoReader.Calls == 0, "Enabled startup without cache performs 0 automatic LoadAsync calls");
            await enabledNoCache.StopAsync();
        }

        // 2b. Enabled startup WITH cache: restores cache as IsPrevious = true, advances clock far forward -> 0 calls
        await noAutoStore.WriteApiCreditCacheAsync(new ApiCreditCache(
            UsageStore.ApiCreditCacheVersion,
            now,
            new ApiCreditReading(ApiCreditProvider.Claude, null, "USD", 12.00m,
                [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 12.00m, null, null)], null)));

        using (var enabledWithCache = new ApiCreditMonitor(
                   noAutoReader, noAutoStore,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            var restoredSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            enabledWithCache.Changed += () =>
            {
                if (enabledWithCache.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).Reading is not null)
                    restoredSignal.TrySetResult();
            };
            enabledWithCache.Start();
            await restoredSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
            now = now.AddHours(48);
            await Task.Delay(50);
            await enabledWithCache.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            var restoredState = enabledWithCache.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(noAutoReader.Calls == 0 && restoredState.Reading is { TotalAvailable: 12.00m } && restoredState.IsPrevious,
                "Enabled startup with cache restores IsPrevious reading and performs 0 automatic LoadAsync calls");
            await enabledWithCache.StopAsync();
        }

        // 3. No automatic follow-up after success, failure, or cancellation; per-provider isolation
        now = new DateTimeOffset(2035, 4, 16, 1, 0, 0, TimeSpan.Zero); // 2035-04-16 10:00 KST
        string lifecycleDbPath = Path.Combine(directory, "api-credit-lifecycle.db");
        var lifecycleStore = new UsageStore(lifecycleDbPath);
        await lifecycleStore.InitializeAsync();

        ApiCreditPageLoad nextClaude = new(ApiCreditPages.ClaudeUrl, ClaudeOkText);
        var claudeCalls = 0;
        var openAiCalls = 0;
        var multiReader = new FakePageReader((provider, _, _) =>
        {
            if (provider == ApiCreditProvider.Claude) { Interlocked.Increment(ref claudeCalls); return Task.FromResult(nextClaude); }
            Interlocked.Increment(ref openAiCalls);
            return Task.FromResult(new ApiCreditPageLoad(ApiCreditPages.OpenAiUrl, OpenAiOkText));
        });

        using (var monitor = new ApiCreditMonitor(
                   multiReader, lifecycleStore,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true), OpenAI: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            // Per-provider refresh only queries Claude, never OpenAI
            Check(monitor.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "manual Claude refresh accepted");
            await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(claudeCalls == 1 && openAiCalls == 0, "per-provider refresh does not query other Active providers");

            var s1 = monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(s1.Reading is { TotalAvailable: 12.00m, Currency: "USD" } &&
                  s1.LastSuccessfulCheckUtc == now && !s1.IsPrevious && s1.Failure is null &&
                  s1.DailyCountUsed == 1 && s1.CooldownUntilUtc == now.AddSeconds(60),
                "successful manual read sets reading, 60s cooldown, and daily count = 1");

            // Cooldown blocks immediate and +59s retries
            Check(monitor.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.Cooldown,
                "immediate retry blocked by 60s cooldown");
            now = now.AddSeconds(59);
            var avail59 = monitor.GetRefreshAvailability(ApiCreditProvider.Claude);
            Check(!avail59.CanRefresh && avail59.Reason == ApiCreditRefreshBlockReason.Cooldown && avail59.CooldownRemainingSeconds == 1,
                "cooldown reports 1 second remaining at +59s");

            // At +60s cooldown expires, but no automatic lookup happens unless explicitly requested
            now = now.AddSeconds(1);
            await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(claudeCalls == 1, "no automatic retry after success when time advances");

            // 24-hour staleness threshold on Snapshot()
            now = s1.LastSuccessfulCheckUtc!.Value.AddHours(23).AddMinutes(59);
            Check(!monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).IsPrevious,
                "reading at +23h59m is still current");
            now = s1.LastSuccessfulCheckUtc!.Value.AddHours(24);
            Check(monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).IsPrevious,
                "reading at +24h00m becomes IsPrevious");

            // Manual Unreachable failure preserves previous reading, sets IsPrevious, increments daily count, no auto-retry
            nextClaude = ApiCreditPageLoad.LoadFailed;
            Check(monitor.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "manual refresh allowed after cooldown");
            await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            var sFail = monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(claudeCalls == 2 && sFail.Reading is { TotalAvailable: 12.00m } && sFail.IsPrevious &&
                  sFail.Failure == new ApiCreditFailure(ApiCreditFailureKind.Unreachable, "claude.load") &&
                  sFail.DailyCountUsed == 1, // Next day (+24h), so count reset to 1 on new KST day!
                "Unreachable failure preserves reading, counts toward daily quota, and resets on new KST day");

            now = now.AddHours(6);
            await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(claudeCalls == 2, "no automatic retry after Unreachable failure");

            // Manual LoginRequired clears in-memory reading AND deletes persisted SQLite cache (preserving daily count)
            nextClaude = new(ApiCreditPages.ClaudeUrl, "Just a moment...\nVerify you are human");
            Check(monitor.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "manual refresh accepted before LoginRequired");
            await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            var sLogin = monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(sLogin.Reading is null && sLogin.LastSuccessfulCheckUtc is null && !sLogin.IsPrevious &&
                  sLogin.Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "claude.challenge") &&
                  sLogin.DailyCountUsed == 2 &&
                  await lifecycleStore.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is null &&
                  (await lifecycleStore.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude))?.Count == 2,
                "LoginRequired clears in-memory reading, deletes SQLite cache, and keeps daily count");

            now = now.AddHours(6);
            await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(claudeCalls == 3, "no automatic retry after LoginRequired");
        }

        // 4. Restart after LoginRequired must NOT resurrect deleted cached balance, while preserving daily count
        using (var restartedAfterLoginReq = new ApiCreditMonitor(
                   multiReader, lifecycleStore,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            await restartedAfterLoginReq.RestoreCacheAsync(ApiCreditProvider.Claude);
            var sRestart = restartedAfterLoginReq.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(sRestart.Reading is null && sRestart.LastSuccessfulCheckUtc is null && sRestart.DailyCountUsed == 2,
                "restart after LoginRequired keeps Reading null and preserves persisted daily count");
        }

        await CheckLoginRequiredAsync(directory, Check);
        await CheckLoginDuringRetryAsync(Check);
        await CheckLoginAfterLoginRequiredAsync(Check);
        await CheckCacheFailuresAsync(directory, Check);
        await CheckDailyCountWriteFailureAsync(directory, Check);
        await CheckProviderStartupAsync(directory, Check);
        await CheckCorruptCountAtMidnightAsync(directory, Check);
        await CheckMissedInvalidationAsync(directory, Check);
        await CheckAccountSwitchDuringRestoreAsync(directory, Check);
        await CheckAccountSwitchAtDailyLimitAsync(directory, Check);
        await CheckStoredDailyCountAsync(directory, Check);
        await CheckDailyCountRollbackAsync(directory, Check);

        // 5. Daily cap (20/day), start-time increment on cancellation, post-login 1st read included, logout does not reset, KST midnight resets
        now = new DateTimeOffset(2035, 4, 20, 14, 0, 0, TimeSpan.Zero); // 2035-04-20 23:00 KST (1h before KST midnight)
        string capDbPath = Path.Combine(directory, "api-credit-cap.db");
        var capStore = new UsageStore(capDbPath);
        await capStore.InitializeAsync();

        var cancelEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool hangNext = true;
        var capReader = new FakePageReader(async (_, _, token) =>
        {
            if (hangNext)
            {
                hangNext = false;
                cancelEntered.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(30), token);
            }
            return new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, ClaudeOkText);
        });

        using (var capMon = new ApiCreditMonitor(capReader, capStore, utcNow: Clock, timeZone: Kst))
        {
            // Post-login initial read starts and gets cancelled mid-flight -> still increments and persists count = 1!
            capMon.SetProviderActive(ApiCreditProvider.Claude, triggerInitialRead: true);
            using var cancelCts = new CancellationTokenSource();
            var cancelledTask = capMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude, cancelCts.Token);
            await cancelEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancelCts.Cancel();
            await cancelledTask;

            Check((await capStore.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude))?.Count == 1 &&
                  capMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).DailyCountUsed == 1,
                "cancelled lookup still increments and persists daily count at lookup start");

            // No automatic follow-up after cancellation
            now = now.AddSeconds(61);
            await capMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(capReader.Calls == 1, "no automatic retry after cancellation");

            // Logout does NOT reset daily count
            capMon.SetProviderOff(ApiCreditProvider.Claude);
            await capMon.ClearCacheAsync(ApiCreditProvider.Claude);
            Check((await capStore.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude))?.Count == 1,
                "logout and ClearCacheAsync do not reset daily count");

            // Re-activate (login initial read counts as #2) and advance to 20/20
            capMon.SetProviderActive(ApiCreditProvider.Claude, triggerInitialRead: true);
            await capMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(capMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).DailyCountUsed == 2,
                "post-login initial read is included in daily count and cooldown");

            for (int i = 3; i <= ApiCreditMonitor.DailyRefreshLimit; i++)
            {
                now = now.AddSeconds(61);
                Check(capMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                    $"lookup #{i} accepted before cap");
                await capMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            }

            now = now.AddSeconds(61);
            int callsAtCap = capReader.Calls;
            var capAvail = capMon.GetRefreshAvailability(ApiCreditProvider.Claude);
            Check(!capAvail.CanRefresh && capAvail.Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
                  capAvail.DailyCountUsed == ApiCreditMonitor.DailyRefreshLimit &&
                  capMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.DailyLimitReached &&
                  capReader.Calls == callsAtCap,
                "20th lookup enforces DailyLimitReached even after cooldown expires");

            // Even logout + re-login cannot bypass the 20/day limit
            capMon.SetProviderOff(ApiCreditProvider.Claude);
            capMon.SetProviderActive(ApiCreditProvider.Claude, triggerInitialRead: true);
            await capMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(capReader.Calls == callsAtCap, "logout and re-login cannot bypass daily limit");

            // Advance past KST midnight (2035-04-20 15:00:00Z = 2035-04-21 00:00:00 KST) -> resets to 0!
            now = new DateTimeOffset(2035, 4, 20, 15, 0, 0, TimeSpan.Zero);
            var afterMidnight = capMon.GetRefreshAvailability(ApiCreditProvider.Claude);
            Check(afterMidnight.CanRefresh && afterMidnight.DailyCountUsed == 0 &&
                  capMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "KST midnight resets daily counter and re-enables lookup");
            await capMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(capReader.Calls == callsAtCap + 1 &&
                  capMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).DailyCountUsed == 1,
                "first lookup on new KST day sets count = 1");
        }

        // 5b. The first read of a changed Google billing account runs despite an earlier read that is still running
        // or ended within 60s; signing in to the same account again keeps the cooldown
        const string OtherGoogleId = "0F0F0F-ABCDEF-654321";
        foreach (bool inFlight in new[] { true, false })
        {
            now = new DateTimeOffset(2035, 4, 21, 1, 0, 0, TimeSpan.Zero);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var urls = new List<string>();
            var switchReader = new FakePageReader(async (_, url, token) =>
            {
                lock (urls) urls.Add(url);
                if (urls.Count == 1)
                {
                    entered.TrySetResult();
                    if (inFlight) await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                return new ApiCreditPageLoad(url, GoogleOkText);
            });
            using var switchMon = new ApiCreditMonitor(switchReader, utcNow: Clock, timeZone: Kst);
            string label = inFlight ? "in-flight read" : "read ended within 60s";
            switchMon.SetProviderActive(ApiCreditProvider.GoogleAi, SyntheticGoogleId);
            var oldRead = switchMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.GoogleAi);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (!inFlight) await oldRead;

            // Same order as both hosts on a billing account change.
            switchMon.SetProviderOff(ApiCreditProvider.GoogleAi);
            await switchMon.WaitReadAsync(ApiCreditProvider.GoogleAi).WaitAsync(TimeSpan.FromSeconds(5));
            await oldRead;
            await switchMon.ClearCacheAsync(ApiCreditProvider.GoogleAi);
            switchMon.SetProviderActive(ApiCreditProvider.GoogleAi, OtherGoogleId);
            await switchMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.GoogleAi);
            var switched = switchMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.GoogleAi);
            Check(switchReader.Calls == 2 && urls[1] == ApiCreditPages.GoogleBillingUrl(OtherGoogleId) &&
                  switched.Reading?.TotalAvailable == 65.00m && switched.DailyCountUsed == 2,
                "first read of a changed billing account runs after an " + label);
            Check(switchMon.RequestProviderRefresh(ApiCreditProvider.GoogleAi) == ApiCreditRefreshBlockReason.Cooldown,
                "cooldown applies again after the first read, " + label);

            switchMon.SetProviderOff(ApiCreditProvider.GoogleAi);
            await switchMon.ClearCacheAsync(ApiCreditProvider.GoogleAi);
            switchMon.SetProviderActive(ApiCreditProvider.GoogleAi, OtherGoogleId);
            await switchMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.GoogleAi);
            Check(switchReader.Calls == 2, "signing in to the same billing account keeps the cooldown, " + label);
        }

        // 6. Manual refresh deduplication during in-flight read
        now = new DateTimeOffset(2035, 4, 22, 1, 0, 0, TimeSpan.Zero);
        var inFlightEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inFlightRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowReader = new FakePageReader(async (_, _, token) =>
        {
            inFlightEntered.TrySetResult();
            await inFlightRelease.Task.WaitAsync(token);
            return new ApiCreditPageLoad(ApiCreditPages.OpenAiUrl, OpenAiOkText);
        });
        using (var dedupMon = new ApiCreditMonitor(
                   slowReader,
                   initialSettings: new ApiCreditSettings(OpenAI: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            Check(dedupMon.RequestProviderRefresh(ApiCreditProvider.OpenAI) == ApiCreditRefreshBlockReason.None,
                "initial manual refresh queued");
            var first = dedupMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.OpenAI);
            await inFlightEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(dedupMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.OpenAI).IsRefreshing &&
                  dedupMon.RequestProviderRefresh(ApiCreditProvider.OpenAI) == ApiCreditRefreshBlockReason.Busy,
                "in-flight read reports Busy and rejects duplicate refresh");

            inFlightRelease.SetResult();
            await first;
            Check(slowReader.Calls == 1 && !dedupMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.OpenAI).IsRefreshing,
                "in-flight read finishes cleanly with single call");
        }

        // 7. Google AI billingAccountId guard + logout cleanup
        using (var badGoogle = new ApiCreditMonitor(noopReader,
                   initialSettings: new ApiCreditSettings(GoogleAi: new(Enabled: true), GoogleBillingAccountId: "invalid-id"),
                   utcNow: Clock, timeZone: Kst))
        {
            Check(badGoogle.Snapshot().Single(s => s.Provider == ApiCreditProvider.GoogleAi).Mode == ApiCreditSourceMode.Off &&
                  !badGoogle.HasGoogleBillingAccountId,
                "Google AI stays Off when initial billingAccountId is invalid");
            bool threw = false;
            try { badGoogle.SetProviderActive(ApiCreditProvider.GoogleAi, "bad"); }
            catch (ArgumentException) { threw = true; }
            Check(threw, "SetProviderActive rejects invalid Google billingAccountId");
        }

        string? seenGoogleUrl = null;
        var googleReader = new FakePageReader((_, url, _) =>
        {
            seenGoogleUrl = url;
            return Task.FromResult(new ApiCreditPageLoad(url, GoogleOkText));
        });
        using (var googleMon = new ApiCreditMonitor(googleReader, lifecycleStore, utcNow: Clock, timeZone: Kst))
        {
            googleMon.SetProviderActive(ApiCreditProvider.GoogleAi, SyntheticGoogleId, triggerInitialRead: true);
            await googleMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.GoogleAi);
            Check(seenGoogleUrl == ApiCreditPages.GoogleBillingUrl(SyntheticGoogleId) &&
                  googleMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.GoogleAi).Reading?.TotalAvailable == 65.00m,
                "Google AI reads configured billing URL after activation");

            bool clearWhileActiveThrew = false;
            try { await googleMon.ClearCacheAsync(ApiCreditProvider.GoogleAi); }
            catch (InvalidOperationException) { clearWhileActiveThrew = true; }
            Check(clearWhileActiveThrew, "ClearCacheAsync throws while provider is Active");

            googleMon.SetProviderOff(ApiCreditProvider.GoogleAi, clearGoogleBillingAccountId: true);
            await googleMon.ClearCacheAsync(ApiCreditProvider.GoogleAi);
            Check(!googleMon.HasGoogleBillingAccountId &&
                  await lifecycleStore.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is null,
                "logout clears Google billing ID and SQLite cache");
        }

        // 8. Clean StopAsync() before Dispose() AND safe direct Dispose() while a read is in-flight
        var stopEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopReader = new FakePageReader(async (_, _, token) =>
        {
            stopEntered.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return ApiCreditPageLoad.LoadFailed;
        });
        using (var stopMon = new ApiCreditMonitor(
                   stopReader,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            stopMon.Start();
            Check(stopMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "start background read for StopAsync test");
            await stopEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await stopMon.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(true, "StopAsync cancels in-flight read cleanly before Dispose");
        }

        var disposeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeUnwound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var directDisposeReader = new FakePageReader(async (_, _, token) =>
        {
            disposeEntered.TrySetResult();
            try { await Task.Delay(TimeSpan.FromSeconds(30), token); }
            finally { disposeUnwound.TrySetResult(); }
            return ApiCreditPageLoad.LoadFailed;
        });
        var directDisposeMon = new ApiCreditMonitor(
            directDisposeReader,
            initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
            utcNow: Clock, timeZone: Kst);
        directDisposeMon.RequestProviderRefresh(ApiCreditProvider.Claude);
        var inFlightTask = directDisposeMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
        await disposeEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        // Call Dispose() directly WITHOUT StopAsync() while Gate is held by inFlightTask.
        directDisposeMon.Dispose();
        await disposeUnwound.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await inFlightTask.WaitAsync(TimeSpan.FromSeconds(5));
        Check(true, "direct Dispose during in-flight read completes without ObjectDisposedException");

        // 8b. Concurrent StopAsync() + Dispose() during in-flight read never throws ObjectDisposedException or deadlocks
        var raceEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var raceReader = new FakePageReader(async (_, _, token) =>
        {
            raceEntered.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return ApiCreditPageLoad.LoadFailed;
        });
        var raceMon = new ApiCreditMonitor(
            raceReader,
            initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
            utcNow: Clock, timeZone: Kst);
        raceMon.Start();
        raceMon.RequestProviderRefresh(ApiCreditProvider.Claude);
        await raceEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var concurrentStop = raceMon.StopAsync();
        raceMon.Dispose();
        await concurrentStop.WaitAsync(TimeSpan.FromSeconds(5));
        Check(true, "concurrent StopAsync and Dispose complete cleanly without ObjectDisposedException");

        // 9. Transient daily-count read failure:
        //    - blocks lookup (LoadAsync 0, WriteDailyCount 0, no cooldown)
        //    - clears ManualRequested so RunAsync performs strictly 1 read attempt per manual request (no spin)
        //    - retries reading on next manual request and enforces persisted count (20 -> DailyLimitReached) upon recovery
        now = new DateTimeOffset(2035, 4, 25, 1, 0, 0, TimeSpan.Zero); // 2035-04-25 10:00 KST
        string transientDbPath = Path.Combine(directory, "api-credit-transient.db");
        var transientInner = new UsageStore(transientDbPath);
        await transientInner.InitializeAsync();
        await transientInner.WriteApiCreditDailyCountAsync(
            ApiCreditProvider.Claude,
            new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2035-04-25", ApiCreditMonitor.DailyRefreshLimit));

        var faultyStore = new FaultyApiCreditStore(transientInner) { FailDailyCountRead = true };
        var transientReader = new FakePageReader((_, _, _) =>
            Task.FromResult(new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, ClaudeOkText)));

        var startupAttempted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource? nextReadSignal = startupAttempted;
        faultyStore.OnReadDailyCountAttempt = p =>
        {
            if (p == ApiCreditProvider.Claude) Interlocked.Exchange(ref nextReadSignal, null)?.TrySetResult();
        };

        using (var transientMon = new ApiCreditMonitor(
                   transientReader, faultyStore,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            transientMon.Start();
            await startupAttempted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(60);

            int attemptsAfterStartup = Volatile.Read(ref faultyStore.ReadDailyCountCalls);
            var afterStartupState = transientMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(attemptsAfterStartup == 1 && transientReader.Calls == 0 &&
                  Volatile.Read(ref faultyStore.WriteDailyCountCalls) == 0 &&
                  afterStartupState.CacheError == ApiCreditMonitor.DailyCountReadErrorText &&
                  afterStartupState.CooldownUntilUtc is null,
                "transient startup read error records notice without LoadAsync, writes, or cooldown");

            // Manual request #1 while storage is still failing -> exactly 1 read attempt, no spin, no cooldown, 0 LoadAsync
            var req1Done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref nextReadSignal, req1Done);
            Check(transientMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "manual request allowed while recovering from transient read error (no cooldown)");
            await req1Done.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(80);

            int attemptsAfterReq1 = Volatile.Read(ref faultyStore.ReadDailyCountCalls);
            var afterReq1 = transientMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(attemptsAfterReq1 == attemptsAfterStartup + 1 && transientReader.Calls == 0 &&
                  Volatile.Read(ref faultyStore.WriteDailyCountCalls) == 0 &&
                  afterReq1.CooldownUntilUtc is null &&
                  afterReq1.CacheError == ApiCreditMonitor.DailyCountReadErrorText &&
                  transientMon.GetRefreshAvailability(ApiCreditProvider.Claude).CanRefresh,
                "persistent transient failure performs strictly 1 read attempt per request with no spin or cooldown");

            // Manual request #2 while still failing -> again strictly 1 read attempt
            var req2Done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref nextReadSignal, req2Done);
            Check(transientMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "second manual request allowed immediately without cooldown");
            await req2Done.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(80);
            Check(Volatile.Read(ref faultyStore.ReadDailyCountCalls) == attemptsAfterReq1 + 1 &&
                  transientReader.Calls == 0 && Volatile.Read(ref faultyStore.WriteDailyCountCalls) == 0,
                "second failed request still performs strictly 1 read attempt and 0 lookups");

            // Storage recovers -> next manual request loads persisted count = 20, clears error, and blocks via DailyLimitReached
            faultyStore.FailDailyCountRead = false;
            var recoverDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref nextReadSignal, recoverDone);
            Check(transientMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "manual request triggers retry read after storage recovery");
            await recoverDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await transientMon.WaitReadAsync(ApiCreditProvider.Claude);

            var recovered = transientMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            var recoveredAvail = transientMon.GetRefreshAvailability(ApiCreditProvider.Claude);
            Check(recovered.DailyCountUsed == ApiCreditMonitor.DailyRefreshLimit &&
                  recovered.CacheError.Length == 0 &&
                  !recoveredAvail.CanRefresh && recoveredAvail.Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
                  transientReader.Calls == 0 && Volatile.Read(ref faultyStore.WriteDailyCountCalls) == 0,
                "after storage recovery, persisted daily limit (20) is enforced with 0 LoadAsync and 0 writes");

            await transientMon.StopAsync();
        }

        // 9b. Transient failure recovery when persisted count < 20 (e.g. 5) resumes at 6
        await transientInner.WriteApiCreditDailyCountAsync(
            ApiCreditProvider.Claude,
            new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2035-04-25", 5));
        var partialFaultyStore = new FaultyApiCreditStore(transientInner) { FailDailyCountRead = true };
        var partialReader = new FakePageReader((_, _, _) =>
            Task.FromResult(new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, ClaudeOkText)));
        using (var partialMon = new ApiCreditMonitor(
                   partialReader, partialFaultyStore,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            partialMon.RequestProviderRefresh(ApiCreditProvider.Claude);
            await partialMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            Check(partialReader.Calls == 0 && partialFaultyStore.WriteDailyCountCalls == 0 &&
                  (await transientInner.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude))?.Count == 5,
                "transient failure blocks lookup without replacing the stored count");

            partialFaultyStore.FailDailyCountRead = false;
            Check(partialMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "retry allowed immediately after transient failure");
            await partialMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            var resumed = partialMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(partialReader.Calls == 1 && resumed.DailyCountUsed == 6 && resumed.CacheError.Length == 0 &&
                  (await transientInner.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude))?.Count == 6,
                "recovery with persisted count 5 increments cleanly to 6");
        }

        // 10. Corrupt persisted daily count blocks today (KST) and unlocks with a fresh counter on the next KST day
        now = new DateTimeOffset(2035, 4, 26, 14, 30, 0, TimeSpan.Zero); // 2035-04-26 23:30 KST
        string corruptDbPath = Path.Combine(directory, "api-credit-corrupt-count.db");
        var corruptInner = new UsageStore(corruptDbPath);
        await corruptInner.InitializeAsync();
        await WriteRawMetadataAsync(corruptDbPath, UsageStore.ApiCreditDailyCountKey(ApiCreditProvider.Claude), "{corrupt-json");

        var corruptSpyStore = new FaultyApiCreditStore(corruptInner);
        var corruptReader = new FakePageReader((_, _, _) =>
            Task.FromResult(new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, ClaudeOkText)));

        ApiCreditMonitor Restart() => new(corruptReader, corruptSpyStore,
            new ApiCreditSettings(Claude: new(Enabled: true)), Clock, Kst);
        using (var corruptMon = Restart())
        {
            bool canceled = false;
            try { await corruptMon.RestoreCacheAsync(ApiCreditProvider.Claude, new CancellationToken(canceled: true)); }
            catch (OperationCanceledException) { canceled = true; }
            Check(canceled && corruptSpyStore.WriteDailyCountCalls == 0,
                "a canceled count read propagates without repairing or capping the count");
            Check(corruptMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "initial manual request triggers corrupt daily-count load");
            await corruptMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);

            var todayState = corruptMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            var todayAvail = corruptMon.GetRefreshAvailability(ApiCreditProvider.Claude);
            Check(corruptReader.Calls == 0 && corruptSpyStore.WriteDailyCountCalls == 1 &&
                  await corruptInner.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude) ==
                      new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2035-04-26", ApiCreditMonitor.DailyRefreshLimit) &&
                  todayState.DailyCountUsed == ApiCreditMonitor.DailyRefreshLimit &&
                  todayState.CacheError == ApiCreditMonitor.DailyCountCorruptErrorText &&
                  todayState.CooldownUntilUtc is null &&
                  !todayAvail.CanRefresh && todayAvail.Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
                  corruptMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.DailyLimitReached,
                "corrupt count saves today's KST cap once without a lookup");
            await corruptMon.StopAsync();
        }

        using (var sameDay = Restart())
        {
            await sameDay.RestoreCacheAsync(ApiCreditProvider.Claude);
            Check(sameDay.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.DailyLimitReached &&
                  corruptReader.Calls == 0 && corruptSpyStore.WriteDailyCountCalls == 1,
                "a restart on the same KST day loads the saved cap without rewriting it");
            await sameDay.StopAsync();
        }

        now = new DateTimeOffset(2035, 4, 26, 15, 0, 0, TimeSpan.Zero); // Midnight KST
        using (var corruptMon = Restart())
        {
            await corruptMon.RestoreCacheAsync(ApiCreditProvider.Claude);
            var nextDayState = corruptMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            var nextDayAvail = corruptMon.GetRefreshAvailability(ApiCreditProvider.Claude);
            Check(nextDayState.DailyCountUsed == 0 && nextDayState.CacheError.Length == 0 &&
                  nextDayAvail.CanRefresh &&
                  corruptMon.RequestProviderRefresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
                "next KST day unblocks corrupt daily count with count 0");

            await corruptMon.RefreshProviderIfRequestedAsync(ApiCreditProvider.Claude);
            var healed = await corruptInner.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude);
            Check(corruptReader.Calls == 1 && healed == new ApiCreditDailyCount(1, "2035-04-27", 1) &&
                  corruptMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude).CacheError.Length == 0,
                "a restart on the next KST day allows the first lookup and saves count 1");
        }

        // 11. Hourly clock-aligned auto-refresh scheduling (Windows :11, Mac :32), ReadCompleted kind, and LoginRequired pause
        Check(ApiCreditMonitor.WindowsAutoRefreshMinute == 11 && ApiCreditMonitor.MacAutoRefreshMinute == 32 &&
              ApiCreditMonitor.DailyRefreshLimit == 30,
            "shared auto-refresh minute constants and daily limit");

        // 2035-04-27 13:05:00Z = 22:05:00 KST -> Windows :11 is +6m, Mac :32 is +27m
        var tBefore = new DateTimeOffset(2035, 4, 27, 13, 5, 0, TimeSpan.Zero);
        Check(ApiCreditMonitor.NextScheduledRefreshUtc(tBefore, ApiCreditMonitor.WindowsAutoRefreshMinute) ==
              new DateTimeOffset(2035, 4, 27, 13, 11, 0, TimeSpan.Zero),
            "NextScheduledRefreshUtc schedules Windows :11 in current hour");
        Check(ApiCreditMonitor.NextScheduledRefreshUtc(tBefore, ApiCreditMonitor.MacAutoRefreshMinute) ==
              new DateTimeOffset(2035, 4, 27, 13, 32, 0, TimeSpan.Zero),
            "NextScheduledRefreshUtc schedules Mac :32 in current hour");

        // Exact minute boundary advances to next hour (never double-fires)
        var tExact = new DateTimeOffset(2035, 4, 27, 13, 11, 0, TimeSpan.Zero);
        Check(ApiCreditMonitor.NextScheduledRefreshUtc(tExact, ApiCreditMonitor.WindowsAutoRefreshMinute) ==
              new DateTimeOffset(2035, 4, 27, 14, 11, 0, TimeSpan.Zero),
            "NextScheduledRefreshUtc at exact :11 advances to next hour");

        // Midnight rollover (23:40 KST = 14:40Z -> 00:32 KST next day = 15:32Z)
        var tLate = new DateTimeOffset(2035, 4, 27, 14, 40, 0, TimeSpan.Zero);
        Check(ApiCreditMonitor.NextScheduledRefreshUtc(tLate, ApiCreditMonitor.MacAutoRefreshMinute) ==
              new DateTimeOffset(2035, 4, 27, 15, 32, 0, TimeSpan.Zero),
            "NextScheduledRefreshUtc rolls across KST midnight");

        now = new DateTimeOffset(2035, 4, 27, 13, 5, 0, TimeSpan.Zero); // 22:05 KST
        var recordedDelays = new List<TimeSpan>();
        var recordedKinds = new List<(ApiCreditProvider Provider, ApiCreditRefreshKind Kind)>();
        var firstAutoDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loginAutoDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int wakeStep = 0;
        ApiCreditPageLoad autoLoad = new(ApiCreditPages.ClaudeUrl, ClaudeOkText);
        var autoReader = new FakePageReader((_, _, _) => Task.FromResult(autoLoad));

        using (var autoMon = new ApiCreditMonitor(
                   autoReader, creditStore: null,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst,
                   autoRefreshMinute: ApiCreditMonitor.MacAutoRefreshMinute,
                   waitForWake: async (wake, delay, ct) =>
                   {
                       int step = Interlocked.Increment(ref wakeStep);
                       lock (recordedDelays) recordedDelays.Add(delay);
                       if (step == 1)
                       {
                           now = now.Add(delay); // 22:32 KST
                           return false; // timer fired -> auto refresh #1 (success)
                       }
                       if (step == 2)
                       {
                           autoLoad = new(ApiCreditPages.ClaudeUrl, "Just a moment...\nVerify you are human");
                           now = now.Add(delay); // 23:32 KST
                           return false; // timer fired -> auto refresh #2 (LoginRequired)
                       }
                       return await wake.WaitAsync(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                   }))
        {
            autoMon.ReadCompleted += (provider, kind) =>
            {
                lock (recordedKinds) recordedKinds.Add((provider, kind));
                if (autoReader.Calls == 1) firstAutoDone.TrySetResult();
                else if (autoReader.Calls == 2) loginAutoDone.TrySetResult();
            };
            autoMon.Start();
            await firstAutoDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await loginAutoDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(50);

            var finalAuto = autoMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(autoReader.Calls == 2 &&
                  recordedDelays.Count == 2 &&
                  recordedDelays[0] == TimeSpan.FromMinutes(27) &&
                  recordedDelays[1] == TimeSpan.FromHours(1) &&
                  recordedKinds.SequenceEqual([
                      (ApiCreditProvider.Claude, ApiCreditRefreshKind.Auto),
                      (ApiCreditProvider.Claude, ApiCreditRefreshKind.Auto)
                  ]) &&
                  finalAuto.Failure?.Kind == ApiCreditFailureKind.LoginRequired,
                "auto-refresh fires at :32 then +1h, emits Auto ReadCompleted, and pauses on LoginRequired");
            await autoMon.StopAsync();
        }

        return count;
    }

    private static async Task CheckLoginDuringRetryAsync(Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        foreach (bool loginRequired in new[] { false, true })
        {
            var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int calls = 0;
            var reader = new FakePageReader(async (_, url, token) =>
            {
                if (++calls == 2)
                {
                    started.SetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                return new ApiCreditPageLoad(url, calls == 1 && loginRequired ? "Verify you are human" : ClaudeOkText);
            });
            using var monitor = new ApiCreditMonitor(reader, utcNow: () => now, timeZone: Kst);
            monitor.SetProviderActive(provider);
            await monitor.RefreshProviderIfRequestedAsync(provider);
            var first = monitor.Snapshot().Single(s => s.Provider == provider);
            check(loginRequired ? first.Failure?.Kind == ApiCreditFailureKind.LoginRequired : first.Reading is not null,
                "synthetic Claude initial state before an in-flight retry");
            now = now.AddMinutes(1);
            check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, "manual retry accepted");
            var retry = monitor.RefreshProviderIfRequestedAsync(provider);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var completed = new List<ApiCreditRefreshKind>();
            monitor.ReadCompleted += (_, kind) => completed.Add(kind);
            monitor.SetProviderActive(provider);
            await retry.WaitAsync(TimeSpan.FromSeconds(5));
            await monitor.RefreshProviderIfRequestedAsync(provider);
            var state = monitor.Snapshot().Single(s => s.Provider == provider);
            check(loginRequired
                ? completed is [ApiCreditRefreshKind.LoginInitial] && state.Reading is not null && calls == 3
                : completed.Count == 0 && calls == 2,
                "only login recovery can run the initial read immediately after cancelling a manual retry");
            check(state.DailyCountUsed == calls && state.CooldownUntilUtc == now.AddSeconds(60),
                "failed and cancelled reads count, and the latest read starts the normal cooldown");
        }
    }

    private static async Task CheckLoginAfterLoginRequiredAsync(Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        string text = "Verify you are human";
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, text)));
        using var monitor = new ApiCreditMonitor(reader, utcNow: () => now, timeZone: Kst);
        monitor.SetProviderActive(provider);
        await monitor.RefreshProviderIfRequestedAsync(provider);
        check(monitor.Snapshot().Single(s => s.Provider == provider) is
            { Failure.Kind: ApiCreditFailureKind.LoginRequired, CooldownUntilUtc: not null },
            "the login-required read has ended and started its cooldown");

        text = ClaudeOkText;
        now = now.AddSeconds(1);
        var completed = new List<ApiCreditRefreshKind>();
        monitor.ReadCompleted += (_, kind) => completed.Add(kind);
        monitor.SetProviderActive(provider);
        await monitor.RefreshProviderIfRequestedAsync(provider);
        check(completed is [ApiCreditRefreshKind.LoginInitial] && reader.Calls == 2 &&
              monitor.Snapshot().Single(s => s.Provider == provider).Reading is not null,
            "a login one second after a finished login-required read is checked immediately");
    }

    private static async Task CheckCacheFailuresAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.OpenAI;
        var settings = new ApiCreditSettings(OpenAI: new(Enabled: true));
        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        var db = new UsageStore(Path.Combine(directory, "api-credit-cache-failures.db"));
        await db.InitializeAsync();
        var store = new FaultyApiCreditStore(db);
        string text = OpenAiOkText;
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, text)));
        async Task Refresh(ApiCreditMonitor monitor)
        {
            now = now.AddMinutes(2);
            check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, "synthetic read accepted");
            await monitor.RefreshProviderIfRequestedAsync(provider);
        }

        using (var monitor = new ApiCreditMonitor(reader, store, settings, () => now, Kst))
        {
            await Refresh(monitor);
            store.FailCacheDelete = true;
            text = "Verify you are human";
            await Refresh(monitor);
            store.FailCacheWrite = true;
            text = OpenAiOkText;
            await Refresh(monitor);
            var unsaved = monitor.Snapshot().Single(s => s.Provider == provider);
            check(unsaved.Reading is not null && unsaved.CacheError.Length > 0 && await db.ReadApiCreditCacheAsync(provider) is not null,
                "a successful read that cannot be saved leaves the invalidated SQLite row in place");
        }
        store.FailCacheWrite = false;
        using (var restarted = new ApiCreditMonitor(reader, store, settings, () => now, Kst))
        {
            await restarted.RestoreCacheAsync(provider);
            check(restarted.Snapshot().Single(s => s.Provider == provider) is
                { Reading: null, Failure.Kind: ApiCreditFailureKind.LoginRequired },
                "a failed save keeps the invalidated balance blocked after restart");
        }

        using var logout = new ApiCreditMonitor(reader, store, settings, () => now, Kst);
        logout.SetProviderOff(provider);
        bool failed = false;
        try { await logout.ClearCacheAsync(provider); }
        catch (IOException) { failed = true; }
        check(failed && await db.ReadApiCreditCacheAsync(provider) is not null,
            "an explicit logout or account change reports a failed cache deletion");
        store.FailCacheDelete = false;
        await logout.ClearCacheAsync(provider);
        check(await db.ReadApiCreditCacheAsync(provider) is null, "the failed cache deletion can be retried");
    }

    private static async Task CheckAccountSwitchDuringRestoreAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.GoogleAi;
        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        var db = new UsageStore(Path.Combine(directory, "api-credit-switch-restore.db"));
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, GoogleOkText)));
        using (var first = new ApiCreditMonitor(reader, db, utcNow: () => now, timeZone: Kst))
        {
            first.SetProviderActive(provider, SyntheticGoogleId);
            await first.RefreshProviderIfRequestedAsync(provider);
        }
        var cacheRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new FaultyApiCreditStore(db) { AfterCacheRead = () => { cacheRead.TrySetResult(); return release.Task; } };
        using var monitor = new ApiCreditMonitor(reader, store,
            new ApiCreditSettings(GoogleAi: new(Enabled: true), GoogleBillingAccountId: SyntheticGoogleId), () => now, Kst);
        var restore = monitor.RestoreCacheAsync(provider);
        try
        {
            await cacheRead.Task.WaitAsync(TimeSpan.FromSeconds(5));
            monitor.SetProviderOff(provider);
            await monitor.ClearCacheAsync(provider);
            monitor.SetProviderActive(provider, "0F0F0F-ABCDEF-654321");
        }
        finally { release.TrySetResult(); }
        await restore.WaitAsync(TimeSpan.FromSeconds(5));
        check(monitor.Snapshot().Single(s => s.Provider == provider) is
            { Mode: ApiCreditSourceMode.Active, Reading: null, LastSuccessfulCheckUtc: null },
            "a late cache read cannot show the previous billing account's balance under the new account");
    }

    private static async Task CheckAccountSwitchAtDailyLimitAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.GoogleAi;
        var now = new DateTimeOffset(2035, 4, 15, 14, 0, 0, TimeSpan.Zero); // 23:00 KST
        var store = new UsageStore(Path.Combine(directory, "api-credit-switch-limit.db"));
        await store.WriteApiCreditDailyCountAsync(provider,
            new(UsageStore.ApiCreditDailyCountVersion, "2035-04-15", ApiCreditMonitor.DailyRefreshLimit - 1));
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, GoogleOkText)));
        using var monitor = new ApiCreditMonitor(reader, store, utcNow: () => now, timeZone: Kst);
        monitor.SetProviderActive(provider, SyntheticGoogleId);
        await monitor.RefreshProviderIfRequestedAsync(provider);
        check(reader.Calls == 1 && monitor.Snapshot().Single(s => s.Provider == provider).DailyCountUsed ==
              ApiCreditMonitor.DailyRefreshLimit, "the last allowed read of the KST day runs");
        monitor.SetProviderOff(provider);
        await monitor.ClearCacheAsync(provider);
        monitor.SetProviderActive(provider, "0F0F0F-ABCDEF-654321");
        await monitor.RefreshProviderIfRequestedAsync(provider);
        check(reader.Calls == 1 && monitor.GetRefreshAvailability(provider).Reason == ApiCreditRefreshBlockReason.DailyLimitReached,
            "changing the billing account cannot exceed the daily limit");
        now = now.AddHours(1);
        check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, "KST midnight lifts the limit");
        await monitor.RefreshProviderIfRequestedAsync(provider);
        check(reader.Calls == 2 && monitor.Snapshot().Single(s => s.Provider == provider).DailyCountUsed == 1,
            "the new billing account is read on the next KST day");
    }

    private static async Task CheckStoredDailyCountAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        const int v = UsageStore.ApiCreditDailyCountVersion;
        foreach (var (version, stored) in new (int, int?)[] { (v + 1, 3), (v, -1), (v, 0), (v, 30), (v, null) })
        {
            string label = $"stored daily count version {version}, count {stored?.ToString() ?? "missing"}";
            var now = new DateTimeOffset(2035, 4, 26, 14, 30, 0, TimeSpan.Zero); // 23:30 KST
            var db = new UsageStore(Path.Combine(directory, $"api-credit-count-{version}-{stored}.db"));
            await db.InitializeAsync();
            await WriteRawMetadataAsync(db.DatabasePath, UsageStore.ApiCreditDailyCountKey(provider),
                stored is null ? $$"""{"version":{{version}},"dateKst":"2035-04-26"}""" :
                    $$"""{"version":{{version}},"dateKst":"2035-04-26","count":{{stored}}}""");
            bool valid = version == v && stored is >= 0;
            bool expected;
            try { expected = (await db.ReadApiCreditDailyCountAsync(provider))?.Count == stored && valid; }
            catch (System.Text.Json.JsonException) { expected = stored is null; }
            catch (InvalidDataException) { expected = stored is not null && !valid; }
            check(expected, label + " distinguishes a missing field from explicit zero and invalid values");
            var store = new FaultyApiCreditStore(db);
            var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, ClaudeOkText)));
            using var monitor = new ApiCreditMonitor(reader, store, new ApiCreditSettings(Claude: new(Enabled: true)), () => now, Kst);
            monitor.RequestProviderRefresh(provider);
            await monitor.RefreshProviderIfRequestedAsync(provider);
            if (stored == 0)
            {
                check(reader.Calls == 1 && (await db.ReadApiCreditDailyCountAsync(provider))?.Count == 1,
                    "an explicit zero permits the first read");
                continue;
            }
            check(reader.Calls == 0 && store.WriteDailyCountCalls == (valid ? 0 : 1) &&
                  await db.ReadApiCreditDailyCountAsync(provider) ==
                      new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2035-04-26", ApiCreditMonitor.DailyRefreshLimit) &&
                  monitor.Snapshot().Single(s => s.Provider == provider).CacheError ==
                      (valid ? "" : ApiCreditMonitor.DailyCountCorruptErrorText) &&
                  monitor.GetRefreshAvailability(provider).Reason == ApiCreditRefreshBlockReason.DailyLimitReached,
                label + " blocks reads for the rest of the KST day");
            now = now.AddDays(-1);
            check(monitor.Snapshot().Single(s => s.Provider == provider).CacheError ==
                    (valid ? "" : ApiCreditMonitor.DailyCountCorruptErrorText) &&
                monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.DailyLimitReached,
                label + " keeps the cap and its notice across a one-day rollback");
            now = now.AddDays(1);
            check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.DailyLimitReached,
                label + " remains blocked on return to the recorded day");
            now = now.AddMinutes(30);
            check(monitor.Snapshot().Single(s => s.Provider == provider) is { DailyCountUsed: 0, CacheError: "" } &&
                monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, label + " unblocks on the next KST day");
            await monitor.RefreshProviderIfRequestedAsync(provider);
            check(reader.Calls == 1 && (await db.ReadApiCreditDailyCountAsync(provider))?.Count == 1, label + " is replaced by a valid count");
        }
    }

    private static async Task CheckDailyCountRollbackAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        var day = new DateTimeOffset(2035, 12, 31, 15, 1, 0, TimeSpan.Zero); // Jan 1 KST
        var now = day.AddDays(-1);
        var db = new UsageStore(Path.Combine(directory, "api-credit-rollback.db"));
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, ClaudeOkText)));
        ApiCreditMonitor Restart() => new(reader, db, new ApiCreditSettings(Claude: new(Enabled: true)), () => now, Kst);
        var saved = new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2036-01-01", 29);
        await db.WriteApiCreditDailyCountAsync(provider, saved);
        using (var monitor = Restart())
        {
            await monitor.RestoreCacheAsync(provider);
            check(monitor.Snapshot().Single(s => s.Provider == provider) is { DailyCountDateKst: "2035-12-31", DailyCountUsed: 29 }
                && monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, "rollback shows today's date with the recorded count");
            await monitor.RefreshProviderIfRequestedAsync(provider);
            check(reader.Calls == 1 && await db.ReadApiCreditDailyCountAsync(provider) == (saved with { Count = 30 }) &&
                monitor.GetRefreshAvailability(provider).Reason == ApiCreditRefreshBlockReason.DailyLimitReached,
                "a rollback read increments the recorded year and reaches its cap");
            now = day;
            check(monitor.GetRefreshAvailability(provider).DailyCountUsed == 30, "return to Jan 1 keeps the increment");
        }
        now = day.AddDays(-1);
        using (var monitor = Restart())
        {
            monitor.RequestProviderRefresh(provider);
            await monitor.RefreshProviderIfRequestedAsync(provider);
            check(reader.Calls == 1 && monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.DailyLimitReached,
                "a request before restore cannot bypass the cap on Dec 31");
            now = day;
            check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.DailyLimitReached,
                "the restarted monitor stays capped on Jan 1");
        }
        foreach (int offset in new[] { -2, 1 })
        {
            now = day.AddDays(offset);
            await db.WriteApiCreditDailyCountAsync(provider, saved with { Count = 30 });
            using var monitor = Restart();
            await monitor.RestoreCacheAsync(provider);
            check(monitor.GetRefreshAvailability(provider) is { CanRefresh: true, DailyCountUsed: 0 },
                "a past or far-future stored day starts at zero");
            monitor.RequestProviderRefresh(provider);
            await monitor.RefreshProviderIfRequestedAsync(provider);
            check(await db.ReadApiCreditDailyCountAsync(provider) == (saved with { DateKst = ApiCreditMonitor.KstDateKey(now), Count = 1 }),
                "the first lookup replaces an unrelated count with today's date");
        }
    }

    private static async Task CheckDailyCountWriteFailureAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        const string countError = ApiCreditRemotePolicy.DailyCountWriteErrorText;
        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        var db = new UsageStore(Path.Combine(directory, "api-credit-count-write-failed.db"));
        await db.InitializeAsync();
        var store = new FaultyApiCreditStore(db) { FailDailyCountWrite = true };
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, ClaudeOkText)));
        using var monitor = new ApiCreditMonitor(reader, store, new ApiCreditSettings(Claude: new(Enabled: true)), () => now, Kst);
        ApiCreditState State() => monitor.Snapshot().Single(s => s.Provider == provider);
        async Task Refresh()
        {
            now = now.AddMinutes(2);
            check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, "count write failure does not block reads");
            await monitor.RefreshProviderIfRequestedAsync(provider);
        }

        await Refresh();
        check(State() is { Reading: not null, Failure: null, DailyCountUsed: 1, CacheError: countError } &&
              await db.ReadApiCreditCacheAsync(provider) is not null, "a saved balance does not hide the count write error");
        store.FailCacheWrite = true;
        await Refresh();
        check(State().CacheError == ApiCreditRemotePolicy.CacheWriteErrorText + "\n" + countError, "both write errors are shown");
        store.FailCacheWrite = false;
        await Refresh();
        check(State().CacheError == countError, "only the count write error remains");
        var failedAt = now;
        now = failedAt.AddDays(-1);
        check(State() is { DailyCountUsed: 3, CacheError: countError }, "rollback preserves the count write error");
        now = new DateTimeOffset(2035, 4, 15, 15, 0, 0, TimeSpan.Zero);
        check(State() is { DailyCountUsed: 0, CacheError: "" }, "the count write error ends with its KST day");
        now = failedAt;
        store.FailDailyCountWrite = false;
        await Refresh();
        check(State() is { DailyCountUsed: 4, CacheError: "" } &&
              (await db.ReadApiCreditDailyCountAsync(provider))?.Count == 4, "a saved count clears the error");

        // The first read after midnight KST makes the date match again before its own count is saved.
        store.FailDailyCountWrite = true;
        await Refresh();
        check(State().CacheError == countError, "the count write fails again");
        now = new DateTimeOffset(2035, 4, 15, 15, 0, 0, TimeSpan.Zero);
        store.FailDailyCountWrite = false;
        string? duringWrite = null;
        store.BeforeDailyCountWrite = () => duringWrite = State().CacheError;
        await Refresh();
        check(duringWrite == "" && State() is { DailyCountUsed: 1, CacheError: "" },
            "yesterday's count error does not come back during the first read of a new day");
    }

    private static async Task CheckProviderStartupAsync(string directory, Action<bool, string> check)
    {
        var now = new DateTimeOffset(2035, 4, 15, 14, 59, 59, TimeSpan.Zero);
        var db = new UsageStore(Path.Combine(directory, "api-credit-provider-start.db"));
        await db.InitializeAsync();
        await WriteRawMetadataAsync(db.DatabasePath, UsageStore.ApiCreditDailyCountKey(ApiCreditProvider.Claude), "{");
        await db.WriteApiCreditDailyCountAsync(ApiCreditProvider.GoogleAi,
            new(UsageStore.ApiCreditDailyCountVersion, "2035-04-15", 1));
        var reader = new FakePageReader((_, _, _) => Task.FromResult(ApiCreditPageLoad.LoadFailed));
        var reads = new System.Collections.Concurrent.ConcurrentQueue<ApiCreditProvider>();
        var store = new FaultyApiCreditStore(db) { OnReadDailyCountAttempt = reads.Enqueue };

        async Task RestoreAsync(ApiCreditMonitor monitor, ApiCreditProvider provider)
        {
            var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            monitor.Changed += () =>
            {
                if (monitor.Snapshot().Any(s => s.Provider == provider && s.DailyCountUsed > 0)) restored.TrySetResult();
            };
            monitor.Start(provider);
            await restored.Task.WaitAsync(TimeSpan.FromSeconds(5));
            // Join all scheduled loops before checking read attempts and the non-cancellable repair write.
            await monitor.StopAsync();
        }

        using (var google = new ApiCreditMonitor(reader, store, utcNow: () => now))
        {
            await RestoreAsync(google, ApiCreditProvider.GoogleAi);
            check(reads.SequenceEqual([ApiCreditProvider.GoogleAi]) && store.WriteDailyCountCalls == 0,
                "Google AI startup must not read or repair another provider's count");
        }

        using var claude = new ApiCreditMonitor(reader, store, new ApiCreditSettings(Claude: new(Enabled: true)), () => now, Kst);
        await RestoreAsync(claude, ApiCreditProvider.Claude);
        var row = ApiCreditPanelModel.Section(claude.Snapshot(), now)!.Rows.Single();
        check(reads.SequenceEqual([ApiCreditProvider.GoogleAi, ApiCreditProvider.Claude]) &&
              row.Detail.Contains(ApiCreditMonitor.DailyCountCorruptErrorText, StringComparison.Ordinal) &&
              row.Refresh is { DailyCountUsed: ApiCreditMonitor.DailyRefreshLimit, Reason: ApiCreditRefreshBlockReason.DailyLimitReached } &&
              store.WriteDailyCountCalls == 1 && await db.ReadApiCreditDailyCountAsync(ApiCreditProvider.Claude) ==
                  new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2035-04-15", ApiCreditMonitor.DailyRefreshLimit),
            "only Claude repairs its corrupt count and shows the notice and daily cap");
    }

    private static async Task CheckCorruptCountAtMidnightAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        var now = new DateTimeOffset(2035, 4, 15, 14, 50, 0, TimeSpan.Zero);
        var db = new UsageStore(Path.Combine(directory, "api-credit-corrupt-midnight.db"));
        await db.InitializeAsync();
        await WriteRawMetadataAsync(db.DatabasePath, "ApiCreditDailyCount.v1." + provider, "{");
        var store = new FaultyApiCreditStore(db) { FailDailyCountWrite = true };
        var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, ClaudeOkText)));
        using var monitor = new ApiCreditMonitor(reader, store, new ApiCreditSettings(Claude: new(Enabled: true)), () => now, Kst);
        ApiCreditState State() => monitor.Snapshot().Single(s => s.Provider == provider);
        await monitor.RestoreCacheAsync(provider);
        check(store.WriteDailyCountCalls == 1 && reader.Calls == 0 &&
              State().CacheError == ApiCreditMonitor.DailyCountCorruptErrorText &&
              monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.DailyLimitReached,
            "a failed repair keeps the cap and corruption notice for today");
        string marker = db.DatabasePath + ".api-credit-Claude.delete-pending";
        Directory.CreateDirectory(marker);
        await monitor.RestoreCacheAsync(provider);
        const string both = ApiCreditRemotePolicy.CacheReadErrorText + "\n" + ApiCreditMonitor.DailyCountCorruptErrorText;
        check(State().CacheError == both && ApiCreditPanelModel.Section([State()], now)!.Rows.Single().Detail.Contains(both),
            "an unreadable marker does not hide the corrupt count in the detail");
        Directory.Delete(marker);
        store.FailDailyCountWrite = false;
        now = now.AddMinutes(20);
        check(State() is { CacheError: ApiCreditRemotePolicy.CacheReadErrorText, DailyCountUsed: 0 },
            "only the count notice expires at KST midnight");
        string? duringWrite = null;
        store.BeforeDailyCountWrite = () => duringWrite = State().CacheError;
        monitor.RequestProviderRefresh(provider);
        await monitor.RefreshProviderIfRequestedAsync(provider);
        check(duringWrite == ApiCreditRemotePolicy.CacheReadErrorText && State() is { Reading: not null, CacheError: "" },
            "yesterday's corrupt count error stays gone and a saved balance clears the cache error");
    }

    private static async Task CheckMissedInvalidationAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.OpenAI;
        var settings = new ApiCreditSettings(OpenAI: new(Enabled: true));
        foreach (bool balanceReturns in new[] { false, true })
        {
            var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
            var db = new UsageStore(Path.Combine(directory, $"api-credit-missed-{balanceReturns}.db"));
            await db.InitializeAsync();
            string marker = db.DatabasePath + ".api-credit-OpenAI.delete-pending";
            var store = new FaultyApiCreditStore(db);
            string text = OpenAiOkText;
            var reader = new FakePageReader((_, url, _) => Task.FromResult(new ApiCreditPageLoad(url, text)));
            async Task Refresh(ApiCreditMonitor monitor)
            {
                now = now.AddMinutes(2);
                check(monitor.RequestProviderRefresh(provider) == ApiCreditRefreshBlockReason.None, "missed invalidation read accepted");
                await monitor.RefreshProviderIfRequestedAsync(provider);
            }

            using (var monitor = new ApiCreditMonitor(reader, store, settings, () => now, Kst))
            {
                await Refresh(monitor);
                text = "Verify you are human";
                store.FailCacheDelete = true;
                store.DatabasePathOverride = Path.Combine(directory, "missing-directory", "test.db");
                await Refresh(monitor);
                check(!File.Exists(marker) && await db.ReadApiCreditCacheAsync(provider) is not null &&
                      monitor.Snapshot().Single(s => s.Provider == provider).CacheError == ApiCreditRemotePolicy.CacheDeleteErrorText,
                    "neither the marker nor the deletion was saved");
                store.DatabasePathOverride = null;
                if (balanceReturns)
                {
                    text = OpenAiOkText.Replace("US$90.00", "US$80.00");
                    await Refresh(monitor);
                }
                await monitor.StopAsync();
                check(File.Exists(marker) != balanceReturns, "a normal exit saves only an invalidation that is still needed");
            }
            using var restarted = new ApiCreditMonitor(reader, new UsageStore(db.DatabasePath), settings, () => now, Kst);
            await restarted.RestoreCacheAsync(provider);
            check(restarted.Snapshot().Single(s => s.Provider == provider).Reading?.TotalAvailable == (balanceReturns ? 80m : null),
                "a signed-out balance stays away after a restart and a newer balance stays");
        }
    }

    private static async Task CheckLoginRequiredAsync(string directory, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.OpenAI;
        var settings = new ApiCreditSettings(Claude: new(Enabled: true), OpenAI: new(Enabled: true));
        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        var db = new UsageStore(Path.Combine(directory, "api-credit-delete-failed.db"));
        await db.InitializeAsync();
        var store = new FaultyApiCreditStore(db) { FailCacheDelete = true };
        ApiCreditPageLoad next = new(ApiCreditPages.OpenAiUrl, OpenAiOkText);
        var reader = new FakePageReader((p, _, _) => Task.FromResult(
            p == provider ? next : new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, ClaudeOkText)));
        async Task Refresh(ApiCreditMonitor monitor, ApiCreditProvider target)
        {
            now = now.AddMinutes(2);
            check(monitor.RequestProviderRefresh(target) == ApiCreditRefreshBlockReason.None, "manual read accepted");
            await monitor.RefreshProviderIfRequestedAsync(target);
        }
        ApiCreditExportProvider Export(ApiCreditMonitor monitor) =>
            ApiCreditExportContract.ParseEnvelope(ApiCreditExportContract.Serialize(monitor.Snapshot(),
                "50000000-0000-4000-8000-000000000010", 1, now, "0.0.0-synthetic"))
                .Providers.Single(p => p.Provider == "OpenAI");

        using (var monitor = new ApiCreditMonitor(reader, store, settings, () => now, Kst))
        {
            await Refresh(monitor, provider);
            next = new(ApiCreditPages.OpenAiUrl, "Verify you are human");
            bool guarded = false;
            store.BeforeDelete = () => guarded = File.Exists(db.DatabasePath + ".api-credit-OpenAI.delete-pending");
            await Refresh(monitor, provider);
            check(guarded, "cache must be blocked before a possibly interrupted SQLite deletion");
            var login = monitor.Snapshot().Single(s => s.Provider == provider);
            check(login.Failure?.Kind == ApiCreditFailureKind.LoginRequired && login.CacheError.Length > 0 &&
                  await db.ReadApiCreditCacheAsync(provider) is not null, "failed deletion leaves a stale SQLite row");
            next = ApiCreditPageLoad.LoadFailed;
            await Refresh(monitor, provider);
            var retry = monitor.Snapshot().Single(s => s.Provider == provider);
            check(retry.Failure == login.Failure && retry.Reading is null && retry.DailyCountUsed == 3 &&
                  Export(monitor).State == "loginRequired", "failed manual retry keeps login menu and loginRequired export");
        }

        using (var stillLocked = new ApiCreditMonitor(reader, store, settings, () => now, Kst))
        {
            await stillLocked.RestoreCacheAsync(provider);
            check(Export(stillLocked) is { State: "loginRequired", TotalAvailable: null, Buckets.Length: 0 } &&
                  await db.ReadApiCreditCacheAsync(provider) is not null, "second failed deletion keeps login required");
        }
        using (var restarted = new ApiCreditMonitor(reader, new UsageStore(db.DatabasePath), settings, () => now, Kst))
        {
            await restarted.RestoreCacheAsync(provider);
            await Refresh(restarted, ApiCreditProvider.Claude);
            var restored = restarted.Snapshot().Single(s => s.Provider == provider);
            check(restored.Reading is null && restored.LastSuccessfulCheckUtc is null && restored.DailyCountUsed == 3 &&
                  Export(restarted) is { State: "loginRequired", TotalAvailable: null, Buckets.Length: 0 },
                "failed deletion cannot resurrect a balance or export it with another provider after restart");
            check(await db.ReadApiCreditCacheAsync(provider) is null &&
                  await db.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is not null, "retry deletes only invalid cache");
        }
        using (var nextRestart = new ApiCreditMonitor(reader, db, settings, () => now, Kst))
        {
            await nextRestart.RestoreCacheAsync(provider);
            check(Export(nextRestart).State == "loginRequired", "deleting stale SQLite data does not sign in");
            next = new(ApiCreditPages.OpenAiUrl, OpenAiOkText);
            await Refresh(nextRestart, provider);
            check(Export(nextRestart).State == "ok", "successful read ends login requirement");
        }
        using var recovered = new ApiCreditMonitor(reader, db, settings, () => now, Kst);
        await recovered.RestoreCacheAsync(provider);
        check(Export(recovered).State == "ok", "new balance restores after successful read");
    }

    private static async Task WriteRawMetadataAsync(string dbPath, string key, string value)
    {
        await using var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        await cmd.ExecuteNonQueryAsync();
    }
}
