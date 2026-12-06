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

    public static string Summary(int pageCount, PrintOptions o)
    {
        int sheets = LayoutSheets(pageCount, o);
        string side = o.Duplex == DuplexMode.OneSided ? "1 sisi" : "2 sisi";
        return pageCount == 0
            ? "Belum ada halaman"
            : $"{pageCount} halaman · {side} · {sheets} lembar × {o.Copies} rangkap = {sheets * o.Copies} lembar {o.Paper.Key}";
    }

    public static int LayoutSheets(int pageCount, PrintOptions o) => PageLayout.SheetsPerCopy(pageCount, o.Duplex);
}
