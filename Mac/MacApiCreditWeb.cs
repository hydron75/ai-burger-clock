using System.Security.Cryptography;
using System.Text;
using AppKit;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using WebKit;

namespace AiBurgerClock;

// What differs between the providers whose API credit balance is read from their billing page. Each one has its own
// data store, setting file, sign-in window and read script; the loop, the menu and the rules are the same.
internal sealed record MacApiCreditSite(ApiCreditProvider Provider, string Name, string Key, string PageUrl, string Guide,
    string ReadScript)
{
    internal static readonly MacApiCreditSite Claude = new(ApiCreditProvider.Claude, "Claude", "claude",
        ApiCreditPages.ClaudeUrl,
        "메일의 로그인 링크를 누르면 브라우저에 코드가 나옵니다. 그 코드를 복사해 이 창에 붙여넣어 주세요.",
        Script("https://platform.claude.com", @"\/spending\/billing",
            "input[type=password],input[type=email],input[autocomplete=one-time-code],input[inputmode=numeric],input[name*=code i]"));

    // OpenAI signs in on another host (auth.openai.com), where the script returns nothing anyway.
    internal static readonly MacApiCreditSite OpenAI = new(ApiCreditProvider.OpenAI, "OpenAI", "openai",
        ApiCreditPages.OpenAiUrl,
        "이 창에서는 패스키·보안 키를 쓸 수 없습니다. 이메일 코드나 비밀번호로 로그인해 주세요. 복사한 값은 ⌘V로 붙여 넣습니다.",
        Script("https://platform.openai.com", @"\/settings\/organization\/billing\/credit-grants",
            "input[type=password],input[autocomplete=one-time-code]"));

    internal static IReadOnlyList<MacApiCreditSite> All => [Claude, OpenAI];

    internal string Host => new Uri(PageUrl).Host;
    internal string CheckingGuide => Guide + " · 결제 화면 확인 중 (30초 후 종료)";

    // Only the visible billing text leaves the page, and only on the billing page itself; the address and the sign-in
    // form contents are never passed to the host. The page is not changed.
    // WebKit's innerText puts a line break instead of a tab between table cells that hold block content, while the shared
    // parser reads tab separated rows (what Chromium writes). Each table is therefore rewritten in the returned text from
    // its shown cells: cells joined by tabs, rows by line breaks.
    private static string Script(string origin, string path, string signInInputs) => $$"""
        (() => {
          if (location.origin !== '{{origin}}' || !/^{{path}}\/?$/.test(location.pathname))
            return null;
          if (document.querySelector('{{signInInputs}}'))
            return 'Sign in';
          let text = document.body ? document.body.innerText : null;
          if (text === null) return null;
          const shown = element => element.getClientRects().length > 0;
          for (const table of document.querySelectorAll('table')) {
            const original = table.innerText.trim();
            if (!original) continue;
            const flat = [...table.rows].filter(shown)
              .map(row => [...row.cells].filter(shown).map(cell => cell.innerText.replace(/\s+/g, ' ').trim()).join('\t'))
              .join('\n');
            text = text.replace(original, () => flat);
          }
          return text;
        })()
        """;
}

// The reading of a billing page, kept free of windows so the native smoke can drive the loop with a synthetic view and a
// synthetic clock. Same rules as the Windows host (#281).
internal static class MacApiCreditPage
{
    internal const int PollMilliseconds = 500;
    internal const int ReadTimeoutSeconds = 30;

    internal interface IView
    {
        string Url { get; }
        bool Loading { get; }
        bool Failed { get; }
        // The user is in another app (the mail client or the browser that shows the sign-in code).
        bool Away { get; }
        void Reopen();
        void Hint(string text);
        Task<string?> ReadAsync(CancellationToken cancellationToken);
    }

    internal static ApiCreditParseResult Parse(MacApiCreditSite site, ApiCreditPageLoad page) =>
        ApiCreditPages.Parse(site.Provider, page, DateTimeOffset.UtcNow, TimeZoneInfo.Local);

    // A signed-in console page other than billing: billing is opened once more from there. Sign-in pages are waited on.
    internal static bool IsReturnPage(MacApiCreditSite site, string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host == site.Host && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        !ApiCreditPages.IsAllowedUrl(site.Provider, url) &&
        !new[] { "login", "signin", "sign-in", "signup", "auth", "verify", "oauth", "callback", "sso", "check-email", "enter-code" }
            .Any(part => uri.AbsolutePath.Contains(part, StringComparison.OrdinalIgnoreCase));

    // Only the origin of a page outside billing is kept, for the shared "sign-in needed" judgement.
    private static string? Origin(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps
            ? "https://" + uri.IdnHost + "/" : null;

    // signIn: the visible window, which waits for the user without a deadline until the billing page can be parsed.
    // Otherwise the hidden read, which the caller limits to ReadTimeoutSeconds.
    internal static async Task<ApiCreditPageLoad> ReadAsync(MacApiCreditSite site, IView view, bool signIn,
        Func<TimeSpan, CancellationToken, Task> delay, Func<long> milliseconds, CancellationToken cancellationToken)
    {
        string last = "";
        bool reopened = false;
        long since = milliseconds();
        while (true)
        {
            await delay(TimeSpan.FromMilliseconds(PollMilliseconds), cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
            if (view.Failed) return ApiCreditPageLoad.LoadFailed;
            // While the user is away nothing is reopened or given up on; a page that already parses is still accepted.
            bool away = signIn && view.Away;
            if (away)
            {
                since = milliseconds();
                view.Hint(site.Guide);
            }
            if (view.Loading)
            {
                since = milliseconds();
                continue;
            }
            string url = view.Url;
            if (url != last)
            {
                last = url;
                since = milliseconds();
            }
            long elapsed = milliseconds() - since;
            if (!ApiCreditPages.IsAllowedUrl(site.Provider, url))
            {
                if (!signIn && elapsed >= 5000) return new(Origin(url), null);
                if (signIn && IsReturnPage(site, url))
                {
                    if (!reopened && elapsed >= 3000)
                    {
                        reopened = true;
                        view.Reopen();
                    }
                    else if (reopened && elapsed >= 30000) return new(Origin(url), null);
                }
                continue;
            }
            string? text = await view.ReadAsync(cancellationToken).ConfigureAwait(true);
            // The page moved while it was read: that answer belongs to the previous document.
            if (view.Loading || view.Url != url) continue;
            var page = new ApiCreditPageLoad(site.PageUrl, text);
            ApiCreditParseResult parsed = Parse(site, page);
            if (parsed.IsSuccess || (!signIn && elapsed >= 12000)) return page;
            if (!signIn) continue;
            if (away || parsed.Failure!.Kind == ApiCreditFailureKind.LoginRequired)
            {
                since = milliseconds();
                view.Hint(site.Guide);
            }
            else if (elapsed >= 30000) return page;
            else if (elapsed >= 10000) view.Hint(site.CheckingGuide);
        }
    }
}

// What the credit controller needs from the web side; the native smoke supplies a fake.
internal interface IMacApiCreditWeb : IApiCreditPageReader
{
    bool LoginOpen { get; }
    void FocusLogin();
    // The visible sign-in window. Null when the user closed it; otherwise what the billing page parsed to.
    Task<ApiCreditParseResult?> LoginAsync(CancellationToken cancellationToken);
    void CloseLogin();
    // Removes the sign-in data store; throws when it is still there afterwards.
    Task DeleteStoreAsync();
}

// WKWebView host of one provider's credit reader: a data store of its own that keeps that sign-in across restarts, the
// visible sign-in window and one transparent window per read. The app reads no cookie or token: WebKit keeps them.
internal sealed class MacApiCreditWeb(MacApiCreditSite site, string directory, Action<Action> runOnMainThread) : IMacApiCreditWeb
{
    private readonly string storeId = StoreId(site, directory);
    private NSWindow? window;

    public bool LoginOpen => window is not null;

    // Named from the provider and the data folder, so each sign-in has its own store and belongs to the database next to
    // it (a test folder gets another store). The Claude name is the one of 0.16.0: changing it would sign the user out.
    internal static string StoreId(MacApiCreditSite site, string directory) => new Guid(SHA256.HashData(
        Encoding.UTF8.GetBytes(site.Key + "-api-credit\n" + Path.GetFullPath(directory))).AsSpan(0, 16)).ToString("D");

    private WKWebViewConfiguration Configuration() =>
        new() { WebsiteDataStore = WKWebsiteDataStore.Create(new NSUuid(storeId)) };

    public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken cancellationToken)
    {
        // The host reads with its own script (MacApiCreditSite.ReadScript); the shared one is not used.
        if (provider != site.Provider || url != site.PageUrl)
            return Task.FromResult(ApiCreditPageLoad.LoadFailed);
        var done = new TaskCompletionSource<ApiCreditPageLoad>(TaskCreationOptions.RunContinuationsAsynchronously);
        runOnMainThread(async () =>
        {
            try { done.TrySetResult(await LoadOnMainAsync(cancellationToken)); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { done.TrySetCanceled(cancellationToken); }
            catch (Exception) { done.TrySetResult(ApiCreditPageLoad.LoadFailed); }
        });
        return done.Task;
    }

    private async Task<ApiCreditPageLoad> LoadOnMainAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(MacApiCreditPage.ReadTimeoutSeconds));
        timeout.Token.ThrowIfCancellationRequested();
        NSObject activity = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.InitiatedAllowingIdleSystemSleep,
            site.Name + " API credit page read");
        View? view = null;
        NSWindow? hidden = null;
        try
        {
            view = new View(site, new CGRect(0, 0, 1100, 800), Configuration());
            hidden = CreateReadingWindow(site, view.Web);
            view.Reopen();
            return await MacApiCreditPage.ReadAsync(site, view, signIn: false, Task.Delay, () => Environment.TickCount64, timeout.Token);
        }
        finally
        {
            if (view is not null) view.Release(hidden);
            NSProcessInfo.ProcessInfo.EndActivity(activity);
        }
    }

    // The window of a "hidden" read: a desktop size, fully transparent and click-through. It has to be ordered in: WebKit
    // treats the page of an ordered-out window as hidden, and the billing page then never draws its balance.
    internal static NSWindow CreateReadingWindow(MacApiCreditSite site, WKWebView web)
    {
        NSWindow reading = MacGeminiWebKit.CreateWindow(new CGRect(200, 200, 1100, 800), site.Name, web);
        reading.AlphaValue = 0;
        reading.IgnoresMouseEvents = true;
        // Above ordinary windows and on every space (full-screen ones too), so that it does not count as covered.
        reading.Level = NSWindowLevel.Floating;
        reading.CollectionBehavior = NSWindowCollectionBehavior.CanJoinAllSpaces | NSWindowCollectionBehavior.FullScreenAuxiliary |
            NSWindowCollectionBehavior.Stationary | NSWindowCollectionBehavior.IgnoresCycle;
        reading.OrderFrontRegardless();
        return reading;
    }

    public void FocusLogin()
    {
        if (window is null) return;
        window.MakeKeyAndOrderFront(null);
        NSApplication.SharedApplication.Activate();
    }

    public void CloseLogin() => window?.Close();

    public async Task<ApiCreditParseResult?> LoginAsync(CancellationToken cancellationToken)
    {
        if (window is not null)
        {
            FocusLogin();
            return null;
        }
        using var closed = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var content = new NSView(new CGRect(0, 0, 960, 720));
        NSTextField hint = NSTextField.CreateWrappingLabel(site.Guide);
        hint.Frame = new CGRect(12, 676, 936, 36);
        hint.AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.MinYMargin;
        var view = new View(site, new CGRect(0, 0, 960, 668), Configuration()) { Label = hint };
        view.Web.AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.HeightSizable;
        content.AddSubview(view.Web);
        content.AddSubview(hint);
        var login = new NSWindow(new CGRect(240, 160, 960, 720),
            NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
            NSBackingStore.Buffered, false)
        { Title = site.Name + " API 크레딧 로그인", ContentView = content };
        login.ReleaseWhenClosed(false);
        NSObject observer = NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.WillCloseNotification,
            // On the next run-loop turn: the window is never released inside its own close notification.
            _ => runOnMainThread(() => { if (window == login) closed.Cancel(); }), login);
        Action removeEditMenu = InstallEditMenu();
        window = view.Window = login;
        try
        {
            login.Center();
            login.MakeKeyAndOrderFront(null);
            NSApplication.SharedApplication.Activate();
            view.Reopen();
            ApiCreditPageLoad page = await MacApiCreditPage.ReadAsync(site, view, signIn: true, Task.Delay,
                () => Environment.TickCount64, closed.Token);
            return MacApiCreditPage.Parse(site, page);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
        finally
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            observer.Dispose();
            window = null;
            view.Release(login);
            removeEditMenu();
        }
    }

    private static int editMenuUsers;
    private static NSMenu? menuBeforeEdit;

    // A menu-bar app has no menu, so ⌘V would do nothing: a code or password is pasted through this Edit menu, which is
    // there only while a sign-in window is. Both providers' windows can be open, so it goes away with the last one.
    // Returns what gives up one window's use of it.
    internal static Action InstallEditMenu()
    {
        if (editMenuUsers++ == 0)
        {
            menuBeforeEdit = NSApplication.SharedApplication.MainMenu;
            NSApplication.SharedApplication.MainMenu = EditMenu();
        }
        bool removed = false;
        return () =>
        {
            if (removed) return;
            removed = true;
            if (--editMenuUsers > 0) return;
            // The setter does not take null, so "no menu before" becomes an empty menu.
            NSApplication.SharedApplication.MainMenu = menuBeforeEdit ?? new NSMenu();
            menuBeforeEdit = null;
        };
    }

    private static NSMenu EditMenu()
    {
        var edit = new NSMenu("편집");
        edit.AddItem(new NSMenuItem("오려두기", new Selector("cut:"), "x"));
        edit.AddItem(new NSMenuItem("복사하기", new Selector("copy:"), "c"));
        edit.AddItem(new NSMenuItem("붙여넣기", new Selector("paste:"), "v"));
        edit.AddItem(new NSMenuItem("전체 선택", new Selector("selectAll:"), "a"));
        var main = new NSMenu();
        main.AddItem(new NSMenuItem("편집") { Submenu = edit });
        return main;
    }

    public async Task DeleteStoreAsync()
    {
        if (!await MacGeminiWebKit.RemoveDataStoreAsync(new NSUuid(storeId)))
            throw new IOException($"The {site.Name} sign-in data store is still listed.");
    }

    // One web view with the delegates that refuse new windows, capture and non-https pages.
    private sealed class View : MacApiCreditPage.IView
    {
        private readonly MacGeminiNavigationDelegate navigation = new();
        private readonly MacGeminiUiDelegate ui = new();
        private readonly MacApiCreditSite site;
        private bool failed;

        internal View(MacApiCreditSite site, CGRect frame, WKWebViewConfiguration configuration)
        {
            this.site = site;
            Web = new WKWebView(frame, configuration) { NavigationDelegate = navigation, UIDelegate = ui };
            navigation.Failed = () => failed = true;
        }

        internal WKWebView Web { get; }
        // Set for the sign-in window only.
        internal NSWindow? Window { get; set; }
        internal NSTextField? Label { get; init; }

        public string Url => Web.Url?.AbsoluteString ?? "";
        public bool Loading => Web.IsLoading;
        public bool Failed => failed;
        public bool Away => Window is { IsKeyWindow: false };

        public void Reopen() => Web.LoadRequest(new NSUrlRequest(new NSUrl(site.PageUrl)));

        public void Hint(string text)
        {
            if (Label is not null && Label.StringValue != text) Label.StringValue = text;
        }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) =>
            MacGeminiWebKit.EvaluateAsync(Web, site.ReadScript, cancellationToken);

        internal void Release(NSWindow? owner)
        {
            navigation.Failed = null;
            MacGeminiWebKit.Release(owner, Web);
        }
    }
}
