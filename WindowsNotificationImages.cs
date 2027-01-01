using System.Drawing.Imaging;

namespace AiBurgerClock;

// Only the two fixed information/warning assets are persisted, so a toast can retain
// its image after the process exits. Quota notifications do not request an image.
internal sealed class WindowsNotificationImages(string? directory = null)
{
    private readonly string directory = directory ?? Path.Combine(AppPaths.DataDirectory, "notification-images");

    // Only two fixed icons, accessed by the tray sender on the UI thread.
    private readonly Dictionary<ToolTipIcon, (long Size, DateTime Modified)> validated = new();

    internal string? Get(ToolTipIcon icon)
    {
        if (icon is not (ToolTipIcon.Info or ToolTipIcon.Warning)) return null;
        try
        {
            if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return null;
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, icon == ToolTipIcon.Info ? "info-v1.png" : "warning-v1.png");
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                SaveNew(path, icon);
                file.Refresh();
            }
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 45 or > 64 * 1024) return null;
            var stamp = (file.Length, file.LastWriteTimeUtc);
            if (!validated.TryGetValue(icon, out var previous) || previous != stamp)
            {
                if (!ValidPng(path)) return null;
                validated[icon] = stamp;
            }
            return new Uri(path).AbsoluteUri;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            System.Runtime.InteropServices.ExternalException or System.Security.SecurityException)
        {
            // Optional image failure must not suppress the original message or cause a balloon fallback.
            return null;
        }
    }

    private static bool ValidPng(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        // PNG signature, 13-byte IHDR and 96 x 96 dimensions, before asking GDI+ to decode.
        ReadOnlySpan<byte> expected = [0x89, .. "PNG"u8, 13, 10, 26, 10, 0, 0, 0, 13, .. "IHDR"u8,
            0, 0, 0, 96, 0, 0, 0, 96];
        if (!header.SequenceEqual(expected)) return false;
        stream.Seek(-12, SeekOrigin.End);
        Span<byte> end = stackalloc byte[12];
        stream.ReadExactly(end);
        ReadOnlySpan<byte> trailer = [0, 0, 0, 0, .. "IEND"u8, 0xae, 0x42, 0x60, 0x82];
        if (!end.SequenceEqual(trailer)) return false;
        stream.Position = 0;
        try
        {
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            return image.Size == new Size(96, 96);
        }
        catch (OutOfMemoryException) { return false; } // GDI+ can report a malformed image this way.
    }

    private static void SaveNew(string path, ToolTipIcon icon)
    {
        using var bitmap = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.DrawIcon(icon == ToolTipIcon.Info ? SystemIcons.Information : SystemIcons.Warning, new Rectangle(0, 0, 96, 96));
        }
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                bitmap.Save(stream, ImageFormat.Png);
            File.Move(temporary, path);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
