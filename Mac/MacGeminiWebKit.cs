using AppKit;
using CoreGraphics;
using Foundation;
using WebKit;

namespace AiBurgerClock;

// Shared WKWebView plumbing of the hidden web readers (Gemini app usage, 0.9.6; Claude API credits): the Gemini data
// store, the delegates that refuse everything the page may ask for, the window teardown and the data store removal. No cookie, token or storage API is used anywhere:
// the web view only loads the page, the app never reads what the login left in the data store.
internal static class MacGeminiWebKit
{
    internal const string Host = "gemini.google.com";

    // Fixed identifier of the app's own persistent data store (a constant of this app, not an account value). Logout
    // removes the store by this identifier. The user agent and every other setting stay at the WKWebView defaults.
    internal static readonly NSUuid ProductionDataStoreId = new("5c1b0e2a-7d3f-4b8e-9a61-2f4d8e0b7c13");

    // The store the sign-in window, the hidden reader and logout use. A smoke run switches it to a store of its own, so
    // its menu items never sign in to, read or remove the store of the app in real use (same bundle id, same user).
    internal static NSUuid DataStoreId { get; private set; } = ProductionDataStoreId;

    internal static void UseSmokeDataStore() => DataStoreId = new NSUuid();

    internal static WKWebViewConfiguration Configuration(bool restrictPlayback) =>
        Configuration(DataStoreId, restrictPlayback);

    internal static WKWebViewConfiguration Configuration(NSUuid dataStoreId, bool restrictPlayback = false)
    {
        var configuration = new WKWebViewConfiguration { WebsiteDataStore = WKWebsiteDataStore.Create(dataStoreId) };
        // Hidden reads never start audio or video on their own (no autoplay without a user gesture).
        if (restrictPlayback) configuration.MediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypes.All;
        return configuration;
    }

    internal static NSWindow CreateWindow(CGRect frame, string title, NSView content)
    {
        var window = new NSWindow(frame, NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
            NSBackingStore.Buffered, false) { Title = title, ContentView = content };
        // Owned and released by this code only (a closed window must not release itself a second time).
        window.ReleaseWhenClosed(false);
        return window;
    }

    internal static void Release(NSWindow? window, WKWebView? web)
    {
        if (web is not null)
        {
            web.StopLoading();
            web.NavigationDelegate = null!;
            web.UIDelegate = null!;
        }
        if (window is not null)
        {
            window.OrderOut(null);
            window.ContentView = null!;
            window.Close();
        }
        web?.Dispose();
        window?.Dispose();
    }

    // The script's string answer; null when it answered anything else or failed.
    internal static async Task<string?> EvaluateAsync(WKWebView web, string script, CancellationToken cancellationToken)
    {
        // EvaluateJavaScript cannot be cancelled: stop waiting for it when the read is cancelled or times out.
        Task<NSObject?> evaluation = web.EvaluateJavaScriptAsync(script)!;
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = cancellationToken.Register(() => cancelled.TrySetResult());
        if (await Task.WhenAny(evaluation, cancelled.Task) != evaluation)
        {
            _ = evaluation.ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            cancellationToken.ThrowIfCancellationRequested();
        }
        try { return (await evaluation as NSString)?.ToString(); }
        catch (NSErrorException) { return null; }
    }

    // Removes a persistent data store by its identifier (no web view may use it any more). False when it is still listed.
    internal static async Task<bool> RemoveDataStoreAsync(NSUuid id)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            // Release the managed wrappers of closed web views and stores.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            if (!await IsListedAsync(id)) return true; // never created, or already gone
            try { await WKWebsiteDataStore.RemoveAsync(id); }
            catch (Exception) { /* still in use or a transient error: checked below */ }
            if (!await IsListedAsync(id)) return true;
            if (attempt == 2) await WipeDataAsync(id);
            await Task.Delay(500);
        }
        return false;
    }

    internal static async Task<bool> IsListedAsync(NSUuid id)
    {
        // Listing the stores as the very first WebKit call of the process crashes the app (checked: SIGSEGV inside WebKit's
        // fetchAllDataStoreIdentifiers). A throw-away in-memory store starts WebKit up first and leaves nothing on disk.
        using (WKWebsiteDataStore.NonPersistentDataStore) { }
        NSUuid?[] identifiers = (await WKWebsiteDataStore.FetchAllDataStoreIdentifiersAsync()).ToArray();
        return identifiers.Any(identifier => identifier is not null && identifier.IsEqual(id));
    }

    // Fallback when the store itself will not go away: empty it, then try to remove it again.
    private static async Task WipeDataAsync(NSUuid id)
    {
        try
        {
            using WKWebsiteDataStore store = WKWebsiteDataStore.Create(id);
            await store.RemoveDataOfTypesAsync(WKWebsiteDataStore.AllWebsiteDataTypes, NSDate.FromTimeIntervalSince1970(0));
        }
        catch (Exception) { /* the next attempt reports the outcome */ }
    }
}

// Everything the page may ask for is refused: new windows (window.open, target=_blank), camera/microphone capture and
// geolocation. JavaScript dialogs and file choosers are not implemented, so WebKit cancels them.
internal sealed class MacGeminiUiDelegate : WKUIDelegate
{
    public override WKWebView CreateWebView(WKWebView webView, WKWebViewConfiguration configuration,
        WKNavigationAction navigationAction, WKWindowFeatures windowFeatures) => null!;

    public override void RequestMediaCapturePermission(WKWebView webView, WKSecurityOrigin origin, WKFrameInfo frame,
        WKMediaCaptureType type, Action<WKPermissionDecision> decisionHandler) => decisionHandler(WKPermissionDecision.Deny);
}

// Main-frame navigation guard and completion callbacks. Only https is loaded; every https main-frame move is followed
// (Google may refresh a signed-in session through accounts.google.com and come back, so a hidden read must not stop it).
internal sealed class MacGeminiNavigationDelegate : WKNavigationDelegate
{
    internal Action? Finished;
    internal Action? Failed;
    internal Action<string>? Navigated;

    public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction,
        Action<WKNavigationActionPolicy> decisionHandler)
    {
        NSUrl? url = navigationAction.Request.Url;
        bool mainFrame = navigationAction.TargetFrame?.MainFrame ?? true;
        if (!mainFrame)
        {
            decisionHandler(WKNavigationActionPolicy.Allow);
            return;
        }
        if (url is null || url.Scheme != "https")
        {
            decisionHandler(WKNavigationActionPolicy.Cancel);
            return;
        }
        Navigated?.Invoke(url.Host ?? "");
        decisionHandler(WKNavigationActionPolicy.Allow);
    }

    public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation) => Finished?.Invoke();

    public override void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Fail(error);

    public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Fail(error);

    public override void ContentProcessDidTerminate(WKWebView webView) => Failed?.Invoke();

    // A cancel (our own policy decision or a newer load replacing this one) is not a failure.
    private void Fail(NSError error)
    {
        bool cancelled = (error.Domain == NSError.NSUrlErrorDomain && error.Code == -999) ||
            (error.Domain == "WebKitErrorDomain" && error.Code == 102);
        if (!cancelled) Failed?.Invoke();
    }
}
