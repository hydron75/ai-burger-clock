using System.Text.Json;

namespace AiBurgerClock;

// Only the documented discriminator and the normalized upper bound leave the parser.
internal static class ClaudeAuth
{
    internal static QuotaAuth Parse(int exitCode, string json, DateTimeOffset startedAtUtc)
    {
        var unknown = new QuotaAuth(QuotaAuthStatus.Unknown, startedAtUtc);
        var signedOut = new QuotaAuth(QuotaAuthStatus.SignedOut, startedAtUtc);
        if (exitCode == 1) return signedOut;
        if (exitCode != 0) return unknown;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return unknown;

            JsonElement loggedIn = default, method = default, expiresAt = default;
            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "loggedIn":
                        if (loggedIn.ValueKind != JsonValueKind.Undefined) return unknown;
                        loggedIn = property.Value;
                        break;
                    case "authMethod":
                        if (method.ValueKind != JsonValueKind.Undefined) return unknown;
                        method = property.Value;
                        break;
                    case "loginExpiresAt":
                        if (expiresAt.ValueKind != JsonValueKind.Undefined) return unknown;
                        expiresAt = property.Value;
                        break;
                }
            }
            if (loggedIn.ValueKind == JsonValueKind.False) return signedOut;
            if (loggedIn.ValueKind != JsonValueKind.True || method.ValueKind != JsonValueKind.String) return unknown;
            string? authMethod = method.GetString();
            if (authMethod is not ("claude.ai" or "oauth_token" or "api_key" or "api_key_helper" or "third_party"))
                return unknown;
            if (expiresAt.ValueKind == JsonValueKind.Null ||
                (expiresAt.ValueKind == JsonValueKind.Undefined && authMethod != "claude.ai"))
                return new(QuotaAuthStatus.SignedIn, startedAtUtc, authMethod);
            if (expiresAt.ValueKind != JsonValueKind.String || !expiresAt.TryGetDateTimeOffset(out var expiry)) return unknown;
            string timestamp = expiresAt.GetString()!;
            if (!timestamp.EndsWith('Z') && !(timestamp.Length >= 6 && timestamp[^6] is '+' or '-')) return unknown;
            // The end date belongs to the stored subscription login, not to an active API key or gateway.
            return new(QuotaAuthStatus.SignedIn, startedAtUtc, authMethod, authMethod == "claude.ai" ? expiry.ToUniversalTime() : null);
        }
        catch (JsonException) { return unknown; }
    }
    internal const string LoginRequiredText = "Claude CLI 로그인 필요 · 터미널에서 claude auth login";
    internal const string ExpiringText = "로그인 만료 임박 · 터미널에서 claude auth login";
    internal const string AlertTitle = "Claude CLI 로그인 만료 임박";
    internal const string MenuLabel = "Claude CLI 로그인 만료 알림";
    internal const int WarningLeadDays = 7;
    internal static readonly TimeSpan WarningLeadTime = TimeSpan.FromDays(WarningLeadDays);
    internal static DateTimeOffset? WarningExpiry(QuotaAuth? auth, DateTimeOffset now, DateTimeOffset? alreadyWarned = null) =>
        auth is { Status: QuotaAuthStatus.SignedIn, Method: "claude.ai", ExpiresNoLaterThanUtc: { } expiry } &&
        expiry != alreadyWarned && expiry > now &&
        expiry - now <= WarningLeadTime ? expiry : null;
}
