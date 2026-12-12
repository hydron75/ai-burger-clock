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

        return count;
    }
}
