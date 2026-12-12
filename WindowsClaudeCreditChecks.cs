namespace AiBurgerClock;

internal static class WindowsClaudeCreditChecks
{
    private sealed class SyntheticReader : IApiCreditPageReader
    {
        internal int Calls { get; private set; }

        public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new ApiCreditPageLoad(url, "Billing\nCredit balance\n$2.50"));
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
        Check(WindowsClaudeCreditWeb.Parse(new(billing, "Billing\nCredit balance\n$2.50")).IsSuccess, "billing parsed");
        foreach (string? text in new[] { null, "Sign in", "Verify you are human", "Billing\nAccess denied" })
            Check(!WindowsClaudeCreditWeb.Parse(new(billing, text)).IsSuccess, "billing address alone never signs in");
        Check(!WindowsClaudeCreditWeb.IsReturnPage("https://platform.claude.com/check-email"), "wait for the mail link");
        Check(!WindowsClaudeCreditWeb.IsReturnPage("https://platform.claude.com/enter-code"), "wait for pasted code");
        Check(!WindowsClaudeCreditWeb.IsReturnPage(billing), "billing stays open");
        Check(!WindowsClaudeCreditWeb.IsReturnPage("https://platform.claude.com/login"), "login stays open");
        Check(!WindowsClaudeCreditWeb.IsReturnPage("https://platform.claude.com/auth/callback"), "auth stays open");
        Check(!WindowsClaudeCreditWeb.IsReturnPage("https://platform.claude.com.example.org/"), "untrusted origin");
        Check(WindowsClaudeCreditWeb.IsReturnPage("https://platform.claude.com/dashboard"), "return to console");
        Check(WindowsClaudeCreditWeb.Profile != WindowsGeminiWebSession.ProfileName, "independent profiles");

        string dir = Directory.CreateTempSubdirectory("abc-credit-checks-").FullName;
        try
        {
            string path = Path.Combine(dir, "settings.json");
            Check(WindowsClaudeCredits.Load(path) == new ApiCreditProviderSettings(), "default off");
            WindowsClaudeCredits.Save(path, new(Enabled: true));
            Check(WindowsClaudeCredits.Load(path).Enabled, "restart enabled");
            const ApiCreditProvider claude = ApiCreditProvider.Claude;
            var reader = new SyntheticReader();
            var now = new DateTimeOffset(2035, 4, 15, 0, 0, 0, TimeSpan.Zero);
            var store = new UsageStore(Path.Combine(dir, "synthetic.db"));
            await store.InitializeAsync();
            var enabled = new ApiCreditSettings(Claude: WindowsClaudeCredits.Load(path));
            using (var monitor = new ApiCreditMonitor(reader, store, enabled, utcNow: () => now))
            {
                await monitor.RestoreCacheAsync(claude);
                await monitor.RefreshProviderIfRequestedAsync(claude);
                Check(reader.Calls == 0, "enabled startup does not request a read before login");
                monitor.SetProviderOff(claude);
                WindowsClaudeCredits.ActivateAfterLogin(monitor);
                await monitor.RefreshProviderIfRequestedAsync(claude);
                var row = ApiCreditPanelModel.Section(monitor.Snapshot(), now)!.Rows.Single();
                Check(reader.Calls == 1 && row.ValueText.Contains("$2.50"), "login reads once and displays the result");
                Check(row.Refresh.DailyCountUsed == 1 && row.Refresh.CooldownRemainingSeconds == 60,
                    "login read counts and starts cooldown");
                monitor.SetProviderOff(claude);
                WindowsClaudeCredits.ActivateAfterLogin(monitor);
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
                WindowsClaudeCredits.ActivateAfterLogin(capped);
                await capped.RefreshProviderIfRequestedAsync(claude);
                var row = ApiCreditPanelModel.Section(capped.Snapshot(), now)!.Rows.Single();
                Check(reader.Calls == 1 && row.Refresh.Reason == ApiCreditRefreshBlockReason.DailyLimitReached &&
                    row.Detail.Contains(ApiCreditPanelModel.RefreshBlockMessage(row.Refresh)),
                    "daily cap keeps login active, skips the read and displays the shared limit message");
                await capped.StopAsync();
            }
            foreach (bool failCache in new[] { true, false })
            {
                WindowsClaudeCredits.Save(path, new(LogoutPending: true));
                bool attempted = false;
                try
                {
                    await WindowsClaudeCredits.CleanAsync(
                        () => failCache ? Task.FromException(new IOException()) : Task.CompletedTask,
                        () => { attempted = true; return failCache ? Task.CompletedTask : Task.FromException(new IOException()); });
                    throw new InvalidOperationException("logout failure ignored");
                }
                catch (IOException) { }
                Check(attempted && WindowsClaudeCredits.Load(path).LogoutPending, "profile attempted and pending retained");
            }
            Check(Directory.GetFiles(dir, "settings.json*").Length == 1, "atomic save leaves no temporary files");
        }
        finally { Directory.Delete(dir, true); }
        return count;
    }

    internal static async Task CheckUiAsync(Control dispatcher, UsageStore store, Action<bool, string> check)
    {
        var host = new WindowsClaudeCredits(dispatcher, store, () => { });
        try
        {
            host.Start();
            using var menu = host.CreateMenu(dispatcher);
            check(menu.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text)
                .SequenceEqual(new[] { "지금 조회", "로그인…", "끄기", "로그아웃" }), "Claude credit menu order");
            check(host.Section is null && host.Refresh() == ApiCreditPanelModel.RefreshBlockMessage(
                new(false, ApiCreditRefreshBlockReason.Inactive)), "Claude credit starts off without a read");
            using var panel = new AccountQuotaView { Size = new Size(342, 214) };
            var now = DateTimeOffset.UtcNow;
            var section = ApiCreditPanelModel.Section([new(ApiCreditProvider.Claude, ApiCreditSourceMode.Active,
                CooldownUntilUtc: now.AddSeconds(60))], now)!;
            panel.UpdateQuotas([], now, credits: section);
            var row = panel.Controls["ClaudeCreditBox"]!.Controls.OfType<Label>().Last();
            check(row.Text == section.Rows.Single().Text && row.AccessibleDescription!.Contains("잠시 후 다시 조회 가능"),
                "Claude credit row and cooldown use shared text");
            panel.UpdateQuotas([], now);
            check(!panel.Controls.ContainsKey("ClaudeCreditBox"), "credit row hidden when off");
        }
        finally { await host.StopAsync(); }
    }
}
