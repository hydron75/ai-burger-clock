namespace AiBurgerClock;

internal static class WindowsQuotaHistoryChecks
{
    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("Quota CSV: " + label);
            count++;
        }

        var directory = Directory.CreateTempSubdirectory("AiBurgerClock-csv-");
        try
        {
            string path = Path.Combine(directory.FullName, "synthetic.csv");
            byte[] original = [0x01, 0x02, 0x03];
            await File.WriteAllBytesAsync(path, original);
            bool OnlyOriginal() => File.ReadAllBytes(path).SequenceEqual(original) &&
                directory.EnumerateFiles().Count() == 1;
            string csv = QuotaHistory.CreateCsv([]);
            Task Write(TextWriter writer) => writer.WriteAsync(csv);
            try
            {
                await TrayApplicationContext.WriteQuotaHistoryAsync(path, async writer =>
                {
                    await writer.WriteAsync("partial");
                    await writer.FlushAsync();
                    throw new IOException("Synthetic write failure");
                });
                throw new InvalidOperationException("Expected CSV write failure");
            }
            catch (IOException) { }
            Check(OnlyOriginal(), "partial write preserves original bytes and removes temporary file");

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool written = false;
                try
                {
                    await TrayApplicationContext.WriteQuotaHistoryAsync(path, async writer =>
                    {
                        await Write(writer);
                        written = true;
                    });
                    throw new InvalidOperationException("Expected CSV replacement failure");
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                Check(written && OnlyOriginal(), "locked destination preserves original bytes after writing");
            }

            await TrayApplicationContext.WriteQuotaHistoryAsync(path, Write);
            byte[] expected = [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(csv)];
            Check(File.ReadAllBytes(path).SequenceEqual(expected) && directory.EnumerateFiles().Count() == 1,
                "successful replacement keeps exactly one UTF-8 BOM and no temporary file");
            return count;
        }
        finally { directory.Delete(recursive: true); }
    }
}
