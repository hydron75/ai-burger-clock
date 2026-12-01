using System.Diagnostics;
using System.Globalization;
using AppKit;
using CoreGraphics;

namespace AiBurgerClock;

// Native smoke for Antigravity quotas through the official CLI (P5) and their box. Synthetic values only: a stand-in shell
// script in a temporary folder prints made-up ratios and reset times. The installed agy is never run and no account or
// network is used.
//   1. the CLI search paths and the real shared client, source and monitor against the stand-in script: start-up read,
//      manual Refresh, sign-in needed, a hung command, a missing command, no window created, no child process left,
//   2. the separate Antigravity box (fourth, above xAI) in its states, independent of the Gemini app box.
internal static class MacAntigravitySmoke
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Antigravity: " + message);
    }

    // Passes only the Antigravity query on to the real client, so no other CLI can be started from here.
    private sealed class OnlyAntigravity(AccountQuotaClient client) : IAccountQuotaClient
    {
        public Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken) =>
            provider == QuotaProvider.Antigravity ? client.ReadAsync(provider, cancellationToken)
                : throw new InvalidOperationException("synthetic: only Antigravity is expected");
    }

    private static string Json(DateTimeOffset fiveHourReset, double fiveHourLeft, DateTimeOffset weeklyReset, double weeklyLeft)
    {
        static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
        return "{\"status\":\"SUCCESS\",\"num_turns\":0," +
               "\"usage\":{\"input_tokens\":0,\"output_tokens\":0,\"thinking_tokens\":0,\"cache_read_tokens\":0,\"total_tokens\":0}," +
               "\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[{\"name\":\"Gemini Models\",\"buckets\":[" +
               $"{{\"id\":\"gemini-weekly\",\"window\":\"weekly\",\"remaining_fraction\":{Number(weeklyLeft)},\"reset_time\":\"{Time(weeklyReset)}\"}}," +
               $"{{\"id\":\"gemini-5h\",\"window\":\"5h\",\"remaining_fraction\":{Number(fiveHourLeft)},\"reset_time\":\"{Time(fiveHourReset)}\"}}" +
               "]}]}}}\n";
    }

    private static void Script(string path, string body)
    {
        File.WriteAllText(path, "#!/bin/sh\n" + body);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static bool Running(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    // Polls on the main thread; 'sample' also runs on every pass.
    private static async Task<bool> Until(Func<bool> condition, Action? sample = null)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            sample?.Invoke();
            if (condition()) return true;
            if (DateTime.UtcNow >= end) return false;
            await Task.Delay(50);
        }
    }

    private static nint[] AppWindows()
    {
        var handles = new List<nint>();
        foreach (NSWindow window in NSApplication.SharedApplication.DangerousWindows) handles.Add(window.Handle);
        return handles.ToArray();
    }

    internal static async Task<string> VerifyCliAsync(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        QuotaState codex, QuotaState claude, QuotaState xai, DateTimeOffset now)
    {
        // A Finder-launched app has only the system directories in PATH; the official install folder is still searched.
        string[] found = MacCliPaths.Candidates(QuotaProvider.Antigravity, ["/usr/bin", "/bin", "/usr/sbin", "/sbin"],
            "/Users/synthetic", "/").ToArray();
        Check(found.SequenceEqual(["/usr/bin/agy", "/bin/agy", "/usr/sbin/agy", "/sbin/agy",
            "/Users/synthetic/.local/bin/agy", "/opt/homebrew/bin/agy", "/usr/local/bin/agy"]),
            "the CLI search paths are [" + string.Join(", ", found) + "].");

        string directory = Path.Combine(Path.GetTempPath(), "antigravity-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string command = Path.Combine(directory, "agy");
            string At(string name) => Path.Combine(directory, name);
            // Records how it was started; "signin" switches it to the sign-in diagnostic.
            Script(command,
                "d=$(dirname \"$0\")\necho $$ >> \"$d/pids\"\nprintf '%s\\n' \"$@\" > \"$d/args\"\n" +
                "if read -r line; then : > \"$d/input\"; fi\n" +
                "if [ -f \"$d/signin\" ]; then echo 'Error: authentication required' >&2; exit 1; fi\n" +
                "cat \"$d/answer.json\"\n");
            DateTimeOffset utc = DateTimeOffset.UtcNow;
            DateTimeOffset fiveHourReset = DateTimeOffset.FromUnixTimeSeconds(utc.AddHours(3).ToUnixTimeSeconds());
            DateTimeOffset weeklyReset = DateTimeOffset.FromUnixTimeSeconds(utc.AddDays(4).ToUnixTimeSeconds());
            File.WriteAllText(At("answer.json"), Json(fiveHourReset, 0.7, weeklyReset, 0.45));

            var client = new OnlyAntigravity(new AccountQuotaClient(workingDirectory: At("work"), agyExecutable: command));
            var store = new UsageStore(At("burgerclock.db"));
            // The Gemini reader is registered but off; its main-thread dispatch throws, so no web view can be created.
            var gemini = new MacGeminiUsageReader(_ => throw new InvalidOperationException("synthetic: no read is expected"));
            using var monitor = new AccountQuotaMonitor(AccountQuotaMonitor.CreateSources(client, store, gemini, false)
                .Where(item => item.Source.Provider is QuotaProvider.Gemini or QuotaProvider.Antigravity), store);
            QuotaState State() => monitor.Snapshot().Single(state => state.Provider == QuotaProvider.Antigravity);
            Check(State() is { Mode: QuotaSourceMode.Active, Reading: null }, "the source is not on from the start without any setting.");
            // Windows that appear while the reads run (looked for on every poll and once at the end).
            nint[] windows = AppWindows();
            var added = new HashSet<nint>();
            void Watch() => added.UnionWith(AppWindows().Except(windows));
            QuotaState[] Boxes() => [codex, claude, xai, State()];
            void Draw()
            {
                QuotaState[] states = Boxes();
                panel.Update(schedule, providers, states, false, now.AddMinutes(5), "");
                panel.Verify(schedule, providers, states);
            }
            Draw();
            int waitingBars = panel.QuotaBarCount;

            // Start-up reads by itself; the next read is 30 minutes later.
            monitor.Start();
            Check(await Until(() => State() is { Reading: not null, IsRefreshing: false }, Watch), "start-up did not read through the CLI.");
            QuotaState first = State();
            Check(first.Failure is null && AntigravityUsageCli.IsReading(first.Reading!) &&
                  first.Reading!.Windows.Select(window => window.Id).SequenceEqual([AntigravityUsageCli.FiveHourId, AntigravityUsageCli.WeeklyId]) &&
                  first.Reading.Windows.Select(window => Math.Round(window.UsedPercent, 6)).SequenceEqual([30, 55]) &&
                  first.Reading.Windows.Select(window => window.ResetsAtUtc).SequenceEqual([fiveHourReset, weeklyReset]) &&
                  first.NextCheckUtc is { } due && Math.Abs((due - first.LastSuccessfulCheckUtc!.Value).TotalMinutes - 30) < 0.1,
                "the reading, its row IDs, exact resets or the 30-minute schedule are wrong.");
            Check(File.ReadAllLines(At("args")).SequenceEqual(["-p", "/usage", "--output-format", "json", "--print-timeout", "20s"]) &&
                  !File.Exists(At("input")), "the command line is wrong or the command was given input.");
            Draw();
            QuotaSectionText section = QuotaPanelModel.Sections(Boxes(), DateTimeOffset.UtcNow).Single(item => item.Provider == QuotaProvider.Antigravity);
            Check(panel.QuotaRowIds(QuotaProvider.Antigravity).SequenceEqual([AntigravityUsageCli.FiveHourId, AntigravityUsageCli.WeeklyId]) &&
                  panel.QuotaRowText(QuotaProvider.Antigravity, AntigravityUsageCli.FiveHourId).StartsWith("5시간  30% 사용 · ", StringComparison.Ordinal) &&
                  panel.QuotaRowText(QuotaProvider.Antigravity, AntigravityUsageCli.WeeklyId).StartsWith("주간  55% 사용 · ", StringComparison.Ordinal) &&
                  panel.QuotaBarCount == waitingBars + 2, "the box does not show the 5-hour and weekly rows with bars.");
            // The reset time itself is exact (to the second) and not marked as an estimate; the row countdown is the shared one.
            string Exact(string label, DateTimeOffset at) =>
                $"\n{label}: {AgentSchedule.ToKst(at).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} KST\n";
            Check(section.Detail.Contains(Exact("5시간", fiveHourReset), StringComparison.Ordinal) &&
                  section.Detail.Contains(Exact("주간", weeklyReset), StringComparison.Ordinal) &&
                  !section.Detail.Contains("약 20", StringComparison.Ordinal) &&
                  section.Rows.All(row => row.Text.EndsWith(DisplayFormatting.CompactResetCountdown(
                      row.WindowId == AntigravityUsageCli.FiveHourId ? fiveHourReset : weeklyReset, DateTimeOffset.UtcNow,
                      row.WindowId == AntigravityUsageCli.FiveHourId ? 300 : 10080), StringComparison.Ordinal)),
                "the reset times are not shown exactly.");

            // Manual Refresh, as the host requests it, reads again.
            File.WriteAllText(At("answer.json"), Json(fiveHourReset, 0.2, weeklyReset, 0.4));
            MacApplication.RequestManualSourceRefresh(monitor);
            Check(await Until(() => State() is { IsRefreshing: false, Reading: { } reading } && Math.Round(reading.Windows[0].UsedPercent, 6) == 80, Watch),
                "manual Refresh did not read again.");

            // Sign-in needed stops the schedule; manual Refresh asks again and recovers.
            File.WriteAllText(At("signin"), "");
            MacApplication.RequestManualSourceRefresh(monitor);
            Check(await Until(() => State() is { IsRefreshing: false, Failure.Kind: QuotaFailureKind.LoginRequired }, Watch), "sign-in needed was not reported.");
            Check(State() is { Reading: null, NextCheckUtc: null }, "sign-in needed kept the values or a next check.");
            Draw();
            string signIn = QuotaPanelModel.FailureMessage(QuotaProvider.Antigravity, QuotaFailureKind.LoginRequired);
            Check(panel.QuotaRowText(QuotaProvider.Antigravity, "") == signIn && panel.QuotaRowTextFits(QuotaProvider.Antigravity, "") &&
                  panel.QuotaBarCount == waitingBars, "the sign-in notice is missing or cut off.");
            File.Delete(At("signin"));
            MacApplication.RequestManualSourceRefresh(monitor);
            Check(await Until(() => State() is { IsRefreshing: false, Reading: not null, Failure: null }, Watch), "manual Refresh did not recover after sign-in.");

            // No window was created by any read, and every started command is gone.
            Watch();
            Check(added.Count == 0, $"{added.Count} app window(s) appeared while the reads ran.");
            await monitor.StopAsync();
            int[] started = File.ReadAllLines(At("pids")).Select(line => int.Parse(line, CultureInfo.InvariantCulture)).ToArray();
            Check(started.Length == 4 && !started.Any(Running), $"{started.Count(Running)} of {started.Length} commands are still running.");

            // A command that hangs with a child of its own: time-out, and both processes are ended.
            string hung = At("agy-hung");
            Script(hung, "d=$(dirname \"$0\")\nsleep 30 &\necho $! > \"$d/hung-child\"\necho $$ > \"$d/hung\"\nwait\n");
            async Task<QuotaFailure?> Read(string executable)
            {
                try
                {
                    await new AccountQuotaClient(workingDirectory: At("work"), timeout: TimeSpan.FromSeconds(2), agyExecutable: executable)
                        .ReadAsync(QuotaProvider.Antigravity, CancellationToken.None);
                    return null;
                }
                catch (QuotaReadException error) { return error.Failure; }
            }
            Check((await Read(hung))?.Kind == QuotaFailureKind.Timeout, "a hung command was not a time-out.");
            int[] hanging = new[] { "hung", "hung-child" }
                .Select(name => int.Parse(File.ReadAllText(At(name)).Trim(), CultureInfo.InvariantCulture)).ToArray();
            Check(await Until(() => !hanging.Any(Running)), "a process of the timed-out command is still running.");
            Check((await Read(At("agy-missing")))?.Kind == QuotaFailureKind.NotInstalled, "a missing command was not reported as not installed.");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
        }
        return "Antigravity CLI (stand-in script, real shared client/source/monitor: ~/.local/bin searched with a Finder PATH; on from the start; exact arguments, no input; " +
               "two rows with the shared IDs and exact reset times; 30 min; host manual Refresh; sign-in needed stops and recovers; no app window created; " +
               "no process left, hung command and its child ended; missing command = not installed)";
    }

    internal static QuotaReading Reading(DateTimeOffset utc) => new(QuotaProvider.Antigravity,
    [
        new(AntigravityUsageCli.FiveHourId, "5시간", 30, utc.ToUniversalTime().AddHours(3), 300),
        new(AntigravityUsageCli.WeeklyId, "주간", 55, utc.ToUniversalTime().AddDays(4), 10080)
    ]);

    private static QuotaReading GeminiReading(DateTimeOffset utc) => new(QuotaProvider.Gemini,
    [
        new(GeminiUsagePage.FiveHourId, "5시간", 40, utc.AddHours(2), 300),
        new(GeminiUsagePage.WeeklyId, "주간", 12, utc.AddDays(5), 10080)
    ]);

    private static QuotaState Result(QuotaProvider provider, DateTimeOffset utc, QuotaReading? reading, QuotaFailure? failure = null) =>
        new(provider, reading, CheckedAtUtc: utc.AddMinutes(-2), LastSuccessfulCheckUtc: reading is null ? null : utc.AddMinutes(-2),
            NextCheckUtc: utc.AddMinutes(13), ContinuityId: 1, Failure: failure, HasResultSinceModeChange: true,
            Presentation: provider == QuotaProvider.Gemini ? QuotaPresentationPolicy.GeminiWeb : QuotaPresentationPolicy.AntigravityCli);

    // The Antigravity box before its first read: one muted placeholder row.
    internal static QuotaState Waiting() => new(QuotaProvider.Antigravity, ContinuityId: 1,
        Presentation: QuotaPresentationPolicy.AntigravityCli);

    // The Antigravity box holding a synthetic reading.
    internal static QuotaState On(DateTimeOffset now) =>
        Result(QuotaProvider.Antigravity, now.ToUniversalTime(), Reading(now.ToUniversalTime()));

    // The five states in the monitor's snapshot order (the panel arranges them in the shared box order), with both Google
    // boxes holding a synthetic reading: the most rows and bars.
    internal static QuotaState[] FiveBoxes(QuotaState codex, QuotaState claude, QuotaState xai, DateTimeOffset now) =>
        [codex, claude, Result(QuotaProvider.Gemini, now.ToUniversalTime(), GeminiReading(now.ToUniversalTime())), xai, On(now)];

    internal static string VerifyPanel(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        QuotaState codex, QuotaState claude, QuotaState xai, DateTimeOffset now)
    {
        DateTimeOffset utc = now.ToUniversalTime();
        QuotaFailure signIn = new(QuotaFailureKind.LoginRequired, "synthetic");
        QuotaState gemini = Result(QuotaProvider.Gemini, utc, GeminiReading(utc));
        QuotaState antigravity = On(now);

        // The box order on screen, top to bottom, written out: the states are passed in another order (xAI before Antigravity).
        QuotaProvider[] onScreen = [QuotaProvider.Codex, QuotaProvider.Claude, QuotaProvider.Gemini, QuotaProvider.Antigravity, QuotaProvider.Xai];

        // Draws the five boxes and compares both Google boxes' painted lines with the shared sections, top to bottom.
        (MacStatusPanel.Layout Layout, QuotaSectionText Gemini, QuotaSectionText Antigravity) Show(QuotaState app, QuotaState other)
        {
            QuotaState[] states = [codex, claude, app, xai, other];
            panel.Update(schedule, providers, states, false, now.AddMinutes(5), "");
            // Verify also checks the stacked boxes against the shared sections, each box's rows, bars and single detail.
            var layout = panel.Verify(schedule, providers, states);
            IReadOnlyList<QuotaSectionText> sections = QuotaPanelModel.Sections(states, now);
            var stack = (NSStackView)panel.QuotaBoxView(QuotaProvider.Codex).Superview!;
            Check(panel.QuotaBoxCount == 5 && sections.Select(item => item.Provider).SequenceEqual(onScreen) &&
                  stack.ArrangedSubviews.SequenceEqual(onScreen.Select(panel.QuotaBoxView)),
                $"expected the five boxes in the order {string.Join(", ", onScreen)}, found {panel.QuotaBoxCount}.");
            foreach (QuotaSectionText section in sections.Where(item => item.Provider is QuotaProvider.Gemini or QuotaProvider.Antigravity))
            {
                var expected = new List<string> { section.Heading.Text };
                if (section.Scope is { } scope) expected.Add(scope.Text);
                foreach (QuotaLine row in section.Rows)
                {
                    expected.Add(row.Text);
                    if (row.UsedPercent is not null) expected.Add("(bar)");
                    else Check(panel.QuotaRowTextFits(section.Provider, row.WindowId), $"the {section.Provider} notice '{row.Text}' is cut off.");
                }
                if (section.Metadata.Text.Length > 0) expected.Add(section.Metadata.Text);
                string[] lines = panel.QuotaBoxLines(section.Provider);
                Check(lines.SequenceEqual(expected),
                    $"the {section.Provider} box lines are [{string.Join(" | ", lines)}], expected [{string.Join(" | ", expected)}].");
                Check(panel.QuotaDetail(section.Provider) == section.Detail,
                    $"the {section.Provider} box carries a text other than the shared detail.");
                MacDetailTip.Metrics tip = MacDetailTip.Measure(section.Detail);
                Check(Math.Abs((double)tip.Size.Width - MacDetailTip.Width) < 0.5 && tip.PlacedCharacters == tip.Characters,
                    $"the {section.Provider} tip does not lay out whole at {MacDetailTip.Width}pt.");
            }
            return (layout, sections.Single(item => item.Provider == QuotaProvider.Gemini),
                sections.Single(item => item.Provider == QuotaProvider.Antigravity));
        }

        // No result yet: one muted placeholder row in its own box, no bar.
        var empty = Show(gemini, Waiting());
        Check(empty.Antigravity.Heading.Text == "Antigravity" &&
              empty.Antigravity.Rows is [{ Tone: PanelTone.Muted, UsedPercent: null, Text: "한도 조회 대기" }],
            "the waiting Antigravity box is not one muted placeholder row.");
        string[] geminiLines = panel.QuotaBoxLines(QuotaProvider.Gemini);
        nfloat geminiHeight = panel.QuotaBoxHeight(QuotaProvider.Gemini), waitingHeight = panel.QuotaBoxHeight(QuotaProvider.Antigravity);
        int waitingBars = panel.QuotaBarCount;

        // With values: two more bars in the Antigravity box, the Gemini box exactly as before. Only the Gemini web detail
        // comes from a page; the Antigravity detail names the official CLI and has no estimate mark.
        var both = Show(gemini, antigravity);
        Check(panel.QuotaBarCount == waitingBars + 2 && panel.QuotaBoxHeight(QuotaProvider.Antigravity) > waitingHeight &&
              panel.QuotaBoxHeight(QuotaProvider.Gemini) == geminiHeight &&
              panel.QuotaBoxLines(QuotaProvider.Gemini).SequenceEqual(geminiLines),
              "Antigravity values did not add two bars to its own box only.");
        Check(both.Gemini.Heading.Text == "Gemini" && both.Antigravity.Heading.Text == "Antigravity" &&
              panel.QuotaRowIds(QuotaProvider.Gemini).Length == 2 && panel.QuotaRowIds(QuotaProvider.Antigravity).Length == 2 &&
              both.Antigravity.Detail.Contains("공식 Antigravity CLI(agy /usage)", StringComparison.Ordinal) &&
              !both.Antigravity.Detail.Contains("약 20", StringComparison.Ordinal) &&
              !both.Gemini.Detail.Contains("Antigravity CLI", StringComparison.Ordinal),
              "the two boxes, their rows or details are wrong.");
        Check(new[] { both.Gemini, both.Antigravity }.All(section =>
                  section.Detail.Contains(MacPollingDiagnosticSmoke.FixedCadenceLine, StringComparison.Ordinal)),
              "a box detail does not state the fixed cadence.");
        NSView otherBox = panel.QuotaBoxView(QuotaProvider.Antigravity);
        NSView geminiBox = panel.QuotaBoxView(QuotaProvider.Gemini);
        Show(gemini, antigravity with { LastSuccessfulCheckUtc = utc.AddMinutes(-1) });
        Check(ReferenceEquals(otherBox, panel.QuotaBoxView(QuotaProvider.Antigravity)) &&
              ReferenceEquals(geminiBox, panel.QuotaBoxView(QuotaProvider.Gemini)), "a value-only update rebuilt the boxes.");
        string? folder = Environment.GetEnvironmentVariable(MacQuotaRowImages.EnvironmentVariable);
        void Picture(string name)
        {
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            foreach (bool dark in new[] { false, true })
            {
                panel.SetSmokeAppearance(dark);
                foreach (bool bottom in new[] { false, true })
                {
                    panel.ScrollQuotaArea(bottom);
                    if (panel.SnapshotPng() is { } png)
                        File.WriteAllBytes(Path.Combine(folder, $"mac-antigravity-{name}-{(bottom ? "bottom" : "top")}-{(dark ? "dark" : "light")}.png"), png.ToArray());
                }
                panel.ScrollQuotaArea(toBottom: false);
            }
            panel.SetSmokeAppearance(null);
        }
        Show(gemini, antigravity);
        Picture("both");

        Show(gemini, Waiting());
        Picture("waiting");
        // Independent sources: a needed Gemini sign-in leaves the Antigravity values.
        var geminiSignIn = Show(Result(QuotaProvider.Gemini, utc, null, signIn), antigravity);
        Check(geminiSignIn.Antigravity.Rows.Count == 2 && geminiSignIn.Antigravity.Rows.All(row => row.UsedPercent is not null) &&
              panel.QuotaBarCount == waitingBars, "the Gemini sign-in state changed the Antigravity box.");
        // Only Antigravity needs a sign-in: its box warns, the Gemini box keeps its values.
        var ownSignIn = Show(gemini, Result(QuotaProvider.Antigravity, utc, null, signIn));
        Check(ownSignIn.Antigravity.Rows is [{ Tone: PanelTone.Danger } warning] &&
              warning.Text == QuotaPanelModel.FailureMessage(QuotaProvider.Antigravity, QuotaFailureKind.LoginRequired) &&
              panel.QuotaBarCount == waitingBars && panel.QuotaBoxLines(QuotaProvider.Gemini).SequenceEqual(geminiLines),
              "the Antigravity sign-in state is wrong.");
        Picture("sign-in");
        // The longest one-line failure notices of both sources are shown whole (Show checks every notice row).
        foreach (QuotaFailureKind kind in Enum.GetValues<QuotaFailureKind>())
            Show(Result(QuotaProvider.Gemini, utc, null, new(kind, "synthetic")),
                Result(QuotaProvider.Antigravity, utc, null, new(kind, "synthetic")));

        // The usual screens with the most rows: popover not cut off, every control reachable, and every line of all five
        // boxes (down to xAI at the bottom) can be scrolled into view, even where a box is taller than the area.
        var full = Show(gemini, antigravity);
        var sizes = new List<string>();
        foreach (int screen in new[] { 800, 640 })
        {
            double usable = screen - (25 + 24);
            CGSize size = panel.FitFor((nfloat)usable);
            panel.Verify(schedule, providers, FiveBoxes(codex, claude, xai, now));
            var audit = panel.ScrollAudit();
            string[] unreached = QuotaProviders.Boxes.Where(provider => !panel.QuotaBoxLinesReachable(provider))
                .Select(provider => provider.ToString()).ToArray();
            Check(size.Height <= usable + 0.5 && audit.Unreachable is null && unreached.Length == 0,
                $"on a {screen}pt screen the popover is cut off ({size.Height:0}pt) or {audit.Unreachable ?? string.Join(", ", unreached)} is out of reach.");
            sizes.Add($"{screen}pt screen: popover {size.Height:0}pt, quota area {panel.QuotaAreaHeight:0}pt of {panel.QuotaRowsHeight:0}pt boxes");
        }
        panel.FitFor(full.Layout.UsableHeight);
        Show(gemini, Waiting());
        return $"separate Antigravity box, fourth above xAI (waiting one muted row; Gemini box unchanged; both values without an estimate mark; " +
               $"Gemini sign-in does not touch it; own sign-in; every notice whole; value-only update keeps the boxes; all lines of five boxes down to xAI reachable: {string.Join("; ", sizes)})";
    }
}
