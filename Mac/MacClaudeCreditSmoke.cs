using AppKit;
using CoreGraphics;
using Foundation;
using WebKit;

namespace AiBurgerClock;

// Claude API credit host, part of the native smoke: the read script in a real web view and reading window (in-memory
// store, synthetic page, no network), the reading loop with a synthetic view and clock, the menu and setting file with a fake web side,
// and the popover section. All names and amounts are synthetic. The sign-in itself is a manual check.
internal static class MacClaudeCreditSmoke
{
    private const ApiCreditProvider Claude = ApiCreditProvider.Claude;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Claude credits: " + message);
    }

    // Shaped like the real page where it matters: block elements inside the table cells, which makes WebKit's innerText
    // separate those cells with line breaks instead of tabs.
    private const string Page = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"></head><body>
        <h1>Billing</h1><h2>Credit balance</h2><p>Synthetic explanation</p><p>$12.50</p><p>Buy credits</p>
        <h2>Promotional credits</h2>
        <table><thead><tr><th><div>Name</div></th><th><div>Balance</div></th><th><div>Applies to</div><div></div></th>
        <th><div>Expires</div></th><th><div>Date granted</div></th></tr></thead>
        <tbody><tr><td><div>Synthetic grant</div></td><td><div>$3.00 / $5.00</div></td><td><div>Synthetic use</div></td>
        <td><div>Mar 5, 2035</div></td><td><div>Jan 2, 2035</div></td></tr></tbody></table>
        <h2>Payment methods</h2></body></html>
        """;

    internal static async Task<string> VerifyScriptAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        async Task<string?> Read(string html, string address)
        {
            var navigation = new MacGeminiNavigationDelegate();
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            navigation.Finished = () => loaded.TrySetResult();
            navigation.Failed = () => loaded.TrySetException(new InvalidOperationException("synthetic page did not load"));
            var web = new WKWebView(new CGRect(0, 0, 1100, 800),
                new WKWebViewConfiguration { WebsiteDataStore = WKWebsiteDataStore.NonPersistentDataStore })
            { NavigationDelegate = navigation };
            // The window of a real read: transparent and click-through, but ordered in (see CreateReadingWindow).
            NSWindow window = MacClaudeCreditWeb.CreateReadingWindow(web);
            try
            {
                Check(window.IsVisible && window.AlphaValue == 0 && window.IgnoresMouseEvents,
                    "the reading window is not ordered in, transparent and click-through.");
                using var content = new NSString(html);
                using var url = new NSUrl(address);
                web.LoadHtmlString(content, url);
                await loaded.Task.WaitAsync(limit.Token);
                return await MacGeminiWebKit.EvaluateAsync(web, MacClaudeCreditPage.ReadScript, limit.Token);
            }
            finally { MacGeminiWebKit.Release(window, web); }
        }
        static ApiCreditParseResult Parse(string? text) => MacClaudeCreditPage.Parse(new(ApiCreditPages.ClaudeUrl, text));

        ApiCreditParseResult billing = Parse(await Read(Page, ApiCreditPages.ClaudeUrl));
        Check(billing.IsSuccess && billing.Reading!.Buckets.Count == 2 && billing.Reading.TotalAvailable == 15.50m,
            $"the synthetic billing table was not read ({billing.Failure?.Rule}).");
        Check(await Read(Page.Replace("</body>", "<input type=\"email\"></body>"), ApiCreditPages.ClaudeUrl) == "Sign in",
            "a sign-in form on the billing address was not reported as sign-in.");
        Check(await Read(Page, "https://platform.claude.com/dashboard") is null, "text left a page that is not the billing page.");
        return "Claude credit read script on a synthetic billing table (WebKit cells rebuilt as tabs), sign-in form and other page";
    }

    private sealed class FakeView : MacClaudeCreditPage.IView
    {
        internal long Now;
        internal int Reopens;
        internal Action<FakeView>? Step;
        internal string HintText = "";
        internal string? Text;
        public string Url { get; set; } = ApiCreditPages.ClaudeUrl;
        public bool Loading { get; set; }
        public bool Failed { get; set; }
        public bool Away { get; set; }
        public void Reopen() => Reopens++;
        public void Hint(string text) => HintText = text;
        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Text);

        // Advances the synthetic clock instead of waiting; a loop that never ends fails after ten synthetic minutes.
        internal Task<ApiCreditPageLoad> Run(bool signIn) => MacClaudeCreditPage.ReadAsync(this, signIn, (delay, _) =>
        {
            Now += (long)delay.TotalMilliseconds;
            if (Now > 600_000) throw new InvalidOperationException("Claude credits: the reading loop did not end.");
            Step?.Invoke(this);
            return Task.CompletedTask;
        }, () => Now, CancellationToken.None);
    }

    private const string Billing = "Billing\nCredit balance\n$2.50";

    internal static async Task<string> VerifyLoopAsync()
    {
        static bool Parsed(ApiCreditPageLoad page) => MacClaudeCreditPage.Parse(page).IsSuccess;
        const string console = "https://platform.claude.com/dashboard";

        // The signed-out screen on the billing address is waited on without a deadline.
        var waiting = new FakeView
        {
            Text = "Sign in",
            Step = view => { if (view.Now >= 120_000) view.Text = Billing; }
        };
        Check(Parsed(await waiting.Run(signIn: true)) && waiting.Now >= 120_000 && waiting.Reopens == 0 &&
              waiting.HintText == MacClaudeCreditPage.Guide, "the sign-in window did not wait for the billing page to parse.");

        // Signed in elsewhere in the console: billing is opened once, and not while the user is in another app.
        var moved = new FakeView
        {
            Url = console,
            Away = true,
            Step = view =>
            {
                if (view.Now >= 20_000) view.Away = false;
                if (view.Now >= 40_000) { view.Url = ApiCreditPages.ClaudeUrl; view.Text = Billing; }
                else if (view.Now <= 20_000 && view.Reopens != 0) throw new InvalidOperationException("Claude credits: reopened while away.");
            }
        };
        Check(Parsed(await moved.Run(signIn: true)) && moved.Reopens == 1, "billing was not reopened exactly once.");

        foreach (string page in new[] { "check-email", "enter-code", "login", "auth/callback" })
            Check(!MacClaudeCreditPage.IsReturnPage("https://platform.claude.com/" + page), $"'{page}' is not waited on.");
        Check(MacClaudeCreditPage.IsReturnPage(console) && !MacClaudeCreditPage.IsReturnPage(ApiCreditPages.ClaudeUrl) &&
              !MacClaudeCreditPage.IsReturnPage("https://platform.claude.com.example.invalid/"), "return pages are misjudged.");

        // A billing page that stays unreadable ends after 30 s with the failure.
        var unreadable = new FakeView { Text = "Billing\nAccess denied" };
        ApiCreditPageLoad denied = await unreadable.Run(signIn: true);
        Check(MacClaudeCreditPage.Parse(denied).Failure?.Kind == ApiCreditFailureKind.FormatChanged &&
              unreadable.Now is >= 30_000 and < 35_000 && unreadable.HintText == MacClaudeCreditPage.CheckingGuide,
              "an unreadable billing page did not end the sign-in after 30 s.");

        // Hidden read: off the billing page ends after 5 s with the origin only; an unreadable page after 12 s.
        var outside = new FakeView { Url = "https://platform.claude.com/login?synthetic=1" };
        ApiCreditPageLoad left = await outside.Run(signIn: false);
        Check(left is { FinalUrl: "https://platform.claude.com/", Text: null } && outside.Now is >= 5000 and < 7000 && outside.Reopens == 0,
            "a hidden read outside billing did not end with the origin.");
        var signedOut = new FakeView { Text = "Sign in" };
        Check(MacClaudeCreditPage.Parse(await signedOut.Run(signIn: false)).Failure?.Kind == ApiCreditFailureKind.LoginRequired &&
              signedOut.Now is >= 12_000 and < 14_000, "a signed-out hidden read was not reported after 12 s.");
        var failed = new FakeView { Failed = true };
        Check((await failed.Run(signIn: false)).FinalUrl is null, "a failed load was not reported.");
        return "credit sign-in waiting/reopen-once/30 s give-up and hidden read limits on a synthetic clock";
    }

    private sealed class FakeWeb : IMacClaudeCreditWeb
    {
        internal int Loads, Deletes, Focused;
        internal bool DeleteFails;
        // Null: the sign-in window stays open until CloseLogin or cancellation.
        internal Func<ApiCreditParseResult?>? Login;
        private TaskCompletionSource<ApiCreditParseResult?>? open;

        public bool LoginOpen => open is not null;
        public void FocusLogin() => Focused++;

        public async Task<ApiCreditParseResult?> LoginAsync(CancellationToken cancellationToken)
        {
            if (Login is not null) return Login();
            open = new(TaskCreationOptions.RunContinuationsAsynchronously);
            try { return await open.Task.WaitAsync(cancellationToken); }
            finally { open = null; }
        }

        public void CloseLogin() => open?.TrySetResult(null);

        public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Loads);
            return Task.FromResult(new ApiCreditPageLoad(url, Billing));
        }

        public Task DeleteStoreAsync()
        {
            Deletes++;
            return DeleteFails ? Task.FromException(new IOException("synthetic")) : Task.CompletedTask;
        }
    }

    internal static async Task<string> VerifyControllerAsync(NSMenu contextMenu, MacClaudeCredits appController)
    {
        string[] items = ["지금 조회", "로그인…", "끄기", "로그아웃"];
        Check(contextMenu.Items.Contains(appController.MenuItem) && appController.MenuItem.Title == "API 크레딧 · Claude" &&
              appController.MenuItem.Submenu!.Items.Select(item => item.Title).SequenceEqual(items),
            "the right-click menu has no 'API 크레딧 · Claude' submenu with the four items.");
        Check(appController.Items == (false, false, false, false) && appController.Section(DateTimeOffset.UtcNow) is null,
            "a smoke run started the app's credit monitor.");
        // The sign-in window's Edit menu: there with paste, and taking it away works in an app that had no main menu.
        static bool Pastes() => NSApplication.SharedApplication.MainMenu?.Items.Any(entry =>
            entry.Submenu?.Items.Any(item => item.KeyEquivalent == "v" && item.Action?.Name == "paste:") == true) == true;
        Check(!Pastes(), "the app has a paste menu before the sign-in window.");
        Action removeEditMenu = MacClaudeCreditWeb.InstallEditMenu();
        Check(Pastes(), "the sign-in Edit menu has no paste.");
        removeEditMenu();
        Check(!Pastes(), "the sign-in Edit menu stayed after the window.");

        string directory = Path.Combine(Path.GetTempPath(), "claude-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Check(MacClaudeCreditWeb.StoreId(directory) == MacClaudeCreditWeb.StoreId(directory + Path.DirectorySeparatorChar + ".") &&
                  MacClaudeCreditWeb.StoreId(directory) != MacClaudeCreditWeb.StoreId(directory + "-other"),
                "the sign-in store does not follow the data folder.");
            string settingsPath = Path.Combine(directory, MacClaudeCredits.SettingsFile);
            Check(MacClaudeCredits.Load(settingsPath) == new ApiCreditProviderSettings(), "a missing setting is not off.");
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var web = new FakeWeb();
            var notes = new List<(string Text, bool Error, bool Open)>();
            MacClaudeCredits Create() => new(store, web, (text, error, open) => notes.Add((text, error, open)), () => { });
            async Task<ApiCreditRowText> ReadingAsync(MacClaudeCredits credits)
            {
                for (int turn = 0; turn < 250; turn++)
                {
                    if (credits.Section(DateTimeOffset.UtcNow) is { } section && section.Rows[0].ValueText.Contains('$'))
                        return section.Rows[0];
                    await Task.Delay(20);
                }
                throw new InvalidOperationException("Claude credits: the synthetic reading did not arrive.");
            }

            MacClaudeCredits first = Create();
            first.Start();
            first.UpdateMenu();
            Check(first.Items == (false, true, false, true) && first.Section(DateTimeOffset.UtcNow) is null && web.Loads == 0,
                "a fresh start is not off with sign-in and logout usable.");
            web.Login = () => null;
            first.Login();
            await first.Action;
            Check(!File.Exists(settingsPath) && notes.Count == 0 && web.Loads == 0, "closing the sign-in window changed something.");
            web.Login = () => new(Failure: new(ApiCreditFailureKind.FormatChanged, "synthetic"));
            first.Login();
            await first.Action;
            Check(!File.Exists(settingsPath) && web.Loads == 0 && notes is [(_, true, true)] &&
                  notes[0].Text == ApiCreditPanelModel.FailureMessage(ApiCreditFailureKind.FormatChanged) + MacClaudeCredits.LoginFailedSuffix,
                "an unreadable billing page did not end with the failure notice.");
            notes.Clear();
            web.Login = () => MacClaudeCreditPage.Parse(new(ApiCreditPages.ClaudeUrl, Billing));
            first.Login();
            await first.Action;
            ApiCreditRowText row = await ReadingAsync(first);
            first.UpdateMenu();
            Check(MacClaudeCredits.Load(settingsPath) is { Enabled: true, LogoutPending: false } && web.Loads == 1 &&
                  row.ValueText.Contains("$2.50", StringComparison.Ordinal) && first.Items == (true, false, true, true),
                "a completed sign-in did not save the setting and read once.");
            first.Refresh();
            Check(web.Loads == 1 && notes is [(var blocked, false, true)] &&
                  blocked.StartsWith("잠시 후 다시 조회 가능", StringComparison.Ordinal), "a second read within 60 s was not explained.");
            notes.Clear();
            await first.StopAsync();

            MacClaudeCredits second = Create();
            second.Start();
            ApiCreditRowText restored = await ReadingAsync(second);
            Check(web.Loads == 1 && restored.ValueText.Contains("(이전)", StringComparison.Ordinal),
                "a restart read the page instead of restoring the saved reading.");
            second.Off();
            await second.Action;
            Check(MacClaudeCredits.Load(settingsPath) == new ApiCreditProviderSettings() &&
                  second.Section(DateTimeOffset.UtcNow) is null && web.Deletes == 0, "'끄기' did not switch off and keep the sign-in.");

            // A logout that cannot remove the sign-in data stays pending, blocks sign-in and is retried at the next start.
            web.DeleteFails = true;
            second.Logout();
            await second.Action;
            second.UpdateMenu();
            Check(web.Deletes == 1 && MacClaudeCredits.Load(settingsPath) is { LogoutPending: true, Enabled: false } &&
                  notes is [(MacClaudeCredits.PendingText, true, true)] && second.Items == (false, false, false, true),
                "a failed logout did not stay pending.");
            Check(await store.ReadApiCreditCacheAsync(Claude) is null, "logout kept the saved reading.");
            notes.Clear();
            await second.StopAsync();
            web.DeleteFails = false;
            MacClaudeCredits third = Create();
            third.Start();
            await third.Action;
            Check(web.Deletes == 2 && MacClaudeCredits.Load(settingsPath) == new ApiCreditProviderSettings() && notes.Count == 0,
                "the pending logout was not finished at the next start.");

            // Quitting with the sign-in window open closes it and ends.
            web.Login = null;
            third.Login();
            for (int turn = 0; turn < 250 && !web.LoginOpen; turn++) await Task.Delay(20);
            third.Login();
            third.UpdateMenu();
            Check(web.LoginOpen && web.Focused == 1 && third.Items.Login, "the open sign-in window cannot be brought back.");
            await third.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(!web.LoginOpen && third.Action.IsCompleted, "quitting did not close the sign-in window.");

            File.WriteAllText(settingsPath, "synthetic garbage");
            MacClaudeCredits broken = Create();
            Check(broken.SettingsUnreadable && !broken.Settings.Enabled, "an unreadable setting is not off.");
            await broken.StopAsync();
            Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "the setting save left a temporary file.");
        }
        finally { Directory.Delete(directory, recursive: true); }
        return "credit menu off/sign-in/one read/60 s notice/restart without a read/off/pending logout/quit with the window open";
    }

    internal static string VerifyPanel(MacStatusPanel panel, ScheduleSnapshot snapshot, IReadOnlyList<ProviderStatus> states,
        IReadOnlyList<QuotaState> quotas, DateTimeOffset now)
    {
        ApiCreditSectionText Section(DateTimeOffset expires) => ApiCreditPanelModel.Section(
        [
            new(Claude, ApiCreditSourceMode.Active,
                new(Claude, null, "USD", 12345.67m,
                    [new(ApiCreditBucketKind.Promotional, "USD", 12345.67m, 20000m, expires, "Synthetic grant")], expires),
                CheckedAtUtc: now.AddMinutes(-1), LastSuccessfulCheckUtc: now.AddMinutes(-1))
        ], now)!;
        void Show(ApiCreditSectionText? credits) =>
            panel.Update(snapshot, states, quotas, false, now.AddMinutes(5), "", creditText: credits);

        Show(null);
        CGSize before = panel.FitFor(900);
        Check(panel.CreditBoxes.Count == 0, "a credit box is shown while the source is off.");
        foreach (DateTimeOffset expires in new[] { now.AddDays(30), now.AddMinutes(-1) })
        {
            ApiCreditSectionText section = Section(expires);
            Show(section);
            panel.FitFor(900);
            panel.Verify(snapshot, states, quotas);
            var (box, heading, value, detail, interactive) = panel.CreditBoxes.Single();
            Check(heading == "Claude" && value == section.Rows[0].ValueText && detail == section.Rows[0].Detail &&
                  !interactive && box.Frame.Width > 0 && box.Frame.Height > 0, "the credit box differs from the shared row.");
            Check(panel.CreditBelowCheckTimes, "the status check times are under the credit box.");
            // #281: the pointer over the credit box must not be taken for a Provider row.
            box.MouseEntered(null!);
            box.MouseExited(null!);
            MacDetailTip.Metrics tip = MacDetailTip.Measure(detail);
            Check(tip.PlacedCharacters == tip.Characters, "the credit detail tip is cut off.");
        }
        foreach (nfloat usable in new nfloat[] { 776, 616 })
        {
            panel.FitFor(usable);
            panel.Verify(snapshot, states, quotas);
        }
        Show(null);
        CGSize after = panel.FitFor(900);
        Check(panel.CreditBoxes.Count == 0 && after == before, "switching the source off did not restore the popover.");
        panel.Verify(snapshot, states, quotas);
        return "credit section apart from the quota boxes (read-only, shared text, hover, short screens, removed when off)";
    }
}
