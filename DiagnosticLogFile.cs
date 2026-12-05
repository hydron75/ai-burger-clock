using System.Security;

namespace AiBurgerClock;

// Shared bounded, symlink/read-only-safe atomic file store for diagnostic logs.
// All diagnostic logs route reads and replacements through this helper so safety
// checks cannot drift between Windows and macOS or across log types.
internal sealed class DiagnosticLogFile
{
    private readonly string directory;
    private readonly int maximumBytes;

    internal DiagnosticLogFile(string directory, string fileName, int maximumBytes)
    {
        this.directory = Path.TrimEndingDirectorySeparator(directory);
        this.maximumBytes = maximumBytes;
        LogPath = Path.Combine(this.directory, fileName);
    }

    internal string LogPath { get; }

    internal byte[]? ReadExistingBytes()
    {
        CheckDirectory();
        if (!CheckTarget()) return null;

        using FileStream stream = new(LogPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > maximumBytes)
            throw new InvalidDataException("Diagnostic history exceeds its size limit.");

        // Bound the read itself too, even if another process can modify the file
        // despite sharing rules on a particular filesystem.
        byte[] buffer = new byte[maximumBytes + 1];
        int count = 0;
        while (count < buffer.Length)
        {
            int read = stream.Read(buffer, count, buffer.Length - count);
            if (read == 0) break;
            count += read;
        }
        if (count > maximumBytes)
            throw new InvalidDataException("Diagnostic history exceeds its size limit.");
        return count == buffer.Length ? buffer : buffer[..count];
    }

    internal void WriteAtomic(byte[] bytes)
    {
        if (bytes.Length > maximumBytes)
            throw new InvalidDataException("Diagnostic history exceeds its size limit.");

        string? temporaryPath = null;
        try
        {
            CheckDirectory();
            Directory.CreateDirectory(directory);
            CheckDirectory();
            CheckTarget();
            temporaryPath = LogPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (FileStream temporary = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporary.Write(bytes);
                temporary.Flush(flushToDisk: true);
            }
            // Only a complete sibling file is renamed over the previous log.
            // Recheck reparse/read-only targets before the atomic replacement.
            CheckTarget();
            File.Move(temporaryPath, LogPath, overwrite: true);
            temporaryPath = null;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                // Only this call's uniquely named temporary file is owned.
                try { File.Delete(temporaryPath); }
                catch (Exception exception) when (IsFileFailure(exception)) { }
            }
        }
    }

    private void CheckDirectory()
    {
        if (new DirectoryInfo(directory).LinkTarget is not null)
            throw new InvalidDataException("Unrecognized diagnostic directory.");
        FileAttributes attributes;
        try { attributes = File.GetAttributes(directory); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Unrecognized diagnostic directory.");
    }

    private bool CheckTarget()
    {
        if (new FileInfo(LogPath).LinkTarget is not null)
            throw new InvalidDataException("Unrecognized diagnostic target.");
        FileAttributes attributes;
        try { attributes = File.GetAttributes(LogPath); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0)
            throw new InvalidDataException("Unrecognized diagnostic target.");
        return true;
    }

    internal static bool IsFileFailure(Exception exception) => exception is IOException
        or InvalidDataException or UnauthorizedAccessException or SecurityException
        or NotSupportedException or ArgumentException;
}
