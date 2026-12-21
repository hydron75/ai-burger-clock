using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AiBurgerClock;

internal sealed partial class UsageStore
{
    internal const int ApiCreditCacheVersion = 1;
    internal const int ApiCreditDailyCountVersion = 1;
    internal const int MaximumApiCreditCacheBytes = 64 * 1024;
    internal const int MaximumApiCreditDailyCountBytes = 1024;
    private const string ApiCreditCacheKeyPrefix = "ApiCreditCache.v1.";
    private const string ApiCreditDailyCountKeyPrefix = "ApiCreditDailyCount.v1.";

    internal static string ApiCreditCacheKey(ApiCreditProvider provider) =>
        Enum.IsDefined(provider)
            ? ApiCreditCacheKeyPrefix + provider
            : throw new ArgumentOutOfRangeException(nameof(provider));

    internal static string ApiCreditDailyCountKey(ApiCreditProvider provider) =>
        Enum.IsDefined(provider)
            ? ApiCreditDailyCountKeyPrefix + provider
            : throw new ArgumentOutOfRangeException(nameof(provider));

    internal Task WriteApiCreditCacheAsync(ApiCreditCache cache, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            ArgumentNullException.ThrowIfNull(cache);
            ValidateApiCreditCache(cache, cache.Reading.Provider);
            string json = JsonSerializer.Serialize(cache, ApiCreditJsonContext.Default.ApiCreditCache);
            if (Encoding.UTF8.GetByteCount(json) > MaximumApiCreditCacheBytes)
                throw new InvalidDataException("Invalid API credit cache size.");
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$key", ApiCreditCacheKey(cache.Reading.Provider));
            command.Parameters.AddWithValue("$value", json);
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    internal Task<ApiCreditCache?> ReadApiCreditCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default) =>
        ExecuteAsync<ApiCreditCache?>(connection =>
        {
            string key = ApiCreditCacheKey(provider);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", key);
            if (command.ExecuteScalar() is not string json) return null;
            if (Encoding.UTF8.GetByteCount(json) > MaximumApiCreditCacheBytes)
                throw new InvalidDataException("Invalid API credit cache size.");
            var cache = JsonSerializer.Deserialize(json, ApiCreditJsonContext.Default.ApiCreditCache)
                ?? throw new InvalidDataException("Invalid API credit cache.");
            ValidateApiCreditCache(cache, provider);
            return cache;
        }, cancellationToken);

    // Logout removes only the cached reading; the KST daily lookup counter is intentionally preserved.
    internal Task DeleteApiCreditCacheAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            string key = ApiCreditCacheKey(provider);
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", key);
            return command.ExecuteNonQuery();
        }, cancellationToken);

    internal Task WriteApiCreditDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount dailyCount, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            ArgumentNullException.ThrowIfNull(dailyCount);
            string key = ApiCreditDailyCountKey(provider);
            ValidateApiCreditDailyCount(dailyCount);
            string json = JsonSerializer.Serialize(dailyCount, ApiCreditJsonContext.Default.ApiCreditDailyCount);
            if (Encoding.UTF8.GetByteCount(json) > MaximumApiCreditDailyCountBytes)
                throw new InvalidDataException("Invalid API credit daily count size.");
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", json);
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    internal Task<ApiCreditDailyCount?> ReadApiCreditDailyCountAsync(ApiCreditProvider provider, CancellationToken cancellationToken = default) =>
        ExecuteAsync<ApiCreditDailyCount?>(connection =>
        {
            string key = ApiCreditDailyCountKey(provider);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", key);
            if (command.ExecuteScalar() is not string json) return null;
            if (Encoding.UTF8.GetByteCount(json) > MaximumApiCreditDailyCountBytes)
                throw new InvalidDataException("Invalid API credit daily count size.");
            var dailyCount = JsonSerializer.Deserialize(json, ApiCreditJsonContext.Default.ApiCreditDailyCount)
                ?? throw new InvalidDataException("Invalid API credit daily count.");
            ValidateApiCreditDailyCount(dailyCount);
            return dailyCount;
        }, cancellationToken);

    internal static void ValidateApiCreditDailyCount(ApiCreditDailyCount dailyCount)
    {
        if (dailyCount is null ||
            dailyCount.Version != ApiCreditDailyCountVersion ||
            dailyCount.Count is < 0 or > 10_000 ||
            string.IsNullOrEmpty(dailyCount.DateKst) ||
            dailyCount.DateKst.Length != 10 ||
            !DateOnly.TryParseExact(dailyCount.DateKst, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new InvalidDataException("Invalid API credit daily count.");
        }
    }

    internal static void ValidateApiCreditCache(ApiCreditCache cache, ApiCreditProvider expectedProvider)
    {
        if (cache is null ||
            cache.Version != ApiCreditCacheVersion ||
            !Enum.IsDefined(expectedProvider) ||
            cache.SuccessfulAtUtc < DateTimeOffset.UnixEpoch ||
            cache.SuccessfulAtUtc.Year > 9000 ||
            cache.Reading is not { } reading ||
            reading.Provider != expectedProvider ||
            reading.AccountLabel is { Length: > 200 } ||
            !IsValidCurrencyCode(reading.Currency) ||
            reading.TotalAvailable < 0m ||
            reading.Buckets is not { Count: <= 64 })
        {
            throw new InvalidDataException("Invalid API credit cache.");
        }

        decimal sum = 0m;
        DateTimeOffset? expectedSoonest = null;
        foreach (var bucket in reading.Buckets)
        {
            if (bucket is null ||
                !Enum.IsDefined(bucket.Kind) ||
                !string.Equals(bucket.Currency, reading.Currency, StringComparison.Ordinal) ||
                bucket.RemainingAmount < 0m ||
                bucket.GrantedAmount is < 0m ||
                bucket.Name is { Length: > 200 } ||
                bucket.ExpiresAtUtc is { } expiry &&
                    (expiry.Year < 1970 || expiry.Year > 9000 || expiry.Offset != TimeSpan.Zero) ||
                bucket.GrantedAtUtc is { } grantedAt &&
                    (grantedAt.Year < 1970 || grantedAt.Year > 9000 || grantedAt.Offset != TimeSpan.Zero) ||
                bucket.GroupId is { } groupId && (groupId < 1 || groupId > ApiCreditExportContract.MaximumBuckets) ||
                bucket.GoogleCategory is { } googleCategory &&
                    (!Enum.IsDefined(googleCategory) ||
                     reading.Provider != ApiCreditProvider.GoogleAi ||
                     bucket.Kind != ApiCreditBucketKind.CloudCredit))
            {
                throw new InvalidDataException("Invalid API credit cache.");
            }

            sum += bucket.RemainingAmount;
            if (bucket.RemainingAmount > 0m && bucket.ExpiresAtUtc is { } activeExpiry &&
                (expectedSoonest is null || activeExpiry < expectedSoonest.Value))
            {
                expectedSoonest = activeExpiry;
            }
        }

        if (sum != reading.TotalAvailable || reading.SoonestExpiryUtc != expectedSoonest)
            throw new InvalidDataException("Invalid API credit cache.");
    }

    private static bool IsValidCurrencyCode(string? currency) =>
        currency is { Length: 3 } &&
        currency[0] is >= 'A' and <= 'Z' &&
        currency[1] is >= 'A' and <= 'Z' &&
        currency[2] is >= 'A' and <= 'Z';
}
