using System.Globalization;

namespace AiBurgerClock;

// Native smoke for the shared login-state section in the popover's box details: Codex, the Gemini app, Antigravity and
// xAI show it, each in its own box; xAI hides it while unknown (it has no status command: only a quota read tells).
// The Claude section and its warning are in MacClaudeAuthSmoke. Synthetic states and a synthetic query client only: no
// CLI, web view or account is used.
internal static class MacQuotaAuthSmoke
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Login state section: " + message);
    }

    // Answers the real shared monitor in place of the Grok CLI.
    private sealed class XaiAnswers(DateTimeOffset utc) : IAccountQuotaClient
    {
        internal Exception? Failure;
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) => Failure is { } failure
            ? Task.FromException<QuotaReading>(failure)
            : Task.FromResult(MacXaiQuotaSmoke.Reading(utc, 37).Reading!);
    }

    internal static async Task<string> VerifyPanelAsync(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        QuotaState codex, QuotaState claude, QuotaState xai, DateTimeOffset now)
    {
        DateTimeOffset utc = now.ToUniversalTime();
        DateTimeOffset after = utc.AddMinutes(1); // a login result newer than the quota success of the fixtures
        QuotaAuth Auth(QuotaAuthStatus status, string? method = null) => new(status, after, method);
        static string CheckedLine(DateTimeOffset at) => "로그인 상태 마지막 확인: " +
            AgentSchedule.ToKst(at).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) + " KST";
        // The whole section as the shared model writes it for a non-Claude source: title, one state line, the check time,
        // and nothing else (no end date) before the polling section.
        static string Block(string stateLine, DateTimeOffset at) =>
            $"\n\n{QuotaPanelModel.AuthDetailTitle}\n{stateLine}\n{CheckedLine(at)}\n\n조회 주기\n";
        static int Sections(string text) => text.Split("\n" + QuotaPanelModel.AuthDetailTitle + "\n").Length - 1;

        QuotaState[] web = MacAntigravitySmoke.FiveBoxes(codex, claude, xai, now);
        QuotaState gemini = web[2] with { Auth = Auth(QuotaAuthStatus.SignedIn) };
        QuotaState antigravity = web[4] with { Auth = Auth(QuotaAuthStatus.SignedIn) };

        double tallest = 0;
        // Draws the five boxes and returns the details of all of them, each equal to the shared one and laid out whole.
        Dictionary<QuotaProvider, string> Show(QuotaState first, QuotaState app, QuotaState grok, QuotaState other)
        {
            QuotaState[] states = [first, claude, app, grok, other];
            panel.Update(schedule, providers, states, false, now.AddMinutes(5), "");
            MacStatusPanel.Layout layout = panel.Verify(schedule, providers, states);
            Check(panel.QuotaAreaHeight <= MacStatusPanel.MaximumQuotaHeight + 0.5 && layout.Size.Height <= layout.UsableHeight, "the popover or quota area is too tall.");
            var details = new Dictionary<QuotaProvider, string>();
            foreach (QuotaSectionText section in QuotaPanelModel.Sections(states, now))
            {
                string detail = details[section.Provider] = panel.QuotaDetail(section.Provider);
                Check(detail == section.Detail, $"the {section.Provider} box carries a text other than the shared detail.");
                MacDetailTip.Metrics tip = MacDetailTip.Measure(detail);
                Check(Math.Abs((double)tip.Size.Width - MacDetailTip.Width) < 0.5 && tip.PlacedCharacters == tip.Characters,
                    $"the {section.Provider} tip does not lay out whole at {MacDetailTip.Width}pt (placed {tip.PlacedCharacters} of {tip.Characters}).");
                tallest = Math.Max(tallest, (double)tip.Size.Height);
            }
            return details;
        }

        // Codex: the verified method, a needed sign-in and an unconfirmed state; the rows and bars do not change.
        Show(codex, gemini, xai, antigravity);
        int bars = panel.QuotaBarCount;
        string[] lines = panel.QuotaBoxLines(QuotaProvider.Codex);
        foreach (var (auth, stateLine) in new[]
        {
            (Auth(QuotaAuthStatus.SignedIn, "chatgpt"), "로그인 확인(인증 방식: chatgpt)"),
            (Auth(QuotaAuthStatus.SignedOut), "로그인 필요"),
            (Auth(QuotaAuthStatus.Unknown), QuotaPanelModel.AuthUnknownText)
        })
        {
            string detail = Show(codex with { Auth = auth }, gemini, xai, antigravity)[QuotaProvider.Codex];
            Check(detail.Contains(Block(stateLine, after), StringComparison.Ordinal), $"the Codex tip lacks the section '{stateLine}'.");
            Check(panel.QuotaBarCount == bars && panel.QuotaBoxLines(QuotaProvider.Codex).SequenceEqual(lines),
                "the Codex box changed with the login state.");
        }

        // The Gemini app and Antigravity boxes each carry exactly one section with their own state.
        foreach (var (name, app, other, appLine, otherLine) in new[]
        {
            ("both signed in", gemini, antigravity, "로그인 확인", "로그인 확인"),
            ("Antigravity signed out", gemini, antigravity with { Auth = Auth(QuotaAuthStatus.SignedOut) }, "로그인 확인", "로그인 필요"),
            ("Gemini app unknown", gemini with { Auth = Auth(QuotaAuthStatus.Unknown) }, antigravity, QuotaPanelModel.AuthUnknownText, "로그인 확인")
        })
        {
            var details = Show(codex, app, xai, other);
            foreach (var (provider, stateLine) in new[] { (QuotaProvider.Gemini, appLine), (QuotaProvider.Antigravity, otherLine) })
                Check(Sections(details[provider]) == 1 && details[provider].Contains(Block(stateLine, after), StringComparison.Ordinal),
                    $"{name}: the {provider} tip does not carry exactly one section with its own state.");
        }

        // xAI has no status command: no section without a result or while it is unknown.
        foreach (QuotaAuth? auth in new[] { null, Auth(QuotaAuthStatus.Unknown) })
            Check(Sections(Show(codex, gemini, xai with { Auth = auth }, antigravity)[QuotaProvider.Xai]) == 0,
                "the xAI tip shows a login section without a known state.");

        // The same box fed by the real shared monitor: its state comes from the quota read alone.
        var answers = new XaiAnswers(utc);
        using (var monitor = new AccountQuotaMonitor([(new CliQuotaSource(QuotaProvider.Xai, answers, null), QuotaSourceMode.Active)],
                   utcNow: () => utc))
        {
            Check(Sections(Show(codex, gemini, monitor.Snapshot().Single(), antigravity)[QuotaProvider.Xai]) == 0,
                "the xAI tip shows a login section before any read.");
            foreach (var (name, failure, stateLine) in new (string, Exception?, string?)[]
            {
                ("successful read", null, "로그인 확인"),
                ("sign-in needed", new QuotaReadException(QuotaFailureKind.LoginRequired, "synthetic"), "로그인 필요"),
                ("rejected", new QuotaReadException(QuotaFailureKind.Rejected, "synthetic"), null),
                ("successful read again", null, "로그인 확인"),
                ("time-out", new TimeoutException("synthetic"), null)
            })
            {
                answers.Failure = failure;
                await monitor.RefreshSourceIfDueAsync(QuotaProvider.Xai);
                string detail = Show(codex, gemini, monitor.Snapshot().Single(), antigravity)[QuotaProvider.Xai];
                Check(stateLine is null ? Sections(detail) == 0 : Sections(detail) == 1 && detail.Contains(Block(stateLine, utc), StringComparison.Ordinal),
                    $"after a {name} the xAI tip {(stateLine is null ? "still shows a login section" : $"lacks the section '{stateLine}'")}.");
            }
        }

        return "login state section (Codex method/needed/unknown with unchanged rows; Gemini app and Antigravity boxes one each; xAI hidden without a known state; " +
               "xAI through the shared monitor: success shows it as signed in, sign-in needed shows that, rejected and time-out hide it; " +
               $"tips fit {MacDetailTip.Width}pt whole, tallest {tallest:0}pt)";
    }
}
