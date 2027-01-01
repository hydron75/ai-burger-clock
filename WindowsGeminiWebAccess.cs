using System.Text.Json;

namespace AiBurgerClock;

// Keep the legacy key when writing Gemini settings. It has no effect on quota reads.
internal sealed record WindowsGeminiWebSettings(bool Enabled = false, bool LogoutPending = false, bool AntigravityEnabled = false);

internal sealed class WindowsGeminiWebSettingsStore(string path)
{
    internal const string FileName = "gemini-web-settings.json";

    internal WindowsGeminiWebSettings Load()
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1024) throw new InvalidDataException("Invalid Gemini web settings.");
            var settings = JsonSerializer.Deserialize(file, WindowsGeminiWebJson.Default.WindowsGeminiWebSettings);
            return settings is null || settings.LogoutPending && settings.Enabled
                ? throw new InvalidDataException("Invalid Gemini web settings.")
                : settings;
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
    }

    internal WindowsGeminiWebSettings? LoadForStartup()
    {
        try { return Load(); }
        catch { return null; }
    }

    internal void Save(WindowsGeminiWebSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, settings, WindowsGeminiWebJson.Default.WindowsGeminiWebSettings);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}

internal interface IWindowsGeminiWebSession : IGeminiUsagePageReader, IDisposable
{
    Task<bool> SignInAsync(CancellationToken cancellationToken);
    Task DeleteProfileAsync(CancellationToken cancellationToken);
}

internal readonly record struct WindowsGeminiWebMenuState(bool Login, bool Off, bool Logout);

internal sealed class WindowsGeminiWebAccess(
    AccountQuotaMonitor monitor, IWindowsGeminiWebSession session,
    WindowsGeminiWebSettingsStore settingsStore, WindowsGeminiWebSettings? initial)
{
    private const QuotaProvider Provider = QuotaProvider.Gemini;
    private WindowsGeminiWebSettings settings = initial ?? new();
    // Unreadable settings require explicit cleanup. Only a persisted logout can trigger startup deletion.
    internal bool SettingsUnreadable { get; private set; } = initial is null;
    private bool busy;
    private bool logoutModeSet;

    internal const string LogoutPendingText = "Gemini 로그아웃 정리를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다.";
    internal const string SettingsUnreadableText = "Gemini 웹 조회 설정을 읽지 못해 조회를 껐습니다. 로그아웃으로 정리한 뒤 다시 로그인해 주세요.";
    internal bool LogoutPending => settings.LogoutPending;
    internal WindowsGeminiWebMenuState MenuState =>
        MenuFor(monitor.Snapshot().Single(state => state.Provider == Provider), busy, LogoutPending || SettingsUnreadable);

    internal static WindowsGeminiWebMenuState MenuFor(QuotaState state, bool busy, bool logoutPending)
    {
        if (state.Mode == QuotaSourceMode.Unavailable || busy) return default;
        if (logoutPending) return new(false, false, true);
        return new(state.Mode == QuotaSourceMode.Off || state.Failure?.Kind == QuotaFailureKind.LoginRequired,
            state.Mode == QuotaSourceMode.Active, true);
    }

    internal static void RequestRefresh(AccountQuotaMonitor? monitor, bool queueWhileRefreshing, bool refreshGeminiWeb)
    {
        monitor?.RequestRefresh(queueWhileRefreshing);
        if (refreshGeminiWeb && monitor is not null)
        {
            monitor.RequestSourceRefresh(Provider);
            monitor.RequestSourceRefresh(QuotaProvider.Antigravity);
        }
    }

    internal async Task LoginAsync(CancellationToken cancellationToken)
    {
        if (!MenuState.Login) return;
        busy = true;
        try
        {
            if (!await session.SignInAsync(cancellationToken)) return;
            cancellationToken.ThrowIfCancellationRequested();
            Save(settings with { Enabled = true });
            monitor.SetMode(Provider, QuotaSourceMode.Active);
        }
        finally { busy = false; }
    }

    internal void TurnOff()
    {
        if (!MenuState.Off) return;
        Save(settings with { Enabled = false });
        monitor.SetMode(Provider, QuotaSourceMode.Off);
    }

    private void Save(WindowsGeminiWebSettings next)
    {
        settingsStore.Save(next);
        settings = next;
        SettingsUnreadable = false;
    }

    internal async Task LogoutAsync(CancellationToken cancellationToken)
    {
        if (!MenuState.Logout) return;
        if (!LogoutPending)
        {
            // Record the retry before touching the cache or profile. A restart
            // remains off even if the previous process could not finish deletion.
            Save(settings with { Enabled = false, LogoutPending = true });
        }
        await RetryLogoutAsync(cancellationToken);
    }

    internal async Task RetryLogoutAsync(CancellationToken cancellationToken)
    {
        if (!LogoutPending || busy) return;
        busy = true;
        try
        {
            // A restart with logout pending is already off. Establish this
            // monitor's off generation before queuing the cache delete.
            if (!logoutModeSet)
            {
                monitor.SetMode(Provider, QuotaSourceMode.Off);
                logoutModeSet = true;
            }
            try { await monitor.ClearCacheAsync(Provider, cancellationToken); }
            finally
            {
                cancellationToken.ThrowIfCancellationRequested();
                await session.DeleteProfileAsync(cancellationToken);
            }
            Save(settings with { LogoutPending = false });
            logoutModeSet = false;
        }
        finally { busy = false; }
    }
}
