using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AppKit;
using CoreGraphics;
using Foundation;
using Security;

namespace AiBurgerClock;

// Mac Keychain abstraction for the OpenAI remote read-only service token.
// Native smoke supplies an in-memory fake so it never reads or modifies the user's Keychain.
internal interface IMacSecretStore
{
    string? Read(string account);
    void Write(string account, string secret);
    void Delete(string account);
}

// Stores the read-only API credit service token exclusively in the user's macOS Keychain.
// Never uses UseDataProtectionKeychain because the local Mac build is ad-hoc signed without a keychain access group.
internal sealed class MacKeychainSecretStore : IMacSecretStore
{
    internal const string DefaultService = "com.hydron75.aiburgerclock.api-credits.remote";
    private const string DefaultLabel = "AI Burger Clock OpenAI API Credit Token";
    private readonly string service;

    internal MacKeychainSecretStore(string service = DefaultService) => this.service = service;

    public string? Read(string account)
    {
        using var query = QueryRecord(account);
        NSData? data = SecKeyChain.QueryAsData(query, wantPersistentReference: false, out SecStatusCode status);
        if (status == SecStatusCode.ItemNotFound) return null;
        if (status != SecStatusCode.Success || data is null)
            throw new IOException($"Keychain read failed ({(int)status}).");
        using (data)
        {
            byte[] bytes = data.ToArray();
            try { return Encoding.UTF8.GetString(bytes); }
            finally { Array.Clear(bytes); }
        }
    }

    public void Write(string account, string secret)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        try
        {
            using var data = NSData.FromArray(bytes);
            using var query = QueryRecord(account);
            using var update = new SecRecord { ValueData = data };
            SecStatusCode status = SecKeyChain.Update(query, update);
            if (status == SecStatusCode.ItemNotFound)
            {
                using var record = new SecRecord(SecKind.GenericPassword)
                {
                    Service = service,
                    Account = account,
                    Label = DefaultLabel,
                    Accessible = SecAccessible.WhenUnlockedThisDeviceOnly,
                    Synchronizable = false,
                    ValueData = data
                };
                status = SecKeyChain.Add(record);
            }
            if (status != SecStatusCode.Success)
                throw new IOException($"Keychain write failed ({(int)status}).");
        }
        finally { Array.Clear(bytes); }
    }

    public void Delete(string account)
    {
        using var query = QueryRecord(account);
        SecStatusCode status = SecKeyChain.Remove(query);
        if (status is not (SecStatusCode.Success or SecStatusCode.ItemNotFound))
            throw new IOException($"Keychain delete failed ({(int)status}).");
    }

    private SecRecord QueryRecord(string account) => new(SecKind.GenericPassword)
    {
        Service = service,
        Account = account
    };
}

// Local settings file for OpenAI remote read-only credit lookup. Holds only enabled state,
// validated HTTPS site origin, and pending-disconnect flag; never stores the service token.
internal sealed record MacOpenAiRemoteSettings(
    bool Enabled = false,
    string? SiteOrigin = null,
    bool DisconnectPending = false)
{
    internal const string FileName = "openai-api-credit-settings.json";
    private const int MaximumBytes = 4096;

    // Never expose the site URL in diagnostics or logs.
    public override string ToString() => nameof(MacOpenAiRemoteSettings);

    internal static MacOpenAiRemoteSettings Load(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            if (file.Length > MaximumBytes) throw new InvalidDataException("Invalid OpenAI remote settings size.");
            using var doc = JsonDocument.Parse(file, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("OpenAI remote settings root must be a JSON object.");

            bool enabled = false;
            string? siteOrigin = null;
            bool disconnectPending = false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty prop in root.EnumerateObject())
            {
                if (!seen.Add(prop.Name))
                    throw new InvalidDataException("Duplicate property in OpenAI remote settings.");
                switch (prop.Name)
                {
                    case "enabled":
                        if (prop.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                            throw new InvalidDataException("Invalid enabled flag.");
                        enabled = prop.Value.GetBoolean();
                        break;
                    case "siteOrigin":
                        if (prop.Value.ValueKind == JsonValueKind.Null)
                            siteOrigin = null;
                        else if (prop.Value.ValueKind == JsonValueKind.String)
                        {
                            string raw = prop.Value.GetString()!;
                            try { siteOrigin = ApiCreditExportContract.NormalizeSiteOrigin(raw); }
                            catch (ArgumentException) { throw new InvalidDataException("Invalid siteOrigin."); }
                        }
                        else throw new InvalidDataException("Invalid siteOrigin type.");
                        break;
                    case "disconnectPending":
                        if (prop.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                            throw new InvalidDataException("Invalid disconnectPending flag.");
                        disconnectPending = prop.Value.GetBoolean();
                        break;
                    default:
                        throw new InvalidDataException("Unexpected property in OpenAI remote settings.");
                }
            }

            if (enabled && (siteOrigin is null || disconnectPending))
                throw new InvalidDataException("Enabled OpenAI remote settings require a valid site origin.");
            return new(enabled, siteOrigin, disconnectPending);
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
    }

    internal static void Save(string path, MacOpenAiRemoteSettings value)
    {
        string? normalizedOrigin = null;
        if (value.SiteOrigin is not null)
            normalizedOrigin = ApiCreditExportContract.NormalizeSiteOrigin(value.SiteOrigin);
        if (value.Enabled && (normalizedOrigin is null || value.DisconnectPending))
            throw new ArgumentException("Enabled OpenAI remote settings require a valid site origin.");

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new Utf8JsonWriter(file))
                {
                    writer.WriteStartObject();
                    writer.WriteBoolean("enabled", value.Enabled);
                    if (normalizedOrigin is null) writer.WriteNull("siteOrigin");
                    else writer.WriteString("siteOrigin", normalizedOrigin);
                    writer.WriteBoolean("disconnectPending", value.DisconnectPending);
                    writer.WriteEndObject();
                    writer.Flush();
                }
                file.Flush(true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}

// Result of the OpenAI remote setup prompt. Token is null when keeping an existing Keychain token.
internal sealed record MacOpenAiSetupResult(string SiteOrigin, string? Token)
{
    public override string ToString() => nameof(MacOpenAiSetupResult);
}

internal interface IMacOpenAiSetupPrompt
{
    bool SetupOpen { get; }
    void FocusSetup();
    Task<MacOpenAiSetupResult?> PromptAsync(string? currentSiteOrigin, bool hasStoredToken, CancellationToken cancellationToken);
    void CloseSetup();
}

// Non-modal native setup window for configuring the HTTPS site origin and Keychain service token.
// Installs the temporary Edit menu while open so ⌘V paste works in a menu-bar app without a main menu.
internal sealed class MacOpenAiSetupWindow(Action<Action> runOnMainThread) : IMacOpenAiSetupPrompt
{
    private NSWindow? window;

    public bool SetupOpen => window is not null;

    public void FocusSetup() => runOnMainThread(() =>
    {
        if (window is null) return;
        window.MakeKeyAndOrderFront(null);
        NSApplication.SharedApplication.Activate();
    });

    public void CloseSetup() => runOnMainThread(() => window?.Close());

    public Task<MacOpenAiSetupResult?> PromptAsync(string? currentSiteOrigin, bool hasStoredToken, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource<MacOpenAiSetupResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        runOnMainThread(() => OpenOnMain(currentSiteOrigin, hasStoredToken, cancellationToken, done));
        return done.Task;
    }

    private void OpenOnMain(string? currentSiteOrigin, bool hasStoredToken, CancellationToken cancellationToken,
        TaskCompletionSource<MacOpenAiSetupResult?> done)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            done.TrySetCanceled(cancellationToken);
            return;
        }
        if (window is not null)
        {
            FocusSetup();
            done.TrySetResult(null);
            return;
        }

        const nfloat width = 460;
        const nfloat height = 264;
        var content = new NSView(new CGRect(0, 0, width, height));

        NSTextField guide = NSTextField.CreateWrappingLabel(
            "Windows 앱이 송신한 비공개 사이트에서 OpenAI API 크레딧을 읽기 전용으로 조회합니다.\n" +
            "사이트 주소는 로컬 설정 파일에, 서비스 토큰은 macOS Keychain에만 저장됩니다.");
        guide.Frame = new CGRect(18, height - 64, width - 36, 48);
        guide.Font = MacControls.Font(11.5f);
        content.AddSubview(guide);

        NSTextField siteLabel = NSTextField.CreateWrappingLabel("사이트 HTTPS 주소");
        siteLabel.Frame = new CGRect(18, height - 92, width - 36, 18);
        siteLabel.Font = MacControls.Font(12, bold: true);
        content.AddSubview(siteLabel);

        var siteField = new NSTextField(new CGRect(18, height - 122, width - 36, 24))
        {
            StringValue = currentSiteOrigin ?? "",
            PlaceholderString = "https://quota.example.test",
            Editable = true,
            Bezeled = true,
            UsesSingleLineMode = true
        };
        content.AddSubview(siteField);

        NSTextField tokenLabel = NSTextField.CreateWrappingLabel("서비스 토큰 (macOS Keychain 저장)");
        tokenLabel.Frame = new CGRect(18, height - 154, width - 36, 18);
        tokenLabel.Font = MacControls.Font(12, bold: true);
        content.AddSubview(tokenLabel);

        var tokenField = new NSSecureTextField
        {
            Frame = new CGRect(18, height - 184, width - 36, 24),
            StringValue = "",
            PlaceholderString = hasStoredToken ? "저장된 토큰 유지 (변경할 때만 입력)" : "서비스 토큰 붙여넣기 (⌘V)",
            Editable = true,
            Bezeled = true,
            UsesSingleLineMode = true
        };
        content.AddSubview(tokenField);

        NSTextField errorLabel = NSTextField.CreateWrappingLabel("");
        errorLabel.Frame = new CGRect(18, 48, width - 36, 26);
        errorLabel.Font = MacControls.Font(11);
        errorLabel.TextColor = MacControls.Color(PanelTone.Danger);
        content.AddSubview(errorLabel);

        var dialog = new NSWindow(new CGRect(260, 260, width, height),
            NSWindowStyle.Titled | NSWindowStyle.Closable,
            NSBackingStore.Buffered, false)
        {
            Title = "OpenAI API 크레딧 원격 연결",
            ContentView = content,
            InitialFirstResponder = siteField
        };
        dialog.ReleaseWhenClosed(false);

        MacOpenAiSetupResult? accepted = null;
        NSButton saveButton = NSButton.CreateButton("저장", () =>
        {
            string normalizedOrigin;
            try { normalizedOrigin = ApiCreditExportContract.NormalizeSiteOrigin(siteField.StringValue); }
            catch (ArgumentException)
            {
                errorLabel.StringValue = "올바른 HTTPS 사이트 주소를 입력해 주세요. (예: https://quota.example.test)";
                return;
            }

            string rawToken = tokenField.StringValue.Trim();
            string? tokenToSave;
            if (rawToken.Length == 0)
            {
                if (!hasStoredToken)
                {
                    errorLabel.StringValue = "서비스 토큰을 입력해 주세요.";
                    return;
                }
                tokenToSave = null;
            }
            else
            {
                try { ApiCreditExportContract.ValidateServiceToken(rawToken); }
                catch (ArgumentException)
                {
                    errorLabel.StringValue = "서비스 토큰 형식이 올바르지 않습니다.";
                    return;
                }
                tokenToSave = rawToken;
            }

            accepted = new(normalizedOrigin, tokenToSave);
            dialog.Close();
        });
        saveButton.Frame = new CGRect(width - 96, 14, 78, 28);
        saveButton.KeyEquivalent = "\r";
        content.AddSubview(saveButton);

        NSButton cancelButton = NSButton.CreateButton("취소", () => dialog.Close());
        cancelButton.Frame = new CGRect(width - 182, 14, 78, 28);
        cancelButton.KeyEquivalent = "\u001b";
        content.AddSubview(cancelButton);

        Action removeEditMenu = MacApiCreditWeb.InstallEditMenu();
        CancellationTokenRegistration cancelReg = default;
        NSObject? observer = null;
        bool finished = false;
        void Finish(bool canceled)
        {
            if (finished) return;
            finished = true;
            cancelReg.Dispose();
            if (observer is not null)
            {
                NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
                observer.Dispose();
                observer = null;
            }
            tokenField.StringValue = "";
            if (window == dialog) window = null;
            removeEditMenu();
            dialog.Dispose();
            if (canceled && accepted is null) done.TrySetCanceled(cancellationToken);
            else done.TrySetResult(accepted);
        }

        observer = NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.WillCloseNotification,
            _ => runOnMainThread(() => Finish(cancellationToken.IsCancellationRequested)), dialog);
        cancelReg = cancellationToken.Register(() => runOnMainThread(() =>
        {
            if (window == dialog) dialog.Close();
        }));

        window = dialog;
        dialog.Center();
        dialog.MakeKeyAndOrderFront(null);
        NSApplication.SharedApplication.Activate();
    }
}

// Mac OpenAI API credit host: strictly manual read-only GET /api/api-credits via ApiCreditRemoteClient.
// No WKWebView login, no automatic polling. Preserves Windows's original checkedAtUtc as SuccessfulAtUtc in UsageStore.
internal sealed class MacOpenAiRemoteCredits : IMacApiCreditSource
{
    internal const string ConfigureLabel = "원격 연결 설정…";
    internal const string DisconnectLabel = "연결 해제";
    internal const string SettingsUnreadableText = "OpenAI 크레딧 설정을 읽지 못해 조회를 껐습니다.";
    internal const string PendingText = "OpenAI 원격 연결 해제를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다.";
    internal const string FailedText = "OpenAI 원격 연결 설정 또는 해제 처리에 실패했습니다.";
    internal const string ConfiguredNoticeText = "OpenAI 원격 연결을 저장했습니다. '지금 조회'로 크레딧을 불러오세요.";
    internal const string RemoteEmptyNoticeText = "아직 Windows에서 송신된 API 크레딧 정보가 없습니다.";
    internal const string RemoteNoneNoticeText = "Windows 앱에 아직 조회된 OpenAI 크레딧 값이 없습니다.";
    internal const string RemoteOffNoticeText = "Windows 앱에서 OpenAI API 크레딧 조회가 꺼져 있습니다.";
    internal const string RemoteLoginRequiredNoticeText = "Windows 앱에서 OpenAI API 크레딧을 다시 로그인한 뒤 조회해 주세요.";
    internal const string RemoteUnauthorizedNoticeText = "OpenAI 원격 조회 인증에 실패했습니다. 서비스 토큰을 확인해 주세요.";
    internal const string RemoteInvalidPayloadNoticeText = "원격 API 크레딧 응답 형식을 읽을 수 없습니다.";
    internal const string RemoteMissingTokenNoticeText = "Keychain에 저장된 서비스 토큰이 없습니다. 원격 연결 설정에서 입력해 주세요.";
    internal const string RemoteKeychainReadFailedNoticeText = "Keychain에서 서비스 토큰을 읽지 못했습니다. 키체인 접근 권한을 확인해 주세요.";

    private const string RemoteEmptyDetailText = "원격 상태: " + RemoteEmptyNoticeText;
    private const string RemoteNoneDetailText = "원격 상태: " + RemoteNoneNoticeText;
    private const string RemoteOffDetailText = "원격 상태: " + RemoteOffNoticeText;

    private enum DailyCountLoadStatus { Loaded, Corrupt, TransientFailure }

    private readonly UsageStore store;
    private readonly IMacSecretStore secrets;
    private readonly IMacOpenAiSetupPrompt setup;
    private readonly ApiCreditRemoteClient client;
    private readonly Func<DateTimeOffset> utcNow;
    private readonly string settingsPath;
    private readonly string keychainAccount;
    private readonly Action<string, bool, bool> notify;
    private readonly Action changed;
    private readonly object sync = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly MenuUpdater updater;
    private readonly NSMenuItem refresh;
    private readonly NSMenuItem configure;
    private readonly NSMenuItem off;
    private readonly NSMenuItem disconnect;

    private readonly HashSet<Task> backgroundTasks = [];
    private MacOpenAiRemoteSettings settings;
    private ApiCreditState state;
    private long generation;
    private bool dailyCountLoaded;
    private string? dailyCountDateKst;
    private int dailyCountUsed;
    private DateTimeOffset? cooldownUntilUtc;
    private CancellationTokenSource? activeFetch;
    private Task action = Task.CompletedTask;
    private Task restoreTask = Task.CompletedTask;
    private Task refreshTask = Task.CompletedTask;
    private bool started;
    private bool stopped;

    internal static string KeychainAccount(string directory)
    {
        string normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("openai-api-credit-remote\n" + normalized));
        return "openai-" + Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }

    internal MacOpenAiRemoteCredits(
        UsageStore store,
        IMacSecretStore secrets,
        IMacOpenAiSetupPrompt setup,
        Action<string, bool, bool> notify,
        Action changed,
        HttpMessageHandler? httpHandler = null,
        Func<DateTimeOffset>? utcNow = null)
    {
        this.store = store;
        this.secrets = secrets;
        this.setup = setup;
        this.notify = notify;
        this.changed = changed;
        this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        client = new ApiCreditRemoteClient(httpHandler);

        string directory = Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!;
        settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
        keychainAccount = KeychainAccount(directory);

        try { settings = MacOpenAiRemoteSettings.Load(settingsPath); }
        catch (Exception)
        {
            settings = new();
            SettingsUnreadable = true;
        }

        ApiCreditSourceMode initialMode = settings is { Enabled: true, DisconnectPending: false, SiteOrigin: not null }
            ? ApiCreditSourceMode.Active
            : ApiCreditSourceMode.Off;
        state = new(ApiCreditProvider.OpenAI, Mode: initialMode);

        refresh = new NSMenuItem(ApiCreditMenuText.RefreshLabel, (_, _) => Refresh());
        configure = new NSMenuItem(ConfigureLabel, (_, _) => Configure());
        off = new NSMenuItem(ApiCreditMenuText.OffLabel, (_, _) => Off());
        disconnect = new NSMenuItem(DisconnectLabel, (_, _) => Disconnect());
        updater = new(UpdateMenu);
        string title = ApiCreditMenuText.MenuTitle + " · " + ProviderNames.ApiCredit(ApiCreditProvider.OpenAI);
        var submenu = new NSMenu(title) { AutoEnablesItems = false, Delegate = updater };
        foreach (NSMenuItem item in new[] { refresh, configure, off, disconnect }) submenu.AddItem(item);
        MenuItem = new NSMenuItem(title) { Submenu = submenu };
        UpdateMenu();
    }

    public ApiCreditProvider Provider => ApiCreditProvider.OpenAI;
    public NSMenuItem MenuItem { get; }
    internal bool SettingsUnreadable { get; }
    internal MacOpenAiRemoteSettings Settings { get { lock (sync) return settings; } }
    internal Task Action => action;
    internal Task RestoreTask => restoreTask;
    internal Task RefreshTask => refreshTask;
    internal (bool Refresh, bool Configure, bool Off, bool Disconnect) Items =>
        (refresh.Enabled, configure.Enabled, off.Enabled, disconnect.Enabled);

    public ApiCreditState State
    {
        get
        {
            lock (sync)
            {
                DateTimeOffset now = utcNow().ToUniversalTime();
                string todayKst = ApiCreditMonitor.KstDateKey(now);
                bool sameDay = string.Equals(dailyCountDateKst, todayKst, StringComparison.Ordinal);
                int usedToday = sameDay ? dailyCountUsed : 0;
                DateTimeOffset? activeCooldown = cooldownUntilUtc is { } cd && cd > now ? cd : null;
                bool stale = state.Reading is not null && (
                    state.IsPrevious ||
                    state.LastSuccessfulCheckUtc is not { } success ||
                    now - success >= ApiCreditMonitor.StaleThreshold ||
                    now < success.AddMinutes(-5));
                string cacheError = !sameDay && state.CacheError == ApiCreditMonitor.DailyCountCorruptErrorText
                    ? ""
                    : state.CacheError;

                return state with
                {
                    IsPrevious = stale,
                    CacheError = cacheError,
                    CooldownUntilUtc = activeCooldown,
                    DailyCountDateKst = todayKst,
                    DailyCountUsed = usedToday
                };
            }
        }
    }

    // Restores cached OpenAI reading & daily count only; never makes an HTTP call on start.
    public void Start()
    {
        if (stopped || started) return;
        started = true;
        if (SettingsUnreadable) notify(SettingsUnreadableText, true, false);
        MacOpenAiRemoteSettings current = Settings;
        if (current.DisconnectPending)
            action = ExecuteAsync(DisconnectCoreAsync, openOnFailure: false);
        else if (current.Enabled)
            restoreTask = TrackBackground(() => RestoreAsync(0, lifetime.Token));
        UpdateMenu();
    }

    internal void UpdateMenu()
    {
        bool ready = started && action.IsCompleted && !stopped;
        ApiCreditState snapshot = State;
        bool active = snapshot.Mode == ApiCreditSourceMode.Active;
        refresh.Enabled = off.Enabled = ready && active;
        configure.Enabled = setup.SetupOpen || (ready && !Settings.DisconnectPending);
        disconnect.Enabled = ready;
    }

    internal void Refresh()
    {
        if (stopped || !started) return;
        if (!action.IsCompleted)
        {
            notify("OpenAI 원격 연결 설정을 처리 중입니다.", false, true);
            return;
        }

        long gen;
        string? origin;
        CancellationTokenSource fetchCts;
        ApiCreditRefreshAvailability blocked = default;
        bool isBlocked = false;

        lock (sync)
        {
            DateTimeOffset now = utcNow().ToUniversalTime();
            string todayKst = ApiCreditMonitor.KstDateKey(now);
            int usedToday = string.Equals(dailyCountDateKst, todayKst, StringComparison.Ordinal) ? dailyCountUsed : 0;
            ApiCreditState effective = state with
            {
                CooldownUntilUtc = cooldownUntilUtc,
                DailyCountDateKst = todayKst,
                DailyCountUsed = usedToday
            };
            ApiCreditRefreshAvailability availability = ApiCreditMonitor.EvaluateRefreshAvailability(effective, now);
            if (!availability.CanRefresh)
            {
                blocked = availability;
                isBlocked = true;
                gen = 0;
                origin = null;
                fetchCts = null!;
            }
            else
            {
                gen = generation;
                origin = settings.SiteOrigin;
                fetchCts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                activeFetch = fetchCts;
                state = state with { IsRefreshing = true };
            }
        }

        if (isBlocked)
        {
            notify(ApiCreditPanelModel.RefreshBlockMessage(blocked), false, true);
            return;
        }

        RaiseChanged();
        refreshTask = TrackBackground(() => RunRefreshAsync(gen, origin, fetchCts));
    }

    internal void Configure()
    {
        if (setup.SetupOpen) setup.FocusSetup();
        else Begin(ConfigureCoreAsync);
    }

    internal void Off() => Begin(() =>
    {
        MacOpenAiRemoteSettings current = Settings;
        Persist(new(Enabled: false, SiteOrigin: current.SiteOrigin, DisconnectPending: false));
        TransitionToOff();
        return Task.CompletedTask;
    });

    internal void Disconnect() => Begin(DisconnectCoreAsync);

    private void Begin(Func<Task> operation)
    {
        if (started && action.IsCompleted && !stopped) action = ExecuteAsync(operation, openOnFailure: true);
        UpdateMenu();
    }

    private async Task ExecuteAsync(Func<Task> operation, bool openOnFailure)
    {
        await Task.Yield();
        try { await operation(); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!lifetime.IsCancellationRequested)
                notify(Settings.DisconnectPending ? PendingText : FailedText, true, openOnFailure);
        }
    }

    private async Task ConfigureCoreAsync()
    {
        MacOpenAiRemoteSettings current = Settings;
        if (current.DisconnectPending) return;

        bool hasStoredToken = false;
        try { hasStoredToken = !string.IsNullOrEmpty(await Task.Run(() => secrets.Read(keychainAccount), lifetime.Token)); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
        catch (Exception) { hasStoredToken = false; }

        MacOpenAiSetupResult? result = await setup.PromptAsync(current.SiteOrigin, hasStoredToken, lifetime.Token);
        if (result is null) return;
        lifetime.Token.ThrowIfCancellationRequested();

        string normalizedOrigin = ApiCreditExportContract.NormalizeSiteOrigin(result.SiteOrigin);
        if (result.Token is not null)
        {
            ApiCreditExportContract.ValidateServiceToken(result.Token);
            string tokenToWrite = result.Token;
            await Task.Run(() => secrets.Write(keychainAccount, tokenToWrite), lifetime.Token);
        }
        else if (!hasStoredToken)
        {
            throw new InvalidOperationException("Missing service token.");
        }

        bool originChanged = current.SiteOrigin is not null &&
            !string.Equals(current.SiteOrigin, normalizedOrigin, StringComparison.Ordinal);
        bool clearCooldown;
        lock (sync)
        {
            clearCooldown = originChanged ||
                state.Failure?.Kind == ApiCreditFailureKind.LoginRequired ||
                state.Failure?.Rule is "remote.unauthorized" or "remote.credential" or "remote.address";
        }

        if (originChanged)
        {
            Persist(new(Enabled: false, SiteOrigin: current.SiteOrigin, DisconnectPending: false));
            TransitionToOff();
            await WaitIdleAsync(lifetime.Token);
            await store.DeleteApiCreditCacheAsync(ApiCreditProvider.OpenAI, lifetime.Token);
        }
        else
        {
            CancelActiveFetch();
            await WaitIdleAsync(lifetime.Token);
        }

        Persist(new(Enabled: true, SiteOrigin: normalizedOrigin, DisconnectPending: false));
        long activeGen = TransitionToActive(clearCooldown);
        restoreTask = TrackBackground(() => RestoreAsync(activeGen, lifetime.Token));
        notify(ConfiguredNoticeText, false, true);
    }

    private async Task DisconnectCoreAsync()
    {
        Persist(new(Enabled: false, SiteOrigin: null, DisconnectPending: true));
        TransitionToOff();
        await WaitIdleAsync(lifetime.Token);
        try
        {
            await store.DeleteApiCreditCacheAsync(ApiCreditProvider.OpenAI, lifetime.Token);
        }
        finally
        {
            await Task.Run(() => secrets.Delete(keychainAccount));
        }
        File.Delete(settingsPath);
        lock (sync) settings = new();
    }

    private long TransitionToActive(bool clearCooldown)
    {
        long gen;
        CancellationTokenSource? toCancel;
        lock (sync)
        {
            if (clearCooldown) cooldownUntilUtc = null;

            gen = ++generation;
            toCancel = activeFetch;
            state = new(
                ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Active,
                CooldownUntilUtc: cooldownUntilUtc,
                DailyCountDateKst: dailyCountDateKst,
                DailyCountUsed: dailyCountUsed);
        }
        CancelQuietly(toCancel);
        RaiseChanged();
        return gen;
    }

    private void CancelActiveFetch()
    {
        CancellationTokenSource? toCancel;
        lock (sync) toCancel = activeFetch;
        CancelQuietly(toCancel);
    }

    private Task TrackBackground(Func<Task> work)
    {
        Task task = Task.Run(work);
        lock (sync) backgroundTasks.Add(task);
        _ = task.ContinueWith(completed =>
        {
            lock (sync) backgroundTasks.Remove(completed);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return task;
    }

    private void TransitionToOff()
    {
        CancellationTokenSource? toCancel;
        lock (sync)
        {
            generation++;
            toCancel = activeFetch;
            state = new(
                ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Off,
                CooldownUntilUtc: cooldownUntilUtc,
                DailyCountDateKst: dailyCountDateKst,
                DailyCountUsed: dailyCountUsed);
        }
        CancelQuietly(toCancel);
        RaiseChanged();
    }

    private static void CancelQuietly(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private async Task WaitIdleAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        gate.Release();
    }

    private void Persist(MacOpenAiRemoteSettings value)
    {
        MacOpenAiRemoteSettings.Save(settingsPath, value);
        lock (sync) settings = value;
    }

    private async Task RestoreAsync(long expectedGeneration, CancellationToken cancellationToken)
    {
        bool gateAcquired = false;
        try
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            gateAcquired = true;

            await EnsureDailyCountLoadedAsync(cancellationToken).ConfigureAwait(false);

            lock (sync)
                if (generation != expectedGeneration || state.Mode != ApiCreditSourceMode.Active) return;

            ApiCreditCache? cache = null;
            string error = "";
            try { cache = await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch { error = "저장된 API 크레딧 정보 확인 실패"; }

            bool updated = false;
            lock (sync)
            {
                if (generation != expectedGeneration || state.Mode != ApiCreditSourceMode.Active ||
                    state.Reading is not null || state.CheckedAtUtc is not null)
                    return;
                if (cache is not null)
                {
                    state = state with
                    {
                        Reading = cache.Reading,
                        LastSuccessfulCheckUtc = cache.SuccessfulAtUtc,
                        IsPrevious = true,
                        CacheError = error.Length > 0 ? error : state.CacheError
                    };
                    updated = true;
                }
                else if (error.Length > 0)
                {
                    state = state with { CacheError = error };
                    updated = true;
                }
            }
            if (updated) RaiseChanged();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            if (gateAcquired) gate.Release();
        }
    }

    private async Task<DailyCountLoadStatus> EnsureDailyCountLoadedAsync(CancellationToken cancellationToken)
    {
        lock (sync)
            if (dailyCountLoaded) return DailyCountLoadStatus.Loaded;

        ApiCreditDailyCount? stored;
        try
        {
            stored = await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            string todayKst = ApiCreditMonitor.KstDateKey(utcNow().ToUniversalTime());
            bool updatedCorrupt = false;
            lock (sync)
            {
                if (dailyCountLoaded) return DailyCountLoadStatus.Loaded;
                dailyCountLoaded = true;
                dailyCountDateKst = todayKst;
                dailyCountUsed = ApiCreditMonitor.DailyRefreshLimit;
                state = state with
                {
                    DailyCountDateKst = todayKst,
                    DailyCountUsed = ApiCreditMonitor.DailyRefreshLimit,
                    CacheError = ApiCreditMonitor.DailyCountCorruptErrorText
                };
                updatedCorrupt = true;
            }
            if (updatedCorrupt) RaiseChanged();
            return DailyCountLoadStatus.Corrupt;
        }
        catch
        {
            bool updatedError = false;
            lock (sync)
            {
                if (state.CacheError != ApiCreditMonitor.DailyCountReadErrorText)
                {
                    state = state with { CacheError = ApiCreditMonitor.DailyCountReadErrorText };
                    updatedError = true;
                }
            }
            if (updatedError) RaiseChanged();
            return DailyCountLoadStatus.TransientFailure;
        }

        bool updated = false;
        lock (sync)
        {
            if (dailyCountLoaded) return DailyCountLoadStatus.Loaded;
            dailyCountLoaded = true;
            if (stored is not null)
            {
                if (dailyCountDateKst is null ||
                    string.CompareOrdinal(stored.DateKst, dailyCountDateKst) > 0)
                {
                    dailyCountDateKst = stored.DateKst;
                    dailyCountUsed = stored.Count;
                    updated = true;
                }
                else if (string.Equals(stored.DateKst, dailyCountDateKst, StringComparison.Ordinal) &&
                         stored.Count > dailyCountUsed)
                {
                    dailyCountUsed = stored.Count;
                    updated = true;
                }
            }
            bool clearedReadError = state.CacheError == ApiCreditMonitor.DailyCountReadErrorText;
            if (updated || clearedReadError)
            {
                state = state with
                {
                    DailyCountDateKst = dailyCountDateKst,
                    DailyCountUsed = dailyCountUsed,
                    CacheError = clearedReadError ? "" : state.CacheError
                };
                updated = true;
            }
        }
        if (updated) RaiseChanged();
        return DailyCountLoadStatus.Loaded;
    }

    private async Task RunRefreshAsync(long gen, string? origin, CancellationTokenSource fetchCts)
    {
        bool gateAcquired = false;
        bool httpAttempted = false;
        try
        {
            await gate.WaitAsync(fetchCts.Token).ConfigureAwait(false);
            gateAcquired = true;

            DailyCountLoadStatus loadStatus = await EnsureDailyCountLoadedAsync(fetchCts.Token).ConfigureAwait(false);
            if (loadStatus != DailyCountLoadStatus.Loaded)
            {
                notify(loadStatus == DailyCountLoadStatus.Corrupt
                    ? ApiCreditMonitor.DailyCountCorruptErrorText
                    : ApiCreditMonitor.DailyCountReadErrorText, true, true);
                return;
            }

            ApiCreditRefreshAvailability blocked = default;
            bool isBlocked = false;
            lock (sync)
            {
                if (stopped || generation != gen || state.Mode != ApiCreditSourceMode.Active) return;
                DateTimeOffset startNow = utcNow().ToUniversalTime();
                string todayKst = ApiCreditMonitor.KstDateKey(startNow);
                int usedToday = string.Equals(dailyCountDateKst, todayKst, StringComparison.Ordinal) ? dailyCountUsed : 0;
                ApiCreditState effective = state with
                {
                    IsRefreshing = false,
                    CooldownUntilUtc = cooldownUntilUtc,
                    DailyCountDateKst = todayKst,
                    DailyCountUsed = usedToday
                };
                ApiCreditRefreshAvailability availability = ApiCreditMonitor.EvaluateRefreshAvailability(effective, startNow);
                if (!availability.CanRefresh)
                {
                    blocked = availability;
                    isBlocked = true;
                }
            }
            if (isBlocked)
            {
                notify(ApiCreditPanelModel.RefreshBlockMessage(blocked), false, true);
                return;
            }

            Uri endpoint;
            try
            {
                if (string.IsNullOrWhiteSpace(origin)) throw new ArgumentException("Missing site origin.");
                endpoint = ApiCreditExportContract.Endpoint(origin);
            }
            catch (ArgumentException)
            {
                ApplyFailure(gen, utcNow().ToUniversalTime(),
                    ApiCreditFailureKind.Unreachable, "remote.address",
                    "원격 사이트 주소가 올바르지 않습니다. 원격 연결 설정을 확인해 주세요.");
                notify("원격 사이트 주소가 올바르지 않습니다. 원격 연결 설정을 확인해 주세요.", true, true);
                return;
            }

            string? token;
            try { token = secrets.Read(keychainAccount); }
            catch (Exception)
            {
                ApplyFailure(gen, utcNow().ToUniversalTime(),
                    ApiCreditFailureKind.Unreachable, "remote.credential",
                    RemoteKeychainReadFailedNoticeText);
                notify(RemoteKeychainReadFailedNoticeText, true, true);
                return;
            }

            if (string.IsNullOrEmpty(token))
            {
                ApplyFailure(gen, utcNow().ToUniversalTime(),
                    ApiCreditFailureKind.Unreachable, "remote.credential",
                    RemoteMissingTokenNoticeText);
                notify(RemoteMissingTokenNoticeText, true, true);
                return;
            }
            try { ApiCreditExportContract.ValidateServiceToken(token); }
            catch (ArgumentException)
            {
                ApplyFailure(gen, utcNow().ToUniversalTime(),
                    ApiCreditFailureKind.Unreachable, "remote.credential",
                    "서비스 토큰 형식이 올바르지 않습니다. 원격 연결 설정에서 다시 입력해 주세요.");
                notify("서비스 토큰 형식이 올바르지 않습니다. 원격 연결 설정에서 다시 입력해 주세요.", true, true);
                return;
            }

            ApiCreditDailyCount countToPersist;
            lock (sync)
            {
                if (stopped || generation != gen || state.Mode != ApiCreditSourceMode.Active) return;
                DateTimeOffset startNow = utcNow().ToUniversalTime();
                string todayKst = ApiCreditMonitor.KstDateKey(startNow);
                int usedToday = string.Equals(dailyCountDateKst, todayKst, StringComparison.Ordinal) ? dailyCountUsed : 0;
                usedToday++;
                dailyCountDateKst = todayKst;
                dailyCountUsed = usedToday;
                countToPersist = new(UsageStore.ApiCreditDailyCountVersion, todayKst, usedToday);
                state = state with { DailyCountDateKst = todayKst, DailyCountUsed = usedToday };
            }
            httpAttempted = true;

            string countError = await WriteDailyCountAsync(countToPersist).ConfigureAwait(false);
            lock (sync)
            {
                if (generation == gen)
                {
                    if (countError.Length > 0)
                        state = state with { CacheError = countError };
                    else if (state.CacheError is ApiCreditMonitor.DailyCountReadErrorText or ApiCreditMonitor.DailyCountCorruptErrorText)
                        state = state with { CacheError = "" };
                }
            }

            fetchCts.Token.ThrowIfCancellationRequested();
            ApiCreditRemoteFetchResult fetch = await client.FetchAsync(endpoint, token, fetchCts.Token).ConfigureAwait(false);
            fetchCts.Token.ThrowIfCancellationRequested();

            DateTimeOffset now = utcNow().ToUniversalTime();
            await ApplyFetchResultAsync(gen, fetch, now, fetchCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (fetchCts.IsCancellationRequested) { }
        finally
        {
            lock (sync)
            {
                if (ReferenceEquals(activeFetch, fetchCts)) activeFetch = null;
                if (httpAttempted) cooldownUntilUtc = utcNow().ToUniversalTime() + ApiCreditMonitor.ManualRefreshCooldown;
                if (generation == gen)
                    state = state with { IsRefreshing = false, CooldownUntilUtc = cooldownUntilUtc };
            }
            fetchCts.Dispose();
            if (gateAcquired) gate.Release();
            RaiseChanged();
        }
    }

    private async Task ApplyFetchResultAsync(long gen, ApiCreditRemoteFetchResult fetch, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (fetch.Succeeded && fetch.Envelope is { } envelope)
        {
            ApiCreditRemoteProviderSnapshot snapshot;
            try
            {
                snapshot = ApiCreditExportContract.ToProviderSnapshot(envelope, ApiCreditProvider.OpenAI);
            }
            catch (InvalidDataException)
            {
                ApplyFailure(gen, now, ApiCreditFailureKind.FormatChanged, "remote.invalidPayload", RemoteInvalidPayloadNoticeText);
                notify(RemoteInvalidPayloadNoticeText, true, true);
                return;
            }

            switch (snapshot.State)
            {
                case ApiCreditExportProviderState.Ok:
                {
                    DateTimeOffset checkedAtUtc = snapshot.CheckedAtUtc!.Value;
                    ApiCreditReading reading = snapshot.Reading!;
                    lock (sync)
                    {
                        if (generation != gen) return;
                        state = state with
                        {
                            Reading = reading,
                            CheckedAtUtc = now,
                            LastSuccessfulCheckUtc = checkedAtUtc,
                            IsPrevious = false,
                            Failure = null,
                            CacheError = ""
                        };
                    }
                    string cacheError = await WriteCacheAsync(reading, checkedAtUtc, cancellationToken).ConfigureAwait(false);
                    if (cacheError.Length > 0)
                    {
                        lock (sync)
                            if (generation == gen) state = state with { CacheError = cacheError };
                    }
                    return;
                }
                case ApiCreditExportProviderState.LoginRequired:
                {
                    lock (sync)
                    {
                        if (generation != gen) return;
                        state = state with
                        {
                            Reading = null,
                            CheckedAtUtc = now,
                            LastSuccessfulCheckUtc = null,
                            IsPrevious = false,
                            Failure = new(ApiCreditFailureKind.LoginRequired, "remote.loginRequired"),
                            CacheError = ""
                        };
                    }
                    string deleteError = await DeleteCacheAsync().ConfigureAwait(false);
                    if (deleteError.Length > 0)
                    {
                        lock (sync)
                            if (generation == gen) state = state with { CacheError = deleteError };
                    }
                    notify(RemoteLoginRequiredNoticeText, true, true);
                    return;
                }
                case ApiCreditExportProviderState.None:
                    ApplyNonFailureNotice(gen, now, RemoteNoneDetailText);
                    notify(RemoteNoneNoticeText, false, true);
                    return;
                case ApiCreditExportProviderState.Off:
                    ApplyNonFailureNotice(gen, now, RemoteOffDetailText);
                    notify(RemoteOffNoticeText, false, true);
                    return;
            }
        }

        if (fetch.Succeeded && fetch.Failure == ApiCreditRemoteFetchFailure.Empty)
        {
            ApplyNonFailureNotice(gen, now, RemoteEmptyDetailText);
            notify(RemoteEmptyNoticeText, false, true);
            return;
        }

        var (kind, rule, notice) = MapFailure(fetch.Failure);
        ApplyFailure(gen, now, kind, rule, notice);
        notify(notice, true, true);
    }

    private void ApplyNonFailureNotice(long gen, DateTimeOffset now, string detailNote)
    {
        lock (sync)
        {
            if (generation != gen) return;
            state = state with
            {
                CheckedAtUtc = now,
                IsPrevious = state.Reading is not null,
                Failure = null,
                CacheError = detailNote
            };
        }
    }

    private void ApplyFailure(long gen, DateTimeOffset now, ApiCreditFailureKind kind, string rule, string detailNote)
    {
        lock (sync)
        {
            if (generation != gen) return;
            state = state with
            {
                CheckedAtUtc = now,
                IsPrevious = state.Reading is not null,
                Failure = new(kind, rule),
                CacheError = detailNote
            };
        }
    }

    private static (ApiCreditFailureKind Kind, string Rule, string Notice) MapFailure(ApiCreditRemoteFetchFailure failure) =>
        failure switch
        {
            ApiCreditRemoteFetchFailure.Unauthorized =>
                (ApiCreditFailureKind.Unreachable, "remote.unauthorized", RemoteUnauthorizedNoticeText),
            ApiCreditRemoteFetchFailure.InvalidPayload =>
                (ApiCreditFailureKind.FormatChanged, "remote.invalidPayload", RemoteInvalidPayloadNoticeText),
            ApiCreditRemoteFetchFailure.Redirect =>
                (ApiCreditFailureKind.Unreachable, "remote.redirect", "원격 사이트가 리다이렉트를 반환해 조회하지 못했습니다."),
            ApiCreditRemoteFetchFailure.Server =>
                (ApiCreditFailureKind.Unreachable, "remote.server", "원격 사이트 오류로 OpenAI 크레딧을 조회하지 못했습니다."),
            ApiCreditRemoteFetchFailure.Timeout =>
                (ApiCreditFailureKind.Unreachable, "remote.timeout", "원격 사이트 응답 시간이 초과되었습니다."),
            ApiCreditRemoteFetchFailure.Rejected =>
                (ApiCreditFailureKind.Unreachable, "remote.rejected", "원격 사이트 요청이 거부되었습니다."),
            ApiCreditRemoteFetchFailure.Address =>
                (ApiCreditFailureKind.Unreachable, "remote.address", "원격 사이트 주소가 올바르지 않습니다."),
            ApiCreditRemoteFetchFailure.Credential =>
                (ApiCreditFailureKind.Unreachable, "remote.credential", "서비스 토큰 형식이 올바르지 않습니다."),
            _ =>
                (ApiCreditFailureKind.Unreachable, "remote.network", "원격 사이트에 연결하지 못했습니다. 네트워크를 확인해 주세요.")
        };

    private async Task<string> WriteDailyCountAsync(ApiCreditDailyCount dailyCount)
    {
        try
        {
            await store.WriteApiCreditDailyCountAsync(ApiCreditProvider.OpenAI, dailyCount, CancellationToken.None).ConfigureAwait(false);
            return "";
        }
        catch { return "저장된 API 크레딧 조회 횟수 저장 실패"; }
    }

    private async Task<string> WriteCacheAsync(ApiCreditReading reading, DateTimeOffset successfulAtUtc, CancellationToken token)
    {
        try
        {
            await store.WriteApiCreditCacheAsync(
                new ApiCreditCache(UsageStore.ApiCreditCacheVersion, successfulAtUtc, reading), token).ConfigureAwait(false);
            return "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return "저장된 API 크레딧 정보 저장 실패"; }
    }

    private async Task<string> DeleteCacheAsync()
    {
        try
        {
            await store.DeleteApiCreditCacheAsync(ApiCreditProvider.OpenAI, CancellationToken.None).ConfigureAwait(false);
            return "";
        }
        catch { return "저장된 API 크레딧 정보 삭제 실패"; }
    }

    private void RaiseChanged()
    {
        try { changed(); }
        catch { }
    }

    public async Task StopAsync()
    {
        if (stopped) return;
        stopped = true;
        lifetime.Cancel();
        CancellationTokenSource? toCancel;
        lock (sync) toCancel = activeFetch;
        CancelQuietly(toCancel);
        setup.CloseSetup();
        try { await action; } catch { }
        while (true)
        {
            Task[] pending;
            lock (sync) pending = backgroundTasks.ToArray();
            if (pending.Length == 0) break;
            try { await Task.WhenAll(pending); } catch { }
        }
        client.Dispose();
        gate.Dispose();
        lifetime.Dispose();
    }
}
