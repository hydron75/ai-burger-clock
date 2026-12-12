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

        var now = new DateTimeOffset(2035, 4, 15, 1, 0, 0, TimeSpan.Zero);
        DateTimeOffset Clock() => now;

        // 1. Default modes: Off when reader exists, Unavailable when reader is null
        using (var unavailable = new ApiCreditMonitor(reader: null))
        {
            Check(unavailable.Snapshot().All(s => s.Mode == ApiCreditSourceMode.Unavailable),
                "null reader marks all providers Unavailable");
        }

        var noopReader = new FakePageReader((_, _, _) => Task.FromResult(ApiCreditPageLoad.LoadFailed));
        using (var defaultOff = new ApiCreditMonitor(noopReader, utcNow: Clock, timeZone: Kst))
        {
            Check(defaultOff.Snapshot().All(s => s.Mode == ApiCreditSourceMode.Off),
                "all providers default to Off");
            await defaultOff.RefreshProviderIfDueAsync(ApiCreditProvider.Claude);
            Check(noopReader.Calls == 0, "Off provider is never polled");
        }

        // 2. Google AI requires a valid billingAccountId both at startup and on activation
        using (var badGoogleInit = new ApiCreditMonitor(noopReader,
                   initialSettings: new ApiCreditSettings(GoogleAi: new(Enabled: true), GoogleBillingAccountId: "invalid-id"),
                   utcNow: Clock, timeZone: Kst))
        {
            Check(badGoogleInit.Snapshot().Single(s => s.Provider == ApiCreditProvider.GoogleAi).Mode == ApiCreditSourceMode.Off &&
                  !badGoogleInit.HasGoogleBillingAccountId,
                "Google AI stays Off when initial billingAccountId is invalid");

            bool threwBadId = false;
            try { badGoogleInit.SetProviderActive(ApiCreditProvider.GoogleAi, "bad"); }
            catch (ArgumentException) { threwBadId = true; }
            Check(threwBadId, "SetProviderActive rejects invalid Google billingAccountId");
        }

        // 3. Full lifecycle: initial read -> 120m fixed schedule -> Unreachable preserves previous -> LoginRequired stops polling
        string dbPath = Path.Combine(directory, "api-credit-monitor.db");
        var store = new UsageStore(dbPath);
        await store.InitializeAsync();

        ApiCreditPageLoad nextClaude = new(ApiCreditPages.ClaudeUrl, ClaudeOkText);
        var claudeReader = new FakePageReader((_, _, _) => Task.FromResult(nextClaude));

        using (var monitor = new ApiCreditMonitor(
                   claudeReader, store,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            await monitor.RefreshProviderIfDueAsync(ApiCreditProvider.Claude);
            var s1 = monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(s1.Reading is { TotalAvailable: 12.00m, Currency: "USD" } &&
                  s1.LastSuccessfulCheckUtc == now &&
                  s1.NextCheckUtc == now + TimeSpan.FromMinutes(120) &&
                  !s1.IsPrevious && s1.Failure is null && s1.CacheError.Length == 0,
                "successful read populates reading, 120m NextCheckUtc, and persists cache");

            // Not due yet at +60m
            now = now.AddMinutes(60);
            int callsBefore = claudeReader.Calls;
            await monitor.RefreshProviderIfDueAsync(ApiCreditProvider.Claude);
            Check(claudeReader.Calls == callsBefore, "does not poll before 120m interval elapses");

            // Due at +120m -> Unreachable keeps previous reading and sets IsPrevious = true
            now = now.AddMinutes(60);
            nextClaude = ApiCreditPageLoad.LoadFailed;
            await monitor.RefreshProviderIfDueAsync(ApiCreditProvider.Claude);
            var s2 = monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(s2.Reading is { TotalAvailable: 12.00m } && s2.IsPrevious &&
                  s2.Failure == new ApiCreditFailure(ApiCreditFailureKind.Unreachable, "claude.load") &&
                  s2.NextCheckUtc == now + TimeSpan.FromMinutes(120),
                "Unreachable preserves previous reading, marks IsPrevious, and schedules 120m retry");

            // Due at +120m -> Cloudflare challenge triggers LoginRequired, clears reading, stops automatic polling
            now = now.AddMinutes(120);
            nextClaude = new(ApiCreditPages.ClaudeUrl, "Just a moment...\nVerify you are human");
            await monitor.RefreshProviderIfDueAsync(ApiCreditProvider.Claude);
            var s3 = monitor.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(s3.Reading is null && s3.LastSuccessfulCheckUtc is null && !s3.IsPrevious &&
                  s3.NextCheckUtc is null &&
                  s3.Failure == new ApiCreditFailure(ApiCreditFailureKind.LoginRequired, "claude.challenge"),
                "LoginRequired hides previous reading and sets NextCheckUtc = null");

            // Advancing clock does not resume automatic polling after LoginRequired
            now = now.AddHours(6);
            int callsAfterLoginReq = claudeReader.Calls;
            await monitor.RefreshProviderIfDueAsync(ApiCreditProvider.Claude);
            Check(claudeReader.Calls == callsAfterLoginReq, "LoginRequired halts automatic polling");
        }

        // 4. Restart restores cached reading as IsPrevious = true for Active provider (not Off)
        using (var restarted = new ApiCreditMonitor(
                   claudeReader, store,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true), OpenAI: new(Enabled: false)),
                   utcNow: Clock, timeZone: Kst))
        {
            await restarted.RestoreCacheAsync(ApiCreditProvider.Claude);
            await restarted.RestoreCacheAsync(ApiCreditProvider.OpenAI);
            var restored = restarted.Snapshot().Single(s => s.Provider == ApiCreditProvider.Claude);
            Check(restored.Reading is { TotalAvailable: 12.00m } && restored.IsPrevious &&
                  restored.LastSuccessfulCheckUtc is not null,
                "restart restores cached reading with IsPrevious = true");
        }

        // 5. Overdue Snapshot() marks IsPrevious = true when clock advances >5m past NextCheckUtc
        now = new DateTimeOffset(2035, 4, 16, 0, 0, 0, TimeSpan.Zero);
        var openAiReader = new FakePageReader((_, _, _) =>
            Task.FromResult(new ApiCreditPageLoad(ApiCreditPages.OpenAiUrl, OpenAiOkText)));
        using (var overdueMon = new ApiCreditMonitor(
                   openAiReader,
                   initialSettings: new ApiCreditSettings(OpenAI: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            await overdueMon.RefreshProviderIfDueAsync(ApiCreditProvider.OpenAI);
            Check(!overdueMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.OpenAI).IsPrevious,
                "fresh reading is not previous");
            now = now.AddMinutes(126);
            Check(overdueMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.OpenAI).IsPrevious,
                "reading >5m past NextCheckUtc is marked IsPrevious by Snapshot");
        }

        // 6. Manual RequestRefresh does not duplicate an in-flight read
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowReader = new FakePageReader(async (_, _, token) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(token);
            return new ApiCreditPageLoad(ApiCreditPages.OpenAiUrl, OpenAiOkText);
        });
        using (var dedupMon = new ApiCreditMonitor(
                   slowReader,
                   initialSettings: new ApiCreditSettings(OpenAI: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            var first = dedupMon.RefreshProviderIfDueAsync(ApiCreditProvider.OpenAI);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(dedupMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.OpenAI).IsRefreshing,
                "in-flight read sets IsRefreshing = true");

            dedupMon.RequestRefresh();
            dedupMon.RequestProviderRefresh(ApiCreditProvider.OpenAI);
            await dedupMon.RefreshProviderIfDueAsync(ApiCreditProvider.OpenAI);
            Check(slowReader.Calls == 1, "manual Refresh during in-flight read does not duplicate calls");

            release.SetResult();
            await first;
            Check(slowReader.Calls == 1 && !dedupMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.OpenAI).IsRefreshing,
                "in-flight read finishes cleanly with single call");
        }

        // 7. Google AI activation, read, logout cache/ID clear, and Active-guard on ClearCacheAsync
        string? seenGoogleUrl = null;
        var googleReader = new FakePageReader((_, url, _) =>
        {
            seenGoogleUrl = url;
            return Task.FromResult(new ApiCreditPageLoad(url, GoogleOkText));
        });
        using (var googleMon = new ApiCreditMonitor(googleReader, store, utcNow: Clock, timeZone: Kst))
        {
            googleMon.SetProviderActive(ApiCreditProvider.GoogleAi, SyntheticGoogleId);
            Check(googleMon.HasGoogleBillingAccountId, "Google billing ID stored on activation");

            await googleMon.RefreshProviderIfDueAsync(ApiCreditProvider.GoogleAi);
            Check(seenGoogleUrl == ApiCreditPages.GoogleBillingUrl(SyntheticGoogleId) &&
                  googleMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.GoogleAi).Reading?.TotalAvailable == 65.00m &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is not null,
                "Google AI polls configured billing URL and caches reading");

            bool clearWhileActiveThrew = false;
            try { await googleMon.ClearCacheAsync(ApiCreditProvider.GoogleAi); }
            catch (InvalidOperationException) { clearWhileActiveThrew = true; }
            Check(clearWhileActiveThrew, "ClearCacheAsync throws while provider is Active");

            googleMon.SetProviderOff(ApiCreditProvider.GoogleAi, clearGoogleBillingAccountId: true);
            await googleMon.ClearCacheAsync(ApiCreditProvider.GoogleAi);
            Check(!googleMon.HasGoogleBillingAccountId &&
                  googleMon.Snapshot().Single(s => s.Provider == ApiCreditProvider.GoogleAi).Mode == ApiCreditSourceMode.Off &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is null,
                "logout clears Mode, Google billing ID, and SQLite cache");
        }

        // 8. Start() and StopAsync() cleanly cancel background loop
        var bgEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bgReader = new FakePageReader(async (_, _, token) =>
        {
            bgEntered.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return ApiCreditPageLoad.LoadFailed;
        });
        using (var bgMon = new ApiCreditMonitor(
                   bgReader,
                   initialSettings: new ApiCreditSettings(Claude: new(Enabled: true)),
                   utcNow: Clock, timeZone: Kst))
        {
            bgMon.Start();
            await bgEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await bgMon.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(true, "Start and StopAsync cancel in-flight read cleanly");
        }

        return count;
    }
}
