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

    /// <summary>Potong gambar halaman ke bagian <paramref name="r"/> (tanpa kemiringan), untuk thumbnail.</summary>
    public static BitmapSource Crop(BitmapSource full, PageRegion r, SizeMm page)
    {
        double kx = full.PixelWidth / page.Width, ky = full.PixelHeight / page.Height;
        int x = Math.Clamp((int)((r.CenterX - r.Width / 2) * kx), 0, full.PixelWidth - 1);
        int y = Math.Clamp((int)((r.CenterY - r.Height / 2) * ky), 0, full.PixelHeight - 1);
        int w = Math.Clamp((int)(r.Width * kx), 1, full.PixelWidth - x), h = Math.Clamp((int)(r.Height * ky), 1, full.PixelHeight - y);
        var c = new CroppedBitmap(full, new Int32Rect(x, y, w, h));
        c.Freeze();
        return c;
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
            var cache = new Dictionary<(int Page, int Dpi), BitmapSource>(); // Repeat Images: halaman sama cukup dirender sekali
            foreach (var item in side.Items) DrawItem(dc, pages[item.PageIndex], item, o, dpi, cache);
            dc.Pop();
        }
        g.Freeze();
        return g;
    }

    static void DrawItem(DrawingContext dc, JobPage page, SheetItem item, PrintOptions o, double dpi, Dictionary<(int, int), BitmapSource> cache)
    {
        var pl = item.Placement;
        var src = item.Source;
        var pageSize = page.OriginalSize;
        // Tidak perlu resolusi lebih tinggi dari yang dicetak (halaman diperkecil = butuh piksel lebih sedikit).
        double effDpi = Math.Max(30, dpi * Math.Min(1.0, pl.Scale));
        var key = (item.PageIndex, (int)Math.Round(effDpi));
        if (!cache.TryGetValue(key, out var image))
        {
            var raster = page.Document.Source.Render(page.PageIndex, effDpi, o.Color == ColorMode.Monochrome);
            cache[key] = image = ToBitmap(ImageProcessor.Apply(raster, o.Adjust));
        }

        var fx = o.Effects;
        int pushes = 0;
        void Push(Action a) { a(); pushes++; }
        Push(() => dc.PushClip(new RectangleGeometry(new Rect(pl.X * DipPerMm, pl.Y * DipPerMm, pl.Width * DipPerMm, pl.Height * DipPerMm))));
        // Pusat bagian sumber → pusat tempatnya di kertas; cermin, putar, skala, luruskan kemiringan kartu.
        Push(() => dc.PushTransform(new TranslateTransform(pl.CenterX * DipPerMm, pl.CenterY * DipPerMm)));
        if (fx.Mirror) Push(() => dc.PushTransform(new ScaleTransform(-1, 1)));
        Push(() => dc.PushTransform(new RotateTransform(pl.Rotation)));
        Push(() => dc.PushTransform(new ScaleTransform(pl.Scale, pl.Scale)));
        Push(() => dc.PushTransform(new RotateTransform(-src.Angle)));
        if (fx.HasErase)
        {
            // Erase Frame: tepi original (bayangan tutup / lubang staples) tidak ikut tercetak.
            var (ex, ey, ew, eh) = fx.VisibleArea(src.Size);
            Push(() => dc.PushClip(new RectangleGeometry(new Rect(ex * DipPerMm, ey * DipPerMm, ew * DipPerMm, eh * DipPerMm))));
        }
        Push(() => dc.PushTransform(new TranslateTransform(-src.CenterX * DipPerMm, -src.CenterY * DipPerMm)));
        dc.DrawImage(image, new Rect(0, 0, pageSize.Width * DipPerMm, pageSize.Height * DipPerMm));
        for (int i = 0; i < pushes; i++) dc.Pop();
    }
}
