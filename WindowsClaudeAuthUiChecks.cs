namespace AiBurgerClock;

internal static class WindowsClaudeAuthUiChecks
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-claude-auth-ui-").FullName;
        try
        {
            var now = new DateTimeOffset(2030, 7, 12, 3, 0, 0, TimeSpan.Zero);
            var expiry = now.AddDays(7);
            var store = new UsageStore(Path.Combine(directory, "synthetic.db"));
            using var status = new HttpClient(new TestStatusHttpHandler());
            var requests = new List<WindowsNotificationRequest>();
            var client = new FakeClient(now, expiry);
            long notificationMs = 0;
            using var context = new TrayApplicationContext(true, () => now, usageStore: store, statusHttpClient: status,
                accountQuotaClient: client, notificationMilliseconds: () => notificationMs,
                notificationSink: requests.Add, geminiSession: new WindowsGeminiWebChecks.FakeSession());
            var quotas = context.QuotaMonitor!;
            try
            {
                await context.Initialization;
                await MonitorTests.WaitUntilAsync(() => quotas.LatestAuth(QuotaProvider.Claude) is not null);
                var item = context.TrayIcon.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == ClaudeAuth.MenuLabel);
                context.RefreshStatus(false);
                var box = context.StatusWindow.QuotaView.Controls["ClaudeQuotaBox"]!;
                check(box.Controls.OfType<Label>().Any(label => label.Text == ClaudeAuth.ExpiringText),
                    "Claude warning line is visible even with OS alerts turned off");
                check(!item.Checked && !requests.Any(request => request.Kind == WindowsQuotaNotificationKind.ClaudeAuthExpiry),
                    "Claude warning menu defaults off and submits nothing");

                item.PerformClick();
                await MonitorTests.WaitUntilAsync(() => item.Checked);
                notificationMs += 30000;
                context.RefreshStatus(false);
                await MonitorTests.WaitUntilAsync(() => requests.Any(request => request.Kind == WindowsQuotaNotificationKind.ClaudeAuthExpiry));
                context.RefreshStatus(false);
                var alert = requests.Single(request => request.Kind == WindowsQuotaNotificationKind.ClaudeAuthExpiry);
                check(alert.Provider == WindowsNotificationProvider.Claude && alert.Body == ClaudeAuth.ExpiringText,
                    "Claude warning submits one account-free message through the fake transport");
                check(await store.ReadClaudeAuthWarningAsync() == (true, expiry), "the sent cycle is persisted across process restart");

                await MonitorTests.WaitUntilAsync(() => quotas.Snapshot().Any(row => row.Provider == QuotaProvider.Claude &&
                    row.LastSuccessfulCheckUtc is not null && !row.IsRefreshing));
                var refreshedQuota = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                quotas.Succeeded += observation =>
                {
                    if (observation.Provider == QuotaProvider.Claude) refreshedQuota.TrySetResult();
                };
                ToolStripMenuItem refresh = context.TrayIcon.ContextMenuStrip.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "상태·한도 새로 고침");
                refresh.PerformClick();
                await MonitorTests.WaitUntilAsync(() => client.AuthCalls == 2);
                // Finish the simultaneous quota read before moving the fixture clock to expiry.
                await refreshedQuota.Task.WaitAsync(TimeSpan.FromSeconds(5));
                check(client.AuthCalls == 2, "the native tray Refresh rechecks Claude login within 15 minutes");

                now = expiry;
                context.RefreshStatus(false);
                var expiredBox = context.StatusWindow.QuotaView.Controls["ClaudeQuotaBox"]!;
                check(expiredBox.Controls.OfType<Label>().Any(label => label.Text == ClaudeAuth.LoginRequiredText),
                    "the Claude card switches from warning to login required at the upper bound");
            }
            finally { await quotas.StopAsync(); }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class FakeClient(DateTimeOffset now, DateTimeOffset expiry) : IAccountQuotaClient, IQuotaAuthProbe
    {
        private readonly TestAccountQuotaClient quotas = new(() => now);
        private int authCalls;
        internal int AuthCalls => Volatile.Read(ref authCalls);
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) =>
            quotas.ReadAsync(provider, cancellationToken);
        public IQuotaAuthProbe? AuthProbe(QuotaProvider provider) => provider == QuotaProvider.Claude ? this : null;

        public Task<QuotaAuth> ProbeAsync(DateTimeOffset startedAtUtc, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref authCalls);
            return Task.FromResult(new QuotaAuth(QuotaAuthStatus.SignedIn, startedAtUtc, "claude.ai", expiry));
        }
    }
}
