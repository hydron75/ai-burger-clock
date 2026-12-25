namespace AiBurgerClock;

// An empty file beside the database that says a cached value must not be restored.
// SQLite can refuse a deletion while it is locked, so the marker is written first. It holds no account data.
internal static class DeletePendingMarker
{
    // Other access errors are thrown: they must not be mistaken for a missing marker.
    // A directory at this path is not a marker that this app wrote, so its state is unknown as well.
    internal static bool Exists(string path)
    {
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.Directory))
                throw new IOException("A directory is in the place of the delete-pending marker.");
            return true;
        }
        // The database is in the same directory, so there is no cached value to protect either.
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    // True when the marker is in place, including one that was already there.
    internal static bool TryCreate(string path)
    {
        try
        {
            using var marker = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { return Exists(path); }
            catch (Exception access) when (access is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    internal static void Clear(string path) => File.Delete(path);
}
