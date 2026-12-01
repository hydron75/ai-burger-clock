namespace AiBurgerClock;

internal static class QuotaAuthTests
{
    internal static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("Quota auth: " + label);
            checks++;
        }

        var now = GeminiUsagePageTests.Now;
        const string chatgpt = "Logged in using ChatGPT";
        const string signedOut = "Not logged in";
        const string notice = "\nAuthentication is checked when you send a request.";
        foreach (var (output, method) in new[]
        {
            (chatgpt, "chatgpt"),
            ("Logged in using workload identity", "workload-identity"),
            ("Logged in using access token", "access-token"),
            ("Logged in using personal access token", "personal-access-token"),
            ("Logged in using Amazon Bedrock API key", "bedrock-api-key"),
            ("Logged in using Amazon Bedrock AWS access keys", "bedrock-access-keys"),
            ("API key configured - ***" + notice, "api-key"),
            ("API key configured - abcdefgh***ijklm" + notice, "api-key")
        })
            Check(CodexAuth.Parse(0, output + "\r\n", now) == new QuotaAuth(QuotaAuthStatus.SignedIn, now, method),
                "the complete recognized response keeps only the allowed method and start time");

        Check(CodexAuth.Parse(1, signedOut, now) == new QuotaAuth(QuotaAuthStatus.SignedOut, now),
            "only the confirmed logout reply and its exit code mean signed out");
        foreach (var (exit, output) in new[]
        {
            (0, signedOut), (1, chatgpt), (2, chatgpt), (1, "Error checking login status"),
            (0, "Unrecognized"), (0, chatgpt + "\nUnexpected second line"),
            (0, "API key configured - abcdefgh***ijklm"), (0, "API key configured - unmasked" + notice)
        })
            Check(CodexAuth.Parse(exit, output, now) == new QuotaAuth(QuotaAuthStatus.Unknown, now),
                "mismatched exit or unrecognized response is unknown");

        var start = AccountQuotaClient.CreateAuthStartInfo(QuotaProvider.Codex, Path.GetFullPath("synthetic-codex"), Path.GetTempPath());
        Check(start.ArgumentList.SequenceEqual(["login", "status"]) && !start.UseShellExecute &&
            start.RedirectStandardInput && start.RedirectStandardError && start.RedirectStandardOutput &&
            AccountQuotaClient.AuthTimeout == TimeSpan.FromSeconds(15),
            "the sole Codex command is login status with captured pipes and a bounded deadline");
        var timedOut = await AccountQuotaClient.RunAuthWithDeadlineAsync(now, TimeSpan.FromMilliseconds(25), default, async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return CodexAuth.Parse(0, chatgpt, now);
        }).WaitAsync(TimeSpan.FromSeconds(5));
        Check(timedOut == new QuotaAuth(QuotaAuthStatus.Unknown, now), "the probe deadline returns no inferred login status");
        Check(new AccountQuotaClient().AuthProbe(QuotaProvider.Xai) is null, "Grok does not register an auth command");

        var clock = now;
        var client = new DualClient();
        using (var monitor = new AccountQuotaMonitor(client, utcNow: () => clock))
        {
            monitor.Start();
            try
            {
                await MonitorTests.WaitUntilAsync(() => client.Codex.Calls == 1 &&
                    monitor.LatestAuth(QuotaProvider.Claude) is not null &&
                    monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Codex)
                        is { LastSuccessfulCheckUtc: not null, IsRefreshing: false });
                Check(monitor.LatestAuth(QuotaProvider.Codex) is null && client.Claude.Calls == 1,
                    "a blocked Codex auth probe holds neither the quota gate nor the Claude probe");
                client.CodexFirst.SetResult(new(QuotaAuthStatus.SignedOut, default));
                await MonitorTests.WaitUntilAsync(() => monitor.LatestAuth(QuotaProvider.Codex)?.Status == QuotaAuthStatus.SignedOut);
                Check(monitor.LatestAuth(QuotaProvider.Codex)?.CheckedAtUtc == now, "Codex timestamps the start, not completion");

                clock = now.AddMinutes(1);
                await monitor.RefreshSourceIfDueAsync(QuotaProvider.Codex);
                await MonitorTests.WaitUntilAsync(() => monitor.LatestAuth(QuotaProvider.Codex)?.Status == QuotaAuthStatus.SignedIn);
                Check(client.Codex.Calls == 2 && client.Claude.Calls == 1, "Codex recovery rechecks only its own recent negative evidence");
                var codex = monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Codex);
                var panel = QuotaPanelModel.Section(codex, clock);
                Check(panel.Detail.Contains("\n로그인 상태\n로그인 확인(인증 방식: chatgpt)\n", StringComparison.Ordinal) &&
                    !panel.Detail.Contains("로그인 종료:", StringComparison.Ordinal), "Codex shows the verified method without an expiry");
                var stale = codex with { Auth = new(QuotaAuthStatus.SignedOut, now) };
                Check(!QuotaPanelModel.Section(stale, clock).Detail.Contains("\n로그인 필요\n", StringComparison.Ordinal),
                    "newer Codex quota success supersedes older signed-out evidence");

                monitor.RequestRefresh();
                await MonitorTests.WaitUntilAsync(() => client.Codex.Calls == 3 && client.Claude.Calls == 2);
                Check(client.Codex.Calls == 3 && client.Claude.Calls == 2, "manual refresh requests both independent probes");
            }
            finally { client.CodexFirst.TrySetCanceled(); await monitor.StopAsync(); }
        }

        var gemini = new GeminiReader();
        var antigravity = new AntigravityUsageTests.Client();
        var readBasedSources = new IQuotaSource[] { new GeminiWebQuotaSource(gemini, null), new CliQuotaSource(QuotaProvider.Antigravity, antigravity, null) };
        foreach (var source in readBasedSources)
        {
            var provider = source.Provider;
            gemini.Page = new(GeminiUsagePage.Url, GeminiUsagePageTests.English);
            antigravity.Failure = null;
            using var monitor = new AccountQuotaMonitor([(source, QuotaSourceMode.Active)], utcNow: () => now, zone: TimeZoneInfo.Utc);
            Check(source.Auth is null && monitor.LatestAuth(provider) is null, "read-based sources do not probe or infer a check before a live response");
            await monitor.RefreshSourceIfDueAsync(provider);
            Check(monitor.LatestAuth(provider) == new QuotaAuth(QuotaAuthStatus.SignedIn, now) &&
                QuotaPanelModel.Section(monitor.Snapshot().Single(), now).Detail.Contains("\n로그인 상태\n로그인 확인\n", StringComparison.Ordinal),
                "a successful quota read confirms login without a method or expiry");

            gemini.Page = new(GeminiUsagePage.Url, null);
            antigravity.Failure = QuotaFailureKind.Unreachable;
            monitor.RequestSourceRefresh(provider);
            await monitor.RefreshSourceIfDueAsync(provider);
            Check(monitor.Snapshot().Single() is { Reading: not null, Auth.Status: QuotaAuthStatus.Unknown } &&
                QuotaPanelModel.Section(monitor.Snapshot().Single(), now).Detail.Contains(QuotaPanelModel.AuthUnknownText, StringComparison.Ordinal),
                "an unrelated quota failure is unknown even with a previous reading");

            gemini.Page = new("https://gemini.google.com/app", null);
            antigravity.Failure = QuotaFailureKind.LoginRequired;
            monitor.RequestSourceRefresh(provider);
            await monitor.RefreshSourceIfDueAsync(provider);
            Check(monitor.LatestAuth(provider) == new QuotaAuth(QuotaAuthStatus.SignedOut, now) &&
                QuotaPanelModel.Section(monitor.Snapshot().Single(), now).Detail.Contains("\n로그인 상태\n로그인 필요\n", StringComparison.Ordinal),
                "read-based login-required result is shown by the common detail");
            if (provider == QuotaProvider.Gemini)
            {
                monitor.SetMode(provider, QuotaSourceMode.Off);
                Check(monitor.LatestAuth(provider) is null, "changing mode clears previous web login evidence");
            }
        }

        var xai = new QuotaState(QuotaProvider.Xai, Auth: new(QuotaAuthStatus.Unknown, now));
        Check(!QuotaPanelModel.Section(xai, now).Detail.Contains(QuotaPanelModel.AuthDetailTitle, StringComparison.Ordinal),
            "unknown Grok auth does not create a detail section");
        var grokRead = new GrokRead();
        using var grok = new AccountQuotaMonitor([(new CliQuotaSource(QuotaProvider.Xai, grokRead, null), QuotaSourceMode.Active)],
            utcNow: () => now);
        foreach (var (failure, status, detail) in new (QuotaFailureKind?, QuotaAuthStatus, string?)[]
        {
            (null, QuotaAuthStatus.SignedIn, "로그인 확인"),
            (QuotaFailureKind.LoginRequired, QuotaAuthStatus.SignedOut, "로그인 필요"),
            (QuotaFailureKind.Rejected, QuotaAuthStatus.Unknown, null),
            (QuotaFailureKind.Timeout, QuotaAuthStatus.Unknown, null)
        })
        {
            grokRead.Failure = failure;
            await grok.RefreshSourceIfDueAsync(QuotaProvider.Xai);
            var state = grok.Snapshot().Single();
            Check(grok.LatestAuth(QuotaProvider.Xai) == new QuotaAuth(status, now), "Grok auth follows the quota read outcome");
            string section = QuotaPanelModel.Section(state, now).Detail;
            Check(detail is null ? !section.Contains("\n로그인 상태\n", StringComparison.Ordinal) :
                section.Contains("\n로그인 상태\n" + detail + "\n", StringComparison.Ordinal),
                "Grok displays the auth section only with known evidence from the read");
        }
        return checks;
    }

    private sealed class GrokRead : IAccountQuotaClient
    {
        internal QuotaFailureKind? Failure;
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) =>
            Failure is { } kind ? Task.FromException<QuotaReading>(new QuotaReadException(kind, "grok.synthetic")) :
                Task.FromResult(QuotaP0Harness.Reading(provider));
    }

    private sealed class DualClient : IAccountQuotaClient
    {
        internal readonly TaskCompletionSource<QuotaAuth> CodexFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Probe Codex { get; }
        internal Probe Claude { get; } = new((_, now, _) => Task.FromResult(new QuotaAuth(QuotaAuthStatus.SignedIn, now, "claude.ai")));

        internal DualClient() => Codex = new((calls, now, token) => calls == 1 ? CodexFirst.Task.WaitAsync(token) :
            Task.FromResult(new QuotaAuth(QuotaAuthStatus.SignedIn, now, "chatgpt")));

        public IQuotaAuthProbe? AuthProbe(QuotaProvider provider) => provider switch
        {
            QuotaProvider.Codex => Codex, QuotaProvider.Claude => Claude, _ => null
        };

        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) =>
            Task.FromResult(QuotaP0Harness.Reading(provider));
    }

    private sealed class Probe(Func<int, DateTimeOffset, CancellationToken, Task<QuotaAuth>> read) : IQuotaAuthProbe
    {
        private int calls;
        internal int Calls => Volatile.Read(ref calls);
        public Task<QuotaAuth> ProbeAsync(DateTimeOffset startedAtUtc, CancellationToken cancellationToken) =>
            read(Interlocked.Increment(ref calls), startedAtUtc, cancellationToken);
    }

    private sealed class GeminiReader : IGeminiUsagePageReader
    {
        internal GeminiUsagePageLoad Page = new(GeminiUsagePage.Url, GeminiUsagePageTests.English);
        public Task<GeminiUsagePageLoad> LoadAsync(string url, string script, CancellationToken token) => Task.FromResult(Page);
    }
}
