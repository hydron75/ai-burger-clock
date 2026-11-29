namespace AiBurgerClock;

internal static class CodexAuth
{
    private const string ApiKeyPrefix = "API key configured - ";
    private const string ApiKeyNotice = "Authentication is checked when you send a request.";

    // Match complete status replies from the official 0.172.0 CLI. The API key
    // mask is checked in memory and never becomes part of the returned auth.
    internal static QuotaAuth Parse(int exitCode, string output, DateTimeOffset startedAtUtc)
    {
        var lines = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (exitCode == 1 && lines is ["Not logged in"])
            return new(QuotaAuthStatus.SignedOut, startedAtUtc);
        if (exitCode != 0) return new(QuotaAuthStatus.Unknown, startedAtUtc);

        string? method = lines switch
        {
            ["Logged in using ChatGPT"] => "chatgpt",
            ["Logged in using workload identity"] => "workload-identity",
            ["Logged in using access token"] => "access-token",
            ["Logged in using personal access token"] => "personal-access-token",
            ["Logged in using Amazon Bedrock API key"] => "bedrock-api-key",
            ["Logged in using Amazon Bedrock AWS access keys"] => "bedrock-access-keys",
            [string line, ApiKeyNotice] when IsMaskedApiKey(line) => "api-key",
            _ => null
        };
        return new(method is null ? QuotaAuthStatus.Unknown : QuotaAuthStatus.SignedIn, startedAtUtc, method);
    }

    private static bool IsMaskedApiKey(string line)
    {
        if (!line.StartsWith(ApiKeyPrefix, StringComparison.Ordinal)) return false;
        var mask = line.AsSpan(ApiKeyPrefix.Length);
        return mask.SequenceEqual("***") ||
            mask.Length == 16 && mask.Slice(8, 3).SequenceEqual("***") &&
            IsKeyFragment(mask[..8]) && IsKeyFragment(mask[11..]);
    }

    private static bool IsKeyFragment(ReadOnlySpan<char> fragment)
    {
        foreach (char ch in fragment)
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_')) return false;
        return true;
    }
}
