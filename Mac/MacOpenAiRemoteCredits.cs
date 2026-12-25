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
// validated HTTPS site origin, pending-disconnect flag and a flag for an origin/token change that did not finish
// (the Keychain token is then not known to belong to SiteOrigin); never stores the service token.
internal sealed record MacOpenAiRemoteSettings(
    bool Enabled = false,
    string? SiteOrigin = null,
    bool DisconnectPending = false,
    bool ConfigurePending = false)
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
            bool configurePending = false;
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
                    case "configurePending":
                        if (prop.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                            throw new InvalidDataException("Invalid configurePending flag.");
                        configurePending = prop.Value.GetBoolean();
                        break;
                    default:
                        throw new InvalidDataException("Unexpected property in OpenAI remote settings.");
                }
            }

            if (enabled && (siteOrigin is null || disconnectPending || configurePending))
                throw new InvalidDataException("Enabled OpenAI remote settings require a valid site origin.");
            return new(enabled, siteOrigin, disconnectPending, configurePending);
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
    }

    internal static void Save(string path, MacOpenAiRemoteSettings value)
    {
        string? normalizedOrigin = null;
        if (value.SiteOrigin is not null)
            normalizedOrigin = ApiCreditExportContract.NormalizeSiteOrigin(value.SiteOrigin);
        if (value.Enabled && (normalizedOrigin is null || value.DisconnectPending || value.ConfigurePending))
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
                    // Written only when set, so a normal file stays readable by older builds.
                    if (value.ConfigurePending) writer.WriteBoolean("configurePending", true);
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

        const double width = 460;
        const double height = 264;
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
                if (!MacOpenAiRemoteCredits.CanKeepToken(currentSiteOrigin, hasStoredToken, normalizedOrigin))
                {
                    errorLabel.StringValue = hasStoredToken
                        ? "사이트 주소를 바꾸려면 새 사이트의 서비스 토큰을 입력해 주세요."
                        : "서비스 토큰을 입력해 주세요.";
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

// Mac OpenAI API credit host: read-only GET /api/api-credits via ApiCreditRemoteClient.
// No WKWebView login; polls hourly at MacAutoRefreshMinute (:32) plus manual '지금 조회'. Preserves Windows's original checkedAtUtc as SuccessfulAtUtc in UsageStore.
internal sealed class MacOpenAiRemoteCredits : IMacApiCreditSource
{
    internal const string ConfigureLabel = "원격 연결 설정…";
    internal const string DisconnectLabel = "연결 해제";
    internal const string SettingsUnreadableText = "OpenAI 크레딧 설정을 읽지 못해 조회를 껐습니다.";
    internal const string PendingText = "OpenAI 원격 연결 해제를 완료하지 못했습니다. 다음 시작 때 다시 시도합니다.";
    internal const string FailedText = "OpenAI 원격 연결 설정 또는 해제 처리에 실패했습니다.";
    internal const string ConfiguredNoticeText = "OpenAI 원격 연결을 저장했습니다. '지금 조회'로 크레딧을 불러오세요.";
    // Present while a cached balance the site told us to drop (e.g. sign-in required) could not be deleted:
    // the next start deletes it instead of restoring it.
    internal const string CachePurgeFileName = "openai-api-credit-cache-purge.pending";

    private readonly UsageStore store;
    private readonly IMacSecretStore secrets;
    private readonly IMacOpenAiSetupPrompt setup;
    private readonly ApiCreditRemoteClient client;
    private readonly Func<DateTimeOffset> utcNow;
    private readonly Action<string, MacOpenAiRemoteSettings> saveSettings;
    private readonly Func<Task>? beforeBackgroundRestore;
    private readonly int? autoRefreshMinute;
    private readonly Func<SemaphoreSlim, TimeSpan, CancellationToken, Task<bool>> waitForAutoWake;
    private readonly string settingsPath;
    private readonly string cachePurgePath;
    private readonly string keychainAccount;
    private readonly Action<string, bool, bool> notify;
    private readonly Action changed;
    private readonly object sync = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly SemaphoreSlim autoWake = new(0, 1);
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
    private bool cacheRestored;
    private bool dailyCountLoaded;
    private string? dailyCountDateKst;
    private int dailyCountUsed;
    // Kept apart from state.CacheError, which every remote answer replaces.
    private string dailyCountWriteError = "";
    // A balance that must not come back could neither be deleted nor marked on disk.
    private bool cachePurgeUnmarked;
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

    // The stored token belongs to the stored site address only: it is never sent to another or a not yet known address.
    internal static bool CanKeepToken(string? currentSiteOrigin, bool hasStoredToken, string normalizedOrigin) =>
        hasStoredToken && currentSiteOrigin is not null &&
        string.Equals(currentSiteOrigin, normalizedOrigin, StringComparison.Ordinal);

    internal MacOpenAiRemoteCredits(
        UsageStore store,
        IMacSecretStore secrets,
        IMacOpenAiSetupPrompt setup,
        Action<string, bool, bool> notify,
        Action changed,
        HttpMessageHandler? httpHandler = null,
        Func<DateTimeOffset>? utcNow = null,
        Action<string, MacOpenAiRemoteSettings>? saveSettings = null,
        Func<Task>? beforeBackgroundRestore = null,
        int? autoRefreshMinute = ApiCreditMonitor.MacAutoRefreshMinute,
        Func<SemaphoreSlim, TimeSpan, CancellationToken, Task<bool>>? waitForAutoWake = null)
    {
        if (autoRefreshMinute is < 0 or > 59)
            throw new ArgumentOutOfRangeException(nameof(autoRefreshMinute));
        this.store = store;
        this.secrets = secrets;
        this.setup = setup;
        this.notify = notify;
        this.changed = changed;
        this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        this.saveSettings = saveSettings ?? MacOpenAiRemoteSettings.Save;
        this.beforeBackgroundRestore = beforeBackgroundRestore;
        this.autoRefreshMinute = autoRefreshMinute;
        this.waitForAutoWake = waitForAutoWake ?? ((wake, delay, token) => wake.WaitAsync(delay, token));
        client = new ApiCreditRemoteClient(httpHandler);

        string directory = Path.GetDirectoryName(Path.GetFullPath(store.DatabasePath))!;
        settingsPath = Path.Combine(directory, MacOpenAiRemoteSettings.FileName);
        cachePurgePath = Path.Combine(directory, CachePurgeFileName);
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
                return ApiCreditRemotePolicy.ProjectSnapshot(state, utcNow(), dailyCountDateKst, dailyCountUsed, cooldownUntilUtc,
                    dailyCountWriteError);
        }
    }

    private bool IsStopped { get { lock (sync) return stopped; } }

    // Restores cached OpenAI reading & daily count only; never makes an HTTP call on start.
    public void Start()
    {
        if (IsStopped || started) return;
        started = true;
        if (SettingsUnreadable) notify(SettingsUnreadableText, true, false);
        MacOpenAiRemoteSettings current = Settings;
        if (current.DisconnectPending)
            action = ExecuteAsync(DisconnectCoreAsync, openOnFailure: false);
        else if (current.Enabled)
            restoreTask = TrackBackground(() => RestoreAsync(0, lifetime.Token));
        if (autoRefreshMinute.HasValue)
            TrackBackground(RunAutoRefreshLoopAsync);
        UpdateMenu();
    }

    internal void UpdateMenu()
    {
        bool ready = started && action.IsCompleted && !IsStopped;
        ApiCreditState snapshot = State;
        bool active = snapshot.Mode == ApiCreditSourceMode.Active;
        refresh.Enabled = off.Enabled = ready && active;
        configure.Enabled = setup.SetupOpen || (ready && !Settings.DisconnectPending);
        disconnect.Enabled = ready;
    }

    internal void Refresh() => _ = TryStartRefresh(isAuto: false);

    private Task? TryStartRefresh(bool isAuto)
    {
        if (IsStopped || !started) return null;
        if (!action.IsCompleted)
        {
            if (!isAuto) notify("OpenAI 원격 연결 설정을 처리 중입니다.", false, true);
            return null;
        }

        long gen;
        string? origin;
        CancellationTokenSource fetchCts;
        ApiCreditRefreshAvailability blocked = default;
        bool isBlocked = false;

        lock (sync)
        {
            if (stopped) return null;
            DateTimeOffset now = utcNow().ToUniversalTime();
            ApiCreditState effective = ApiCreditRemotePolicy.ProjectSnapshot(
                state, now, dailyCountDateKst, dailyCountUsed, cooldownUntilUtc, dailyCountWriteError);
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
            if (!isAuto) notify(ApiCreditPanelModel.RefreshBlockMessage(blocked), false, true);
            return null;
        }

        RaiseChanged();
        Task task = TrackBackground(() => RunRefreshAsync(gen, origin, fetchCts, isAuto));
        refreshTask = task;
        return task;
    }

    private async Task RunAutoRefreshLoopAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                bool canSchedule;
                lock (sync)
                {
                    canSchedule = !stopped &&
                        state.Mode == ApiCreditSourceMode.Active &&
                        state.Failure?.Kind != ApiCreditFailureKind.LoginRequired;
                }
                if (!canSchedule)
                {
                    await autoWake.WaitAsync(lifetime.Token).ConfigureAwait(false);
                    continue;
                }

                DateTimeOffset now = utcNow().ToUniversalTime();
                DateTimeOffset nextUtc = ApiCreditMonitor.NextScheduledRefreshUtc(now, autoRefreshMinute!.Value);
                TimeSpan delay = nextUtc - now;
                if (delay < TimeSpan.FromMilliseconds(1)) delay = TimeSpan.FromMilliseconds(1);
                bool signaled = await waitForAutoWake(autoWake, delay, lifetime.Token).ConfigureAwait(false);
                if (!signaled && !lifetime.IsCancellationRequested)
                {
                    Task? run = TryStartRefresh(isAuto: true);
                    if (run is not null)
                    {
                        try { await run.ConfigureAwait(false); }
                        catch { }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private void SignalAutoWake()
    {
        try
        {
            if (autoWake.CurrentCount == 0) autoWake.Release();
        }
        catch (ObjectDisposedException) { }
        catch (SemaphoreFullException) { }
    }

    internal void Configure()
    {
        if (setup.SetupOpen) setup.FocusSetup();
        else Begin(ConfigureCoreAsync);
    }

    internal void Off() => Begin(() =>
    {
        MacOpenAiRemoteSettings current = Settings;
        Persist(new(Enabled: false, SiteOrigin: current.SiteOrigin, DisconnectPending: false, ConfigurePending: current.ConfigurePending));
        TransitionToOff();
        return Task.CompletedTask;
    });

    internal void Disconnect() => Begin(DisconnectCoreAsync);

    private void Begin(Func<Task> operation)
    {
        if (started && action.IsCompleted && !IsStopped) action = ExecuteAsync(operation, openOnFailure: true);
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

        // A Keychain read error ends the setup: taken for "no token", a later rollback would delete the stored one.
        string? previousToken = await Task.Run(() => secrets.Read(keychainAccount), lifetime.Token);
        // After an origin/token change that did not finish, or without a stored origin, the stored token is not known
        // to belong to a site: ask for the token again instead of offering to keep it.
        bool hasStoredToken = !string.IsNullOrEmpty(previousToken) && !current.ConfigurePending &&
            current.SiteOrigin is not null;

        MacOpenAiSetupResult? result = await setup.PromptAsync(current.SiteOrigin, hasStoredToken, lifetime.Token);
        if (result is null) return;
        lifetime.Token.ThrowIfCancellationRequested();

        string normalizedOrigin = ApiCreditExportContract.NormalizeSiteOrigin(result.SiteOrigin);
        bool replacingToken = result.Token is not null;
        if (replacingToken)
            ApiCreditExportContract.ValidateServiceToken(result.Token!);
        else if (!CanKeepToken(current.SiteOrigin, hasStoredToken, normalizedOrigin))
            throw new InvalidOperationException("Missing service token.");

        bool originChanged = current.SiteOrigin is not null &&
            !string.Equals(current.SiteOrigin, normalizedOrigin, StringComparison.Ordinal);
        // A saved reading of an unknown site (no or unreadable settings) must not come back as this one's either.
        bool dropCache = originChanged || current.SiteOrigin is null;
        bool clearCooldown;
        lock (sync)
            clearCooldown = ApiCreditRemotePolicy.ShouldClearCooldownOnReconfigure(state, originChanged);

        // Disable and persist OFF before touching Keychain so a failed pre-save leaves Keychain untouched,
        // and a failed final save leaves the source OFF rather than pairing a new token with the old origin.
        // ConfigurePending stays on disk until the final save: a crash or failed rollback in between cannot leave a
        // token from one site paired with another site's origin that a later "keep the stored token" save would enable.
        if (replacingToken || originChanged)
        {
            Persist(new(Enabled: false, SiteOrigin: current.SiteOrigin, DisconnectPending: false, ConfigurePending: true));
            TransitionToOff();
            await WaitIdleAsync(lifetime.Token);
        }
        else
        {
            CancelActiveFetch();
            await WaitIdleAsync(lifetime.Token);
        }

        if (replacingToken)
        {
            string tokenToWrite = result.Token!;
            await Task.Run(() => secrets.Write(keychainAccount, tokenToWrite), lifetime.Token);
        }

        try
        {
            if (dropCache)
            {
                await store.DeleteApiCreditCacheAsync(ApiCreditProvider.OpenAI, lifetime.Token);
                ClearCachePurge();
            }
            Persist(new(Enabled: true, SiteOrigin: normalizedOrigin, DisconnectPending: false));
        }
        catch
        {
            if (replacingToken)
            {
                try
                {
                    if (previousToken is not null)
                        await Task.Run(() => secrets.Write(keychainAccount, previousToken));
                    else
                        await Task.Run(() => secrets.Delete(keychainAccount));
                }
                catch { }
            }
            throw;
        }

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
            ClearCachePurge();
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
            cacheRestored = false;
            toCancel = activeFetch;
            state = new(
                ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Active,
                CooldownUntilUtc: cooldownUntilUtc,
                DailyCountDateKst: dailyCountDateKst,
                DailyCountUsed: dailyCountUsed);
        }
        CancelQuietly(toCancel);
        SignalAutoWake();
        RaiseChanged();
        return gen;
    }

    private void TransitionToOff()
    {
        CancellationTokenSource? toCancel;
        lock (sync)
        {
            generation++;
            cacheRestored = false;
            toCancel = activeFetch;
            state = new(
                ApiCreditProvider.OpenAI,
                Mode: ApiCreditSourceMode.Off,
                CooldownUntilUtc: cooldownUntilUtc,
                DailyCountDateKst: dailyCountDateKst,
                DailyCountUsed: dailyCountUsed);
        }
        CancelQuietly(toCancel);
        SignalAutoWake();
        RaiseChanged();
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
        saveSettings(settingsPath, value);
        lock (sync) settings = value;
    }

    private async Task RestoreAsync(long expectedGeneration, CancellationToken cancellationToken)
    {
        bool gateAcquired = false;
        try
        {
            if (beforeBackgroundRestore is { } pause)
                await pause().WaitAsync(cancellationToken).ConfigureAwait(false);
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            gateAcquired = true;

            await EnsureDailyCountLoadedAsync(cancellationToken).ConfigureAwait(false);
            await EnsureCacheRestoredAsync(expectedGeneration, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            if (gateAcquired) gate.Release();
        }
    }

    // Must be called while holding gate. Shared by RestoreAsync and RunRefreshAsync so the first manual lookup
    // never drops a persisted cache if it acquires gate before the background restore runs.
    private async Task EnsureCacheRestoredAsync(long expectedGeneration, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            if (cacheRestored || generation != expectedGeneration || state.Mode != ApiCreditSourceMode.Active)
                return;
        }

        ApiCreditCache? cache = null;
        string error = "";
        bool purge, purgeKnown = true;
        lock (sync) purge = cachePurgeUnmarked;
        if (!purge)
        {
            // An unreadable mark must not be taken for "nothing to drop".
            try { purge = DeletePendingMarker.Exists(cachePurgePath); }
            catch { purgeKnown = false; }
        }
        if (purge)
        {
            // A balance that was to be dropped is never shown again: delete it now, restore nothing.
            error = await DeleteCacheAsync().ConfigureAwait(false);
        }
        else if (!purgeKnown)
            error = ApiCreditRemotePolicy.CacheReadErrorText;
        else
        {
            try { cache = await store.ReadApiCreditCacheAsync(ApiCreditProvider.OpenAI, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch { error = ApiCreditRemotePolicy.CacheReadErrorText; }
        }

        bool updated = false;
        lock (sync)
        {
            if (generation != expectedGeneration || state.Mode != ApiCreditSourceMode.Active)
                return;
            cacheRestored = true;
            ApiCreditState next = ApiCreditRemotePolicy.ApplyRestoredCache(state, cache, error);
            if (!ReferenceEquals(next, state))
            {
                state = next;
                updated = true;
            }
        }
        if (updated) RaiseChanged();
    }

    private async Task<ApiCreditMonitor.DailyCountLoadStatus> EnsureDailyCountLoadedAsync(CancellationToken cancellationToken)
    {
        lock (sync)
            if (dailyCountLoaded) return ApiCreditMonitor.DailyCountLoadStatus.Loaded;

        ApiCreditDailyCount? stored;
        try
        {
            stored = await store.ReadApiCreditDailyCountAsync(ApiCreditProvider.OpenAI, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            bool updatedCorrupt = false;
            lock (sync)
            {
                if (dailyCountLoaded) return ApiCreditMonitor.DailyCountLoadStatus.Loaded;
                dailyCountLoaded = true;
                state = ApiCreditMonitor.ApplyDailyCountCorruptCap(state, utcNow(), out string todayKst);
                dailyCountDateKst = todayKst;
                dailyCountUsed = ApiCreditMonitor.DailyRefreshLimit;
                updatedCorrupt = true;
            }
            if (updatedCorrupt) RaiseChanged();
            return ApiCreditMonitor.DailyCountLoadStatus.Corrupt;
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
            return ApiCreditMonitor.DailyCountLoadStatus.TransientFailure;
        }

        bool updated = false;
        lock (sync)
        {
            if (dailyCountLoaded) return ApiCreditMonitor.DailyCountLoadStatus.Loaded;
            dailyCountLoaded = true;
            updated = ApiCreditMonitor.MergeStoredDailyCount(stored, ref dailyCountDateKst, ref dailyCountUsed);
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
        return ApiCreditMonitor.DailyCountLoadStatus.Loaded;
    }

    private async Task RunRefreshAsync(long gen, string? origin, CancellationTokenSource fetchCts, bool isAuto)
    {
        bool gateAcquired = false;
        bool httpAttempted = false;
        try
        {
            await gate.WaitAsync(fetchCts.Token).ConfigureAwait(false);
            gateAcquired = true;

            ApiCreditMonitor.DailyCountLoadStatus loadStatus = await EnsureDailyCountLoadedAsync(fetchCts.Token).ConfigureAwait(false);
            if (loadStatus != ApiCreditMonitor.DailyCountLoadStatus.Loaded)
            {
                if (!isAuto)
                    notify(loadStatus == ApiCreditMonitor.DailyCountLoadStatus.Corrupt
                        ? ApiCreditMonitor.DailyCountCorruptErrorText
                        : ApiCreditMonitor.DailyCountReadErrorText, true, true);
                return;
            }

            await EnsureCacheRestoredAsync(gen, fetchCts.Token).ConfigureAwait(false);

            ApiCreditRefreshAvailability blocked = default;
            bool isBlocked = false;
            lock (sync)
            {
                if (stopped || generation != gen || state.Mode != ApiCreditSourceMode.Active) return;
                DateTimeOffset startNow = utcNow().ToUniversalTime();
                ApiCreditState effective = ApiCreditRemotePolicy.ProjectSnapshot(
                    state with { IsRefreshing = false }, startNow, dailyCountDateKst, dailyCountUsed, cooldownUntilUtc,
                    dailyCountWriteError);
                ApiCreditRefreshAvailability availability = ApiCreditMonitor.EvaluateRefreshAvailability(effective, startNow);
                if (!availability.CanRefresh)
                {
                    blocked = availability;
                    isBlocked = true;
                }
            }
            if (isBlocked)
            {
                if (!isAuto) notify(ApiCreditPanelModel.RefreshBlockMessage(blocked), false, true);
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
                ApplyLocalFailure(gen, ApiCreditRemoteLocalFailure.InvalidAddress, utcNow(), isAuto);
                return;
            }

            string? token;
            try { token = secrets.Read(keychainAccount); }
            catch (Exception)
            {
                ApplyLocalFailure(gen, ApiCreditRemoteLocalFailure.CredentialStoreReadFailed, utcNow(), isAuto);
                return;
            }

            if (string.IsNullOrEmpty(token))
            {
                ApplyLocalFailure(gen, ApiCreditRemoteLocalFailure.MissingCredential, utcNow(), isAuto);
                return;
            }
            try { ApiCreditExportContract.ValidateServiceToken(token); }
            catch (ArgumentException)
            {
                ApplyLocalFailure(gen, ApiCreditRemoteLocalFailure.InvalidCredential, utcNow(), isAuto);
                return;
            }

            ApiCreditDailyCount countToPersist;
            lock (sync)
            {
                if (stopped || generation != gen || state.Mode != ApiCreditSourceMode.Active) return;
                DateTimeOffset startNow = utcNow().ToUniversalTime();
                string todayKst = ApiCreditMonitor.KstDateKey(startNow);
                int usedToday = string.Equals(dailyCountDateKst, todayKst, StringComparison.Ordinal) ? dailyCountUsed : 0;
                if (usedToday == 0)
                {
                    // A new KST day: yesterday's count errors are over, even while today's count is being saved.
                    dailyCountWriteError = "";
                    if (state.CacheError == ApiCreditMonitor.DailyCountCorruptErrorText) state = state with { CacheError = "" };
                }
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
                dailyCountWriteError = countError;
                if (generation == gen && countError.Length == 0 &&
                    state.CacheError is ApiCreditMonitor.DailyCountReadErrorText or ApiCreditMonitor.DailyCountCorruptErrorText)
                    state = state with { CacheError = "" };
            }

            fetchCts.Token.ThrowIfCancellationRequested();
            ApiCreditRemoteFetchResult fetch = await client.FetchAsync(endpoint, token, fetchCts.Token).ConfigureAwait(false);
            fetchCts.Token.ThrowIfCancellationRequested();

            DateTimeOffset now = utcNow().ToUniversalTime();
            await ApplyFetchResultAsync(gen, fetch, now, isAuto, fetchCts.Token).ConfigureAwait(false);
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
            // The automatic loop sleeps while a sign-in is required: let it look again after a manual read.
            if (!isAuto) SignalAutoWake();
            RaiseChanged();
        }
    }

    private async Task ApplyFetchResultAsync(long gen, ApiCreditRemoteFetchResult fetch, DateTimeOffset now,
        bool isAuto, CancellationToken cancellationToken)
    {
        ApiCreditRemoteReduction reduction;
        lock (sync)
        {
            if (generation != gen) return;
            reduction = ApiCreditRemotePolicy.Reduce(state, ApiCreditProvider.OpenAI, fetch, now);
            state = reduction.State;
        }

        string cacheError = reduction.CacheAction switch
        {
            ApiCreditRemoteCacheAction.Write => await WriteCacheAsync(reduction.CacheToWrite!, cancellationToken).ConfigureAwait(false),
            ApiCreditRemoteCacheAction.Delete => await DeleteCacheAsync().ConfigureAwait(false),
            _ => ""
        };

        if (cacheError.Length > 0)
        {
            lock (sync)
                if (generation == gen) state = state with { CacheError = cacheError };
        }

        if (!isAuto && reduction.Notice.Length > 0)
            notify(reduction.Notice, reduction.NoticeIsError, true);
    }

    private void ApplyLocalFailure(long gen, ApiCreditRemoteLocalFailure failure, DateTimeOffset now, bool isAuto)
    {
        ApiCreditRemoteReduction reduction;
        lock (sync)
        {
            if (generation != gen) return;
            reduction = ApiCreditRemotePolicy.ReduceLocalFailure(state, failure, now);
            state = reduction.State;
        }
        if (!isAuto && reduction.Notice.Length > 0)
            notify(reduction.Notice, reduction.NoticeIsError, true);
    }

    private async Task<string> WriteDailyCountAsync(ApiCreditDailyCount dailyCount)
    {
        try
        {
            await store.WriteApiCreditDailyCountAsync(ApiCreditProvider.OpenAI, dailyCount, CancellationToken.None).ConfigureAwait(false);
            return "";
        }
        catch { return ApiCreditRemotePolicy.DailyCountWriteErrorText; }
    }

    private async Task<string> WriteCacheAsync(ApiCreditCache cache, CancellationToken token)
    {
        try
        {
            await store.WriteApiCreditCacheAsync(cache, token).ConfigureAwait(false);
            lock (sync) cachePurgeUnmarked = false;
            // A mark that stays would drop this new balance on the next start, so it is reported as a failed save.
            DeletePendingMarker.Clear(cachePurgePath);
            return "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return ApiCreditRemotePolicy.CacheWriteErrorText; }
    }

    private async Task<string> DeleteCacheAsync()
    {
        // Mark before waiting for SQLite: the app may end while the delete waits.
        bool marked = DeletePendingMarker.TryCreate(cachePurgePath);
        try
        {
            await store.DeleteApiCreditCacheAsync(ApiCreditProvider.OpenAI, CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            lock (sync) cachePurgeUnmarked = !marked;
            return ApiCreditRemotePolicy.CacheDeleteErrorText;
        }
        ClearCachePurge();
        return "";
    }

    // The saved balance is gone. A mark that cannot be removed only repeats the delete on the next start.
    private void ClearCachePurge()
    {
        lock (sync) cachePurgeUnmarked = false;
        try { DeletePendingMarker.Clear(cachePurgePath); }
        catch { }
    }

    private void RaiseChanged()
    {
        try { changed(); }
        catch { }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? toCancel;
        lock (sync)
        {
            if (stopped) return;
            stopped = true;
            toCancel = activeFetch;
        }
        lifetime.Cancel();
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
        bool unmarked;
        lock (sync) unmarked = cachePurgeUnmarked;
        if (unmarked) DeletePendingMarker.TryCreate(cachePurgePath);
        client.Dispose();
        autoWake.Dispose();
        gate.Dispose();
        lifetime.Dispose();
    }
}
