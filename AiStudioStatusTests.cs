using System.Net;
using System.Text.Json;

namespace AiBurgerClock;

internal static class AiStudioStatusTests
{
    private static readonly DateTimeOffset Now = new(2032, 3, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly AiStudioPageText Healthy = new("en-US", "All Tiers", AiStudioStatusPage.OperationalBanner,
        [new("API", ""), new("Multimodal Live API", ""), new("Google AI Studio", "")], []);

    internal static async Task<int> RunAsync()
    {
        AiStudioAssessment Parse(AiStudioPageText? page) => AiStudioStatusPage.Parse(page, Now);
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Synthetic AI Studio status: " + name);
            count++;
        }
        Check(Parse(Healthy).Status == OfficialStatus.Operational, "green banner, three unmarked Today cells and confirmed empty history");
        var json = JsonSerializer.Serialize(Healthy, AiStudioStatusJson.Default.AiStudioPageText);
        Check(Parse(AiStudioStatusPage.Decode(json)).Status == OfficialStatus.Operational,
            "rendered text contract decodes");
        Check(AiStudioStatusPage.Decode("{") is null &&
            AiStudioStatusPage.Decode(new string(' ', AiStudioStatusPage.MaximumCharacters + 1)) is null, "invalid or oversized DOM result rejected");
        Check(AiStudioStatusPage.IsSource("https://aistudio.google.com/status") &&
            !AiStudioStatusPage.IsSource("https://aistudio.google.com/apikey") &&
            !AiStudioStatusPage.IsSource("https://aistudio.google.com.example.test/status") &&
            !AiStudioStatusPage.IsSource("https://aistudio.google.com/status?tier=paid"), "one fixed navigation and default tier");

        foreach (var component in Healthy.Components)
        foreach (var (text, severity) in new[]
        {
            ("Degraded Performance", OfficialStatus.Degraded),
            ("Partial Outage", OfficialStatus.PartialOutage),
            ("Major Outage", OfficialStatus.MajorOutage)
        })
        {
            var page = Healthy with { Components = Healthy.Components.Select(row => row == component ? row with { Today = text } : row).ToArray() };
            var assessment = Parse(page);
            Check(assessment.Status == severity && assessment.Reason == component.Name, component.Name + " explicit Today status " + text);
        }

        foreach (string state in new[] { "Resolved", "Mitigated" })
            Check(Parse(Healthy with { Incidents = [new("Synthetic closed case", state, "Mar 3, 2032")] }).Status == OfficialStatus.Operational,
                "only closed history is operational: " + state);
        var active = Healthy with { Incidents = [new("Synthetic live case", "Detected", "Mar 2, 2032"), new("Synthetic historic case", "Resolved", "Feb 3, 2032")] };
        Check(Parse(active) is { Status: OfficialStatus.Degraded, IncidentTitle: "Synthetic live case" },
            "latest nonterminal update is an advisory incident");
        Check(Parse(active with { Banner = "Major Outage" }).Status == OfficialStatus.MajorOutage,
            "an explicit outage is not downgraded by an active incident with no severity wording");
        Check(Parse(active with { Banner = "We are working to resolve the issues as quickly as possible." }).Status == OfficialStatus.Degraded,
            "known incident banner");
        foreach (var malformed in new[]
        {
            Healthy with { Banner = "" },
            Healthy with { Language = "ko" },
            Healthy with { Tier = "Billed / Paid Tier (CRITICAL)" },
            Healthy with { Components = [Healthy.Components[0], Healthy.Components[1]] },
            Healthy with { Components = [Healthy.Components[0], Healthy.Components[0], Healthy.Components[2]] },
            Healthy with { Components = [Healthy.Components[0] with { Today = null! }, Healthy.Components[1], Healthy.Components[2]] },
            Healthy with { Components = [Healthy.Components[0] with { Today = "Unrecognized" }, Healthy.Components[1], Healthy.Components[2]] },
            Healthy with { Incidents = null! },
            null
        })
            Check(Parse(malformed).Status == OfficialStatus.Unknown, "missing, non-English or unknown fields remain unknown");

        var historicalJson = """
            {
              "language":"en-US","tier":"All Tiers","banner":"All Systems Operational",
              "components":[{"name":"API","today":""},{"name":"Multimodal Live API","today":""},{"name":"Google AI Studio","today":""}],
              "incidents":[
                {"title":"  Synthetic  service case.  ","latestUpdate":"Resolved","date":"February 3, 2032"},
                {"title":"synthetic service case","latestUpdate":"Detected","date":"Feb 2, 2032"},
                {"title":"Synthetic unmatched history","latestUpdate":"Identified","date":"Feb 1, 2032"}
              ]
            }
            """;
        Check(Parse(AiStudioStatusPage.Decode(historicalJson)).Status == OfficialStatus.Operational,
            "archived resolved and detected entries and unmatched history do not become active incidents");
        Check(Parse(Healthy with { Incidents =
            [new(" Synthetic  service case. ", "Detected", "Mar 2, 2032"), new("synthetic service case", "Resolved", "Mar 3, 2032")] })
            is { Status: OfficialStatus.Operational, IncidentTitle: "" },
            "latest resolved update wins across dates despite title spacing, punctuation and case");
        Check(Parse(Healthy with { Incidents = [new("Synthetic case", "Detected", "Invalid date")] })
            is { Status: OfficialStatus.Unknown, Reason: "사건 목록 구조 미확인" }, "none of the history dates are readable");
        Check(Parse(Healthy with { Incidents = [new(" ", "Detected", "Mar 4, 2032"), new(".", "Resolved", "Mar 3, 2032")] })
            is { Status: OfficialStatus.Unknown, Reason: "사건 목록 구조 미확인" }, "none of the history titles are readable");
        Check(Parse(Healthy with { Incidents =
            [new("Unreadable date", "Detected", "Invalid date"), new("Closed case", "Resolved", "Mar 3, 2032")] })
            is { Status: OfficialStatus.Operational, IncidentTitle: "" }, "one unreadable date does not invalidate the other rows");
        Check(Parse(Healthy with { Incidents =
            [new("Missing title", "", "Mar 4, 2032"), new("Unexpected stage", "Unrecognized", "Mar 4, 2032")] })
            .Status == OfficialStatus.Operational, "unusable entries do not invalidate a readable history container");
        Check(Parse(Healthy with { Incidents =
            [new("Future event", "Detected", "Mar 6, 2032"), new("Old event", "Detected", "Feb 25, 2032")] })
            .Status == OfficialStatus.Operational, "dates two days ahead or more than seven days old are out of scope");
        Check(Parse(Healthy with { Incidents = [new("Local date event", "Detected", "Mar 5, 2032")] })
            is { Status: OfficialStatus.Degraded, IncidentTitle: "Local date event" }, "the dashboard may show tomorrow in UTC");
        Check(Parse(Healthy with { Incidents = [new("Boundary event", "Detected", "Feb 26, 2032")] })
            .Status == OfficialStatus.Degraded, "seven-day boundary is in scope");
        Check(AiStudioStatusPage.Parse(Healthy with { Incidents = [new("Year rollover", "Detected", "Dec 30")] },
            new DateTimeOffset(2032, 1, 2, 0, 0, 0, TimeSpan.Zero)).Status == OfficialStatus.Degraded,
            "display dates without a year can refer to the previous year");
        Check(AiStudioStatusPage.Parse(Healthy with { Incidents = [new("Local new year", "Detected", "Jan 1")] },
            new DateTimeOffset(2032, 12, 31, 18, 0, 0, TimeSpan.Zero)).Status == OfficialStatus.Degraded,
            "tomorrow in UTC can start the next year");
        Check(StatusMonitor.AiStudioPollInterval == TimeSpan.FromMinutes(15) &&
            StatusMonitor.AiStudioRequestTimeout == TimeSpan.FromSeconds(60), "independent polling cadence and timeout");

        var now = Now;
        var workspace = new ProviderStatus(ProviderKind.Gemini, OfficialStatus.Operational, now, now, "합성 Workspace 정상");
        var failed = AiStudioStatusPage.Combine(workspace, AiStudioStatusPage.Unavailable(), now);
        Check(failed.Status == workspace.Status && failed.Reason == workspace.Reason,
            "AI Studio failure preserves the Workspace assessment");
        var detail = StatusPanelModel.Card(failed, AgentState.FullThrottle).Detail;
        Check(detail.Contains("Gemini 앱: 정상", StringComparison.Ordinal) &&
            detail.Contains("Gemini API·AI Studio: 확인 불가", StringComparison.Ordinal) &&
            detail.EndsWith(ProviderStatusPages.AiStudio.AbsoluteUri, StringComparison.Ordinal),
            "Workspace, failed AI Studio and fixed source appear separately");
        Check(ProviderStatusPages.For(ProviderKind.Gemini).Host == "www.google.com", "primary card still opens Workspace");
        var warning = Parse(active);
        var combined = AiStudioStatusPage.Combine(workspace, warning, now);
        Check(combined is { Status: OfficialStatus.Degraded, IncidentTitle: "Synthetic live case", GoogleSources.WorkspaceStatus: OfficialStatus.Operational },
            "an assessed higher AI Studio severity wins");
        Check(RecommendationPolicy.ShouldNotify(
            RecommendationPolicy.Calculate(AgentState.FullThrottle, workspace.Status),
            RecommendationPolicy.Calculate(AgentState.FullThrottle, combined.Status)), "existing notification rule sees combined transition");
        var major = workspace with { Status = OfficialStatus.MajorOutage, IncidentId = "synthetic-workspace" };
        Check(AiStudioStatusPage.Combine(major, warning, now).IncidentId == major.IncidentId &&
            AiStudioStatusPage.Combine(major, AiStudioStatusPage.Unavailable(), now).Status == major.Status,
            "worse Workspace outage and metadata survive");
        Check(AiStudioStatusPage.Combine(workspace with { Status = OfficialStatus.Unknown }, Parse(Healthy), now)
            .Status == OfficialStatus.Unknown, "healthy Studio does not claim Workspace has recovered");
        Check(AiStudioStatusPage.Combine(workspace with { Status = OfficialStatus.Stale }, warning, now).Status == OfficialStatus.Degraded,
            "confirmed Studio incident survives independent Workspace staleness");

        using var http = new HttpClient(new FakeWorkspace());
        var reader = new FakeStudio { Page = active };
        using var monitor = new StatusMonitor(new ProviderStatusClient(http), utcNow: () => now, aiStudioReader: reader);
        int changes = 0;
        monitor.Changed += () => changes++;
        await monitor.RefreshOnceAsync();
        Check(reader.Calls == 0, "Workspace refresh does not run the independent AI Studio reader");
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        Check(monitor.Snapshot().Single(s => s.Provider == ProviderKind.Gemini) is
            { Status: OfficialStatus.Degraded, GoogleSources.WorkspaceStatus: OfficialStatus.Operational } && changes > 0,
            "monitor publishes the combined read and notifies its existing subscribers");
        var schedule = AgentSchedule.GetSnapshot(new DateTimeOffset(2026, 10, 27, 1, 0, 0, TimeSpan.Zero));
        Check(schedule.State == AgentState.FullThrottle, "recovery alerts are checked during work recommendations");
        var ticker = new StatusTicker();
        ProviderStatus Google() => monitor.Snapshot().Single(s => s.Provider == ProviderKind.Gemini);
        IReadOnlyList<ProviderAlert> Alerts() => ticker.Tick(schedule, [Google()], TickReason.Timer).ProviderAlerts;
        Check(Alerts().Count == 0, "first observed Studio issue is the alert baseline");
        reader.Throw = true;
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        Check(Google() is { Status: OfficialStatus.Unknown, GoogleSources: { WorkspaceStatus: OfficialStatus.Operational, StudioStatus: OfficialStatus.Unknown } } &&
            Alerts().Count == 0, "a failed read after a Studio issue is CHECK without a recovery alert");
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        Check(Google().Status == OfficialStatus.Unknown && Alerts().Count == 0, "repeated failed reads stay CHECK");
        reader.Throw = false;
        reader.Page = Healthy;
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        Check(Google().Status == OfficialStatus.Operational && Alerts() is [{ Recovered: true }] && Alerts().Count == 0,
            "a read normal status sends one recovery alert");
        reader.Throw = true;
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        Check(Google() is { Status: OfficialStatus.Operational, GoogleSources.StudioStatus: OfficialStatus.Unknown },
            "failed independent read without a prior issue changes only the Studio sub-status");
        reader.Throw = false;
        reader.Page = active;
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        now += StatusMonitor.AiStudioPollInterval + StatusMonitor.AiStudioRequestTimeout;
        await monitor.RefreshOnceAsync();
        Check(Google() is { Status: OfficialStatus.Unknown, GoogleSources.WorkspaceStatus: OfficialStatus.Operational },
            "an outdated Studio issue is CHECK instead of normal");
        await CheckStudioRestartAsync(http, active, schedule, Check);
        return count;
    }

    private static async Task CheckStudioRestartAsync(HttpClient http, AiStudioPageText active, ScheduleSnapshot schedule,
        Action<bool, string> check)
    {
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-studio-").FullName;
        try
        {
            string path = Path.Combine(directory, "synthetic.db");
            var reader = new FakeStudio { Page = active };
            StatusMonitor NewMonitor() => new(new ProviderStatusClient(http, () => Now), new UsageStore(path),
                () => Now, aiStudioReader: reader);
            var ticker = new StatusTicker();
            ProviderStatus Google(StatusMonitor m) => m.Snapshot().Single(s => s.Provider == ProviderKind.Gemini);
            IReadOnlyList<ProviderAlert> Alerts(StatusMonitor m) => ticker.Tick(schedule, [Google(m)], TickReason.Timer).ProviderAlerts;
            using (var first = NewMonitor())
            {
                await first.RefreshOnceAsync();
                await first.RefreshAiStudioAsync(reader, CancellationToken.None);
                check(Google(first).Status == OfficialStatus.Degraded && Alerts(first).Count == 0, "Studio outage before restart");
            }
            reader.Throw = true;
            // Simulate a transient failure when the next process tries to restore the Studio marker.
            File.Move(path, path + ".saved");
            Directory.CreateDirectory(path);
            using (var unavailable = NewMonitor())
            {
                unavailable.Start();
                await MonitorTests.WaitUntilAsync(() => unavailable.NextRefreshUtc.HasValue);
                check(Google(unavailable).Status == OfficialStatus.Unknown, "unread Studio marker cannot imply recovery");
                await unavailable.StopAsync();
            }
            Directory.Delete(path);
            File.Move(path + ".saved", path);
            using (var restarted = NewMonitor())
            {
                restarted.Start();
                await MonitorTests.WaitUntilAsync(() => restarted.NextRefreshUtc.HasValue && reader.Calls >= 3);
                check(Google(restarted).Status == OfficialStatus.Unknown && Alerts(restarted).Count == 0,
                    "Studio failure after restart cannot signal recovery");
                reader.Throw = false;
                reader.Page = Healthy;
                await restarted.RefreshAiStudioAsync(reader, CancellationToken.None);
                check(Google(restarted).Status == OfficialStatus.Operational && Alerts(restarted) is [{ Recovered: true }],
                    "confirmed Studio recovery after restart");
                await restarted.StopAsync();
            }
            reader.Throw = true;
            using var recovered = NewMonitor();
            recovered.Start();
            await MonitorTests.WaitUntilAsync(() => recovered.NextRefreshUtc.HasValue && reader.Calls >= 5);
            check(Google(recovered).Status == OfficialStatus.Operational, "confirmed recovery clears persisted Studio issue");
            await recovered.StopAsync();

            using (var retry = NewMonitor())
            {
                File.Move(path, path + ".saved");
                Directory.CreateDirectory(path);
                reader.Throw = false;
                reader.Page = active;
                await retry.RefreshAiStudioAsync(reader, CancellationToken.None);
                check(retry.StorageError.Length > 0, "failed Studio marker write is reported");
                Directory.Delete(path);
                File.Move(path + ".saved", path);
                reader.Throw = true;
                await retry.RefreshAiStudioAsync(reader, CancellationToken.None);
                check(retry.StorageError.Length == 0, "failed Studio read retries the last confirmed marker write");
            }
            using var afterRetry = NewMonitor();
            afterRetry.Start();
            await MonitorTests.WaitUntilAsync(() => afterRetry.NextRefreshUtc.HasValue);
            check(Google(afterRetry).Status == OfficialStatus.Unknown, "retried Studio issue survives restart");
            await afterRetry.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class FakeStudio : IAiStudioStatusReader
    {
        internal AiStudioPageText? Page;
        internal bool Throw;
        internal int Calls;

        public Task<AiStudioPageText?> ReadAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Throw ? Task.FromException<AiStudioPageText?>(new IOException("Synthetic host error")) : Task.FromResult(Page);
        }
    }

    private sealed class FakeWorkspace : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string payload = request.RequestUri?.AbsoluteUri == ProviderStatusClient.GoogleProductsUrl
                ? """{"products":[{"id":"synthetic-gemini","title":"Gemini"}]}""" : "[]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) });
        }
    }
}
