using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;

namespace CopyPanel.Core.Tests;

public class SheetComposerTests
{
    static readonly SizeMm A4 = new(210, 297);
    static PageInfo[] Pages(int n, SizeMm? size = null) => Enumerable.Range(0, n).Select(_ => new PageInfo(size ?? A4, 0)).ToArray();
    static PrintOptions Opt(LayoutMode m, DuplexMode d = DuplexMode.OneSided) => new() { Layout = m, Duplex = d };

    [Fact]
    public void Normal_satu_halaman_per_sisi()
    {
        var sides = SheetComposer.Compose(Pages(3), Opt(LayoutMode.Normal));
        Assert.Equal(3, sides.Count);
        Assert.All(sides, s => Assert.Single(s.Items));
        Assert.Equal(1.0, sides[0].Items[0].Placement.Scale, 6);
    }

    [Theory]
    [InlineData(LayoutMode.TwoUp, 5, 3)]
    [InlineData(LayoutMode.FourUp, 5, 2)]
    [InlineData(LayoutMode.EightUp, 9, 2)]
    [InlineData(LayoutMode.IdCard, 3, 2)]
    public void Jumlah_sisi_mengikuti_halaman_per_sisi(LayoutMode m, int pages, int sides) =>
        Assert.Equal(sides, SheetComposer.Compose(Pages(pages), Opt(m)).Count);

    [Fact]
    public void Dua_on_1_di_A4_tegak_halaman_diputar_dan_atas_dulu()
    {
        var side = SheetComposer.Compose(Pages(2), Opt(LayoutMode.TwoUp))[0];
        var p1 = side.Items[0].Placement; var p2 = side.Items[1].Placement;
        Assert.Equal(90, p1.Rotation);
        Assert.Equal(148.5 / 210, p1.Scale, 4);       // A4 → A5 (setengah A4)
        Assert.True(p1.Y < p2.Y);                       // halaman 1 di atas = kiri saat dibaca mendatar
        Assert.True(p1.Y + p1.Height <= 148.5 + 1e-6);
    }

    [Fact]
    public void Empat_on_1_kiri_ke_kanan_atas_ke_bawah_tanpa_putar()
    {
        var items = SheetComposer.Compose(Pages(4), Opt(LayoutMode.FourUp))[0].Items;
        Assert.All(items, i => Assert.Equal(0, i.Placement.Rotation));
        Assert.Equal(0.5, items[0].Placement.Scale, 4);
        var c = items.Select(i => (Col: i.Placement.CenterX > 105 ? 1 : 0, Row: i.Placement.CenterY > 148.5 ? 1 : 0)).ToArray();
        Assert.Equal(new[] { (0, 0), (1, 0), (0, 1), (1, 1) }, c);
    }

    [Fact]
    public void Delapan_on_1_urut_kolom_kanan_dulu_dari_atas()
    {
        var cells = SheetComposer.NUpCells(PaperSize.A4, 8);
        Assert.Equal(8, cells.Count);
        Assert.Equal(105, cells[0].X, 6); Assert.Equal(0, cells[0].Y, 6);
        Assert.Equal(105, cells[3].X, 6); Assert.Equal(222.75, cells[3].Y, 6);
        Assert.Equal(0, cells[4].X, 6); Assert.Equal(0, cells[4].Y, 6);
        Assert.All(cells, c => { Assert.Equal(105, c.W, 6); Assert.Equal(74.25, c.H, 6); });
    }

    [Fact]
    public void Halaman_N_on_1_tidak_keluar_dari_kotaknya()
    {
        foreach (var m in new[] { LayoutMode.TwoUp, LayoutMode.FourUp, LayoutMode.EightUp })
        foreach (var size in new[] { A4, new SizeMm(297, 210), new SizeMm(215.9, 330.2) })
        {
            var cells = SheetComposer.NUpCells(PaperSize.A4, m.PagesPerSide());
            var items = SheetComposer.Compose(Pages(m.PagesPerSide(), size), Opt(m))[0].Items;
            for (int k = 0; k < items.Count; k++)
            {
                var p = items[k].Placement; var c = cells[k];
                Assert.True(p.X >= c.X - 1e-6 && p.Y >= c.Y - 1e-6 && p.X + p.Width <= c.X + c.W + 1e-6 && p.Y + p.Height <= c.Y + c.H + 1e-6,
                    $"{m} {size} halaman {k} keluar kotak");
            }
        }
    }

    // ───── Copy ID Card (syarat selesai Fase 2: 85,6 × 54 mm ±1 mm, depan-belakang 1 lembar A4) ─────

    static PageRegion KtpOnGlass(double cx, double cy, double angle = 0) => new(cx, cy, 85.6, 53.98, angle);

    [Fact]
    public void ID_card_depan_atas_belakang_bawah_ukuran_asli_satu_lembar()
    {
        var pages = new[] { new PageInfo(A4, 0, KtpOnGlass(60, 45)), new PageInfo(A4, 0, KtpOnGlass(150, 200, 3)) };
        var sides = SheetComposer.Compose(pages, Opt(LayoutMode.IdCard));
        Assert.Single(sides);
        var front = sides[0].Items[0].Placement; var back = sides[0].Items[1].Placement;
        Assert.Equal(1.0, front.Scale, 6); Assert.Equal(1.0, back.Scale, 6);
        Assert.InRange(front.Width, 84.6, 86.6); Assert.InRange(front.Height, 53, 55);
        Assert.InRange(back.Width, 84.6, 86.6); Assert.InRange(back.Height, 53, 55);
        Assert.True(front.Y + front.Height <= 148.5 && back.Y >= 148.5, "depan di setengah atas, belakang di setengah bawah");
        Assert.Equal(105, front.CenterX, 3);
        Assert.Equal(74.25, front.CenterY, 3);
        Assert.Equal(3, sides[0].Items[1].Source.Angle, 6); // kemiringan diluruskan saat render
    }

    [Fact]
    public void ID_card_kartu_tegak_diputar_jadi_mendatar()
    {
        var pages = new[] { new PageInfo(A4, 0, new PageRegion(50, 60, 53.98, 85.6)) };
        var p = SheetComposer.Compose(pages, Opt(LayoutMode.IdCard))[0].Items[0].Placement;
        Assert.Equal(90, p.Rotation);
        Assert.Equal(85.6, p.Width, 3);
    }

    [Fact]
    public void ID_card_tanpa_deteksi_memakai_halaman_penuh_diperkecil()
    {
        var p = SheetComposer.Compose(Pages(1), Opt(LayoutMode.IdCard))[0].Items[0].Placement;
        Assert.True(p.Height <= 148.5 + 1e-6);
    }

    [Fact]
    public void ID_card_dari_scan_seukuran_kartu_tetap_100_persen()
    {
        var p = SheetComposer.Compose(Pages(1, new SizeMm(85.6, 53.98)), Opt(LayoutMode.IdCard))[0].Items[0].Placement;
        Assert.Equal(1.0, p.Scale, 6);
    }

    [Fact]
    public void Sisi_halaman_ditemukan_untuk_pratinjau()
    {
        var sides = SheetComposer.Compose(Pages(9), Opt(LayoutMode.FourUp));
        Assert.Equal(0, SheetComposer.SideOfPage(sides, 3));
        Assert.Equal(1, SheetComposer.SideOfPage(sides, 4));
        Assert.Equal(2, SheetComposer.SideOfPage(sides, 8));
        Assert.Equal(-1, SheetComposer.SideOfPage(sides, 9));
    }

    [Fact]
    public void Snap_KTP_hanya_bila_hampir_sama()
    {
        Assert.Equal(85.6, new PageRegion(0, 0, 87, 55).SnapToIdCard().Width, 6);
        Assert.Equal(53.98, new PageRegion(0, 0, 55, 87).SnapToIdCard().Width, 6);
        Assert.Equal(100, new PageRegion(0, 0, 100, 60).SnapToIdCard().Width, 6);
    }

    [Fact]
    public void Ringkasan_N_on_1_dan_laci()
    {
        var o = new PrintOptions { Layout = LayoutMode.FourUp, Copies = 2, Source = PaperSource.Drawer2 };
        var s = CopyPanel.Core.Printing.PrintPlan.Summary(8, 2, o);
        Assert.Contains("4 on 1", s);
        Assert.Contains("2 lembar × 2 rangkap = 4 lembar", s);
        Assert.Contains("Laci 2", s);
    }
}
