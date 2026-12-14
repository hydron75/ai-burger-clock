namespace AiBurgerClock;

// Observe accepted manual menu refreshes and scheduled auto-refreshes. Login also starts a read without exporting.
internal sealed class WindowsCreditExportBridge
{
    private readonly ApiCreditMonitor monitor;
    internal event Action<IReadOnlyList<ApiCreditState>>? Completed;

    internal WindowsCreditExportBridge(ApiCreditMonitor monitor)
    {
        this.monitor = monitor;
        monitor.ReadCompleted += ObserveCompleted;
    }

    internal ApiCreditRefreshBlockReason Refresh(ApiCreditProvider provider) =>
        monitor.RequestProviderRefresh(provider);

    internal void Forget(ApiCreditProvider provider) { }

    internal void Off(ApiCreditProvider provider, bool notify)
    {
        monitor.SetProviderOff(provider);
        if (notify) Completed?.Invoke(monitor.Snapshot());
    }

    private void ObserveCompleted(ApiCreditProvider provider, ApiCreditRefreshKind kind)
    {
        if (kind is not (ApiCreditRefreshKind.Manual or ApiCreditRefreshKind.Auto)) return;
        var states = monitor.Snapshot();
        var state = states.FirstOrDefault(s => s.Provider == provider);
        if (state is { Mode: ApiCreditSourceMode.Active, CheckedAtUtc: not null })
            Completed?.Invoke(states);
    }
}
