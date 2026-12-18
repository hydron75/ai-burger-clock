using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AiBurgerClock;

internal interface IAiStudioStatusReader
{
    Task<AiStudioPageText?> ReadAsync(CancellationToken cancellationToken);
}

internal sealed record AiStudioComponentText(string Name, string Today);
internal sealed record AiStudioIncidentText(string Title, string LatestUpdate, string Date);
internal sealed record AiStudioPageText(string Language, string Tier, string Banner,
    AiStudioComponentText[] Components, AiStudioIncidentText[] Incidents);

internal sealed record AiStudioAssessment(OfficialStatus Status, string Reason, string IncidentTitle = "");
internal sealed record GoogleStatusSources(OfficialStatus WorkspaceStatus, string WorkspaceReason,
    OfficialStatus StudioStatus, string StudioReason, DateTimeOffset? StudioCheckedAtUtc);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AiStudioPageText))]
internal sealed partial class AiStudioStatusJson : JsonSerializerContext;

internal static partial class AiStudioStatusPage
{
    internal const int MaximumCharacters = 64 * 1024;
    internal const string OperationalBanner = "All Systems Operational";
    private static readonly string[] DatedLabels = ["MMM d, yyyy", "MMMM d, yyyy", "ddd, MMM d, yyyy", "dddd, MMMM d, yyyy"];
    private static readonly string[] LabelsWithoutYear = ["yyyy MMM d", "yyyy MMMM d", "yyyy ddd, MMM d", "yyyy dddd, MMMM d"];
    private static readonly string[] ComponentNames = ["API", "Multimodal Live API", "Google AI Studio"];

    // Read the rendered dashboard only. Never change the tier, open a dialog, or fetch network resources here.
    internal const string ReadScript = """
        (() => {
            const by = (root, query) => {
                const nodes = root.querySelectorAll(query);
                return nodes.length === 1 ? nodes[0] : null;
            };
            const text = node => (node?.innerText ?? '').trim();
            const panel = by(document, '.status-page-container');
            if (!panel || !document.body.innerText.includes('Google AI Studio and the Gemini API Status')) return null;
            const tier = by(panel, '[data-testid=tier-filter-all][aria-selected=true]');
            const banner = by(panel, '.status-content');
            const history = by(panel, '.daily-log-container');
            if (!tier || !banner || !history || text(by(history, 'h3')) !== 'Past Incidents') return null;
            const components = [...panel.querySelectorAll('[data-testid=service-name]')].map(label => {
                const board = by(label.parentElement, 'ms-status-dashboard');
                if (!board || !text(board).split(/\r?\n/).includes('Today')) return null;
                const days = board.querySelectorAll('.timeline-grid > ms-status-dashboard-day');
                const today = days.length ? by(days[days.length - 1], '.timeline-day') : null;
                if (!today || today.getClientRects().length === 0) return null;
                const explicit = [text(today), today.getAttribute('aria-label'), today.getAttribute('title')]
                    .find(wording => wording?.trim());
                // The observed healthy cell has no wording and no marker, only these two layout classes.
                const unmarked = today.classList.length === 2 && today.classList.contains('xap-inline-dialog') &&
                    today.classList.contains('timeline-day') && today.childElementCount === 0 &&
                    today.getAttribute('data-disabled') === 'false';
                return { name: text(label), today: explicit?.trim() ?? (unmarked ? '' : null) };
            });
            if (components.length !== 3 || components.some(component => !component || component.today === null)) return null;
            const logs = [...history.querySelectorAll('ms-status-daily-log .daily-log')];
            if (logs.length === 0 && text(history).replace(/\s+/g, ' ') !== 'Past Incidents No incidents reported.')
                return null;
            const dateFor = log => {
                for (let group = log; group && group !== history; group = group.parentElement) {
                    const date = by(group, '.daily-log-date');
                    if (date) return text(date);
                }
                return '';
            };
            const incidents = logs.map(log => {
                const titles = [...log.querySelectorAll('.incident-title')]
                    .filter(title => !title.querySelector('.incident-title'));
                return {
                    title: titles.length === 1 ? (titles[0].textContent ?? '').trim() : '',
                    latestUpdate: text(log.querySelector('.incident-event .incident-update-status')),
                    date: dateFor(log)
                };
            });
            return { language: document.documentElement.lang, tier: text(tier), banner: text(banner), components, incidents };
        })()
        """;

    internal static bool IsSource(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && ProviderStatusPages.AiStudio.Equals(uri) &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;

    internal static AiStudioPageText? Decode(string json)
    {
        if (json.Length > MaximumCharacters) return null;
        try { return JsonSerializer.Deserialize(json, AiStudioStatusJson.Default.AiStudioPageText); }
        catch (JsonException) { return null; }
    }

    internal static AiStudioAssessment Unavailable(string reason = "응답 수신 실패") =>
        new(OfficialStatus.Unknown, reason);

    internal static AiStudioAssessment Parse(AiStudioPageText? page, DateTimeOffset now)
    {
        if (page is null) return Unavailable();
        var unknown = Unavailable("페이지 문구 또는 구조 미확인");
        if (page.Language is not { } language ||
            !(language.Equals("en", StringComparison.OrdinalIgnoreCase) || language.StartsWith("en-", StringComparison.OrdinalIgnoreCase)) ||
            page.Tier != "All Tiers" || page.Components is not { Length: 3 } || page.Incidents is null ||
            page.Components.Any(component => component is null) ||
            !page.Components.Select(component => component.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(ComponentNames.Order(StringComparer.Ordinal))) return unknown;

        var banner = page.Banner switch
        {
            OperationalBanner => OfficialStatus.Operational,
            "We are working to resolve the issues as quickly as possible." => OfficialStatus.Degraded,
            "Degraded Performance" => OfficialStatus.Degraded,
            "Partial Outage" => OfficialStatus.PartialOutage,
            "Major Outage" => OfficialStatus.MajorOutage,
            _ => OfficialStatus.Unknown
        };
        if (banner == OfficialStatus.Unknown) return unknown;
        var affected = new List<string>();
        OfficialStatus worst = banner;
        foreach (var component in page.Components)
        {
            var status = component.Today switch
            {
                "" or "Operational" => OfficialStatus.Operational,
                "Degraded Performance" => OfficialStatus.Degraded,
                "Partial Outage" => OfficialStatus.PartialOutage,
                "Major Outage" => OfficialStatus.MajorOutage,
                _ => OfficialStatus.Unknown
            };
            if (status == OfficialStatus.Unknown) return unknown;
            if (IsIssue(status)) affected.Add(component.Name);
            if (Severity(status) > Severity(worst)) worst = status;
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var start = today.AddDays(-7);
        // The dashboard may use a local date that is already tomorrow in UTC.
        var end = today.AddDays(1);
        bool hasReadableDate = false;
        bool hasReadableTitle = false;
        var recent = new List<(DateOnly Date, string Title, string LatestUpdate)>();
        foreach (var incident in page.Incidents)
        {
            if (incident is null) continue;
            var date = ParseDate(incident.Date, end);
            string title = WhitespaceRegex().Replace(incident.Title?.Trim() ?? "", " ").TrimEnd('.').TrimEnd();
            bool titleIsReadable = title.Length is > 0 and <= 240 && !title.Any(char.IsControl);
            hasReadableDate |= date.HasValue;
            hasReadableTitle |= titleIsReadable;
            if (titleIsReadable && date is { } day && day >= start && day <= end)
                recent.Add((day, title, incident.LatestUpdate));
        }
        if (page.Incidents.Length > 0 && (!hasReadableDate || !hasReadableTitle))
            return Unavailable("사건 목록 구조 미확인");

        string incidentTitle = "";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // OrderByDescending is stable; the dashboard puts newer updates first within a day.
        foreach (var (_, title, latestUpdate) in recent.OrderByDescending(item => item.Date))
        {
            if (!seen.Add(title)) continue;
            if (latestUpdate is not ("Detected" or "Identified" or "Investigating" or "Monitoring" or "Update")) continue;
            incidentTitle = title;
            if (worst == OfficialStatus.Operational) worst = OfficialStatus.Degraded;
            break;
        }

        return new(worst, affected.Count > 0 ? string.Join(" · ", affected) : incidentTitle.Length > 0 ?
            "진행 중 사건 있음" : RecommendationPolicy.OfficialLabel(worst), incidentTitle);
    }

    private static DateOnly? ParseDate(string? label, DateOnly end)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        label = label.Trim();
        if (DateOnly.TryParseExact(label, DatedLabels, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        if (DateOnly.TryParseExact(FormattableString.Invariant($"{end.Year:D4} {label}"), LabelsWithoutYear,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date) && date <= end)
            return date;
        return DateOnly.TryParseExact(FormattableString.Invariant($"{end.Year - 1:D4} {label}"), LabelsWithoutYear,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ? date : null;
    }

    internal static ProviderStatus Combine(ProviderStatus workspace, AiStudioAssessment studio, DateTimeOffset? studioCheckedAtUtc,
        bool studioIssueUnresolved = false)
    {
        bool studioWins = IsIssue(studio.Status) && Severity(studio.Status) > Severity(workspace.Status);
        var result = studioWins ? workspace with
        {
            Status = studio.Status,
            Reason = "Gemini API·AI Studio · " + RecommendationPolicy.OfficialLabel(studio.Status),
            RelevantComponent = "Gemini API·AI Studio",
            IncidentId = "",
            IncidentTitle = studio.IncidentTitle,
            UncertainIncidentId = "",
            UncertainIncidentTitle = ""
        } : studioIssueUnresolved && studio.Status == OfficialStatus.Unknown && workspace.Status == OfficialStatus.Operational
            // The last readable AI Studio result was an issue, so a failed read is not a recovery.
            ? workspace with
            {
                Status = OfficialStatus.Unknown,
                Reason = "Gemini API·AI Studio · 장애 확인 뒤 상태 확인 불가",
                RelevantComponent = "Gemini API·AI Studio"
            } : workspace;
        return result with { GoogleSources = new(workspace.Status, workspace.Reason, studio.Status, studio.Reason, studioCheckedAtUtc) };
    }

    internal static bool IsIssue(OfficialStatus status) => Severity(status) > 0;

    private static int Severity(OfficialStatus status) => status switch
    {
        OfficialStatus.MajorOutage => 3,
        OfficialStatus.PartialOutage => 2,
        OfficialStatus.Degraded => 1,
        _ => 0
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
