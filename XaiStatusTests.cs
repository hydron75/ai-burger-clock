using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

// Synthetic public-feed fixtures only. No account, browser, or network access.
internal static class XaiStatusTests
{
    internal const string EmptyRss = "<rss version=\"2.0\"><channel><title>xAI Status</title></channel></rss>";
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 1, 0, 0, TimeSpan.Zero);
    private static readonly (string Id, string Name)[] Catalog =
    [
        ("agent-sdk", "Agent SDK"), ("android-app", "Grok Android"), ("api-global", "Global API"), ("api-us", "US API"),
        ("automations", "Automations"), ("cloud-agents", "Cloud Agents"), ("cursor-cli", "CLI"), ("cursor-com", "cursor.com"),
        ("cursor-desktop", "Desktop"), ("cursor-ios", "Cursor iOS"), ("enterprise-dashboard", "Enterprise Dashboard"),
        ("grok-bot", "Grok Bot"), ("grok-com", "grok.com"), ("grok-in-x", "Grok X"), ("ios-app", "Grok iOS"),
        ("origin", "Origin"), ("review-agents", "Review Agents"), ("third-party-models", "Third-party models"), ("voice", "Voice")
    ];
    internal static string SummaryJson => Summary();
    internal const string IncidentsJson = "{\"incidents\":[]}";

    private static object[] ComponentItems(string? omit = null, string? changed = null, string value = "available") =>
        Catalog.Where(item => item.Id != omit).Select(item => (object)new
            { id = item.Id, name = item.Name, status = item.Id == changed ? value : "available" }).ToArray();
    private static string Summary(string? omit = null, string? changed = null, string value = "available") =>
        JsonSerializer.Serialize(new { status = new { indicator = "none", description = "Synthetic overall status" }, components = ComponentItems(omit, changed, value) });
    private static string History(params object[] incidents) => JsonSerializer.Serialize(new { incidents });
    private static object Incident(string id = "synthetic-incident", string state = "investigating", string impact = "major", params string[] components) =>
        new { id, name = "Synthetic issue", status = state, impact, created_at = "2026-01-01T00:00:00Z",
            updated_at = "2026-01-01T00:00:00Z", resolved_at = state == "resolved" ? "2026-01-01T00:00:00Z" : null,
            incident_updates = System.Array.Empty<object>(), components = components.Select(slug => new { slug, name = "Synthetic component" }).ToArray() };
    internal static string Rss(params XElement[] items) => new XElement("rss", new XAttribute("version", "2.0"),
        new XElement("channel", new XElement("title", "xAI Status"), items)).ToString();
    internal static XElement Item(string service = "grok-com", string id = "synthetic-incident", string state = "investigating", string severity = "disruption") =>
        new("item", new XElement("title", "[Synthetic product] Investigating synthetic issue"),
            new XElement("link", "https://status.x.ai/" + service + "/" + id), new XElement("guid", new XAttribute("isPermaLink", "false"), id),
            new XElement("description", new XCData($"<p>Status: {state.ToUpperInvariant()}</p><p>Severity: {severity}</p><p>Updates: Investigating old text; contains &amp; HTML.</p>")),
            new XElement("pubDate", "Fri, 01 Jan 2010 00:00:00 GMT"), new XElement("category", severity), new XElement("category", state));

    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool value, string label)
        { count++; if (!value) throw new InvalidOperationException("xAI status: " + label); }
        Check(new XaiStatusFeed().Parse(EmptyRss, SummaryJson, IncidentsJson, Now).Status == OfficialStatus.Operational,
            "native data.x.ai available summary is healthy with the complete required slug catalog");
        ProviderStatus Parse(string rss = EmptyRss, string? summary = null, string? history = null) =>
            new XaiStatusFeed().Parse(rss, summary ?? SummaryJson, history ?? IncidentsJson, Now);

        var healthy = Parse();
        Check(healthy.Status == OfficialStatus.Operational && healthy.Reason == XaiStatusFeed.HealthyReason,
            "empty valid RSS plus operational Cursor catalog is healthy under the approved incident-feed rule");
        Check(RecommendationPolicy.Calculate(AgentState.FullThrottle, healthy.Status) == Recommendation.Go,
            "incident-free xAI is GO, not permanently gray");
        Check(healthy.LastSuccessfulCheckUtc == Now && healthy.AssessmentIssue.Length == 0, "normal receipt uses the injected clock");
        CheckInformationNotices(Check);
        var november05Catalog = JsonNode.Parse(SummaryJson)!;
        var november05Component = november05Catalog["components"]!.AsArray().Single(item => (string?)item!["id"] == "review-agents")!;
        november05Component["id"] = "bugbot"; november05Component["name"] = "Bugbot";
        var november05Summary = JsonNode.Parse(SummaryJson)!;
        november05Summary["components"] = november05Catalog["components"]!.DeepClone();
        var november05 = Parse(summary: november05Summary.ToJsonString());
        Check(november05.Status == OfficialStatus.Unknown && november05.AssessmentIssue.Contains("필수 구성 요소 누락", StringComparison.Ordinal),
            "November 05 Bugbot catalog cannot replace the required Review Agents component");
        var legacyCatalog = november05Catalog.DeepClone();
        var legacyComponent = legacyCatalog["components"]!.AsArray().Single(item => (string?)item!["id"] == "third-party-models")!;
        legacyComponent["id"] = "review-agents"; legacyComponent["name"] = "Review Agents";
        var legacySummary = JsonNode.Parse(SummaryJson)!;
        legacySummary["components"] = legacyCatalog["components"]!.DeepClone();
        var legacy = Parse(summary: legacySummary.ToJsonString());
        Check(legacy.Status == OfficialStatus.Unknown && legacy.AssessmentIssue.Contains("필수 구성 요소 누락", StringComparison.Ordinal),
            "legacy Review Agents catalog cannot replace the required Third-party models component");
        var thirdPartyIncident = Parse(history: JsonSerializer.Serialize(new { incidents = new[] { Incident(components: ["third-party-models"]) } }));
        Check(thirdPartyIncident.Status == OfficialStatus.PartialOutage && thirdPartyIncident.RelevantComponent == "Cursor · Third-party models",
            "Third-party models JSON incident contributes to Cursor work status");
        var reviewAgentsIncident = Parse(history: JsonSerializer.Serialize(new { incidents = new[] { Incident(components: ["review-agents"]) } }));
        Check(reviewAgentsIncident.Status == OfficialStatus.PartialOutage && reviewAgentsIncident.RelevantComponent == "Cursor · Review Agents",
            "Review Agents JSON incident contributes to Cursor work status with the public display name");
        Check(QuotaProviders.All.SequenceEqual([QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Gemini, QuotaProvider.Xai, QuotaProvider.Antigravity])
            && ProviderNames.Provider(ProviderKind.Xai) == "xAI" && ProviderNames.Quota(QuotaProvider.Xai) == "xAI",
            "xAI weekly quota is appended without changing the existing official status provider");
        Check(ProviderStatusPages.For(ProviderKind.Xai).AbsoluteUri == "https://status.x.ai/",
            "xAI retains the fixed official status destination");

        (string Path, string Label)[] mappings =
        [
            ("grok-com", "Grok · grok.com"), ("ios-app", "Grok · iOS"), ("android-app", "Grok · Android"),
            ("grok-in-x", "Grok · X"), ("grok-build", "Grok Build"), ("voice", "Grok · Voice"),
            ("office-workspace-plugins", "Grok · Office/Workspace Plugins"), ("api-global", "Grok API · Global"), ("api-us", "Grok API · US"),
            ("cursor-desktop", "Cursor · Desktop"), ("cursor-ios", "Cursor · iOS"), ("cursor-cli", "Cursor · CLI"),
            ("cloud-agents", "Cursor · Cloud Agents"), ("automations", "Cursor · Automations"), ("bugbot", "Cursor · Bugbot"),
            ("third-party-models", "Cursor · Third-party models"),
            ("review-agents", "Cursor · Review Agents"), ("agent-sdk", "Cursor · Agent SDK"), ("cursor-com", "Cursor · cursor.com"), ("origin", "Cursor · Origin"),
            ("enterprise-dashboard", "Cursor · Enterprise Dashboard"), ("grok-bot", "Grok Bot")
        ];
        foreach (var (path, label) in mappings)
        {
            var status = Parse(Rss(Item(path)));
            Check(status.Status == OfficialStatus.PartialOutage && status.RelevantComponent == label, "RSS product mapping: " + path);
            Check(status.IncidentId == "synthetic-incident", "public incident ID preserved: " + path);
        }
        foreach (string state in new[] { "investigating", "identified", "monitoring", "ongoing", "resolved" })
        foreach (string severity in new[] { "info", "disruption", "outage" })
        {
            var ignored = Parse(Rss(Item("imagine", state: state, severity: severity)));
            Check(ignored.Status == OfficialStatus.Operational && ignored.AssessmentIssue.Length == 0 &&
                ignored.IncidentId.Length == 0 && ignored.PendingXaiIncidentIds.Length == 0 && ignored.XaiMissingIncidents.Count == 0,
                "Imagine is outside work status and tracking: " + state + "/" + severity);
        }
        foreach (bool imagineFirst in new[] { false, true })
        foreach (string state in new[] { "investigating", "resolved" })
        {
            var items = new[] { Item("grok-bot"), Item("imagine", state: state, severity: "outage") };
            if (imagineFirst) Array.Reverse(items);
            var mixed = Parse(Rss(items));
            Check(mixed.Status == OfficialStatus.PartialOutage && mixed.RelevantComponent == "Grok Bot" && mixed.AssessmentIssue.Length == 0,
                "ignored Imagine observation neither escalates nor resolves another product sharing the ID");
        }
        var ignoredTracker = new XaiStatusFeed();
        _ = ignoredTracker.Parse(Rss(Item("grok-bot")), SummaryJson, IncidentsJson, Now);
        var ignoredOnly = ignoredTracker.Parse(Rss(Item("imagine")), SummaryJson, IncidentsJson, Now.AddHours(1));
        Check(ignoredOnly.Status == OfficialStatus.Unknown && ignoredOnly.XaiMissingIncidents.Count == 1,
            "Imagine alone does not hide disappearance of a previously affected work product");
        var ignoredRestart = new XaiStatusFeed(); ignoredRestart.Restore(ignoredOnly);
        var ignoredExpired = ignoredRestart.Parse(Rss(Item("imagine")), SummaryJson, IncidentsJson, Now.AddHours(25));
        Check(ignoredExpired.Status == OfficialStatus.Operational && ignoredExpired.XaiRecoveryUnconfirmed && ignoredExpired.PendingXaiIncidentIds.Length == 0,
            "Imagine does not pin a work incident ID past its persisted 24-hour disappearance period");
        var unsafeImagine = Item("imagine");
        unsafeImagine.Element("link")!.Value = "https://untrusted.example/imagine/synthetic-incident";
        Check(Parse(Rss(unsafeImagine)).Status == OfficialStatus.Unknown, "Imagine exclusion never bypasses the trusted-link boundary");
        foreach (var item in Catalog)
        {
            var status = Parse(summary: Summary(changed: item.Id, value: "info"));
            Check(status.Status == OfficialStatus.Operational && status.XaiNotice is { Scope.Length: > 0 },
                "each expected component can show an operational notice: " + item.Name);
        }
        foreach (var (severity, expected) in new[] { ("info", OfficialStatus.Operational), ("disruption", OfficialStatus.PartialOutage), ("outage", OfficialStatus.MajorOutage) })
            Check(Parse(Rss(Item(severity: severity))).Status == expected, "RSS severity mapping: " + severity);
        foreach (string phase in new[] { "investigating", "identified", "monitoring", "ongoing", "active" })
            Check(Parse(Rss(Item(state: phase))).Status == OfficialStatus.PartialOutage, "recognized open RSS phase: " + phase);
        foreach (string path in mappings.Select(item => item.Path).Append("future-product"))
            Check(Parse(Rss(Item(path, state: "resolved", severity: "outage"))).Status == OfficialStatus.Operational,
                "resolved old Investigating title/body never asserts a current outage: " + path);
        var distantDates = Parse(Rss(Item(state: "resolved")));
        Check(distantDates.CheckedAtUtc == Now && distantDates.Status == OfficialStatus.Operational, "old publication dates are not transport staleness");

        var duplicate = Parse(Rss(Item("grok-bot"), Item("cursor-cli"), Item("cursor-cli")),
            history: History(Incident(components: ["grok-bot", "cursor-cli"])));
        Check(duplicate.IncidentId == "synthetic-incident" && duplicate.IncidentTitle == "[Synthetic product] Investigating synthetic issue | Synthetic issue",
            "same GUID in repeated products and JSON is deduplicated by episode without discarding titles");
        Check(duplicate.RelevantComponent.Contains("Grok Bot", StringComparison.Ordinal) && duplicate.RelevantComponent.Contains("Cursor · CLI", StringComparison.Ordinal),
            "duplicate episode retains all affected products");
        var worst = Parse(Rss(Item("grok-build", severity: "outage"), Item("grok-bot", id: "synthetic-second")),
            summary: Summary(changed: "cursor-cli", value: "info"));
        Check(worst.Status == OfficialStatus.MajorOutage && worst.RelevantComponent.Contains("Grok Build", StringComparison.Ordinal) &&
            worst.RelevantComponent.Contains("Grok Bot", StringComparison.Ordinal) && worst.XaiNotice?.Scope == "Cursor · CLI",
            "worst status with every outage scope and separate information notice");
        var titleOnly = Parse(history: History([Incident(components: [])]));
        Check(titleOnly.Status == OfficialStatus.Unknown && titleOnly.IncidentId.Length == 0 && titleOnly.UncertainIncidentId.Length > 0,
            "unscoped ongoing event is CHECK, not a fabricated all-product outage");
        var partlyScoped = Parse(history: History([Incident(components: ["grok-bot", "future-component"])]));
        Check(partlyScoped.Status == OfficialStatus.PartialOutage && partlyScoped.AssessmentIssue.Length > 0, "known affected product wins alongside uncertain scope");
        var resolvedJson = Parse(history: JsonSerializer.Serialize(new { incidents = new[] { Incident(state: "resolved", impact: "critical") } }));
        Check(resolvedJson.Status == OfficialStatus.Operational, "resolved JSON event without a scope is historical only");
        var conflicting = Parse(Rss(Item()), history: JsonSerializer.Serialize(new { incidents = new[] { Incident(state: "resolved", components: ["grok-com"]) } }));
        Check(conflicting.Status == OfficialStatus.PartialOutage && conflicting.AssessmentIssue.Contains("상충", StringComparison.Ordinal),
            "resolved observation cannot erase a still-open observation from another source");
        var oppositeConflict = Parse(Rss(Item(state: "resolved")), history: History([Incident(components: ["cursor-cli"])]));
        Check(oppositeConflict.Status == OfficialStatus.PartialOutage && oppositeConflict.AssessmentIssue.Length > 0, "cross-source conflict is symmetric");
        Check(Parse(summary: Summary(changed: "cursor-cli", value: "outage")).Status == OfficialStatus.MajorOutage,
            "healthy complete catalog cannot erase a summary component outage");
        Check(Parse(summary: Summary(changed: "cursor-cli", value: "outage")).Status == OfficialStatus.MajorOutage,
            "healthy summary cannot erase a complete-catalog component outage");

        foreach (string id in Catalog.Select(item => item.Id))
        {
            Check(Parse(summary: Summary(omit: id)).Status == OfficialStatus.Unknown, "missing expected component is CHECK: " + id);
            Check(Parse(summary: Summary(omit: id), history: History(Incident(state: "resolved", components: [id]))).Status == OfficialStatus.Unknown, "history cannot replace a missing current catalog entry: " + id);
        }
        foreach (string bad in new[] { "", "<html>Forbidden</html>", "<rss>", "<rss version=\"2.0\"/>",
            "<!DOCTYPE rss [<!ENTITY x SYSTEM 'file:///must-not-read'>]><rss version=\"2.0\"><channel><title>&x;</title></channel></rss>" })
            Check(Parse(bad).Status == OfficialStatus.Unknown, "malformed/DTD feed cannot produce GO");
        foreach (var bad in new[] { Item("future-product"), Item(state: "future-phase"), Item(severity: "future-impact") })
            Check(Parse(Rss(bad)).Status == OfficialStatus.Unknown, "unknown ongoing scope/state/severity is CHECK");
        foreach (string link in new[] { "https://untrusted.example/grok-com/synthetic-incident", "file:///grok-com/synthetic-incident", "https://status.x.ai/grok-com/synthetic-incident?redirect=bad" })
        {
            var item = Item(); item.Element("link")!.Value = link;
            Check(Parse(Rss(item)).Status == OfficialStatus.Unknown, "untrusted or changed RSS product link is not executed or inferred");
        }
        foreach (string bad in new[] { "", "{}", "[]", "{bad", "{\"components\":null}" })
        {
            Check(Parse(summary: bad).Status == OfficialStatus.Unknown, "bad catalog receipt is CHECK");
            Check(Parse(Rss(Item(severity: "outage")), summary: bad).Status == OfficialStatus.MajorOutage, "confirmed RSS outage survives a malformed catalog");
        }
        Check(Parse(summary: Summary(changed: "grok-bot", value: "new-state")).Status == OfficialStatus.Unknown, "unknown expected component state cannot be green");

        var tracker = new XaiStatusFeed();
        var notifications = new RecommendationNotifications();
        bool Notice(ProviderStatus status) => notifications.Observe(ProviderKind.Xai, AgentState.FullThrottle,
            RecommendationPolicy.Calculate(AgentState.FullThrottle, status.Status), true);
        var baseline = tracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now);
        Check(!Notice(baseline), "first normal observation has no alert");
        var open = tracker.Parse(Rss(Item("grok-bot")), SummaryJson, IncidentsJson, Now.AddMinutes(5));
        Check(Notice(open), "confirmed issue after GO produces one work recommendation");
        for (int poll = 2; poll <= 4; poll++)
        {
            var missing = tracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(poll * 5));
            Check(missing.Status == OfficialStatus.Unknown && missing.UncertainIncidentId == "synthetic-incident", "unresolved disappearance stays uncertain on every later poll");
            Check(!Notice(missing), "disappearance cannot send a false recovery");
        }
        var closed = tracker.Parse(Rss(Item("grok-bot", state: "resolved")), SummaryJson, IncidentsJson, Now.AddMinutes(25));
        Check(closed.Status == OfficialStatus.Operational && Notice(closed), "explicit resolution releases the tracked incident and sends one recovery");
        Check(!Notice(tracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(30))), "resolved episode can age out without duplicate recovery");
        var restarted = new XaiStatusFeed();
        restarted.Restore(open);
        var missingAfterRestart = restarted.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddHours(2));
        Check(missingAfterRestart.Status == OfficialStatus.Unknown && missingAfterRestart.UncertainIncidentId == open.IncidentId,
            "cached unresolved identity is retained across restart instead of a fabricated recovery");
        var secondRestart = new XaiStatusFeed();
        secondRestart.Restore(missingAfterRestart);
        Check(secondRestart.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddHours(3)).Status == OfficialStatus.Unknown,
            "cached disappearance diagnostics also retain the unresolved identity across another restart");
        Check(restarted.Parse(Rss(Item("grok-bot", state: "resolved")), SummaryJson, IncidentsJson, Now.AddHours(3)).Status == OfficialStatus.Operational,
            "explicit resolution releases an identity restored from cache");
        var longIds = Enumerable.Range(0, 4).Select(index => new string((char)('a' + index), 128)).ToArray();
        var longTracker = new XaiStatusFeed();
        _ = longTracker.Parse(Rss(longIds.Select(id => Item(id: id)).ToArray()), SummaryJson, IncidentsJson, Now);
        var longMissing = longTracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(5));
        Check(longMissing.PendingXaiIncidentIds.Length == 515 && longMissing.UncertainIncidentId.Length == 500,
            "full pending identities remain distinct from truncated visible diagnostics");
        var longRestart = new XaiStatusFeed(); longRestart.Restore(longMissing);
        Check(longRestart.Parse(Rss(longIds.Select(id => Item(id: id, state: "resolved")).ToArray()), SummaryJson,             IncidentsJson, Now.AddMinutes(10)).Status == OfficialStatus.Operational,
            "truncated display ID never creates a phantom event after restart and explicit resolution");
        CheckMissingIncidentRelease(Check);
        CheckResolutionAfterScopeChange(Check);
        CheckMissingIncidentExpiry(Check);
        CheckLostTrackingReset(Check);
        var detail = StatusPanelModel.Card(baseline, AgentState.FullThrottle);
        Check(detail.Detail.Contains("공식 사건 피드 기준", StringComparison.Ordinal) &&
            !detail.Detail.Contains("사용량 보기", StringComparison.Ordinal) &&
            !detail.Detail.Contains("grok.com/dashboard", StringComparison.Ordinal) &&
            !detail.Detail.Contains("공유 주간 한도 값은 조회하지 않습니다.", StringComparison.Ordinal),
            "shared xAI detail retains incident-feed scope without a usage link or obsolete quota exclusion");
        Check(TrayPresentation.ProviderNotification(ProviderKind.Xai, Recommendation.Stop, open.Reason, ProviderNames.Provider).Body.Contains("Grok Bot", StringComparison.Ordinal), "problem notification includes affected product");
        Check(TrayPresentation.ProviderNotification(ProviderKind.Xai, Recommendation.Go, closed.Reason, ProviderNames.Provider).Body.Contains("Grok·Cursor·Grok Bot", StringComparison.Ordinal), "recovery notification names the product scope without claiming runtime availability");
        CheckNativeJsonSchema(Check);
        CheckIgnoredComponentDiagnostics(Check);

        for (int missing = 0; missing < 3; missing++)
        {
            string?[] inputs = [EmptyRss, SummaryJson, IncidentsJson]; inputs[missing] = null;
            var partial = new XaiStatusFeed().Parse(inputs[0], inputs[1], inputs[2], Now);
            Check(partial.Status == OfficialStatus.Unknown && partial.AssessmentIssue.Contains("수신 실패", StringComparison.Ordinal), "each required source failure is CHECK");
            Check(partial.LastSuccessfulCheckUtc == Now && partial.Source.Contains("[수신 실패]", StringComparison.Ordinal), "partial receipt is distinct from total transport failure");
        }
        var partialOutage = new XaiStatusFeed().Parse(Rss(Item()), null, IncidentsJson, Now);
        Check(partialOutage.Status == OfficialStatus.PartialOutage && partialOutage.AssessmentIssue.Length > 0, "fresh confirmed RSS problem wins over partial transport failure");
        using var handler = new FakeHandler();
        using var http = new HttpClient(handler);
        var client = new ProviderStatusClient(http, () => Now);
        var fetched = await client.FetchAsync(ProviderKind.Xai, CancellationToken.None);
        Check(fetched.Status == OfficialStatus.Operational && handler.Requests.Count == 3 && handler.Requests.Distinct().Count() == 3, "one xAI poll reads only three fixed official public URLs");
        Check(handler.AcceptsXml && handler.HasUserAgent, "RSS Accept and versioned User-Agent are set without cookies or auth");
        handler.Failed.Add(XaiStatusFeed.SummaryUrl);
        Check((await client.FetchAsync(ProviderKind.Xai, CancellationToken.None)).Status == OfficialStatus.Unknown, "client retains partial successful receipts");
        handler.Failed.UnionWith([XaiStatusFeed.RssUrl, XaiStatusFeed.SummaryUrl, XaiStatusFeed.IncidentsUrl]);
        bool threw = false;
        try { await client.FetchAsync(ProviderKind.Xai, CancellationToken.None); }
        catch (HttpRequestException) { threw = true; }
        Check(threw, "total transport failure propagates to the existing monitor STALE policy");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        bool stopped = false;
        try { await client.FetchAsync(ProviderKind.Xai, cancelled.Token); }
        catch (OperationCanceledException) { stopped = true; }
        Check(stopped, "shutdown cancellation is never converted to a successful receipt");
        using (var partialHandler = new FakeHandler { RssOverride = Rss(Item("grok-bot")), OversizedUrl = XaiStatusFeed.SummaryUrl })
        using (var partialHttp = new HttpClient(partialHandler))
        {
            var partial = await new ProviderStatusClient(partialHttp, () => Now).FetchAsync(ProviderKind.Xai, CancellationToken.None);
            Check(partial.Status == OfficialStatus.PartialOutage && partial.AssessmentIssue.Contains("수신 실패", StringComparison.Ordinal),
                "one oversized body never erases a completed RSS outage");
        }
        using (var partialHandler = new FakeHandler { RssOverride = Rss(Item("grok-bot")), BlockedUrl = XaiStatusFeed.SummaryUrl })
        using (var partialHttp = new HttpClient(partialHandler))
        using (var deadline = new CancellationTokenSource())
        {
            var partialClient = new ProviderStatusClient(partialHttp, () => Now);
            var pending = partialClient.FetchAsync(ProviderKind.Xai, deadline.Token, CancellationToken.None);
            await partialHandler.Blocked.Task.WaitAsync(TimeSpan.FromSeconds(5));
            deadline.Cancel(); // Same distinction as StatusMonitor: request deadline, not lifetime.
            var partial = await pending;
            Check(partial.Status == OfficialStatus.PartialOutage && partial.AssessmentIssue.Length > 0,
                "monitor request deadline retains already received source evidence");
        }
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-xai-restart-").FullName;
        try
        {
            var store = new UsageStore(Path.Combine(directory, "synthetic.db"));
            var schedule = AgentSchedule.GetSnapshot(Now);
            await store.SaveProviderAsync(open, schedule, Recommendation.Stop);
            using var offlineHandler = new TestStatusHttpHandler { Offline = true };
            using var offlineHttp = new HttpClient(offlineHandler);
            using (var monitor = new StatusMonitor(new ProviderStatusClient(offlineHttp, () => Now.AddHours(1)), store,
                () => Now.AddHours(1), pollInterval: TimeSpan.FromHours(1)))
            {
                monitor.Start();
                await MonitorTests.WaitUntilAsync(() => !monitor.IsRefreshing && monitor.NextRefreshUtc.HasValue &&
                    monitor.Snapshot().Single(state => state.Provider == ProviderKind.Xai).CheckedAtUtc == Now.AddHours(1));
                await monitor.StopAsync();
            }
            var cache = (await store.ReadLatestStatusesAsync()).Single(state => state.Provider == ProviderKind.Xai);
            Check(cache.Status == OfficialStatus.Stale && cache.IncidentId.Length == 0 && cache.PendingXaiIncidentIds == "synthetic-incident",
                "complete failure clears current outage display but preserves independent pending ID in SQLite");
            using var restartHandler = new TestStatusHttpHandler();
            using var restartHttp = new HttpClient(restartHandler);
            using var restartedMonitor = new StatusMonitor(new ProviderStatusClient(restartHttp, () => Now.AddHours(2)), store,
                () => Now.AddHours(2), pollInterval: TimeSpan.FromHours(1));
            restartedMonitor.Start();
            await MonitorTests.WaitUntilAsync(() => !restartedMonitor.IsRefreshing && restartedMonitor.NextRefreshUtc.HasValue &&
                restartedMonitor.Snapshot().Single(state => state.Provider == ProviderKind.Xai).CheckedAtUtc == Now.AddHours(2));
            await restartedMonitor.StopAsync();
            Check(restartedMonitor.Snapshot().Single(state => state.Provider == ProviderKind.Xai).Status == OfficialStatus.Unknown,
                "open event then total failure then restart cannot produce a false GO from an empty feed");
            var overflow = open with { AssessmentIssue = new string('한', 9000) };
            await store.SaveProviderAsync(overflow, schedule, Recommendation.Stop);
            Check((await store.ReadLatestStatusesAsync()).Single(state => state.Provider == ProviderKind.Xai).PendingXaiIncidentIds == "synthetic-incident",
                "oversized optional diagnostics cannot delete the separate bounded restart state");
            await CheckLongPendingListAsync(directory, Check);
        }
        finally { Directory.Delete(directory, recursive: true); }
        await CheckMissingIncidentStorageAsync(Check);
        await CheckStartupReadFailureAsync(open, false, Check);
        await CheckStartupReadFailureAsync(open, true, Check);
        await CheckStartupReadFailureAsync(healthy, true, Check);
        CheckLateRestoreMerge(open, Check);
        CheckLateRestoreAfterLiveEvidence(healthy, Check);
        foreach (string pending in new[] { "synthetic-incident", "?", "" })
        {
            var saved = healthy with
            {
                PendingXaiIncidentIds = pending,
                XaiMissingIncidents = pending.Length == 0 ? [] : [new(pending, Now.AddHours(-1))],
                XaiIncidentExpiryNote = pending.Length == 0 ? XaiStatusFeed.ExpiryNote : "",
                XaiRecoveryUnconfirmed = pending.Length == 0
            };
            await CheckStartupReadFailureAsync(saved, false, Check, failRetry: true);
        }
        await CheckNoticeStorageAsync(Check);
        return count;
    }

    private static void CheckLateRestoreMerge(ProviderStatus open, Action<bool, string> check)
    {
        foreach (bool alreadyMissing in new[] { false, true })
        {
            var feed = new XaiStatusFeed();
            var live = feed.Parse(Rss(Item()), SummaryJson, IncidentsJson, Now);
            if (alreadyMissing) feed.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(1));
            feed.Restore(open with
            {
                CheckedAtUtc = Now.AddHours(-1), IncidentTitle = "Synthetic old title",
                XaiMissingIncidents = [new(open.IncidentId, Now.AddHours(-25))]
            });
            var missing = feed.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(2));
            check(missing.Status == OfficialStatus.Unknown && missing.UncertainIncidentTitle == live.IncidentTitle &&
                missing.XaiMissingIncidents.Single().MissingSinceUtc == Now.AddMinutes(alreadyMissing ? 1 : 2),
                "late cache cannot replace a live title or restart an old disappearance clock");
        }

        // The first cached incident is already live; the ones after it must still be restored.
        const string other = "synthetic-other";
        var merged = new XaiStatusFeed();
        merged.Parse(Rss(Item()), SummaryJson, IncidentsJson, Now);
        merged.Restore(open with
        {
            CheckedAtUtc = Now.AddHours(-1), PendingXaiIncidentIds = open.IncidentId + "," + other,
            XaiMissingIncidents = [new(other, Now.AddHours(-2))]
        });
        var resolved = merged.Parse(Rss(Item(state: "resolved")), SummaryJson, IncidentsJson, Now.AddMinutes(1));
        check(resolved.Status == OfficialStatus.Unknown && resolved.PendingXaiIncidentIds == other &&
            resolved.XaiMissingIncidents.Single() == new XaiMissingIncident(other, Now.AddHours(-2)) &&
            RecommendationPolicy.Calculate(AgentState.FullThrottle, resolved.Status) == Recommendation.Check,
            "resolving the live incident keeps another incident restored from the late cache");
    }

    // The database could not be read at startup, so live responses arrive before the cached tracking.
    private static void CheckLateRestoreAfterLiveEvidence(ProviderStatus healthy, Action<bool, string> check)
    {
        ProviderStatus Read(XaiStatusFeed feed, int minutes, string rss) =>
            feed.Parse(rss, SummaryJson, IncidentsJson, Now.AddMinutes(minutes));
        ProviderStatus Cached(string id) => healthy with
        {
            Status = OfficialStatus.Unknown, CheckedAtUtc = Now.AddMinutes(-10), PendingXaiIncidentIds = id,
            XaiMissingIncidents = [new(id, Now.AddHours(-24).AddMinutes(2))]
        };

        foreach (string id in new[] { "synthetic-incident", "?" })
        {
            var reappeared = new XaiStatusFeed();
            Read(reappeared, 0, Rss(Item(state: "future-state")));
            reappeared.Restore(Cached(id));
            var absent = Read(reappeared, 5, EmptyRss);
            check(absent.Status == OfficialStatus.Unknown && absent.PendingXaiIncidentIds == id &&
                absent.XaiMissingIncidents.Single().MissingSinceUtc == Now.AddMinutes(5),
                "an incident seen live restarts its 24-hour absence despite the older cached clock: " + id);
        }

        var resolved = new XaiStatusFeed();
        Read(resolved, 0, Rss(Item(state: "resolved")));
        resolved.Restore(Cached("synthetic-incident"));
        var released = Read(resolved, 5, EmptyRss);
        check(released is { Status: OfficialStatus.Operational, PendingXaiIncidentIds: "", XaiRecoveryUnconfirmed: false },
            "a live resolution is not undone by an older cached incident");

        // One source says resolved while another still lists it: not a resolution.
        var conflicting = new XaiStatusFeed();
        conflicting.Parse(Rss(Item("future-product")), SummaryJson, History(Incident(state: "resolved", components: ["grok-bot"])), Now);
        conflicting.Restore(Cached("synthetic-incident"));
        check(Read(conflicting, 5, EmptyRss) is { Status: OfficialStatus.Unknown, PendingXaiIncidentIds: "synthetic-incident" },
            "a disputed live resolution keeps the cached incident");

        var unseen = new XaiStatusFeed();
        Read(unseen, 0, EmptyRss);
        unseen.Restore(Cached("synthetic-incident"));
        check(unseen.WithTracking(healthy) is { PendingXaiIncidentIds: "synthetic-incident", XaiMissingIncidents.Count: 1 },
            "an incident never seen live is still restored with its cached clock");

        foreach (bool outage in new[] { true, false })
        {
            var recovering = new XaiStatusFeed();
            Read(recovering, 0, outage ? Rss(Item()) : EmptyRss);
            recovering.Restore(healthy with { XaiRecoveryUnconfirmed = true });
            var recovered = Read(recovering, 5, outage ? Rss(Item(state: "resolved")) : EmptyRss);
            check(recovered.Status == OfficialStatus.Operational && recovered.XaiRecoveryUnconfirmed == !outage,
                "only a new live outage replaces the cached unconfirmed recovery, outage=" + outage);
        }
    }

    private static async Task CheckStartupReadFailureAsync(ProviderStatus initial, bool outage, Action<bool, string> check,
        bool failRetry = false)
    {
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-xai-load-").FullName;
        try
        {
            string database = Path.Combine(directory, "synthetic.db");
            var store = new UsageStore(database);
            var now = Now;
            var schedule = AgentSchedule.GetSnapshot(now);
            await store.SaveProviderAsync(initial, schedule, RecommendationPolicy.Calculate(schedule.State, initial.Status));
            // Make startup fail, then restore the database before the first HTTP response can be saved.
            File.Move(database, database + ".saved");
            Directory.CreateDirectory(database);
            using var handler = new TestStatusHttpHandler();
            if (outage) handler.XaiRss = Rss(Item("grok-bot", "another", severity: "outage"));
            handler.BeforeResponseAsync = (number, _) =>
            {
                if (number == 1)
                {
                    Directory.Delete(database);
                    File.Move(database + ".saved", database);
                }
                return Task.CompletedTask;
            };
            using var http = new HttpClient(handler);
            using var monitor = new StatusMonitor(new ProviderStatusClient(http, () => now), store, () => now);
            ProviderStatus Live() => monitor.Snapshot().Single(s => s.Provider == ProviderKind.Xai);
            monitor.Start();
            await MonitorTests.WaitUntilAsync(() => monitor.NextRefreshUtc.HasValue);
            check(Live().Status ==
                (outage ? OfficialStatus.MajorOutage : OfficialStatus.Unknown), "unread tracking cannot hide a confirmed outage or give GO");
            var cached = (await store.ReadLatestStatusesAsync()).Single(s => s.Provider == ProviderKind.Xai);
            if (failRetry || initial.Status == OfficialStatus.Operational)
            {
                var ticker = new StatusTicker(strictInput: true);
                if (failRetry)
                    ticker.Tick(schedule, [initial with { Status = OfficialStatus.MajorOutage }], TickReason.Initial);
                else
                {
                    check(cached.Status == OfficialStatus.Operational && monitor.StorageError.Length > 0,
                        "startup failure leaves the old healthy cache in place during a live outage");
                    ticker.Tick(schedule, [initial], TickReason.Initial);
                    check(ticker.Tick(schedule, [Live()], TickReason.ProviderChanged).ProviderAlerts.Count == 1,
                        "the live outage has raised its initial alert");
                }
                int recoveries = 0;
                monitor.Changed += () =>
                {
                    lock (ticker)
                        recoveries += ticker.Tick(schedule, [Live()], TickReason.ProviderChanged).ProviderAlerts.Count(a => a.Recovered);
                };
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                handler.Offline = failRetry;
                handler.BeforeResponseAsync = (_, token) => { started.TrySetResult(); return release.Task.WaitAsync(token); };
                var retry = monitor.RefreshOnceAsync();
                try
                {
                    await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    var expected = outage ? OfficialStatus.MajorOutage : OfficialStatus.Unknown;
                    check(monitor.StorageError.Length == 0 && Live().Status == expected && recoveries == 0,
                        "late tracking restore must not give GO or recovery before the next response");
                }
                finally { release.TrySetResult(); await retry; }
                if (!failRetry)
                    check(Live().Status == OfficialStatus.MajorOutage && recoveries == 0,
                        "the same outage after retry produces no recovery alert");
                else
                {
                    var saved = (await store.ReadLatestStatusesAsync()).Single(s => s.Provider == ProviderKind.Xai);
                    check(saved.Status == OfficialStatus.Unknown && saved.PendingXaiIncidentIds == initial.PendingXaiIncidentIds &&
                        saved.XaiMissingIncidents.SequenceEqual(initial.XaiMissingIncidents) &&
                        saved.XaiIncidentExpiryNote == initial.XaiIncidentExpiryNote &&
                        saved.XaiRecoveryUnconfirmed == initial.XaiRecoveryUnconfirmed && recoveries == 0,
                        "total failure after late restore persists pending, missing and unconfirmed recovery evidence");
                    var restarted = new XaiStatusFeed();
                    restarted.Restore(saved);
                    var next = restarted.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddHours(23).AddTicks(-1));
                    check(initial.PendingXaiIncidentIds.Length == 0
                        ? next.Status == OfficialStatus.Operational && next.XaiRecoveryUnconfirmed
                        : next.Status == OfficialStatus.Unknown, "restart respects the remaining grace period or silent recovery");
                }
                await monitor.StopAsync();
                return;
            }
            check(cached.PendingXaiIncidentIds == "synthetic-incident", "failed startup read cannot erase pending tracking");
            handler.XaiRss = Rss(Item("grok-bot", "another", state: "resolved"));
            await monitor.RefreshOnceAsync();
            check(monitor.StorageError.Length == 0 && Live() is
                { Status: OfficialStatus.Unknown, PendingXaiIncidentIds: "synthetic-incident", XaiMissingIncidents.Count: 1 },
                "retry restores tracking before processing a missing incident");
            now = Now.AddHours(24).AddTicks(-1);
            await monitor.RefreshOnceAsync();
            check(Live().Status == OfficialStatus.Unknown && Live().XaiMissingIncidents.Single().MissingSinceUtc == Now,
                "restored incident stays pending until 24 hours after its disappearance");
            now = Now.AddHours(24);
            await monitor.RefreshOnceAsync();
            check(Live() is { Status: OfficialStatus.Operational, XaiRecoveryUnconfirmed: true, PendingXaiIncidentIds: "" },
                "restored incident expires at 24 hours without a confirmed recovery");
            await monitor.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void CheckIgnoredComponentDiagnostics(Action<bool, string> check)
    {
        string SummaryWith(params string[] ids) => JsonSerializer.Serialize(new
        {
            status = new { indicator = "none", description = "Synthetic status" },
            components = ComponentItems().Concat(ids.Select(id => (object)new { id, name = "Synthetic ignored", status = "outage" }))
        });
        var diagnostics = new List<string>();
        var feed = new XaiStatusFeed(diagnostics.Add);
        void Read(string? summary) => feed.Parse(EmptyRss, summary, IncidentsJson, Now);
        Read(SummaryWith("synthetic-b", "synthetic-a"));
        Read(SummaryWith("synthetic-a", "synthetic-b", "synthetic-a"));
        check(diagnostics.Count == 1 && diagnostics[0] == "xAI 판정 제외 구성 요소: synthetic-a,synthetic-b",
            "same ignored summary set is logged once, regardless of order or duplicates");
        Read(SummaryWith("synthetic-a", "synthetic-c"));
        check(diagnostics.Count == 2 && diagnostics[1].EndsWith("synthetic-a,synthetic-c", StringComparison.Ordinal),
            "changed ignored summary set is logged again");
        Read(null);
        Read("{");
        Read(SummaryWith("synthetic-a", "synthetic-c"));
        check(diagnostics.Count == 2, "failed summary reads do not reset the last confirmed ignored set");
        Read(SummaryJson);
        Read(SummaryJson);
        check(diagnostics.Count == 3 && diagnostics[2] == "xAI 판정 제외 구성 요소: 없음",
            "an emptied ignored summary set is logged once");
        Read(SummaryWith("synthetic-a", "synthetic-c"));
        check(diagnostics.Count == 4, "an ignored summary set returning after disappearance is logged again");
        new XaiStatusFeed(diagnostics.Add).Parse(EmptyRss, SummaryWith("synthetic-a", "synthetic-c"), IncidentsJson, Now);
        check(diagnostics.Count == 5, "a fresh status client logs its first ignored set again");

        string[] many = Enumerable.Range(0, 33).Select(index => "synthetic-" + index.ToString("D2")).ToArray();
        Read(SummaryWith(many));
        many[^1] = "synthetic-99";
        Read(SummaryWith(many));
        check(diagnostics.Count == 7 && diagnostics[^1] == diagnostics[^2],
            "ignored set comparison uses the full set, even beyond the bounded log output");
        var emptyDiagnostics = new List<string>();
        var emptyFeed = new XaiStatusFeed(emptyDiagnostics.Add);
        emptyFeed.Parse(EmptyRss, SummaryJson, IncidentsJson, Now);
        emptyFeed.Parse(EmptyRss, SummaryJson, IncidentsJson, Now);
        check(emptyDiagnostics.Count == 1 && emptyDiagnostics[0] == "xAI 판정 제외 구성 요소: 없음",
            "the first confirmed empty set is logged once per client");
        int attempts = 0;
        var failingFeed = new XaiStatusFeed(_ => { attempts++; throw new IOException("Synthetic diagnostic failure"); });
        var first = failingFeed.Parse(EmptyRss, SummaryWith("synthetic-a"), IncidentsJson, Now);
        var repeated = failingFeed.Parse(EmptyRss, SummaryWith("synthetic-a"), IncidentsJson, Now);
        check(attempts == 1 && first.Status == OfficialStatus.Operational && repeated.Status == OfficialStatus.Operational,
            "a throwing diagnostic callback is still called only once for an unchanged set and cannot change status");
    }

    private static void CheckInformationNotices(Action<bool, string> check)
    {
        const string scope = "Cursor · Third-party models", id = "synthetic-notice";
        const string noticeSlug = "third-party-models";
        string summary = Summary(changed: noticeSlug, value: "info");
        string rss = Rss(Item(noticeSlug, id, "monitoring", "info"));
        string history = History(Incident(id, impact: "none", components: [noticeSlug]));

        void CheckNotice(ProviderStatus status, string title, string source, bool hasIncident)
        {
            check(status.Status == OfficialStatus.Operational && status.AssessmentIssue.Length == 0,
                source + " is an operational notice");
            var card = StatusPanelModel.Card(status, AgentState.FullThrottle);
            check(card.Recommendation == Recommendation.Go && card.Official.Contains("Official: 정상", StringComparison.Ordinal) &&
                card.Reason.Contains("공지: " + title, StringComparison.Ordinal) && card.Reason.Contains(scope, StringComparison.Ordinal),
                source + " keeps GO and displays the notice on the card");
            check(card.Detail.Contains("공지: " + title, StringComparison.Ordinal) && card.Detail.Contains(scope, StringComparison.Ordinal) &&
                card.Detail.Contains(source, StringComparison.Ordinal) && (!hasIncident || card.Detail.Contains("공지 사건 ID: " + id, StringComparison.Ordinal)),
                source + " shows the notice, scope, source and any incident ID in detail");
        }

        CheckNotice(new XaiStatusFeed().Parse(EmptyRss, summary, IncidentsJson, Now), scope, XaiStatusFeed.SummaryUrl, false);
        CheckNotice(new XaiStatusFeed().Parse(rss, SummaryJson, IncidentsJson, Now), "[Synthetic product] Investigating synthetic issue", XaiStatusFeed.RssUrl, true);
        CheckNotice(new XaiStatusFeed().Parse(EmptyRss, SummaryJson, history, Now), "Synthetic issue", XaiStatusFeed.IncidentsUrl, true);

        var tracker = new XaiStatusFeed();
        string Active(string severity) => Rss(Item(noticeSlug, id, "ACTIVE", severity));
        var activeInfo = tracker.Parse(Active("info"), summary, history, Now);
        CheckNotice(activeInfo, "Synthetic issue", XaiStatusFeed.RssUrl, true);
        check(activeInfo.Source.Contains(XaiStatusFeed.SummaryUrl, StringComparison.Ordinal) &&
            activeInfo.Source.Contains(XaiStatusFeed.IncidentsUrl, StringComparison.Ordinal),
            "a notice in three sources retains all fixed source URLs");
        var otherProblem = new XaiStatusFeed().Parse(Rss(Item("grok-bot", "synthetic-outage", "ACTIVE", "disruption")),
            summary, history, Now);
        check(otherProblem.Status == OfficialStatus.PartialOutage && otherProblem.RelevantComponent == "Grok Bot",
            "ACTIVE disruption wins over notices without assigning their scope to the outage");
        check(StatusPanelModel.Card(otherProblem, AgentState.FullThrottle).Detail.Contains("공지: Synthetic issue", StringComparison.Ordinal),
            "an unrelated notice stays visible in detail during a real outage");
        var incomplete = new XaiStatusFeed().Parse(Active("info"), null, history, Now);
        check(incomplete.Status == OfficialStatus.Unknown && incomplete.XaiNotice?.IncidentId == id &&
            incomplete.AssessmentIssue.Contains("수신 실패", StringComparison.Ordinal), "a notice cannot clear CHECK when a required source failed");
        var invalid = new XaiStatusFeed().Parse(Rss(Item(noticeSlug, id, "future_phase", "info")), SummaryJson, IncidentsJson, Now);
        check(invalid.Status == OfficialStatus.Unknown && invalid.AssessmentIssue.Contains("RSS 진행 상태 형식 이상", StringComparison.Ordinal),
            "an unknown RSS phase stays CHECK even with info severity");

        var schedule = AgentSchedule.GetSnapshot(Now);
        var ticker = new StatusTicker(strictInput: true);
        var baseline = new XaiStatusFeed().Parse(EmptyRss, SummaryJson, IncidentsJson, Now);
        ticker.Tick(schedule, [baseline], TickReason.Initial);
        check(ticker.Tick(schedule, [activeInfo], TickReason.ProviderChanged).ProviderAlerts.Count == 0,
            "an active info notice alone does not alert");
        var upgraded = tracker.Parse(Active("disruption"), summary, history, Now.AddMinutes(5));
        var alerts = ticker.Tick(schedule, [upgraded], TickReason.ProviderChanged).ProviderAlerts;
        check(upgraded.Status == OfficialStatus.PartialOutage && alerts.Count == 1 &&
            alerts[0].Recommendation == Recommendation.Stop && !alerts[0].Recovered &&
            alerts[0].Body.Contains(scope, StringComparison.Ordinal) && upgraded.XaiNotice is null,
            "escalating the same ACTIVE notice to disruption sends the existing STOP alert");
        check(ticker.Tick(schedule, [upgraded], TickReason.Timer).ProviderAlerts.Count == 0,
            "another poll of the same outage does not repeat the alert");
        var majorTicker = new StatusTicker(strictInput: true);
        majorTicker.Tick(schedule, [activeInfo], TickReason.Initial);
        var major = tracker.Parse(Active("outage"), summary, history, Now.AddMinutes(10));
        var majorAlert = majorTicker.Tick(schedule, [major], TickReason.ProviderChanged).ProviderAlerts;
        check(major.Status == OfficialStatus.MajorOutage && majorAlert.Count == 1 && majorAlert[0].Recommendation == Recommendation.Stop,
            "an ACTIVE notice escalating directly to outage also sends the existing STOP alert");
    }

    private static async Task CheckNoticeStorageAsync(Action<bool, string> check)
    {
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-xai-notice-").FullName;
        try
        {
            var store = new UsageStore(Path.Combine(directory, "notice.db"));
            var current = new XaiStatusFeed().Parse(EmptyRss, SummaryJson,
                History(Incident("synthetic-notice", impact: "none", components: ["third-party-models"])), Now);
            var schedule = AgentSchedule.GetSnapshot(Now);
            await store.SaveProviderAsync(current, schedule, Recommendation.Go);
            var cached = (await store.ReadLatestStatusesAsync()).Single();
            check(cached.Status == OfficialStatus.Operational && cached.XaiNotice == current.XaiNotice &&
                cached.Source == current.Source && cached.IncidentId.Length == 0,
                "the bounded receipt cache preserves notice title, scope, ID and source independently of outages");
            var stale = StatusMonitor.WithFreshness(cached, Now + StatusMonitor.StaleAfter);
            check(stale.Status == OfficialStatus.Stale && stale.XaiNotice is null &&
                !StatusPanelModel.Card(stale, schedule.State).Detail.Contains("공지 사건 ID", StringComparison.Ordinal),
                "stale observations do not present their cached notice as current");

            var oversized = current with { AssessmentIssue = new string('가', 1000), XaiNotice = new(new string('나', 500), "Grok Bot", "synthetic-notice") };
            await store.SaveProviderAsync(oversized, schedule, Recommendation.Go);
            var bounded = (await store.ReadLatestStatusesAsync()).Single();
            check(bounded.XaiNotice is null && bounded.AssessmentIssue == oversized.AssessmentIssue,
                "oversized optional notice data never removes the core receipt diagnostics");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void CheckNativeJsonSchema(Action<bool, string> check)
    {
        ProviderStatus Read(string? summary = null, string? history = null, Action<string>? log = null) =>
            new XaiStatusFeed(log).Parse(EmptyRss, summary ?? SummaryJson, history ?? IncidentsJson, Now);
        JsonObject Event() => JsonSerializer.SerializeToNode(Incident(components: ["grok-bot"]))!.AsObject();
        string Events(JsonObject item) => History(item);
        string[] excluded = ["imagine", "api-eu-west-1", "admin-apis", "api-console", "api-docs", "single-sign-on", "x-ai"];
        foreach (var (state, expected) in new[] { ("available", OfficialStatus.Operational), ("info", OfficialStatus.Operational),
            ("disruption", OfficialStatus.PartialOutage), ("outage", OfficialStatus.MajorOutage), ("no_data", OfficialStatus.Unknown) })
            foreach (var component in Catalog)
                check(Read(Summary(changed: component.Id, value: state)).Status == expected,
                    "native component vocabulary / " + component.Id + " / " + state);

        foreach (string slug in excluded)
        {
            var summary = JsonNode.Parse(SummaryJson)!;
            summary["components"]!.AsArray().Add(new JsonObject { ["id"] = slug, ["name"] = "Synthetic excluded", ["status"] = "outage" });
            check(Read(summary.ToJsonString()).Status == OfficialStatus.Operational, "excluded summary component: " + slug);
            check(Read(history: History(Incident(components: [slug]))).Status == OfficialStatus.Operational, "excluded-only JSON incident: " + slug);
            check(new XaiStatusFeed().Parse(Rss(Item(slug)), SummaryJson, IncidentsJson, Now).Status == OfficialStatus.Operational,
                "excluded-only trusted RSS incident: " + slug);
            var combined = Read(history: History(Incident(components: [slug, "grok-bot"])));
            check(combined.Status == OfficialStatus.PartialOutage && combined.RelevantComponent == "Grok Bot" && combined.AssessmentIssue.Length == 0,
                "excluded slug cannot obscure an in-scope JSON incident: " + slug);
        }
        foreach (string value in new[] { "available", "outage", "future-state" })
        {
            var summary = JsonNode.Parse(SummaryJson)!;
            summary["components"]!.AsArray().Add(new JsonObject { ["id"] = "synthetic-new-service", ["name"] = "must-not-log-name", ["status"] = value, ["extra"] = "must-not-log-body" });
            var diagnostics = new List<string>();
            var current = Read(summary.ToJsonString(), log: diagnostics.Add);
            check(current.Status == OfficialStatus.Operational && current.AssessmentIssue.Length == 0 && current.RelevantComponent.Length == 0,
                "a new summary slug changes neither assessment nor card scope: " + value);
            check(diagnostics.Count == 1 && diagnostics[0].Contains("synthetic-new-service", StringComparison.Ordinal) &&
                !diagnostics[0].Contains("must-not-log", StringComparison.Ordinal), "diagnostics contain only the new slug");
            check(Read(summary.ToJsonString(), log: _ => throw new IOException("must-not-log-exception")).Status == OfficialStatus.Operational,
                "diagnostic write failure is isolated from public status");
        }
        check(Read(history: History(Incident(components: ["synthetic-new-service"]))).Status == OfficialStatus.Unknown,
            "unknown-only ongoing JSON scope is CHECK, unlike a new summary component");
        check(Read(history: History(Incident(components: ["synthetic-new-service", "imagine"]))).Status == OfficialStatus.Unknown,
            "excluded plus unknown ongoing JSON scope is still CHECK");
        var partlyKnown = Read(history: History(Incident(components: ["synthetic-new-service", "grok-bot"])));
        check(partlyKnown.Status == OfficialStatus.PartialOutage && partlyKnown.AssessmentIssue.Length > 0,
            "known JSON outage takes priority while unknown affected scope remains explicit");
        check(Read(history: History(Incident(components: ["agent-sdk"]))).RelevantComponent == "Cursor · Agent SDK",
            "Agent SDK uses the Cursor display scope");
        foreach (string legacy in new[] { "grok-build", "office-workspace-plugins", "bugbot" })
        {
            check(Read(history: History(Incident(components: [legacy]))).Status == OfficialStatus.PartialOutage,
                "recognized legacy service remains assessed without a required catalog row: " + legacy);
            var summary = JsonNode.Parse(SummaryJson)!;
            summary["components"]!.AsArray().Add(new JsonObject { ["id"] = legacy, ["name"] = "Synthetic legacy", ["status"] = "outage" });
            var diagnostics = new List<string>();
            check(Read(summary.ToJsonString(), log: diagnostics.Add).Status == OfficialStatus.Operational &&
                diagnostics.Count == 1 && diagnostics[0].Contains(legacy, StringComparison.Ordinal),
                "RSS-only legacy slug appearing in summary is still diagnostic-only: " + legacy);
        }

        var resolved = Event();
        resolved["status"] = "resolved";
        resolved["resolved_at"] = "2026-01-02T00:00:00Z";
        resolved["incident_updates"] = new JsonArray(new JsonObject
        {
            ["id"] = "synthetic-update", ["status"] = "identified", ["body"] = "Synthetic cause",
            ["created_at"] = "2026-01-01T01:00:00Z"
        });
        var historical = Read(history: Events(resolved));
        check(historical.Status == OfficialStatus.Operational && historical.AssessmentIssue.Length == 0 &&
            historical.PendingXaiIncidentIds.Length == 0, "identified history does not invalidate a resolved incident");
        resolved["incident_updates"]![0]!["status"] = "future-phase";
        check(Read(history: Events(resolved)).Status == OfficialStatus.Unknown, "unknown update phase remains CHECK");
        var malformed = Event();
        malformed["status"] = "identified";
        malformed.Remove("incident_updates");
        var uncertain = Read(history: Events(malformed));
        check(uncertain.Status == OfficialStatus.Unknown && uncertain.UncertainIncidentId == "synthetic-incident",
            "malformed identified incident retains its uncertain ID");

        foreach (var (impact, expected) in new[] { ("none", OfficialStatus.Operational), ("minor", OfficialStatus.PartialOutage),
            ("major", OfficialStatus.PartialOutage), ("critical", OfficialStatus.MajorOutage) })
            foreach (string phase in new[] { "investigating", "identified", "monitoring", "resolved" })
                check(Read(history: History(Incident(state: phase, impact: impact, components: ["grok-bot"]))).Status ==
                    (phase == "resolved" ? OfficialStatus.Operational : expected), "native incident impact / " + phase + " / " + impact);

        foreach (string phase in new[] { "postmortem", "completed", "active", "future-phase", "" })
            check(Read(history: History(Incident(state: phase, components: ["grok-bot"]))).Status == OfficialStatus.Unknown,
                "phase outside the page JSON enum is CHECK: " + phase);
        var wrongIdentifier = Event();
        wrongIdentifier["components"] = new JsonArray(new JsonObject { ["id"] = "grok-bot", ["name"] = "Synthetic" });
        check(Read(history: Events(wrongIdentifier)).Status == OfficialStatus.Unknown, "incident components require slug, never id");
        foreach (string name in new[] { "id", "name", "status", "impact", "created_at", "updated_at", "resolved_at", "incident_updates", "components" })
        {
            var item = Event(); item.Remove(name);
            check(Read(history: Events(item)).Status == OfficialStatus.Unknown, "missing page-schema incident field: " + name);
        }
        foreach (string name in new[] { "created_at", "updated_at", "resolved_at" })
        {
            var item = Event(); item[name] = "not-a-time";
            check(Read(history: Events(item)).Status == OfficialStatus.Unknown, "malformed ISO timestamp: " + name);
        }
        foreach (string name in new[] { "id", "name", "status" })
        {
            var summary = JsonNode.Parse(SummaryJson)!; summary["components"]![0]!.AsObject().Remove(name);
            check(Read(summary.ToJsonString()).Status == OfficialStatus.Unknown, "missing page-schema summary component field: " + name);
        }
        foreach (string indicator in new[] { "none", "unobserved-global-indicator", "" })
        {
            var summary = JsonNode.Parse(SummaryJson)!; summary["status"]!["indicator"] = indicator;
            summary["incidents"] = "outside-summary-schema";
            check(Read(summary.ToJsonString()).Status == OfficialStatus.Operational,
                "overall indicator is a string, not a product-scope enum; extra summary fields are ignored");
        }
        foreach (string name in new[] { "indicator", "description" })
        {
            var summary = JsonNode.Parse(SummaryJson)!; summary["status"]!.AsObject().Remove(name);
            check(Read(summary.ToJsonString()).Status == OfficialStatus.Unknown, "missing summary status field: " + name);
        }
        var withUpdates = Event();
        var update = new JsonObject { ["id"] = "synthetic-update", ["status"] = "investigating", ["body"] = "Resolved old text is not current state",
            ["created_at"] = "2026-01-01T00:00:00Z", ["affected_components"] = new JsonArray("imagine") };
        withUpdates["incident_updates"] = new JsonArray(update.DeepClone());
        var badUpdate = withUpdates.DeepClone().AsObject();
        badUpdate["incident_updates"]![0]!["created_at"] = "invalid";
        foreach (string field in new[] { "components", "incident_updates", "update date" })
        {
            var broken = field == "update date" ? badUpdate : Event();
            broken.Remove(field);
            var outage = Incident("another-incident", impact: "critical", components: ["cursor-cli"]);
            foreach (string history in new[] { History(broken, outage), History(outage, broken) })
            {
                var result = Read(history: history);
                check(result.Status == OfficialStatus.MajorOutage && result.IncidentId == "another-incident" &&
                    result.AssessmentIssue.Length > 0, "retain independent critical outage alongside malformed " + field);
            }
        }
        check(Read(history: Events(withUpdates)).Status == OfficialStatus.PartialOutage, "update body and affected_components never override current root scope/state");
        foreach (string name in new[] { "id", "status", "body", "created_at" })
        {
            var item = withUpdates.DeepClone().AsObject(); item["incident_updates"]![0]!.AsObject().Remove(name);
            check(Read(history: Events(item)).Status == OfficialStatus.Unknown, "missing page-schema update field: " + name);
        }
        foreach (string body in new[] { "null", "[]", "{bad", "{\"incidents\":null}", "{\"incidents\":[3]}" })
            check(Read(history: body).Status == OfficialStatus.Unknown, "malformed native incidents root remains CHECK");
    }

    private static void CheckMissingIncidentRelease(Action<bool, string> check)
    {
        foreach (var (source, phase) in new[] { ("RSS", "resolved"), ("incidents", "resolved"), ("both", "resolved") })
        foreach (bool restart in new[] { false, true })
        {
            string label = $"{source}/{phase}, restart={restart}: ";
            var tracker = new XaiStatusFeed();
            _ = tracker.Parse(Rss(Item()), SummaryJson, IncidentsJson, Now);
            var missing = tracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(5));
            check(missing.Status == OfficialStatus.Unknown && missing.PendingXaiIncidentIds == "synthetic-incident", label + "disappearance enters CHECK");
            if (restart) { tracker = new XaiStatusFeed(); tracker.Restore(missing); }
            var late = tracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddHours(23));
            check(late.Status == OfficialStatus.Unknown && late.PendingXaiIncidentIds == "synthetic-incident", label + "elapsed time before 24 hours and restart retain the missing identity");
            var unrelatedResolution = tracker.Parse(Rss(Item(id: "synthetic-other", state: "resolved")), SummaryJson, IncidentsJson, Now.AddHours(23).AddMinutes(5));
            check(unrelatedResolution.Status == OfficialStatus.Unknown && unrelatedResolution.PendingXaiIncidentIds == "synthetic-incident", label + "another incident resolution cannot clear CHECK");
            var next = tracker.Parse(Rss(Item("cursor-cli", id: "synthetic-next")), SummaryJson, IncidentsJson, Now.AddHours(23).AddMinutes(10));
            check(next.Status == OfficialStatus.PartialOutage && next.UncertainIncidentId == "synthetic-incident" && next.PendingXaiIncidentIds.Contains("synthetic-next", StringComparison.Ordinal), label + "new issue takes severity priority without forgetting the missing incident");
            var nextResolved = tracker.Parse(Rss(Item("cursor-cli", id: "synthetic-next", state: "resolved")), SummaryJson, IncidentsJson, Now.AddHours(23).AddMinutes(15));
            check(nextResolved.Status == OfficialStatus.Unknown && nextResolved.PendingXaiIncidentIds == "synthetic-incident", label + "resolving the new incident returns to the original CHECK");
            var reappeared = tracker.Parse(Rss(Item()), SummaryJson, IncidentsJson, Now.AddHours(23).AddMinutes(20));
            check(reappeared.Status == OfficialStatus.PartialOutage && reappeared.PendingXaiIncidentIds == "synthetic-incident", label + "same incident reappearing as active is an outage rather than a recovery");
            string resolved = JsonSerializer.Serialize(new { incidents = new[] { Incident(state: phase, components: ["grok-com"]) } });
            var closed = tracker.Parse(source is "RSS" or "both" ? Rss(Item(state: "resolved")) : EmptyRss,
                SummaryJson, source is "incidents" or "both" ? resolved : IncidentsJson, Now.AddHours(23).AddMinutes(25));
            check(closed.Status == OfficialStatus.Operational && closed.PendingXaiIncidentIds.Length == 0 && closed.AssessmentIssue.Length == 0, label + "matching explicit resolution releases CHECK on that poll");
            var after = tracker.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddHours(23).AddMinutes(30));
            check(after.Status == OfficialStatus.Operational && after.PendingXaiIncidentIds.Length == 0, label + "a resolved incident may leave the feed without recreating CHECK");
        }

        var conflict = new XaiStatusFeed();
        _ = conflict.Parse(Rss(Item()), SummaryJson, IncidentsJson, Now);
        var opposed = conflict.Parse(Rss(Item(state: "resolved")), SummaryJson, History(Incident(components: ["grok-bot"])), Now.AddMinutes(5));
        check(opposed.Status == OfficialStatus.PartialOutage && opposed.PendingXaiIncidentIds == "synthetic-incident", "active observation blocks matching resolution from another source");
        check(conflict.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(10)).Status == OfficialStatus.Unknown, "a conflicted resolution cannot silently expire when both observations disappear");
        check(conflict.Parse(Rss(Item(state: "resolved")), SummaryJson, IncidentsJson, Now.AddMinutes(15)).Status == OfficialStatus.Operational, "later unopposed matching resolution clears the conflict");

        var multiple = new XaiStatusFeed();
        _ = multiple.Parse(Rss(Item(), Item("grok-bot", id: "synthetic-second")), SummaryJson, IncidentsJson, Now);
        var one = multiple.Parse(Rss(Item(state: "resolved")), SummaryJson, IncidentsJson, Now.AddMinutes(5));
        check(one.Status == OfficialStatus.Unknown && one.PendingXaiIncidentIds == "synthetic-second", "each missing incident must be resolved independently");
        check(multiple.Parse(Rss(Item("grok-bot", id: "synthetic-second", state: "resolved")), SummaryJson, IncidentsJson, Now.AddMinutes(10)).Status == OfficialStatus.Operational, "resolving the final missing incident releases CHECK");

        var partial = new XaiStatusFeed();
        _ = partial.Parse(Rss(Item()), SummaryJson, IncidentsJson, Now);
        var receivedResolution = partial.Parse(Rss(Item(state: "resolved")), null, IncidentsJson, Now.AddMinutes(5));
        check(receivedResolution.Status == OfficialStatus.Unknown && receivedResolution.PendingXaiIncidentIds.Length == 0 && receivedResolution.AssessmentIssue.Contains("수신 실패", StringComparison.Ordinal), "matching resolution clears the incident but a separate source failure still requires CHECK");
        check(partial.Parse(EmptyRss, SummaryJson, IncidentsJson, Now.AddMinutes(10)).Status == OfficialStatus.Operational, "healthy receipt clears the remaining source failure without reviving a resolved incident");
    }

    private static void CheckResolutionAfterScopeChange(Action<bool, string> check)
    {
        const string newProduct = "grok-bot-imagine";
        string resolvedRss = Rss(Item(newProduct, state: "resolved"));
        string resolvedJson = History(Incident(state: "resolved", components: [newProduct]));
        var damaged = JsonSerializer.SerializeToNode(Incident(components: [newProduct]))!.AsObject();
        damaged.Remove("incident_updates");
        foreach (var (rss, json) in new[]
        {
            (Rss(Item(newProduct)), resolvedJson),
            (resolvedRss, History(damaged)),
            (resolvedRss, History(Incident(components: [newProduct])))
        })
        {
            var tracker = new XaiStatusFeed();
            _ = ReadAt(tracker, Now, Rss(Item("grok-bot")));
            var conflict = tracker.Parse(rss, SummaryJson, json, Now.AddMinutes(5));
            check(conflict.Status == OfficialStatus.Unknown && conflict.PendingXaiIncidentIds == "synthetic-incident",
                "unknown-scope activity prevents same-ID resolution");
            check(ReadAt(tracker, Now.AddMinutes(10)).Status == OfficialStatus.Unknown,
                "missing after a scope conflict still observes the grace period");
            check(ReadAt(tracker, Now.AddMinutes(15), resolvedRss).Status == OfficialStatus.Operational,
                "later uncontested resolution releases the incident");
        }
        foreach (var (source, rss, json) in new[]
        {
            ("RSS", resolvedRss, IncidentsJson),
            ("JSON", EmptyRss, resolvedJson),
            ("RSS and JSON", resolvedRss, resolvedJson)
        })
        foreach (bool restart in new[] { false, true })
        {
            var tracker = new XaiStatusFeed();
            var open = tracker.Parse(Rss(Item("grok-bot")), SummaryJson, IncidentsJson, Now);
            check(open.Status == OfficialStatus.PartialOutage && open.PendingXaiIncidentIds == "synthetic-incident",
                "original Grok Bot incident is tracked");
            if (restart) { tracker = new XaiStatusFeed(); tracker.Restore(open); }
            var closed = tracker.Parse(rss, SummaryJson, json, Now.AddMinutes(5));
            check(closed.Status == OfficialStatus.Operational && closed.PendingXaiIncidentIds.Length == 0 &&
                closed.AssessmentIssue.Length == 0, $"{source}, restart={restart}: matching resolution releases a newly scoped incident");
        }

        var mismatched = Item(newProduct, state: "resolved");
        mismatched.Element("link")!.Value = "https://status.x.ai/grok-bot-imagine/synthetic-other";
        var untrusted = Item(newProduct, state: "resolved");
        untrusted.Element("link")!.Value = "https://example.invalid/grok-bot-imagine/synthetic-incident";
        foreach (var (label, rss, json) in new[]
        {
            ("mismatched path ID", Rss(mismatched), IncidentsJson),
            ("untrusted link", Rss(untrusted), IncidentsJson),
            ("excluded RSS product", Rss(Item("imagine", state: "resolved")), IncidentsJson),
            ("excluded JSON product", EmptyRss, History(Incident(state: "resolved", components: ["imagine"])))
        })
        {
            var tracker = new XaiStatusFeed();
            _ = tracker.Parse(Rss(Item("grok-bot")), SummaryJson, IncidentsJson, Now);
            var stillPending = tracker.Parse(rss, SummaryJson, json, Now.AddMinutes(5));
            check(stillPending.Status == OfficialStatus.Unknown && stillPending.PendingXaiIncidentIds == "synthetic-incident",
                $"{label}: tracking cannot be released");
        }

        foreach (var (rss, json) in new[]
        {
            (Rss(Item(newProduct)), IncidentsJson),
            (EmptyRss, History(Incident(components: [newProduct])))
        })
        {
            var active = new XaiStatusFeed().Parse(rss, SummaryJson, json, Now);
            check(active.Status == OfficialStatus.Unknown && active.UncertainIncidentId == "synthetic-incident" &&
                active.AssessmentIssue.Contains("제품 범위를 확인할 수 없음", StringComparison.Ordinal),
                "active incident on a new product still requires a scope check");
        }
    }

    private const string ExpiryNote = "해결 표시 없이 피드에서 사라짐(24시간 경과로 해제)";

    private static ProviderStatus ReadAt(XaiStatusFeed tracker, DateTimeOffset at, string rss = EmptyRss) =>
        tracker.Parse(rss, SummaryJson, IncidentsJson, at);

    private static void CheckLostTrackingReset(Action<bool, string> check)
    {
        static XaiStatusFeed Damaged()
        {
            var feed = new XaiStatusFeed();
            feed.Restore(new ProviderStatus(ProviderKind.Xai, OfficialStatus.Unknown, Now, Now, "Synthetic") { PendingXaiIncidentIds = "?" });
            return feed;
        }
        var tracker = Damaged();
        var first = ReadAt(tracker, Now);
        check(first.Status == OfficialStatus.Unknown && first.PendingXaiIncidentIds == "?" &&
            first.XaiMissingIncidents.Single() == new XaiMissingIncident("?", Now), "damaged tracking starts its 24-hour clock at the first healthy receipt");
        var unreadable = tracker.Parse(null, SummaryJson, IncidentsJson, Now.AddHours(24));
        check(unreadable.Status == OfficialStatus.Unknown && unreadable.XaiMissingIncidents.Single().MissingSinceUtc == Now,
            "an unreadable receipt neither completes nor restarts the clock");
        var restarted = new XaiStatusFeed(); restarted.Restore(first);
        check(ReadAt(restarted, Now.AddHours(24).AddMilliseconds(-1)).Status == OfficialStatus.Unknown, "damaged tracking stays CHECK before 24 hours");
        var reset = ReadAt(restarted, Now.AddHours(24));
        check(reset.Status == OfficialStatus.Operational && reset.PendingXaiIncidentIds.Length == 0 && reset.XaiMissingIncidents.Count == 0 &&
            reset.XaiIncidentExpiryNote == XaiStatusFeed.TrackingResetNote && reset.XaiRecoveryUnconfirmed,
            "24 healthy hours reset damaged tracking without claiming a confirmed recovery");
        var interrupted = Damaged();
        _ = ReadAt(interrupted, Now);
        var outage = ReadAt(interrupted, Now.AddHours(12), Rss(Item()));
        check(outage.Status == OfficialStatus.PartialOutage && outage.XaiMissingIncidents.Count == 0, "an outage restarts the clock");
        _ = ReadAt(interrupted, Now.AddHours(13), Rss(Item(state: "resolved")));
        check(ReadAt(interrupted, Now.AddHours(36)).Status == OfficialStatus.Unknown &&
            ReadAt(interrupted, Now.AddHours(37)).Status == OfficialStatus.Operational, "24 hours count from the first healthy receipt after the outage");
    }

    private static void CheckMissingIncidentExpiry(Action<bool, string> check)
    {
        DateTimeOffset firstMissing = Now.AddMinutes(5);
        var tracker = new XaiStatusFeed();
        _ = ReadAt(tracker, Now, Rss(Item()));
        var missing = ReadAt(tracker, firstMissing);
        check(missing.Status == OfficialStatus.Unknown && missing.XaiMissingIncidents.Single() == new XaiMissingIncident("synthetic-incident", firstMissing),
            "first valid absence starts the per-ID 24-hour CHECK clock");
        var repeated = ReadAt(tracker, firstMissing.AddHours(12));
        check(repeated.XaiMissingIncidents.Single().MissingSinceUtc == firstMissing, "repeated absence preserves the first missing time");
        var before = ReadAt(tracker, firstMissing.AddHours(24).AddMilliseconds(-1));
        check(before.Status == OfficialStatus.Unknown && before.PendingXaiIncidentIds == "synthetic-incident" && before.XaiIncidentExpiryNote.Length == 0,
            "23:59:59.999 since first absence is still CHECK without an expiry note");
        var expired = ReadAt(tracker, firstMissing.AddHours(24));
        check(expired.Status == OfficialStatus.Operational && expired.PendingXaiIncidentIds.Length == 0 && expired.XaiMissingIncidents.Count == 0,
            "a valid empty receipt at exactly 24 hours releases the missing identity");
        check(expired.XaiIncidentExpiryNote == ExpiryNote && expired.XaiRecoveryUnconfirmed,
            "time expiry records the exact explanation and never claims confirmed recovery");
        check(expired.AssessmentIssue.Length == 0 && expired.UncertainIncidentId.Length == 0 && expired.IncidentId.Length == 0,
            "expired disappearance leaves no current assessment or incident diagnostics");
        var after = ReadAt(tracker, firstMissing.AddHours(24).AddMilliseconds(1));
        check(after.Status == OfficialStatus.Operational && after.XaiIncidentExpiryNote == expired.XaiIncidentExpiryNote && after.XaiRecoveryUnconfirmed,
            "the next valid receipt retains the latest expiry note and unconfirmed-recovery flag");
        var justAfterTracker = new XaiStatusFeed();
        _ = ReadAt(justAfterTracker, Now, Rss(Item()));
        _ = ReadAt(justAfterTracker, firstMissing);
        check(ReadAt(justAfterTracker, firstMissing.AddHours(24).AddMilliseconds(1)).Status == OfficialStatus.Operational,
            "first receipt just after 24 hours also releases CHECK");
        var card = StatusPanelModel.Card(expired, AgentState.FullThrottle);
        check(card.Recommendation == Recommendation.Go && card.HeadingTone == PanelTone.Good && card.Detail.Split('\n').Contains("과거 사건 해제: " + ExpiryNote),
            "expiry detail shows the exact note and a GO card instead of gray CHECK");
        var allHealthy = Enum.GetValues<ProviderKind>().Select(provider => provider == ProviderKind.Xai ? expired :
            new ProviderStatus(provider, OfficialStatus.Operational, Now, Now, "Synthetic healthy")).ToArray();
        check(TrayPresentation.Calculate(AgentState.FullThrottle, allHealthy).Attention == TrayAttention.Green,
            "expired xAI no longer keeps an otherwise healthy tray gray");
        var restored = new XaiStatusFeed(); restored.Restore(expired);
        var restoredHealthy = ReadAt(restored, firstMissing.AddDays(2));
        check(restoredHealthy.Status == OfficialStatus.Operational && restoredHealthy.XaiIncidentExpiryNote == expired.XaiIncidentExpiryNote && restoredHealthy.XaiRecoveryUnconfirmed,
            "feed restoration retains an expired episode note without recreating its identity");

        foreach (bool uncertain in new[] { false, true })
        {
            var reappearing = new XaiStatusFeed();
            _ = ReadAt(reappearing, Now, Rss(Item()));
            _ = ReadAt(reappearing, firstMissing);
            var visible = ReadAt(reappearing, firstMissing.AddHours(24), Rss(Item(state: uncertain ? "future_phase" : "investigating")));
            check(visible.Status == (uncertain ? OfficialStatus.Unknown : OfficialStatus.PartialOutage) && visible.XaiMissingIncidents.Count == 0 &&
                visible.PendingXaiIncidentIds == "synthetic-incident" && visible.XaiIncidentExpiryNote.Length == 0,
                "same-ID reappearance cancels expiry even with an unrecognized state: " + uncertain);
            DateTimeOffset againAt = firstMissing.AddHours(25);
            var again = ReadAt(reappearing, againAt);
            check(again.Status == OfficialStatus.Unknown && again.XaiMissingIncidents.Single().MissingSinceUtc == againAt,
                "a disappearance after reappearance starts a fresh 24 hours: " + uncertain);
            check(ReadAt(reappearing, againAt.AddHours(24).AddMilliseconds(-1)).Status == OfficialStatus.Unknown,
                "reappearance prevents the old missing clock from releasing the episode early: " + uncertain);
            check(ReadAt(reappearing, againAt.AddHours(24)).Status == OfficialStatus.Operational,
                "the restarted missing clock releases at its own 24-hour boundary: " + uncertain);
        }
        CheckMalformedReappearance(check, firstMissing);

        var multiple = new XaiStatusFeed();
        _ = ReadAt(multiple, Now, Rss(Item(), Item(id: "synthetic-second")));
        _ = ReadAt(multiple, firstMissing, Rss(Item(id: "synthetic-second")));
        DateTimeOffset secondMissing = firstMissing.AddHours(1);
        var both = ReadAt(multiple, secondMissing);
        check(both.XaiMissingIncidents.Single(item => item.Id == "synthetic-incident").MissingSinceUtc == firstMissing &&
            both.XaiMissingIncidents.Single(item => item.Id == "synthetic-second").MissingSinceUtc == secondMissing,
            "multiple incident IDs keep independent missing times");
        var firstExpired = ReadAt(multiple, firstMissing.AddHours(24));
        check(firstExpired.Status == OfficialStatus.Unknown && firstExpired.PendingXaiIncidentIds == "synthetic-second" &&
            firstExpired.XaiMissingIncidents.Single().MissingSinceUtc == secondMissing && firstExpired.XaiIncidentExpiryNote == ExpiryNote,
            "expiring one ID leaves the younger missing ID in CHECK");
        check(ReadAt(multiple, secondMissing.AddHours(24)).Status == OfficialStatus.Operational, "the final missing ID expires on its own boundary");

        var old = new XaiStatusFeed();
        _ = ReadAt(old, Now.AddDays(-30), Rss(Item()));
        var oldMissing = ReadAt(old, Now);
        check(oldMissing.Status == OfficialStatus.Unknown && oldMissing.XaiMissingIncidents.Single().MissingSinceUtc == Now,
            "old incident publication and first-seen time never replace its first absence time");
        check(ReadAt(old, Now.AddHours(24).AddMilliseconds(-1)).Status == OfficialStatus.Unknown, "a long-lived incident receives a complete 24-hour missing interval");

        var rewind = new XaiStatusFeed();
        _ = ReadAt(rewind, Now, Rss(Item()));
        _ = ReadAt(rewind, firstMissing);
        DateTimeOffset rewoundAt = firstMissing.AddHours(-1);
        var rewound = ReadAt(rewind, rewoundAt);
        check(rewound.Status == OfficialStatus.Unknown && rewound.XaiMissingIncidents.Single().MissingSinceUtc == rewoundAt,
            "clock rollback resets the missing baseline to the new observation");
        check(ReadAt(rewind, rewoundAt.AddHours(24).AddMilliseconds(-1)).Status == OfficialStatus.Unknown, "a rolled-back clock still requires a complete new 24-hour interval");
        check(ReadAt(rewind, rewoundAt.AddHours(24)).Status == OfficialStatus.Operational, "the rebased clock expires at its own boundary");

        var explicitResolution = new XaiStatusFeed();
        _ = ReadAt(explicitResolution, Now, Rss(Item()));
        _ = ReadAt(explicitResolution, firstMissing);
        var resolvedAtBoundary = ReadAt(explicitResolution, firstMissing.AddHours(24), Rss(Item(state: "resolved")));
        check(resolvedAtBoundary.Status == OfficialStatus.Operational && resolvedAtBoundary.PendingXaiIncidentIds.Length == 0 &&
            resolvedAtBoundary.XaiMissingIncidents.Count == 0 && resolvedAtBoundary.XaiIncidentExpiryNote.Length == 0 && !resolvedAtBoundary.XaiRecoveryUnconfirmed,
            "matching explicit resolution wins over time expiry on the same boundary poll");
        CheckInvalidMissingReceipts(check);
        CheckExpiryNotifications(check, tracker, expired, firstMissing.AddHours(25));
    }

    private static void CheckMalformedReappearance(Action<bool, string> check, DateTimeOffset firstMissing)
    {
        var mismatched = Item();
        mismatched.Elements("category").First(item => item.Value == "investigating").Value = "monitoring";
        var untitled = Item(); untitled.Element("title")!.Remove();
        (string Label, string Rss, string History)[] readings =
        [
            ("RSS category/header mismatch", Rss(mismatched), IncidentsJson),
            ("RSS missing title", Rss(untitled), IncidentsJson),
            ("JSON empty status", EmptyRss, History([Incident(state: "", components: ["grok-bot"])]))
        ];
        foreach (var reading in readings)
        {
            var tracker = new XaiStatusFeed();
            _ = ReadAt(tracker, Now, Rss(Item()));
            _ = ReadAt(tracker, firstMissing);
            var malformed = tracker.Parse(reading.Rss, SummaryJson, reading.History, firstMissing.AddHours(12));
            check(malformed.Status == OfficialStatus.Unknown && malformed.PendingXaiIncidentIds == "synthetic-incident" && malformed.XaiMissingIncidents.Count == 0,
                reading.Label + ": seeing the same valid ID cancels the missing clock before field validation");
            DateTimeOffset newMissing = firstMissing.AddHours(24);
            var again = ReadAt(tracker, newMissing);
            check(again.Status == OfficialStatus.Unknown && again.XaiMissingIncidents.Single().MissingSinceUtc == newMissing && again.XaiIncidentExpiryNote.Length == 0,
                reading.Label + ": a valid empty receipt at the old boundary begins a new 24-hour CHECK");
            check(ReadAt(tracker, newMissing.AddHours(24).AddMilliseconds(-1)).Status == OfficialStatus.Unknown,
                reading.Label + ": malformed reappearance prevents expiry before the new 24-hour boundary");
            var expired = ReadAt(tracker, newMissing.AddHours(24));
            check(expired.Status == OfficialStatus.Operational && expired.XaiIncidentExpiryNote == ExpiryNote,
                reading.Label + ": valid absence releases only after the new complete 24-hour interval");
        }
    }

    private static void CheckInvalidMissingReceipts(Action<bool, string> check)
    {
        var invalid = new List<(string Label, string? Rss, string? Summary, string? History)>();
        for (int index = 0; index < 3; index++)
        {
            string?[] inputs = [EmptyRss, SummaryJson, IncidentsJson]; inputs[index] = null;
            invalid.Add(("missing source " + index, inputs[0], inputs[1], inputs[2]));
            inputs = [EmptyRss, SummaryJson, IncidentsJson]; inputs[index] = index == 0 ? "<rss>" : "{bad";
            invalid.Add(("malformed source " + index, inputs[0], inputs[1], inputs[2]));
        }
        invalid.Add(("missing product scope", EmptyRss, Summary(omit: "grok-bot"), IncidentsJson));
        invalid.Add(("uncertain unrelated episode", Rss(Item("future-product", id: "synthetic-other")), SummaryJson, IncidentsJson));
        invalid.Add(("unknown component state", EmptyRss, Summary(changed: "grok-bot", value: "future-state"), IncidentsJson));
        foreach (var input in invalid)
        {
            var tracker = new XaiStatusFeed();
            _ = ReadAt(tracker, Now, Rss(Item()));
            var invalidFirst = tracker.Parse(input.Rss, input.Summary, input.History, Now.AddHours(1));
            check(invalidFirst.Status == OfficialStatus.Unknown && invalidFirst.PendingXaiIncidentIds == "synthetic-incident" && invalidFirst.XaiMissingIncidents.Count == 0,
                input.Label + ": invalid evidence cannot start a missing interval");
            DateTimeOffset firstMissing = Now.AddDays(2);
            var validFirst = ReadAt(tracker, firstMissing);
            check(validFirst.Status == OfficialStatus.Unknown && validFirst.XaiMissingIncidents.Single().MissingSinceUtc == firstMissing,
                input.Label + ": the next complete valid absence starts its full 24 hours");
            var invalidBoundary = tracker.Parse(input.Rss, input.Summary, input.History, firstMissing.AddHours(24));
            check(invalidBoundary.Status == OfficialStatus.Unknown && invalidBoundary.PendingXaiIncidentIds == "synthetic-incident" &&
                invalidBoundary.XaiMissingIncidents.Single().MissingSinceUtc == firstMissing && invalidBoundary.XaiIncidentExpiryNote.Length == 0,
                input.Label + ": invalid evidence at 24 hours preserves the first time without expiring");
            check(ReadAt(tracker, firstMissing.AddHours(24).AddMinutes(5)).Status == OfficialStatus.Operational,
                input.Label + ": the next complete valid empty receipt may expire the preserved interval");
        }
    }

    private static void CheckExpiryNotifications(Action<bool, string> check, XaiStatusFeed tracker, ProviderStatus expired, DateTimeOffset nextAt)
    {
        var schedule = AgentSchedule.GetSnapshot(Now);
        check(schedule.State == AgentState.FullThrottle, "expiry notification fixture is FULL THROTTLE");
        var ticker = new StatusTicker(strictInput: true);
        ticker.Tick(schedule, [expired with { Status = OfficialStatus.Operational, XaiRecoveryUnconfirmed = false }], TickReason.Initial);
        var original = expired with { Status = OfficialStatus.PartialOutage, XaiRecoveryUnconfirmed = false };
        check(ticker.Tick(schedule, [original], TickReason.ProviderChanged).ProviderAlerts.Count == 1, "confirmed synthetic outage creates an initial work alert");
        ticker.Tick(schedule, [original with { Status = OfficialStatus.Unknown }], TickReason.ProviderChanged);
        check(ticker.Tick(schedule, [expired], TickReason.ProviderChanged).ProviderAlerts.Count == 0,
            "time-expiry GO consumes the recommendation baseline without a recovery alert");
        check(ticker.Tick(schedule, [ReadAt(tracker, nextAt)], TickReason.Timer).ProviderAlerts.Count == 0, "subsequent healthy polls never leak a deferred time-expiry recovery alert");
        var next = ReadAt(tracker, nextAt.AddMinutes(5), Rss(Item(id: "synthetic-new")));
        check(!next.XaiRecoveryUnconfirmed && next.Status == OfficialStatus.PartialOutage,
            "a newly confirmed outage restores the normal recovery flow");
        var nextAlert = ticker.Tick(schedule, [next], TickReason.ProviderChanged).ProviderAlerts;
        check(nextAlert.Count == 1 && !nextAlert[0].Recovered, "a new outage after suppressed expiry still announces its work recommendation");
        var resolved = ReadAt(tracker, nextAt.AddMinutes(10), Rss(Item(id: "synthetic-new", state: "resolved")));
        var recovery = ticker.Tick(schedule, [resolved], TickReason.ProviderChanged).ProviderAlerts;
        check(!resolved.XaiRecoveryUnconfirmed && recovery.Count == 1 && recovery[0].Recovered,
            "explicit resolution of the new outage sends its normal recovery alert");
        check(ticker.Tick(schedule, [ReadAt(tracker, nextAt.AddMinutes(15))], TickReason.Timer).ProviderAlerts.Count == 0,
            "explicit recovery is delivered once even while the historical expiry note remains");
    }

    private static async Task CheckLongPendingListAsync(string directory, Action<bool, string> check)
    {
        foreach (int count in new[] { 15, 16, 17 })
        {
            string[] ids = Enumerable.Range(0, count).Select(i => $"synthetic-{i:D2}".PadRight(128, 'x')).ToArray();
            var live = new XaiStatusFeed();
            _ = ReadAt(live, Now, Rss(ids.Select(id => Item(id: id)).ToArray()));
            var partial = ReadAt(live, Now.AddMinutes(5), Rss(Item(id: ids[^1])));
            check(count == 15 ? partial.PendingXaiIncidentIds.Length == 1934 && partial.XaiMissingIncidents.Count == 14
                : partial.PendingXaiIncidentIds == "?" && partial.XaiMissingIncidents.Count == 0,
                $"{count} IDs: one open incident prevents a shared absence clock");

            var last = Now.AddHours(1);
            var missing = ReadAt(live, last);
            string path = Path.Combine(directory, $"pending-{count}.db");
            await new UsageStore(path).SaveProviderAsync(missing, AgentSchedule.GetSnapshot(last), Recommendation.Check);
            var saved = (await new UsageStore(path).ReadLatestStatusesAsync()).Single(s => s.Provider == ProviderKind.Xai);
            check(saved.XaiMissingIncidents.SequenceEqual(missing.XaiMissingIncidents) &&
                (count == 15 ? saved.XaiMissingIncidents.Count == count :
                    saved.XaiMissingIncidents is [{ Id: "?" } clock] && clock.MissingSinceUtc == last),
                $"{count} IDs: SQLite preserves individual absences or the latest shared absence");

            var restored = new XaiStatusFeed();
            restored.Restore(saved);
            var boundary = last.AddHours(24);
            foreach (var feed in new[] { live, restored })
            {
                var before = ReadAt(feed, boundary.AddMilliseconds(-1));
                check(before.Status == OfficialStatus.Unknown &&
                    (feed != live || before.PendingXaiIncidentIds == ids[^1]),
                    $"{count} IDs: the final absence is still pending and live tracking retains its identity");
                var failed = feed.Parse(null, SummaryJson, IncidentsJson, boundary);
                check(failed.Status == OfficialStatus.Unknown && failed.XaiMissingIncidents.Single().MissingSinceUtc == last,
                    $"{count} IDs: a failed receipt cannot finish or restart the interval");
                var expired = ReadAt(feed, boundary.AddMilliseconds(1));
                check(expired.Status == OfficialStatus.Operational && expired.XaiRecoveryUnconfirmed &&
                    expired.PendingXaiIncidentIds.Length == 0, $"{count} IDs: expiry is not a confirmed recovery");
                CheckExpiryNotifications(check, feed, expired, boundary.AddMinutes(1));
            }
            if (count == 15) continue;
            var interrupted = new XaiStatusFeed();
            interrupted.Restore(saved);
            var outage = ReadAt(interrupted, last.AddHours(1), Rss(Item()));
            var resolved = ReadAt(interrupted, last.AddHours(2), Rss(Item(state: "resolved")));
            check(outage.XaiMissingIncidents.Count == 0 && resolved.XaiMissingIncidents.Single().MissingSinceUtc == last.AddHours(2)
                && ReadAt(interrupted, boundary).Status == OfficialStatus.Unknown,
                $"{count} IDs: a new outage resets the restored clock");
        }
    }

    private static async Task CheckMissingIncidentStorageAsync(Action<bool, string> check)
    {
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-xai-expiry-").FullName;
        try
        {
            string database = Path.Combine(directory, "synthetic.db");
            DateTimeOffset firstMissing = Now.AddMinutes(5);
            var tracker = new XaiStatusFeed();
            _ = ReadAt(tracker, Now, Rss(Item()));
            var missing = ReadAt(tracker, firstMissing);
            var store = new UsageStore(database);
            await store.SaveProviderAsync(missing, AgentSchedule.GetSnapshot(firstMissing), Recommendation.Check);
            var reloaded = (await new UsageStore(database).ReadLatestStatusesAsync()).Single(state => state.Provider == ProviderKind.Xai);
            check(reloaded.XaiMissingIncidents.SequenceEqual(missing.XaiMissingIncidents) && reloaded.PendingXaiIncidentIds == missing.PendingXaiIncidentIds,
                "temporary SQLite preserves missing ID and first absence time across a fresh store instance");
            var failed = await RestartPollAsync(firstMissing.AddHours(24), offline: true);
            check(failed.Status == OfficialStatus.Stale && failed.XaiMissingIncidents.Single().MissingSinceUtc == firstMissing && failed.PendingXaiIncidentIds == "synthetic-incident",
                "restart plus total fake transport failure preserves the missing interval beyond 24 hours");
            check(failed.XaiIncidentExpiryNote.Length == 0 && !failed.XaiRecoveryUnconfirmed, "total failure cannot manufacture an expiry or unconfirmed recovery");
            var expired = await RestartPollAsync(firstMissing.AddHours(24).AddMinutes(5), offline: false);
            check(expired.Status == OfficialStatus.Operational && expired.PendingXaiIncidentIds.Length == 0 && expired.XaiMissingIncidents.Count == 0 &&
                expired.XaiIncidentExpiryNote == ExpiryNote && expired.XaiRecoveryUnconfirmed,
                "first valid receipt after restart and total failure expires from the original persisted time");
            var noteReload = (await new UsageStore(database).ReadLatestStatusesAsync()).Single(state => state.Provider == ProviderKind.Xai);
            check(noteReload.XaiIncidentExpiryNote == expired.XaiIncidentExpiryNote && noteReload.XaiRecoveryUnconfirmed,
                "SQLite persists the exact expiry note and unconfirmed-recovery flag");
            var afterRestart = await RestartPollAsync(firstMissing.AddHours(25), offline: false);
            check(afterRestart.Status == OfficialStatus.Operational && afterRestart.XaiIncidentExpiryNote == expired.XaiIncidentExpiryNote && afterRestart.XaiRecoveryUnconfirmed,
                "later restart and healthy receipt retain the latest historical expiry note");
            var laterFailure = await RestartPollAsync(firstMissing.AddHours(26), offline: true);
            check(laterFailure.Status == OfficialStatus.Stale && laterFailure.XaiIncidentExpiryNote == expired.XaiIncidentExpiryNote && laterFailure.XaiRecoveryUnconfirmed,
                "a later total failure preserves the saved expiry explanation and flag");
            var legacy = missing with { XaiMissingIncidents = [], CheckedAtUtc = Now.AddDays(-30), LastSuccessfulCheckUtc = Now.AddDays(-30) };
            await store.SaveProviderAsync(legacy, AgentSchedule.GetSnapshot(Now), Recommendation.Check);
            SetXaiTrackingValue(database, null);
            check(ReadXaiTrackingValue(database) is null, "legacy fixture contains the v1 ID entry with the v2 tracking key removed");
            var legacyFirst = await RestartPollAsync(Now.AddDays(3), offline: false);
            check(legacyFirst.Status == OfficialStatus.Unknown && legacyFirst.XaiMissingIncidents.Single().MissingSinceUtc == Now.AddDays(3),
                "IDs-only legacy cache starts 24 hours at the next valid absence rather than the old cache time");
            check((await RestartPollAsync(Now.AddDays(4).AddMilliseconds(-1), offline: false)).Status == OfficialStatus.Unknown,
                "IDs-only legacy migration preserves CHECK until its new 24-hour boundary");
            check((await RestartPollAsync(Now.AddDays(4), offline: false)).Status == OfficialStatus.Operational,
                "IDs-only legacy migration expires at exactly 24 hours from its first valid absence");
            var damaged = missing with { PendingXaiIncidentIds = "?", XaiMissingIncidents = [], CheckedAtUtc = Now.AddDays(4), LastSuccessfulCheckUtc = Now.AddDays(4) };
            await store.SaveProviderAsync(damaged, AgentSchedule.GetSnapshot(Now), Recommendation.Check);
            check((await RestartPollAsync(Now.AddDays(5), offline: false)).XaiMissingIncidents.SingleOrDefault() == new XaiMissingIncident("?", Now.AddDays(5)) &&
                (await RestartPollAsync(Now.AddDays(6).AddMilliseconds(-1), offline: false)).Status == OfficialStatus.Unknown &&
                (await RestartPollAsync(Now.AddDays(6), offline: false)).Status == OfficialStatus.Operational,
                "SQLite keeps the damaged-tracking clock across restarts");
            foreach (string invalidKind in new[] { "string Version", "duplicate Missing ID", "future missing time", "oversized v2" })
            {
                await store.SaveProviderAsync(missing, AgentSchedule.GetSnapshot(firstMissing), Recommendation.Check);
                var invalid = JsonNode.Parse(ReadXaiTrackingValue(database)!)!.AsObject();
                switch (invalidKind)
                {
                    case "string Version": invalid["Version"] = "2"; break;
                    case "duplicate Missing ID":
                        invalid["Missing"]!.AsArray().Add(invalid["Missing"]![0]!.DeepClone()); break;
                    case "future missing time":
                        invalid["Missing"]![0]!["MissingSinceUtc"] = firstMissing.AddHours(1).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", System.Globalization.CultureInfo.InvariantCulture); break;
                    case "oversized v2": invalid["XaiIncidentExpiryNote"] = new string('x', 32 * 1024 + 1); break;
                }
                SetXaiTrackingValue(database, invalid.ToJsonString());
                var fallback = (await new UsageStore(database).ReadLatestStatusesAsync()).Single(state => state.Provider == ProviderKind.Xai);
                check(fallback.PendingXaiIncidentIds == "synthetic-incident" && fallback.XaiMissingIncidents.Count == 0 && fallback.XaiIncidentExpiryNote.Length == 0,
                    invalidKind + ": invalid v2 falls back to the v1 identity without throwing or retaining its clock");
                var fallbackTracker = new XaiStatusFeed(); fallbackTracker.Restore(fallback);
                DateTimeOffset newMissing = Now.AddDays(10);
                var first = ReadAt(fallbackTracker, newMissing);
                check(first.Status == OfficialStatus.Unknown && first.XaiMissingIncidents.Single().MissingSinceUtc == newMissing,
                    invalidKind + ": the next valid absence begins a fresh 24-hour interval instead of early expiry");
                check(ReadAt(fallbackTracker, newMissing.AddHours(24).AddMilliseconds(-1)).Status == OfficialStatus.Unknown,
                    invalidKind + ": the fallback identity remains in CHECK for the full new interval");
                var released = ReadAt(fallbackTracker, newMissing.AddHours(24));
                check(released.Status == OfficialStatus.Operational && released.XaiIncidentExpiryNote == ExpiryNote,
                    invalidKind + ": fallback releases normally at the new 24-hour boundary");
            }

            async Task<ProviderStatus> RestartPollAsync(DateTimeOffset at, bool offline)
            {
                using var handler = new TestStatusHttpHandler { Offline = offline };
                using var http = new HttpClient(handler);
                using var monitor = new StatusMonitor(new ProviderStatusClient(http, () => at), new UsageStore(database), () => at,
                    pollInterval: TimeSpan.FromHours(1));
                monitor.Start();
                await MonitorTests.WaitUntilAsync(() => !monitor.IsRefreshing && monitor.NextRefreshUtc.HasValue &&
                    monitor.Snapshot().Single(state => state.Provider == ProviderKind.Xai).CheckedAtUtc == at);
                await monitor.StopAsync();
                check(monitor.StorageError.Length == 0, "synthetic expiry restart poll saves without storage errors");
                return monitor.Snapshot().Single(state => state.Provider == ProviderKind.Xai);
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static string? ReadXaiTrackingValue(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM AppMetadata WHERE Key='XaiPendingIncidents.v2';";
        return command.ExecuteScalar() as string;
    }

    private static void SetXaiTrackingValue(string database, string? value)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = value is null ? "DELETE FROM AppMetadata WHERE Key='XaiPendingIncidents.v2';" :
            "INSERT INTO AppMetadata(Key,Value) VALUES('XaiPendingIncidents.v2',$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
        if (value is not null) command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        internal readonly List<string> Requests = [];
        internal readonly HashSet<string> Failed = [];
        internal bool AcceptsXml, HasUserAgent;
        internal string? RssOverride, OversizedUrl, BlockedUrl;
        internal readonly TaskCompletionSource Blocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string url = request.RequestUri!.AbsoluteUri;
            lock (Requests) Requests.Add(url);
            if (Failed.Contains(url)) throw new HttpRequestException("Synthetic source failure");
            if (url == BlockedUrl)
            {
                Blocked.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
            if (url == OversizedUrl)
            {
                var content = new ByteArrayContent([]);
                content.Headers.ContentLength = ProviderStatusClient.MaxResponseBytes + 1L;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }
            if (url == XaiStatusFeed.RssUrl) AcceptsXml = request.Headers.Accept.Any(item => item.MediaType == "application/rss+xml");
            HasUserAgent = request.Headers.UserAgent.ToString().Contains("AIBurgerClock/", StringComparison.Ordinal) && request.Headers.Authorization is null;
            string body = url switch
            {
                XaiStatusFeed.RssUrl => RssOverride ?? EmptyRss, XaiStatusFeed.SummaryUrl => SummaryJson,
                XaiStatusFeed.IncidentsUrl => IncidentsJson,
                _ => throw new InvalidOperationException("Unexpected URL")
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8) };
        }
    }
}
