using System.Net;
using System.Text;
using AppKit;
using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

// Synthetic-only native smoke for Mac OpenAI remote API credits: fake HTTP handler, in-memory fake Keychain,
// fake setup prompt and synthetic clock. Makes zero real network or Keychain calls and uses synthetic values only.
internal static class MacOpenAiRemoteSmoke
{
    private const string SyntheticSourceId = "50000000-0000-4000-8000-000000000021";
    private const string SyntheticSiteOrigin = "https://quota.example.test";
    private const string SyntheticOtherOrigin = "https://other-quota.example.test";
    private const string SyntheticToken = "synth-read-token-0001";
    private const string SyntheticToken2 = "synth-read-token-0002";

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("OpenAI remote credits: " + message);
    }

    private sealed class FakeSecretStore : IMacSecretStore
    {
        internal readonly Dictionary<string, string> Values = new(StringComparer.Ordinal);
        internal int Reads, Writes, Deletes;
        internal bool ReadFails, DeleteFails;
        // Fails the writes it matches (by secret), e.g. only the rollback to the previous token.
        internal Func<string, bool>? WriteFails;

        public string? Read(string account)
        {
            Reads++;
            if (ReadFails) throw new IOException("synthetic keychain read failure");
            return Values.TryGetValue(account, out string? value) ? value : null;
        }

        public void Write(string account, string secret)
        {
            Writes++;
            if (WriteFails?.Invoke(secret) == true) throw new IOException("synthetic keychain write failure");
            Values[account] = secret;
        }

        public void Delete(string account)
        {
            Deletes++;
            if (DeleteFails) throw new IOException("synthetic keychain delete failure");
            Values.Remove(account);
        }
    }

    private sealed class FakeSetupPrompt : IMacOpenAiSetupPrompt
    {
        internal int Focused;
        internal string? LastCurrentOrigin;
        internal bool LastHasStoredToken;
        // Null keeps the prompt open until CloseSetup or cancellation.
        internal Func<MacOpenAiSetupResult?>? Answer;
        private TaskCompletionSource<MacOpenAiSetupResult?>? open;

        public bool SetupOpen => open is not null;
        public void FocusSetup() => Focused++;

        public async Task<MacOpenAiSetupResult?> PromptAsync(string? currentSiteOrigin, bool hasStoredToken,
            CancellationToken cancellationToken)
        {
            LastCurrentOrigin = currentSiteOrigin;
            LastHasStoredToken = hasStoredToken;
            if (Answer is not null) return Answer();
            open = new(TaskCreationOptions.RunContinuationsAsynchronously);
            try { return await open.Task.WaitAsync(cancellationToken); }
            finally { open = null; }
        }

        public void CloseSetup() => open?.TrySetResult(null);
    }

    private sealed class HttpRecorder
    {
        internal int Requests;
        internal Uri? LastUri;
        internal HttpMethod? LastMethod;
        internal string? LastAuthHeader;
    }

    private sealed class FakeHttpHandler(
        HttpRecorder recorder,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            recorder.Requests++;
            recorder.LastUri = request.RequestUri;
            recorder.LastMethod = request.Method;
            recorder.LastAuthHeader = request.Headers.TryGetValues(ApiCreditExportContract.AuthorizationHeader, out var values)
                ? values.FirstOrDefault()
                : null;
            return respond(request, cancellationToken);
        }
    }

    private static HttpResponseMessage EnvelopeResponse(ApiCreditState openAiState, DateTimeOffset generatedAtUtc, long seq)
    {
        ApiCreditState[] all =
        [
            new(ApiCreditProvider.Claude, Mode: ApiCreditSourceMode.Off),
            openAiState,
            new(ApiCreditProvider.GoogleAi, Mode: ApiCreditSourceMode.Off)
        ];
        byte[] json = ApiCreditExportContract.Serialize(all, SyntheticSourceId, seq, generatedAtUtc, "0.0.0-synthetic");
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(json)
        };
    }

    private static ApiCreditState OkOpenAiState(decimal amount, DateTimeOffset windowsCheckedAtUtc, DateTimeOffset? expiresAtUtc)
    {
        var bucket = new ApiCreditBucket(ApiCreditBucketKind.Purchased, "USD", amount, amount, expiresAtUtc, "Synthetic");
        var reading = new ApiCreditReading(ApiCreditProvider.OpenAI, "Synthetic Org", "USD", amount, [bucket], expiresAtUtc);
        return new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active, Reading: reading,
            CheckedAtUtc: windowsCheckedAtUtc, LastSuccessfulCheckUtc: windowsCheckedAtUtc);
    }

    internal static async Task<string> VerifyAsync(NSMenu contextMenu, MacOpenAiRemoteCredits appController)
    {
        string[] expectedMenu =
        [
            ApiCreditMenuText.RefreshLabel,
            MacOpenAiRemoteCredits.ConfigureLabel,
            ApiCreditMenuText.OffLabel,
            MacOpenAiRemoteCredits.DisconnectLabel
        ];
        Check(appController.MenuItem.Title == "API 크레딧 · OpenAI" &&
              contextMenu.Items.Contains(appController.MenuItem) &&
              appController.MenuItem.Submenu!.Items.Select(item => item.Title).SequenceEqual(expectedMenu),
            "the OpenAI remote credit submenu is missing or lacks its four items.");
        Check(appController.Items == (false, false, false, false) &&
              MacApiCredits.Section([appController], DateTimeOffset.UtcNow) is null,
            "a smoke run started or enabled the app's OpenAI remote controller.");

        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            // Keychain account follows the normalized data directory and isolates sibling folders.
            string account = MacOpenAiRemoteCredits.KeychainAccount(directory);
            Check(account == MacOpenAiRemoteCredits.KeychainAccount(directory + Path.DirectorySeparatorChar + ".") &&
                  account != MacOpenAiRemoteCredits.KeychainAccount(directory + "-other") &&
                  !account.Contains(SyntheticSiteOrigin, StringComparison.Ordinal) &&
                  !account.Contains(SyntheticToken, StringComparison.Ordinal),
                "Keychain account key does not normalize or isolate data directories.");

            // Privacy: ToString() hides site origin and token.
            Check(new MacOpenAiRemoteSettings(true, SyntheticSiteOrigin).ToString() == nameof(MacOpenAiRemoteSettings) &&
                  new MacOpenAiSetupResult(SyntheticSiteOrigin, SyntheticToken).ToString() == nameof(MacOpenAiSetupResult),
                "settings or setup result leaked private fields in ToString().");

            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            // Seed a synthetic Claude reading to confirm OpenAI operations never touch other providers.
            var seedNow = new DateTimeOffset(2035, 5, 1, 3, 0, 0, TimeSpan.Zero);
            await store.WriteApiCreditCacheAsync(new(UsageStore.ApiCreditCacheVersion, seedNow,
                new(ApiCreditProvider.Claude, null, "USD", 7.50m,
                    [new(ApiCreditBucketKind.Purchased, "USD", 7.50m, 10m, null)], null)));

            string settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
            var secrets = new FakeSecretStore();
            var prompt = new FakeSetupPrompt();
            var notes = new List<(string Text, bool Error, bool Open)>();
            DateTimeOffset clock = seedNow;
            long seq = 0;

            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond =
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            var http = new HttpRecorder();

            MacOpenAiRemoteCredits Create() => new(
                store,
                secrets,
                prompt,
                (text, error, open) => notes.Add((text, error, open)),
                () => { },
                new FakeHttpHandler(http, (req, ct) => respond(req, ct)),
                () => clock);

            // 1. Fresh start: off, zero HTTP and zero Keychain reads.
            MacOpenAiRemoteCredits first = Create();
            first.Start();
            first.UpdateMenu();
            Check(first.Items == (false, true, false, true) &&
                  MacApiCredits.Section([first], clock) is null &&
                  http.Requests == 0 && secrets.Reads == 0,
                "a fresh start is not off or touched network/Keychain.");

            // Cancelling setup leaves everything untouched.
            prompt.Answer = () => null;
            first.Configure();
            await first.Action;
            Check(!File.Exists(settingsPath) && secrets.Writes == 0 && http.Requests == 0 && notes.Count == 0,
                "cancelling setup changed settings or Keychain.");

            // Completing setup saves normalized HTTPS origin in settings file and token ONLY in Keychain, with 0 HTTP calls.
            prompt.Answer = () => new(SyntheticSiteOrigin + " ", SyntheticToken);
            first.Configure();
            await first.Action;
            await first.RestoreTask;
            first.UpdateMenu();
            string savedSettingsText = File.ReadAllText(settingsPath);
            Check(first.Items == (true, true, true, true) &&
                  first.Settings == new MacOpenAiRemoteSettings(true, SyntheticSiteOrigin, false) &&
                  savedSettingsText.Contains(SyntheticSiteOrigin, StringComparison.Ordinal) &&
                  !savedSettingsText.Contains(SyntheticToken, StringComparison.Ordinal) &&
                  secrets.Values[account] == SyntheticToken &&
                  http.Requests == 0 &&
                  notes is [(MacOpenAiRemoteCredits.ConfiguredNoticeText, false, true)],
                "saving setup did not keep token out of settings or made an unrequested HTTP call.");
            notes.Clear();

            // 2. Empty (204) before any cached reading: shows waiting row + notice, keeps no failure.
            respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            first.Refresh();
            await first.RefreshTask;
            ApiCreditRowText emptyRow = MacApiCredits.Section([first], clock)!.Rows.Single();
            Check(http.Requests == 1 &&
                  http.LastMethod == HttpMethod.Get &&
                  http.LastUri == new Uri(SyntheticSiteOrigin + "/api/api-credits") &&
                  http.LastAuthHeader == "Bearer " + SyntheticToken &&
                  emptyRow.ValueText == ApiCreditPanelModel.WaitingValue &&
                  notes is [(ApiCreditRemotePolicy.RemoteEmptyNoticeText, false, true)],
                "204 Empty before cache did not send expected request or show waiting state.");
            notes.Clear();

            // Immediate second refresh within 60 s cooldown is blocked without HTTP call.
            first.Refresh();
            Check(http.Requests == 1 && notes is [(var cooldownNote, false, true)] &&
                  cooldownNote.StartsWith("잠시 후 다시 조회 가능", StringComparison.Ordinal),
                "a second read within 60 s was not blocked by cooldown.");
            notes.Clear();

            // 3. Normal Ok: preserves Windows's original checkedAtUtc as SuccessfulAtUtc in UsageStore and panel model.
            clock = clock.AddSeconds(61);
            DateTimeOffset windowsCheckedAt = clock.AddMinutes(-17);
            DateTimeOffset bucketExpiry = clock.AddDays(10);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                OkOpenAiState(18.75m, windowsCheckedAt, bucketExpiry), clock, ++seq));
            first.Refresh();
            await first.RefreshTask;
            ApiCreditCache? cachedOk = await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI);
            ApiCreditRowText okRow = MacApiCredits.Section([first], clock)!.Rows.Single();
            Check(http.Requests == 2 &&
                  cachedOk is not null &&
                  cachedOk.SuccessfulAtUtc == windowsCheckedAt &&
                  cachedOk.Reading.TotalAvailable == 18.75m &&
                  okRow.NameText == "OpenAI" &&
                  okRow.Tone == PanelTone.Good &&
                  okRow.ValueText.Contains("$18.75", StringComparison.Ordinal) &&
                  !okRow.ValueText.Contains("(이전)", StringComparison.Ordinal) &&
                  okRow.ValueText.Contains(ApiCreditPanelModel.FormatCheckedStamp(windowsCheckedAt), StringComparison.Ordinal) &&
                  notes.Count == 0,
                "normal Ok did not preserve Windows checkedAtUtc in UsageStore or panel rendering.");

            // 4. Restart restores cached reading without HTTP call.
            await first.StopAsync();
            MacOpenAiRemoteCredits second = Create();
            second.Start();
            await second.RestoreTask;
            ApiCreditRowText restoredRow = MacApiCredits.Section([second], clock)!.Rows.Single();
            Check(http.Requests == 2 &&
                  restoredRow.ValueText.Contains("$18.75 (이전)", StringComparison.Ordinal) &&
                  restoredRow.ValueText.Contains(ApiCreditPanelModel.FormatCheckedStamp(windowsCheckedAt), StringComparison.Ordinal),
                "restart did not restore cached OpenAI reading without an HTTP call.");

            // 5. Empty (404), None, Off, Unauthorized (401 & 403), Server (503), Network error: keep cache as (이전) + notice.
            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  MacApiCredits.Section([second], clock)!.Rows.Single().ValueText.Contains("(이전)", StringComparison.Ordinal) &&
                  notes is [(ApiCreditRemotePolicy.RemoteEmptyNoticeText, false, true)],
                "404 Empty dropped cache or missed notice.");
            notes.Clear();

            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  notes is [(var noneNote, false, true)] &&
                  noneNote == ApiCreditRemotePolicy.RemoteNoneNoticeText(ApiCreditProvider.OpenAI),
                "remote None dropped cache or missed notice.");
            notes.Clear();

            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Off), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  notes is [(var offNote, false, true)] &&
                  offNote == ApiCreditRemotePolicy.RemoteOffNoticeText(ApiCreditProvider.OpenAI),
                "remote Off dropped cache or missed notice.");
            notes.Clear();

            foreach (HttpStatusCode code in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden })
            {
                clock = clock.AddSeconds(61);
                respond = (_, _) => Task.FromResult(new HttpResponseMessage(code)
                {
                    Content = new StringContent("secret-body-must-not-appear", Encoding.UTF8, "text/plain")
                });
                second.Refresh();
                await second.RefreshTask;
                ApiCreditRowText unauthRow = MacApiCredits.Section([second], clock)!.Rows.Single();
                Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                      second.State.Failure?.Rule == "remote.unauthorized" &&
                      unauthRow.ValueText.Contains("(이전)", StringComparison.Ordinal) &&
                      !unauthRow.Detail.Contains("secret-body-must-not-appear", StringComparison.Ordinal) &&
                      notes is [(var unauthNote, true, true)] &&
                      unauthNote == ApiCreditRemotePolicy.RemoteUnauthorizedNoticeText(ApiCreditProvider.OpenAI),
                    $"HTTP {(int)code} did not report Unauthorized safely while keeping cache.");
                notes.Clear();
            }

            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  second.State.Failure?.Rule == "remote.server" &&
                  notes is [(var serverNote, true, true)] &&
                  serverNote == ApiCreditRemotePolicy.RemoteServerNoticeText(ApiCreditProvider.OpenAI),
                "HTTP 503 did not preserve cache or report remote.server.");
            notes.Clear();

            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException("synthetic network down"));
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  second.State.Failure?.Rule == "remote.network" &&
                  notes is [(ApiCreditRemotePolicy.RemoteNetworkNoticeText, true, true)],
                "network failure did not preserve cache or report remote.network.");
            notes.Clear();

            // Keychain read failure and missing token report remote.credential while keeping cache and without 60 s cooldown lockout.
            clock = clock.AddSeconds(61);
            int requestsBeforeCredentialChecks = http.Requests;
            secrets.ReadFails = true;
            second.Refresh();
            await second.RefreshTask;
            Check(http.Requests == requestsBeforeCredentialChecks &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  second.State.Failure?.Rule == "remote.credential" &&
                  notes is [(ApiCreditRemotePolicy.RemoteCredentialReadFailedNoticeText, true, true)],
                "Keychain read failure did not report remote.credential or made an HTTP call.");
            notes.Clear();
            secrets.ReadFails = false;

            secrets.Values.Remove(account);
            second.Refresh();
            await second.RefreshTask;
            Check(http.Requests == requestsBeforeCredentialChecks &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  second.State.Failure?.Rule == "remote.credential" &&
                  notes is [(ApiCreditRemotePolicy.RemoteMissingCredentialNoticeText, true, true)],
                "missing Keychain token was blocked by cooldown or did not report remote.credential.");
            notes.Clear();
            secrets.Values[account] = SyntheticToken;

            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"unexpected\":true}", Encoding.UTF8, "application/json")
            });
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  second.State.Failure?.Kind == ApiCreditFailureKind.FormatChanged &&
                  second.State.Failure?.Rule == "remote.invalidPayload" &&
                  notes is [(ApiCreditRemotePolicy.RemoteInvalidPayloadNoticeText, true, true)],
                "invalid payload did not report FormatChanged while keeping cache.");
            notes.Clear();

            // 6. Stale (>24 h old Windows checkedAtUtc) & expired active bucket rendering.
            clock = clock.AddSeconds(61);
            DateTimeOffset staleWindowsCheck = clock.AddHours(-26);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                OkOpenAiState(9.00m, staleWindowsCheck, clock.AddDays(5)), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            ApiCreditRowText staleRow = MacApiCredits.Section([second], clock)!.Rows.Single();
            Check(staleRow.Tone == PanelTone.Muted &&
                  staleRow.ValueText.Contains("$9.00 (이전)", StringComparison.Ordinal) &&
                  staleRow.ValueText.Contains(ApiCreditPanelModel.FormatCheckedStamp(staleWindowsCheck), StringComparison.Ordinal),
                "stale (>24 h) Windows checkedAtUtc was not rendered as previous/muted.");

            clock = clock.AddSeconds(61);
            DateTimeOffset expiredWindowsCheck = clock.AddHours(-2);
            DateTimeOffset pastExpiry = clock.AddMinutes(-5);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                OkOpenAiState(9.00m, expiredWindowsCheck, pastExpiry), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            ApiCreditRowText expiredRow = MacApiCredits.Section([second], clock)!.Rows.Single();
            Check(expiredRow.Tone == PanelTone.Caution &&
                  expiredRow.ValueText.Contains(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal) &&
                  expiredRow.ValueText.Contains(ApiCreditPanelModel.FormatCheckedStamp(expiredWindowsCheck), StringComparison.Ordinal),
                "expired active bucket was not rendered with the expired warning.");

            // 7. LoginRequired: deletes local OpenAI cache, clears balance, renders Danger login required, keeps Claude cache.
            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                    Failure: new(ApiCreditFailureKind.LoginRequired, "openai.login")), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            ApiCreditRowText loginReqRow = MacApiCredits.Section([second], clock)!.Rows.Single();
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is null &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is not null &&
                  loginReqRow.Tone == PanelTone.Danger &&
                  loginReqRow.ValueText.StartsWith(ApiCreditPanelModel.LoginRequiredValue, StringComparison.Ordinal) &&
                  !loginReqRow.ValueText.Contains("$", StringComparison.Ordinal) &&
                  notes is [(var loginReqNote, true, true)] &&
                  loginReqNote == ApiCreditRemotePolicy.RemoteLoginRequiredNoticeText(ApiCreditProvider.OpenAI),
                "LoginRequired did not delete OpenAI cache or display Danger login-required state.");
            notes.Clear();

            // 8. Re-populate cache, test Off (keeps origin & token), re-enable keeping existing token, then change origin (clears cache).
            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                OkOpenAiState(14.00m, clock.AddMinutes(-2), null), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null, "cache did not repopulate.");

            second.Off();
            await second.Action;
            second.UpdateMenu();
            Check(second.Settings == new MacOpenAiRemoteSettings(false, SyntheticSiteOrigin, false) &&
                  secrets.Values[account] == SyntheticToken &&
                  MacApiCredits.Section([second], clock) is null &&
                  second.Items == (false, true, false, true),
                "'끄기' did not disable while preserving site origin and Keychain token.");

            // Re-configure with null token: preserves stored Keychain token and restores cache.
            prompt.Answer = () => new(SyntheticSiteOrigin, null);
            second.Configure();
            await second.Action;
            await second.RestoreTask;
            Check(prompt.LastCurrentOrigin == SyntheticSiteOrigin && prompt.LastHasStoredToken &&
                  secrets.Values[account] == SyntheticToken &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  MacApiCredits.Section([second], clock)!.Rows.Single().ValueText.Contains("$14.00 (이전)", StringComparison.Ordinal),
                "re-enabling with same origin and blank token did not keep token and restore cache.");
            notes.Clear();

            // Changing site origin clears the previous site's cached reading and updates Keychain token.
            prompt.Answer = () => new(SyntheticOtherOrigin, SyntheticToken2);
            second.Configure();
            await second.Action;
            await second.RestoreTask;
            Check(second.Settings == new MacOpenAiRemoteSettings(true, SyntheticOtherOrigin, false) &&
                  secrets.Values[account] == SyntheticToken2 &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is null &&
                  MacApiCredits.Section([second], clock)!.Rows.Single().ValueText == ApiCreditPanelModel.WaitingValue,
                "changing site origin did not clear prior OpenAI cache or update Keychain token.");
            notes.Clear();

            // Populate cache under the new origin, then test Disconnect deleting both cache and Keychain token.
            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                OkOpenAiState(6.25m, clock.AddMinutes(-1), null), clock, ++seq));
            second.Refresh();
            await second.RefreshTask;
            Check(http.LastUri == new Uri(SyntheticOtherOrigin + "/api/api-credits") &&
                  http.LastAuthHeader == "Bearer " + SyntheticToken2 &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null,
                "refresh after changing origin/token did not use the new endpoint and token.");

            // 9. Disconnect with failing Keychain delete stays pending, wipes origin & cache, and finishes on next start.
            secrets.DeleteFails = true;
            second.Disconnect();
            await second.Action;
            second.UpdateMenu();
            Check(second.Settings == new MacOpenAiRemoteSettings(false, null, true) &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is null &&
                  !File.ReadAllText(settingsPath).Contains(SyntheticOtherOrigin, StringComparison.Ordinal) &&
                  second.Items == (false, false, false, true) &&
                  notes is [(MacOpenAiRemoteCredits.PendingText, true, true)],
                "failed Disconnect did not delete cache, stay pending, or block configure.");
            notes.Clear();
            await second.StopAsync();

            secrets.DeleteFails = false;
            MacOpenAiRemoteCredits third = Create();
            third.Start();
            await third.Action;
            third.UpdateMenu();
            Check(third.Settings == new MacOpenAiRemoteSettings(false, null, false) &&
                  !File.Exists(settingsPath) &&
                  !secrets.Values.ContainsKey(account) &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is null &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is not null &&
                  notes.Count == 0 &&
                  third.Items == (false, true, false, true),
                "pending Disconnect did not finish deleting settings and Keychain token on next start.");

            // 10. Quitting while setup window is open closes it cleanly.
            prompt.Answer = null;
            third.Configure();
            for (int turn = 0; turn < 250 && !prompt.SetupOpen; turn++) await Task.Delay(20);
            third.Configure();
            third.UpdateMenu();
            Check(prompt.SetupOpen && prompt.Focused == 1 && third.Items.Configure,
                "an open setup window could not be focused again.");
            await third.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(!prompt.SetupOpen && third.Action.IsCompleted,
                "quitting did not close the open setup window.");

            // Corrupt & invalid settings files fail closed as SettingsUnreadable.
            File.WriteAllText(settingsPath, "synthetic garbage");
            MacOpenAiRemoteCredits corrupt = Create();
            Check(corrupt.SettingsUnreadable && !corrupt.Settings.Enabled, "corrupt settings were not rejected.");
            await corrupt.StopAsync();

            File.WriteAllText(settingsPath, """{"enabled":true,"siteOrigin":null,"disconnectPending":false}""");
            MacOpenAiRemoteCredits noOrigin = Create();
            Check(noOrigin.SettingsUnreadable && !noOrigin.Settings.Enabled, "enabled settings without siteOrigin were accepted.");
            await noOrigin.StopAsync();

            Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "settings save left temporary files.");
        }
        finally { Directory.Delete(directory, recursive: true); }

        await VerifyOriginTokenPairingAsync();
        await VerifyUnknownPreviousOriginAsync();
        await VerifyRefreshBeforeRestoreAsync();
        await VerifyDailyLimitBeforeRestoreAsync();
        await VerifyAutoResumeAfterLoginRequiredAsync();
        await VerifyLoginRequiredDeleteFailureAsync();
        await VerifyUnmarkedDeleteFailureAsync();
        await VerifyDailyCountWriteErrorAsync();

        return "OpenAI remote credit (menu, Keychain/settings isolation, origin-token pairing safety, stored token never sent to another or unknown site, cache restore before first refresh, daily limit kept by a refresh right after a restart, manual GET /api/api-credits, Ok/Empty/None/Off/Unauthorized/Network/InvalidPayload/LoginRequired, stale/expired, off, pending disconnect, quit with setup open, automatic reads resume after LoginRequired)";
    }

    // Verifies that replacing origin/token never pairs a new token with the old origin when settings persistence fails.
    private static async Task VerifyOriginTokenPairingAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-pairing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string account = MacOpenAiRemoteCredits.KeychainAccount(directory);
            string settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var secrets = new FakeSecretStore();
            var prompt = new FakeSetupPrompt();
            var notes = new List<(string Text, bool Error, bool Open)>();
            var http = new HttpRecorder();
            DateTimeOffset clock = new(2035, 5, 2, 3, 0, 0, TimeSpan.Zero);

            bool failPreSave = false;
            bool failFinalSave = false;
            void SaveHook(string path, MacOpenAiRemoteSettings value)
            {
                if (failPreSave && !value.Enabled) throw new IOException("synthetic pre-save failure");
                if (failFinalSave && value.Enabled) throw new IOException("synthetic final-save failure");
                MacOpenAiRemoteSettings.Save(path, value);
            }

            var controller = new MacOpenAiRemoteCredits(
                store, secrets, prompt,
                (text, error, open) => notes.Add((text, error, open)),
                () => { },
                new FakeHttpHandler(http, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))),
                () => clock,
                saveSettings: SaveHook);
            controller.Start();

            // Initial setup fails at final save (no prior token): newly written token is rolled back and controller stays OFF.
            failFinalSave = true;
            prompt.Answer = () => new(SyntheticSiteOrigin, SyntheticToken);
            controller.Configure();
            await controller.Action;
            Check(!secrets.Values.ContainsKey(account) &&
                  controller.State.Mode == ApiCreditSourceMode.Off &&
                  !controller.Settings.Enabled &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "failed initial final save left orphan Keychain token or activated source.");
            notes.Clear();
            failFinalSave = false;

            // Normal initial setup succeeds.
            controller.Configure();
            await controller.Action;
            await controller.RestoreTask;
            Check(controller.State.Mode == ApiCreditSourceMode.Active &&
                  controller.Settings == new MacOpenAiRemoteSettings(true, SyntheticSiteOrigin, false) &&
                  secrets.Values[account] == SyntheticToken,
                "initial setup did not succeed.");
            notes.Clear();

            // Only the address is changed, without a token: refused before anything is written, and nothing is sent.
            (int writes, int deletes) = (secrets.Writes, secrets.Deletes);
            string savedText = File.ReadAllText(settingsPath);
            await store.WriteApiCreditCacheAsync(OldOpenAiCache(clock));
            prompt.Answer = () => new(SyntheticOtherOrigin, null);
            controller.Configure();
            await controller.Action;
            Check(prompt.LastHasStoredToken && http.Requests == 0 &&
                  (secrets.Writes, secrets.Deletes) == (writes, deletes) && secrets.Values[account] == SyntheticToken &&
                  File.ReadAllText(settingsPath) == savedText && controller.State.Mode == ApiCreditSourceMode.Active &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "changing only the site address kept the stored token, sent a request or changed something.");
            notes.Clear();
            Check(MacOpenAiRemoteCredits.CanKeepToken(SyntheticSiteOrigin, true, SyntheticSiteOrigin) &&
                  !MacOpenAiRemoteCredits.CanKeepToken(SyntheticSiteOrigin, true, SyntheticOtherOrigin) &&
                  !MacOpenAiRemoteCredits.CanKeepToken(null, true, SyntheticSiteOrigin) &&
                  !MacOpenAiRemoteCredits.CanKeepToken(SyntheticSiteOrigin, false, SyntheticSiteOrigin),
                "the setup window's rule for keeping the stored token is wrong.");

            // A Keychain read error is a failed setup, not "no token": the stored item stays even when the save would fail.
            secrets.ReadFails = failFinalSave = true;
            prompt.Answer = () => new(SyntheticOtherOrigin, SyntheticToken2);
            controller.Configure();
            await controller.Action;
            secrets.ReadFails = failFinalSave = false;
            Check((secrets.Writes, secrets.Deletes) == (writes, deletes) && secrets.Values[account] == SyntheticToken &&
                  File.ReadAllText(settingsPath) == savedText && http.Requests == 0 &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "a Keychain read error during setup changed the stored token or settings.");
            notes.Clear();

            // Pre-save (Enabled: false) fails when changing origin+token: Keychain is NOT touched, old pair stays intact.
            int writesBeforePreSaveFail = secrets.Writes;
            failPreSave = true;
            prompt.Answer = () => new(SyntheticOtherOrigin, SyntheticToken2);
            controller.Configure();
            await controller.Action;
            Check(secrets.Writes == writesBeforePreSaveFail &&
                  secrets.Values[account] == SyntheticToken &&
                  controller.State.Mode == ApiCreditSourceMode.Active &&
                  controller.Settings == new MacOpenAiRemoteSettings(true, SyntheticSiteOrigin, false) &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "pre-save failure touched Keychain or altered active origin-token pair.");
            notes.Clear();
            failPreSave = false;

            // Pre-save succeeds, Keychain writes new token, then final save fails: source stays OFF on disk/memory and Keychain rolls back.
            failFinalSave = true;
            prompt.Answer = () => new(SyntheticOtherOrigin, SyntheticToken2);
            controller.Configure();
            await controller.Action;
            Check(controller.State.Mode == ApiCreditSourceMode.Off &&
                  MacApiCredits.Section([controller], clock) is null &&
                  !MacOpenAiRemoteSettings.Load(settingsPath).Enabled &&
                  secrets.Values[account] == SyntheticToken &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "final save failure left source active or paired new token with old origin.");
            notes.Clear();

            // Refresh while OFF makes zero HTTP calls (never sends any token).
            controller.Refresh();
            Check(http.Requests == 0, "refresh after failed reconfigure made an HTTP call.");

            // The change is marked unfinished on disk, so the stored token is no longer offered for "keep".
            Check(MacOpenAiRemoteSettings.Load(settingsPath) is { Enabled: false, ConfigurePending: true } &&
                  controller.Settings.ConfigurePending,
                "an unfinished origin/token change was not marked pending.");

            // Final save fails again and this time the Keychain rollback fails too (the same state a crash between the
            // token write and the final save leaves): the new token sits beside the old origin.
            notes.Clear();
            failFinalSave = true;
            secrets.WriteFails = secret => secret == SyntheticToken;
            prompt.Answer = () => new(SyntheticOtherOrigin, SyntheticToken2);
            controller.Configure();
            await controller.Action;
            Check(secrets.Values[account] == SyntheticToken2 &&
                  MacOpenAiRemoteSettings.Load(settingsPath) is { Enabled: false, SiteOrigin: SyntheticSiteOrigin, ConfigurePending: true } &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "the failed rollback fixture did not leave the old origin beside the new token.");
            failFinalSave = false;
            secrets.WriteFails = null;
            await controller.StopAsync();

            // After a restart, keeping the stored token for the shown (old) origin is refused: the token must be entered
            // again, and nothing is sent until it is.
            notes.Clear();
            var restarted = new MacOpenAiRemoteCredits(
                store, secrets, prompt,
                (text, error, open) => notes.Add((text, error, open)),
                () => { },
                new FakeHttpHandler(http, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))),
                () => clock,
                saveSettings: SaveHook);
            restarted.Start();
            Check(restarted.State.Mode == ApiCreditSourceMode.Off && restarted.Settings.ConfigurePending,
                "restart after an unfinished change did not start OFF with the change still pending.");
            prompt.Answer = () => new(SyntheticSiteOrigin, null);
            restarted.Configure();
            await restarted.Action;
            Check(!prompt.LastHasStoredToken &&
                  restarted.State.Mode == ApiCreditSourceMode.Off && restarted.Settings.ConfigurePending &&
                  notes is [(MacOpenAiRemoteCredits.FailedText, true, true)],
                "an unfinished origin/token change let the stored token be kept for the old origin.");
            restarted.Refresh();
            Check(http.Requests == 0, "a refresh after an unfinished origin/token change sent a request.");

            // Entering the token again finishes the change and clears the mark.
            notes.Clear();
            prompt.Answer = () => new(SyntheticSiteOrigin, SyntheticToken);
            restarted.Configure();
            await restarted.Action;
            await restarted.RestoreTask;
            Check(restarted.State.Mode == ApiCreditSourceMode.Active && secrets.Values[account] == SyntheticToken &&
                  MacOpenAiRemoteSettings.Load(settingsPath) == new MacOpenAiRemoteSettings(true, SyntheticSiteOrigin, false) &&
                  !File.ReadAllText(settingsPath).Contains("configurePending", StringComparison.Ordinal),
                "re-entering the token did not finish the pending change.");

            await restarted.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static ApiCreditCache OldOpenAiCache(DateTimeOffset checkedAtUtc) =>
        new(UsageStore.ApiCreditCacheVersion, checkedAtUtc,
            new(ApiCreditProvider.OpenAI, null, "USD", 9.75m,
                [new(ApiCreditBucketKind.Purchased, "USD", 9.75m, 10m, null)], null));

    // Verifies that without a known previous site (settings unreadable or gone) a token left in the Keychain is not
    // offered or used, and that the saved reading of that unknown site is deleted when a new one is set up.
    private static async Task VerifyUnknownPreviousOriginAsync()
    {
        foreach (bool unreadable in new[] { true, false })
        {
            string directory = Path.Combine(Path.GetTempPath(), "openai-remote-unknown-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string account = MacOpenAiRemoteCredits.KeychainAccount(directory);
                string settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
                if (unreadable) File.WriteAllText(settingsPath, "synthetic garbage");
                DateTimeOffset clock = new(2035, 5, 2, 3, 0, 0, TimeSpan.Zero);
                var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
                await store.InitializeAsync();
                await store.WriteApiCreditCacheAsync(OldOpenAiCache(clock));
                var secrets = new FakeSecretStore();
                secrets.Values[account] = SyntheticToken;
                var prompt = new FakeSetupPrompt { Answer = () => new(SyntheticOtherOrigin, null) };
                var notes = new List<string>();
                var http = new HttpRecorder();
                var controller = new MacOpenAiRemoteCredits(
                    store, secrets, prompt, (text, _, _) => notes.Add(text), () => { },
                    new FakeHttpHandler(http, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))),
                    () => clock);
                controller.Start();
                notes.Clear();
                controller.Configure();
                await controller.Action;
                controller.Refresh();
                Check(!prompt.LastHasStoredToken && http.Requests == 0 && secrets.Writes == 0 && secrets.Deletes == 0 &&
                      !controller.Settings.Enabled && File.Exists(settingsPath) == unreadable &&
                      await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                      notes[0] == MacOpenAiRemoteCredits.FailedText,
                    "a stored token of an unknown site was kept for a new address.");

                prompt.Answer = () => new(SyntheticOtherOrigin, SyntheticToken2);
                controller.Configure();
                await controller.Action;
                await controller.RestoreTask;
                Check(controller.Settings == new MacOpenAiRemoteSettings(true, SyntheticOtherOrigin, false) &&
                      secrets.Values[account] == SyntheticToken2 && http.Requests == 0 &&
                      await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is null &&
                      MacApiCredits.Section([controller], clock)!.Rows.Single().ValueText == ApiCreditPanelModel.WaitingValue,
                    "the reading of an unknown previous site was shown for the new one.");
                await controller.StopAsync();
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }

    // Verifies that a cached balance the site said to drop (sign-in required) never comes back after a restart, even when
    // its delete failed: a real SQLite lock makes the delete fail, then the next start deletes the cache instead of
    // restoring it.
    private static async Task VerifyLoginRequiredDeleteFailureAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-purge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string databasePath = Path.Combine(directory, "burgerclock.db");
            string purgePath = Path.Combine(directory, MacOpenAiRemoteCredits.CachePurgeFileName);
            var store = new UsageStore(databasePath) { BusyTimeoutSeconds = 1 };
            await store.InitializeAsync();
            var secrets = new FakeSecretStore();
            var prompt = new FakeSetupPrompt { Answer = () => new(SyntheticSiteOrigin, SyntheticToken) };
            var notes = new List<(string Text, bool Error, bool Open)>();
            var http = new HttpRecorder();
            DateTimeOffset clock = new(2035, 5, 4, 3, 0, 0, TimeSpan.Zero);
            long seq = 0;
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond = (_, _) =>
                Task.FromResult(EnvelopeResponse(OkOpenAiState(12.00m, clock.AddMinutes(-1), null), clock, ++seq));
            MacOpenAiRemoteCredits Create() => new(
                store, secrets, prompt,
                (text, error, open) => notes.Add((text, error, open)),
                () => { },
                new FakeHttpHandler(http, (req, ct) => respond(req, ct)),
                () => clock,
                autoRefreshMinute: null);

            MacOpenAiRemoteCredits controller = Create();
            controller.Start();
            controller.Configure();
            await controller.Action;
            await controller.RestoreTask;
            controller.Refresh();
            await controller.RefreshTask;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null && !File.Exists(purgePath),
                "the purge fixture did not cache a synthetic balance.");

            // Sign-in required while another connection holds the write lock: the delete fails.
            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(
                new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                    Failure: new(ApiCreditFailureKind.LoginRequired, "openai.login")), clock, ++seq));
            using (var blocker = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString()))
            {
                blocker.Open();
                using SqliteCommand command = blocker.CreateCommand();
                command.CommandText = "BEGIN EXCLUSIVE;";
                command.ExecuteNonQuery();
                try
                {
                    controller.Refresh();
                    await controller.RefreshTask;
                }
                finally
                {
                    command.CommandText = "ROLLBACK;";
                    command.ExecuteNonQuery();
                }
            }
            Check(controller.State is { Reading: null, Failure.Kind: ApiCreditFailureKind.LoginRequired } &&
                  controller.State.CacheError ==
                      ApiCreditRemotePolicy.CacheDeleteErrorText + "\n" + ApiCreditRemotePolicy.DailyCountWriteErrorText &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  File.Exists(purgePath),
                "the locked delete fixture did not leave the old balance on disk with the purge mark.");
            await controller.StopAsync();

            // Restart: the old balance is deleted, not restored as a previous value.
            MacOpenAiRemoteCredits restarted = Create();
            restarted.Start();
            await restarted.RestoreTask;
            Check(restarted.State.Mode == ApiCreditSourceMode.Active && restarted.State.Reading is null &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is null && !File.Exists(purgePath) &&
                  http.Requests == 2,
                "a balance dropped for sign-in required came back after a restart.");

            // A later successful read caches normally again and nothing is purged on the next start.
            clock = clock.AddSeconds(61);
            respond = (_, _) => Task.FromResult(EnvelopeResponse(OkOpenAiState(13.00m, clock.AddMinutes(-1), null), clock, ++seq));
            restarted.Refresh();
            await restarted.RefreshTask;
            await restarted.StopAsync();
            MacOpenAiRemoteCredits third = Create();
            third.Start();
            await third.RestoreTask;
            Check(third.State.Reading?.TotalAvailable == 13.00m && third.State.IsPrevious && !File.Exists(purgePath),
                "a balance read after the purge was not restored on the next start.");
            await third.StopAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    // Neither the delete nor the purge mark reaches the disk (locked database, read-only folder). The old balance must
    // not come back on a reconnect to the same site, nor after a normal quit; a balance saved later must survive both.
    private static async Task VerifyUnmarkedDeleteFailureAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-unmarked-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string databasePath = Path.Combine(directory, "burgerclock.db");
            string purgePath = Path.Combine(directory, MacOpenAiRemoteCredits.CachePurgeFileName);
            var store = new UsageStore(databasePath) { BusyTimeoutSeconds = 1 };
            await store.InitializeAsync();
            var secrets = new FakeSecretStore();
            var prompt = new FakeSetupPrompt { Answer = () => new(SyntheticSiteOrigin, SyntheticToken) };
            var http = new HttpRecorder();
            DateTimeOffset clock = new(2035, 5, 4, 3, 0, 0, TimeSpan.Zero);
            long seq = 0;
            decimal amount = 12.00m;
            Task<HttpResponseMessage> Ok() =>
                Task.FromResult(EnvelopeResponse(OkOpenAiState(amount, clock.AddMinutes(-1), null), clock, ++seq));
            Task<HttpResponseMessage> LoginRequired() => Task.FromResult(EnvelopeResponse(
                new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                    Failure: new(ApiCreditFailureKind.LoginRequired, "openai.login")), clock, ++seq));
            Func<Task<HttpResponseMessage>> respond = Ok;
            MacOpenAiRemoteCredits Create() => new(
                store, secrets, prompt, (_, _, _) => { }, () => { },
                new FakeHttpHandler(http, (_, _) => respond()), () => clock, autoRefreshMinute: null);
            async Task RefreshAsync(MacOpenAiRemoteCredits target, Func<Task<HttpResponseMessage>> answer)
            {
                clock = clock.AddSeconds(61);
                respond = answer;
                int before = http.Requests;
                target.Refresh();
                await target.RefreshTask;
                Check(http.Requests == before + 1, "the purge fixture did not read the site.");
            }
            async Task<bool> SavedAsync() => await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null;
            async Task LockedAsync(Func<Task> work, bool readOnlyFolder)
            {
                using var blocker = new SqliteConnection(
                    new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
                blocker.Open();
                using SqliteCommand command = blocker.CreateCommand();
                command.CommandText = "BEGIN EXCLUSIVE;";
                command.ExecuteNonQuery();
                UnixFileMode mode = File.GetUnixFileMode(directory);
                if (readOnlyFolder) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                try { await work(); }
                finally
                {
                    File.SetUnixFileMode(directory, mode);
                    command.CommandText = "ROLLBACK;";
                    command.ExecuteNonQuery();
                }
            }
            async Task FailBothAsync(MacOpenAiRemoteCredits target)
            {
                await RefreshAsync(target, Ok);
                Check(await SavedAsync(), "the purge fixture did not save a synthetic balance.");
                await LockedAsync(() => RefreshAsync(target, LoginRequired), readOnlyFolder: true);
                Check(target.State.Reading is null && await SavedAsync() && !Path.Exists(purgePath),
                    "the fixture did not leave an unmarked old balance on disk.");
            }

            MacOpenAiRemoteCredits controller = Create();
            controller.Start();
            controller.Configure();
            await controller.Action;
            await controller.RestoreTask;

            // Reconnect to the same site, keeping the token, without a restart.
            await FailBothAsync(controller);
            prompt.Answer = () => new(SyntheticSiteOrigin, null);
            controller.Configure();
            await controller.Action;
            await controller.RestoreTask;
            Check(controller.State is { Mode: ApiCreditSourceMode.Active, Reading: null } && !await SavedAsync(),
                "a dropped balance came back on a reconnect to the same site.");

            // Quit: the mark is written once more, so the next start drops the old balance.
            await FailBothAsync(controller);
            await controller.StopAsync();
            Check(File.Exists(purgePath), "quitting did not mark the balance that could not be deleted.");
            controller = Create();
            controller.Start();
            await controller.RestoreTask;
            Check(controller.State.Reading is null && !await SavedAsync() && !File.Exists(purgePath),
                "a dropped balance came back after a quit.");

            // A balance saved after the failure is a new one: quitting must not mark it.
            await FailBothAsync(controller);
            amount = 13.00m;
            await RefreshAsync(controller, Ok);
            await controller.StopAsync();
            Check(!File.Exists(purgePath), "quitting marked a newly saved balance.");
            controller = Create();
            controller.Start();
            await controller.RestoreTask;
            Check(controller.State.Reading?.TotalAvailable == 13.00m, "a newly saved balance was dropped after a quit.");

            // The mark is there while the delete still waits for the database.
            bool markedWhileWaiting = false;
            await LockedAsync(async () =>
            {
                clock = clock.AddSeconds(61);
                respond = LoginRequired;
                controller.Refresh();
                while (!controller.RefreshTask.IsCompleted && !(markedWhileWaiting = File.Exists(purgePath)))
                    await Task.Delay(10);
            }, readOnlyFolder: false);
            await controller.RefreshTask;
            Check(markedWhileWaiting && !await SavedAsync() && !File.Exists(purgePath),
                "the balance was not marked before its delete waited for the database.");

            // A folder at the mark's path leaves it unknown whether a mark is set: show no balance, but delete none either.
            await RefreshAsync(controller, Ok);
            await controller.StopAsync();
            Directory.CreateDirectory(purgePath);
            controller = Create();
            controller.Start();
            await controller.RestoreTask;
            Check(controller.State is { Reading: null, CacheError: ApiCreditRemotePolicy.CacheReadErrorText } && await SavedAsync(),
                "a folder at the purge mark's path was taken for a mark or for no mark.");
            await controller.StopAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    // A failed save of the daily count stays visible whatever the site answers, and only until the next saved count.
    private static async Task VerifyDailyCountWriteErrorAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-count-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string databasePath = Path.Combine(directory, "burgerclock.db");
            var store = new UsageStore(databasePath);
            await store.InitializeAsync();
            string settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
            MacOpenAiRemoteSettings enabled = new(Enabled: true, SiteOrigin: SyntheticSiteOrigin, DisconnectPending: false);
            MacOpenAiRemoteSettings.Save(settingsPath, enabled);
            var secrets = new FakeSecretStore();
            secrets.Values[MacOpenAiRemoteCredits.KeychainAccount(directory)] = SyntheticToken;
            DateTimeOffset clock = new(2035, 5, 4, 3, 0, 0, TimeSpan.Zero);
            long seq = 0;
            void Execute(string sql)
            {
                using var connection = new SqliteConnection(
                    new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
                connection.Open();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
            Task<HttpResponseMessage> Envelope(ApiCreditState state) =>
                Task.FromResult(EnvelopeResponse(state, clock, ++seq));
            Task<HttpResponseMessage> Ok() => Envelope(OkOpenAiState(12.00m, clock.AddMinutes(-1), null));
            Func<Task<HttpResponseMessage>> respond = Ok;
            var http = new HttpRecorder();
            async Task<MacOpenAiRemoteCredits> StartAsync()
            {
                var source = new MacOpenAiRemoteCredits(
                    store, secrets, new FakeSetupPrompt(), (_, _, _) => { }, () => { },
                    new FakeHttpHandler(http, (_, _) => respond()), () => clock, autoRefreshMinute: null);
                source.Start();
                await source.RestoreTask;
                return source;
            }
            MacOpenAiRemoteCredits controller = await StartAsync();
            async Task RefreshAsync(Func<Task<HttpResponseMessage>> answer)
            {
                clock = clock.AddSeconds(61);
                respond = answer;
                controller.Refresh();
                await controller.RefreshTask;
            }
            // The error shown on the next KST day while a locked database holds up the save of its first count.
            async Task<string?> FirstCountOfNextDayAsync()
            {
                clock = clock.AddDays(1);
                respond = Ok;
                string? shown = null;
                using (var blocker = new SqliteConnection(
                    new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString()))
                {
                    blocker.Open();
                    using SqliteCommand command = blocker.CreateCommand();
                    command.CommandText = "BEGIN EXCLUSIVE;";
                    command.ExecuteNonQuery();
                    controller.Refresh();
                    while (shown is null && !controller.RefreshTask.IsCompleted)
                    {
                        if (controller.State is { DailyCountUsed: 1 } counted) shown = counted.CacheError;
                        else await Task.Delay(10);
                    }
                    command.CommandText = "ROLLBACK;";
                    command.ExecuteNonQuery();
                }
                await controller.RefreshTask;
                return shown;
            }
            const string countError = ApiCreditRemotePolicy.DailyCountWriteErrorText;
            foreach (string change in new[] { "INSERT", "UPDATE" })
                Execute($"CREATE TRIGGER reject_count_{change} BEFORE {change} ON AppMetadata " +
                    "WHEN NEW.Key LIKE 'ApiCreditDailyCount.%' BEGIN SELECT RAISE(ABORT, 'synthetic'); END;");
            await RefreshAsync(Ok);
            Check(controller.State is { Reading.TotalAvailable: 12.00m, CacheError: countError, DailyCountUsed: 1 } &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null &&
                  await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI) is null &&
                  MacApiCredits.Section([controller], clock)!.Rows.Single().Detail.Contains(countError, StringComparison.Ordinal),
                "a saved balance hid the failed save of the daily count.");

            (string Name, Func<Task<HttpResponseMessage>> Answer)[] answers =
            [
                ("off", () => Envelope(new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Off))),
                ("empty", () => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))),
                ("network", () => Task.FromException<HttpResponseMessage>(new HttpRequestException("synthetic network down"))),
                ("sign-in", () => Envelope(new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                    Failure: new(ApiCreditFailureKind.LoginRequired, "openai.login"))))
            ];
            foreach (var (name, answer) in answers)
            {
                await RefreshAsync(answer);
                string error = controller.State.CacheError;
                Check(name == "sign-in" ? error == countError : error.EndsWith("\n" + countError, StringComparison.Ordinal),
                    $"the answer '{name}' hid the failed save of the daily count or its own text.");
            }

            Check(await FirstCountOfNextDayAsync() == "",
                "yesterday's count error was shown again while today's first count was being saved.");

            // Turning the source off keeps the error with the day's count; the next KST day drops it.
            controller.Off();
            await controller.Action;
            Check(controller.State is { Mode: ApiCreditSourceMode.Off, CacheError: countError, DailyCountUsed: 1 },
                "turning the source off lost the failed save of the daily count.");
            DateTimeOffset today = clock;
            clock = today.AddDays(-1);
            Check(controller.State is { CacheError: countError, DailyCountUsed: 1 }, "rollback hid the count write error.");
            clock = today.AddDays(1);
            Check(controller.State is { CacheError: "", DailyCountUsed: 0 }, "yesterday's count error was still shown.");
            clock = today;
            await controller.StopAsync();

            // A failed repair still caps today. A later restart can repair the count.
            Execute("DROP TRIGGER reject_count_INSERT; " +
                "INSERT INTO AppMetadata(Key,Value) VALUES('ApiCreditDailyCount.v1.OpenAI','{') " +
                "ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;");
            MacOpenAiRemoteSettings.Save(settingsPath, enabled);
            int before = http.Requests;
            controller = await StartAsync();
            controller.Refresh();
            await controller.RefreshTask;
            Check(controller.State is { CacheError: ApiCreditMonitor.DailyCountCorruptErrorText,
                      DailyCountUsed: ApiCreditMonitor.DailyRefreshLimit } && http.Requests == before,
                "a failed repair did not keep the cap and corruption notice.");
            Check(await FirstCountOfNextDayAsync() == "",
                "yesterday's damaged count was shown again while today's first count was being saved.");
            await controller.StopAsync();

            Execute("DROP TRIGGER reject_count_UPDATE;");
            before = http.Requests;
            string purgePath = Path.Combine(directory, MacOpenAiRemoteCredits.CachePurgeFileName);
            Directory.CreateDirectory(purgePath);
            controller = await StartAsync();
            const string both = ApiCreditRemotePolicy.CacheReadErrorText + "\n" + ApiCreditMonitor.DailyCountCorruptErrorText;
            Check(controller.State is { Reading: null, CacheError: both } &&
                  MacApiCredits.Section([controller], clock)!.Rows.Single().Detail.Contains(both, StringComparison.Ordinal),
                "an unreadable purge mark hid the corrupt count.");
            Check(await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI) ==
                      new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, ApiCreditMonitor.KstDateKey(clock),
                          ApiCreditMonitor.DailyRefreshLimit) && http.Requests == before,
                "a damaged count was not replaced with today's cap.");
            clock = clock.AddDays(1);
            Check(controller.State is { CacheError: ApiCreditRemotePolicy.CacheReadErrorText, DailyCountUsed: 0 },
                "the next day should drop only the count notice.");
            clock = clock.AddDays(-1);
            await controller.StopAsync();
            Directory.Delete(purgePath);

            controller = await StartAsync();
            controller.Refresh();
            await controller.RefreshTask;
            Check(controller.State.DailyCountUsed == ApiCreditMonitor.DailyRefreshLimit && http.Requests == before,
                "a same-day restart did not enforce the repaired cap.");
            await controller.StopAsync();

            clock = clock.AddDays(1);
            controller = await StartAsync();
            await RefreshAsync(Ok);
            Check(http.Requests == before + 1 && controller.State is { DailyCountUsed: 1, CacheError: "" },
                "the repaired cap blocked a restart on the next KST day.");
            await controller.StopAsync();

            // A transient read failure must leave the previous count for the retry.
            Execute("ALTER TABLE AppMetadata RENAME TO unavailable;");
            controller = await StartAsync();
            await RefreshAsync(Ok);
            Execute("ALTER TABLE unavailable RENAME TO AppMetadata;");
            Check(controller.State is { DailyCountUsed: 0, CacheError: ApiCreditMonitor.DailyCountReadErrorText } &&
                  http.Requests == before + 1 && await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI) is { Count: 1 },
                "a transient read failure changed the saved count or allowed a lookup.");
            await RefreshAsync(Ok);
            Check(controller.State is { DailyCountUsed: 2, CacheError: "" } && http.Requests == before + 2,
                "a retry did not resume the saved count.");
            await controller.StopAsync();

            var recorded = clock;
            clock = recorded.AddDays(-1);
            controller = await StartAsync();
            await RefreshAsync(Ok);
            Check(controller.State.DailyCountDateKst == ApiCreditMonitor.KstDateKey(clock) &&
                  controller.State.DailyCountUsed == 3 && http.Requests == before + 3 &&
                  await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI) ==
                      new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, ApiCreditMonitor.KstDateKey(recorded), 3),
                "a restart one day earlier did not increment the original count under its recorded date.");
            clock = recorded;
            Check(controller.State.DailyCountUsed == 3, "the remote count was lost on return to the recorded date.");
            await controller.StopAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    // Verifies that when manual Refresh acquires gate before startup RestoreAsync, SQLite cache is restored first
    // so Empty (204) and network errors preserve the previous cached balance.
    private static async Task VerifyRefreshBeforeRestoreAsync()
    {
        foreach (bool networkError in new[] { false, true })
        {
            string directory = Path.Combine(Path.GetTempPath(), "openai-remote-race-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string account = MacOpenAiRemoteCredits.KeychainAccount(directory);
                string settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
                var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
                await store.InitializeAsync();

                DateTimeOffset clock = new(2035, 5, 3, 3, 0, 0, TimeSpan.Zero);
                DateTimeOffset windowsCheckedAt = clock.AddMinutes(-12);
                var seededReading = OkOpenAiState(21.50m, windowsCheckedAt, clock.AddDays(7)).Reading!;
                await store.WriteApiCreditCacheAsync(new(UsageStore.ApiCreditCacheVersion, windowsCheckedAt, seededReading));
                MacOpenAiRemoteSettings.Save(settingsPath, new(Enabled: true, SiteOrigin: SyntheticSiteOrigin, DisconnectPending: false));

                var secrets = new FakeSecretStore();
                secrets.Values[account] = SyntheticToken;
                var prompt = new FakeSetupPrompt();
                var http = new HttpRecorder();
                var releaseRestore = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

                Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond = networkError
                    ? (_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException("synthetic network down"))
                    : (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));

                var controller = new MacOpenAiRemoteCredits(
                    store, secrets, prompt,
                    (_, _, _) => { },
                    () => { },
                    new FakeHttpHandler(http, respond),
                    () => clock,
                    beforeBackgroundRestore: () => releaseRestore.Task);

                controller.Start();
                // Refresh wins the race to gate while RestoreAsync is still paused on releaseRestore.
                controller.Refresh();
                await controller.RefreshTask;

                ApiCreditRowText rowBeforeRestore = MacApiCredits.Section([controller], clock)!.Rows.Single();
                Check(http.Requests == 1 &&
                      rowBeforeRestore.ValueText.Contains("$21.50 (이전)", StringComparison.Ordinal) &&
                      rowBeforeRestore.ValueText.Contains(ApiCreditPanelModel.FormatCheckedStamp(windowsCheckedAt), StringComparison.Ordinal) &&
                      await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI) is not null,
                    $"manual refresh before RestoreAsync lost cached balance on {(networkError ? "network error" : "204 Empty")}.");

                // Releasing RestoreAsync afterward must be a no-op and preserve the state.
                releaseRestore.TrySetResult();
                await controller.RestoreTask;
                ApiCreditRowText rowAfterRestore = MacApiCredits.Section([controller], clock)!.Rows.Single();
                Check(rowAfterRestore.ValueText.Contains("$21.50 (이전)", StringComparison.Ordinal),
                    "late RestoreAsync altered already-restored state.");

                await controller.StopAsync();
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }

    // A manual refresh right after a restart, before the saved daily count was read, must still stop at the daily limit.
    private static async Task VerifyDailyLimitBeforeRestoreAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-limit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            DateTimeOffset clock = new(2035, 5, 3, 3, 0, 0, TimeSpan.Zero);
            const int limit = ApiCreditMonitor.DailyRefreshLimit;
            var spent = new ApiCreditDailyCount(UsageStore.ApiCreditDailyCountVersion, ApiCreditMonitor.KstDateKey(clock), limit);
            await store.WriteApiCreditDailyCountAsync(ApiCreditProvider.OpenAI, spent);
            MacOpenAiRemoteSettings.Save(Path.Combine(directory, MacOpenAiRemoteSettings.FileName),
                new(Enabled: true, SiteOrigin: SyntheticSiteOrigin, DisconnectPending: false));
            var secrets = new FakeSecretStore();
            secrets.Values[MacOpenAiRemoteCredits.KeychainAccount(directory)] = SyntheticToken;
            var http = new HttpRecorder();
            var notes = new List<(string Text, bool Error, bool Open)>();
            var releaseRestore = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var controller = new MacOpenAiRemoteCredits(
                store, secrets, new FakeSetupPrompt(),
                (text, error, open) => notes.Add((text, error, open)),
                () => { },
                new FakeHttpHandler(http, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))),
                () => clock,
                beforeBackgroundRestore: () => releaseRestore.Task);

            controller.Start();
            controller.Refresh();
            await controller.RefreshTask;
            Check(http.Requests == 0 && !controller.State.IsRefreshing &&
                  await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI) == spent &&
                  notes is [(var blocked, false, true)] && blocked == ApiCreditPanelModel.RefreshBlockMessage(
                      new(false, ApiCreditRefreshBlockReason.DailyLimitReached, 0, limit, limit)),
                "a refresh right after a restart went over the daily limit or was not explained.");

            releaseRestore.TrySetResult();
            await controller.RestoreTask;
            var recorded = clock;
            clock = recorded.AddDays(-1);
            controller.Refresh();
            await controller.RefreshTask;
            Check(http.Requests == 0 && controller.State.DailyCountUsed == limit &&
                  controller.State.DailyCountDateKst == ApiCreditMonitor.KstDateKey(clock),
                "a one-day rollback bypassed the remote daily limit.");
            clock = recorded.AddDays(-2);
            Check(controller.State.DailyCountUsed == 0, "a far-future date blocked today's requests.");

            // The next KST day reads again.
            clock = recorded.AddDays(1);
            controller.Refresh();
            await controller.RefreshTask;
            Check(http.Requests == 1 && await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI) is { Count: 1 } next &&
                  next.DateKst == ApiCreditMonitor.KstDateKey(clock), "the next KST day did not read again.");
            await controller.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // The automatic loop stops on LoginRequired. A later manual read that succeeds must start it again.
    private static async Task VerifyAutoResumeAfterLoginRequiredAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "openai-remote-auto-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            MacOpenAiRemoteSettings.Save(Path.Combine(directory, MacOpenAiRemoteSettings.FileName),
                new(Enabled: true, SiteOrigin: SyntheticSiteOrigin, DisconnectPending: false));
            var secrets = new FakeSecretStore();
            secrets.Values[MacOpenAiRemoteCredits.KeychainAccount(directory)] = SyntheticToken;

            DateTimeOffset clock = new(2035, 5, 4, 3, 0, 0, TimeSpan.Zero);
            long seq = 0;
            bool loginRequired = true;
            var http = new HttpRecorder();
            // Each wait of the automatic loop for its next hour; the check decides when that hour comes.
            var waits = System.Threading.Channels.Channel.CreateUnbounded<TaskCompletionSource>();
            async Task<TaskCompletionSource?> NextWaitAsync()
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { return await waits.Reader.ReadAsync(limit.Token); }
                catch (OperationCanceledException) { return null; }
            }

            var controller = new MacOpenAiRemoteCredits(
                store, secrets, new FakeSetupPrompt(), (_, _, _) => { }, () => { },
                new FakeHttpHandler(http, (_, _) => Task.FromResult(EnvelopeResponse(loginRequired
                    ? new(ApiCreditProvider.OpenAI, Mode: ApiCreditSourceMode.Active,
                        Failure: new(ApiCreditFailureKind.LoginRequired, "openai.login"))
                    : OkOpenAiState(9.00m, clock.AddMinutes(-2), null), clock, ++seq))),
                () => clock,
                waitForAutoWake: async (wake, _, token) =>
                {
                    var due = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    waits.Writer.TryWrite(due);
                    using var waiting = CancellationTokenSource.CreateLinkedTokenSource(token);
                    Task signal = wake.WaitAsync(waiting.Token);
                    if (await Task.WhenAny(signal, due.Task) == signal)
                    {
                        await signal;
                        return true;
                    }
                    waiting.Cancel();
                    try { await signal; return true; }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
                });
            controller.Start();
            await controller.RestoreTask;

            TaskCompletionSource? first = await NextWaitAsync();
            Check(first is not null, "the automatic loop did not start.");
            first!.SetResult();
            for (int i = 0; i < 100 && controller.State.Failure?.Kind != ApiCreditFailureKind.LoginRequired; i++)
                await Task.Delay(50);
            await controller.RefreshTask;
            Check(http.Requests == 1 && controller.State.Failure?.Kind == ApiCreditFailureKind.LoginRequired,
                "the automatic read did not report LoginRequired.");

            clock = clock.AddSeconds(61);
            loginRequired = false;
            controller.Refresh();
            await controller.RefreshTask;
            Check(http.Requests == 2 && controller.State is { Failure: null, Reading.TotalAvailable: 9.00m },
                "the manual read after LoginRequired did not succeed.");
            TaskCompletionSource? resumed = await NextWaitAsync();
            Check(resumed is not null, "automatic reads did not resume after a successful manual read.");

            clock = clock.AddHours(1);
            resumed!.SetResult();
            for (int i = 0; i < 100 && http.Requests < 3; i++) await Task.Delay(50);
            await controller.RefreshTask;
            Check(http.Requests == 3, "the resumed automatic loop did not read.");
            await controller.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
