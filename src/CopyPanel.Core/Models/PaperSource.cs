namespace CopyPanel.Core.Models;

/// <summary>
/// Sumber kertas (laci). <see cref="DriverOption"/> = nama pilihan <c>PageInputBin</c> di driver Canon
/// (psk:AutoSelect, psk:Manual, ns0000:Cassette1..4), dicocokkan tanpa memperhatikan prefix.
/// </summary>
public sealed record PaperSource(string Key, string Name, string DriverOption)
{
    public static readonly PaperSource Auto = new("AUTO", "Otomatis", "AutoSelect");
    public static readonly PaperSource Drawer1 = new("D1", "Laci 1", "Cassette1");
    public static readonly PaperSource Drawer2 = new("D2", "Laci 2", "Cassette2");
    public static readonly PaperSource Drawer3 = new("D3", "Laci 3", "Cassette3");
    public static readonly PaperSource Drawer4 = new("D4", "Laci 4", "Cassette4");
    /// <summary>Baki samping / multi-purpose tray (bypass), untuk kertas tebal, amplop, atau ukuran tak biasa.</summary>
    public static readonly PaperSource Bypass = new("MP", "Baki manual", "Manual");

    public static IReadOnlyList<PaperSource> All { get; } = new[] { Auto, Drawer1, Drawer2, Drawer3, Drawer4, Bypass };

    public static PaperSource FromKey(string? key) =>
        All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Auto;

    public override string ToString() => Name;
}
