using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.Core.Input;

/// <summary>Menyalin file masuk ke folder cache lalu membukanya (PDF / gambar). File asli tidak diubah.</summary>
public sealed class DocumentImporter
{
    readonly IReadOnlyList<IDocumentSourceFactory> _factories;
    readonly string _cacheDir;

    public DocumentImporter(IEnumerable<IDocumentSourceFactory> factories, string cacheDir)
    {
        _factories = factories.ToList();
        _cacheDir = cacheDir;
    }

    public bool CanImport(string path) => _factories.Any(f => f.CanOpen(Path.GetExtension(path)));

    public SourceDocument Import(string path, bool fromHotFolder)
    {
        var ext = Path.GetExtension(path);
        var factory = _factories.FirstOrDefault(f => f.CanOpen(ext))
            ?? throw new NotSupportedException($"Jenis file {ext} belum didukung. Gunakan PDF, JPG, PNG, atau TIFF.");
        Directory.CreateDirectory(_cacheDir);
        var cached = Path.Combine(_cacheDir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}");
        File.Copy(path, cached, overwrite: false);
        try
        {
            var source = factory.Open(cached);
            if (source.PageCount <= 0) { source.Dispose(); throw new InvalidDataException("File tidak berisi halaman."); }
            return new SourceDocument { OriginalPath = path, CachedPath = cached, Source = source, FromHotFolder = fromHotFolder };
        }
        catch
        {
            TryDelete(cached);
            throw;
        }
    }

    /// <summary>Hapus salinan cache yang lebih tua dari <paramref name="age"/>.</summary>
    public void CleanCache(TimeSpan age)
    {
        try
        {
            if (!Directory.Exists(_cacheDir)) return;
            foreach (var f in Directory.EnumerateFiles(_cacheDir))
                if (DateTime.Now - File.GetLastWriteTime(f) > age) TryDelete(f);
        }
        catch { }
    }

    static void TryDelete(string f) { try { File.Delete(f); } catch { } }
}
