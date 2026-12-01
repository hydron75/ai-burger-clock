using AppKit;
using CoreGraphics;
using Foundation;
using WebKit;

namespace AiBurgerClock;

// IAiStudioStatusReader for the Mac host (#236). Every read builds one WKWebView on a non-persistent data store inside a
// window that is never ordered in, loads the fixed AI Studio status page, evaluates the shared read script every 300 ms
// until the shared decoder accepts the answer, and releases everything again. Nothing is shared with the Gemini app
// reader's data store, and no cookie, token, storage or network API is used. The shared monitor owns the 15-minute
// schedule and the 60-second limit; this reader stops as soon as its token is cancelled. It runs on the main thread.
// The load action is replaced only by the native smoke, which loads a synthetic page at the same address.
internal sealed class MacAiStudioStatusReader(Action<Action> runOnMainThread, Action<WKWebView>? load = null)
    : IAiStudioStatusReader
{
    internal const int PollMilliseconds = 300;
    internal const string AcceptLanguage = "en-US";
    private static readonly string Script = "JSON.stringify(" + AiStudioStatusPage.ReadScript + ")";
    private int active;

    // Smoke: reads that built a web view, reads still owning one, and main-frame or frame moves that were refused.
    internal int Sessions { get; private set; }
    internal int Active => Volatile.Read(ref active);
    internal int RefusedNavigations { get; private set; }

    public Task<AiStudioPageText?> ReadAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<AiStudioPageText?>(cancellationToken);
        var done = new TaskCompletionSource<AiStudioPageText?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Increment(ref active);
        runOnMainThread(async () =>
        {
            AiStudioPageText? page = null;
            Exception? failure = null;
            try { page = await ReadOnMainAsync(cancellationToken); }
            catch (Exception error) { failure = error; }
            // The web view is already released here: the caller never sees a result while one is still alive.
            Interlocked.Decrement(ref active);
            if (failure is OperationCanceledException) done.TrySetCanceled(cancellationToken);
            else if (failure is not null) done.TrySetException(failure);
            else done.TrySetResult(page);
        });
        return done.Task;
    }

    // Shutdown: waits until no read owns a web view any more.
    internal async Task WaitIdleAsync(TimeSpan limit)
    {
        DateTime end = DateTime.UtcNow + limit;
        while (Active > 0 && DateTime.UtcNow < end) await Task.Delay(50);
    }

    private async Task<AiStudioPageText?> ReadOnMainAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested(); // already cancelled: no web view, no request
        NSObject activity = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.InitiatedAllowingIdleSystemSleep,
            "AI Studio status page read");
        Session? session = null;
        try
        {
            session = new Session(() => RefusedNavigations++);
            Sessions++;
            if (!await session.LoadAsync(load ?? LoadStatusPage, cancellationToken)) return null;
            while (session.IsOnSource)
            {
                string? json = await session.EvaluateAsync(Script, cancellationToken);
                if (!session.IsOnSource) return null;
                if (json is not null && AiStudioStatusPage.Decode(json) is { } page) return page;
                await Task.Delay(PollMilliseconds, cancellationToken);
            }
            return null;
        }
        finally
        {
            session?.Dispose();
            NSProcessInfo.ProcessInfo.EndActivity(activity);
        }
    }

    private static void LoadStatusPage(WKWebView web)
    {
        using var url = new NSUrl(ProviderStatusPages.AiStudio.AbsoluteUri);
        using var request = new NSMutableUrlRequest(url);
        // The shared judgment reads the English page (the Windows host opens its web view in en-US). Without this the
        // page comes in the system language. No other header is set.
        request["Accept-Language"] = AcceptLanguage;
        web.LoadRequest(request);
    }

    private sealed class Session : IDisposable
    {
        private readonly WKWebsiteDataStore store = WKWebsiteDataStore.NonPersistentDataStore;
        private readonly WKWebViewConfiguration configuration;
        private readonly WKWebView web;
        private readonly NSWindow window;
        private readonly Navigation navigation;
        private readonly MacGeminiUiDelegate ui = new(); // refuses new windows and capture requests
        private readonly TaskCompletionSource<bool> loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Session(Action refused)
        {
            configuration = new WKWebViewConfiguration
            {
                WebsiteDataStore = store,
                MediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypes.All
            };
            navigation = new(mainFrame =>
            {
                refused();
                // A refused main-frame move before the page arrived (a redirect) ends the read.
                if (mainFrame) loaded.TrySetResult(false);
            }, succeeded => loaded.TrySetResult(succeeded));
            var frame = new CGRect(0, 0, 1000, 800);
            web = new WKWebView(frame, configuration) { NavigationDelegate = navigation, UIDelegate = ui };
            // Never ordered in: no window on screen, no Dock or menu bar change, no focus change.
            window = MacGeminiWebKit.CreateWindow(frame, "AI Studio status", web);
        }

        internal bool IsOnSource => AiStudioStatusPage.IsSource(web.Url?.AbsoluteString);

        internal async Task<bool> LoadAsync(Action<WKWebView> start, CancellationToken cancellationToken)
        {
            using CancellationTokenRegistration registration = cancellationToken.Register(() => loaded.TrySetCanceled(cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            start(web);
            return await loaded.Task;
        }

        internal async Task<string?> EvaluateAsync(string script, CancellationToken cancellationToken)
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

        public void Dispose()
        {
            MacGeminiWebKit.Release(window, web);
            navigation.Dispose();
            ui.Dispose();
            configuration.Dispose();
            store.Dispose();
        }
    }

    // Only the shared source address may be loaded, in the main frame and in frames alike; everything else is cancelled.
    private sealed class Navigation(Action<bool> refused, Action<bool> completed) : WKNavigationDelegate
    {
        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction,
            Action<WKNavigationActionPolicy> decisionHandler)
        {
            if (AiStudioStatusPage.IsSource(navigationAction.Request.Url?.AbsoluteString))
            {
                decisionHandler(WKNavigationActionPolicy.Allow);
                return;
            }
            decisionHandler(WKNavigationActionPolicy.Cancel);
            refused(navigationAction.TargetFrame?.MainFrame ?? false);
        }

        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation) => completed(true);
        public override void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Fail(error);
        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Fail(error);
        public override void ContentProcessDidTerminate(WKWebView webView) => completed(false);

        // A cancel (our own policy decision or a newer load) is not a load failure.
        private void Fail(NSError error)
        {
            bool cancelled = (error.Domain == NSError.NSUrlErrorDomain && error.Code == -999) ||
                (error.Domain == "WebKitErrorDomain" && error.Code == 102);
            if (!cancelled) completed(false);
        }
    }
}
