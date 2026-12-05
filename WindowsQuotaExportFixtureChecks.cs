using System.Text.Json;

namespace AiBurgerClock;

// These cases also exercise the site's real API. Keep the wire body separate from the Windows inputs.
internal static class WindowsQuotaExportFixtureChecks
{
    private static readonly DateTimeOffset Now = new(2032, 3, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly WindowsQuotaExportSettings Settings = new(1, false, "",
        "50000000-0000-4000-8000-000000000001", 1);
    private const string AppVersion = "0.0.0-synthetic";

    internal static void Run(Action<bool, string> check)
    {
        using var stream = typeof(WindowsQuotaExportFixtureChecks).Assembly.GetManifestResourceStream("QuotaExportV3Cases.json")
            ?? throw new InvalidOperationException("Missing shared quota export fixture.");
        using var fixture = JsonDocument.Parse(stream);
        var cases = fixture.RootElement.GetProperty("cases").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);

        foreach (var (id, shortRemaining, weeklyRemaining) in new[]
        {
            ("normal-five", 0.75, 0.5),
            ("antigravity-fraction", 0.875, 0.5),
            ("antigravity-boundaries", 1.0, 0.0)
        })
        {
            var states = SyntheticStates(shortRemaining, weeklyRemaining);
            using var sent = JsonDocument.Parse(WindowsQuotaExportSnapshot.Serialize(states, Settings, Now, AppVersion));
            check(JsonElement.DeepEquals(sent.RootElement, cases[id].GetProperty("body")), "v3 shared fixture sender JSON: " + id);
        }

        foreach (var (id, item) in cases)
        {
            var body = item.GetProperty("body").Deserialize(WindowsQuotaExportJson.Default.WindowsQuotaExportEnvelope)
                ?? throw new InvalidOperationException("Missing shared quota export body: " + id);
            string? canonicalId = item.GetProperty("expectedSenderBody").GetString();
            byte[]? sent = TrySend(body);
            if (canonicalId is null)
            {
                check(sent is null, "v3 shared fixture sender rejects: " + id);
                continue;
            }
            using var actual = sent is null ? null : JsonDocument.Parse(sent);
            check(actual is not null && JsonElement.DeepEquals(actual.RootElement, cases[canonicalId].GetProperty("body")),
                "v3 shared fixture sender contract: " + id);
        }
    }

    private static QuotaState[] SyntheticStates(double shortRemaining, double weeklyRemaining)
    {
        var shortReset = Now.AddHours(3);
        var weeklyReset = Now.AddDays(3);
        var antigravity = ParseAntigravity(shortRemaining, weeklyRemaining, shortReset, weeklyReset);
        // Use panel order here to exercise the sender's distinct wire order.
        return
        [
            State(QuotaProvider.Codex, [new("weekly", "주간", 30, weeklyReset, 10080)], Now, Now.AddHours(1)),
            State(QuotaProvider.Claude, [new("session", "세션 (5시간)", 40, shortReset, 300),
                new("weekly", "주간 전체", 45, weeklyReset, 10080)], Now, Now.AddHours(1)),
            State(QuotaProvider.Gemini, [new("gemini-web:five-hour", "5시간", 20, shortReset, 300),
                new("gemini-web:weekly", "주간", 35, weeklyReset, 10080)], Now, Now.AddMinutes(30)),
            State(QuotaProvider.Antigravity, antigravity.Windows, Now, Now.AddMinutes(30)),
            State(QuotaProvider.Xai, [new("grok:weekly-credits", "주간 크레딧", 55, weeklyReset, 10080)], Now, Now.AddMinutes(30))
        ];
    }

    private static QuotaState State(QuotaProvider provider, IReadOnlyList<QuotaWindow> windows,
        DateTimeOffset? lastSuccess, DateTimeOffset? nextCheck, bool previous = false)
    {
        var presentation = provider switch
        {
            QuotaProvider.Gemini => QuotaPresentationPolicy.GeminiWeb,
            QuotaProvider.Antigravity => QuotaPresentationPolicy.AntigravityCli,
            _ => QuotaPresentationPolicy.Cli
        };
        bool onChange = provider is QuotaProvider.Gemini or QuotaProvider.Antigravity;
        return new(provider, windows.Count == 0 ? null : new(provider, windows),
            LastSuccessfulCheckUtc: lastSuccess, NextCheckUtc: nextCheck, IsPrevious: previous,
            Presentation: presentation, HasResultSinceModeChange: onChange,
            Export: onChange ? QuotaExportMode.OnChange : QuotaExportMode.Completion);
    }

    private static byte[]? TrySend(WindowsQuotaExportEnvelope body)
    {
        QuotaState[] states;
        try
        {
            states = body.Providers.Select(item =>
            {
                var provider = Enum.Parse<QuotaProvider>(item.Provider);
                var windows = item.Rows.Select(row => new QuotaWindow(row.Id, row.Label, row.UsedPercent,
                    row.ResetsAtUtc, row.WindowMinutes, row.ResetPrecisionMinutes)).ToArray();
                if (provider == QuotaProvider.Antigravity && windows is [var fiveHour, var weekly])
                {
                    // Out-of-range values are blocked by the CLI parser before the exporter sees a reading.
                    windows = ParseAntigravity(1 - fiveHour.UsedPercent / 100, 1 - weekly.UsedPercent / 100,
                        fiveHour.ResetsAtUtc!.Value, weekly.ResetsAtUtc!.Value).Windows.ToArray();
                }
                return State(provider, windows, item.LastSuccessUtc, item.NextCheckUtc, item.Reading == "previous");
            }).ToArray();
        }
        catch (QuotaReadException error) when (error.Failure is { Kind: QuotaFailureKind.FormatChanged, Code: "antigravity.fraction" })
        {
            return null;
        }

        try
        {
            return WindowsQuotaExportSnapshot.Serialize(states, Settings with { SourceId = body.SourceId, Seq = body.Seq },
                body.GeneratedAtUtc, body.AppVersion);
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    }

    private static QuotaReading ParseAntigravity(double shortRemaining, double weeklyRemaining,
        DateTimeOffset shortReset, DateTimeOffset weeklyReset)
    {
        using var document = JsonDocument.Parse(FormattableString.Invariant($$"""
            {"groups":[{"name":"Gemini Models","buckets":[
              {"id":"gemini-5h","window":"5h","remaining_fraction":{{shortRemaining}},"reset_time":"{{shortReset:yyyy-MM-dd'T'HH:mm:sszzz}}"},
              {"id":"gemini-weekly","window":"weekly","remaining_fraction":{{weeklyRemaining}},"reset_time":"{{weeklyReset:yyyy-MM-dd'T'HH:mm:sszzz}}"}
            ]}]}
            """));
        return AntigravityUsageCli.Parse(document.RootElement);
    }
}
