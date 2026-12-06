using CopyPanel.Core.Models;

namespace CopyPanel.Core.Layout;

/// <summary>Book → 2 Pages: satu scan buku terbuka dipotong menjadi halaman kiri dan kanan.</summary>
public static class BookSplit
{
    /// <summary>
    /// Separuh kiri dan kanan seperti yang terlihat setelah putaran manual <paramref name="rotation"/>,
    /// dinyatakan dalam koordinat halaman asli (mm).
    /// </summary>
    public static (PageRegion Left, PageRegion Right) Halves(SizeMm page, int rotation)
    {
        double w = page.Width, h = page.Height;
        var leftHalfX = new PageRegion(w / 4, h / 2, w / 2, h);
        var rightHalfX = new PageRegion(w * 3 / 4, h / 2, w / 2, h);
        var topHalfY = new PageRegion(w / 2, h / 4, w, h / 2);
        var bottomHalfY = new PageRegion(w / 2, h * 3 / 4, w, h / 2);
        return JobPage.NormalizeRotation(rotation) switch
        {
            0 => (leftHalfX, rightHalfX),
            180 => (rightHalfX, leftHalfX),
            // Diputar 90° searah jarum jam: bagian bawah asli tampil di kiri.
            90 => (bottomHalfY, topHalfY),
            _ => (topHalfY, bottomHalfY),
        };
    }

    /// <summary>Halaman yang tampil mendatar (layak dipisah sebagai buku terbuka).</summary>
    public static bool LooksLikeOpenBook(JobPage p) => p.Crop == null && p.EffectiveSize.Rotated(p.Rotation).IsLandscape;
}
