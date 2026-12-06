namespace CopyPanel.Core.Models;

public enum DuplexMode { OneSided, LongEdge, ShortEdge }

/// <summary>Auto = ukuran asli bila muat, diperkecil bila tidak muat. Actual = selalu 100%. Fit = selalu dipaskan ke kertas.</summary>
public enum ScaleMode { Auto, Actual, Fit }

public enum ColorMode { Monochrome, Color }

/// <summary>Pengaturan cetak satu job. Semua ukuran dalam mm.</summary>
public sealed record PrintOptions
{
    public string PrinterName { get; init; } = "";
    public PaperSize Paper { get; init; } = PaperSize.A4;
    public int Copies { get; init; } = 1;
    public DuplexMode Duplex { get; init; } = DuplexMode.OneSided;
    public ScaleMode Scale { get; init; } = ScaleMode.Auto;
    public ColorMode Color { get; init; } = ColorMode.Monochrome;
    public bool Collate { get; init; } = true;
    public bool AutoRotate { get; init; } = true;
    public int RenderDpi { get; init; } = 300;
}
