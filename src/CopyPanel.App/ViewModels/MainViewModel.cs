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
using CopyPanel.Core.Rendering;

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

    public IReadOnlyList<PaperSource> PaperSources { get; } = PaperSource.All;
    public IReadOnlyList<Choice<LayoutMode>> LayoutChoices { get; } = new[]
    {
        new Choice<LayoutMode>(LayoutMode.Normal, "1 halaman"),
        new Choice<LayoutMode>(LayoutMode.TwoUp, "2 on 1"),
        new Choice<LayoutMode>(LayoutMode.FourUp, "4 on 1"),
        new Choice<LayoutMode>(LayoutMode.EightUp, "8 on 1"),
        new Choice<LayoutMode>(LayoutMode.IdCard, "🪪 Kartu ID / KTP"),
        new Choice<LayoutMode>(LayoutMode.Booklet, "📖 Booklet"),
        new Choice<LayoutMode>(LayoutMode.Repeat4, "Ulang 2×2"),
        new Choice<LayoutMode>(LayoutMode.Repeat9, "Ulang 3×3"),
        new Choice<LayoutMode>(LayoutMode.RepeatAuto, "Ulang otomatis"),
    };
    public IReadOnlyList<Choice<OriginalType>> TypeChoices { get; } = new[]
    {
        new Choice<OriginalType>(OriginalType.TextPhoto, "Teks + Foto"),
        new Choice<OriginalType>(OriginalType.Text, "Teks"),
        new Choice<OriginalType>(OriginalType.Photo, "Foto"),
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
    [ObservableProperty] private PaperSource _selectedSource = PaperSource.Auto;
    [ObservableProperty] private Choice<LayoutMode> _selectedLayout;
    [ObservableProperty] private Choice<OriginalType> _selectedType;
    [ObservableProperty] private int _density;
    [ObservableProperty] private int _sharpness;
    [ObservableProperty] private string _layoutHint = "";

    // Fase 3: tepi & posisi (mm), cermin, negatif
    [ObservableProperty] private double _eraseTop;
    [ObservableProperty] private double _eraseBottom;
    [ObservableProperty] private double _eraseLeft;
    [ObservableProperty] private double _eraseRight;
    [ObservableProperty] private double _gutter;
    [ObservableProperty] private bool _gutterTop;
    [ObservableProperty] private double _shiftX;
    [ObservableProperty] private double _shiftY;
    [ObservableProperty] private bool _mirror;
    [ObservableProperty] private bool _negative;
    [ObservableProperty] private string _effectsSummary = "";

    /// <summary>Susunan sisi kertas terakhir (untuk nomor lembar & ringkasan).</summary>
    IReadOnlyList<SheetSide> _sides = Array.Empty<SheetSide>();
    readonly SemaphoreSlim _cardGate = new(1, 1);

    public MainViewModel(SettingsStore store, DocumentImporter importer, HotFolderWatcher watcher, PrintService printer, IDialogService dialogs)
    {
        _store = store; _importer = importer; _watcher = watcher; _printer = printer; _dialogs = dialogs;
        _ui = Application.Current.Dispatcher;
        Settings = store.Load();
        _selectedDuplex = DuplexChoices[0];
        _selectedScale = ScaleChoices[0];
        _selectedLayout = LayoutChoices[0];
        _selectedType = TypeChoices[0];
        _selectedSource = PaperSource.FromKey(Settings.DefaultSource);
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
        SelectedPage = selected != null && JobPages.Contains(selected) ? selected : JobPages.FirstOrDefault();
        RefreshLayout();
    }

    List<JobPage> CurrentPages() => JobPages.Select(p => p.Page).ToList();

    /// <summary>Susun ulang sisi kertas (cepat, tanpa render), lalu perbarui nomor lembar, ringkasan, dan pratinjau.</summary>
    void RefreshLayout()
    {
        try { _sides = SheetComposer.Compose(CurrentPages(), CurrentOptions()); }
        catch (Exception ex) { Log.Error("Susun lembar", ex); _sides = Array.Empty<SheetSide>(); Status = "Gagal menyusun lembar: " + ex.Message; }
        RenumberPages();
        UpdateSummary();
        RefreshPreview();
        if (UsesCards(SelectedLayout.Value) && JobPages.Any(p => !p.Page.CardChecked)) _ = DetectCardsAsync();
    }

    /// <summary>Copy ID Card: cari letak kartu di tiap halaman yang belum diperiksa (di latar belakang).</summary>
    async Task DetectCardsAsync()
    {
        await _cardGate.WaitAsync();
        try
        {
            var todo = JobPages.Select(p => p.Page).Where(p => !p.CardChecked).ToList();
            if (todo.Count == 0) return;
            Status = $"Mencari kartu di {todo.Count} halaman…";
            var found = await Task.Run(() => todo.Select(p =>
            {
                try { return (Page: p, Card: p.Crop != null ? null : CardDetector.DetectOnPage(p.Document.Source, p.PageIndex)); }
                catch (Exception ex) { Log.Warn("Deteksi kartu: " + ex.Message); return (Page: p, Card: (PageRegion?)null); }
            }).ToList());
            foreach (var (page, card) in found) { page.Card = card; page.CardChecked = true; }
            int missing = found.Count(f => f.Card == null && !IsCardSizedPage(f.Page));
            if (SelectedLayout.Value != LayoutMode.IdCard)
                Status = $"Kartu ditemukan di {found.Count - missing} dari {found.Count} halaman; halaman lain diulang utuh.";
            else
                Status = missing == 0
                    ? $"Kartu ditemukan di {found.Count} halaman — dicetak ukuran asli."
                    : $"⚠ Kartu tidak terdeteksi di {missing} halaman. Pastikan kaca bersih dan tutup mesin tertutup saat scan.";
        }
        finally { _cardGate.Release(); }
        RefreshLayout();
    }

    static bool IsCardSizedPage(JobPage p) => p.Crop != null || Math.Max(p.EffectiveSize.Width, p.EffectiveSize.Height) <= CardDetector.MaxSideMm;

    /// <summary>Tata letak yang memakai kartu terdeteksi: Copy ID Card dan ulang otomatis (mis. KTP 10× di A4).</summary>
    static bool UsesCards(LayoutMode m) => m is LayoutMode.IdCard or LayoutMode.RepeatAuto;

    void RenumberPages()
    {
        var duplex = SelectedDuplex.Value;
        for (int i = 0; i < JobPages.Count; i++)
        {
            JobPages[i].Number = i + 1;
            int side = SheetComposer.SideOfPage(_sides, i);
            if (side < 0) { JobPages[i].SideText = ""; continue; }
            var (sheet, back) = PageLayout.SheetOf(side, duplex);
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
        int current = SelectedPage == null ? 0 : JobPages.IndexOf(SelectedPage);
        int side = SheetComposer.SideOfPage(_sides, current);
        if (SelectedLayout.Value != LayoutMode.Normal && side >= 0)
        {
            // N on 1 / ID card: maju per sisi kertas, bukan per halaman.
            var target = _sides[Math.Clamp(side + d, 0, _sides.Count - 1)];
            SelectedPage = JobPages[Math.Clamp(target.FirstPage, 0, JobPages.Count - 1)];
            return;
        }
        SelectedPage = JobPages[Math.Clamp(current + d, 0, JobPages.Count - 1)];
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
                    var full = SheetRenderer.ToBitmap(page.Document.Source.Render(page.PageIndex, dpi, false));
                    return page.Crop is PageRegion c ? SheetRenderer.Crop(full, c, size) : full;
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
        Source = SelectedSource,
        Layout = SelectedLayout.Value,
        Adjust = new ImageAdjustments(Density, Sharpness, SelectedType.Value, Negative),
        Effects = new PageEffects(EraseTop, EraseBottom, EraseLeft, EraseRight, Gutter, GutterTop ? GutterSide.Top : GutterSide.Left, ShiftX, ShiftY, Mirror).Clamped(),
        Copies = copies ?? Copies,
        // Booklet selalu bolak-balik tepi pendek (dilipat di tengah).
        Duplex = SelectedLayout.Value == LayoutMode.Booklet ? DuplexMode.ShortEdge : SelectedDuplex.Value,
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
        var pages = CurrentPages();
        int index = JobPages.IndexOf(p);
        try
        {
            await Task.Delay(60, ct); // gabungkan klik beruntun
            var sides = SheetComposer.Compose(pages, o);
            int s = SheetComposer.SideOfPage(sides, index);
            if (s < 0) return;
            var sideItems = sides[s];
            var drawing = await Task.Run(() => SheetRenderer.RenderSide(pages, sideItems, o, 110, whitePaper: true), ct);
            if (ct.IsCancellationRequested) return;
            var img = new DrawingImage(drawing); img.Freeze();
            Preview = img;
            PreviewInfo = DescribeSide(pages, sides, s, index, o);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Warn("Pratinjau: " + ex.Message);
            PreviewInfo = "Pratinjau gagal: " + ex.Message;
        }
    }

    static string DescribeSide(IReadOnlyList<JobPage> pages, IReadOnlyList<SheetSide> sides, int s, int index, PrintOptions o)
    {
        var (sheet, back) = PageLayout.SheetOf(s, o.Duplex);
        string sideText = o.Duplex == DuplexMode.OneSided ? "" : back ? " · sisi belakang" : " · sisi depan";
        var items = sides[s].Items;
        if (o.Layout == LayoutMode.Normal)
        {
            var page = pages[index];
            var pl = items[0].Placement;
            return $"Halaman {index + 1} / {pages.Count} · lembar {sheet}{sideText} · asli {StandardSizes.Describe(page.OriginalSize)} ({page.OriginalSize}) · skala {pl.Scale * 100:0}%{(pl.Rotation != 0 ? $" · putar {pl.Rotation}°" : "")}";
        }
        int first = items.Min(i => i.PageIndex) + 1, last = items.Max(i => i.PageIndex) + 1;
        string range = first == last ? $"halaman {first}" : $"halaman {first}–{last}";
        string head = $"Sisi {s + 1} / {sides.Count} · lembar {sheet}{sideText} · {range}";
        if (o.Layout != LayoutMode.IdCard) return $"{head} · skala {items[0].Placement.Scale * 100:0}%";
        var notes = items.Select(i =>
        {
            var pg = pages[i.PageIndex];
            string what = i == items[0] ? "depan" : "belakang";
            if (pg.Card != null || IsCardSizedPage(pg)) return $"{what} {i.Placement.Width:0.0} × {i.Placement.Height:0.0} mm";
            return pg.CardChecked ? $"⚠ {what}: kartu tidak terdeteksi (halaman penuh diperkecil)" : $"{what}: mencari kartu…";
        });
        return $"{head} · {string.Join(" · ", notes)}";
    }

    // ─────────────── pengaturan cetak ───────────────

    partial void OnSelectedPaperChanged(PaperSize value) { RefreshLayout(); _ = CheckPrinterCapabilitiesAsync(SelectedPrinter); }
    partial void OnSelectedDuplexChanged(Choice<DuplexMode> value) => RefreshLayout();
    partial void OnSelectedLayoutChanged(Choice<LayoutMode> value)
    {
        if (value.Value == LayoutMode.Booklet) SelectedDuplex = DuplexChoices.First(d => d.Value == DuplexMode.ShortEdge);
        LayoutHint = value.Value switch
        {
            LayoutMode.IdCard => "Scan 2×: depan lalu belakang (kartu boleh di mana saja di kaca). Kartu dicari otomatis, diluruskan, dan dicetak ukuran asli: depan di atas, belakang di bawah.",
            LayoutMode.Booklet => "Halaman disusun 2 per sisi, bolak-balik tepi pendek. Tumpuk hasilnya, lipat di tengah → buku (A4 jadi A5). Halaman kosong ditambah otomatis sampai kelipatan 4.",
            LayoutMode.Repeat4 or LayoutMode.Repeat9 => "Setiap halaman diulang memenuhi 1 sisi kertas (diperkecil).",
            LayoutMode.RepeatAuto => "Setiap halaman diulang ukuran asli sebanyak yang muat (kartu/KTP dicari otomatis), jarak 3 mm untuk digunting.",
            LayoutMode.TwoUp or LayoutMode.FourUp or LayoutMode.EightUp => $"{value.Value.PagesPerSide()} halaman diperkecil ke 1 sisi kertas, urut kiri→kanan, atas→bawah.",
            _ => "",
        };
        RefreshLayout();
    }
    partial void OnSelectedSourceChanged(PaperSource value)
    {
        Settings.DefaultSource = value.Key;
        SaveSettingsQuiet();
        UpdateSummary();
        _ = CheckPrinterCapabilitiesAsync(SelectedPrinter);
    }
    partial void OnSelectedTypeChanged(Choice<OriginalType> value) => RefreshPreview();
    partial void OnDensityChanged(int value) => RefreshPreview();
    partial void OnSharpnessChanged(int value) => RefreshPreview();

    [RelayCommand]
    void ResetAdjust() { Density = 0; Sharpness = 0; SelectedType = TypeChoices[0]; }

    partial void OnEraseTopChanged(double value) => OnEffectsChanged();
    partial void OnEraseBottomChanged(double value) => OnEffectsChanged();
    partial void OnEraseLeftChanged(double value) => OnEffectsChanged();
    partial void OnEraseRightChanged(double value) => OnEffectsChanged();
    partial void OnGutterChanged(double value) => OnEffectsChanged();
    partial void OnGutterTopChanged(bool value) => OnEffectsChanged();
    partial void OnShiftXChanged(double value) => OnEffectsChanged();
    partial void OnShiftYChanged(double value) => OnEffectsChanged();
    partial void OnMirrorChanged(bool value) => OnEffectsChanged();
    partial void OnNegativeChanged(bool value) => OnEffectsChanged();

    void OnEffectsChanged()
    {
        var e = CurrentOptions().Effects;
        var parts = new List<string>();
        if (e.HasErase) parts.Add($"hapus tepi {e.EraseTop:0}/{e.EraseBottom:0}/{e.EraseLeft:0}/{e.EraseRight:0} mm");
        if (e.Gutter > 0) parts.Add($"jilid {(e.GutterSide == GutterSide.Top ? "atas" : "kiri")} {e.Gutter:0} mm");
        if (e.ShiftX != 0 || e.ShiftY != 0) parts.Add($"geser {e.ShiftX:+0;-0;0}, {e.ShiftY:+0;-0;0} mm");
        if (e.Mirror) parts.Add("cermin");
        if (Negative) parts.Add("negatif");
        EffectsSummary = parts.Count == 0 ? "" : "Aktif: " + string.Join(" · ", parts);
        RefreshLayout();
    }

    [RelayCommand]
    void ResetEffects()
    {
        EraseTop = EraseBottom = EraseLeft = EraseRight = 0;
        Gutter = 0; GutterTop = false; ShiftX = ShiftY = 0; Mirror = false; Negative = false;
    }

    /// <summary>Hapus tepi yang sama di keempat sisi (tombol cepat).</summary>
    [RelayCommand]
    void SetEraseAll(string? mm)
    {
        if (!double.TryParse(mm, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return;
        EraseTop = EraseBottom = EraseLeft = EraseRight = v;
    }

    /// <summary>Book → 2 Pages: halaman terpilih (bila mendatar), atau semua halaman mendatar di job.</summary>
    [RelayCommand]
    void SplitBook()
    {
        var targets = SelectedPage != null && BookSplit.LooksLikeOpenBook(SelectedPage.Page)
            ? new List<JobPage> { SelectedPage.Page }
            : JobPages.Select(p => p.Page).Where(BookSplit.LooksLikeOpenBook).ToList();
        if (targets.Count == 0) { Status = "Tidak ada halaman mendatar (buku terbuka) untuk dipisah. Putar dulu bila perlu."; return; }
        foreach (var p in targets) _job.SplitBook(p);
        Status = $"📖 {targets.Count} scan buku dipisah menjadi {targets.Count * 2} halaman (kiri/kanan).";
    }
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

    void UpdateSummary() => Summary = PrintPlan.Summary(JobPages.Count, _sides.Count, CurrentOptions());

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
            if (caps.MissingSources.Contains(SelectedSource)) notes.Add($"{SelectedSource.Name} tidak ada di driver");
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
            if (UsesCards(options.Layout))
            {
                BusyText = "Mencari kartu…";
                await DetectCardsAsync();
                var lost = pages.Select((p, i) => (p, i)).Where(x => x.p.Card == null && !IsCardSizedPage(x.p)).Select(x => x.i + 1).ToList();
                if (options.Layout == LayoutMode.IdCard && lost.Count > 0 && !_dialogs.Confirm($"Kartu tidak terdeteksi di halaman {string.Join(", ", lost)}.\nHalaman itu akan dicetak penuh (diperkecil), bukan ukuran kartu.\n\nTetap cetak?", "Copy ID Card"))
                { Status = "Cetak dibatalkan. Scan ulang kartu dengan tutup mesin tertutup."; return; }
            }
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
                var progress = new Progress<(int, int)>(t => BusyText = $"Mengirim {run.Description}: sisi {t.Item1} / {t.Item2}…");
                BusyText = $"Menyiapkan {run.Description}…";
                await _printer.PrintAsync(pages, options with { Copies = run.Copies }, JobName(pages), progress);
            }
            Status = $"✔ Terkirim ke {options.PrinterName}: {PrintPlan.Summary(pages.Count, SheetComposer.Compose(pages, options).Count, options)}";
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
