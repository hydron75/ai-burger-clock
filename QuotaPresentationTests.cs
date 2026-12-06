using System.Globalization;

namespace AiBurgerClock;

// Pure presentation checks formerly limited to Windows smoke, plus shared Provider detail coverage.
internal static class QuotaPresentationTests
{
    internal static IEnumerable<(string Scenario, QuotaState State)> DetailFixtures(DateTimeOffset now)
    {
        foreach (var provider in QuotaProviders.Boxes.Where(provider => provider != QuotaProvider.Antigravity))
        {
            var state = new QuotaState(provider, new(provider,
                [new("synthetic-weekly", "합성 주간", 25, now.AddDays(3.5), 10080)]),
                CheckedAtUtc: now, LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(1), Mode: FixtureMode(provider));
            yield return ("normal", state);
            yield return ("previous", state with { IsPrevious = true });
            yield return ("none", new(provider, Mode: FixtureMode(provider)));
            yield return ("error", state with { IsPrevious = true, Failure = new(QuotaFailureKind.Unreachable, "synthetic.read"), CacheError = "합성 캐시 오류" });
        }
    }

    private static QuotaSourceMode FixtureMode(QuotaProvider provider) =>
        provider == QuotaProvider.Gemini ? QuotaSourceMode.Unavailable : QuotaSourceMode.Active;

    internal static int Run()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            count++;
            if (!condition) throw new InvalidOperationException("Quota presentation: " + label);
        }
        var now = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
        string Reset(DateTimeOffset? at, int? minutes = null) => DisplayFormatting.CompactResetCountdown(at, now, minutes);
        Check(Reset(null) == "리셋 미제공", "missing reset");
        Check(Reset(now) == "갱신 대기", "elapsed reset never assumes recovery");
        Check(Reset(now.AddSeconds(59)) == "곧 리셋 예정", "sub-minute reset");
        Check(Reset(now.AddMinutes(59), 300) == "약 59분 후 리셋", "session below one hour");
        Check(Reset(now.AddHours(1), 300) == "약 1시간 후 리셋", "session hour boundary");
        Check(Reset(now.AddHours(2).AddMinutes(37), 300) == "약 2시간 37분 후 리셋", "session hours/minutes");
        Check(Reset(now.AddDays(1), 10080) == "약 1일 후 리셋", "weekly day boundary");
        Check(Reset(now.AddDays(3).AddHours(4), 10080) == "약 3일 4시간 후 리셋", "weekly days/hours");
        Check(Reset(now.AddHours(7), 10080) == "약 7시간 후 리셋", "weekly below one day");
        Check(Reset(now.AddMinutes(25), 10080) == "약 1시간 후 리셋", "weekly short time rounds up");
        Check(Reset(now.AddMinutes(119).AddSeconds(1), 300) == "약 2시간 후 리셋", "minute carry");
        Check(Reset(now.AddHours(23).AddSeconds(1), 10080) == "약 1일 후 리셋", "hour carry");
        Check(Reset(now.AddHours(25), 300) == "약 25시간 후 리셋", "session window kind wins over duration");
        Check(Reset(now.AddDays(2).AddHours(3)) == "약 2일 3시간 후 리셋", "unknown window fallback");

        Check(Reset(now.AddMinutes(15), 300) == "약 15분 후 리셋", "session omits zero leading hours");
        Check(Reset(now.AddMinutes(1), 300) == "약 1분 후 리셋", "exact minute begins rounded display");
        Check(Reset(now.AddMinutes(1).AddSeconds(1), 300) == "약 2분 후 리셋", "partial minute still rounds up");
        Check(Reset(now.AddMinutes(59).AddSeconds(30), 300) == "약 1시간 후 리셋", "session carry omits zero trailing minutes");
        Check(Reset(now.AddHours(1).AddSeconds(1), 300) == "약 1시간 1분 후 리셋", "session just after exact hour");
        Check(Reset(now.AddMinutes(59).AddSeconds(30), 10080) == "약 1시간 후 리셋", "weekly hour rounding omits zero days");
        Check(Reset(now.AddHours(1), 10080) == "약 1시간 후 리셋", "weekly exact hour omits zero days");
        Check(Reset(now.AddHours(1).AddSeconds(1), 10080) == "약 2시간 후 리셋", "weekly just after hour rounds up");
        Check(Reset(now.AddHours(23).AddMinutes(59).AddSeconds(30), 10080) == "약 1일 후 리셋", "weekly carry omits zero trailing hours");
        Check(Reset(now.AddDays(1).AddSeconds(1), 10080) == "약 1일 1시간 후 리셋", "weekly just after exact day");
        Check(Reset(now.AddMinutes(15)) == "약 15분 후 리셋", "unknown short window omits zero hours");
        Check(Reset(now.AddMinutes(59).AddSeconds(30)) == "약 1시간 후 리셋", "unknown window minute carry");
        Check(Reset(now.AddHours(23).AddMinutes(59).AddSeconds(30)) == "약 24시간 후 리셋", "unknown window stays minute-based below one day");
        Check(Reset(now.AddDays(1)) == "약 1일 후 리셋", "unknown exact day selects day units");
        Check(Reset(now.AddHours(5), 300) == "약 5시간 후 리셋", "session exact five hours omits zero minutes");
        Check(Reset(now.AddDays(2), 10080) == "약 2일 후 리셋", "weekly exact two days omits zero hours");
        Check(Reset(now.AddHours(4).AddMinutes(59).AddSeconds(30), 300) == "약 5시간 후 리셋", "session carry to five hours omits zero minutes");
        Check(Reset(now.AddHours(47).AddMinutes(59).AddSeconds(30), 10080) == "약 2일 후 리셋", "weekly carry to two days omits zero hours");

        Check(QuotaPanelModel.AccessibleName == "개인 계정 사용량", "shared usage title");
        foreach (var provider in QuotaProviders.Boxes.Where(provider => provider != QuotaProvider.Antigravity))
        {
            var state = new QuotaState(provider, new(provider,
                [new("session", "5시간", 12.34, now.AddMinutes(25), 300),
                 new("weekly", "주간", 92, now.AddHours(7), 10080),
                 new("missing", "모델별", 0, null)]),
                CheckedAtUtc: now, LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(6), Mode: FixtureMode(provider));
            var section = QuotaPanelModel.Section(state, now);
            if (provider == QuotaProvider.Gemini)
            {
                Check(section.Rows.Single() is { UsedPercent: null, ElapsedPercent: null, ComparisonText: null }
                    && section.Rows.Single().Text == QuotaNames.GeminiUnavailableText,
                    "Gemini hides incoming quota values and comparisons behind the policy notice");
                Check(section.Heading.Text == "Gemini" && section.Scope is null && section.Metadata.Text == "",
                    "Gemini hides scope and observation metadata");
                Check(QuotaPanelModel.Section(state with { IsPrevious = true, IsRefreshing = true,
                    Failure = new(QuotaFailureKind.Unreachable, "synthetic.read"), CacheError = "합성 캐시 오류" }, now).Detail == section.Detail &&
                    QuotaPanelModel.Section(new(provider, Mode: FixtureMode(provider)), now).Detail == section.Detail &&
                    !section.Detail.Contains("2026", StringComparison.Ordinal),
                    "Gemini policy detail ignores old, empty, in-flight and failed query states");
                continue;
            }
            Check(section.Rows[0].Text == "5시간  12.3% 사용 · 약 25분 후 리셋", provider + " shared used row");
            Check(section.Rows[1].Text == "주간  92% 사용 · 약 7시간 후 리셋", provider + " weekly units");
            Check(section.Rows[0].UsedPercent == 12.34 && section.Rows[2].UsedPercent == 0, provider + " precise observed bar data");
            Check(section.Rows[0].Tone == PanelTone.Good && section.Rows[1].Tone == PanelTone.Caution,
                provider + " remaining-based tones unchanged");
            Check(section.Heading.Detail == section.Detail && section.Metadata.Detail == section.Detail &&
                section.Rows.All(row => row.Detail == section.Detail) && (section.Scope is null || section.Scope.Detail == section.Detail),
                provider + " one detail for heading/scope/rows/metadata");
            Check(section.Detail.Contains("5시간: 2026-10-10 21:25:00 KST\n주간: 2026-10-11 04:00:00 KST\n모델별: 제공되지 않음", StringComparison.Ordinal),
                provider + " exact KST reset instants and missing reset");
            Check(!section.Detail.Contains("12.3%", StringComparison.Ordinal) && section.Detail.Contains("실제 복원 여부는 새 조회로 확인합니다.", StringComparison.Ordinal),
                provider + " no duplicated quota percentages or assumed restoration");
            Check(section.Detail.Contains("마지막 성공: 10-10 21:00\n다음 조회: 10-11 03:00\n최근 시도: 10-10 21:00:00", StringComparison.Ordinal) &&
                section.Detail.Contains("서버 데이터 생성 시각을 보장하지 않습니다", StringComparison.Ordinal), provider + " query metadata/freshness preserved");
            Check(section.Detail.Contains(provider == QuotaProvider.Xai
                ? "자동 30분 · 수동 Refresh · 실패 시 30분 뒤 다시 조회"
                : "기본 1시간 · 사용 90% 초과~100% 미만은 1시간 · 사용 100%는 15분 · 리셋 전후 15분은 5분 · 실패 시 15분부터 재시도", StringComparison.Ordinal) &&
                !section.Detail.Contains("잔여", StringComparison.Ordinal), provider + " polling text uses consumed percentage");
            var stale = QuotaPanelModel.Section(state with { IsPrevious = true, Failure = new(QuotaFailureKind.Unreachable, "synthetic.read"), CacheError = "캐시 실패" }, now);
            Check(stale.Rows.All(row => row.Tone == PanelTone.Muted && row.Text.Contains("사용 (이전)", StringComparison.Ordinal)) &&
                stale.Metadata.Tone == PanelTone.Danger && stale.Detail.Contains("진단 코드: synthetic.read\n캐시 실패", StringComparison.Ordinal), provider + " previous/error/cache semantics");
            var empty = QuotaPanelModel.Section(new(provider, Mode: FixtureMode(provider)), now);
            Check(empty.Rows.Single().UsedPercent is null && empty.Detail.Contains("리셋·한도 복원 예정\n조회 값 없음", StringComparison.Ordinal),
                provider + " no reading retains the reset section without inventing a bar or reset");
            Check(empty.Rows.Single().ComparisonText is null && empty.Heading.ComparisonText is null &&
                empty.Metadata.ComparisonText is null && empty.Scope?.ComparisonText is null,
                provider + " placeholder and non-quota lines have no row comparison");
            var noWindows = QuotaPanelModel.Section(state with { Reading = new(provider, []) }, now);
            Check(noWindows.Rows.Count == 0 && noWindows.Detail.Contains("리셋·한도 복원 예정\n조회 값 없음", StringComparison.Ordinal), provider + " empty windows retain a filled reset section");
            string? scope = provider == QuotaProvider.Codex ? QuotaPanelModel.CodexScopeDetail : null;
            Check(scope is null || section.Detail.Split(scope, StringSplitOptions.None).Length == 2, provider + " scope appears once");
        }
        var expired = QuotaPanelModel.Section(new(QuotaProvider.Claude, new(QuotaProvider.Claude,
            [new("session", "5시간", 97, now, 300)])), now);
        Check(expired.Rows.Single() is { UsedPercent: 97, Tone: PanelTone.Muted } &&
            expired.Rows.Single().Text == "5시간  97% 사용 (이전) · 갱신 대기" &&
            expired.Detail.Contains("예정 시각 경과, 새 조회 필요", StringComparison.Ordinal), "elapsed value retained, not reset to zero");
        foreach (var provider in QuotaProviders.Boxes.Where(provider => provider != QuotaProvider.Antigravity))
        {
            var state = new QuotaState(provider, new(provider,
                [new("active", "합성 5시간", 55, now.AddHours(3), 300),
                 new("weekly", "합성 주간", 10, now.AddHours(126), 10080),
                 new("inactive", "합성 5시간 미확인", 0, now.AddHours(5), 300)]),
                CheckedAtUtc: now, LastSuccessfulCheckUtc: now, NextCheckUtc: now.AddHours(6), Mode: FixtureMode(provider));
            var fresh = QuotaPanelModel.Section(state, now);
            var later = QuotaPanelModel.Section(state, now.AddMinutes(17));
            if (provider == QuotaProvider.Gemini)
            {
                Check(fresh.Rows.Single().ElapsedPercent is null && later.Rows.Single().ComparisonText is null
                    && fresh.Detail == later.Detail, "Gemini never reveals pacing or changing receipt age");
                continue;
            }
            Check(fresh.Rows[0].ElapsedPercent == 40 && fresh.Rows[1].ElapsedPercent == 25 &&
                fresh.Rows[2].ElapsedPercent is null, provider + " optional time layer uses only eligible windows");
            Check(fresh.Rows[0].ComparisonText == "시간 경과 40% · 균등 사용 기준보다 15%p 빠름 · 방금 전 기준" &&
                fresh.Rows[1].ComparisonText == "시간 경과 25% · 균등 사용 기준보다 15%p 느림 · 방금 전 기준" &&
                fresh.Rows[2].ComparisonText is null, provider + " each quota row exposes only its own comparison or null");
            Check(fresh.Rows.Select(row => row.ElapsedPercent).SequenceEqual(later.Rows.Select(row => row.ElapsedPercent)) &&
                fresh.Rows.Select(row => row.UsedPercent).SequenceEqual(later.Rows.Select(row => row.UsedPercent)),
                provider + " time and usage stay pinned to the same successful receipt");
            Check(later.Detail.Contains("마지막 조회 기준, 17분 전", StringComparison.Ordinal) &&
                fresh.Detail.Contains("마지막 조회 기준, 방금 전", StringComparison.Ordinal), provider + " reference age advances without moving the comparison");
            Check(later.Rows[0].ComparisonText == "시간 경과 40% · 균등 사용 기준보다 15%p 빠름 · 17분 전 기준" &&
                later.Rows[1].ComparisonText == "시간 경과 25% · 균등 사용 기준보다 15%p 느림 · 17분 전 기준",
                provider + " row comparison age advances independently without parsing Provider detail");
            Check(later.Detail.Contains("균등 사용 기준보다 15%p 빠름", StringComparison.Ordinal) &&
                later.Detail.Contains("균등 사용 기준보다 15%p 느림", StringComparison.Ordinal), provider + " detail describes both directions in percentage points");
            Check(later.Heading.Detail == later.Detail && later.Rows.All(row => row.Detail == later.Detail) &&
                later.Metadata.Detail == later.Detail && (later.Scope is null || later.Scope.Detail == later.Detail),
                provider + " Provider tooltip remains shared by all lines, separate from row accessibility");
            Check(later.Heading.ComparisonText is null && later.Metadata.ComparisonText is null &&
                later.Scope?.ComparisonText is null && later.Rows.All(row =>
                    row.ComparisonText is null || (!row.ComparisonText.Contains('\n') &&
                    !row.ComparisonText.Contains("리셋·한도 복원", StringComparison.Ordinal))),
                provider + " comparison field never duplicates other rows or whole-Provider tooltip");
            Check(later.Rows.Count == state.Reading!.Windows.Count && !later.Rows[0].Text.Contains("시간 경과", StringComparison.Ordinal) &&
                later.Rows[0].Tone == fresh.Rows[0].Tone && later.Metadata.Text == fresh.Metadata.Text,
                provider + " comparison adds no visible row or policy/tone/metadata change");
            Check(state.NextCheckUtc == now.AddHours(6) && !state.IsRefreshing && state.CheckedAtUtc == now &&
                state.LastSuccessfulCheckUtc == now, provider + " pure presentation changes no query state or due date");
            var previous = QuotaPanelModel.Section(state with { IsPrevious = true }, now.AddMinutes(17));
            Check(previous.Rows.All(row => row.ElapsedPercent is null && row.Tone == PanelTone.Muted) &&
                !previous.Detail.Contains("%p", StringComparison.Ordinal) && previous.Detail.Contains("마지막 조회 기준, 17분 전", StringComparison.Ordinal),
                provider + " previous readings retain their age but remove time reference and pace");
            Check(previous.Rows.All(row => row.ComparisonText is null), provider + " previous values clear every row comparison");
            var inFlight = QuotaPanelModel.Section(state with { IsRefreshing = true, NextCheckUtc = null }, now.AddMinutes(17));
            Check(inFlight.Rows[0].ElapsedPercent == 40 && inFlight.Rows[0].UsedPercent == 55 &&
                inFlight.Detail.Contains("마지막 조회 기준, 17분 전", StringComparison.Ordinal), provider + " an in-flight query never mixes a new time with old usage");
            Check(inFlight.Rows.Select(row => row.ComparisonText).SequenceEqual(later.Rows.Select(row => row.ComparisonText)),
                provider + " in-flight row text retains the last successful comparison");
            var afterReset = QuotaPanelModel.Section(state, now.AddHours(3));
            Check(afterReset.Rows[0].ElapsedPercent is null && afterReset.Rows[0].UsedPercent == 55 &&
                afterReset.Rows[0].Tone == PanelTone.Muted && afterReset.Rows[1].ElapsedPercent == 25,
                provider + " only the expired window loses its comparison without assuming recovery");
            Check(afterReset.Rows[0].ComparisonText is null && afterReset.Rows[1].ComparisonText ==
                "시간 경과 25% · 균등 사용 기준보다 15%p 느림 · 3시간 전 기준", provider + " expiry clears only that row's comparison text");
            var refreshed = QuotaPanelModel.Section(state with { LastSuccessfulCheckUtc = now.AddHours(1) }, now.AddHours(1));
            Check(refreshed.Rows[0].ElapsedPercent == 60 && refreshed.Detail.Contains("균등 사용 기준보다 5%p 느림", StringComparison.Ordinal),
                provider + " a new success updates both the inferred time and detailed comparison");
            Check(refreshed.Rows[0].ComparisonText == "시간 경과 60% · 균등 사용 기준보다 5%p 느림 · 방금 전 기준",
                provider + " new receipt updates row-specific comparison text");
            foreach (var unavailable in new[]
            {
                state with { LastSuccessfulCheckUtc = null },
                state with { LastSuccessfulCheckUtc = now.AddTicks(1) },
                state with { Reading = new(provider, [state.Reading!.Windows[0] with { ResetsAtUtc = null }]) },
                state with { Reading = new(provider, [state.Reading!.Windows[0] with { WindowMinutes = null }]) },
                state with { Reading = new(provider, [state.Reading!.Windows[0] with { ResetsAtUtc = now.AddHours(6) }]) }
            })
                Check(QuotaPanelModel.Section(unavailable, now).Rows.All(row => row.ComparisonText is null),
                    provider + " unavailable comparison is null in the shared row contract");
        }
        foreach (var provider in QuotaProviders.Boxes.Where(provider => provider != QuotaProvider.Antigravity))
        {
            var engine = new QuotaEarlyResetNotifications();
            QuotaObservation Reading(long sequence, DateTimeOffset at, double used, DateTimeOffset reset) =>
                new(provider, sequence, at, new(provider, [new("synthetic-weekly", "합성 주간", used, reset, 10080)]), 1);
            _ = engine.Observe(Reading(1, now.AddHours(-1), 60, now.AddDays(2)), true, QuotaEarlyResetNotificationTests.IsEligible(provider));
            var observation = Reading(2, now, 5, now.AddDays(7));
            var recent = engine.Observe(observation, true, QuotaEarlyResetNotificationTests.IsEligible(provider))!;
            if (provider == QuotaProvider.Gemini)
            {
                Check(recent is null && engine.Recent(provider) is null,
                    "Gemini does not retain synthetic early-reset history for presentation");
                var hidden = new QuotaEarlyResetAlert(provider, 2, 1, now,
                    [new("synthetic-weekly", "합성 주간", 10080, 60, 5, now.AddDays(2), now.AddDays(6))]);
                var disabledState = new QuotaState(provider, observation.Reading, now, now, now.AddHours(1), Mode: QuotaSourceMode.Unavailable);
                Check(QuotaPanelModel.Section(disabledState, now, hidden).Detail ==
                    QuotaPanelModel.Section(new(provider, Mode: FixtureMode(provider)), now).Detail,
                    "Gemini ignores externally supplied historical reset alerts");
                continue;
            }
            var state = new QuotaState(provider, observation.Reading, now, now, now.AddHours(1));
            var original = QuotaPanelModel.Section(state, now);
            var detailed = QuotaPanelModel.Section(state, now, recent);
            Check(recent is not null && !original.Detail.Contains("최근 조기 초기화", StringComparison.Ordinal),
                provider + " no history keeps the existing whole-Provider detail unchanged");
            Check(detailed.Detail.Contains(QuotaEarlyResetText.Detail(recent!, now), StringComparison.Ordinal) &&
                detailed.Detail.Contains("사용 60% → 5%", StringComparison.Ordinal),
                provider + " only Provider detail appends the session-only reset record and exact synthetic values");
            Check(detailed.Heading with { Detail = "" } == original.Heading with { Detail = "" } &&
                detailed.Metadata with { Detail = "" } == original.Metadata with { Detail = "" } &&
                detailed.Rows.Select(row => row with { Detail = "" }).SequenceEqual(original.Rows.Select(row => row with { Detail = "" })),
                provider + " recent record changes no visible row, bar value, tone, comparison or due metadata");
            Check(detailed.Rows.All(row => row.Detail == detailed.Detail) && detailed.Metadata.Detail == detailed.Detail &&
                (detailed.Scope is null || detailed.Scope.Detail == detailed.Detail),
                provider + " every hover target shares exactly one Provider detail with the historical record");
            var later = QuotaPanelModel.Section(state, now.AddMinutes(17), recent);
            Check(later.Detail.Contains("확인 17분 전", StringComparison.Ordinal) &&
                later.Detail.Contains("현재 한도 값이 아닌 당시의 확인 기록", StringComparison.Ordinal),
                provider + " confirmation age advances without mislabelling history as the latest quota observation");
            var failed = QuotaPanelModel.Section(state with { IsPrevious = true, Failure = new(QuotaFailureKind.Unreachable, "synthetic.read") }, now, recent);
            Check(failed.Detail.Contains("진단 코드: synthetic.read", StringComparison.Ordinal) &&
                failed.Detail.Contains("최근 조기 초기화", StringComparison.Ordinal) && failed.Rows.All(row => row.Tone == PanelTone.Muted),
                provider + " previous values retain clearly historical information without appearing freshly verified");
            var other = recent! with { Provider = provider == QuotaProvider.Codex ? QuotaProvider.Claude : QuotaProvider.Codex };
            Check(QuotaPanelModel.Section(state, now, other).Detail == original.Detail,
                provider + " another Provider's historical values never leak into this detail");
            var routed = QuotaPanelModel.Sections([state], now, new Dictionary<QuotaProvider, QuotaEarlyResetAlert> { [provider] = recent! });
            Check(routed.Single().Detail == detailed.Detail && state.NextCheckUtc == now.AddHours(1) && state.LastSuccessfulCheckUtc == now,
                provider + " host history routing is pure and changes no quota query state");
        }
        {
            // Antigravity accepts only its fixed five-hour + weekly shape; its detail shows the record like the other CLI sources.
            QuotaReading reading = AntigravityUsageTests.Reading(now);
            var engine = new QuotaEarlyResetNotifications();
            QuotaObservation Observe(long sequence, DateTimeOffset at, double weekly, DateTimeOffset reset) =>
                new(QuotaProvider.Antigravity, sequence, at, reading with
                {
                    Windows = [reading.Windows[0], reading.Windows[1] with { UsedPercent = weekly, ResetsAtUtc = reset }]
                }, 1);
            _ = engine.Observe(Observe(1, now.AddHours(-1), 60, now.AddDays(2)), true, QuotaEarlyResetNotificationTests.IsEligible(QuotaProvider.Antigravity));
            var observation = Observe(2, now, 5, now.AddDays(7));
            var recent = engine.Observe(observation, true, QuotaEarlyResetNotificationTests.IsEligible(QuotaProvider.Antigravity));
            var state = new QuotaState(QuotaProvider.Antigravity, observation.Reading, now, now, now.AddMinutes(30),
                Presentation: QuotaPresentationPolicy.AntigravityCli);
            var original = QuotaPanelModel.Section(state, now);
            var detailed = QuotaPanelModel.Section(state, now, recent);
            Check(QuotaPresentationPolicy.AntigravityCli.ShowEarlyResetDetail && recent is not null &&
                !original.Detail.Contains("최근 조기 초기화", StringComparison.Ordinal) &&
                detailed.Detail.Contains(QuotaEarlyResetText.Detail(recent, now), StringComparison.Ordinal) &&
                detailed.Detail.Contains("주간: 사용 60% → 5%", StringComparison.Ordinal),
                "Antigravity detail appends its session-only weekly early-reset record");
            Check(detailed.Rows.Select(row => row with { Detail = "" }).SequenceEqual(original.Rows.Select(row => row with { Detail = "" })),
                "Antigravity record changes no visible row, bar value, tone or comparison");
        }
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Check(Reset(now.AddMinutes(25), 300) == "약 25분 후 리셋", "compact units are culture independent");
        }
        finally { CultureInfo.CurrentCulture = culture; }
        return count;
    }
}
