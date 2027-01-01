using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace AiBurgerClock;

internal enum WindowsToastBlockReason
{
    DisabledForApplication,
    DisabledForUser,
    DisabledByGroupPolicy,
    DisabledByManifest
}

// A Windows preference/policy rejection is not an API failure. Do not bypass it
// by falling back to the legacy balloon transport.
internal sealed class WindowsToastBlockedException(WindowsToastBlockReason reason)
    : InvalidOperationException("Windows notifications are disabled.")
{
    internal WindowsToastBlockReason Reason { get; } = Enum.IsDefined(reason)
        ? reason : throw new ArgumentOutOfRangeException(nameof(reason));
}

internal enum WindowsQuotaNotificationKind
{
    Recovery, EarlyReset, Combined, ScheduleFull, ScheduleBurger,
    ProviderIssue, ProviderRecovered, HolidayOn, HolidayOff, ClaudeAuthExpiry
}
internal enum WindowsQuotaNotificationTransport { Toast, Balloon }
internal enum WindowsQuotaNotificationResult { Submitted, Failed, Blocked }
internal enum WindowsQuotaNotificationReason
{
    None,
    SynchronousFailure,
    AsynchronousFailure,
    DisabledForApplication,
    DisabledForUser,
    DisabledByGroupPolicy,
    DisabledByManifest
}

// Closed, Windows-only audit metadata: no banner text, account identifiers,
// quota values, reset times, arbitrary errors or exception messages belong here.
internal sealed record WindowsQuotaNotificationDeliveryEntry(
    DateTimeOffset RecordedAtUtc,
    WindowsQuotaNotificationKind Kind,
    WindowsNotificationProvider Provider,
    WindowsQuotaNotificationTransport Transport,
    WindowsQuotaNotificationResult Result,
    WindowsQuotaNotificationReason Reason,
    int? HResult);

internal sealed class WindowsQuotaNotificationDelivery
{
    private readonly Action<WindowsNotificationRequest> toastSender;
    private readonly Action<WindowsNotificationRequest> balloonSender;
    private readonly Action<WindowsQuotaNotificationDeliveryEntry> record;

    internal WindowsQuotaNotificationDelivery(Action<WindowsNotificationRequest> toastSender,
        Action<WindowsNotificationRequest> balloonSender, Action<WindowsQuotaNotificationDeliveryEntry> record)
    {
        this.toastSender = toastSender ?? throw new ArgumentNullException(nameof(toastSender));
        this.balloonSender = balloonSender ?? throw new ArgumentNullException(nameof(balloonSender));
        this.record = record ?? throw new ArgumentNullException(nameof(record));
    }

    // Submitted means the synchronous API completed, not that Windows showed a
    // banner or retained it in Action Center. A candidate is never resubmitted
    // merely because no visible banner or persistence confirmation arrives.
    internal void Send(WindowsNotificationRequest alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        try
        {
            toastSender(alert);
            Record(alert, WindowsQuotaNotificationTransport.Toast, WindowsQuotaNotificationResult.Submitted,
                WindowsQuotaNotificationReason.None, null);
            return;
        }
        catch (WindowsToastBlockedException blocked)
        {
            Record(alert, WindowsQuotaNotificationTransport.Toast, WindowsQuotaNotificationResult.Blocked,
                blocked.Reason switch
                {
                    WindowsToastBlockReason.DisabledForApplication => WindowsQuotaNotificationReason.DisabledForApplication,
                    WindowsToastBlockReason.DisabledForUser => WindowsQuotaNotificationReason.DisabledForUser,
                    WindowsToastBlockReason.DisabledByGroupPolicy => WindowsQuotaNotificationReason.DisabledByGroupPolicy,
                    _ => WindowsQuotaNotificationReason.DisabledByManifest
                }, null);
            return;
        }
        catch (Exception error) when (IsDeliveryFailure(error))
        {
            Record(alert, WindowsQuotaNotificationTransport.Toast, WindowsQuotaNotificationResult.Failed,
                WindowsQuotaNotificationReason.SynchronousFailure, error.HResult);
        }

        // Only a synchronous registration/submission failure gets one fallback.
        // A fallback failure remains visible to the host's existing error path.
        try
        {
            balloonSender(alert);
            Record(alert, WindowsQuotaNotificationTransport.Balloon, WindowsQuotaNotificationResult.Submitted,
                WindowsQuotaNotificationReason.None, null);
        }
        catch (Exception error) when (IsDeliveryFailure(error))
        {
            Record(alert, WindowsQuotaNotificationTransport.Balloon, WindowsQuotaNotificationResult.Failed,
                WindowsQuotaNotificationReason.SynchronousFailure, error.HResult);
            throw;
        }
    }

    // An eventual Windows failure is diagnostic only: retrying/falling back at
    // this point could duplicate an already submitted notification.
    internal void RecordToastFailure(WindowsNotificationRequest alert, int hresult) =>
        Record(alert, WindowsQuotaNotificationTransport.Toast, WindowsQuotaNotificationResult.Failed,
            WindowsQuotaNotificationReason.AsynchronousFailure, hresult);

    private void Record(WindowsNotificationRequest alert, WindowsQuotaNotificationTransport transport,
        WindowsQuotaNotificationResult result, WindowsQuotaNotificationReason reason, int? hresult)
    {
        try
        {
            if (!Enum.IsDefined(alert.Provider) || !Enum.IsDefined(alert.Kind)) return;
            record(new(DateTimeOffset.UtcNow, alert.Kind, alert.Provider, transport, result, reason, hresult));
        }
        catch (Exception error) when (IsDeliveryFailure(error))
        {
            // Optional recording must not cause a duplicate send or stop delivery.
        }
    }

    private static bool IsDeliveryFailure(Exception error) => error is not
        (OutOfMemoryException or StackOverflowException or AccessViolationException);
}

// Keep toast submission and balloon fallback on the UI thread. Only allowlisted diagnostics
// pass to the single file writer, bounded by the same history limit as the file.
internal sealed class WindowsNotificationLogQueue
{
    private readonly Channel<WindowsQuotaNotificationDeliveryEntry> entries = Channel.CreateBounded<WindowsQuotaNotificationDeliveryEntry>(
        new BoundedChannelOptions(WindowsQuotaNotificationDeliveryLog.MaximumEntries)
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest
        });
    private readonly Task drain;

    internal WindowsNotificationLogQueue(Action<WindowsQuotaNotificationDeliveryEntry> write) => drain = DrainAsync(write);

    internal void Enqueue(WindowsQuotaNotificationDeliveryEntry entry) => entries.Writer.TryWrite(entry);

    internal Task StopAsync()
    {
        entries.Writer.TryComplete();
        return drain;
    }

    private async Task DrainAsync(Action<WindowsQuotaNotificationDeliveryEntry> write)
    {
        await foreach (var entry in entries.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try { write(entry); }
            catch (Exception e) when (e is not (OutOfMemoryException or StackOverflowException or AccessViolationException))
            {
                // A diagnostic failure must not suppress subsequent records or block exit.
            }
        }
    }
}

internal sealed class WindowsQuotaNotificationDeliveryLog
{
    internal const int MaximumEntries = 256;
    internal const int MaximumBytes = 128 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly object gate = new();
    private readonly DiagnosticLogFile file;

    internal WindowsQuotaNotificationDeliveryLog(string? directory = null)
    {
        string targetDirectory = directory ?? Path.Combine(AppPaths.DataDirectory, "logs");
        file = new DiagnosticLogFile(targetDirectory, "notification-delivery-v3.jsonl", MaximumBytes);
    }

    internal string LogPath => file.LogPath;
    internal void Write(WindowsQuotaNotificationDeliveryEntry entry) => TryWrite(entry);

    internal bool TryWrite(WindowsQuotaNotificationDeliveryEntry entry)
    {
        lock (gate)
        {
            try
            {
                if (!Valid(entry)) return false;
                List<WindowsQuotaNotificationDeliveryEntry> entries = ReadExisting();
                entries.Add(entry);
                if (entries.Count > MaximumEntries) entries.RemoveRange(0, entries.Count - MaximumEntries);
                byte[] bytes = Serialize(entries);
                while (bytes.Length > MaximumBytes && entries.Count > 1)
                {
                    entries.RemoveAt(0);
                    bytes = Serialize(entries);
                }
                if (bytes.Length > MaximumBytes) return false;

                file.WriteAtomic(bytes);
                return true;
            }
            catch (Exception error) when (IsLogFailure(error)) { return false; }
        }
    }

    private List<WindowsQuotaNotificationDeliveryEntry> ReadExisting()
    {
        byte[]? buffer = file.ReadExistingBytes();
        if (buffer is null) return [];
        string text = StrictUtf8.GetString(buffer);
        string[] lines = text.Split('\n');
        int length = lines.Length;
        if (length > 0 && lines[^1].Length == 0) length--;
        if (length is < 1 or > MaximumEntries) throw new InvalidDataException("Invalid notification delivery row count.");
        List<WindowsQuotaNotificationDeliveryEntry> entries = new(length);
        for (int index = 0; index < length; index++)
        {
            using JsonDocument document = JsonDocument.Parse(lines[index]);
            JsonElement row = document.RootElement;
            // Seven properties and seven required distinct names also reject duplicates.
            if (row.ValueKind != JsonValueKind.Object || row.GetPropertyCount() != 7)
                throw new InvalidDataException("Invalid notification delivery fields.");
            var hresult = row.GetProperty("HResult");
            var entry = new WindowsQuotaNotificationDeliveryEntry(
                row.GetProperty("RecordedAtUtc").GetDateTimeOffset(),
                ReadEnum<WindowsQuotaNotificationKind>(row.GetProperty("Kind")),
                ReadProvider(row),
                ReadEnum<WindowsQuotaNotificationTransport>(row.GetProperty("Transport")),
                ReadEnum<WindowsQuotaNotificationResult>(row.GetProperty("Result")),
                ReadEnum<WindowsQuotaNotificationReason>(row.GetProperty("Reason")),
                hresult.ValueKind == JsonValueKind.Null ? null : hresult.GetInt32());
            if (!Valid(entry)) throw new InvalidDataException("Invalid notification delivery metadata.");
            entries.Add(entry);
        }
        return entries;
    }

    private static T ReadEnum<T>(JsonElement field) where T : struct, Enum
    {
        string? text = field.GetString();
        return Enum.TryParse(text, ignoreCase: false, out T value) && Enum.IsDefined(value) && value.ToString() == text
            ? value : throw new InvalidDataException("Invalid notification delivery enum.");
    }

    private static WindowsNotificationProvider ReadProvider(JsonElement row) => row.GetProperty("Provider").GetString() switch
    {
        "None" => WindowsNotificationProvider.None,
        "OpenAI" => WindowsNotificationProvider.OpenAI,
        "Claude" => WindowsNotificationProvider.Claude,
        "Gemini" => WindowsNotificationProvider.Gemini,
        "xAI" => WindowsNotificationProvider.Xai,
        "Antigravity" => WindowsNotificationProvider.Antigravity,
        _ => throw new InvalidDataException("Invalid notification Provider.")
    };

    private static byte[] Serialize(IEnumerable<WindowsQuotaNotificationDeliveryEntry> entries)
    {
        using MemoryStream stream = new();
        using var writer = new Utf8JsonWriter(stream);
        foreach (WindowsQuotaNotificationDeliveryEntry entry in entries)
        {
            writer.WriteStartObject();
            writer.WriteString("RecordedAtUtc", entry.RecordedAtUtc);
            writer.WriteString("Kind", entry.Kind.ToString());
            writer.WriteString("Provider", entry.Provider switch
            {
                WindowsNotificationProvider.Xai => "xAI",
                WindowsNotificationProvider.Antigravity => "Antigravity",
                _ => entry.Provider.ToString()
            });
            writer.WriteString("Transport", entry.Transport.ToString());
            writer.WriteString("Result", entry.Result.ToString());
            writer.WriteString("Reason", entry.Reason.ToString());
            if (entry.HResult is { } hresult) writer.WriteNumber("HResult", hresult);
            else writer.WriteNull("HResult");
            writer.WriteEndObject();
            writer.Flush();
            stream.WriteByte((byte)'\n');
            writer.Reset();
        }
        return stream.ToArray();
    }

    private static bool Valid(WindowsQuotaNotificationDeliveryEntry? entry) => entry is not null &&
        entry.RecordedAtUtc != default && entry.RecordedAtUtc.Offset == TimeSpan.Zero &&
        Enum.IsDefined(entry.Kind) && Enum.IsDefined(entry.Provider) && Enum.IsDefined(entry.Transport) &&
        (entry.Kind switch
        {
            WindowsQuotaNotificationKind.ScheduleFull or WindowsQuotaNotificationKind.ScheduleBurger or
                WindowsQuotaNotificationKind.HolidayOn or WindowsQuotaNotificationKind.HolidayOff => entry.Provider == WindowsNotificationProvider.None,
            WindowsQuotaNotificationKind.Recovery or WindowsQuotaNotificationKind.EarlyReset or WindowsQuotaNotificationKind.Combined =>
                entry.Provider is WindowsNotificationProvider.OpenAI or WindowsNotificationProvider.Claude or
                    WindowsNotificationProvider.Gemini or WindowsNotificationProvider.Xai or WindowsNotificationProvider.Antigravity,
            WindowsQuotaNotificationKind.ClaudeAuthExpiry => entry.Provider == WindowsNotificationProvider.Claude,
            _ => entry.Provider is not (WindowsNotificationProvider.None or WindowsNotificationProvider.Antigravity)
        }) &&
        Enum.IsDefined(entry.Result) && Enum.IsDefined(entry.Reason) && (entry.Result switch
        {
            WindowsQuotaNotificationResult.Submitted => entry.Reason == WindowsQuotaNotificationReason.None && entry.HResult is null,
            WindowsQuotaNotificationResult.Failed => entry.Reason == WindowsQuotaNotificationReason.SynchronousFailure ||
                entry.Reason == WindowsQuotaNotificationReason.AsynchronousFailure && entry.Transport == WindowsQuotaNotificationTransport.Toast,
            WindowsQuotaNotificationResult.Blocked => entry.Transport == WindowsQuotaNotificationTransport.Toast && entry.HResult is null &&
                entry.Reason is WindowsQuotaNotificationReason.DisabledForApplication or WindowsQuotaNotificationReason.DisabledForUser or
                    WindowsQuotaNotificationReason.DisabledByGroupPolicy or WindowsQuotaNotificationReason.DisabledByManifest,
            _ => false
        });

    private static bool IsLogFailure(Exception error) => DiagnosticLogFile.IsFileFailure(error) ||
        error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException;
}
