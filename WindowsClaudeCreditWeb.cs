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
    internal static readonly CreditSite Google = new(ApiCreditProvider.GoogleAi, ApiCreditPages.GoogleBillingHomeUrl,
        "GoogleAiApiCreditWeb", "google-ai-api-credit-settings.json",
        "Google에 로그인하고 결제 계정을 선택한 뒤 크레딧 열기를 눌러 주세요.");
    internal static IReadOnlyList<CreditSite> Supported { get; } = [Claude, OpenAI, Google];

    internal string? AccountId { get; }
    internal CreditSite? ForAccount(string source)
    {
        if (Provider != ApiCreditProvider.GoogleAi ||
            !ApiCreditPages.TryExtractGoogleBillingAccountId(source, out var id)) return null;
        return new CreditSite(Provider, ApiCreditPages.GoogleBillingUrl(id!), Profile, SettingsFile, Guide, id);
    }

    internal ApiCreditProvider Provider { get; }
    internal string Url { get; }
    internal string Profile { get; }
    internal string SettingsFile { get; }
    internal string Guide { get; }
    internal string ReadBilling { get; }
    private readonly Uri billing;

    private CreditSite(ApiCreditProvider provider, string url, string profile, string settingsFile, string guide, string? accountId = null)
    {
        (Provider, Url, Profile, SettingsFile, Guide) = (provider, url, profile, settingsFile, guide);
        AccountId = accountId;
        billing = new Uri(url);
        if (provider == ApiCreditProvider.GoogleAi && accountId is null)
        {
            ReadBilling = "null";
            return;
        }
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
        ApiCreditPages.Parse(Provider, page, DateTimeOffset.UtcNow, TimeZoneInfo.Local, AccountId);

    internal bool IsReturnPage(string source) =>
        ApiCreditPages.IsReturnPage(Provider, source, billing.Host, AccountId);
}

internal sealed class WindowsCreditWeb(Control dispatcher, string directory, CreditSite site)
    : WindowsWebProfile(directory, site.Profile), IApiCreditPageReader
{
    public async Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script,
        CancellationToken cancellationToken)
    {
        var target = site == CreditSite.Google ? site.ForAccount(url) : site;
        if (provider != site.Provider || target is null || url != target.Url) return ApiCreditPageLoad.LoadFailed;
        try
        {
            return await ReadHiddenAsync(token => dispatcher.InvokeAsync<ApiCreditPageLoad>(async _ =>
            {
                token.ThrowIfCancellationRequested();
                using var host = new HiddenHost();
                return await ReadAsync(target, host, null, token);
            }), ViewTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { return ApiCreditPageLoad.LoadFailed; }
    }

    internal async Task<CreditSite?> LoginAsync(CancellationToken cancellationToken)
    {
        using var window = new Form
        {
            Text = $"{ApiCreditMenuText.MenuTitle} · {ProviderNames.ApiCredit(site.Provider)} 로그인", StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new Size(960, 720), MinimumSize = new Size(480, 400), AutoScaleMode = AutoScaleMode.Dpi
        };
        var hint = new Label { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), Text = site.Guide };
        var panel = new Panel { Dock = DockStyle.Fill };
        window.Controls.Add(panel);
        using var select = new Button { Dock = DockStyle.Top, AutoSize = true, Text = "크레딧 열기", Enabled = false };
        if (site == CreditSite.Google) window.Controls.Add(select);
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
            var load = await WaitWithinAsync(ReadAsync(site, panel, hint, lifetime.Token, () => away, select), lifetime.Token);
            cancellationToken.ThrowIfCancellationRequested();
            if (closed) return null;
            var target = site == CreditSite.Google ? site.ForAccount(load.FinalUrl ?? "") ?? site : site;
            var result = target.Parse(load);
            if (result.IsSuccess) return target;
            MessageBox.Show(window, ApiCreditPanelModel.FailureMessage(result.Failure!.Kind) +
                "\n결제 페이지 접근 권한을 확인한 후 다시 시도해 주세요.", window.Text);
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        finally { if (!closed) window.Close(); }
    }

    // Preserve only a non-billing origin for the shared LoginRequired classification.
    private static string? OutsideBilling(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == "https"
            ? "https://" + uri.IdnHost + "/" : null;

    // Only confirmed login walls on the billing page can shorten a hidden read.
    // A redirect, an empty table or a different parse failure breaks the streak.
    internal static bool HiddenReadComplete(ApiCreditParseResult parsed, long elapsed, ref long? loginSince)
    {
        if (parsed.Failure?.Kind != ApiCreditFailureKind.LoginRequired) loginSince = null;
        else loginSince ??= elapsed;
        return parsed.IsSuccess || elapsed >= 12000 || elapsed - loginSince >= 2000;
    }

    private async Task<ApiCreditPageLoad> ReadAsync(CreditSite target, Control host, Label? hint, CancellationToken token,
        Func<bool>? away = null, Button? select = null)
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
                // SPA changes need not raise NavigationCompleted. Discard any in-flight
                // result from the previous document, including redirects during login.
                int generation = 0;
                bool ready = false, failed = false, reopened = false;
                long since = Environment.TickCount64;
                long? loginSince = null;
                ulong? navigation = null;
                web.NavigationStarting += (_, e) =>
                {
                    navigation = e.NavigationId;
                    loginSince = null;
                    ready = failed = false;
                    generation++;
                };
                web.SourceChanged += (_, _) => { generation++; since = Environment.TickCount64; loginSince = null; };
                web.NavigationCompleted += (_, e) =>
                {
                    if (navigation != e.NavigationId) return;
                    if (!e.IsSuccess && e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                    failed = !e.IsSuccess;
                    ready = e.IsSuccess;
                    since = Environment.TickCount64;
                };
                if (target == CreditSite.Google && select is not null)
                {
                    void UpdateSelection() => select.Enabled = ready && target == CreditSite.Google &&
                        ApiCreditPages.TryExtractGoogleBillingAccountId(web.Source, out _);
                    web.NavigationStarting += (_, _) => select.Enabled = false;
                    web.SourceChanged += (_, _) => UpdateSelection();
                    web.NavigationCompleted += (_, _) => UpdateSelection();
                    select.Click += (_, _) =>
                    {
                        if (!ready || target != CreditSite.Google || site.ForAccount(web.Source) is not { } selected) return;
                        target = selected;
                        select.Enabled = false;
                        hint!.Text = "선택한 결제 계정의 크레딧을 확인하고 있습니다.";
                        since = Environment.TickCount64;
                        generation++;
                        if (ApiCreditPages.IsAllowedUrl(target.Provider, web.Source, target.AccountId)) return;
                        try { web.Navigate(target.Url); }
                        catch { failed = true; }
                    };
                }
                web.Navigate(target.Url);
                while (true)
                {
                    await Task.Delay(500, token);
                    if (away?.Invoke() == true)
                    {
                        since = Environment.TickCount64;
                        if (target.AccountId is null) hint!.Text = site.Guide;
                        continue;
                    }
                    if (failed) return ApiCreditPageLoad.LoadFailed;
                    if (!ready || target == CreditSite.Google) continue;
                    long elapsed = Environment.TickCount64 - since;
                    if (!ApiCreditPages.IsAllowedUrl(target.Provider, web.Source, target.AccountId))
                    {
                        if (target.AccountId is not null)
                        {
                            if (elapsed >= (hint is null ? 12000 : 30000)) return new(OutsideBilling(web.Source), null);
                            continue;
                        }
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
                    var encoded = await web.ExecuteScriptAsync(target.ReadBilling).WaitAsync(token);
                    if (revision != generation || !ready || away?.Invoke() == true) continue;
                    var text = JsonSerializer.Deserialize(encoded, ApiCreditJsonContext.Default.String);
                    var page = new ApiCreditPageLoad(target.Url, text);
                    var parsed = target.Parse(page);
                    if (hint is null)
                    {
                        if (HiddenReadComplete(parsed, Environment.TickCount64 - since, ref loginSince)) return page;
                        continue;
                    }
                    if (parsed.IsSuccess) return page;
                    if (parsed.Failure?.Kind == ApiCreditFailureKind.LoginRequired)
                    {
                        since = Environment.TickCount64;
                        hint.Text = site.Guide;
                    }
                    else if (elapsed >= 30000) return page;
                    else if (elapsed >= 10000) hint.Text = target.AccountId is null
                        ? site.Guide + " · 결제 화면 확인 중 (30초 후 종료)"
                        : "크레딧 화면 확인 중 (30초 후 종료)";
                }
            }
            finally { host.Resize -= Resize; controller.Close(); }
        }
        finally { profileUse.Release(); }
    }
}
