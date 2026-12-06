using System.Collections.Concurrent;

namespace CopyPanel.Core.Input;

/// <summary>
/// Memantau folder tujuan "Scan to Folder". Memakai FileSystemWatcher + pemeriksaan berkala (cadangan bila event
/// terlewat, misalnya lewat jaringan). File baru dilaporkan setelah selesai ditulis.
/// </summary>
public sealed class HotFolderWatcher : IDisposable
{
    public static readonly string[] SupportedExtensions = { ".pdf", ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".bmp" };

    readonly ConcurrentDictionary<string, DateTime> _seen = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);
    readonly TimeSpan _pollInterval;
    FileSystemWatcher? _fsw;
    Timer? _timer;
    CancellationTokenSource _cts = new();
    int _scanning;

    public string Folder { get; private set; } = "";
    public bool IsRunning => _timer != null;

    /// <summary>File siap diproses (path lengkap). Dipanggil dari thread latar.</summary>
    public event Action<string>? FileReady;
    /// <summary>Pesan masalah (folder hilang, akses ditolak). Dipanggil dari thread latar.</summary>
    public event Action<string>? Problem;

    public HotFolderWatcher(TimeSpan? pollInterval = null) => _pollInterval = pollInterval ?? TimeSpan.FromSeconds(2);

    public static bool IsSupported(string path)
    {
        var name = Path.GetFileName(path);
        if (name.StartsWith('~') || name.StartsWith('.')) return false;
        return SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Mulai memantau. File yang sudah ada sebelum mulai tidak dianggap baru.</summary>
    public void Start(string folder, bool includeExisting = false)
    {
        Stop();
        Folder = folder;
        _cts = new CancellationTokenSource();
        try
        {
            Directory.CreateDirectory(folder);
            if (!includeExisting)
                foreach (var f in Directory.EnumerateFiles(folder)) _seen[f] = File.GetLastWriteTimeUtc(f);
            _fsw = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
            _fsw.Created += (_, e) => Consider(e.FullPath);
            _fsw.Changed += (_, e) => Consider(e.FullPath);
            _fsw.Renamed += (_, e) => Consider(e.FullPath);
            _fsw.Error += (_, e) => Problem?.Invoke("Pemantau folder terganggu: " + e.GetException().Message);
            _fsw.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Problem?.Invoke($"Folder \"{folder}\" tidak bisa dipantau: {ex.Message}. Dicoba lagi otomatis.");
        }
        _timer = new Timer(_ => Poll(), null, _pollInterval, _pollInterval);
    }

    public void Stop()
    {
        _timer?.Dispose(); _timer = null;
        if (_fsw != null) { _fsw.EnableRaisingEvents = false; _fsw.Dispose(); _fsw = null; }
        _cts.Cancel();
        _pending.Clear();
    }

    void Poll()
    {
        if (Interlocked.Exchange(ref _scanning, 1) == 1) return;
        try
        {
            if (!Directory.Exists(Folder)) { Problem?.Invoke($"Folder \"{Folder}\" tidak ditemukan."); return; }
            foreach (var f in Directory.EnumerateFiles(Folder)) Consider(f);
        }
        catch (Exception ex) { Problem?.Invoke("Gagal membaca folder: " + ex.Message); }
        finally { Interlocked.Exchange(ref _scanning, 0); }
    }

    void Consider(string path)
    {
        try
        {
            if (!IsSupported(path) || !File.Exists(path)) return;
            var stamp = File.GetLastWriteTimeUtc(path);
            if (_seen.TryGetValue(path, out var old) && old == stamp) return;
            if (!_pending.TryAdd(path, 0)) return;
            var ct = _cts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    if (await StableFile.WaitUntilReadyAsync(path, TimeSpan.FromMinutes(2), ct).ConfigureAwait(false))
                    {
                        _seen[path] = File.GetLastWriteTimeUtc(path);
                        FileReady?.Invoke(path);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Problem?.Invoke($"{Path.GetFileName(path)}: {ex.Message}"); }
                finally { _pending.TryRemove(path, out _); }
            }, ct);
        }
        catch (Exception ex) { Problem?.Invoke(ex.Message); }
    }

    public void Dispose() => Stop();
}
