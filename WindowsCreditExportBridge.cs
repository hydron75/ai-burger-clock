namespace AiBurgerClock;

// Observe only accepted menu requests. Login also starts a read, without a manual request.
internal sealed class WindowsCreditExportBridge
{
    private readonly ApiCreditMonitor monitor;
    private readonly Dictionary<ApiCreditProvider, bool> manual = new();
    internal event Action<IReadOnlyList<ApiCreditState>>? Completed;

    internal WindowsCreditExportBridge(ApiCreditMonitor monitor)
    {
        this.monitor = monitor;
        monitor.Changed += Observe;
    }

    internal ApiCreditRefreshBlockReason Refresh(ApiCreditProvider provider)
    {
        lock (manual)
        {
            var reason = monitor.RequestProviderRefresh(provider);
            if (reason == ApiCreditRefreshBlockReason.None) manual[provider] = false;
            return reason;
        }
    }

    internal void Forget(ApiCreditProvider provider)
    {
        lock (manual) manual.Remove(provider);
    }

    internal void Off(ApiCreditProvider provider, bool notify)
    {
        Forget(provider);
        monitor.SetProviderOff(provider);
        if (notify) Completed?.Invoke(monitor.Snapshot());
    }

    private void Observe()
    {
        lock (manual)
        {
            if (manual.Count == 0) return;
            var states = monitor.Snapshot();
            foreach (var state in states)
            {
                if (!manual.TryGetValue(state.Provider, out bool started)) continue;
                if (state.IsRefreshing) manual[state.Provider] = true;
                else if (started)
                {
                    manual.Remove(state.Provider);
                    if (state.Mode == ApiCreditSourceMode.Active && state.CheckedAtUtc.HasValue)
                        Completed?.Invoke(states);
                }
            }
        }
    }
}
