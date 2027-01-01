using Microsoft.Web.WebView2.Core;

namespace AiBurgerClock;

// A separate instance per WebView profile. Hidden readers share only admission,
// never environments, cookies or directories.
internal abstract class WindowsWebProfile(string dataDirectory, string profileName) : IDisposable
{
    protected static readonly TimeSpan ViewTimeout = TimeSpan.FromSeconds(30);
    private readonly string profilePath = Path.GetFullPath(Path.Combine(dataDirectory, profileName));
    protected readonly SemaphoreSlim profileUse = new(1, 1);
    private readonly Dictionary<uint, TaskCompletionSource> browserExits = new();
    private Task<CoreWebView2Environment>? environment;
    private bool environmentNeedsReplacement;

    private static readonly SemaphoreSlim hiddenReads = new(1, 1);
    // Allow for all four other readers (3 x 30s plus AI Studio's 60s) and their cleanup.
    private static readonly TimeSpan QueueTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan CleanupGrace = TimeSpan.FromSeconds(2);

    internal static async Task<T> ReadHiddenAsync<T>(Func<CancellationToken, Task<T>> read,
        TimeSpan timeout, CancellationToken cancellationToken, TimeSpan? queueTimeout = null)
    {
        // Waiting behind another provider must not spend this view's navigation budget.
        if (!await hiddenReads.WaitAsync(queueTimeout ?? QueueTimeout, cancellationToken).ConfigureAwait(false))
            throw new TimeoutException("Timed out waiting for a hidden WebView.");
        Task<T>? pending = null;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);
            deadline.Token.ThrowIfCancellationRequested();
            pending = read(deadline.Token);
            return await WaitWithinAsync(pending, deadline.Token).ConfigureAwait(false);
        }
        finally { _ = ReleaseHiddenAsync(pending); }
    }

    private static async Task ReleaseHiddenAsync(Task? pending)
    {
        // Let normal cancellation close the controller first. A stuck native call
        // keeps its own profile busy but must not block unrelated profiles forever.
        if (pending is { IsCompleted: false })
            await Task.WhenAny(pending, Task.Delay(CleanupGrace)).ConfigureAwait(false);
        hiddenReads.Release();
    }

    protected static async Task<T> WaitWithinAsync<T>(Task<T> task, CancellationToken token)
    {
        try { return await task.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The native task can finish after the caller leaves. Its UI
            // continuation still owns controller cleanup and the profile gate.
            _ = task.ContinueWith(static late => { _ = late.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }
    }

    protected async Task<CoreWebView2Controller> CreateControllerAsync(Control host, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (environmentNeedsReplacement) await ReleaseEnvironmentAsync(token);
        var pending = environment ??= CreateEnvironmentAsync();
        CoreWebView2Environment shared;
        try { shared = await pending; }
        catch { environment = null; throw; }
        token.ThrowIfCancellationRequested();

        // Native creation cannot be cancelled. Keep the profile gate until a
        // late controller is closed, even when the caller's deadline has elapsed.
        CoreWebView2Controller controller;
        try { controller = await shared.CreateCoreWebView2ControllerAsync(host.Handle); }
        catch
        {
            // A runtime update can retire the binary behind a cached environment.
            // Retain its exit handler until the old browser has released the profile.
            if (!token.IsCancellationRequested && !host.IsDisposed) environmentNeedsReplacement = true;
            throw;
        }
        try
        {
            var core = controller.CoreWebView2;
            TrackBrowser(core.BrowserProcessId);
            token.ThrowIfCancellationRequested();
            controller.Bounds = host.ClientRectangle;
            core.IsMuted = true;
            core.PermissionRequested += (_, args) =>
            {
                args.State = CoreWebView2PermissionState.Deny;
                args.SavesInProfile = false;
            };
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.DownloadStarting += (_, args) =>
            {
                args.Cancel = true;
                args.Handled = true;
            };
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.BasicAuthenticationRequested += (_, args) => args.Cancel = true;
            core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
            return controller;
        }
        catch { controller.Close(); throw; }
    }

    private async Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER")) ||
            !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS")))
            throw new InvalidOperationException("WebView profile or browser options are overridden.");
        VerifyProfilePath();
        var shared = await CoreWebView2Environment.CreateAsync(userDataFolder: profilePath);
        if (!string.Equals(Path.GetFullPath(shared.UserDataFolder), profilePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected WebView profile.");
        VerifyProfilePath();
        shared.BrowserProcessExited += OnBrowserProcessExited;
        return shared;
    }

    private void TrackBrowser(uint id)
    {
        if (id != 0) browserExits.TryAdd(id, new(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private void OnBrowserProcessExited(object? sender, CoreWebView2BrowserProcessExitedEventArgs args)
    {
        if (browserExits.Remove(args.BrowserProcessId, out var exited)) exited.TrySetResult();
    }

    public async Task DeleteProfileAsync(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(ViewTimeout);
        var token = deadline.Token;
        await profileUse.WaitAsync(token);
        try
        {
            await ReleaseEnvironmentAsync(token);
            await Task.Run(() => DeleteOwnedProfile(token), token);
        }
        finally { profileUse.Release(); }
    }

    private async Task ReleaseEnvironmentAsync(CancellationToken token)
    {
        if (environment is { } pending)
        {
            var shared = await pending;
            // Also cover a browser started before a controller failed to initialize.
            foreach (var process in shared.GetProcessInfos())
                if (process.Kind == CoreWebView2ProcessKind.Browser) TrackBrowser((uint)process.ProcessId);
            await Task.WhenAll(browserExits.Values.Select(exited => exited.Task)).WaitAsync(token);
            shared.BrowserProcessExited -= OnBrowserProcessExited;
            environment = null;
        }
        environmentNeedsReplacement = false;
    }

    private void VerifyProfilePath()
    {
        for (DirectoryInfo? directory = new(profilePath); directory is not null; directory = directory.Parent)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(directory.FullName); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Invalid WebView profile directory.");
        }
    }

    private void DeleteOwnedProfile(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        VerifyProfilePath();
        try { Directory.Delete(profilePath, recursive: true); }
        catch (DirectoryNotFoundException) { }
    }

    public virtual void Dispose()
    {
        if (environment is { IsCompletedSuccessfully: true })
            environment.Result.BrowserProcessExited -= OnBrowserProcessExited;
    }

    protected sealed class HiddenHost : Form
    {
        internal HiddenHost()
        {
            ShowInTaskbar = false;
            ClientSize = new Size(960, 720);
            FormBorderStyle = FormBorderStyle.None;
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                const int ToolWindow = 0x80;
                const int NoActivate = 0x08000000;
                var result = base.CreateParams;
                result.ExStyle |= ToolWindow | NoActivate;
                return result;
            }
        }
    }
}
