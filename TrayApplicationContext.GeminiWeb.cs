namespace AiBurgerClock;

internal sealed partial class TrayApplicationContext
{
    private readonly CancellationTokenSource geminiWebLifetime = new();
    private IWindowsGeminiWebSession? geminiWebSession;
    private WindowsGeminiWebAccess? geminiWebAccess;
    private WindowsWarningLog? geminiWebWarnings;

    private AccountQuotaMonitor CreateWindowsQuotaMonitor(IAccountQuotaClient client, IWindowsGeminiWebSession? session)
    {
        string dataDirectory = Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!;
        var settingsStore = new WindowsGeminiWebSettingsStore(Path.Combine(dataDirectory, WindowsGeminiWebSettingsStore.FileName));
        geminiWebWarnings = new WindowsWarningLog(Path.Combine(dataDirectory, "logs"));
        WindowsGeminiWebSettings settings;
        try { settings = settingsStore.Load(); }
        catch
        {
            settings = new();
            ReportGeminiIssue("Gemini 웹 조회 설정을 읽지 못했습니다. 조회를 꺼 둡니다.");
        }

        geminiWebSession = session ?? new WindowsGeminiWebSession(statusWindow, dataDirectory, ReportGeminiIssue);
        statusWindow.UseGeminiWebQuota();
        var sources = AccountQuotaMonitor.CreateSources(client, store, geminiWebSession, settings.Enabled,
            geminiWebSession as IAntigravityUsagePageReader, settings.AntigravityEnabled,
            session is null ? WindowsAntigravitySession.Readiness : null);
        var quotas = new AccountQuotaMonitor(sources, store, utcNow, claudeAuthClient: client as IClaudeAuthClient,
            historyRecorder: new QuotaHistoryRecorder(store, geminiWebWarnings.Write));
        var access = new WindowsGeminiWebAccess(quotas, geminiWebSession, settingsStore, settings);
        geminiWebAccess = access;

        var root = new ToolStripMenuItem(GeminiWebText.MenuTitle);
        var login = new ToolStripMenuItem(GeminiWebText.LoginLabel);
        var off = new ToolStripMenuItem(GeminiWebText.OffLabel);
        var logout = new ToolStripMenuItem(GeminiWebText.LogoutLabel);
        var antigravity = new ToolStripMenuItem(AntigravityWebText.MenuLabel);
        root.DropDownItems.AddRange([login, off, logout, antigravity]);
        menu.Items.Insert(menu.Items.IndexOf(mobileExportMenuItem), root);

        void UpdateMenu()
        {
            var state = access.MenuState;
            login.Enabled = state.Login;
            off.Enabled = state.Off;
            logout.Enabled = state.Logout;
            antigravity.Enabled = access.CanToggleAntigravity;
            antigravity.Checked = access.AntigravityEnabled;
            antigravity.ToolTipText = antigravity.Enabled ? "" : AntigravityWebText.EnableGemini;
            root.ToolTipText = access.LogoutPending ? WindowsGeminiWebAccess.LogoutPendingText : "";
        }

        menu.Opening += (_, _) => UpdateMenu();
        root.DropDownOpening += (_, _) => UpdateMenu();
        login.Click += (_, _) =>
        {
            root.HideDropDown();
            menu.Close(ToolStripDropDownCloseReason.ItemClicked);
            if (exiting || disposed) return;
            statusWindow.BeginInvoke((Action)(() =>
                _ = RunGeminiActionAsync(access.LoginAsync, "Gemini 로그인 창을 열거나 설정을 저장하지 못했습니다.")));
        };
        off.Click += async (_, _) => await RunGeminiActionAsync(_ =>
        {
            access.TurnOff();
            return Task.CompletedTask;
        }, "Gemini 웹 조회 설정을 저장하지 못했습니다.");
        logout.Click += async (_, _) => await RunGeminiActionAsync(access.LogoutAsync, "Gemini 로그아웃 설정을 저장하지 못했습니다.");
        antigravity.Click += async (_, _) => await RunGeminiActionAsync(_ =>
        {
            access.ToggleAntigravity();
            UpdateMenu();
            return Task.CompletedTask;
        }, "Antigravity 웹 조회 설정을 저장하지 못했습니다.");
        UpdateMenu();
        return quotas;
    }

    private async Task RunGeminiActionAsync(Func<CancellationToken, Task> action, string failure)
    {
        if (exiting || disposed) return;
        var token = geminiWebLifetime.Token;
        try { await action(token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch
        {
            if (!exiting && !disposed)
                ReportGeminiIssue(geminiWebAccess is { LogoutPending: true } ? WindowsGeminiWebAccess.LogoutPendingText : failure);
        }
    }

    private void ReportGeminiIssue(string message)
    {
        geminiWebWarnings?.Write(message);
        statusWindow.SetFeedback(message, true);
    }

}
