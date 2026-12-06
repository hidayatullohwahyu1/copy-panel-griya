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
                var caps = await ps.GetCapabilitiesAsync(canon);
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
}
