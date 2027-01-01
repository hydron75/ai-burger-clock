namespace AiBurgerClock;

// Off-screen Windows controls only: no tray, message loop, real queries, DB or notifications.
internal static class QuotaLayoutChecks
{
    internal static int Run()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            count++;
            if (!condition) throw new InvalidOperationException("Quota layout identity: " + label);
        }
        var now = new DateTimeOffset(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
        string window = $$"""{"usedPercent":20,"resetsAt":{{now.AddHours(2).ToUnixTimeSeconds()}},"windowDurationMins":300}""";
        var two = AccountQuotaParsers.ParseCodex("{\"rateLimitsByLimitId\":{\"a\":{\"primary\":" + window + "},\"b\":{\"primary\":" + window + "}}}");
        var one = AccountQuotaParsers.ParseCodex("{\"rateLimitsByLimitId\":{\"a:primary,b\":{\"primary\":" + window + "}}}");
        Check(two.Windows.Count == 2 && one.Windows.Count == 1, "both structurally valid synthetic Codex responses parse");
        Check(string.Join(',', two.Windows.Select(w => w.Id)) == string.Join(',', one.Windows.Select(w => w.Id)),
            "different valid ID arrays collide in the legacy delimiter encoding");
        QuotaState State(QuotaReading reading) => new(QuotaProvider.Codex, reading,
            LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(1));
        using var view = new AccountQuotaView(() => new Point(-10000, -10000)) { Size = new Size(360, 500) };
        int Rows() => view.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<AccountQuotaView.RowLabel>()).Count();
        int Bars() => view.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<QuotaBalanceBar>()).Count();
        view.UpdateQuotas([State(two)], now);
        Check(Rows() == 2 && Bars() == 2, "first response creates two native rows and bars");
        view.UpdateQuotas([State(one)], now);
        Check(Rows() == 1 && Bars() == 1, "colliding legacy key rebuilds one native row and bar without exception");
        view.UpdateQuotas([State(two)], now);
        Check(Rows() == 2 && Bars() == 2, "reverse transition rebuilds both original rows and bars");
        view.UpdateQuotas([State(two with { Windows = two.Windows.Reverse().ToArray() })], now);
        Check(Rows() == 2 && Bars() == 2, "reordered IDs remain addressable without stale dictionary entries");
        var historicalGemini = new QuotaState(QuotaProvider.Gemini, new(QuotaProvider.Gemini, two.Windows),
            CheckedAtUtc: now, LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(1), IsPrevious: true, IsRefreshing: true, Mode: QuotaSourceMode.Unavailable);
        view.UpdateQuotas([historicalGemini], now);
        var gemini = view.Controls.OfType<Panel>().Single();
        var notice = gemini.Controls.OfType<AccountQuotaView.RowLabel>().Single();
        Check(gemini.Name == "GeminiQuotaBox" && Rows() == 1 && Bars() == 0 &&
            notice.Text == QuotaNames.GeminiUnavailableText && notice.AccessibleName == QuotaNames.GeminiUnavailableText &&
            gemini.Controls.OfType<Label>().All(label => !label.Text.Contains('%')),
            "historical Gemini data renders one policy notice without percentages or bars");
        view.UpdateQuotas([new(QuotaProvider.Gemini, Mode: QuotaSourceMode.Unavailable)], now.AddMinutes(17));
        Check(ReferenceEquals(gemini, view.Controls.OfType<Panel>().Single()) &&
            ReferenceEquals(notice, gemini.Controls.OfType<AccountQuotaView.RowLabel>().Single()) &&
            notice.Text == QuotaNames.GeminiUnavailableText && Bars() == 0,
            "Gemini policy card and row stay stable across historical and empty snapshots");
        const QuotaProvider antigravity = QuotaProvider.Antigravity;
        QuotaState[] providers = QuotaProviders.Boxes.Where(provider => provider != antigravity)
            .Select(provider => new QuotaState(provider)).ToArray();
        view.UpdateQuotas([.. providers, new(antigravity)], now);
        Panel Box(QuotaProvider provider) => view.Controls.OfType<Panel>().Single(panel => panel.Name == provider + "QuotaBox");
        Check(view.Controls.OfType<Panel>().Select(panel => panel.Name).SequenceEqual(QuotaProviders.Boxes.Select(p => p + "QuotaBox")) &&
            Box(QuotaProvider.Gemini).Controls.OfType<AccountQuotaView.RowLabel>().Count() == 1 &&
            Box(antigravity).Controls.OfType<AccountQuotaView.RowLabel>().Count() == 1 && Bars() == 0,
            "two source placeholders occupy separate boxes without bars");
        QuotaReading ag = AntigravityUsageTests.Reading(now);
        var geminiWeb = GeminiUsagePage.Parse(new(GeminiUsagePage.Url, GeminiUsagePageTests.English),
            GeminiUsagePageTests.Now, TimeZoneInfo.Utc).Reading!;
        providers[(int)QuotaProvider.Gemini] = new(QuotaProvider.Gemini, geminiWeb, LastSuccessfulCheckUtc: now);
        view.UpdateQuotas([.. providers, new(antigravity, ag, LastSuccessfulCheckUtc: now)], now);
        var geminiBox = Box(QuotaProvider.Gemini);
        var antigravityBox = Box(antigravity);
        Check(geminiBox.Controls.OfType<QuotaBalanceBar>().Count() == 2 &&
            antigravityBox.Controls.OfType<QuotaBalanceBar>().Count() == 2 &&
            geminiBox.Controls.OfType<Label>().Any(label => label.Text == "Gemini") &&
            antigravityBox.Controls.OfType<Label>().Any(label => label.Text == "Antigravity"),
            "each source gets its own heading and two bars");
        Check(!view.DetailFor(antigravityBox).Contains("약 ", StringComparison.Ordinal) &&
            antigravityBox.Controls.OfType<QuotaBalanceBar>().All(bar => bar.Bottom <= antigravityBox.Height),
            "Antigravity shows exact resets and every bar fits its box");
        view.UpdateQuotas([.. providers, new(antigravity, Failure: new(QuotaFailureKind.LoginRequired, "synthetic.login"))], now);
        Check(Box(QuotaProvider.Gemini).Controls.OfType<QuotaBalanceBar>().Count() == 2 &&
            Box(antigravity).Controls.OfType<QuotaBalanceBar>().Count() == 0 &&
            Box(antigravity).Controls.OfType<Label>().Any(label => label.Text.StartsWith("Antigravity CLI 로그인 필요", StringComparison.Ordinal)),
            "Antigravity sign-in required keeps both independent boxes");
        using var bar = new QuotaBalanceBar();
        bar.CreateControl();
        int invalidations = 0;
        bar.Invalidated += (_, _) => invalidations++;
        bar.UpdateBalance(QuotaProvider.Claude, 20, PanelTone.Good, "first", "", 50);
        Check(invalidations > 0, "initial balance needs paint");
        invalidations = 0;
        bar.UpdateBalance(QuotaProvider.Claude, 20, PanelTone.Good, "updated", "detail", 50);
        Check(invalidations == 0 && bar.AccessibleName == "updated" && bar.AccessibleDescription == "detail",
            "accessibility-only updates do not repaint the bar");
        bar.UpdateBalance(QuotaProvider.Claude, 20, PanelTone.Good, "updated", "detail", 51);
        Check(invalidations > 0, "a moving marker repaints");
        invalidations = 0;
        bar.UpdateBalance(QuotaProvider.Claude, 20, PanelTone.Muted, "updated", "detail", 51);
        Check(invalidations > 0 && bar.ElapsedPercent is null, "muting repaints and clears the marker");
        Check(ReferenceEquals(AccountQuotaView.DetailFont, AccountQuotaView.DetailFont), "detail painting shares one font");

        using var label = new AccountQuotaView.RowLabel { Size = new Size(360, 64) };
        using var bitmap = new Bitmap(360, 64);
        using var graphics = Graphics.FromImage(bitmap);
        var line = new QuotaLine("synthetic", PanelTone.Normal, "", NameText: "name", ValueText: "20%");
        label.UpdateRow(line);
        label.DrawRow(graphics, 96);
        var initial = label.ValueBounds;
        label.DrawRow(graphics, 96);
        Check(initial == label.ValueBounds && label.VisibleName == "name", "unchanged row keeps its layout");
        label.Width -= 40;
        label.DrawRow(graphics, 96);
        Check(label.ValueBounds.Right == initial.Right - 40, "resizing updates cached bounds");
        int gap = label.ValueBounds.Left - label.NameBounds.Right;
        label.DrawRow(graphics, 192);
        Check(label.ValueBounds.Left - label.NameBounds.Right == gap * 2, "DPI updates cached spacing");
        label.UpdateRow(line with { NameText = "other", ValueText = "longer value" });
        label.DrawRow(graphics, 192);
        Check(label.ValueBounds.Width > initial.Width && label.VisibleName == "other", "both row texts update");
        return count;
    }
}
