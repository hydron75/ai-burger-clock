using System.Diagnostics;
using AppKit;
using CoreGraphics;
using Foundation;
using WebKit;

namespace AiBurgerClock;

// The AI Studio status page on the Mac (#236). VerifyReaderAsync and VerifyPanelAsync are part of the native smoke:
// synthetic pages only (loaded into the real web view under the fixed address) and synthetic readings, no network.
// RunLiveCheck (--check-ai-studio) reads the real public page once and reports what came out of it; it shows no window,
// opens no database and changes nothing.
internal static class MacAiStudioSmoke
{
    private const string OtherAddress = "https://other.example.invalid/";
    private const int HoldSeconds = 20;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("AI Studio: " + message);
    }

    // A healthy page of the shape the shared read script expects. The dashboard appears late, like the real one; before
    // that the page tries to leave and to add a frame from another address, which must both be refused.
    private static string Page => """
        <!doctype html><html lang="en"><body><p>Google AI Studio and the Gemini API Status</p><div id="root"></div>
        <script>
        setTimeout(() => {
          const frame = document.createElement('iframe');
          frame.src = 'https://frame.example.invalid/';
          document.body.appendChild(frame);
          location.href = 'https://redirect.example.invalid/';
        }, 100);
        setTimeout(() => {
          const day = '<ms-status-dashboard-day><div class="xap-inline-dialog timeline-day" data-disabled="false" style="width:8px;height:8px"></div></ms-status-dashboard-day>';
          const service = name => `<div><span data-testid="service-name">${name}</span><ms-status-dashboard><div>Today</div><div class="timeline-grid">${day}</div></ms-status-dashboard></div>`;
          const log = '<div><div class="daily-log-date">Jan 5, 2026</div><ms-status-daily-log><div class="daily-log"><div class="incident-title">Synthetic incident</div><div class="incident-event"><div class="incident-update-status">Resolved</div></div></div></ms-status-daily-log></div>';
          document.getElementById('root').innerHTML = `<div class="status-page-container"><button data-testid="tier-filter-all" aria-selected="true">All Tiers</button><div class="status-content">All Systems Operational</div>${['API', 'Multimodal Live API', 'Google AI Studio'].map(service).join('')}<div class="daily-log-container"><h3>Past Incidents</h3>${log}</div></div>`;
        }, 900);
        </script></body></html>
        """;

    private static void LoadSynthetic(WKWebView web, string html)
    {
        using var content = new NSString(html);
        using var address = new NSUrl(ProviderStatusPages.AiStudio.AbsoluteUri);
        web.LoadHtmlString(content, address);
    }

    private static int VisibleWindows() => ShownWindows().Count;

    // One visible window of this app as text, taken while it is up: a window that closes later is not touched again.
    private readonly record struct Shown(nint Handle, string Text);

    private static List<Shown> ShownWindows()
    {
        NSScreen[] screens = NSScreen.Screens;
        CGPoint pointer = NSEvent.CurrentMouseLocation;
        var shown = new List<Shown>();
        foreach (NSWindow window in NSApplication.SharedApplication.DangerousWindows)
        {
            if (!window.IsVisible) continue;
            CGRect frame = window.Frame;
            shown.Add(new(window.Handle,
                $"display={Display(screens, window.Screen)} level={(long)window.Level} " +
                $"frame={frame.Width:0}x{frame.Height:0}@{frame.X:0},{frame.Y:0} under-pointer={(frame.Contains(pointer) ? "yes" : "no")} " +
                $"class={window.Class.Name} title=\"{window.Title}\""));
        }
        return shown;
    }

    // 1-based index of a display, 0 when there is none.
    private static int Display(NSScreen[] screens, NSScreen? screen) =>
        screen is null ? 0 : Array.FindIndex(screens, item => item.Frame == screen.Frame) + 1;

    // A failed window count alone does not say which window came or went, so the failure prints them all first.
    private static void CheckWindows(bool condition, string message, IReadOnlyList<Shown> expected,
        NSWindow? statusItemWindow, bool? readingShown)
    {
        if (condition) return;
        Console.WriteLine(DescribeWindows(message, expected, ShownWindows(), statusItemWindow, readingShown));
        Check(false, message);
    }

    // Expected: the windows visible before the reads; counted: the ones visible now. Only the app's own windows are
    // listed (class, title, frame, level, display): no page text and no account value.
    private static string DescribeWindows(string message, IReadOnlyList<Shown> expected, IReadOnlyList<Shown> counted,
        NSWindow? statusItemWindow, bool? readingShown)
    {
        NSScreen[] screens = NSScreen.Screens;
        CGPoint pointer = NSEvent.CurrentMouseLocation;
        var lines = new List<string>
        {
            $"WINDOWS: {message} expected {expected.Count}, counted {counted.Count}; status item on display " +
            $"{Display(screens, statusItemWindow?.Screen)} of {screens.Length}; pointer on display " +
            $"{Array.FindIndex(screens, item => item.Frame.Contains(pointer)) + 1}; reading window shown at load: " +
            (readingShown?.ToString() ?? "unknown")
        };
        lines.AddRange(expected.Where(window => counted.All(other => other.Handle != window.Handle))
            .Select(window => "WINDOWS:   missing " + window.Text));
        lines.AddRange(counted.Select(window =>
            $"WINDOWS:   {(expected.Any(other => other.Handle == window.Handle) ? "same   " : "new    ")} {window.Text}"));
        return string.Join('\n', lines);
    }

    // The report is printed only after a failure, so every run checks once what it would say.
    private static void VerifyWindowReport(NSWindow? statusItemWindow)
    {
        List<Shown> counted = ShownWindows();
        string report = DescribeWindows("self-check", [new(0, "synthetic")], counted, statusItemWindow, false);
        string[] lines = report.Split('\n');
        Check(lines.Length == counted.Count + 2 && lines[0].Contains($"expected 1, counted {counted.Count}", StringComparison.Ordinal) &&
              lines[1] == "WINDOWS:   missing synthetic" && lines.Skip(2).All(line => line.StartsWith("WINDOWS:   new ", StringComparison.Ordinal)),
            "the window report is wrong:\n" + report);
    }

    // The real reader and web view against synthetic pages: read, refused moves, cancellation, release, no window.
    internal static async Task<string> VerifyReaderAsync(NSWindow? statusItemWindow)
    {
        static void OnMain(Action action) => NSApplication.SharedApplication.BeginInvokeOnMainThread(action);
        VerifyWindowReport(statusItemWindow);
        List<Shown> expected = ShownWindows();
        int visible = expected.Count;
        bool? windowShown = null;

        var healthy = new MacAiStudioStatusReader(OnMain, web =>
        {
            windowShown = web.Window?.IsVisible;
            LoadSynthetic(web, Page);
        });
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var watch = Stopwatch.StartNew();
        AiStudioPageText? page = await healthy.ReadAsync(limit.Token);
        double seconds = watch.Elapsed.TotalSeconds;
        Check(page is not null, "the synthetic healthy page was not read.");
        Check(page!.Language == "en" && page.Tier == "All Tiers" && page.Components.Length == 3 && page.Incidents.Length == 1,
            "the synthetic page was decoded into other values.");
        AiStudioAssessment assessment = AiStudioStatusPage.Parse(page, new(2026, 1, 6, 0, 0, 0, TimeSpan.Zero));
        Check(assessment.Status == OfficialStatus.Operational, $"the synthetic healthy page was judged {assessment.Status}.");
        Check(healthy.RefusedNavigations >= 2, $"the redirect and the foreign frame were not both refused ({healthy.RefusedNavigations}).");
        Check(healthy.Sessions == 1 && healthy.Active == 0, "the web view of a finished read was not released.");
        CheckWindows(windowShown == false && VisibleWindows() == visible, "the read showed a window.",
            expected, statusItemWindow, windowShown);

        // A page that never becomes ready: the caller's limit stops the read and releases the web view.
        var pending = new MacAiStudioStatusReader(OnMain,
            web => LoadSynthetic(web, "<!doctype html><html lang=\"en\"><body>synthetic loading</body></html>"));
        using var shortLimit = new CancellationTokenSource(TimeSpan.FromMilliseconds(1200));
        watch.Restart();
        bool cancelled = false;
        try { await pending.ReadAsync(shortLimit.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && watch.Elapsed < TimeSpan.FromSeconds(6), "a read of a page that never became ready did not stop at its limit.");
        Check(pending.Sessions == 1 && pending.Active == 0, "the web view of a cancelled read was not released.");

        // Already cancelled: no web view and no load.
        bool refused = false;
        try { await pending.ReadAsync(new CancellationToken(canceled: true)); }
        catch (OperationCanceledException) { refused = true; }
        Check(refused && pending.Sessions == 1 && pending.Active == 0, "an already cancelled read built a web view.");

        // Any other address is refused before it is loaded.
        var other = new MacAiStudioStatusReader(OnMain, web =>
        {
            using var address = new NSUrl(OtherAddress);
            using var request = new NSUrlRequest(address);
            web.LoadRequest(request);
        });
        using var otherLimit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        Check(await other.ReadAsync(otherLimit.Token) is null && other.RefusedNavigations == 1 && other.Active == 0,
            "a load of another address was not refused.");
        CheckWindows(VisibleWindows() == visible, "the reads left a window on screen.", expected, statusItemWindow, windowShown);
        return $"AI Studio reader (synthetic page in the real web view: read in {seconds:0.0}s, redirect and foreign frame refused, " +
               "cancel at the limit, pre-cancelled and foreign address make no read, web view released every time, no window)";
    }

    private sealed class SyntheticReader(AiStudioPageText page) : IAiStudioStatusReader
    {
        public Task<AiStudioPageText?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<AiStudioPageText?>(page);
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The smoke makes no request.");
    }

    private static AiStudioPageText Degraded() => new("en", "All Tiers", "Degraded Performance",
        [new("API", "Degraded Performance"), new("Multimodal Live API", ""), new("Google AI Studio", "")], []);

    // The Google AI card with the combined status: the two source lines, the AI Studio link of its detail tip only, and
    // (while the popover is shown) a real click on that link.
    internal static async Task<string> VerifyPanelAsync(MacStatusPanel panel, ScheduleSnapshot schedule,
        IReadOnlyList<ProviderStatus> healthy, IReadOnlyList<QuotaState> quotas, DateTimeOffset now, Func<int> linkRequests)
    {
        string address = ProviderStatusPages.AiStudio.AbsoluteUri;
        // The shared monitor with a reader: its Gemini card carries both sources.
        var reader = new SyntheticReader(Degraded());
        using var http = new HttpClient(new NoNetwork());
        using var monitor = new StatusMonitor(new ProviderStatusClient(http), aiStudioReader: reader);
        await monitor.RefreshAiStudioAsync(reader, CancellationToken.None);
        ProviderStatus google = monitor.Snapshot().Single(item => item.Provider == ProviderKind.Gemini);
        Check(google.GoogleSources is { StudioStatus: OfficialStatus.Degraded } && google.Status == OfficialStatus.Degraded,
            "the shared monitor did not combine the reader's result into the Google AI status.");

        ProviderStatus[] combined = [.. healthy.Select(item => item.Provider == ProviderKind.Gemini ? google : item)];
        panel.Update(schedule, combined, quotas, false, now.AddMinutes(5), "");
        panel.Verify(schedule, combined, quotas);
        string detail = panel.CardDetail(ProviderKind.Gemini);
        string[] lines = detail.Split('\n');
        Check(lines.Count(line => line.StartsWith("Gemini 앱: ", StringComparison.Ordinal)) == 1 &&
              lines.Count(line => line.StartsWith("Gemini API·AI Studio: ", StringComparison.Ordinal)) == 1 && lines[^1] == address,
            "the Google AI detail misses the two source lines or the AI Studio address.");
        Check(panel.CardLink(ProviderKind.Gemini) is { Label: MacStatusPanel.AiStudioLinkLabel } link && link.Address == address,
            "the Google AI card offers no AI Studio link.");
        Check(Enum.GetValues<ProviderKind>().Where(kind => kind != ProviderKind.Gemini).All(kind => panel.CardLink(kind) is null),
            "another card offers a link.");

        MacDetailTip.Link offered = panel.CardLink(ProviderKind.Gemini)!.Value;
        MacDetailTip.LinkProbe tip = MacDetailTip.ProbeLink(detail, offered);
        Check(tip.Width == MacDetailTip.Width && tip.Interactive && !tip.Overflows && tip.LinkInside &&
              tip.Label == MacStatusPanel.AiStudioLinkLabel && tip.Help == address,
            $"the tip with a link is wrong (width {tip.Width}, interactive {tip.Interactive}, link inside {tip.LinkInside}).");
        Check(tip.Text == detail[..^(address.Length + 1)] && !tip.Text.Contains(address, StringComparison.Ordinal),
            "the tip repeats the address the link stands for, or lost other text.");
        MacDetailTip.LinkProbe tall = MacDetailTip.ProbeLink(
            string.Join('\n', Enumerable.Repeat("합성 줄", 60)) + "\n" + address, offered, 200);
        Check(tall.Overflows && tall.Interactive && tall.Height == 200 && tall.LinkInside, "the link of a tip taller than the screen is lost.");
        MacDetailTip.LinkProbe plain = MacDetailTip.ProbeLink(panel.CardDetail(ProviderKind.Claude), null);
        Check(!plain.Interactive && plain.Label is null, "a tip without a link takes the mouse.");
        RenderPictures(detail, offered);

        string clicked = "popover not shown: the on-screen link click not checked";
        if (panel.IsShown)
        {
            CGRect? other = panel.ShowDetailTip(ProviderKind.Claude, null);
            Check(other is not null && !MacDetailTip.ShownInteractive && !MacDetailTip.ShownHasLink, "the Claude tip takes the mouse.");
            CGRect? frame = panel.ShowDetailTip(ProviderKind.Gemini, null);
            Check(frame is { } shown && shown.Width == MacDetailTip.Width && MacDetailTip.ShownInteractive && MacDetailTip.ShownHasLink,
                "the Google AI tip with its link did not appear.");
            NSScreen screen = NSScreen.Screens.FirstOrDefault(item => item.Frame.IntersectsWith(frame!.Value)) ?? NSScreen.MainScreen!;
            Check(screen.VisibleFrame.Contains(frame!.Value), $"the Google AI tip {frame.Value} is not inside the screen {screen.VisibleFrame}.");
            // The tip joins the card's lower edge (upper edge when there is no room below) under the cursor.
            CGRect card = panel.CardScreenFrame(ProviderKind.Gemini);
            CGRect placed = frame.Value;
            Check((Math.Abs(placed.Bottom - card.Y - 1) <= 1.5 || Math.Abs(placed.Y - card.Bottom + 1) <= 1.5) &&
                  placed.Left <= card.GetMidX() && placed.Right >= card.GetMidX(),
                $"the cursor cannot reach the tip {placed} from the Google AI card {card} without leaving it.");
            int before = linkRequests();
            Check(MacDetailTip.ClickShownLink(), "the shown link could not be clicked.");
            for (int wait = 0; wait < 40 && linkRequests() == before; wait++) await Task.Delay(50);
            Check(linkRequests() == before + 1, "a click on the link did not request the AI Studio page.");
            await Task.Delay(100);
            Check(!MacDetailTip.IsShown && panel.IsShown, "after the link click the tip stayed or the popover closed.");
            clicked = "a click posted to the shown link requests the page once, removes the tip and keeps the popover";
        }
        // Without AI Studio the card has no link again.
        panel.Update(schedule, healthy, quotas, false, now.AddMinutes(5), "");
        panel.Verify(schedule, healthy, quotas);
        Check(panel.CardLink(ProviderKind.Gemini) is null && !panel.CardDetail(ProviderKind.Gemini).Contains(address, StringComparison.Ordinal),
            "the link stayed although AI Studio is not shown.");
        return "AI Studio card (shared monitor combines it, 'Gemini 앱'/'Gemini API·AI Studio' lines, link on the Google AI tip only, " +
               $"address not repeated, {MacDetailTip.Width}pt wide, kept when the tip scrolls; {clicked})";
    }

    private static void RenderPictures(string detail, MacDetailTip.Link link)
    {
        string? folder = Environment.GetEnvironmentVariable(MacQuotaRowImages.EnvironmentVariable);
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        foreach (bool dark in new[] { false, true })
            if (MacDetailTip.SnapshotPng(detail, dark, link) is { } png)
                File.WriteAllBytes(Path.Combine(folder, $"mac-detail-status-Gemini-aistudio-{(dark ? "dark" : "light")}.png"), png.ToArray());
    }

    // ---- --check-ai-studio: one real read ----

    internal static int RunLiveCheck()
    {
        NSApplication application = NSApplication.SharedApplication;
        application.ActivationPolicy = NSApplicationActivationPolicy.Accessory;
        application.Delegate = new LiveCheckDelegate();
        NSApplication.Main([]);
        return 1; // not reached: the delegate ends the process with the result
    }

    private sealed class LiveCheckDelegate : NSApplicationDelegate
    {
        public override async void DidFinishLaunching(NSNotification notification)
        {
            int result = 1;
            try { result = await ReadOnceAsync(); }
            catch (Exception error) { Console.Error.WriteLine($"FAIL: {error.GetType().Name}: {error.Message}"); }
            Environment.Exit(result);
        }
    }

    private static async Task<int> ReadOnceAsync()
    {
        var reader = new MacAiStudioStatusReader(action => NSApplication.SharedApplication.BeginInvokeOnMainThread(action));
        int visible = 0;
        bool activated = false;
        NSTimer sampler = NSTimer.CreateRepeatingScheduledTimer(0.1, _ =>
        {
            visible = Math.Max(visible, VisibleWindows());
            activated |= NSApplication.SharedApplication.Active;
        });
        using var deadline = new CancellationTokenSource(StatusMonitor.AiStudioRequestTimeout);
        var watch = Stopwatch.StartNew();
        AiStudioPageText? page = null;
        string end = "응답";
        try { page = await reader.ReadAsync(deadline.Token); }
        catch (OperationCanceledException) { end = "60초 한도 초과"; }
        watch.Stop();
        sampler.Invalidate();

        DateTimeOffset now = DateTimeOffset.UtcNow;
        AiStudioAssessment result = AiStudioStatusPage.Parse(page, now);
        Console.WriteLine($"읽기: {(page is null ? "실패" : "성공")} ({end}), {watch.Elapsed.TotalSeconds:0.00}초, 거부한 탐색 {reader.RefusedNavigations}건");
        if (page is not null)
        {
            Console.WriteLine($"페이지: language={page.Language}, tier={page.Tier}, banner={page.Banner}");
            foreach (AiStudioComponentText component in page.Components)
                Console.WriteLine($"  {component.Name}: today='{component.Today}'");
            // A date counts as read when the shared judgment accepts a page holding only an entry with that date.
            int dated = page.Incidents.Count(incident => incident is not null && AiStudioStatusPage.Parse(
                new("en", "All Tiers", AiStudioStatusPage.OperationalBanner,
                    [new("API", ""), new("Multimodal Live API", ""), new("Google AI Studio", "")],
                    [new("x", "Resolved", incident.Date)]), now).Status != OfficialStatus.Unknown);
            Console.WriteLine($"사건 로그: {page.Incidents.Length}건, 날짜 읽기 성공 {dated}건");
        }
        Console.WriteLine($"판정: {result.Status} · {result.Reason}" +
            (result.IncidentTitle.Length > 0 ? " · 사건: " + result.IncidentTitle : ""));
        Console.WriteLine($"조회 중 보인 창 최대 {visible}개, 앱 활성화 {(activated ? "있음" : "없음")}, 남은 읽기 {reader.Active}");
        // Stay alive for a while so that the web processes left after the release can be listed from outside.
        Console.WriteLine($"RELEASED pid={Environment.ProcessId} (프로세스 {HoldSeconds}초 유지)");
        Console.Out.Flush();
        await Task.Delay(TimeSpan.FromSeconds(HoldSeconds));
        return result.Status == OfficialStatus.Unknown ? 1 : 0;
    }
}
