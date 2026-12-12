using Microsoft.Web.WebView2.Core;
using System.Text.Json;

namespace AiBurgerClock;

internal sealed class CreditSite
{
    internal static readonly CreditSite Claude = new(ApiCreditProvider.Claude, ApiCreditPages.ClaudeUrl,
        "ClaudeApiCreditWeb", "claude-api-credit-settings.json",
        "메일의 로그인 링크를 누르면 브라우저에 코드가 나옵니다. 그 코드를 복사해 이 창에 붙여넣어 주세요.");
    internal static readonly CreditSite OpenAI = new(ApiCreditProvider.OpenAI, ApiCreditPages.OpenAiUrl,
        "OpenAiApiCreditWeb", "openai-api-credit-settings.json",
        "평소 쓰시는 방식(패스키, 이메일 코드 등)으로 로그인해 주세요.");
    internal static IReadOnlyList<CreditSite> Supported { get; } = [Claude, OpenAI];

    internal ApiCreditProvider Provider { get; }
    internal string Url { get; }
    internal string Profile { get; }
    internal string SettingsFile { get; }
    internal string Guide { get; }
    internal string ReadBilling { get; }
    private readonly Uri billing;

    private CreditSite(ApiCreditProvider provider, string url, string profile, string settingsFile, string guide)
    {
        (Provider, Url, Profile, SettingsFile, Guide) = (provider, url, profile, settingsFile, guide);
        billing = new Uri(url);
        // Build one guard per fixed billing URL. Never use the navigated URL as an allowlist.
        ReadBilling = $$"""
            (() => {
              if (location.origin !== '{{billing.GetLeftPart(UriPartial.Authority)}}' ||
                  !['{{billing.AbsolutePath}}', '{{billing.AbsolutePath}}/'].includes(location.pathname))
                return null;
              if (document.querySelector('input[type=password],input[type=email],input[autocomplete=one-time-code],input[inputmode=numeric],input[name*=code i]'))
                return 'Sign in';
              return document.body?.innerText ?? null;
            })()
            """;
    }

    internal ApiCreditParseResult Parse(ApiCreditPageLoad page) =>
        ApiCreditPages.Parse(Provider, page, DateTimeOffset.UtcNow, TimeZoneInfo.Local);

    internal bool IsReturnPage(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.Host == billing.Host && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        !ApiCreditPages.IsAllowedUrl(Provider, source) &&
        !new[] { "login", "signin", "sign-in", "signup", "auth", "verify", "oauth", "callback", "sso", "check-email", "enter-code" }
            .Any(part => uri.AbsolutePath.Contains(part, StringComparison.OrdinalIgnoreCase));
}

internal sealed class WindowsCreditWeb(Control dispatcher, string directory, CreditSite site)
    : WindowsWebProfile(directory, site.Profile), IApiCreditPageReader
{
    public async Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken cancellationToken)
    {
        if (provider != site.Provider || url != site.Url) return ApiCreditPageLoad.LoadFailed;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ViewTimeout);
        var token = timeout.Token;
        try
        {
            var read = dispatcher.InvokeAsync<ApiCreditPageLoad>(async _ =>
            {
                using var host = new HiddenHost();
                return await ReadAsync(host, null, token);
            }, token);
            return await WaitWithinAsync(read, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { return ApiCreditPageLoad.LoadFailed; }
    }

    internal async Task<bool> LoginAsync(CancellationToken cancellationToken)
    {
        using var window = new Form
        {
            Text = $"{ApiCreditMenuText.MenuTitle} · {site.Provider} 로그인", StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new Size(960, 720), MinimumSize = new Size(480, 400), AutoScaleMode = AutoScaleMode.Dpi
        };
        var hint = new Label { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), Text = site.Guide };
        var panel = new Panel { Dock = DockStyle.Fill };
        window.Controls.Add(panel);
        window.Controls.Add(hint);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // Waiting for the mail link and returning with a code has no deadline.
        bool away = false;
        window.Deactivate += (_, _) => away = true;
        window.Activated += (_, _) => away = false;
        void WrapGuide() => hint.MaximumSize = new Size(window.ClientSize.Width, 0);
        window.ClientSizeChanged += (_, _) => WrapGuide();
        WrapGuide();
        bool closed = false;
        window.FormClosed += (_, _) => { closed = true; lifetime.Cancel(); };
        if (!WindowsGeminiLoginWindow.Show(window)) throw new InvalidOperationException();
        try
        {
            var load = await WaitWithinAsync(ReadAsync(panel, hint, lifetime.Token, () => away), lifetime.Token);
            cancellationToken.ThrowIfCancellationRequested();
            if (closed) return false;
            var result = site.Parse(load);
            if (result.IsSuccess) return true;
            MessageBox.Show(window, ApiCreditPanelModel.FailureMessage(result.Failure!.Kind) +
                "\n결제 페이지 접근 권한을 확인한 후 다시 시도해 주세요.", window.Text);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        finally { if (!closed) window.Close(); }
    }

    // Preserve only a non-billing origin for the shared LoginRequired classification.
    private static string? OutsideBilling(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == "https"
            ? "https://" + uri.IdnHost + "/" : null;

    private async Task<ApiCreditPageLoad> ReadAsync(Control host, Label? hint, CancellationToken token,
        Func<bool>? away = null)
    {
        await profileUse.WaitAsync(token);
        try
        {
            var controller = await CreateControllerAsync(host, token);
            void Resize(object? sender, EventArgs args) => controller.Bounds = host.ClientRectangle;
            try
            {
                host.Resize += Resize;
                controller.IsVisible = true;
                var web = controller.CoreWebView2;
                web.Settings.IsPasswordAutosaveEnabled = false;
                web.Settings.IsGeneralAutofillEnabled = false;
                web.Settings.AreDevToolsEnabled = false;
                web.Settings.AreDefaultScriptDialogsEnabled = false;
                web.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
                web.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
                // SPA changes need not raise NavigationCompleted. Discard any in-flight
                // result from the previous document, including redirects during login.
                int generation = 0;
                bool ready = false, failed = false, reopened = false;
                long since = Environment.TickCount64;
                ulong? navigation = null;
                web.NavigationStarting += (_, e) =>
                {
                    navigation = e.NavigationId;
                    ready = failed = false;
                    generation++;
                };
                web.SourceChanged += (_, _) => { generation++; since = Environment.TickCount64; };
                web.NavigationCompleted += (_, e) =>
                {
                    if (navigation != e.NavigationId) return;
                    if (!e.IsSuccess && e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                    failed = !e.IsSuccess;
                    ready = e.IsSuccess;
                    since = Environment.TickCount64;
                };
                web.Navigate(site.Url);
                while (true)
                {
                    await Task.Delay(500, token);
                    if (away?.Invoke() == true)
                    {
                        since = Environment.TickCount64;
                        hint!.Text = site.Guide;
                        continue;
                    }
                    if (failed) return ApiCreditPageLoad.LoadFailed;
                    if (!ready) continue;
                    long elapsed = Environment.TickCount64 - since;
                    if (!ApiCreditPages.IsAllowedUrl(site.Provider, web.Source))
                    {
                        if (hint is null && elapsed >= 5000) return new(OutsideBilling(web.Source), null);
                        if (hint is not null && !reopened && elapsed >= 3000 && site.IsReturnPage(web.Source))
                        {
                            reopened = true;
                            web.Navigate(site.Url);
                        }
                        else if (hint is not null && reopened && elapsed >= 30000 && site.IsReturnPage(web.Source))
                            return new(OutsideBilling(web.Source), null);
                        continue;
                    }
                    int revision = generation;
                    var encoded = await web.ExecuteScriptAsync(site.ReadBilling).WaitAsync(token);
                    if (revision != generation || !ready || away?.Invoke() == true) continue;
                    var text = JsonSerializer.Deserialize(encoded, ApiCreditJsonContext.Default.String);
                    var page = new ApiCreditPageLoad(site.Url, text);
                    var parsed = site.Parse(page);
                    if (parsed.IsSuccess || (hint is null && elapsed >= 12000)) return page;
                    if (hint is null) continue;
                    if (parsed.Failure?.Kind == ApiCreditFailureKind.LoginRequired)
                    {
                        since = Environment.TickCount64;
                        hint.Text = site.Guide;
                    }
                    else if (elapsed >= 30000) return page;
                    else if (elapsed >= 10000) hint.Text = site.Guide + " · 결제 화면 확인 중 (30초 후 종료)";
                }
            }
            finally { host.Resize -= Resize; controller.Close(); }
        }
        finally { profileUse.Release(); }
    }
}
