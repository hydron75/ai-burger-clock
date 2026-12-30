using AppKit;
using CoreGraphics;
using Foundation;
using Microsoft.Data.Sqlite;
using WebKit;

namespace AiBurgerClock;

// API credit hosts (Claude, Google AI), part of the native smoke: the read scripts in a real web view and reading window
// (in-memory store, synthetic pages, no network), the reading loop with a synthetic view and clock, the menus and setting
// files with a fake web side, and the popover section. All names, amounts and the billing account ID are synthetic. The
// sign-ins are manual checks.
internal static class MacApiCreditSmoke
{
    private static readonly MacApiCreditSite Claude = MacApiCreditSite.Claude;
    private const string Account = "01AAAA-BBBBBB-CCCCCC";
    // The menu and controller site has no billing account; Google below is the one of the synthetic account.
    private static readonly MacApiCreditSite GoogleAi = MacApiCreditSite.GoogleAi;
    private static readonly MacApiCreditSite Google = MacApiCreditSite.Google(Account);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("API credits: " + message);
    }

    // Shaped like the real pages where it matters: block elements inside the table cells, which makes WebKit's innerText
    // separate those cells with line breaks instead of tabs.
    private const string ClaudePage = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"></head><body>
        <h1>Billing</h1><h2>Credit balance</h2><p>Synthetic explanation</p><p>$12.50</p><p>Buy credits</p>
        <h2>Promotional credits</h2>
        <table><thead><tr><th><div>Name</div></th><th><div>Balance</div></th><th><div>Applies to</div><div></div></th>
        <th><div>Expires</div></th><th><div>Date granted</div></th></tr></thead>
        <tbody><tr><td><div>Synthetic grant</div></td><td><div>$3.00 / $5.00</div></td><td><div>Synthetic use</div></td>
        <td><div>Mar 5, 2035</div></td><td><div>Jan 2, 2035</div></td></tr></tbody></table>
        <h2>Payment methods</h2></body></html>
        """;

    private const string GooglePage = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"></head><body>
        <nav><div>Billing</div><div>Credits</div></nav><h1>Credits</h1><p>Filter</p>
        <table><thead><tr><th><div>Credit name</div></th><th><div>Status</div></th><th><div>Percentage remaining</div></th>
        <th><div>Remaining value</div></th><th><div>Original value</div></th><th><div>Type</div></th>
        <th><div>Credit ID</div></th><th><div>Scope</div></th><th><div>Start date</div></th><th><div>End date</div></th>
        <th><div></div></th></tr></thead>
        <tbody><tr><td><div>Synthetic grant A</div></td><td><div>Available</div></td><td><div>80%</div></td>
        <td><div>$12.50</div></td><td><div>$20.00</div></td><td><div>One-time</div></td><td><div>SYNTH-1</div></td>
        <td><div>Synthetic scope</div></td><td><div>April 1, 2035</div></td><td><div>July 1, 2035</div></td><td></td></tr>
        <tr><td><div>Synthetic grant B</div></td><td><div>Available</div></td><td><div>50%</div></td>
        <td><div>$5.00</div></td><td><div>$10.00</div></td><td><div>One-time</div></td><td><div>SYNTH-2</div></td>
        <td><div>Synthetic scope</div></td><td><div>April 1, 2035</div></td><td><div>August 1, 2035</div></td><td></td></tr>
        </tbody></table></body></html>
        """;

    // A billing text each shared parser accepts, as the fake pages return it.
    private static string Billing(MacApiCreditSite site) => site.PicksAccount
        ? "Billing\nCredits\nCredit name\tStatus\tPercentage remaining\tRemaining value\tOriginal value\tEnd date\n" +
          "Synthetic CREDIT_TYPE_MONTHLY grant\tAvailable\t50%\t$2.50\t$5.00\tJuly 1, 2035"
        : "Billing\nCredit balance\n$2.50";

    internal static async Task<string> VerifyScriptAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        async Task<string?> Read(MacApiCreditSite site, string html, string address)
        {
            var navigation = new MacGeminiNavigationDelegate();
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            navigation.Finished = () => loaded.TrySetResult();
            navigation.Failed = () => loaded.TrySetException(new InvalidOperationException("synthetic page did not load"));
            var web = new WKWebView(new CGRect(0, 0, 1100, 800),
                new WKWebViewConfiguration { WebsiteDataStore = WKWebsiteDataStore.NonPersistentDataStore })
            { NavigationDelegate = navigation };
            // The window of a real read: transparent and click-through, but ordered in (see CreateReadingWindow).
            NSWindow window = MacApiCreditWeb.CreateReadingWindow(site, web);
            try
            {
                Check(window.IsVisible && window.AlphaValue == 0 && window.IgnoresMouseEvents,
                    "the reading window is not ordered in, transparent and click-through.");
                using var content = new NSString(html);
                using var url = new NSUrl(address);
                web.LoadHtmlString(content, url);
                await loaded.Task.WaitAsync(limit.Token);
                return await MacGeminiWebKit.EvaluateAsync(web, site.ReadScript, limit.Token);
            }
            finally { MacGeminiWebKit.Release(window, web); }
        }

        foreach (var (site, page, total, other) in new[]
        {
            (Claude, ClaudePage, 15.50m, Google),
            (Google, GooglePage, 17.50m, Claude)
        })
        {
            ApiCreditParseResult billing = MacApiCreditPage.Parse(site, new(site.PageUrl, await Read(site, page, site.PageUrl)));
            Check(billing.IsSuccess && billing.Reading!.Buckets.Count == 2 && billing.Reading.TotalAvailable == total,
                $"the synthetic {site.Name} billing table was not read ({billing.Failure?.Rule}).");
            Check(await Read(site, page.Replace("</body>", "<input type=\"password\"></body>"), site.PageUrl) == "Sign in",
                $"a sign-in form on the {site.Name} billing address was not reported as sign-in.");
            Check(await Read(site, page, "https://" + site.Host + "/dashboard") is null &&
                  await Read(site, page, other.PageUrl) is null,
                $"text left a page that is not the {site.Name} billing page.");
        }
        // The billing home and another account's credit page are not read.
        Check(await Read(Google, GooglePage, ApiCreditPages.GoogleBillingHomeUrl) is null &&
              await Read(Google, GooglePage, ApiCreditPages.GoogleBillingUrl("02AAAA-BBBBBB-CCCCCC")) is null,
            "text left a Google page that is not the confirmed account's credit page.");
        Check(Google.At(Google.PageUrl) == Google && GoogleAi.At(Google.PageUrl) == Google &&
              GoogleAi.At(ApiCreditPages.GoogleBillingHomeUrl) is null && Claude.At(Google.PageUrl) is null &&
              Google.ToString() == "Google AI", "a read address is matched to the wrong site, or a site prints its address.");
        return "credit read scripts on synthetic Claude and Google billing tables (WebKit cells rebuilt as tabs), sign-in forms and other pages";
    }

    private sealed class FakeView(MacApiCreditSite site) : MacApiCreditPage.IView
    {
        internal long Now;
        internal int Reopens;
        internal Action<FakeView>? Step;
        internal string HintText = "";
        internal string? Text;
        public string Url { get; set; } = site.PageUrl;
        public bool Loading { get; set; }
        public bool Failed { get; set; }
        public bool Away { get; set; }
        public void Reopen() => Reopens++;
        public void Hint(string text) => HintText = text;
        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Text);

        // Advances the synthetic clock instead of waiting; a loop that never ends fails after ten synthetic minutes.
        internal Task<ApiCreditPageLoad> Run(bool signIn) => MacApiCreditPage.ReadAsync(site, this, signIn, (delay, _) =>
        {
            Now += (long)delay.TotalMilliseconds;
            if (Now > 600_000) throw new InvalidOperationException("API credits: the reading loop did not end.");
            Step?.Invoke(this);
            return Task.CompletedTask;
        }, () => Now, CancellationToken.None);
    }

    internal static async Task<string> VerifyLoopAsync()
    {
        foreach (var (site, console, signInPage) in new[]
        {
            (Claude, "https://platform.claude.com/dashboard", "https://platform.claude.com/login?synthetic=1"),
            (Google, "https://console.cloud.google.com/home/dashboard", "https://accounts.google.com/v3/signin/identifier?synthetic=1")
        })
        {
            bool Parsed(ApiCreditPageLoad page) => MacApiCreditPage.Parse(site, page).IsSuccess;
            string billing = Billing(site);

            // The signed-out screen on the billing address is waited on without a deadline.
            var waiting = new FakeView(site)
            {
                Text = "Sign in",
                Step = view => { if (view.Now >= 120_000) view.Text = billing; }
            };
            Check(Parsed(await waiting.Run(signIn: true)) && waiting.Now >= 120_000 && waiting.Reopens == 0 &&
                  waiting.HintText == site.Guide, "the sign-in window did not wait for the billing page to parse.");

            // Signed in elsewhere in the console: billing is opened once, and not while the user is in another app.
            var moved = new FakeView(site)
            {
                Url = console,
                Away = true,
                Step = view =>
                {
                    if (view.Now >= 20_000) view.Away = false;
                    if (view.Now >= 40_000) { view.Url = site.PageUrl; view.Text = billing; }
                    else if (view.Now <= 20_000 && view.Reopens != 0) throw new InvalidOperationException("API credits: reopened while away.");
                }
            };
            Check(Parsed(await moved.Run(signIn: true)) && moved.Reopens == 1, "billing was not reopened exactly once.");

            string origin = "https://" + site.Host + "/";
            foreach (string page in new[] { "check-email", "enter-code", "login", "auth/callback" })
                Check(!MacApiCreditPage.IsReturnPage(site, origin + page), $"'{page}' is not waited on.");
            Check(MacApiCreditPage.IsReturnPage(site, console) && !MacApiCreditPage.IsReturnPage(site, site.PageUrl) &&
                  !MacApiCreditPage.IsReturnPage(site, "https://" + site.Host + ".example.invalid/") &&
                  !MacApiCreditPage.IsReturnPage(site, "https://accounts.google.com/ServiceLogin"), "return pages are misjudged.");

            // A billing page that stays unreadable ends after 30 s with the failure.
            var unreadable = new FakeView(site) { Text = "Billing\nAccess denied" };
            ApiCreditPageLoad denied = await unreadable.Run(signIn: true);
            Check(MacApiCreditPage.Parse(site, denied).Failure?.Kind == ApiCreditFailureKind.FormatChanged &&
                  unreadable.Now is >= 30_000 and < 35_000 && unreadable.HintText == site.CheckingGuide,
                  "an unreadable billing page did not end the sign-in after 30 s.");

            // Hidden read: off the billing page ends after 5 s with the origin only; an unreadable page after 12 s.
            var outside = new FakeView(site) { Url = signInPage };
            ApiCreditPageLoad left = await outside.Run(signIn: false);
            Check(left.Text is null && left.FinalUrl == new Uri(signInPage).GetLeftPart(UriPartial.Authority) + "/" &&
                  outside.Now is >= 5000 and < 7000 && outside.Reopens == 0, "a hidden read outside billing did not end with the origin.");
            var signedOut = new FakeView(site) { Text = "Sign in" };
            Check(MacApiCreditPage.Parse(site, await signedOut.Run(signIn: false)).Failure?.Kind == ApiCreditFailureKind.LoginRequired &&
                  signedOut.Now is >= 12_000 and < 14_000, "a signed-out hidden read was not reported after 12 s.");
            var failed = new FakeView(site) { Failed = true };
            Check((await failed.Run(signIn: false)).FinalUrl is null, "a failed load was not reported.");
        }
        await VerifyAccountChoiceAsync();
        return "credit sign-in waiting/reopen-once/30 s give-up and hidden read limits on a synthetic clock (both providers), " +
               "and the billing account confirmed by the button only";
    }

    private sealed class FakeAccountView : MacApiCreditPage.IAccountView
    {
        internal int Turns;
        internal bool Offered;
        internal string? Confirmed;
        internal Action<FakeAccountView>? Step;
        public string Url { get; set; } = ApiCreditPages.GoogleBillingHomeUrl;
        public bool Loading { get; set; }
        public bool Failed { get; set; }
        public bool Away => false;
        public void Reopen() { }
        public void Hint(string text) { }
        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
        public void Offer(bool canConfirm) => Offered = canConfirm;

        public string? TakeConfirmed()
        {
            string? value = Confirmed;
            Confirmed = null;
            return value;
        }

        internal Task<string?> Run() => MacApiCreditPage.ChooseAccountAsync(this, (_, _) =>
        {
            if (++Turns > 1000) throw new InvalidOperationException("API credits: the account choice did not end.");
            Step?.Invoke(this);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static async Task VerifyAccountChoiceAsync()
    {
        var offers = new List<bool>();
        var view = new FakeAccountView
        {
            Step = page =>
            {
                offers.Add(page.Offered);
                if (page.Turns == 3) page.Url = "https://console.cloud.google.com/billing/" + Account;
                if (page.Turns == 5) page.Loading = true;
                if (page.Turns == 6) page.Loading = false;
                // Nothing ends the wait but the press, however long the account page is shown.
                if (page.Turns == 200) page.Confirmed = Account;
            }
        };
        Check(await view.Run() == Account && view.Turns == 200, "the billing account was taken without the button.");
        Check(!offers[2] && offers[4] && !offers[5] && offers[7],
            "the confirm button is not enabled exactly while a billing account is shown and loaded.");
        Check(await new FakeAccountView { Failed = true }.Run() is null, "a failed billing home was not reported.");
    }

    private sealed class FakeWeb(MacApiCreditSite site) : IMacApiCreditWeb
    {
        internal int Loads, Deletes, Focused;
        internal bool DeleteFails;
        internal string BillingAccount = Account;
        // Set: page loads wait for it (holds a read back so a check sees the state before it).
        internal Task? LoadGate;
        // Pause the balance save after the daily count has been saved.
        internal SemaphoreSlim? SaveGate;
        // Set: the page shows this text instead of the billing page.
        internal string? PageText;
        // Null: the sign-in window stays open until CloseLogin or cancellation.
        internal Func<MacApiCreditLogin?>? Login;
        private TaskCompletionSource<MacApiCreditLogin?>? open;

        public bool LoginOpen => open is not null;
        public void FocusLogin() => Focused++;

        public async Task<MacApiCreditLogin?> LoginAsync(CancellationToken cancellationToken)
        {
            if (Login is not null) return Login();
            open = new(TaskCreationOptions.RunContinuationsAsynchronously);
            try { return await open.Task.WaitAsync(cancellationToken); }
            finally { open = null; }
        }

        public void CloseLogin() => open?.TrySetResult(null);

        public async Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
            CancellationToken cancellationToken)
        {
            MacApiCreditSite read = site.PicksAccount ? MacApiCreditSite.Google(BillingAccount) : site;
            Check(provider == site.Provider && url == read.PageUrl, "a provider was asked for another page.");
            Interlocked.Increment(ref Loads);
            if (LoadGate is { } gate) await gate.WaitAsync(cancellationToken);
            if (SaveGate is { } save) await save.WaitAsync(cancellationToken);
            return new ApiCreditPageLoad(url, PageText ?? Billing(read));
        }

        public Task DeleteStoreAsync()
        {
            Deletes++;
            return DeleteFails ? Task.FromException(new IOException("synthetic")) : Task.CompletedTask;
        }
    }

    // A completed sign-in as the web side reports it.
    private static MacApiCreditLogin SignedIn(MacApiCreditSite site, string account = Account)
    {
        MacApiCreditSite read = site.PicksAccount ? MacApiCreditSite.Google(account) : site;
        return new(MacApiCreditPage.Parse(read, new(read.PageUrl, Billing(read))), read.AccountId);
    }

    internal static async Task<string> VerifyControllerAsync(NSMenu contextMenu, IReadOnlyList<MacApiCredits> appControllers)
    {
        string[] items = ["지금 조회", "로그인…", "끄기", "로그아웃"];
        Check(appControllers.Select(item => item.Site).SequenceEqual([Claude, GoogleAi]) &&
              appControllers.Select(item => item.MenuItem.Title).SequenceEqual(["API 크레딧 · Claude", "API 크레딧 · Google AI"]),
            "the app does not have the Claude and Google AI credit menus.");
        foreach (MacApiCredits app in appControllers)
        {
            Check(contextMenu.Items.Contains(app.MenuItem) && app.MenuItem.Submenu!.Items.Select(item => item.Title).SequenceEqual(items),
                "a credit submenu is missing from the right-click menu or lacks the four items.");
            Check(app.Items == (false, false, false, false), "a smoke run started the app's credit monitor.");
        }
        Check(MacApiCredits.Section(appControllers, DateTimeOffset.UtcNow) is null, "a smoke run shows a credit section.");

        // The sign-in windows' Edit menu: there with paste until the last window gives it up, in an app without a main menu.
        static bool Pastes() => NSApplication.SharedApplication.MainMenu?.Items.Any(entry =>
            entry.Submenu?.Items.Any(item => item.KeyEquivalent == "v" && item.Action?.Name == "paste:") == true) == true;
        Check(!Pastes(), "the app has a paste menu before a sign-in window.");
        Action first = MacApiCreditWeb.InstallEditMenu();
        Action second = MacApiCreditWeb.InstallEditMenu();
        Check(Pastes(), "the sign-in Edit menu has no paste.");
        first();
        first();
        Check(Pastes(), "closing one of two sign-in windows took the paste menu from the other.");
        second();
        Check(!Pastes(), "the sign-in Edit menu stayed after the windows.");

        // Store and setting names are those of 0.16.0 for Claude: changing them would sign the user out on update.
        Check(MacApiCreditWeb.StoreId(Claude, "/synthetic") == "c0def477-5219-10fd-f660-03dc4dcc14a5" &&
              MacApiCreditWeb.StoreId(GoogleAi, "/synthetic") == "19c9f905-123a-fb73-14e9-8b3e6cd1a865" &&
              MacApiCreditWeb.StoreId(Google, "/synthetic") == "19c9f905-123a-fb73-14e9-8b3e6cd1a865" &&
              MacApiCredits.SettingsFile(Claude) == "claude-api-credit-settings.json" &&
              MacApiCredits.SettingsFile(GoogleAi) == "google-api-credit-settings.json",
            "a sign-in store or setting file name changed.");

        foreach (MacApiCreditSite site in MacApiCreditSite.All) await VerifyLifecycleAsync(site);
        await VerifyIndependenceAsync();
        await VerifyAccountChangeAsync();
        await VerifyClaudeSignInFromOffAsync();
        foreach (MacApiCreditSite site in MacApiCreditSite.All) await VerifyFailedCacheDeleteAsync(site);
        await VerifyClaudeSignInRequiredAsync();
        await MacVisibleReadsSmoke.VerifyAsync();
        VerifyScreenState();
        return "credit menus off/sign-in/one read/60 s notice/restart without a read/off/pending logout/quit with the window open " +
               "(both providers), one provider's logout leaving the other alone, a sign-in that cannot drop the previous reading staying off, " +
               "a Claude sign-in after sign-in required reading at once, and hourly Claude reads put off while the screen is off or locked " +
               $"(synthetic screen and clock; the real screen is {(MacScreenState.IsVisible() ? "visible" : "off or locked")} now)";
    }

    private static void VerifyScreenState()
    {
        static NSDictionary Session(bool locked, bool shown) => NSDictionary.FromObjectsAndKeys(
            [NSNumber.FromBoolean(locked), NSNumber.FromBoolean(shown)],
            [new NSString("CGSSessionScreenIsLocked"), new NSString("kCGSSessionOnConsoleKey")]);
        Check(MacScreenState.IsShown(Session(false, true)) && !MacScreenState.IsShown(Session(true, true)) &&
              !MacScreenState.IsShown(Session(false, false)) && MacScreenState.IsShown(new NSDictionary()),
            "a locked screen or another user's session counts as visible, or an unlocked one does not.");
    }

    private static bool CoolingDown(ApiCreditState state) =>
        !state.IsRefreshing && state.CooldownUntilUtc > DateTimeOffset.UtcNow;

    private static async Task<ApiCreditRowText> ReadingAsync(MacApiCredits credits, bool restored = false, SemaphoreSlim? heldSave = null)
    {
        for (int turn = 0; turn < 250; turn++)
        {
            if (MacApiCredits.Section([credits], DateTimeOffset.UtcNow) is { } section && section.Rows[0].ValueText.Contains('$'))
            {
                var state = credits.State;
                if (heldSave is not null)
                {
                    heldSave.Release();
                    heldSave = null;
                    Check(state.IsRefreshing && state.CooldownUntilUtc is null, "the delayed save did not hold the read open.");
                }
                if (restored ? !state.IsRefreshing : CoolingDown(state)) return section.Rows[0];
            }
            await Task.Delay(20);
        }
        throw new InvalidOperationException($"API credits: the synthetic {credits.Site.Name} reading did not arrive.");
    }

    private static async Task VerifyLifecycleAsync(MacApiCreditSite site)
    {
        string directory = Path.Combine(Path.GetTempPath(), "api-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Check(MacApiCreditWeb.StoreId(site, directory) == MacApiCreditWeb.StoreId(site, directory + Path.DirectorySeparatorChar + ".") &&
                  MacApiCreditWeb.StoreId(site, directory) != MacApiCreditWeb.StoreId(site, directory + "-other"),
                "the sign-in store does not follow the data folder.");
            string settingsPath = Path.Combine(directory, MacApiCredits.SettingsFile(site));
            ApiCreditProviderSettings Saved() => MacApiCredits.Load(site, settingsPath).Settings;
            string? expected = site.PicksAccount ? Account : null;
            // The billing account is in the setting file until logout.
            bool Forgotten() => !File.ReadAllText(settingsPath).Contains(Account, StringComparison.Ordinal);
            Check(Saved() == new ApiCreditProviderSettings(), "a missing setting is not off.");
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var web = new FakeWeb(site);
            var notes = new List<(string Text, bool Error, bool Open)>();
            MacApiCredits Create() => new(site, store, web, (text, error, open) => notes.Add((text, error, open)), () => { });

            MacApiCredits first = Create();
            first.Start();
            first.UpdateMenu();
            Check(first.Items == (false, true, false, true) && MacApiCredits.Section([first], DateTimeOffset.UtcNow) is null && web.Loads == 0,
                "a fresh start is not off with sign-in and logout usable.");
            web.Login = () => null;
            first.Login();
            await first.Action;
            Check(!File.Exists(settingsPath) && notes.Count == 0 && web.Loads == 0, "closing the sign-in window changed something.");
            web.Login = () => new(new(Failure: new(ApiCreditFailureKind.FormatChanged, "synthetic")), expected);
            first.Login();
            await first.Action;
            Check(!File.Exists(settingsPath) && web.Loads == 0 && notes is [(_, true, true)] &&
                  notes[0].Text == ApiCreditPanelModel.FailureMessage(ApiCreditFailureKind.FormatChanged) + MacApiCredits.LoginFailedSuffix,
                "an unreadable billing page did not end with the failure notice.");
            notes.Clear();
            web.Login = () => SignedIn(site);
            web.SaveGate = store.OperationGateForTest;
            first.Login();
            await first.Action;
            ApiCreditRowText row = await ReadingAsync(first, heldSave: web.SaveGate);
            web.SaveGate = null;
            first.UpdateMenu();
            Check(Saved() is { Enabled: true, LogoutPending: false } && web.Loads == 1 &&
                  MacApiCredits.Load(site, settingsPath).AccountId == expected &&
                  row.ValueText.Contains("$2.50", StringComparison.Ordinal) && first.Items == (true, false, true, true),
                "a completed sign-in did not save the setting and read once.");
            first.Refresh();
            Check(web.Loads == 1 && notes is [(var blocked, false, true)] &&
                  blocked.StartsWith("잠시 후 다시 조회 가능", StringComparison.Ordinal), "a second read within 60 s was not explained.");
            notes.Clear();
            await first.StopAsync();

            MacApiCredits second = Create();
            second.Start();
            ApiCreditRowText restored = await ReadingAsync(second, restored: true);
            Check(web.Loads == 1 && restored.ValueText.Contains("(이전)", StringComparison.Ordinal),
                "a restart read the page instead of restoring the saved reading.");
            // "지금 조회" after a restart reads the same page (for Google, of the saved billing account).
            second.UpdateMenu();
            second.Refresh();
            for (int turn = 0; turn < 250 && (web.Loads < 2 || !CoolingDown(second.State)); turn++) await Task.Delay(20);
            Check(web.Loads == 2 && CoolingDown(second.State) && notes.Count == 0, "a restart lost what the next read needs.");
            second.Off();
            await second.Action;
            Check(Saved() == new ApiCreditProviderSettings() &&
                  MacApiCredits.Load(site, settingsPath).AccountId == expected &&
                  MacApiCredits.Section([second], DateTimeOffset.UtcNow) is null && web.Deletes == 0,
                "'끄기' did not switch off and keep the sign-in.");

            // A logout that cannot remove the sign-in data stays pending, blocks sign-in and is retried at the next start.
            web.DeleteFails = true;
            second.Logout();
            await second.Action;
            second.UpdateMenu();
            Check(web.Deletes == 1 && Saved() is { LogoutPending: true, Enabled: false } && Forgotten() &&
                  notes is [(var pending, true, true)] && pending == MacApiCredits.PendingText(site) &&
                  second.Items == (false, false, false, true), "a failed logout did not stay pending.");
            Check(await store.ReadApiCreditCacheAsync(site.Provider) is null, "logout kept the saved reading.");
            notes.Clear();
            await second.StopAsync();
            web.DeleteFails = false;
            MacApiCredits third = Create();
            third.Start();
            await third.Action;
            Check(web.Deletes == 2 && Saved() == new ApiCreditProviderSettings() && Forgotten() && notes.Count == 0,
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
            MacApiCredits broken = Create();
            Check(broken.SettingsUnreadable && !broken.Settings.Enabled, "an unreadable setting is not off.");
            // It may have held an unfinished logout: sign-in is blocked, from the menu and past it, until a logout completes.
            int logins = 0;
            web.Login = () => { logins++; return SignedIn(site); };
            broken.Start();
            broken.Login();
            await broken.Action;
            broken.UpdateMenu();
            Check(broken.Items == (false, false, false, true) && logins == 0 &&
                  File.ReadAllText(settingsPath) == "synthetic garbage" &&
                  notes is [(var unreadable, true, false)] && unreadable == MacApiCredits.SettingsUnreadableText(site),
                "an unreadable setting did not block sign-in.");
            web.DeleteFails = true;
            broken.Logout();
            await broken.Action;
            broken.Login();
            await broken.Action;
            broken.UpdateMenu();
            Check(!broken.Items.Login && logins == 0, "a failed logout lifted the sign-in block.");
            web.DeleteFails = false;
            broken.Logout();
            await broken.Action;
            broken.UpdateMenu();
            Check(!broken.SettingsUnreadable && broken.Items == (false, true, false, true) &&
                  Saved() == new ApiCreditProviderSettings(), "a completed logout did not allow sign-in again.");
            broken.Login();
            await broken.Action;
            Check(logins == 1 && Saved().Enabled, "sign-in after the clean-up logout did not work.");
            await broken.StopAsync();

            // A setting file that cannot be opened for a moment is unreadable too, not a first start: this one holds an
            // unfinished logout.
            MacApiCredits.Save(site, settingsPath, new(LogoutPending: true), null);
            string unfinished = File.ReadAllText(settingsPath);
            MacApiCredits locked;
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) locked = Create();
            Check(locked.SettingsUnreadable && !locked.Settings.Enabled, "a setting file that could not be opened was taken as a first start.");
            locked.Start();
            locked.Login();
            await locked.Action;
            locked.UpdateMenu();
            Check(!locked.Items.Login && logins == 1 && File.ReadAllText(settingsPath) == unfinished,
                "a setting file that could not be opened did not block sign-in or was overwritten.");
            locked.Logout();
            await locked.Action;
            locked.UpdateMenu();
            Check(locked.Items.Login && Saved() == new ApiCreditProviderSettings(),
                "a completed logout did not allow sign-in again after an unopened setting file.");
            await locked.StopAsync();
            Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "the setting save left a temporary file.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // Google: after "끄기", another billing account must not inherit the saved reading. The new account's first read is not
    // held by the 60 s wait, so it is held back here until the dropped reading has been checked.
    private static async Task VerifyAccountChangeAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "api-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string other = "02AAAA-BBBBBB-CCCCCC";
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var web = new FakeWeb(GoogleAi) { Login = () => SignedIn(GoogleAi) };
            var google = new MacApiCredits(GoogleAi, store, web, (_, _, _) => { }, () => { });
            google.Start();
            google.Login();
            await google.Action;
            await ReadingAsync(google);
            async Task SignInAgainAsync(string account)
            {
                google.Off();
                await google.Action;
                web.BillingAccount = account;
                web.Login = () => SignedIn(GoogleAi, account);
                google.Login();
                await google.Action;
            }
            await SignInAgainAsync(Account);
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is not null,
                "signing in to the same billing account dropped the saved reading.");
            var newAccountRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            web.LoadGate = newAccountRead.Task;
            await SignInAgainAsync(other);
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is null &&
                  MacApiCredits.Load(GoogleAi, Path.Combine(directory, MacApiCredits.SettingsFile(GoogleAi))).AccountId == other,
                "another billing account kept the previous account's reading.");
            newAccountRead.SetResult();
            await ReadingAsync(google);
            await google.StopAsync();

            // On without a usable billing account is not a setting: it is reported, not silently off.
            File.WriteAllText(Path.Combine(directory, MacApiCredits.SettingsFile(GoogleAi)), """{"googleAi":{"enabled":true}}""");
            var broken = new MacApiCredits(GoogleAi, store, web, (_, _, _) => { }, () => { });
            Check(broken.SettingsUnreadable && !broken.Settings.Enabled, "a setting without a billing account was accepted.");
            await broken.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // Claude reports no account: a sign-in after "끄기" may be another one, so the saved reading must not come back, not even
    // after a restart before the new sign-in was read. The page is held back for that.
    private static async Task VerifyClaudeSignInFromOffAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "api-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var web = new FakeWeb(Claude) { Login = () => SignedIn(Claude) };
            MacApiCredits Create() => new(Claude, store, web, (_, _, _) => { }, () => { });
            bool ShowsAmount(MacApiCredits credits) =>
                MacApiCredits.Section([credits], DateTimeOffset.UtcNow)!.Rows[0].ValueText.Contains('$');
            MacApiCredits claude = Create();
            claude.Start();
            claude.Login();
            await claude.Action;
            await ReadingAsync(claude);
            claude.Off();
            await claude.Action;
            Check(await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is not null, "'끄기' dropped the saved reading.");
            web.LoadGate = new TaskCompletionSource().Task;
            claude.Login();
            await claude.Action;
            Check(claude.Settings.Enabled && await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is null &&
                  !ShowsAmount(claude), "a Claude sign-in from off kept the previous reading.");
            await claude.StopAsync();
            MacApiCredits restarted = Create();
            restarted.Start();
            await Task.Delay(200);
            Check(restarted.Settings.Enabled && !ShowsAmount(restarted), "a restart brought the previous Claude reading back.");
            await restarted.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // A sign-in to another account whose previous reading cannot be deleted must stay off, on disk too: otherwise a restart
    // would show the previous account's balance as the new one's.
    private static async Task VerifyFailedCacheDeleteAsync(MacApiCreditSite site)
    {
        string directory = Path.Combine(Path.GetTempPath(), "api-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string other = "02AAAA-BBBBBB-CCCCCC";
            string databasePath = Path.Combine(directory, "burgerclock.db");
            string settingsPath = Path.Combine(directory, MacApiCredits.SettingsFile(site));
            var store = new UsageStore(databasePath);
            await store.InitializeAsync();
            void Execute(string sql)
            {
                using var connection = new SqliteConnection(
                    new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
                connection.Open();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
            var web = new FakeWeb(site) { Login = () => SignedIn(site) };
            var notes = new List<(string Text, bool Error, bool Open)>();
            MacApiCredits Create() => new(site, store, web, (text, error, open) => notes.Add((text, error, open)), () => { });
            MacApiCredits credits = Create();
            credits.Start();
            credits.Login();
            await credits.Action;
            await ReadingAsync(credits);
            credits.Off();
            await credits.Action;
            notes.Clear();

            Execute("CREATE TRIGGER reject_delete BEFORE DELETE ON AppMetadata BEGIN SELECT RAISE(ABORT, 'synthetic'); END;");
            web.BillingAccount = other;
            web.Login = () => SignedIn(site, other);
            credits.Login();
            await credits.Action;
            Check(await store.ReadApiCreditCacheAsync(site.Provider) is not null, "the failed delete fixture deleted the reading.");
            var saved = MacApiCredits.Load(site, settingsPath);
            Check(!saved.Settings.Enabled && saved.AccountId == (site.PicksAccount ? Account : null) && web.Loads == 1 &&
                  notes is [(var failed, true, true)] && failed == MacApiCredits.FailedText(site) &&
                  MacApiCredits.Section([credits], DateTimeOffset.UtcNow) is null,
                $"a {site.Name} sign-in went on although the previous reading could not be deleted.");
            await credits.StopAsync();

            MacApiCredits restarted = Create();
            restarted.Start();
            Check(!restarted.Settings.Enabled && MacApiCredits.Section([restarted], DateTimeOffset.UtcNow) is null && web.Loads == 1,
                $"a restart after the failed delete brought the previous {site.Name} reading back.");
            Execute("DROP TRIGGER reject_delete;");
            restarted.Login();
            await restarted.Action;
            await ReadingAsync(restarted);
            Check(web.Loads == 2 && MacApiCredits.Load(site, settingsPath) is var next && next.Settings.Enabled &&
                  next.AccountId == (site.PicksAccount ? other : null), "the repeated sign-in did not finish.");
            await restarted.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // Claude on, but its page asked for a sign-in: the sign-in that follows reads at once, inside the 60 s wait that the
    // failed read started.
    private static async Task VerifyClaudeSignInRequiredAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "api-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var web = new FakeWeb(Claude) { Login = () => SignedIn(Claude), PageText = "Verify you are human" };
            var claude = new MacApiCredits(Claude, store, web, (_, _, _) => { }, () => { });
            claude.Start();
            claude.Login();
            await claude.Action;
            for (int turn = 0; turn < 250 && (claude.State.Failure is null || !CoolingDown(claude.State)); turn++) await Task.Delay(20);
            claude.UpdateMenu();
            Check(claude.State is { Mode: ApiCreditSourceMode.Active, Failure.Kind: ApiCreditFailureKind.LoginRequired } && web.Loads == 1 &&
                  CoolingDown(claude.State) && claude.Items.Login,
                "the sign-in required fixture is not active, waiting and open to a sign-in.");
            web.PageText = null;
            claude.Login();
            await claude.Action;
            await ReadingAsync(claude);
            Check(web.Loads == 2 && claude.State.Failure is null, "a Claude sign-in after sign-in required did not read once at once.");
            await claude.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // Both providers in one data folder, as in the app: logging out of one leaves the other's sign-in, setting and reading.
    private static async Task VerifyIndependenceAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "api-credit-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new UsageStore(Path.Combine(directory, "burgerclock.db"));
            await store.InitializeAsync();
            var claudeWeb = new FakeWeb(Claude) { Login = () => SignedIn(Claude) };
            var googleWeb = new FakeWeb(GoogleAi) { Login = () => SignedIn(GoogleAi) };
            var claude = new MacApiCredits(Claude, store, claudeWeb, (_, _, _) => { }, () => { });
            var google = new MacApiCredits(GoogleAi, store, googleWeb, (_, _, _) => { }, () => { });
            MacApiCredits[] both = [claude, google];
            foreach (MacApiCredits credits in both)
            {
                credits.Start();
                Check(credits.StartedProviders.SequenceEqual([credits.Provider]),
                    $"the {credits.Site.Name} monitor did not start just its own provider.");
                credits.Login();
                await credits.Action;
                await ReadingAsync(credits);
            }
            Check(MacApiCredits.Section(both, DateTimeOffset.UtcNow)!.Rows.Select(row => row.NameText)
                .SequenceEqual(["Claude", "Google AI"]), "the popover section does not show both providers in the shared order.");
            claude.Logout();
            await claude.Action;
            var kept = MacApiCredits.Load(GoogleAi, Path.Combine(directory, MacApiCredits.SettingsFile(GoogleAi)));
            Check(claudeWeb.Deletes == 1 && googleWeb.Deletes == 0 && !claude.Settings.Enabled &&
                  kept is { Settings: { Enabled: true, LogoutPending: false }, AccountId: Account } &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.Claude) is null &&
                  await store.ReadApiCreditCacheAsync(ApiCreditProvider.GoogleAi) is not null &&
                  MacApiCredits.Section(both, DateTimeOffset.UtcNow)!.Rows.Single().NameText == "Google AI",
                "logging out of Claude touched Google AI.");
            foreach (MacApiCredits credits in both) await credits.StopAsync();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    internal static string VerifyPanel(MacStatusPanel panel, ScheduleSnapshot snapshot, IReadOnlyList<ProviderStatus> states,
        IReadOnlyList<QuotaState> quotas, DateTimeOffset now)
    {
        ApiCreditState State(ApiCreditProvider provider, DateTimeOffset expires)
        {
            (string currency, ApiCreditBucketKind kind) = provider == ApiCreditProvider.GoogleAi
                ? ("KRW", ApiCreditBucketKind.CloudCredit) : ("USD", ApiCreditBucketKind.Promotional);
            return new(provider, ApiCreditSourceMode.Active,
                new(provider, null, currency, 12345.67m, [new(kind, currency, 12345.67m, 20000m, expires, "Synthetic grant")],
                    expires),
                CheckedAtUtc: now.AddMinutes(-1), LastSuccessfulCheckUtc: now.AddMinutes(-1));
        }
        void Show(ApiCreditSectionText? credits) =>
            panel.Update(snapshot, states, quotas, false, now.AddMinutes(5), "", creditText: credits);

        Show(null);
        CGSize before = panel.FitFor(900);
        Check(panel.CreditBoxes.Count == 0, "a credit box is shown while the sources are off.");
        foreach (var (providers, headings) in new (ApiCreditProvider[], string[])[]
        {
            ([ApiCreditProvider.Claude], ["Claude"]),
            ([ApiCreditProvider.Claude, ApiCreditProvider.OpenAI, ApiCreditProvider.GoogleAi], ["Claude", "OpenAI", "Google AI"]),
            ([ApiCreditProvider.GoogleAi], ["Google AI"])
        })
            foreach (DateTimeOffset expires in new[] { now.AddDays(30), now.AddMinutes(-1) })
            {
                ApiCreditSectionText section = ApiCreditPanelModel.Section(providers.Select(item => State(item, expires)).ToArray(), now)!;
                Show(section);
                panel.FitFor(900);
                panel.Verify(snapshot, states, quotas);
                var boxes = panel.CreditBoxes;
                Check(boxes.Select(item => item.Heading).SequenceEqual(headings), "the credit boxes are not one per provider.");
                for (int i = 0; i < boxes.Count; i++)
                {
                    var (box, _, value, detail, interactive) = boxes[i];
                    Check(value == section.Rows[i].ValueText && detail == section.Rows[i].Detail && !interactive &&
                          box.Frame.Width > 0 && box.Frame.Height > 0, "a credit box differs from the shared row.");
                    // #281: the pointer over a credit box must not be taken for a Provider row.
                    box.MouseEntered(null!);
                    box.MouseExited(null!);
                    MacDetailTip.Metrics tip = MacDetailTip.Measure(detail);
                    Check(tip.PlacedCharacters == tip.Characters, "a credit detail tip is cut off.");
                }
                Check(panel.CreditBelowCheckTimes, "the status check times are under the credit boxes.");
            }
        Show(ApiCreditPanelModel.Section(
            [State(ApiCreditProvider.Claude, now.AddDays(30)), State(ApiCreditProvider.OpenAI, now.AddDays(30)), State(ApiCreditProvider.GoogleAi, now.AddDays(30))], now));
        foreach (nfloat usable in new nfloat[] { 776, 616 })
        {
            panel.FitFor(usable);
            panel.Verify(snapshot, states, quotas);
        }

        // Credit bars: single bar + pacing, merged same-name monthly credits, unnamed OpenAI separate bars, overflow cap.
        var claudeSingle = new ApiCreditState(ApiCreditProvider.Claude, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.Claude, null, "USD", 60m,
                [new(ApiCreditBucketKind.Promotional, "USD", 60m, 100m, now.AddDays(30), "Synthetic grant", now.AddDays(-10))],
                now.AddDays(30)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        var openAiTwo = new ApiCreditState(ApiCreditProvider.OpenAI, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.OpenAI, null, "USD", 110m,
                [new(ApiCreditBucketKind.Promotional, "USD", 20m, 100m, now.AddDays(15), null, now.AddDays(-15)),
                 new(ApiCreditBucketKind.Promotional, "USD", 90m, 100m, now.AddDays(45), null, now.AddDays(-5))],
                now.AddDays(15)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        var googleMerged = new ApiCreditState(ApiCreditProvider.GoogleAi, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.GoogleAi, null, "KRW", 225000m,
                [new(ApiCreditBucketKind.CloudCredit, "KRW", 50000m, 100000m, now.AddDays(30), "Synthetic monthly credit", now.AddDays(-30)),
                 new(ApiCreditBucketKind.CloudCredit, "KRW", 150000m, 200000m, now.AddDays(30), "Synthetic monthly credit", now.AddDays(-10)),
                 new(ApiCreditBucketKind.CloudCredit, "KRW", 25000m, 100000m, now.AddDays(30), "Synthetic monthly credit", now.AddDays(-90))],
                now.AddDays(30)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);

        ApiCreditSectionText barSection = ApiCreditPanelModel.Section([claudeSingle, openAiTwo, googleMerged], now)!;
        Show(barSection);
        panel.FitFor(1200);
        panel.Verify(snapshot, states, quotas);

        var claudeBars = panel.CreditBars(ApiCreditProvider.Claude);
        Check(claudeBars.Count == 1 &&
              Math.Abs(claudeBars[0].Fraction - 0.40) < 1e-6 &&
              claudeBars[0].ElapsedPercent is { } claudeElapsed && Math.Abs(claudeElapsed - 25.0) < 1e-6 &&
              claudeBars[0].BarWidth > 0 && claudeBars[0].MarkerWidth == 1 &&
              claudeBars[0].MarkerLeft >= 0 && claudeBars[0].MarkerLeft + claudeBars[0].MarkerWidth <= claudeBars[0].BarWidth + 0.01 &&
              claudeBars[0].ElapsedWidth > 0 && claudeBars[0].FilledWidth > 0 &&
              claudeBars[0].FillColor.Equals(MacControls.QuotaBarColor(QuotaProvider.Claude)) &&
              claudeBars[0].Split && claudeBars[0].ValueFits && claudeBars[0].RowHiddenFromAccessibility && !claudeBars[0].Interactive &&
              claudeBars[0].SpokenLabel == barSection.Rows[0].Bars[0].ReadingText &&
              claudeBars[0].Help == barSection.Rows[0].Detail,
            "single Claude credit bar (used%, pacing marker, color or VoiceOver) is wrong.");

        var openAiBars = panel.CreditBars(ApiCreditProvider.OpenAI);
        Check(openAiBars.Count == 2 &&
              openAiBars[0].VisibleName == "프로모션 1" && openAiBars[1].VisibleName == "프로모션 2" &&
              Math.Abs(openAiBars[0].Fraction - 0.80) < 1e-6 && Math.Abs(openAiBars[1].Fraction - 0.10) < 1e-6 &&
              openAiBars.All(bar => bar.FillColor.Equals(MacControls.QuotaBarColor(QuotaProvider.Codex)) && bar.RowHiddenFromAccessibility && !bar.Interactive),
            "unnamed OpenAI credit buckets did not render as two separate Codex-colored bars.");

        var googleBars = panel.CreditBars(ApiCreditProvider.GoogleAi);
        Check(googleBars.Count == 1 &&
              googleBars[0].FullText.StartsWith("Synthetic monthly credit  ", StringComparison.Ordinal) &&
              googleBars[0].ValueFits && googleBars[0].VisibleName.Length > 0 &&
              googleBars[0].VisibleValue.Contains("(3건)", StringComparison.Ordinal) &&
              Math.Abs(googleBars[0].Fraction - 0.4375) < 1e-6 &&
              googleBars[0].ElapsedPercent is { } googleElapsed && Math.Abs(googleElapsed - 43.75) < 1e-6 &&
              googleBars[0].MarkerWidth == 1 &&
              googleBars[0].FillColor.Equals(MacControls.QuotaBarColor(QuotaProvider.Gemini)) &&
              panel.CreditOverflowText(ApiCreditProvider.GoogleAi) is null,
            "merged Google AI monthly credits did not render as one (3건) bar with weighted elapsed pacing.");

        // Overflow cap (4 -> 3 bars + "외 1건 · 자세히 보기") and middle-ellipsis for a long bar label, then shrink 4 -> 3.
        // FitFor(1200) is already active, so subsequent Show(...) calls verify automatic FitContent() height shrinkage.
        var claudeFour = new ApiCreditState(ApiCreditProvider.Claude, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.Claude, null, "USD", 20m,
                [new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(10), "Very Long Synthetic Promotional Credit Name For Middle Ellipsis Check", now.AddDays(-10)),
                 new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(20), "Synthetic Grant B", now.AddDays(-5)),
                 new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(30), "Synthetic Grant C", now.AddDays(-5)),
                 new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(40), "Synthetic Grant D", now.AddDays(-5))],
                now.AddDays(10)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        Show(ApiCreditPanelModel.Section([claudeFour], now));
        panel.Verify(snapshot, states, quotas);
        nfloat withOverflowHeight = panel.CreditSectionHeight;
        string keyWithOverflow = panel.CreditLayoutKey;
        var cappedBars = panel.CreditBars(ApiCreditProvider.Claude);
        Check(cappedBars.Count == 3 &&
              cappedBars[0].VisibleName.Contains('…') && cappedBars[0].ValueFits &&
              panel.CreditOverflowText(ApiCreditProvider.Claude) == "외 1건 · 자세히 보기" &&
              keyWithOverflow.EndsWith("/3/1", StringComparison.Ordinal),
            "four buckets did not cap at 3 bars with overflow notice and middle ellipsis.");

        var claudeThree = new ApiCreditState(ApiCreditProvider.Claude, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.Claude, null, "USD", 15m,
                [new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(10), "Synthetic Grant A", now.AddDays(-10)),
                 new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(20), "Synthetic Grant B", now.AddDays(-5)),
                 new(ApiCreditBucketKind.Promotional, "USD", 5m, 10m, now.AddDays(30), "Synthetic Grant C", now.AddDays(-5))],
                now.AddDays(10)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        Show(ApiCreditPanelModel.Section([claudeThree], now));
        panel.Verify(snapshot, states, quotas);
        nfloat withoutOverflowHeight = panel.CreditSectionHeight;
        Check(panel.CreditOverflowText(ApiCreditProvider.Claude) is null &&
              panel.CreditLayoutKey != keyWithOverflow &&
              panel.CreditLayoutKey.EndsWith("/3/0", StringComparison.Ordinal) &&
              withoutOverflowHeight < withOverflowHeight,
            "removing overflow notice did not rebuild credit section or shrink credit section height.");

        // Shrinking buckets 2 -> 1 -> 0 changes LayoutKey and automatically shrinks credit section height with no blank gap.
        Show(ApiCreditPanelModel.Section([openAiTwo], now));
        panel.Verify(snapshot, states, quotas);
        nfloat height2 = panel.CreditSectionHeight;
        string key2 = panel.CreditLayoutKey;

        var openAiOne = new ApiCreditState(ApiCreditProvider.OpenAI, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.OpenAI, null, "USD", 20m,
                [new(ApiCreditBucketKind.Promotional, "USD", 20m, 100m, now.AddDays(15), null, now.AddDays(-15))],
                now.AddDays(15)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        Show(ApiCreditPanelModel.Section([openAiOne], now));
        panel.Verify(snapshot, states, quotas);
        nfloat height1 = panel.CreditSectionHeight;
        string key1 = panel.CreditLayoutKey;

        var openAiZeroBars = new ApiCreditState(ApiCreditProvider.OpenAI, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.OpenAI, null, "USD", 20m,
                [new(ApiCreditBucketKind.Purchased, "USD", 20m, null, null)],
                null),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        Show(ApiCreditPanelModel.Section([openAiZeroBars], now));
        panel.Verify(snapshot, states, quotas);
        nfloat height0 = panel.CreditSectionHeight;
        string key0 = panel.CreditLayoutKey;
        Check(key2 != key1 && key1 != key0 &&
              panel.CreditBars(ApiCreditProvider.OpenAI).Count == 0 &&
              height2 > height1 && height1 > height0,
            $"shrinking credit bars 2 -> 1 -> 0 did not relayout cleanly ({height2} -> {height1} -> {height0}).");

        // Expired, LoginRequired, and Previous (Muted, pacing hidden) bar states.
        var claudeExpired = new ApiCreditState(ApiCreditProvider.Claude, ApiCreditSourceMode.Active,
            new(ApiCreditProvider.Claude, null, "USD", 10m,
                [new(ApiCreditBucketKind.Promotional, "USD", 10m, 20m, now.AddMinutes(-1), "Synthetic grant", now.AddDays(-10))],
                now.AddMinutes(-1)),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now);
        var openAiLoginReq = new ApiCreditState(ApiCreditProvider.OpenAI, ApiCreditSourceMode.Active,
            CheckedAtUtc: now, Failure: new(ApiCreditFailureKind.LoginRequired, "remote.loginRequired"));
        var googlePrevious = googleMerged with { IsPrevious = true };
        Show(ApiCreditPanelModel.Section([claudeExpired, openAiLoginReq, googlePrevious], now));
        panel.FitFor(1200);
        panel.Verify(snapshot, states, quotas);
        var mutedGoogleBars = panel.CreditBars(ApiCreditProvider.GoogleAi);
        Check(panel.CreditBars(ApiCreditProvider.Claude).Count == 0 &&
              panel.CreditBoxes[0].Value.Contains(ApiCreditPanelModel.ExpiredItemValue, StringComparison.Ordinal) &&
              panel.CreditBars(ApiCreditProvider.OpenAI).Count == 0 &&
              panel.CreditBoxes[1].Value.StartsWith(ApiCreditPanelModel.LoginRequiredValue, StringComparison.Ordinal) &&
              mutedGoogleBars.Count == 1 &&
              mutedGoogleBars[0].FillColor.Equals(MacControls.QuotaBarPreviousColor(QuotaProvider.Gemini)) &&
              mutedGoogleBars[0].ElapsedPercent is null && mutedGoogleBars[0].ElapsedWidth == 0 && mutedGoogleBars[0].MarkerWidth == 0 &&
              mutedGoogleBars[0].VisibleValue.Contains("(이전)", StringComparison.Ordinal),
            "expired, login-required, or previous (muted/no-pacing) credit bar state is wrong.");

        // All three providers with bars (including overflow) on short screens (776, 616) fit/scroll with full detail tips.
        ApiCreditSectionText allWithBars = ApiCreditPanelModel.Section([claudeFour, openAiTwo, googleMerged], now)!;
        Show(allWithBars);
        foreach (nfloat usable in new nfloat[] { 776, 616 })
        {
            panel.FitFor(usable);
            panel.Verify(snapshot, states, quotas);
            var audit = panel.ScrollAudit();
            Check(audit.Unreachable is null, $"three credit boxes with bars: '{audit.Unreachable}' was unreachable on a {usable}pt screen.");
        }
        foreach (var box in panel.CreditBoxes)
        {
            MacDetailTip.Metrics tip = MacDetailTip.Measure(box.Detail);
            Check(tip.PlacedCharacters == tip.Characters, "a credit bar detail tip was cut off.");
        }

        Show(null);
        CGSize after = panel.FitFor(900);
        Check(panel.CreditBoxes.Count == 0 && after == before, "switching the sources off did not restore the popover.");
        panel.Verify(snapshot, states, quotas);
        return "credit section apart from the quota boxes (one box per provider, balance bars + pacing/merged/overflow/muted/relayout shrink, read-only, shared text, hover, short screens, removed when off)";
    }
}
