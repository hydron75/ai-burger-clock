using Timer = System.Windows.Forms.Timer;
using Microsoft.Win32;

namespace AiBurgerClock;

// Explicit developer-only check; no Windows clock changes. Registry checking is separately opt-in.
internal static class SmokeTest
{
    // The second line can be either "전환까지 HH:mm" or the shorter "HH:mm 후".
    internal static string? TrayCountdown(string tooltip) =>
        tooltip.Split('\n').ElementAtOrDefault(1)?.Split(' ').FirstOrDefault(part => part.Contains(':'));

    public static int Run(bool verifyAutoStart, string? reportDirectory)
    {
        var now = new DateTimeOffset(2026, 9, 19, 9, 59, 58, TimeSpan.FromHours(9));
        string testDirectory = Directory.CreateTempSubdirectory("AiBurgerClock-ui-tests-").FullName;
        var testStore = new UsageStore(Path.Combine(testDirectory, "ui-test.db"));
        var activity = new SmokeQueryActivity();
        var statusHandler = new TestStatusHttpHandler();
        using var statusHttp = new HttpClient(new SmokeStatusHttpHandler(activity, statusHandler));
        var openedPages = new List<Uri>();
        var quotaClient = new TestAccountQuotaClient(() => now, activity);
        var balloonRequests = new List<(string Title, string Body, ToolTipIcon Icon, int Timeout)>();
        var quotaRequests = new List<QuotaNotificationAlert>();
        var toastRequests = new List<WindowsNotificationRequest>();
        var geminiSession = new WindowsGeminiWebChecks.FakeSession();
        TrayApplicationContext? activeContext = null;
        long notificationClock = 0;
        using var context = new TrayApplicationContext(true, () => now, usageStore: testStore, statusHttpClient: statusHttp,
            openStatusPage: openedPages.Add, accountQuotaClient: quotaClient,
            quotaNotificationSink: quotaRequests.Add, notificationMilliseconds: () => notificationClock,
            balloonNotificationSink: (_, _) => throw new InvalidOperationException("Unexpected native balloon fallback"),
            notificationSink: request =>
            {
                toastRequests.Add(request);
                balloonRequests.Add((request.Title, request.Body, request.Icon, request.BalloonTimeout));
                activeContext?.CompleteNotification(request);
            }, geminiSession: geminiSession, verifyAutoStart: verifyAutoStart);
        activeContext = context;
        using var diagnostics = new SmokeDiagnostics(context, activity);
        using var timer = new Timer { Interval = 1500 };
        var notifications = new List<AgentState>();
        var transitionApplyOrder = new List<bool>();
        int balloonEvents = 0;
        int step = 0;
        bool completed = false;
        int callbackSequence = 0;
        int callbacksInFlight = 0;
        var stepGuard = new SmokeStepGuard();
        context.TransitionNotificationRequested += notifications.Add;
        context.TransitionNotificationRequested += state => transitionApplyOrder.Add(
            context.StatusWindow.Controls.OfType<Label>().Any(label => label.Text == "●  " + TrayPresentation.StateName(state)) &&
            context.CurrentAppearance?.Schedule != state &&
            context.TrayIcon.BalloonTipTitle == (state == AgentState.FullThrottle ? "FULL THROTTLE 시작" : "BURGER TIME 시작") &&
            context.TrayIcon.BalloonTipIcon == (state == AgentState.FullThrottle ? ToolTipIcon.Info : ToolTipIcon.Warning));
        context.TrayIcon.BalloonTipShown += (_, _) => balloonEvents++;

        void Check(bool condition, string label)
        {
            if (!condition)
                throw new InvalidOperationException(label);
            Console.WriteLine("PASS: " + label);
        }

        timer.Tick += async (_, _) =>
        {
            if (!stepGuard.TryEnter())
            {
                diagnostics.Record("smoke.timer-skipped-in-flight", new { callbacksInFlight, step });
                return;
            }
            int callbackId = ++callbackSequence;
            callbacksInFlight++;
            diagnostics.Record("smoke.timer-enter", new { callbackId, callbacksInFlight, step });
            try
            {
                switch (step++)
                {
                    case 0:
                        await context.Initialization;
                        if (!verifyAutoStart)
                            Check(!context.AutoStartMenuItem.Enabled && !context.StatusWindow.AutoStartCheckBox.Enabled,
                                "Default smoke cannot change Windows startup from either surface");
                        Check(!context.MobileExportMenuItem.Enabled, "Main smoke cannot edit real mobile credentials");
                        Check(!context.ListensForSystemRecovery, "Only injected resume and network events reach smoke");
                        Check(context.WarningLog.LogPath == Path.Combine(testDirectory, "logs", "status-ticker.log"),
                            "Synthetic status warnings stay in the temporary directory");
                        await SmokeAsyncChecks.RunAsync(Check);
                        await WindowsApiCreditChecks.CheckUiAsync(context.StatusWindow, testStore, Check);
                        Check(!context.StatusWindow.Visible && context.TrayIcon.Visible, "Autostart opens only the native tray icon");
                        Check(context.TrayIcon.Text.Contains("BURGER TIME"), "Initial BURGER TIME tooltip");
                        Check(notifications.Count == 0, "No startup notification");
                        var oldIcon = context.TrayIcon.Icon;
                        now = now.AddSeconds(2);
                        context.ShowWindow(); // Must not consume the transition before the timer can notify.
                        Check(context.StatusWindow.Visible, "Status window opens");
                        Check(context.TrayIcon.Icon != oldIcon && context.TrayIcon.Text.Contains("FULL THROTTLE"), "Icon and tooltip change at Saturday 10:00");
                        Check(TrayCountdown(context.TrayIcon.Text) == "60:00", "Weekend tray countdown shows 60 hours without seconds");
                        Check(notifications.SequenceEqual(new[] { AgentState.FullThrottle }), "Open-at-transition requests exactly one FULL notification");
                        Check(transitionApplyOrder[0], "FULL event follows schedule UI and native notification, before icon update");
                        Check(context.TrayIcon.BalloonTipTitle == "FULL THROTTLE 시작", "Native FULL notification title");
                        Check(balloonRequests.Count == 1 && balloonRequests[0] is { Title: "FULL THROTTLE 시작", Icon: ToolTipIcon.Info, Timeout: 6000 },
                            "FULL notification reaches the fake balloon transport with unchanged duration and styling");
                        await SmokeUiProbe.SettleAsync(context.StatusWindow);
                        RenderAndCheckLayout(context.StatusWindow, "full-throttle.png", reportDirectory);
                        await StatusToolTipUiChecks.RunAsync(context.StatusWindow, reportDirectory, Check);
                        now = now.AddSeconds(1);
                        context.RefreshStatus(true);
                        string minuteTooltip = context.TrayIcon.Text;
                        Check(TrayCountdown(minuteTooltip) == "59:59", "Tray countdown changes at the remaining-minute boundary");
                        now = now.AddSeconds(1);
                        context.RefreshStatus(true);
                        Check(context.TrayIcon.Text == minuteTooltip && context.StatusWindow.Controls.OfType<Label>()
                            .Any(label => label.Text.EndsWith("59:59:58", StringComparison.Ordinal)),
                            "Tray tooltip stays stable within a minute while the status countdown advances in seconds");
                        Check(notifications.Count == 1, "Refresh does not duplicate notification");
                        context.StatusWindow.Close();
                        Check(!context.StatusWindow.Visible && !context.StatusWindow.IsDisposed && context.TrayIcon.Visible, "Close hides the window and preserves the tray");
                        timer.Interval = 8000;
                        break;
                    case 1:
                        now = new DateTimeOffset(2026, 9, 21, 22, 0, 0, TimeSpan.FromHours(9));
                        context.RefreshStatus(true); // Equivalent to a timer tick after sleep/resume.
                        Check(notifications.SequenceEqual(new[] { AgentState.FullThrottle, AgentState.BurgerTime }), "Resume across boundary requests one BURGER notification");
                        Check(transitionApplyOrder[1], "BURGER event follows schedule UI and native notification, before icon update");
                        Check(context.TrayIcon.Text.Contains("BURGER TIME") && TrayCountdown(context.TrayIcon.Text) == "12:00", "Monday 22:00 switches to BURGER with 12-hour countdown");
                        Check(context.TrayIcon.BalloonTipTitle == "BURGER TIME 시작", "Native BURGER notification title");
                        Check(balloonRequests.Count == 2 && balloonRequests[1] is { Title: "BURGER TIME 시작", Icon: ToolTipIcon.Warning, Timeout: 6000 },
                            "BURGER notification reaches the fake balloon transport with unchanged duration and styling");
                        context.ShowWindow();
                        Check(context.StatusWindow.Visible && notifications.Count == 2, "Hidden window reopens without duplicate notification");
                        RenderAndCheckLayout(context.StatusWindow, "burger-time.png", reportDirectory);
                        break;
                    default:
                        timer.Stop();
                        now = new DateTimeOffset(2026, 9, 19, 12, 0, 0, TimeSpan.FromHours(9));
                        context.RefreshStatus(false);
                        await QuotaViewportUiChecks.RunAsync(reportDirectory);
                        diagnostics.Phase = "ui.regression";
                        await UIRegressionChecks.RunAsync(context, testStore, statusHandler, reportDirectory, openedPages, now, value => now = value, diagnostics, () => notificationClock += 30000);
                        diagnostics.Phase = "provider.balloon-queue";
                        await ProviderBalloonChecks.RunAsync();
                        await WindowsNotificationChecks.RunUiAsync();
                        diagnostics.Phase = "holiday";
                        await HolidayUiChecks.RunAsync(context, testStore, statusHandler, value => now = value, reportDirectory);
                        diagnostics.Phase = "quota";
                        await AccountQuotaUiChecks.RunAsync(context, quotaClient, () => now, value => now = value, reportDirectory, diagnostics);
                        GrokQuotaUiChecks.Run(Check, reportDirectory);
                        diagnostics.Phase = "quota.claude-auth";
                        await WindowsClaudeAuthUiChecks.RunAsync(Check);
                        diagnostics.Phase = "quota.recovery-notifications";
                        await QuotaRecoveryUiChecks.RunAsync();
                        diagnostics.Phase = "quota.early-reset-notifications";
                        await QuotaEarlyResetUiChecks.RunAsync();
                        diagnostics.Phase = "quota.mobile-export";
                        await WindowsQuotaExportUiChecks.RunAsync(reportDirectory);
                        diagnostics.Phase = "quota.gemini-web";
                        await WindowsGeminiWebUiChecks.RunAsync(context, geminiSession, () => now, reportDirectory, Check);
                        diagnostics.Phase = "quota.history";
                        Check(context.TrayIcon.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>()
                            .Count(item => item is { Enabled: true, Text: QuotaHistory.ExportMenuLabel }) == 1,
                            "Tray offers exactly one quota history export item");
                        string historyPath = Path.Combine(testDirectory, "synthetic-history.csv");
                        await context.SaveQuotaHistoryAsync(historyPath);
                        byte[] historyBytes = await File.ReadAllBytesAsync(historyPath);
                        Check(historyBytes.AsSpan().StartsWith(QuotaHistory.CsvEncoding.GetPreamble()),
                            "Windows quota history export writes a UTF-8 CSV with BOM");
                        string historyCsv = await File.ReadAllTextAsync(historyPath);
                        Check(historyCsv.StartsWith(QuotaHistory.CsvHeader + "\r\n", StringComparison.Ordinal) &&
                            historyCsv.Contains("\r\nCodex,", StringComparison.Ordinal) &&
                            !historyCsv.Contains("\r\nXai,", StringComparison.Ordinal),
                            "Windows records synthetic Codex readings and excludes xAI from the exported cycles");
                        if (verifyAutoStart)
                            VerifyAutoStart(context, reportDirectory);
                        Check(balloonRequests.Count > 2 && balloonRequests.Any(request => request.Timeout == 4000) &&
                            balloonRequests.All(request => request.Timeout is 4000 or 6000),
                            "Schedule, service and holiday notifications are captured without changing production balloon timeouts");
                        Check(quotaRequests.Count == 0 && balloonEvents == 0,
                            "Main smoke host keeps quota preferences OFF and emits zero native Windows notification events");
                        Check(toastRequests.All(request => request.Group == "status" && request.Header == "시간표·상태") &&
                            toastRequests.Any(request => request.Tag == "sched-full") && toastRequests.Any(request => request.Tag == "sched-burger"),
                            "Main smoke submits schedule, service and holiday requests through the fake status toast sink");
                        Check(WindowsQuotaToastSender.NativeSubmissionAttempts == 0,
                            "Smoke completes with zero native toast submission attempts and no registration commands");
                        completed = true;
                        timer.Stop();
                        context.ExitApplication();
                        break;
                }
            }
            catch (Exception error)
            {
                completed = false;
                diagnostics.Record("smoke.failure", new { error = error.ToString() });
                Console.Error.WriteLine("FAIL: " + error);
                timer.Stop();
                context.ExitApplication();
            }
            finally
            {
                callbacksInFlight--;
                stepGuard.Exit();
                diagnostics.Record("smoke.timer-exit", new { callbackId, callbacksInFlight, step });
            }
        };

        timer.Start();
        Application.Run(context);
        diagnostics.Dispose();
        context.Dispose();
        if (!context.StatusWindow.IsDisposed)
            return 1;
        Console.WriteLine("PASS: Clean message-loop exit and resource disposal");
        try { Directory.Delete(testDirectory, recursive: true); }
        catch (IOException) { Console.WriteLine("Temporary UI test data retained: " + testDirectory); }
        if (!completed)
        {
            Console.Error.WriteLine("FAIL: SmokeIncomplete");
            return 1;
        }
        Console.WriteLine("SMOKE_COMPLETE");
        return 0;
    }

    internal static void RenderAndCheckLayout(StatusWindow window, string name, string? reportDirectory)
    {
        window.PerformLayout();
        if (window.QuotaView.Visible)
        {
            var caption = window.Controls.OfType<Label>().Single(label => label.Text == QuotaPanelModel.Caption);
            int gap = caption.Top - window.QuotaView.Bottom;
            if (gap < 0 || gap > (int)Math.Round(6 * window.DeviceDpi / 96d))
                throw new InvalidOperationException($"Quota viewport/caption gap exceeds 6 DIP: {gap}px at {window.DeviceDpi} DPI");
            Console.WriteLine("PASS: Quota viewport ends within 6 DIP of its caption");
        }
        foreach (Control control in window.Controls)
        {
            if (!SmokeUiProbe.LayoutArea(window).Contains(control.Bounds))
            {
                SmokeUiProbe.Failure("layout-control-clipped", window, control, null, null,
                    new InvalidOperationException("Control bounds exceed the viewport or scrollable content."));
                throw new InvalidOperationException($"Control clipped: {control.Text} at {control.Bounds}");
            }
            if (control is Label label && !label.AutoSize)
            {
                Size required = TextRenderer.MeasureText(label.Text, label.Font);
                if (required.Width > label.Width || required.Height > label.Height)
                {
                    SmokeUiProbe.Failure("layout-label-clipped", window, label, null, null,
                        new InvalidOperationException("Label text exceeds its bounds."));
                    throw new InvalidOperationException($"Label text clipped: {label.Text}, required {required}, available {label.Size}");
                }
            }
        }
        // The new two-line timestamp must be fully readable, including UNKNOWN/STALE.
        foreach (Label label in window.Controls.OfType<Panel>().SelectMany(panel => panel.Controls.OfType<Label>())
            .Where(label => label.Text.StartsWith("Official: ", StringComparison.Ordinal)))
        {
            Size required = TextRenderer.MeasureText(label.Text, label.Font);
            if (required.Width > label.Width || required.Height > label.Height)
            {
                SmokeUiProbe.Failure("layout-provider-label-clipped", window, label, null, null,
                    new InvalidOperationException("Provider label exceeds its bounds."));
                throw new InvalidOperationException($"Provider status/check time clipped: {label.Text}, required {required}, available {label.Size}");
            }
        }
        if (reportDirectory is null)
            return;
        Directory.CreateDirectory(reportDirectory);
        using var bitmap = new Bitmap(window.Width, window.Height);
        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(reportDirectory, name), System.Drawing.Imaging.ImageFormat.Png);
        SaveQuotaComparisonLayout(window, Path.Combine(reportDirectory, name + ".layout.json"));
        Console.WriteLine("PASS: Form layout and render " + name);
    }

    // Synthetic smoke evidence only. These exact rectangles delimit the pixels permitted to change
    // in a quota-overlay comparison; all other form pixels and all row text must remain identical.
    internal static void SaveQuotaComparisonLayout(StatusWindow window, string path)
    {
        var view = window.QuotaView;
        Rectangle Bounds(Control control) => new(control.PointToScreen(Point.Empty) - new Size(window.Location), control.Size);
        var viewport = Bounds(view);
        var bars = view.Visible ? view.Controls.OfType<Panel>().SelectMany(box => box.Controls.OfType<QuotaBalanceBar>())
            .Select(bar => Rectangle.Intersect(Bounds(bar), viewport)).Where(bounds => bounds.Width > 0 && bounds.Height > 0).ToArray() : [];
        var caption = view.Visible ? window.Controls.OfType<Label>().Where(label => label.Text == QuotaPanelModel.Caption)
            .Select(Bounds).ToArray() : [];
        var boxes = view.Visible ? view.Controls.OfType<Panel>().Select(box => new
        {
            box.Name, Bounds = Bounds(box),
            Rows = box.Controls.OfType<Label>().Select(label => new { label.Text, Bounds = Bounds(label) }).ToArray(),
            BarCount = box.Controls.OfType<QuotaBalanceBar>().Count()
        }).ToArray() : null;
        var layout = new { window.Width, window.Height, ClientWidth = window.ClientSize.Width,
            ClientHeight = window.ClientSize.Height, QuotaVisible = view.Visible, Boxes = boxes,
            AllowedBarRectangles = bars, AllowedCaptionRectangles = caption };
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(layout));
    }

    private static void VerifyAutoStart(TrayApplicationContext context, string? reportDirectory)
    {
        using var key = Registry.CurrentUser.CreateSubKey(AutoStartManager.RunKeyPath, true);
        using var approval = Registry.CurrentUser.CreateSubKey(AutoStartManager.ApprovalKeyPath, true);
        string valueName = AutoStartManager.ValueName;
        var previousRun = RegistryValueSnapshot.Read(key);
        var previousApproval = RegistryValueSnapshot.Read(approval);
        var menuItem = context.AutoStartMenuItem;
        var checkBox = context.StatusWindow.AutoStartCheckBox;
        string expected = AutoStartManager.CommandFor(Application.ExecutablePath);
        byte[] disabled = new byte[12];
        disabled[0] = 3;
        BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(disabled, 4);
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Console.WriteLine("PASS: " + message);
        }
        try
        {
            key.SetValue(valueName, expected, RegistryValueKind.String);
            approval.SetValue(valueName, disabled, RegistryValueKind.Binary);
            context.RefreshAutoStartChecks();
            Check(!checkBox.Checked && !menuItem.Checked && checkBox.Text.Contains("차단됨") &&
                AutoStartManager.GetStatus().State == AutoStartState.DisabledByWindows,
                "Windows-disabled registration is unchecked with an explanation on both UI surfaces");
            var blockedRun = RegistryValueSnapshot.Read(key);
            var blockedApproval = RegistryValueSnapshot.Read(approval);
            context.ShowWindow();
            var opening = typeof(ToolStripDropDown).GetMethod("OnOpening",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            opening.Invoke(context.TrayIcon.ContextMenuStrip, [new System.ComponentModel.CancelEventArgs()]);
            Check(blockedRun.Matches(RegistryValueSnapshot.Read(key)) && blockedApproval.Matches(RegistryValueSnapshot.Read(approval)),
                "Window/menu opening never rewrites registration or silently re-enables Windows startup");
            RenderAndCheckLayout(context.StatusWindow, "autostart-disabled.png", reportDirectory);
            checkBox.Checked = true;
            Check(key.GetValue(valueName) as string == expected && approval.GetValue(valueName) is null &&
                checkBox.Checked && menuItem.Checked && AutoStartManager.IsEnabled(),
                "Explicit checkbox enable repairs the current EXE and clears only its Windows disable override");

            string oldExecutable = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath)!, "previous-version", "AI Burger Clock.exe");
            key.SetValue(valueName, AutoStartManager.CommandFor(oldExecutable), RegistryValueKind.String);
            approval.SetValue(valueName, disabled, RegistryValueKind.Binary);
            context.RefreshAutoStartChecks();
            Check(!checkBox.Checked && !menuItem.Checked && checkBox.Text.Contains("다른 경로") &&
                checkBox.AccessibleDescription!.Contains(oldExecutable), "Old executable registration is identified with both paths");
            RenderAndCheckLayout(context.StatusWindow, "autostart-other-path.png", reportDirectory);
            menuItem.PerformClick();
            Check(key.GetValue(valueName) as string == expected && approval.GetValue(valueName) is null &&
                checkBox.Checked && menuItem.Checked && AutoStartManager.IsEnabled(),
                "Explicit tray enable replaces the old path and synchronizes the checkbox");

            approval.SetValue(valueName, disabled, RegistryValueKind.Binary);
            opening.Invoke(context.TrayIcon.ContextMenuStrip, [new System.ComponentModel.CancelEventArgs()]);
            Check(!checkBox.Checked && !menuItem.Checked, "Tray menu opening detects an external Windows disable");
            byte[] unknown = new byte[12];
            unknown[0] = 55;
            approval.SetValue(valueName, unknown, RegistryValueKind.Binary);
            context.RefreshAutoStartChecks();
            var beforeUnknown = RegistryValueSnapshot.Read(approval);
            bool rejected = false;
            try { AutoStartManager.SetEnabled(true); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && beforeUnknown.Matches(RegistryValueSnapshot.Read(approval)) &&
                key.GetValue(valueName) as string == expected && !checkBox.Checked && checkBox.Text.Contains("확인 필요"),
                "Unknown approval format is not presented as enabled or silently overwritten");
            RenderAndCheckLayout(context.StatusWindow, "autostart-unknown.png", reportDirectory);
            approval.DeleteValue(valueName, false);
            context.RefreshAutoStartChecks();
            checkBox.Checked = false;
            Check(key.GetValue(valueName) is null && !menuItem.Checked && !AutoStartManager.IsEnabled(),
                "Checkbox disable removes this app's startup registration and synchronizes menu");
            menuItem.PerformClick();
            using var reopened = Registry.CurrentUser.OpenSubKey(AutoStartManager.RunKeyPath, false);
            Check(reopened?.GetValue(valueName) as string == expected && AutoStartManager.IsEnabled(),
                "Fresh registry handle reads back the persisted current EXE registration");
        }
        finally
        {
            try { previousRun.Restore(key); }
            finally { previousApproval.Restore(approval); }
            context.RefreshAutoStartChecks();
        }
        Check(previousRun.Matches(RegistryValueSnapshot.Read(key)) && previousApproval.Matches(RegistryValueSnapshot.Read(approval)),
            "Both original startup registry values and their exact types/bytes restored");
    }
}
