using CopyPanel.Core.Models;
using CopyPanel.Core.Printing;
using CopyPanel.Core.Rendering;

namespace CopyPanel.Core.Tests;

public class ImageProcessorTests
{
    static RasterImage Gray(int w, int h, Func<int, int, byte> f, double dpi = 100)
    {
        var px = new byte[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f(x, y);
        return new RasterImage(w, h, RasterFormat.Gray8, px, dpi);
    }

    [Fact]
    public void Foto_normal_tidak_mengubah_gambar()
    {
        var img = Gray(4, 4, (x, y) => (byte)(x * 60));
        Assert.Same(img, ImageProcessor.Apply(img, new ImageAdjustments(Type: OriginalType.Photo)));
    }

    [Fact]
    public void Lebih_pekat_menggelapkan_lebih_terang_mencerahkan()
    {
        var dark = ImageProcessor.BuildLut(new ImageAdjustments(Density: 3, Type: OriginalType.Photo));
        var light = ImageProcessor.BuildLut(new ImageAdjustments(Density: -3, Type: OriginalType.Photo));
        Assert.True(dark[128] < 128 && light[128] > 128);
        Assert.Equal(0, dark[0]); Assert.Equal(255, dark[255]); Assert.Equal(255, light[255]);
    }

    [Fact]
    public void Teks_latar_abu_jadi_putih_huruf_jadi_hitam()
    {
        var lut = ImageProcessor.BuildLut(new ImageAdjustments(Type: OriginalType.Text));
        Assert.Equal(255, lut[215]);
        Assert.Equal(0, lut[45]);
    }

    [Fact]
    public void Teks_foto_membersihkan_latar_hampir_putih()
    {
        var lut = ImageProcessor.BuildLut(ImageAdjustments.None);
        Assert.Equal(255, lut[242]);
        Assert.InRange(lut[100], 100, 115);
    }

    [Fact]
    public void Nilai_di_luar_batas_dipotong() =>
        Assert.Equal(ImageAdjustments.MaxDensity, new ImageAdjustments(Density: 99).Clamped().Density);

    [Fact]
    public void Ketajaman_menambah_kontras_tepi_dan_negatif_menghaluskan()
    {
        var edge = Gray(10, 3, (x, y) => (byte)(x < 5 ? 60 : 200));
        var sharp = ImageProcessor.Apply(edge, new ImageAdjustments(Sharpness: 3, Type: OriginalType.Photo));
        var soft = ImageProcessor.Apply(edge, new ImageAdjustments(Sharpness: -3, Type: OriginalType.Photo));
        Assert.True(sharp.Pixels[1 * 10 + 4] < 60 && sharp.Pixels[1 * 10 + 5] > 200);
        Assert.True(soft.Pixels[1 * 10 + 4] > 60 && soft.Pixels[1 * 10 + 5] < 200);
        Assert.Equal(60, edge.Pixels[14]); // asli tidak diubah
    }

    [Fact]
    public void Gambar_warna_alpha_tidak_berubah()
    {
        var px = new byte[] { 100, 100, 100, 77 };
        var img = new RasterImage(1, 1, RasterFormat.Bgra32, px, 100);
        var r = ImageProcessor.Apply(img, new ImageAdjustments(Density: 4));
        Assert.Equal(77, r.Pixels[3]);
        Assert.True(r.Pixels[0] < 100);
    }
}

public class CardDetectorTests
{
    /// <summary>Scan kaca A4 tiruan: latar putih, kartu abu-abu (dengan "tulisan" putih) di posisi & sudut tertentu.</summary>
    static RasterImage ScanWithCard(double cxMm, double cyMm, double wMm, double hMm, double angleDeg, double dpi = 75)
    {
        int w = (int)(210 / 25.4 * dpi), h = (int)(297 / 25.4 * dpi);
        var px = new byte[w * h];
        double a = angleDeg * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a), k = 25.4 / dpi;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double mx = (x + 0.5) * k - cxMm, my = (y + 0.5) * k - cyMm;
                double u = mx * cos + my * sin, v = -mx * sin + my * cos;
                bool inside = Math.Abs(u) <= wMm / 2 && Math.Abs(v) <= hMm / 2;
                bool text = inside && Math.Abs(v - 5) < 1.2 && u > -30 && u < 20;
                px[y * w + x] = (byte)(!inside ? 248 : text ? 250 : 165);
            }
        return new RasterImage(w, h, RasterFormat.Gray8, px, dpi);
    }

    [Theory]
    [InlineData(70, 50, 0)]
    [InlineData(120, 210, 7)]
    [InlineData(100, 140, -12)]
    public void KTP_terdeteksi_ukuran_asli_toleransi_1mm(double cx, double cy, double angle)
    {
        var r = CardDetector.Detect(ScanWithCard(cx, cy, 85.6, 53.98, angle));
        Assert.NotNull(r);
        Assert.InRange(r!.Value.Width, 84.6, 86.6);
        Assert.InRange(r.Value.Height, 52.98, 54.98);
        Assert.InRange(r.Value.CenterX, cx - 1.5, cx + 1.5);
        Assert.InRange(r.Value.CenterY, cy - 1.5, cy + 1.5);
        Assert.InRange(r.Value.Angle, angle - 1.5, angle + 1.5);
    }

    [Fact]
    public void KTP_dari_PDF_scan_A4_terdeteksi_lewat_PDFium()
    {
        using var t = new TempDir();
        var f = t.File("ktp.pdf");
        CopyPanel.Core.Infrastructure.SamplePdf.WriteCardScan(f, 80, 60, 5);
        using var src = new PdfDocumentSource(f);
        var r = CardDetector.DetectOnPage(src, 0);
        Assert.NotNull(r);
        Assert.Equal(85.6, r!.Value.Width, 1);
        Assert.InRange(r.Value.CenterX, 78.5, 81.5);
        Assert.InRange(r.Value.CenterY, 58.5, 61.5);
        Assert.InRange(r.Value.Angle, 3.5, 6.5);
    }

    [Fact]
    public void Kaca_kosong_tidak_ada_kartu()
    {
        int w = 200, h = 280;
        var px = Enumerable.Repeat((byte)250, w * h).ToArray();
        Assert.Null(CardDetector.Detect(new RasterImage(w, h, RasterFormat.Gray8, px, 25.4)));
    }

    [Fact]
    public void Benda_lebih_besar_dari_kartu_tidak_dianggap_kartu() =>
        Assert.Null(CardDetector.Detect(ScanWithCard(105, 148, 180, 250, 0)));
}

public class PaperSourceTests
{
    const string Caps = """
        <psf:PrintCapabilities version="1" xmlns:psf="http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework"
            xmlns:psk="http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords"
            xmlns:ns0000="http://www.canon.com/ns/printschema/oip/v200">
          <psf:Feature name="psk:PageInputBin">
            <psf:Option name="psk:AutoSelect" constrained="psk:None"/>
            <psf:Option name="psk:Manual" constrained="psk:None"><psf:Property name="psk:DisplayName"><psf:Value>Multi-purpose Tray</psf:Value></psf:Property></psf:Option>
            <psf:Option name="ns0000:Cassette1" constrained="psk:None"/>
            <psf:Option name="ns0000:Cassette2" constrained="psk:None"/>
            <psf:Option name="ns0000:Cassette3" constrained="psk:None"/>
            <psf:Option name="ns0000:Cassette4" constrained="psk:None"/>
          </psf:Feature>
        </psf:PrintCapabilities>
        """;

    const string Ticket = """
        <psf:PrintTicket version="1" xmlns:psf="http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework"
            xmlns:psk="http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords">
          <psf:Feature name="psk:PageInputBin"><psf:Option name="psk:AutoSelect"/></psf:Feature>
        </psf:PrintTicket>
        """;

    [Fact]
    public void Semua_laci_Canon_dikenali()
    {
        foreach (var s in PaperSource.All)
            Assert.NotNull(PrintSchema.CopyOptionFromCapabilities(Ticket, Caps, "PageInputBin", s.DriverOption));
    }

    [Fact]
    public void Daftar_laci_dibaca_tanpa_prefix() =>
        Assert.Equal(new[] { "AutoSelect", "Manual", "Cassette1", "Cassette2", "Cassette3", "Cassette4" },
            PrintSchema.FeatureOptionLocalNames(Caps, "PageInputBin"));

    [Fact]
    public void Laci_2_ditulis_ke_tiket()
    {
        var t = PrintSchema.CopyOptionFromCapabilities(Ticket, Caps, "PageInputBin", PaperSource.Drawer2.DriverOption)!;
        Assert.Equal("Cassette2", PrintSchema.GetOptionLocalName(t, "PageInputBin"));
        Assert.DoesNotContain("AutoSelect", t);
    }

    [Fact]
    public void Baki_manual_memakai_psk_Manual()
    {
        var t = PrintSchema.CopyOptionFromCapabilities(Ticket, Caps, "PageInputBin", PaperSource.Bypass.DriverOption)!;
        Assert.Equal("Manual", PrintSchema.GetOption(t, "PageInputBin"));
    }

    [Fact]
    public void Kunci_tidak_dikenal_jadi_otomatis() => Assert.Equal(PaperSource.Auto, PaperSource.FromKey("xyz"));
}
