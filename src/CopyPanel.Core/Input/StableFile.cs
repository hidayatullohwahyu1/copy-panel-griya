namespace CopyPanel.Core.Input;

/// <summary>Menunggu sampai file hasil scan selesai ditulis (ukuran stabil dan bisa dibuka eksklusif).</summary>
public static class StableFile
{
    public static async Task<bool> WaitUntilReadyAsync(string path, TimeSpan timeout, CancellationToken ct = default, int pollMs = 400)
    {
        var deadline = DateTime.UtcNow + timeout;
        long lastLength = -1;
        int stableCount = 0;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) return false;
                long len = fi.Length;
                if (len > 0 && len == lastLength)
                {
                    if (++stableCount >= 2 && CanOpenExclusive(path)) return true;
                }
                else stableCount = 0;
                lastLength = len;
            }
            catch (IOException) { stableCount = 0; }
            catch (UnauthorizedAccessException) { stableCount = 0; }
            await Task.Delay(pollMs, ct).ConfigureAwait(false);
        }
        return false;
    }

    public static bool CanOpenExclusive(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
