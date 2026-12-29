using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Web.WebView2.Core;

namespace AiBurgerClock;

internal static class WindowsGeminiWebChecks
{
    internal sealed class FakeSession : IWindowsGeminiWebSession
    {
        private int reads;
        internal int Reads => Volatile.Read(ref reads);
        internal int SignIns { get; private set; }
        internal int ProfileDeletes { get; private set; }
        internal bool LoginSucceeds { get; set; }
        internal Func<GeminiUsagePageLoad> ReadPage { get; set; } = () => GeminiUsagePageLoad.LoadFailed;
        internal Action? BeforeSignIn { get; set; }
        internal Func<CancellationToken, Task>? BeforeDelete { get; set; }
        public bool HasProfile { get; set; }

        public Task<bool> SignInAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BeforeSignIn?.Invoke();
            SignIns++;
            HasProfile |= LoginSucceeds;
            return Task.FromResult(LoginSucceeds);
        }

        public async Task DeleteProfileAsync(CancellationToken cancellationToken)
        {
            ProfileDeletes++;
            if (BeforeDelete is not null) await BeforeDelete(cancellationToken);
            HasProfile = false;
        }

        public Task<GeminiUsagePageLoad> LoadAsync(string url, string script, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (url != GeminiUsagePage.Url || script != GeminiUsagePage.ReadScript) throw new InvalidOperationException("Unexpected Gemini read contract.");
            Interlocked.Increment(ref reads);
            return Task.FromResult(ReadPage());
        }

        public void Dispose() { }

    }

    internal static GeminiUsagePageLoad ValidPage(DateTimeOffset now, TimeZoneInfo zone)
    {
        DateTime local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        string fiveHour = local.AddHours(1).ToString("h:mm tt", CultureInfo.InvariantCulture);
        string weekly = local.AddDays(2).ToString("MMM d 'at' h:mm tt", CultureInfo.InvariantCulture);
        return new(GeminiUsagePage.Url, $"Current usage\n37% used\nResets at {fiveHour}\nWeekly limit\nResets {weekly}\n61% used");
    }

    private sealed class NoCli : IAccountQuotaClient
    {
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken token) =>
            throw new InvalidOperationException("Live CLI is outside the Gemini fixture.");
    }

    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool condition, string test)
        {
            if (!condition) throw new InvalidOperationException("Windows Gemini web: " + test);
            count++;
        }
        var dom = new WindowsGeminiPageDom(GeminiUsagePage.Url, "Synthetic quote \" and newline\n");
        string json = JsonSerializer.Serialize(dom, WindowsGeminiWebJson.Default.WindowsGeminiPageDom);
        static string Encode(WindowsGeminiPageDom sample) => JsonSerializer.Serialize(
            JsonSerializer.Serialize(sample, WindowsGeminiWebJson.Default.WindowsGeminiPageDom),
            WindowsGeminiWebJson.Default.String);
        string scriptResult = Encode(dom);
        Check(WindowsGeminiWebSession.DecodePage(scriptResult) == dom, "unquotes the script result and then reads JSON");
        Check(WindowsGeminiWebSession.DecodePage(json) is null &&
            WindowsGeminiWebSession.DecodePage("null") is null && WindowsGeminiWebSession.DecodePage("\"bad json\"") is null,
            "rejects invalid or missing script results");
        var fixtureNow = GeminiUsagePageTests.Now;
        var goodPage = ValidPage(fixtureNow, TimeZoneInfo.Utc);
        string goodScript = Encode(new(goodPage.FinalUrl, goodPage.Text));
        var scripts = new Queue<string>([Encode(dom with { Text = "" }),
            Encode(dom with { Text = goodPage.Text!.Split("Weekly limit", StringSplitOptions.None)[0] }), goodScript]);
        var extracted = await WindowsGeminiWebSession.ReadDomAsync(() => GeminiUsagePage.Url,
            () => Task.FromResult(scripts.Dequeue()), () => fixtureNow, TimeZoneInfo.Utc, default).ConfigureAwait(false);
        Check(scripts.Count == 0 && extracted == goodPage, "waits through blank and partially rendered sections");
        const string accounts = "https://accounts.google.com/signin";
        int locationSamples = 0, executions = 0;
        var renewed = await WindowsGeminiWebSession.ReadDomAsync(
            () => ++locationSamples == 1 ? accounts : GeminiUsagePage.Url,
            () => { executions++; return Task.FromResult(goodScript); }, () => fixtureNow, TimeZoneInfo.Utc, default).ConfigureAwait(false);
        Check(locationSamples >= 2 && executions == 1 && renewed == goodPage, "a sign-in detour can return to usage");
        var stayed = await WindowsGeminiWebSession.ReadDomAsync(() => accounts,
            () => throw new InvalidOperationException("Script must not run on an accounts page."),
            () => fixtureNow, TimeZoneInfo.Utc, default).ConfigureAwait(false);
        Check(stayed == new GeminiUsagePageLoad(accounts, null) &&
            GeminiUsagePage.Parse(stayed, fixtureNow, TimeZoneInfo.Utc).Outcome == GeminiUsageOutcome.LoginRequired,
            "an off-origin final location is passed back for LoginRequired after the wait");
        Check(WindowsGeminiWebSession.IsUsagePage(GeminiUsagePage.Url) &&
            WindowsGeminiWebSession.IsUsagePage("https://gemini.google.com/usage") &&
            !WindowsGeminiWebSession.IsUsagePage("https://gemini.google.com/app") &&
            !WindowsGeminiWebSession.IsUsagePage("http://gemini.google.com/usage") &&
            !WindowsGeminiWebSession.IsUsagePage("https://gemini.google.com.example.test/usage"),
            "login completion requires the exact HTTPS origin and path");
        const string app = "https://gemini.google.com/app";
        const CoreWebView2WebErrorStatus noError = CoreWebView2WebErrorStatus.Unknown;
        int reopens = 0;
        var warnings = new List<string>();
        var redirect = new WindowsGeminiWebSession.LoginNavigation(() => reopens++, warnings.Add);
        redirect.Started(1, GeminiUsagePage.Url);
        redirect.Started(1, accounts, redirected: true);
        redirect.Started(1, app, redirected: true);
        Check(!redirect.Completed(1, app, true, noError) && reopens == 1, "an off-origin redirect returning to the app reopens usage once");
        redirect.Started(2, GeminiUsagePage.Url);
        Check(redirect.Completed(2, GeminiUsagePage.Url, true, noError) && reopens == 1, "the reopened usage page finishes login");

        reopens = 0;
        var separateNavigations = new WindowsGeminiWebSession.LoginNavigation(() => reopens++, warnings.Add);
        separateNavigations.Started(3, GeminiUsagePage.Url);
        Check(!separateNavigations.Completed(3, app, true, noError) && reopens == 0, "an initial app redirect alone does not reopen usage");
        separateNavigations.Started(4, accounts);
        Check(!separateNavigations.Completed(4, accounts, true, noError) && reopens == 0, "off-origin login stays open");
        separateNavigations.Started(5, app);
        Check(!separateNavigations.Completed(5, app, true, noError) && reopens == 1, "an interactive sign-in returning to the app reopens usage");
        separateNavigations.Started(6, GeminiUsagePage.Url);
        Check(!separateNavigations.Completed(6, app, true, noError) && reopens == 1, "a retry landing on the app keeps the window open without looping");
        separateNavigations.Started(7, accounts);
        separateNavigations.Started(8, app);
        Check(!separateNavigations.Completed(8, app, true, noError) && reopens == 1, "another sign-in detour cannot reopen usage again");

        var failed = new WindowsGeminiWebSession.LoginNavigation(() => reopens++, warnings.Add);
        failed.Started(9, GeminiUsagePage.Url);
        Check(!failed.Completed(9, "https://example.test/?fixture=private", false, CoreWebView2WebErrorStatus.CannotConnect) &&
            warnings.SequenceEqual(["Gemini 로그인 [초기 탐색] CannotConnect"]),
            "a failed initial navigation keeps waiting and reports only stage and error code");
        var superseded = new WindowsGeminiWebSession.LoginNavigation(() => reopens++, warnings.Add);
        superseded.Started(10, GeminiUsagePage.Url);
        Check(!superseded.Completed(10, app, false, CoreWebView2WebErrorStatus.OperationCanceled) && warnings.Count == 1,
            "a canceled navigation does not report an initial failure");
        superseded.Started(11, accounts);
        Check(!superseded.Completed(10, app, false, CoreWebView2WebErrorStatus.CannotConnect) && warnings.Count == 1,
            "late completions cannot affect the new navigation");

        bool loader = NativeLibrary.TryLoad("WebView2Loader.dll", typeof(Microsoft.Web.WebView2.Core.CoreWebView2Environment).Assembly, null, out var handle);
        if (loader) NativeLibrary.Free(handle);
        Check(loader, "the x64 loader resolves without creating a WebView");
        Check(WindowsGeminiWebAccess.MenuFor(new(QuotaProvider.Gemini, Mode: QuotaSourceMode.Unavailable), false, false) == default &&
            WindowsGeminiWebAccess.MenuFor(new(QuotaProvider.Gemini), true, true) == default, "no commands are available while a profile operation is running");
        Check(WindowsGeminiWebAccess.MenuFor(new(QuotaProvider.Gemini, Mode: QuotaSourceMode.Off), false, false) == new WindowsGeminiWebMenuState(true, false, true),
            "a new or off profile has login and logout available");
        Check(WindowsGeminiWebAccess.MenuFor(new(QuotaProvider.Gemini, Mode: QuotaSourceMode.Off), false, true) == new WindowsGeminiWebMenuState(false, false, true),
            "pending cleanup still allows a manual logout retry");
        Check(WindowsGeminiWebAccess.MenuFor(new(QuotaProvider.Gemini, Failure: new(QuotaFailureKind.LoginRequired, "gemini.destination")), false, false) == new WindowsGeminiWebMenuState(true, true, true),
            "expired session can log in again, turn off, or clear the profile");
        foreach (var outcome in new[] { GeminiUsageOutcome.Ok, GeminiUsageOutcome.FormatChanged, GeminiUsageOutcome.LoadFailed })
            Check(WindowsGeminiWebAccess.MenuFor(new(QuotaProvider.Gemini, Failure: GeminiUsagePage.ClassifyFailure(outcome, null)), false, false) == new WindowsGeminiWebMenuState(false, true, true),
                "enabled session retains off and logout during ordinary results");

        var temp = Directory.CreateTempSubdirectory("AiBurgerClock-gemini-tests-");
        try
        {
            var now = GeminiUsagePageTests.Now;
            var store = new UsageStore(Path.Combine(temp.FullName, "synthetic.db"));
            string preferences = Path.Combine(temp.FullName, WindowsGeminiWebSettingsStore.FileName);
            var settings = new WindowsGeminiWebSettingsStore(preferences);
            using var session = new FakeSession { ReadPage = () => ValidPage(now, TimeZoneInfo.Utc) };
            using var monitor = new AccountQuotaMonitor(new NoCli(), store, () => now, geminiWebReader: session, geminiWebTimeZone: TimeZoneInfo.Utc);
            var access = new WindowsGeminiWebAccess(monitor, session, settings, settings.LoadForStartup());
            QuotaState Gemini() => monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Gemini);

            Check(settings.Load() == new WindowsGeminiWebSettings() && !File.Exists(preferences) && access.MenuState.Login,
                "absent settings are off without a write and allow login");
            await access.LoginAsync(default);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            Check(Gemini().Mode == QuotaSourceMode.Off && session.Reads == 0 && !File.Exists(preferences),
                "closing login without success neither enables nor schedules a read");
            session.LoginSucceeds = true;
            await access.LoginAsync(default);
            Check(Gemini().Mode == QuotaSourceMode.Active &&
                new WindowsGeminiWebSettingsStore(preferences).Load() == new WindowsGeminiWebSettings(Enabled: true),
                "successful login enables and persists");
            using (var restarted = new AccountQuotaMonitor(new NoCli(), utcNow: () => now, geminiWebReader: session,
                geminiWebEnabled: settings.Load().Enabled))
                Check(restarted.Snapshot().Single(s => s.Provider == QuotaProvider.Gemini).Mode == QuotaSourceMode.Active,
                    "saved enabled flag is usable at startup");
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            Check(Gemini() is { HasResultSinceModeChange: true, Failure: null } && session.Reads == 1, "fake reader publishes current rows");

            WindowsGeminiWebAccess.RequestRefresh(monitor, queueWhileRefreshing: false, refreshGeminiWeb: false);
            WindowsGeminiWebAccess.RequestRefresh(monitor, queueWhileRefreshing: true, refreshGeminiWeb: false);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            Check(session.Reads == 1, "refreshes without Gemini, including queued recovery, do not wake Gemini");
            WindowsGeminiWebAccess.RequestRefresh(monitor, queueWhileRefreshing: false, refreshGeminiWeb: true);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            Check(session.Reads == 2, "manual refresh wakes Gemini before the next scheduled read");

            var legacy = new QuotaReading(QuotaProvider.Gemini, [new("synthetic-agy", "Synthetic legacy", 19, now.AddDays(1), 10080)]);
            await store.SaveQuotaAsync(new(1, legacy, now, []));
            access.TurnOff();
            Check(settings.Load() == new WindowsGeminiWebSettings() && Gemini().Mode == QuotaSourceMode.Off,
                "turn off is persisted and removes live state");
            Check(session.HasProfile && session.ProfileDeletes == 0 && await store.ReadGeminiWebQuotaAsync() is not null,
                "turning off preserves the web profile and cache");

            session.BeforeDelete = async _ =>
            {
                Check(Gemini().Mode == QuotaSourceMode.Off && await store.ReadGeminiWebQuotaAsync() is null &&
                    settings.Load() == new WindowsGeminiWebSettings(LogoutPending: true),
                    "profile cleanup sees off, a deleted cache, and a durable pending flag");
                throw new IOException("Synthetic profile still locked");
            };
            try { await access.LogoutAsync(default); throw new InvalidOperationException("Expected synthetic profile failure."); }
            catch (IOException) { }
            Check(access.LogoutPending && access.MenuState == new WindowsGeminiWebMenuState(false, false, true) &&
                session.HasProfile && session.ProfileDeletes == 1, "failed cleanup permits logout retry and blocks login");
            var retry = new WindowsGeminiWebAccess(monitor, session, settings, settings.Load());

            var waitingForExit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var browserExited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            session.BeforeDelete = async token =>
            {
                waitingForExit.TrySetResult();
                await browserExited.Task.WaitAsync(token);
            };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var cleanup = retry.RetryLogoutAsync(timeout.Token);
            try
            {
                await waitingForExit.Task.WaitAsync(timeout.Token);
                Check(session.HasProfile && settings.Load().LogoutPending && !cleanup.IsCompleted && retry.MenuState == default,
                    "pending retry waits for profile release and disables the menu while running");
            }
            finally { browserExited.TrySetResult(); }
            await cleanup;
            Check(!session.HasProfile && session.ProfileDeletes == 2 && settings.Load() == new WindowsGeminiWebSettings(),
                "retry clears profile and resets the pending flag after release");
            Check(await store.ReadGeminiWebQuotaAsync() is null &&
                (await store.ReadQuotaAsync(QuotaProvider.Gemini))?.Reading.Windows.SequenceEqual(legacy.Windows) == true,
                "logout only removes the web cache");
            Check(retry.MenuState == new WindowsGeminiWebMenuState(true, false, true) && session.SignIns == 2,
                "logout leaves explicit login and logout available while off");

            session.HasProfile = true;
            session.BeforeDelete = null;
            File.WriteAllText(preferences, "{");
            var blocked = new WindowsGeminiWebAccess(monitor, session, settings, settings.LoadForStartup());
            Check(blocked.MenuState == new WindowsGeminiWebMenuState(false, false, true) && !blocked.LogoutPending,
                "unreadable settings allow only explicit logout, never automatic cleanup");
            await blocked.RetryLogoutAsync(default);
            await blocked.LoginAsync(default);
            Check(session.SignIns == 2 && session.ProfileDeletes == 2 && session.HasProfile &&
                Gemini().Mode == QuotaSourceMode.Off && File.ReadAllText(preferences) == "{",
                "unreadable settings prevent direct login without changing the profile or settings");
            using (File.Open(preferences, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { await blocked.LogoutAsync(default); throw new InvalidOperationException("Expected locked settings."); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                Check(!blocked.MenuState.Login && session.ProfileDeletes == 2, "failed pending write keeps login blocked");
            }
            await blocked.LogoutAsync(default);
            Check(blocked.MenuState.Login && session.ProfileDeletes == 3 && !session.HasProfile && !settings.Load().LogoutPending,
                "explicit logout completes cleanup before unblocking login");
            await blocked.LoginAsync(default);
            Check(session.SignIns == 3 && settings.Load().Enabled, "login succeeds after explicit cleanup");

            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini);
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = store.DatabasePath, Pooling = false }.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TRIGGER reject_delete BEFORE DELETE ON AppMetadata BEGIN SELECT RAISE(ABORT, 'synthetic'); END;";
                command.ExecuteNonQuery();
                try { await blocked.LogoutAsync(default); throw new InvalidOperationException("Expected synthetic cache failure."); }
                catch (SqliteException error) when (error.SqliteErrorCode == 19) { }
                Check(session.ProfileDeletes == 4 && !session.HasProfile && await store.ReadGeminiWebQuotaAsync() is not null &&
                    settings.Load().LogoutPending && blocked.MenuState == new WindowsGeminiWebMenuState(false, false, true),
                    "failed cache cleanup still deletes the profile and keeps logout pending");
                command.CommandText = "DROP TRIGGER reject_delete";
                command.ExecuteNonQuery();
            }
            var pending = new WindowsGeminiWebAccess(monitor, session, settings, settings.Load());
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                try { await pending.RetryLogoutAsync(cancelled.Token); throw new InvalidOperationException("Expected cancellation."); }
                catch (OperationCanceledException) { }
                Check(session.ProfileDeletes == 4 && settings.Load().LogoutPending, "shutdown cancels cleanup before profile deletion");
            }
            await pending.RetryLogoutAsync(default);
            Check(session.ProfileDeletes == 5 && !settings.Load().LogoutPending && pending.MenuState.Login &&
                await store.ReadGeminiWebQuotaAsync() is null, "startup retry releases login only after both deletions succeed");
            await CheckCancelledLogoutRestartAsync(temp.CreateSubdirectory("restart"), Check);
        }
        finally
        {
            if (temp.Parent?.FullName != Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) ||
                !temp.Name.StartsWith("AiBurgerClock-gemini-tests-", StringComparison.Ordinal))
                throw new IOException("Synthetic Gemini fixture cleanup boundary mismatch.");
            temp.Delete(recursive: true);
        }
        await CheckLegacySettingAsync(Check);
        await CheckDelayedStatusRefreshAsync(Check);
        return count;
    }

    private static async Task CheckDelayedStatusRefreshAsync(Action<bool, string> check)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new TestStatusHttpHandler();
        using var http = new HttpClient(handler);
        static DateTimeOffset Clock() => GeminiUsagePageTests.Now;
        using var status = new StatusMonitor(new ProviderStatusClient(http, Clock), utcNow: Clock);
        Task? waiting = null;
        bool waitedWhileQueued = false;

        // The runner cannot consume the wake until this first pass's Changed callback returns.
        void QueueRecovery()
        {
            if (status.IsRefreshing) return;
            status.Changed -= QueueRecovery;
            handler.BeforeResponseAsync = (_, token) => { held.TrySetResult(); return release.Task.WaitAsync(token); };
            waiting = WindowsGeminiWebUiChecks.RequestStatusPassAsync(status,
                () => status.RequestRefresh(queueWhileRefreshing: true), timeout.Token);
            waitedWhileQueued = !status.IsRefreshing && !waiting.IsCompleted;
        }

        status.Changed += QueueRecovery;
        try
        {
            status.Start();
            await held.Task.WaitAsync(timeout.Token);
            check(status.IsRefreshing && waiting is { IsCompleted: false },
                "the Gemini smoke check waits while the recovery response is held");
            check(waitedWhileQueued, "the Gemini smoke check does not mistake a queued recovery for idle");
            release.TrySetResult();
            await waiting!.WaitAsync(timeout.Token);
            check(!status.IsRefreshing, "the Gemini smoke check continues after the recovery pass finishes");
        }
        finally
        {
            status.Changed -= QueueRecovery;
            release.TrySetResult();
            await status.StopAsync();
        }
    }

    private static async Task CheckCancelledLogoutRestartAsync(DirectoryInfo dir, Action<bool, string> check)
    {
        var now = GeminiUsagePageTests.Now;
        string path = Path.Combine(dir.FullName, "synthetic.db");
        string preferences = Path.Combine(dir.FullName, WindowsGeminiWebSettingsStore.FileName);
        // Seed the state left by a cancelled deletion without requiring new builds to leave stale rows.
        var store = new UsageStore(path);
        var reading = GeminiUsagePage.Parse(ValidPage(now, TimeZoneInfo.Utc), now, TimeZoneInfo.Utc).Reading!;
        await store.SaveGeminiWebQuotaAsync(new(1, reading, now, []));
        new WindowsGeminiWebSettingsStore(preferences).Save(new(LogoutPending: true));

        var reopened = new UsageStore(path);
        var saved = new WindowsGeminiWebSettingsStore(preferences);
        var initial = saved.LoadForStartup();
        check(initial is { LogoutPending: true, Enabled: false } && await reopened.ReadGeminiWebQuotaAsync() is not null,
            "restart sees pending Gemini logout and a surviving cache row");
        using var restartedSession = new FakeSession { HasProfile = true };
        using var restarted = new AccountQuotaMonitor(new TestAccountQuotaClient(() => now), reopened, () => now,
            geminiWebReader: restartedSession, geminiWebEnabled: initial?.Enabled == true);
        var retry = new WindowsGeminiWebAccess(restarted, restartedSession, saved, initial);

        void CheckHidden()
        {
            var states = restarted.Snapshot();
            var gemini = states.Single(s => s.Provider == QuotaProvider.Gemini);
            var panel = QuotaPanelModel.Section(gemini, now);
            check(gemini is { Mode: QuotaSourceMode.Off, Reading: null } &&
                panel.Rows is [{ WindowId: "", UsedPercent: null }] && panel.Rows[0].Text.StartsWith("꺼짐"),
                "pending logout keeps Gemini usage out of the panel");
            var bytes = WindowsQuotaExportSnapshot.Serialize(states, new(1, true, "", Guid.Empty.ToString("D"), 1),
                now, "0.0.0-synthetic");
            var packet = JsonSerializer.Deserialize(bytes, WindowsQuotaExportJson.Default.WindowsQuotaExportEnvelope)!;
            check(packet.Providers.Single(p => p.Provider == "Gemini") is
                { WebState: "off", Reading: "none", LastSuccessUtc: null, Rows.Length: 0 },
                "pending logout keeps Gemini usage out of the mobile snapshot");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            // Hold the new store's gate so the old row is still on disk during the retry.
            var cleanup = Task.CompletedTask;
            await reopened.OperationGateForTest.WaitAsync(timeout.Token);
            try
            {
                restarted.Start();
                CheckHidden();
                cleanup = retry.RetryLogoutAsync(timeout.Token);
                check(!cleanup.IsCompleted && !retry.MenuState.Login && saved.Load().LogoutPending &&
                    await store.ReadGeminiWebQuotaAsync() is not null, "startup retry is pending with the old row still on disk");
                CheckHidden();
            }
            finally
            {
                reopened.OperationGateForTest.Release();
                await cleanup;
            }
            check(await reopened.ReadGeminiWebQuotaAsync() is null && !saved.Load().LogoutPending &&
                !retry.LogoutPending && retry.MenuState.Login && restartedSession.Reads == 0 &&
                restartedSession.ProfileDeletes == 1 && !restartedSession.HasProfile,
                "restart clears Gemini cache, profile and pending logout without a web read");
        }
        finally { await restarted.StopAsync(); }
    }

    private static async Task CheckLegacySettingAsync(Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("AiBurgerClock-antigravity-tests-");
        try
        {
            var settings = new WindowsGeminiWebSettingsStore(Path.Combine(temp.FullName, WindowsGeminiWebSettingsStore.FileName));
            var initial = new WindowsGeminiWebSettings(Enabled: true, AntigravityEnabled: true);
            settings.Save(initial);
            using var session = new FakeSession { LoginSucceeds = true };
            var sources = AccountQuotaMonitor.CreateSources(new NoCli(), null, session, true);
            using var monitor = new AccountQuotaMonitor(sources);
            var access = new WindowsGeminiWebAccess(monitor, session, settings, settings.Load());
            QuotaState State() => monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Antigravity);
            access.TurnOff();
            check(State().Mode == QuotaSourceMode.Active && settings.Load().AntigravityEnabled,
                "turning Gemini off leaves the CLI mode and the legacy setting alone");
            await access.LoginAsync(default);
            await access.LogoutAsync(default);
            check(State().Mode == QuotaSourceMode.Active && settings.Load() == initial with { Enabled = false } &&
                session.ProfileDeletes == 1, "Gemini logout clears its own state and preserves the legacy setting");
            var recovery = new QuotaRecoveryAlert(QuotaProvider.Antigravity, 1, "Synthetic title", "Synthetic body", ["weekly"]);
            var request = WindowsNotificationRequest.FromQuota(new(recovery.Provider, 1, recovery.Title, recovery.Body, recovery, null));
            check(request.Provider == WindowsNotificationProvider.Antigravity && request.Kind == WindowsQuotaNotificationKind.Recovery &&
                request.Title == recovery.Title && request.Body == recovery.Body, "Antigravity preserves the shared quota notification text");
        }
        finally
        {
            if (temp.Parent?.FullName != Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) ||
                !temp.Name.StartsWith("AiBurgerClock-antigravity-tests-", StringComparison.Ordinal))
                throw new IOException("Synthetic Antigravity fixture cleanup boundary mismatch.");
            temp.Delete(recursive: true);
        }
    }

}
