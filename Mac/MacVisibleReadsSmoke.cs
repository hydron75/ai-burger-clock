namespace AiBurgerClock;

// The hourly Claude read around a screen that is off or locked: the shared monitor with a synthetic screen, page and
// clock. No window, network or real time is used.
internal static class MacVisibleReadsSmoke
{
    private const ApiCreditProvider Provider = ApiCreditProvider.Claude;
    private static readonly TimeSpan Kst = TimeSpan.FromHours(9);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("API credits: " + message);
    }

    // Times are minutes after 22:00 KST, so the reads are due at 32, 92, 152...
    private sealed class Night(double end, params (double From, double To)[] hidden) : IApiCreditPageReader, IApiCreditStore
    {
        private static readonly DateTimeOffset Start = new(2035, 4, 27, 22, 0, 0, Kst);
        private readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private DateTimeOffset now = Start.AddMinutes(5);
        private ApiCreditMonitor? monitor;
        private int waits;
        internal readonly List<double> Reads = [];
        internal readonly Queue<(double At, Action<ApiCreditMonitor> Do)> Actions = new();
        // The screen goes off for five minutes during these reads (counted from 1).
        internal int[] Interrupted = [];
        internal string? PageText;
        internal int UsedToday;
        internal ApiCreditState State = null!;

        private double Minute => (now - Start).TotalMinutes;
        private double off = double.MaxValue;
        private bool Visible() => !(Minute >= off && Minute < off + 5) && !hidden.Any(range => Minute >= range.From && Minute < range.To);

        // A page that is hidden at any time ends unreadable after 12 s.
        public Task<ApiCreditPageLoad> LoadAsync(ApiCreditProvider provider, string url, string script, CancellationToken token)
        {
            Reads.Add(Minute);
            bool drawn = Visible();
            if (Interrupted.Contains(Reads.Count)) off = Minute + 1 / 60.0;
            now = now.AddSeconds(2);
            drawn &= Visible();
            if (!drawn) now = now.AddSeconds(10);
            return Task.FromResult(new ApiCreditPageLoad(url, PageText ?? (drawn ? "Billing\nCredit balance\n$2.50" : "Billing")));
        }

        private async Task<bool> WaitAsync(SemaphoreSlim wake, TimeSpan delay, CancellationToken token)
        {
            if (++waits > 20_000) ended.TrySetException(new InvalidOperationException("API credits: the wait spins."));
            if (Actions.TryPeek(out var next) && Start.AddMinutes(next.At) <= now + delay)
            {
                Actions.Dequeue();
                now = Start.AddMinutes(next.At);
                next.Do(monitor!);
                return await wake.WaitAsync(TimeSpan.Zero, token);
            }
            if (Minute + delay.TotalMinutes > end || ended.Task.IsCompleted)
            {
                ended.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
            now += delay;
            return false;
        }

        internal async Task<Night> RunAsync()
        {
            var reads = new MacVisibleReads(this, Visible, () => monitor!.Snapshot().Single(item => item.Provider == Provider),
                () => now, WaitAsync);
            using (monitor = new ApiCreditMonitor(reads, this, new ApiCreditSettings(Claude: new(Enabled: true)), () => now,
                autoRefreshMinute: ApiCreditMonitor.MacAutoRefreshMinute, waitForWake: reads.WaitAsync))
            {
                monitor.Start(Provider);
                // A monitor that stops scheduling (sign-in needed, off) never gets to the end.
                await Task.WhenAny(ended.Task, Task.Delay(1000));
                if (ended.Task.IsFaulted) await ended.Task;
                State = monitor.Snapshot().Single(item => item.Provider == Provider);
                await monitor.StopAsync();
            }
            return this;
        }

        // Each read within a quarter minute after the expected time.
        internal bool ReadAt(params double[] expected) => Reads.Count == expected.Length &&
            Reads.Zip(expected).All(pair => pair.First >= pair.Second && pair.First - pair.Second <= 0.25);

        public string DatabasePath => Path.Combine(Path.GetTempPath(), "synthetic-" + Guid.NewGuid().ToString("N") + ".db");
        public Task<ApiCreditCache?> ReadCacheAsync(ApiCreditProvider provider, CancellationToken token) => Task.FromResult<ApiCreditCache?>(null);
        public Task WriteCacheAsync(ApiCreditCache cache, CancellationToken token) => Task.CompletedTask;
        public Task DeleteCacheAsync(ApiCreditProvider provider, CancellationToken token) => Task.CompletedTask;
        public Task<ApiCreditDailyCount?> ReadDailyCountAsync(ApiCreditProvider provider, CancellationToken token) =>
            Task.FromResult<ApiCreditDailyCount?>(new(UsageStore.ApiCreditDailyCountVersion, ApiCreditMonitor.KstDateKey(now), UsedToday));
        public Task WriteDailyCountAsync(ApiCreditProvider provider, ApiCreditDailyCount count, CancellationToken token)
        {
            UsedToday = count.Count;
            return Task.CompletedTask;
        }
    }

    internal static async Task VerifyAsync()
    {
        Night night = await new Night(100).RunAsync();
        Check(night.ReadAt(32, 92) && night.UsedToday == 2, "the hourly read of a visible screen changed.");

        night = await new Night(100, (10, 80)).RunAsync();
        Check(night.ReadAt(80, 92) && night.UsedToday == 2 && night.State.Failure is null,
            "a read put off by a hidden screen was counted, or not made once when the screen was back.");
        night = await new Night(300, (10, 279)).RunAsync();
        Check(night.ReadAt(279) && night.UsedToday == 1,
            "several hourly reads put off were made more than once.");
        night = await new Night(60, (10, 31)).RunAsync();
        Check(night.ReadAt(32), "a screen that was back before the hourly read got an extra read.");
        night = await new Night(90, (10, 50), (50.05, 60)).RunAsync();
        Check(night.ReadAt(60), "a screen that was on for an instant started a read, or two came of it.");

        // The screen goes off during the read.
        night = await new Night(100) { Interrupted = [1] }.RunAsync();
        Check(night.ReadAt(32, 37, 92) && night.State.Failure is null, "an interrupted read was not repeated once.");
        night = await new Night(100, (32.02, 32.3)).RunAsync();
        Check(night.Reads.Count == 3 && night.Reads[1] is >= 33.2 and < 33.6, "the repeated read did not keep the 60 s wait.");
        night = await new Night(160) { Interrupted = [1, 2, 3] }.RunAsync();
        Check(night.ReadAt(32, 37, 92, 97, 152), "an interrupted repeat was repeated again, or the next hour got no repeat.");

        // A failure with the screen on is left to the next hour, as before.
        night = await new Night(100) { PageText = "Billing" }.RunAsync();
        Check(night.ReadAt(32, 92), "a failure with a visible screen was repeated.");

        // The monitor's own rules.
        night = await new Night(200, (10, 80)) { PageText = "Sign in" }.RunAsync();
        Check(night.ReadAt(80) && night.State.Failure?.Kind == ApiCreditFailureKind.LoginRequired, "reads went on after sign-in needed.");
        // Past midnight, when the count starts again: the refused read is not kept until then.
        night = await new Night(130, (10, 80)) { UsedToday = ApiCreditMonitor.DailyRefreshLimit }.RunAsync();
        Check(night.Reads.Count == 0, "a read that was put off passed the daily limit.");
        // The last read of the day is interrupted and its repeat is refused: the first read after midnight still gets its own.
        night = await new Night(180) { UsedToday = ApiCreditMonitor.DailyRefreshLimit - 1, Interrupted = [1, 2] }.RunAsync();
        Check(night.ReadAt(32, 152, 157) && night.State.Failure is null,
            "a repeat refused by the daily limit took the repeat of the next day's first read.");
        night = new Night(85, (10, 80));
        night.Actions.Enqueue((40, monitor => monitor.SetProviderOff(Provider)));
        await night.RunAsync();
        Check(night.Reads.Count == 0, "a read that was put off survived '끄기'.");

        // "지금 조회" is not held back, and what it could not read is read once when the screen is back.
        night = new Night(85, (10, 80));
        night.Actions.Enqueue((40, monitor => monitor.RequestProviderRefresh(Provider)));
        await night.RunAsync();
        Check(night.ReadAt(40, 80) && night.State.Failure is null, "a manual read with a hidden screen was held back or not repeated.");
    }
}
