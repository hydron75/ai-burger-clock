namespace AiBurgerClock;

internal static class WindowsApiCreditChecks
{
    private sealed class SyntheticReader : IApiCreditPageReader
    {
        internal int Calls { get; private set; }

        public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new ApiCreditPageLoad(url, provider == ApiCreditProvider.OpenAI
                ? "Credit Grants\nUSD\nReceived\tState\tBalance\tExpires\nApr 01, 2035\tAvailable\tUS$8.00 / US$10.00\t-"
                : "Billing\nCredit balance\n$2.50"));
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
        foreach (var site in CreditSite.Supported)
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
        return count;
    }

    internal static async Task CheckUiAsync(Control dispatcher, UsageStore store, Action<bool, string> check)
    {
        var host = new WindowsApiCredits(dispatcher, store, () => { });
        try
        {
            host.Start();
            foreach (var site in CreditSite.Supported)
            {
                using var menu = host.CreateMenu(dispatcher, site.Provider);
                check(menu.Text == $"API 크레딧 · {site.Provider}" && menu.DropDownItems.Cast<ToolStripItem>()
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
            check(labels.Length == 2 && labels[0].Bottom <= labels[1].Top && labels[1].Bottom <= box.Height,
                "Two credit rows fit without overlap");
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
            var other = site == CreditSite.Claude ? CreditSite.OpenAI : CreditSite.Claude;
            string dir = Directory.CreateTempSubdirectory("abc-credit-isolation-").FullName;
            try
            {
                var isolated = new UsageStore(Path.Combine(dir, "synthetic.db"));
                await isolated.InitializeAsync();
                foreach (var item in CreditSite.Supported)
                {
                    WindowsApiCredits.Save(Path.Combine(dir, item.SettingsFile), new(Enabled: true));
                    Directory.CreateDirectory(Path.Combine(dir, item.Profile));
                    await isolated.WriteApiCreditCacheAsync(new(UsageStore.ApiCreditCacheVersion, DateTimeOffset.UtcNow,
                        new(item.Provider, null, "USD", 0m, [], null)));
                }
                var pair = new WindowsApiCredits(dispatcher, isolated, () => { });
                try
                {
                    pair.Start();
                    pair.TurnOff(site.Provider);
                    check(pair.Section?.Rows.Single().Provider == other.Provider &&
                        WindowsApiCredits.Load(Path.Combine(dir, other.SettingsFile)).Enabled &&
                        Directory.Exists(Path.Combine(dir, other.Profile)) &&
                        await isolated.ReadApiCreditCacheAsync(other.Provider) is not null &&
                        Directory.Exists(Path.Combine(dir, site.Profile)) &&
                        await isolated.ReadApiCreditCacheAsync(site.Provider) is not null, "Off retains profile and cache");
                    await pair.LogoutAsync(site.Provider);
                    check(!Directory.Exists(Path.Combine(dir, site.Profile)) &&
                        WindowsApiCredits.Load(Path.Combine(dir, site.SettingsFile)) == new ApiCreditProviderSettings() &&
                        await isolated.ReadApiCreditCacheAsync(site.Provider) is null, "Logout clears only selected provider");
                    check(Directory.Exists(Path.Combine(dir, other.Profile)) &&
                        WindowsApiCredits.Load(Path.Combine(dir, other.SettingsFile)).Enabled &&
                        await isolated.ReadApiCreditCacheAsync(other.Provider) is not null &&
                        pair.Section?.Rows.Single().Provider == other.Provider, "Other profile, settings and cache preserved");
                }
                finally { await pair.StopAsync(); }
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
