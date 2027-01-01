using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AiBurgerClock;

internal sealed class WindowsApiCredits : IApiCreditPageReader, IDisposable
{
    private sealed class Session(Control dispatcher, string directory, CreditSite site)
    {
        internal readonly WindowsCreditWeb Web = new(dispatcher, directory, site);
        internal readonly string SettingsPath = Path.Combine(directory, site.SettingsFile);
        internal ApiCreditProviderSettings Settings = new();
        internal bool SettingsUnreadable;
        internal string? AccountId;
        internal Task Action = Task.CompletedTask;

        internal void Persist(ApiCreditProviderSettings value, string? accountId = null)
        {
            if (site.Provider == ApiCreditProvider.GoogleAi)
                SaveGoogle(SettingsPath, value, accountId);
            else
                Save(SettingsPath, value);
            AccountId = accountId;
            Settings = value;
        }
    }

    private readonly Dictionary<ApiCreditProvider, Session> sessions = new();
    private readonly ApiCreditMonitor monitor;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Action changed;
    private bool started, disposed;

    internal WindowsCreditExportBridge Export { get; }
    internal ApiCreditSectionText? Section => ApiCreditPanelModel.Section(monitor.Snapshot(), DateTimeOffset.UtcNow);

    internal WindowsApiCredits(Control dispatcher, UsageStore store, Action changed, IApiCreditPageReader? syntheticReader = null,
        Action<string>? settingsWarning = null)
    {
        settingsWarning ??= message => dispatcher.BeginInvoke(() => Warn(message));
        string directory = Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!;
        foreach (var site in CreditSite.Supported)
        {
            var session = new Session(dispatcher, directory, site);
            sessions.Add(site.Provider, session);
            try
            {
                if (site == CreditSite.Google)
                {
                    var stored = LoadGoogle(session.SettingsPath);
                    session.Settings = stored.GoogleAi ?? new();
                    session.AccountId = stored.GoogleBillingAccountId;
                }
                else session.Settings = Load(session.SettingsPath);
            }
            catch
            {
                // Only a persisted logout may trigger automatic cleanup at startup.
                session.SettingsUnreadable = true;
                settingsWarning($"{ProviderNames.ApiCredit(site.Provider)} 크레딧 설정을 읽지 못해 조회를 껐습니다. 로그아웃한 뒤 다시 로그인해 주세요.");
            }
        }
        var google = sessions[ApiCreditProvider.GoogleAi];
        monitor = new(syntheticReader ?? this, store, new ApiCreditSettings(
            Claude: sessions[ApiCreditProvider.Claude].Settings,
            OpenAI: sessions[ApiCreditProvider.OpenAI].Settings,
            GoogleAi: google.Settings, GoogleBillingAccountId: google.AccountId),
            autoRefreshMinute: syntheticReader is null ? ApiCreditMonitor.WindowsAutoRefreshMinute : null);
        Export = new(monitor);
        this.changed = changed;
        monitor.Changed += changed;
    }

    public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken token) =>
        sessions.TryGetValue(provider, out var session)
            ? session.Web.LoadAsync(provider, url, script, token)
            : Task.FromResult(ApiCreditPageLoad.LoadFailed);

    internal static ApiCreditProviderSettings Load(string path) =>
        Load(path, ApiCreditJsonContext.Default.ApiCreditProviderSettings, new ApiCreditProviderSettings());

    internal static ApiCreditSettings LoadGoogle(string path)
    {
        var stored = Load(path, ApiCreditJsonContext.Default.ApiCreditSettings, new ApiCreditSettings());
        if (stored.GoogleBillingAccountId is not null && !ApiCreditPages.IsValidGoogleBillingAccountId(stored.GoogleBillingAccountId))
            return new(GoogleAi: new(LogoutPending: stored.GoogleAi?.LogoutPending == true));
        return stored;
    }

    private static T Load<T>(string path, JsonTypeInfo<T> type, T fallback) where T : class
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1024) throw new InvalidDataException();
            return JsonSerializer.Deserialize(file, type)
                ?? throw new InvalidDataException();
        }
        catch (FileNotFoundException) { return fallback; }
        catch (DirectoryNotFoundException) { return fallback; }
    }

    internal static void Save(string path, ApiCreditProviderSettings value) =>
        Save(path, value, ApiCreditJsonContext.Default.ApiCreditProviderSettings);

    internal static void SaveGoogle(string path, ApiCreditProviderSettings value, string? accountId) =>
        Save(path, new ApiCreditSettings(GoogleAi: value, GoogleBillingAccountId: accountId), ApiCreditJsonContext.Default.ApiCreditSettings);

    private static void Save<T>(string path, T value, JsonTypeInfo<T> type)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value, type);
                file.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    internal void Start()
    {
        if (lifetime.IsCancellationRequested) return;
        monitor.Start();
        started = true;
        foreach (var (provider, session) in sessions)
            if (session.Settings.LogoutPending) Begin(provider, () => LogoutAsync(provider, notify: false));
    }

    internal bool LoginBlocked(ApiCreditProvider provider) =>
        sessions[provider].SettingsUnreadable || sessions[provider].Settings.LogoutPending;

    internal ToolStripMenuItem CreateMenu(Control dispatcher, ApiCreditProvider provider)
    {
        var session = sessions[provider];
        var root = new ToolStripMenuItem(ApiCreditMenuText.MenuTitle + " · " + ProviderNames.ApiCredit(provider));
        var refresh = new ToolStripMenuItem(ApiCreditMenuText.RefreshLabel);
        var login = new ToolStripMenuItem(ApiCreditMenuText.LoginLabel);
        var off = new ToolStripMenuItem(ApiCreditMenuText.OffLabel);
        var logout = new ToolStripMenuItem(ApiCreditMenuText.LogoutLabel);
        root.DropDownItems.AddRange([refresh, login, off, logout]);
        root.DropDownOpening += (_, _) =>
        {
            bool ready = started && session.Action.IsCompleted && !lifetime.IsCancellationRequested;
            var state = monitor.Snapshot().Single(s => s.Provider == provider);
            bool active = state.Mode == ApiCreditSourceMode.Active;
            refresh.Enabled = off.Enabled = ready && active;
            login.Enabled = ready && !LoginBlocked(provider) &&
                (!active || state.Failure?.Kind == ApiCreditFailureKind.LoginRequired);
            logout.Enabled = ready;
        };
        refresh.Click += (_, _) =>
        {
            if (!lifetime.IsCancellationRequested && Refresh(provider) is { Length: > 0 } message) Warn(message);
        };
        login.Click += (_, _) => dispatcher.BeginInvoke(() => Begin(provider, () => LoginAsync(provider)));
        off.Click += (_, _) => Begin(provider, () =>
        {
            TurnOff(provider);
            return Task.CompletedTask;
        });
        logout.Click += (_, _) => Begin(provider, () => LogoutAsync(provider));
        return root;
    }

    internal void TurnOff(ApiCreditProvider provider, bool notify = true)
    {
        var session = sessions[provider];
        session.Persist(new(), session.AccountId);
        Export.Off(provider, notify);
    }

    internal string Refresh(ApiCreditProvider provider)
    {
        var reason = Export.Refresh(provider);
        return reason == ApiCreditRefreshBlockReason.None ? "" :
            ApiCreditPanelModel.RefreshBlockMessage(monitor.GetRefreshAvailability(provider) with { Reason = reason });
    }

    private void Begin(ApiCreditProvider provider, Func<Task> operation)
    {
        var session = sessions[provider];
        if (started && session.Action.IsCompleted && !lifetime.IsCancellationRequested)
            session.Action = ExecuteAsync(provider, operation);
    }

    private async Task ExecuteAsync(ApiCreditProvider provider, Func<Task> operation)
    {
        try { await operation(); }
        catch
        {
            if (!lifetime.IsCancellationRequested)
                Warn(sessions[provider].Settings.LogoutPending
                    ? $"{ProviderNames.ApiCredit(provider)} 로그아웃 정리를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다."
                    : $"{ProviderNames.ApiCredit(provider)} 크레딧 로그인 또는 설정 처리에 실패했습니다.");
        }
    }

    private static void Warn(string message) =>
        MessageBox.Show(message, ApiCreditMenuText.MenuTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);

    private async Task LoginAsync(ApiCreditProvider provider)
    {
        var session = sessions[provider];
        if (LoginBlocked(provider)) return;
        var target = await session.Web.LoginAsync(lifetime.Token);
        if (target is null) return;
        lifetime.Token.ThrowIfCancellationRequested();
        bool googleAccountChanged = provider == ApiCreditProvider.GoogleAi && session.AccountId != target.AccountId;
        if (googleAccountChanged) TurnOff(provider, notify: false);
        await PrepareLoginAsync(monitor, provider, googleAccountChanged, lifetime.Token);
        lifetime.Token.ThrowIfCancellationRequested();
        session.Persist(new(Enabled: true), target.AccountId);
        Export.Forget(provider);
        ActivateAfterLogin(monitor, provider, target.AccountId);
    }

    internal static async Task PrepareLoginAsync(ApiCreditMonitor monitor, ApiCreditProvider provider,
        bool googleAccountChanged, CancellationToken token)
    {
        // An off Claude or OpenAI session can sign in to a different account without a comparable ID.
        bool clearBalance = provider == ApiCreditProvider.GoogleAi
            ? googleAccountChanged
            : monitor.Snapshot().Single(state => state.Provider == provider).Mode == ApiCreditSourceMode.Off;
        if (!clearBalance) return;
        await monitor.WaitReadAsync(provider, token);
        await monitor.ClearCacheAsync(provider, token);
    }

    internal static void ActivateAfterLogin(ApiCreditMonitor monitor, ApiCreditProvider provider, string? accountId = null) =>
        monitor.SetProviderActive(provider, accountId, triggerInitialRead: true);

    internal static async Task CleanAsync(Func<Task> cache, Func<Task> profile)
    {
        try { await cache(); }
        finally { await profile(); }
    }

    internal async Task LogoutAsync(ApiCreditProvider provider, bool notify = true)
    {
        var session = sessions[provider];
        session.Persist(new(LogoutPending: true));
        Export.Off(provider, notify);
        await CleanAsync(async () =>
        {
            await monitor.WaitReadAsync(provider, lifetime.Token);
            await monitor.ClearCacheAsync(provider, lifetime.Token);
        }, () => session.Web.DeleteProfileAsync(lifetime.Token));
        session.Persist(new());
        session.SettingsUnreadable = false;
    }

    internal async Task StopAsync()
    {
        if (disposed) return;
        lifetime.Cancel();
        await Task.WhenAll(sessions.Values.Select(session => session.Action));
        await monitor.StopAsync();
        Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        monitor.Changed -= changed;
        Export.Dispose();
        lifetime.Cancel();
        monitor.Dispose();
        foreach (var session in sessions.Values) session.Web.Dispose();
        lifetime.Dispose();
    }
}
