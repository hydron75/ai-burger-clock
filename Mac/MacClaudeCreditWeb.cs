using System.Security.Cryptography;
using System.Text;
using AppKit;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using WebKit;

namespace AiBurgerClock;

// The billing page reading of the Claude API credit balance, kept free of windows so the native smoke can drive the
// loop with a synthetic view and a synthetic clock. Same rules as the Windows host (#281).
internal static class MacClaudeCreditPage
{
    internal const int PollMilliseconds = 500;
    internal const int ReadTimeoutSeconds = 30;
    internal const string Guide = "메일의 로그인 링크를 누르면 브라우저에 코드가 나옵니다. 그 코드를 복사해 이 창에 붙여넣어 주세요.";
    internal const string CheckingGuide = Guide + " · 결제 화면 확인 중 (30초 후 종료)";

    // Only the visible billing text leaves the page, and only on the billing page itself; the address and the sign-in
    // form contents are never passed to the host. The page is not changed.
    // WebKit's innerText puts a line break instead of a tab between table cells that hold block content, while the shared
    // parser reads tab separated rows (what Chromium writes). Each table is therefore rewritten in the returned text from
    // its shown cells: cells joined by tabs, rows by line breaks.
    internal const string ReadScript = """
        (() => {
          if (location.origin !== 'https://platform.claude.com' || !/^\/spending\/billing\/?$/.test(location.pathname))
            return null;
          if (document.querySelector('input[type=password],input[type=email],input[autocomplete=one-time-code],input[inputmode=numeric],input[name*=code i]'))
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

    internal static ApiCreditParseResult Parse(ApiCreditPageLoad page) =>
        ApiCreditPages.Parse(ApiCreditProvider.Claude, page, DateTimeOffset.UtcNow, TimeZoneInfo.Local);

    // A signed-in console page other than billing: billing is opened once more from there. Sign-in pages are waited on.
    internal static bool IsReturnPage(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host == "platform.claude.com" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        !ApiCreditPages.IsAllowedUrl(ApiCreditProvider.Claude, url) &&
        !new[] { "login", "signin", "sign-in", "signup", "auth", "verify", "oauth", "callback", "sso", "check-email", "enter-code" }
            .Any(part => uri.AbsolutePath.Contains(part, StringComparison.OrdinalIgnoreCase));

    // Only the origin of a page outside billing is kept, for the shared "sign-in needed" judgement.
    private static string? Origin(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps
            ? "https://" + uri.IdnHost + "/" : null;

    // signIn: the visible window, which waits for the user without a deadline until the billing page can be parsed.
    // Otherwise the hidden read, which the caller limits to ReadTimeoutSeconds.
    internal static async Task<ApiCreditPageLoad> ReadAsync(IView view, bool signIn,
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
                view.Hint(Guide);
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
            if (!ApiCreditPages.IsAllowedUrl(ApiCreditProvider.Claude, url))
            {
                if (!signIn && elapsed >= 5000) return new(Origin(url), null);
                if (signIn && IsReturnPage(url))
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
            var page = new ApiCreditPageLoad(ApiCreditPages.ClaudeUrl, text);
            ApiCreditParseResult parsed = Parse(page);
            if (parsed.IsSuccess || (!signIn && elapsed >= 12000)) return page;
            if (!signIn) continue;
            if (away || parsed.Failure!.Kind == ApiCreditFailureKind.LoginRequired)
            {
                since = milliseconds();
                view.Hint(Guide);
            }
            else if (elapsed >= 30000) return page;
            else if (elapsed >= 10000) view.Hint(CheckingGuide);
        }
    }
}

// What the credit controller needs from the web side; the native smoke supplies a fake.
internal interface IMacClaudeCreditWeb : IApiCreditPageReader
{
    bool LoginOpen { get; }
    void FocusLogin();
    // The visible sign-in window. Null when the user closed it; otherwise what the billing page parsed to.
    Task<ApiCreditParseResult?> LoginAsync(CancellationToken cancellationToken);
    void CloseLogin();
    // Removes the sign-in data store; throws when it is still there afterwards.
    Task DeleteStoreAsync();
}

// WKWebView host of the credit reader: a data store of its own that keeps the Claude sign-in across restarts, the
// visible sign-in window and one transparent window per read. The app reads no cookie or token: WebKit keeps them.
internal sealed class MacClaudeCreditWeb(string directory, Action<Action> runOnMainThread) : IMacClaudeCreditWeb
{
    private readonly string storeId = StoreId(directory);
    private NSWindow? window;

    public bool LoginOpen => window is not null;

    // Named from the data folder, so the sign-in belongs to the database next to it (a test folder gets another store).
    internal static string StoreId(string directory) =>
        new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("claude-api-credit\n" + Path.GetFullPath(directory))).AsSpan(0, 16)).ToString("D");

    private WKWebViewConfiguration Configuration() =>
        new() { WebsiteDataStore = WKWebsiteDataStore.Create(new NSUuid(storeId)) };

    public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken cancellationToken)
    {
        // The host reads with its own script (see MacClaudeCreditPage.ReadScript); the shared one is not used.
        if (provider != ApiCreditProvider.Claude || url != ApiCreditPages.ClaudeUrl)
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
        timeout.CancelAfter(TimeSpan.FromSeconds(MacClaudeCreditPage.ReadTimeoutSeconds));
        timeout.Token.ThrowIfCancellationRequested();
        NSObject activity = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.InitiatedAllowingIdleSystemSleep,
            "Claude API credit page read");
        View? view = null;
        NSWindow? hidden = null;
        try
        {
            view = new View(new CGRect(0, 0, 1100, 800), Configuration());
            hidden = CreateReadingWindow(view.Web);
            view.Reopen();
            return await MacClaudeCreditPage.ReadAsync(view, signIn: false, Task.Delay, () => Environment.TickCount64, timeout.Token);
        }
        finally
        {
            if (view is not null) view.Release(hidden);
            NSProcessInfo.ProcessInfo.EndActivity(activity);
        }
    }

    // The window of a "hidden" read: a desktop size, fully transparent and click-through. It has to be ordered in: WebKit
    // treats the page of an ordered-out window as hidden, and the billing page then never draws its balance.
    internal static NSWindow CreateReadingWindow(WKWebView web)
    {
        NSWindow reading = MacGeminiWebKit.CreateWindow(new CGRect(200, 200, 1100, 800), "Claude", web);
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
        NSTextField hint = NSTextField.CreateWrappingLabel(MacClaudeCreditPage.Guide);
        hint.Frame = new CGRect(12, 676, 936, 36);
        hint.AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.MinYMargin;
        var view = new View(new CGRect(0, 0, 960, 668), Configuration()) { Label = hint };
        view.Web.AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.HeightSizable;
        content.AddSubview(view.Web);
        content.AddSubview(hint);
        var login = new NSWindow(new CGRect(240, 160, 960, 720),
            NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
            NSBackingStore.Buffered, false)
        { Title = "Claude API 크레딧 로그인", ContentView = content };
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
            ApiCreditPageLoad page = await MacClaudeCreditPage.ReadAsync(view, signIn: true, Task.Delay,
                () => Environment.TickCount64, closed.Token);
            return MacClaudeCreditPage.Parse(page);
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

    // A menu-bar app has no menu, so ⌘V would do nothing: the code from the browser is pasted through this Edit menu,
    // which is there only while the sign-in window is. Returns what takes it away again.
    internal static Action InstallEditMenu()
    {
        NSMenu? previous = NSApplication.SharedApplication.MainMenu;
        NSApplication.SharedApplication.MainMenu = EditMenu();
        // The setter does not take null, so "no menu before" becomes an empty menu.
        return () => NSApplication.SharedApplication.MainMenu = previous ?? new NSMenu();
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
            throw new IOException("The Claude sign-in data store is still listed.");
    }

    // One web view with the delegates that refuse new windows, capture and non-https pages.
    private sealed class View : MacClaudeCreditPage.IView
    {
        private readonly MacGeminiNavigationDelegate navigation = new();
        private readonly MacGeminiUiDelegate ui = new();
        private bool failed;

        internal View(CGRect frame, WKWebViewConfiguration configuration)
        {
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

        public void Reopen() => Web.LoadRequest(new NSUrlRequest(new NSUrl(ApiCreditPages.ClaudeUrl)));

        public void Hint(string text)
        {
            if (Label is not null && Label.StringValue != text) Label.StringValue = text;
        }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) =>
            MacGeminiWebKit.EvaluateAsync(Web, MacClaudeCreditPage.ReadScript, cancellationToken);

        internal void Release(NSWindow? owner)
        {
            navigation.Failed = null;
            MacGeminiWebKit.Release(owner, Web);
        }
    }
}
