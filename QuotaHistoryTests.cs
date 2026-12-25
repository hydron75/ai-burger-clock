using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

internal static class QuotaHistoryTests
{
    private static readonly DateTimeOffset Epoch = new(2032, 3, 5, 20, 0, 0, TimeSpan.Zero);
    private static readonly QuotaWindow Window = new("synthetic:weekly", "합성 주간", 36.5, Epoch.AddDays(6), 10080);

    internal static async Task<int> RunAsync(string directory)
    {
        int count = 0;
        void Check(bool passed, string name)
        {
            if (!passed) throw new InvalidOperationException("Quota history: " + name);
            count++;
        }

        Check(QuotaHistory.Providers.SequenceEqual([QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Gemini, QuotaProvider.Antigravity]),
            "explicit recording scope excludes xAI");
        DecisionTests(Check);
        await StorageTestsAsync(directory, Check);
        await RepeatedCycleTestsAsync(directory, Check);
        await ApproximateCycleTestsAsync(directory, Check);
        await MonitorTestsAsync(directory, Check);
        CsvTests(Check);
        return count;
    }

    private static void DecisionTests(Action<bool, string> check)
    {
        const QuotaProvider provider = QuotaProvider.Codex;
        int? exact = new QuotaHistorySample(new(provider, [Window]), Epoch, false).ResetPrecisionFor(Window.Id);
        var approximate = new QuotaHistorySample(new(QuotaProvider.Antigravity, [Window]), Epoch, true);
        int? minimum = approximate.ResetPrecisionFor(Window.Id);
        var day = (approximate with { ResetPrecisionMinutes = new Dictionary<string, int> { [Window.Id] = 1440 } })
            .ResetPrecisionFor(Window.Id);
        check(QuotaHistory.ResetTolerance(exact, null) == TimeSpan.FromMinutes(2) &&
            QuotaHistory.ResetTolerance(minimum, null) == TimeSpan.FromHours(2) &&
            QuotaHistory.ResetTolerance(day, null) == TimeSpan.FromDays(1) &&
            QuotaHistory.ResetTolerance(null, day) == TimeSpan.FromDays(1),
            "exact, approximate floor and coarser reported precision");
        var first = (QuotaHistory.Apply(null, provider, Window, Epoch, exact)).Open!;
        check(first is { Samples: 1, MaxUsedPercent: 36.5, LastUsedPercent: 36.5, ClosedAtUtc: null } &&
            first.FirstSeenUtc == Epoch && first.LastSeenUtc == Epoch && first.CycleResetUtc == Window.ResetsAtUtc,
            "positive reading opens one cycle");
        foreach (var precision in new[] { exact, minimum, day })
        {
            TimeSpan margin = QuotaHistory.ResetTolerance(null, precision);
            foreach (int sign in new[] { -1, 1 })
            {
                var reset = first.CycleResetUtc + sign * margin;
                var (_, same) = QuotaHistory.Apply(first, provider, Window with { ResetsAtUtc = reset, UsedPercent = 51 },
                    Epoch.AddMinutes(1), precision);
                check(same is { Samples: 2, MaxUsedPercent: 51 } && same.CycleResetUtc == first.CycleResetUtc,
                    "boundary in either direction samples the immutable cycle");
            }
            var newer = Window with { ResetsAtUtc = first.CycleResetUtc + margin + TimeSpan.FromTicks(1) };
            var (closed, opened) = QuotaHistory.Apply(first, provider, newer, first.CycleResetUtc.AddMinutes(-15), precision);
            check(closed is { EndedEarly: true, Samples: 1 } && opened is { Samples: 1 } &&
                closed.ClosedAtUtc == opened.FirstSeenUtc && opened.CycleResetUtc == newer.ResetsAtUtc,
                "a later reset outside tolerance closes the old cycle and marks the fifteen-minute boundary early");
            check(QuotaHistory.Apply(first, provider,
                Window with { ResetsAtUtc = first.CycleResetUtc - margin - TimeSpan.FromTicks(1) },
                Epoch.AddMinutes(1), precision) == (null, null), "earlier reset outside tolerance cannot rewind a cycle");
        }

        var later = Window with { ResetsAtUtc = first.CycleResetUtc.AddDays(7) };
        check(QuotaHistory.Apply(first, provider, later, first.CycleResetUtc.AddMinutes(-15).AddTicks(1), exact)
            .Closed is { EndedEarly: false }, "just inside the normal reset period is not early");
        check(QuotaHistory.Apply(first, provider, later, Epoch.AddTicks(-1), exact) == (null, null),
            "out-of-order read time cannot rewind observed values");
        foreach (var unused in new[] { Window with { UsedPercent = 0 }, Window with { ResetsAtUtc = null } })
            check(QuotaHistory.Apply(null, provider, unused, Epoch, exact) == (null, null),
                "no record is opened for zero use or missing reset");
        var (_, zero) = QuotaHistory.Apply(first, provider, Window with { ResetsAtUtc = null, UsedPercent = 0 }, Epoch, exact);
        check(zero is { Samples: 2, MaxUsedPercent: 36.5, LastUsedPercent: 0 } && zero.CycleResetUtc == first.CycleResetUtc,
            "a missing reset samples only an already open cycle");
        var (ended, idle) = QuotaHistory.Apply(first, provider, later with { UsedPercent = 0 }, Epoch, exact);
        check(ended is not null && idle is null, "rollover to an unused window closes without opening an idle cycle");
        check(QuotaHistory.Apply(ended, provider, Window, Epoch.AddMinutes(1), exact) == (null, null),
            "a stale reading cannot reopen a closed cycle");

        var session = Window with { Id = "session", WindowMinutes = 300, ResetsAtUtc = Epoch.AddHours(1) };
        var firstSession = QuotaHistory.Apply(null, QuotaProvider.Claude, session, Epoch, exact).Open!;
        var missing = session with { ResetsAtUtc = null, UsedPercent = 0 };
        var (_, beforeReset) = QuotaHistory.Apply(firstSession, QuotaProvider.Claude, missing, Epoch.AddMinutes(59), exact);
        check(beforeReset is { Samples: 2, LastUsedPercent: 0, ClosedAtUtc: null },
            "a missing reset before a Claude session ends is still counted");
        var sessionCutoff = firstSession.CycleResetUtc.AddMinutes(2);
        check(QuotaHistory.Apply(firstSession, QuotaProvider.Claude, missing, sessionCutoff, exact).Open is { Samples: 2 },
            "exact tolerance includes its boundary");
        var closeAt = sessionCutoff.AddTicks(1);
        var (closedSession, noNewSession) = QuotaHistory.Apply(firstSession, QuotaProvider.Claude, missing, closeAt, exact);
        check(closedSession == firstSession with { ClosedAtUtc = closeAt } && noNewSession is null,
            "a null reset after a Claude session closes without replacing last usage, sample time or count");
        check(QuotaHistory.Apply(firstSession, QuotaProvider.Claude, session, closeAt, exact) == (closedSession, null),
            "repeating an elapsed reset does not reopen it");
        var nextSession = session with { ResetsAtUtc = Epoch.AddHours(6), UsedPercent = 0 };
        check(QuotaHistory.Apply(closedSession, QuotaProvider.Claude, nextSession, closeAt.AddMinutes(1), exact) == (null, null),
            "an unused next window does not open a row");
        var (_, nextUsed) = QuotaHistory.Apply(closedSession, QuotaProvider.Claude,
            nextSession with { UsedPercent = 5 }, closeAt.AddMinutes(2), exact);
        check(nextUsed is { Samples: 1, MaxUsedPercent: 5 } && nextUsed.CycleResetUtc == nextSession.ResetsAtUtc,
            "a later positive reading opens a new session");

        var firstEstimated = QuotaHistory.Apply(null, QuotaProvider.Antigravity, Window, Epoch, day).Open!;
        var estimatedCutoff = firstEstimated.CycleResetUtc.AddDays(1);
        var missingEstimate = Window with { ResetsAtUtc = null, UsedPercent = 0 };
        check(QuotaHistory.Apply(firstEstimated, QuotaProvider.Antigravity, missingEstimate, estimatedCutoff, minimum)
            .Open is { Samples: 2 }, "the original estimate precision still applies when the current reset is missing");
        var estimatedCloseAt = estimatedCutoff.AddTicks(1);
        check(QuotaHistory.Apply(firstEstimated, QuotaProvider.Antigravity, missingEstimate, estimatedCloseAt, minimum) ==
            (firstEstimated with { ClosedAtUtc = estimatedCloseAt }, null),
            "after the estimated reset plus tolerance a null response only closes the cycle");
    }

    private static async Task StorageTestsAsync(string directory, Action<bool, string> check)
    {
        var store = new UsageStore(Path.Combine(directory, "history-store.db"));
        await store.InitializeAsync();
        var before = await store.GetHolidayAdjustmentAsync();
        var usage = UsageMeasurementFactory.Capture(ProviderKind.OpenAI, UsageEventType.Success, AgentSchedule.GetSnapshot(Epoch),
            new ProviderStatus(ProviderKind.OpenAI, OfficialStatus.Operational, Epoch, Epoch, ""), "0.0.0-synthetic");
        await store.AddUsageAsync(usage);
        check((await store.ReadQuotaCyclesAsync(Epoch)).Count == 0 && TableCount(store) == 0, "read-only export never creates the optional table");
        await store.RecordQuotaHistoryAsync(new(new(QuotaProvider.Xai, [Window]), Epoch, false));
        await store.RecordQuotaHistoryAsync(new(new(QuotaProvider.Codex, [Window with { UsedPercent = 0 }]), Epoch, false));
        check(TableCount(store) == 0, "ignored provider and unused windows do not create the optional table");
        var model = Window with { Id = "synthetic:model-weekly", Label = "합성 모델 주간", UsedPercent = 14 };
        var first = new QuotaHistorySample(new(QuotaProvider.Codex, [Window, model]), Epoch, false);
        await store.RecordQuotaHistoryAsync(first);
        var reopened = new UsageStore(store.DatabasePath);
        var sampled = Epoch.AddMinutes(1);
        await reopened.RecordQuotaHistoryAsync(new(new(QuotaProvider.Codex,
            [Window with { UsedPercent = 71, ResetsAtUtc = Window.ResetsAtUtc!.Value.AddMinutes(2) },
                model with { UsedPercent = 0, ResetsAtUtc = null }]), sampled, false));
        await reopened.RecordQuotaHistoryAsync(new(new(QuotaProvider.Claude, [Window]), sampled, false));
        var rows = await store.ReadQuotaCyclesAsync(sampled);
        check(rows.Count == 3 && TableCount(store) == 1 && rows.Select(row => (row.Provider, row.WindowId)).Distinct().Count() == 3,
            "provider, model ID and cycle identity survive reopening the database");
        var weekly = rows.Single(row => row.Provider == QuotaProvider.Codex && row.WindowId == Window.Id);
        check(weekly is { LastUsedPercent: 71, MaxUsedPercent: 71, Samples: 2 } && weekly.FirstSeenUtc == Epoch &&
            weekly.LastSeenUtc == sampled && weekly.CycleResetUtc == Window.ResetsAtUtc, "persisted same-cycle maximum, last sample and anchor");
        check(rows.Single(row => row.WindowId == model.Id) is { MaxUsedPercent: 14, LastUsedPercent: 0, Samples: 2 },
            "model-specific weekly window remains independent and samples an absent reset");

        var advanced = Window with { ResetsAtUtc = Window.ResetsAtUtc!.Value.AddDays(7), UsedPercent = 5 };
        var second = new QuotaHistorySample(new(QuotaProvider.Codex, [advanced]), sampled.AddMinutes(1), false);
        await store.RecordQuotaHistoryAsync(second);
        rows = await store.ReadQuotaCyclesAsync(second.SeenAtUtc);
        check(rows.Count == 4 && rows.Single(row => row.ClosedAtUtc is not null) is { EndedEarly: true, Samples: 2 } closed &&
            closed.ClosedAtUtc == second.SeenAtUtc, "close and insert are committed in one snapshot");
        var edge = second.SeenAtUtc.AddDays(400);
        var unused = second with { Reading = new(QuotaProvider.Codex, [new("unused", "미사용", 0, null)]) };
        await store.RecordQuotaHistoryAsync(unused with { SeenAtUtc = edge });
        check((await store.ReadQuotaCyclesAsync(edge)).Count == 4, "the record remains at the exact retention boundary");
        var expired = edge.AddTicks(1);
        check((await store.ReadQuotaCyclesAsync(expired)).Count == 3, "export excludes expired rows before the next write");
        await store.RecordQuotaHistoryAsync(unused with { SeenAtUtc = expired });
        check(Scalar(store, "SELECT COUNT(*) FROM QuotaCycles WHERE ClosedAtUtc IS NOT NULL;") == 0 &&
            (await store.ReadQuotaCyclesAsync(expired)).Count == 3, "write physically deletes only closed rows older than 400 days");
        check(Scalar(store, "SELECT Value FROM AppMetadata WHERE Key='SchemaVersion';") == UsageStore.SchemaVersion &&
            before == await store.GetHolidayAdjustmentAsync(), "existing schema version and settings are unchanged");
        check((await store.ReadUsageAsync(null)).SequenceEqual([usage]), "existing usage measurements survive recording and pruning");
    }

    private static async Task RepeatedCycleTestsAsync(string directory, Action<bool, string> check)
    {
        string path = Path.Combine(directory, "history-repeated.db");
        for (int week = 0; week < 3; week++)
        {
            var window = Window with { ResetsAtUtc = Window.ResetsAtUtc!.Value.AddDays(7 * week), UsedPercent = 10 + week };
            await new UsageStore(path).RecordQuotaHistoryAsync(
                new(new(QuotaProvider.Codex, [window]), Epoch.AddDays(7 * week), false));
        }
        var rows = (await new UsageStore(path).ReadQuotaCyclesAsync(Epoch.AddDays(14))).OrderBy(row => row.CycleResetUtc).ToArray();
        check(rows.Length == 3 && rows.All(row => row.Samples == 1) &&
            rows[0].ClosedAtUtc == Epoch.AddDays(7) && rows[1].ClosedAtUtc == Epoch.AddDays(14) && rows[2].ClosedAtUtc is null,
            "each new weekly cycle closes the latest stored cycle, not an older one");
    }

    private static async Task ApproximateCycleTestsAsync(string directory, Action<bool, string> check)
    {
        string path = Path.Combine(directory, "history-approximate.db");
        QuotaHistorySample Read(DateTimeOffset seen, TimeSpan duration, int precision)
        {
            var weekly = AntigravityUsageTests.Reading(seen).Windows[1] with { ResetsAtUtc = seen + duration };
            return new(new(QuotaProvider.Antigravity, [weekly]), seen, true, new Dictionary<string, int> { [weekly.Id] = precision });
        }
        var coarse = Read(Epoch, TimeSpan.FromDays(2.5), 1440);
        await new UsageStore(path).RecordQuotaHistoryAsync(coarse);
        var restarted = new UsageStore(path);
        var earlier = Read(Epoch.AddMinutes(30), TimeSpan.FromHours(51.5), 60);
        var later = Read(Epoch.AddHours(1), TimeSpan.FromHours(68.5), 60);
        await restarted.RecordQuotaHistoryAsync(earlier);
        await restarted.RecordQuotaHistoryAsync(later);
        var same = (await restarted.ReadQuotaCyclesAsync(later.SeenAtUtc)).Single();
        check(same is { Samples: 3, FirstResetPrecisionMinutes: 1440, EndedEarly: false, ClosedAtUtc: null } &&
            same.CycleResetUtc == coarse.Reading.Windows[0].ResetsAtUtc &&
            same.LastSeenUtc == later.SeenAtUtc, "after reopening, finer estimates on either side keep the original daily-precision cycle");
        var next = Read(Epoch.AddMinutes(90), TimeSpan.FromHours(99.5), 60);
        var exact = AntigravityUsageTests.Reading(Epoch).Windows[1] with
        {
            ResetsAtUtc = coarse.Reading.Windows[0].ResetsAtUtc!.Value.AddHours(3)
        };
        await restarted.RecordQuotaHistoryAsync(new(new(QuotaProvider.Antigravity, [exact]), Epoch.AddMinutes(85), false));
        check((await restarted.ReadQuotaCyclesAsync(Epoch.AddMinutes(85))).Single() is { Samples: 4, ClosedAtUtc: null },
            "the CLI weekly bucket continues the same stored cycle by row ID and the old estimate tolerance");
        await restarted.RecordQuotaHistoryAsync(next);
        var rows = await restarted.ReadQuotaCyclesAsync(next.SeenAtUtc);
        check(rows.Count == 2 && rows[0] is { EndedEarly: true, Samples: 4 } &&
            rows[1] is { FirstResetPrecisionMinutes: 60, Samples: 1, ClosedAtUtc: null },
            "an advance beyond both precision margins still closes the earlier cycle");
    }

    private static async Task MonitorTestsAsync(string directory, Action<bool, string> check)
    {
        var store = new UsageStore(Path.Combine(directory, "history-monitor.db"));
        using (var absent = new AccountQuotaMonitor(new Client(), store, () => Epoch))
            await absent.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(TableCount(store) == 0, "host with no recorder completes live reads and leaves the database without the table");

        var client = new Client();
        var gemini = new GeminiReader();
        var sink = new Sink();
        DateTimeOffset now = GeminiUsagePageTests.Now;
        using var monitor = new AccountQuotaMonitor(AccountQuotaMonitor.CreateSources(client, store, gemini, true),
            store, () => now, zone: TimeZoneInfo.Utc, historyRecorder: sink);
        sink.OnRecord = sample => check(monitor.Snapshot().Single(s => s.Provider == sample.Reading.Provider).CheckedAtUtc == sample.SeenAtUtc,
            "recording sees the committed live state");
        foreach (var provider in QuotaProviders.All)
            await monitor.RefreshSourceIfDueAsync(provider);
        check(sink.Samples.Select(sample => sample.Reading.Provider).SequenceEqual(QuotaHistory.Providers),
            "one live success per target, including both non-observational sources");
        var ag = sink.Samples.Single(sample => sample.Reading.Provider == QuotaProvider.Antigravity);
        check(ag.Reading.Windows.Select(window => window.Id).SequenceEqual(
                [AntigravityUsageCli.FiveHourId, AntigravityUsageCli.WeeklyId]) && !ag.ApproximateReset &&
            ag.Reading.Windows.All(window => ag.ResetPrecisionFor(window.Id) is null),
            "the recorder keeps both stable Antigravity row IDs without approximate metadata");

        client.Fail = true;
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        using var alreadyCanceled = new CancellationTokenSource();
        alreadyCanceled.Cancel();
        try { await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex, alreadyCanceled.Token); }
        catch (OperationCanceledException) { }
        check(sink.Samples.Count == 4, "failed or canceled reads make no history entry");

        client.Fail = false;
        sink.Fail = true;
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
        check(monitor.Snapshot().Single(s => s.Provider == QuotaProvider.Codex) is
            { Reading: not null, Failure: null, CacheError.Length: 0, IsPrevious: false },
            "a recording error does not change the current reading or its presentation status");

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new Client { Waiting = started };
        var startSink = new Sink();
        using (var restarted = new AccountQuotaMonitor(
            [(new CliQuotaSource(QuotaProvider.Codex, waiting, store), QuotaSourceMode.Active)],
            store, () => now, historyRecorder: startSink))
        {
            restarted.Start();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            check(restarted.Snapshot().Single() is { IsPrevious: true, Reading: not null } && startSink.Samples.Count == 0,
                "restoring the existing quota cache does not write history");
            await restarted.StopAsync();
            check(startSink.Samples.Count == 0, "canceling an in-flight read still writes nothing");
        }

        var warnings = new List<string>();
        string blocked = Path.Combine(directory, "history-no-directory");
        File.WriteAllText(blocked, "synthetic");
        await new QuotaHistoryRecorder(new UsageStore(Path.Combine(blocked, "blocked.db")), warnings.Add)
            .RecordAsync(ag, default);
        check(warnings.SequenceEqual([QuotaHistory.RecordFailed]), "persistence failure emits only the constant diagnostic");
    }

    private static void CsvTests(Action<bool, string> check)
    {
        var row = QuotaHistory.Apply(null, QuotaProvider.Codex, Window, Epoch, null).Open!;
        var current = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var marked = row with { Label = "합성, \"모델\"\n주간", WindowId = " =SYNTHETIC", ClosedAtUtc = Epoch.AddMinutes(1), EndedEarly = true };
            var csv = QuotaHistory.CreateCsv([marked, row]);
            check(csv.StartsWith(QuotaHistory.CsvHeader + "\r\n", StringComparison.Ordinal) &&
                QuotaHistory.CsvHeader.Split(',').Length == 16 && QuotaHistory.CreateCsv([]) == QuotaHistory.CsvHeader + "\r\n",
                "stable 16-column header including an empty-history export");
            check(csv.Contains("Codex,\"' =SYNTHETIC\",\"합성, \"\"모델\"\"\n주간\"", StringComparison.Ordinal),
                "text escaping preserves quotes, comma and newline and shields formulas");
            check(csv.Contains("2032-03-05T20:00:00.0000000Z,2032-03-06T05:00:00.0000000+09:00", StringComparison.Ordinal) &&
                csv.Contains(",36.5,36.5,1,true,2032-03-05T20:01:00.0000000Z,2032-03-06T05:01:00.0000000+09:00", StringComparison.Ordinal) &&
                csv.EndsWith(",36.5,36.5,1,false,,\r\n", StringComparison.Ordinal),
                "invariant precision and UTC/KST, with blanks for an open cycle");
            check(QuotaHistory.CsvEncoding.GetPreamble().SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }) &&
                QuotaHistory.CsvEncoding.GetString(QuotaHistory.CsvEncoding.GetBytes(csv)) == csv,
                "UTF-8 BOM and Korean labels survive Excel-friendly export");
        }
        finally { CultureInfo.CurrentCulture = current; }
    }

    private static long TableCount(UsageStore store) =>
        Scalar(store, "SELECT COUNT(*) FROM sqlite_schema WHERE name='QuotaCycles' AND type='table';");

    private static long Scalar(UsageStore store, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = store.DatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private sealed class Sink : IQuotaHistoryRecorder
    {
        internal readonly List<QuotaHistorySample> Samples = [];
        internal Action<QuotaHistorySample>? OnRecord;
        internal bool Fail;

        public Task RecordAsync(QuotaHistorySample sample, CancellationToken cancellationToken)
        {
            if (Fail) throw new IOException("synthetic recording failure");
            OnRecord?.Invoke(sample);
            Samples.Add(sample);
            return Task.CompletedTask;
        }
    }

    private sealed class Client : IAccountQuotaClient
    {
        internal bool Fail;
        internal TaskCompletionSource? Waiting;

        public async Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken)
        {
            if (Waiting is not null)
            {
                Waiting.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            if (Fail) throw new IOException("synthetic query failure");
            return provider == QuotaProvider.Antigravity ? AntigravityUsageTests.Reading(Epoch) : new(provider, [Window]);
        }
    }

    private sealed class GeminiReader : IGeminiUsagePageReader
    {
        public Task<GeminiUsagePageLoad> LoadAsync(string url, string script, CancellationToken cancellationToken) =>
            Task.FromResult(new GeminiUsagePageLoad(url, GeminiUsagePageTests.English));
    }
}
