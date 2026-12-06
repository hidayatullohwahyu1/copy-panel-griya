using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;

namespace CopyPanel.Core.Tests;

public class PageLayoutTests
{
    static readonly SizeMm A4 = new(210, 297);

    [Fact]
    public void A4_di_kertas_A4_tetap_100_persen_tanpa_geser()
    {
        var p = PageLayout.Compute(A4, 0, PaperSize.A4, ScaleMode.Auto, autoRotate: true);
        Assert.Equal(1.0, p.Scale, 6);
        Assert.Equal(0, p.Rotation);
        Assert.Equal(0, p.X, 6); Assert.Equal(0, p.Y, 6);
    }

    [Fact]
    public void Kartu_KTP_dicetak_ukuran_asli_di_tengah()
    {
        var p = PageLayout.Compute(new SizeMm(85.6, 54), 0, PaperSize.A4, ScaleMode.Auto, autoRotate: false);
        Assert.Equal(1.0, p.Scale, 6);
        Assert.Equal(85.6, p.Width, 6); Assert.Equal(54, p.Height, 6);
        Assert.Equal((210 - 85.6) / 2, p.X, 6);
        Assert.Equal((297 - 54) / 2.0, p.Y, 6);
    }

    [Fact]
    public void A3_di_A4_mode_auto_diperkecil_pas_kertas()
    {
        var p = PageLayout.Compute(new SizeMm(297, 420), 0, PaperSize.A4, ScaleMode.Auto, true);
        Assert.Equal(210.0 / 297.0, p.Scale, 4);
        Assert.True(p.Width <= 210 + 1e-6 && p.Height <= 297 + 1e-6);
    }

    [Fact]
    public void Scan_sedikit_lebih_besar_dari_A4_masih_dalam_toleransi()
    {
        var p = PageLayout.Compute(new SizeMm(211.5, 298.5), 0, PaperSize.A4, ScaleMode.Auto, true);
        Assert.Equal(1.0, p.Scale, 6);
    }

    [Fact]
    public void Halaman_mendatar_diputar_otomatis_ke_kertas_tegak()
    {
        var p = PageLayout.Compute(new SizeMm(297, 210), 0, PaperSize.A4, ScaleMode.Auto, autoRotate: true);
        Assert.Equal(90, p.Rotation);
        Assert.Equal(1.0, p.Scale, 6);
        Assert.Equal(210, p.Width, 6); Assert.Equal(297, p.Height, 6);
    }

    [Fact]
    public void Tanpa_putar_otomatis_halaman_mendatar_diperkecil()
    {
        var p = PageLayout.Compute(new SizeMm(297, 210), 0, PaperSize.A4, ScaleMode.Auto, autoRotate: false);
        Assert.Equal(0, p.Rotation);
        Assert.Equal(210.0 / 297.0, p.Scale, 4);
    }

    [Fact]
    public void Putar_manual_90_dihitung_lebih_dulu()
    {
        var p = PageLayout.Compute(new SizeMm(297, 210), 90, PaperSize.A4, ScaleMode.Auto, autoRotate: true);
        Assert.Equal(90, p.Rotation);
        Assert.Equal(1.0, p.Scale, 6);
    }

    [Fact]
    public void Mode_Actual_tidak_pernah_mengubah_skala()
    {
        var p = PageLayout.Compute(new SizeMm(297, 420), 0, PaperSize.A4, ScaleMode.Actual, true);
        Assert.Equal(1.0, p.Scale, 6);
        Assert.True(p.X < 0);
    }

    [Fact]
    public void Mode_Fit_memperbesar_halaman_kecil()
    {
        var p = PageLayout.Compute(new SizeMm(148, 210), 0, PaperSize.A4, ScaleMode.Fit, true);
        Assert.Equal(297.0 / 210.0, p.Scale, 4); // dibatasi tinggi kertas
    }

    [Fact]
    public void F4_di_A4_diperkecil()
    {
        var p = PageLayout.Compute(new SizeMm(215.9, 330.2), 0, PaperSize.A4, ScaleMode.Auto, true);
        Assert.True(p.Scale < 1);
        Assert.Equal(297, p.Height, 3);
    }

    [Theory]
    [InlineData(0, DuplexMode.OneSided, 0)]
    [InlineData(5, DuplexMode.OneSided, 5)]
    [InlineData(5, DuplexMode.LongEdge, 3)]
    [InlineData(4, DuplexMode.ShortEdge, 2)]
    [InlineData(1, DuplexMode.LongEdge, 1)]
    public void Jumlah_lembar(int pages, DuplexMode duplex, int sheets) =>
        Assert.Equal(sheets, PageLayout.SheetsPerCopy(pages, duplex));

    [Fact]
    public void Halaman_genap_di_sisi_belakang_saat_bolak_balik()
    {
        Assert.Equal((1, false), PageLayout.SheetOf(0, DuplexMode.LongEdge));
        Assert.Equal((1, true), PageLayout.SheetOf(1, DuplexMode.LongEdge));
        Assert.Equal((3, false), PageLayout.SheetOf(4, DuplexMode.LongEdge));
        Assert.Equal((2, false), PageLayout.SheetOf(1, DuplexMode.OneSided));
    }

    [Fact]
    public void Ukuran_FLSC_sesuai_folio_Canon()
    {
        Assert.Equal(215.9, PaperSize.Flsc.WidthMm, 1);
        Assert.Equal(330.2, PaperSize.Flsc.HeightMm, 1);
        Assert.Same(PaperSize.Flsc, PaperSize.FromKey("flsc"));
        Assert.Same(PaperSize.A4, PaperSize.FromKey("tidak-ada"));
    }
}
