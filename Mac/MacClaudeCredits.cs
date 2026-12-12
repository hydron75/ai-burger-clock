using System.Text.Json;
using AppKit;

namespace AiBurgerClock;

// The "API 크레딧 · Claude" submenu of the menu-bar (right-click) menu, its monitor and its setting file. Manual only
// (the shared monitor): off until the user signs in, one read right after a completed sign-in, then only "지금 조회".
// Same behaviour as the Windows host (#281); the messages go to the popover's feedback line instead of a dialog, so
// nothing modal can hold up quitting.
internal sealed class MacClaudeCredits
{
    internal const string SettingsFile = "claude-api-credit-settings.json";
    internal const string PendingText = "Claude 로그아웃 정리를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다.";
    internal const string FailedText = "Claude 크레딧 로그인 또는 설정 처리에 실패했습니다.";
    internal const string SettingsUnreadableText = "Claude 크레딧 설정을 읽지 못해 조회를 껐습니다.";
    internal const string LoginFailedSuffix = "\n결제 페이지 접근 권한을 확인한 후 다시 시도해 주세요.";
    private const ApiCreditProvider Claude = ApiCreditProvider.Claude;

    private readonly IMacClaudeCreditWeb web;
    private readonly ApiCreditMonitor monitor;
    private readonly string settingsPath;
    // (text, is an error, open the popover so it is seen)
    private readonly Action<string, bool, bool> notify;
    private readonly CancellationTokenSource lifetime = new();
    private readonly MenuUpdater updater;
    private readonly NSMenuItem refresh;
    private readonly NSMenuItem login;
    private readonly NSMenuItem off;
    private readonly NSMenuItem logout;
    private ApiCreditProviderSettings settings;
    private Task action = Task.CompletedTask;
    private bool started;
    private bool stopped;

    internal MacClaudeCredits(UsageStore store, IMacClaudeCreditWeb web, Action<string, bool, bool> notify, Action changed)
    {
        this.web = web;
        this.notify = notify;
        settingsPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!, SettingsFile);
        try { settings = Load(settingsPath); }
        catch (Exception)
        {
            settings = new();
            SettingsUnreadable = true;
        }
        monitor = new(web, store, new ApiCreditSettings(Claude: settings));
        monitor.Changed += changed;

        refresh = new NSMenuItem(ApiCreditMenuText.RefreshLabel, (_, _) => Refresh());
        login = new NSMenuItem(ApiCreditMenuText.LoginLabel, (_, _) => Login());
        off = new NSMenuItem(ApiCreditMenuText.OffLabel, (_, _) => Off());
        logout = new NSMenuItem(ApiCreditMenuText.LogoutLabel, (_, _) => Logout());
        updater = new(UpdateMenu);
        string title = ApiCreditMenuText.MenuTitle + " · " + ProviderNames.ApiCredit(Claude);
        var submenu = new NSMenu(title) { AutoEnablesItems = false, Delegate = updater };
        foreach (NSMenuItem item in new[] { refresh, login, off, logout }) submenu.AddItem(item);
        MenuItem = new NSMenuItem(title) { Submenu = submenu };
        UpdateMenu();
    }

    internal NSMenuItem MenuItem { get; }
    internal bool SettingsUnreadable { get; }
    internal ApiCreditProviderSettings Settings => settings;
    // The running menu action (sign-in, off or logout); completed when idle.
    internal Task Action => action;

    internal ApiCreditSectionText? Section(DateTimeOffset now) => ApiCreditPanelModel.Section(monitor.Snapshot(), now);

    internal (bool Refresh, bool Login, bool Off, bool Logout) Items => (refresh.Enabled, login.Enabled, off.Enabled, logout.Enabled);

    // After the store is initialized. Restores the cached reading only; an unfinished logout is retried.
    internal void Start()
    {
        if (stopped || started) return;
        monitor.Start();
        started = true;
        if (SettingsUnreadable) notify(SettingsUnreadableText, true, false);
        if (settings.LogoutPending) action = ExecuteAsync(LogoutCoreAsync, openOnFailure: false);
        UpdateMenu();
    }

    // Sign-in stays usable while its window is open, to bring the window back from behind the browser.
    internal void UpdateMenu()
    {
        bool ready = started && action.IsCompleted && !stopped;
        ApiCreditState state = monitor.Snapshot().Single(item => item.Provider == Claude);
        bool active = state.Mode == ApiCreditSourceMode.Active;
        refresh.Enabled = off.Enabled = ready && active;
        login.Enabled = web.LoginOpen || (ready && !settings.LogoutPending &&
            (!active || state.Failure?.Kind == ApiCreditFailureKind.LoginRequired));
        logout.Enabled = ready;
    }

    internal void Refresh()
    {
        if (stopped) return;
        ApiCreditRefreshBlockReason reason = monitor.RequestProviderRefresh(Claude);
        if (reason != ApiCreditRefreshBlockReason.None)
            notify(ApiCreditPanelModel.RefreshBlockMessage(monitor.GetRefreshAvailability(Claude) with { Reason = reason }),
                false, true);
    }

    internal void Login()
    {
        if (web.LoginOpen) web.FocusLogin();
        else Begin(LoginCoreAsync);
    }

    internal void Off() => Begin(() =>
    {
        Persist(new());
        monitor.SetProviderOff(Claude);
        return Task.CompletedTask;
    });

    internal void Logout() => Begin(LogoutCoreAsync);

    private void Begin(Func<Task> operation)
    {
        if (started && action.IsCompleted && !stopped) action = ExecuteAsync(operation, openOnFailure: true);
        UpdateMenu();
    }

    private async Task ExecuteAsync(Func<Task> operation, bool openOnFailure)
    {
        // Lets the caller store this task first, so the menu sees the action as running.
        await Task.Yield();
        try { await operation(); }
        catch (Exception)
        {
            if (!lifetime.IsCancellationRequested)
                notify(settings.LogoutPending ? PendingText : FailedText, true, openOnFailure);
        }
    }

    private async Task LoginCoreAsync()
    {
        if (settings.LogoutPending) return;
        ApiCreditParseResult? result = await web.LoginAsync(lifetime.Token);
        if (result is null) return; // closed by the user: nothing changes
        lifetime.Token.ThrowIfCancellationRequested();
        if (!result.IsSuccess)
        {
            notify(ApiCreditPanelModel.FailureMessage(result.Failure!.Kind) + LoginFailedSuffix, true, true);
            return;
        }
        Persist(new(Enabled: true));
        monitor.SetProviderActive(Claude, triggerInitialRead: true);
    }

    // LogoutPending is saved first and stays until both the cached reading and the sign-in data are gone.
    private async Task LogoutCoreAsync()
    {
        Persist(new(LogoutPending: true));
        monitor.SetProviderOff(Claude);
        try
        {
            await monitor.WaitReadAsync(Claude, lifetime.Token);
            await monitor.ClearCacheAsync(Claude, lifetime.Token);
        }
        finally { await web.DeleteStoreAsync(); }
        Persist(new());
    }

    private void Persist(ApiCreditProviderSettings value)
    {
        Save(settingsPath, value);
        settings = value;
    }

    // A missing file is the default (off). A file that cannot be read as the setting throws.
    internal static ApiCreditProviderSettings Load(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            if (file.Length > 1024) throw new InvalidDataException();
            return JsonSerializer.Deserialize(file, ApiCreditJsonContext.Default.ApiCreditProviderSettings)
                ?? throw new InvalidDataException();
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
    }

    internal static void Save(string path, ApiCreditProviderSettings value)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value, ApiCreditJsonContext.Default.ApiCreditProviderSettings);
                file.Flush(true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal async Task StopAsync()
    {
        if (stopped) return;
        stopped = true;
        lifetime.Cancel();
        web.CloseLogin();
        await action;
        await monitor.StopAsync();
        monitor.Dispose();
        lifetime.Dispose();
    }
}
