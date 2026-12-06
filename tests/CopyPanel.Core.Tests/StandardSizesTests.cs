using CopyPanel.Core.Models;

namespace CopyPanel.Core.Tests;

public class StandardSizesTests
{
    [Theory]
    [InlineData(210, 297, "A4")]
    [InlineData(297, 210, "A4")]          // mendatar
    [InlineData(211.5, 298.9, "A4")]      // hasil scan sedikit meleset
    [InlineData(215.9, 330.2, "F4")]
    [InlineData(216, 330, "F4")]
    [InlineData(215.9, 355.6, "Legal")]
    [InlineData(215.9, 279.4, "Letter")]
    [InlineData(148, 210, "A5")]
    [InlineData(297, 420, "A3")]
    [InlineData(182, 257, "B5")]
    [InlineData(85.6, 54, "KTP/ID card")]
    public void Ukuran_baku_dikenali(double w, double h, string name) =>
        Assert.Equal(name, StandardSizes.Recognize(new SizeMm(w, h))?.Name);

    [Fact]
    public void F4_tidak_tertukar_dengan_A4_atau_Legal()
    {
        Assert.Same(PaperSize.Flsc, StandardSizes.Recognize(new SizeMm(215.9, 330.2))!.Paper);
        Assert.Equal("A4", StandardSizes.Recognize(new SizeMm(210, 297))!.Name);
    }

    [Fact]
    public void Ukuran_tidak_baku_ditampilkan_dalam_mm()
    {
        Assert.Null(StandardSizes.Recognize(new SizeMm(200, 250)));
        Assert.Equal("200 × 250 mm", StandardSizes.Describe(new SizeMm(200, 250)));
    }

    [Fact]
    public void Keterangan_mendatar_dan_campuran()
    {
        Assert.Equal("A4 mendatar", StandardSizes.Describe(new SizeMm(297, 210)));
        Assert.Equal("A4, F4", StandardSizes.DescribeAll(new[] { new SizeMm(210, 297), new SizeMm(215.9, 330.2), new SizeMm(297, 210) }));
    }
}
