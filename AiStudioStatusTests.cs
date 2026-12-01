using System.Net;
using System.Text.Json;

namespace AiBurgerClock;

internal static class AiStudioStatusTests
{
    private static readonly AiStudioPageText Healthy = new("en-US", "All Tiers", AiStudioStatusPage.OperationalBanner,
        [new("API", ""), new("Multimodal Live API", ""), new("Google AI Studio", "")], []);

    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Synthetic AI Studio status: " + name);
            count++;
        }
        Check(AiStudioStatusPage.Parse(Healthy).Status == OfficialStatus.Operational, "green banner and all three unmarked Today cells");
        var json = JsonSerializer.Serialize(Healthy, AiStudioStatusJson.Default.AiStudioPageText);
        Check(AiStudioStatusPage.Parse(AiStudioStatusPage.Decode(json)).Status == OfficialStatus.Operational,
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
            var assessment = AiStudioStatusPage.Parse(page);
            Check(assessment.Status == severity && assessment.Reason == component.Name, component.Name + " explicit Today status " + text);
        }

        foreach (string state in new[] { "Resolved", "Mitigated" })
            Check(AiStudioStatusPage.Parse(Healthy with { Incidents = [new("Synthetic historic case", state)] }).Status == OfficialStatus.Operational,
                "only closed history is operational: " + state);
        var active = Healthy with { Incidents = [new("Synthetic live case", "Detected"), new("Synthetic historic case", "Resolved")] };
        Check(AiStudioStatusPage.Parse(active) is { Status: OfficialStatus.Degraded, IncidentTitle: "Synthetic live case" },
            "latest nonterminal update is an advisory incident");
        Check(AiStudioStatusPage.Parse(active with { Banner = "Major Outage" }).Status == OfficialStatus.MajorOutage,
            "an explicit outage is not downgraded by an active incident with no severity wording");
        Check(AiStudioStatusPage.Parse(active with { Banner = "We are working to resolve the issues as quickly as possible." }).Status == OfficialStatus.Degraded,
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
            Healthy with { Incidents = [new("Synthetic case", "")] },
            Healthy with { Incidents = [new("Synthetic case", "Unrecognized")] },
            Healthy with { Incidents = null! },
            null
        })
            Check(AiStudioStatusPage.Parse(malformed).Status == OfficialStatus.Unknown, "missing, non-English or unknown fields remain unknown");

        var now = new DateTimeOffset(2032, 3, 4, 0, 0, 0, TimeSpan.Zero);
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
        var warning = AiStudioStatusPage.Parse(active);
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
        Check(AiStudioStatusPage.Combine(workspace with { Status = OfficialStatus.Unknown }, AiStudioStatusPage.Parse(Healthy), now)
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
        reader.Throw = true;
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        Check(monitor.Snapshot().Single(s => s.Provider == ProviderKind.Gemini) is
            { Status: OfficialStatus.Operational, GoogleSources.StudioStatus: OfficialStatus.Unknown },
            "failed independent read changes only the Studio sub-status");
        return count;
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
