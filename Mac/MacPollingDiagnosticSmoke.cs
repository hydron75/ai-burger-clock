using System.Text.Json;

namespace AiBurgerClock;

// Native check of the quota polling diagnostics (#63) in the Mac build (trimmed, source-generated JSON).
// Synthetic readings and a fake clock only; the diagnostic file lives beside a temporary SQLite database.
internal static class MacPollingDiagnosticSmoke
{
    // The shared detail's schedule line for the sources with a fixed 30 minutes (xAI, Gemini web, Antigravity), spelled
    // out here so that a changed interval or wording fails the checks.
    internal const string FixedCadenceLine = "자동 30분 · 수동 Refresh · 실패 시 30분 뒤 다시 조회";

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Polling diagnostics: " + message);
    }

    private sealed class Client : IAccountQuotaClient
    {
        internal DateTimeOffset Clock;
        internal int Calls;
        internal Func<QuotaProvider, DateTimeOffset, QuotaReading?> Script = (_, _) => null;

        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken)
        {
            Calls++;
            QuotaReading? reading = Script(provider, Clock);
            if (reading is null) throw new InvalidOperationException("synthetic failure");
            return Task.FromResult(reading);
        }
    }

    private sealed record Entry(string Provider, DateTimeOffset Attempted, DateTimeOffset Recorded, DateTimeOffset Next,
        string Reason, DateTimeOffset? Selected, bool Succeeded, int Failures, int Anchors);

    private static (int Version, List<Entry> Entries, int Bytes, HashSet<string> Keys) Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using JsonDocument document = JsonDocument.Parse(bytes);
        var keys = new HashSet<string>();
        var entries = new List<Entry>();
        foreach (JsonElement item in document.RootElement.GetProperty("Entries").EnumerateArray())
        {
            foreach (JsonProperty property in item.EnumerateObject()) keys.Add(property.Name);
            DateTimeOffset? selected = item.GetProperty("SelectedResetUtc").ValueKind == JsonValueKind.Null
                ? null : item.GetProperty("SelectedResetUtc").GetDateTimeOffset();
            entries.Add(new(item.GetProperty("Provider").GetString()!, item.GetProperty("AttemptedAtUtc").GetDateTimeOffset(),
                item.GetProperty("RecordedAtUtc").GetDateTimeOffset(), item.GetProperty("NextCheckUtc").GetDateTimeOffset(),
                item.GetProperty("Reason").GetString()!, selected, item.GetProperty("Succeeded").GetBoolean(),
                item.GetProperty("ConsecutiveFailures").GetInt32(), item.GetProperty("ResetAnchorCount").GetInt32()));
        }
        return (document.RootElement.GetProperty("Version").GetInt32(), entries, bytes.Length, keys);
    }

    internal static async Task<string> VerifyAsync(CancellationToken cancellationToken)
    {
        string directory = Path.Combine(Path.GetTempPath(), "aibc-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            // The xAI conversion (PR A) writes new v2 files and never reads or overwrites the old ones: put old (v1) files
            // there first; their bytes must be untouched at the end.
            string logs = Path.Combine(directory, "logs");
            Directory.CreateDirectory(logs);
            const string LegacyPolling = "quota-polling-diagnostics.json", LegacyDecisions = "quota-early-reset-decisions-v1.jsonl";
            byte[] legacyBytes = System.Text.Encoding.UTF8.GetBytes("synthetic legacy v1 history, must stay as it is\n");
            File.WriteAllBytes(Path.Combine(logs, LegacyPolling), legacyBytes);
            File.WriteAllBytes(Path.Combine(logs, LegacyDecisions), legacyBytes);
            string logPath = Path.Combine(logs, "quota-polling-diagnostics-v2.json");
            var client = new Client { Clock = new DateTimeOffset(2026, 3, 3, 3, 0, 0, TimeSpan.Zero) };
            using var monitor = new AccountQuotaMonitor(client, store, () => client.Clock);
            async Task<Entry> Poll(QuotaProvider provider, Func<QuotaProvider, DateTimeOffset, QuotaReading?> script)
            {
                client.Script = script;
                await monitor.RefreshSourceIfDueAsync(provider, cancellationToken);
                Check(File.Exists(logPath), "no diagnostic file was written");
                return Read(logPath).Entries[^1];
            }
            QuotaReading R(QuotaProvider p, params QuotaWindow[] w) => new(p, w);
            DateTimeOffset T() => client.Clock;

            // Regular: no reset near (1 hour default schedule since #68). Claude carries these checks now; Gemini's automatic
            // query is stopped (#156), so it has no polling entry at all (below).
            Entry regular = await Poll(QuotaProvider.Claude, (p, now) => R(p,
                new QuotaWindow("weekly_all", "주간", 20, now.AddDays(5), 10080)));
            Check(regular is { Provider: "Claude", Reason: "Regular", Selected: null, Succeeded: true, Failures: 0 },
                $"regular entry has the wrong shape ({regular.Provider}, {regular.Reason}).");
            Check(regular.Next == T().AddHours(1) && regular.Attempted == T() && regular.Recorded == T(),
                "regular entry must record attempted/recorded/next times (next = +1h).");

            // Gemini: an explicit refresh never reaches the client and writes no polling entry (the shared monitor excludes it).
            int callsBefore = client.Calls, entriesBefore = Read(logPath).Entries.Count;
            client.Script = (p, now) => R(p, new QuotaWindow("gemini-5h", "5시간", 20, now.AddHours(5), 300));
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini, cancellationToken);
            Check(client.Calls == callsBefore && Read(logPath).Entries.Count == entriesBefore && Read(logPath).Entries.All(item => item.Provider != "Gemini"),
                "a Gemini refresh reached the client or wrote a polling entry.");

            // The default and a high usage share the same 1 hour interval but must stay distinguishable in the
            // diagnostics: raw usage > 90% and < 100% is LowRemaining, 90% itself is still Regular.
            foreach ((double usage, string reason) in new[] { (90.0, "Regular"), (90.5, "LowRemaining"), (99.9, "LowRemaining") })
            {
                Entry high = await Poll(QuotaProvider.Claude, (p, now) => R(p,
                    new QuotaWindow("weekly_all", "주간", usage, now.AddDays(2), 10080)));
                Check(high.Reason == reason && high.Selected is null && high.Next == T().AddHours(1) && high.Succeeded,
                    $"{usage}% must be {reason} with a +1h next check (found {high.Reason}, +{(high.Next - T()).TotalMinutes:0}m).");
            }

            // xAI (weekly credits): its own Provider name in the v2 log. A fixed 30 minutes at any usage or reset offset and
            // after a failure, with no reset anchors (Codex/Claude keep the usage-based schedule; Gemini has no CLI query).
            foreach ((double used, TimeSpan resetAfter) in new[]
                { (20.0, TimeSpan.FromDays(5)), (40.0, TimeSpan.FromMinutes(10)), (100.0, TimeSpan.FromMinutes(10)) })
            {
                Entry xaiRead = await Poll(QuotaProvider.Xai, (p, now) => R(p,
                    new QuotaWindow(AccountQuotaParsers.GrokWeeklyWindowId, "주간 크레딧", used, now + resetAfter, AccountQuotaParsers.GrokWeeklyWindowMinutes)));
                Check(xaiRead is { Provider: "Xai", Reason: "Regular", Selected: null, Succeeded: true, Failures: 0, Anchors: 0 } && xaiRead.Next == T().AddMinutes(30),
                    $"xAI at {used}% must be a +30m Regular entry ({xaiRead.Provider}, {xaiRead.Reason}, +{(xaiRead.Next - T()).TotalMinutes:0}m, {xaiRead.Anchors} anchors).");
            }
            for (int failures = 1; failures <= 2; failures++)
            {
                Entry xaiFailed = await Poll(QuotaProvider.Xai, (_, _) => null);
                Check(xaiFailed is { Provider: "Xai", Reason: "FailureRetry", Selected: null, Succeeded: false, Anchors: 0 } &&
                      xaiFailed.Failures == failures && xaiFailed.Next == T().AddMinutes(30),
                    $"xAI failure {failures} must retry after 30m ({xaiFailed.Reason}, failures {xaiFailed.Failures}, +{(xaiFailed.Next - T()).TotalMinutes:0}m).");
            }
            client.Clock = client.Clock.AddHours(1); // keep the Codex checks below apart from the xAI readings

            // ResetPeriod: a used window resetting in 10 minutes -> 5 minute checks, that reset selected.
            DateTimeOffset reset = T().AddMinutes(10);
            Entry period = await Poll(QuotaProvider.Codex, (p, now) => R(p, new QuotaWindow("codex-weekly", "주간", 40, reset, 10080)));
            Check(period.Reason == "ResetPeriod" && period.Selected == reset && period.Next == T().AddMinutes(5) && period.Anchors == 1,
                $"reset period entry wrong ({period.Reason}, next +{(period.Next - T()).TotalMinutes:0}m).");

            // ResetEntry: reset 40 minutes ahead -> next check at reset - 15 minutes, that reset selected.
            client.Clock = client.Clock.AddHours(1); // the earlier +15m band is over
            DateTimeOffset later = T().AddMinutes(40);
            Entry entry = await Poll(QuotaProvider.Codex, (p, now) => R(p, new QuotaWindow("codex-weekly", "주간", 40, later, 10080)));
            Check(entry.Reason == "ResetEntry" && entry.Selected == later && entry.Next == later.AddMinutes(-15),
                $"reset entry wrong ({entry.Reason}).");

            // Exhausted: 100% -> 15 minute checks.
            Entry exhausted = await Poll(QuotaProvider.Claude, (p, now) => R(p, new QuotaWindow("session", "세션", 100, now.AddHours(3), 300)));
            Check(exhausted.Reason == "Exhausted" && exhausted.Next == T().AddMinutes(15), "exhausted entry wrong.");

            // Failure: retry reason, Succeeded false, consecutive failures counted, nothing but metadata stored.
            Entry failed = await Poll(QuotaProvider.Claude, (_, _) => null);
            Check(failed is { Reason: "FailureRetry", Succeeded: false, Failures: 1 } && failed.Next == T().AddMinutes(15),
                $"failure entry wrong ({failed.Reason}, failures {failed.Failures}).");

            // Claude reset jitter within one minute is coalesced to one band (two endpoints at most).
            DateTimeOffset weekly = T().AddDays(5);
            var random = new Random(7);
            int lastAnchors = 0;
            for (int poll = 0; poll < 40; poll++)
            {
                client.Clock = client.Clock.AddMinutes(1);
                DateTimeOffset jittered = weekly.AddMilliseconds(random.Next(0, 55_000));
                lastAnchors = (await Poll(QuotaProvider.Claude, (p, now) => R(p,
                    new QuotaWindow("weekly_all", "주간", 30, jittered, 10080), new QuotaWindow("weekly_scoped", "주간 모델", 0, jittered, 10080)))).Anchors;
            }
            int jitterAnchors = lastAnchors - failed.Anchors; // anchors the weekly reset added on top of the earlier one
            Check(jitterAnchors <= 2, $"sub-minute jitter left {jitterAnchors} anchors (expected one band, at most 2 endpoints).");
            // A steady 40s drift is a chain, not jitter: the +/-15m union must not collapse into one pair.
            int chain = 0;
            var movingResets = new List<DateTimeOffset>();
            // Fixed before the loop: the clock moves a minute per poll, so a base taken inside it would add that
            // minute to every 40 s step (the resets would be 100 s apart).
            DateTimeOffset driftBase = T().AddDays(5);
            for (int poll = 0; poll < 12; poll++)
            {
                client.Clock = client.Clock.AddMinutes(1);
                DateTimeOffset moving = driftBase.AddSeconds(40 * poll);
                movingResets.Add(moving);
                chain = (await Poll(QuotaProvider.Claude, (p, now) => R(p, new QuotaWindow("weekly_all", "주간", 30, moving, 10080)))).Anchors;
            }
            // The input itself must be the drift it claims to be: consecutive resets 40 s apart.
            Check(movingResets.Zip(movingResets.Skip(1)).All(pair => pair.Second - pair.First == TimeSpan.FromSeconds(40)),
                "the 'steady 40s drift' input does not move 40 s per poll (" +
                string.Join(", ", movingResets.Zip(movingResets.Skip(1)).Select(pair => (pair.Second - pair.First).TotalSeconds).Distinct()) + " s).");
            Check(chain >= 8 && chain <= 64, $"a 40s drift chain was collapsed to {chain} anchors.");

            // Limits: 256 entries and 128 KiB, newest kept, file still valid JSON, one file only.
            for (int poll = 0; poll < 300; poll++)
            {
                client.Clock = client.Clock.AddMinutes(1);
                await Poll(poll % 2 == 0 ? QuotaProvider.Codex : QuotaProvider.Claude, (p, now) => poll % 7 == 0 ? null
                    : R(p, new QuotaWindow("w", "합성", poll % 100, now.AddMinutes(20 + poll % 50), 300)));
            }
            var (version, entries, bytes, keys) = Read(logPath);
            Check(version == 2 && entries.Count == 256, $"expected 256 entries in a version 2 file, found version {version} with {entries.Count}.");
            Check(bytes <= 128 * 1024, $"file is {bytes} bytes (limit 131072).");
            Check(entries[^1].Attempted == T() && entries.Zip(entries.Skip(1)).All(pair => pair.First.Attempted <= pair.Second.Attempted),
                "newest entries must be kept in order.");
            string[] expected = ["Provider", "AttemptedAtUtc", "RecordedAtUtc", "NextCheckUtc", "Reason", "SelectedResetUtc",
                "Succeeded", "ConsecutiveFailures", "ResetAnchorCount"];
            Check(keys.SetEquals(expected), "the stored fields are not exactly the nine scheduling fields: " + string.Join(",", keys));
            // The logs folder holds this scheduling log and, since the early-reset decision log (#82), that log
            // too; anything else (a leftover temporary file) is a failure.
            string[] logFiles = Directory.GetFiles(logs).Select(Path.GetFileName).OfType<string>().ToArray();
            Check(logFiles.Contains("quota-polling-diagnostics-v2.json") &&
                  logFiles.All(name => name is "quota-polling-diagnostics-v2.json" or "quota-early-reset-decisions-v2.jsonl" or LegacyPolling or LegacyDecisions),
                "temporary files were left behind: " + string.Join(", ", logFiles));
            Check(File.ReadAllBytes(Path.Combine(logs, LegacyPolling)).SequenceEqual(legacyBytes) &&
                  File.ReadAllBytes(Path.Combine(logs, LegacyDecisions)).SequenceEqual(legacyBytes),
                "the old v1 diagnostic files must be kept byte for byte.");
            // Provider detail (what the Mac tooltips show; panel.Verify checks they equal this text): Codex and Claude state the
            // usage-based policy, xAI and Antigravity the fixed cadence; the unavailable Gemini detail is the fixed "no automatic query" text.
            QuotaState Sample(QuotaProvider provider, string id) => new(provider,
                new(provider, [new QuotaWindow(id, "주간", 10, client.Clock.AddDays(3), 10080)]),
                LastSuccessfulCheckUtc: client.Clock, NextCheckUtc: client.Clock.AddHours(1),
                Mode: provider == QuotaProvider.Gemini ? QuotaSourceMode.Unavailable : QuotaSourceMode.Active);
            var details = QuotaPanelModel.Sections([Sample(QuotaProvider.Codex, "codex-weekly"), Sample(QuotaProvider.Claude, "weekly_all"),
                Sample(QuotaProvider.Gemini, "gemini-weekly"), Sample(QuotaProvider.Xai, AccountQuotaParsers.GrokWeeklyWindowId),
                MacAntigravitySmoke.On(client.Clock)], client.Clock);
            Check(details.Count == 5, "expected one Provider detail per quota box.");
            foreach (var section in details)
            {
                if (section.Provider == QuotaProvider.Gemini)
                {
                    Check(section.Detail == QuotaPanelModel.GeminiUnavailableDetail && !section.Detail.Contains("기본 1시간") &&
                          !section.Detail.Contains("사용 0% 창의 리셋은 빠른 조회 기준에서 제외") && !section.Detail.Contains("리셋 전후 15분은"),
                        "the Gemini detail must be the fixed not-queried text, with no polling policy text.");
                    continue;
                }
                Check(!section.Detail.Contains("사용 0% 창의 리셋은 빠른 조회 기준에서 제외"), $"{section.Provider} detail has the retired Gemini 0% exception line.");
                // xAI and Antigravity: the fixed cadence only, without a reset-period interval or a minimum-interval notice; the others are unchanged.
                bool cadence = section.Provider is QuotaProvider.Xai or QuotaProvider.Antigravity;
                Check(section.Detail.Contains(FixedCadenceLine) == cadence && section.Detail.Contains("기본 1시간") == !cadence &&
                      section.Detail.Contains("사용 90% 초과~100% 미만은 1시간") == !cadence && section.Detail.Contains("리셋 전후 15분은 5분") == !cadence &&
                      !section.Detail.Contains("리셋 전후 15분은 10분") && !section.Detail.Contains("xAI 예약 조회는") && !section.Detail.Contains("기본 6시간"),
                    $"{section.Provider} detail states the wrong polling policy.");
            }
            return $"polling diagnostics (Regular/ResetPeriod/ResetEntry/Exhausted/FailureRetry with next + selected reset, 1h default (Regular vs LowRemaining >90%, on Claude), policy text in the Codex/Claude/xAI/Antigravity details (Gemini: fixed no-query text, no polling entry), xAI own entries (+30m at 20/40/100% incl. near a reset and after 2 failures, no anchors, fixed-cadence text), v2 files + untouched v1 files, 1m jitter -> {jitterAnchors} anchors, " +
                   $"40s chain kept {chain}, 256 entries {bytes / 1024.0:0.0}KiB, 9 scheduling fields only)";
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
