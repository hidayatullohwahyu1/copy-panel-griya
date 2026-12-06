namespace CopyPanel.Core.Models;

/// <summary>Ukuran baku yang dikenali (mm, sisi pendek × sisi panjang). <see cref="Paper"/> = kertas cetak yang cocok.</summary>
public sealed record NamedSize(string Name, double ShortMm, double LongMm, PaperSize? Paper);

/// <summary>Mengenali ukuran asli halaman hasil scan (mis. A4, F4, KTP), dengan toleransi untuk hasil scan yang sedikit meleset.</summary>
public static class StandardSizes
{
    public const double ToleranceMm = 4;

    public static IReadOnlyList<NamedSize> All { get; } = new[]
    {
        new NamedSize("A3", 297, 420, PaperSize.A3),
        new NamedSize("A4", 210, 297, PaperSize.A4),
        new NamedSize("A5", 148, 210, PaperSize.A5),
        new NamedSize("A6", 105, 148, null),
        new NamedSize("B4", 257, 364, null),
        new NamedSize("B5", 182, 257, null),
        new NamedSize("F4", 215.9, 330.2, PaperSize.Flsc),
        new NamedSize("Letter", 215.9, 279.4, PaperSize.Letter),
        new NamedSize("Legal", 215.9, 355.6, PaperSize.Legal),
        new NamedSize("KTP/ID card", 53.98, 85.6, null),
    };

    public static NamedSize? Recognize(SizeMm size)
    {
        double s = Math.Min(size.Width, size.Height), l = Math.Max(size.Width, size.Height);
        return All.Where(n => Math.Abs(n.ShortMm - s) <= ToleranceMm && Math.Abs(n.LongMm - l) <= ToleranceMm)
                  .OrderBy(n => Math.Abs(n.ShortMm - s) + Math.Abs(n.LongMm - l))
                  .FirstOrDefault();
    }

    /// <summary>Contoh: "A4", "A4 mendatar", "F4", atau "200 × 250 mm" bila tidak dikenali.</summary>
    public static string Describe(SizeMm size)
    {
        var n = Recognize(size);
        if (n == null) return size.ToString();
        return size.IsLandscape && n.Name != "KTP/ID card" ? $"{n.Name} mendatar" : n.Name;
    }

    /// <summary>Ringkasan ukuran semua halaman dokumen, mis. "A4" atau "A4, F4".</summary>
    public static string DescribeAll(IEnumerable<SizeMm> sizes) =>
        string.Join(", ", sizes.Select(s => Recognize(s)?.Name ?? s.ToString()).Distinct());
}
