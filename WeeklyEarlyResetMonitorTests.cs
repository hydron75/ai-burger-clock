using System.Collections.Concurrent;
using System.Text.Json;

namespace AiBurgerClock;

internal static class WeeklyEarlyResetMonitorTests
{
    public static async Task<int> RunAsync(string directory)
    {
        int assertions = 0;
        void Check(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new InvalidOperationException("Weekly early-reset monitor: " + message);
        }

        await CachedRestartAsync(directory, Check);
        await LiveComparisonAsync(directory, Check);
        await CancelledReadAsync(directory, Check);
        await UnavailableDiagnosticsAsync(directory, Check);
        await UndeliveredObservationAsync(directory, Check);
        return assertions;
    }

    private static readonly DateTimeOffset Now = new(2032, 3, 10, 0, 0, 0, TimeSpan.Zero);

    // Antigravity accepts only its fixed five-hour + weekly shape; its five-hour row stays unchanged here.
    private static QuotaReading Weekly(QuotaProvider provider, double used, DateTimeOffset reset) => provider == QuotaProvider.Antigravity
        ? new(provider, [new(AntigravityUsageCli.FiveHourId, "5시간", 50, Now.AddHours(4), 300),
            new(AntigravityUsageCli.WeeklyId, "주간", used, reset, 10080)])
        : new(provider, [new("synthetic:weekly", "주간", used, reset, 10080)]);

    // Codex, Claude, xAI and Antigravity emit observations; Gemini is unavailable without a web reader.
    private const int EmittingProviders = 4;

    // Release all four fake Provider reads together, so both restart phases
    // exercise concurrent delivery rather than depending on accidental SQL timing.
    private static Client ConcurrentZeroClient()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int arrivals = 0;
        return new(async (provider, token) =>
        {
            if (Interlocked.Increment(ref arrivals) == EmittingProviders) ready.TrySetResult();
            await ready.Task.WaitAsync(token).ConfigureAwait(false);
            // A real early reset starts a new seven-day window (2026-12-06 rule).
            return Weekly(provider, 0, Now.AddDays(7));
        });
    }

    private static QuotaEarlyResetDiagnosticEntry[] Entries(QuotaEarlyResetDiagnosticLog log) =>
        File.ReadAllLines(log.LogPath).Select(line => JsonSerializer.Deserialize(line,
            QuotaJsonContext.Default.QuotaEarlyResetDiagnosticEntry)!).ToArray();

    private static async Task CachedRestartAsync(string directory, Action<bool, string> check)
    {
        var store = new UsageStore(Path.Combine(directory, "weekly-restart.db"));
        foreach (QuotaProvider provider in QuotaProviders.Boxes.Where(provider => provider != QuotaProvider.Gemini))
            await store.SaveQuotaAsync(new(1, Weekly(provider, 17, Now.AddDays(4.6)), Now.AddDays(-2), []));
        var log = new QuotaEarlyResetDiagnosticLog(Path.Combine(directory, "restart-decisions"));
        var client = ConcurrentZeroClient();
        using (var monitor = new AccountQuotaMonitor(client, store, () => Now, earlyResetDiagnosticLog: log))
        {
            var engine = new QuotaEarlyResetNotifications();
            var recovery = new QuotaRecoveryNotifications();
            // Provider callbacks run concurrently. The real hosts serialize these
            // engines on their UI thread; this headless fixture uses the same boundary.
            var engineGate = new object();
            int activeEngines = 0, overlappingEngines = 0;
            var observations = new ConcurrentQueue<(QuotaObservation Observation, QuotaEarlyResetEvaluation Evaluation, bool Recovery)>();
            monitor.Succeeded += observation =>
            {
                lock (engineGate)
                {
                    if (Interlocked.Increment(ref activeEngines) != 1) Volatile.Write(ref overlappingEngines, 1);
                    try
                    {
                        var result = engine.Evaluate(observation, true);
                        bool restoredRecovery = recovery.Observe(observation, true) is not null;
                        monitor.RecordEarlyResetDecision(observation, result.Alert is null ? "Excluded" : "Alert", result.Reason);
                        observations.Enqueue((observation, result, restoredRecovery));
                    }
                    finally { Interlocked.Decrement(ref activeEngines); }
                }
            };
            monitor.Start();
            await MonitorTests.WaitUntilAsync(() => observations.Count == EmittingProviders && monitor.Snapshot().All(state => !state.IsRefreshing), 5000);
            await monitor.StopAsync();
            check(overlappingEngines == 0 && activeEngines == 0,
                "Simultaneously released Provider callbacks serialize access to the shared early-reset and recovery engines");
            foreach (var item in observations)
            {
                check(item.Observation is { Sequence: 1, ContinuityId: 1, PreviousSuccess.ContinuityId: 1 }
                    && item.Observation.PreviousSuccess.CheckedAtUtc == Now.AddDays(-2),
                    "First live response carries the last successful cached snapshot, without an age limit");
                check(item.Observation.PreviousSuccess!.Reading.Windows.Single(window => window.WindowMinutes == 10080).UsedPercent == 17
                    && item.Evaluation.Alert?.Windows.Single().UsedPercent == 0 && item.Evaluation.Reason == "Alert",
                    "Synthetic 17-to-zero drop, 4.6 days before the old reset, alerts after a two-day shutdown");
                check(!item.Recovery, "Loading an early-reset baseline cannot arm a recovery alert");
                check(item.Observation.PreviousSuccess.Reading.Windows is not QuotaWindow[],
                    "The previous cache snapshot owns a read-only window collection");
            }
            check(Entries(log) is var rows && rows.Length == EmittingProviders && rows.All(row => row is { Succeeded: true, Outcome: "Alert", Reason: "Alert" }),
                "Each live read has one completed decision row, not a second row from the UI");
        }

        using (var restarted = new AccountQuotaMonitor(ConcurrentZeroClient(), store, () => Now.AddHours(3), earlyResetDiagnosticLog: log))
        {
            var engine = new QuotaEarlyResetNotifications();
            var engineGate = new object();
            int activeEngines = 0, overlappingEngines = 0;
            var results = new ConcurrentQueue<QuotaEarlyResetEvaluation>();
            restarted.Succeeded += observation =>
            {
                lock (engineGate)
                {
                    if (Interlocked.Increment(ref activeEngines) != 1) Volatile.Write(ref overlappingEngines, 1);
                    try
                    {
                        var result = engine.Evaluate(observation, true);
                        restarted.RecordEarlyResetDecision(observation, result.Alert is null ? "Excluded" : "Alert", result.Reason);
                        results.Enqueue(result);
                    }
                    finally { Interlocked.Decrement(ref activeEngines); }
                }
            };
            restarted.Start();
            await MonitorTests.WaitUntilAsync(() => results.Count == EmittingProviders && restarted.Snapshot().All(state => !state.IsRefreshing), 5000);
            await restarted.StopAsync();
            check(overlappingEngines == 0 && activeEngines == 0,
                "Simultaneously released restart callbacks serialize their shared engine and decision updates");
            check(results.All(result => result.Alert is null && result.Reason == "UsageNotDecreased"),
                "Successful cache persistence prevents the same zero reading alerting again after restart");
            check(Entries(log).Length == 2 * EmittingProviders && Entries(log).Count(row => row.Outcome == "Alert") == EmittingProviders,
                "Restart adds new excluded query decisions without duplicating the original alert rows");
        }
        var saved = await store.ReadQuotaAsync(QuotaProvider.Codex);
        string cacheJson = JsonSerializer.Serialize(saved!, QuotaJsonContext.Default.QuotaCache);
        check(saved?.Version == 1 && !cacheJson.Contains("PreviousSuccess", StringComparison.Ordinal)
            && !cacheJson.Contains("ContinuityId", StringComparison.Ordinal) && !cacheJson.Contains("DiagnosticAttemptId", StringComparison.Ordinal),
            "Quota cache v1 shape is unchanged: snapshots and query generations are not new persisted fields");
    }

    private static async Task LiveComparisonAsync(string directory, Action<bool, string> check)
    {
        DateTimeOffset now = Now;
        double used = 17;
        DateTimeOffset reset = Now.AddDays(4.6);
        bool fail = false;
        var log = new QuotaEarlyResetDiagnosticLog(Path.Combine(directory, "live-decisions"));
        var client = new Client((provider, _) => fail
            ? Task.FromException<QuotaReading>(new IOException("Synthetic failure, never copy to diagnostics"))
            : Task.FromResult(Weekly(provider, used, reset)));
        using var monitor = new AccountQuotaMonitor(client, utcNow: () => now, earlyResetDiagnosticLog: log);
        var engine = new QuotaEarlyResetNotifications();
        var results = new List<(QuotaObservation Observation, QuotaEarlyResetEvaluation Evaluation)>();
        monitor.Succeeded += observation =>
        {
            var result = engine.Evaluate(observation, true);
            monitor.RecordEarlyResetDecision(observation, result.Alert is null ? "Excluded" : "Alert", result.Reason);
            results.Add((observation, result));
        };
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(results[0].Observation.PreviousSuccess is null && results[0].Evaluation.Reason == "NoPreviousSuccess",
            "No cache or live baseline means a silent first read");
        now = now.AddHours(8);
        used = 16.999;
        reset = now.AddDays(7);
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(results[1].Evaluation.Alert is not null && results[1].Observation.PreviousSuccess?.Reading.Windows[0].UsedPercent == 17,
            "A raw fractional decrease after eight hours with a new seven-day reset is eligible without old thresholds");
        now = now.AddMinutes(10);
        fail = true;
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(results.Count == 2 && Entries(log)[2] is { Succeeded: false, ContinuityId: 2, Sequence: null, Reason: "ReadFailed" },
            "A failed attempt gets one excluded row and breaks the positive generation without a success event");
        fail = false;
        now = now.AddMinutes(15);
        used = 5;
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(results[2].Observation is { ContinuityId: 2, PreviousSuccess.ContinuityId: 1 }
            && results[2].Evaluation.Reason == "ContinuityChanged" && results[2].Evaluation.Alert is null,
            "The previous successful reading retains its old generation across an intervening failed attempt");
        now = now.AddMinutes(10);
        used = 4;
        reset = now.AddDays(7);
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(results[3].Observation.PreviousSuccess?.Reading.Windows[0].UsedPercent == 5
            && results[3].Observation.PreviousSuccess?.ContinuityId == 2 && results[3].Evaluation.Alert is not null,
            "The next successful comparison uses the immediately preceding success in the new generation");
        now = now.AddMinutes(10);
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(results[4].Evaluation.Reason == "UsageNotDecreased" && results[4].Evaluation.Alert is null,
            "An unchanged repeated response cannot rediscover a previous drop");
        check(Entries(log).Length == 6 && Entries(log).All(row => row.Reason != "NotEvaluated"),
            "All completed live and failed queries retain exactly one final reason");
        string text = File.ReadAllText(log.LogPath);
        check(!text.Contains("16.999", StringComparison.Ordinal) && !text.Contains("synthetic:weekly", StringComparison.Ordinal)
            && !text.Contains("failure, never", StringComparison.Ordinal) && !text.Contains("ResetsAt", StringComparison.Ordinal),
            "Decision diagnostics do not contain raw quota values, window IDs, resets or exception text");
        await monitor.StopAsync();
    }

    private static async Task CancelledReadAsync(string directory, Action<bool, string> check)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new QuotaEarlyResetDiagnosticLog(Path.Combine(directory, "cancel-decisions"));
        var client = new Client(async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("Unreachable synthetic read");
        });
        using var monitor = new AccountQuotaMonitor(client, utcNow: () => Now, earlyResetDiagnosticLog: log);
        using var cancel = new CancellationTokenSource();
        Task active = monitor.RefreshSourceIfDueAsync(QuotaProvider.Claude, cancel.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancel.Cancel();
        try { await active; } catch (OperationCanceledException) { }
        check(Entries(log) is [{ Succeeded: false, Reason: "ReadCancelled", ContinuityId: 2, Sequence: null }],
            "Cancelling a started query records one exclusion without inventing a successful observation");
        await monitor.StopAsync();
    }

    private static async Task UnavailableDiagnosticsAsync(string directory, Action<bool, string> check)
    {
        var log = new QuotaEarlyResetDiagnosticLog(Path.Combine(directory, "blocked-decisions"));
        Directory.CreateDirectory(log.LogPath);
        using var monitor = new AccountQuotaMonitor(new Client((provider, _) => Task.FromResult(Weekly(provider, 17, Now.AddDays(4)))),
            utcNow: () => Now, earlyResetDiagnosticLog: log);
        int successes = 0;
        monitor.Succeeded += observation =>
        {
            monitor.RecordEarlyResetDecision(observation, "Excluded", "NoPreviousSuccess");
            successes++;
        };
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(successes == 1 && monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Codex) is
            { IsRefreshing: false, Failure: null, ContinuityId: 1 }, "Optional diagnostic failure cannot change polling, continuity or success delivery");
        check(Directory.Exists(log.LogPath), "An incompatible diagnostic target is preserved rather than overwritten");
        await monitor.StopAsync();
    }

    private static async Task UndeliveredObservationAsync(string directory, Action<bool, string> check)
    {
        for (int kind = 0; kind < 3; kind++)
        {
            var log = new QuotaEarlyResetDiagnosticLog(Path.Combine(directory, "host-decision-" + kind));
            using var monitor = new AccountQuotaMonitor(new Client((provider, _) => Task.FromResult(Weekly(provider, 17, Now.AddDays(4)))),
                utcNow: () => Now, earlyResetDiagnosticLog: log);
            if (kind == 1) monitor.Succeeded += _ => throw new InvalidOperationException("Synthetic unavailable host");
            if (kind == 2) monitor.Succeeded += _ => { }; // Dispatched host has not yet supplied its decision.
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Claude);
            check(Entries(log) is [{ Succeeded: true, Outcome: "Excluded" } row]
                && row.Reason == (kind == 2 ? "NotEvaluated" : "HostUnavailable"),
                "A missing/throwing host has a final exclusion, while a successfully dispatched callback may still be pending");
            await monitor.StopAsync();
        }
    }

    private sealed class Client(Func<QuotaProvider, CancellationToken, Task<QuotaReading>> handler) : IAccountQuotaClient
    {
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) => handler(provider, cancellationToken);
    }
}
