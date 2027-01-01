namespace AiBurgerClock;

// Observe accepted manual menu refreshes and scheduled auto-refreshes. Login also starts a read without exporting.
internal sealed class WindowsCreditExportBridge : IDisposable
{
    internal sealed record Delivery(IReadOnlyList<ApiCreditState> States, CancellationToken Cancellation,
        bool Clearing = false, bool Notify = true)
    {
        internal bool Revoked => Cancellation.IsCancellationRequested;
    }

    private readonly object sync = new();
    private CancellationTokenSource generation = new();
    private readonly ApiCreditMonitor monitor;
    private bool disposed;
    internal event Action<Delivery>? Completed;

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
        lock (sync)
        {
            if (disposed) return;
            bool wasActive = monitor.Snapshot().Any(s => s.Provider == provider && s.Mode == ApiCreditSourceMode.Active);
            if (wasActive)
            {
                generation.Cancel();
                generation.Dispose();
                generation = new();
            }
            monitor.SetProviderOff(provider);
            if (notify || wasActive)
                Completed?.Invoke(new(monitor.Snapshot(), generation.Token, Clearing: true, Notify: notify));
        }
    }

    private void ObserveCompleted(ApiCreditProvider provider, ApiCreditRefreshKind kind)
    {
        if (kind is not (ApiCreditRefreshKind.Manual or ApiCreditRefreshKind.Auto)) return;
        // Capture and enqueue in one order across all provider runners and UI actions.
        lock (sync)
        {
            if (disposed) return;
            var states = monitor.Snapshot();
            var state = states.FirstOrDefault(s => s.Provider == provider);
            if (state is { Mode: ApiCreditSourceMode.Active, CheckedAtUtc: not null })
                Completed?.Invoke(new(states, generation.Token));
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            monitor.ReadCompleted -= ObserveCompleted;
            Completed = null;
            generation.Cancel();
            generation.Dispose();
        }
    }
}
