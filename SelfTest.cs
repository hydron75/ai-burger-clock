namespace AiBurgerClock;

internal static class SelfTest
{
    public static int Run() => RunAsync().GetAwaiter().GetResult();

    private static async Task<int> RunAsync()
    {
        try
        {
            int runningInstance = WindowsRunningInstanceChecks.Run();
            Console.WriteLine($"PASS Windows quit signal and exit codes: {runningInstance:N0} assertions (isolated named objects)");
            int autoStart = AutoStartTests.Run();
            Console.WriteLine($"PASS autostart paths/Windows approval assessment: {autoStart:N0} assertions (no registry changes)");
            int shared = await SharedTestSuite.RunAllAsync();
            int quotaHistory = await WindowsQuotaHistoryChecks.RunAsync();
            Console.WriteLine($"PASS Windows quota history CSV: {quotaHistory:N0} assertions (temporary files only)");
            int tray = TrayPresentationTests.Run();
            Console.WriteLine($"PASS Windows provider adapter/native tray icon pixels: {tray:N0} assertions");
            int quotaClient = await AccountQuotaClientTests.RunAsync();
            Console.WriteLine($"PASS Windows quota CLI paths: {quotaClient:N0} assertions (no account calls)");
            int warningLog = WindowsWarningLogChecks.Run();
            Console.WriteLine($"PASS Windows ticker warning log/rotation/failure isolation: {warningLog:N0} assertions (temporary files only)");
            int quotaNotifications = WindowsQuotaNotificationChecks.Run();
            Console.WriteLine($"PASS Windows quota notification transport/privacy/bounded log: {quotaNotifications:N0} assertions (no OS notifications)");
            int quotaToast = WindowsQuotaToastChecks.Run();
            Console.WriteLine($"PASS Windows quota toast activation/registration guards: {quotaToast:N0} assertions (no persistent registration)");
            int quotaLayout = QuotaLayoutChecks.Run();
            Console.WriteLine($"PASS Windows quota layout identity: {quotaLayout:N0} assertions (off-screen, no tray or notifications)");
            int detailWrapping = StatusToolTipUiChecks.CheckWrapping();
            Console.WriteLine($"PASS Windows shared detail word wrapping: {detailWrapping:N0} assertions (off-screen)");
            int smokePrivacy = SmokeUiProbe.CheckPrivacyContract();
            Console.WriteLine($"PASS Windows smoke external-window diagnostic allowlist: {smokePrivacy:N0} assertions (synthetic metadata only)");
            int notifications = WindowsNotificationChecks.Run();
            Console.WriteLine($"PASS Windows schedule/status/quota toast contracts: {notifications:N0} assertions (fake senders; zero native notifications)");
            // Earlier off-screen WinForms checks may install a UI context without
            // a message loop. Network fakes run independently of that context.
            int quotaExport = await Task.Run(WindowsQuotaExportChecks.RunAsync).ConfigureAwait(false);
            Console.WriteLine($"PASS Windows mobile quota export: {quotaExport:N0} assertions (fake HTTP/vault, temporary settings; zero site calls)");
            int gemini = await WindowsGeminiWebChecks.RunAsync().ConfigureAwait(false);
            Console.WriteLine($"PASS Windows Gemini web settings, refresh and logout: {gemini:N0} assertions (fake reader, temporary files)");
            int credits = await WindowsApiCreditChecks.RunAsync().ConfigureAwait(false);
            Console.WriteLine($"PASS Windows Claude/OpenAI/Google AI API credits: {credits:N0} assertions (synthetic only)");
            int quotaP0 = await WindowsQuotaP0Checks.RunAsync().ConfigureAwait(false);
            Console.WriteLine($"PASS Windows quota sources P0 characterization: {quotaP0:N0} assertions (synthetic packets, no site calls)");
            Console.WriteLine($"PASS ALL: {runningInstance + autoStart + shared + quotaHistory + tray + quotaClient + warningLog + quotaNotifications + quotaToast + quotaLayout + detailWrapping + smokePrivacy + notifications + quotaExport + gemini + credits + quotaP0:N0} assertions");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL: " + error);
            return 1;
        }
    }
}
