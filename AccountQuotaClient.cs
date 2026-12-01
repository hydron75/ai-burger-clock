using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace AiBurgerClock;

/// <summary>Uses the installed official clients' read-only commands, never their credential files.</summary>
internal sealed partial class AccountQuotaClient(
    string? codexExecutable = null,
    string? claudeExecutable = null,
    string? workingDirectory = null,
    TimeSpan? timeout = null,
    string? grokExecutable = null,
    string? agyExecutable = null) : IAccountQuotaClient
{
    internal const int MaximumOutputCharacters = 2 * 1024 * 1024;
    internal const int MaximumLineCharacters = 512 * 1024;
    internal static readonly TimeSpan GrokTimeout = TimeSpan.FromSeconds(45);
    private readonly TimeSpan? commandTimeout = timeout;

    public async Task<QuotaReading> ReadAsync(QuotaProvider provider, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!QuotaNames.HasCliRoute(provider)) throw new NotSupportedException(QuotaNames.GeminiUnavailableText);
        string executable;
        try { executable = GetExecutable(provider); }
        catch (FileNotFoundException) { throw new QuotaReadException(QuotaFailureKind.NotInstalled, "cli.not-found"); }
        // Absolute paths and ArgumentList avoid shell interpretation and CWD lookup.
        // Keep Windows' .exe requirement; Unix CLI executables normally have no extension.
        if (!CanExecute(executable))
            throw new QuotaReadException(QuotaFailureKind.NotInstalled, "cli.not-executable");

        string directory = WorkingDirectory;
        try { Directory.CreateDirectory(directory); }
        catch (UnauthorizedAccessException) { throw new QuotaReadException(QuotaFailureKind.NotPermitted, "cli.workdir-denied"); }
        catch (IOException) { throw new QuotaReadException(QuotaFailureKind.Unreachable, "cli.start-failed"); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(commandTimeout ?? (provider == QuotaProvider.Xai ? GrokTimeout : TimeSpan.FromSeconds(30)));
        using var process = new Process { StartInfo = CreateStartInfo(provider, executable, directory) };
        Task? stderr = null;
        Task<QuotaReading>? stdout = null;
        bool started = false;
        try
        {
            if (!process.Start()) throw new QuotaReadException(QuotaFailureKind.Unreachable, "cli.start-failed");
            started = true;
            stderr = DrainErrorAsync(process.StandardError, deadline.Token, provider == QuotaProvider.Antigravity);
            if (provider == QuotaProvider.Claude)
            {
                process.StandardInput.Close();
                stdout = ReadClaudeProtocolAsync(process.StandardOutput, deadline.Token);
            }

            else if (provider == QuotaProvider.Xai)
            {
                stdout = ReadGrokProtocolAsync(process.StandardOutput, process.StandardInput, deadline.Token);
            }
            else if (provider == QuotaProvider.Antigravity)
            {
                process.StandardInput.Close();
                stdout = ReadAntigravityProtocolAsync(process.StandardOutput, deadline.Token);
            }
            else
            {
                stdout = ReadCodexProtocolAsync(process.StandardOutput, process.StandardInput, deadline.Token);
            }

            // Drain both pipes at once; a stderr limit/failure must not leave stdout waiting forever.
            Task first = await Task.WhenAny(stdout, stderr).ConfigureAwait(false);
            if (first == stderr) await stderr.ConfigureAwait(false);
            // /usage parses only after stdout closes. If it produced no usable JSON,
            // resolve the concurrently drained authentication diagnostic first.
            if (provider == QuotaProvider.Antigravity && stdout.IsFaulted)
                await stderr.ConfigureAwait(false);
            QuotaReading reading = await stdout.ConfigureAwait(false);
            if (stderr.IsFaulted) await stderr.ConfigureAwait(false);
            if (provider == QuotaProvider.Xai) process.StandardInput.Close();
            if (provider != QuotaProvider.Codex)
            {
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                await stderr.ConfigureAwait(false);
            }
            if (process.HasExited && process.ExitCode != 0) throw new QuotaReadException(QuotaFailureKind.Rejected, "cli.exit-nonzero");
            cancellationToken.ThrowIfCancellationRequested();
            return reading;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new QuotaReadException(QuotaFailureKind.Timeout, "timeout");
        }
        catch (QuotaReadException error) when (error.Failure.Kind != QuotaFailureKind.LoginRequired &&
            provider != QuotaProvider.Antigravity && started && process.HasExited && process.ExitCode != 0)
        {
            throw new QuotaReadException(QuotaFailureKind.Rejected, "cli.exit-nonzero");
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            // Native exceptions can include user paths. Do not send them to UI/logs.
            throw new QuotaReadException(QuotaFailureKind.Unreachable, started ? "cli.read-failed" : "cli.start-failed");
        }
        catch (IOException)
        {
            throw new QuotaReadException(QuotaFailureKind.Unreachable, started ? "cli.read-failed" : "cli.start-failed");
        }
        finally
        {
            deadline.Cancel();
            if (started) await StopCliProcessAsync(process).ConfigureAwait(false);
            await ObserveStoppedAsync(stdout).ConfigureAwait(false);
            await ObserveStoppedAsync(stderr).ConfigureAwait(false);
        }
    }

    // Compatibility for injected clients and the monitor's outer deadline.
    // Official command stages report the more specific classified exception.
    internal static QuotaFailure FailureFromRead(Exception error) => error switch
    {
        QuotaReadException read => read.Failure,
        OperationCanceledException or TimeoutException => new(QuotaFailureKind.Timeout, "timeout"),
        FileNotFoundException => new(QuotaFailureKind.NotInstalled, "cli.not-found"),
        UnauthorizedAccessException => new(QuotaFailureKind.NotPermitted, "cli.workdir-denied"),
        InvalidDataException => new(QuotaFailureKind.FormatChanged, "parser.reading"),
        _ => new(QuotaFailureKind.Unreachable, "cli.read-failed")
    };

    private string GetExecutable(QuotaProvider provider) => provider switch
    {
        QuotaProvider.Codex => codexExecutable ?? FindExecutable(provider),
        QuotaProvider.Claude => claudeExecutable ?? FindExecutable(provider),
        QuotaProvider.Xai => grokExecutable ?? FindExecutable(provider),
        QuotaProvider.Antigravity => agyExecutable ?? FindExecutable(provider),
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    private string WorkingDirectory => workingDirectory ?? Path.Combine(AppPaths.DataDirectory, "quota-cli");

    private static async Task StopCliProcessAsync(Process process)
    {
        try { process.StandardInput.Close(); }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        // app-server stays alive after its reply. Own only this invocation and its children.
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
        using var stopDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await process.WaitForExitAsync(stopDeadline.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) { }
    }

    private static ProcessStartInfo CreateProcessStartInfo(string executable, string directory) => new(executable)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8,
        WorkingDirectory = directory
    };

    internal static ProcessStartInfo CreateStartInfo(QuotaProvider provider, string executable, string directory)
    {
        if (!QuotaNames.HasCliRoute(provider)) throw new NotSupportedException(QuotaNames.GeminiUnavailableText);
        var start = CreateProcessStartInfo(executable, directory);
        if (provider == QuotaProvider.Codex)
        {
            start.ArgumentList.Add("app-server");
            start.ArgumentList.Add("--listen");
            start.ArgumentList.Add("stdio://");
        }
        else if (provider == QuotaProvider.Claude)
        {
            foreach (string argument in new[]
            {
                "--print", "--output-format", "stream-json", "--verbose",
                "--setting-sources", "", "--settings", "{\"disableAllHooks\":true}",
                "--no-session-persistence", "--no-chrome", "--strict-mcp-config",
                "--mcp-config", "{\"mcpServers\":{}}", "--tools", "", "--max-turns", "0",
                "--permission-prompts", "none", "--prompt-suggestions", "false", "--", "/usage"
            }) start.ArgumentList.Add(argument);
            start.Environment["DISABLE_AUTOUPDATER"] = "1";
            // Do not set CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: on CLI 2.1.284
            // the otherwise-identical /usage returned limits:null with it, and three
            // valid quota rows without it (2026-09-30 guarded A/B). Respect any
            // existing user environment instead of changing its persistent settings.
        }

        else if (provider == QuotaProvider.Xai)
        {
            // https://docs.x.ai/build/cli/headless-scripting documents this opt-out.
            foreach (string argument in new[] { "--no-auto-update", "agent", "--no-leader", "stdio" })
                start.ArgumentList.Add(argument);
            start.Environment.Remove("GROK_LOG_FILE");
            start.Environment.Remove("GROK_DEBUG_LOG");
            start.Environment["RUST_LOG"] = "off";
        }
        else if (provider == QuotaProvider.Antigravity)
        {
            foreach (string argument in new[] { "-p", "/usage", "--output-format", "json", "--print-timeout", "20s" })
                start.ArgumentList.Add(argument);
            start.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
        }
        else throw new ArgumentOutOfRangeException(nameof(provider));
        PrepareMacPath(start, provider);
        return start;
    }

    private static void PrepareMacPath(ProcessStartInfo start, QuotaProvider provider)
    {
        if (OperatingSystem.IsMacOS())
        {
            // npm-installed official commands may use /usr/bin/env node. Supply known
            // absolute CLI directories without sourcing shell profiles or reading auth files.
            var directories = MacCliPaths.Candidates(provider,
                (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.CurrentDirectory)
                .Select(path => Path.GetDirectoryName(path)!).Concat(["/usr/bin", "/bin", "/usr/sbin", "/sbin"]);
            start.Environment["PATH"] = string.Join(Path.PathSeparator, directories.Distinct(StringComparer.Ordinal));
        }
    }

    private static bool CanExecute(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable)) return false;
        if (!OperatingSystem.IsMacOS())
            return string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase);
        try
        {
            return (File.GetUnixFileMode(executable) &
                (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal static async Task<QuotaReading> ReadClaudeProtocolAsync(TextReader output, CancellationToken token)
    {
        string? report = null;
        bool nullLimits = false;
        bool localOnlySuccess = false;
        await foreach (string line in ReadLinesAsync(output, token).ConfigureAwait(false))
        {
            using var document = ParseLine(line);
            JsonElement root = document.RootElement;
            string? type = String(root, "type");
            if (type == "assistant" && root.TryGetProperty("usage_report", out var usage) &&
                usage.ValueKind == JsonValueKind.Object)
            {
                report = line;
                nullLimits = usage.TryGetProperty("rate_limits", out var limits) && limits.ValueKind == JsonValueKind.Object &&
                    limits.TryGetProperty("limits", out var rows) && rows.ValueKind == JsonValueKind.Null;
            }
            if (type == "result")
            {
                if (localOnlySuccess) throw new QuotaReadException(QuotaFailureKind.FormatChanged, "claude.duplicate-result");
                localOnlySuccess = String(root, "local_command") == "usage" &&
                    String(root, "subtype") == "success" &&
                    root.TryGetProperty("is_error", out var error) && error.ValueKind == JsonValueKind.False &&
                    IsZero(root, "num_turns") && IsZero(root, "total_cost_usd") &&
                    root.TryGetProperty("usage", out var tokens) && tokens.ValueKind == JsonValueKind.Object &&
                    IsZero(tokens, "input_tokens") && IsZero(tokens, "output_tokens") &&
                    OptionalZero(tokens, "cache_read_input_tokens") && OptionalZero(tokens, "cache_creation_input_tokens") &&
                    (!root.TryGetProperty("modelUsage", out var models) ||
                        models.ValueKind == JsonValueKind.Object && !models.EnumerateObject().Any());
                if (!localOnlySuccess)
                    throw new QuotaReadException(QuotaFailureKind.Rejected, "claude.result-not-local");
            }
        }
        if (!localOnlySuccess) throw new QuotaReadException(QuotaFailureKind.Rejected, "claude.result-not-local");
        if (report is null || nullLimits) throw new QuotaReadException(QuotaFailureKind.Rejected, "claude.no-usage-report");
        return ParseReading(AccountQuotaParsers.ParseClaude, report, "parser.claude");
    }

    internal static async Task<QuotaReading> ReadCodexProtocolAsync(TextReader output, TextWriter input, CancellationToken token)
    {
        await SendLineAsync(input,
            "{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"ai_burger_clock\",\"title\":\"AI Burger Clock\",\"version\":\"" +
            (typeof(AccountQuotaClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0") + "\"}}}", token).ConfigureAwait(false);
        bool initialized = false;
        await foreach (string line in ReadLinesAsync(output, token).ConfigureAwait(false))
        {
            using var document = ParseLine(line);
            JsonElement root = document.RootElement;
            if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number ||
                !id.TryGetInt32(out int number)) continue;
            if (number != (initialized ? 2 : 1)) continue;
            if (root.TryGetProperty("error", out _))
                throw new QuotaReadException(QuotaFailureKind.Rejected, "codex.rpc-error");
            if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
                throw new QuotaReadException(QuotaFailureKind.FormatChanged, "parser.codex.result");
            if (!initialized)
            {
                initialized = true;
                await SendLineAsync(input, "{\"method\":\"initialized\"}", token).ConfigureAwait(false);
                await SendLineAsync(input, "{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}", token).ConfigureAwait(false);
            }
            else return ParseReading(AccountQuotaParsers.ParseCodex, result.GetRawText(), "parser.codex");
        }
        throw new QuotaReadException(QuotaFailureKind.FormatChanged, "parser.codex.missing-response");
    }

    private static QuotaReading ParseReading(Func<string, QuotaReading> parse, string json, string code)
    {
        try { return parse(json); }
        catch (InvalidDataException) { throw new QuotaReadException(QuotaFailureKind.FormatChanged, code); }
    }

    private static async Task SendLineAsync(TextWriter writer, string line, CancellationToken token)
    {
        await writer.WriteLineAsync(line.AsMemory(), token).ConfigureAwait(false);
        await writer.FlushAsync(token).ConfigureAwait(false);
    }

    private static JsonDocument ParseLine(string line)
    {
        try
        {
            JsonDocument document = JsonDocument.Parse(line);
            if (document.RootElement.ValueKind == JsonValueKind.Object) return document;
            document.Dispose();
        }
        catch (JsonException) { }
        throw new QuotaReadException(QuotaFailureKind.FormatChanged, "cli.bad-line");
    }

    private static string? String(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static bool IsZero(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number &&
        item.TryGetDouble(out double number) && number == 0;

    private static bool OptionalZero(JsonElement value, string name) => !value.TryGetProperty(name, out _) || IsZero(value, name);

    // Chunk reads cap memory even when a damaged or incompatible CLI emits a huge unterminated line.
    private static async IAsyncEnumerable<string> ReadLinesAsync(TextReader reader,
        [EnumeratorCancellation] CancellationToken token)
    {
        var buffer = new char[4096];
        var pending = new StringBuilder();
        int total = 0;
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (read == 0) break;
            total += read;
            if (total > MaximumOutputCharacters) throw new QuotaReadException(QuotaFailureKind.FormatChanged, "cli.too-large");
            for (int i = 0; i < read; i++)
            {
                if (buffer[i] == '\n')
                {
                    string line = pending.ToString().Trim();
                    pending.Clear();
                    if (line.Length > 0) yield return line;
                }
                else
                {
                    if (pending.Length >= MaximumLineCharacters)
                        throw new QuotaReadException(QuotaFailureKind.FormatChanged, "cli.too-large");
                    pending.Append(buffer[i]);
                }
            }
        }
        string remaining = pending.ToString().Trim();
        if (remaining.Length > 0) yield return remaining;
    }

    internal static async Task DrainErrorAsync(TextReader reader, CancellationToken token, bool checkAntigravityAuth = false)
    {
        var buffer = new char[4096];
        int total = 0;
        string authTail = "";
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            total += read;
            if (total > MaximumOutputCharacters) throw new QuotaReadException(QuotaFailureKind.FormatChanged, "cli.too-large");
            if (checkAntigravityAuth) authTail = CheckAntigravityAuthentication(authTail, buffer, read);
        }
        // Intentionally do not retain or log stderr: it can contain private paths or account details.
    }

    private static async Task ObserveStoppedAsync(Task? task)
    {
        if (task is null) return;
        try { await task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (Exception) { } // Cleanup only; the primary failure is reported by ReadAsync.
    }

    internal static string FindExecutable(QuotaProvider provider)
    {
        if (!QuotaNames.HasCliRoute(provider)) throw new NotSupportedException(QuotaNames.GeminiUnavailableText);
        if (OperatingSystem.IsMacOS())
        {
            var paths = MacCliPaths.Candidates(provider,
                (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.CurrentDirectory);
            foreach (string path in paths)
                if (CanExecute(path)) return path;
            throw new FileNotFoundException(CliName(provider) +
                " 공식 CLI가 필요합니다. 설치 및 본인 계정 로그인을 먼저 완료하세요.");
        }
        string name = CliName(provider).ToLowerInvariant() + ".exe";
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new List<string>();
        string current = Path.GetFullPath(Environment.CurrentDirectory).TrimEnd(Path.DirectorySeparatorChar);
        foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string path = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(path)) continue;
            try
            {
                if (string.Equals(Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar), current, StringComparison.OrdinalIgnoreCase)) continue;
                candidates.Add(Path.Combine(path, name));
                if (provider == QuotaProvider.Claude)
                    candidates.Add(Path.Combine(path, "node_modules", "@anthropic-ai", "claude-code", "bin", name));
                else if (provider == QuotaProvider.Codex)
                {
                    candidates.Add(Path.Combine(path, "node_modules", "@openai", "codex", "vendor", "x86_64-pc-windows-msvc", "codex", name));
                    candidates.Add(Path.Combine(path, "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "codex", name));
                }
            }
            catch (ArgumentException) { }
        }
        if (provider == QuotaProvider.Claude)
        {
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", name));
        }
        if (provider == QuotaProvider.Codex)
        {
            string root = Path.Combine(local, "OpenAI", "Codex", "bin");
            try
            {
                if (Directory.Exists(root))
                    foreach (string folder in Directory.EnumerateDirectories(root).OrderByDescending(Directory.GetLastWriteTimeUtc))
                        candidates.Add(Path.Combine(folder, name));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (provider == QuotaProvider.Xai)
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".grok", "bin", name));
        if (provider == QuotaProvider.Antigravity)
            candidates.Add(Path.Combine(local, "agy", "bin", name));
        foreach (string candidate in candidates)
        {
            if (Path.IsPathFullyQualified(candidate) &&
                !string.Equals(Path.GetDirectoryName(Path.GetFullPath(candidate))?.TrimEnd(Path.DirectorySeparatorChar),
                    current, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                return Path.GetFullPath(candidate);
        }
        throw new FileNotFoundException(CliName(provider) +
            " 공식 CLI가 필요합니다. 설치 및 본인 계정 로그인을 먼저 완료하세요.");
    }

    private static string CliName(QuotaProvider provider) => provider switch
    {
        QuotaProvider.Codex => "Codex",
        QuotaProvider.Claude => "Claude",
        QuotaProvider.Xai => "grok",
        QuotaProvider.Antigravity => "agy",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };
}
