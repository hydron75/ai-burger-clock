using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

internal static class QuotaSourceContractTests
{
    internal static async Task<int> RunAsync(string directory)
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            count++;
            if (!condition) throw new InvalidOperationException("Quota source contract: " + label);
        }

        var now = GeminiUsagePageTests.Now;
        const QuotaProvider provider = QuotaProvider.Gemini;
        var reading = GeminiUsagePage.Parse(new(GeminiUsagePage.Url, GeminiUsagePageTests.English), now, TimeZoneInfo.Utc).Reading!;
        var store = new UsageStore(Path.Combine(directory, "quota-source-contract", "test.db"));
        var cache = QuotaCacheAdapter.ForGeminiWeb(store);
        await cache.WriteAsync(reading, now, [], default);
        var source = new GeminiWebQuotaSource(new Reader(), store);

        using var monitor = new AccountQuotaMonitor([(source, QuotaSourceMode.Off)], store, () => now);
        bool rejected = false;
        try { await monitor.ClearCacheAsync(provider); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && await cache.ReadAsync(default) is not null, "a startup off state alone cannot delete a cache");

        monitor.SetMode(provider, QuotaSourceMode.Active);
        rejected = false;
        try { await monitor.ClearCacheAsync(provider); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && await cache.ReadAsync(default) is not null, "an active source cannot delete a cache");

        monitor.SetMode(provider, QuotaSourceMode.Off);
        bool canceled = false;
        try { await monitor.ClearCacheAsync(provider, new CancellationToken(canceled: true)); }
        catch (OperationCanceledException) { canceled = true; }
        Check(canceled && await source.Cache.ReadAsync(default) is null && await cache.ReadAsync(default) is null,
            "a pre-canceled clear leaves a deletion for the same adapter's next read");
        await cache.WriteAsync(reading, now, [], default);
        await monitor.ClearCacheAsync(provider);
        Check(await cache.ReadAsync(default) is null && monitor.Snapshot().Single().Mode == QuotaSourceMode.Off,
            "an explicit off generation clears only its adapter without starting the monitor");

        await CheckFailedDeletionAsync(directory, reading, now, Check);
        await CheckClaudeScopesAsync(directory, now, Check);
        await CheckCanceledDeletionAsync(directory, reading, now, Check);

        var retry = new FixedSchedule(TimeSpan.FromMinutes(15), stopOnLoginRequired: false)
            .Next(now, null, new(QuotaFailureKind.LoginRequired, "synthetic.login"), 1, []);
        Check(retry is { Reason: QuotaCheckReason.FailureRetry, SelectedResetUtc: null } &&
            retry.NextCheckUtc == now.AddMinutes(15),
            "a fixed retry without a stop condition keeps its deadline without a reset anchor");

        foreach (var cliProvider in QuotaProviders.All.Where(QuotaNames.HasCliRoute))
        {
            var cliSource = new CliQuotaSource(cliProvider, new Client(now), null);
            using var cli = new AccountQuotaMonitor([(cliSource, QuotaSourceMode.Active)], utcNow: () => now);
            rejected = false;
            try { cli.SetMode(cliProvider, QuotaSourceMode.Off); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && cli.Snapshot().Single().Mode == QuotaSourceMode.Active,
                "the CLI route rejects SetMode without changing its state");
        }

        AccountQuotaMonitor? duringCompletion = null;
        int timestamps = 0, published = 0;
        var codex = new CliQuotaSource(QuotaProvider.Codex, new Client(now), null);
        var switchable = new FixtureSource(codex, codex.Traits with { CanSetMode = true });
        using var completing = duringCompletion = new AccountQuotaMonitor(
            [(switchable, QuotaSourceMode.Active)],
            utcNow: () =>
            {
                // Attempt start, validation, result time, then diagnostic time.
                if (++timestamps == 4) duringCompletion!.SetMode(QuotaProvider.Codex, QuotaSourceMode.Off);
                return now;
            },
            earlyResetDiagnosticLog: new(Path.Combine(directory, "quota-source-contract", "completion-log")));
        completing.Succeeded += _ => published++;
        await completing.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        Check(published == 0 && completing.Snapshot().Single() is { Mode: QuotaSourceMode.Off, Reading: null },
            "switching mode during completion cannot publish a discarded generation");

        var claude = new CliQuotaSource(QuotaProvider.Claude, new Client(now), null);
        var dependency = new FixtureSource(claude, claude.Traits)
        {
            Read = _ => Task.FromResult(QuotaReadResult.Failed(new(QuotaFailureKind.LoginRequired, "synthetic.login")))
        };
        var dependent = new FixtureSource(codex, codex.Traits with { DependsOn = QuotaProvider.Claude, DueCheckBeforeRead = true });
        using var linked = new AccountQuotaMonitor(
            [(dependent, QuotaSourceMode.Active), (dependency, QuotaSourceMode.Active)], utcNow: () => now);
        await linked.RefreshSourceIfDueAsync(QuotaProvider.Claude);
        QuotaState DependentState() => linked.Snapshot().Single(state => state.Provider == QuotaProvider.Codex);
        var initial = DependentState();
        await linked.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        Check(DependentState() == initial, "the configured dependency defers a read without mutating its state");
        dependency.Read = _ => Task.FromResult(QuotaReadResult.Failed(new(QuotaFailureKind.FormatChanged, "synthetic.format")));
        await linked.RefreshSourceIfDueAsync(QuotaProvider.Claude);
        now = now.AddMinutes(5);
        await linked.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        Check(DependentState().Reading is not null, "a dependency failure other than login required does not defer");

        var readingStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellable = new FixtureSource(codex, codex.Traits with
        {
            CancelLifetimeAsynchronously = true, StickyManualRefresh = false, Timeout = null, EmitsObservations = false
        })
        {
            Read = async token =>
            {
                using var registration = token.Register(() =>
                {
                    cancellationEntered.TrySetResult();
                    release.Task.GetAwaiter().GetResult();
                });
                readingStarted.TrySetResult();
                await release.Task;
                token.ThrowIfCancellationRequested();
                throw new InvalidOperationException("The synthetic read expected cancellation.");
            }
        };
        using var shutdown = new AccountQuotaMonitor([(cancellable, QuotaSourceMode.Active)], utcNow: () => now);
        var read = shutdown.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        var limit = TimeSpan.FromSeconds(5);
        try
        {
            await readingStarted.Task.WaitAsync(limit);
            var dispose = Task.Run(shutdown.Dispose);
            await cancellationEntered.Task.WaitAsync(limit);
            await dispose.WaitAsync(limit);
            Check(!read.IsCompleted, "non-sticky source lifetime cancellation does not block Dispose");
        }
        finally
        {
            release.TrySetResult();
            await read.WaitAsync(limit);
        }
        return count;
    }

    private sealed class FixtureSource(IQuotaSource source, QuotaSourceTraits traits) : IQuotaSource
    {
        public QuotaProvider Provider => source.Provider;
        public QuotaSourceTraits Traits => traits;
        public IQuotaCacheAdapter Cache => source.Cache;
        internal Func<CancellationToken, Task<QuotaReadResult>>? Read { get; set; }
        public Task<QuotaReadResult> ReadAsync(Func<DateTimeOffset> utcNow, TimeZoneInfo zone, CancellationToken cancellationToken) =>
            Read?.Invoke(cancellationToken) ?? source.ReadAsync(utcNow, zone, cancellationToken);
    }

    private static async Task CheckClaudeScopesAsync(string directory, DateTimeOffset now, Action<bool, string> check)
    {
        static string Row(string? model, string? surface = null) => System.Text.Json.JsonSerializer.Serialize(new
        {
            kind = "weekly_scoped", percent = 1,
            scope = new { model = model is null ? null : new { display_name = model }, surface }
        });
        static QuotaReading Parse(params string[] rows) => AccountQuotaParsers.ParseClaude(
            "{\"usage_report\":{\"rate_limits\":{\"limits\":[" + string.Join(",", rows) + "]}}}");

        string prefix = new('a', 80);
        string[] rows = [
            Row("Fable"), Row("Fable", "claude_code"), Row("web"), Row(prefix),
            Row(null, "web"), Row("Fable / claude_code"), Row(prefix + "x"), Row(prefix + "y"),
            Row("Fable\n"), Row(" Fable"), Row("Fable "), Row("Fable ", "claude_code"),
            Row("Fable", " claude_code"), Row("Fable", "a/b"), Row("Fable / a", "b"), Row("Fable", "a / b"),
            Row("a/b"), Row(null, "a/b"), Row("a/", "bc"), Row("a/b", "c")
        ];
        var reading = Parse(rows);
        var windows = reading.Windows;
        const string hashed = "weekly_scoped#";
        check(windows.Take(4).Select(w => w.Id).SequenceEqual(["weekly_scoped:Fable", "weekly_scoped:Fable / claude_code",
            "weekly_scoped:web", "weekly_scoped:" + prefix]), "plain Claude IDs stay byte-for-byte unchanged");
        check(windows.Count == rows.Length && windows.Select(w => w.Id).Distinct().Count() == rows.Length &&
            windows.Skip(4).All(w => w.Id.StartsWith(hashed, StringComparison.Ordinal) && w.Id.Length == hashed.Length + 64 &&
                w.Id.Skip(hashed.Length).All(char.IsAsciiHexDigitLower)), "ambiguous scopes have distinct SHA-256 IDs");
        check(windows[4].Label == windows[2].Label && windows[5].Label == windows[1].Label &&
            windows[6].Label == windows[7].Label && windows[8].Label == windows[0].Label &&
            Parse(rows.Reverse().ToArray()).Windows.Reverse().SequenceEqual(windows),
            "Claude display labels stay short and IDs are independent of row order");
        bool rejected = false;
        try { Parse(rows[4], rows[4]); }
        catch (InvalidDataException) { rejected = true; }
        check(rejected, "an exact duplicate scoped limit still rejects the report");

        const QuotaProvider provider = QuotaProvider.Claude;
        string path = Path.Combine(directory, "claude-scopes.db");
        QuotaCacheAdapter Cache() => QuotaCacheAdapter.ForCli(new UsageStore(path), provider);
        await Cache().WriteAsync(reading, now, [], default);
        check((await Cache().ReadAsync(default))?.Reading.Windows.SequenceEqual(windows) == true,
            "Claude IDs and labels survive SQLite round-trip");

        var old = new QuotaReading(provider, [windows[4] with { Id = "weekly_scoped:web", UsedPercent = 100, ResetsAtUtc = now.AddDays(2) }]);
        var current = new QuotaReading(provider, [windows[4] with { ResetsAtUtc = now.AddDays(7) }]);
        var next = new QuotaObservation(provider, 2, now.AddMinutes(1), current, 1, new(old, now, 1));
        var recovery = new QuotaRecoveryNotifications();
        recovery.Observe(new(provider, 1, now, old, 1), true);
        check(recovery.Observe(next, true) is null &&
            new QuotaEarlyResetNotifications().Evaluate(next, true) is { Alert: null, Reason: "WindowSetChanged" },
            "changing a legacy scope ID cannot announce recovery or early reset");
    }

    private static async Task CheckCanceledDeletionAsync(string directory, QuotaReading reading, DateTimeOffset now,
        Action<bool, string> check)
    {
        string path = Path.Combine(directory, "quota-canceled-clear.db");
        string marker = path + "." + QuotaCacheAdapter.GeminiWebKey + ".delete-pending";
        var store = new UsageStore(path);
        QuotaCacheAdapter Restarted() => QuotaCacheAdapter.ForGeminiWeb(new UsageStore(path));
        var gate = store.OperationGateForTest;
        foreach (string scenario in new[] { "restart", "same adapter", "new write", "canceled write", "failed write", "existing marker", "early exit" })
        {
            var cache = QuotaCacheAdapter.ForGeminiWeb(store);
            await cache.WriteAsync(reading, now, [], default);
            if (scenario == "existing marker") File.WriteAllText(marker, "");
            using var writeToken = new CancellationTokenSource();
            using var clearToken = new CancellationTokenSource();
            await gate.WaitAsync();
            Task write;
            try
            {
                var value = scenario == "failed write" ? reading with { Windows = [] } : reading;
                write = cache.WriteAsync(value, now.AddMinutes(1), [], writeToken.Token);
                Task clear = cache.DeleteAsync(clearToken.Token);
                clearToken.Cancel();
                check(await QuotaP0Harness.CancelledAsync(clear) && !write.IsCompleted,
                    scenario + ": a queued clear reports cancellation without waiting for SQLite");
                if (scenario == "canceled write") writeToken.Cancel();
                if (scenario == "early exit")
                {
                    await Task.Run(cache.SaveMissedDeletion).WaitAsync(QuotaP0Harness.Limit);
                    check(File.Exists(marker), "exit writes a marker without waiting for the earlier write");
                }
            }
            finally { gate.Release(); }
            if (scenario == "canceled write")
                check(await QuotaP0Harness.CancelledAsync(write), "the preceding write was canceled");
            else if (scenario == "failed write")
            {
                bool failed = false;
                try { await write; }
                catch (InvalidDataException) { failed = true; }
                check(failed, "the preceding write failed validation");
            }
            else await write;
            if (scenario == "same adapter")
                check(await cache.ReadAsync(default) is null && await store.ReadGeminiWebQuotaAsync() is null,
                    "the next read finishes a queued deletion without an exit marker");
            if (scenario == "new write") await cache.WriteAsync(reading, now.AddMinutes(2), [], default);
            if (scenario is not ("existing marker" or "early exit")) cache.SaveMissedDeletion();
            if (scenario == "restart")
                check(await store.ReadGeminiWebQuotaAsync() is not null, "saving a missed deletion touches only the marker");
            check(File.Exists(marker) == (scenario is not ("same adapter" or "new write")) &&
                (await Restarted().ReadAsync(default))?.SuccessfulAtUtc == (scenario == "new write" ? now.AddMinutes(2) : null)
                && !File.Exists(marker), scenario + ": only a later successful write survives a canceled clear");
        }

        var marked = QuotaCacheAdapter.ForGeminiWeb(store);
        await marked.WriteAsync(reading, now, [], default);
        using var token = new CancellationTokenSource();
        await gate.WaitAsync();
        try
        {
            var clear = marked.DeleteAsync(token.Token);
            await MonitorTests.WaitUntilAsync(() => File.Exists(marker));
            token.Cancel();
            check(await QuotaP0Harness.CancelledAsync(clear) && File.Exists(marker),
                "cancellation during SQLite deletion retains the marker");
        }
        finally { gate.Release(); }
        check(await Restarted().ReadAsync(default) is null && !File.Exists(marker), "restart honors a marker created before cancellation");
    }

    private static async Task CheckFailedDeletionAsync(string directory, QuotaReading reading, DateTimeOffset now,
        Action<bool, string> check)
    {
        string path = Path.Combine(directory, "quota-failed-deletion", "test.db");
        string marker = path + "." + QuotaCacheAdapter.GeminiWebKey + ".delete-pending";
        QuotaCacheAdapter Restarted() => QuotaCacheAdapter.ForGeminiWeb(new UsageStore(path) { BusyTimeoutSeconds = 1 });
        async Task<bool> FailsAsync(Task work)
        {
            try { await work; return false; }
            catch (SqliteException) { return true; }
        }

        var cache = Restarted();
        check(await cache.ReadAsync(default) is null, "a new database has neither a cache nor a marker");
        await cache.WriteAsync(reading, now, [], default);
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        void Execute(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        Execute("CREATE TRIGGER reject_delete BEFORE DELETE ON AppMetadata BEGIN SELECT RAISE(ABORT, 'synthetic'); END;");
        check(await FailsAsync(cache.DeleteAsync(default)) && File.Exists(marker), "a failed deletion is reported and marked");
        check(await FailsAsync(Restarted().ReadAsync(default)) && File.Exists(marker),
            "a marked cache is not restored while its deletion still fails");
        Execute("DROP TRIGGER reject_delete");
        check(await Restarted().ReadAsync(default) is null && !File.Exists(marker) &&
            await new UsageStore(path).ReadGeminiWebQuotaAsync() is null, "the next start finishes the deletion");

        await cache.WriteAsync(reading, now, [], default);
        Execute("CREATE TRIGGER reject_delete BEFORE DELETE ON AppMetadata BEGIN SELECT RAISE(ABORT, 'synthetic'); END;");
        check(await FailsAsync(cache.DeleteAsync(default)), "a second deletion fails");
        await cache.WriteAsync(reading, now.AddMinutes(1), [], default);
        check(!File.Exists(marker) && (await Restarted().ReadAsync(default))?.SuccessfulAtUtc == now.AddMinutes(1),
            "a newer saved reading is restored");
        Execute("DROP TRIGGER reject_delete");

        // The marker exists while SQLite still refuses the deletion.
        Execute("BEGIN IMMEDIATE");
        Task locked = QuotaCacheAdapter.ForGeminiWeb(new UsageStore(path) { BusyTimeoutSeconds = 30 }).DeleteAsync(default);
        for (int i = 0; i < 500 && !File.Exists(marker); i++) await Task.Delay(10);
        check(File.Exists(marker) && !locked.IsCompleted, "the marker is written before the deletion");
        Execute("COMMIT");
        await locked;
        check(!File.Exists(marker), "a finished deletion clears its marker");

        // Neither the marker nor the deletion can be saved: a normal exit writes the marker.
        foreach (bool replaced in new[] { false, true })
        {
            var store = new UsageStore(path) { BusyTimeoutSeconds = 1 };
            var source = new GeminiWebQuotaSource(new Reader(), store);
            await source.Cache.WriteAsync(reading, now, [], default);
            using var monitor = new AccountQuotaMonitor([(source, QuotaSourceMode.Active)], store, () => now);
            monitor.SetMode(QuotaProvider.Gemini, QuotaSourceMode.Off);
            Execute("CREATE TRIGGER reject_delete BEFORE DELETE ON AppMetadata BEGIN SELECT RAISE(ABORT, 'synthetic'); END;");
            Directory.CreateDirectory(marker);
            check(await FailsAsync(monitor.ClearCacheAsync(QuotaProvider.Gemini)), "a double failure is reported");
            bool unknown = false;
            try { await Restarted().ReadAsync(default); }
            catch (IOException) { unknown = true; }
            check(unknown && await store.ReadGeminiWebQuotaAsync() is not null, "a directory at the marker path blocks the restore");
            Directory.Delete(marker);
            check(await FailsAsync(source.Cache.ReadAsync(default)),
                "a sign-in before monitor startup cannot restore a cache still awaiting deletion");
            if (replaced) await source.Cache.WriteAsync(reading, now.AddMinutes(1), [], default);
            await monitor.StopAsync();
            Execute("DROP TRIGGER reject_delete");
            check(File.Exists(marker) != replaced &&
                (await Restarted().ReadAsync(default))?.SuccessfulAtUtc == (replaced ? now.AddMinutes(1) : null),
                "a normal exit marks only a deletion that is still needed");
        }

        // A write that was accepted first must not undo a later deletion, and the other way round.
        Execute("BEGIN IMMEDIATE");
        Task write = cache.WriteAsync(reading, now, [], default), delete = cache.DeleteAsync(default);
        Execute("COMMIT");
        await Task.WhenAll(write, delete);
        check(await Restarted().ReadAsync(default) is null && !File.Exists(marker), "a deletion after a write wins");
        Execute("BEGIN IMMEDIATE");
        delete = cache.DeleteAsync(default);
        write = cache.WriteAsync(reading, now, [], default);
        Execute("COMMIT");
        await Task.WhenAll(write, delete);
        check(await Restarted().ReadAsync(default) is not null && !File.Exists(marker), "a write after a deletion wins");
    }

    private sealed class Reader : IGeminiUsagePageReader
    {
        public Task<GeminiUsagePageLoad> LoadAsync(string url, string script, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No web read is expected during mode/cache setup.");
    }

    private sealed class Client(DateTimeOffset now) : IAccountQuotaClient
    {
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) =>
            Task.FromResult(new QuotaReading(provider, [new("test-window", "합성", 15, now.AddHours(2), 300)]));
    }
}
