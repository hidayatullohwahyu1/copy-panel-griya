namespace CopyPanel.Core.Models;

public enum GutterSide { Left, Top }

/// <summary>
/// Efek tata letak per halaman/sisi, semua dalam mm:
/// Erase Frame (hapus tepi original), Gutter (margin jilid), Shift (geser isi), Mirror (cermin horizontal).
/// </summary>
public sealed record PageEffects(
    double EraseTop = 0, double EraseBottom = 0, double EraseLeft = 0, double EraseRight = 0,
    double Gutter = 0, GutterSide GutterSide = GutterSide.Left,
    double ShiftX = 0, double ShiftY = 0,
    bool Mirror = false)
{
    public const double MaxMm = 50;
    public static readonly PageEffects None = new();

    public bool HasErase => EraseTop > 0 || EraseBottom > 0 || EraseLeft > 0 || EraseRight > 0;

    public PageEffects Clamped() => this with
    {
        EraseTop = Clamp0(EraseTop), EraseBottom = Clamp0(EraseBottom), EraseLeft = Clamp0(EraseLeft), EraseRight = Clamp0(EraseRight),
        Gutter = Clamp0(Gutter),
        ShiftX = Math.Clamp(ShiftX, -MaxMm, MaxMm), ShiftY = Math.Clamp(ShiftY, -MaxMm, MaxMm),
    };

    static double Clamp0(double v) => double.IsFinite(v) ? Math.Clamp(v, 0, MaxMm) : 0;

    /// <summary>
    /// Bagian yang tetap terlihat setelah hapus tepi, dalam koordinat bagian sumber yang berpusat di (0,0)
    /// (x, y = pojok kiri-atas). Lebar/tinggi tidak pernah negatif.
    /// </summary>
    public (double X, double Y, double W, double H) VisibleArea(SizeMm region)
    {
        var e = Clamped();
        double w = Math.Max(0, region.Width - e.EraseLeft - e.EraseRight);
        double h = Math.Max(0, region.Height - e.EraseTop - e.EraseBottom);
        return (-region.Width / 2 + Math.Min(e.EraseLeft, region.Width), -region.Height / 2 + Math.Min(e.EraseTop, region.Height), w, h);
    }

    /// <summary>
    /// Geseran isi satu sisi kertas (mm): Shift + Gutter. Margin jilid ada di sisi jilid, jadi pada sisi belakang
    /// cetak bolak-balik ia pindah ke seberang (tepi panjang: kanan; tepi pendek dengan jilid atas: bawah).
    /// </summary>
    public (double Dx, double Dy) SideOffset(int sideIndex, DuplexMode duplex)
    {
        var e = Clamped();
        bool back = duplex != DuplexMode.OneSided && sideIndex % 2 == 1;
        double dx = e.ShiftX, dy = e.ShiftY;
        if (e.Gutter > 0)
        {
            if (e.GutterSide == GutterSide.Left) dx += back && duplex == DuplexMode.LongEdge ? -e.Gutter : e.Gutter;
            else dy += back && duplex == DuplexMode.ShortEdge ? -e.Gutter : e.Gutter;
        }
        return (dx, dy);
    }
}
