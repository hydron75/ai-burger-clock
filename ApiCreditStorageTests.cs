using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

internal static class ApiCreditStorageTests
{
    private static readonly DateTimeOffset Now = new(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);

    internal static async Task<int> RunAsync(string directory)
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("API credit storage: " + label);
            count++;
        }

        string dbPath = Path.Combine(directory, "api-credit-storage.db");
        var store = new UsageStore(dbPath);
        await store.InitializeAsync();

        // 1. Existing schema version remains 2 and missing cache/daily-count read null
        Check(UsageStore.SchemaVersion == 2, "SchemaVersion remains 2");
        foreach (var provider in ApiCreditProviders.All)
        {
            Check(await store.ReadApiCreditCacheAsync(provider) is null, $"missing {provider} cache returns null");
            Check(await store.ReadApiCreditDailyCountAsync(provider) is null, $"missing {provider} daily count returns null");
        }

        // 2. Round-trip write/read/delete across all 3 providers
        var claudeExpiry = new DateTimeOffset(2035, 5, 20, 0, 0, 0, TimeSpan.Zero);
        var claudeGranted = new DateTimeOffset(2035, 4, 1, 0, 0, 0, TimeSpan.Zero);
        var claudeCache = new ApiCreditCache(
            UsageStore.ApiCreditCacheVersion,
            Now,
            new ApiCreditReading(
                ApiCreditProvider.Claude,
                "Synthetic Org",
                "USD",
                42.15m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", 0m, null, null),
                    new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 42.15m, 100.00m, claudeExpiry, "Synthetic Grant", claudeGranted)
                ],
                claudeExpiry));

        var openAiCache = new ApiCreditCache(
            UsageStore.ApiCreditCacheVersion,
            Now,
            new ApiCreditReading(ApiCreditProvider.OpenAI, null, "USD", 0m, [], null));

        var googleExpiry = new DateTimeOffset(2035, 7, 1, 0, 0, 0, TimeSpan.Zero);
        var googleCache = new ApiCreditCache(
            UsageStore.ApiCreditCacheVersion,
            Now,
            new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                null,
                "KRW",
                130000.75m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 120000.50m, 150000m, googleExpiry, "합성 크레딧 A"),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000.25m, 20000m, googleExpiry.AddDays(90), "합성 크레딧 B")
                ],
                googleExpiry));

        // Installed apps already store these keys, so changing one loses the saved balance or today's count.
        Check(UsageStore.ApiCreditCacheKey(ApiCreditProvider.Claude) == "ApiCreditCache.v1.Claude" &&
              UsageStore.ApiCreditDailyCountKey(ApiCreditProvider.Claude) == "ApiCreditDailyCount.v1.Claude",
            "stored API credit keys stay compatible with installed versions");

        await store.WriteApiCreditCacheAsync(claudeCache);
        await store.WriteApiCreditCacheAsync(openAiCache);
        await store.WriteApiCreditCacheAsync(googleCache);

        var claudeBack = await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude);
        Check(claudeBack is not null && claudeBack.SuccessfulAtUtc == Now &&
              claudeBack.Reading.TotalAvailable == 42.15m && claudeBack.Reading.Buckets.Count == 2 &&
              claudeBack.Reading.Buckets[1].GrantedAtUtc == claudeGranted &&
              claudeBack.Reading.SoonestExpiryUtc == claudeExpiry &&
              claudeBack.Reading.AccountLabel == "Synthetic Org",
            "Claude cache round-trip preserves GrantedAtUtc");

        var openAiBack = await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI);
        Check(openAiBack is not null && openAiBack.Reading.TotalAvailable == 0m &&
              openAiBack.Reading.Buckets.Count == 0 && openAiBack.Reading.SoonestExpiryUtc is null,
            "OpenAI zero-balance cache round-trip");

        var googleBack = await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi);
        Check(googleBack is not null && googleBack.Reading.Currency == "KRW" &&
              googleBack.Reading.TotalAvailable == 130000.75m &&
              googleBack.Reading.SoonestExpiryUtc == googleExpiry,
            "Google KRW decimal cache round-trip");

        // Legacy v1 cache rows written before GrantedAtUtc existed deserialize with GrantedAtUtc == null.
        const string legacyCacheJson = """
            {"version":1,"successfulAtUtc":"2035-04-15T00:00:00+00:00","reading":{"provider":1,"accountLabel":null,"currency":"USD","totalAvailable":12.50,"buckets":[{"kind":0,"currency":"USD","remainingAmount":12.50,"grantedAmount":20.00,"expiresAtUtc":"2035-06-01T00:00:00+00:00","name":null}],"soonestExpiryUtc":"2035-06-01T00:00:00+00:00"}}
            """;
        await WriteRawMetadataAsync(dbPath, UsageStore.ApiCreditCacheKey(ApiCreditProvider.OpenAI), legacyCacheJson);
        var legacyBack = await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI);
        Check(legacyBack is not null && legacyBack.Reading.TotalAvailable == 12.50m &&
              legacyBack.Reading.Buckets.Single().GrantedAtUtc is null &&
              legacyBack.Reading.Buckets.Single().GroupId is null,
            "legacy v1 cache JSON without grantedAtUtc or groupId reads cleanly");

        // Opaque GroupId round-trips cleanly without bucket Name.
        var groupedCache = new ApiCreditCache(
            UsageStore.ApiCreditCacheVersion,
            Now,
            new ApiCreditReading(
                ApiCreditProvider.GoogleAi,
                null,
                "KRW",
                30000m,
                [
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 10000m, 20000m, googleExpiry, null, claudeGranted, GroupId: 2),
                    new ApiCreditBucket(ApiCreditBucketKind.CloudCredit, "KRW", 20000m, 20000m, googleExpiry.AddDays(30), null, claudeGranted.AddDays(30), GroupId: 2)
                ],
                googleExpiry));
        await store.WriteApiCreditCacheAsync(groupedCache);
        var groupedBack = await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi);
        Check(groupedBack is not null &&
              groupedBack.Reading.Buckets.All(b => b.Name is null && b.GroupId == 2),
            "opaque GroupId round-trips through UsageStore without bucket names");

        // 3. Daily count persistence survives cache deletion (logout never resets daily count)
        var daily = new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, "2035-04-15", 7);
        await store.WriteApiCreditDailyCountAsync(ApiCreditProvider.GoogleAi, daily);
        var dailyBack = await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.GoogleAi);
        Check(dailyBack == daily, "daily count round-trip");

        await store.DeleteApiCreditCacheAsync(ApiCreditProvider.GoogleAi);
        Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is null, "Google cache deleted");
        Check(await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.GoogleAi) == daily,
            "deleting cache preserves KST daily lookup count");
        Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is not null, "Claude cache preserved after Google delete");

        // 4. Daily count validation rejects malformed entries
        void ExpectInvalidDaily(ApiCreditDailyCount bad, string label)
        {
            bool threw = false;
            try { UsageStore.ValidateApiCreditDailyCount(bad); }
            catch (InvalidDataException) { threw = true; }
            Check(threw, label);
        }

        ExpectInvalidDaily(new(2, "2035-04-15", 1), "reject wrong daily count version");
        ExpectInvalidDaily(new(1, "2035-04-15", -1), "reject negative daily count");
        ExpectInvalidDaily(new(1, "2035-04-15", 20_000), "reject out-of-range daily count");
        ExpectInvalidDaily(new(1, "2035/04/15", 1), "reject invalid KST date format");
        ExpectInvalidDaily(new(1, "2035-02-30", 1), "reject nonexistent calendar date");

        // 5. Cache validation rejects corrupted or inconsistent cache structures
        void ExpectInvalid(ApiCreditCache bad, ApiCreditProvider expected, string label)
        {
            bool threw = false;
            try { UsageStore.ValidateApiCreditCache(bad, expected); }
            catch (InvalidDataException) { threw = true; }
            Check(threw, label);
        }

        ExpectInvalid(claudeCache with { Version = 2 }, ApiCreditProvider.Claude, "reject wrong version");
        ExpectInvalid(claudeCache, ApiCreditProvider.OpenAI, "reject provider mismatch");
        ExpectInvalid(claudeCache with { Reading = claudeCache.Reading with { TotalAvailable = 99.99m } },
            ApiCreditProvider.Claude, "reject total mismatch");
        ExpectInvalid(claudeCache with { Reading = claudeCache.Reading with { SoonestExpiryUtc = null } },
            ApiCreditProvider.Claude, "reject SoonestExpiryUtc mismatch");
        ExpectInvalid(claudeCache with { Reading = claudeCache.Reading with { Currency = "usd" } },
            ApiCreditProvider.Claude, "reject lowercase currency code");
        ExpectInvalid(claudeCache with
        {
            Reading = claudeCache.Reading with
            {
                Buckets = [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", -1m, null, null)],
                TotalAvailable = -1m,
                SoonestExpiryUtc = null
            }
        }, ApiCreditProvider.Claude, "reject negative balance");
        ExpectInvalid(claudeCache with
        {
            Reading = claudeCache.Reading with
            {
                Buckets = [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 10m, 20m,
                    new DateTimeOffset(2035, 5, 20, 9, 0, 0, TimeSpan.FromHours(9)))],
                TotalAvailable = 10m,
                SoonestExpiryUtc = new DateTimeOffset(2035, 5, 20, 9, 0, 0, TimeSpan.FromHours(9))
            }
        }, ApiCreditProvider.Claude, "reject non-UTC expiry offset");
        ExpectInvalid(claudeCache with
        {
            Reading = claudeCache.Reading with
            {
                Buckets = [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 10m, 20m, claudeExpiry,
                    GrantedAtUtc: new DateTimeOffset(2035, 4, 1, 9, 0, 0, TimeSpan.FromHours(9)))],
                TotalAvailable = 10m,
                SoonestExpiryUtc = claudeExpiry
            }
        }, ApiCreditProvider.Claude, "reject non-UTC grantedAt offset");
        ExpectInvalid(claudeCache with
        {
            Reading = claudeCache.Reading with
            {
                Buckets = [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 10m, 20m, claudeExpiry, GroupId: 0)],
                TotalAvailable = 10m,
                SoonestExpiryUtc = claudeExpiry
            }
        }, ApiCreditProvider.Claude, "reject GroupId 0");
        ExpectInvalid(claudeCache with
        {
            Reading = claudeCache.Reading with
            {
                Buckets = [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 10m, 20m, claudeExpiry, GroupId: 65)],
                TotalAvailable = 10m,
                SoonestExpiryUtc = claudeExpiry
            }
        }, ApiCreditProvider.Claude, "reject GroupId > 64");

        // 6. Corrupt raw JSON and oversized rows in AppMetadata fail reads
        await WriteRawMetadataAsync(dbPath, UsageStore.ApiCreditCacheKey(ApiCreditProvider.OpenAI), "{not-valid-json");
        bool corruptThrew = false;
        try { await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException) { corruptThrew = true; }
        Check(corruptThrew, "corrupt JSON fails cache read");

        string oversized = new string('x', UsageStore.MaximumApiCreditCacheBytes + 64);
        await WriteRawMetadataAsync(dbPath, UsageStore.ApiCreditCacheKey(ApiCreditProvider.OpenAI), oversized);
        bool oversizedThrew = false;
        try { await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI); }
        catch (InvalidDataException) { oversizedThrew = true; }
        Check(oversizedThrew, "oversized (>64 KiB) JSON fails cache read");

        await WriteRawMetadataAsync(dbPath, UsageStore.ApiCreditDailyCountKey(ApiCreditProvider.OpenAI), new string('x', 2048));
        bool oversizedDailyThrew = false;
        try { await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI); }
        catch (InvalidDataException) { oversizedDailyThrew = true; }
        Check(oversizedDailyThrew, "oversized daily count JSON fails read");

        return count;
    }

    private static async Task WriteRawMetadataAsync(string dbPath, string key, string value)
    {
        await using var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        await cmd.ExecuteNonQueryAsync();
    }
}
