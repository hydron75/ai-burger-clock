using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AiBurgerClock;

// Windows-only synthetic checks: intentionally not *Tests.cs, so Shared.Tests and Mac do not compile them.
internal static class WindowsQuotaExportChecks
{
    internal sealed class Clock : TimeProvider
    {
        private long milliseconds;
        internal readonly DateTimeOffset Origin = new(2026, 1, 5, 3, 0, 0, TimeSpan.Zero);
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref milliseconds);
        public override DateTimeOffset GetUtcNow() => Origin.AddMilliseconds(GetTimestamp());
        internal void Advance(TimeSpan duration) => Interlocked.Add(ref milliseconds, (long)duration.TotalMilliseconds);
    }

    internal sealed class Credentials : IWindowsQuotaExportCredentials
    {
        internal const string SyntheticToken = "SYNTHETIC-SERVICE-TOKEN-NOT-A-CREDENTIAL";
        internal string Value = SyntheticToken;
        internal int Reads, Writes, Checks;
        internal bool Fail;
        internal Action? BeforeRead;
        public bool Exists() { Checks++; return Value.Length > 0; }
        public string Read() { BeforeRead?.Invoke(); Interlocked.Increment(ref Reads); if (Fail) throw new IOException(SyntheticToken); return Value; }
        public void Replace(string token) { Writes++; if (Fail) throw new IOException(SyntheticToken); Value = token; }
    }

    internal sealed record Request(Uri Uri, byte[] Body, string Header);
    internal sealed class Handler : HttpMessageHandler
    {
        private readonly object sync = new();
        internal readonly List<Request> Requests = new();
        internal Func<int, CancellationToken, Task<HttpResponseMessage>> Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        internal int Count { get { lock (sync) return Requests.Count; } }
        internal Request Last { get { lock (sync) return Requests[^1]; } }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var captured = new Request(request.RequestUri!, await request.Content!.ReadAsByteArrayAsync(cancellationToken),
                request.Headers.GetValues("OAI-Sites-Authorization").Single());
            int index; lock (sync) { index = Requests.Count; Requests.Add(captured); }
            if (captured.Uri.Host != "quota.example.test") throw new InvalidOperationException("Only the synthetic host is permitted.");
            return await Reply(index, cancellationToken);
        }
    }

    internal sealed class Fixture : IDisposable
    {
        internal readonly string DirectoryPath = Directory.CreateTempSubdirectory("AiBurgerClock-export-tests-").FullName;
        internal string SettingsPath => Path.Combine(DirectoryPath, WindowsQuotaExportSettingsStore.FileName);
        internal readonly Clock Time = new();
        internal readonly Credentials Vault = new();
        internal readonly Handler Http = new();
        internal WindowsQuotaExportSettingsStore Store { get; }
        internal WindowsQuotaExportService Service { get; }
        internal IReadOnlyList<QuotaState> States;
        internal Fixture(bool enabled = true)
        {
            States = Readings(Time.GetUtcNow());
            Store = new(SettingsPath);
            if (enabled) Store.Update(true, "https://quota.example.test");
            Service = new(Store, Vault, new WindowsQuotaExportTransport(Vault, Http), () => States, "0.0.0-synthetic", Time);
        }
        public void Dispose()
        {
            Service.Dispose();
            string resolved = Path.GetFullPath(DirectoryPath);
            if (Path.GetDirectoryName(resolved) != Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) ||
                !Path.GetFileName(resolved).StartsWith("AiBurgerClock-export-tests-", StringComparison.Ordinal))
                throw new InvalidOperationException("Temporary cleanup boundary mismatch.");
            Directory.Delete(resolved, recursive: true);
        }
    }

    internal static IReadOnlyList<QuotaState> Readings(DateTimeOffset now, double used = 37.5) =>
        QuotaProviders.Boxes.Select(provider => new QuotaState(provider,
            new(provider, [new("synthetic-weekly", "주간 합성 모델 👩🏽‍💻", used, now.AddDays(2), 10080)]),
            now, now, now.AddHours(1), Failure: new(QuotaFailureKind.Unreachable, "SYNTHETIC-PRIVATE-ERROR"),
            CacheError: "SYNTHETIC-PRIVATE-CACHE", ContinuityId: 1234,
            Presentation: provider == QuotaProvider.Gemini ? QuotaPresentationPolicy.GeminiWeb : QuotaPresentationPolicy.Cli,
            Export: provider == QuotaProvider.Gemini ? QuotaExportMode.OnChange :
                provider == QuotaProvider.Antigravity ? QuotaExportMode.None : QuotaExportMode.Completion)).ToArray();

    private sealed class Client(Clock clock) : IAccountQuotaClient
    {
        internal bool Fail;
        internal TaskCompletionSource? Gate;
        public async Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken)
        {
            if (Gate is not null) await Gate.Task.WaitAsync(cancellationToken);
            if (Fail) throw new InvalidDataException(Credentials.SyntheticToken);
            return provider == QuotaProvider.Antigravity ? AntigravityUsageTests.Reading(clock.GetUtcNow()) :
                Readings(clock.GetUtcNow()).Single(s => s.Provider == provider).Reading!;
        }
    }

    private sealed class GeminiReader(GeminiUsagePageLoad load) : IGeminiUsagePageReader
    {
        internal GeminiUsagePageLoad Page { get; set; } = load;

        public Task<GeminiUsagePageLoad> LoadAsync(string url, string script, CancellationToken cancellationToken) =>
            Task.FromResult(Page);
    }

    private sealed class UnreadContent : HttpContent
    {
        internal int Reads;
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) { Reads++; throw new IOException("Response body must not be read"); }
        protected override bool TryComputeLength(out long length) { length = int.MaxValue; return true; }
    }

    private sealed class IgnoringCancellationTransport : IWindowsQuotaExportTransport
    {
        internal readonly TaskCompletionSource<WindowsQuotaExportResult> First = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<WindowsQuotaExportResult> Second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly List<(Uri Uri, byte[] Body, CancellationToken Token)> Requests = new();
        internal int Count { get { lock (Requests) return Requests.Count; } }
        public Task<WindowsQuotaExportResult> SendAsync(Uri endpoint, byte[] body, CancellationToken cancellationToken)
        {
            int index; lock (Requests) { index = Requests.Count; Requests.Add((endpoint, body, cancellationToken)); }
            return index == 0 ? First.Task : Second.Task; // Intentionally ignore cancellation to exercise the epoch guard.
        }
        public void Dispose() { First.TrySetResult(new(false, false, WindowsQuotaExportFailure.Network)); Second.TrySetResult(new(false, false, WindowsQuotaExportFailure.Network)); }
    }

    private sealed class FailingSettings(IWindowsQuotaExportSettingsStore inner) : IWindowsQuotaExportSettingsStore
    {
        private int updates;
        public WindowsQuotaExportSettings Load() => inner.Load();
        public WindowsQuotaExportSettings ReserveSequence(bool credits = false) => inner.ReserveSequence(credits);
        public WindowsQuotaExportSettings Update(bool enabled, string siteUrl, bool creditsEnabled = false) => ++updates == 2
            ? throw new IOException("Synthetic final settings write failure") : inner.Update(enabled, siteUrl, creditsEnabled);
    }

    internal sealed class DelayedSettings(IWindowsQuotaExportSettingsStore inner) : IWindowsQuotaExportSettingsStore
    {
        internal readonly TaskCompletionSource Writing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public WindowsQuotaExportSettings Load() => inner.Load();
        public WindowsQuotaExportSettings ReserveSequence(bool credits = false) => inner.ReserveSequence(credits);
        public WindowsQuotaExportSettings Update(bool enabled, string siteUrl, bool creditsEnabled = false)
        {
            Writing.TrySetResult();
            Release.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            return inner.Update(enabled, siteUrl, creditsEnabled);
        }
    }

    private static async Task CheckPendingSaveAsync(Action<bool, string> check)
    {
        const string origin = "https://quota.example.test";
        foreach (bool exiting in new[] { true, false })
        {
            using var f = new Fixture();
            await f.Service.Initialization;
            if (!exiting) f.Store.Update(true, "https://before.example.test");
            var delayed = new DelayedSettings(f.Store);
            using var service = new WindowsQuotaExportService(delayed, f.Vault,
                new WindowsQuotaExportTransport(f.Vault, f.Http), () => f.States, "0.0.0-synthetic", f.Time);
            await service.Initialization;
            var save = service.SaveAsync(false, origin, exiting ? null : Credentials.SyntheticToken);
            bool saved;
            try
            {
                await delayed.Writing.Task.WaitAsync(TimeSpan.FromSeconds(5));
                if (exiting)
                {
                    var stop = service.StopAsync();
                    check(!stop.IsCompleted, "shutdown waits for the accepted OFF write");
                    delayed.Release.TrySetResult();
                    await stop.WaitAsync(TimeSpan.FromSeconds(5));
                    check(!new WindowsQuotaExportSettingsStore(f.SettingsPath).Load().Enabled && f.Http.Count == 0,
                        "restart sees OFF without a network flush");
                }
                else
                {
                    string displayed = await ReopenAsync(service, delayed, check);
                    check(await service.TestAsync(), "saved destination is testable");
                    await service.WaitForIdleAsync();
                    check(f.Http.Count == 1 && f.Http.Last.Uri == WindowsQuotaExportSettingsStore.Endpoint(displayed),
                        "reopened address matches the test request");
                }
            }
            finally { delayed.Release.TrySetResult(); saved = await save; }
            check(saved, "delayed write succeeded");
        }
    }

    private static Task<string> ReopenAsync(WindowsQuotaExportService service, DelayedSettings delayed, Action<bool, string> check)
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                string displayed = "";
                using var window = new WindowsQuotaExportWindow(service);
                _ = window.Handle;
                window.BeginInvoke(async () =>
                {
                    try
                    {
                        var load = window.LoadSettingsAsync();
                        check(!load.IsCompleted && !window.TestButton.Enabled && !window.SaveButton.Enabled,
                            "reopen waits before editing");
                        delayed.Release.TrySetResult();
                        await load.WaitAsync(TimeSpan.FromSeconds(5));
                        check(window.TestButton.Enabled && !window.EnabledCheck.Checked, "reopen reflects the saved OFF setting");
                        var layout = window.Controls.OfType<TableLayoutPanel>().Single();
                        var credit = layout.Controls.OfType<CheckBox>().Single(c => c.Text.StartsWith("API 크레딧", StringComparison.Ordinal));
                        check(credit.Text.Contains("자동") && credit.Text.Contains("수동") &&
                            credit.Text.Contains("끄기") && credit.Text.Contains("로그아웃"),
                            "credit consent covers both refresh paths, off and logout");
                        check(credit.PreferredSize.Width <= window.ClientSize.Width - layout.Padding.Horizontal - credit.Margin.Horizontal,
                            "credit consent fits the settings client width");
                        displayed = window.SiteInput.Text;
                    }
                    catch (Exception error) { result.TrySetException(error); }
                    finally { Application.ExitThread(); }
                });
                Application.Run();
                result.TrySetResult(displayed);
            }
            catch (Exception error) { result.TrySetException(error); }
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task.WaitAsync(TimeSpan.FromSeconds(8));
    }

    private static async Task CheckSaveFailuresAsync(Action<bool, string> check)
    {
        const string origin = "https://quota.example.test";
        const string other = "https://changed.example.test";
        foreach (bool enabled in new[] { true, false })
        {
            using var f = new Fixture(false);
            await f.Service.Initialization;
            var legacy = new { version = 1, enabled, siteUrl = origin, sourceId = f.Store.Load().SourceId, seq = 4, creditSeq = 2 };
            File.WriteAllText(f.SettingsPath, JsonSerializer.Serialize(legacy));
            using var service = new WindowsQuotaExportService(new WindowsQuotaExportSettingsStore(f.SettingsPath), f.Vault,
                new WindowsQuotaExportTransport(f.Vault, f.Http), () => f.States, "0.0.0-synthetic", f.Time);
            await service.Initialization;
            bool test = await service.TestAsync();
            await service.WaitForIdleAsync();
            check(test == enabled && service.Status.Enabled == enabled && service.Status.NeedsCredential == !enabled &&
                  f.Http.Count == (enabled ? 1 : 0),
                "legacy ON retains its origin but legacy OFF needs a replacement before testing");
            if (enabled) continue;
            check(!await service.SaveAsync(true, origin, null) && f.Vault.Reads == 0, "legacy OFF cannot be enabled without re-entry");
            check(await service.SaveAsync(false, origin, Credentials.SyntheticToken), "rebind legacy OFF");
            check(!service.Status.NeedsCredential, "re-entry clears the legacy credential prompt");
            using var restarted = new WindowsQuotaExportService(new WindowsQuotaExportSettingsStore(f.SettingsPath), f.Vault,
                new WindowsQuotaExportTransport(f.Vault, f.Http), () => f.States, "0.0.0-synthetic", f.Time);
            await restarted.Initialization;
            check(await restarted.TestAsync(), "confirmed OFF survives restart");
            await restarted.WaitForIdleAsync();
            var saved = new WindowsQuotaExportSettingsStore(f.SettingsPath).Load();
            check(!saved.Enabled && saved.SourceId == legacy.sourceId && saved.Seq == 5 && saved.CreditSeq == 2,
                "OFF migration keeps identity and counters");
        }
        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            check(!await f.Service.SaveAsync(true, other, null), "a different origin requires its own credential");
        }
        foreach (bool failVault in new[] { true, false })
        {
            using var f = new Fixture();
            IWindowsQuotaExportSettingsStore store = failVault ? f.Store : new FailingSettings(f.Store);
            using var service = new WindowsQuotaExportService(store, f.Vault,
                new WindowsQuotaExportTransport(f.Vault, f.Http), () => f.States, "0.0.0-synthetic", f.Time);
            await service.Initialization;
            f.Vault.Fail = failVault;
            check(!await service.SaveAsync(true, other, "SYNTHETIC-ROTATED-TOKEN", creditsEnabled: true),
                "interrupted credential or destination save reported");
            f.Vault.Fail = false;
            bool queued = await service.TestAsync();
            await service.WaitForIdleAsync();
            check(!queued && f.Http.Count == 0 && f.Vault.Reads == 0, $"partial save blocks same-session tests (vault={failVault})");

            using var restarted = new WindowsQuotaExportService(new WindowsQuotaExportSettingsStore(f.SettingsPath), f.Vault,
                new WindowsQuotaExportTransport(f.Vault, f.Http), () => f.States, "0.0.0-synthetic", f.Time);
            await restarted.Initialization;
            bool test = await restarted.TestAsync();
            bool reenabled = await restarted.SaveAsync(true, other, null, creditsEnabled: true);
            restarted.Completed(f.States);
            f.Time.Advance(WindowsQuotaExportService.HeartbeatInterval);
            restarted.Tick();
            await restarted.WaitForIdleAsync();
            check(!test && !reenabled && f.Http.Count == 0 && f.Vault.Reads == 0,
                $"partial save stays unbound after restart (vault={failVault})");
            check(await restarted.SaveAsync(true, origin, Credentials.SyntheticToken) && await restarted.TestAsync(),
                "a successful explicit replacement restores testing");
            await restarted.WaitForIdleAsync();
            check(f.Http.Last.Uri == WindowsQuotaExportSettingsStore.Endpoint(origin), "only the rebound origin is used");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            check(await f.Service.SaveAsync(true, origin, null, creditsEnabled: true), "enable both senders");
            using (File.Open(f.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                check(!await f.Service.SaveAsync(false, origin, null), "locked settings prevent disabling on disk");
            check(await f.Service.TestAsync(), "previously bound address permits one explicit test");
            await f.Service.WaitForIdleAsync();
            f.Service.Completed(f.States);
            f.Time.Advance(WindowsQuotaExportService.HeartbeatInterval);
            f.Service.Tick();
            await f.Service.WaitForIdleAsync();
            check(f.Http.Count == 1 && !f.Service.Status.Enabled && !f.Service.Status.CreditsEnabled,
                "test reservation after failed disable cannot re-enable either sender");
            check(await f.Service.SaveAsync(false, origin, null) &&
                !new WindowsQuotaExportSettingsStore(f.SettingsPath).Load().Enabled, "a later disable still persists OFF");
        }
    }

    private static async Task CheckPendingRefreshAsync(Action<bool, string> check)
    {
        using var f = new Fixture();
        await f.Service.Initialization;
        var client = new Client(f.Time);
        using var monitor = new AccountQuotaMonitor(client, utcNow: f.Time.GetUtcNow);
        await monitor.RefreshSourceIfDueAsync(QuotaProvider.Antigravity);
        using var bridge = new WindowsQuotaExportBridge(monitor, f.Service.Completed);
        f.Time.Advance(TimeSpan.FromMinutes(36));
        var release = client.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = monitor.RefreshSourceIfDueAsync(QuotaProvider.Antigravity);
        client.Gate = null; // Only the already-started read waits.
        try
        {
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
            await f.Service.WaitForIdleAsync();
            check(f.Http.Count == 1 && !pending.IsCompleted, "another provider completes while Antigravity is pending");
            f.Time.Advance(WindowsQuotaExportService.HeartbeatInterval);
            f.States = monitor.Snapshot();
            f.Service.Tick();
            await f.Service.WaitForIdleAsync();
            check(f.Http.Count == 2 && !pending.IsCompleted, "heartbeat also sends during the pending read");
            foreach (var request in f.Http.Requests)
            {
                var body = JsonSerializer.Deserialize(request.Body, WindowsQuotaExportJson.Default.WindowsQuotaExportEnvelope)!;
                var provider = body.Providers.Single(p => p.Provider == "Antigravity");
                check(provider is { Reading: "previous", Rows.Length: 2 } && provider.Rows.All(row => row.IsPrevious),
                    "completion and heartbeat preserve both overdue rows without a reset passing");
            }
        }
        finally
        {
            release.TrySetResult();
            await pending;
            await f.Service.WaitForIdleAsync();
        }
    }

    private static async Task CheckLoginExpiryRestartAsync(Action<bool, string> check)
    {
        using var f = new Fixture();
        await f.Service.Initialization;
        string database = Path.Combine(f.DirectoryPath, "signed-out.db");
        var now = GeminiUsagePageTests.Now;
        var client = new AntigravityUsageTests.Client { Reading = AntigravityUsageTests.Reading(now) };
        var web = new GeminiReader(QuotaP0Harness.WebOk);
        QuotaProvider[] providers = [QuotaProvider.Gemini, QuotaProvider.Antigravity];
        using (var monitor = new AccountQuotaMonitor(client, new UsageStore(database), () => now,
            geminiWebReader: web, geminiWebEnabled: true, geminiWebTimeZone: TimeZoneInfo.Utc))
        {
            foreach (var provider in providers) await monitor.RefreshSourceIfDueAsync(provider);
            check(monitor.Snapshot().Count(s => s.Reading is not null) == 2, "both providers have successful readings");
            now = now.AddMinutes(30);
            client.Failure = QuotaFailureKind.LoginRequired;
            web.Page = QuotaP0Harness.WebSignedOut;
            foreach (var provider in providers) await monitor.RefreshSourceIfDueAsync(provider);
        }
        using var restart = new QuotaP0Harness(database, hasWeb: true, enabled: true)
        {
            Now = now,
            WebRead = _ => Task.FromResult(GeminiUsagePageLoad.LoadFailed),
            CliRead = (_, _) => throw new TimeoutException()
        };
        restart.Start();
        try
        {
            await QuotaP0Harness.WaitAsync(() => providers.All(p => restart.State(p) is { Attempted: not null, ReadingNow: false }));
            var body = JsonSerializer.Deserialize(restart.CurrentPacket(), WindowsQuotaExportJson.Default.WindowsQuotaExportEnvelope)!;
            foreach (var provider in providers)
                check(body.Providers.Single(p => p.Provider == provider.ToString()) is
                    { WebState: "loadFailed", Reading: "none", LastSuccessUtc: null, Rows.Length: 0 },
                    $"{provider} failure after restart cannot export a signed-out success");
        }
        finally { await restart.StopAsync(); }
    }

    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool condition, string name) { count++; if (!condition) throw new InvalidOperationException("Mobile export: " + name); }
        static JsonDocument Body(Request request) => JsonDocument.Parse(request.Body);
        static long Seq(Request request) { using var doc = Body(request); return doc.RootElement.GetProperty("seq").GetInt64(); }
        static async Task Wait(Func<bool> condition)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            while (!condition()) await Task.Delay(1, deadline.Token);
        }

        var wireTime = new DateTimeOffset(2032, 3, 4, 0, 0, 0, TimeSpan.Zero);
        WindowsQuotaExportFixtureChecks.Run(Check);
        await CheckPendingRefreshAsync(Check);
        await CheckLoginExpiryRestartAsync(Check);
        await CheckPendingSaveAsync(Check);
        await CheckSaveFailuresAsync(Check);
        var wireSettings = new WindowsQuotaExportSettings(1, true, "https://quota.example.test",
            "00000000-0000-0000-0000-000000000001", 1);
        var displayOrdered = Readings(wireTime);
        byte[] serialized = WindowsQuotaExportSnapshot.Serialize(displayOrdered, wireSettings, wireTime, "0.0.0-synthetic");
        // SHA-256 of the same synthetic snapshot serialized by Windows 2.14.0 before the display reorder.
        Check(Convert.ToHexString(SHA256.HashData(serialized)) == "DD8B3EC0CE2040B6519B7622BFB214F4E137BECBBA45CB9F894CC50648633120",
            "v3 bytes match the baseline with display-ordered input");
        Check(serialized.AsSpan().SequenceEqual(WindowsQuotaExportSnapshot.Serialize(
            displayOrdered.Reverse().ToArray(), wireSettings, wireTime, "0.0.0-synthetic")),
            "v3 bytes are independent of the input Provider order");

        using (var f = new Fixture(false))
        {
            await f.Service.Initialization;
            Check(!f.Service.Status.Enabled && !File.Exists(f.SettingsPath), "missing settings default OFF without creating a file");
            f.Service.Completed(f.States); f.Time.Advance(TimeSpan.FromDays(1)); f.Service.Tick();
            await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 0 && f.Vault.Reads == 0, "OFF produces no automatic request or credential read");
            Check(await f.Service.SaveAsync(false, "https://quota.example.test", Credentials.SyntheticToken), "bind first address while OFF");
            Check(f.Http.Count == 0, "saving does not send");
            Check(await f.Service.TestAsync(), "explicit OFF test queued"); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1 && !f.Service.Status.Enabled, "OFF test is one explicit request and leaves OFF");
            Check(f.Vault.Reads == 1 && f.Http.Last.Header == "Bearer " + Credentials.SyntheticToken, "credential read only at dispatch");
            Check(!File.ReadAllText(f.SettingsPath).Contains(Credentials.SyntheticToken), "settings have no token");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            Check(f.Http.Count == 0, "enabled startup itself sends nothing");
            var withoutAuth = f.States;
            var checkedAt = f.Time.GetUtcNow();
            f.States = f.States.Select(state => state with
            {
                Auth = state.Provider switch
                {
                    QuotaProvider.Codex => new(QuotaAuthStatus.SignedIn, checkedAt, "chatgpt"),
                    QuotaProvider.Claude => new(QuotaAuthStatus.SignedIn, checkedAt, "claude.ai", checkedAt.AddDays(6)),
                    QuotaProvider.Gemini => new(QuotaAuthStatus.SignedOut, checkedAt),
                    _ => null
                }
            }).ToArray();
            var settings = new WindowsQuotaExportSettings(1, true, "https://quota.example.test",
                "00000000-0000-0000-0000-000000000001", 1);
            Check(WindowsQuotaExportSnapshot.Serialize(withoutAuth, settings, checkedAt, "0.0.0-synthetic").SequenceEqual(
                WindowsQuotaExportSnapshot.Serialize(f.States, settings, checkedAt, "0.0.0-synthetic")),
                "auth evidence does not change any export bytes");
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1 && f.Service.Status.LastSuccessUtc == f.Time.GetUtcNow(), "successful completed read is sent");
            using var doc = Body(f.Http.Last); var root = doc.RootElement;
            Check(root.EnumerateObject().Select(p => p.Name).SequenceEqual(new[] { "schema", "schemaVersion", "type", "sourceId", "seq", "appVersion", "generatedAtUtc", "heartbeatSeconds", "providers" }), "envelope allowlist");
            Check(root.GetProperty("schema").GetString() == "aiburgerclock.export" && root.GetProperty("schemaVersion").GetInt32() == 3
                && root.GetProperty("heartbeatSeconds").GetInt32() == 900, "v3 schema and unchanged heartbeat contract");
            Check(root.GetProperty("providers").EnumerateArray().Select(p => p.GetProperty("provider").GetString())
                .SequenceEqual(new[] { "Codex", "Claude", "Gemini", "Xai", "Antigravity" }), "exact Provider order");
            foreach (var provider in root.GetProperty("providers").EnumerateArray())
            {
                Check(provider.EnumerateObject().Select(p => p.Name).SequenceEqual(new[] { "provider", "reading", "lastSuccessUtc", "nextCheckUtc", "rows" }), "Provider allowlist");
                if (provider.GetProperty("provider").GetString() is "Gemini" or "Antigravity")
                {
                    Check(provider.GetProperty("reading").GetString() == "none" &&
                        provider.GetProperty("lastSuccessUtc").ValueKind == JsonValueKind.Null &&
                        provider.GetProperty("nextCheckUtc").ValueKind == JsonValueKind.Null &&
                        provider.GetProperty("rows").GetArrayLength() == 0,
                        "web history without a result or registered reader is suppressed as none/null/null/empty rows");
                    continue;
                }
                Check(provider.GetProperty("reading").GetString() == "ok" &&
                    provider.GetProperty("lastSuccessUtc").GetDateTimeOffset() == f.Time.GetUtcNow() &&
                    provider.GetProperty("nextCheckUtc").GetDateTimeOffset() == f.Time.GetUtcNow().AddHours(1) &&
                    provider.GetProperty("rows").GetArrayLength() == 1 &&
                    provider.GetProperty("rows")[0].GetProperty("usedPercent").GetDouble() == 37.5,
                    "enabled Provider readings and timestamps remain unchanged");
                Check(provider.GetProperty("rows")[0].EnumerateObject().Select(p => p.Name).SequenceEqual(new[] { "id", "label", "usedPercent", "resetsAtUtc", "windowMinutes", "isPrevious" }), "row allowlist");
            }
            string json = Encoding.UTF8.GetString(f.Http.Last.Body);
            foreach (string forbidden in new[] { Credentials.SyntheticToken, "SYNTHETIC-PRIVATE", "continuityId", "accountId", "email", "plan", "error", "cliOutput", "token",
                "claudeAuth", "authMethod", "claude.ai", "loginExpiresAt" })
                Check(!json.Contains(forbidden, StringComparison.OrdinalIgnoreCase), "forbidden field/value absent");
            Check(f.Http.Last.Uri.AbsolutePath == "/api/quota" && f.Http.Last.Uri.Scheme == "https", "fixed API suffix");
            long first = Seq(f.Http.Last);
            f.States = f.States.Select(s => s with { IsPrevious = true }).ToArray();
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            using var previous = Body(f.Http.Last);
            Check(previous.RootElement.GetProperty("providers").EnumerateArray().All(p => p.GetProperty("reading").GetString() ==
                (p.GetProperty("provider").GetString() is "Gemini" or "Antigravity" ? "none" : "previous")),
                "failed CLI reads keep previous readings while inactive web sources remain none");
            Check(Seq(f.Http.Last) == first + 1, "new snapshot reserves a greater sequence");
            f.States = QuotaProviders.Boxes.Select(p => new QuotaState(p,
                CacheError: Credentials.SyntheticToken, Failure: new(QuotaFailureKind.FormatChanged, "parser.synthetic-private"))).ToArray();
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            using var none = Body(f.Http.Last);
            Check(none.RootElement.GetProperty("providers").EnumerateArray().All(p => p.GetProperty("reading").GetString() == "none" && p.GetProperty("rows").GetArrayLength() == 0 && p.GetProperty("lastSuccessUtc").ValueKind == JsonValueKind.Null), "failure without history has none, not invented zeros");
            Check(!Encoding.UTF8.GetString(f.Http.Last.Body).Contains("parser.synthetic-private", StringComparison.Ordinal),
                "quota failure codes remain local to the panel detail");
            int before = f.Http.Count;
            f.Time.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromMilliseconds(1)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == before, "heartbeat not early");
            f.Time.Advance(TimeSpan.FromMilliseconds(1)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == before + 1, "heartbeat sends without a quota change");
            f.Time.Advance(TimeSpan.FromHours(9)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == before + 2, "resume catches up only once");
            var reloaded = new WindowsQuotaExportSettingsStore(f.SettingsPath).Load();
            Check(reloaded.SourceId == f.Store.Load().SourceId && reloaded.Seq == Seq(f.Http.Last), "source and reserved seq survive restart");
            Check(new WindowsQuotaExportSettingsStore(f.SettingsPath).ReserveSequence().Seq == reloaded.Seq + 1, "restart never reuses an attempted seq");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            f.Http.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            byte[] original = f.Http.Last.Body;
            foreach (int delay in new[] { 30, 120, 300, 900, 900 })
            {
                Check(f.Service.Status.RetryAtUtc == f.Time.GetUtcNow().AddSeconds(delay), "exact retry schedule and cap");
                int before = f.Http.Count;
                f.Time.Advance(TimeSpan.FromSeconds(delay) - TimeSpan.FromMilliseconds(1)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
                Check(f.Http.Count == before, "retry not before deadline");
                f.Time.Advance(TimeSpan.FromMilliseconds(1)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
                Check(f.Http.Count == before + 1, "one request at retry deadline");
            }
            // A due heartbeat may supersede the failed packet, but never sends before the retry deadline.
            Check(Seq(f.Http.Last) >= Seq(f.Http.Requests[0]), "retry/heartbeat sequence does not regress");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            f.Http.Reply = (index, _) => index == 0 ? Task.FromException<HttpResponseMessage>(new HttpRequestException(Credentials.SyntheticToken)) : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            byte[] acceptedButLost = f.Http.Last.Body;
            f.Time.Advance(TimeSpan.FromSeconds(30)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 2 && f.Http.Last.Body.SequenceEqual(acceptedButLost), "lost response retries identical bytes and seq");
            Check(f.Service.Status.LastSuccessUtc is not null && f.Service.Status.RetryAtUtc is null, "2xx including duplicate acknowledgement ends retry");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var blocked = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Http.Reply = (index, ct) => index == 0 ? blocked.Task.WaitAsync(ct) : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            f.Service.Completed(f.States); await Wait(() => f.Http.Count == 1);
            for (int i = 1; i <= 100; i++) { f.Time.Advance(TimeSpan.FromMilliseconds(1)); f.States = Readings(f.Time.GetUtcNow(), i); f.Service.Completed(f.States); }
            Check(f.Http.Count == 1, "one request in flight with a slow server");
            blocked.SetResult(new HttpResponseMessage(HttpStatusCode.OK)); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 2, "100 pending snapshots coalesce to one latest");
            using var latest = Body(f.Http.Last);
            Check(latest.RootElement.GetProperty("providers")[0].GetProperty("rows")[0].GetProperty("usedPercent").GetDouble() == 100, "latest snapshot survives coalescing");
            Check(Seq(f.Http.Last) == Seq(f.Http.Requests[0]) + 1, "coalesced drafts do not consume disk seq until dispatch");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var client = new Client(f.Time);
            using var monitor = new AccountQuotaMonitor(client, utcNow: f.Time.GetUtcNow);
            int completions = 0;
            using var bridge = new WindowsQuotaExportBridge(monitor, states => { Interlocked.Increment(ref completions); f.Service.Completed(states); });
            var blocked = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Http.Reply = (index, ct) => index == 0 ? blocked.Task.WaitAsync(ct) : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            for (int round = 0; round < 40; round++)
            {
                int before = completions;
                client.Fail = round % 2 == 1;
                monitor.RequestSourceRefresh(QuotaProvider.Antigravity);
                await Task.WhenAll(QuotaProviders.Boxes.Select(p => monitor.RefreshSourceIfDueAsync(p))).WaitAsync(TimeSpan.FromSeconds(3));
                Check(completions - before is >= 3 and <= 4, "three completion Providers plus at most one independent Antigravity transition send per round");
            }
            Check(f.Http.Count <= 1, "slow sender never holds Provider callbacks");
            blocked.TrySetResult(new HttpResponseMessage(HttpStatusCode.OK)); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count is >= 1 and <= 2, "parallel observations retain bounded latest export");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var cachedStore = new UsageStore(Path.Combine(f.DirectoryPath, "synthetic-cache.db"));
            foreach (var state in f.States.Where(state => state.Provider != QuotaProvider.Antigravity))
                await cachedStore.SaveQuotaAsync(new(1, state.Reading!, f.Time.GetUtcNow().AddHours(-1), []));
            var cachedAntigravity = AntigravityUsageTests.Reading(f.Time.GetUtcNow());
            await QuotaCacheAdapter.ForCli(cachedStore, QuotaProvider.Antigravity).WriteAsync(cachedAntigravity,
                f.Time.GetUtcNow().AddHours(-1), [], default);
            var client = new Client(f.Time) { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            using var monitor = new AccountQuotaMonitor(client, cachedStore, f.Time.GetUtcNow);
            int completions = 0;
            using var bridge = new WindowsQuotaExportBridge(monitor, states => { Interlocked.Increment(ref completions); f.Service.Completed(states); });
            try
            {
                monitor.Start();
                await Wait(() => monitor.Snapshot().Where(s => QuotaNames.HasCliRoute(s.Provider)).All(s => s.IsRefreshing && s.Reading is not null));
                Check(monitor.Snapshot().Single(s => s.Provider == QuotaProvider.Gemini) is { IsRefreshing: false, Reading: null, NextCheckUtc: null },
                    "startup ignores historical Gemini cache and starts no Gemini query");
                Check(monitor.Snapshot().Single(s => s.Provider == QuotaProvider.Antigravity) is
                    { Mode: QuotaSourceMode.Active, IsRefreshing: true, Reading: not null, IsPrevious: true },
                    "startup restores the CLI cache as previous before its first live result");
                Check(completions == 0 && f.Http.Count == 0 && f.Vault.Reads == 0, "startup/cache/start events do not export");
                client.Gate.SetResult();
                await Wait(() => monitor.Snapshot().Where(s => QuotaNames.HasCliRoute(s.Provider)).All(s => s.LastSuccessfulCheckUtc == f.Time.GetUtcNow()) &&
                    Volatile.Read(ref completions) >= 3);
                await f.Service.WaitForIdleAsync();
                Check(completions is >= 3 and <= 4 && f.Http.Count > 0, "startup exports the three completion callbacks and at most one standalone Antigravity change");
            }
            finally
            {
                await monitor.StopAsync();
                // The fourth provider can enqueue a final write after the first three completions.
                await f.Service.WaitForIdleAsync();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            }
        }

        foreach (int status in new[] { 200, 202, 204, 400, 401, 403, 404, 408, 413, 429, 500, 503, 302, 307 })
        {
            using var f = new Fixture(); await f.Service.Initialization;
            f.Http.Reply = (_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { ReasonPhrase = Credentials.SyntheticToken });
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            Check((f.Service.Status.LastSuccessUtc is not null) == (status is >= 200 and < 300), "2xx success classification");
            Check((f.Service.Status.RetryAtUtc is not null) == (status >= 500), "4xx/redirect stop; only 5xx retry");
            Check(f.Http.Count == 1, "no automatic redirect");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var blocked = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Http.Reply = (_, ct) => blocked.Task.WaitAsync(ct);
            f.Service.Completed(f.States); await Wait(() => f.Http.Count == 1);
            Check(await f.Service.SaveAsync(false, "https://quota.example.test", null), "disable while request is in flight");
            blocked.TrySetResult(new HttpResponseMessage(HttpStatusCode.OK)); await f.Service.WaitForIdleAsync();
            f.Time.Advance(TimeSpan.FromHours(1)); f.Service.Tick(); f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1 && f.Service.Status.LastSuccessUtc is null && f.Service.Status.RetryAtUtc is null, "disable cancels queue and ignores late completion");
        }

        using (var f = new Fixture(false))
        {
            await f.Service.Initialization;
            const string rotated = "SYNTHETIC-NEW-SERVICE-TOKEN";
            Check(await f.Service.SaveAsync(false, "https://quota.example.test", rotated), "replace credential through isolated vault");
            Check(f.Vault.Writes == 1 && !File.ReadAllText(f.SettingsPath).Contains(rotated), "replacement does not enter settings");
            f.Http.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            await f.Service.TestAsync(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Last.Header == "Bearer " + rotated, "dispatch reads the newly replaced token rather than a cached token");
            f.Time.Advance(TimeSpan.FromMinutes(30)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1 && f.Service.Status.RetryAtUtc is null, "OFF explicit test does not start automatic retries");
        }

        using (var f = new Fixture())
        {
            using var sender = new IgnoringCancellationTransport();
            using var service = new WindowsQuotaExportService(f.Store, f.Vault, sender, () => f.States, "0.0.0-synthetic", f.Time);
            await service.Initialization;
            service.Completed(f.States);
            await Wait(() => sender.Count == 1);
            await service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(sender.Requests[0].Token.IsCancellationRequested && !sender.First.Task.IsCompleted,
                "shutdown cancels HTTP without waiting for a response");
            sender.First.SetResult(new(true, false, WindowsQuotaExportFailure.None));
            await service.WaitForIdleAsync();
        }

        foreach (bool oldSuccess in new[] { false, true })
        {
            using var f = new Fixture();
            using var sender = new IgnoringCancellationTransport();
            using var service = new WindowsQuotaExportService(f.Store, f.Vault, sender, () => f.States, "0.0.0-synthetic", f.Time);
            await service.Initialization;
            service.Completed(f.States); await Wait(() => sender.Count == 1);
            f.Time.Advance(TimeSpan.FromMinutes(1));
            Check(await service.SaveAsync(true, "https://changed.example.test", "SYNTHETIC-ROTATED-TOKEN"), "change address/token while old request ignores cancellation");
            service.Completed(Readings(f.Time.GetUtcNow(), 42));
            Check(sender.Requests[0].Token.IsCancellationRequested && sender.Count == 1, "cancel old request without starting a parallel request");
            sender.First.SetResult(new(oldSuccess, !oldSuccess, oldSuccess ? WindowsQuotaExportFailure.None : WindowsQuotaExportFailure.Server));
            await Wait(() => sender.Count == 2);
            Check(service.Status.LastSuccessUtc is null && service.Status.RetryAtUtc is null && service.Status.Failure == WindowsQuotaExportFailure.None,
                "late old 2xx/5xx cannot update new success/failure/backoff");
            Check(sender.Requests[0].Uri.Host == "quota.example.test" && sender.Requests[1].Uri.Host == "changed.example.test", "next request uses saved new address");
            using var oldBody = JsonDocument.Parse(sender.Requests[0].Body); using var newBody = JsonDocument.Parse(sender.Requests[1].Body);
            Check(newBody.RootElement.GetProperty("seq").GetInt64() > oldBody.RootElement.GetProperty("seq").GetInt64(), "reconfiguration preserves source sequence");
            sender.Second.SetResult(new(true, false, WindowsQuotaExportFailure.None)); await service.WaitForIdleAsync();
            Check(service.Status.LastSuccessUtc == f.Time.GetUtcNow(), "new generation alone records success");
        }

        foreach (bool failVault in new[] { false, true })
        {
            using var f = new Fixture(); f.Vault.Fail = failVault;
            IWindowsQuotaExportSettingsStore interruptedStore = failVault ? f.Store : new FailingSettings(f.Store);
            using var transport = new WindowsQuotaExportTransport(f.Vault, new Handler());
            using var service = new WindowsQuotaExportService(interruptedStore, f.Vault, transport, () => f.States, "0.0.0-synthetic", f.Time);
            await service.Initialization;
            var identity = f.Store.Load();
            Check(!await service.SaveAsync(true, "https://quota.example.test", "SYNTHETIC-ROTATED-TOKEN"), "token/config partial failure reports failure");
            var persisted = new WindowsQuotaExportSettingsStore(f.SettingsPath).Load();
            Check(!persisted.Enabled && persisted.SourceId == identity.SourceId && persisted.Seq == identity.Seq, "partial token save persists OFF and preserves identity");
            Check(service.Status.Failure == (failVault ? WindowsQuotaExportFailure.Credential : WindowsQuotaExportFailure.Settings), "failed credential/file phase is generalized accurately");
            Check(!File.ReadAllText(f.SettingsPath).Contains("SYNTHETIC-ROTATED-TOKEN"), "partial save never places token in file");
            using var restartHttp = new Handler();
            using var restarted = new WindowsQuotaExportService(new WindowsQuotaExportSettingsStore(f.SettingsPath), f.Vault,
                new WindowsQuotaExportTransport(f.Vault, restartHttp), () => f.States, "0.0.0-synthetic", f.Time);
            await restarted.Initialization; restarted.Completed(f.States); f.Time.Advance(TimeSpan.FromHours(1)); restarted.Tick(); await restarted.WaitForIdleAsync();
            Check(!restarted.Status.Enabled && restartHttp.Count == 0 && f.Vault.Reads == 0, "restart after either partial failure cannot send old/new token automatically");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var row = f.States[0].Reading!.Windows[0] with { Label = new string('x', 81) };
            var invalid = f.States.ToArray(); invalid[0] = invalid[0] with { Reading = new(QuotaProvider.Codex, [row]) };
            f.Service.Completed(invalid); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 0 && f.Service.Status.Failure == WindowsQuotaExportFailure.Payload && f.Service.Status.RetryAtUtc is null, "out-of-contract label fails export without truncating app data");
            Check(invalid[0].Reading!.Windows[0].Label.Length == 81, "sender never edits the existing reading");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            const string historical = "SYNTHETIC-PRIVATE-GEMINI-HISTORY";
            var gemini = f.States.Single(s => s.Provider == QuotaProvider.Gemini) with
            {
                Reading = new(QuotaProvider.Gemini, [new(historical, new string('x', 81), double.NaN, f.Time.GetUtcNow().AddDays(2), -1)]),
                IsPrevious = true,
                IsRefreshing = true,
                Failure = null,
                HasResultSinceModeChange = true
            };
            f.States = f.States.Select(s => s.Provider == QuotaProvider.Gemini ? gemini : s).ToArray();
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1, "invalid Gemini history cannot reject the other Provider export");
            using var doc = Body(f.Http.Last);
            var exported = doc.RootElement.GetProperty("providers")[2];
            Check(exported.GetProperty("provider").GetString() == "Gemini" && exported.GetProperty("reading").GetString() == "none" &&
                exported.GetProperty("lastSuccessUtc").ValueKind == JsonValueKind.Null &&
                exported.GetProperty("rows").GetArrayLength() == 0 && !Encoding.UTF8.GetString(f.Http.Last.Body).Contains(historical, StringComparison.Ordinal),
                "Gemini suppresses invalid historical rows even with an active web state");
            Check(ReferenceEquals(gemini.Reading, f.States.Single(s => s.Provider == QuotaProvider.Gemini).Reading) && double.IsNaN(gemini.Reading!.Windows[0].UsedPercent),
                "Gemini export suppression never mutates the source snapshot");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var now = f.Time.GetUtcNow();
            var web = GeminiUsagePage.Parse(new(GeminiUsagePage.Url, GeminiUsagePageTests.English),
                GeminiUsagePageTests.Now, TimeZoneInfo.Utc);
            Check(web.Outcome == GeminiUsageOutcome.Ok && GeminiUsagePage.IsWebReading(web.Reading),
                "Gemini export fixture contains validated web rows");
            f.States = f.States.Select(s => s.Provider == QuotaProvider.Gemini
                ? s with { Reading = web.Reading, LastSuccessfulCheckUtc = now, NextCheckUtc = now.AddMinutes(15),
                    Failure = null, HasResultSinceModeChange = true }
                : s).ToArray();
            f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1, "a regular export carries the valid Gemini web result");
            using var doc = Body(f.Http.Last);
            var exported = doc.RootElement.GetProperty("providers")[2];
            Check(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 3 &&
                exported.GetProperty("provider").GetString() == "Gemini" && exported.GetProperty("reading").GetString() == "ok" &&
                exported.GetProperty("webState").GetString() == "ok" &&
                exported.GetProperty("lastSuccessUtc").GetDateTimeOffset() == now &&
                exported.GetProperty("nextCheckUtc").GetDateTimeOffset() == now.AddMinutes(15),
                "schema v3 preserves the Gemini web state and timestamp fields");
            var rows = exported.GetProperty("rows");
            Check(rows.GetArrayLength() == 2 && rows[0].GetProperty("id").GetString() == "gemini-web:five-hour" &&
                rows[0].GetProperty("windowMinutes").GetInt32() == 300 &&
                rows[1].GetProperty("id").GetString() == "gemini-web:weekly" &&
                rows[1].GetProperty("windowMinutes").GetInt32() == 10080, "site v18 receives the ordered Gemini web rows and window lengths");
            Check(!Encoding.UTF8.GetString(f.Http.Last.Body).Contains("SYNTHETIC-PRIVATE", StringComparison.Ordinal),
                "active Gemini exports no cache or raw error text");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            var reader = new GeminiReader(new(GeminiUsagePage.Url, GeminiUsagePageTests.English));
            DateTimeOffset CurrentReadTime() => GeminiUsagePageTests.Now + (f.Time.GetUtcNow() - f.Time.Origin);
            using var monitor = new AccountQuotaMonitor(new Client(f.Time), utcNow: CurrentReadTime,
                geminiWebReader: reader, geminiWebTimeZone: TimeZoneInfo.Utc);
            int completions = 0;
            int expectedSends = 0;
            using var bridge = new WindowsQuotaExportBridge(monitor, states =>
            {
                completions++;
                f.Service.Completed(states);
            });

            async Task<JsonElement> ExpectGeminiAsync(string webState, string reading, int extra)
            {
                expectedSends += extra;
                await f.Service.WaitForIdleAsync();
                Check(completions == expectedSends && f.Http.Count == expectedSends, $"Gemini {webState} requests {extra} extra sends");
                using var packet = Body(f.Http.Last);
                var gemini = packet.RootElement.GetProperty("providers")[2];
                Check(gemini.GetProperty("webState").GetString() == webState && gemini.GetProperty("reading").GetString() == reading,
                    $"Gemini {webState} is included in the v3 envelope");
                return gemini.Clone();
            }

            Task ReadAgainAsync()
            {
                monitor.RequestSourceRefresh(QuotaProvider.Gemini);
                return monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            }

            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            monitor.SetMode(QuotaProvider.Gemini, QuotaSourceMode.Active);
            await f.Service.WaitForIdleAsync();
            Check(completions == 0 && f.Http.Count == 0, "initial off and a pending first read produce no standalone send");
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            await ExpectGeminiAsync("ok", "ok", 1);

            f.Time.Advance(TimeSpan.FromMinutes(1));
            await ReadAgainAsync();
            await f.Service.WaitForIdleAsync();
            Check(completions == 1 && f.Http.Count == 1 &&
                monitor.Snapshot().Single(s => s.Provider == QuotaProvider.Gemini).LastSuccessfulCheckUtc == CurrentReadTime(),
                "a fresh timestamp with unchanged Gemini rows and state produces no extra send");

            string changed = GeminiUsagePageTests.English.Replace("37% used", "38% used", StringComparison.Ordinal);
            reader.Page = new(GeminiUsagePage.Url, changed);
            await ReadAgainAsync();
            var changedUsage = await ExpectGeminiAsync("ok", "ok", 1);
            Check(changedUsage.GetProperty("rows")[0].GetProperty("usedPercent").GetDouble() == 38,
                "the standalone snapshot contains the changed usage");

            reader.Page = new(GeminiUsagePage.Url, changed.Replace("12:00 PM", "12:30 PM", StringComparison.Ordinal));
            await ReadAgainAsync();
            var changedReset = await ExpectGeminiAsync("ok", "ok", 1);
            Check(changedReset.GetProperty("rows")[0].GetProperty("resetsAtUtc").GetDateTimeOffset() ==
                changedUsage.GetProperty("rows")[0].GetProperty("resetsAtUtc").GetDateTimeOffset().AddMinutes(30),
                "a reset timestamp change alone is sent");

            foreach (var provider in new[] { QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Xai })
            {
                await monitor.RefreshSourceIfDueAsync(provider);
                var attached = await ExpectGeminiAsync("ok", "ok", 1);
                Check(attached.GetProperty("rows")[0].GetProperty("usedPercent").GetDouble() == 38 &&
                    attached.GetProperty("lastSuccessUtc").GetDateTimeOffset() == CurrentReadTime(),
                    $"{provider} sends once and includes the current Gemini reading");
            }

            reader.Page = new(GeminiUsagePage.Url, null);
            await ReadAgainAsync();
            var format = await ExpectGeminiAsync("formatChanged", "previous", 1);
            Check(format.GetProperty("rows").GetArrayLength() == 2 &&
                format.GetProperty("rows").EnumerateArray().All(r => r.GetProperty("isPrevious").GetBoolean()),
                "format failure preserves only previous web rows");
            await ReadAgainAsync();
            await ExpectGeminiAsync("formatChanged", "previous", 0);

            reader.Page = GeminiUsagePageLoad.LoadFailed;
            await ReadAgainAsync();
            var failed = await ExpectGeminiAsync("loadFailed", "previous", 1);
            Check(failed.GetProperty("rows").GetArrayLength() == 2, "load failure can carry previous web rows");

            reader.Page = new("https://gemini.google.com/app", null);
            await ReadAgainAsync();
            var login = await ExpectGeminiAsync("loginRequired", "none", 1);
            Check(login.GetProperty("rows").GetArrayLength() == 0 && login.GetProperty("lastSuccessUtc").ValueKind == JsonValueKind.Null &&
                login.GetProperty("nextCheckUtc").ValueKind == JsonValueKind.Null, "login-required clears previous rows and times");

            monitor.SetMode(QuotaProvider.Gemini, QuotaSourceMode.Off);
            var off = await ExpectGeminiAsync("off", "none", 1);
            Check(off.GetProperty("rows").GetArrayLength() == 0, "off or logout never sends previous Gemini rows");
            monitor.SetMode(QuotaProvider.Gemini, QuotaSourceMode.Off);
            await ExpectGeminiAsync("off", "none", 0);
        }

        foreach (bool enabled in new[] { true, false })
        {
            using var f = new Fixture(enabled);
            await f.Service.Initialization;
            using var monitor = new AccountQuotaMonitor(new Client(f.Time), utcNow: f.Time.GetUtcNow);
            using var bridge = new WindowsQuotaExportBridge(monitor, f.Service.Completed);
            foreach (var provider in new[] { QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Xai })
            {
                int before = f.Http.Count;
                await monitor.RefreshSourceIfDueAsync(provider);
                await f.Service.WaitForIdleAsync();
                Check(f.Http.Count == before + (enabled ? 1 : 0),
                    $"{provider} completion keeps the existing HTTP count when export is {(enabled ? "on" : "off")}");
            }
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            byte[] before = File.ReadAllBytes(f.SettingsPath);
            using (File.Open(f.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool rejected = false; try { f.Store.ReserveSequence(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { rejected = true; }
                Check(rejected, "locked settings reject reservation before network");
                f.Service.Completed(f.States); await f.Service.WaitForIdleAsync();
                Check(f.Service.Status.Failure == WindowsQuotaExportFailure.Settings && f.Service.Status.RetryAtUtc == f.Time.GetUtcNow().AddSeconds(30), "reservation failure is separate from HTTP and scheduled safely");
            }
            Check(File.ReadAllBytes(f.SettingsPath).SequenceEqual(before), "failed atomic replacement preserves previous file");
            Check(!Directory.EnumerateFiles(f.DirectoryPath, "*.tmp-*").Any(), "owned failed temporary file is removed");
            Check(f.Http.Count == 0, "failed reservation never transmits");
            f.Time.Advance(TimeSpan.FromSeconds(30)); f.Service.Tick(); await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1 && Seq(f.Http.Last) == 1, "released storage lock permits a durably reserved retry");
        }

        using (var f = new Fixture())
        {
            await f.Service.Initialization;
            byte[] before = File.ReadAllBytes(f.SettingsPath);
            using (File.Open(f.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Check(!await f.Service.SaveAsync(true, "https://quota.example.test", "SYNTHETIC-UNSAVED-TOKEN"), "failed OFF pre-save prevents token replacement");
            Check(f.Vault.Writes == 0 && File.ReadAllBytes(f.SettingsPath).SequenceEqual(before), "OFF pre-save failure leaves both old stores unchanged");
            Check(!f.Service.Status.Enabled && f.Http.Count == 0, "failed pre-save pauses this session without sending");
        }

        using (var f = new Fixture(false))
        {
            await f.Service.Initialization;
            File.WriteAllText(f.SettingsPath, "{invalid synthetic settings}");
            using var broken = new WindowsQuotaExportService(new WindowsQuotaExportSettingsStore(f.SettingsPath), f.Vault,
                new WindowsQuotaExportTransport(f.Vault, new Handler()), () => f.States, "0.0.0-synthetic", f.Time);
            await broken.Initialization; broken.Completed(f.States); broken.Tick(); await broken.WaitForIdleAsync();
            Check(!broken.Status.Ready && !broken.Status.Enabled && broken.Status.Failure == WindowsQuotaExportFailure.Settings, "invalid persisted identity fails closed without resetting source/seq");
            Check(File.ReadAllText(f.SettingsPath) == "{invalid synthetic settings}", "invalid file is not overwritten");
        }

        using (var handler = WindowsQuotaExportTransport.CreateHandler())
        {
            Check(!handler.AllowAutoRedirect && !handler.UseCookies && !handler.UseDefaultCredentials, "production handler redirect/cookie/credential guards");
            Check(handler.ServerCertificateCustomValidationCallback is null && handler.CheckCertificateRevocationList, "normal Windows certificate validation retained");
            Check(WindowsQuotaExportTransport.RequestTimeout == TimeSpan.FromSeconds(15), "production timeout remains 15 seconds");
        }
        foreach (string address in new[] { "http://quota.example.test", "https://user:secret@quota.example.test", "https://quota.example.test/path", "https://quota.example.test/?token=synthetic", "https://quota.example.test/#fragment", "not an address" })
        {
            bool rejected = false; try { WindowsQuotaExportSettingsStore.Endpoint(address); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid site address rejected before credential access");
        }
        using (var f = new Fixture(false))
        using (var transport = new WindowsQuotaExportTransport(f.Vault, f.Http, TimeSpan.FromMilliseconds(20)))
        {
            Check(!(await transport.SendAsync(new Uri("http://quota.example.test/api/quota"), [], default)).Retry && f.Vault.Reads == 0, "HTTP rejected without reading token");
            Check((await transport.SendAsync(new Uri("https://quota.example.test/api/quota"), new byte[WindowsQuotaExportSnapshot.MaximumBytes + 1], default)).Failure == WindowsQuotaExportFailure.Payload && f.Http.Count == 0, "1 MiB body guard precedes credential/network access");
            f.Http.Reply = async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new(HttpStatusCode.OK); };
            Check((await transport.SendAsync(new Uri("https://quota.example.test/api/quota"), [], default)).Failure == WindowsQuotaExportFailure.Timeout, "request deadline cancels a stalled server");
            var unread = new UnreadContent(); f.Http.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = unread });
            Check((await transport.SendAsync(new Uri("https://quota.example.test/api/quota"), [], default)).Succeeded && unread.Reads == 0, "response bodies are neither buffered nor inspected");
            f.Vault.Fail = true;
            Check((await transport.SendAsync(new Uri("https://quota.example.test/api/quota"), [], default)).Failure == WindowsQuotaExportFailure.Credential, "credential errors are generalized");
        }
        return count;
    }
}
