using System.Text.Json;

namespace AiBurgerClock;

internal sealed class WindowsApiCredits : IApiCreditPageReader
{
    private sealed class Session(Control dispatcher, string directory, CreditSite site)
    {
        internal readonly WindowsCreditWeb Web = new(dispatcher, directory, site);
        internal readonly string SettingsPath = Path.Combine(directory, site.SettingsFile);
        internal ApiCreditProviderSettings Settings = new();
        internal Task Action = Task.CompletedTask;

        internal void Persist(ApiCreditProviderSettings value)
        {
            Save(SettingsPath, value);
            Settings = value;
        }
    }

    private readonly Dictionary<ApiCreditProvider, Session> sessions = new();
    private readonly ApiCreditMonitor monitor;
    private readonly CancellationTokenSource lifetime = new();
    private bool started;

    internal ApiCreditSectionText? Section => ApiCreditPanelModel.Section(monitor.Snapshot(), DateTimeOffset.UtcNow);

    internal WindowsApiCredits(Control dispatcher, UsageStore store, Action changed)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!;
        foreach (var site in CreditSite.Supported)
        {
            var session = new Session(dispatcher, directory, site);
            sessions.Add(site.Provider, session);
            try { session.Settings = Load(session.SettingsPath); }
            catch { dispatcher.BeginInvoke(() => Warn($"{site.Provider} 크레딧 설정을 읽지 못해 조회를 껐습니다.")); }
        }
        monitor = new(this, store, new ApiCreditSettings(
            Claude: sessions[ApiCreditProvider.Claude].Settings,
            OpenAI: sessions[ApiCreditProvider.OpenAI].Settings));
        monitor.Changed += changed;
    }

    public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken token) =>
        sessions.TryGetValue(provider, out var session)
            ? session.Web.LoadAsync(provider, url, script, token)
            : Task.FromResult(ApiCreditPageLoad.LoadFailed);

    internal static ApiCreditProviderSettings Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1024) throw new InvalidDataException();
            return JsonSerializer.Deserialize(file, ApiCreditJsonContext.Default.ApiCreditProviderSettings)
                ?? throw new InvalidDataException();
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
    }

    internal static void Save(string path, ApiCreditProviderSettings value)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value, ApiCreditJsonContext.Default.ApiCreditProviderSettings);
                file.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    internal void Start()
    {
        if (lifetime.IsCancellationRequested) return;
        monitor.Start();
        started = true;
        foreach (var (provider, session) in sessions)
            if (session.Settings.LogoutPending) Begin(provider, () => LogoutAsync(provider));
    }

    internal ToolStripMenuItem CreateMenu(Control dispatcher, ApiCreditProvider provider)
    {
        var session = sessions[provider];
        var root = new ToolStripMenuItem(ApiCreditMenuText.MenuTitle + " · " + provider);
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
            login.Enabled = ready && !session.Settings.LogoutPending &&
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

    internal void TurnOff(ApiCreditProvider provider)
    {
        sessions[provider].Persist(new());
        monitor.SetProviderOff(provider);
    }

    internal string Refresh(ApiCreditProvider provider)
    {
        var reason = monitor.RequestProviderRefresh(provider);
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
                    ? $"{provider} 로그아웃 정리를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다."
                    : $"{provider} 크레딧 로그인 또는 설정 처리에 실패했습니다.");
        }
    }

    private static void Warn(string message) =>
        MessageBox.Show(message, ApiCreditMenuText.MenuTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);

    private async Task LoginAsync(ApiCreditProvider provider)
    {
        var session = sessions[provider];
        if (session.Settings.LogoutPending || !await session.Web.LoginAsync(lifetime.Token)) return;
        lifetime.Token.ThrowIfCancellationRequested();
        session.Persist(new(Enabled: true));
        ActivateAfterLogin(monitor, provider);
    }

    internal static void ActivateAfterLogin(ApiCreditMonitor monitor, ApiCreditProvider provider) =>
        monitor.SetProviderActive(provider, triggerInitialRead: true);

    internal static async Task CleanAsync(Func<Task> cache, Func<Task> profile)
    {
        try { await cache(); }
        finally { await profile(); }
    }

    internal async Task LogoutAsync(ApiCreditProvider provider)
    {
        var session = sessions[provider];
        session.Persist(new(LogoutPending: true));
        monitor.SetProviderOff(provider);
        await CleanAsync(async () =>
        {
            await monitor.WaitReadAsync(provider, lifetime.Token);
            await monitor.ClearCacheAsync(provider, lifetime.Token);
        }, () => session.Web.DeleteProfileAsync(lifetime.Token));
        session.Persist(new());
    }

    internal async Task StopAsync()
    {
        lifetime.Cancel();
        await Task.WhenAll(sessions.Values.Select(session => session.Action));
        await monitor.StopAsync();
        monitor.Dispose();
        foreach (var session in sessions.Values) session.Web.Dispose();
        lifetime.Dispose();
    }
}
