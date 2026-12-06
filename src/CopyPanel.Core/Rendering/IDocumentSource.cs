using CopyPanel.Core.Models;

namespace CopyPanel.Core.Rendering;

/// <summary>Sumber halaman (PDF atau gambar). Implementasi wajib aman dipanggil dari beberapa thread.</summary>
public interface IDocumentSource : IDisposable
{
    int PageCount { get; }
    /// <summary>Ukuran asli halaman dalam mm.</summary>
    SizeMm GetPageSize(int pageIndex);
    /// <summary>Render halaman pada resolusi tertentu.</summary>
    RasterImage Render(int pageIndex, double dpi, bool grayscale);
}

/// <summary>Pembuat sumber halaman untuk jenis file tertentu.</summary>
public interface IDocumentSourceFactory
{
    bool CanOpen(string extension);
    IDocumentSource Open(string path);
}
