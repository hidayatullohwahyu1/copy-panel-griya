using CopyPanel.Core.Models;
using CopyPanel.Core.Printing;

namespace CopyPanel.Core.Tests;

public class PrintPlanTests
{
    [Fact]
    public void Cetak_biasa_sekali_kirim()
    {
        var runs = PrintPlan.Create(5, printAndCheck: false);
        Assert.Single(runs);
        Assert.Equal(5, runs[0].Copies);
    }

    [Fact]
    public void Print_and_Check_satu_dulu_lalu_sisanya()
    {
        var runs = PrintPlan.Create(5, printAndCheck: true);
        Assert.Equal(new[] { 1, 4 }, runs.Select(r => r.Copies));
    }

    [Fact]
    public void Print_and_Check_satu_rangkap_cukup_sekali()
    {
        Assert.Single(PrintPlan.Create(1, true));
    }

    [Fact]
    public void Rangkap_nol_ditolak() => Assert.Throws<ArgumentOutOfRangeException>(() => PrintPlan.Create(0, false));

    [Fact]
    public void Ringkasan_menghitung_total_lembar()
    {
        var s = PrintPlan.Summary(5, 5, new PrintOptions { Copies = 3, Duplex = DuplexMode.LongEdge });
        Assert.Contains("3 lembar × 3 rangkap = 9 lembar", s);
    }
}
