namespace AiBurgerClock;

internal static class WindowsClaudeCreditChecks
{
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
            Check(Directory.GetFiles(dir).Length == 1, "atomic save leaves no temporary files");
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
