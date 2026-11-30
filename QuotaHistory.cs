using System.Globalization;
using System.Text;

namespace AiBurgerClock;

internal interface IQuotaHistoryRecorder
{
    Task RecordAsync(QuotaHistorySample sample, CancellationToken cancellationToken);
}

internal sealed record QuotaHistorySample(QuotaReading Reading, DateTimeOffset SeenAtUtc, bool ApproximateReset,
    IReadOnlyDictionary<string, int>? ResetPrecisionMinutes = null)
{
    internal int? ResetPrecisionFor(string windowId) => ApproximateReset
        ? ResetPrecisionMinutes?.GetValueOrDefault(windowId) ?? 0 : null;
}

internal sealed record QuotaCycle(QuotaProvider Provider, string WindowId, string Label, int? WindowMinutes,
    DateTimeOffset CycleResetUtc, DateTimeOffset FirstSeenUtc, DateTimeOffset LastSeenUtc,
    double MaxUsedPercent, double LastUsedPercent, long Samples, bool EndedEarly = false, DateTimeOffset? ClosedAtUtc = null,
    int? FirstResetPrecisionMinutes = null);

internal sealed class QuotaHistoryRecorder(UsageStore store, Action<string> warn) : IQuotaHistoryRecorder
{
    public async Task RecordAsync(QuotaHistorySample sample, CancellationToken cancellationToken)
    {
        try { await store.RecordQuotaHistoryAsync(sample, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch { warn(QuotaHistory.RecordFailed); }
    }
}

internal static class QuotaHistory
{
    internal static IReadOnlyList<QuotaProvider> Providers { get; } =
        Array.AsReadOnly(new[] { QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Gemini, QuotaProvider.Antigravity });

    internal const int RetentionDays = 400;
    internal const string RecordFailed = "quota-history.write · 한도 주기 기록 저장 실패";
    internal const string ExportMenuLabel = "한도 기록 내보내기…";
    internal const string ExportTitle = "한도 기록 내보내기";
    internal const string ExportFailed = "한도 기록 CSV를 저장하지 못했습니다.";
    internal const string ExportFilter = "CSV 파일 (*.csv)|*.csv";
    internal const string ExportFileName = "quota-history.csv";
    internal const string CsvHeader =
        "Provider,WindowId,Label,WindowMinutes,CycleResetUtc,CycleResetKst,FirstSeenUtc,FirstSeenKst,LastSeenUtc,LastSeenKst,MaxUsedPercent,LastUsedPercent,Samples,EndedEarly,ClosedAtUtc,ClosedAtKst";
    internal static readonly Encoding CsvEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    internal static TimeSpan ResetTolerance(int? first, int? current) => TimeSpan.FromMinutes(
        first is null && current is null ? 2 : Math.Max(120, Math.Max(first ?? 0, current ?? 0)));

    // Keep the original reset as the cycle identity. A missing reset may still
    // sample the cycle until its reset and tolerance have elapsed.
    internal static (QuotaCycle? Closed, QuotaCycle? Open) Apply(QuotaCycle? latest,
        QuotaProvider provider, QuotaWindow window, DateTimeOffset seenAt, int? resetPrecisionMinutes)
    {
        var seen = seenAt.ToUniversalTime();
        var reset = window.ResetsAtUtc?.ToUniversalTime();
        QuotaCycle? closed = null;
        if (latest is not null)
        {
            if (seen < (latest.ClosedAtUtc ?? latest.LastSeenUtc)) return default;
            TimeSpan shift = reset is { } next ? next - latest.CycleResetUtc : TimeSpan.Zero;
            TimeSpan tolerance = ResetTolerance(latest.FirstResetPrecisionMinutes, resetPrecisionMinutes);
            if (shift <= tolerance)
            {
                if (latest.ClosedAtUtc is not null) return default;
                if (seen - latest.CycleResetUtc > tolerance)
                    return (latest with { ClosedAtUtc = seen }, null);
                if (shift < -tolerance) return default; // Do not overwrite with an older reset.
                return (null, latest with
                {
                    Label = window.Label,
                    WindowMinutes = window.WindowMinutes ?? latest.WindowMinutes,
                    LastSeenUtc = seen,
                    MaxUsedPercent = Math.Max(latest.MaxUsedPercent, window.UsedPercent),
                    LastUsedPercent = window.UsedPercent,
                    Samples = latest.Samples + 1
                });
            }
            if (latest.ClosedAtUtc is null)
                closed = latest with { ClosedAtUtc = seen, EndedEarly = latest.CycleResetUtc - seen >= TimeSpan.FromMinutes(15) };
        }

        var opened = reset is { } start && window.UsedPercent > 0
            ? new QuotaCycle(provider, window.Id, window.Label, window.WindowMinutes, start, seen, seen,
                window.UsedPercent, window.UsedPercent, 1, FirstResetPrecisionMinutes: resetPrecisionMinutes)
            : null;
        return (closed, opened);
    }

    internal static string CreateCsv(IEnumerable<QuotaCycle> cycles)
    {
        var csv = new StringBuilder(CsvHeader).Append("\r\n");
        foreach (var cycle in cycles)
        {
            string[] columns =
            [
                cycle.Provider.ToString(), CsvText(cycle.WindowId), CsvText(cycle.Label),
                cycle.WindowMinutes?.ToString(CultureInfo.InvariantCulture) ?? "",
                Utc(cycle.CycleResetUtc), Kst(cycle.CycleResetUtc),
                Utc(cycle.FirstSeenUtc), Kst(cycle.FirstSeenUtc),
                Utc(cycle.LastSeenUtc), Kst(cycle.LastSeenUtc),
                cycle.MaxUsedPercent.ToString("R", CultureInfo.InvariantCulture),
                cycle.LastUsedPercent.ToString("R", CultureInfo.InvariantCulture),
                cycle.Samples.ToString(CultureInfo.InvariantCulture),
                cycle.EndedEarly ? "true" : "false", Utc(cycle.ClosedAtUtc), Kst(cycle.ClosedAtUtc)
            ];
            csv.AppendJoin(',', columns).Append("\r\n");
        }
        return csv.ToString();
    }

    private static string Utc(DateTimeOffset? value) =>
        value?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) ?? "";

    private static string Kst(DateTimeOffset? value) =>
        value?.ToOffset(TimeSpan.FromHours(9)).ToString("O", CultureInfo.InvariantCulture) ?? "";

    private static string CsvText(string text)
    {
        // Window labels and IDs can come from a provider. Keep them as text in spreadsheets.
        if (text.AsSpan().TrimStart() is ['=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠', ..] ||
            text is ['\t' or '\r' or '\n', ..])
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
