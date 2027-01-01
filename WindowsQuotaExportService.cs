namespace AiBurgerClock;

internal sealed record WindowsQuotaExportStatus(bool Ready, bool Enabled, string SiteUrl,
    bool Sending, DateTimeOffset? LastSuccessUtc, DateTimeOffset? RetryAtUtc, WindowsQuotaExportFailure Failure,
    bool CreditsEnabled, bool? CreditSuccess, bool NeedsCredential);

// Single background sender; no await/file/network operation runs in a monitor callback or UI tick.
// Settings are separate from UsageStore. Pending snapshots and delivery status are session-only.
internal sealed class WindowsQuotaExportService : IDisposable
{
    internal static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(15);
    private static readonly int[] RetrySeconds = [30, 120, 300, 900];
    private sealed record Draft(IReadOnlyList<QuotaState> States, DateTimeOffset AtUtc, bool Manual);
    private sealed record Packet(Uri Endpoint, byte[] Body, bool Manual);
    private readonly object sync = new();
    private readonly SemaphoreSlim settingsGate = new(1, 1);
    private readonly IWindowsQuotaExportSettingsStore store;
    private readonly IWindowsQuotaExportCredentials credentials;
    private readonly IWindowsQuotaExportTransport transport;
    private readonly Func<IReadOnlyList<QuotaState>> snapshot;
    private readonly TimeProvider clock;
    private readonly string appVersion;
    private readonly CancellationTokenSource lifetime = new();
    private WindowsQuotaExportSettings? settings;
    private Draft? pending;
    private Packet? retry;
    private CancellationTokenSource? activeRequest;
    private Task creditWorker = Task.CompletedTask;
    private CancellationTokenSource? activeCredit;
    private bool? creditSuccess;
    private bool creditOffPending;
    private Task worker = Task.CompletedTask;
    private bool ready, running, stopped;
    private Task localSave = Task.CompletedTask;
    private bool Saving => !localSave.IsCompleted;
    internal Task LocalSave { get { lock (sync) return localSave; } }
    private long epoch, heartbeatDue, notBefore;
    private bool delayed;
    private int failures;
    private DateTimeOffset? lastSuccess;
    private WindowsQuotaExportFailure failure;
    internal Task Initialization { get; }
    internal event Action? Changed;

    internal WindowsQuotaExportService(IWindowsQuotaExportSettingsStore store,
        IWindowsQuotaExportCredentials credentials, IWindowsQuotaExportTransport transport,
        Func<IReadOnlyList<QuotaState>> snapshot, string appVersion, TimeProvider? clock = null)
    {
        this.store = store; this.credentials = credentials; this.transport = transport;
        this.snapshot = snapshot; this.appVersion = appVersion; this.clock = clock ?? TimeProvider.System;
        Initialization = Task.Run(() =>
        {
            try
            {
                var loaded = store.Load();
                lock (sync)
                {
                    if (stopped) return;
                    settings = loaded; ready = true; heartbeatDue = After(HeartbeatInterval);
                    if (!loaded.Enabled) pending = null;
                }
            }
            catch { lock (sync) { ready = true; failure = WindowsQuotaExportFailure.Settings; pending = null; } }
            Notify(); StartWorker();
        });
    }

    private long After(TimeSpan delay) => checked(clock.GetTimestamp() + (long)(delay.TotalSeconds * clock.TimestampFrequency));

    internal WindowsQuotaExportStatus Status
    {
        get
        {
            lock (sync)
            {
                DateTimeOffset? due = delayed ? clock.GetUtcNow() +
                    TimeSpan.FromSeconds(Math.Max(0, (double)(notBefore - clock.GetTimestamp()) / clock.TimestampFrequency)) : null;
                return new(ready && settings is not null, settings?.Enabled == true && !Saving && !stopped, settings?.SiteUrl ?? "",
                    running, lastSuccess, due, failure, settings?.CreditsEnabled == true, creditSuccess,
                    settings is { SiteUrl.Length: > 0, CredentialBound: false });
            }
        }
    }

    internal void Completed(IReadOnlyList<QuotaState> states) => Offer(states, manual: false);

    private void Offer(IReadOnlyList<QuotaState> states, bool manual)
    {
        lock (sync)
        {
            if (stopped || Saving || (ready && settings?.Enabled != true && !manual)) return;
            pending = new(states.ToArray(), clock.GetUtcNow(), manual || pending?.Manual == true);
            StartWorkerLocked();
        }
    }

    // Called by the existing one-second UI timer. Resume catches up once, not in bursts.
    // Network recovery never bypasses backoff or asks the CLI for another reading.
    internal void Tick()
    {
        lock (sync)
        {
            if (stopped || Saving || !ready || settings?.Enabled != true || clock.GetTimestamp() < heartbeatDue)
            {
                StartWorkerLocked();
                return;
            }
            heartbeatDue = After(HeartbeatInterval);
        }
        // Take the monitor snapshot outside the service lock.
        try { Offer(snapshot(), manual: false); }
        catch
        {
            lock (sync) failure = WindowsQuotaExportFailure.Payload;
            Notify();
            StartWorker();
        }
    }

    internal async Task<bool?> CredentialStoredAsync()
    {
        await Initialization.ConfigureAwait(false);
        return await Task.Run<bool?>(() => { try { return credentials.Exists(); } catch { return null; } }).ConfigureAwait(false);
    }

    internal async Task<bool> SaveAsync(bool enabled, string siteUrl, string? replacementToken, bool creditsEnabled = false)
    {
        await Initialization.ConfigureAwait(false);
        string origin = "";
        try
        {
            if (siteUrl.Trim().Length > 0 || enabled || replacementToken is not null)
                origin = WindowsQuotaExportSettingsStore.Endpoint(siteUrl.Trim()).GetLeftPart(UriPartial.Authority);
        }
        catch { lock (sync) failure = WindowsQuotaExportFailure.Address; Notify(); return false; }
        try { if (replacementToken is not null) WindowsQuotaExportCredentials.Validate(replacementToken); }
        catch { lock (sync) failure = WindowsQuotaExportFailure.Credential; Notify(); return false; }
        CancellationTokenSource? cancel, cancelCredit;
        Task<bool> save;
        lock (sync)
        {
            if (stopped || Saving || settings is null) return false;
            if (replacementToken is null && origin.Length > 0 && (!settings.CredentialBound || origin != settings.SiteUrl))
            {
                failure = WindowsQuotaExportFailure.Credential;
                return false;
            }
            // Do not invalidate queued credit removals for an unchanged subscription.
            // An OFF save may still need to persist a previous failed disable.
            if (replacementToken is null && enabled && settings.Enabled && origin == settings.SiteUrl &&
                creditsEnabled == settings.CreditsEnabled)
                return true;
            epoch++; cancel = activeRequest; cancelCredit = activeCredit; creditSuccess = null;
            creditOffPending = false;
            pending = null; retry = null; delayed = false; failures = 0;
            // Publish the local write before another window or shutdown can observe this save.
            localSave = save = Task.Run(PersistAsync);
        }
        Notify();
        bool saved = await save.ConfigureAwait(false);
        Notify();
        return saved;

        async Task<bool> PersistAsync()
        {
            try { cancel?.Cancel(); } catch (ObjectDisposedException) { }
            try { cancelCredit?.Cancel(); } catch (ObjectDisposedException) { }
            await settingsGate.WaitAsync().ConfigureAwait(false);
            var failedPhase = WindowsQuotaExportFailure.Settings;
            try
            {
                // A token/configuration update cannot be atomic across two Windows stores.
                // Neither the old nor the new origin is safe until both writes succeed.
                if (replacementToken is not null)
                {
                    var unbound = store.Update(false, "");
                    lock (sync) { settings = unbound; lastSuccess = null; }
                    failedPhase = WindowsQuotaExportFailure.Credential;
                    credentials.Replace(replacementToken);
                    failedPhase = WindowsQuotaExportFailure.Settings;
                }
                var updated = store.Update(enabled, origin, creditsEnabled);
                lock (sync)
                {
                    if (settings?.SiteUrl != updated.SiteUrl) lastSuccess = null;
                    settings = updated; failure = WindowsQuotaExportFailure.None;
                    heartbeatDue = After(HeartbeatInterval);
                }
                return true;
            }
            catch
            {
                lock (sync)
                {
                    if (settings is not null) settings = settings with { Enabled = false, CreditsEnabled = false };
                    failure = failedPhase;
                }
                return false;
            }
            finally { settingsGate.Release(); }
        }
    }

    // Explicit button only. OFF permits this one request, without automatic retries.
    internal async Task<bool> TestAsync()
    {
        await Initialization.ConfigureAwait(false);
        lock (sync) if (stopped || Saving || settings is not { CredentialBound: true, SiteUrl.Length: > 0 }) return false;
        try { Offer(snapshot(), manual: true); return true; }
        catch { lock (sync) failure = WindowsQuotaExportFailure.Payload; Notify(); return false; }
    }

    // Credits are ordered independently. No timer, quota retries or test button enqueue them.
    internal void CreditsCompleted(WindowsCreditExportBridge.Delivery delivery)
    {
        lock (sync)
        {
            if (stopped || Saving || delivery.Revoked || settings is not { Enabled: true, CreditsEnabled: true }) return;
            // A silent account switch only replaces a revoked, still-pending explicit removal.
            if (!delivery.Notify && !creditOffPending) return;
            if (delivery.Clearing) creditOffPending = true;
            var previous = creditWorker;
            var version = epoch;
            var at = clock.GetUtcNow();
            creditWorker = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                await SendCreditsAsync(delivery, at, version).ConfigureAwait(false);
            });
        }
    }

    private async Task SendCreditsAsync(WindowsCreditExportBridge.Delivery delivery, DateTimeOffset at, long version)
    {
        bool success = false;
        try
        {
            using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, delivery.Cancellation);
            await settingsGate.WaitAsync(request.Token).ConfigureAwait(false);
            WindowsQuotaExportSettings reserved;
            try
            {
                lock (sync) if (stopped || Saving || delivery.Revoked || version != epoch) return;
                reserved = ReserveSequence(credits: true);
                lock (sync)
                {
                    if (stopped || Saving || delivery.Revoked || version != epoch) return;
                    activeCredit = request;
                }
            }
            finally { settingsGate.Release(); }
            var body = ApiCreditExportContract.Serialize(delivery.States, reserved.SourceId, reserved.CreditSeq, at, appVersion);
            if (delivery.Revoked) return;
            var result = await transport.SendAsync(ApiCreditExportContract.Endpoint(reserved.SiteUrl), body, request.Token).ConfigureAwait(false);
            success = result.Succeeded;
        }
        catch { /* Report only the outcome. Never persist credit payloads or exception text. */ }
        finally
        {
            lock (sync)
            {
                activeCredit = null;
                if (!stopped && !delivery.Revoked && version == epoch)
                {
                    creditSuccess = success;
                    if (delivery.Clearing) creditOffPending = false;
                }
            }
            Notify();
        }
    }

    // A reservation advances counters only. It cannot restore consent or change the destination.
    private WindowsQuotaExportSettings ReserveSequence(bool credits = false)
    {
        var reserved = store.ReserveSequence(credits);
        lock (sync)
            if (!reserved.CredentialBound || settings is not { CredentialBound: true, SiteUrl.Length: > 0 } ||
                reserved.SiteUrl != settings.SiteUrl)
                throw new InvalidOperationException("Export destination changed.");
        return reserved;
    }

    private void StartWorker()
    {
        lock (sync) StartWorkerLocked();
    }

    private void StartWorkerLocked()
    {
        if (stopped || Saving || !ready || settings is null || running || (pending is null && retry is null) ||
            (delayed && clock.GetTimestamp() < notBefore && pending?.Manual != true)) return;
        running = true;
        worker = Task.Run(ProcessAsync);
    }

    private async Task ProcessAsync()
    {
        try
        {
            while (true)
            {
                Draft? draft; Packet? packet; long version;
                lock (sync)
                {
                    if (stopped || Saving || settings is null || (delayed && clock.GetTimestamp() < notBefore && pending?.Manual != true)) return;
                    if (!settings.Enabled && pending?.Manual != true && retry?.Manual != true) { pending = null; retry = null; return; }
                    version = epoch; draft = pending; pending = null;
                    packet = draft is null ? retry : null; retry = null; delayed = false;
                    if (draft is null && packet is null) return;
                }
                try
                {
                    if (draft is not null)
                    {
                        await settingsGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
                        try
                        {
                            lock (sync) if (stopped || Saving || epoch != version) continue;
                            var reserved = ReserveSequence();
                            packet = new(WindowsQuotaExportSettingsStore.Endpoint(reserved.SiteUrl),
                                WindowsQuotaExportSnapshot.Serialize(draft.States, reserved, draft.AtUtc, appVersion), draft.Manual);
                        }
                        finally { settingsGate.Release(); }
                    }
                    using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    lock (sync)
                    {
                        if (stopped || Saving || epoch != version) continue;
                        activeRequest = request;
                    }
                    Notify();
                    var result = await transport.SendAsync(packet!.Endpoint, packet.Body, request.Token).ConfigureAwait(false);
                    lock (sync)
                    {
                        if (stopped || Saving || epoch != version) continue;
                        failure = result.Failure;
                        if (result.Succeeded) { lastSuccess = clock.GetUtcNow(); failures = 0; }
                        else if (result.Retry && settings?.Enabled == true)
                        {
                            retry = packet; DelayRetry();
                        }
                        else failures = 0;
                    }
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
                catch (OperationCanceledException) { /* Disabled/reconfigured while a request was running. */ }
                catch (InvalidDataException)
                { lock (sync) if (!stopped && epoch == version) { failure = WindowsQuotaExportFailure.Payload; failures = 0; } }
                catch
                {
                    lock (sync)
                    {
                        if (!stopped && !Saving && epoch == version)
                        {
                            failure = WindowsQuotaExportFailure.Settings;
                            if (settings?.Enabled == true)
                            {
                                if (pending is null && draft is not null) pending = draft with { Manual = false };
                                retry = packet; DelayRetry();
                            }
                        }
                    }
                }
                finally { lock (sync) activeRequest = null; Notify(); }
            }
        }
        finally
        {
            lock (sync) running = false;
            Notify(); StartWorker();
        }
    }

    private void DelayRetry()
    {
        notBefore = After(TimeSpan.FromSeconds(RetrySeconds[Math.Min(failures, RetrySeconds.Length - 1)]));
        failures = Math.Min(failures + 1, RetrySeconds.Length); delayed = true;
    }

    private void Notify()
    {
        if (Changed is not { } handlers) return;
        foreach (Action handler in handlers.GetInvocationList())
            try { handler(); } catch { /* A settings window cannot affect polling or the sender. */ }
    }

    internal async Task WaitForIdleAsync()
    {
        await Initialization.ConfigureAwait(false);
        while (true)
        {
            Task current, credits; lock (sync) { current = worker; credits = creditWorker; }
            await credits.ConfigureAwait(false);
            await current.ConfigureAwait(false);
            lock (sync) if (!running && ReferenceEquals(current, worker) && ReferenceEquals(credits, creditWorker)) return;
        }
    }

    internal Task StopAsync()
    {
        lock (sync)
        {
            if (stopped) return localSave;
            stopped = true; epoch++; pending = null; retry = null; delayed = false;
        }
        lifetime.Cancel(); // Cancel HTTP immediately. Only the local settings write is awaited.
        return LocalSave;
    }

    public void Dispose() { _ = StopAsync(); transport.Dispose(); }
}
