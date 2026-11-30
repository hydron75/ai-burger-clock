using System.Text.Json;
using System.Text.Json.Serialization;

namespace AiBurgerClock;

// Windows wire contract only. Never serialize QuotaState/QuotaReading themselves:
// their errors, cache diagnostics and future account fields are not export fields.
internal sealed record WindowsQuotaExportRow(string Id, string Label, double UsedPercent,
    DateTimeOffset? ResetsAtUtc, int? WindowMinutes, bool IsPrevious,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ResetPrecisionMinutes = null);
internal sealed record WindowsQuotaExportProvider(string Provider, string Reading,
    DateTimeOffset? LastSuccessUtc, DateTimeOffset? NextCheckUtc, WindowsQuotaExportRow[] Rows,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WebState = null);
internal sealed record WindowsQuotaExportEnvelope(string Schema, int SchemaVersion, string Type,
    string SourceId, long Seq, string AppVersion, DateTimeOffset GeneratedAtUtc,
    int HeartbeatSeconds, WindowsQuotaExportProvider[] Providers);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WindowsQuotaExportEnvelope))]
[JsonSerializable(typeof(WindowsQuotaExportSettings))]
internal partial class WindowsQuotaExportJson : JsonSerializerContext;

internal static class WindowsQuotaExportSnapshot
{
    internal const int MaximumBytes = 1024 * 1024;
    private static readonly QuotaProvider[] ProviderOrder =
        [QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Gemini, QuotaProvider.Xai, QuotaProvider.Antigravity];

    internal static byte[] Serialize(IReadOnlyList<QuotaState> states, WindowsQuotaExportSettings settings,
        DateTimeOffset generatedAtUtc, string appVersion)
    {
        static bool Text(string value, int maximum)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || value.Any(c => c < 32 || c == 127)) return false;
            for (int i = 0; i < value.Length; i++)
                if (char.IsHighSurrogate(value[i])) { if (++i >= value.Length || !char.IsLowSurrogate(value[i])) return false; }
                else if (char.IsLowSurrogate(value[i])) return false;
            return true;
        }
        if (states.Count != ProviderOrder.Length || !Guid.TryParseExact(settings.SourceId, "D", out _) || settings.Seq < 1 ||
            settings.Seq > WindowsQuotaExportSettingsStore.MaximumSequence || !Text(appVersion, 64))
            throw new InvalidDataException("Invalid quota export envelope.");
        var providers = ProviderOrder.Select(provider =>
        {
            var state = states.Single(s => s.Provider == provider);
            if (state.Export == QuotaExportMode.OnChange) return OnChange(state, states, generatedAtUtc);
            if (state.Export == QuotaExportMode.None) return new(provider.ToString(), "none", null, null, []);
            bool none = state.Reading is null;
            if (!none && (state.LastSuccessfulCheckUtc is null || state.Reading!.Windows.Count is < 1 or > 64 ||
                state.Reading.Windows.Select(w => w.Id).Distinct(StringComparer.Ordinal).Count() != state.Reading.Windows.Count ||
                state.Reading.Windows.Any(w => !Text(w.Id, 512) || !Text(w.Label, 80) || !double.IsFinite(w.UsedPercent) ||
                    w.UsedPercent is < 0 or > 100 || w.WindowMinutes is <= 0 or > 5_256_000)))
                throw new InvalidDataException("Invalid quota export rows.");
            var rows = Rows(state.Reading, state.IsPrevious, generatedAtUtc, approximate: false);
            return new WindowsQuotaExportProvider(provider.ToString(), none ? "none" : state.IsPrevious ? "previous" : "ok",
                none ? null : state.LastSuccessfulCheckUtc?.ToUniversalTime(), state.NextCheckUtc?.ToUniversalTime(), rows);
        }).ToArray();
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new WindowsQuotaExportEnvelope(
            "aiburgerclock.export", 3, "quota", settings.SourceId, settings.Seq, appVersion,
            generatedAtUtc.ToUniversalTime(), 900, providers), WindowsQuotaExportJson.Default.WindowsQuotaExportEnvelope);
        if (body.Length > MaximumBytes) throw new InvalidDataException("Quota export exceeds its size limit.");
        return body;
    }

    internal static WindowsQuotaExportProvider OnChange(QuotaState state, IReadOnlyList<QuotaState> states,
        DateTimeOffset? generatedAtUtc = null)
    {
        if (state.Mode == QuotaSourceMode.Active && state.DependsOn is { } dependency &&
            states.Any(other => other.Provider == dependency && other.Failure?.Kind == QuotaFailureKind.LoginRequired))
            return new(state.Provider.ToString(), "none", null, null, [], "loginRequired");

        string? webState = state.Mode switch
        {
            QuotaSourceMode.Off => "off",
            QuotaSourceMode.Active when state.HasResultSinceModeChange => state.Failure?.Kind switch
            {
                QuotaFailureKind.LoginRequired => "loginRequired",
                QuotaFailureKind.FormatChanged => "formatChanged",
                null => "ok",
                _ => "loadFailed"
            },
            _ => null
        };
        bool exposesReading = webState is "ok" or "formatChanged" or "loadFailed";
        var policy = state.Presentation;
        bool hasRows = exposesReading && state.LastSuccessfulCheckUtc is not null && state.Reading is { } reading &&
            (state.Failure is null || policy?.HideReadingInExport.Contains(state.Failure.Kind) != true) &&
            policy?.AcceptForDisplay?.Invoke(reading) == true;
        bool previous = state.IsPrevious || webState is "formatChanged" or "loadFailed";
        return new(state.Provider.ToString(), hasRows ? previous ? "previous" : "ok" : "none",
            hasRows ? state.LastSuccessfulCheckUtc?.ToUniversalTime() : null,
            exposesReading ? state.NextCheckUtc?.ToUniversalTime() : null,
            hasRows ? Rows(state.Reading, previous, generatedAtUtc, policy?.ApproximateReset == true) : [], webState);
    }

    private static WindowsQuotaExportRow[] Rows(QuotaReading? reading, bool previous, DateTimeOffset? generatedAtUtc, bool approximate) =>
        reading?.Windows.Select(window => new WindowsQuotaExportRow(
            window.Id, window.Label, window.UsedPercent, window.ResetsAtUtc?.ToUniversalTime(),
            window.WindowMinutes, previous || (window.ResetsAtUtc is { } reset && generatedAtUtc is { } generated &&
                generated - reset >= TimeSpan.FromMinutes(approximate ? 30 : 0)),
            approximate && window.ResetsAtUtc is not null && window.ResetPrecisionMinutes > 0
                ? window.ResetPrecisionMinutes : null)).ToArray() ?? [];
}

// A monitor invokes Changed synchronously at refresh start and at completion.
// Each Provider's runner awaits that callback before beginning its next read.
// Capture independently of the coalesced UI callback; no network/file/UI work here.
internal sealed class WindowsQuotaExportBridge : IDisposable
{
    private readonly object sync = new();
    private readonly AccountQuotaMonitor monitor;
    private readonly Action<IReadOnlyList<QuotaState>> completed;
    private readonly HashSet<QuotaProvider> started = new();
    private Dictionary<QuotaProvider, WindowsQuotaExportProvider> lastOnChange;
    private bool disposed;

    internal WindowsQuotaExportBridge(AccountQuotaMonitor monitor, Action<IReadOnlyList<QuotaState>> completed)
    {
        this.monitor = monitor;
        this.completed = completed;
        lastOnChange = OnChangeProviders(monitor.Snapshot());
        monitor.Changed += OnChanged;
    }

    private void OnChanged()
    {
        lock (sync)
        {
            if (disposed) return;
            var states = monitor.Snapshot();
            var onChange = OnChangeProviders(states);
            // A pending read or a new polling timestamp alone does not trigger a send.
            bool changed = states.Any(state =>
                !state.IsRefreshing && onChange.TryGetValue(state.Provider, out var current) && current.WebState is not null &&
                (current.WebState != lastOnChange[state.Provider].WebState || current.Reading != lastOnChange[state.Provider].Reading ||
                 !current.Rows.SequenceEqual(lastOnChange[state.Provider].Rows)));
            int completions = 0;
            foreach (var state in states.Where(state => state.Export == QuotaExportMode.Completion))
            {
                if (state.IsRefreshing) started.Add(state.Provider);
                else if (started.Remove(state.Provider) && state.CheckedAtUtc is not null && state.NextCheckUtc is not null)
                    completions++; // Includes failed reads; excludes cache load, start and cancellation without a result.
            }
            if (completions == 0 && !changed) return;
            lastOnChange = onChange;
            for (int i = 0; i < Math.Max(completions, 1); i++) completed(states);
        }
    }

    private static Dictionary<QuotaProvider, WindowsQuotaExportProvider> OnChangeProviders(IReadOnlyList<QuotaState> states) =>
        states.Where(state => state.Export == QuotaExportMode.OnChange)
            .ToDictionary(state => state.Provider, state => WindowsQuotaExportSnapshot.OnChange(state, states));

    public void Dispose()
    {
        lock (sync)
        {
            disposed = true;
            monitor.Changed -= OnChanged;
            started.Clear();
        }
    }
}
