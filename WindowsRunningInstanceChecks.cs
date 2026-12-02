namespace AiBurgerClock;

internal static class WindowsRunningInstanceChecks
{
    internal static int Run()
    {
        string mutexName = @"Local\AiBurgerClock-Test-" + Guid.NewGuid().ToString("N");
        string eventName = mutexName + "-Quit";
        string[] command = ["--quit-running"];
        var timeout = TimeSpan.FromSeconds(10);

        int count = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Windows quit command: " + name);
            count++;
        }

        Check(WindowsRunningInstance.TryRunQuitCommand([], mutexName, eventName, timeout) is null, "normal arguments pass through");
        Check(WindowsRunningInstance.TryRunQuitCommand(["--quit-running", "--autostart"], mutexName, eventName, timeout) == 2,
            "mixed arguments rejected");
        Check(WindowsRunningInstance.TryRunQuitCommand(command, mutexName, eventName, timeout) == 3, "no instance returns 3");

        using var mutex = new Mutex(true, mutexName, out bool created);
        Check(created, "isolated mutex created");
        using var quitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
        using var dispatcher = new Control();

        // An unresponsive synthetic instance times out, even when the request is signaled.
        var timedOut = Task.Run(() =>
            WindowsRunningInstance.TryRunQuitCommand(command, mutexName, eventName, TimeSpan.FromMilliseconds(100)));
        Check(timedOut.GetAwaiter().GetResult() == 1 && quitEvent.WaitOne(0), "signal sent and locked instance times out");
        quitEvent.Reset();

        int uiThread = Environment.CurrentManagedThreadId;
        int exitThread = -1;
        var listener = WindowsRunningInstance.Listen(quitEvent, dispatcher, () => exitThread = Environment.CurrentManagedThreadId);
        Task<int?> request;
        try
        {
            request = Task.Run(() => WindowsRunningInstance.TryRunQuitCommand(command, mutexName, eventName, timeout));
            Check(SpinWait.SpinUntil(() =>
            {
                Application.DoEvents();
                return exitThread != -1;
            }, TimeSpan.FromSeconds(5)), "signal reached the exit callback");
            Check(exitThread == uiThread && !request.IsCompleted, "exit callback runs on the UI thread before the mutex is released");
        }
        finally
        {
            WindowsRunningInstance.StopListening(listener);
            mutex.ReleaseMutex();
        }

        Check(request.GetAwaiter().GetResult() == 0, "mutex release confirms the exit");

        quitEvent.Reset();
        bool lateExit = false;
        var stoppedListener = WindowsRunningInstance.Listen(quitEvent, dispatcher, () => lateExit = true);
        WindowsRunningInstance.StopListening(stoppedListener);
        quitEvent.Set();
        Check(!SpinWait.SpinUntil(() =>
        {
            Application.DoEvents();
            return lateExit;
        }, TimeSpan.FromMilliseconds(200)), "signal after listener removal does not reach the exit callback");
        return count;
    }
}
