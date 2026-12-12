using System.Text.Json;

namespace AiBurgerClock;

internal sealed class WindowsClaudeCredits
{
    private const ApiCreditProvider Claude = ApiCreditProvider.Claude;
    private readonly WindowsClaudeCreditWeb web;
    private readonly ApiCreditMonitor monitor;
    private readonly string settingsPath;
    private readonly CancellationTokenSource lifetime = new();
    private ApiCreditProviderSettings settings;
    private Task action = Task.CompletedTask;
    private bool started;
    internal const string Pending = "Claude 로그아웃 정리를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다.";
    internal ApiCreditSectionText? Section => ApiCreditPanelModel.Section(monitor.Snapshot(), DateTimeOffset.UtcNow);

    internal WindowsClaudeCredits(Control dispatcher, UsageStore store, Action changed)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!;
        settingsPath = Path.Combine(directory, "claude-api-credit-settings.json");
        web = new(dispatcher, directory);
        try { settings = Load(settingsPath); }
        catch { settings = new(); dispatcher.BeginInvoke(() => Warn("Claude 크레딧 설정을 읽지 못해 조회를 껐습니다.")); }
        monitor = new(web, store, new ApiCreditSettings(Claude: settings));
        monitor.Changed += changed;
    }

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

    private void Persist(ApiCreditProviderSettings value)
    {
        Save(settingsPath, value);
        settings = value;
    }

    internal void Start()
    {
        if (lifetime.IsCancellationRequested) return;
        monitor.Start();
        started = true;
        if (settings.LogoutPending) action = ExecuteAsync(LogoutAsync);
    }

    internal ToolStripMenuItem CreateMenu(Control dispatcher)
    {
        var root = new ToolStripMenuItem(ApiCreditMenuText.MenuTitle + " · " + ProviderNames.ApiCredit(Claude));
        var refresh = new ToolStripMenuItem(ApiCreditMenuText.RefreshLabel);
        var login = new ToolStripMenuItem(ApiCreditMenuText.LoginLabel);
        var off = new ToolStripMenuItem(ApiCreditMenuText.OffLabel);
        var logout = new ToolStripMenuItem(ApiCreditMenuText.LogoutLabel);
        root.DropDownItems.AddRange([refresh, login, off, logout]);
        root.DropDownOpening += (_, _) =>
        {
            bool ready = started && action.IsCompleted && !lifetime.IsCancellationRequested;
            var state = monitor.Snapshot().Single(s => s.Provider == Claude);
            bool active = state.Mode == ApiCreditSourceMode.Active;
            refresh.Enabled = off.Enabled = ready && active;
            login.Enabled = ready && !settings.LogoutPending &&
                (!active || state.Failure?.Kind == ApiCreditFailureKind.LoginRequired);
            logout.Enabled = ready;
        };
        refresh.Click += (_, _) =>
        {
            if (!lifetime.IsCancellationRequested && Refresh() is { Length: > 0 } message) Warn(message);
        };
        login.Click += (_, _) => dispatcher.BeginInvoke(() => Begin(LoginAsync));
        off.Click += (_, _) => Begin(() =>
        {
            Persist(new());
            monitor.SetProviderOff(Claude);
            return Task.CompletedTask;
        });
        logout.Click += (_, _) => Begin(LogoutAsync);
        return root;
    }

    internal string Refresh()
    {
        var reason = monitor.RequestProviderRefresh(Claude);
        return reason == ApiCreditRefreshBlockReason.None ? "" :
            ApiCreditPanelModel.RefreshBlockMessage(monitor.GetRefreshAvailability(Claude) with { Reason = reason });
    }

    private void Begin(Func<Task> operation)
    {
        if (started && action.IsCompleted && !lifetime.IsCancellationRequested) action = ExecuteAsync(operation);
    }

    private async Task ExecuteAsync(Func<Task> operation)
    {
        try { await operation(); }
        catch
        {
            if (!lifetime.IsCancellationRequested)
                Warn(settings.LogoutPending ? Pending : "Claude 크레딧 로그인 또는 설정 처리에 실패했습니다.");
        }
    }

    private static void Warn(string message) =>
        MessageBox.Show(message, ApiCreditMenuText.MenuTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);

    private async Task LoginAsync()
    {
        if (settings.LogoutPending || !await web.LoginAsync(lifetime.Token)) return;
        lifetime.Token.ThrowIfCancellationRequested();
        Persist(new(Enabled: true));
        ActivateAfterLogin(monitor);
    }

    internal static void ActivateAfterLogin(ApiCreditMonitor monitor) =>
        monitor.SetProviderActive(Claude, triggerInitialRead: true);

    internal static async Task CleanAsync(Func<Task> cache, Func<Task> profile)
    {
        try { await cache(); }
        finally { await profile(); }
    }

    private async Task LogoutAsync()
    {
        Persist(new(LogoutPending: true));
        monitor.SetProviderOff(Claude);
        await CleanAsync(async () =>
        {
            await monitor.WaitReadAsync(Claude, lifetime.Token);
            await monitor.ClearCacheAsync(Claude, lifetime.Token);
        }, () => web.DeleteProfileAsync(lifetime.Token));
        Persist(new());
    }

    internal async Task StopAsync()
    {
        lifetime.Cancel();
        await action;
        await monitor.StopAsync();
        monitor.Dispose();
        web.Dispose();
        lifetime.Dispose();
    }
}
