using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.App.Services;

/// <summary>
/// Menggambar satu sisi kertas dari hasil <see cref="SheetComposer"/> (normal, N on 1, ID card).
/// Gambar yang sama dipakai untuk pratinjau dan cetak, jadi yang terlihat = yang tercetak.
/// Satuan WPF: 1/96 inci (DIP); konversi dari mm hanya di sini.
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

    /// <summary>Render lengkap satu sisi kertas. <paramref name="pages"/> = semua halaman job (indeks sesuai <see cref="SheetItem.PageIndex"/>).</summary>
    public static Drawing RenderSide(IReadOnlyList<JobPage> pages, SheetSide side, PrintOptions o, double dpi, bool whitePaper)
    {
        var paperRect = new Rect(PaperDip(o.Paper));
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            // Kertas putih untuk pratinjau; untuk cetak cukup transparan agar ukuran gambar = kertas.
            dc.DrawRectangle(whitePaper ? Brushes.White : Brushes.Transparent, null, paperRect);
            dc.PushClip(new RectangleGeometry(paperRect));
            foreach (var item in side.Items) DrawItem(dc, pages[item.PageIndex], item, o, dpi);
            dc.Pop();
        }
        g.Freeze();
        return g;
    }

    static void DrawItem(DrawingContext dc, JobPage page, SheetItem item, PrintOptions o, double dpi)
    {
        var pl = item.Placement;
        var src = item.Source;
        var pageSize = page.OriginalSize;
        // Tidak perlu resolusi lebih tinggi dari yang dicetak (halaman diperkecil = butuh piksel lebih sedikit).
        double effDpi = Math.Max(30, dpi * Math.Min(1.0, pl.Scale));
        var raster = page.Document.Source.Render(page.PageIndex, effDpi, o.Color == ColorMode.Monochrome);
        var image = ToBitmap(ImageProcessor.Apply(raster, o.Adjust));

        dc.PushClip(new RectangleGeometry(new Rect(pl.X * DipPerMm, pl.Y * DipPerMm, pl.Width * DipPerMm, pl.Height * DipPerMm)));
        // Pusat bagian sumber → pusat tempatnya di kertas; luruskan kemiringan kartu, putar, skala.
        dc.PushTransform(new TranslateTransform(pl.CenterX * DipPerMm, pl.CenterY * DipPerMm));
        dc.PushTransform(new RotateTransform(pl.Rotation));
        dc.PushTransform(new ScaleTransform(pl.Scale, pl.Scale));
        dc.PushTransform(new RotateTransform(-src.Angle));
        dc.PushTransform(new TranslateTransform(-src.CenterX * DipPerMm, -src.CenterY * DipPerMm));
        dc.DrawImage(image, new Rect(0, 0, pageSize.Width * DipPerMm, pageSize.Height * DipPerMm));
        for (int i = 0; i < 6; i++) dc.Pop();
    }
}
