using CopyPanel.Core.Models;
using PDFtoImage;
using SkiaSharp;

namespace CopyPanel.Core.Rendering;

/// <summary>
/// Halaman PDF lewat PDFium (PDFtoImage). File dibaca sekali ke memori agar file asli tidak terkunci.
/// PDFium tidak aman dipakai bersamaan dari banyak thread, jadi semua panggilan dikunci global.
/// </summary>
public sealed class PdfDocumentSource : IDocumentSource
{
    static readonly object PdfiumLock = new();
    /// <summary>Batas piksel satu halaman agar tidak kehabisan memori (±40 MP ≈ A3 pada 400 dpi).</summary>
    public const long MaxPixels = 40_000_000;

    readonly byte[] _bytes;
    readonly SizeMm[] _sizes;

    public PdfDocumentSource(string path)
    {
        _bytes = File.ReadAllBytes(path);
        lock (PdfiumLock)
        {
            int n = Conversion.GetPageCount(_bytes);
            if (n <= 0) throw new InvalidDataException("PDF tidak berisi halaman.");
            _sizes = new SizeMm[n];
            for (int i = 0; i < n; i++)
            {
                var s = Conversion.GetPageSize(_bytes, i); // dalam point (1/72 inci)
                _sizes[i] = new SizeMm(s.Width / 72.0 * 25.4, s.Height / 72.0 * 25.4);
            }
        }
    }

    public int PageCount => _sizes.Length;

    public SizeMm GetPageSize(int pageIndex) => _sizes[pageIndex];

    public RasterImage Render(int pageIndex, double dpi, bool grayscale)
    {
        var size = _sizes[pageIndex];
        dpi = LimitDpi(size, dpi);
        SKBitmap bmp;
        lock (PdfiumLock)
        {
            var opt = new RenderOptions
            {
                Dpi = (int)Math.Round(dpi),
                Grayscale = grayscale,
                BackgroundColor = SKColors.White,
                WithAnnotations = true,
                WithFormFill = true,
            };
            bmp = Conversion.ToImage(_bytes, pageIndex, options: opt);
        }
        using (bmp)
        {
            var raster = SkiaConvert.ToRaster(bmp, dpi);
            return grayscale ? raster.ToGray() : raster;
        }
    }

    public static double LimitDpi(SizeMm size, double dpi)
    {
        double px = size.Width / 25.4 * dpi * (size.Height / 25.4 * dpi);
        return px > MaxPixels ? dpi * Math.Sqrt(MaxPixels / px) : dpi;
    }

    public void Dispose() { }
}

public sealed class PdfDocumentSourceFactory : IDocumentSourceFactory
{
    public bool CanOpen(string extension) => extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    public IDocumentSource Open(string path) => new PdfDocumentSource(path);
}

internal static class SkiaConvert
{
    public static RasterImage ToRaster(SKBitmap bmp, double dpi)
    {
        SKBitmap src = bmp;
        bool owned = false;
        if (bmp.ColorType != SKColorType.Bgra8888)
        {
            src = bmp.Copy(SKColorType.Bgra8888) ?? throw new InvalidOperationException("Gagal mengubah format gambar PDF.");
            owned = true;
        }
        try
        {
            var bytes = src.Bytes; // salinan
            return new RasterImage(src.Width, src.Height, RasterFormat.Bgra32, bytes, dpi, src.RowBytes);
        }
        finally { if (owned) src.Dispose(); }
    }
}
