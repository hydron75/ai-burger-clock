namespace AiBurgerClock;

internal static class AntigravityUsageTests
{
    internal static readonly DateTimeOffset Epoch = new(2026, 1, 5, 3, 0, 0, TimeSpan.Zero);
    internal const string ValidJson = """
        { "status":"SUCCESS", "num_turns":0,
          "usage":{"input_tokens":0,"output_tokens":0,"thinking_tokens":0,"cache_read_tokens":0,"total_tokens":0},
          "command":{"name":"usage","data":{"groups":[
            {"name":"Claude and GPT models","buckets":[{"id":"3p-5h","remaining_fraction":2}]},
            {"name":"Gemini Models","buckets":[
              {"id":"gemini-weekly","window":"weekly","remaining_fraction":1,"reset_time":"2026-01-11T13:05:06+09:00"},
              {"id":"gemini-5h","window":"5h","remaining_fraction":0.625,"reset_time":"2026-01-05T04:05:06Z"}
            ]}
          ]}}
        }
        """;

    internal static QuotaReading Reading(DateTimeOffset time, double usedPercent = 37.5) => new(QuotaProvider.Antigravity,
        [new(AntigravityUsageCli.FiveHourId, "5시간", usedPercent, time.AddHours(2), 300),
         new(AntigravityUsageCli.WeeklyId, "주간", 6, time.AddDays(2), 10080)]);

    internal sealed class Client : IAccountQuotaClient
    {
        internal QuotaReading Reading { get; set; } = AntigravityUsageTests.Reading(Epoch);
        internal QuotaFailureKind? Failure { get; set; }
        internal int Calls { get; private set; }
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            if (provider != QuotaProvider.Antigravity) throw new InvalidOperationException("Unexpected provider.");
            if (Failure == QuotaFailureKind.Timeout) throw new TimeoutException();
            if (Failure is { } kind) throw new QuotaReadException(kind, "synthetic.agy");
            return Task.FromResult(Reading);
        }
    }

    internal static async Task<int> RunAsync(string directory)
    {
        int count = 0;
        void Check(bool ok, string message)
        {
            count++;
            if (!ok) throw new InvalidOperationException("Antigravity CLI quota: " + message);
        }

        var parsed = await AccountQuotaClient.ReadAntigravityProtocolAsync(new StringReader(ValidJson), default);
        Check(AntigravityUsageCli.IsReading(parsed) && parsed.Windows[0].UsedPercent == 37.5 && parsed.Windows[1].UsedPercent == 0,
            "only the two Gemini buckets are used, in stable order, accepting integer and fractional percentages");
        Check(parsed.Windows[0].ResetsAtUtc == new DateTimeOffset(2026, 1, 5, 4, 5, 6, TimeSpan.Zero) &&
            parsed.Windows[1].ResetsAtUtc == new DateTimeOffset(2026, 1, 11, 4, 5, 6, TimeSpan.Zero) &&
            parsed.Windows.All(window => window.ResetsAtUtc?.Offset == TimeSpan.Zero), "the two reset timestamps are exact UTC seconds");

        foreach (var (from, to, code) in new[]
        {
            ("0.625", "1.01", "fraction"), ("0.625", "-0.01", "fraction"), ("0.625", "\"0.625\"", "fraction"),
            ("gemini-weekly", "3p-weekly", "buckets"), ("gemini-weekly", "gemini-5h", "window"),
            ("\"window\":\"weekly\"", "\"window\":\"5h\"", "window"),
            ("04:05:06Z", "04:05:06", "reset"), ("04:05:06Z", "04:05:06.123Z", "reset"),
            ("\"thinking_tokens\":0", "\"thinking_tokens\":1", "not-local"),
            ("\"thinking_tokens\":0", "\"extra_tokens\":0", "not-local"),
            ("\"total_tokens\":0", "\"total_tokens\":0,\"extra_tokens\":1", "not-local"),
            ("\"num_turns\":0", "\"num_turns\":1", "not-local"),
            ("\"status\":\"SUCCESS\"", "\"status\":\"ERROR\"", "not-local"),
            ("\"name\":\"usage\"", "\"name\":\"other\"", "command")
        })
        {
            QuotaFailure? failure = null;
            try { await AccountQuotaClient.ReadAntigravityProtocolAsync(new StringReader(ValidJson.Replace(from, to, StringComparison.Ordinal)), default); }
            catch (QuotaReadException error) { failure = error.Failure; }
            Check(failure == new QuotaFailure(QuotaFailureKind.FormatChanged, "antigravity." + code), "invalid response: " + code);
        }

        foreach (string marker in new[] { "authentication required", "waiting for authentication", "could not authenticate", "sign in to continue" })
        {
            QuotaFailure? failure = null;
            try { await AccountQuotaClient.DrainErrorAsync(new StringReader(new string(' ', 4090) + marker), default, checkAntigravityAuth: true); }
            catch (QuotaReadException error) { failure = error.Failure; }
            Check(failure == new QuotaFailure(QuotaFailureKind.LoginRequired, "antigravity.auth-required"),
                "an auth marker spanning reads produces a bounded login failure");
        }

        string cwd = Path.Combine(directory, "antigravity-args");
        string executable = Path.Combine(cwd, OperatingSystem.IsWindows() ? "agy.exe" : "agy");
        var start = AccountQuotaClient.CreateStartInfo(QuotaProvider.Antigravity, executable, cwd);
        Check(start.FileName == executable && !start.UseShellExecute && start.RedirectStandardInput &&
            start.ArgumentList.SequenceEqual(["-p", "/usage", "--output-format", "json", "--print-timeout", "20s"]),
            "no shell and only fixed local usage arguments");
        Check(start.Environment.TryGetValue("AGY_CLI_DISABLE_AUTO_UPDATE", out var disableAutoUpdate) && disableAutoUpdate == "true",
            "Antigravity quota reads disable CLI auto-updates in the child environment");
        string[] macCandidates = MacCliPaths.Candidates(QuotaProvider.Antigravity, ["", ".", "/tmp/no-agy"], "/Users/synthetic", "/tmp/no-agy").ToArray();
        Check(macCandidates.Contains("/Users/synthetic/.local/bin/agy") && macCandidates.All(path => !path.StartsWith("/tmp/no-agy/")),
            "Mac candidate paths omit the current directory");
        var badExecutable = new AccountQuotaClient(agyExecutable: Path.GetFileName(executable));
        QuotaFailure? notInstalled = null;
        try { await badExecutable.ReadAsync(QuotaProvider.Antigravity, default); }
        catch (QuotaReadException error) { notInstalled = error.Failure; }
        Check(notInstalled?.Kind == QuotaFailureKind.NotInstalled, "a relative executable is rejected before starting any subprocess");

        var store = new UsageStore(Path.Combine(directory, "antigravity-cli", "test.db"));
        var legacyReading = parsed with { Windows = parsed.Windows.Select(window => window with { ResetPrecisionMinutes = 60 }).ToArray() };
        var legacy = new QuotaCacheAdapter(store, QuotaCacheAdapter.LegacyAntigravityWebKey, QuotaProvider.Antigravity);
        await legacy.WriteAsync(legacyReading, Epoch, [], default);
        var client = new Client();
        var source = new CliQuotaSource(QuotaProvider.Antigravity, client, store);
        Check(await source.Cache.ReadAsync(default) is null, "the old approximate cache is never restored as exact");
        DateTimeOffset now = Epoch;
        using var monitor = new AccountQuotaMonitor([(source, QuotaSourceMode.Active)], store, () => now);
        int observations = 0;
        monitor.Succeeded += _ => observations++;
        var provider = QuotaProvider.Antigravity;
        QuotaState State() => monitor.Snapshot().Single();
        await monitor.RefreshSourceIfDueAsync(provider);
        Check(State().NextCheckUtc == now.AddMinutes(30) && State().Auth?.Status == QuotaAuthStatus.SignedIn &&
            source.Traits.DependsOn is null && !source.Traits.CanSetMode && !source.Traits.RefreshOnRecovery &&
            source.Traits.EmitsObservations && monitor.EmitsObservations(provider) && observations == 1,
            "active independently, 30-minute schedule and a live observation for quota alerts");
        Check(await source.Cache.ReadAsync(default) is { Reading: var cached } && AntigravityUsageCli.IsReading(cached) &&
            await legacy.ReadAsync(default) is { Reading.Windows: var legacyWindows } &&
            legacyWindows.All(window => window.ResetPrecisionMinutes == 60), "exact cache is separate and legacy rows are untouched");

        client.Failure = QuotaFailureKind.Timeout;
        now = now.AddMinutes(30);
        await monitor.RefreshSourceIfDueAsync(provider);
        Check(State().Failure == new QuotaFailure(QuotaFailureKind.Timeout, "timeout") &&
            State().NextCheckUtc == now.AddMinutes(30) && State().Auth?.Status == QuotaAuthStatus.Unknown,
            "timeout retries on the fixed schedule");
        client.Failure = QuotaFailureKind.LoginRequired;
        monitor.RequestSourceRefresh(provider);
        await monitor.RefreshSourceIfDueAsync(provider);
        Check(State().NextCheckUtc is null && State().Auth?.Status == QuotaAuthStatus.SignedOut,
            "CLI sign-in required pauses automatic reads");
        client.Failure = null;
        now = now.AddHours(1);
        int before = client.Calls;
        await monitor.RefreshSourceIfDueAsync(provider);
        Check(client.Calls == before, "no periodic CLI call while login is required");
        monitor.RequestSourceRefresh(provider);
        await monitor.RefreshSourceIfDueAsync(provider);
        Check(client.Calls == before + 1 && State().Auth?.Status == QuotaAuthStatus.SignedIn &&
            State().NextCheckUtc == now.AddMinutes(30), "manual refresh rechecks CLI login");
        Check(observations == 2, "timeout and sign-in failures emit no observation; only the two live successes do");

        await AlertTestsAsync(directory, Check);
        return count;
    }

    // Synthetic values only. The monitor's live observations go through the same shared decisions the hosts use,
    // with the monitor's source trait as eligibility, exactly as TrayApplicationContext and MacQuotaNotifications do.
    private static async Task AlertTestsAsync(string directory, Action<bool, string> check)
    {
        static QuotaReading Shape(DateTimeOffset at, double fiveHour, DateTimeOffset fiveHourReset, double weekly, DateTimeOffset weeklyReset) =>
            new(QuotaProvider.Antigravity,
                [new(AntigravityUsageCli.FiveHourId, "5시간", fiveHour, fiveHourReset, 300),
                 new(AntigravityUsageCli.WeeklyId, "주간", weekly, weeklyReset, 10080)]);

        async Task<(List<QuotaEarlyResetEvaluation> EarlyReset, List<QuotaRecoveryAlert?> Recovery)> RunAsync(
            string name, Func<DateTimeOffset, QuotaReading> first, Func<DateTimeOffset, QuotaReading> second)
        {
            var store = new UsageStore(Path.Combine(directory, "antigravity-alerts", name + ".db"));
            var client = new Client();
            var source = new CliQuotaSource(QuotaProvider.Antigravity, client, store);
            DateTimeOffset now = Epoch;
            using var monitor = new AccountQuotaMonitor([(source, QuotaSourceMode.Active)], store, () => now);
            var earlyReset = new QuotaEarlyResetNotifications();
            var recovery = new QuotaRecoveryNotifications();
            var decisions = new List<QuotaEarlyResetEvaluation>();
            var recoveries = new List<QuotaRecoveryAlert?>();
            monitor.Succeeded += observation =>
            {
                bool eligible = monitor.EmitsObservations(observation.Provider);
                decisions.Add(earlyReset.Evaluate(observation, enabled: true, eligible));
                recoveries.Add(recovery.Observe(observation, enabled: true, eligible));
            };
            client.Reading = first(now);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Antigravity);
            now = now.AddMinutes(AntigravityUsageCli.PollMinutes);
            client.Reading = second(now);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Antigravity);
            await monitor.StopAsync();
            return (decisions, recoveries);
        }

        var weekly = await RunAsync("weekly-early",
            at => Shape(at, 40, at.AddHours(2), 100, at.AddDays(3)),
            at => Shape(at, 40, at.AddMinutes(90), 0, at.AddDays(7).AddMinutes(-1)));
        check(weekly.EarlyReset.Count == 2 && weekly.EarlyReset[0] is { Alert: null, Reason: "NoPreviousSuccess" } &&
            weekly.EarlyReset[1] is { Reason: "Alert", Alert: { Provider: QuotaProvider.Antigravity, Windows: [{ WindowMinutes: 10080 } only] } } &&
            only.Id == AntigravityUsageCli.WeeklyId && only.PreviousUsedPercent == 100 && only.UsedPercent == 0,
            "an Antigravity weekly decrease before its scheduled reset is an early-reset alert candidate");
        check(weekly.Recovery.Count == 2 && weekly.Recovery[0] is null &&
            weekly.Recovery[1] is { Provider: QuotaProvider.Antigravity, WindowIds: [AntigravityUsageCli.WeeklyId] },
            "an exhausted Antigravity weekly row that has room again is a recovery alert candidate");

        var fiveHour = await RunAsync("five-hour-only",
            at => Shape(at, 80, at.AddMinutes(20), 30, at.AddDays(3)),
            at => Shape(at, 0, at.AddHours(5), 30, at.AddDays(3).AddMinutes(-30)));
        check(fiveHour.EarlyReset.Count == 2 && fiveHour.EarlyReset[1] is { Alert: null, Reason: "UsageNotDecreased" },
            "a decrease in only the Antigravity five-hour row is never an early-reset alert");

        var near = await RunAsync("near-scheduled",
            at => Shape(at, 40, at.AddHours(2), 70, at.AddMinutes(33)),
            at => Shape(at, 40, at.AddMinutes(90), 0, at.AddDays(7).AddMinutes(-1)));
        check(near.EarlyReset.Count == 2 && near.EarlyReset[1] is { Alert: null, Reason: "NotBeforeScheduledReset" },
            "an Antigravity weekly reset within five minutes of its scheduled time is not early");

        // 2026-12-06: usage drains gradually inside the same window, so the reset time stays put.
        DateTimeOffset fixedReset = Epoch.AddDays(4);
        var rolling = await RunAsync("rolling-decrease",
            at => Shape(at, 2.5, at.AddHours(3), 0.62, fixedReset),
            at => Shape(at, 2.1, at.AddHours(3), 0.53, fixedReset));
        check(rolling.EarlyReset.Count == 2 && rolling.EarlyReset[1] is { Alert: null, Reason: "ResetNotAdvanced" },
            "a gradual Antigravity weekly decrease with the same reset is not an early-reset alert");
    }
}
