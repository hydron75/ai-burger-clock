using System.Diagnostics;

namespace AiBurgerClock;

internal static class WindowsRunningInstance
{
    internal static RegisteredWaitHandle Listen(EventWaitHandle quitEvent, Control dispatcher, Action exitApplication)
    {
        // Ensure the UI thread owns a handle before any request can arrive.
        _ = dispatcher.Handle;
        return ThreadPool.RegisterWaitForSingleObject(quitEvent, (_, _) =>
        {
            try { dispatcher.BeginInvoke(exitApplication); }
            catch (InvalidOperationException) { /* The UI dispatcher is already shutting down. */ }
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    internal static int? TryRunQuitCommand(string[] args, string mutexName, string eventName, TimeSpan timeout)
    {
        if (!args.Contains("--quit-running", StringComparer.OrdinalIgnoreCase)) return null;
        if (args.Length != 1) return 2;
        if (!Mutex.TryOpenExisting(mutexName, out var mutex)) return 3;
        using (mutex)
        {
            if (WaitForExit(mutex, TimeSpan.Zero)) return 3;

            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                var remaining = timeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) return 1;

                if (EventWaitHandle.TryOpenExisting(eventName, out var quitEvent))
                {
                    using (quitEvent) quitEvent.Set();
                    remaining = timeout - elapsed.Elapsed;
                    return WaitForExit(mutex, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero) ? 0 : 1;
                }

                // The mutex can be owned before the tray instance has created its event.
                var startupPoll = TimeSpan.FromMilliseconds(25);
                if (WaitForExit(mutex, remaining < startupPoll ? remaining : startupPoll)) return 0;
            }
        }
    }

    private static bool WaitForExit(Mutex mutex, TimeSpan timeout)
    {
        try
        {
            if (!mutex.WaitOne(timeout)) return false;
        }
        catch (AbandonedMutexException) { /* The owner is gone; the waiter now owns the mutex. */ }

        mutex.ReleaseMutex();
        return true;
    }
}
