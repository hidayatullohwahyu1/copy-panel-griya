using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.App.Services;

/// <summary>
/// Menyusun satu sisi kertas (halaman diputar & ditempatkan sesuai <see cref="PageLayout"/>).
/// Gambar yang sama dipakai untuk pratinjau dan cetak, jadi yang terlihat = yang tercetak.
/// Satuan WPF: 1/96 inci (DIP).
/// </summary>
public static class SheetRenderer
{
    public const double DipPerMm = 96.0 / 25.4;

    public static Size PaperDip(PaperSize p) => new(p.WidthMm * DipPerMm, p.HeightMm * DipPerMm);

    public static BitmapSource ToBitmap(RasterImage r)
    {
        var fmt = r.Format == RasterFormat.Gray8 ? PixelFormats.Gray8 : PixelFormats.Pbgra32;
        var bmp = BitmapSource.Create(r.Width, r.Height, r.Dpi, r.Dpi, fmt, null, r.Pixels, r.Stride);
        bmp.Freeze();
        return bmp;
    }

    public static Drawing BuildSheet(BitmapSource page, SizeMm originalSize, Placement pl, PaperSize paper, bool whitePaper)
    {
        var size = PaperDip(paper);
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            var paperRect = new Rect(size);
            if (whitePaper) dc.DrawRectangle(Brushes.White, null, paperRect);
            else dc.DrawRectangle(Brushes.Transparent, null, paperRect); // tetapkan batas gambar = kertas
            dc.PushClip(new RectangleGeometry(paperRect));
            double w0 = originalSize.Width * pl.Scale * DipPerMm, h0 = originalSize.Height * pl.Scale * DipPerMm;
            double cx = (pl.X + pl.Width / 2) * DipPerMm, cy = (pl.Y + pl.Height / 2) * DipPerMm;
            dc.PushTransform(new TranslateTransform(cx, cy));
            dc.PushTransform(new RotateTransform(pl.Rotation));
            dc.DrawImage(page, new Rect(-w0 / 2, -h0 / 2, w0, h0));
            dc.Pop(); dc.Pop(); dc.Pop();
        }
        g.Freeze();
        return g;
    }

    /// <summary>Render lengkap satu halaman job (dipakai pratinjau dan cetak).</summary>
    public static Drawing RenderPage(JobPage page, PrintOptions o, double dpi, bool whitePaper)
    {
        var size = page.OriginalSize;
        var pl = PageLayout.Compute(size, page.Rotation, o.Paper, o.Scale, o.AutoRotate);
        // Tidak perlu resolusi lebih tinggi dari yang dicetak (halaman diperkecil = butuh piksel lebih sedikit).
        double effDpi = Math.Max(30, dpi * Math.Min(1.0, pl.Scale));
        var raster = page.Document.Source.Render(page.PageIndex, effDpi, o.Color == ColorMode.Monochrome);
        return BuildSheet(ToBitmap(raster), size, pl, o.Paper, whitePaper);
    }
}
