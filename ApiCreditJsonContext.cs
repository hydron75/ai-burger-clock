using System.Text.Json.Serialization;

namespace AiBurgerClock;

// Source-generated JSON metadata for API credit cache, local settings and WebView DOM payloads.
// Keeps Mac trimming (IL2026) clean without runtime reflection.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(ApiCreditPageDom))]
[JsonSerializable(typeof(ApiCreditBucket))]
[JsonSerializable(typeof(ApiCreditReading))]
[JsonSerializable(typeof(ApiCreditCache))]
[JsonSerializable(typeof(ApiCreditProviderSettings))]
[JsonSerializable(typeof(ApiCreditSettings))]
[JsonSerializable(typeof(ApiCreditDailyCount))]
[JsonSerializable(typeof(ApiCreditExportBucket))]
[JsonSerializable(typeof(ApiCreditExportProvider))]
[JsonSerializable(typeof(ApiCreditExportEnvelope))]
internal partial class ApiCreditJsonContext : JsonSerializerContext;
