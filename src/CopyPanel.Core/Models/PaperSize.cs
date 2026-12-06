namespace CopyPanel.Core.Models;

/// <summary>Ukuran kertas dalam milimeter (selalu tegak/portrait).</summary>
public sealed record PaperSize(string Key, string Name, double WidthMm, double HeightMm, params string[] DriverNames)
{
    public static readonly PaperSize A4 = new("A4", "A4", 210, 297, "ISOA4");
    /// <summary>Folio Canon (FLSC) = 8,5 × 13 inci. Di toko disebut F4.</summary>
    public static readonly PaperSize Flsc = new("FLSC", "F4 / Folio (FLSC)", 215.9, 330.2, "Foolscap", "FLSC", "Folio");
    public static readonly PaperSize A5 = new("A5", "A5", 148, 210, "ISOA5");
    public static readonly PaperSize A3 = new("A3", "A3", 297, 420, "ISOA3");
    public static readonly PaperSize Letter = new("LTR", "Letter", 215.9, 279.4, "NorthAmericaLetter");
    public static readonly PaperSize Legal = new("LGL", "Legal", 215.9, 355.6, "NorthAmericaLegal");

    public static IReadOnlyList<PaperSize> All { get; } = new[] { A4, Flsc, A5, A3, Letter, Legal };

    public static PaperSize FromKey(string? key) =>
        All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) ?? A4;

    public override string ToString() => Name;
}
