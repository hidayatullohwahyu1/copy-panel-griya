using CopyPanel.Core.Models;

namespace CopyPanel.Core.Layout;

/// <summary>Hasil penempatan satu halaman di atas kertas (mm, dari pojok kiri-atas kertas).</summary>
public readonly record struct Placement(int Rotation, double Scale, double X, double Y, double Width, double Height)
{
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;
}

public static class PageLayout
{
    /// <summary>Toleransi: halaman yang lebih besar ≤ 2 mm dari kertas tetap dicetak 100% (mis. scan A4 sedikit lebih besar).</summary>
    public const double ToleranceMm = 2.0;

    /// <summary>Hitung putaran, skala, dan posisi halaman (ukuran asli <paramref name="page"/>) di kertas.</summary>
    public static Placement Compute(SizeMm page, int userRotation, PaperSize paper, ScaleMode mode, bool autoRotate) =>
        ComputeIn(page, userRotation, 0, 0, paper.WidthMm, paper.HeightMm, mode, autoRotate);

    /// <summary>Seperti <see cref="Compute"/>, tetapi di dalam area (x, y, lebar, tinggi) pada kertas — untuk N on 1 dan ID card.</summary>
    public static Placement ComputeIn(SizeMm page, int userRotation, double areaX, double areaY, double areaW, double areaH, ScaleMode mode, bool autoRotate)
    {
        if (page.Width <= 0 || page.Height <= 0) throw new ArgumentException("Ukuran halaman tidak sah.", nameof(page));
        if (areaW <= 0 || areaH <= 0) throw new ArgumentException("Area tidak sah.");
        int rotation = JobPage.NormalizeRotation(userRotation);
        var size = page.Rotated(rotation);
        bool areaLandscape = areaW > areaH;
        // Putar otomatis seperti mesin fotokopi: halaman mendatar di area tegak diputar 90° (dan sebaliknya).
        if (autoRotate && Math.Abs(size.Width - size.Height) > 1 && Math.Abs(areaW - areaH) > 1 && size.IsLandscape != areaLandscape)
        {
            rotation = JobPage.NormalizeRotation(rotation + 90);
            size = page.Rotated(rotation);
        }

        double fit = Math.Min(areaW / size.Width, areaH / size.Height);
        bool fitsAtActual = size.Width <= areaW + ToleranceMm && size.Height <= areaH + ToleranceMm;
        double scale = mode switch
        {
            ScaleMode.Actual => 1.0,
            ScaleMode.Fit => fit,
            _ => fitsAtActual ? 1.0 : fit,
        };
        double w = size.Width * scale, h = size.Height * scale;
        return new Placement(rotation, scale, areaX + (areaW - w) / 2, areaY + (areaH - h) / 2, w, h);
    }

    /// <summary>Jumlah lembar fisik untuk sejumlah sisi cetak.</summary>
    public static int SheetsPerCopy(int sideCount, DuplexMode duplex) =>
        sideCount <= 0 ? 0 : duplex == DuplexMode.OneSided ? sideCount : (sideCount + 1) / 2;

    /// <summary>Sisi ke-<paramref name="sideIndex"/> (0-based) jatuh di lembar berapa (1-based) dan sisi depan/belakang.</summary>
    public static (int Sheet, bool IsBack) SheetOf(int sideIndex, DuplexMode duplex) =>
        duplex == DuplexMode.OneSided ? (sideIndex + 1, false) : (sideIndex / 2 + 1, sideIndex % 2 == 1);
}
