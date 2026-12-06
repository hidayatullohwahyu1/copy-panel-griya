using CopyPanel.Core.Models;

namespace CopyPanel.Core.Rendering;

/// <summary>
/// Olah gambar seperti menu mesin: Original Type (Teks / Foto / Teks+Foto), Density (kepekatan), dan Sharpness.
/// Bekerja pada piksel abu-abu atau BGRA (alpha tidak diubah). Gambar asli tidak diubah.
/// </summary>
public static class ImageProcessor
{
    public static RasterImage Apply(RasterImage img, ImageAdjustments adjust)
    {
        var a = adjust.Clamped();
        var lut = BuildLut(a);
        bool lutIsIdentity = IsIdentity(lut);
        if (a.Sharpness == 0 && lutIsIdentity) return img;

        int bpp = img.Format == RasterFormat.Bgra32 ? 4 : 1;
        int channels = bpp == 4 ? 3 : 1;
        var px = (byte[])img.Pixels.Clone();
        if (a.Sharpness != 0)
            for (int c = 0; c < channels; c++) Sharpen(img.Pixels, px, img.Width, img.Height, img.Stride, bpp, c, a.Sharpness);
        if (!lutIsIdentity)
        {
            Parallel.For(0, img.Height, y =>
            {
                int row = y * img.Stride;
                for (int x = 0; x < img.Width; x++)
                    for (int c = 0; c < channels; c++) { int i = row + x * bpp + c; px[i] = lut[px[i]]; }
            });
        }
        return new RasterImage(img.Width, img.Height, img.Format, px, img.Dpi, img.Stride);
    }

    /// <summary>Tabel nada 0..255: jenis original, kepekatan, lalu negatif.</summary>
    public static byte[] BuildLut(ImageAdjustments adjust)
    {
        var a = adjust.Clamped();
        // Density +1 = lebih gelap (gamma > 1), −1 = lebih terang.
        double gamma = Math.Pow(1.2, a.Density);
        var lut = new byte[256];
        for (int v = 0; v < 256; v++)
        {
            double x = v / 255.0;
            x = a.Type switch
            {
                // Teks: latar abu-abu jadi putih, huruf jadi hitam pekat.
                OriginalType.Text => (x - 0.20) / (0.82 - 0.20),
                // Teks+Foto: hanya latar yang hampir putih dibersihkan.
                OriginalType.TextPhoto => x / 0.94,
                _ => x,
            };
            x = Math.Clamp(x, 0, 1);
            x = Math.Pow(x, gamma);
            if (a.Negative) x = 1 - x; // Nega/Posi
            lut[v] = (byte)Math.Round(Math.Clamp(x, 0, 1) * 255);
        }
        return lut;
    }

    static bool IsIdentity(byte[] lut)
    {
        for (int i = 0; i < 256; i++) if (lut[i] != i) return false;
        return true;
    }

    /// <summary>
    /// Ketajaman memakai rata-rata 3×3: positif = unsharp mask (tepi dipertegas), negatif = dihaluskan.
    /// Membaca dari <paramref name="src"/>, menulis ke <paramref name="dst"/> (kanal <paramref name="c"/>).
    /// </summary>
    static void Sharpen(byte[] src, byte[] dst, int w, int h, int stride, int bpp, int c, int level)
    {
        double amount = level > 0 ? 0.6 * level : -Math.Min(1.0, 0.33 * -level);
        Parallel.For(0, h, y =>
        {
            int y0 = Math.Max(0, y - 1), y1 = Math.Min(h - 1, y + 1);
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - 1), x1 = Math.Min(w - 1, x + 1);
                int sum = 0, n = 0;
                for (int yy = y0; yy <= y1; yy++)
                {
                    int row = yy * stride + c;
                    for (int xx = x0; xx <= x1; xx++) { sum += src[row + xx * bpp]; n++; }
                }
                int i = y * stride + x * bpp + c;
                double v = src[i], blur = (double)sum / n;
                // amount > 0: v + k(v − blur); amount < 0: geser ke arah blur.
                double r = amount > 0 ? v + amount * (v - blur) : v + -amount * (blur - v);
                dst[i] = (byte)Math.Clamp((int)Math.Round(r), 0, 255);
            }
        });
    }
}
