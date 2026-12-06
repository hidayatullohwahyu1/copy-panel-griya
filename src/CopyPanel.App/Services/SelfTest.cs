using System.IO;
using System.Text;
using CopyPanel.Core.Infrastructure;
using CopyPanel.Core.Input;
using CopyPanel.Core.Models;
using CopyPanel.Core.Rendering;

namespace CopyPanel.App.Services;

/// <summary>
/// Uji tanpa mencetak: CopyPanel.exe --selftest &lt;folder&gt;.
/// Membuat PDF uji, memasukkannya lewat hot folder, menyusun job, menulis XPS, dan memvalidasi PrintTicket ke printer Canon.
/// </summary>
public static class SelfTest
{
    public static async Task<int> RunAsync(string dir)
    {
        var log = new StringBuilder();
        int fails = 0;
        void Ok(bool cond, string what) { log.AppendLine((cond ? "OK   " : "GAGAL ") + what); if (!cond) fails++; }
        try
        {
            Directory.CreateDirectory(dir);
            var hot = Path.Combine(dir, "ScanIn");
            if (Directory.Exists(hot)) Directory.Delete(hot, true);
            var importer = new DocumentImporter(new IDocumentSourceFactory[] { new PdfDocumentSourceFactory(), new ImageDocumentSourceFactory() }, Path.Combine(dir, "cache"));

            // 1) Hot folder: file baru muncul ≤ 5 detik
            using var watcher = new HotFolderWatcher();
            var got = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            watcher.FileReady += p => got.TrySetResult(p);
            watcher.Start(hot);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            SamplePdf.Write(Path.Combine(hot, "scan_0001.pdf"), (210, 297), (297, 210), (210, 297));
            var first = await Task.WhenAny(got.Task, Task.Delay(8000));
            Ok(first == got.Task, $"Hot folder mendeteksi scan dalam {sw.Elapsed.TotalSeconds:0.0} dtk (syarat ≤ 5)");
            Ok(sw.Elapsed.TotalSeconds <= 5, "Waktu deteksi ≤ 5 detik");

            // 2) Impor + job build
            var doc = importer.Import(Path.Combine(hot, "scan_0001.pdf"), true);
            var job = new Job();
            job.AddDocument(doc);
            job.Move(job.Pages[2], 0);
            Ok(job.Pages.Count == 3 && job.Pages[0].PageIndex == 2, "Job Build: 3 halaman, urutan bisa diubah");

            // 3) Tulis XPS (jalur cetak yang sama, tanpa printer)
            var ps = new PrintService();
            var xps = Path.Combine(dir, "uji.xps");
            var opt = new PrintOptions { Paper = PaperSize.A4, Duplex = DuplexMode.LongEdge, Copies = 2 };
            await ps.WriteXpsAsync(job.Pages.ToList(), opt, xps);
            using (var x = new System.Windows.Xps.Packaging.XpsDocument(xps, FileAccess.Read))
            {
                var seq = x.GetFixedDocumentSequence();
                int pages = seq.DocumentPaginator.PageCount;
                var size = seq.DocumentPaginator.GetPage(0).Size;
                Ok(pages == 3, $"XPS berisi {pages} halaman");
                Ok(Math.Abs(size.Width / 96 * 25.4 - 210) < 0.5 && Math.Abs(size.Height / 96 * 25.4 - 297) < 0.5,
                    $"Ukuran halaman XPS {size.Width / 96 * 25.4:0.0} × {size.Height / 96 * 25.4:0.0} mm");
            }

            // 3b) Fase 2 — Copy ID Card: 2 scan A4 (KTP miring di kaca) → 1 lembar A4, kartu 85,6 × 54 mm ±1 mm
            SamplePdf.WriteCardScan(Path.Combine(dir, "ktp_depan.pdf"), 70, 55, 4);
            SamplePdf.WriteCardScan(Path.Combine(dir, "ktp_belakang.pdf"), 140, 230, -6);
            var idJob = new Job();
            idJob.AddDocument(importer.Import(Path.Combine(dir, "ktp_depan.pdf"), false));
            idJob.AddDocument(importer.Import(Path.Combine(dir, "ktp_belakang.pdf"), false));
            foreach (var p in idJob.Pages) { p.Card = CardDetector.DetectOnPage(p.Document.Source, p.PageIndex); p.CardChecked = true; }
            var idOpt = new PrintOptions { Paper = PaperSize.A4, Layout = LayoutMode.IdCard };
            var idSides = CopyPanel.Core.Layout.SheetComposer.Compose(idJob.Pages.ToList(), idOpt);
            Ok(idSides.Count == 1 && idSides[0].Items.Count == 2, "ID card: depan & belakang dalam 1 sisi");
            foreach (var it in idSides[0].Items)
            {
                var pl = it.Placement;
                Ok(Math.Abs(pl.Width - 85.6) <= 1 && Math.Abs(pl.Height - 53.98) <= 1,
                    $"ID card hal {it.PageIndex + 1}: {pl.Width:0.00} × {pl.Height:0.00} mm, kemiringan {it.Source.Angle:0.0}° diluruskan");
            }
            Ok(IdCardPixelsOk(idJob.Pages.ToList(), idSides[0], idOpt, Path.Combine(dir, "uji_idcard.png")),
                "ID card: sudut kartu terisi penuh & tepi luar putih (potong + luruskan benar)");
            var idXps = Path.Combine(dir, "uji_idcard.xps");
            await ps.WriteXpsAsync(idJob.Pages.ToList(), idOpt, idXps);
            using (var x = new System.Windows.Xps.Packaging.XpsDocument(idXps, FileAccess.Read))
                Ok(x.GetFixedDocumentSequence().DocumentPaginator.PageCount == 1, "XPS ID card = 1 halaman A4");

            // 3c) N on 1: 5 halaman 4 on 1 = 2 sisi, dengan olah gambar
            var nupXps = Path.Combine(dir, "uji_4on1.xps");
            var fiveJob = new Job();
            SamplePdf.Write(Path.Combine(dir, "lima.pdf"), (210, 297), (210, 297), (297, 210), (215.9, 330.2), (148, 210));
            fiveJob.AddDocument(importer.Import(Path.Combine(dir, "lima.pdf"), false));
            await ps.WriteXpsAsync(fiveJob.Pages.ToList(), new PrintOptions { Layout = LayoutMode.FourUp, Adjust = new ImageAdjustments(2, 1, OriginalType.Text) }, nupXps);
            using (var x = new System.Windows.Xps.Packaging.XpsDocument(nupXps, FileAccess.Read))
                Ok(x.GetFixedDocumentSequence().DocumentPaginator.PageCount == 2, "XPS 4 on 1 (5 halaman) = 2 sisi");

            // 3d) Fase 3 — Booklet: 10 halaman → booklet A5 di A4, 12 halaman (2 kosong), 3 lembar bolak-balik tepi pendek
            SamplePdf.Write(Path.Combine(dir, "sepuluh.pdf"), Enumerable.Repeat((210.0, 297.0), 10).ToArray());
            var tenJob = new Job();
            tenJob.AddDocument(importer.Import(Path.Combine(dir, "sepuluh.pdf"), false));
            var bookOpt = new PrintOptions { Paper = PaperSize.A4, Layout = LayoutMode.Booklet, Duplex = DuplexMode.ShortEdge };
            var bookSides = CopyPanel.Core.Layout.SheetComposer.Compose(tenJob.Pages.ToList(), bookOpt);
            var order = string.Join(" ", CopyPanel.Core.Layout.SheetComposer.BookletOrder(10).Select(s => $"({(s.Left < 0 ? "-" : (s.Left + 1).ToString())},{(s.Right < 0 ? "-" : (s.Right + 1).ToString())})"));
            Ok(bookSides.Count == 6, $"Booklet 10 hal = 6 sisi / 3 lembar; urutan sisi {order}");
            var bookXps = Path.Combine(dir, "uji_booklet.xps");
            await ps.WriteXpsAsync(tenJob.Pages.ToList(), bookOpt, bookXps);
            using (var x = new System.Windows.Xps.Packaging.XpsDocument(bookXps, FileAccess.Read))
                Ok(x.GetFixedDocumentSequence().DocumentPaginator.PageCount == 6, "XPS booklet = 6 halaman");
            SavePng(tenJob.Pages.ToList(), bookSides[2], bookOpt, Path.Combine(dir, "uji_booklet_sisi3.png"));

            // 3e) Book → 2 Pages: scan A3 mendatar → 2 halaman A4 ukuran asli
            SamplePdf.Write(Path.Combine(dir, "buku.pdf"), (420, 297));
            var bookScan = new Job();
            bookScan.AddDocument(importer.Import(Path.Combine(dir, "buku.pdf"), false));
            Ok(bookScan.SplitBook(bookScan.Pages[0]) && bookScan.Pages.Count == 2, "Buku → 2 hal: 1 scan A3 jadi 2 halaman");
            var splitSides = CopyPanel.Core.Layout.SheetComposer.Compose(bookScan.Pages.ToList(), new PrintOptions());
            Ok(splitSides.All(s => Math.Abs(s.Items[0].Placement.Scale - 1) < 0.01), "Halaman hasil pisah dicetak A4 100%");

            // 3f) Ulang otomatis KTP + efek (hapus tepi, geser, cermin, negatif)
            var repOpt = new PrintOptions { Layout = LayoutMode.RepeatAuto };
            var repSides = CopyPanel.Core.Layout.SheetComposer.Compose(idJob.Pages.Take(1).ToList(), repOpt);
            Ok(repSides[0].Items.Count == 10, $"Ulang otomatis KTP: {repSides[0].Items.Count} kartu ukuran asli di A4");
            SavePng(idJob.Pages.Take(1).ToList(), repSides[0], repOpt, Path.Combine(dir, "uji_ulang_ktp.png"));
            var fxOpt = new PrintOptions
            {
                Effects = new PageEffects(EraseTop: 20, EraseLeft: 20, ShiftX: 10, Mirror: true),
                Adjust = new ImageAdjustments(Negative: true),
            };
            var fxSides = CopyPanel.Core.Layout.SheetComposer.Compose(job.Pages.Take(1).ToList(), fxOpt);
            SavePng(job.Pages.Take(1).ToList(), fxSides[0], fxOpt, Path.Combine(dir, "uji_efek.png"));
            Ok(Math.Abs(fxSides[0].Items[0].Placement.X - 10) < 0.1, $"Geser 10 mm diterapkan (X = {fxSides[0].Items[0].Placement.X:0.00} mm)");

            // 4) Printer Canon: validasi PrintTicket tanpa mencetak
            var printers = ps.GetPrinterNames();
            log.AppendLine("Printer: " + string.Join(" | ", printers));
            var canon = printers.FirstOrDefault(p => p.Contains("4235"));
            if (canon != null)
            {
                foreach (var paper in new[] { PaperSize.A4, PaperSize.Flsc })
                foreach (var dup in new[] { DuplexMode.OneSided, DuplexMode.LongEdge, DuplexMode.ShortEdge })
                {
                    var t = await ps.DescribeTicketAsync(new PrintOptions { PrinterName = canon, Paper = paper, Duplex = dup, Copies = 3 });
                    log.AppendLine($"     {paper.Key,-4} {dup,-9} → {t}");
                }
                foreach (var src in PaperSource.All)
                {
                    try
                    {
                        var t = await ps.DescribeTicketAsync(new PrintOptions { PrinterName = canon, Paper = PaperSize.A4, Source = src });
                        Ok(t.Contains("laci=" + src.DriverOption), $"Sumber kertas {src.Name} diterima driver → {t}");
                    }
                    catch (Exception ex) { Ok(false, $"Sumber kertas {src.Name}: {ex.Message}"); }
                }
                var caps = await ps.GetCapabilitiesAsync(canon);
                Ok(caps.MissingSources.Count == 0, "Driver Canon punya laci 1–4 dan baki manual (kosong = " + string.Join(",", caps.MissingSources.Select(s => s.Name)) + ")");
                Ok(caps.Duplex, "Driver Canon mendukung bolak-balik");
                Ok(!caps.MissingPapers.Contains("A4") && !caps.MissingPapers.Contains("FLSC"), "Driver Canon punya ukuran A4 dan FLSC (kosong = " + string.Join(",", caps.MissingPapers) + ")");
                var st = await ps.CheckStatusAsync(canon);
                log.AppendLine("     Status printer: " + (st.Count == 0 ? "siap" : string.Join("; ", st)));
            }
            else log.AppendLine("LEWAT printer Canon tidak ditemukan");
            watcher.Stop();
        }
        catch (Exception ex) { log.AppendLine("GAGAL exception: " + ex); fails++; }
        log.AppendLine(fails == 0 ? "SEMUA LOLOS" : $"{fails} GAGAL");
        File.WriteAllText(Path.Combine(dir, "selftest.txt"), log.ToString());
        return fails == 0 ? 0 : 1;
    }

    static void SavePng(IReadOnlyList<JobPage> pages, CopyPanel.Core.Layout.SheetSide side, PrintOptions o, string png) =>
        RenderSide(pages, side, o, png, 3);

    /// <summary>Render satu sisi ke PNG (<paramref name="pxPerMm"/> piksel per mm), kembalikan pikselnya (BGRA).</summary>
    static (byte[] Px, int W, int H) RenderSide(IReadOnlyList<JobPage> pages, CopyPanel.Core.Layout.SheetSide side, PrintOptions o, string png, double pxPerMm)
    {
        var drawing = SheetRenderer.RenderSide(pages, side, o, 150, whitePaper: true);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new System.Windows.Media.ScaleTransform(pxPerMm / SheetRenderer.DipPerMm, pxPerMm / SheetRenderer.DipPerMm));
            dc.DrawDrawing(drawing);
        }
        int w = (int)(o.Paper.WidthMm * pxPerMm), h = (int)(o.Paper.HeightMm * pxPerMm);
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(visual);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using (var f = File.Create(png)) enc.Save(f);
        var px = new byte[w * h * 4];
        rtb.CopyPixels(px, w * 4, 0);
        return (px, w, h);
    }

    /// <summary>Render sisi ID card (4 px/mm), cek titik 1,5 mm di dalam tiap sudut kartu = abu-abu dan 1,5 mm di luar = putih.</summary>
    static bool IdCardPixelsOk(IReadOnlyList<JobPage> pages, CopyPanel.Core.Layout.SheetSide side, PrintOptions o, string png)
    {
        const double pxPerMm = 4;
        var (px, w, _) = RenderSide(pages, side, o, png, pxPerMm);
        int Gray(double xMm, double yMm) { int i = ((int)(yMm * pxPerMm) * w + (int)(xMm * pxPerMm)) * 4; return px[i + 1]; }
        foreach (var it in side.Items)
        {
            var p = it.Placement;
            foreach (var (fx, fy) in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0) })
            {
                double sx = fx == 0 ? 1 : -1, sy = fy == 0 ? 1 : -1;
                double x = p.X + fx * p.Width, y = p.Y + fy * p.Height;
                if (Gray(x + 1.5 * sx, y + 1.5 * sy) > 200) return false;   // di dalam kartu harus abu-abu
                if (Gray(x - 1.5 * sx, y - 1.5 * sy) < 240) return false;   // di luar kartu harus putih
            }
        }
        return true;
    }
}
