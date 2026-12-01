namespace AiBurgerClock;

// Synthetic review images of the quota rows. Only used when the smoke run is given a folder
// (AIBURGERCLOCK_SMOKE_IMAGES); the model names, ratios and times are made up and are not an account's.
// It only uses the panel's public Update/Verify/SnapshotPng, so the same file also renders a "before" build.
internal static class MacQuotaRowImages
{
    internal const string EnvironmentVariable = "AIBURGERCLOCK_SMOKE_IMAGES";

    // Long model-style names in a Claude box (the Gemini box is a fixed notice since #156).
    internal static QuotaState Claude(DateTimeOffset now, string longName, string suffix) => new(QuotaProvider.Claude,
        new(QuotaProvider.Claude, [
            new("session", "5시간", 0, now.AddHours(5), 300),
            new("weekly_all", "주간", 99.9, now.AddDays(6), 10080),
            new("weekly_model:1:a", "주간 " + longName + " A" + suffix, 37, now.AddDays(4), 10080),
            new("weekly_model:2:b", "주간 " + longName + " B" + suffix, 100, now.AddMinutes(14), 10080)]),
        LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(1));

    // Synthetic review pictures of the four-card panel, light and dark, on the screens used for the xAI conversion: this Mac's usable
    // height, 1280x800 (quota area scrolls) and 1024x640 (the whole panel scrolls: top and bottom). The xAI card shows a
    // made-up issue; nothing here is an account's or a provider's real state.
    internal static void RenderXai(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        IReadOnlyList<QuotaState> quotas, DateTimeOffset now, nfloat restoreUsableHeight)
    {
        string? folder = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        ProviderStatus[] shown = [.. providers.Where(item => item.Provider != ProviderKind.Xai).OrderBy(item => (int)item.Provider),
            new ProviderStatus(ProviderKind.Xai, OfficialStatus.PartialOutage, now, now, "Cursor: Dashboard 일부 장애 (합성 예시)")
                { XaiIncidentExpiryNote = "해결 표시 없이 피드에서 사라짐(24시간 경과로 해제)" }];
        panel.Update(schedule, shown, quotas, false, now.AddMinutes(5), "");
        const int MenuBarAndMargin = 25 + 24;
        (string name, double usable)[] screens = [("usable", (double)restoreUsableHeight), ("1280x800", 800 - MenuBarAndMargin), ("1024x640", 640 - MenuBarAndMargin)];
        foreach (bool dark in new[] { false, true })
        {
            panel.SetSmokeAppearance(dark);
            foreach (var (name, usable) in screens)
            {
                panel.FitFor((nfloat)usable);
                foreach (bool bottom in name == "1024x640" ? new[] { false, true } : new[] { false })
                {
                    panel.ScrollPanel(bottom);
                    if (panel.SnapshotPng() is { } png)
                        File.WriteAllBytes(Path.Combine(folder, $"mac-xai-{name}{(bottom ? "-bottom" : "")}-{(dark ? "dark" : "light")}.png"), png.ToArray());
                }
                panel.ScrollPanel(toBottom: false);
            }
        }
        panel.SetSmokeAppearance(null);
        panel.FitFor(restoreUsableHeight);
    }

    // Synthetic review pictures of the xAI weekly credit box in light and dark: a current value (also with the quota area at
    // its top, where the xAI box, the last one, is below the fold), a previous value and no value. The ratio and the times are made up.
    internal static void RenderXaiQuota(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        QuotaState codex, QuotaState claude, QuotaState gemini, DateTimeOffset now, nfloat restoreUsableHeight)
    {
        string? folder = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        (string name, QuotaState xai)[] scenes =
        [
            ("current", MacXaiQuotaSmoke.Reading(now, 37)),
            ("previous", MacXaiQuotaSmoke.Reading(now, 37, previous: true)),
            ("none", new QuotaState(QuotaProvider.Xai, null, Failure: new(QuotaFailureKind.Unreachable, "synthetic")))
        ];
        foreach (bool dark in new[] { false, true })
        {
            string appearance = dark ? "dark" : "light";
            panel.SetSmokeAppearance(dark);
            foreach (var (name, xai) in scenes)
            {
                QuotaState[] states = [codex, claude, gemini, xai, MacAntigravitySmoke.Waiting()];
                panel.Update(schedule, providers, states, false, now.AddMinutes(5), "");
                panel.Verify(schedule, providers, states);
                panel.FitFor(restoreUsableHeight);
                foreach (bool bottom in name == "current" ? new[] { false, true } : new[] { true })
                {
                    panel.ScrollQuotaArea(bottom);
                    if (panel.SnapshotPng() is { } png)
                        File.WriteAllBytes(Path.Combine(folder, $"mac-xai-quota-{appearance}-{name}{(name == "current" && !bottom ? "-top" : "")}.png"), png.ToArray());
                }
                panel.ScrollQuotaArea(toBottom: false);
            }
        }
        panel.SetSmokeAppearance(null);
        panel.FitFor(restoreUsableHeight);
    }

    // Synthetic review pictures of the fixed-width Provider details: four status card tips and five quota box tips,
    // light appearance. The statuses, URLs and readings are made up (MacDetailTipSmoke); nothing is an account's or a provider's real state.
    internal static void RenderDetailTips(ScheduleSnapshot schedule, DateTimeOffset now,
        QuotaState codex, QuotaState claude, QuotaState gemini, QuotaState xai)
    {
        string? folder = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        foreach (ProviderCardText card in StatusPanelModel.Cards(MacDetailTipSmoke.Statuses(now), schedule.State))
            if (MacDetailTip.SnapshotPng(card.Detail, dark: false) is { } png)
                File.WriteAllBytes(Path.Combine(folder, $"mac-detail-status-{card.Provider}-light.png"), png.ToArray());
        foreach (QuotaSectionText section in QuotaPanelModel.Sections(MacDetailTipSmoke.Quotas(codex, claude, gemini, xai), now))
            if (MacDetailTip.SnapshotPng(section.Detail, dark: false) is { } png)
                File.WriteAllBytes(Path.Combine(folder, $"mac-detail-quota-{section.Provider}-light.png"), png.ToArray());
    }

    internal static void Render(MacStatusPanel panel, ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers,
        QuotaState codex, DateTimeOffset now, string prefix)
    {
        string? folder = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        (string name, string longName, string suffix)[] scenes =
        [
            ("short", "Argon", ""),
            ("long", "Gemini 4 Argon Ultra Experimental Preview Long Name", " Weekly Limit"),
            ("unicode", string.Concat(Enumerable.Repeat("👨‍👩‍👧‍👦🇰🇷é", 9)), " 끝")
        ];
        foreach (var (sceneName, longName, suffix) in scenes)
        {
            QuotaState[] states = [codex, Claude(now, longName, suffix)];
            panel.Update(schedule, providers, states, false, now.AddMinutes(5), "");
            panel.Verify(schedule, providers, states);
            if (panel.SnapshotPng() is { } png)
                File.WriteAllBytes(Path.Combine(folder, $"{prefix}-{sceneName}.png"), png.ToArray());
        }
    }
}
