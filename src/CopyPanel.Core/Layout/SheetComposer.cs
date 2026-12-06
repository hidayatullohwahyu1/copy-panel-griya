using CopyPanel.Core.Models;

namespace CopyPanel.Core.Layout;

/// <summary>Data halaman yang dibutuhkan untuk menyusun lembar (tanpa ketergantungan ke file).</summary>
public readonly record struct PageInfo(SizeMm Size, int Rotation, PageRegion? Card = null)
{
    public static PageInfo From(JobPage p) => new(p.OriginalSize, p.Rotation, p.Card);
}

/// <summary>Satu halaman job yang diletakkan di satu sisi kertas: bagian <see cref="Source"/> dari halaman asli ditaruh di <see cref="Placement"/>.</summary>
public sealed record SheetItem(int PageIndex, PageRegion Source, Placement Placement);

/// <summary>Isi satu sisi kertas.</summary>
public sealed record SheetSide(IReadOnlyList<SheetItem> Items)
{
    public int FirstPage => Items.Count == 0 ? -1 : Items.Min(i => i.PageIndex);
}

/// <summary>
/// Menyusun halaman job menjadi sisi-sisi kertas: normal (1 halaman/sisi), N on 1 (2/4/8), atau Copy ID Card
/// (depan di setengah atas, belakang di setengah bawah, ukuran asli).
/// </summary>
public static class SheetComposer
{
    public static IReadOnlyList<SheetSide> Compose(IReadOnlyList<JobPage> pages, PrintOptions o) =>
        Compose(pages.Select(PageInfo.From).ToList(), o);

    public static IReadOnlyList<SheetSide> Compose(IReadOnlyList<PageInfo> pages, PrintOptions o) => o.Layout switch
    {
        LayoutMode.IdCard => IdCard(pages, o.Paper),
        LayoutMode.TwoUp or LayoutMode.FourUp or LayoutMode.EightUp => NUp(pages, o.Paper, o.Layout.PagesPerSide()),
        _ => pages.Select((p, i) => new SheetSide(new[]
        {
            new SheetItem(i, PageRegion.Whole(p.Size), PageLayout.Compute(p.Size, p.Rotation, o.Paper, o.Scale, o.AutoRotate)),
        })).ToList(),
    };

    /// <summary>Sisi ke berapa (0-based) tempat halaman job <paramref name="pageIndex"/> dicetak; -1 bila tidak ada.</summary>
    public static int SideOfPage(IReadOnlyList<SheetSide> sides, int pageIndex)
    {
        for (int s = 0; s < sides.Count; s++)
            if (sides[s].Items.Any(i => i.PageIndex == pageIndex)) return s;
        return -1;
    }

    // ───────────── N on 1 ─────────────

    /// <summary>
    /// Kotak-kotak N on 1 dalam urutan baca. Di kertas tegak, 2 dan 8 halaman memakai kotak mendatar (halaman diputar 90°),
    /// jadi urutannya mengikuti kertas yang dibaca mendatar: kolom kanan dulu, dari atas ke bawah.
    /// 4 halaman: kiri→kanan, atas→bawah.
    /// </summary>
    public static IReadOnlyList<(double X, double Y, double W, double H)> NUpCells(PaperSize paper, int n)
    {
        bool portrait = paper.HeightMm >= paper.WidthMm;
        (int cols, int rows) = (n, portrait) switch
        {
            (2, true) => (1, 2),
            (2, false) => (2, 1),
            (4, _) => (2, 2),
            (8, true) => (2, 4),
            (8, false) => (4, 2),
            _ => throw new ArgumentOutOfRangeException(nameof(n), "N on 1 hanya 2, 4, atau 8."),
        };
        double w = paper.WidthMm / cols, h = paper.HeightMm / rows;
        bool rotatedReading = n != 4 && portrait; // kotak mendatar di kertas tegak
        var cells = new List<(double, double, double, double)>(n);
        if (rotatedReading)
        {
            for (int c = cols - 1; c >= 0; c--)
                for (int r = 0; r < rows; r++) cells.Add((c * w, r * h, w, h));
        }
        else
        {
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++) cells.Add((c * w, r * h, w, h));
        }
        return cells;
    }

    static List<SheetSide> NUp(IReadOnlyList<PageInfo> pages, PaperSize paper, int n)
    {
        var cells = NUpCells(paper, n);
        var sides = new List<SheetSide>();
        for (int start = 0; start < pages.Count; start += n)
        {
            var items = new List<SheetItem>();
            for (int k = 0; k < n && start + k < pages.Count; k++)
            {
                var p = pages[start + k];
                var (x, y, w, h) = cells[k];
                items.Add(new SheetItem(start + k, PageRegion.Whole(p.Size), PageLayout.ComputeIn(p.Size, p.Rotation, x, y, w, h, ScaleMode.Fit, autoRotate: true)));
            }
            sides.Add(new SheetSide(items));
        }
        return sides;
    }

    // ───────────── Copy ID Card ─────────────

    /// <summary>Halaman berpasangan: ganjil (depan) di setengah atas, genap (belakang) di setengah bawah, ukuran asli.</summary>
    static List<SheetSide> IdCard(IReadOnlyList<PageInfo> pages, PaperSize paper)
    {
        double half = paper.HeightMm / 2;
        var sides = new List<SheetSide>();
        for (int start = 0; start < pages.Count; start += 2)
        {
            var items = new List<SheetItem>();
            for (int k = 0; k < 2 && start + k < pages.Count; k++)
            {
                var p = pages[start + k];
                var region = p.Card ?? PageRegion.Whole(p.Size);
                items.Add(new SheetItem(start + k, region, PageLayout.ComputeIn(region.Size, p.Rotation, 0, k * half, paper.WidthMm, half, ScaleMode.Auto, autoRotate: true)));
            }
            sides.Add(new SheetSide(items));
        }
        return sides;
    }
}
