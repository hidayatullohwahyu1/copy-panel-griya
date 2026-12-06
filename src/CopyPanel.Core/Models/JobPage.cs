namespace CopyPanel.Core.Models;

/// <summary>Satu halaman di dalam job: menunjuk ke halaman tertentu dari file sumber, plus putaran manual.</summary>
public sealed class JobPage
{
    public Guid Id { get; } = Guid.NewGuid();
    public SourceDocument Document { get; }
    public int PageIndex { get; }
    /// <summary>Putaran manual searah jarum jam: 0, 90, 180, 270.</summary>
    public int Rotation { get; private set; }

    public JobPage(SourceDocument document, int pageIndex, int rotation = 0)
    {
        if (pageIndex < 0 || pageIndex >= document.PageCount) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        Document = document; PageIndex = pageIndex; Rotation = NormalizeRotation(rotation);
    }

    public SizeMm OriginalSize => Document.Source.GetPageSize(PageIndex);

    /// <summary>Letak kartu di halaman ini (hasil deteksi untuk Copy ID Card). Null = belum/ tidak terdeteksi.</summary>
    public PageRegion? Card { get; set; }
    /// <summary>Deteksi kartu sudah dicoba (berhasil atau tidak), supaya tidak diulang.</summary>
    public bool CardChecked { get; set; }

    public void RotateClockwise() => Rotation = NormalizeRotation(Rotation + 90);

    public static int NormalizeRotation(int deg) => ((deg % 360) + 360) % 360 / 90 * 90;

    public string Label => $"{Document.DisplayName} · hal {PageIndex + 1}";
}

public readonly record struct SizeMm(double Width, double Height)
{
    public bool IsLandscape => Width > Height;
    public SizeMm Rotated(int deg) => (deg / 90) % 2 == 1 ? new(Height, Width) : this;
    public override string ToString() => $"{Width:0.#} × {Height:0.#} mm";
}
