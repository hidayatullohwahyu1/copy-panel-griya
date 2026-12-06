using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyPanel.App.Services;
using CopyPanel.Core.Infrastructure;
using CopyPanel.Core.Input;
using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;
using CopyPanel.Core.Printing;

namespace CopyPanel.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    readonly SettingsStore _store;
    readonly DocumentImporter _importer;
    readonly HotFolderWatcher _watcher;
    readonly PrintService _printer;
    readonly IDialogService _dialogs;
    readonly Dispatcher _ui;
    readonly Job _job = new();
    readonly SemaphoreSlim _thumbGate = new(1, 1);
    CancellationTokenSource _previewCts = new();

    public AppSettings Settings { get; private set; }

    public ObservableCollection<IncomingItem> Incoming { get; } = new();
    public ObservableCollection<PageItem> JobPages { get; } = new();
    public ObservableCollection<string> Printers { get; } = new();
    public IReadOnlyList<PaperSize> Papers { get; } = PaperSize.All;
    public IReadOnlyList<Choice<DuplexMode>> DuplexChoices { get; } = new[]
    {
        new Choice<DuplexMode>(DuplexMode.OneSided, "1 sisi"),
        new Choice<DuplexMode>(DuplexMode.LongEdge, "2 sisi (tepi panjang)"),
        new Choice<DuplexMode>(DuplexMode.ShortEdge, "2 sisi (tepi pendek)"),
    };
    public IReadOnlyList<Choice<ScaleMode>> ScaleChoices { get; } = new[]
    {
        new Choice<ScaleMode>(ScaleMode.Auto, "Otomatis"),
        new Choice<ScaleMode>(ScaleMode.Actual, "100%"),
        new Choice<ScaleMode>(ScaleMode.Fit, "Pas kertas"),
    };

    [ObservableProperty] private IncomingItem? _selectedIncoming;
    [ObservableProperty] private PageItem? _selectedPage;
    [ObservableProperty] private ImageSource? _preview;
    [ObservableProperty] private string _previewInfo = "";
    [ObservableProperty] private string? _selectedPrinter;
    [ObservableProperty] private PaperSize _selectedPaper = PaperSize.A4;
    [ObservableProperty] private Choice<DuplexMode> _selectedDuplex;
    [ObservableProperty] private Choice<ScaleMode> _selectedScale;
    [ObservableProperty] private bool _isMonochrome = true;
    [ObservableProperty] private int _copies = 1;
    [ObservableProperty] private bool _collate = true;
    [ObservableProperty] private bool _autoRotate = true;
    [ObservableProperty] private string _summary = "Belum ada halaman";
    [ObservableProperty] private string _status = "Siap.";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _busyText = "";
    [ObservableProperty] private string _hotFolderText = "";
    [ObservableProperty] private bool _hotFolderOk;
    [ObservableProperty] private bool _autoAddToJob;
    [ObservableProperty] private string _printerWarning = "";

    public MainViewModel(SettingsStore store, DocumentImporter importer, HotFolderWatcher watcher, PrintService printer, IDialogService dialogs)
    {
        _store = store; _importer = importer; _watcher = watcher; _printer = printer; _dialogs = dialogs;
        _ui = Application.Current.Dispatcher;
        Settings = store.Load();
        _selectedDuplex = DuplexChoices[0];
        _selectedScale = ScaleChoices[0];
        _autoAddToJob = Settings.AutoAddToJob;
        _selectedPaper = PaperSize.FromKey(Settings.DefaultPaper);

        _job.Pages.CollectionChanged += OnJobChanged;
        _watcher.FileReady += path => _ui.InvokeAsync(() => ImportAsync(path, fromHotFolder: true));
        _watcher.Problem += msg => _ui.InvokeAsync(() => { HotFolderOk = false; HotFolderText = msg; Log.Warn(msg); });
    }

    public void Start()
    {
        _importer.CleanCache(TimeSpan.FromDays(3));
        LoadPrinters();
        StartWatcher();
    }

    // ─────────────── hot folder & impor ───────────────

    void StartWatcher()
    {
        _watcher.Start(Settings.HotFolder);
        HotFolderOk = Directory.Exists(Settings.HotFolder);
        HotFolderText = HotFolderOk ? $"Memantau: {Settings.HotFolder}" : $"Folder tidak ada: {Settings.HotFolder}";
    }

    public async Task ImportAsync(string path, bool fromHotFolder)
    {
        try
        {
            if (!_importer.CanImport(path)) { Status = $"Lewati {Path.GetFileName(path)}: jenis file tidak didukung."; return; }
            Status = $"Membaca {Path.GetFileName(path)}…";
            var doc = await Task.Run(() => _importer.Import(path, fromHotFolder));
            var item = new IncomingItem(doc);
            Incoming.Insert(0, item);
            SelectedIncoming = item;
            bool jobWasEmpty = _job.Pages.Count == 0;
            if (AutoAddToJob) AddToJob(item);
            string paperNote = AutoAddToJob && jobWasEmpty ? AutoSelectPaper(doc) : "";
            Status = $"{(fromHotFolder ? "Scan masuk" : "Dibuka")}: {doc.DisplayName} ({doc.PageCount} hal, ukuran {item.SizeText}){(AutoAddToJob ? " → masuk Job" : "")}{paperNote}";
            Log.Info($"Impor {path} ({doc.PageCount} hal)");
            _ = LoadThumbAsync(item);
        }
        catch (Exception ex)
        {
            Log.Error("Impor gagal: " + path, ex);
            Status = $"Gagal membuka {Path.GetFileName(path)}: {ex.Message}";
        }
    }

    public async Task ImportFilesAsync(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) { foreach (var f in Directory.EnumerateFiles(p).Where(_importer.CanImport).OrderBy(f => f)) await ImportAsync(f, false); }
            else await ImportAsync(p, false);
        }
    }

    /// <summary>Seperti "Auto Paper" di mesin: kertas mengikuti ukuran asli halaman pertama bila dikenali.</summary>
    string AutoSelectPaper(SourceDocument doc)
    {
        var named = StandardSizes.Recognize(doc.Source.GetPageSize(0));
        if (named?.Paper == null || named.Paper == SelectedPaper) return "";
        SelectedPaper = named.Paper;
        return $" · kertas otomatis {named.Paper.Name}";
    }

    [RelayCommand]
    async Task OpenFiles()
    {
        var files = _dialogs.PickFiles();
        if (files.Length > 0) await ImportFilesAsync(files);
    }

    [RelayCommand]
    void AddIncomingToJob(IncomingItem? item)
    {
        item ??= SelectedIncoming;
        if (item == null) { Status = "Pilih scan di daftar kiri dulu."; return; }
        AddToJob(item);
    }

    void AddToJob(IncomingItem item)
    {
        _job.AddDocument(item.Document);
        item.InJob = true;
        SelectedPage = JobPages.LastOrDefault(p => p.Page.Document == item.Document && p.Page.PageIndex == 0) ?? SelectedPage;
    }

    [RelayCommand]
    void RemoveIncoming(IncomingItem? item)
    {
        item ??= SelectedIncoming;
        if (item == null) return;
        _job.RemoveDocument(item.Document);
        Incoming.Remove(item);
        try { item.Document.Source.Dispose(); File.Delete(item.Document.CachedPath); } catch { }
    }

    // ─────────────── job build ───────────────

    void OnJobChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var existing = JobPages.ToDictionary(p => p.Page.Id);
        var selected = SelectedPage;
        JobPages.Clear();
        foreach (var p in _job.Pages)
        {
            if (!existing.TryGetValue(p.Id, out var item)) { item = new PageItem(p); _ = LoadThumbAsync(item); }
            JobPages.Add(item);
        }
        foreach (var inc in Incoming) inc.InJob = _job.Pages.Any(p => p.Document == inc.Document);
        RenumberPages();
        SelectedPage = selected != null && JobPages.Contains(selected) ? selected : JobPages.FirstOrDefault();
        UpdateSummary();
    }

    void RenumberPages()
    {
        var duplex = SelectedDuplex.Value;
        for (int i = 0; i < JobPages.Count; i++)
        {
            JobPages[i].Number = i + 1;
            var (sheet, back) = PageLayout.SheetOf(i, duplex);
            JobPages[i].SideText = duplex == DuplexMode.OneSided ? $"lembar {sheet}" : $"lembar {sheet} {(back ? "belakang" : "depan")}";
        }
    }

    [RelayCommand] void MovePageLeft(PageItem? p) => MovePage(p, -1);
    [RelayCommand] void MovePageRight(PageItem? p) => MovePage(p, +1);

    void MovePage(PageItem? p, int delta)
    {
        p ??= SelectedPage;
        if (p == null) return;
        _job.Move(p.Page, JobPages.IndexOf(p) + delta);
        SelectedPage = p;
    }

    /// <summary>Dipakai seret-lepas di daftar halaman.</summary>
    public void MovePageTo(PageItem p, int index)
    {
        _job.Move(p.Page, index);
        SelectedPage = p;
    }

    [RelayCommand]
    void RotatePage(PageItem? p)
    {
        p ??= SelectedPage;
        if (p == null) return;
        p.Page.RotateClockwise();
        p.NotifyRotation();
        RefreshPreview();
    }

    [RelayCommand]
    void RotateAll()
    {
        foreach (var p in JobPages) { p.Page.RotateClockwise(); p.NotifyRotation(); }
        RefreshPreview();
    }

    [RelayCommand]
    void RemovePage(PageItem? p)
    {
        p ??= SelectedPage;
        if (p == null) return;
        int idx = JobPages.IndexOf(p);
        _job.Remove(p.Page);
        if (JobPages.Count > 0) SelectedPage = JobPages[Math.Clamp(idx, 0, JobPages.Count - 1)];
    }

    [RelayCommand]
    void ClearJob()
    {
        if (_job.Pages.Count == 0) return;
        if (!_dialogs.Confirm($"Kosongkan job ({_job.Pages.Count} halaman)?\nFile scan tetap ada di daftar kiri.", "Kosongkan Job")) return;
        _job.Clear();
        Preview = null; PreviewInfo = "";
    }

    [RelayCommand] void PrevPage() => Step(-1);
    [RelayCommand] void NextPage() => Step(+1);
    void Step(int d)
    {
        if (JobPages.Count == 0) return;
        int i = SelectedPage == null ? 0 : JobPages.IndexOf(SelectedPage) + d;
        SelectedPage = JobPages[Math.Clamp(i, 0, JobPages.Count - 1)];
    }

    // ─────────────── thumbnail & pratinjau ───────────────

    async Task LoadThumbAsync(PageItem item)
    {
        try
        {
            await _thumbGate.WaitAsync();
            try
            {
                var page = item.Page;
                var img = await Task.Run(() =>
                {
                    var size = page.OriginalSize;
                    double dpi = Math.Clamp(140 / (Math.Max(size.Width, size.Height) / 25.4), 8, 72);
                    return SheetRenderer.ToBitmap(page.Document.Source.Render(page.PageIndex, dpi, false));
                });
                item.Thumbnail = img;
            }
            finally { _thumbGate.Release(); }
        }
        catch (Exception ex) { Log.Warn("Thumbnail: " + ex.Message); }
    }

    async Task LoadThumbAsync(IncomingItem item)
    {
        try
        {
            await _thumbGate.WaitAsync();
            try
            {
                var doc = item.Document;
                item.Thumbnail = await Task.Run(() =>
                {
                    var size = doc.Source.GetPageSize(0);
                    double dpi = Math.Clamp(110 / (Math.Max(size.Width, size.Height) / 25.4), 8, 72);
                    return SheetRenderer.ToBitmap(doc.Source.Render(0, dpi, false));
                });
            }
            finally { _thumbGate.Release(); }
        }
        catch (Exception ex) { Log.Warn("Thumbnail: " + ex.Message); }
    }

    partial void OnSelectedPageChanged(PageItem? value) => RefreshPreview();

    PrintOptions CurrentOptions(int? copies = null) => new()
    {
        PrinterName = SelectedPrinter ?? "",
        Paper = SelectedPaper,
        Copies = copies ?? Copies,
        Duplex = SelectedDuplex.Value,
        Scale = SelectedScale.Value,
        Color = IsMonochrome ? ColorMode.Monochrome : ColorMode.Color,
        Collate = Collate,
        AutoRotate = AutoRotate,
        RenderDpi = Settings.RenderDpi,
    };

    async void RefreshPreview()
    {
        _previewCts.Cancel();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;
        var p = SelectedPage;
        if (p == null) { Preview = null; PreviewInfo = JobPages.Count == 0 ? "" : PreviewInfo; return; }
        var o = CurrentOptions();
        int index = JobPages.IndexOf(p);
        try
        {
            await Task.Delay(60, ct); // gabungkan klik beruntun
            var drawing = await Task.Run(() => SheetRenderer.RenderPage(p.Page, o, 110, whitePaper: true), ct);
            if (ct.IsCancellationRequested) return;
            var img = new DrawingImage(drawing); img.Freeze();
            Preview = img;
            var pl = PageLayout.Compute(p.Page.OriginalSize, p.Page.Rotation, o.Paper, o.Scale, o.AutoRotate);
            var (sheet, back) = PageLayout.SheetOf(index, o.Duplex);
            string side = o.Duplex == DuplexMode.OneSided ? "" : back ? " · sisi belakang" : " · sisi depan";
            PreviewInfo = $"Halaman {index + 1} / {JobPages.Count} · lembar {sheet}{side} · asli {StandardSizes.Describe(p.Page.OriginalSize)} ({p.Page.OriginalSize}) · skala {pl.Scale * 100:0}%{(pl.Rotation != 0 ? $" · putar {pl.Rotation}°" : "")}";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Warn("Pratinjau: " + ex.Message);
            PreviewInfo = "Pratinjau gagal: " + ex.Message;
        }
    }

    // ─────────────── pengaturan cetak ───────────────

    partial void OnSelectedPaperChanged(PaperSize value) { UpdateSummary(); RefreshPreview(); }
    partial void OnSelectedDuplexChanged(Choice<DuplexMode> value) { RenumberPages(); UpdateSummary(); RefreshPreview(); }
    partial void OnSelectedScaleChanged(Choice<ScaleMode> value) => RefreshPreview();
    partial void OnIsMonochromeChanged(bool value) => RefreshPreview();
    partial void OnAutoRotateChanged(bool value) => RefreshPreview();
    partial void OnCopiesChanged(int value)
    {
        if (value < 1) { Copies = 1; return; }
        if (value > 999) { Copies = 999; return; }
        UpdateSummary();
    }
    partial void OnAutoAddToJobChanged(bool value) { Settings.AutoAddToJob = value; SaveSettingsQuiet(); }
    partial void OnSelectedPrinterChanged(string? value) { _ = CheckPrinterCapabilitiesAsync(value); }

    void UpdateSummary() => Summary = PrintPlan.Summary(JobPages.Count, CurrentOptions());

    [RelayCommand] void IncCopies() => Copies++;
    [RelayCommand] void DecCopies() { if (Copies > 1) Copies--; }
    [RelayCommand] void SetCopies(string? n) { if (int.TryParse(n, out var v)) Copies = v; }

    void LoadPrinters()
    {
        Printers.Clear();
        foreach (var p in _printer.GetPrinterNames()) Printers.Add(p);
        SelectedPrinter = Printers.FirstOrDefault(p => p == Settings.PrinterName)
            ?? Printers.FirstOrDefault(p => p.Contains("4235"))
            ?? Printers.FirstOrDefault();
    }

    async Task CheckPrinterCapabilitiesAsync(string? printer)
    {
        PrinterWarning = "";
        if (string.IsNullOrEmpty(printer)) { PrinterWarning = "Belum ada printer."; return; }
        try
        {
            var caps = await _printer.GetCapabilitiesAsync(printer);
            var notes = new List<string>();
            if (!caps.Duplex) notes.Add("driver tidak mendukung bolak-balik");
            if (caps.MissingPapers.Contains(SelectedPaper.Key)) notes.Add($"ukuran {SelectedPaper.Key} tidak ada di driver");
            PrinterWarning = notes.Count == 0 ? "" : "⚠ " + string.Join(", ", notes);
        }
        catch (Exception ex) { PrinterWarning = "⚠ " + ex.Message; }
    }

    // ─────────────── cetak ───────────────

    [RelayCommand] Task Print() => PrintCoreAsync(printAndCheck: false);
    [RelayCommand] Task PrintAndCheck() => PrintCoreAsync(printAndCheck: true);

    async Task PrintCoreAsync(bool printAndCheck)
    {
        if (IsBusy) return;
        if (JobPages.Count == 0) { Status = "Job masih kosong. Scan atau buka file dulu."; return; }
        var pages = JobPages.Select(p => p.Page).ToList();
        var options = CurrentOptions();
        IsBusy = true;
        try
        {
            BusyText = "Memeriksa printer…";
            var issues = await _printer.CheckStatusAsync(options.PrinterName);
            var blocking = issues.Where(i => !i.StartsWith("Toner")).ToList();
            if (blocking.Count > 0 &&
                !_dialogs.Confirm("Printer melaporkan:\n• " + string.Join("\n• ", blocking) + "\n\nTetap kirim job ke antrean printer?", "Periksa printer"))
            { Status = "Cetak dibatalkan."; return; }

            var runs = PrintPlan.Create(options.Copies, printAndCheck);
            for (int r = 0; r < runs.Count; r++)
            {
                var run = runs[r];
                if (r > 0 && !_dialogs.Confirm($"Rangkap contoh sudah dicetak.\nPeriksa hasilnya di mesin.\n\nLanjut cetak {run.Description}?", "Print & Check"))
                { Status = "Sisa rangkap tidak dicetak (dibatalkan setelah cek)."; return; }
                var progress = new Progress<(int, int)>(t => BusyText = $"Mengirim {run.Description}: halaman {t.Item1} / {t.Item2}…");
                BusyText = $"Menyiapkan {run.Description}…";
                await _printer.PrintAsync(pages, options with { Copies = run.Copies }, JobName(pages), progress);
            }
            Status = $"✔ Terkirim ke {options.PrinterName}: {PrintPlan.Summary(pages.Count, options)}";
            DeleteOriginalsIfWanted(pages);
        }
        catch (PrintFailedException ex) { _dialogs.Error(ex.Message, "Gagal mencetak"); Status = "Gagal: " + ex.Message; }
        catch (Exception ex) { Log.Error("Cetak", ex); _dialogs.Error("Gagal mencetak: " + ex.Message, "Gagal mencetak"); Status = "Gagal mencetak."; }
        finally { IsBusy = false; BusyText = ""; }
    }

    static string JobName(IReadOnlyList<JobPage> pages) =>
        "CopyPanel - " + string.Join(", ", pages.Select(p => p.Document.DisplayName).Distinct().Take(3));

    /// <summary>File scan asli dihapus hanya setelah job berhasil dikirim, dan hanya bila diaktifkan.</summary>
    void DeleteOriginalsIfWanted(IReadOnlyList<JobPage> pages)
    {
        if (!Settings.DeleteAfterPrint) return;
        foreach (var doc in pages.Select(p => p.Document).Distinct().Where(d => d.FromHotFolder))
        {
            try { if (File.Exists(doc.OriginalPath)) File.Delete(doc.OriginalPath); }
            catch (Exception ex) { Log.Warn($"Tidak bisa menghapus {doc.OriginalPath}: {ex.Message}"); }
        }
    }

    // ─────────────── lain-lain ───────────────

    [RelayCommand]
    void OpenRemoteUi()
    {
        if (string.IsNullOrWhiteSpace(Settings.MachineIp)) { _dialogs.Info("Isi IP mesin di Pengaturan dulu (contoh: 196.254.174.187).", "Remote UI"); return; }
        try { Process.Start(new ProcessStartInfo($"http://{Settings.MachineIp.Trim()}/") { UseShellExecute = true }); }
        catch (Exception ex) { _dialogs.Error("Tidak bisa membuka browser: " + ex.Message, "Remote UI"); }
    }

    [RelayCommand]
    void OpenHotFolder()
    {
        try { Directory.CreateDirectory(Settings.HotFolder); Process.Start("explorer.exe", $"\"{Settings.HotFolder}\""); }
        catch (Exception ex) { Status = ex.Message; }
    }

    [RelayCommand]
    void OpenSettings()
    {
        var edited = _dialogs.EditSettings(Settings.Clone(), Printers.ToList());
        if (edited == null) return;
        Settings = edited;
        SaveSettingsQuiet();
        AutoAddToJob = Settings.AutoAddToJob;
        SelectedPaper = PaperSize.FromKey(Settings.DefaultPaper);
        if (Printers.Contains(Settings.PrinterName)) SelectedPrinter = Settings.PrinterName;
        StartWatcher();
        RefreshPreview();
        Status = "Pengaturan disimpan.";
    }

    [RelayCommand]
    void RefreshPrinters() { LoadPrinters(); Status = $"{Printers.Count} printer ditemukan."; }

    void SaveSettingsQuiet()
    {
        try { _store.Save(Settings); }
        catch (Exception ex) { Log.Error("Simpan pengaturan", ex); Status = "Pengaturan gagal disimpan: " + ex.Message; }
    }

    public void SaveSession()
    {
        if (SelectedPrinter != null) Settings.PrinterName = SelectedPrinter;
        SaveSettingsQuiet();
    }

    public void Dispose()
    {
        _watcher.Dispose();
        foreach (var i in Incoming) i.Document.Source.Dispose();
    }
}
