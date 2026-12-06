using CopyPanel.Core.Infrastructure;
using CopyPanel.Core.Input;
using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.Core.Tests;

public class JobAndImportTests
{
    static SourceDocument Doc(TempDir t, int pages)
    {
        var f = t.File($"doc{Guid.NewGuid():N}.pdf");
        TestPdf.Write(f, Enumerable.Repeat((210.0, 297.0), pages).ToArray());
        var imp = new DocumentImporter(new[] { new PdfDocumentSourceFactory() }, Path.Combine(t.Path, "cache"));
        return imp.Import(f, false);
    }

    [Fact]
    public void Pdf_dibaca_jumlah_dan_ukuran_halaman_dalam_mm()
    {
        using var t = new TempDir();
        var f = t.File("a.pdf");
        TestPdf.Write(f, (210, 297), (297, 210), (85.6, 54));
        using var src = new PdfDocumentSource(f);
        Assert.Equal(3, src.PageCount);
        Assert.Equal(210, src.GetPageSize(0).Width, 0);
        Assert.Equal(297, src.GetPageSize(0).Height, 0);
        Assert.True(src.GetPageSize(1).IsLandscape);
        Assert.Equal(85.6, src.GetPageSize(2).Width, 0);
    }

    [Fact]
    public void Pdf_dirender_sesuai_dpi_dan_abu_abu()
    {
        using var t = new TempDir();
        var f = t.File("a.pdf");
        TestPdf.Write(f, (210, 297));
        using var src = new PdfDocumentSource(f);
        var img = src.Render(0, 100, grayscale: true);
        Assert.Equal(RasterFormat.Gray8, img.Format);
        Assert.InRange(img.Width, 825, 829);
        Assert.InRange(img.Height, 1167, 1171);
        Assert.True(img.Pixels[10 * img.Stride + 10] < 50);                       // kotak hitam di kiri-atas
        Assert.True(img.Pixels[(img.Height - 10) * img.Stride + img.Width - 10] > 240); // sisanya putih
    }

    [Fact]
    public void Dpi_dibatasi_untuk_halaman_raksasa()
    {
        double dpi = PdfDocumentSource.LimitDpi(new SizeMm(841, 1189), 600); // A0
        Assert.True(dpi < 600);
    }

    [Fact]
    public void Import_menyalin_ke_cache_dan_file_asli_utuh()
    {
        using var t = new TempDir();
        var f = t.File("scan.pdf");
        TestPdf.Write(f, (210, 297), (210, 297));
        var before = File.ReadAllBytes(f);
        var imp = new DocumentImporter(new[] { new PdfDocumentSourceFactory() }, Path.Combine(t.Path, "cache"));
        var doc = imp.Import(f, fromHotFolder: true);
        Assert.Equal(2, doc.PageCount);
        Assert.NotEqual(f, doc.CachedPath);
        Assert.True(File.Exists(doc.CachedPath));
        Assert.Equal(before, File.ReadAllBytes(f));
        // file asli tidak terkunci: bisa dihapus
        File.Delete(f);
        Assert.False(File.Exists(f));
    }

    [Fact]
    public void Pdf_rusak_menghasilkan_exception_bukan_crash_dan_cache_dibersihkan()
    {
        using var t = new TempDir();
        var f = t.File("rusak.pdf");
        File.WriteAllText(f, "bukan pdf");
        var cache = Path.Combine(t.Path, "cache");
        var imp = new DocumentImporter(new[] { new PdfDocumentSourceFactory() }, cache);
        Assert.ThrowsAny<Exception>(() => imp.Import(f, false));
        Assert.Empty(Directory.GetFiles(cache));
    }

    [Fact]
    public void Jenis_file_tidak_didukung_ditolak()
    {
        using var t = new TempDir();
        var f = t.File("a.docx"); File.WriteAllText(f, "x");
        var imp = new DocumentImporter(new[] { new PdfDocumentSourceFactory() }, Path.Combine(t.Path, "cache"));
        Assert.False(imp.CanImport(f));
        Assert.Throws<NotSupportedException>(() => imp.Import(f, false));
    }

    [Fact]
    public void Job_build_gabung_urut_ulang_dan_hapus()
    {
        using var t = new TempDir();
        var a = Doc(t, 2); var b = Doc(t, 3);
        var job = new Job();
        job.AddDocument(a); job.AddDocument(b);
        Assert.Equal(5, job.Pages.Count);

        var last = job.Pages[4];
        Assert.True(job.Move(last, 0));
        Assert.Same(last, job.Pages[0]);
        Assert.False(job.Move(last, -10)); // sudah di depan
        Assert.True(job.Move(last, 99));   // dibatasi ke akhir
        Assert.Same(last, job.Pages[^1]);

        job.RemoveDocument(a);
        Assert.Equal(3, job.Pages.Count);
        Assert.All(job.Pages, p => Assert.Same(b, p.Document));
        Assert.Single(job.Documents);
    }

    [Fact]
    public void Putar_halaman_berputar_90_sampai_kembali_0()
    {
        using var t = new TempDir();
        var p = new JobPage(Doc(t, 1), 0);
        for (int i = 1; i <= 4; i++) p.RotateClockwise();
        Assert.Equal(0, p.Rotation);
        Assert.Equal(270, JobPage.NormalizeRotation(-90));
    }

    [Fact]
    public void Pengaturan_tersimpan_dan_terbaca_ulang()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.File("s.json"));
        var s = store.Load();
        s.HotFolder = @"D:\Scan"; s.RenderDpi = 9999; s.DefaultPaper = "FLSC";
        store.Save(s);
        var r = store.Load();
        Assert.Equal(@"D:\Scan", r.HotFolder);
        Assert.Equal(600, r.RenderDpi); // dibatasi
        Assert.Equal("FLSC", r.DefaultPaper);
    }

    [Fact]
    public void Pengaturan_rusak_kembali_ke_bawaan()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("s.json"), "{rusak");
        var s = new SettingsStore(t.File("s.json")).Load();
        Assert.Equal(300, s.RenderDpi);
    }
}
