namespace AiBurgerClock;

internal static class WindowsApiCreditChecks
{
    private const string GoogleId = "000000-000000-000001";
    private const string GoogleEmpty = "Billing\nCredits\nCredit name\tStatus\tRemaining\tRemaining value\tOriginal value\tType\tCredit ID\tScope\tStart date\tEnd date\tCredit application type\nNo credits to display";

    private sealed class SyntheticReader : IApiCreditPageReader
    {
        internal int Calls { get; private set; }
        internal bool Fail { get; set; }
        internal bool LoginRequired { get; init; }

        public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script, CancellationToken token)
        {
            Calls++;
            if (LoginRequired) return Task.FromResult(new ApiCreditPageLoad(url, "Verify you are human"));
            if (Fail) return Task.FromResult(ApiCreditPageLoad.LoadFailed);
            if (provider == ApiCreditProvider.GoogleAi)
                return Task.FromResult(new ApiCreditPageLoad(url, GoogleEmpty));
            return Task.FromResult(new ApiCreditPageLoad(url, provider == ApiCreditProvider.OpenAI
                ? "Credit Grants\nUSD\nReceived\tState\tBalance\tExpires\nApr 01, 2035\tAvailable\tUS$8.00 / US$10.00\t-"
                : "Billing\nCredit balance\n$2.50"));
        }
    }

    private sealed class PendingReader : IApiCreditPageReader
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
            CancellationToken token)
        {
            Started.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            finally { Stopped.TrySetResult(); }
            return ApiCreditPageLoad.LoadFailed;
        }
    }

    private static async Task CheckDirectDisposeAsync(Control dispatcher, Action<bool, string> check)
    {
        using var fixture = new WindowsQuotaExportChecks.Fixture(false);
        var store = new UsageStore(Path.Combine(fixture.DirectoryPath, "direct-dispose.db"));
        await store.InitializeAsync();
        WindowsApiCredits.Save(Path.Combine(fixture.DirectoryPath, CreditSite.Claude.SettingsFile), new(Enabled: true));
        var reader = new PendingReader();
        using var host = new WindowsApiCredits(dispatcher, store, () => { }, reader);
        WindowsCreditExportBridge.Delivery? pending = null;
        int exports = 0;
        host.Export.Completed += delivery => { pending = delivery; exports++; };
        host.Start();
        host.Export.Off(ApiCreditProvider.OpenAI, notify: true);
        check(pending is { Revoked: false }, "an export is pending before direct disposal");
        check(host.Export.Refresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.None,
            "a synthetic credit read can start");
        await reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        host.Dispose();
        host.Dispose();
        await reader.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        host.Export.Off(ApiCreditProvider.OpenAI, notify: true);
        check(pending!.Revoked && exports == 1, "direct disposal revokes exports and ignores late actions");
        check(host.Export.Refresh(ApiCreditProvider.Claude) == ApiCreditRefreshBlockReason.Inactive,
            "a disposed host cannot restart a background read");
    }

    private sealed class DelayedDeleteStore(string path) : IApiCreditStore
    {
        internal readonly TaskCompletionSource Deleting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string DatabasePath => path;
        public Task<ApiCreditCache?> ReadCacheAsync(ApiCreditProvider provider, CancellationToken token) =>
            Task.FromResult<ApiCreditCache?>(null);
        public Task WriteCacheAsync(ApiCreditCache cache, CancellationToken token) => Task.CompletedTask;
        public Task<ApiCreditDailyCount?> ReadDailyCountAsync(ApiCreditProvider provider, CancellationToken token) =>
            Task.FromResult<ApiCreditDailyCount?>(null);
        public Task WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount count, CancellationToken token) =>
            Task.CompletedTask;
        public Task DeleteCacheAsync(ApiCreditProvider provider, CancellationToken token)
        {
            Deleting.TrySetResult();
            return Release.Task.WaitAsync(token);
        }
    }

    private static async Task CheckUnreadableSettingsAsync(Control dispatcher, Action<bool, string> check)
    {
        foreach (var site in CreditSite.Supported)
        foreach (bool locked in new[] { false, true })
        {
            string dir = Directory.CreateTempSubdirectory("abc-credit-settings-").FullName;
            try
            {
                var store = new UsageStore(Path.Combine(dir, "synthetic.db"));
                await store.InitializeAsync();
                var reader = new SyntheticReader();
                var warnings = new List<string>();
                string settings = Path.Combine(dir, site.SettingsFile);
                if (!locked) File.WriteAllText(settings, "{");
                else if (site == CreditSite.Google) WindowsApiCredits.SaveGoogle(settings, new(LogoutPending: true), null);
                else WindowsApiCredits.Save(settings, new(LogoutPending: true));
                byte[] original = File.ReadAllBytes(settings);
                string profile = Directory.CreateDirectory(Path.Combine(dir, site.Profile)).FullName;
                string marker = Path.Combine(profile, "synthetic");
                File.WriteAllText(marker, "");
                WindowsApiCredits host;
                using (locked ? File.Open(settings, FileMode.Open, FileAccess.Read, FileShare.None) : null)
                    host = new WindowsApiCredits(dispatcher, store, () => { }, reader, warnings.Add);
                try
                {
                    host.Start();
                    check(host.LoginBlocked(site.Provider) && CreditSite.Supported.Where(other => other != site)
                        .All(other => !host.LoginBlocked(other.Provider)), "only unreadable settings block login, missing files allow login");
                    check(warnings.Single().Contains("로그아웃한 뒤 다시 로그인해 주세요.") && File.Exists(marker) &&
                        File.ReadAllBytes(settings).SequenceEqual(original), "warn without automatically deleting an unreadable session");
                    using (File.OpenRead(settings))
                    {
                        try { await host.LogoutAsync(site.Provider); throw new InvalidOperationException("Expected locked settings."); }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                        check(host.LoginBlocked(site.Provider) && File.Exists(marker), "failed pending write keeps login blocked");
                    }
                    using (File.OpenRead(marker))
                    {
                        try { await host.LogoutAsync(site.Provider); throw new InvalidOperationException("Expected locked profile."); }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                        check(host.LoginBlocked(site.Provider) && (site == CreditSite.Google
                            ? WindowsApiCredits.LoadGoogle(settings).GoogleAi?.LogoutPending == true
                            : WindowsApiCredits.Load(settings).LogoutPending), "failed profile deletion keeps login blocked");
                    }
                    await host.LogoutAsync(site.Provider);
                    check(!host.LoginBlocked(site.Provider) && !Directory.Exists(profile) && reader.Calls == 0,
                        "explicit logout releases the unreadable session only after both cleanups");
                }
                finally { await host.StopAsync(); }
            }
            finally { Directory.Delete(dir, true); }
        }
    }

    private static async Task CheckProfileJunctionAsync(Control dispatcher, Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("abc-credit-junction-");
        string alias = Path.Combine(root.FullName, "alias");
        try
        {
            var target = root.CreateSubdirectory("target");
            string marker = Path.Combine(target.CreateSubdirectory(CreditSite.Claude.Profile).FullName, "synthetic");
            File.WriteAllText(marker, "keep");
            // Only fixed names inside a new temporary directory, no user paths in the command.
            using var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c mklink /J alias target")
            {
                WorkingDirectory = root.FullName, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            })!;
            await link.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            check(link.ExitCode == 0 && new DirectoryInfo(alias).ResolveLinkTarget(true)?.FullName == target.FullName,
                "profile junction resolves inside the synthetic directory");
            var store = new UsageStore(Path.Combine(alias, "synthetic.db"));
            await store.InitializeAsync();
            var host = new WindowsApiCredits(dispatcher, store, () => { }, new SyntheticReader());
            try
            {
                try { await host.LogoutAsync(ApiCreditProvider.Claude); throw new InvalidOperationException("Profile junction accepted"); }
                catch (IOException) { }
                check(File.ReadAllText(marker) == "keep" && WindowsApiCredits.Load(Path.Combine(target.FullName,
                    CreditSite.Claude.SettingsFile)).LogoutPending, "logout refuses an ancestor junction and preserves its target");
            }
            finally { await host.StopAsync(); }
        }
        finally
        {
            if (Directory.Exists(alias)) Directory.Delete(alias);
            root.Delete(recursive: true);
        }
    }

    private static async Task CheckDisabledLoginAsync(string directory, Action<bool, string> check)
    {
        foreach (var provider in new[] { ApiCreditProvider.Claude, ApiCreditProvider.OpenAI })
        foreach (bool cooldown in new[] { false, true })
        {
            string label = $"{provider} disabled login (cooldown={cooldown})";
            var now = new DateTimeOffset(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);
            var store = new UsageStore(Path.Combine(directory, $"{provider}-{cooldown}.db"));
            var reader = new SyntheticReader();
            using (var monitor = new ApiCreditMonitor(reader, store, utcNow: () => now))
            using (var bridge = new WindowsCreditExportBridge(monitor))
            {
                WindowsApiCredits.ActivateAfterLogin(monitor, provider);
                await monitor.RefreshProviderIfRequestedAsync(provider);
                bridge.Off(provider, notify: true);
                check(await store.ReadApiCreditCacheAsync(provider) is not null, label + " starts with a saved success");
                reader.Fail = true;
                if (!cooldown) now = now.AddMinutes(2);
                await WindowsApiCredits.PrepareLoginAsync(monitor, provider, googleAccountChanged: false, default);
                WindowsApiCredits.ActivateAfterLogin(monitor, provider);
                await monitor.RefreshProviderIfRequestedAsync(provider);
                var state = monitor.Snapshot().Single(s => s.Provider == provider);
                check(state.Reading is null && (cooldown
                    ? reader.Calls == 1 && state.DailyCountUsed == 1 && state.CooldownUntilUtc == now.AddSeconds(60)
                    : reader.Calls == 2 && state.DailyCountUsed == 2 && state.Failure is not null),
                    label + " preserves the count and cooldown even if the new login cannot read");
                await monitor.StopAsync();
            }

            var enabled = provider == ApiCreditProvider.Claude ? new ApiCreditSettings(Claude: new(true)) :
                new ApiCreditSettings(OpenAI: new(true));
            using var restart = new ApiCreditMonitor(reader, store, enabled, utcNow: () => now);
            await restart.RestoreCacheAsync(provider);
            var states = restart.Snapshot();
            var restored = states.Single(s => s.Provider == provider);
            check(restored.Reading is null && restored.LastSuccessfulCheckUtc is null &&
                restored.DailyCountUsed == (cooldown ? 1 : 2) && ApiCreditPanelModel.Section(states, now)!.Rows.Single().Bars.Count == 0,
                label + " restart cannot display the previous account's balance");
            var payload = ApiCreditExportContract.Serialize(states, Guid.NewGuid().ToString("D"), 1, now, "0.0.0-synthetic");
            var exported = ApiCreditExportContract.ParseEnvelope(payload).Providers.Single(p => p.Provider == provider.ToString());
            check(exported is { State: "none", TotalAvailable: null, Buckets.Length: 0 },
                label + " restart cannot export the previous account's balance");
            await restart.StopAsync();
        }
    }

    private static async Task CheckCreditOrderingAsync(Action<bool, string> check)
    {
        const string origin = "https://quota.example.test";
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        foreach (string scenario in new[] { "late callback", "credential read", "queued balance", "unchanged save", "account change", "origin change" })
        {
            using var f = new WindowsQuotaExportChecks.Fixture();
            using var monitor = new ApiCreditMonitor(new SyntheticReader(), utcNow: f.Time.GetUtcNow);
            using var bridge = new WindowsCreditExportBridge(monitor);
            await f.Service.Initialization;
            check(await f.Service.SaveAsync(true, origin, null, creditsEnabled: true), "enable credit delivery");
            WindowsApiCredits.ActivateAfterLogin(monitor, provider);
            await monitor.RefreshProviderIfRequestedAsync(provider);
            if (scenario == "account change")
            {
                WindowsApiCredits.ActivateAfterLogin(monitor, ApiCreditProvider.GoogleAi, GoogleId);
                await monitor.RefreshProviderIfRequestedAsync(ApiCreditProvider.GoogleAi);
            }
            async Task Read()
            {
                f.Time.Advance(TimeSpan.FromMinutes(2));
                check(bridge.Refresh(provider) == ApiCreditRefreshBlockReason.None, "manual credit read accepted");
                await monitor.RefreshProviderIfRequestedAsync(provider);
            }

            bool interrupt = scenario == "late callback";
            bridge.Completed += _ =>
            {
                // Interleave Off between taking the active snapshot and handing it to the sender.
                if (!interrupt) return;
                interrupt = false;
                bridge.Off(provider, notify: true);
            };
            bridge.Completed += f.Service.CreditsCompleted;
            if (scenario == "origin change")
            {
                var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                f.Vault.BeforeRead = () =>
                {
                    f.Vault.BeforeRead = null;
                    reading.TrySetResult();
                    release.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                };
                try
                {
                    await Read();
                    await reading.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    check(await f.Service.SaveAsync(true, origin + ":8443", "SYNTHETIC-ROTATED-TOKEN", creditsEnabled: true),
                        "rotate credit destination during credential read");
                }
                finally { release.TrySetResult(); }
                await f.Service.WaitForIdleAsync();
                check(f.Http.Count == 0 && f.Service.Status.CreditSuccess is null,
                    "old credit destination receives nothing and cannot set the new delivery result");
                await Read();
                await f.Service.WaitForIdleAsync();
                check(f.Http.Count == 1 && f.Http.Last.Uri == ApiCreditExportContract.Endpoint(origin + ":8443") &&
                    f.Service.Status.CreditSuccess == true, "only the next credit request uses the replacement destination");
                continue;
            }
            bool beforeDispatch = scenario is "late callback" or "credential read";
            if (beforeDispatch)
            {
                if (scenario == "credential read")
                    f.Vault.BeforeRead = () =>
                    {
                        f.Vault.BeforeRead = null;
                        bridge.Off(provider, notify: true);
                    };
                await Read();
            }
            else
            {
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                f.Http.Reply = async (index, _) =>
                {
                    started.TrySetResult();
                    if (index == 0) await release.Task;
                    return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
                };
                try
                {
                    await Read();
                    await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    if (scenario == "queued balance") await Read();
                    bridge.Off(provider, notify: true);
                    if (scenario == "account change") bridge.Off(ApiCreditProvider.GoogleAi, notify: false);
                    if (scenario == "unchanged save")
                        check(await f.Service.SaveAsync(true, origin + "/", null, creditsEnabled: true), "save equivalent settings");
                }
                finally { release.TrySetResult(); }
            }
            await f.Service.WaitForIdleAsync();
            check(f.Http.Count == (beforeDispatch ? 1 : 2) &&
                  ApiCreditExportContract.ParseEnvelope(f.Http.Last.Body).Providers.All(p => p.State == "off" && p.Buckets.Length == 0),
                $"off is final and stale balances are discarded after {scenario}");
        }
    }

    private static async Task CheckHiddenReadsAsync(Action<bool, string> check)
    {
        // Stand in for native creation that outlives its caller's cancellation.
        var close = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var first = new CancellationTokenSource();
        var active = WindowsWebProfile.ReadHiddenAsync(_ => close.Task, Timeout.InfiniteTimeSpan, first.Token);
        first.Cancel();
        try { await active; }
        catch (OperationCanceledException) when (first.IsCancellationRequested) { }
        check(active.IsCanceled, "the caller can leave before the native controller closes");

        using var waiting = new CancellationTokenSource();
        bool started = false;
        Task<int> UnexpectedRead(CancellationToken _)
        {
            started = true;
            return Task.FromResult(0);
        }
        var cancelled = WindowsWebProfile.ReadHiddenAsync(UnexpectedRead, Timeout.InfiniteTimeSpan, waiting.Token);
        waiting.Cancel();
        try { await cancelled; }
        catch (OperationCanceledException) when (waiting.IsCancellationRequested) { }
        check(cancelled.IsCanceled && !started, "cancelled queue entries never create a view");

        var budget = TimeSpan.FromMilliseconds(50);
        var expired = WindowsWebProfile.ReadHiddenAsync(UnexpectedRead, budget, CancellationToken.None, queueTimeout: TimeSpan.Zero);
        try { await expired; }
        catch (TimeoutException) { }
        check(expired.IsFaulted && !started, "a queue deadline fails without creating a view");

        var queued = WindowsWebProfile.ReadHiddenAsync(token => Task.FromResult(!token.IsCancellationRequested),
            budget, CancellationToken.None);
        await Task.Delay(budget * 2);
        check(!queued.IsCompleted, "no overlapping native creation and no view timeout while queued");
        close.SetResult(0);
        check(await queued.WaitAsync(TimeSpan.FromSeconds(3)), "the admitted view gets a fresh timeout");

        // A controller that ignores cancellation must not keep the global queue blocked.
        var stuck = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var timedOut = WindowsWebProfile.ReadHiddenAsync(_ => stuck.Task, budget, CancellationToken.None);
            var next = WindowsWebProfile.ReadHiddenAsync(_ => Task.FromResult(true), budget, CancellationToken.None);
            try { await timedOut.WaitAsync(TimeSpan.FromSeconds(3)); }
            catch (OperationCanceledException) when (timedOut.IsCanceled) { }
            check(timedOut.IsCanceled && !stuck.Task.IsCompleted, "a stalled native creation times out");
            check(await next.WaitAsync(TimeSpan.FromSeconds(5)) && !stuck.Task.IsCompleted,
                "another provider proceeds despite stalled native creation");
        }
        finally { stuck.TrySetResult(0); }

        var billing = CreditSite.Claude.Parse(await new SyntheticReader().LoadAsync(
            ApiCreditProvider.Claude, ApiCreditPages.ClaudeUrl, "", default));
        foreach (string text in new[] { "Just a moment...", "Sign in" })
        {
            var wall = CreditSite.Claude.Parse(new(ApiCreditPages.ClaudeUrl, text));
            check(wall.Failure?.Kind == ApiCreditFailureKind.LoginRequired, $"{text} initially requires login");
            bool finished = false;
            for (int ms = 500; ms < 4000 && !finished; ms += 500)
                finished = WindowsCreditWeb.HiddenReadComplete(wall, ms);
            check(!finished && billing.IsSuccess && WindowsCreditWeb.HiddenReadComplete(billing, 4000),
                $"accept billing after four seconds of {text}");
            check(!WindowsCreditWeb.HiddenReadComplete(wall, 11999) && WindowsCreditWeb.HiddenReadComplete(wall, 12000),
                $"wait the full twelve seconds for persistent {text}");
        }
        var loading = CreditSite.Claude.Parse(new(ApiCreditPages.ClaudeUrl, "Billing"));
        check(!WindowsCreditWeb.HiddenReadComplete(loading, 11999) && WindowsCreditWeb.HiddenReadComplete(loading, 12000),
            "keep the full wait for incomplete billing data");

        const string valid = """{"language":"en","tier":"test","banner":"","components":[],"incidents":[]}""";
        int calls = 0;
        var page = await WindowsAiStudioStatusReader.ReadDomAsync(() => true,
            () => Task.FromResult(++calls == 1 ? "null" : valid), default);
        check(page?.Tier == "test" && calls == 2, "AI Studio waits for a rendered page");
        bool allowed = true;
        page = await WindowsAiStudioStatusReader.ReadDomAsync(() => allowed, () =>
        {
            allowed = false;
            return Task.FromResult(valid);
        }, default);
        check(page is null, "discard a script result after navigation");
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        page = await WindowsAiStudioStatusReader.ReadDomAsync(() => true, () => pending.Task, default, budget)
            .WaitAsync(TimeSpan.FromSeconds(3));
        check(page is null && !pending.Task.IsCompleted, "the AI Studio DOM deadline includes a pending script");
    }

    private static void CheckAiStudioDispatch(Control dispatcher, Action<bool, string> check)
    {
        _ = dispatcher.Handle;
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = WindowsWebProfile.ReadHiddenAsync(_ => release.Task, Timeout.InfiniteTimeSpan, default);
        try
        {
            // The disposed guard proves we reached ReadOnUiAsync without creating a WebView.
            var studio = new WindowsAiStudioStatusReader(dispatcher, Path.GetTempPath());
            studio.Dispose();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var read = studio.ReadAsync(deadline.Token);
            SpinWait.SpinUntil(() =>
            {
                Application.DoEvents();
                return read.IsCompleted || deadline.IsCancellationRequested;
            }, TimeSpan.FromSeconds(5));
            check(!held.IsCompleted && read.Exception?.GetBaseException() is ObjectDisposedException error &&
                error.ObjectName == typeof(WindowsAiStudioStatusReader).FullName,
                "AI Studio reaches its UI reader while another hidden provider holds the queue");
        }
        finally
        {
            release.SetResult(true);
            held.GetAwaiter().GetResult();
        }
    }

    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            count++;
        }

        await CheckCreditOrderingAsync(Check);
        await CheckHiddenReadsAsync(Check);
        using (var f = new WindowsQuotaExportChecks.Fixture())
        using (var monitor = new ApiCreditMonitor(new SyntheticReader(), utcNow: f.Time.GetUtcNow))
        {
            const ApiCreditProvider provider = ApiCreditProvider.Claude;
            const string origin = "https://quota.example.test";
            using var bridge = new WindowsCreditExportBridge(monitor);
            bridge.Completed += f.Service.CreditsCompleted;
            await f.Service.Initialization;
            bridge.Off(provider, notify: true);
            await f.Service.WaitForIdleAsync();
            Check(!f.Service.Status.CreditsEnabled && f.Http.Count == 0 && f.Vault.Reads == 0, "credit export defaults off");
            Check(await f.Service.SaveAsync(true, origin, null, creditsEnabled: true), "explicit credit opt-in");
            bridge.Off(provider, notify: false);
            WindowsApiCredits.ActivateAfterLogin(monitor, provider);
            await monitor.RefreshProviderIfRequestedAsync(provider);
            Check(bridge.Refresh(provider) == ApiCreditRefreshBlockReason.Cooldown, "blocked refresh");
            await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 0, "no export on save, cleanup, login read or cooldown");
            f.Time.Advance(TimeSpan.FromMinutes(2));
            Check(bridge.Refresh(provider) == ApiCreditRefreshBlockReason.None, "manual credit refresh accepted");
            await monitor.RefreshProviderIfRequestedAsync(provider);
            await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 1 && f.Http.Last.Uri == ApiCreditExportContract.Endpoint(origin) &&
                f.Http.Last.Header == "Bearer " + WindowsQuotaExportChecks.Credentials.SyntheticToken &&
                f.Http.Last.Body.AsSpan().SequenceEqual(ApiCreditExportContract.Serialize(monitor.Snapshot(),
                    f.Store.Load().SourceId, 1, f.Time.GetUtcNow(), "0.0.0-synthetic")), "one exact manual v1 PUT");
            bridge.Off(provider, notify: true);
            bridge.Off(provider, notify: true);
            await f.Service.WaitForIdleAsync();
            var final = ApiCreditExportContract.ParseEnvelope(f.Http.Last.Body);
            Check(f.Http.Count == 3 && final.Seq == 3 && final.Providers.All(p => p.State == "off" && p.Buckets.Length == 0),
                "turn off and logout each send a cleared snapshot");
            var saved = new WindowsQuotaExportSettingsStore(f.SettingsPath).Load();
            Check(saved.CreditsEnabled && saved.CreditSeq == 3 && saved.Seq == 0, "independent durable credit sequence");
            f.Time.Advance(WindowsQuotaExportService.HeartbeatInterval);
            f.Service.Tick();
            await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 4 && f.Http.Last.Uri.AbsolutePath == "/api/quota" && f.Store.Load().Seq == 1,
                "heartbeat only sends quota");
            await f.Service.SaveAsync(false, origin, null, creditsEnabled: true);
            bridge.Off(provider, notify: true);
            await f.Service.WaitForIdleAsync();
            Check(f.Http.Count == 4 && !f.Store.Load().CreditsEnabled, "master off clears credit consent");
            await monitor.StopAsync();
        }

        const string billing = ApiCreditPages.ClaudeUrl;
        Check(CreditSite.Claude.Parse(new(billing, "Billing\nCredit balance\n$2.50")).IsSuccess, "billing parsed");
        foreach (string? text in new[] { null, "Sign in", "Verify you are human", "Billing\nAccess denied" })
            Check(!CreditSite.Claude.Parse(new(billing, text)).IsSuccess, "billing address alone never signs in");
        Check(!CreditSite.Claude.IsReturnPage("https://platform.claude.com/check-email"), "wait for the mail link");
        Check(!CreditSite.Claude.IsReturnPage("https://platform.claude.com/enter-code"), "wait for pasted code");
        Check(!CreditSite.Claude.IsReturnPage(billing), "billing stays open");
        Check(!CreditSite.Claude.IsReturnPage("https://platform.claude.com/login"), "login stays open");
        Check(!CreditSite.Claude.IsReturnPage("https://platform.claude.com/auth/callback"), "auth stays open");
        Check(!CreditSite.Claude.IsReturnPage("https://platform.claude.com.example.org/"), "untrusted origin");
        Check(CreditSite.Claude.IsReturnPage("https://platform.claude.com/dashboard"), "return to console");
        Check(CreditSite.Claude.Profile != WindowsGeminiWebSession.ProfileName, "independent profiles");

        Check(CreditSite.Claude.Profile == "ClaudeApiCreditWeb" &&
            CreditSite.Claude.SettingsFile == "claude-api-credit-settings.json", "Claude paths remain compatible");
        Check(CreditSite.OpenAI.IsReturnPage("https://platform.openai.com/dashboard") &&
            !CreditSite.OpenAI.IsReturnPage("https://platform.openai.com/login") &&
            !CreditSite.OpenAI.IsReturnPage(ApiCreditPages.OpenAiUrl), "OpenAI console return guard");
        var googleSite = CreditSite.Google.ForAccount($"https://console.cloud.google.com/billing/{GoogleId}/overview")!;
        Check(googleSite.AccountId == GoogleId && googleSite.Url == ApiCreditPages.GoogleBillingUrl(GoogleId) &&
            googleSite.Parse(new(googleSite.Url, GoogleEmpty)).IsSuccess, "selected account opens its credits page");
        Check(CreditSite.Google.ForAccount(ApiCreditPages.GoogleBillingHomeUrl) is null &&
            CreditSite.Google.ForAccount($"https://example.org/billing/{GoogleId}") is null &&
            CreditSite.Google.ReadBilling == "null", "no reading on the account picker or other hosts");
        Check(!googleSite.Parse(new(ApiCreditPages.GoogleBillingUrl("000000-000000-000002"), GoogleEmpty)).IsSuccess,
            "wrong billing account rejected");
        foreach (var site in new[] { CreditSite.Claude, CreditSite.OpenAI, googleSite })
        {
            var other = site == CreditSite.Claude ? CreditSite.OpenAI : CreditSite.Claude;
            var uri = new Uri(site.Url);
            Check(site.ReadBilling.Contains("'" + uri.GetLeftPart(UriPartial.Authority) + "'") &&
                site.ReadBilling.Contains("'" + uri.AbsolutePath + "'") &&
                !site.ReadBilling.Contains(new Uri(other.Url).Host), "script restricted to its own billing page");
            Check(!site.IsReturnPage(other.Url) && !site.Parse(new(other.Url, "Sign in")).IsSuccess,
                "other provider cannot complete login");
        }

        string dir = Directory.CreateTempSubdirectory("abc-credit-checks-").FullName;
        try
        {
            await CheckDisabledLoginAsync(dir, Check);
            await CheckDelayedLoginMenuAsync(dir, Check);
            string path = Path.Combine(dir, "settings.json");
            Check(WindowsApiCredits.Load(path) == new ApiCreditProviderSettings(), "default off");
            WindowsApiCredits.Save(path, new(Enabled: true));
            Check(WindowsApiCredits.Load(path).Enabled, "restart enabled");
            const ApiCreditProvider claude = ApiCreditProvider.Claude;
            var reader = new SyntheticReader();
            var now = new DateTimeOffset(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);
            var store = new UsageStore(Path.Combine(dir, "synthetic.db"));
            await store.InitializeAsync();
            var enabled = new ApiCreditSettings(Claude: WindowsApiCredits.Load(path));
            using (var monitor = new ApiCreditMonitor(reader, store, enabled, utcNow: () => now))
            {
                await monitor.RestoreCacheAsync(claude);
                await monitor.RefreshProviderIfRequestedAsync(claude);
                Check(reader.Calls == 0, "enabled startup does not request a read before login");
                monitor.SetProviderOff(claude);
                WindowsApiCredits.ActivateAfterLogin(monitor, claude);
                await monitor.RefreshProviderIfRequestedAsync(claude);
                var row = ApiCreditPanelModel.Section(monitor.Snapshot(), now)!.Rows.Single();
                Check(reader.Calls == 1 && row.ValueText.Contains("$2.50"), "login reads once and displays the result");
                Check(row.Refresh.DailyCountUsed == 1 && row.Refresh.CooldownRemainingSeconds == 60,
                    "login read counts and starts cooldown");
                monitor.SetProviderOff(claude);
                WindowsApiCredits.ActivateAfterLogin(monitor, claude);
                await monitor.RefreshProviderIfRequestedAsync(claude);
                now = now.AddMinutes(2);
                await monitor.RefreshProviderIfRequestedAsync(claude);
                Check(reader.Calls == 1, "cooldown blocks another login read without a deferred retry");
                await monitor.StopAsync();
            }
            using (var restart = new ApiCreditMonitor(reader, store, enabled, utcNow: () => now))
            {
                await restart.RestoreCacheAsync(claude);
                await restart.RefreshProviderIfRequestedAsync(claude);
                Check(reader.Calls == 1 && restart.Snapshot().Single(s => s.Provider == claude).IsPrevious,
                    "restart restores cache without a new read");
                await restart.StopAsync();
            }
            await store.WriteApiCreditDailyCountAsync(claude, new(UsageStore.ApiCreditDailyCountVersion,
                ApiCreditMonitor.KstDateKey(now), ApiCreditMonitor.DailyRefreshLimit));
            using (var capped = new ApiCreditMonitor(reader, store, utcNow: () => now))
            {
                WindowsApiCredits.ActivateAfterLogin(capped, claude);
                await capped.RefreshProviderIfRequestedAsync(claude);
                var row = ApiCreditPanelModel.Section(capped.Snapshot(), now)!.Rows.Single();
                Check(reader.Calls == 1 && row.Refresh.Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
                    row.Detail.Contains(ApiCreditPanelModel.RefreshBlockMessage(row.Refresh)),
                    "daily cap keeps login active, skips the read and displays the shared limit message");
                await capped.StopAsync();
            }
            const ApiCreditProvider openAi = ApiCreditProvider.OpenAI;
            using (var both = new ApiCreditMonitor(reader, store, enabled, utcNow: () => now))
            {
                await both.RestoreCacheAsync(claude);
                WindowsApiCredits.ActivateAfterLogin(both, openAi);
                await both.RefreshProviderIfRequestedAsync(openAi);
                var rows = ApiCreditPanelModel.Section(both.Snapshot(), now)!.Rows;
                Check(reader.Calls == 2 && rows.Count == 2 && rows[0].Provider == claude && rows[1].Provider == openAi &&
                    rows[1].ValueText.Contains("$8.00"), "OpenAI reads once beside restored Claude");
                string name = ProviderNames.ApiCredit(ApiCreditProvider.OpenAI);
                Check(rows[1].NameText == name && rows[1].Text.StartsWith(name, StringComparison.Ordinal) &&
                    rows[1].Detail.StartsWith(name, StringComparison.Ordinal), "OpenAI row and detail use the shared name");
                Check(rows[0].Refresh.Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
                    rows[1].Refresh is { DailyCountUsed: 1, CooldownRemainingSeconds: 60 },
                    "Claude daily cap and OpenAI cooldown are independent");
                Check(both.RequestProviderRefresh(openAi) == ApiCreditRefreshBlockReason.Cooldown,
                    "OpenAI manual refresh respects login cooldown");
                await both.StopAsync();
            }
            const ApiCreditProvider google = ApiCreditProvider.GoogleAi;
            string googlePath = Path.Combine(dir, CreditSite.Google.SettingsFile);
            WindowsApiCredits.SaveGoogle(googlePath, new(Enabled: true), GoogleId);
            var saved = WindowsApiCredits.LoadGoogle(googlePath);
            Check(saved.GoogleAi?.Enabled == true && saved.GoogleBillingAccountId == GoogleId &&
                !saved.ToString().Contains(GoogleId), "local account selection round trip and redaction");
            var googleReader = new SyntheticReader();
            using (var login = new ApiCreditMonitor(googleReader, store, utcNow: () => now))
            {
                WindowsApiCredits.ActivateAfterLogin(login, google, GoogleId);
                await login.RefreshProviderIfRequestedAsync(google);
                var row = ApiCreditPanelModel.Section(login.Snapshot(), now)!.Rows.Single();
                Check(googleReader.Calls == 1 && row.NameText == "Google AI" &&
                    row.Refresh is { DailyCountUsed: 1, CooldownRemainingSeconds: 60, DailyLimit: ApiCreditMonitor.DailyRefreshLimit },
                    "Google login consumes one independent lookup");
                Check(login.RequestProviderRefresh(google) == ApiCreditRefreshBlockReason.Cooldown, "Google cooldown");
                await login.StopAsync();
            }
            using (var restored = new ApiCreditMonitor(googleReader, store, saved, utcNow: () => now))
            {
                await restored.RestoreCacheAsync(google);
                await restored.RefreshProviderIfRequestedAsync(google);
                Check(googleReader.Calls == 1 && restored.HasGoogleBillingAccountId &&
                    restored.Snapshot().Single(s => s.Provider == google).IsPrevious, "Google restart restores without reading");
                await restored.StopAsync();
            }
            foreach (bool failCache in new[] { true, false })
            {
                WindowsApiCredits.Save(path, new(LogoutPending: true));
                bool attempted = false;
                try
                {
                    await WindowsApiCredits.CleanAsync(
                        () => failCache ? Task.FromException(new IOException()) : Task.CompletedTask,
                        () => { attempted = true; return failCache ? Task.CompletedTask : Task.FromException(new IOException()); });
                    throw new InvalidOperationException("logout failure ignored");
                }
                catch (IOException) { }
                Check(attempted && WindowsApiCredits.Load(path).LogoutPending, "profile attempted and pending retained");
            }
            Check(Directory.GetFiles(dir, "settings.json*").Length == 1, "atomic save leaves no temporary files");
        }
        finally { Directory.Delete(dir, true); }
        // Exercise the native controls without opening a window or starting the tray application.
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var dispatcher = new Control();
                Task.Run(() => CheckUnreadableSettingsAsync(dispatcher, Check)).GetAwaiter().GetResult();
                Task.Run(() => CheckProfileJunctionAsync(dispatcher, Check)).GetAwaiter().GetResult();
                Task.Run(() => CheckDirectDisposeAsync(dispatcher, Check)).GetAwaiter().GetResult();
                CheckLoginMenu(dispatcher, Check);
                CheckCreditBars(Check);
                CheckAiStudioDispatch(dispatcher, Check);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException("Credit settings or bars", error);
        return count;
    }

    // The panel reports Busy while IsRefreshing is true, before it can report Cooldown.
    private static bool LoginMenuReady(ApiCreditRowText? row) =>
        row?.ValueText.StartsWith(ApiCreditPanelModel.LoginRequiredValue) == true &&
        row.Refresh is { Reason: ApiCreditRefreshBlockReason.Cooldown, CooldownRemainingSeconds: > 0 };

    private static async Task CheckDelayedLoginMenuAsync(string dir, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        var now = new DateTimeOffset(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);
        var store = new DelayedDeleteStore(Path.Combine(dir, "delayed-delete.db"));
        using var monitor = new ApiCreditMonitor(new SyntheticReader { LoginRequired = true }, store,
            new ApiCreditSettings(Claude: new(Enabled: true)), utcNow: () => now);
        monitor.RequestProviderRefresh(provider);
        var refresh = monitor.RefreshProviderIfRequestedAsync(provider);
        try
        {
            await store.Deleting.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var states = monitor.Snapshot();
            var row = ApiCreditPanelModel.Section(states, now)!.Rows.Single();
            check(states.Single(s => s.Provider == provider).IsRefreshing &&
                row.ValueText.StartsWith(ApiCreditPanelModel.LoginRequiredValue) &&
                row.Refresh is { Reason: ApiCreditRefreshBlockReason.Busy, CooldownRemainingSeconds: 0 },
                "login required is visible while credit cache deletion is pending");
            check(!LoginMenuReady(row), "login menu check must wait for cache deletion and cooldown");
        }
        finally
        {
            store.Release.TrySetResult();
            await refresh.WaitAsync(TimeSpan.FromSeconds(5));
        }
        var finished = monitor.Snapshot();
        var ready = ApiCreditPanelModel.Section(finished, now)!.Rows.Single();
        check(!finished.Single(s => s.Provider == provider).IsRefreshing && LoginMenuReady(ready) &&
            ready.Refresh.CooldownRemainingSeconds == 60,
            "login menu check is ready after cache deletion and cooldown start");
        await monitor.StopAsync();
    }

    private static void CheckLoginMenu(Control dispatcher, Action<bool, string> check)
    {
        const ApiCreditProvider provider = ApiCreditProvider.Claude;
        var dir = Directory.CreateTempSubdirectory("abc-credit-menu-");
        try
        {
            var store = new UsageStore(Path.Combine(dir.FullName, "synthetic.db"));
            WindowsApiCredits.Save(Path.Combine(dir.FullName, CreditSite.Claude.SettingsFile), new(Enabled: true));
            File.WriteAllText(Path.Combine(dir.FullName, CreditSite.OpenAI.SettingsFile), "{");
            var host = new WindowsApiCredits(dispatcher, store, () => { }, new SyntheticReader { LoginRequired = true }, _ => { });
            try
            {
                host.Start();
                bool LoginEnabled(ApiCreditProvider source)
                {
                    using var menu = host.CreateMenu(dispatcher, source);
                    // Exercise DropDownOpening, cancelling display before a native popup appears.
                    menu.DropDown.Opening += (_, e) => e.Cancel = true;
                    menu.ShowDropDown();
                    return menu.DropDownItems.Cast<ToolStripItem>().Single(item => item.Text == ApiCreditMenuText.LoginLabel).Enabled;
                }
                check(!LoginEnabled(provider), "active credit login menu stays disabled");
                check(!LoginEnabled(ApiCreditProvider.OpenAI), "unreadable settings disable the login menu");
                check(host.Refresh(provider) == "" && SpinWait.SpinUntil(() =>
                    LoginMenuReady(host.Section?.Rows.Single()),
                    TimeSpan.FromSeconds(5)), "synthetic login-required read finishes and starts cooldown");
                check(LoginEnabled(provider) && host.Section?.Rows.Single().Refresh.CooldownRemainingSeconds > 0,
                    "login required enables the actual credit login menu during cooldown");
                string marker = Path.Combine(dir.CreateSubdirectory(CreditSite.Claude.Profile).FullName, "synthetic");
                using (File.Create(marker))
                {
                    try { Task.Run(() => host.LogoutAsync(provider)).GetAwaiter().GetResult(); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                    check(host.LoginBlocked(provider) && !LoginEnabled(provider), "unfinished logout disables the login menu");
                }
            }
            finally { Task.Run(host.StopAsync).GetAwaiter().GetResult(); }
        }
        finally { dir.Delete(recursive: true); }
    }

    private static void CheckCreditBars(Action<bool, string> check)
    {
        var now = new DateTimeOffset(2035, 4, 1, 0, 0, 0, TimeSpan.Zero);
        using var view = new AccountQuotaView { Size = new Size(342, 214) };
        var first = new ApiCreditBucket(ApiCreditBucketKind.Promotional, "USD", 5, 10,
            now.AddDays(3), new string('A', 100), now.AddDays(-1));
        var second = first with { Name = null };
        ApiCreditState State(ApiCreditProvider provider, params ApiCreditBucket[] buckets) =>
            new(provider, ApiCreditSourceMode.Active, new(provider, null, "USD",
                buckets.Sum(b => b.RemainingAmount), buckets, buckets.Min(b => b.ExpiresAtUtc)), now, now);
        Control Render(params ApiCreditState[] states)
        {
            view.UpdateQuotas([], now, credits: ApiCreditPanelModel.Section(states, now));
            var box = view.Controls["ApiCreditBox"]!;
            int bottom = 0;
            foreach (Control child in box.Controls)
            {
                check(child.Top >= bottom && child.Bottom <= box.Height && child.Right <= box.ClientSize.Width,
                    "credit controls fit without overlap");
                bottom = child.Bottom;
            }
            return box;
        }

        const ApiCreditProvider google = ApiCreditProvider.GoogleAi;
        var two = State(google, first, first with { GrantedAmount = 30, RemainingAmount = 15,
            GrantedAtUtc = now.AddDays(-3) }, second);
        var box = Render(two);
        int height = box.Height, scroll = view.AutoScrollMinSize.Height;
        var bars = box.Controls.OfType<QuotaBalanceBar>().ToArray();
        check(bars.Length == 2 && bars[0].UsedPercent == 50 && bars[0].ElapsedPercent == 43.75 &&
            bars[0].FillColor == QuotaBalanceBar.ProviderColor(QuotaProvider.Gemini), "grouped Google credit pacing");
        var label = box.Controls.OfType<AccountQuotaView.RowLabel>().First();
        using var image = new Bitmap(label.Width, label.Height);
        using var graphics = Graphics.FromImage(image);
        label.DrawRow(graphics, label.DeviceDpi);
        check(label.ValueText!.Contains("(2건)") && label.VisibleName.Length < first.Name!.Length &&
            label.NameBounds.Right <= label.ValueBounds.Left, "credit name yields to grouped amount");
        box = Render(two with { IsPrevious = true });
        check(box.Controls.OfType<QuotaBalanceBar>().All(b => b.FillColor == Color.Gray && b.ElapsedPercent is null),
            "previous credit bars have no marker");
        box = Render(State(google, second));
        check(box.Controls.OfType<QuotaBalanceBar>().Single().ElapsedPercent == 25 &&
            box.Height < height && view.AutoScrollMinSize.Height < scroll, "two credit bars shrink to one");
        height = box.Height;
        scroll = view.AutoScrollMinSize.Height;
        box = Render(State(google, second with { ExpiresAtUtc = now.AddMinutes(-1) }));
        check(!box.Controls.OfType<QuotaBalanceBar>().Any() && box.Height < height &&
            view.AutoScrollMinSize.Height < scroll && box.Controls.OfType<Label>().Last().Text.Contains(
                ApiCreditPanelModel.ExpiredItemValue), "expired credits shrink to summary only");
        box = Render(two);
        check(box.Height > height && view.AutoScrollMinSize.Height > scroll, "credit bars grow again");
        box = Render(State(ApiCreditProvider.Claude, second, second, second, second),
            State(ApiCreditProvider.OpenAI, second));
        bars = box.Controls.OfType<QuotaBalanceBar>().ToArray();
        check(bars.Length == 4 && bars[0].FillColor == QuotaBalanceBar.ProviderColor(QuotaProvider.Claude) &&
            bars[3].FillColor == QuotaBalanceBar.ProviderColor(QuotaProvider.Codex) &&
            box.Controls.OfType<Label>().Any(l => l.Text == ApiCreditPanelModel.FormatOverflowText(1)),
            "four grants show three bars plus overflow before next provider");
    }

    internal static async Task CheckUiAsync(Control dispatcher, UsageStore store, Action<bool, string> check)
    {
        var reader = new SyntheticReader();
        var host = new WindowsApiCredits(dispatcher, store, () => { }, reader);
        try
        {
            host.Start();
            foreach (var site in CreditSite.Supported)
            {
                using var menu = host.CreateMenu(dispatcher, site.Provider);
                check(menu.Text == $"API 크레딧 · {ProviderNames.ApiCredit(site.Provider)}" && menu.DropDownItems.Cast<ToolStripItem>()
                    .Select(i => i.Text).SequenceEqual(new[] { "지금 조회", "로그인…", "끄기", "로그아웃" }),
                    $"{site.Provider} credit menu order");
                check(host.Section is null && host.Refresh(site.Provider) == ApiCreditPanelModel.RefreshBlockMessage(
                    new(false, ApiCreditRefreshBlockReason.Inactive)), $"{site.Provider} starts off without a read");
            }
            using var panel = new AccountQuotaView { Size = new Size(342, 214) };
            var now = DateTimeOffset.UtcNow;
            var states = CreditSite.Supported.Select(site => new ApiCreditState(site.Provider, ApiCreditSourceMode.Active,
                CooldownUntilUtc: now.AddSeconds(60))).ToArray();
            panel.UpdateQuotas([], now, credits: ApiCreditPanelModel.Section(states, now));
            var box = panel.Controls["ApiCreditBox"]!;
            var labels = box.Controls.OfType<Label>().Skip(1).ToArray();
            check(labels.Length == 3 && labels[0].Bottom <= labels[1].Top &&
                labels[1].Bottom <= labels[2].Top && labels[2].Bottom <= box.Height,
                "Three credit rows fit without overlap");
            for (int i = 0; i < states.Length; i++)
                check(labels[i].Text.StartsWith(ProviderNames.ApiCredit(states[i].Provider), StringComparison.Ordinal) &&
                    labels[i].AccessibleDescription!.StartsWith(ProviderNames.ApiCredit(states[i].Provider), StringComparison.Ordinal) &&
                    labels[i].AccessibleDescription!.Contains("잠시 후 다시 조회 가능"), "Provider credit label and cooldown");
            panel.UpdateQuotas([], now, credits: ApiCreditPanelModel.Section([states[1]], now));
            check(panel.Controls["ApiCreditBox"]!.Controls.OfType<Label>().Skip(1).Single().Text.StartsWith(ProviderNames.ApiCredit(ApiCreditProvider.OpenAI), StringComparison.Ordinal),
                "OpenAI remains when Claude turns off");
            panel.UpdateQuotas([], now);
            check(!panel.Controls.ContainsKey("ApiCreditBox"), "credit rows hidden when off");
        }
        finally { await host.StopAsync(); }

        foreach (var site in CreditSite.Supported)
        {
            var others = CreditSite.Supported.Where(item => item != site).ToArray();
            string dir = Directory.CreateTempSubdirectory("abc-credit-isolation-").FullName;
            try
            {
                var isolated = new UsageStore(Path.Combine(dir, "synthetic.db"));
                await isolated.InitializeAsync();
                foreach (var item in CreditSite.Supported)
                {
                    string file = Path.Combine(dir, item.SettingsFile);
                    if (item == CreditSite.Google) WindowsApiCredits.SaveGoogle(file, new(Enabled: true), GoogleId);
                    else WindowsApiCredits.Save(file, new(Enabled: true));
                    Directory.CreateDirectory(Path.Combine(dir, item.Profile));
                    await isolated.WriteApiCreditCacheAsync(new(UsageStore.ApiCreditCacheVersion, DateTimeOffset.UtcNow,
                        new(item.Provider, null, "USD", 0m, [], null)));
                }
                var trio = new WindowsApiCredits(dispatcher, isolated, () => { }, reader);
                try
                {
                    trio.Start();
                    trio.TurnOff(site.Provider);
                    string settingsPath = Path.Combine(dir, site.SettingsFile);
                    check(Directory.Exists(Path.Combine(dir, site.Profile)) &&
                        await isolated.ReadApiCreditCacheAsync(site.Provider) is not null &&
                        (site != CreditSite.Google || WindowsApiCredits.LoadGoogle(settingsPath).GoogleBillingAccountId == GoogleId),
                        "Off retains profile, selection and cache");
                    await trio.LogoutAsync(site.Provider);
                    check(!Directory.Exists(Path.Combine(dir, site.Profile)) &&
                        (site == CreditSite.Google
                            ? WindowsApiCredits.LoadGoogle(settingsPath) == new ApiCreditSettings(GoogleAi: new())
                            : WindowsApiCredits.Load(settingsPath) == new ApiCreditProviderSettings()) &&
                        await isolated.ReadApiCreditCacheAsync(site.Provider) is null, "Logout clears profile, selection and cache");
                    check(trio.Section!.Rows.Select(row => row.Provider).SequenceEqual(others.Select(item => item.Provider)),
                        "Both other rows remain");
                    foreach (var other in others)
                    {
                        string path = Path.Combine(dir, other.SettingsFile);
                        check(Directory.Exists(Path.Combine(dir, other.Profile)) &&
                            (other == CreditSite.Google
                                ? WindowsApiCredits.LoadGoogle(path) is { GoogleAi.Enabled: true, GoogleBillingAccountId: GoogleId }
                                : WindowsApiCredits.Load(path).Enabled) &&
                            await isolated.ReadApiCreditCacheAsync(other.Provider) is not null,
                            "Other profile, settings and cache preserved");
                    }
                }
                finally { await trio.StopAsync(); }
                check(reader.Calls == 0, "Synthetic credit hosts never schedule a billing page read");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
