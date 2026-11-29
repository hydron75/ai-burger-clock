using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AiBurgerClock;

internal sealed partial class AccountQuotaClient
{
    internal static readonly TimeSpan AuthTimeout = TimeSpan.FromSeconds(15);

    private sealed class CliAuthProbe(AccountQuotaClient client, QuotaProvider provider) : IQuotaAuthProbe
    {
        public Task<QuotaAuth> ProbeAsync(DateTimeOffset startedAtUtc, CancellationToken cancellationToken) =>
            RunAuthWithDeadlineAsync(startedAtUtc, AuthTimeout, cancellationToken,
                token => client.ReadAuthAsync(provider, startedAtUtc, token));
    }

    public IQuotaAuthProbe? AuthProbe(QuotaProvider provider) =>
        provider is QuotaProvider.Claude or QuotaProvider.Codex ? new CliAuthProbe(this, provider) : null;

    internal static async Task<QuotaAuth> RunAuthWithDeadlineAsync(DateTimeOffset startedAtUtc, TimeSpan timeout,
        CancellationToken cancellationToken, Func<CancellationToken, Task<QuotaAuth>> read)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            var result = await read(deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(QuotaAuthStatus.Unknown, startedAtUtc);
        }
        catch (Exception error) when (error is QuotaReadException or IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            // Process errors may include CLI paths or account details.
            return new(QuotaAuthStatus.Unknown, startedAtUtc);
        }
    }

    private async Task<QuotaAuth> ReadAuthAsync(QuotaProvider provider, DateTimeOffset startedAtUtc, CancellationToken token)
    {
        using var process = new Process();
        using var pipes = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task<string>? reply = null;
        Task? unused = null;
        bool started = false;
        try
        {
            string executable = GetExecutable(provider);
            if (!CanExecute(executable)) return new(QuotaAuthStatus.Unknown, startedAtUtc);
            string directory = WorkingDirectory;
            Directory.CreateDirectory(directory);
            process.StartInfo = CreateAuthStartInfo(provider, executable, directory);
            token.ThrowIfCancellationRequested();
            if (!process.Start()) return new(QuotaAuthStatus.Unknown, startedAtUtc);
            started = true;
            process.StandardInput.Close();
            bool claude = provider == QuotaProvider.Claude;
            reply = ReadAuthOutputAsync(claude ? process.StandardOutput : process.StandardError, pipes.Token);
            unused = DrainErrorAsync(claude ? process.StandardError : process.StandardOutput, pipes.Token);
            Task first = await Task.WhenAny(reply, unused).ConfigureAwait(false);
            await first.ConfigureAwait(false);
            await Task.WhenAll(reply, unused, process.WaitForExitAsync(token)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            string output = await reply.ConfigureAwait(false);
            return claude ? ClaudeAuth.Parse(process.ExitCode, output, startedAtUtc)
                : CodexAuth.Parse(process.ExitCode, output, startedAtUtc);
        }
        finally
        {
            pipes.Cancel();
            if (started) await StopCliProcessAsync(process).ConfigureAwait(false);
            await ObserveStoppedAsync(reply).ConfigureAwait(false);
            await ObserveStoppedAsync(unused).ConfigureAwait(false);
        }
    }

    internal static ProcessStartInfo CreateAuthStartInfo(QuotaProvider provider, string executable, string directory)
    {
        var start = CreateProcessStartInfo(executable, directory);
        if (provider is not (QuotaProvider.Claude or QuotaProvider.Codex))
            throw new ArgumentOutOfRangeException(nameof(provider));
        start.ArgumentList.Add(provider == QuotaProvider.Claude ? "auth" : "login");
        start.ArgumentList.Add("status");
        if (provider == QuotaProvider.Claude) start.Environment["DISABLE_AUTOUPDATER"] = "1";
        PrepareMacPath(start, provider);
        return start;
    }

    private static async Task<string> ReadAuthOutputAsync(TextReader output, CancellationToken token)
    {
        var reply = new StringBuilder();
        await foreach (string line in ReadLinesAsync(output, token).ConfigureAwait(false))
            reply.AppendLine(line);
        return reply.ToString();
    }
}
