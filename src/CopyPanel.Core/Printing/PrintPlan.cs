using CopyPanel.Core.Layout;
using CopyPanel.Core.Models;

namespace CopyPanel.Core.Printing;

/// <summary>Satu kiriman ke printer.</summary>
public sealed record PrintRun(int Copies, string Description);

/// <summary>Rencana cetak: normal (sekali kirim) atau Print &amp; Check (1 rangkap dulu, sisanya setelah dicek).</summary>
public static class PrintPlan
{
    public static IReadOnlyList<PrintRun> Create(int copies, bool printAndCheck)
    {
        if (copies < 1) throw new ArgumentOutOfRangeException(nameof(copies), "Rangkap minimal 1.");
        if (!printAndCheck || copies == 1)
            return new[] { new PrintRun(copies, copies == 1 ? "1 rangkap" : $"{copies} rangkap") };
        return new[] { new PrintRun(1, "rangkap contoh"), new PrintRun(copies - 1, $"sisa {copies - 1} rangkap") };
    }

    /// <summary>Ringkasan halaman, sisi, dan total lembar. <paramref name="sideCount"/> = jumlah sisi cetak setelah N on 1 / ID card.</summary>
    public static string Summary(int pageCount, int sideCount, PrintOptions o)
    {
        if (pageCount == 0) return "Belum ada halaman";
        int sheets = PageLayout.SheetsPerCopy(sideCount, o.Duplex);
        string side = o.Duplex == DuplexMode.OneSided ? "1 sisi" : "2 sisi";
        string layout = o.Layout switch
        {
            LayoutMode.Normal => "",
            LayoutMode.IdCard => " · ID card",
            LayoutMode.Booklet => " · booklet",
            LayoutMode.Repeat4 => " · ulang 2×2",
            LayoutMode.Repeat9 => " · ulang 3×3",
            LayoutMode.RepeatAuto => " · ulang otomatis",
            _ => $" · {o.Layout.PagesPerSide()} on 1",
        };
        string source = o.Source == PaperSource.Auto ? "" : $" · {o.Source.Name}";
        return $"{pageCount} halaman{layout} · {side} · {sheets} lembar × {o.Copies} rangkap = {sheets * o.Copies} lembar {o.Paper.Key}{source}";
    }
}
