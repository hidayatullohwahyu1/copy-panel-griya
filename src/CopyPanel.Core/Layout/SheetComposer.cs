using CopyPanel.Core.Models;

namespace CopyPanel.Core.Layout;

/// <summary>Data halaman yang dibutuhkan untuk menyusun lembar (tanpa ketergantungan ke file).</summary>
public readonly record struct PageInfo(SizeMm Size, int Rotation, PageRegion? Card = null, PageRegion? Crop = null)
{
    public static PageInfo From(JobPage p) => new(p.OriginalSize, p.Rotation, p.Card, p.Crop);
    /// <summary>Bagian yang dicetak biasa: potongan (Book → 2 Pages) atau halaman penuh.</summary>
    public PageRegion Region => Crop ?? PageRegion.Whole(Size);
    /// <summary>Untuk ID card / ulang otomatis: kartu yang terdeteksi bila ada.</summary>
    public PageRegion CardOrRegion => Card ?? Region;
}

/// <summary>Satu halaman job yang diletakkan di satu sisi kertas: bagian <see cref="Source"/> dari halaman asli ditaruh di <see cref="Placement"/>.</summary>
public sealed record SheetItem(int PageIndex, PageRegion Source, Placement Placement);

/// <summary>Isi satu sisi kertas.</summary>
public sealed record SheetSide(IReadOnlyList<SheetItem> Items)
{
    public int FirstPage => Items.Count == 0 ? -1 : Items.Min(i => i.PageIndex);
}

/// <summary>
/// Menyusun halaman job menjadi sisi-sisi kertas: normal (1 halaman/sisi), N on 1 (2/4/8), Copy ID Card
/// (depan di setengah atas, belakang di setengah bawah, ukuran asli), Booklet, atau Repeat Images.
/// Shift dan Gutter diterapkan terakhir pada tiap sisi.
/// </summary>
public static class SheetComposer
{
    public static IReadOnlyList<SheetSide> Compose(IReadOnlyList<JobPage> pages, PrintOptions o) =>
        Compose(pages.Select(PageInfo.From).ToList(), o);

    public static IReadOnlyList<SheetSide> Compose(IReadOnlyList<PageInfo> pages, PrintOptions o)
    {
        IReadOnlyList<SheetSide> sides = o.Layout switch
        {
            LayoutMode.IdCard => IdCard(pages, o.Paper),
            LayoutMode.TwoUp or LayoutMode.FourUp or LayoutMode.EightUp => NUp(pages, o.Paper, o.Layout.PagesPerSide()),
            LayoutMode.Booklet => Booklet(pages, o.Paper),
            LayoutMode.Repeat4 => RepeatGrid(pages, o.Paper, 2),
            LayoutMode.Repeat9 => RepeatGrid(pages, o.Paper, 3),
            LayoutMode.RepeatAuto => RepeatAuto(pages, o.Paper),
            _ => pages.Select((p, i) => new SheetSide(new[]
            {
                new SheetItem(i, p.Region, PageLayout.Compute(p.Region.Size, p.Rotation, o.Paper, o.Scale, o.AutoRotate)),
            })).ToList(),
        };
        return ApplyOffsets(sides, o);
    }

    /// <summary>Geser isi tiap sisi sesuai Shift + Gutter (lihat <see cref="PageEffects.SideOffset"/>).</summary>
    static IReadOnlyList<SheetSide> ApplyOffsets(IReadOnlyList<SheetSide> sides, PrintOptions o)
    {
        var e = o.Effects;
        if (e.ShiftX == 0 && e.ShiftY == 0 && e.Gutter <= 0) return sides;
        return sides.Select((s, i) =>
        {
            var (dx, dy) = e.SideOffset(i, o.Duplex);
            return new SheetSide(s.Items.Select(it => it with { Placement = it.Placement with { X = it.Placement.X + dx, Y = it.Placement.Y + dy } }).ToList());
        }).ToList();
    }

    // ───────────── Booklet ─────────────

    /// <summary>
    /// Urutan halaman per sisi untuk booklet (0-based, −1 = halaman kosong), sebagai (kiri, kanan) saat kertas dibaca mendatar.
    /// Jumlah halaman dibulatkan ke kelipatan 4; halaman kosong ditaruh di akhir.
    /// Contoh 8 halaman: lembar 1 depan (8,1), belakang (2,7); lembar 2 depan (6,3), belakang (4,5).
    /// </summary>
    public static IReadOnlyList<(int Left, int Right)> BookletOrder(int pageCount)
    {
        if (pageCount <= 0) return Array.Empty<(int, int)>();
        int n = (pageCount + 3) / 4 * 4;
        int Real(int i) => i < pageCount ? i : -1;
        var order = new List<(int, int)>(n / 2);
        for (int k = 0; k < n / 4; k++)
        {
            order.Add((Real(n - 1 - 2 * k), Real(2 * k)));       // depan
            order.Add((Real(2 * k + 1), Real(n - 2 - 2 * k)));   // belakang
        }
        return order;
    }

    /// <summary>
    /// Booklet: 2 halaman per sisi, dicetak bolak-balik tepi pendek, lalu dilipat di tengah (A4 → buku A5).
    /// Kotak kiri/kanan = kotak atas/bawah kertas tegak (sama seperti 2 on 1).
    /// </summary>
    static List<SheetSide> Booklet(IReadOnlyList<PageInfo> pages, PaperSize paper)
    {
        var cells = NUpCells(paper, 2);
        var sides = new List<SheetSide>();
        foreach (var (left, right) in BookletOrder(pages.Count))
        {
            var items = new List<SheetItem>();
            foreach (var (page, cell) in new[] { (left, cells[0]), (right, cells[1]) })
            {
                if (page < 0) continue;
                var p = pages[page];
                items.Add(new SheetItem(page, p.Region, PageLayout.ComputeIn(p.Region.Size, p.Rotation, cell.X, cell.Y, cell.W, cell.H, ScaleMode.Fit, autoRotate: true)));
            }
            sides.Add(new SheetSide(items));
        }
        return sides;
    }

    // ───────────── Repeat Images ─────────────

    /// <summary>Satu halaman diulang dalam grid n×n (tiap kotak dipaskan), satu sisi per halaman.</summary>
    static List<SheetSide> RepeatGrid(IReadOnlyList<PageInfo> pages, PaperSize paper, int n)
    {
        double w = paper.WidthMm / n, h = paper.HeightMm / n;
        return pages.Select((p, i) => new SheetSide(
            Enumerable.Range(0, n * n).Select(k =>
                new SheetItem(i, p.Region, PageLayout.ComputeIn(p.Region.Size, p.Rotation, k % n * w, k / n * h, w, h, ScaleMode.Fit, autoRotate: true)))
            .ToList())).ToList();
    }

    /// <summary>Jarak antar salinan pada ulang otomatis (mm), supaya mudah digunting.</summary>
    public const double RepeatGapMm = 3;

    /// <summary>
    /// Ulang otomatis: salinan ukuran asli (kartu yang terdeteksi, atau halaman/potongan) sebanyak yang muat,
    /// dicoba tegak dan diputar 90°, dipilih yang paling banyak. Halaman yang tidak muat sekali pun dipaskan ke kertas.
    /// </summary>
    static List<SheetSide> RepeatAuto(IReadOnlyList<PageInfo> pages, PaperSize paper)
    {
        var sides = new List<SheetSide>();
        for (int i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            var region = p.CardOrRegion;
            var (cols, rows, rotation) = BestTiling(region.Size, p.Rotation, paper);
            if (cols * rows == 0)
            {
                sides.Add(new SheetSide(new[] { new SheetItem(i, region, PageLayout.Compute(region.Size, p.Rotation, paper, ScaleMode.Fit, true)) }));
                continue;
            }
            var size = region.Size.Rotated(rotation);
            double blockW = cols * size.Width + (cols - 1) * RepeatGapMm, blockH = rows * size.Height + (rows - 1) * RepeatGapMm;
            double x0 = (paper.WidthMm - blockW) / 2, y0 = (paper.HeightMm - blockH) / 2;
            var items = new List<SheetItem>();
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    items.Add(new SheetItem(i, region, new Placement(rotation, 1.0,
                        x0 + c * (size.Width + RepeatGapMm), y0 + r * (size.Height + RepeatGapMm), size.Width, size.Height)));
            sides.Add(new SheetSide(items));
        }
        return sides;
    }

    /// <summary>Kolom, baris, dan putaran terbaik untuk mengulang ukuran <paramref name="size"/> pada 100%.</summary>
    public static (int Cols, int Rows, int Rotation) BestTiling(SizeMm size, int userRotation, PaperSize paper)
    {
        (int, int, int) best = (0, 0, JobPage.NormalizeRotation(userRotation));
        foreach (int extra in new[] { 0, 90 })
        {
            int rot = JobPage.NormalizeRotation(userRotation + extra);
            var s = size.Rotated(rot);
            int cols = Fit(paper.WidthMm, s.Width), rows = Fit(paper.HeightMm, s.Height);
            if (cols * rows > best.Item1 * best.Item2) best = (cols, rows, rot);
        }
        return best;
    }

    static int Fit(double space, double item) =>
        item <= 0 ? 0 : (int)Math.Floor((space + RepeatGapMm + 1e-6) / (item + RepeatGapMm));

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
                items.Add(new SheetItem(start + k, p.Region, PageLayout.ComputeIn(p.Region.Size, p.Rotation, x, y, w, h, ScaleMode.Fit, autoRotate: true)));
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
                var region = p.CardOrRegion;
                items.Add(new SheetItem(start + k, region, PageLayout.ComputeIn(region.Size, p.Rotation, 0, k * half, paper.WidthMm, half, ScaleMode.Auto, autoRotate: true)));
            }
            sides.Add(new SheetSide(items));
        }
        return sides;
    }
}
