using System.Reflection;
using AppKit;
using CoreGraphics;
using Foundation;

namespace AiBurgerClock;

internal sealed partial class MacApplication
{
    // Smoke: feed fixed decisions through the same apply path the timer uses and check the order of
    // notification requests and the icon updates. Synchronous, so the real timer cannot interleave.
    private string VerifyDisplayDecisions()
    {
        if (smokeNotifications is null || statusItem?.Button is not { } button)
            throw new InvalidOperationException("Smoke display probe is unavailable.");
        ScheduleSnapshot full = AgentSchedule.GetSnapshot(new DateTimeOffset(2026, 6, 16, 5, 0, 0, TimeSpan.Zero));
        ScheduleSnapshot burger = AgentSchedule.GetSnapshot(new DateTimeOffset(2026, 6, 16, 14, 0, 0, TimeSpan.Zero));
        ProviderStatus[] Providers(OfficialStatus openAi) => Enum.GetValues<ProviderKind>().Select(provider =>
            new ProviderStatus(provider, provider == ProviderKind.OpenAI ? openAi : OfficialStatus.Operational,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, provider + " fixture")).ToArray();
        var probe = new StatusTicker(ProviderNames.Provider, strictInput: true);
        smokeNotifications.Clear();
        smokeNotificationLooks!.Clear();

        ApplyTick(probe.Tick(full, Providers(OfficialStatus.Operational), TickReason.Initial));
        NSImage? green = statusImage;
        if (smokeNotifications.Count != 0 || button.ToolTip?.Contains("FULL THROTTLE", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("The first decision must not notify and must show FULL THROTTLE.");

        ApplyTick(probe.Tick(full, Providers(OfficialStatus.Degraded), TickReason.ProviderChanged));
        var hold = TrayPresentation.ProviderNotification(ProviderKind.OpenAI, Recommendation.Hold, "OpenAI fixture", ProviderNames.Provider);
        if (smokeNotifications is not [var alert] || alert != hold || ReferenceEquals(statusImage, green) ||
            button.ToolTip?.Contains("ChatGPT HOLD", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("A provider change must request one ChatGPT alert and redraw the icon.");
        // The banner picture and the menu-bar icon come from one TrayAppearance (orange F: FULL with a service issue).
        if (smokeNotificationLooks is not [var holdLook] || holdLook.Kind != MacNotificationKind.ProviderIssue ||
            holdLook.Appearance != statusAppearance || statusAppearance != new TrayAppearance(AgentState.FullThrottle, TrayAttention.Orange))
            throw new InvalidOperationException("The HOLD notification must be an issue notice drawn from the menu-bar icon's appearance.");

        ApplyTick(probe.Tick(full, Providers(OfficialStatus.Operational), TickReason.ProviderChanged));
        if (smokeNotifications.Count != 2 ||
            smokeNotifications[1] != TrayPresentation.ProviderNotification(ProviderKind.OpenAI, Recommendation.Go, "OpenAI fixture", ProviderNames.Provider) ||
            smokeNotificationLooks.Count != 2 || smokeNotificationLooks[1].Kind != MacNotificationKind.ProviderRecovered ||
            smokeNotificationLooks[1].Appearance != statusAppearance || statusAppearance != new TrayAppearance(AgentState.FullThrottle, TrayAttention.Green))
            throw new InvalidOperationException("The normalization notice must be a recovery notice drawn from the green menu-bar icon.");

        ApplyTick(probe.Tick(burger, Providers(OfficialStatus.MajorOutage), TickReason.Timer));
        if (smokeNotifications.Count != 3 || smokeNotifications[2] != TrayPresentation.TransitionNotification(burger) ||
            button.ToolTip?.Contains("BURGER TIME", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("A schedule transition must request only the transition notification.");
        if (smokeNotificationLooks.Count != 3 || smokeNotificationLooks[2].Kind != MacNotificationKind.ScheduleBurger ||
            smokeNotificationLooks[2].Appearance != statusAppearance || statusAppearance != new TrayAppearance(AgentState.BurgerTime, TrayAttention.Red))
            throw new InvalidOperationException("The BURGER TIME notification must be a warning notice drawn from the red B menu-bar icon.");

        NSImage? burgerIcon = statusImage;
        ApplyTick(probe.Tick(burger, Providers(OfficialStatus.MajorOutage), TickReason.Timer));
        if (smokeNotifications.Count != 3 || smokeNotificationLooks.Count != 3 || !ReferenceEquals(statusImage, burgerIcon))
            throw new InvalidOperationException("An unchanged decision must not notify again or recreate the icon.");

        // The app's own ticker path: a duplicate never throws, keeps the first value and logs once.
        int warnings = duplicateWarnings;
        var lenient = new StatusTicker(ProviderNames.Provider, warn: WarnDuplicateProvider);
        ProviderStatus[] duplicated = [.. Providers(OfficialStatus.Degraded), new(ProviderKind.OpenAI,
            OfficialStatus.Operational, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "smoke duplicate")];
        TickResult kept = lenient.Tick(full, duplicated, TickReason.Timer);
        lenient.Tick(full, duplicated, TickReason.Timer);
        if (duplicateWarnings != warnings + 1 || kept.Providers[0].Status != OfficialStatus.Degraded)
            throw new InvalidOperationException("A duplicated provider must keep the first value and log once.");

        // xAI through the same apply path: a confirmed issue alerts, a normalization caused only by the 24-hour expiry of a
        // vanished incident (no official resolution) restores the baseline without an alert, and a later new issue and its
        // explicit resolution alert as for any provider. The alert text names the xAI products.
        ProviderStatus[] Xai(OfficialStatus xai, bool recoveryUnconfirmed) => Enum.GetValues<ProviderKind>().Select(provider =>
            new ProviderStatus(provider, provider == ProviderKind.Xai ? xai : OfficialStatus.Operational,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, provider + " fixture")
            { XaiRecoveryUnconfirmed = provider == ProviderKind.Xai && recoveryUnconfirmed }).ToArray();
        var xaiProbe = new StatusTicker(ProviderNames.Provider, strictInput: true);
        smokeNotifications.Clear();
        smokeNotificationLooks.Clear();
        ApplyTick(xaiProbe.Tick(full, Xai(OfficialStatus.Operational, false), TickReason.Initial));
        ApplyTick(xaiProbe.Tick(full, Xai(OfficialStatus.Degraded, false), TickReason.ProviderChanged));
        var xaiIssue = TrayPresentation.ProviderNotification(ProviderKind.Xai, Recommendation.Hold, "Xai fixture", ProviderNames.Provider);
        if (smokeNotifications is not [var firstXai] || firstXai != xaiIssue || !xaiIssue.Title.StartsWith("xAI ", StringComparison.Ordinal) ||
            button.ToolTip?.Contains("xAI HOLD", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("A confirmed xAI issue must request one xAI alert.");
        ApplyTick(xaiProbe.Tick(full, Xai(OfficialStatus.Operational, true), TickReason.ProviderChanged));
        if (smokeNotifications.Count != 1 || smokeNotificationLooks!.Count != 1)
            throw new InvalidOperationException("A 24-hour expiry normalization must not request a resolution alert.");
        ApplyTick(xaiProbe.Tick(full, Xai(OfficialStatus.Degraded, false), TickReason.ProviderChanged));
        ApplyTick(xaiProbe.Tick(full, Xai(OfficialStatus.Operational, false), TickReason.ProviderChanged));
        var xaiRecovered = TrayPresentation.ProviderNotification(ProviderKind.Xai, Recommendation.Go, "Xai fixture", ProviderNames.Provider);
        if (smokeNotifications.Count != 3 || smokeNotifications[1] != xaiIssue || smokeNotifications[2] != xaiRecovered ||
            xaiRecovered.Title != "xAI 정상화" || !xaiRecovered.Body.StartsWith("Grok·Cursor·Grok Bot: ", StringComparison.Ordinal) ||
            smokeNotificationLooks[2].Kind != MacNotificationKind.ProviderRecovered)
            throw new InvalidOperationException("A new xAI issue and its explicit resolution must each request an alert (after an expiry normalization).");

        // The official status of ProviderKind.Gemini through the same apply path: the tooltip and both notices say Google AI.
        ProviderStatus[] Google(OfficialStatus google) => Enum.GetValues<ProviderKind>().Select(provider =>
            new ProviderStatus(provider, provider == ProviderKind.Gemini ? google : OfficialStatus.Operational,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, provider == ProviderKind.Gemini ? "합성 사유" : "관련 서비스 정상")).ToArray();
        var googleProbe = new StatusTicker(ProviderNames.Provider, strictInput: true);
        smokeNotifications.Clear();
        smokeNotificationLooks.Clear();
        ApplyTick(googleProbe.Tick(full, Google(OfficialStatus.Operational), TickReason.Initial));
        ApplyTick(googleProbe.Tick(full, Google(OfficialStatus.Degraded), TickReason.ProviderChanged));
        if (button.ToolTip?.Contains("\nGoogle AI HOLD", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("The tooltip must show Google AI for the Gemini official status.");
        ApplyTick(googleProbe.Tick(full, Google(OfficialStatus.Operational), TickReason.ProviderChanged));
        if (smokeNotifications is not [var googleIssue, var googleRecovered] || googleIssue.Title != "Google AI 작업 권고 변경" ||
            googleRecovered != ("Google AI 정상화", "Google AI: 관련 서비스가 정상화되었습니다. 현재 FULL THROTTLE이므로 대규모 작업 재개 가능."))
            throw new InvalidOperationException("The Gemini official status notices must name Google AI.");
        // The longest tooltip (every provider STALE in BURGER TIME) keeps the countdown line at minute precision.
        ApplyTick(googleProbe.Tick(burger, Enum.GetValues<ProviderKind>().Select(provider =>
            new ProviderStatus(provider, OfficialStatus.Stale, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "합성 사유")).ToArray(), TickReason.Timer));
        if (button.ToolTip is not { Length: <= 127 } longest || !longest.Contains("\n전환까지 ", StringComparison.Ordinal) ||
            !longest.Contains("\nGoogle AI BURGER+CHECK/STALE\n", StringComparison.Ordinal))
            throw new InvalidOperationException($"The longest tooltip lost a line: {button.ToolTip}");

        // Back to the real state for the rest of the smoke run.
        RefreshDisplay(TickReason.Initial);
        return "display decisions via StatusTicker (no first alert, provider alert, normalization, transition only, icon reuse, notification picture appearance = menu-bar icon appearance, duplicate kept-first + logged once, xAI issue alert / 24-hour expiry normalization without alert / new issue and explicit resolution alerts, Google AI tooltip and issue/recovery notices, longest tooltip keeps the countdown line)";
    }

    private async Task RunSmokeAsync()
    {
        // Opt-in native check: temporary DB, no HTTP/CLI, permission prompt, browser or login-item writes.
        try
        {
            if (statusItem?.Button is not { } button || contextMenu is null || panel is null)
                throw new InvalidOperationException("Native menu-bar/popover controls were not created.");
            string bundleVersion = NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleShortVersionString")?.ToString() ?? "";
            if (bundleVersion != AppVersion)
                throw new InvalidOperationException($"Bundle version {bundleVersion} does not match app version {AppVersion}.");
            int ticks = timerTicks;
            // Run only the menu event-tracking mode; each pass may return after one input source.
            DateTime deadline = DateTime.UtcNow.AddSeconds(2.5);
            while (timerTicks == ticks && DateTime.UtcNow < deadline)
                NSRunLoop.Main.RunUntil(NSRunLoopMode.EventTracking, NSDate.FromTimeIntervalSinceNow(0.25));
            if (timerTicks == ticks)
                throw new InvalidOperationException("The countdown timer stopped while a menu was tracking events.");
            double iconContrast = MacStatusIcon.VerifyImages();
            if (button.Image is not { } icon || icon.Template ||
                icon.Size.Width != MacStatusIcon.Size || icon.Size.Height != MacStatusIcon.Size)
                throw new InvalidOperationException("The menu-bar button did not retain its 20-point color icon.");

            // Click routing: no attached menu (it would open on a left click), left toggles the popover,
            // right/control-click opens the short menu.
            if (statusItem.Menu is not null)
                throw new InvalidOperationException("The status item must not own a menu that opens on left click.");
            static NSEvent Click(NSEventType type, NSEventModifierMask flags = 0) =>
                NSEvent.MouseEvent(type, CGPoint.Empty, flags, 0, 0, null, 0, 1, 1f)!;
            if (IsContextClick(Click(NSEventType.LeftMouseUp)) || !IsContextClick(Click(NSEventType.RightMouseUp)) ||
                !IsContextClick(Click(NSEventType.LeftMouseUp, NSEventModifierMask.ControlKeyMask)))
                throw new InvalidOperationException("Left/right/control-click routing is wrong.");
            string[] menuTitles = contextMenu.Items.Select(item => item.IsSeparatorItem ? "-" : item.Title).ToArray();
            if (!menuTitles.SequenceEqual(["Refresh", QuotaRecoveryText.MenuLabel, QuotaEarlyResetText.MenuLabel, ClaudeAuth.MenuLabel, GeminiWebText.MenuTitle, "API 크레딧 · Claude", "API 크레딧 · OpenAI", "API 크레딧 · Google AI", "로그인 항목 설정 열기…", "-", "종료"]) ||
                contextMenu.Items[^1].KeyEquivalent != "q")
                throw new InvalidOperationException("Right-click menu must be Refresh / 한도 회복 알림 / 한도 조기 초기화 알림 / Claude CLI 로그인 만료 알림 / Gemini 사용량 / API 크레딧 · Claude / API 크레딧 · OpenAI / API 크레딧 · Google AI / 로그인 항목 설정 열기… / 종료 ⌘Q.");

            // Checks that open windows are skipped (and counted) only while another app is full screen on the display
            // they would open on: that shows the menu bar over that app (MacScreenGuard, MACOS_PORT 39). Another
            // display's full-screen app is left alone: the popover opens under the status item, the statistics window
            // is placed on the same display.
            MacScreenGuard.Choice screenChoice = MacScreenGuard.Choose(statusItem?.Button?.Window?.Screen);
            MacScreenGuard.Covering? covering = screenChoice.Skipped;
            smokeScreen = screenChoice.Screen;
            if (screenChoice.NeedsAnchor && smokeScreen is not null) smokeAnchor = MakeSmokeAnchor(smokeScreen);
            Console.WriteLine("SCREEN: " + screenChoice.Description);
            var skippedScreenChecks = new List<string>();
            string activationResult;
            if (covering is null)
            {
                ShowPanel();
                if (!panel.IsShown) throw new InvalidOperationException("Status popover did not open.");
                if (smokeScreen is not null && panel.Window?.Screen?.Frame.Equals(smokeScreen.Frame) != true)
                    throw new InvalidOperationException("The popover did not open on the chosen display: " + screenChoice.Description);
                // A smoke run never activates the app or takes key focus, so activation and key state are not
                // exercised here; the user check on a real status-item click covers them.
                if (panel.Window?.CanBecomeKeyWindow != true)
                    throw new InvalidOperationException("The popover window cannot become key.");
                activationResult = "popover opens without activating the app (activation/key state: user click check)";
            }
            else
            {
                skippedScreenChecks.Add("popover opens");
                // Lay the panel out without a window so the layout checks below still run on real frames.
                panel.FitFor((NSScreen.MainScreen?.VisibleFrame.Height ?? 800) - 24);
                activationResult = "popover open SKIPPED";
            }
            // Readable tone text on the opaque background whatever the desktop behind it, in both appearances.
            double weakest = double.MaxValue;
            double barWeakest = double.MaxValue;
            double tintWeakest = double.MaxValue, markerWeakest = double.MaxValue, darkSeparationWeakest = double.MaxValue;
            foreach (NSString name in new[] { NSAppearance.NameAqua, NSAppearance.NameDarkAqua })
            {
                NSAppearance appearance = NSAppearance.GetAppearance(name)
                    ?? throw new InvalidOperationException("Missing appearance " + name);
                if (MacControls.IsDark(appearance) != (name == NSAppearance.NameDarkAqua))
                    throw new InvalidOperationException("Appearance detection is wrong for " + name);
                foreach (PanelTone tone in Enum.GetValues<PanelTone>())
                {
                    // On the panel/quota-box background and on a hovered provider card.
                    foreach (var (surface, background) in new (string, Func<NSColor>)[]
                        { ("background", () => MacControls.PanelBackground), ("hovered card", MacControls.CardHoverBackground) })
                    {
                        double contrast = MacControls.Contrast(MacControls.Color(tone), background, appearance);
                        weakest = Math.Min(weakest, contrast);
                        if (contrast < 4.5)
                            throw new InvalidOperationException($"{tone} text contrast {contrast:0.00}:1 on the {surface} is below 4.5:1 in {name}.");
                    }
                }
                // Usage-bar fills are graphical objects: provider colors keep at least 3:1 on the panel background.
                foreach (QuotaProvider provider in QuotaProviders.Boxes)
                {
                    double barContrast = MacControls.Contrast(MacControls.QuotaBarColor(provider), () => MacControls.PanelBackground, appearance);
                    barWeakest = Math.Min(barWeakest, barContrast);
                    if (barContrast < 3.0)
                        throw new InvalidOperationException($"{provider} usage bar color contrast {barContrast:0.00}:1 is below 3:1 in {name}.");
                }
                // Time layer: per appearance, tint <-> track and tint <-> used >= 1.5:1, marker (or its halo)
                // >= 3:1 on every adjacent face. Checked with NSColor luminance, independent of the palette math.
                bool darkAppearance = name == NSAppearance.NameDarkAqua;
                // Gemini: #4285F4 in light mode, the lighter #5091F7 in dark mode (same luminance step as the others).
                var geminiRgb = MacControls.Resolved(MacControls.QuotaBarColor(QuotaProvider.Gemini), darkAppearance);
                int[] geminiExpected = darkAppearance ? [0x50, 0x91, 0xF7] : [0x42, 0x85, 0xF4];
                if (Math.Abs(geminiRgb.RedComponent * 255 - geminiExpected[0]) > 0.6 ||
                    Math.Abs(geminiRgb.GreenComponent * 255 - geminiExpected[1]) > 0.6 ||
                    Math.Abs(geminiRgb.BlueComponent * 255 - geminiExpected[2]) > 0.6)
                    throw new InvalidOperationException($"Gemini bar color is wrong in {name}.");
                foreach (NSColor fill in new[] { MacControls.QuotaBarColor(QuotaProvider.Codex), MacControls.QuotaBarColor(QuotaProvider.Claude),
                    MacControls.QuotaBarColor(QuotaProvider.Gemini), MacControls.QuotaBarColor(QuotaProvider.Xai),
                    MacControls.Color(PanelTone.Muted) })
                {
                    MacControls.BarPalette palette = MacControls.BarPaletteFor(fill, darkAppearance);
                    if (!palette.HasDistinctTint || !palette.MeetsTargets)
                        throw new InvalidOperationException($"Usage bar palette misses its contrast targets in {name}.");
                    NSColor track = palette.Track.ToColor(), tint = palette.Elapsed.ToColor(), used = palette.Used.ToColor();
                    double tintTrack = MacControls.Contrast(tint, () => track, appearance);
                    double tintUsed = MacControls.Contrast(tint, () => used, appearance);
                    tintWeakest = Math.Min(tintWeakest, Math.Min(tintTrack, tintUsed));
                    if (tintTrack < 1.5 || tintUsed < 1.5)
                        throw new InvalidOperationException($"Time tint contrast {tintTrack:0.00}/{tintUsed:0.00}:1 is below 1.5:1 in {name}.");
                    // Dark mode: the time tint must also stay clearly apart from the used fill (self target 2.0:1,
                    // ChatGPT/Claude/Gemini are all at about 2.2-2.3). Gemini was 1.98:1 before its dark fill was lightened.
                    if (darkAppearance)
                    {
                        darkSeparationWeakest = Math.Min(darkSeparationWeakest, tintUsed);
                        if (tintUsed < 2.0)
                            throw new InvalidOperationException($"Dark-mode time tint is only {tintUsed:0.00}:1 from the used fill (needs 2.0:1).");
                    }
                    foreach (NSColor face in new[] { track, tint, used })
                    {
                        NSColor core = palette.Marker.ToColor(), edge = palette.Halo is { } halo ? halo.ToColor() : core;
                        double markerContrast = Math.Max(MacControls.Contrast(core, () => face, appearance),
                            MacControls.Contrast(edge, () => face, appearance));
                        markerWeakest = Math.Min(markerWeakest, markerContrast);
                        if (markerContrast < 3.0)
                            throw new InvalidOperationException($"Time marker contrast {markerContrast:0.00}:1 is below 3:1 in {name}.");
                    }
                }
            }
            if (covering is null)
            {
                panel.Close();
                if (panel.IsShown) throw new InvalidOperationException("Status popover did not close.");
                StatusItemClicked(); // No current mouse event: treated as a left click.
                if (!panel.IsShown) throw new InvalidOperationException("Status popover did not reopen from the status item.");
            }
            else skippedScreenChecks.AddRange(["popover closes", "popover reopens from the status item"]);

            string longNote = new string('a', UsageMeasurementFactory.MaximumNoteLength - 1) + "🍔";
            if (UsageMeasurementFactory.Note(longNote) != longNote[..(UsageMeasurementFactory.MaximumNoteLength - 1)])
                throw new InvalidOperationException("Note length limit split a character.");
            var now = DateTimeOffset.UtcNow;
            ProviderStatus claudeStatus = ProviderStates().Single(item => item.Provider == ProviderKind.Claude);
            foreach (UsageEventType type in Enum.GetValues<UsageEventType>())
                await SaveMeasurementAsync(UsageMeasurementFactory.WithNote(UsageMeasurementFactory.Capture(
                    ProviderKind.Claude, UsageEventType.Success, Schedule(now), claudeStatus, AppVersion), type, "native smoke note"));
            var (items, skipped) = await store.ReadUsageWithSkippedAsync(null, lifetime.Token);
            if (items.Count != 4 || skipped != 0 || items.Any(item => item.UserNote != "native smoke note") ||
                !items.Select(item => item.EventType).Order().SequenceEqual(Enum.GetValues<UsageEventType>()) ||
                items.Any(item => item.AppVersion != AppVersion))
                throw new InvalidOperationException("Four event types and notes did not persist.");
            var report = StatisticsAnalysis.Build(items);
            if (!MacStatisticsWindow.FormatRows(report.Providers).Contains("n=4", StringComparison.Ordinal) ||
                !MacStatisticsWindow.FormatRows(report.Hours).Contains("No data", StringComparison.Ordinal))
                throw new InvalidOperationException("Statistics sample sizes/No data were not rendered.");
            // The stored provider identity stays Gemini; its statistics rows say Google AI.
            string providerRows = MacStatisticsWindow.FormatRows(report.Providers);
            if (!providerRows.Contains("Google AI · 전체", StringComparison.Ordinal) || providerRows.Contains("Gemini", StringComparison.Ordinal))
                throw new InvalidOperationException("Statistics rows must show Google AI for the Gemini provider.");
            // Shared statistics text; the empty state names the Mac way to record (card right-click).
            if (MacStatisticsWindow.SummaryFor(0, "No data", 0) !=
                "직접 기록한 표본 n = 0 · 정책: No data\nNo data · " + MacStatisticsWindow.HowToRecord ||
                !MacStatisticsWindow.HowToRecord.Contains("오른쪽 클릭", StringComparison.Ordinal))
                throw new InvalidOperationException("Statistics empty-state text is wrong.");
            QuotaState quota = new(QuotaProvider.Codex, new(QuotaProvider.Codex,
                [new("session", "5시간", 100, now.AddMinutes(15), 300),
                 new("weekly", "주간", 9, now.AddDays(6), 10080)]),
                LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddMinutes(5));
            QuotaState claudeQuota = new(QuotaProvider.Claude, new(QuotaProvider.Claude,
                [new("session", "세션 (5시간)", 9, now.AddMinutes(98), 300),
                 new("weekly_all", "주간 전체", 37, now.AddDays(3), 10080),
                 new("weekly_scoped", "주간 Fable", 2, now.AddDays(3), 10080)]),
                LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddMinutes(83));
            // Gemini (Antigravity) no longer runs a query (#156): its box shows only a fixed one-line notice. This fixture
            // deliberately carries old 5h/weekly values and a successful check time to prove they are never shown.
            QuotaState geminiQuota = new(QuotaProvider.Gemini, new(QuotaProvider.Gemini,
                [new("gemini-5h", "5시간", 0, now.AddHours(5), 300),
                 new("gemini-weekly", "주간", 0.4, now.AddDays(6), 10080)]),
                LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(6), Mode: QuotaSourceMode.Unavailable);
            // The fourth box is Antigravity (official CLI, always on) still waiting for its first read: one placeholder row.
            // The fifth is xAI weekly credits (Grok CLI): one synthetic row.
            QuotaState xaiQuota = MacXaiQuotaSmoke.Reading(now, 37);
            QuotaState antigravityQuota = MacAntigravitySmoke.Waiting();
            QuotaState[] quotas = [quota, claudeQuota, geminiQuota, xaiQuota, antigravityQuota];
            ProviderStatus[] healthy = Enum.GetValues<ProviderKind>().Select(provider =>
                new ProviderStatus(provider, OfficialStatus.Operational, now, now, "관련 서비스 정상")).ToArray();
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            MacStatusPanel.Layout layout = panel.Verify(Schedule(now), healthy, quotas);
            if (!panel.QuotaRowIds(QuotaProvider.Gemini).SequenceEqual([""]) ||
                panel.QuotaRowText(QuotaProvider.Gemini, "") != QuotaNames.GeminiUnavailableText)
                throw new InvalidOperationException("The Gemini quota box must show only its fixed notice, not the old values.");
            if (!panel.QuotaRowText(QuotaProvider.Xai, AccountQuotaParsers.GrokWeeklyWindowId).StartsWith("주간 크레딧  37% 사용 · 약 ", StringComparison.Ordinal))
                throw new InvalidOperationException("The xAI quota box did not show its weekly credit row.");
            if (panel.QuotaBoxCount != 5 || !panel.QuotaRowIds(QuotaProvider.Antigravity).SequenceEqual([""]) ||
                panel.QuotaRowText(QuotaProvider.Antigravity, "") != "한도 조회 대기" ||
                !panel.QuotaRowTextFits(QuotaProvider.Antigravity, ""))
                throw new InvalidOperationException("The waiting Antigravity box must show only its whole placeholder row.");
            // The whole card opens the official page (VoiceOver press and click share the action).
            int requests = statusPageRequests;
            if (!panel.PressCard(ProviderKind.Claude) || statusPageRequests != requests + 1)
                throw new InvalidOperationException("Pressing a provider card did not request its official page.");
            // Fourth card (xAI): like the other three, the whole card opens only the official status page (no usage link since #128).
            requests = statusPageRequests;
            if (!panel.PressCard(ProviderKind.Xai) || statusPageRequests != requests + 1)
                throw new InvalidOperationException("Pressing the xAI card did not request only its status page.");
            if (ProviderStatusPages.For(ProviderKind.Xai).AbsoluteUri != "https://status.x.ai/")
                throw new InvalidOperationException("The xAI card destination is not the fixed official status address.");
            // xAI card with a confirmed issue, the longest recommendation label, and the 24-hour expiry note: the Mac
            // card shows exactly the shared texts (tooltip = shared detail with the product line and the exact expiry note,
            // without a usage link or the old no-quota line) and the heading is as wide as the other cards' headings.
            const string ExpiryNote = "해결 표시 없이 피드에서 사라짐(24시간 경과로 해제)";
            // The nearest BURGER TIME moment from now (the longest recommendation label), found by stepping hours.
            ScheduleSnapshot burgerNow = Enumerable.Range(0, 24 * 7).Select(hours => Schedule(now.AddHours(hours)))
                .First(snapshot => snapshot.State == AgentState.BurgerTime);
            ProviderStatus[] xaiIssue = [.. healthy.Where(item => item.Provider != ProviderKind.Xai),
                new ProviderStatus(ProviderKind.Xai, OfficialStatus.MajorOutage, now, now, "Cursor: Dashboard 장애 (합성 예시)")
                    { XaiIncidentExpiryNote = ExpiryNote }];
            xaiIssue = [.. xaiIssue.OrderBy(item => (int)item.Provider)];
            panel.Update(burgerNow, xaiIssue, quotas, false, now.AddMinutes(5), "");
            panel.Verify(burgerNow, xaiIssue, quotas);
            string cardGeometry = panel.CardGeometry();
            // The longest Google AI heading ("Google AI   BURGER + CHECK") is whole on its card.
            ProviderStatus[] googleUnknown = [.. healthy.Select(item =>
                item.Provider == ProviderKind.Gemini ? ProviderStatus.Unknown(ProviderKind.Gemini) : item)];
            panel.Update(burgerNow, googleUnknown, quotas, false, now.AddMinutes(5), "");
            panel.Verify(burgerNow, googleUnknown, quotas);
            string xaiDetail = StatusPanelModel.Cards(xaiIssue, burgerNow.State).Single(item => item.Provider == ProviderKind.Xai).Detail;
            if (!xaiDetail.Contains("대상: Grok·Cursor·Grok Bot", StringComparison.Ordinal) ||
                xaiDetail.Contains("사용량 보기", StringComparison.Ordinal) || xaiDetail.Contains("grok.com/dashboard", StringComparison.Ordinal) ||
                xaiDetail.Contains("공유 주간 한도 값은 조회하지 않습니다.", StringComparison.Ordinal) ||
                !xaiDetail.Contains("과거 사건 해제: " + ExpiryNote, StringComparison.Ordinal))
                throw new InvalidOperationException("The xAI card detail misses the shared product line or expiry note, or still has the usage link or the old no-quota line.");
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            // Screen fit: with four provider cards and five quota boxes (the quota area is capped, so the last boxes scroll) a
            // 1280x800 screen is too short for the whole panel at full quota height, so the quota area scrolls there. A 1024x640 screen (13-inch "larger text") cannot hold
            // the four cards plus even one box at the minimum quota height, so the whole panel scrolls. Either way the
            // popover stays inside the screen and every card, the quota area, every line of the five boxes (down to xAI)
            // and the controls can be scrolled into view. The most rows (both Google boxes with values) are checked in MacAntigravitySmoke.
            const int MenuBarAndMargin = 25 + 24;
            CGSize standard = panel.FitFor(800 - MenuBarAndMargin);
            nfloat standardQuota = panel.QuotaAreaHeight;
            var standardScroll = panel.ScrollAudit();
            if (standard.Height > 800 - MenuBarAndMargin)
                throw new InvalidOperationException($"Popover {standard.Height}pt is cut off on a 1280x800 screen.");
            if (standardScroll.Unreachable is not null || standardQuota <= 0 || standardQuota > panel.QuotaRowsHeight + 0.5 ||
                !QuotaProviders.Boxes.All(panel.QuotaBoxLinesReachable))
                throw new InvalidOperationException($"On a 1280x800 screen {standardScroll.Unreachable ?? "the quota area or a quota box line"} cannot be scrolled into view.");
            CGSize small = panel.FitFor(640 - MenuBarAndMargin);
            nfloat smallQuota = panel.QuotaAreaHeight;
            var smallScroll = panel.ScrollAudit();
            if (small.Height > 640 - MenuBarAndMargin)
                throw new InvalidOperationException($"Popover {small.Height}pt is cut off on a 1024x640 screen.");
            if (smallScroll.Unreachable is not null || smallScroll.Visible > small.Height + 0.5 ||
                smallQuota <= 0 || smallQuota > panel.QuotaRowsHeight + 0.5 ||
                !QuotaProviders.Boxes.All(panel.QuotaBoxLinesReachable))
                throw new InvalidOperationException($"On a 1024x640 screen {smallScroll.Unreachable ?? "the panel or a quota box line"} cannot be scrolled into view.");
            panel.FitFor(layout.UsableHeight);
            if (panel.ScrollAudit().Unreachable is { } unreachable)
                throw new InvalidOperationException($"On this screen {unreachable} cannot be brought into view.");
            if (!panel.QuotaRowText(QuotaProvider.Codex, "session").Contains("100% 사용 · 약 15분 후 리셋", StringComparison.Ordinal))
                throw new InvalidOperationException("Exhausted quota/countdown display failed.");
            panel.Update(Schedule(now.AddMinutes(1)), healthy, quotas, false, now.AddMinutes(5), "");
            if (!panel.QuotaRowText(QuotaProvider.Codex, "session").Contains("약 14분 후 리셋", StringComparison.Ordinal))
                throw new InvalidOperationException("Injected quota countdown did not advance.");
            // Bars follow the model's used percentage: 0% empty, 100% full, small values still visible.
            if (panel.QuotaBarFill(QuotaProvider.Codex, "session") != layout.BoxTextWidth ||
                panel.QuotaBarFill(QuotaProvider.Codex, "weekly") < 2 || panel.QuotaBarCount != 6 ||
                panel.QuotaBarFill(QuotaProvider.Xai, AccountQuotaParsers.GrokWeeklyWindowId) < 2 ||
                panel.QuotaBarFill(QuotaProvider.Xai, AccountQuotaParsers.GrokWeeklyWindowId) >= layout.BoxTextWidth)
                throw new InvalidOperationException("Usage bars do not show the used percentages (100% full, small values visible, 6 bars: 2 + 3 + the xAI weekly row, none for Gemini).");
            // Previous and elapsed values draw muted bars (Verify checks the color per row); a waiting or
            // failed reading has no bar at all.
            QuotaState[] edgeStates =
            [
                quota with { IsPrevious = true, Failure = new(QuotaFailureKind.Unreachable, "synthetic") },
                new(QuotaProvider.Claude, new(QuotaProvider.Claude,
                    [new("session", "세션 (5시간)", 88, now.AddMinutes(-4), 300),
                     new("weekly_all", "주간 전체", 63, null, 10080)]),
                    LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddMinutes(5)),
                new(QuotaProvider.Gemini, null, Failure: new(QuotaFailureKind.Unreachable, "synthetic"), Mode: QuotaSourceMode.Unavailable),
                xaiQuota with { IsPrevious = true, Failure = new(QuotaFailureKind.Unreachable, "synthetic") },
                antigravityQuota,
            ];
            panel.Update(Schedule(now), healthy, edgeStates, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, edgeStates);
            if (panel.QuotaBarCount != 5)
                throw new InvalidOperationException("Previous/elapsed rows (incl. the xAI one) must keep their bars and a failed reading must have none.");
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, quotas);
            // Time layer at the standard fixture: elapsed comes from the shared model (receipt time = now),
            // the marker sits at width x elapsed, the 5h 0% row has none, and the spoken row carries the comparison.
            double fixtureElapsed = 100.0 * (300 - 15) / 300;
            var (codexElapsed, codexLeft, codexMarkerWidth, codexElapsedWidth) = panel.QuotaBarTime(QuotaProvider.Codex, "session");
            if (codexElapsed is null || Math.Abs(codexElapsed.Value - fixtureElapsed) > 1e-6 ||
                Math.Abs(codexElapsedWidth - Math.Round(layout.BoxTextWidth * fixtureElapsed / 100)) > 0.01 ||
                Math.Abs(codexLeft - (codexElapsedWidth - 0.5)) > 0.01 || codexMarkerWidth != 1)
                throw new InvalidOperationException("Time marker of the 95%-elapsed 5h row is wrong.");
            if (panel.QuotaRowSpoken(QuotaProvider.Gemini, "") != QuotaNames.GeminiUnavailableText)
                throw new InvalidOperationException("The Gemini notice must be spoken as its plain text, once.");
            if (!panel.QuotaRowSpoken(QuotaProvider.Codex, "session").StartsWith(panel.QuotaRowText(QuotaProvider.Codex, "session") + ". 시간 경과 ", StringComparison.Ordinal) ||
                !panel.QuotaRowSpoken(QuotaProvider.Codex, "session").EndsWith(" 기준", StringComparison.Ordinal))
                throw new InvalidOperationException("The spoken row does not read row text then comparison then its age.");
            // End points and hidden states, with explicit times.
            QuotaState[] timeStates =
            [
                new(QuotaProvider.Codex, new(QuotaProvider.Codex,
                    [new("session", "5시간", 30, now.AddMinutes(300), 300),          // elapsed 0%: marker kept inside at the left end
                     new("weekly", "주간", 50, now.AddMinutes(1), 10080)]),          // elapsed ~99.99%: marker kept inside at the right end
                    LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddMinutes(5)),
                new(QuotaProvider.Claude, new(QuotaProvider.Claude,
                    [new("session", "세션 (5시간)", 80, now.AddMinutes(-4), 300),    // reset time passed: hidden
                     new("weekly_all", "주간 전체", 63, null, 10080),                // reset not provided: hidden
                     new("weekly_scoped", "주간 Fable", 20, now.AddDays(2), null)]), // window length unknown: hidden
                    LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddMinutes(5)),
                new(QuotaProvider.Gemini, new(QuotaProvider.Gemini,
                    [new("gemini-5h", "5시간", 55, now.AddHours(3), 300),            // old values: never shown, no bar, no time layer
                     new("gemini-weekly", "주간", 10, now.AddDays(3), 10080)]),
                    LastSuccessfulCheckUtc: now.AddHours(-1), NextCheckUtc: now.AddMinutes(5), IsPrevious: true,
                    Mode: QuotaSourceMode.Unavailable),
                new(QuotaProvider.Xai, new(QuotaProvider.Xai,
                    [new(AccountQuotaParsers.GrokWeeklyWindowId, "주간 크레딧", 63, now.AddDays(2), AccountQuotaParsers.GrokWeeklyWindowMinutes)]),
                    LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddMinutes(5)),   // current: time layer in the xAI colors
                antigravityQuota,
            ];
            panel.Update(Schedule(now), healthy, timeStates, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, timeStates);
            var leftEnd = panel.QuotaBarTime(QuotaProvider.Codex, "session");
            var rightEnd = panel.QuotaBarTime(QuotaProvider.Codex, "weekly");
            if (leftEnd.Elapsed != 0 || leftEnd.MarkerLeft != 0 || leftEnd.MarkerWidth != 1 || leftEnd.ElapsedWidth != 0 ||
                rightEnd.Elapsed is not > 99.9 || Math.Abs(rightEnd.MarkerLeft + rightEnd.MarkerWidth - layout.BoxTextWidth) > 0.01)
                throw new InvalidOperationException("Time marker end points are not kept inside the bar.");
            foreach (var (provider, windowId) in new[] { (QuotaProvider.Claude, "session"), (QuotaProvider.Claude, "weekly_all"),
                (QuotaProvider.Claude, "weekly_scoped") })
            {
                var hidden = panel.QuotaBarTime(provider, windowId);
                if (hidden.Elapsed is not null || hidden.MarkerWidth != 0 || hidden.ElapsedWidth != 0 ||
                    panel.QuotaRowSpoken(provider, windowId) != panel.QuotaRowText(provider, windowId))
                    throw new InvalidOperationException($"{provider} {windowId}: hidden comparison still shows a time layer or spoken suffix.");
            }
            // Gemini automatic query stop (#156): whatever the input, one fixed notice row, no bar, no time layer, no old value.
            string geminiOffResult = MacGeminiQuotaOffSmoke.Verify(panel, Schedule(now), healthy, quota, claudeQuota, xaiQuota, now);
            // Gemini app usage reader (0.9.6): reading loop, menu and the five box states, all synthetic and without a web view.
            string geminiWebReadingResult = await MacGeminiWebSmoke.VerifyReadingAsync();
            string geminiWebMenuResult = await MacGeminiWebSmoke.VerifyControllerAsync(contextMenu!, geminiWeb!);
            string geminiWebBackendResult = await MacGeminiWebSmoke.VerifyBackendAsync(lifetime.Token);
            string geminiWebPanelResult = MacGeminiWebSmoke.VerifyPanel(panel, Schedule(now), healthy, quota, claudeQuota, xaiQuota, now);
            // Antigravity through the official CLI (P5): the shared client and monitor run a synthetic stand-in script, never the
            // installed agy; then its own box (the fourth).
            string antigravityCliResult = await MacAntigravitySmoke.VerifyCliAsync(panel, Schedule(now), healthy, quota, claudeQuota, xaiQuota, now);
            string antigravityPanelResult = MacAntigravitySmoke.VerifyPanel(panel, Schedule(now), healthy, quota, claudeQuota, xaiQuota, now);
            // Claude CLI login state (#171): the Claude box note line, tip and popover in the shared wording, synthetic dates only.
            string claudeAuthPanelResult = MacClaudeAuthSmoke.VerifyPanel(panel, Schedule(now), healthy, quota, claudeQuota, geminiQuota, xaiQuota, now);
            // Login state section (P3, P4): the other boxes show the shared section; xAI shows it after a read tells the state.
            string loginSectionResult = await MacQuotaAuthSmoke.VerifyPanelAsync(panel, Schedule(now), healthy, quota, claudeQuota, xaiQuota, now);
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, quotas);
            // xAI weekly credit box: five boxes, +1 bar, colors, previous/none states, VoiceOver, capped height.
            string xaiQuotaResult = MacXaiQuotaSmoke.Verify(panel, Schedule(now), healthy, quota, claudeQuota, geminiQuota, xaiQuota, now);
            MacQuotaRowImages.RenderXaiQuota(panel, Schedule(now), healthy, quota, claudeQuota, geminiQuota, now, layout.UsableHeight);
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, quotas);
            // Quota row name/value split (#80): the value stays whole, only the name is shortened, spoken once.
            string quotaRowResult = MacQuotaRowSmoke.Verify(panel, Schedule(now), healthy, quota, now);
            MacQuotaRowImages.Render(panel, Schedule(now), healthy, quota, now, "mac");
            MacQuotaRowImages.RenderXai(panel, Schedule(now), healthy, quotas, now, layout.UsableHeight);
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, quotas);
            // Provider detail template (#130): the Mac tip is the shared detail at one fixed width and wraps long lines without cutting off.
            string detailTipResult = MacDetailTipSmoke.Verify(panel, Schedule(now), healthy, quota, claudeQuota, geminiQuota, xaiQuota, now);
            MacQuotaRowImages.RenderDetailTips(Schedule(now), now, quota, claudeQuota, geminiQuota, xaiQuota);
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, quotas);
            // AI Studio status page (#236): the reader against synthetic pages, then the Google AI card and its link.
            string aiStudioReaderResult = await MacAiStudioSmoke.VerifyReaderAsync(statusItem?.Button?.Window);
            string aiStudioPanelResult = await MacAiStudioSmoke.VerifyPanelAsync(panel, Schedule(now), healthy, quotas, now,
                () => aiStudioPageRequests);
            panel.Update(Schedule(now), healthy, quotas, false, now.AddMinutes(5), "");
            panel.Verify(Schedule(now), healthy, quotas);
            // Early reset (#70): the remembered record shows only in its Provider detail; rows and height do not change.
            string earlyResetUiResult = MacEarlyResetSmoke.VerifyPanel(panel, Schedule(now), healthy, quotas, now);
            // API credits (Claude, OpenAI remote, Google AI): popover section, read scripts, reading loop, menus and remote HTTP, all synthetic.
            string creditPanelResult = MacApiCreditSmoke.VerifyPanel(panel, Schedule(now), healthy, quotas, now);
            string creditScriptResult = await MacApiCreditSmoke.VerifyScriptAsync();
            string creditLoopResult = await MacApiCreditSmoke.VerifyLoopAsync();
            string creditMenuResult = await MacApiCreditSmoke.VerifyControllerAsync(contextMenu!, apiCredits.OfType<MacApiCredits>().ToArray());
            string openAiRemoteResult = await MacOpenAiRemoteSmoke.VerifyAsync(contextMenu!, apiCredits.OfType<MacOpenAiRemoteCredits>().Single());
            panel.Close();
            string displayResult = VerifyDisplayDecisions();
            string permissionResult = MacNotificationPermissionSmoke.Verify();
            string layoutKeyResult = MacQuotaLayoutKeySmoke.Verify();
            string notificationImageResult = MacNotificationImageSmoke.Verify();
            string diagnosticResult = await MacPollingDiagnosticSmoke.VerifyAsync(lifetime.Token);
            string recoveryResult = await MacQuotaRecoverySmoke.VerifyAsync(store, quotaNotifications!, contextMenu,
                BeginInvokeOnMainThread, lifetime.Token);
            string earlyResetResult = await MacEarlyResetSmoke.VerifyAsync(lifetime.Token);
            string earlyResetControllerResult = await MacQuotaRecoverySmoke.VerifyEarlyResetAsync(store, quotaNotifications!,
                contextMenu, BeginInvokeOnMainThread, lifetime.Token);
            string decisionLogResult = await MacEarlyResetSmoke.VerifyDecisionLogAsync(BeginInvokeOnMainThread, lifetime.Token);
            string lateCallbackResult = await MacEarlyResetSmoke.VerifyLateCallbackAsync(BeginInvokeOnMainThread, lifetime.Token);
            string claudeAuthWarningResult = await MacClaudeAuthSmoke.VerifyWarningAsync(store, claudeAuthWarning!, contextMenu!, quotaNotifications!, lifetime.Token);
            if (covering is null) ShowStatistics();
            else statisticsWindow ??= new(store, smoke); // created, not ordered in: the content checks below still run
            await statisticsWindow!.RefreshAsync();
            if (covering is null && (!statisticsWindow.Window.IsVisible || statisticsWindow.Window.DangerousReleasedWhenClosed))
                throw new InvalidOperationException("Statistics window is not visible/retained.");
            if (covering is not null && statisticsWindow.Window.DangerousReleasedWhenClosed)
                throw new InvalidOperationException("Statistics window is not retained.");
            if (!statisticsWindow.SummaryText.StartsWith("직접 기록한 표본 n = 4 · 정책: ", StringComparison.Ordinal) ||
                statisticsWindow.SummaryText.Contains('\n') || !statisticsWindow.ExplanationFits())
                throw new InvalidOperationException("Statistics summary/explanation did not use the shared text or fit.");
            if (covering is null)
            {
                statisticsWindow.Window.Close();
                if (statisticsWindow.Window.IsVisible)
                    throw new InvalidOperationException("Statistics window did not close.");
                ShowStatistics();
                await statisticsWindow.RefreshAsync();
                if (!statisticsWindow.Window.IsVisible)
                    throw new InvalidOperationException("Statistics window did not reopen from the menu-bar action.");
            }
            else skippedScreenChecks.AddRange(["statistics window is visible", "statistics window closes", "statistics window reopens"]);

            // A record picked while start-up is still running: shutdown waits for it, and it keeps the moment it was picked.
            var startupGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            DateTimeOffset pickedAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 7 * 60);
            Task earlyRecord = BeginRecord(ProviderKind.Claude, UsageEventType.Slow, false, startupGate.Task, pickedAt);
            if (earlyRecord.IsCompleted || !pendingWrites.Contains(earlyRecord))
                throw new InvalidOperationException("A record picked during start-up was not tracked for shutdown.");
            startupGate.SetResult();
            await earlyRecord;
            var (afterEarly, _) = await store.ReadUsageWithSkippedAsync(null, lifetime.Token);
            if (afterEarly.Count != 5 ||
                afterEarly.SingleOrDefault(item => item.UserNote.Length == 0) is not { EventType: UsageEventType.Slow } early ||
                early.TimestampUtc != pickedAt)
                throw new InvalidOperationException("A record picked during start-up was not saved at the moment it was picked.");
            if (covering is not null)
                Console.WriteLine($"SKIP: {skippedScreenChecks.Count} screen checks not run because a window of {covering.Value.Owner} covers display {covering.Value.ScreenNumber}, " +
                    $"the display of the status item where ours would open (it would show the menu bar over it): {string.Join("; ", skippedScreenChecks)}. Run again with no full-screen app to check them.");
            using (var notRun = new MacApplication(store, smoke: true))
            {
                if (notRun.ExitCode != 1)
                    throw new InvalidOperationException("A smoke run that never reached its checks would report exit code 0.");
            }
            string verdict = skippedScreenChecks.Count == 0 ? "PASS" : $"PASS with {skippedScreenChecks.Count} screen checks SKIPPED (not verified)";
            string summary = $"{verdict}: bundle version, menu-tracking countdown timer, 20pt menu icon white/dark disc + color glyph light/dark 1x-2x pixels (glyph contrast min {iconContrast:0.0}:1), left/right/control-click routing, right-click menu, popover open/close/reopen, shared panel text/record menu/quota lines, {activationResult}, tone contrast >= 4.5:1 light+dark (min {weakest:0.0}:1), card text x = quota box text x ({layout.BoxTextX:0}pt; titles {layout.TitleX:0}pt), whole-card click/quota boxes read-only, shared quota title, usage bars (0% empty/100% full, provider colors >= 3:1 light+dark min {barWeakest:0.0}:1, muted when previous/elapsed, none without a value), time layer (tint-track/tint-used >= 1.5:1 min {tintWeakest:0.0}:1, marker >= 3:1 min {markerWeakest:0.0}:1 light+dark, dark tint-used >= 2.0:1 min {darkSeparationWeakest:0.0}:1, marker position/end points, hidden states, spoken row = shared reading text once), one shared Provider detail per quota box, four provider cards incl. xAI (same heading width, card size and spacing: {cardGeometry}; whole-card click only, detail without the usage link), five quota boxes in the shared order (Gemini fixed notice only while no reader is registered, Antigravity waiting row, xAI weekly credits; every line reachable on both screen sizes), popover {layout.Size.Width:0}x{layout.Size.Height:0}pt (this screen usable {layout.UsableHeight:0}pt; 1280x800 {standard.Height:0}pt not cut off, quota area {standardQuota:0}pt scrolling, every control reachable; 1024x640 {small.Height:0}pt not cut off, quota area {smallQuota:0}pt, whole panel {smallScroll.Document:0}pt scrolling, every control reachable), 1,000-char note limit, temporary SQLite, four events/notes via shared factory, {displayResult}, {permissionResult}, {layoutKeyResult}, {notificationImageResult}, {recoveryResult}, {earlyResetResult}, {earlyResetControllerResult}, {decisionLogResult}, {lateCallbackResult}, {earlyResetUiResult}, {geminiOffResult}, {geminiWebReadingResult}, {geminiWebMenuResult}, {geminiWebBackendResult}, {geminiWebPanelResult}, {antigravityCliResult}, {antigravityPanelResult}, {claudeAuthPanelResult}, {loginSectionResult}, {claudeAuthWarningResult}, {xaiQuotaResult}, {detailTipResult}, {aiStudioReaderResult}, {aiStudioPanelResult}, {creditPanelResult}, {creditScriptResult}, {creditLoopResult}, {creditMenuResult}, {openAiRemoteResult}, {quotaRowResult}, {diagnosticResult}, statistics (shared text, explanation fits, Mac empty-state hint), record picked during start-up (tracked for shutdown, saved at the moment it was picked), a record still being saved when quit starts (shutdown waits for it), injected quota countdown; no account/network/settings changes.";
            smokeAnchorWindow?.Close();
            // The last check runs during the quit below, and only it reports the pass and sets exit code 0.
            pendingWrites.Add(VerifyShutdownWaitsAsync(summary));
        }
        catch (Exception error)
        {
            smokeAnchorWindow?.Close();
            ExitCode = 1;
            Console.Error.WriteLine("FAIL: " + error.Message);
        }
        // Queue instead of calling during initialization: shutdown must await initialization, not itself.
        BeginInvokeOnMainThread(() => NSApplication.SharedApplication.Terminate(null));
    }

    // Quit while a record is still being saved: shutdown must wait for it. If it does not, the process ends before this
    // finishes, without the pass line and with exit code 1.
    private async Task VerifyShutdownWaitsAsync(string summary)
    {
        try
        {
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            DateTimeOffset pickedAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3 * 60);
            Task record = BeginRecord(ProviderKind.Claude, UsageEventType.Slow, false, release.Task, pickedAt);
            for (int turn = 0; turn < 500 && !stopping; turn++) await Task.Delay(20);
            await Task.Delay(500);
            if (!stopping || stopped || record.IsCompleted)
                throw new InvalidOperationException("The shutdown check did not run while the app was quitting.");
            release.SetResult();
            await record;
            var (saved, _) = await store.ReadUsageWithSkippedAsync(null, CancellationToken.None);
            if (saved.Count != 6 || saved.Count(item => item.TimestampUtc == pickedAt) != 1)
                throw new InvalidOperationException("A record still being saved when quit started was lost.");
            Console.WriteLine(summary);
            ExitCode = 0;
        }
        catch (Exception error)
        {
            ExitCode = 1;
            Console.Error.WriteLine("FAIL: " + error.Message);
        }
    }
}
