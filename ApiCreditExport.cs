using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AiBurgerClock;

// Shared wire contract for syncing API credit snapshots through the private mobile site.
// Never serialize ApiCreditReading/ApiCreditBucket directly: AccountLabel, Google billing account IDs,
// bucket names, and raw error/page text are intentionally excluded from the wire format.
internal sealed record ApiCreditExportBucket(
    string Kind,
    string Currency,
    decimal RemainingAmount,
    decimal? GrantedAmount,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? GrantedAtUtc = null,
    int? GroupId = null,
    string? GoogleCreditCategory = null)
{
    public override string ToString() => nameof(ApiCreditExportBucket);
}

internal sealed record ApiCreditExportProvider(
    string Provider,
    string State,
    DateTimeOffset? CheckedAtUtc,
    string? Currency,
    decimal? TotalAvailable,
    DateTimeOffset? SoonestExpiryUtc,
    ApiCreditExportBucket[] Buckets)
{
    public override string ToString() => nameof(ApiCreditExportProvider);
}

internal sealed record ApiCreditExportEnvelope(
    string Schema,
    int SchemaVersion,
    string Type,
    string SourceId,
    long Seq,
    string AppVersion,
    DateTimeOffset GeneratedAtUtc,
    ApiCreditExportProvider[] Providers)
{
    public override string ToString() => nameof(ApiCreditExportEnvelope);
}

internal enum ApiCreditExportProviderState { Ok, None, Off, LoginRequired }

internal sealed record ApiCreditRemoteProviderSnapshot(
    ApiCreditProvider Provider,
    ApiCreditExportProviderState State,
    DateTimeOffset? CheckedAtUtc,
    DateTimeOffset GeneratedAtUtc,
    ApiCreditReading? Reading)
{
    public override string ToString() => nameof(ApiCreditRemoteProviderSnapshot);
}

internal enum ApiCreditRemoteFetchFailure
{
    None,
    Empty,
    Address,
    Credential,
    Unauthorized,
    Rejected,
    Redirect,
    Server,
    Network,
    Timeout,
    InvalidPayload
}

internal sealed record ApiCreditRemoteFetchResult(
    bool Succeeded,
    ApiCreditRemoteFetchFailure Failure,
    ApiCreditExportEnvelope? Envelope = null)
{
    public override string ToString() => nameof(ApiCreditRemoteFetchResult);
}

internal static class ApiCreditExportContract
{
    internal const string SchemaName = "aiburgerclock.export";
    internal const int SchemaVersionV1 = 1;
    internal const int SchemaVersionV2 = 2;
    internal const int SchemaVersion = 3;
    internal const string PayloadType = "api-credits";
    internal const string EndpointPath = "/api/api-credits";
    internal const string AuthorizationHeader = "OAI-Sites-Authorization";
    internal const int MaximumBytes = 64 * 1024;
    internal const int MaximumBuckets = 64;
    internal const int MaximumTokenBytes = 2560;
    internal const long MaximumSequence = 9_007_199_254_740_991;
    internal const decimal MaximumAmount = 1_000_000_000_000m;

    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static IReadOnlyList<ApiCreditProvider> ProviderOrder { get; } =
        Array.AsReadOnly([ApiCreditProvider.Claude, ApiCreditProvider.OpenAI, ApiCreditProvider.GoogleAi]);

    private static readonly HashSet<string> EnvelopeFields = new(StringComparer.Ordinal)
    {
        "schema", "schemaVersion", "type", "sourceId", "seq", "appVersion", "generatedAtUtc", "providers"
    };

    private static readonly HashSet<string> ProviderFields = new(StringComparer.Ordinal)
    {
        "provider", "state", "checkedAtUtc", "currency", "totalAvailable", "soonestExpiryUtc", "buckets"
    };

    private static readonly HashSet<string> BucketFieldsV1 = new(StringComparer.Ordinal)
    {
        "kind", "currency", "remainingAmount", "grantedAmount", "expiresAtUtc"
    };

    private static readonly HashSet<string> BucketFieldsV2 = new(StringComparer.Ordinal)
    {
        "kind", "currency", "remainingAmount", "grantedAmount", "expiresAtUtc", "grantedAtUtc", "groupId"
    };

    private static readonly HashSet<string> BucketFieldsV3 = new(BucketFieldsV2, StringComparer.Ordinal)
    {
        "googleCreditCategory"
    };

    internal static Uri Endpoint(string siteUrl)
    {
        if (siteUrl is null || siteUrl.Length > 2048 ||
            !Uri.TryCreate(siteUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            uri.UserInfo.Length != 0 ||
            uri.AbsolutePath != "/" ||
            uri.Query.Length != 0 ||
            uri.Fragment.Length != 0)
        {
            throw new ArgumentException("An HTTPS site origin is required.");
        }
        return new Uri(uri, EndpointPath);
    }

    internal static string NormalizeSiteOrigin(string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(siteUrl);
        return Endpoint(siteUrl.Trim()).GetLeftPart(UriPartial.Authority);
    }

    internal static bool IsValidEndpoint(Uri? endpoint) =>
        endpoint is not null &&
        endpoint.IsAbsoluteUri &&
        endpoint.Scheme == Uri.UriSchemeHttps &&
        endpoint.UserInfo.Length == 0 &&
        endpoint.AbsolutePath == EndpointPath &&
        endpoint.Query.Length == 0 &&
        endpoint.Fragment.Length == 0 &&
        endpoint.OriginalString.Length <= 2048 + EndpointPath.Length;

    internal static void ValidateServiceToken(string token)
    {
        if (string.IsNullOrEmpty(token) || token.Any(c => c < 33 || c > 126) || Utf8.GetByteCount(token) > MaximumTokenBytes)
            throw new ArgumentException("Invalid service token.");
    }

    internal static byte[] Serialize(
        IReadOnlyList<ApiCreditState> states,
        string sourceId,
        long seq,
        DateTimeOffset generatedAtUtc,
        string appVersion)
    {
        ArgumentNullException.ThrowIfNull(states);
        if (states.Count != ProviderOrder.Count)
            throw new InvalidDataException("Invalid API credit export provider count.");

        var byProvider = new Dictionary<ApiCreditProvider, ApiCreditState>(ProviderOrder.Count);
        foreach (var state in states)
        {
            if (state is null || !Enum.IsDefined(state.Provider) || !byProvider.TryAdd(state.Provider, state))
                throw new InvalidDataException("Invalid or duplicate API credit export provider.");
        }

        var providers = new ApiCreditExportProvider[ProviderOrder.Count];
        for (int i = 0; i < ProviderOrder.Count; i++)
        {
            var provider = ProviderOrder[i];
            if (!byProvider.TryGetValue(provider, out var state))
                throw new InvalidDataException("Missing API credit export provider.");
            providers[i] = BuildProvider(state);
        }

        var envelope = new ApiCreditExportEnvelope(
            SchemaName,
            SchemaVersion,
            PayloadType,
            sourceId,
            seq,
            appVersion,
            generatedAtUtc.ToUniversalTime(),
            providers);

        ValidateEnvelope(envelope);
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(
            envelope, ApiCreditJsonContext.Default.ApiCreditExportEnvelope);
        if (body.Length > MaximumBytes)
            throw new InvalidDataException("API credit export exceeds its size limit.");
        return body;
    }

    internal static ApiCreditExportEnvelope ParseEnvelope(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.IsEmpty || utf8Json.Length > MaximumBytes)
            throw new InvalidDataException("Invalid API credit export payload size.");

        var options = new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 16
        };

        using var document = JsonDocument.Parse(utf8Json.ToArray(), options);
        ValidateJsonStructure(document.RootElement);

        var envelope = JsonSerializer.Deserialize(utf8Json, ApiCreditJsonContext.Default.ApiCreditExportEnvelope)
            ?? throw new InvalidDataException("Invalid API credit export envelope.");
        ValidateEnvelope(envelope);
        return envelope;
    }

    internal static void ValidateEnvelope(ApiCreditExportEnvelope envelope)
    {
        if (envelope is null ||
            !string.Equals(envelope.Schema, SchemaName, StringComparison.Ordinal) ||
            envelope.SchemaVersion is not (SchemaVersionV1 or SchemaVersionV2 or SchemaVersion) ||
            !string.Equals(envelope.Type, PayloadType, StringComparison.Ordinal) ||
            !IsCanonicalLowercaseGuid(envelope.SourceId) ||
            envelope.Seq < 1 || envelope.Seq > MaximumSequence ||
            !IsValidCleanText(envelope.AppVersion, 64) ||
            !IsValidUtcTimestamp(envelope.GeneratedAtUtc) ||
            envelope.Providers is null ||
            envelope.Providers.Length != ProviderOrder.Count)
        {
            throw new InvalidDataException("Invalid API credit export envelope.");
        }

        for (int i = 0; i < ProviderOrder.Count; i++)
        {
            var item = envelope.Providers[i];
            var expectedProvider = ProviderOrder[i];
            if (item is null || !string.Equals(item.Provider, expectedProvider.ToString(), StringComparison.Ordinal))
                throw new InvalidDataException("Invalid API credit export provider order.");
            ValidateProvider(item, envelope.SchemaVersion);
        }
    }

    internal static ApiCreditRemoteProviderSnapshot ToProviderSnapshot(
        ApiCreditExportEnvelope envelope,
        ApiCreditProvider provider)
    {
        if (!Enum.IsDefined(provider))
            throw new ArgumentOutOfRangeException(nameof(provider));
        ValidateEnvelope(envelope);

        var item = envelope.Providers.Single(p => string.Equals(p.Provider, provider.ToString(), StringComparison.Ordinal));
        var state = ParseProviderState(item.State);
        if (state != ApiCreditExportProviderState.Ok)
            return new(provider, state, null, envelope.GeneratedAtUtc, null);

        var buckets = new ApiCreditBucket[item.Buckets.Length];
        for (int i = 0; i < item.Buckets.Length; i++)
        {
            var wire = item.Buckets[i];
            buckets[i] = new ApiCreditBucket(
                ParseBucketKind(wire.Kind),
                wire.Currency,
                wire.RemainingAmount,
                wire.GrantedAmount,
                wire.ExpiresAtUtc,
                Name: null,
                GrantedAtUtc: wire.GrantedAtUtc,
                GroupId: wire.GroupId,
                GoogleCategory: ParseGoogleCategory(wire.GoogleCreditCategory));
        }

        var reading = new ApiCreditReading(
            provider,
            AccountLabel: null,
            item.Currency!,
            item.TotalAvailable!.Value,
            Array.AsReadOnly(buckets),
            item.SoonestExpiryUtc);

        var checkedAtUtc = item.CheckedAtUtc!.Value;
        UsageStore.ValidateApiCreditCache(
            new ApiCreditCache(UsageStore.ApiCreditCacheVersion, checkedAtUtc, reading), provider);

        return new(provider, ApiCreditExportProviderState.Ok, checkedAtUtc, envelope.GeneratedAtUtc, reading);
    }

    private static ApiCreditExportProvider BuildProvider(ApiCreditState state)
    {
        string providerName = state.Provider.ToString();
        if (state.Mode != ApiCreditSourceMode.Active)
            return new(providerName, "off", null, null, null, null, []);

        if (state.Failure?.Kind == ApiCreditFailureKind.LoginRequired)
            return new(providerName, "loginRequired", null, null, null, null, []);

        if (state.Reading is { } reading && state.LastSuccessfulCheckUtc is { } lastSuccess)
        {
            if (reading.Provider != state.Provider || reading.Buckets is null || reading.Buckets.Count > MaximumBuckets)
                throw new InvalidDataException("Invalid API credit reading for export.");

            var namedGroups = new Dictionary<(ApiCreditBucketKind Kind, string Name, string Currency), int>();
            var opaqueGroups = new Dictionary<(ApiCreditBucketKind Kind, int GroupId, string Currency), int>();
            int nextGroupId = 1;
            var buckets = new ApiCreditExportBucket[reading.Buckets.Count];
            for (int i = 0; i < reading.Buckets.Count; i++)
            {
                var bucket = reading.Buckets[i] ?? throw new InvalidDataException("Invalid API credit bucket.");
                int? groupId = null;
                if (!string.IsNullOrWhiteSpace(bucket.Name))
                {
                    var key = (bucket.Kind, bucket.Name.Trim(), bucket.Currency);
                    if (!namedGroups.TryGetValue(key, out int assigned))
                    {
                        assigned = nextGroupId++;
                        namedGroups[key] = assigned;
                    }
                    groupId = assigned;
                }
                else if (bucket.GroupId is { } existingGroupId)
                {
                    if (existingGroupId < 1 || existingGroupId > MaximumBuckets)
                        throw new InvalidDataException("Invalid API credit bucket groupId.");
                    var key = (bucket.Kind, existingGroupId, bucket.Currency);
                    if (!opaqueGroups.TryGetValue(key, out int assigned))
                    {
                        assigned = nextGroupId++;
                        opaqueGroups[key] = assigned;
                    }
                    groupId = assigned;
                }
                buckets[i] = new ApiCreditExportBucket(
                    BucketKindToWire(bucket.Kind),
                    bucket.Currency,
                    bucket.RemainingAmount,
                    bucket.GrantedAmount,
                    bucket.ExpiresAtUtc?.ToUniversalTime(),
                    bucket.GrantedAtUtc?.ToUniversalTime(),
                    groupId,
                    GoogleCategoryToWire(state.Provider, bucket));
            }

            return new(
                providerName,
                "ok",
                lastSuccess.ToUniversalTime(),
                reading.Currency,
                reading.TotalAvailable,
                reading.SoonestExpiryUtc?.ToUniversalTime(),
                buckets);
        }

        return new(providerName, "none", null, null, null, null, []);
    }

    private static string? GoogleCategoryToWire(ApiCreditProvider provider, ApiCreditBucket bucket) =>
        ApiCreditPanelModel.ClassifyGoogleBucket(provider, bucket) switch
        {
            ApiCreditGoogleCategory.Monthly => "monthly",
            ApiCreditGoogleCategory.VertexTrial => "vertexTrial",
            ApiCreditGoogleCategory.Other => "other",
            null => null,
            _ => throw new InvalidDataException("Unsupported Google credit category.")
        };

    private static ApiCreditGoogleCategory? ParseGoogleCategory(string? category) => category switch
    {
        null => null,
        "monthly" => ApiCreditGoogleCategory.Monthly,
        "vertexTrial" => ApiCreditGoogleCategory.VertexTrial,
        "other" => ApiCreditGoogleCategory.Other,
        _ => throw new InvalidDataException("Invalid Google credit category.")
    };

    private static void ValidateProvider(ApiCreditExportProvider item, int schemaVersion)
    {
        var state = ParseProviderState(item.State);
        if (state != ApiCreditExportProviderState.Ok)
        {
            if (item.CheckedAtUtc is not null ||
                item.Currency is not null ||
                item.TotalAvailable is not null ||
                item.SoonestExpiryUtc is not null ||
                item.Buckets is not { Length: 0 })
            {
                throw new InvalidDataException("Non-ok API credit export provider must omit reading fields.");
            }
            return;
        }

        if (item.CheckedAtUtc is not { } checkedAt || !IsValidUtcTimestamp(checkedAt) ||
            !IsValidCurrencyCode(item.Currency) ||
            item.TotalAvailable is not { } totalAvailable ||
            totalAvailable < 0m || totalAvailable > MaximumAmount ||
            item.Buckets is null || item.Buckets.Length > MaximumBuckets)
        {
            throw new InvalidDataException("Invalid ok API credit export provider.");
        }

        if (item.SoonestExpiryUtc is { } soonest && !IsValidUtcTimestamp(soonest))
            throw new InvalidDataException("Invalid soonestExpiryUtc.");

        decimal sum = 0m;
        DateTimeOffset? expectedSoonest = null;
        foreach (var bucket in item.Buckets)
        {
            if (bucket is null)
                throw new InvalidDataException("Null API credit export bucket.");
            var kind = ParseBucketKind(bucket.Kind);
            if (bucket.GoogleCreditCategory is { } category &&
                (schemaVersion != SchemaVersion || item.Provider != "GoogleAi" ||
                 kind != ApiCreditBucketKind.CloudCredit || category is not ("monthly" or "vertexTrial" or "other")))
                throw new InvalidDataException("Invalid Google credit category.");

            if (!string.Equals(bucket.Currency, item.Currency, StringComparison.Ordinal) ||
                bucket.RemainingAmount < 0m || bucket.RemainingAmount > MaximumAmount ||
                bucket.GrantedAmount is < 0m or > MaximumAmount ||
                (bucket.ExpiresAtUtc is { } expiry && !IsValidUtcTimestamp(expiry)) ||
                (bucket.GrantedAtUtc is { } grantedAt && !IsValidUtcTimestamp(grantedAt)) ||
                (bucket.GroupId is { } groupId && (groupId < 1 || groupId > MaximumBuckets)) ||
                (schemaVersion == SchemaVersionV1 && (bucket.GrantedAtUtc is not null || bucket.GroupId is not null)))
            {
                throw new InvalidDataException("Invalid API credit export bucket.");
            }

            try { sum = checked(sum + bucket.RemainingAmount); }
            catch (OverflowException) { throw new InvalidDataException("API credit bucket sum overflow."); }

            if (bucket.RemainingAmount > 0m && bucket.ExpiresAtUtc is { } activeExpiry &&
                (expectedSoonest is null || activeExpiry < expectedSoonest.Value))
            {
                expectedSoonest = activeExpiry;
            }
        }

        if (sum != totalAvailable || item.SoonestExpiryUtc != expectedSoonest)
            throw new InvalidDataException("API credit export totals or expiry mismatch.");
    }

    private static void ValidateJsonStructure(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("API credit export root must be a JSON object.");

        ValidateObjectFields(root, EnvelopeFields);
        var versionElement = root.GetProperty("schemaVersion");
        if (versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out int schemaVersion) ||
            schemaVersion is not (SchemaVersionV1 or SchemaVersionV2 or SchemaVersion))
        {
            throw new InvalidDataException("Unsupported API credit export schemaVersion.");
        }

        var expectedBucketFields = schemaVersion switch
        {
            SchemaVersionV1 => BucketFieldsV1,
            SchemaVersionV2 => BucketFieldsV2,
            _ => BucketFieldsV3
        };

        if (!IsExplicitUtcTimestampString(root.GetProperty("generatedAtUtc")))
            throw new InvalidDataException("generatedAtUtc must be an explicit UTC ISO 8601 string.");

        var providers = root.GetProperty("providers");
        if (providers.ValueKind != JsonValueKind.Array || providers.GetArrayLength() != ProviderOrder.Count)
            throw new InvalidDataException("providers must be a 3-element JSON array.");

        foreach (var provider in providers.EnumerateArray())
        {
            if (provider.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Provider entry must be a JSON object.");
            ValidateObjectFields(provider, ProviderFields);

            if (!IsNullOrExplicitUtcTimestampString(provider.GetProperty("checkedAtUtc")) ||
                !IsNullOrExplicitUtcTimestampString(provider.GetProperty("soonestExpiryUtc")))
            {
                throw new InvalidDataException("Provider timestamp must be null or an explicit UTC ISO 8601 string.");
            }

            var buckets = provider.GetProperty("buckets");
            if (buckets.ValueKind != JsonValueKind.Array || buckets.GetArrayLength() > MaximumBuckets)
                throw new InvalidDataException("buckets must be a JSON array within the bucket limit.");

            foreach (var bucket in buckets.EnumerateArray())
            {
                if (bucket.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Bucket entry must be a JSON object.");
                ValidateObjectFields(bucket, expectedBucketFields);
                if (!IsNullOrExplicitUtcTimestampString(bucket.GetProperty("expiresAtUtc")))
                    throw new InvalidDataException("Bucket expiresAtUtc must be null or an explicit UTC ISO 8601 string.");
                if (schemaVersion == SchemaVersion &&
                    bucket.GetProperty("googleCreditCategory").ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
                    throw new InvalidDataException("Bucket googleCreditCategory must be null or a string.");
                if (schemaVersion >= SchemaVersionV2)
                {
                    if (!IsNullOrExplicitUtcTimestampString(bucket.GetProperty("grantedAtUtc")))
                        throw new InvalidDataException("Bucket grantedAtUtc must be null or an explicit UTC ISO 8601 string.");
                    var groupElement = bucket.GetProperty("groupId");
                    if (groupElement.ValueKind != JsonValueKind.Null &&
                        (groupElement.ValueKind != JsonValueKind.Number || !groupElement.TryGetInt32(out _)))
                    {
                        throw new InvalidDataException("Bucket groupId must be null or an integer.");
                    }
                }
            }
        }
    }

    private static void ValidateObjectFields(JsonElement obj, HashSet<string> expectedFields)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in obj.EnumerateObject())
        {
            if (!expectedFields.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException("Unexpected or duplicate JSON property in API credit export.");
        }
        if (seen.Count != expectedFields.Count)
            throw new InvalidDataException("Missing required JSON property in API credit export.");
    }

    private static bool IsNullOrExplicitUtcTimestampString(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null || IsExplicitUtcTimestampString(element);

    private static bool IsExplicitUtcTimestampString(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String) return false;
        string? raw = element.GetString();
        if (string.IsNullOrEmpty(raw)) return false;
        return raw.EndsWith("Z", StringComparison.OrdinalIgnoreCase) ||
               raw.EndsWith("+00:00", StringComparison.Ordinal) ||
               raw.EndsWith("-00:00", StringComparison.Ordinal);
    }

    private static string BucketKindToWire(ApiCreditBucketKind kind) => kind switch
    {
        ApiCreditBucketKind.Purchased => "purchased",
        ApiCreditBucketKind.Promotional => "promotional",
        ApiCreditBucketKind.CloudCredit => "cloudCredit",
        _ => throw new InvalidDataException("Unsupported API credit bucket kind.")
    };

    private static ApiCreditBucketKind ParseBucketKind(string? kind) => kind switch
    {
        "purchased" => ApiCreditBucketKind.Purchased,
        "promotional" => ApiCreditBucketKind.Promotional,
        "cloudCredit" => ApiCreditBucketKind.CloudCredit,
        _ => throw new InvalidDataException("Invalid API credit bucket kind.")
    };

    private static ApiCreditExportProviderState ParseProviderState(string? state) => state switch
    {
        "ok" => ApiCreditExportProviderState.Ok,
        "none" => ApiCreditExportProviderState.None,
        "off" => ApiCreditExportProviderState.Off,
        "loginRequired" => ApiCreditExportProviderState.LoginRequired,
        _ => throw new InvalidDataException("Invalid API credit provider state.")
    };

    private static bool IsCanonicalLowercaseGuid(string? value) =>
        value is { Length: 36 } &&
        Guid.TryParseExact(value, "D", out var parsed) &&
        string.Equals(value, parsed.ToString("D"), StringComparison.Ordinal);

    private static bool IsValidUtcTimestamp(DateTimeOffset value) =>
        value.Offset == TimeSpan.Zero &&
        value >= DateTimeOffset.UnixEpoch &&
        value.Year <= 9000;

    private static bool IsValidCurrencyCode(string? currency) =>
        currency is { Length: 3 } &&
        currency[0] is >= 'A' and <= 'Z' &&
        currency[1] is >= 'A' and <= 'Z' &&
        currency[2] is >= 'A' and <= 'Z';

    private static bool IsValidCleanText(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (ch < 32 || ch == 127) return false;
            if (char.IsHighSurrogate(ch))
            {
                if (++i >= value.Length || !char.IsLowSurrogate(value[i])) return false;
            }
            else if (char.IsLowSurrogate(ch))
            {
                return false;
            }
        }
        return true;
    }
}

// Portable read-only HTTP client for hosts (e.g. macOS) that read synced API credit snapshots
// from the private mobile site via a read-only service bearer token.
internal sealed class ApiCreditRemoteClient : IDisposable
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);
    private readonly HttpClient http;
    private readonly TimeSpan timeout;

    internal static HttpClientHandler CreateHandler() => CreateHandler(OperatingSystem.IsWindows());

    internal static HttpClientHandler CreateHandler(bool checkCertificateRevocationList) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseDefaultCredentials = false,
        // Keep Windows explicit online CRL check; on macOS/Linux rely on OS default TLS trust validation
        // because forced X509RevocationMode.Online fails with AuthenticationException on modern certs.
        // Never install a ServerCertificateCustomValidationCallback bypass.
        CheckCertificateRevocationList = checkCertificateRevocationList
    };

    internal ApiCreditRemoteClient(HttpMessageHandler? handler = null, TimeSpan? requestTimeout = null)
    {
        timeout = requestTimeout ?? DefaultTimeout;
        http = new HttpClient(handler ?? CreateHandler())
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan
        };
    }

    internal async Task<ApiCreditRemoteFetchResult> FetchAsync(
        Uri endpoint,
        string readToken,
        CancellationToken cancellationToken = default)
    {
        if (!ApiCreditExportContract.IsValidEndpoint(endpoint))
            return new(false, ApiCreditRemoteFetchFailure.Address);

        try { ApiCreditExportContract.ValidateServiceToken(readToken); }
        catch (ArgumentException) { return new(false, ApiCreditRemoteFetchFailure.Credential); }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Add(ApiCreditExportContract.AuthorizationHeader, "Bearer " + readToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            int status = (int)response.StatusCode;

            if (status is 204 or 404)
                return new(true, ApiCreditRemoteFetchFailure.Empty);
            if (status is 401 or 403)
                return new(false, ApiCreditRemoteFetchFailure.Unauthorized);
            if (status is >= 300 and < 400)
                return new(false, ApiCreditRemoteFetchFailure.Redirect);
            if (status is >= 500 and < 600)
                return new(false, ApiCreditRemoteFetchFailure.Server);
            if (status != 200)
                return new(false, ApiCreditRemoteFetchFailure.Rejected);

            if (response.Content.Headers.ContentLength is > ApiCreditExportContract.MaximumBytes)
                return new(false, ApiCreditRemoteFetchFailure.InvalidPayload);

            byte[]? payload = await ReadBoundedAsync(response.Content, ApiCreditExportContract.MaximumBytes, deadline.Token)
                .ConfigureAwait(false);
            if (payload is null)
                return new(false, ApiCreditRemoteFetchFailure.InvalidPayload);

            try
            {
                var envelope = ApiCreditExportContract.ParseEnvelope(payload);
                return new(true, ApiCreditRemoteFetchFailure.None, envelope);
            }
            catch (Exception error) when (error is InvalidDataException or JsonException)
            {
                return new(false, ApiCreditRemoteFetchFailure.InvalidPayload);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, ApiCreditRemoteFetchFailure.Timeout);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return new(false, ApiCreditRemoteFetchFailure.Network);
        }
    }

    private static async Task<byte[]?> ReadBoundedAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[4096];
        int total = 0;
        while (true)
        {
            int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            total += read;
            if (total > maximumBytes) return null;
            memory.Write(buffer, 0, read);
        }
        return memory.ToArray();
    }

    public void Dispose() => http.Dispose();
}

internal enum ApiCreditRemoteCacheAction { None, Write, Delete }

internal enum ApiCreditRemoteLocalFailure
{
    InvalidAddress,
    MissingCredential,
    CredentialStoreReadFailed,
    InvalidCredential
}

internal sealed record ApiCreditRemoteReduction(
    ApiCreditState State,
    ApiCreditRemoteCacheAction CacheAction,
    ApiCreditCache? CacheToWrite = null,
    string Notice = "",
    bool NoticeIsError = false)
{
    // Never include balances, URLs or credentials in diagnostics.
    public override string ToString() => nameof(ApiCreditRemoteReduction);
}

// Shared remote-state transition rules and panel-detail wording for hosts reading synced API credit snapshots.
// Hosts retain native secret storage, setup UI, menu placement and toast/feedback surfaces.
internal static class ApiCreditRemotePolicy
{
    internal const string RemoteEmptyNoticeText = "아직 Windows에서 송신된 API 크레딧 정보가 없습니다.";
    internal const string RemoteInvalidPayloadNoticeText = "원격 API 크레딧 응답 형식을 읽을 수 없습니다.";
    internal const string RemoteRedirectNoticeText = "원격 사이트가 리다이렉트를 반환해 조회하지 못했습니다.";
    internal const string RemoteTimeoutNoticeText = "원격 사이트 응답 시간이 초과되었습니다.";
    internal const string RemoteRejectedNoticeText = "원격 사이트 요청이 거부되었습니다.";
    internal const string RemoteAddressNoticeText = "원격 사이트 주소가 올바르지 않습니다.";
    internal const string RemoteAddressSetupNoticeText = "원격 사이트 주소가 올바르지 않습니다. 원격 연결 설정을 확인해 주세요.";
    internal const string RemoteCredentialNoticeText = "서비스 토큰 형식이 올바르지 않습니다.";
    internal const string RemoteCredentialSetupNoticeText = "서비스 토큰 형식이 올바르지 않습니다. 원격 연결 설정에서 다시 입력해 주세요.";
    internal const string RemoteMissingCredentialNoticeText = "저장된 서비스 토큰이 없습니다. 원격 연결 설정에서 입력해 주세요.";
    internal const string RemoteCredentialReadFailedNoticeText = "저장된 서비스 토큰을 읽지 못했습니다. 자격 증명 저장소 접근 권한을 확인해 주세요.";
    internal const string RemoteNetworkNoticeText = "원격 사이트에 연결하지 못했습니다. 네트워크를 확인해 주세요.";

    internal const string CacheReadErrorText = "저장된 API 크레딧 정보 확인 실패";
    internal const string CacheWriteErrorText = "저장된 API 크레딧 정보 저장 실패";
    internal const string CacheDeleteErrorText = "저장된 API 크레딧 정보 삭제 실패";
    internal const string DailyCountWriteErrorText = "저장된 API 크레딧 조회 횟수 저장 실패";

    internal static string RemoteNoneNoticeText(ApiCreditProvider provider) =>
        $"Windows 앱에 아직 조회된 {ProviderNames.ApiCredit(provider)} 크레딧 값이 없습니다.";

    internal static string RemoteOffNoticeText(ApiCreditProvider provider) =>
        $"Windows 앱에서 {ProviderNames.ApiCredit(provider)} API 크레딧 조회가 꺼져 있습니다.";

    internal static string RemoteLoginRequiredNoticeText(ApiCreditProvider provider) =>
        $"Windows 앱에서 {ProviderNames.ApiCredit(provider)} API 크레딧을 다시 로그인한 뒤 조회해 주세요.";

    internal static string RemoteUnauthorizedNoticeText(ApiCreditProvider provider) =>
        $"{ProviderNames.ApiCredit(provider)} 원격 조회 인증에 실패했습니다. 서비스 토큰을 확인해 주세요.";

    internal static string RemoteServerNoticeText(ApiCreditProvider provider) =>
        $"원격 사이트 오류로 {ProviderNames.ApiCredit(provider)} 크레딧을 조회하지 못했습니다.";

    internal static string RemoteDetailText(string notice) => "원격 상태: " + notice;

    internal static bool ShouldClearCooldownOnReconfigure(ApiCreditState state, bool originChanged)
    {
        ArgumentNullException.ThrowIfNull(state);
        return originChanged ||
            state.Failure?.Kind == ApiCreditFailureKind.LoginRequired ||
            state.Failure?.Rule is "remote.unauthorized" or "remote.credential" or "remote.address";
    }

    internal static ApiCreditState ProjectSnapshot(
        ApiCreditState state,
        DateTimeOffset nowUtc,
        string? dailyCountDateKst,
        int dailyCountUsed,
        DateTimeOffset? cooldownUntilUtc,
        string dailyCountWriteError = "")
    {
        ArgumentNullException.ThrowIfNull(state);
        var now = nowUtc.ToUniversalTime();
        string todayKst = ApiCreditMonitor.KstDateKey(now);
        bool sameDay = string.Equals(dailyCountDateKst, todayKst, StringComparison.Ordinal);
        int usedToday = sameDay ? dailyCountUsed : 0;
        DateTimeOffset? activeCooldown = cooldownUntilUtc is { } cd && cd > now ? cd : null;
        bool stale = state.Reading is not null && (
            state.IsPrevious ||
            state.LastSuccessfulCheckUtc is not { } success ||
            now - success >= ApiCreditMonitor.StaleThreshold ||
            now < success.AddMinutes(-5));
        string cacheError = ApiCreditMonitor.EffectiveCacheError(state.CacheError, dailyCountWriteError, sameDay);
        return state with
        {
            IsPrevious = stale,
            CacheError = cacheError,
            CooldownUntilUtc = activeCooldown,
            DailyCountDateKst = todayKst,
            DailyCountUsed = usedToday
        };
    }

    internal static ApiCreditState ApplyRestoredCache(
        ApiCreditState current,
        ApiCreditCache? cache,
        string readError = "")
    {
        ArgumentNullException.ThrowIfNull(current);
        if (current.Mode != ApiCreditSourceMode.Active ||
            current.Reading is not null ||
            current.CheckedAtUtc is not null)
        {
            return current;
        }
        if (cache is not null)
        {
            return current with
            {
                Reading = cache.Reading,
                LastSuccessfulCheckUtc = cache.SuccessfulAtUtc,
                IsPrevious = true,
                CacheError = readError.Length > 0 ? readError : current.CacheError
            };
        }
        if (readError.Length > 0)
            return current with { CacheError = readError };
        return current;
    }

    internal static ApiCreditRemoteReduction Reduce(
        ApiCreditState current,
        ApiCreditProvider provider,
        ApiCreditRemoteFetchResult fetch,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(fetch);
        if (!Enum.IsDefined(provider))
            throw new ArgumentOutOfRangeException(nameof(provider));
        var now = nowUtc.ToUniversalTime();

        if (fetch.Succeeded && fetch.Envelope is { } envelope)
        {
            ApiCreditRemoteProviderSnapshot snapshot;
            try
            {
                snapshot = ApiCreditExportContract.ToProviderSnapshot(envelope, provider);
            }
            catch (InvalidDataException)
            {
                return ReduceFailureCore(
                    current, now, ApiCreditFailureKind.FormatChanged, "remote.invalidPayload", RemoteInvalidPayloadNoticeText);
            }

            switch (snapshot.State)
            {
                case ApiCreditExportProviderState.Ok:
                {
                    DateTimeOffset checkedAtUtc = snapshot.CheckedAtUtc!.Value;
                    ApiCreditReading reading = snapshot.Reading!;
                    var next = current with
                    {
                        Reading = reading,
                        CheckedAtUtc = now,
                        LastSuccessfulCheckUtc = checkedAtUtc,
                        IsPrevious = false,
                        Failure = null,
                        CacheError = ""
                    };
                    var cache = new ApiCreditCache(UsageStore.ApiCreditCacheVersion, checkedAtUtc, reading);
                    return new(next, ApiCreditRemoteCacheAction.Write, cache);
                }
                case ApiCreditExportProviderState.LoginRequired:
                {
                    var next = current with
                    {
                        Reading = null,
                        CheckedAtUtc = now,
                        LastSuccessfulCheckUtc = null,
                        IsPrevious = false,
                        Failure = new(ApiCreditFailureKind.LoginRequired, "remote.loginRequired"),
                        CacheError = ""
                    };
                    return new(
                        next,
                        ApiCreditRemoteCacheAction.Delete,
                        Notice: RemoteLoginRequiredNoticeText(provider),
                        NoticeIsError: true);
                }
                case ApiCreditExportProviderState.None:
                {
                    string notice = RemoteNoneNoticeText(provider);
                    return ReduceNonFailureNotice(current, now, notice);
                }
                case ApiCreditExportProviderState.Off:
                {
                    string notice = RemoteOffNoticeText(provider);
                    return ReduceNonFailureNotice(current, now, notice);
                }
            }
        }

        if (fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.Empty)
            return ReduceNonFailureNotice(current, now, RemoteEmptyNoticeText);

        var (kind, rule, noticeText) = MapFailure(provider, fetch.Failure);
        return ReduceFailureCore(current, now, kind, rule, noticeText);
    }

    internal static ApiCreditRemoteReduction ReduceLocalFailure(
        ApiCreditState current,
        ApiCreditRemoteLocalFailure failure,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(current);
        var now = nowUtc.ToUniversalTime();
        var (rule, notice) = failure switch
        {
            ApiCreditRemoteLocalFailure.InvalidAddress => ("remote.address", RemoteAddressSetupNoticeText),
            ApiCreditRemoteLocalFailure.MissingCredential => ("remote.credential", RemoteMissingCredentialNoticeText),
            ApiCreditRemoteLocalFailure.CredentialStoreReadFailed => ("remote.credential", RemoteCredentialReadFailedNoticeText),
            ApiCreditRemoteLocalFailure.InvalidCredential => ("remote.credential", RemoteCredentialSetupNoticeText),
            _ => throw new ArgumentOutOfRangeException(nameof(failure))
        };
        return ReduceFailureCore(current, now, ApiCreditFailureKind.Unreachable, rule, notice);
    }

    private static ApiCreditRemoteReduction ReduceNonFailureNotice(
        ApiCreditState current,
        DateTimeOffset now,
        string notice)
    {
        var next = current with
        {
            CheckedAtUtc = now,
            IsPrevious = current.Reading is not null,
            Failure = null,
            CacheError = RemoteDetailText(notice)
        };
        return new(next, ApiCreditRemoteCacheAction.None, Notice: notice, NoticeIsError: false);
    }

    private static ApiCreditRemoteReduction ReduceFailureCore(
        ApiCreditState current,
        DateTimeOffset now,
        ApiCreditFailureKind kind,
        string rule,
        string notice)
    {
        var next = current with
        {
            CheckedAtUtc = now,
            IsPrevious = current.Reading is not null,
            Failure = new(kind, rule),
            CacheError = notice
        };
        return new(next, ApiCreditRemoteCacheAction.None, Notice: notice, NoticeIsError: true);
    }

    private static (ApiCreditFailureKind Kind, string Rule, string Notice) MapFailure(
        ApiCreditProvider provider,
        ApiCreditRemoteFetchFailure failure) => failure switch
    {
        ApiCreditRemoteFetchFailure.Unauthorized =>
            (ApiCreditFailureKind.Unreachable, "remote.unauthorized", RemoteUnauthorizedNoticeText(provider)),
        ApiCreditRemoteFetchFailure.InvalidPayload =>
            (ApiCreditFailureKind.FormatChanged, "remote.invalidPayload", RemoteInvalidPayloadNoticeText),
        ApiCreditRemoteFetchFailure.Redirect =>
            (ApiCreditFailureKind.Unreachable, "remote.redirect", RemoteRedirectNoticeText),
        ApiCreditRemoteFetchFailure.Server =>
            (ApiCreditFailureKind.Unreachable, "remote.server", RemoteServerNoticeText(provider)),
        ApiCreditRemoteFetchFailure.Timeout =>
            (ApiCreditFailureKind.Unreachable, "remote.timeout", RemoteTimeoutNoticeText),
        ApiCreditRemoteFetchFailure.Rejected =>
            (ApiCreditFailureKind.Unreachable, "remote.rejected", RemoteRejectedNoticeText),
        ApiCreditRemoteFetchFailure.Address =>
            (ApiCreditFailureKind.Unreachable, "remote.address", RemoteAddressNoticeText),
        ApiCreditRemoteFetchFailure.Credential =>
            (ApiCreditFailureKind.Unreachable, "remote.credential", RemoteCredentialNoticeText),
        _ =>
            (ApiCreditFailureKind.Unreachable, "remote.network", RemoteNetworkNoticeText)
    };
}

