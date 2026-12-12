namespace AiBurgerClock;

// Display names shared by every host; provider identities, stored values and official URLs stay unchanged.
internal static class ProviderNames
{
    internal static string Provider(ProviderKind provider) => Provider(provider.ToString());

    internal static string Provider(string provider) => provider switch
    {
        nameof(ProviderKind.OpenAI) => "ChatGPT",
        nameof(ProviderKind.Gemini) => "Google AI",
        nameof(ProviderKind.Xai) => "xAI",
        _ => provider
    };

    // The Codex account quota is shown under the ChatGPT product name (scope line: Work/Codex).
    internal static string Quota(QuotaProvider provider) =>
        provider == QuotaProvider.Codex ? "ChatGPT" : QuotaNames.For(provider);

    internal static string ApiCredit(ApiCreditProvider provider) => provider switch
    {
        ApiCreditProvider.Claude => "Claude",
        ApiCreditProvider.OpenAI => "ChatGPT",
        ApiCreditProvider.GoogleAi => "Google AI",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };
}
