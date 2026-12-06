namespace CopyPanel.Core.Rendering;

public enum RasterFormat { Bgra32, Gray8 }

/// <summary>Gambar piksel mentah tanpa ketergantungan UI. Lapisan WPF mengubahnya menjadi BitmapSource.</summary>
public sealed class RasterImage
{
    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public RasterFormat Format { get; }
    public byte[] Pixels { get; }
    public double Dpi { get; }

    public RasterImage(int width, int height, RasterFormat format, byte[] pixels, double dpi, int stride = 0)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        int bpp = format == RasterFormat.Bgra32 ? 4 : 1;
        Stride = stride > 0 ? stride : width * bpp;
        if (pixels.Length < Stride * height) throw new ArgumentException("Data piksel kurang.", nameof(pixels));
        Width = width; Height = height; Format = format; Pixels = pixels; Dpi = dpi;
    }

    /// <summary>Ubah BGRA menjadi abu-abu 8-bit (lebih hemat memori, untuk cetak hitam putih).</summary>
    public RasterImage ToGray()
    {
        if (Format == RasterFormat.Gray8) return this;
        var g = new byte[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            int row = y * Stride, o = y * Width;
            for (int x = 0; x < Width; x++)
            {
                int i = row + x * 4;
                int b = Pixels[i], gg = Pixels[i + 1], r = Pixels[i + 2], a = Pixels[i + 3];
                int v = (r * 299 + gg * 587 + b * 114) / 1000;
                if (a < 255) v = (v * a + 255 * (255 - a)) / 255;
                g[o + x] = (byte)v;
            }
        }
        return new RasterImage(Width, Height, RasterFormat.Gray8, g, Dpi);
    }
}
