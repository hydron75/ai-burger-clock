using Microsoft.Web.WebView2.Core;

namespace AiBurgerClock;

internal sealed class WindowsAiStudioStatusReader(Control dispatcher, string dataDirectory) : IAiStudioStatusReader, IDisposable
{
    private readonly string profilePath = Path.GetFullPath(Path.Combine(dataDirectory, "AiStudioStatusWeb"));
    private CoreWebView2Environment? environment;
    private bool reading;
    private bool disposed;

    // StatusMonitor supplies the outer deadline. Only start the DOM budget once navigation completes.
    public Task<AiStudioPageText?> ReadAsync(CancellationToken cancellationToken) =>
        WindowsWebProfile.ReadHiddenAsync(token => dispatcher.InvokeAsync<AiStudioPageText?>(
            _ => ReadOnUiAsync(token)), StatusMonitor.AiStudioRequestTimeout, cancellationToken);

    private async ValueTask<AiStudioPageText?> ReadOnUiAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed, this);
        // Native creation may still own this profile after the shared queue moves on.
        if (reading) return null;
        reading = true;
        try
        {
            VerifyProfile();
            var current = environment ?? await CoreWebView2Environment.CreateAsync(userDataFolder: profilePath,
                options: new CoreWebView2EnvironmentOptions { Language = "en-US", AllowSingleSignOnUsingOSPrimaryAccount = false });
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!string.Equals(Path.GetFullPath(current.UserDataFolder), profilePath, StringComparison.OrdinalIgnoreCase))
            {
                environment = null;
                return null;
            }
            VerifyProfile();
            environment = current;
            using var host = new Form { ShowInTaskbar = false, ClientSize = new Size(1000, 800) }; // Never shown or activated.
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            var controller = await environment.CreateCoreWebView2ControllerAsync(host.Handle, options);
            try
            {
                token.ThrowIfCancellationRequested();
                controller.Bounds = host.ClientRectangle;
                // WebView2 needs a visible controller to render this SPA, even though the parent HWND stays hidden.
                controller.IsVisible = true;
                var core = controller.CoreWebView2;
                core.IsMuted = true;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.BasicAuthenticationRequested += (_, args) => args.Cancel = true;
                core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
                core.NewWindowRequested += (_, args) => args.Handled = true;
                core.DownloadStarting += (_, args) => { args.Cancel = true; args.Handled = true; };
                core.PermissionRequested += (_, args) =>
                {
                    args.State = CoreWebView2PermissionState.Deny;
                    args.SavesInProfile = false;
                };
                var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                ulong? navigation = null;
                core.NavigationStarting += (_, args) =>
                {
                    if (AiStudioStatusPage.IsSource(args.Uri)) navigation = args.NavigationId;
                    else args.Cancel = true;
                };
                core.NavigationCompleted += (_, args) =>
                {
                    if (args.NavigationId == navigation) loaded.TrySetResult(args.IsSuccess);
                };
                core.Navigate(ProviderStatusPages.AiStudio.AbsoluteUri);
                if (!await loaded.Task.WaitAsync(token) || !AiStudioStatusPage.IsSource(core.Source)) return null;
                return await ReadDomAsync(() => AiStudioStatusPage.IsSource(core.Source),
                    () => core.ExecuteScriptAsync(AiStudioStatusPage.ReadScript), token);
            }
            finally { controller.Close(); }
        }
        catch when (!token.IsCancellationRequested)
        {
            // A WebView2 update can retire a cached environment. Recreate on the next read.
            environment = null;
            throw;
        }
        finally { reading = false; }
    }

    internal static async Task<AiStudioPageText?> ReadDomAsync(Func<bool> isSource, Func<Task<string>> execute,
        CancellationToken token, TimeSpan? budget = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(budget ?? TimeSpan.FromSeconds(12));
        var domToken = deadline.Token;
        int delay = 300;
        try
        {
            while (isSource())
            {
                domToken.ThrowIfCancellationRequested();
                string json = await execute().WaitAsync(domToken);
                if (!isSource()) return null;
                if (AiStudioStatusPage.Decode(json) is { } page) return page;
                await Task.Delay(delay, domToken);
                delay = delay == 300 ? 500 : 1000;
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested) { }
        return null;
    }

    public void Dispose()
    {
        disposed = true;
        environment = null;
    }

    private void VerifyProfile()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER")) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS")))
            throw new InvalidOperationException("AI Studio WebView profile or browser arguments are overridden.");
        for (DirectoryInfo? directory = new(profilePath); directory is not null; directory = directory.Parent)
            if (directory.Exists && directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("AI Studio WebView profile is redirected.");
    }
}
