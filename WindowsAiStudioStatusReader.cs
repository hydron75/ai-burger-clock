using Microsoft.Web.WebView2.Core;

namespace AiBurgerClock;

internal sealed class WindowsAiStudioStatusReader(Control dispatcher, string dataDirectory) : IAiStudioStatusReader
{
    private readonly string profilePath = Path.GetFullPath(Path.Combine(dataDirectory, "AiStudioStatusWeb"));
    private readonly SemaphoreSlim readGate = new(1, 1);

    public async Task<AiStudioPageText?> ReadAsync(CancellationToken cancellationToken)
    {
        var read = dispatcher.InvokeAsync<AiStudioPageText?>(ReadOnUiAsync, cancellationToken);
        try { return await read.WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A native controller creation can complete after cancellation. The UI continuation
            // still owns the host, gate and cleanup.
            _ = read.ContinueWith(static late => { _ = late.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }
    }

    private async ValueTask<AiStudioPageText?> ReadOnUiAsync(CancellationToken token)
    {
        await readGate.WaitAsync(token);
        try
        {
            VerifyProfile();
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profilePath,
                options: new CoreWebView2EnvironmentOptions { Language = "en-US", AllowSingleSignOnUsingOSPrimaryAccount = false });
            token.ThrowIfCancellationRequested();
            if (!string.Equals(Path.GetFullPath(environment.UserDataFolder), profilePath, StringComparison.OrdinalIgnoreCase))
                return null;
            VerifyProfile();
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
                while (AiStudioStatusPage.IsSource(core.Source))
                {
                    string json = await core.ExecuteScriptAsync(AiStudioStatusPage.ReadScript).WaitAsync(token);
                    if (!AiStudioStatusPage.IsSource(core.Source)) return null;
                    if (AiStudioStatusPage.Decode(json) is { } page) return page;
                    await Task.Delay(300, token);
                }
                return null;
            }
            finally { controller.Close(); }
        }
        finally { readGate.Release(); }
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
