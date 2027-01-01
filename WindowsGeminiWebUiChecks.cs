using System.Drawing.Imaging;
using Microsoft.Win32;

namespace AiBurgerClock;

internal static class WindowsGeminiWebUiChecks
{
    internal static async Task RequestStatusPassAsync(StatusMonitor status, Action request, CancellationToken token)
    {
        // A queued wake still looks idle. Observe both edges, even for a pass shorter than a UI tick.
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started = false;
        void Observe()
        {
            if (status.IsRefreshing) Volatile.Write(ref started, true);
            else if (Volatile.Read(ref started)) finished.TrySetResult();
        }

        status.Changed += Observe;
        try
        {
            request();
            await finished.Task.WaitAsync(token);
        }
        finally { status.Changed -= Observe; }
    }

    private static async Task CheckPendingLogoutStartupAsync(Action<bool, string> check)
    {
        var directory = Directory.CreateTempSubdirectory("abc-gemini-startup-");
        try
        {
            var now = GeminiUsagePageTests.Now;
            var store = new UsageStore(Path.Combine(directory.FullName, "synthetic.db"));
            await store.InitializeAsync();
            var page = WindowsGeminiWebChecks.ValidPage(now, TimeZoneInfo.Utc);
            await store.SaveGeminiWebQuotaAsync(new(1, GeminiUsagePage.Parse(page, now, TimeZoneInfo.Utc).Reading!, now, []));
            var settings = new WindowsGeminiWebSettingsStore(Path.Combine(directory.FullName, WindowsGeminiWebSettingsStore.FileName));
            settings.Save(new(LogoutPending: true));
            var deleting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var session = new WindowsGeminiWebChecks.FakeSession
            {
                HasProfile = true,
                BeforeDelete = token => { deleting.TrySetResult(); return release.Task.WaitAsync(token); }
            };
            using var http = new HttpClient(new TestStatusHttpHandler());
            using var tray = new TrayApplicationContext(true, () => now, usageStore: store, statusHttpClient: http,
                accountQuotaClient: new TestAccountQuotaClient(() => now), geminiSession: session,
                notificationSink: _ => throw new InvalidOperationException("Unexpected notification"));
            tray.StopTimerForTest();
            var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            tray.ThreadExit += (_, _) => exited.TrySetResult();
            try
            {
                var root = tray.TrayIcon.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == GeminiWebText.MenuTitle);
                root.DropDown.Opening += (_, e) => e.Cancel = true;
                await deleting.Task.WaitAsync(TimeSpan.FromSeconds(8));
                root.ShowDropDown();
                check(!tray.Initialization.IsCompleted && root.DropDownItems.Cast<ToolStripItem>().All(i => !i.Enabled),
                    "pending Gemini logout blocks the menu during startup cleanup");
                release.TrySetResult();
                await tray.Initialization.WaitAsync(TimeSpan.FromSeconds(8));
                root.ShowDropDown();
                check(await store.ReadGeminiWebQuotaAsync() is null && session.ProfileDeletes == 1 && !session.HasProfile &&
                    !settings.Load().LogoutPending && root.DropDownItems[0].Enabled && session.Reads == 0,
                    "startup clears Gemini cache and profile once before enabling login without a web read");

                var cleaning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                session.BeforeDelete = async token =>
                {
                    cleaning.TrySetResult();
                    try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
                    finally { await finish.Task; }
                };
                try
                {
                    root.DropDownItems[2].PerformClick();
                    await cleaning.Task.WaitAsync(TimeSpan.FromSeconds(8));
                    tray.ExitApplication();
                    await Task.Yield();
                    check(!exited.Task.IsCompleted, "tray exit waits for the in-flight Gemini action");
                }
                finally { finish.TrySetResult(); }
                await exited.Task.WaitAsync(TimeSpan.FromSeconds(8));
                check(settings.Load().LogoutPending && session.ProfileDeletes == 2,
                    "interrupted Gemini logout remains pending for the next start");
            }
            finally
            {
                release.TrySetResult();
                tray.ExitApplication();
                await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    internal static async Task RunAsync(TrayApplicationContext context, WindowsGeminiWebChecks.FakeSession session,
        Func<DateTimeOffset> clock, string? reportDirectory, Action<bool, string> check)
    {
        var monitor = context.QuotaMonitor!;
        var window = context.StatusWindow;
        var view = window.QuotaView;
        var menu = context.TrayIcon.ContextMenuStrip!;
        var root = menu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "Gemini 사용량");
        var items = root.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        var refresh = window.Controls.OfType<Button>().Single(button => button.Text == "Refresh");
        QuotaState Gemini() => monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Gemini);

        void WithMenu(Action action) => window.WithoutAutoHide(() =>
        {
            menu.Show(window, new Point(20, 20));
            root.ShowDropDown();
            try { action(); }
            finally { root.HideDropDown(); menu.Close(); }
            return true;
        });

        static async Task WaitAsync(Func<bool> ready, CancellationToken token = default)
        {
            using var timeout = token.CanBeCanceled ? null : new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (!ready()) await Task.Delay(20, timeout?.Token ?? token);
        }

        async Task ShowStateAsync(string name, string titleText, string detailText, int barCount, bool[] enabled)
        {
            context.RefreshStatus(false);
            var box = view.Controls.OfType<Panel>().Single(panel => panel.Name == "GeminiQuotaBox");
            view.ScrollControlIntoView(box);
            await SmokeUiProbe.SettleAsync(window);
            check(box.Controls.OfType<Label>().Any(label => label.Text.Contains(titleText, StringComparison.Ordinal)) &&
                box.Controls.OfType<QuotaBalanceBar>().Count() == barCount, $"Gemini web {name} renders its quota rows");
            SmokeTest.RenderAndCheckLayout(window, $"gemini-web-{name}.png", reportDirectory);

            view.ShowDetail(QuotaProvider.Gemini, box.PointToScreen(new Point(8, 8)));
            var popup = view.Details;
            check(popup.Visible && popup.DetailText == view.DetailFor(box) &&
                popup.DetailText.Contains("gemini.google.com/usage", StringComparison.Ordinal) &&
                popup.DetailText.Contains(detailText, StringComparison.Ordinal), $"Gemini web {name} shows its full detail");
            Save(popup, $"gemini-web-{name}-detail.png");
            view.HideDetail();

            WithMenu(() =>
            {
                check(root.DropDown.Visible && items.Select(item => item.Text).SequenceEqual(
                    ["로그인…", "끄기", "로그아웃"]) &&
                    items.Select(item => item.Enabled).SequenceEqual(enabled), $"Gemini web {name} enables its native menu actions");
                Save(root.DropDown, $"gemini-web-{name}-menu.png");
            });
        }

        void Save(Control control, string file)
        {
            if (reportDirectory is null) return;
            using var bitmap = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(reportDirectory, file), ImageFormat.Png);
        }

        await CheckPendingLogoutStartupAsync(check);
        context.ShowWindow();
        string originalTitle = window.Text;
        window.Text += " (합성 데이터)";
        if (!view.Visible) window.QuotaButton.PerformClick();
        try
        {
            await ShowStateAsync("off", "꺼짐 · 로그인하면 Gemini 앱 사용량 조회", "로그인하면 웹 사용량 조회가 켜집니다", 0,
                [true, false, true]);
            check(session.Reads == 0 && session.SignIns == 0, "Gemini web off did not initialize the fake reader");

            session.LoginSucceeds = true;
            session.ReadPage = () => new("https://gemini.google.com/app", null);
            bool menusClosedBeforeLogin = false;
            session.BeforeSignIn = () => menusClosedBeforeLogin = !menu.Visible && !root.DropDown.Visible;
            try
            {
                WithMenu(() => items[0].PerformClick());
                await WaitAsync(() => Gemini().Failure?.Kind == QuotaFailureKind.LoginRequired && !Gemini().IsRefreshing);
                check(menusClosedBeforeLogin, "Gemini native login starts after both tray menus close");
            }
            finally { session.BeforeSignIn = null; }
            await ShowStateAsync("login-required", "로그인 필요 · Gemini 앱 사용량", "로그인 필요 · Gemini 앱 사용량", 0, [true, true, true]);

            session.ReadPage = () => WindowsGeminiWebChecks.ValidPage(clock(), TimeZoneInfo.Local);
            WithMenu(() => items[0].PerformClick());
            await WaitAsync(() => Gemini() is { HasResultSinceModeChange: true, Failure: null } && !Gemini().IsRefreshing);
            await ShowStateAsync("ok", "5시간", "자동 30분", 2, [false, true, true]);
            await WaitAsync(() => monitor.Snapshot().Any(state => state.Provider == QuotaProvider.Antigravity &&
                state.Reading is not null && !state.IsRefreshing));
            context.RefreshStatus(false);
            Panel GeminiBox() => view.Controls.OfType<Panel>().Single(box => box.Name == "GeminiQuotaBox");
            Panel AntigravityBox() => view.Controls.OfType<Panel>().Single(box => box.Name == "AntigravityQuotaBox");
            var antigravity = AntigravityBox();
            view.ScrollControlIntoView(antigravity.Controls.Cast<Control>().MaxBy(control => control.Bottom)!);
            await SmokeUiProbe.SettleAsync(window);
            check(view.Controls.OfType<Panel>().Count() == 5 && GeminiBox().Controls.OfType<QuotaBalanceBar>().Count() == 2 &&
                antigravity.Controls.OfType<QuotaBalanceBar>().Count() == 2 &&
                antigravity.Controls.OfType<Label>().Any(label => label.Text == "Antigravity") &&
                !view.DetailFor(antigravity).Contains("약 ", StringComparison.Ordinal),
                "Gemini and Antigravity render separate two-row boxes and Antigravity has exact reset detail");
            SmokeTest.RenderAndCheckLayout(window, "antigravity-fifth-box-synthetic.png", reportDirectory);
            int reads = session.Reads;
            var trayRefresh = menu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "상태·한도 새로 고침");
            check(trayRefresh.ToolTipText?.Contains("로그인한 Gemini 앱 사용량", StringComparison.Ordinal) == true,
                "Native tray refresh tooltip includes signed-in Gemini app usage");
            session.ReadPage = () => new(GeminiUsagePage.Url, null);
            // Serialize the three wakes so an earlier pass cannot satisfy the recovery wait.
            var status = context.ProviderMonitor!;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var token = deadline.Token;
            await WaitAsync(() => !status.IsRefreshing, token);
            await RequestStatusPassAsync(status, trayRefresh.PerformClick, token);
            await WaitAsync(() => Gemini().Failure?.Kind == QuotaFailureKind.FormatChanged && !Gemini().IsRefreshing, token);
            check(session.Reads == reads + 1, "Native tray refresh wakes Gemini exactly once");

            await RequestStatusPassAsync(status,
                () => context.OnPowerModeChanged(null, new PowerModeChangedEventArgs(PowerModes.Resume)), token);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini, token);
            check(session.Reads == reads + 1, "Resume does not wake Gemini");
            await RequestStatusPassAsync(status, context.RefreshAfterRecovery, token);
            await monitor.RefreshSourceIfDueAsync(QuotaProvider.Gemini, token);
            check(session.Reads == reads + 1, "The network scheduler's recovery callback does not wake Gemini");
            await ShowStateAsync("format-changed", "형식 변경 · 조회 불가", "형식 변경 · 조회 불가", 0, [false, true, true]);

            session.ReadPage = () => GeminiUsagePageLoad.LoadFailed;
            context.ShowWindow();
            await SmokeUiProbe.SettleAsync(window);
            await WaitAsync(() => !status.IsRefreshing && monitor.Snapshot().All(s => !s.IsRefreshing) &&
                refresh.Enabled && refresh.CanSelect, token);
            token.ThrowIfCancellationRequested();
            int statusClicks = 0;
            void CountClick(object? sender, EventArgs args) => statusClicks++;
            refresh.Click += CountClick;
            try
            {
                window.WithoutAutoHide(() =>
                {
                    refresh.Select();
                    refresh.PerformClick();
                    return true;
                });
            }
            finally { refresh.Click -= CountClick; }
            check(statusClicks == 1, "The reopened status window delivers one native Refresh click");
            await WaitAsync(() => Gemini().Failure?.Kind == QuotaFailureKind.Unreachable && !Gemini().IsRefreshing);
            check(session.Reads == reads + 2, "The native status Refresh button wakes Gemini exactly once");
            await ShowStateAsync("load-failed", "Gemini · 이전 조회값", "한도 조회 실패", 2, [false, true, true]);

            WithMenu(() => items[1].PerformClick());
            check(Gemini().Mode == QuotaSourceMode.Off && session.HasProfile, "Native Off keeps the synthetic profile");
            WithMenu(() => items[2].PerformClick());
            await WaitAsync(() => !session.HasProfile);
            check(Gemini().Mode == QuotaSourceMode.Off && session.ProfileDeletes == 1, "Native logout clears the synthetic profile once");
        }
        finally
        {
            view.HideDetail();
            window.Text = originalTitle;
            if (view.Visible) window.QuotaButton.PerformClick();
        }
    }
}
