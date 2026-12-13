namespace AiBurgerClock;

// Canonical execution list for portable tests and the Windows self-test.
internal static class SharedTestSuite
{
    internal static async Task<int> RunAllAsync()
    {
        string directory = Directory.CreateTempSubdirectory("AiBurgerClock-shared-tests-").FullName;
        try
        {
            int total = 0;
            void Report(string label, int assertions)
            {
                total += assertions;
                Console.WriteLine($"PASS {label}: {assertions:N0} assertions");
            }

            Report("Schedule/DST", ScheduleTests.Run());
            Report("US holidays", HolidayScheduleTests.Run());
            Report("official sources (in-memory HTTP)", ProviderStatusTests.Run());
            Report("AI Studio rendered status and Google aggregation (synthetic)", await AiStudioStatusTests.RunAsync());
            Report("xAI RSS/native JSON aggregation (synthetic)", await XaiStatusTests.RunAsync());
            Report("service monitor/notification policy", await MonitorTests.RunAsync());
            Report("tray colors/recommendations/tooltips (portable)", SharedTrayPresentationTests.Run());
            Report("status ticker: transitions/provider alerts/icon (Windows rules)", StatusTickerTests.Run());
            // StorageTests includes HolidayStorageTests; do not execute it a second time here.
            Report("SQLite/measurements/statistics/10,000 rows", await StorageTests.RunAsync(directory));
            Report("holiday metadata/cache", await HolidayMonitorTests.RunAsync(directory));
            int quota = 0;
            AccountQuotaTests.Run((condition, label) =>
            {
                if (!condition) throw new InvalidOperationException(label);
                quota++;
            });
            Report("quota schemas/polling policy", quota);
            Report("Gemini legacy policy/disabled polling/cache preservation (synthetic)", await GeminiPollingPolicyTests.RunAsync(directory));
            Report("quota polling diagnostic history (synthetic)", await QuotaPollingDiagnosticTests.RunAsync(directory));
            Report("quota early-reset decision diagnostic history (synthetic)", await QuotaEarlyResetDiagnosticTests.RunAsync(directory));
            Report("quota scheduling reasons/reset coalescing (synthetic)", await QuotaSchedulingTests.RunAsync(directory));
            Report("Gemini quota disabled/process/cache/alerts (synthetic)", await GeminiQuotaClientTests.RunAsync());
            Report("Gemini app usage page parser (synthetic)", GeminiUsagePageTests.Run());
            Report("Gemini app web quota/cache/scheduling (synthetic)", await GeminiWebQuotaTests.RunAsync(directory));
            Report("Grok weekly credits/ACP/scheduling/alerts/cache (synthetic)", await GrokQuotaTests.RunAsync(directory));
            Report("quota monitor/restart/cancellation (fake CLI)", await AccountQuotaMonitorTests.RunAsync());
            Report("Claude CLI auth status/polling/expiry/privacy (synthetic)", await ClaudeAuthTests.RunAsync(directory));
            Report("shared quota auth and Codex status (synthetic)", await QuotaAuthTests.RunAsync());
            Report("quota sources P0 characterization (synthetic)", await QuotaP0CharacterizationTests.RunAsync(directory));
            Report("quota typed failures and shared presentation (synthetic)", await QuotaFailureTests.RunAsync(directory));
            Report("quota source registration and cache guards (synthetic)", await QuotaSourceContractTests.RunAsync(directory));
            Report("quota cycle history/retention/CSV (synthetic)", await QuotaHistoryTests.RunAsync(directory));
            Report("Antigravity CLI quota parser/schedule/cache (synthetic)", await AntigravityUsageTests.RunAsync(directory));
            Report("weekly early-reset cache/decision integration (synthetic)", await WeeklyEarlyResetMonitorTests.RunAsync(directory));
            Report("quota CLI setup/protocol/cancellation (POSIX fixtures)", await SharedQuotaProtocolTests.RunAsync());
            Report("paths/IANA/formatting/CLI candidates", PortablePlatformTests.Run());
            Report("panel text/tones (Windows golden)", PanelModelTests.Run());
            Report("status Provider detail template (synthetic)", StatusDetailTemplateTests.Run());
            Report("quota usage/countdown/provider detail (portable)", QuotaPresentationTests.Run());
            Report("quota Provider detail template (synthetic)", QuotaDetailTemplateTests.Run());
            Report("quota split row text/middle ellipsis (synthetic)", QuotaRowTextTests.Run());
            Report("quota layout identity/opaque ID encoding (synthetic)", QuotaLayoutKeyTests.Run());
            Report("quota snapshot time/usage comparison (portable)", QuotaPacingTests.Run());
            Report("quota recovery notification decisions/text (synthetic)", QuotaRecoveryNotificationTests.Run());
            Report("quota recovery notification settings (temporary SQLite)", await QuotaRecoverySettingsTests.RunAsync(directory));
            Report("quota early-reset decisions/text/combined alerts (synthetic)", QuotaEarlyResetNotificationTests.Run());
            Report("quota early-reset notification settings (temporary SQLite)", await QuotaEarlyResetSettingsTests.RunAsync(directory));
            Report("quota pending-alert revalidation (synthetic)", QuotaPendingAlertPolicyTests.Run());
            Report("recording/note limit/feedback text (Windows golden)", RecordingTests.Run());
            Report("statistics text (Windows golden)", StatisticsTextTests.Run());
            Report("API credit page parsers/URLs/privacy (synthetic)", ApiCreditPageTests.Run());
            Report("API credit SQLite cache/validation (temporary SQLite)", await ApiCreditStorageTests.RunAsync(directory));
            Report("API credit monitor/polling/logout/cancellation (synthetic)", await ApiCreditMonitorTests.RunAsync(directory));
            Report("API credit panel wording/tones/details (synthetic)", ApiCreditPanelModelTests.Run());
            Report("API credit export v1/v2 contract/fixtures/remote client (synthetic)", await ApiCreditExportTests.RunAsync(directory));
            return total;
        }
        finally
        {
            // Only the unique temporary fixture directory owned by this invocation.
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { Console.Error.WriteLine("Test fixtures retained: " + directory); }
        }
    }
}
