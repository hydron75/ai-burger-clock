using System.Globalization;

namespace AiBurgerClock;

// Native smoke for the shared login-state section in the popover's box details: Codex, the Gemini app and Antigravity
// show it, xAI hides it while unknown. The Claude section and its warning are in MacClaudeAuthSmoke. Synthetic states
// only: no CLI, web view or account is used.
internal static class MacQuotaAuthSmoke
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Login state section: " + message);
    }

    internal static string VerifyPanel(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        QuotaState codex, QuotaState claude, QuotaState xai, DateTimeOffset now)
    {
        DateTimeOffset utc = now.ToUniversalTime();
        DateTimeOffset after = utc.AddMinutes(1); // a login result newer than the quota success of the fixtures
        QuotaAuth Auth(QuotaAuthStatus status, string? method = null) => new(status, after, method);
        string checkedLine = "로그인 상태 마지막 확인: " +
            AgentSchedule.ToKst(after).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) + " KST";
        // The whole section as the shared model writes it for a non-Claude source: title, one state line, the check time,
        // and nothing else (no end date) before the polling section.
        string Block(string stateLine) =>
            $"\n\n{QuotaPanelModel.AuthDetailTitle}\n{stateLine}\n{checkedLine}\n\n조회 주기\n";
        static int Count(string text, string phrase) => text.Split(phrase).Length - 1;

        QuotaState Web(QuotaProvider provider, QuotaAuth auth) => new(provider,
            new(provider, provider == QuotaProvider.Gemini
                ? [new(GeminiUsagePage.FiveHourId, "5시간", 40, utc.AddHours(2), 300),
                   new(GeminiUsagePage.WeeklyId, "주간", 12, utc.AddDays(5), 10080)]
                : [new(AntigravityUsagePage.FiveHourId, "5시간", 30, utc.AddHours(3), 300),
                   new(AntigravityUsagePage.WeeklyId, "주간", 55, utc.AddDays(4), 10080)]),
            CheckedAtUtc: utc, LastSuccessfulCheckUtc: utc, NextCheckUtc: utc.AddMinutes(30), ContinuityId: 1,
            HasResultSinceModeChange: true, Auth: auth,
            Presentation: provider == QuotaProvider.Gemini ? QuotaPresentationPolicy.GeminiWeb : QuotaPresentationPolicy.AntigravityWeb);

        double tallest = 0;
        (MacStatusPanel.Layout Layout, string Detail) Show(QuotaProvider box, params QuotaState[] states)
        {
            panel.Update(schedule, providers, states, false, now.AddMinutes(5), "");
            MacStatusPanel.Layout layout = panel.Verify(schedule, providers, states);
            QuotaSectionText section = QuotaPanelModel.Sections(states, now).Single(item => item.Provider == box);
            string detail = panel.QuotaDetail(box);
            Check(detail == section.Detail, $"the {box} box carries a text other than the shared detail.");
            MacDetailTip.Metrics tip = MacDetailTip.Measure(detail);
            Check(Math.Abs((double)tip.Size.Width - MacDetailTip.Width) < 0.5 && tip.PlacedCharacters == tip.Characters,
                $"the {box} tip does not lay out whole at {MacDetailTip.Width}pt (placed {tip.PlacedCharacters} of {tip.Characters}).");
            tallest = Math.Max(tallest, (double)tip.Size.Height);
            return (layout, detail);
        }

        QuotaState gemini = Web(QuotaProvider.Gemini, Auth(QuotaAuthStatus.SignedIn));
        QuotaState antigravity = Web(QuotaProvider.Antigravity, Auth(QuotaAuthStatus.SignedIn));

        // Codex: the verified method, a needed sign-in and an unconfirmed state; the rows and bars do not change.
        Show(QuotaProvider.Codex, codex, claude, gemini, xai);
        int bars = panel.QuotaBarCount;
        string[] lines = panel.QuotaBoxLines(QuotaProvider.Codex);
        foreach (var (auth, stateLine) in new[]
        {
            (Auth(QuotaAuthStatus.SignedIn, "chatgpt"), "로그인 확인(인증 방식: chatgpt)"),
            (Auth(QuotaAuthStatus.SignedOut), "로그인 필요"),
            (Auth(QuotaAuthStatus.Unknown), QuotaPanelModel.AuthUnknownText)
        })
        {
            string detail = Show(QuotaProvider.Codex, codex with { Auth = auth }, claude, gemini, xai).Detail;
            Check(detail.Contains(Block(stateLine), StringComparison.Ordinal), $"the Codex tip lacks the section '{stateLine}'.");
            Check(panel.QuotaBarCount == bars && panel.QuotaBoxLines(QuotaProvider.Codex).SequenceEqual(lines),
                "the Codex box changed with the login state.");
        }

        // The Gemini app alone (Antigravity off): one section in the one-part box.
        string single = Show(QuotaProvider.Gemini, codex, claude, gemini, xai).Detail;
        Check(single.Contains(Block("로그인 확인"), StringComparison.Ordinal) &&
              Count(single, "\n" + QuotaPanelModel.AuthDetailTitle + "\n") == 1, "the Gemini app tip does not carry exactly one section.");

        // With Antigravity on, the box detail is the Gemini app part followed by the Antigravity part: each has its own.
        foreach (var (name, app, other, appLine, otherLine) in new[]
        {
            ("both signed in", gemini, antigravity, "로그인 확인", "로그인 확인"),
            ("Antigravity signed out", gemini, antigravity with { Auth = Auth(QuotaAuthStatus.SignedOut) }, "로그인 확인", "로그인 필요"),
            ("Gemini app unknown", gemini with { Auth = Auth(QuotaAuthStatus.Unknown) }, antigravity, QuotaPanelModel.AuthUnknownText, "로그인 확인")
        })
        {
            string detail = Show(QuotaProvider.Gemini, codex, claude, app, xai, other).Detail;
            int split = detail.IndexOf("\n\nAntigravity 한도", StringComparison.Ordinal);
            Check(split > 0 && Count(detail, "\n" + QuotaPanelModel.AuthDetailTitle + "\n") == 2 &&
                  detail[..split].Contains(Block(appLine), StringComparison.Ordinal) &&
                  detail[split..].Contains(Block(otherLine), StringComparison.Ordinal),
                name + ": the two-part tip does not carry one section per part with its own state.");
        }

        // xAI has no status command: no section without a result or while it is unknown.
        foreach (QuotaAuth? auth in new[] { null, Auth(QuotaAuthStatus.Unknown) })
        {
            string detail = Show(QuotaProvider.Xai, codex, claude, gemini, xai with { Auth = auth }).Detail;
            Check(!detail.Contains(QuotaPanelModel.AuthDetailTitle, StringComparison.Ordinal), "the xAI tip shows a login section without a known state.");
        }

        // The longest tip (both parts) on an on-screen height: capped and scrollable to its end when it is taller.
        MacStatusPanel.Layout shown = Show(QuotaProvider.Gemini, codex, claude, gemini, xai, antigravity).Layout;
        const double ProbeHeight = 600;
        MacDetailTip.OverflowProbe probe = MacDetailTip.Probe(panel.QuotaDetail(QuotaProvider.Gemini), ProbeHeight);
        Check(probe.Overflows == probe.Natural > ProbeHeight && probe.EndOffset + probe.Viewport >= probe.Natural - 0.5,
            $"the end of the two-part tip is not reachable at {ProbeHeight}pt (text {probe.Natural}, viewport {probe.Viewport}, end {probe.EndOffset}).");
        Check(panel.QuotaAreaHeight <= 340.5 && shown.Size.Height <= shown.UsableHeight, "the popover or quota area is too tall.");

        return "login state section (Codex method/needed/unknown with unchanged rows; Gemini app alone once; two-part box one per part; " +
               $"xAI hidden without a known state; tips fit {MacDetailTip.Width}pt whole, two-part tip {probe.Natural:0}pt " +
               $"{(probe.Overflows ? $"scrolls to its end at {ProbeHeight:0}pt" : $"fits {ProbeHeight:0}pt")}, tallest {tallest:0}pt)";
    }
}
