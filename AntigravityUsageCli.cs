using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AiBurgerClock;

internal static class AntigravityUsageCli
{
    internal const int PollMinutes = 30;
    // Keep the identities shared by quota history and the v3 wire contract.
    internal const string FiveHourId = "antigravity-web:five-hour";
    internal const string WeeklyId = "antigravity-web:weekly";

    internal static bool IsReading(QuotaReading reading) =>
        reading is { Provider: QuotaProvider.Antigravity, Windows.Count: 2 } &&
        reading.Windows[0] is { Id: FiveHourId, WindowMinutes: 300, ResetsAtUtc: not null, ResetPrecisionMinutes: null } &&
        reading.Windows[1] is { Id: WeeklyId, WindowMinutes: 10080, ResetsAtUtc: not null, ResetPrecisionMinutes: null };

    internal static QuotaReading Parse(JsonElement data)
    {
        if (!data.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
            throw Format("groups");
        JsonElement buckets = default;
        foreach (var group in groups.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object) throw Format("groups");
            if (Text(group, "name") != "Gemini Models") continue;
            if (buckets.ValueKind != JsonValueKind.Undefined ||
                !group.TryGetProperty("buckets", out buckets) || buckets.ValueKind != JsonValueKind.Array)
                throw Format("buckets");
        }
        if (buckets.ValueKind == JsonValueKind.Undefined) throw Format("groups");

        QuotaWindow? shortWindow = null;
        QuotaWindow? weeklyWindow = null;
        foreach (var bucket in buckets.EnumerateArray())
        {
            if (bucket.ValueKind != JsonValueKind.Object) throw Format("buckets");
            switch (Text(bucket, "id"))
            {
                case "gemini-5h" when shortWindow is null:
                    shortWindow = ReadWindow(bucket, "5h", FiveHourId, "5시간", 300);
                    break;
                case "gemini-weekly" when weeklyWindow is null:
                    weeklyWindow = ReadWindow(bucket, "weekly", WeeklyId, "주간", 10080);
                    break;
                case "gemini-5h" or "gemini-weekly":
                    throw Format("buckets");
            }
        }
        if (shortWindow is null || weeklyWindow is null) throw Format("buckets");
        return new(QuotaProvider.Antigravity, [shortWindow, weeklyWindow]);
    }

    private static QuotaWindow ReadWindow(JsonElement bucket, string window, string id, string label, int minutes)
    {
        if (Text(bucket, "window") != window) throw Format("window");
        if (!bucket.TryGetProperty("remaining_fraction", out var fraction) ||
            fraction.ValueKind != JsonValueKind.Number || !fraction.TryGetDouble(out double remaining) ||
            !double.IsFinite(remaining) || remaining is < 0 or > 1) throw Format("fraction");
        string? resetText = Text(bucket, "reset_time");
        string[] resetFormats = ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:sszzz"];
        if (!DateTimeOffset.TryParseExact(resetText, resetFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var reset) ||
            reset.Year is < 1970 or > 9000) throw Format("reset");
        return new(id, label, (1 - remaining) * 100, reset, minutes);
    }

    private static string? Text(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    internal static QuotaReadException Format(string rule) => new(QuotaFailureKind.FormatChanged, "antigravity." + rule);
}

internal sealed partial class AccountQuotaClient
{
    private static readonly string[] AntigravityTokenCounters =
        ["input_tokens", "output_tokens", "thinking_tokens", "cache_read_tokens", "total_tokens"];

    internal static async Task<QuotaReading> ReadAntigravityProtocolAsync(TextReader reader, CancellationToken token)
    {
        var buffer = new char[4096];
        var output = new StringBuilder();
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > MaximumOutputCharacters) throw AntigravityUsageCli.Format("output-limit");
            output.Append(buffer, 0, count);
        }

        // One complete JSON document. Neither the text response nor any raw diagnostics leave this method.
        try
        {
            using var document = JsonDocument.Parse(output.ToString(), new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || String(root, "status") != "SUCCESS" ||
                !IsZero(root, "num_turns") || !OptionalZero(root, "total_cost_usd") ||
                !root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object ||
                !AntigravityTokenCounters.All(name => IsZero(usage, name)) ||
                !usage.EnumerateObject().All(field => field.Value.ValueKind == JsonValueKind.Number &&
                    field.Value.TryGetDouble(out double count) && count == 0))
                throw AntigravityUsageCli.Format("not-local");
            if (!root.TryGetProperty("command", out var command) || command.ValueKind != JsonValueKind.Object ||
                String(command, "name") != "usage" || !command.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Object) throw AntigravityUsageCli.Format("command");
            return AntigravityUsageCli.Parse(data);
        }
        catch (JsonException) { throw AntigravityUsageCli.Format("json"); }
    }

    // The documented stderr diagnostic and the explicit sign-in markers handled
    // by the previous CLI reader. Recognize them without persisting the text.
    private static string CheckAntigravityAuthentication(string tail, char[] buffer, int count)
    {
        string text = tail + new string(buffer, 0, count);
        if (new[] { "authentication required", "waiting for authentication", "could not authenticate", "sign in to continue" }
            .Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            throw new QuotaReadException(QuotaFailureKind.LoginRequired, "antigravity.auth-required");
        return text.Length <= 64 ? text : text[^64..];
    }
}
