using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.Core.Tests;

public class BookletTests
{
    static readonly SizeMm A4 = new(210, 297);
    static PageInfo[] Pages(int n) => Enumerable.Range(0, n).Select(_ => new PageInfo(A4, 0)).ToArray();

    [Fact]
    public void Delapan_halaman_urutan_lipat_benar()
    {
        // 1-based: lembar 1 depan (8,1) belakang (2,7), lembar 2 depan (6,3) belakang (4,5)
        var o = SheetComposer.BookletOrder(8).Select(s => (s.Left + 1, s.Right + 1));
        Assert.Equal(new[] { (8, 1), (2, 7), (6, 3), (4, 5) }, o);
    }

    [Fact]
    public void Sepuluh_halaman_jadi_12_dengan_2_halaman_kosong_di_akhir()
    {
        var o = SheetComposer.BookletOrder(10).Select(s => (s.Left + 1, s.Right + 1)).ToArray();
        // 0 = halaman kosong (11 dan 12)
        Assert.Equal(new[] { (0, 1), (2, 0), (10, 3), (4, 9), (8, 5), (6, 7) }, o);
    }

    [Fact]
    public void Setiap_halaman_muncul_tepat_sekali_dan_urut_setelah_dilipat()
    {
        foreach (int n in new[] { 1, 2, 3, 4, 5, 7, 10, 16, 21 })
        {
            var order = SheetComposer.BookletOrder(n);
            var all = order.SelectMany(s => new[] { s.Left, s.Right }).Where(i => i >= 0).OrderBy(i => i);
            Assert.Equal(Enumerable.Range(0, n), all);
            Assert.Equal((n + 3) / 4 * 4 / 2, order.Count);
            // Simulasi lipat: tumpuk lembar, lipat, baca halaman demi halaman.
            Assert.Equal(Enumerable.Range(0, n), ReadFoldedBooklet(order).Where(i => i >= 0));
        }
    }

    /// <summary>
    /// Baca booklet setelah lembar ditumpuk (lembar 1 paling luar) dan dilipat:
    /// separuh kanan dari depan ke dalam, lalu separuh kiri dari dalam ke belakang.
    /// </summary>
    static IEnumerable<int> ReadFoldedBooklet(IReadOnlyList<(int Left, int Right)> order)
    {
        int sheets = order.Count / 2;
        var right = new List<int>();
        var left = new List<int>();
        for (int k = 0; k < sheets; k++)
        {
            var front = order[2 * k]; var back = order[2 * k + 1];
            right.Add(front.Right); right.Add(back.Left);   // halaman kanan lembar k: depan-kanan lalu (dibalik) belakang-kiri
        }
        for (int k = sheets - 1; k >= 0; k--)
        {
            var front = order[2 * k]; var back = order[2 * k + 1];
            left.Add(back.Right); left.Add(front.Left);
        }
        return right.Concat(left);
    }

    [Fact]
    public void Syarat_fase_3_booklet_A5_dari_10_halaman_di_kertas_A4()
    {
        var sides = SheetComposer.Compose(Pages(10), new PrintOptions { Layout = LayoutMode.Booklet, Paper = PaperSize.A4, Duplex = DuplexMode.ShortEdge });
        Assert.Equal(6, sides.Count);                                       // 3 lembar bolak-balik
        Assert.Equal(3, PageLayout.SheetsPerCopy(sides.Count, DuplexMode.ShortEdge));
        var first = sides[0].Items.Single();                                // halaman 12 kosong + halaman 1
        Assert.Equal(0, first.PageIndex);
        Assert.True(first.Placement.Y >= 148.5 - 1e-6, "halaman 1 di separuh kanan (bawah kertas tegak)");
        Assert.Equal(148.5 / 210, first.Placement.Scale, 4);               // A4 → A5
        Assert.Equal(90, first.Placement.Rotation);
    }
}

public class BookSplitTests
{
    static readonly SizeMm A3Landscape = new(420, 297);

    [Fact]
    public void Buku_terbuka_dipotong_kiri_dan_kanan()
    {
        var (l, r) = BookSplit.Halves(A3Landscape, 0);
        Assert.Equal(new PageRegion(105, 148.5, 210, 297), l);
        Assert.Equal(new PageRegion(315, 148.5, 210, 297), r);
    }

    [Fact]
    public void Scan_terbalik_kiri_kanan_ikut_tertukar() =>
        Assert.Equal(315, BookSplit.Halves(A3Landscape, 180).Left.CenterX, 6);

    [Fact]
    public void Scan_tegak_yang_diputar_90_dipotong_atas_bawah()
    {
        var portrait = new SizeMm(297, 420);
        var (l, r) = BookSplit.Halves(portrait, 90);
        Assert.Equal(315, l.CenterY, 6);   // bawah asli tampil di kiri
        Assert.Equal(105, r.CenterY, 6);
        Assert.Equal(297, l.Width, 6); Assert.Equal(210, l.Height, 6);
    }

    [Fact]
    public void Halaman_hasil_pisah_dicetak_A4_ukuran_asli()
    {
        var (l, _) = BookSplit.Halves(A3Landscape, 0);
        var side = SheetComposer.Compose(new[] { new PageInfo(A3Landscape, 0, Crop: l) }, new PrintOptions())[0];
        Assert.Equal(1.0, side.Items[0].Placement.Scale, 6);
        Assert.Equal(l, side.Items[0].Source);
    }
}

public class RepeatTests
{
    [Fact]
    public void Ulang_2x2_dan_3x3()
    {
        var p = new[] { new PageInfo(new SizeMm(210, 297), 0) };
        Assert.Equal(4, SheetComposer.Compose(p, new PrintOptions { Layout = LayoutMode.Repeat4 })[0].Items.Count);
        var nine = SheetComposer.Compose(p, new PrintOptions { Layout = LayoutMode.Repeat9 })[0].Items;
        Assert.Equal(9, nine.Count);
        Assert.All(nine, i => Assert.Equal(0, i.PageIndex));
        Assert.Equal(1.0 / 3, nine[0].Placement.Scale, 4);
    }

    [Fact]
    public void Ulang_otomatis_KTP_ukuran_asli_sebanyak_muat()
    {
        var ktp = new PageRegion(60, 50, 85.6, 53.98);
        var items = SheetComposer.Compose(new[] { new PageInfo(new SizeMm(210, 297), 0, Card: ktp) },
            new PrintOptions { Layout = LayoutMode.RepeatAuto })[0].Items;
        Assert.Equal(10, items.Count); // 2 kolom × 5 baris di A4
        Assert.All(items, i =>
        {
            Assert.Equal(1.0, i.Placement.Scale, 6);
            Assert.True(i.Placement.X >= 0 && i.Placement.Y >= 0 && i.Placement.X + i.Placement.Width <= 210 && i.Placement.Y + i.Placement.Height <= 297);
        });
        // tidak saling tumpuk
        for (int a = 0; a < items.Count; a++)
            for (int b = a + 1; b < items.Count; b++)
            {
                var p = items[a].Placement; var q = items[b].Placement;
                Assert.False(p.X < q.X + q.Width && q.X < p.X + p.Width && p.Y < q.Y + q.Height && q.Y < p.Y + p.Height);
            }
    }

    [Fact]
    public void Ulang_otomatis_mencoba_putar_90() =>
        Assert.Equal((2, 2, 90), SheetComposer.BestTiling(new SizeMm(140, 100), 0, PaperSize.A4)); // tegak: 1×2, diputar: 2×2

    [Fact]
    public void Halaman_lebih_besar_dari_kertas_tetap_dicetak_dipaskan()
    {
        var items = SheetComposer.Compose(new[] { new PageInfo(new SizeMm(297, 420), 0) }, new PrintOptions { Layout = LayoutMode.RepeatAuto })[0].Items;
        Assert.Single(items);
        Assert.True(items[0].Placement.Scale < 1);
    }
}

public class PageEffectsTests
{
    [Fact]
    public void Geser_memindahkan_isi_semua_sisi()
    {
        var sides = SheetComposer.Compose(new[] { new PageInfo(new SizeMm(210, 297), 0), new PageInfo(new SizeMm(210, 297), 0) },
            new PrintOptions { Effects = new PageEffects(ShiftX: 5, ShiftY: -3) });
        Assert.All(sides, s => { Assert.Equal(5, s.Items[0].Placement.X, 6); Assert.Equal(-3, s.Items[0].Placement.Y, 6); });
    }

    [Theory]
    [InlineData(DuplexMode.OneSided, GutterSide.Left, 10, 0, 10, 0)]
    [InlineData(DuplexMode.LongEdge, GutterSide.Left, 10, 0, -10, 0)]
    [InlineData(DuplexMode.ShortEdge, GutterSide.Left, 10, 0, 10, 0)]
    [InlineData(DuplexMode.ShortEdge, GutterSide.Top, 0, 10, 0, -10)]
    [InlineData(DuplexMode.LongEdge, GutterSide.Top, 0, 10, 0, 10)]
    public void Margin_jilid_pindah_ke_seberang_di_sisi_belakang(DuplexMode d, GutterSide side, double fx, double fy, double bx, double by)
    {
        var e = new PageEffects(Gutter: 10, GutterSide: side);
        Assert.Equal((fx, fy), e.SideOffset(0, d));
        Assert.Equal((bx, by), e.SideOffset(1, d));
    }

    [Fact]
    public void Hapus_tepi_menyisakan_bagian_tengah()
    {
        var (x, y, w, h) = new PageEffects(EraseTop: 10, EraseBottom: 5, EraseLeft: 7, EraseRight: 3).VisibleArea(new SizeMm(210, 297));
        Assert.Equal(-105 + 7, x, 6); Assert.Equal(-148.5 + 10, y, 6);
        Assert.Equal(200, w, 6); Assert.Equal(282, h, 6);
    }

    [Fact]
    public void Hapus_tepi_berlebihan_tidak_negatif()
    {
        var a = new PageEffects(EraseLeft: 50, EraseRight: 50).VisibleArea(new SizeMm(85.6, 54));
        Assert.Equal(0, a.W, 6);
    }

    [Fact]
    public void Nilai_aneh_dibatasi() =>
        Assert.Equal(PageEffects.MaxMm, new PageEffects(EraseTop: 999, ShiftX: double.NaN).Clamped().EraseTop);

    [Fact]
    public void Nega_posi_membalik_nada()
    {
        var lut = ImageProcessor.BuildLut(new ImageAdjustments(Type: OriginalType.Photo, Negative: true));
        Assert.Equal(255, lut[0]); Assert.Equal(0, lut[255]);
    }
}

public class JobSplitTests
{
    [Fact]
    public void SplitBook_mengganti_halaman_dengan_kiri_kanan()
    {
        using var t = new TempDir();
        var f = t.File("buku.pdf");
        TestPdf.Write(f, (210, 297), (420, 297));
        using var src = new PdfDocumentSource(f);
        var doc = new SourceDocument { OriginalPath = f, CachedPath = f, Source = src };
        var job = new Job();
        job.AddDocument(doc);
        Assert.False(BookSplit.LooksLikeOpenBook(job.Pages[0]));
        Assert.True(BookSplit.LooksLikeOpenBook(job.Pages[1]));
        Assert.True(job.SplitBook(job.Pages[1]));
        Assert.Equal(3, job.Pages.Count);
        Assert.Equal("kiri", job.Pages[1].CropName);
        Assert.Equal("kanan", job.Pages[2].CropName);
        Assert.Equal(210, job.Pages[2].EffectiveSize.Width, 1);
        Assert.Equal(297, job.Pages[2].EffectiveSize.Height, 1);
        Assert.False(job.SplitBook(job.Pages[2])); // potongan tidak dipotong lagi
    }
}
