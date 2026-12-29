using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AiBurgerClock;

internal static class ApiCreditExportTests
{
    private const string SyntheticSourceId = "50000000-0000-4000-8000-000000000010";
    private const string SyntheticAppVersion = "0.0.0-synthetic";
    private const string SyntheticSiteOrigin = "https://quota.example.test";
    private const string SyntheticReadToken = "synth-read-token-0001";

    private static readonly DateTimeOffset GeneratedAtUtc = new(2035, 4, 15, 0, 5, 0, TimeSpan.Zero);

    private sealed class StubHttpHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        internal int RequestCount { get; private set; }
        internal HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            LastRequest = request;
            return respond(request, cancellationToken);
        }
    }

    internal static async Task<int> RunAsync(string rootDirectory)
    {
        int assertions = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("API credit export test failed: " + label);
            assertions++;
        }

        void ExpectThrows<TException>(Action action, string label) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                assertions++;
                return;
            }
            throw new InvalidOperationException($"Expected {typeof(TException).Name}: {label}");
        }

        // 1. Shared synthetic fixture cases (sender + receiver + Sites wire contract).
        string dbPath = Path.Combine(rootDirectory, "api-credit-export-" + Guid.NewGuid().ToString("N") + ".db");
        var store = new UsageStore(dbPath);
        await store.InitializeAsync();

        // 1a. Backward-compatible v1 synthetic fixture cases (receiver + Sites during v1->v2 rollout).
        using var streamV1 = typeof(ApiCreditExportTests).Assembly.GetManifestResourceStream("ApiCreditsExportV1Cases.json")
            ?? throw new InvalidOperationException("Missing embedded ApiCreditsExportV1Cases.json fixture.");
        using var fixtureDocV1 = JsonDocument.Parse(streamV1);
        var fixtureCasesV1 = fixtureDocV1.RootElement.GetProperty("cases").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Check(fixtureCasesV1.Count >= 10, "shared v1 fixture has expected case coverage");

        foreach (var (id, item) in fixtureCasesV1)
        {
            byte[] rawBytes = Encoding.UTF8.GetBytes(item.GetProperty("body").GetRawText());
            bool expectValid = item.GetProperty("expectValid").GetBoolean();
            if (id == "reject-wrong-schema-version")
            {
                // Frozen v1 fixture used schemaVersion=2 (all off) as an unsupported version; dual v1/v2 parser accepts it as v2.
                var v2Envelope = ApiCreditExportContract.ParseEnvelope(rawBytes);
                Check(v2Envelope.SchemaVersion == 2 && v2Envelope.Providers.All(p => p.State == "off"),
                    "frozen v1 schemaVersion=2 all-off fixture parses as valid v2");
                continue;
            }
            if (expectValid)
            {
                var envelope = ApiCreditExportContract.ParseEnvelope(rawBytes);
                Check(envelope.SchemaVersion == 1 && envelope.Providers.Length == 3, "valid v1 fixture parses: " + id);
                foreach (var provider in ApiCreditExportContract.ProviderOrder)
                {
                    var snapshot = ApiCreditExportContract.ToProviderSnapshot(envelope, provider);
                    Check(snapshot.Provider == provider, "v1 snapshot provider matches: " + id + ":" + provider);
                    if (snapshot.State == ApiCreditExportProviderState.Ok)
                    {
                        Check(snapshot.Reading is not null && snapshot.CheckedAtUtc is not null, "v1 ok snapshot has reading: " + id + ":" + provider);
                        Check(snapshot.Reading!.AccountLabel is null, "v1 ok snapshot strips AccountLabel: " + id + ":" + provider);
                        Check(snapshot.Reading.Buckets.All(b => b.Name is null && b.GrantedAtUtc is null), "v1 ok snapshot strips Name and leaves GrantedAtUtc null: " + id + ":" + provider);
                    }
                    else
                    {
                        Check(snapshot.Reading is null && snapshot.CheckedAtUtc is null, "v1 non-ok snapshot has no reading: " + id + ":" + provider);
                    }
                }
            }
            else
            {
                ExpectThrows<InvalidDataException>(
                    () => _ = ApiCreditExportContract.ParseEnvelope(rawBytes),
                    "invalid v1 fixture rejected: " + id);
            }
        }

        // 1b. Canonical v2 synthetic fixture cases (sender + receiver + Sites with grantedAtUtc and opaque groupId).
        using var streamV2 = typeof(ApiCreditExportTests).Assembly.GetManifestResourceStream("ApiCreditsExportV2Cases.json")
            ?? throw new InvalidOperationException("Missing embedded ApiCreditsExportV2Cases.json fixture.");
        using var fixtureDocV2 = JsonDocument.Parse(streamV2);
        var fixtureCasesV2 = fixtureDocV2.RootElement.GetProperty("cases").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Check(fixtureCasesV2.Count >= 12, "shared v2 fixture has expected case coverage");

        foreach (var (id, item) in fixtureCasesV2)
        {
            byte[] rawBytes = Encoding.UTF8.GetBytes(item.GetProperty("body").GetRawText());
            bool expectValid = item.GetProperty("expectValid").GetBoolean();
            // Frozen v2 negative case has no buckets, so it is now a valid v3 envelope.
            if (id == "invalid-schema-version-3")
            {
                var allOff = ApiCreditExportContract.ParseEnvelope(rawBytes);
                Check(allOff.SchemaVersion == 3 && allOff.Providers.All(p => p.State == "off"),
                    "frozen all-off v3 fixture needs no bucket fields");
                continue;
            }
            if (expectValid)
            {
                var envelope = ApiCreditExportContract.ParseEnvelope(rawBytes);
                Check(envelope.SchemaVersion == 2 && envelope.Providers.Length == 3, "valid v2 fixture parses: " + id);
                foreach (var provider in ApiCreditExportContract.ProviderOrder)
                {
                    var snapshot = ApiCreditExportContract.ToProviderSnapshot(envelope, provider);
                    Check(snapshot.Provider == provider, "v2 snapshot provider matches: " + id + ":" + provider);
                    if (snapshot.State == ApiCreditExportProviderState.Ok)
                    {
                        Check(snapshot.Reading is not null && snapshot.CheckedAtUtc is not null, "v2 ok snapshot has reading: " + id + ":" + provider);
                        Check(snapshot.Reading!.AccountLabel is null, "v2 ok snapshot strips AccountLabel: " + id + ":" + provider);
                        Check(snapshot.Reading.Buckets.All(b => b.Name is null), "v2 ok snapshot strips bucket Name: " + id + ":" + provider);
                        await store.WriteApiCreditCacheAsync(
                            new ApiCreditCache(UsageStore.ApiCreditCacheVersion, snapshot.CheckedAtUtc!.Value, snapshot.Reading));
                        var cached = await store.ReadApiCreditCacheAsync(provider);
                        Check(cached is not null && cached.SuccessfulAtUtc == snapshot.CheckedAtUtc.Value &&
                              cached.Reading.TotalAvailable == snapshot.Reading.TotalAvailable &&
                              cached.Reading.Buckets.Select(b => b.GrantedAtUtc)
                                  .SequenceEqual(snapshot.Reading.Buckets.Select(b => b.GrantedAtUtc)) &&
                              cached.Reading.Buckets.Select(b => b.GroupId)
                                  .SequenceEqual(snapshot.Reading.Buckets.Select(b => b.GroupId)),
                            "remote v2 ok reading round-trips through UsageStore with GrantedAtUtc and GroupId: " + id + ":" + provider);
                    }
                    else
                    {
                        Check(snapshot.Reading is null && snapshot.CheckedAtUtc is null, "v2 non-ok snapshot has no reading: " + id + ":" + provider);
                    }
                }
            }
            else
            {
                ExpectThrows<InvalidDataException>(
                    () => _ = ApiCreditExportContract.ParseEnvelope(rawBytes),
                    "invalid v2 fixture rejected: " + id);
            }
        }

        using var streamV3 = typeof(ApiCreditExportTests).Assembly.GetManifestResourceStream("ApiCreditsExportV3Cases.json")
            ?? throw new InvalidOperationException("Missing embedded ApiCreditsExportV3Cases.json fixture.");
        using var fixtureDocV3 = JsonDocument.Parse(streamV3);
        var fixtureCasesV3 = fixtureDocV3.RootElement.GetProperty("cases").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        foreach (var (id, item) in fixtureCasesV3)
        {
            byte[] raw = Encoding.UTF8.GetBytes(item.GetProperty("body").GetRawText());
            if (item.GetProperty("expectValid").GetBoolean())
                Check(ApiCreditExportContract.ParseEnvelope(raw).SchemaVersion == 3, "valid v3 fixture: " + id);
            else
                ExpectThrows<InvalidDataException>(() => ApiCreditExportContract.ParseEnvelope(raw), "invalid v3 fixture: " + id);
        }

        // Reference projection for the site's service GET. Do not re-serialize optional v3 fields as null in v2.
        foreach (string id in new[] { "normal-three", "mixed-states-and-zero-balance", "all-none" })
        {
            var projection = JsonNode.Parse(fixtureCasesV3[id].GetProperty("body").GetRawText())!.AsObject();
            projection["schemaVersion"] = 2;
            foreach (var provider in projection["providers"]!.AsArray())
                foreach (var bucket in provider!["buckets"]!.AsArray())
                    bucket!.AsObject().Remove("googleCreditCategory");
            using var projected = JsonDocument.Parse(projection.ToJsonString());
            Check(JsonElement.DeepEquals(projected.RootElement, fixtureCasesV2[id].GetProperty("body")),
                "service GET projection matches the frozen v2 snapshot: " + id);
        }

        // 2. Sender serialization matches canonical v3 normal-three fixture, assigns groupId by name, and strips private fields.
        var normalStates = BuildSyntheticNormalStates();
        byte[] serializedNormal = ApiCreditExportContract.Serialize(
            normalStates, SyntheticSourceId, 1, GeneratedAtUtc, SyntheticAppVersion);
        using (var actualDoc = JsonDocument.Parse(serializedNormal))
        {
            Check(JsonElement.DeepEquals(actualDoc.RootElement, fixtureCasesV3["normal-three"].GetProperty("body")),
                "sender JSON matches v3 normal-three shared fixture exactly");
        }
        var classified = normalStates.Single(s => s.Provider == ApiCreditProvider.GoogleAi);
        var original = classified.Reading!;
        var classifiedBuckets = original.Buckets.ToArray();
        classifiedBuckets[0] = classifiedBuckets[0] with { Name = "  wELCome CrEdit  " };
        classifiedBuckets[1] = classifiedBuckets[1] with { Name = "first credit_type_monthly grant" };
        classifiedBuckets[2] = classifiedBuckets[2] with { Name = "CREDIT_TYPE_MONTHLY second" };
        var tagged = classified with { Reading = original with { Buckets = classifiedBuckets } };
        byte[] WriteGoogle(ApiCreditState google) => ApiCreditExportContract.Serialize(
            normalStates.Select(s => s.Provider == google.Provider ? google : s).ToArray(),
            SyntheticSourceId, 1, GeneratedAtUtc, SyntheticAppVersion);
        Check(WriteGoogle(classified with
        {
            CacheError = ApiCreditRemotePolicy.CacheReadErrorText + "\n" + ApiCreditMonitor.DailyCountCorruptErrorText,
            DailyCountUsed = ApiCreditMonitor.DailyRefreshLimit
        }).SequenceEqual(serializedNormal), "combined local errors and the cap do not change the v3 payload");
        using (var taggedDoc = JsonDocument.Parse(WriteGoogle(tagged)))
        {
            Check(JsonElement.DeepEquals(taggedDoc.RootElement, fixtureCasesV3["monthly-across-expiries-and-vertex"].GetProperty("body")),
                "only category and opaque group leave the device, full wire total and expiry stay intact");
        }
        var local = ApiCreditPanelModel.Section([tagged], GeneratedAtUtc)!.Rows.Single();
        Check(local.Bars.Count == 2 && local.Bars[0].LabelText == "Vertex 체험" &&
              local.Bars[1].LabelText == "월 지급분" && local.Bars[1].BucketCount == 2 &&
              local.Bars[1].ElapsedPercent is null && local.ValueText.StartsWith("₩30,000.25", StringComparison.Ordinal),
            "desktop reference for monthly merge across dates and separate trial");
        var unnamed = classified with { Reading = original with
        {
            Buckets = original.Buckets.Select(b => b with { Name = "  " }).ToArray()
        } };
        using (var unnamedDoc = JsonDocument.Parse(WriteGoogle(unnamed)))
        {
            Check(JsonElement.DeepEquals(unnamedDoc.RootElement, fixtureCasesV3["unnamed-fallback"].GetProperty("body")),
                "blank names do not manufacture other categories or group IDs");
        }
        var mixedGoogle = original.Buckets.ToArray();
        mixedGoogle[0] = classifiedBuckets[0];
        mixedGoogle[1] = mixedGoogle[1] with { Name = "Welcome credit extra" };
        mixedGoogle[2] = mixedGoogle[2] with { Name = null };
        var mixedGoogleState = classified with { Reading = original with { Buckets = mixedGoogle } };
        using (var mixedDoc = JsonDocument.Parse(WriteGoogle(mixedGoogleState)))
        {
            Check(JsonElement.DeepEquals(mixedDoc.RootElement, fixtureCasesV3["vertex-other-unnamed"].GetProperty("body")),
                "trial needs an exact match and other or unnamed credits stay outside monthly grouping");
        }

        var nonCloud = original.Buckets[0] with { Kind = ApiCreditBucketKind.Purchased, Name = "Welcome credit" };
        var unrelated = classified with { Reading = original with
        {
            Buckets = [nonCloud, original.Buckets[1], original.Buckets[2]]
        } };
        Check(ApiCreditExportContract.ParseEnvelope(WriteGoogle(unrelated)).Providers[2].Buckets[0].GoogleCreditCategory is null,
            "Google non-cloud buckets cannot acquire a trial category");
        // Expected display values are fixture metadata, never fields of the exported snapshot.
        void CheckGoogleRow(string id, ApiCreditState state)
        {
            var expected = fixtureCasesV3[id].GetProperty("expectedGoogleRow");
            var amount = ApiCreditPanelModel.FormatMoney("KRW", expected.GetProperty("totalAvailable").GetDecimal());
            var expiry = expected.GetProperty("soonestExpiryUtc");
            var suffix = expiry.ValueKind == JsonValueKind.Null
                ? "" : " · " + ApiCreditPanelModel.FormatShortExpiry(expiry.GetDateTimeOffset());
            var row = ApiCreditPanelModel.Section([state], GeneratedAtUtc)!.Rows.Single();
            Check(row.ValueText == $"{amount}{suffix} · {row.CheckedText}", "Google display amount and expiry: " + id);

            var remoteEnvelope = ApiCreditExportContract.ParseEnvelope(WriteGoogle(state));
            var remoteSnap = ApiCreditExportContract.ToProviderSnapshot(remoteEnvelope, ApiCreditProvider.GoogleAi);
            Check(remoteSnap.Reading is not null && remoteSnap.Reading.Buckets.All(b => b.Name is null),
                "remote v3 Google snapshot strips Name while preserving category: " + id);
            var remoteState = new ApiCreditState(
                ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active,
                Reading: remoteSnap.Reading, CheckedAtUtc: GeneratedAtUtc, LastSuccessfulCheckUtc: remoteSnap.CheckedAtUtc);
            var remoteRow = ApiCreditPanelModel.Section([remoteState], GeneratedAtUtc)!.Rows.Single();
            Check(remoteRow.ValueText == $"{amount}{suffix} · {remoteRow.CheckedText}" && remoteRow.Tone == row.Tone,
                "remote v3 Google snapshot matches desktop display amount, expiry, and tone: " + id);
        }
        CheckGoogleRow("unnamed-fallback", unnamed);
        CheckGoogleRow("monthly-across-expiries-and-vertex", tagged);
        CheckGoogleRow("vertex-other-unnamed", mixedGoogleState);
        var unnamedFirst = classified with { Reading = original with
        {
            Buckets = [mixedGoogle[0], mixedGoogle[1] with { Name = null }, mixedGoogle[2] with { Name = mixedGoogle[1].Name }]
        } };
        using (var unnamedFirstDoc = JsonDocument.Parse(WriteGoogle(unnamedFirst)))
        {
            Check(JsonElement.DeepEquals(unnamedFirstDoc.RootElement, fixtureCasesV3["vertex-unnamed-other"].GetProperty("body")),
                "earliest non-trial credit may be unnamed");
        }
        CheckGoogleRow("vertex-unnamed-other", unnamedFirst);
        var trialOnly = classified with { Reading = original with
        {
            Buckets = original.Buckets.Select(b => b with { Name = "Welcome credit" }).ToArray()
        } };
        CheckGoogleRow("only-vertex", trialOnly);
        var mixedRow = ApiCreditPanelModel.Section([mixedGoogleState], GeneratedAtUtc)!.Rows.Single();
        Check(mixedRow.Bars.Count == 3, "never fold other or unnamed into monthly");

        // Remote v3 Google snapshot preserves GoogleCategory for bar grouping, trial separation, and SQLite cache round-trip.
        var remoteTaggedEnvelope = ApiCreditExportContract.ParseEnvelope(WriteGoogle(tagged));
        var remoteTaggedSnap = ApiCreditExportContract.ToProviderSnapshot(remoteTaggedEnvelope, ApiCreditProvider.GoogleAi);
        Check(remoteTaggedSnap.Reading!.Buckets.Select(b => b.GoogleCategory)
                  .SequenceEqual([ApiCreditGoogleCategory.VertexTrial, ApiCreditGoogleCategory.Monthly, ApiCreditGoogleCategory.Monthly]),
            "remote v3 Google snapshot preserves GoogleCategory values");
        var remoteTaggedState = new ApiCreditState(
            ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active,
            Reading: remoteTaggedSnap.Reading, CheckedAtUtc: GeneratedAtUtc, LastSuccessfulCheckUtc: remoteTaggedSnap.CheckedAtUtc);
        var remoteTaggedRow = ApiCreditPanelModel.Section([remoteTaggedState], GeneratedAtUtc)!.Rows.Single();
        Check(remoteTaggedRow.Bars.Count == 2 &&
              remoteTaggedRow.Bars[0].LabelText == "Vertex 체험" &&
              remoteTaggedRow.Bars[1].LabelText == "월 지급분" &&
              remoteTaggedRow.Bars[1].BucketCount == 2 &&
              remoteTaggedRow.Bars[1].ElapsedPercent is null &&
              remoteTaggedRow.Tone == PanelTone.Good &&
              remoteTaggedRow.Detail.Contains("Vertex 체험 크레딧 잔액:", StringComparison.Ordinal),
            "remote v3 Google snapshot merges monthly bars and labels Vertex trial identically to desktop");

        await store.WriteApiCreditCacheAsync(
            new ApiCreditCache(UsageStore.ApiCreditCacheVersion, remoteTaggedSnap.CheckedAtUtc!.Value, remoteTaggedSnap.Reading));
        var cachedTagged = await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi);
        Check(cachedTagged is not null &&
              cachedTagged.Reading.Buckets.Select(b => b.GoogleCategory)
                  .SequenceEqual([ApiCreditGoogleCategory.VertexTrial, ApiCreditGoogleCategory.Monthly, ApiCreditGoogleCategory.Monthly]),
            "remote v3 GoogleCategory round-trips through UsageStore SQLite cache");

        ExpectThrows<InvalidDataException>(
            () => UsageStore.ValidateApiCreditCache(
                new ApiCreditCache(UsageStore.ApiCreditCacheVersion, GeneratedAtUtc,
                    new ApiCreditReading(ApiCreditProvider.OpenAI, null, "USD", 10m,
                        [new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 10m, 10m, null, GoogleCategory: ApiCreditGoogleCategory.Monthly)],
                        null)),
                ApiCreditProvider.OpenAI),
            "cache validator rejects GoogleCategory on non-Google provider");
        ExpectThrows<InvalidDataException>(
            () => UsageStore.ValidateApiCreditCache(
                new ApiCreditCache(UsageStore.ApiCreditCacheVersion, GeneratedAtUtc,
                    new ApiCreditReading(ApiCreditProvider.GoogleAi, null, "KRW", 10m,
                        [new ApiCreditBucket(ApiCreditBucketKind.Purchased, "KRW", 10m, 10m, null, GoogleCategory: ApiCreditGoogleCategory.VertexTrial)],
                        null)),
                ApiCreditProvider.GoogleAi),
            "cache validator rejects GoogleCategory on non-CloudCredit bucket");

        // Remote receiver reproduces grouped recurring bars from opaque groupId without exposing bucket names.
        var remoteNormalEnvelope = ApiCreditExportContract.ParseEnvelope(serializedNormal);
        var remoteGoogle = ApiCreditExportContract.ToProviderSnapshot(remoteNormalEnvelope, ApiCreditProvider.GoogleAi);
        Check(remoteGoogle.Reading is not null &&
              remoteGoogle.Reading.Buckets.Select(b => b.GroupId).SequenceEqual([1, 2, 2]) &&
              remoteGoogle.Reading.Buckets.All(b => b.Name is null),
            "remote Google snapshot preserves opaque GroupId [1, 2, 2] while stripping Name");
        var remoteGoogleState = new ApiCreditState(
            ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active,
            Reading: remoteGoogle.Reading, CheckedAtUtc: GeneratedAtUtc, LastSuccessfulCheckUtc: remoteGoogle.CheckedAtUtc);
        var remoteGoogleRow = ApiCreditPanelModel.Section([remoteGoogleState], GeneratedAtUtc)!.Rows.Single();
        Check(remoteGoogleRow.ValueText.StartsWith("₩150,000.75 · 만료 7/1", StringComparison.Ordinal) &&
              !remoteGoogleRow.ValueText.StartsWith("₩0", StringComparison.Ordinal) &&
              remoteGoogleRow.Tone == PanelTone.Good,
            "remote Google snapshot without bucket names keeps non-zero total row value, soonest expiry, and non-Danger tone");
        Check(remoteGoogleRow.Bars.Count == 3 &&
              remoteGoogleRow.Bars.All(b => b.BucketCount == 1 && !b.ValueText.Contains("(2건)", StringComparison.Ordinal) && b.ElapsedPercent is not null),
            "remote panel model keeps different-expiry buckets separate even when sharing opaque GroupId");

        // Same-expiry remote buckets sharing opaque GroupId still merge into a single (2건) bar with pacing.
        var sameExpiryGoogleBuckets = remoteGoogle.Reading!.Buckets
            .Select(b => b.GroupId == 2 ? b with { ExpiresAtUtc = new DateTimeOffset(2036, 3, 5, 0, 0, 0, TimeSpan.Zero) } : b)
            .ToArray();
        var sameExpiryRemoteState = remoteGoogleState with
        {
            Reading = remoteGoogle.Reading! with { Buckets = sameExpiryGoogleBuckets }
        };
        var sameExpiryRemoteRow = ApiCreditPanelModel.Section([sameExpiryRemoteState], GeneratedAtUtc)!.Rows.Single();
        Check(sameExpiryRemoteRow.Bars.Count == 2 &&
              sameExpiryRemoteRow.Bars[0].BucketCount == 1 &&
              sameExpiryRemoteRow.Bars[1].BucketCount == 2 &&
              sameExpiryRemoteRow.Bars[1].ValueText.Contains("(2건)", StringComparison.Ordinal) &&
              sameExpiryRemoteRow.Bars[1].ElapsedPercent is not null,
            "remote panel model merges same-expiry buckets sharing opaque GroupId with (2건) and pacing");
        string serializedText = Encoding.UTF8.GetString(serializedNormal);
        Check(!serializedText.Contains("Synthetic Org Secret", StringComparison.Ordinal), "AccountLabel stripped from wire");
        Check(!serializedText.Contains("Synthetic Bucket Label", StringComparison.Ordinal), "bucket Name stripped from wire");
        Check(!serializedText.Contains("Synthetic Monthly Credit", StringComparison.Ordinal), "recurring bucket Name stripped from wire");
        Check(!serializedText.Contains("\"name\"", StringComparison.Ordinal), "no name property on wire");
        Check(!serializedText.Contains("\"accountLabel\"", StringComparison.Ordinal), "no accountLabel property on wire");

        // 3. Sender state transitions: LoginRequired never leaks prior balance; transient failure keeps last reading; KST offsets normalize to UTC.
        var kstCheck = new DateTimeOffset(2035, 4, 15, 9, 50, 0, TimeSpan.FromHours(9));
        var mixedStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Off,
                Reading: new(ApiCreditProvider.GoogleAi, "Hidden", "KRW", 5000m,
                    [new(ApiCreditBucketKind.CloudCredit, "KRW", 5000m, 5000m, null, "Hidden")], null),
                LastSuccessfulCheckUtc: kstCheck),
            new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                Reading: new(ApiCreditProvider.OpenAI, "Hidden", "USD", 0m,
                    [new(ApiCreditBucketKind.Purchased, "USD", 0m, null, null)], null),
                LastSuccessfulCheckUtc: kstCheck,
                IsPrevious: true,
                Failure: new(ApiCreditFailureKind.Unreachable, "net.timeout")),
            new(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active,
                Reading: new(ApiCreditProvider.Claude, "Hidden", "USD", 99m,
                    [new(ApiCreditBucketKind.Promotional, "USD", 99m, 100m, null, "Hidden")], null),
                LastSuccessfulCheckUtc: kstCheck,
                Failure: new(ApiCreditFailureKind.LoginRequired, "auth.redirect"))
        };
        byte[] serializedMixed = ApiCreditExportContract.Serialize(
            mixedStates, SyntheticSourceId, 2, new DateTimeOffset(2035, 4, 15, 10, 0, 0, TimeSpan.FromHours(9)), SyntheticAppVersion);
        using (var actualMixed = JsonDocument.Parse(serializedMixed))
        {
            Check(JsonElement.DeepEquals(actualMixed.RootElement, fixtureCasesV3["mixed-states-and-zero-balance"].GetProperty("body")),
                "sender handles LoginRequired strip, transient failure keep, Off strip, provider reorder, and UTC conversion");
        }

        // A failure long after the last success must not make the kept balance look newly checked.
        var failedAt = new DateTimeOffset(2035, 4, 16, 1, 50, 0, TimeSpan.Zero);
        var staleStates = mixedStates.Select(state => state.Provider == ApiCreditProvider.OpenAI
            ? state with { CheckedAtUtc = failedAt } : state).ToArray();
        var stale = ApiCreditExportContract.ParseEnvelope(ApiCreditExportContract.Serialize(
            staleStates, SyntheticSourceId, 4, failedAt, SyntheticAppVersion)).Providers.Single(p => p.Provider == "OpenAI");
        Check(stale.State == "ok" && stale.CheckedAtUtc == kstCheck && failedAt - stale.CheckedAtUtc == TimeSpan.FromHours(25),
            "checkedAtUtc stays at the last success when a later read fails");

        // Active with no successful check yet serializes as "none".
        var noneStates = new ApiCreditState[]
        {
            new(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active),
            new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active),
            new(ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active)
        };
        byte[] serializedNone = ApiCreditExportContract.Serialize(
            noneStates, SyntheticSourceId, 3, new DateTimeOffset(2035, 4, 15, 1, 10, 0, TimeSpan.Zero), SyntheticAppVersion);
        using (var actualNone = JsonDocument.Parse(serializedNone))
        {
            Check(JsonElement.DeepEquals(actualNone.RootElement, fixtureCasesV3["all-none"].GetProperty("body")),
                "active without reading serializes as none");
        }

        // 4. Sender and parser edge-case rejections.
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.Serialize(noneStates[..2], SyntheticSourceId, 1, GeneratedAtUtc, SyntheticAppVersion),
            "missing provider rejected");
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.Serialize(noneStates, "50000000-0000-4000-8000-0000000000AB", 1, GeneratedAtUtc, SyntheticAppVersion),
            "uppercase GUID rejected");
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.Serialize(noneStates, SyntheticSourceId, 0, GeneratedAtUtc, SyntheticAppVersion),
            "seq 0 rejected");
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.Serialize(noneStates, SyntheticSourceId, ApiCreditExportContract.MaximumSequence + 1, GeneratedAtUtc, SyntheticAppVersion),
            "seq above JS safe max rejected");
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.Serialize(noneStates, SyntheticSourceId, 1, GeneratedAtUtc, "bad\nversion"),
            "control char in appVersion rejected");

        string zSuffixJson = Encoding.UTF8.GetString(serializedNone).Replace("+00:00", "Z", StringComparison.Ordinal);
        var zParsed = ApiCreditExportContract.ParseEnvelope(Encoding.UTF8.GetBytes(zSuffixJson));
        Check(zParsed.GeneratedAtUtc == new DateTimeOffset(2035, 4, 15, 1, 10, 0, TimeSpan.Zero), "Z UTC suffix accepted");

        string naiveTimestampJson = Encoding.UTF8.GetString(serializedNone).Replace("+00:00", "", StringComparison.Ordinal);
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.ParseEnvelope(Encoding.UTF8.GetBytes(naiveTimestampJson)),
            "naive timestamp without offset rejected");

        string duplicateKeyJson = Encoding.UTF8.GetString(serializedNone).Replace("\"seq\":3,", "\"seq\":3,\"seq\":4,", StringComparison.Ordinal);
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.ParseEnvelope(Encoding.UTF8.GetBytes(duplicateKeyJson)),
            "duplicate JSON key rejected");

        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.ParseEnvelope(ReadOnlySpan<byte>.Empty),
            "empty payload rejected");
        ExpectThrows<InvalidDataException>(
            () => _ = ApiCreditExportContract.ParseEnvelope(new byte[ApiCreditExportContract.MaximumBytes + 1]),
            "oversized payload rejected");

        // 5. Endpoint and service token validation.
        Uri endpoint = ApiCreditExportContract.Endpoint(SyntheticSiteOrigin);
        Check(endpoint.AbsoluteUri == SyntheticSiteOrigin + "/api/api-credits", "Endpoint appends /api/api-credits");
        Check(ApiCreditExportContract.NormalizeSiteOrigin("  https://quota.example.test  ") == SyntheticSiteOrigin, "NormalizeSiteOrigin trims");
        Check(ApiCreditExportContract.NormalizeSiteOrigin(SyntheticSiteOrigin + ":8443/") == SyntheticSiteOrigin + ":8443" &&
              ApiCreditExportContract.NormalizeSiteOrigin(SyntheticSiteOrigin + ":443") == SyntheticSiteOrigin,
            "NormalizeSiteOrigin keeps a non-default port and drops the default one");
        Check(ApiCreditExportContract.IsValidEndpoint(endpoint), "IsValidEndpoint accepts canonical endpoint");
        Check(!ApiCreditExportContract.IsValidEndpoint(new Uri("https://quota.example.test/api/quota")), "IsValidEndpoint rejects wrong path");
        ExpectThrows<ArgumentException>(() => _ = ApiCreditExportContract.Endpoint("http://quota.example.test"), "HTTP origin rejected");
        ExpectThrows<ArgumentException>(() => _ = ApiCreditExportContract.Endpoint("https://quota.example.test/path"), "path in origin rejected");
        ExpectThrows<ArgumentException>(() => _ = ApiCreditExportContract.Endpoint("https://quota.example.test?a=1"), "query in origin rejected");
        ExpectThrows<ArgumentException>(() => _ = ApiCreditExportContract.Endpoint("https://user:pass@quota.example.test"), "userinfo in origin rejected");

        ApiCreditExportContract.ValidateServiceToken(SyntheticReadToken);
        assertions++;
        ExpectThrows<ArgumentException>(() => ApiCreditExportContract.ValidateServiceToken(""), "empty token rejected");
        ExpectThrows<ArgumentException>(() => ApiCreditExportContract.ValidateServiceToken("bad token"), "space in token rejected");
        ExpectThrows<ArgumentException>(() => ApiCreditExportContract.ValidateServiceToken("bad\ntoken"), "newline in token rejected");
        ExpectThrows<ArgumentException>(() => ApiCreditExportContract.ValidateServiceToken(new string('a', ApiCreditExportContract.MaximumTokenBytes + 1)), "oversized token rejected");

        // 6. Portable ApiCreditRemoteClient HTTP contract tests.
        {
            var handler = new StubHttpHandler((req, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(serializedNormal)
                };
                response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(response);
            });
            using var client = new ApiCreditRemoteClient(handler);
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.None && fetch.Envelope is not null, "200 OK fetch succeeds");
            Check(handler.RequestCount == 1 && handler.LastRequest?.Method == HttpMethod.Get, "remote client sends GET");
            Check(handler.LastRequest?.Headers.TryGetValues(ApiCreditExportContract.AuthorizationHeader, out var authValues) == true &&
                  authValues.Single() == "Bearer " + SyntheticReadToken, "remote client sends bearer token header");
            var openAi = ApiCreditExportContract.ToProviderSnapshot(fetch.Envelope!, ApiCreditProvider.OpenAI);
            Check(openAi.State == ApiCreditExportProviderState.Ok &&
                  openAi.CheckedAtUtc == new DateTimeOffset(2035, 4, 15, 0, 2, 0, TimeSpan.Zero) &&
                  openAi.Reading!.TotalAvailable == 101.25m,
                "remote OpenAI snapshot preserves Windows CheckedAtUtc and total");
        }

        // 204 and 404 map to valid Empty state.
        foreach (var emptyCode in new[] { HttpStatusCode.NoContent, HttpStatusCode.NotFound })
        {
            var handler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(emptyCode)));
            using var client = new ApiCreditRemoteClient(handler);
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.Empty && fetch.Envelope is null,
                $"HTTP {(int)emptyCode} maps to Empty");
        }

        // 401/403 -> Unauthorized, 302 -> Redirect, 503 -> Server, 400 -> Rejected.
        foreach (var (code, expected) in new[]
        {
            (HttpStatusCode.Unauthorized, ApiCreditRemoteFetchFailure.Unauthorized),
            (HttpStatusCode.Forbidden, ApiCreditRemoteFetchFailure.Unauthorized),
            (HttpStatusCode.Redirect, ApiCreditRemoteFetchFailure.Redirect),
            (HttpStatusCode.ServiceUnavailable, ApiCreditRemoteFetchFailure.Server),
            (HttpStatusCode.BadRequest, ApiCreditRemoteFetchFailure.Rejected)
        })
        {
            var handler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(code)));
            using var client = new ApiCreditRemoteClient(handler);
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(!fetch.Succeeded && fetch.Failure == expected && fetch.Envelope is null,
                $"HTTP {(int)code} maps to {expected}");
        }

        // 200 with invalid JSON -> InvalidPayload.
        {
            var handler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"broken\":true}", Encoding.UTF8, "application/json")
            }));
            using var client = new ApiCreditRemoteClient(handler);
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(!fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.InvalidPayload, "invalid JSON body rejected");
        }

        // 200 with oversized streamed body (unknown Content-Length) -> InvalidPayload.
        {
            var handler = new StubHttpHandler((_, _) =>
            {
                var huge = new MemoryStream(new byte[ApiCreditExportContract.MaximumBytes + 128]);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(huge) });
            });
            using var client = new ApiCreditRemoteClient(handler);
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(!fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.InvalidPayload, "oversized streamed body rejected");
        }

        // Timeout and network failure.
        {
            var slowHandler = new StubHttpHandler(async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            using var client = new ApiCreditRemoteClient(slowHandler, requestTimeout: TimeSpan.FromMilliseconds(30));
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(!fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.Timeout, "timeout maps to Timeout");
        }
        {
            var failHandler = new StubHttpHandler((_, _) => throw new HttpRequestException("synthetic network fault"));
            using var client = new ApiCreditRemoteClient(failHandler);
            var fetch = await client.FetchAsync(endpoint, SyntheticReadToken);
            Check(!fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.Network, "network error maps to Network");
        }

        // Invalid endpoint or token short-circuits before sending any HTTP request.
        {
            var guardHandler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
            using var client = new ApiCreditRemoteClient(guardHandler);
            var badAddr = await client.FetchAsync(new Uri("http://quota.example.test/api/api-credits"), SyntheticReadToken);
            var badToken = await client.FetchAsync(endpoint, "bad token");
            Check(!badAddr.Succeeded && badAddr.Failure == ApiCreditRemoteFetchFailure.Address, "bad endpoint short-circuits");
            Check(!badToken.Succeeded && badToken.Failure == ApiCreditRemoteFetchFailure.Credential, "bad token short-circuits");
            Check(guardHandler.RequestCount == 0, "invalid endpoint/token sends 0 HTTP requests");
        }

        // Default handler preserves OS TLS validation (no bypass callback) and restricts online CRL forcing to Windows.
        using (var defaultHandler = ApiCreditRemoteClient.CreateHandler())
        {
            Check(!defaultHandler.AllowAutoRedirect &&
                  !defaultHandler.UseCookies &&
                  !defaultHandler.UseDefaultCredentials &&
                  defaultHandler.ServerCertificateCustomValidationCallback is null &&
                  defaultHandler.CheckCertificateRevocationList == OperatingSystem.IsWindows(),
                "CreateHandler enforces strict defaults and Windows-only forced CRL");
        }
        using (var macStyleHandler = ApiCreditRemoteClient.CreateHandler(checkCertificateRevocationList: false))
        using (var winStyleHandler = ApiCreditRemoteClient.CreateHandler(checkCertificateRevocationList: true))
        {
            Check(macStyleHandler.ServerCertificateCustomValidationCallback is null &&
                  !macStyleHandler.CheckCertificateRevocationList &&
                  winStyleHandler.ServerCertificateCustomValidationCallback is null &&
                  winStyleHandler.CheckCertificateRevocationList,
                "CreateHandler overload honors explicit CRL flag without TLS bypass");
        }

        // 7. Privacy-preserving ToString() checks.
        var parsedNormal = ApiCreditExportContract.ParseEnvelope(serializedNormal);
        var openAiSnap = ApiCreditExportContract.ToProviderSnapshot(parsedNormal, ApiCreditProvider.OpenAI);
        var okResult = new ApiCreditRemoteFetchResult(true, ApiCreditRemoteFetchFailure.None, parsedNormal);
        Check(parsedNormal.ToString() == nameof(ApiCreditExportEnvelope), "envelope ToString hides payload");
        Check(parsedNormal.Providers[0].ToString() == nameof(ApiCreditExportProvider), "provider ToString hides balance");
        Check(parsedNormal.Providers[0].Buckets[0].ToString() == nameof(ApiCreditExportBucket), "bucket ToString hides balance");
        Check(openAiSnap.ToString() == nameof(ApiCreditRemoteProviderSnapshot), "snapshot ToString hides balance");
        Check(okResult.ToString() == nameof(ApiCreditRemoteFetchResult), "fetch result ToString hides envelope");

        // 8. Shared ApiCreditRemotePolicy state reduction, snapshot projection, cache restore, and panel wording.
        var initialOpenAi = new ApiCreditState(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active);
        var fetchNow = new DateTimeOffset(2035, 4, 15, 0, 10, 0, TimeSpan.Zero);

        var okReduced = ApiCreditRemotePolicy.Reduce(initialOpenAi, ApiCreditProvider.OpenAI, okResult, fetchNow);
        Check(okReduced.CacheAction == ApiCreditRemoteCacheAction.Write &&
              okReduced.CacheToWrite is not null &&
              okReduced.Notice.Length == 0 &&
              !okReduced.NoticeIsError &&
              okReduced.State.LastSuccessfulCheckUtc == new DateTimeOffset(2035, 4, 15, 0, 2, 0, TimeSpan.Zero) &&
              okReduced.State.CheckedAtUtc == fetchNow &&
              !okReduced.State.IsPrevious &&
              okReduced.State.Failure is null &&
              okReduced.State.CacheError.Length == 0,
            "policy Reduce Ok preserves Windows CheckedAtUtc and requests cache write");
        Check(okReduced.ToString() == nameof(ApiCreditRemoteReduction), "reduction ToString hides payload");

        // Panel renders Ok reading as Good, stale after 24h as Muted (이전), and expired bucket as Caution.
        var freshSection = ApiCreditPanelModel.Section([okReduced.State], fetchNow);
        Check(freshSection is { Rows.Count: 1 } &&
              freshSection.Rows[0].Tone == PanelTone.Good &&
              freshSection.Rows[0].ValueText.Contains("$101.25", StringComparison.Ordinal),
            "panel renders fresh remote Ok reading");

        var after24h = okReduced.State.LastSuccessfulCheckUtc!.Value.AddHours(24);
        var projectedStale = ApiCreditRemotePolicy.ProjectSnapshot(
            okReduced.State, after24h, ApiCreditMonitor.KstDateKey(fetchNow), 5, fetchNow.AddSeconds(60));
        Check(projectedStale.IsPrevious &&
              projectedStale.CooldownUntilUtc is null &&
              projectedStale.DailyCountUsed == 0,
            "ProjectSnapshot marks >24h stale, clears elapsed cooldown, and resets KST daily count");
        var staleSection = ApiCreditPanelModel.Section([projectedStale], after24h);
        Check(staleSection is { Rows.Count: 1 } &&
              staleSection.Rows[0].Tone == PanelTone.Muted &&
              staleSection.Rows[0].ValueText.Contains("(이전)", StringComparison.Ordinal),
            "panel renders stale remote reading as previous");

        var afterExpiry = new DateTimeOffset(2035, 5, 2, 0, 0, 0, TimeSpan.Zero);
        var expiredSection = ApiCreditPanelModel.Section([okReduced.State], afterExpiry);
        Check(expiredSection is { Rows.Count: 1 } &&
              expiredSection.Rows[0].Tone == PanelTone.Caution &&
              expiredSection.Rows[0].ValueText.Contains(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal),
            "panel renders expired remote bucket warning");

        // A saved balance cannot clear today's count notice.
        const string corrupt = ApiCreditMonitor.DailyCountCorruptErrorText;
        var nextKstDay = fetchNow.AddDays(1);
        Check(ApiCreditRemotePolicy.ProjectSnapshot(okReduced.State, fetchNow, ApiCreditMonitor.KstDateKey(fetchNow),
                  ApiCreditMonitor.DailyRefreshLimit, null, corrupt).CacheError == corrupt,
            "ProjectSnapshot keeps the corrupt count notice after a saved balance");
        var clearedCorrupt = ApiCreditRemotePolicy.ProjectSnapshot(
            okReduced.State, nextKstDay, ApiCreditMonitor.KstDateKey(fetchNow), ApiCreditMonitor.DailyRefreshLimit, null, corrupt);
        Check(clearedCorrupt.CacheError.Length == 0 && clearedCorrupt.DailyCountUsed == 0,
            "ProjectSnapshot clears corrupt daily count error on next KST day");
        var rollback = new DateTimeOffset(2036, 2, 29, 14, 59, 0, TimeSpan.Zero);
        var capped = okReduced.State with { DailyCountDateKst = "2036-03-01", DailyCountUsed = ApiCreditMonitor.DailyRefreshLimit };
        var rollbackState = ApiCreditRemotePolicy.ProjectSnapshot(capped, rollback, capped.DailyCountDateKst, capped.DailyCountUsed, null, corrupt);
        Check(rollbackState is { DailyCountDateKst: "2036-02-29", DailyCountUsed: 30, CacheError: corrupt } &&
              ApiCreditMonitor.EvaluateRefreshAvailability(rollbackState, rollback).Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
              ApiCreditMonitor.EvaluateRefreshAvailability(capped, rollback).Reason == ApiCreditRefreshBlockReason.DailyLimitReached,
            "remote and raw states enforce the March cap on leap day without changing the display date");

        // A count that could not be saved stays visible after a successful read and beside a remote notice.
        const string countError = ApiCreditRemotePolicy.DailyCountWriteErrorText;
        string Projected(ApiCreditState state, DateTimeOffset at) => ApiCreditRemotePolicy.ProjectSnapshot(
            state, at, ApiCreditMonitor.KstDateKey(fetchNow), 5, null, countError).CacheError;
        Check(okReduced.State.CacheError.Length == 0 && Projected(okReduced.State, fetchNow) == countError &&
              Projected(okReduced.State, fetchNow.AddDays(-1)) == countError &&
              Projected(okReduced.State, fetchNow.AddDays(-2)).Length == 0 &&
              Projected(okReduced.State with { CacheError = "notice" }, fetchNow) == "notice\n" + countError &&
              Projected(okReduced.State, nextKstDay).Length == 0,
            "ProjectSnapshot keeps the daily count write error until the next KST day");

        // Non-failure notices (Empty, None, Off) preserve existing reading as previous and populate remote detail wording.
        var emptyReduced = ApiCreditRemotePolicy.Reduce(
            okReduced.State, ApiCreditProvider.OpenAI, new(true, ApiCreditRemoteFetchFailure.Empty), fetchNow.AddMinutes(5));
        Check(emptyReduced.CacheAction == ApiCreditRemoteCacheAction.None &&
              !emptyReduced.NoticeIsError &&
              emptyReduced.Notice == ApiCreditRemotePolicy.RemoteEmptyNoticeText &&
              emptyReduced.State.Reading is not null &&
              emptyReduced.State.IsPrevious &&
              emptyReduced.State.Failure is null &&
              emptyReduced.State.CacheError == ApiCreditRemotePolicy.RemoteDetailText(ApiCreditRemotePolicy.RemoteEmptyNoticeText),
            "policy Reduce Empty keeps prior reading and sets remote status detail");
        var emptySection = ApiCreditPanelModel.Section([emptyReduced.State], fetchNow.AddMinutes(5));
        Check(emptySection is { Rows.Count: 1 } &&
              emptySection.Rows[0].Detail.Contains(ApiCreditRemotePolicy.RemoteEmptyNoticeText, StringComparison.Ordinal),
            "panel detail surfaces shared remote empty status wording");

        var parsedNone = ApiCreditExportContract.ParseEnvelope(serializedNone);
        var noneReduced = ApiCreditRemotePolicy.Reduce(
            okReduced.State, ApiCreditProvider.OpenAI, new(true, ApiCreditRemoteFetchFailure.None, parsedNone), fetchNow.AddMinutes(6));
        Check(noneReduced.CacheAction == ApiCreditRemoteCacheAction.None &&
              !noneReduced.NoticeIsError &&
              noneReduced.State.Reading is not null &&
              noneReduced.State.CacheError == ApiCreditRemotePolicy.RemoteDetailText(ApiCreditRemotePolicy.RemoteNoneNoticeText(ApiCreditProvider.OpenAI)),
            "policy Reduce None preserves reading and uses shared provider wording");

        var parsedMixed = ApiCreditExportContract.ParseEnvelope(serializedMixed);
        var offReduced = ApiCreditRemotePolicy.Reduce(
            initialOpenAi, ApiCreditProvider.GoogleAi, new(true, ApiCreditRemoteFetchFailure.None, parsedMixed), fetchNow.AddMinutes(7));
        Check(offReduced.CacheAction == ApiCreditRemoteCacheAction.None &&
              !offReduced.NoticeIsError &&
              offReduced.State.Reading is null &&
              offReduced.State.CacheError == ApiCreditRemotePolicy.RemoteDetailText(ApiCreditRemotePolicy.RemoteOffNoticeText(ApiCreditProvider.GoogleAi)),
            "policy Reduce Off uses shared provider wording");

        // LoginRequired clears prior reading and requests cache deletion.
        var claudeWithReading = new ApiCreditState(
            ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active,
            Reading: okReduced.State.Reading! with { Provider = ApiCreditProvider.Claude },
            LastSuccessfulCheckUtc: okReduced.State.LastSuccessfulCheckUtc);
        var loginReqReduced = ApiCreditRemotePolicy.Reduce(
            claudeWithReading, ApiCreditProvider.Claude, new(true, ApiCreditRemoteFetchFailure.None, parsedMixed), fetchNow.AddMinutes(8));
        Check(loginReqReduced.CacheAction == ApiCreditRemoteCacheAction.Delete &&
              loginReqReduced.NoticeIsError &&
              loginReqReduced.State.Reading is null &&
              loginReqReduced.State.LastSuccessfulCheckUtc is null &&
              loginReqReduced.State.Failure is { Kind: ApiCreditFailureKind.LoginRequired, Rule: "remote.loginRequired" } &&
              loginReqReduced.Notice == ApiCreditRemotePolicy.RemoteLoginRequiredNoticeText(ApiCreditProvider.Claude),
            "policy Reduce LoginRequired clears prior balance and requests cache deletion");
        var loginReqSection = ApiCreditPanelModel.Section([loginReqReduced.State], fetchNow.AddMinutes(8));
        Check(loginReqSection is { Rows.Count: 1 } &&
              loginReqSection.Rows[0].Tone == PanelTone.Danger &&
              loginReqSection.Rows[0].ValueText.Contains(ApiCreditPanelModel.LoginRequiredValue, StringComparison.Ordinal),
            "panel renders remote LoginRequired as Danger without balance");

        // Fetch failures map cleanly to FailureKind, Rule, and shared notice wording.
        foreach (var (fetchFail, expectedKind, expectedRule) in new[]
        {
            (ApiCreditRemoteFetchFailure.Unauthorized, ApiCreditFailureKind.Unreachable, "remote.unauthorized"),
            (ApiCreditRemoteFetchFailure.InvalidPayload, ApiCreditFailureKind.FormatChanged, "remote.invalidPayload"),
            (ApiCreditRemoteFetchFailure.Redirect, ApiCreditFailureKind.Unreachable, "remote.redirect"),
            (ApiCreditRemoteFetchFailure.Server, ApiCreditFailureKind.Unreachable, "remote.server"),
            (ApiCreditRemoteFetchFailure.Timeout, ApiCreditFailureKind.Unreachable, "remote.timeout"),
            (ApiCreditRemoteFetchFailure.Rejected, ApiCreditFailureKind.Unreachable, "remote.rejected"),
            (ApiCreditRemoteFetchFailure.Address, ApiCreditFailureKind.Unreachable, "remote.address"),
            (ApiCreditRemoteFetchFailure.Credential, ApiCreditFailureKind.Unreachable, "remote.credential"),
            (ApiCreditRemoteFetchFailure.Network, ApiCreditFailureKind.Unreachable, "remote.network")
        })
        {
            var reduced = ApiCreditRemotePolicy.Reduce(
                okReduced.State, ApiCreditProvider.OpenAI, new(false, fetchFail), fetchNow.AddMinutes(9));
            Check(reduced.CacheAction == ApiCreditRemoteCacheAction.None &&
                  reduced.NoticeIsError &&
                  reduced.State.Reading is not null &&
                  reduced.State.IsPrevious &&
                  reduced.State.Failure is { } failure &&
                  failure.Kind == expectedKind &&
                  failure.Rule == expectedRule &&
                  reduced.State.CacheError == reduced.Notice &&
                  reduced.Notice.Length > 0,
                $"policy Reduce failure maps {fetchFail} -> {expectedRule}");
        }

        // Local pre-fetch failures map cleanly.
        foreach (var (localFail, expectedRule, expectedNotice) in new[]
        {
            (ApiCreditRemoteLocalFailure.InvalidAddress, "remote.address", ApiCreditRemotePolicy.RemoteAddressSetupNoticeText),
            (ApiCreditRemoteLocalFailure.MissingCredential, "remote.credential", ApiCreditRemotePolicy.RemoteMissingCredentialNoticeText),
            (ApiCreditRemoteLocalFailure.CredentialStoreReadFailed, "remote.credential", ApiCreditRemotePolicy.RemoteCredentialReadFailedNoticeText),
            (ApiCreditRemoteLocalFailure.InvalidCredential, "remote.credential", ApiCreditRemotePolicy.RemoteCredentialSetupNoticeText)
        })
        {
            var reduced = ApiCreditRemotePolicy.ReduceLocalFailure(okReduced.State, localFail, fetchNow.AddMinutes(10));
            Check(reduced.CacheAction == ApiCreditRemoteCacheAction.None &&
                  reduced.NoticeIsError &&
                  reduced.State.Failure is { Kind: ApiCreditFailureKind.Unreachable } failure &&
                  failure.Rule == expectedRule &&
                  reduced.Notice == expectedNotice &&
                  reduced.State.CacheError == expectedNotice,
                $"policy ReduceLocalFailure maps {localFail}");
        }

        // ApplyRestoredCache restores only when active and unchecked, and keeps read errors.
        var restored = ApiCreditRemotePolicy.ApplyRestoredCache(initialOpenAi, okReduced.CacheToWrite);
        Check(restored.Reading is not null &&
              restored.LastSuccessfulCheckUtc == okReduced.CacheToWrite!.SuccessfulAtUtc &&
              restored.IsPrevious,
            "ApplyRestoredCache restores cached reading as previous");
        var skippedChecked = ApiCreditRemotePolicy.ApplyRestoredCache(emptyReduced.State, okReduced.CacheToWrite);
        Check(ReferenceEquals(skippedChecked, emptyReduced.State), "ApplyRestoredCache skips already-checked state");
        var readErrOnly = ApiCreditRemotePolicy.ApplyRestoredCache(initialOpenAi, null, ApiCreditRemotePolicy.CacheReadErrorText);
        Check(readErrOnly.CacheError == ApiCreditRemotePolicy.CacheReadErrorText, "ApplyRestoredCache surfaces cache read error");

        // Cooldown clearing policy on reconfigure.
        Check(ApiCreditRemotePolicy.ShouldClearCooldownOnReconfigure(okReduced.State, originChanged: true),
            "origin change clears cooldown");
        Check(ApiCreditRemotePolicy.ShouldClearCooldownOnReconfigure(loginReqReduced.State, originChanged: false),
            "LoginRequired clears cooldown on reconfigure");
        var unauthState = ApiCreditRemotePolicy.Reduce(
            okReduced.State, ApiCreditProvider.OpenAI, new(false, ApiCreditRemoteFetchFailure.Unauthorized), fetchNow).State;
        Check(ApiCreditRemotePolicy.ShouldClearCooldownOnReconfigure(unauthState, originChanged: false),
            "remote.unauthorized clears cooldown on reconfigure");
        var netErrState = ApiCreditRemotePolicy.Reduce(
            okReduced.State, ApiCreditProvider.OpenAI, new(false, ApiCreditRemoteFetchFailure.Network), fetchNow).State;
        Check(!ApiCreditRemotePolicy.ShouldClearCooldownOnReconfigure(netErrState, originChanged: false),
            "remote.network preserves cooldown when origin unchanged");

        return assertions;
    }

    private static ApiCreditState[] BuildSyntheticNormalStates()
    {
        // Deliberately pass states out of canonical wire order to verify sorting.
        var openAiReading = new ApiCreditReading(
            ApiCreditProvider.OpenAI,
            AccountLabel: "Synthetic Org Secret",
            Currency: "USD",
            TotalAvailable: 101.25m,
            Buckets:
            [
                new(ApiCreditBucketKind.Promotional, "USD", 91.25m, 100.00m,
                    new DateTimeOffset(2035, 5, 1, 0, 0, 0, TimeSpan.Zero),
                    Name: null,
                    GrantedAtUtc: new DateTimeOffset(2035, 4, 1, 0, 0, 0, TimeSpan.Zero)),
                new(ApiCreditBucketKind.Promotional, "USD", 10.00m, 10.00m,
                    new DateTimeOffset(2036, 2, 15, 0, 0, 0, TimeSpan.Zero),
                    Name: null,
                    GrantedAtUtc: new DateTimeOffset(2035, 2, 15, 0, 0, 0, TimeSpan.Zero))
            ],
            SoonestExpiryUtc: new DateTimeOffset(2035, 5, 1, 0, 0, 0, TimeSpan.Zero));

        var googleReading = new ApiCreditReading(
            ApiCreditProvider.GoogleAi,
            AccountLabel: "Synthetic Billing Secret",
            Currency: "KRW",
            TotalAvailable: 150000.75m,
            Buckets:
            [
                new(ApiCreditBucketKind.CloudCredit, "KRW", 120000.50m, 150000.00m,
                    new DateTimeOffset(2035, 7, 1, 0, 0, 0, TimeSpan.Zero),
                    "Synthetic Bucket Label 3",
                    new DateTimeOffset(2035, 4, 1, 0, 0, 0, TimeSpan.Zero)),
                new(ApiCreditBucketKind.CloudCredit, "KRW", 10000.25m, 20000.00m,
                    new DateTimeOffset(2036, 3, 5, 0, 0, 0, TimeSpan.Zero),
                    "Synthetic Monthly Credit",
                    new DateTimeOffset(2035, 3, 5, 0, 0, 0, TimeSpan.Zero)),
                new(ApiCreditBucketKind.CloudCredit, "KRW", 20000.00m, 20000.00m,
                    new DateTimeOffset(2036, 4, 5, 0, 0, 0, TimeSpan.Zero),
                    "Synthetic Monthly Credit",
                    new DateTimeOffset(2035, 4, 5, 0, 0, 0, TimeSpan.Zero))
            ],
            SoonestExpiryUtc: new DateTimeOffset(2035, 7, 1, 0, 0, 0, TimeSpan.Zero));

        var claudeReading = new ApiCreditReading(
            ApiCreditProvider.Claude,
            AccountLabel: "Synthetic Claude Secret",
            Currency: "USD",
            TotalAvailable: 42.15m,
            Buckets:
            [
                new(ApiCreditBucketKind.Promotional, "USD", 42.15m, 100.00m,
                    new DateTimeOffset(2035, 5, 20, 0, 0, 0, TimeSpan.Zero),
                    "Synthetic Bucket Label 5",
                    new DateTimeOffset(2035, 4, 1, 0, 0, 0, TimeSpan.Zero))
            ],
            SoonestExpiryUtc: new DateTimeOffset(2035, 5, 20, 0, 0, 0, TimeSpan.Zero));

        return
        [
            new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active, Reading: openAiReading,
                LastSuccessfulCheckUtc: new DateTimeOffset(2035, 4, 15, 0, 2, 0, TimeSpan.Zero)),
            new(ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Active, Reading: googleReading,
                LastSuccessfulCheckUtc: new DateTimeOffset(2035, 4, 15, 0, 4, 0, TimeSpan.Zero)),
            new(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Active, Reading: claudeReading,
                LastSuccessfulCheckUtc: new DateTimeOffset(2035, 4, 15, 0, 0, 0, TimeSpan.Zero))
        ];
    }
}
