using System.Text.Json;
using AppKit;

namespace AiBurgerClock;

// Common contract for Mac API credit sources (local WebView providers and remote read-only providers).
internal interface IMacApiCreditSource
{
    ApiCreditProvider Provider { get; }
    NSMenuItem MenuItem { get; }
    ApiCreditState State { get; }
    void Start();
    Task StopAsync();
}

// One provider's "API 크레딧 · …" submenu of the menu-bar (right-click) menu, its monitor and its setting file. Manual
// only (the shared monitor): off until the user signs in, one read right after a completed sign-in, then only
// "지금 조회". Same behaviour as the Windows host (#281); the messages go to the popover's feedback line instead of a
// dialog, so nothing modal can hold up quitting. Every provider has its own instance, so none touches another's sign-in,
// setting or saved reading.
internal sealed class MacApiCredits : IMacApiCreditSource
{
    internal const string LoginFailedSuffix = "\n결제 페이지 접근 권한을 확인한 후 다시 시도해 주세요.";

    private readonly MacApiCreditSite site;
    private readonly IMacApiCreditWeb web;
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
    // Google only: the billing account the user confirmed, which the saved reading belongs to. Kept in that provider's
    // setting file and nowhere else, until logout.
    private string? accountId;
    private Task action = Task.CompletedTask;
    private bool started;
    private bool stopped;

    // The Claude names are those of 0.16.0, so its setting survives the update.
    internal static string SettingsFile(MacApiCreditSite site) => site.Key + "-api-credit-settings.json";
    internal static string PendingText(MacApiCreditSite site) => site.Name + " 로그아웃 정리를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다.";
    internal static string FailedText(MacApiCreditSite site) => site.Name + " 크레딧 로그인 또는 설정 처리에 실패했습니다.";
    internal static string SettingsUnreadableText(MacApiCreditSite site) => site.Name + " 크레딧 설정을 읽지 못해 조회를 껐습니다. 로그아웃한 뒤 다시 로그인해 주세요.";

    internal MacApiCredits(MacApiCreditSite site, UsageStore store, IMacApiCreditWeb web, Action<string, bool, bool> notify,
        Action changed)
    {
        this.site = site;
        this.web = web;
        this.notify = notify;
        settingsPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!, SettingsFile(site));
        try { (settings, accountId) = Load(site, settingsPath); }
        catch (Exception)
        {
            settings = new();
            SettingsUnreadable = true;
        }
        if (site.PicksAccount)
            monitor = new(web, store, new ApiCreditSettings(GoogleAi: settings, GoogleBillingAccountId: accountId),
                autoRefreshMinute: ApiCreditMonitor.MacAutoRefreshMinute);
        else
        {
            // Claude's page draws no balance while the screen is off or locked; Google's does (MACOS_PORT 134).
            var visible = new MacVisibleReads(web, MacScreenState.IsVisible, () => State);
            monitor = new(visible, new MacApiCreditStore(store), new ApiCreditSettings(Claude: settings),
                autoRefreshMinute: ApiCreditMonitor.MacAutoRefreshMinute, waitForWake: visible.WaitAsync);
        }
        monitor.Changed += changed;

        refresh = new NSMenuItem(ApiCreditMenuText.RefreshLabel, (_, _) => Refresh());
        login = new NSMenuItem(ApiCreditMenuText.LoginLabel, (_, _) => Login());
        off = new NSMenuItem(ApiCreditMenuText.OffLabel, (_, _) => Off());
        logout = new NSMenuItem(ApiCreditMenuText.LogoutLabel, (_, _) => Logout());
        updater = new(UpdateMenu);
        string title = ApiCreditMenuText.MenuTitle + " · " + site.Name;
        var submenu = new NSMenu(title) { AutoEnablesItems = false, Delegate = updater };
        foreach (NSMenuItem item in new[] { refresh, login, off, logout }) submenu.AddItem(item);
        MenuItem = new NSMenuItem(title) { Submenu = submenu };
        UpdateMenu();
    }

    public NSMenuItem MenuItem { get; }
    // Blocks sign-in until a logout completes: the unreadable file may have held an unfinished one.
    internal bool SettingsUnreadable { get; private set; }
    internal ApiCreditProviderSettings Settings => settings;
    // The running menu action (sign-in, off or logout); completed when idle.
    internal Task Action => action;

    public ApiCreditProvider Provider => site.Provider;
    internal MacApiCreditSite Site => site;
    internal IReadOnlyList<ApiCreditProvider> StartedProviders => monitor.StartedProviders;
    public ApiCreditState State => monitor.Snapshot().Single(item => item.Provider == site.Provider);

    // One popover section for every provider that is on, in the shared provider order.
    internal static ApiCreditSectionText? Section(IEnumerable<IMacApiCreditSource> sources, DateTimeOffset now) =>
        ApiCreditPanelModel.Section(sources.Select(source => source.State).ToArray(), now);

    internal (bool Refresh, bool Login, bool Off, bool Logout) Items => (refresh.Enabled, login.Enabled, off.Enabled, logout.Enabled);

    // After the store is initialized. Restores the cached reading only; an unfinished logout is retried.
    public void Start()
    {
        if (stopped || started) return;
        monitor.Start(site.Provider);
        started = true;
        if (SettingsUnreadable) notify(SettingsUnreadableText(site), true, false);
        if (settings.LogoutPending) action = ExecuteAsync(LogoutCoreAsync, openOnFailure: false);
        UpdateMenu();
    }

    // Sign-in stays usable while its window is open, to bring the window back from behind the browser.
    internal void UpdateMenu()
    {
        bool ready = started && action.IsCompleted && !stopped;
        ApiCreditState state = State;
        bool active = state.Mode == ApiCreditSourceMode.Active;
        refresh.Enabled = off.Enabled = ready && active;
        login.Enabled = web.LoginOpen || (ready && !settings.LogoutPending && !SettingsUnreadable &&
            (!active || state.Failure?.Kind == ApiCreditFailureKind.LoginRequired));
        logout.Enabled = ready;
    }

    internal void Refresh()
    {
        if (stopped) return;
        ApiCreditRefreshBlockReason reason = monitor.RequestProviderRefresh(site.Provider);
        if (reason != ApiCreditRefreshBlockReason.None)
            notify(ApiCreditPanelModel.RefreshBlockMessage(monitor.GetRefreshAvailability(site.Provider) with { Reason = reason }),
                false, true);
    }

    internal void Login()
    {
        if (web.LoginOpen) web.FocusLogin();
        else Begin(LoginCoreAsync);
    }

    internal void Off() => Begin(() =>
    {
        Persist(new(), accountId);
        monitor.SetProviderOff(site.Provider);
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
                notify(settings.LogoutPending ? PendingText(site) : FailedText(site), true, openOnFailure);
        }
    }

    private async Task LoginCoreAsync()
    {
        if (settings.LogoutPending || SettingsUnreadable) return;
        MacApiCreditLogin? signedIn = await web.LoginAsync(lifetime.Token);
        if (signedIn is null) return; // closed by the user: nothing changes
        lifetime.Token.ThrowIfCancellationRequested();
        ApiCreditParseResult result = signedIn.Result;
        if (!result.IsSuccess)
        {
            notify(ApiCreditPanelModel.FailureMessage(result.Failure!.Kind) + LoginFailedSuffix, true, true);
            return;
        }
        // A saved reading of another billing account must not come back as this one's, even when the first read is not
        // run (same order as Windows: off, wait for a running read, delete, on). Claude reports no account, so a sign-in
        // from off always counts as another one.
        if (site.PicksAccount ? signedIn.AccountId != accountId : State.Mode != ApiCreditSourceMode.Active)
        {
            Persist(new(), accountId);
            monitor.SetProviderOff(site.Provider);
            await monitor.WaitReadAsync(site.Provider, lifetime.Token);
            await monitor.ClearCacheAsync(site.Provider, lifetime.Token);
        }
        Persist(new(Enabled: true), signedIn.AccountId);
        monitor.SetProviderActive(site.Provider, signedIn.AccountId, triggerInitialRead: true);
    }

    // LogoutPending is saved first and stays until both the cached reading and the sign-in data are gone.
    private async Task LogoutCoreAsync()
    {
        Persist(new(LogoutPending: true));
        monitor.SetProviderOff(site.Provider, clearGoogleBillingAccountId: true);
        try
        {
            await monitor.WaitReadAsync(site.Provider, lifetime.Token);
            await monitor.ClearCacheAsync(site.Provider, lifetime.Token);
        }
        finally { await web.DeleteStoreAsync(); }
        Persist(new());
        SettingsUnreadable = false;
    }

    // Off keeps the billing account; logout drops it.
    private void Persist(ApiCreditProviderSettings value, string? account = null)
    {
        Save(site, settingsPath, value, account);
        settings = value;
        accountId = account;
    }

    // A missing file is the default (off). A file that cannot be read as the setting throws. Google's file also holds the
    // billing account; the others keep the form of 0.16.0.
    internal static (ApiCreditProviderSettings Settings, string? AccountId) Load(MacApiCreditSite site, string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            if (file.Length > 1024) throw new InvalidDataException();
            if (!site.PicksAccount)
                return (JsonSerializer.Deserialize(file, ApiCreditJsonContext.Default.ApiCreditProviderSettings)
                    ?? throw new InvalidDataException(), null);
            ApiCreditSettings? all = JsonSerializer.Deserialize(file, ApiCreditJsonContext.Default.ApiCreditSettings);
            if (all?.GoogleAi is not { } google ||
                (google.Enabled && !ApiCreditPages.IsValidGoogleBillingAccountId(all.GoogleBillingAccountId)))
                throw new InvalidDataException();
            return (google, all.GoogleBillingAccountId);
        }
        catch (FileNotFoundException) { return (new(), null); }
        catch (DirectoryNotFoundException) { return (new(), null); }
    }

    internal static void Save(MacApiCreditSite site, string path, ApiCreditProviderSettings value, string? account)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (site.PicksAccount)
                    JsonSerializer.Serialize(file, new ApiCreditSettings(GoogleAi: value, GoogleBillingAccountId: account),
                        ApiCreditJsonContext.Default.ApiCreditSettings);
                else JsonSerializer.Serialize(file, value, ApiCreditJsonContext.Default.ApiCreditProviderSettings);
                file.Flush(true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public async Task StopAsync()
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
