using AppKit;

namespace AiBurgerClock;

// What the controller needs from the rest of the app. The real one (MacGeminiWebBackend) is wired to the monitor, the
// store, the two readers and the login window; the native smoke drives the controller with a recording fake.
internal interface IMacGeminiWebBackend
{
    bool LoginOpen { get; }
    void SetEnabled(bool enabled);
    Task DeleteCacheAsync();
    void SaveMissedDeletion();
    void ShowLogin(Action succeeded);
    void CloseLogin();
    Task WaitReadsAsync();
    Task<bool> RemoveDataStoreAsync();
}

// The "Gemini 사용량" submenu of the menu-bar (right-click) menu and what its items do:
//   로그인…  open the sign-in window; on success the reader is switched on and the setting saved.
//   끄기     switch the reader off. The login (data store) and the cached reading stay.
//   로그아웃 the reader off, delete its cached reading, release every web view, then remove the app's web data store.
// The Gemini reader is switched on only through a completed login, never by a setting alone. Antigravity is read through
// its own official CLI and none of these items touch it.
internal sealed class MacGeminiWebController
{
    private readonly MacGeminiWebSettings settings;
    private readonly IMacGeminiWebBackend backend;
    private readonly Action<string, bool> feedback;
    private readonly NSMenuItem login;
    private readonly NSMenuItem off;
    private readonly NSMenuItem logout;
    private readonly MenuUpdater updater;
    private bool busy;
    private bool stopping;
    private Task logoutRun = Task.CompletedTask;
    private int loginAttempt;

    internal MacGeminiWebController(MacGeminiWebSettings settings, IMacGeminiWebBackend backend, Action<string, bool> feedback)
    {
        this.settings = settings;
        this.backend = backend;
        this.feedback = feedback;
        login = new NSMenuItem(GeminiWebText.LoginLabel, (_, _) => Login());
        off = new NSMenuItem(GeminiWebText.OffLabel, (_, _) => Off());
        logout = new NSMenuItem(GeminiWebText.LogoutLabel, (_, _) => _ = LogoutAsync());
        updater = new(UpdateMenu);
        var submenu = new NSMenu(GeminiWebText.MenuTitle) { AutoEnablesItems = false, Delegate = updater };
        submenu.AddItem(login);
        submenu.AddItem(off);
        submenu.AddItem(logout);
        MenuItem = new NSMenuItem(GeminiWebText.MenuTitle) { Submenu = submenu };
        UpdateMenu();
    }

    internal NSMenuItem MenuItem { get; }

    // App shutdown: an open sign-in window must not outlive the app's teardown, no sign-in or logout starts any more, and a
    // logout already running gets up to the limit to finish deleting. Cut off by the limit it keeps the session flag, as any
    // unfinished logout does.
    internal async Task StopAsync(TimeSpan limit)
    {
        stopping = true;
        backend.CloseLogin();
        try { await logoutRun.WaitAsync(limit); }
        catch (Exception) { /* over the limit, or the logout itself failed: the quit goes on */ }
        backend.SaveMissedDeletion();
    }

    internal bool Enabled => settings.Enabled;

    internal bool HasSession => settings.HasSession;

    // Which items can be used: sign-in while no sign-in window is open, "끄기" only while on, "로그아웃" always (a session
    // may sit in the web data store even when no login was confirmed here), nothing while a logout is running.
    internal static (bool Login, bool Off, bool Logout) ItemsFor(bool enabled, bool loginOpen, bool busy) =>
        busy ? (false, false, false) : (!loginOpen, enabled, true);

    internal (bool Login, bool Off, bool Logout) Items => (login.Enabled, off.Enabled, logout.Enabled);

    internal void UpdateMenu()
    {
        var (canLogin, canOff, canLogout) = ItemsFor(settings.Enabled, backend.LoginOpen, busy);
        login.Enabled = canLogin;
        off.Enabled = canOff;
        logout.Enabled = canLogout;
    }

    internal void Login()
    {
        if (busy || stopping) return;
        int attempt = ++loginAttempt;
        backend.ShowLogin(() => OnLoginSucceeded(attempt));
        UpdateMenu();
    }

    // A later 끄기 or 로그아웃 wins: a sign-in opened before it no longer switches the reader on when it completes.
    private void OnLoginSucceeded(int attempt)
    {
        if (attempt != loginAttempt) return;
        bool saved = settings.Save(enabled: true, hasSession: true);
        backend.SetEnabled(true);
        feedback(saved ? "Gemini 사용량 조회를 켰습니다."
            : "Gemini 사용량 조회를 켰지만 설정을 저장하지 못했습니다. 다음 실행 때 다시 로그인해야 할 수 있습니다.", !saved);
        UpdateMenu();
    }

    internal void Off()
    {
        if (busy || !settings.Enabled) return;
        loginAttempt++;
        backend.SetEnabled(false);
        bool saved = settings.Save(enabled: false, hasSession: settings.HasSession);
        feedback(saved ? "Gemini 사용량 조회를 껐습니다. 로그인 정보는 유지됩니다."
            : "Gemini 사용량 조회를 껐지만 설정을 저장하지 못했습니다.", !saved);
        UpdateMenu();
    }

    internal Task LogoutAsync() => busy || stopping ? Task.CompletedTask : logoutRun = RunLogoutAsync();

    private async Task RunLogoutAsync()
    {
        busy = true;
        loginAttempt++;
        UpdateMenu();
        try
        {
            backend.SetEnabled(false);
            bool offSaved = settings.Save(enabled: false, hasSession: settings.HasSession);
            backend.CloseLogin();
            // Every step runs even if an earlier one failed: a database error must not keep the login session on disk.
            bool cacheDeleted = await Succeeded(backend.DeleteCacheAsync);
            await Succeeded(backend.WaitReadsAsync);
            bool storeRemoved = false;
            try { storeRemoved = await backend.RemoveDataStoreAsync(); }
            catch (Exception) { /* reported below */ }
            if (storeRemoved && cacheDeleted)
            {
                bool saved = settings.Save(enabled: false, hasSession: false);
                feedback(saved ? "Gemini 로그아웃: 저장된 로그인 정보와 한도 기록을 삭제했습니다."
                    : "Gemini 로그인 정보는 삭제했지만 설정을 저장하지 못했습니다.", !saved);
            }
            else
            {
                if (!offSaved) feedback("Gemini 설정을 저장하지 못했습니다.", true);
                feedback(storeRemoved ? "Gemini 한도 기록 삭제를 확인하지 못했습니다. 로그아웃을 다시 실행하세요."
                    : "Gemini 로그인 정보 삭제를 확인하지 못했습니다. 로그아웃을 다시 실행하세요.", true);
            }
        }
        finally
        {
            busy = false;
            UpdateMenu();
        }
    }

    private static async Task<bool> Succeeded(Func<Task> step)
    {
        try
        {
            await step();
            return true;
        }
        catch (Exception) { return false; }
    }
}

// The sign-in window can be closed by the user at any time: look at the state again whenever the submenu opens.
internal sealed class MenuUpdater(Action update) : NSMenuDelegate
{
    public override void NeedsUpdate(NSMenu menu) => update();
}

// The real backend: the monitor (created after start-up, hence the getter), the store the monitor writes its caches
// through, the reader and the login window.
internal sealed class MacGeminiWebBackend(Func<AccountQuotaMonitor?> monitor, UsageStore store, MacGeminiUsageReader reader,
    MacGeminiLoginWindow loginWindow) : IMacGeminiWebBackend
{
    // The monitor takes over the same cache, including any unsaved startup logout.
    internal GeminiWebQuotaSource Source { get; } = new(reader, store);

    public bool LoginOpen => loginWindow.IsOpen;

    // Only a registered web source can be switched: a monitor without the reader (Unavailable) is left alone.
    public void SetEnabled(bool enabled)
    {
        if (monitor() is { } running && Mode(running) != QuotaSourceMode.Unavailable)
            running.SetMode(QuotaProvider.Gemini, enabled ? QuotaSourceMode.Active : QuotaSourceMode.Off);
    }

    // The monitor accepts this only after the source was switched off, which logout does first. Without a monitor (start-up
    // not finished) or without such a source the same cache entry is deleted through the same store. Never cancelled: the
    // app's quit cancels its lifetime first and then waits for a running logout.
    public async Task DeleteCacheAsync() =>
        await (monitor() is { } running && Mode(running) != QuotaSourceMode.Unavailable
            ? running.ClearCacheAsync(QuotaProvider.Gemini) : Source.Cache.DeleteAsync(CancellationToken.None));

    public void SaveMissedDeletion()
    {
        // A registered source is flushed by the monitor after its last write.
        if (monitor() is not { } running || Mode(running) == QuotaSourceMode.Unavailable)
            Source.Cache.SaveMissedDeletion();
    }

    private static QuotaSourceMode Mode(AccountQuotaMonitor running) =>
        running.Snapshot().Single(state => state.Provider == QuotaProvider.Gemini).Mode;

    public void ShowLogin(Action succeeded) => loginWindow.Show(succeeded);

    public void CloseLogin() => loginWindow.Close();

    public Task WaitReadsAsync() => reader.WaitIdleAsync(TimeSpan.FromSeconds(MacGeminiPageReading.TotalTimeoutSeconds + 5));

    public Task<bool> RemoveDataStoreAsync() => reader.RemoveDataStoreAsync();
}
