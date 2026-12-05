using System.Text.Json;
using System.Text.Json.Serialization;

namespace AiBurgerClock;

// Deliberately contains scheduling metadata only: no CLI output, account identity,
// plan, window identity, percentages, or exception messages may be stored here.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record QuotaPollingDiagnostic(
    [property: JsonRequired] string Provider,
    [property: JsonRequired] DateTimeOffset AttemptedAtUtc,
    [property: JsonRequired] DateTimeOffset RecordedAtUtc,
    [property: JsonRequired] DateTimeOffset NextCheckUtc,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] DateTimeOffset? SelectedResetUtc,
    [property: JsonRequired] bool Succeeded,
    [property: JsonRequired] int ConsecutiveFailures,
    [property: JsonRequired] int ResetAnchorCount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record QuotaPollingDiagnosticFile(
    [property: JsonRequired] int Version,
    [property: JsonRequired] IReadOnlyList<QuotaPollingDiagnostic> Entries);

internal sealed class QuotaPollingDiagnosticLog
{
    internal const int MaximumEntries = 256;
    internal const int MaximumBytes = 128 * 1024;
    private const int CurrentVersion = 2;
    private readonly object gate = new();
    private readonly DiagnosticLogFile file;

    internal QuotaPollingDiagnosticLog(string directory)
    {
        file = new DiagnosticLogFile(directory, "quota-polling-diagnostics-v2.json", MaximumBytes);
    }

    internal string LogPath => file.LogPath;

    // A diagnostic failure must not turn an otherwise successful quota read into
    // a failed read or interrupt recovery notification delivery. Unknown/corrupt
    // existing files are preserved for inspection rather than silently replaced.
    internal bool TryWrite(QuotaPollingDiagnostic entry)
    {
        lock (gate)
        {
            try
            {
                if (!IsValid(entry)) return false;
                List<QuotaPollingDiagnostic> entries = ReadExisting();
                entries.Add(entry);
                if (entries.Count > MaximumEntries)
                    entries.RemoveRange(0, entries.Count - MaximumEntries);

                byte[] bytes = Serialize(entries);
                while (bytes.Length > MaximumBytes && entries.Count > 1)
                {
                    entries.RemoveAt(0);
                    bytes = Serialize(entries);
                }
                if (bytes.Length > MaximumBytes) return false;

                file.WriteAtomic(bytes);
                return true;
            }
            catch (Exception exception) when (IsDiagnosticFailure(exception))
            {
                return false;
            }
        }
    }

    private List<QuotaPollingDiagnostic> ReadExisting()
    {
        byte[]? bytes = file.ReadExistingBytes();
        if (bytes is null) return [];
        QuotaPollingDiagnosticFile? document = JsonSerializer.Deserialize(
            bytes, QuotaJsonContext.Default.QuotaPollingDiagnosticFile);
        if (document is null || document.Version != CurrentVersion || document.Entries is null
            || document.Entries.Count > MaximumEntries || document.Entries.Any(entry => !IsValid(entry)))
            throw new InvalidDataException("Unrecognized diagnostic history.");
        return [.. document.Entries];
    }

    private static byte[] Serialize(List<QuotaPollingDiagnostic> entries) =>
        JsonSerializer.SerializeToUtf8Bytes(new QuotaPollingDiagnosticFile(CurrentVersion, entries),
            QuotaJsonContext.Default.QuotaPollingDiagnosticFile);

    private static bool IsValid(QuotaPollingDiagnostic? entry) => entry is not null
        && entry.Provider is "Codex" or "Claude" or "Gemini" or "Xai" or "Antigravity"
        && entry.Reason is "Regular" or "LowRemaining" or "Exhausted" or "ResetPeriod"
            or "ResetEntry" or "FailureRetry" or "Overdue"
        && IsUtc(entry.AttemptedAtUtc) && IsUtc(entry.RecordedAtUtc) && IsUtc(entry.NextCheckUtc)
        && (entry.SelectedResetUtc is null || IsUtc(entry.SelectedResetUtc.Value))
        && entry.ConsecutiveFailures >= 0 && entry.ResetAnchorCount is >= 0 and <= 64;

    private static bool IsUtc(DateTimeOffset value) => value != default && value.Offset == TimeSpan.Zero;

    private static bool IsDiagnosticFailure(Exception exception) =>
        DiagnosticLogFile.IsFileFailure(exception) || exception is JsonException;
}
