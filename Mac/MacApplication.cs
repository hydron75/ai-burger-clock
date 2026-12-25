using System.Net.NetworkInformation;
using System.Reflection;
using AppKit;
using CoreGraphics;
using Foundation;
using ObjCRuntime;

namespace AiBurgerClock;

[Register("AIBurgerClockMacApplication")]
internal sealed partial class MacApplication(UsageStore store, bool smoke) : NSApplicationDelegate
{
    private readonly CancellationTokenSource lifetime = new();
    // Unified log (Console app / `log`): subsystem = bundle id, category = display.
    private static readonly CoreFoundation.OSLog DisplayLog = new("com.hydron75.aiburgerclock", "display");
    private readonly HashSet<Task> pendingWrites = [];
    private Task initialization = Task.CompletedTask;
    private HttpClient? http;
    private StatusMonitor? statusMonitor;
    private AccountQuotaMonitor? quotaMonitor;
    // Gemini app usage (0.9.6): hidden WKWebView reader, sign-in window and the menu-bar submenu.
    private MacGeminiWebBackend? geminiBackend;
    private MacGeminiWebController? geminiWeb;
    // API credit balances: Claude & Google AI via local WKWebView, OpenAI via read-only remote GET. Manual only, default off.
    private readonly List<IMacApiCreditSource> apiCredits = [];
    // AI Studio status page of the Google AI card (#236): its hidden reader.
    private MacAiStudioStatusReader? aiStudioReader;
    // Smoke: AI Studio link requests that reached the host (the browser is not opened in a smoke run).
    private int aiStudioPageRequests;
    private MacStatusPanel? panel;
    private MacStatisticsWindow? statisticsWindow;
    private MacNotifications? notifications;
    // Quota recovery notification (#59 shared engine); created with the panel, see DidFinishLaunching.
    private MacQuotaNotifications? quotaNotifications;
    private MacClaudeAuthWarning? claudeAuthWarning;
    private NSStatusItem? statusItem;
    private NSScreen? smokeScreen; // smoke only: the display its window checks use (MacScreenGuard.Choose)
    private NSWindow? smokeAnchorWindow; // smoke only: stands in for the status item when its display is covered by a full-screen app
    private NSView? smokeAnchor;
    private NSImage? statusImage;
    // The TrayAppearance of the latest tick: schedule/service notifications are drawn from it, and the menu-bar
    // icon is drawn from the same value, so the banner picture and the menu bar cannot disagree.
    private TrayAppearance? shownAppearance;
    private TrayAppearance? statusAppearance;
    // Right-click menu only; left-click opens the status popover.
    private NSMenu? contextMenu;
    private NSTimer? timer;
    private NSObject? wakeObserver;
    // Shared per-second decision (plan PR 7a): transitions, provider alerts and the icon state.
    private StatusTicker? ticker;
    // Smoke: notification requests (notifications are not authorized in a smoke run) and duplicate warnings.
    private readonly List<(string Title, string Body)>? smokeNotifications = smoke ? [] : null;
    // Smoke: how each of those was drawn (kind and the appearance its picture would use).
    private readonly List<(MacNotificationKind Kind, TrayAppearance? Appearance)>? smokeNotificationLooks = smoke ? [] : null;
    private int duplicateWarnings;
    // Apply the user's holiday policy only after its stored setting is read successfully.
    private bool holidayEnabled;
    private bool holidayReady;
    // The holiday setting was read (or its read failed and the policy fell back to off); false only while start-up
    // runs or after quit cancelled start-up before that read.
    private bool holidayLoaded;
    private bool savingHoliday;
    private bool stopping;
    private bool stopped;
    private int uiRefreshQueued;
    private NetworkRefreshScheduler? networkRefresh;
    private int timerTicks;
    // Smoke: official-page requests that reached the host (the browser is not opened in a smoke run).
    private int statusPageRequests;
    // A smoke run fails unless its checks finish and pass (a quit during start-up must not read as a pass).
    internal int ExitCode { get; private set; } = smoke ? 1 : 0;

    public override void DidFinishLaunching(NSNotification notification)
    {
        NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Accessory;
        panel = new(RefreshAll, ShowStatistics, enabled => _ = ChangeHolidayAsync(enabled), ChangeAutoStart,
            OpenStatusPage, OpenAiStudioPage, (provider, type, note) => BeginRecord(provider, type, note, initialization, DateTimeOffset.UtcNow), smoke);
        quotaNotifications = new(() => stopping, enabled => store.SetQuotaRecoveryNotificationsEnabledAsync(enabled),
            enabled => store.SetQuotaEarlyResetNotificationsEnabledAsync(enabled),
            provider => quotaMonitor?.Snapshot().FirstOrDefault(state => state.Provider == provider),
            alert => notifications?.Show(alert.Title, alert.Body, MacNotificationKind.Quota, null),
            (text, error) => panel?.SetFeedback(text, error),
            BeginInvokeOnMainThread, () => RefreshDisplay(TickReason.ProviderChanged), pendingWrites,
            notificationsDenied: () => notifications?.Denied == true);
        // Claude CLI login-expiry warning: global, default OFF, same shared label/keys/texts as Windows.
        claudeAuthWarning = new(() => stopping, () => store.ReadClaudeAuthWarningAsync(lifetime.Token),
            enabled => store.SetClaudeAuthWarningEnabledAsync(enabled), expiry => store.RememberClaudeAuthWarningAsync(expiry),
            () => quotaMonitor?.LatestAuth(QuotaProvider.Claude), () => quotaNotifications!.CanShowNow,
            (title, body) => notifications?.Show(title, body, MacNotificationKind.ClaudeAuthExpiry, null),
            () => quotaNotifications!.DeferAfterExisting(), (text, error) => panel?.SetFeedback(text, error), pendingWrites);
        CreateGeminiWeb();
        CreateApiCredits();
        CreateContextMenu();
        statusItem = NSStatusBar.SystemStatusBar.CreateStatusItem(NSStatusItemLength.Square);
        if (statusItem.Button is { } button)
        {
            button.ImagePosition = NSCellImagePosition.ImageOnly;
            button.ImageScaling = NSImageScale.None;
            // No statusItem.Menu: it would open on every click. Route left and right clicks here instead.
            button.SendActionOn((NSEventType)(ulong)(NSEventMask.LeftMouseUp | NSEventMask.RightMouseUp));
            button.Activated += (_, _) => StatusItemClicked();
        }
        RefreshDisplay(TickReason.Initial);
        // One existing-style countdown timer; Schedule itself caches its date/policy calculations.
        // Common modes keep it running while the menu-bar menu is open (event-tracking mode).
        timer = NSTimer.CreateRepeatingTimer(TimeSpan.FromSeconds(1), _ =>
        {
            timerTicks++;
            RefreshDisplay(TickReason.Timer);
        });
        NSRunLoop.Main.AddTimer(timer, NSRunLoopMode.Common);
        initialization = InitializeAsync();
    }

    private void CreateContextMenu()
    {
        contextMenu = new NSMenu { AutoEnablesItems = false };
        contextMenu.AddItem(new NSMenuItem("Refresh", (_, _) => RefreshAll()));
        // Global, default OFF; the same shared label and detail as Windows. Stays in the right-click menu so
        // the popover and its height are unchanged.
        contextMenu.AddItem(quotaNotifications!.MenuItem);
        // Separate global setting, default OFF, right after the recovery item (Windows keeps the same order).
        contextMenu.AddItem(quotaNotifications.EarlyResetMenuItem);
        // Third alert setting, default OFF, right after the two quota items (Windows keeps the same order).
        contextMenu.AddItem(claudeAuthWarning!.MenuItem);
        // Gemini app usage: sign in / turn off / sign out. Off until the user signs in themselves.
        contextMenu.AddItem(geminiWeb!.MenuItem);
        // API credits, one submenu per provider (Claude, OpenAI remote, Google AI).
        foreach (IMacApiCreditSource credits in apiCredits) contextMenu.AddItem(credits.MenuItem);
        contextMenu.AddItem(new NSMenuItem("로그인 항목 설정 열기…", (_, _) => MacAutoStart.OpenSettings()) { Enabled = !smoke });
        contextMenu.AddItem(NSMenuItem.SeparatorItem);
        contextMenu.AddItem(new NSMenuItem("종료", "q", (_, _) => NSApplication.SharedApplication.Terminate(null)));
    }

    // The reader exists from the start (registered with the monitor); the setting says whether it is on. A smoke run keeps
    // its setting file in the run's temporary folder and never creates a web view.
    private void CreateGeminiWeb()
    {
        string directory = Path.GetDirectoryName(store.DatabasePath)!;
        var settings = MacGeminiWebSettings.Load(directory);
        if (smoke) MacGeminiWebKit.UseSmokeDataStore();
        var reader = new MacGeminiUsageReader(action => BeginInvokeOnMainThread(action));
        var login = new MacGeminiLoginWindow(action => BeginInvokeOnMainThread(action));
        geminiBackend = new(() => quotaMonitor, store, reader, login);
        geminiWeb = new(settings, geminiBackend, (text, error) => panel?.SetFeedback(text, error));
    }

    // A smoke run keeps its files in the run's temporary folder and never starts a credit monitor, web view, Keychain or HTTP call.
    private void CreateApiCredits()
    {
        string directory = Path.GetDirectoryName(store.DatabasePath)!;
        apiCredits.Add(CreateWebApiCredits(MacApiCreditSite.Claude, directory));
        apiCredits.Add(new MacOpenAiRemoteCredits(
            store,
            new MacKeychainSecretStore(),
            new MacOpenAiSetupWindow(action => BeginInvokeOnMainThread(action)),
            NotifyApiCredits,
            QueueDisplayRefresh));
        apiCredits.Add(CreateWebApiCredits(MacApiCreditSite.GoogleAi, directory));
    }

    private MacApiCredits CreateWebApiCredits(MacApiCreditSite site, string directory) =>
        new(site, store, new MacApiCreditWeb(site, directory, action => BeginInvokeOnMainThread(action)),
            NotifyApiCredits, QueueDisplayRefresh);

    // The popover's feedback line, opening the popover after a menu action so it is seen. Queued: the menu that raised
    // it must close first.
    private void NotifyApiCredits(string text, bool error, bool open) => BeginInvokeOnMainThread(() =>
    {
        if (stopping) return;
        if (open && panel?.IsShown != true) ShowPanel();
        panel?.SetFeedback(text, error);
    });

    // Right-click and control-click open the short menu; a left click toggles the popover.
    internal static bool IsContextClick(NSEvent? click) => click is not null &&
        (click.Type is NSEventType.RightMouseUp or NSEventType.RightMouseDown ||
         click.ModifierFlags.HasFlag(NSEventModifierMask.ControlKeyMask));

    private void StatusItemClicked()
    {
        if (stopping || statusItem?.Button is not { } button || contextMenu is null) return;
        if (IsContextClick(NSApplication.SharedApplication.CurrentEvent))
        {
            panel?.Close();
            contextMenu.PopUpMenu(null, new CGPoint(0, button.IsFlipped ? button.Bounds.Height + 4 : -4), button);
        }
        else if (panel?.IsShown == true) panel.Close();
        else ShowPanel();
    }

    private void ReportSmokeStoppedEarly()
    {
        if (smoke) Console.Error.WriteLine("FAIL: native smoke was quit during start-up, before its checks ran.");
    }

    private async Task InitializeAsync()
    {
        try
        {
            await store.InitializeAsync(lifetime.Token);
            holidayEnabled = await store.GetHolidayAdjustmentAsync(lifetime.Token);
            holidayLoaded = true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { ReportSmokeStoppedEarly(); return; }
        catch (Exception error)
        {
            // Never silently apply an unconfirmed policy; keep official-status and quota polling running.
            holidayEnabled = false;
            holidayLoaded = true;
            panel?.SetFeedback(FeedbackText.HolidayReadFailed(error.Message), error: true);
            if (smoke)
            {
                ExitCode = 1;
                Console.Error.WriteLine("FAIL: native smoke initialization: " + error.Message);
                // Queue instead of calling here: shutdown awaits this initialization task.
                BeginInvokeOnMainThread(() => NSApplication.SharedApplication.Terminate(null));
                return;
            }
        }
        // Read the recovery setting even if the holiday setting failed: they are independent keys.
        if (quotaNotifications is not null)
        {
            await quotaNotifications.LoadAsync(() => store.GetQuotaRecoveryNotificationsEnabledAsync(lifetime.Token));
            await quotaNotifications.LoadEarlyResetAsync(() => store.GetQuotaEarlyResetNotificationsEnabledAsync(lifetime.Token));
        }
        if (claudeAuthWarning is not null) await claudeAuthWarning.LoadAsync();
        try
        {
            if (stopping) { ReportSmokeStoppedEarly(); return; }
            holidayReady = true;
            RefreshHolidayControls();
            RefreshDisplay(TickReason.Initial);
            if (smoke)
            {
                await RunSmokeAsync();
                return;
            }
            http = ProviderStatusClient.CreateHttpClient();
            // The Google AI card also reads the AI Studio status page in a hidden, non-persistent web view (#236).
            aiStudioReader = new(action => BeginInvokeOnMainThread(action));
            statusMonitor = new(new ProviderStatusClient(http, xaiDiagnostic: LogXaiDiagnostic), store, scheduleAt: Schedule,
                aiStudioReader: aiStudioReader);
            var quotaClient = new AccountQuotaClient();
            quotaMonitor = new(AccountQuotaMonitor.CreateSourcesWithGemini(quotaClient, store, geminiBackend!.Source, geminiWeb!.Enabled), store);
            statusMonitor.Changed += QueueDisplayRefresh;
            quotaMonitor.Changed += QueueDisplayRefresh;
            // Only verified live responses (Succeeded), never Changed: cache loads, refresh starts and
            // failures must not decide a recovery. Hand-off only; see MacQuotaNotifications.OnSucceeded.
            quotaNotifications?.Attach(quotaMonitor);
            // System notification permission is optional and must not stop status/quota polling.
            try
            {
                notifications = new(text => panel?.SetFeedback(text));
                notifications.RequestPermission();
            }
            catch (Exception) { panel?.SetFeedback("알림 초기화 실패 · macOS 알림 설정을 확인하세요.", error: true); }
            RefreshAutoStart();
            wakeObserver = NSWorkspace.SharedWorkspace.NotificationCenter.AddObserver(NSWorkspace.DidWakeNotification,
                _ => RefreshAll(queueWhileRefreshing: true));
            networkRefresh = new NetworkRefreshScheduler(() => RefreshAll(queueWhileRefreshing: true));
            NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
            statusMonitor.Start();
            quotaMonitor.Start();
            // Restores the cached credit readings only; nothing is read until a sign-in or "지금 조회".
            foreach (IMacApiCreditSource credits in apiCredits) credits.Start();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            panel?.SetFeedback("초기화 실패: " + error.Message, error: true);
            if (smoke)
            {
                ExitCode = 1;
                Console.Error.WriteLine("FAIL: native smoke initialization: " + error.Message);
                BeginInvokeOnMainThread(() => NSApplication.SharedApplication.Terminate(null));
            }
        }
    }

    internal static string AppVersion { get; } = typeof(MacApplication).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";

    private ScheduleSnapshot Schedule(DateTimeOffset at) => AgentSchedule.GetSnapshot(at, holidayEnabled);

    private IReadOnlyList<ProviderStatus> ProviderStates() => statusMonitor?.Snapshot() ??
        Enum.GetValues<ProviderKind>().Select(provider => ProviderStatus.Unknown(provider)).ToArray();

    private void QueueDisplayRefresh()
    {
        if (stopping || Interlocked.Exchange(ref uiRefreshQueued, 1) == 1) return;
        BeginInvokeOnMainThread(() =>
        {
            Volatile.Write(ref uiRefreshQueued, 0);
            if (!stopping) RefreshDisplay(TickReason.ProviderChanged);
        });
    }

    private StatusTicker Ticker => ticker ??= new(ProviderNames.Provider, warn: WarnDuplicateProvider);

    // The running app never throws on a duplicated provider: the ticker keeps the first value and
    // reports each new duplicate set once here.
    private void WarnDuplicateProvider(string message)
    {
        duplicateWarnings++;
        DisplayLog.Log(CoreFoundation.OSLogLevel.Default, message);
    }

    // Optional xAI diagnostic from the shared parser (slugs of summary components it does not judge). It runs on the
    // polling worker; it only logs and never changes an assessment.
    private static void LogXaiDiagnostic(string message) => DisplayLog.Log(CoreFoundation.OSLogLevel.Default, message);

    private TickResult? RefreshDisplay(TickReason reason)
    {
        if (stopping) return null;
        TickResult result = Ticker.Tick(Schedule(DateTimeOffset.UtcNow), ProviderStates(), reason);
        ApplyTick(result);
        return result;
    }

    // Same order as before 7a: transition notification, provider alerts, icon and tooltip, popover.
    private void ApplyTick(TickResult result)
    {
        shownAppearance = result.Appearance;
        if (result.Transition is { } transition)
            Notify(transition.Title, transition.Body, MacNotificationLook.ForSchedule(result.Schedule.State));
        foreach (ProviderAlert alert in result.ProviderAlerts)
            Notify(alert.Title, alert.Body, MacNotificationLook.ForProviderAlert(alert));
        // Existing schedule/service alerts are requested first; a quota recovery alert never precedes them.
        quotaNotifications?.ShowPending();
        // After every other alert of this pass, like the quota alerts: it waits behind them.
        claudeAuthWarning?.TryShow();
        if (statusItem?.Button is { } button)
        {
            if (result.AppearanceChanged || button.Image is null)
            {
                NSImage image = MacStatusIcon.Create(result.Appearance);
                NSImage? previous = statusImage;
                button.Image = image;
                button.Title = "";
                statusImage = image;
                statusAppearance = result.Appearance;
                previous?.Dispose();
            }
            // Minute precision: a per-second change would close the tooltip while it is being read.
            string tooltip = TrayPresentation.Tooltip(result.Schedule, result.Providers, ProviderNames.Provider, minutePrecision: true);
            if (button.ToolTip != tooltip) button.ToolTip = tooltip;
        }
        // The popover is redrawn only while it is open; ShowPanel fills it before showing.
        if (panel?.IsShown == true) UpdatePanel(result.Schedule, result.Providers);
    }

    private void Notify(string title, string body, MacNotificationKind kind)
    {
        smokeNotifications?.Add((title, body));
        smokeNotificationLooks?.Add((kind, shownAppearance));
        notifications?.Show(title, body, kind, shownAppearance);
        quotaNotifications?.DeferAfterExisting();
    }

    private void UpdatePanel(ScheduleSnapshot snapshot, IReadOnlyList<ProviderStatus> providers) =>
        panel?.Update(snapshot, providers, QuotaStates(), statusMonitor?.IsRefreshing ?? false,
            statusMonitor?.NextRefreshUtc, statusMonitor?.StorageError ?? "", quotaNotifications?.RecentEarlyResets(),
            MacApiCredits.Section(apiCredits, DateTimeOffset.UtcNow));

    private IReadOnlyList<QuotaState> QuotaStates() => quotaMonitor?.Snapshot() ??
        QuotaProviders.Boxes.Select(provider => new QuotaState(provider,
            Mode: provider == QuotaProvider.Gemini ? QuotaSourceMode.Unavailable : QuotaSourceMode.Active)).ToArray();

    private void ShowPanel()
    {
        if (stopping || panel is null || statusItem?.Button is not { } button) return;
        if (!smoke) RefreshAutoStart();
        RefreshDisplay(TickReason.Timer);
        UpdatePanel(Schedule(DateTimeOffset.UtcNow), ProviderStates());
        panel.Show(smokeAnchor ?? button);
    }

    // Smoke only: a small invisible, non-activating window at the top right of a free display, so the popover can open
    // there when the status item's own display has another app full screen. Nothing of another app is touched.
    private NSView MakeSmokeAnchor(NSScreen screen)
    {
        CGRect area = screen.VisibleFrame;
        smokeAnchorWindow = new NSPanel(new CGRect(area.X + area.Width - 80, area.Y + area.Height - 24, 22, 22),
            NSWindowStyle.Borderless | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
        {
            IsOpaque = false,
            BackgroundColor = NSColor.Clear,
            HasShadow = false,
            IgnoresMouseEvents = true,
            HidesOnDeactivate = false
        };
        smokeAnchorWindow.ReleaseWhenClosed(false);
        var view = new NSView(new CGRect(0, 0, 22, 22));
        smokeAnchorWindow.ContentView = view;
        smokeAnchorWindow.OrderFront(null);
        return view;
    }

    private void ShowStatistics()
    {
        if (stopping) return;
        statisticsWindow ??= new(store, smoke);
        // Smoke: on the display the run chose (the system would center it on its own idea of the main display).
        if (smoke && smokeScreen is not null) statisticsWindow.PlaceOn(smokeScreen);
        statisticsWindow.Show();
    }

    // Manual Refresh (button and menu) is the only trigger that also reads the Gemini usage page and asks the Antigravity
    // CLI; wake-up and network recovery go through RefreshAll(true) and never do.
    private void RefreshAll()
    {
        RefreshAll(false);
        if (stopping || smoke || quotaMonitor is null) return;
        RequestManualSourceRefresh(quotaMonitor);
    }

    internal static void RequestManualSourceRefresh(AccountQuotaMonitor monitor)
    {
        monitor.RequestSourceRefresh(QuotaProvider.Gemini);
        monitor.RequestSourceRefresh(QuotaProvider.Antigravity);
    }

    private void RefreshAll(bool queueWhileRefreshing)
    {
        if (stopping || smoke) return;
        statusMonitor?.RequestRefresh(queueWhileRefreshing);
        quotaMonitor?.RequestRefresh(queueWhileRefreshing);
    }

    // Raised off the main thread; the shared scheduler waits for DHCP/DNS and limits flapping adapters.
    private void OnNetworkChanged(object? sender, NetworkAvailabilityEventArgs args)
    {
        if (args.IsAvailable && !stopping) networkRefresh?.OnNetworkAvailable();
    }

    private async Task ChangeHolidayAsync(bool enabled)
    {
        if (stopping || !holidayReady || savingHoliday || enabled == holidayEnabled) return;
        savingHoliday = true;
        RefreshHolidayControls();
        // User-accepted writes finish before shutdown; only network/CLI work is canceled.
        Task save = store.SetHolidayAdjustmentAsync(enabled);
        pendingWrites.Add(save);
        try
        {
            await save;
            if (stopping) return;
            holidayEnabled = enabled;
            // A policy change isn't a clock transition, but provider changes arriving now still notify.
            TickResult? policy = RefreshDisplay(TickReason.PolicyChanged);
            panel?.SetFeedback(FeedbackText.HolidaySaved(enabled));
            // Do not immediately replace an important concurrent service alert (the Windows rule):
            // only when this same refresh raised no provider alert.
            if (policy is { ProviderAlerts.Count: 0 })
            {
                var (title, body) = FeedbackText.HolidayNotification(enabled, Schedule(DateTimeOffset.UtcNow));
                notifications?.Show(title, body, MacNotificationKind.Holiday, shownAppearance);
                quotaNotifications?.DeferAfterExisting();
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { if (!stopping) panel?.SetFeedback(FeedbackText.HolidaySaveFailed(error.Message), error: true); }
        finally
        {
            pendingWrites.Remove(save);
            savingHoliday = false;
            if (!stopping) RefreshHolidayControls();
        }
    }

    private void RefreshHolidayControls() =>
        panel?.SetHoliday(holidayEnabled, holidayReady && !savingHoliday && !stopping);

    private void ChangeAutoStart(bool enabled)
    {
        if (stopping || smoke) return;
        try { panel?.SetFeedback(MacAutoStart.Set(enabled)); }
        catch (Exception error) { panel?.SetFeedback("자동 실행 변경 실패: " + error.Message, error: true); }
        RefreshAutoStart();
    }

    private void RefreshAutoStart()
    {
        try
        {
            var status = MacAutoStart.Read();
            panel?.SetAutoStart(status.Enabled, status.Detail);
        }
        catch (Exception error) { panel?.SetFeedback("자동 실행 확인 실패: " + error.Message, error: true); }
    }

    private void OpenStatusPage(ProviderKind provider)
    {
        statusPageRequests++;
        if (stopping || smoke) return;
        using var url = new NSUrl(ProviderStatusPages.For(provider).AbsoluteUri);
        if (!NSWorkspace.SharedWorkspace.OpenUrl(url))
            panel?.SetFeedback("공식 상태 페이지를 열지 못했습니다. 기본 브라우저를 확인하세요.", error: true);
    }

    private void OpenAiStudioPage()
    {
        aiStudioPageRequests++;
        if (stopping || smoke) return;
        using var url = new NSUrl(ProviderStatusPages.AiStudio.AbsoluteUri);
        if (!NSWorkspace.SharedWorkspace.OpenUrl(url))
            panel?.SetFeedback("공식 상태 페이지를 열지 못했습니다. 기본 브라우저를 확인하세요.", error: true);
    }

    // A picked record keeps the moment it was picked even while start-up is still running, and shutdown waits for it
    // like any other accepted write.
    private Task BeginRecord(ProviderKind provider, UsageEventType type, bool withNote, Task ready, DateTimeOffset pickedAt)
    {
        Task record = RecordAsync(provider, type, withNote, ready, pickedAt);
        if (!record.IsCompleted)
        {
            pendingWrites.Add(record);
            _ = ForgetWhenDone(record);
        }
        return record;
    }

    private async Task ForgetWhenDone(Task record)
    {
        try { await record; }
        catch { }
        finally { pendingWrites.Remove(record); }
    }

    private async Task RecordAsync(ProviderKind provider, UsageEventType type, bool withNote, Task ready, DateTimeOffset pickedAt)
    {
        try { await ready; }
        catch (Exception error)
        {
            if (!stopping) panel?.SetFeedback(FeedbackText.RecordStartupFailed(error.Message), error: true);
            return;
        }
        // A note prompt is not opened once quit has started; a record without a note is still saved.
        if (withNote && stopping) return;
        if (!holidayLoaded)
        {
            // Quit cancelled start-up before the holiday setting was read: read it here so the record is saved under
            // the policy that was in effect.
            try
            {
                await store.InitializeAsync(CancellationToken.None);
                holidayEnabled = await store.GetHolidayAdjustmentAsync(CancellationToken.None);
                holidayLoaded = true;
            }
            catch (Exception error)
            {
                if (!stopping) panel?.SetFeedback(FeedbackText.RecordStartupFailed(error.Message), error: true);
                return;
            }
        }
        // Capture when the item was picked, before the note prompt (the Windows order).
        ScheduleSnapshot schedule = Schedule(pickedAt);
        UsageMeasurement measurement = UsageMeasurementFactory.Capture(provider, type, schedule,
            ProviderStates().Single(item => item.Provider == provider), AppVersion);
        string? truncated = null;
        bool reopen = false;
        if (withNote)
        {
            // A transient popover closes behind a modal alert: close it first, reopen after the save.
            reopen = panel?.IsShown == true;
            panel?.Close();
            var answer = AskNote(provider, type);
            // Quit may start while the modal alert is open; shutdown has then collected pendingWrites.
            if (stopping) return;
            if (answer is null)
            {
                if (reopen) ShowPanel();
                return;
            }
            measurement = UsageMeasurementFactory.WithNote(measurement, answer.Value.Type, answer.Value.Note);
            // NSTextField has no length limit, unlike the Windows note box; say when a note was cut.
            if (measurement.UserNote.Length < answer.Value.Note.Trim().Length)
                truncated = FeedbackText.NoteTruncated(measurement.UserNote.Length);
        }
        try
        {
            await SaveMeasurementAsync(measurement);
            if (!stopping) panel?.SetFeedback(truncated ?? FeedbackText.RecordSaved(provider, measurement.EventType, schedule));
        }
        catch (Exception error)
        {
            if (!stopping) panel?.SetFeedback(FeedbackText.RecordFailed(error.Message), error: true);
        }
        if (reopen && !stopping) ShowPanel();
    }

    private async Task SaveMeasurementAsync(UsageMeasurement measurement)
    {
        Task save = store.AddUsageAsync(measurement);
        pendingWrites.Add(save);
        try { await save; }
        finally { pendingWrites.Remove(save); }
    }

    private static (UsageEventType Type, string Note)? AskNote(ProviderKind provider, UsageEventType type)
    {
        using var alert = new NSAlert
        {
            MessageText = ProviderNames.Provider(provider) + " 사용 경험 기록",
            InformativeText = "메모는 선택 사항입니다. Prompt·답변·계정 정보는 기록하지 마세요."
        };
        using var accessory = new NSView(new CGRect(0, 0, 330, 87));
        using var choice = new NSPopUpButton(new CGRect(0, 54, 164, 27), false);
        choice.AddItems(Enum.GetNames<UsageEventType>());
        choice.SelectItem((int)type);
        using var note = new NSTextField(new CGRect(0, 8, 330, 34)) { PlaceholderString = $"선택적 메모 (최대 {UsageMeasurementFactory.MaximumNoteLength:N0}자)" };
        accessory.AddSubview(choice);
        accessory.AddSubview(note);
        alert.AccessoryView = accessory;
        alert.AddButton("저장");
        alert.AddButton("취소");
        NSApplication.SharedApplication.Activate();
        if (alert.RunModal() != 1000) return null;
        return ((UsageEventType)(int)choice.IndexOfSelectedItem, note.StringValue.Trim());
    }

    public override NSApplicationTerminateReply ApplicationShouldTerminate(NSApplication sender)
    {
        if (stopped) return NSApplicationTerminateReply.Now;
        if (!stopping)
        {
            stopping = true;
            // Unsubscribe before awaiting the monitors: the callback must not outlive shutdown, and
            // shutdown must never wait inside it.
            quotaNotifications?.Detach();
            timer?.Invalidate();
            lifetime.Cancel();
            _ = StopAsync();
        }
        return NSApplicationTerminateReply.Later;
    }

    private async Task StopAsync()
    {
        try
        {
            // From here on no Gemini logout starts; one already running is waited for below, before the monitor stops.
            Task geminiStop = geminiWeb?.StopAsync(TimeSpan.FromSeconds(5)) ?? Task.CompletedTask;
            // A startup or note save cannot outlive HTTP/CLI teardown.
            try { await initialization; } catch { }
            Task statisticsStop = statisticsWindow?.StopAsync() ?? Task.CompletedTask;
            if (statusMonitor is not null) await statusMonitor.StopAsync();
            // The cancelled AI Studio read releases its web view on the main thread.
            if (aiStudioReader is not null) await aiStudioReader.WaitIdleAsync(TimeSpan.FromSeconds(5));
            await geminiStop;
            // Closes the sign-in/setup windows and stops the credit monitors before the store goes away.
            foreach (IMacApiCreditSource credits in apiCredits) await credits.StopAsync();
            if (quotaMonitor is not null) await quotaMonitor.StopAsync();
            await statisticsStop;
            try { await Task.WhenAll(pendingWrites.ToArray()); } catch { }
        }
        finally
        {
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            networkRefresh?.Dispose();
            if (wakeObserver is not null)
            {
                NSWorkspace.SharedWorkspace.NotificationCenter.RemoveObserver(wakeObserver);
                wakeObserver.Dispose();
                wakeObserver = null;
            }
            if (statusMonitor is not null) statusMonitor.Changed -= QueueDisplayRefresh;
            if (quotaMonitor is not null) quotaMonitor.Changed -= QueueDisplayRefresh;
            quotaNotifications?.Detach();
            statusMonitor?.Dispose();
            quotaMonitor?.Dispose();
            http?.Dispose();
            notifications?.Stop();
            notifications?.Dispose();
            statisticsWindow?.Dispose();
            panel?.Dispose();
            if (statusItem is not null) NSStatusBar.SystemStatusBar.RemoveStatusItem(statusItem);
            statusItem?.Dispose();
            statusImage?.Dispose();
            contextMenu?.Dispose();
            timer?.Dispose();
            lifetime.Dispose();
            stopped = true;
            if (smoke)
            {
                // NSApplication's native termination may exit without returning to C# Main.
                // Preserve the smoke result after all async work/resources have stopped.
                string directory = Path.GetDirectoryName(store.DatabasePath)!;
                if (Path.GetFileName(directory).StartsWith("aiburgerclock-mac-smoke-", StringComparison.Ordinal) &&
                    string.Equals(Path.GetFullPath(Path.GetDirectoryName(directory)!).TrimEnd(Path.DirectorySeparatorChar),
                        Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal))
                {
                    try { Directory.Delete(directory, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                Environment.Exit(ExitCode);
            }
            NSApplication.SharedApplication.ReplyToApplicationShouldTerminate(true);
        }
    }
}
