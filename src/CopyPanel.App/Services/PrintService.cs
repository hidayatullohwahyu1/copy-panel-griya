using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Xps;
using CopyPanel.Core.Infrastructure;
using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;
using CopyPanel.Core.Printing;

namespace CopyPanel.App.Services;

public sealed class PrintFailedException(string message, Exception? inner = null) : Exception(message, inner);

public sealed record PrinterCapabilities(bool Duplex, bool Color, IReadOnlyList<string> MissingPapers, IReadOnlyList<PaperSource> MissingSources);

/// <summary>
/// Cetak lewat driver Windows (Canon Generic Plus UFR II). Pengaturan perangkat keras (rangkap, bolak-balik,
/// warna, ukuran kertas) dikirim lewat PrintTicket. Pekerjaan berjalan di thread STA tersendiri agar
/// tampilan tidak membeku.
/// </summary>
public sealed class PrintService
{
    public IReadOnlyList<string> GetPrinterNames()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections })
                .Select(q => q.FullName).OrderBy(n => n).ToList();
        }
        catch (Exception ex)
        {
            Log.Error("Gagal membaca daftar printer", ex);
            return Array.Empty<string>();
        }
    }

    static PrintQueue OpenQueue(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new PrintFailedException("Printer belum dipilih.");
        try
        {
            if (name.StartsWith(@"\\"))
            {
                int i = name.IndexOf('\\', 2);
                return new PrintServer(name[..i]).GetPrintQueue(name[(i + 1)..]);
            }
            return new LocalPrintServer().GetPrintQueue(name);
        }
        catch (Exception ex)
        {
            throw new PrintFailedException($"Printer \"{name}\" tidak ditemukan di Windows. Periksa Settings → Printers & scanners.", ex);
        }
    }

    /// <summary>Daftar masalah printer saat ini (kosong = siap). Tidak melempar exception.</summary>
    public Task<IReadOnlyList<string>> CheckStatusAsync(string printer) => RunSta<IReadOnlyList<string>>(() =>
    {
        var issues = new List<string>();
        try
        {
            using var q = OpenQueue(printer);
            q.Refresh();
            if (q.IsOffline) issues.Add("Printer offline / tidak terhubung");
            if (q.IsPaperJammed) issues.Add("Kertas macet");
            if (q.IsOutOfPaper) issues.Add("Kertas habis");
            if (q.HasPaperProblem && !q.IsOutOfPaper && !q.IsPaperJammed) issues.Add("Masalah kertas");
            if (q.IsDoorOpened) issues.Add("Pintu/penutup mesin terbuka");
            if (q.IsOutOfMemory) issues.Add("Memori printer penuh");
            if (q.NeedUserIntervention) issues.Add("Mesin perlu ditangani operator (lihat layar mesin)");
            if (q.IsInError && issues.Count == 0) issues.Add("Printer dalam keadaan error");
            if (q.IsPaused) issues.Add("Antrean printer sedang di-pause di Windows");
            if (q.IsTonerLow) issues.Add("Toner hampir habis (masih bisa mencetak)");
        }
        catch (PrintFailedException ex) { issues.Add(ex.Message); }
        catch (Exception ex) { Log.Warn("Cek status printer: " + ex.Message); }
        return issues;
    });

    public Task<PrinterCapabilities> GetCapabilitiesAsync(string printer) => RunSta(() =>
    {
        using var q = OpenQueue(printer);
        var caps = q.GetPrintCapabilities();
        bool duplex = DuplexSupport(q).Options.Contains("TwoSidedLongEdge");
        bool color = caps.OutputColorCapability.Contains(OutputColor.Color);
        var missing = PaperSize.All.Where(p => FindMedia(caps, p) == null).Select(p => p.Key).ToList();
        return new PrinterCapabilities(duplex, color, missing, MissingSources(q));
    });

    static PageMediaSize? FindMedia(PrintCapabilities caps, PaperSize paper)
    {
        double w = paper.WidthMm * SheetRenderer.DipPerMm, h = paper.HeightMm * SheetRenderer.DipPerMm, tol = 2.5 * SheetRenderer.DipPerMm;
        return caps.PageMediaSizeCapability.FirstOrDefault(m =>
            m.Width.HasValue && m.Height.HasValue && Math.Abs(m.Width.Value - w) < tol && Math.Abs(m.Height.Value - h) < tol);
    }

    static PrintTicket BuildTicket(PrintQueue q, PrintOptions o)
    {
        var caps = q.GetPrintCapabilities();
        var t = new PrintTicket
        {
            CopyCount = Math.Clamp(o.Copies, 1, 999),
            Collation = o.Collate ? Collation.Collated : Collation.Uncollated,
            PageOrientation = PageOrientation.Portrait,
        };
        if (o.Color == ColorMode.Monochrome)
            t.OutputColor = caps.OutputColorCapability.Contains(OutputColor.Monochrome) ? OutputColor.Monochrome : OutputColor.Grayscale;
        else
            t.OutputColor = OutputColor.Color;

        var media = FindMedia(caps, o.Paper);
        t.PageMediaSize = media ?? new PageMediaSize(o.Paper.WidthMm * SheetRenderer.DipPerMm, o.Paper.HeightMm * SheetRenderer.DipPerMm);
        if (media == null) Log.Warn($"Ukuran {o.Paper.Key} tidak ada di daftar driver; memakai ukuran khusus.");

        // Bolak-balik selalu ditulis tegas (juga "1 sisi"), karena bawaan driver di Windows bisa saja bolak-balik.
        var duplex = DuplexSupport(q);
        string option = PrintSchema.DuplexOption(o.Duplex);
        if (o.Duplex != DuplexMode.OneSided && !duplex.Options.Contains(option))
            throw new PrintFailedException("Driver printer tidak mendukung cetak bolak-balik ini. Pilih 1 sisi atau periksa unit duplex di mesin.");
        if (duplex.Feature != null) t = WithOption(t, duplex.Feature, option);

        // Kertas: utamakan nama milik driver (mis. "Foolscap/Folio" Canon untuk F4) agar laci yang benar dipakai.
        string capsXml = ReadXml(q.GetPrintCapabilitiesAsXml());
        foreach (var name in o.Paper.DriverNames)
        {
            var xml = PrintSchema.CopyOptionFromCapabilities(ReadXml(t.GetXmlStream()), capsXml, "PageMediaSize", name);
            if (xml != null) { t = FromXml(xml); break; }
        }

        // Sumber kertas (laci 1–4, baki manual, otomatis): nama pilihan milik driver, mis. ns0000:Cassette2.
        // Selalu ditulis tegas (juga Otomatis) supaya tidak mewarisi laci dari pengaturan Windows.
        var binXml = PrintSchema.CopyOptionFromCapabilities(ReadXml(t.GetXmlStream()), capsXml, InputBin, o.Source.DriverOption);
        if (binXml != null) t = FromXml(binXml);
        else if (o.Source != PaperSource.Auto)
            throw new PrintFailedException($"Driver printer tidak mengenal {o.Source.Name}. Pilih sumber kertas lain atau Otomatis.");

        var merged = q.MergeAndValidatePrintTicket(q.UserPrintTicket ?? q.DefaultPrintTicket, t);
        var vt = merged.ValidatedPrintTicket;
        if (duplex.Feature != null && ReadOption(vt, duplex.Feature) != option)
            throw new PrintFailedException($"Driver menolak pengaturan sisi ({option}). Coba pilih 1 sisi.");
        var bin = PrintSchema.GetOptionLocalName(ReadXml(vt.GetXmlStream()), InputBin);
        if (o.Source != PaperSource.Auto && !string.Equals(bin, o.Source.DriverOption, StringComparison.OrdinalIgnoreCase))
            throw new PrintFailedException($"Driver menolak sumber kertas {o.Source.Name}. Pilih sumber kertas lain atau Otomatis.");
        var m = vt.PageMediaSize;
        double tol = 2.5 * SheetRenderer.DipPerMm;
        if (m?.Width is double mw && m.Height is double mh &&
            (Math.Abs(mw - o.Paper.WidthMm * SheetRenderer.DipPerMm) > tol || Math.Abs(mh - o.Paper.HeightMm * SheetRenderer.DipPerMm) > tol))
            throw new PrintFailedException($"Driver tidak menerima ukuran kertas {o.Paper.Name}. Pilih ukuran lain.");
        return vt;
    }

    const string InputBin = "PageInputBin";

    /// <summary>Sumber kertas yang tidak ada di driver (mis. mesin tanpa laci 3–4).</summary>
    static IReadOnlyList<PaperSource> MissingSources(PrintQueue q)
    {
        var names = PrintSchema.FeatureOptionLocalNames(ReadXml(q.GetPrintCapabilitiesAsXml()), InputBin)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return PaperSource.All.Where(s => !names.Contains(s.DriverOption)).ToList();
    }

    static string ReadXml(Stream s) { using (s) return new StreamReader(s).ReadToEnd(); }
    static PrintTicket FromXml(string xml) => new(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)));

    /// <summary>Fitur bolak-balik yang dipakai driver (tingkat dokumen atau job) beserta pilihannya.</summary>
    static (string? Feature, IReadOnlyList<string> Options) DuplexSupport(PrintQueue q)
    {
        using var ms = q.GetPrintCapabilitiesAsXml();
        var xml = new StreamReader(ms).ReadToEnd();
        foreach (var f in new[] { PrintSchema.DocumentDuplex, PrintSchema.JobDuplex })
        {
            var opts = PrintSchema.FeatureOptions(xml, f);
            if (opts.Count > 0) return (f, opts);
        }
        return (null, Array.Empty<string>());
    }

    static PrintTicket WithOption(PrintTicket t, string feature, string option)
    {
        using var ms = t.GetXmlStream();
        var xml = PrintSchema.SetOption(new StreamReader(ms).ReadToEnd(), feature, option);
        return new PrintTicket(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)));
    }

    static string? ReadOption(PrintTicket t, string feature)
    {
        using var ms = t.GetXmlStream();
        return PrintSchema.GetOption(new StreamReader(ms).ReadToEnd(), feature);
    }

    /// <summary>Validasi PrintTicket ke driver tanpa mencetak (untuk uji & diagnosa).</summary>
    public Task<string> DescribeTicketAsync(PrintOptions o) => RunSta(() =>
    {
        using var q = OpenQueue(o.PrinterName);
        var t = BuildTicket(q, o);
        var m = t.PageMediaSize;
        var d = DuplexSupport(q).Feature;
        var mediaName = PrintSchema.GetOptionLocalName(ReadXml(t.GetXmlStream()), "PageMediaSize");
        var bin = PrintSchema.GetOptionLocalName(ReadXml(t.GetXmlStream()), InputBin);
        return $"sisi={(d == null ? "-" : ReadOption(t, d))}, laci={bin}, kertas={mediaName} {(m?.Width ?? 0) / SheetRenderer.DipPerMm:0.0}x{(m?.Height ?? 0) / SheetRenderer.DipPerMm:0.0} mm, warna={t.OutputColor}, rangkap={t.CopyCount}, collate={t.Collation}";
    });

    /// <summary>Kirim job ke printer. <paramref name="progress"/> menerima (sisi ke-, jumlah sisi).</summary>
    public Task PrintAsync(IReadOnlyList<JobPage> pages, PrintOptions o, string jobName, IProgress<(int, int)>? progress)
    {
        if (pages.Count == 0) throw new PrintFailedException("Tidak ada halaman untuk dicetak.");
        var snapshot = pages.ToList();
        return RunSta(() =>
        {
            try
            {
                using var q = OpenQueue(o.PrinterName);
                var ticket = BuildTicket(q, o);
                q.CurrentJobSettings.Description = jobName;
                var paginator = new JobPaginator(snapshot, o, progress);
                var writer = PrintQueue.CreateXpsDocumentWriter(q);
                writer.Write(paginator, ticket);
                Log.Info($"Terkirim ke {o.PrinterName}: {snapshot.Count} hal, {paginator.PageCount} sisi, {o.Layout}, {o.Copies} rangkap, {o.Duplex}, {o.Paper.Key}, {o.Source.Key}, {o.Color}");
                return true;
            }
            catch (PrintFailedException) { throw; }
            catch (Exception ex)
            {
                Log.Error("Cetak gagal", ex);
                throw new PrintFailedException(Translate(ex), ex);
            }
        });
    }

    /// <summary>Tulis job ke file XPS (untuk uji tanpa printer).</summary>
    public Task WriteXpsAsync(IReadOnlyList<JobPage> pages, PrintOptions o, string path) => RunSta(() =>
    {
        if (File.Exists(path)) File.Delete(path);
        using var doc = new System.Windows.Xps.Packaging.XpsDocument(path, System.IO.FileAccess.ReadWrite);
        var writer = System.Windows.Xps.Packaging.XpsDocument.CreateXpsDocumentWriter(doc);
        writer.Write(new JobPaginator(pages.ToList(), o, null));
        return true;
    });

    static string Translate(Exception ex) => ex switch
    {
        PrintQueueException => "Antrean printer tidak bisa diakses. Pastikan mesin menyala, kabel LAN terpasang, lalu coba lagi.",
        PrintingCanceledException => "Pencetakan dibatalkan.",
        OutOfMemoryException => "Memori PC tidak cukup. Coba cetak lebih sedikit halaman sekaligus atau turunkan DPI di Pengaturan.",
        _ => "Gagal mengirim ke printer: " + ex.Message,
    };

    static Task<T> RunSta<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var th = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true, Name = "CopyPanel-Print" };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        return tcs.Task;
    }
}

/// <summary>Membuat sisi cetak satu per satu saat diminta driver (hemat memori untuk job besar).</summary>
internal sealed class JobPaginator : DocumentPaginator
{
    readonly IReadOnlyList<JobPage> _pages;
    readonly IReadOnlyList<SheetSide> _sides;
    readonly PrintOptions _o;
    readonly IProgress<(int, int)>? _progress;
    Size _size;

    public JobPaginator(IReadOnlyList<JobPage> pages, PrintOptions o, IProgress<(int, int)>? progress)
    {
        _pages = pages; _o = o; _progress = progress; _size = SheetRenderer.PaperDip(o.Paper);
        _sides = SheetComposer.Compose(pages, o);
    }

    public override DocumentPage GetPage(int pageNumber)
    {
        _progress?.Report((pageNumber + 1, _sides.Count));
        var drawing = SheetRenderer.RenderSide(_pages, _sides[pageNumber], _o, _o.RenderDpi, whitePaper: false);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) dc.DrawDrawing(drawing);
        var rect = new Rect(_size);
        return new DocumentPage(visual, _size, rect, rect);
    }

    public override bool IsPageCountValid => true;
    public override int PageCount => _sides.Count;
    public override Size PageSize { get => _size; set => _size = value; }
    public override IDocumentPaginatorSource? Source => null;
}
