using CopyPanel.Core.Models;

namespace CopyPanel.Core.Layout;

/// <summary>Hasil penempatan satu halaman di atas kertas (mm, dari pojok kiri-atas kertas).</summary>
public readonly record struct Placement(int Rotation, double Scale, double X, double Y, double Width, double Height);

public static class PageLayout
{
    /// <summary>Toleransi: halaman yang lebih besar ≤ 2 mm dari kertas tetap dicetak 100% (mis. scan A4 sedikit lebih besar).</summary>
    public const double ToleranceMm = 2.0;

    /// <summary>Hitung putaran, skala, dan posisi halaman (ukuran asli <paramref name="page"/>) di kertas.</summary>
    public static Placement Compute(SizeMm page, int userRotation, PaperSize paper, ScaleMode mode, bool autoRotate)
    {
        if (page.Width <= 0 || page.Height <= 0) throw new ArgumentException("Ukuran halaman tidak sah.", nameof(page));
        int rotation = JobPage.NormalizeRotation(userRotation);
        var size = page.Rotated(rotation);
        bool paperLandscape = paper.WidthMm > paper.HeightMm;
        // Putar otomatis seperti mesin fotokopi: halaman mendatar di kertas tegak diputar 90°.
        if (autoRotate && Math.Abs(size.Width - size.Height) > 1 && size.IsLandscape != paperLandscape)
        {
            rotation = JobPage.NormalizeRotation(rotation + 90);
            size = page.Rotated(rotation);
        }

        double fit = Math.Min(paper.WidthMm / size.Width, paper.HeightMm / size.Height);
        bool fitsAtActual = size.Width <= paper.WidthMm + ToleranceMm && size.Height <= paper.HeightMm + ToleranceMm;
        double scale = mode switch
        {
            ScaleMode.Actual => 1.0,
            ScaleMode.Fit => fit,
            _ => fitsAtActual ? 1.0 : fit,
        };
        double w = size.Width * scale, h = size.Height * scale;
        return new Placement(rotation, scale, (paper.WidthMm - w) / 2, (paper.HeightMm - h) / 2, w, h);
    }

    /// <summary>Jumlah lembar fisik untuk satu rangkap.</summary>
    public static int SheetsPerCopy(int pageCount, DuplexMode duplex) =>
        pageCount <= 0 ? 0 : duplex == DuplexMode.OneSided ? pageCount : (pageCount + 1) / 2;

    /// <summary>Halaman ke-<paramref name="pageIndex"/> (0-based) jatuh di lembar berapa (1-based) dan sisi depan/belakang.</summary>
    public static (int Sheet, bool IsBack) SheetOf(int pageIndex, DuplexMode duplex) =>
        duplex == DuplexMode.OneSided ? (pageIndex + 1, false) : (pageIndex / 2 + 1, pageIndex % 2 == 1);
}
