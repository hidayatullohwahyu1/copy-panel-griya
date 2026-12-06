using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.App.Services;

/// <summary>
/// Gambar JPG/PNG/BMP/TIFF (termasuk TIFF banyak halaman) lewat WIC bawaan Windows.
/// Dibaca ulang dari memori di tiap render agar aman dipakai dari thread mana pun.
/// </summary>
public sealed class ImageDocumentSource : IDocumentSource
{
    readonly byte[] _bytes;
    readonly SizeMm[] _sizes;
    readonly double[] _dpi;

    public ImageDocumentSource(string path)
    {
        _bytes = File.ReadAllBytes(path);
        var dec = Decode();
        int n = dec.Frames.Count;
        if (n == 0) throw new InvalidDataException("Gambar kosong.");
        _sizes = new SizeMm[n];
        _dpi = new double[n];
        for (int i = 0; i < n; i++)
        {
            var f = dec.Frames[i];
            double dpi = GuessDpi(f.PixelWidth, f.PixelHeight, f.DpiX);
            _dpi[i] = dpi;
            _sizes[i] = new SizeMm(f.PixelWidth / dpi * 25.4, f.PixelHeight / dpi * 25.4);
        }
    }

    /// <summary>Banyak JPEG menyimpan dpi 72/96 yang salah. Bila tidak masuk akal, anggap selebar A4.</summary>
    public static double GuessDpi(int w, int h, double dpi)
    {
        if (dpi >= 100 && dpi <= 1200) return dpi;
        double shortSide = Math.Min(w, h), longSide = Math.Max(w, h);
        double guess = shortSide / (210 / 25.4);
        if (longSide / guess * 25.4 > 300) guess = longSide / (297 / 25.4);
        return Math.Max(50, guess);
    }

    BitmapDecoder Decode() =>
        BitmapDecoder.Create(new MemoryStream(_bytes), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);

    public int PageCount => _sizes.Length;
    public SizeMm GetPageSize(int pageIndex) => _sizes[pageIndex];

    public RasterImage Render(int pageIndex, double dpi, bool grayscale)
    {
        BitmapSource src = Decode().Frames[pageIndex];
        double scale = Math.Min(1.0, dpi / _dpi[pageIndex]); // tidak pernah diperbesar
        long px = (long)(src.PixelWidth * scale) * (long)(src.PixelHeight * scale);
        if (px > 40_000_000) scale *= Math.Sqrt(40_000_000.0 / px);
        if (scale < 0.999) src = new TransformedBitmap(src, new ScaleTransform(scale, scale));
        var fmt = grayscale ? PixelFormats.Gray8 : PixelFormats.Bgra32;
        src = new FormatConvertedBitmap(src, fmt, null, 0);
        int stride = (src.PixelWidth * fmt.BitsPerPixel + 7) / 8;
        stride = (stride + 3) & ~3;
        var pixels = new byte[stride * src.PixelHeight];
        src.CopyPixels(pixels, stride, 0);
        return new RasterImage(src.PixelWidth, src.PixelHeight, grayscale ? RasterFormat.Gray8 : RasterFormat.Bgra32, pixels, _dpi[pageIndex] * scale, stride);
    }

    public void Dispose() { }
}

public sealed class ImageDocumentSourceFactory : IDocumentSourceFactory
{
    static readonly string[] Ext = { ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff" };
    public bool CanOpen(string extension) => Ext.Contains(extension, StringComparer.OrdinalIgnoreCase);
    public IDocumentSource Open(string path) => new ImageDocumentSource(path);
}
