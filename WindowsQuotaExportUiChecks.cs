using System.Net;

namespace AiBurgerClock;

// Native message-loop checks with synthetic snapshots and an in-memory vault/HTTP sender.
internal static class WindowsQuotaExportUiChecks
{
    private sealed class Client(WindowsQuotaExportChecks.Clock time) : IAccountQuotaClient
    {
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) =>
            Task.FromResult(provider == QuotaProvider.Antigravity ? AntigravityUsageTests.Reading(time.GetUtcNow()) :
                WindowsQuotaExportChecks.Readings(time.GetUtcNow()).Single(s => s.Provider == provider).Reading!);
    }

    internal static async Task RunAsync(string? reportDirectory)
    {
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("Mobile export UI: " + label);
            Console.WriteLine("PASS: Mobile export " + label);
        }
        static async Task Wait(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Synthetic mobile export UI wait");
                await Task.Delay(10);
            }
        }
        using var fixture = new WindowsQuotaExportChecks.Fixture(false);
        await fixture.Service.Initialization;
        using var context = new TrayApplicationContext(true, fixture.Time.GetUtcNow, enableServices: false,
            usageStore: new UsageStore(Path.Combine(fixture.DirectoryPath, "ui.db")), mobileExportService: fixture.Service,
            notificationSink: _ => throw new InvalidOperationException("Synthetic UI must not submit notifications"));
        context.StopTimerForTest();
        Check(context.MobileExportMenuItem.Text == "모바일 사이트 연동…", "tray entry text");
        context.MobileExportMenuItem.PerformClick();
        using var window = Application.OpenForms.OfType<WindowsQuotaExportWindow>().Single();
        window.Text += " (합성 데이터)";
        await Wait(() => window.SaveButton.Enabled);
        var area = Screen.FromControl(window).WorkingArea;
        var desired = new Size((int)Math.Round(490 * window.DeviceDpi / 96d) + window.Width - window.ClientSize.Width,
            (int)Math.Round(510 * window.DeviceDpi / 96d) + window.Height - window.ClientSize.Height);
        Check(window.Width == Math.Min(desired.Width, area.Width) && window.Height == Math.Min(desired.Height, area.Height),
            "new settings window scales its client size to native DPI within the work area");
        var layout = window.Controls.OfType<TableLayoutPanel>().Single();
        layout.ScrollControlIntoView(window.SaveButton.Parent!);
        Check(layout.ClientRectangle.Contains(layout.RectangleToClient(window.SaveButton.RectangleToScreen(window.SaveButton.ClientRectangle))),
            "Save remains reachable in the scrollable settings area");
        layout.AutoScrollPosition = Point.Empty;
        var credits = layout.Controls.OfType<CheckBox>().Single(box => box.Text.StartsWith("API 크레딧", StringComparison.Ordinal));
        Check(!credits.Checked && !credits.Enabled, "credit sharing defaults off and requires mobile export");
        Check(credits.Width >= credits.PreferredSize.Width && credits.Height >= credits.PreferredSize.Height &&
            credits.Right <= layout.ClientSize.Width, "credit sharing notice fits at native DPI");
        Check(!window.EnabledCheck.Checked && !fixture.Service.Status.Enabled, "setting defaults OFF");
        Check(window.CredentialLabel.Text.Contains("저장됨") && !window.CredentialLabel.Text.Contains(WindowsQuotaExportChecks.Credentials.SyntheticToken), "vault presence does not reveal value");
        Check(window.TokenInput.UseSystemPasswordChar && window.TokenInput.TextLength == 0, "replacement field is masked and never prefilled");
        Check(!window.TestButton.Enabled && fixture.Http.Count == 0 && fixture.Vault.Reads == 0, "opening settings does not send or read token");
        window.SiteInput.Text = "https://quota.example.test";
        Check(!window.TestButton.Enabled, "unsaved address cannot be tested");
        window.SaveButton.PerformClick();
        await Wait(() => window.SaveButton.Enabled);
        Check(!window.TestButton.Enabled && !fixture.Service.Status.Enabled && fixture.Http.Count == 0,
            "unbound address cannot use an existing credential even while OFF");
        window.ReplaceButton.PerformClick();
        Check(window.TokenInput.Visible && window.TokenInput.UseSystemPasswordChar, "explicit token replacement opens masked input");
        const string replacement = "SYNTHETIC-REPLACEMENT-NOT-A-CREDENTIAL";
        window.TokenInput.Text = replacement;
        window.SaveButton.PerformClick();
        await Wait(() => window.TestButton.Enabled && fixture.Vault.Writes == 1);
        Check(fixture.Vault.Value == replacement && window.TokenInput.TextLength == 0, "save replaces only fake vault and clears input");
        Check(!File.ReadAllText(fixture.SettingsPath).Contains(replacement), "saved Windows file excludes token");
        window.TestButton.PerformClick();
        await Wait(() => fixture.Service.Status.LastSuccessUtc is not null);
        await fixture.Service.WaitForIdleAsync();
        Check(fixture.Http.Count == 1 && !fixture.Service.Status.Enabled, "explicit test sends once while leaving setting OFF");
        await Wait(() => window.StatusLabel.Text.Contains("12:00:00 KST"));
        Check(!window.StatusLabel.Text.Contains(replacement) && !window.StatusLabel.Text.Contains("SYNTHETIC-PRIVATE"), "status has generalized metadata only");
        window.EnabledCheck.Checked = true;
        Check(credits.Enabled && !credits.Checked, "enabling mobile export still requires separate credit consent");
        credits.Checked = true;
        window.SaveButton.PerformClick();
        await Wait(() => window.TestButton.Enabled && fixture.Service.Status.Enabled);
        Check(fixture.Service.Status.CreditsEnabled && credits.Checked, "explicit credit opt-in saved");
        Check(fixture.Http.Count == 1, "enabling does not add a startup/configuration transmission");

        var server = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Http.Reply = (_, cancellation) => server.Task.WaitAsync(cancellation);
        fixture.Service.Completed(fixture.States);
        await Wait(() => fixture.Http.Count == 2);
        using var heartbeat = new System.Windows.Forms.Timer { Interval = 20 };
        var uiAlive = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        heartbeat.Tick += (_, _) => { heartbeat.Stop(); uiAlive.TrySetResult(); };
        heartbeat.Start();
        await uiAlive.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(!server.Task.IsCompleted && fixture.Service.Status.Sending, "UI timer continues while HTTPS response is held");
        using (var monitor = new AccountQuotaMonitor(new Client(fixture.Time), utcNow: fixture.Time.GetUtcNow))
        using (var bridge = new WindowsQuotaExportBridge(monitor, fixture.Service.Completed))
        {
            await Task.WhenAll(QuotaProviders.Boxes.Select(p => monitor.RefreshSourceIfDueAsync(p))).WaitAsync(TimeSpan.FromSeconds(5));
            Check(monitor.Snapshot().All(s => !s.IsRefreshing &&
                (QuotaNames.HasCliRoute(s.Provider) ? s.LastSuccessfulCheckUtc is not null : s.Reading is null && s.LastSuccessfulCheckUtc is null && s.NextCheckUtc is null)) && !server.Task.IsCompleted,
                "enabled Provider reads finish while export server is slow and Gemini remains unavailable");
        }
        server.SetResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await fixture.Service.WaitForIdleAsync();
        await Wait(() => window.StatusLabel.Text.Contains("12:00:30 KST") && window.StatusLabel.Text.Contains("서버 일시 오류"));
        Check(fixture.Service.Status.RetryAtUtc == fixture.Time.GetUtcNow().AddSeconds(30), "retry time and generalized failure shown");
        if (reportDirectory is not null)
        {
            Directory.CreateDirectory(reportDirectory);
            using var image = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(reportDirectory, "mobile-sites-settings-synthetic.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        fixture.Http.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        fixture.Time.Advance(TimeSpan.FromSeconds(30)); fixture.Service.Tick();
        await fixture.Service.WaitForIdleAsync();
        Check(fixture.Http.Count == 3 && fixture.Service.Status.RetryAtUtc is null, "retry sends latest coalesced snapshot once");
        window.EnabledCheck.Checked = false; window.SaveButton.PerformClick();
        await Wait(() => window.TestButton.Enabled && !fixture.Service.Status.Enabled);
        Check(!credits.Checked && !credits.Enabled && !fixture.Service.Status.CreditsEnabled, "master off clears credit consent");
        fixture.Time.Advance(TimeSpan.FromHours(2)); fixture.Service.Tick(); fixture.Service.Completed(fixture.States);
        await fixture.Service.WaitForIdleAsync();
        Check(fixture.Http.Count == 3, "disabled UI setting stops automatic completion and heartbeat sends");
        Check(fixture.Vault.Writes == 1 && fixture.Http.Requests.All(r => r.Uri.Host == "quota.example.test"), "only fake vault and HTTP used; zero operating registration/site calls");
        window.Close();
        await CheckExitDuringSaveAsync(Check);
    }

    private static async Task CheckExitDuringSaveAsync(Action<bool, string> check)
    {
        using var fixture = new WindowsQuotaExportChecks.Fixture();
        await fixture.Service.Initialization;
        var delayed = new WindowsQuotaExportChecks.DelayedSettings(fixture.Store);
        using var service = new WindowsQuotaExportService(delayed, fixture.Vault,
            new WindowsQuotaExportTransport(fixture.Vault, fixture.Http), () => fixture.States, "0.0.0-synthetic", fixture.Time);
        await service.Initialization;
        using var tray = new TrayApplicationContext(true, fixture.Time.GetUtcNow, enableServices: false,
            usageStore: new UsageStore(Path.Combine(fixture.DirectoryPath, "exit.db")), mobileExportService: service,
            notificationSink: _ => throw new InvalidOperationException("Unexpected notification"));
        tray.StopTimerForTest();
        await tray.Initialization;
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int exits = 0;
        tray.ThreadExit += (_, _) => { exits++; exited.TrySetResult(); };
        var save = service.SaveAsync(false, "https://quota.example.test", null);
        try
        {
            await delayed.Writing.Task.WaitAsync(TimeSpan.FromSeconds(5));
            tray.ExitApplication();
            await Task.Yield();
            check(exits == 0 && !save.IsCompleted, "tray exit waits for the pending OFF save");
        }
        finally { delayed.Release.TrySetResult(); }
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(5));
        check(exits == 1 && await save && !new WindowsQuotaExportSettingsStore(fixture.SettingsPath).Load().Enabled &&
            fixture.Http.Count == 0, "tray exits once after persisting OFF without a network request");
    }
}
