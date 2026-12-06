namespace CopyPanel.Core.Models;

/// <summary>
/// Bagian halaman asli yang dipakai (mm, dari pojok kiri-atas halaman, sebelum putaran manual).
/// <see cref="Angle"/> = kemiringan sumbu X bagian ini terhadap halaman, derajat searah jarum jam
/// (mis. KTP yang diletakkan miring di kaca).
/// </summary>
public readonly record struct PageRegion(double CenterX, double CenterY, double Width, double Height, double Angle = 0)
{
    public static PageRegion Whole(SizeMm page) => new(page.Width / 2, page.Height / 2, page.Width, page.Height);

    public SizeMm Size => new(Width, Height);

    /// <summary>Kartu KTP/ID (ISO/IEC 7810 ID-1), mm.</summary>
    public const double IdCardLongMm = 85.6, IdCardShortMm = 53.98;

    /// <summary>Bila ukurannya hampir sama dengan KTP (±<paramref name="toleranceMm"/>), jadikan tepat ukuran KTP (pusat & sudut tetap).</summary>
    public PageRegion SnapToIdCard(double toleranceMm = 4)
    {
        bool landscape = Width >= Height;
        double l = landscape ? Width : Height, s = landscape ? Height : Width;
        if (Math.Abs(l - IdCardLongMm) > toleranceMm || Math.Abs(s - IdCardShortMm) > toleranceMm) return this;
        return landscape ? this with { Width = IdCardLongMm, Height = IdCardShortMm } : this with { Width = IdCardShortMm, Height = IdCardLongMm };
    }
}
