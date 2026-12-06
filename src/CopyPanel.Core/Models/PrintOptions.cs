namespace CopyPanel.Core.Models;

public enum DuplexMode { OneSided, LongEdge, ShortEdge }

/// <summary>Auto = ukuran asli bila muat, diperkecil bila tidak muat. Actual = selalu 100%. Fit = selalu dipaskan ke kertas.</summary>
public enum ScaleMode { Auto, Actual, Fit }

public enum ColorMode { Monochrome, Color }

/// <summary>Susunan halaman per sisi kertas (menu N on 1 dan Copy ID Card di mesin).</summary>
public enum LayoutMode { Normal, TwoUp, FourUp, EightUp, IdCard }

/// <summary>Jenis original, seperti menu Original Type di mesin.</summary>
public enum OriginalType { TextPhoto, Text, Photo }

/// <summary>Olah gambar: kepekatan (Density) −4..+4, ketajaman (Sharpness) −3..+3, dan jenis original.</summary>
public sealed record ImageAdjustments(int Density = 0, int Sharpness = 0, OriginalType Type = OriginalType.TextPhoto)
{
    public const int MaxDensity = 4, MaxSharpness = 3;
    public static readonly ImageAdjustments None = new();

    public ImageAdjustments Clamped() => this with
    {
        Density = Math.Clamp(Density, -MaxDensity, MaxDensity),
        Sharpness = Math.Clamp(Sharpness, -MaxSharpness, MaxSharpness),
    };
}

/// <summary>Pengaturan cetak satu job. Semua ukuran dalam mm.</summary>
public sealed record PrintOptions
{
    public string PrinterName { get; init; } = "";
    public PaperSize Paper { get; init; } = PaperSize.A4;
    public PaperSource Source { get; init; } = PaperSource.Auto;
    public int Copies { get; init; } = 1;
    public DuplexMode Duplex { get; init; } = DuplexMode.OneSided;
    public ScaleMode Scale { get; init; } = ScaleMode.Auto;
    public ColorMode Color { get; init; } = ColorMode.Monochrome;
    public LayoutMode Layout { get; init; } = LayoutMode.Normal;
    public ImageAdjustments Adjust { get; init; } = ImageAdjustments.None;
    public bool Collate { get; init; } = true;
    public bool AutoRotate { get; init; } = true;
    public int RenderDpi { get; init; } = 300;
}

public static class LayoutModes
{
    /// <summary>Jumlah halaman job per sisi kertas.</summary>
    public static int PagesPerSide(this LayoutMode m) => m switch
    {
        LayoutMode.TwoUp or LayoutMode.IdCard => 2,
        LayoutMode.FourUp => 4,
        LayoutMode.EightUp => 8,
        _ => 1,
    };
}
