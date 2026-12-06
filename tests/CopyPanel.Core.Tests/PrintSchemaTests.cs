using CopyPanel.Core.Models;
using CopyPanel.Core.Printing;

namespace CopyPanel.Core.Tests;

public class PrintSchemaTests
{
    // Potongan nyata dari PrintCapabilities Canon Generic Plus UFR II (iR-ADV 4235)
    const string Caps = """
        <psf:PrintCapabilities version="1" xmlns:psf="http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework"
            xmlns:psk="http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords">
          <psf:Feature name="psk:DocumentDuplex">
            <psf:Option name="psk:OneSided"/><psf:Option name="psk:TwoSidedLongEdge"/><psf:Option name="psk:TwoSidedShortEdge"/>
          </psf:Feature>
        </psf:PrintCapabilities>
        """;

    const string Ticket = """
        <?xml version="1.0" encoding="UTF-8"?>
        <psf:PrintTicket version="1" xmlns:psf="http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework"
            xmlns:k="http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords">
          <psf:Feature name="k:DocumentDuplex"><psf:Option name="k:TwoSidedLongEdge"/></psf:Feature>
          <psf:Feature name="k:PageOutputColor"><psf:Option name="k:Monochrome"/></psf:Feature>
        </psf:PrintTicket>
        """;

    [Fact]
    public void Pilihan_duplex_dokumen_terbaca_dari_capabilities()
    {
        var opts = PrintSchema.FeatureOptions(Caps, PrintSchema.DocumentDuplex);
        Assert.Equal(new[] { "OneSided", "TwoSidedLongEdge", "TwoSidedShortEdge" }, opts);
        Assert.Empty(PrintSchema.FeatureOptions(Caps, PrintSchema.JobDuplex));
    }

    [Fact]
    public void Set_mengganti_pilihan_lama_walau_prefix_berbeda()
    {
        Assert.Equal("TwoSidedLongEdge", PrintSchema.GetOption(Ticket, PrintSchema.DocumentDuplex));
        var t = PrintSchema.SetOption(Ticket, PrintSchema.DocumentDuplex, "OneSided");
        Assert.Equal("OneSided", PrintSchema.GetOption(t, PrintSchema.DocumentDuplex));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(t, "DocumentDuplex"));
        Assert.Equal("Monochrome", PrintSchema.GetOption(t, "PageOutputColor")); // fitur lain utuh
    }

    [Fact]
    public void Set_menambah_fitur_bila_belum_ada()
    {
        var t = PrintSchema.SetOption(Ticket, "JobDuplexAllDocumentsContiguously", "TwoSidedShortEdge");
        Assert.Equal("TwoSidedShortEdge", PrintSchema.GetOption(t, PrintSchema.JobDuplex));
    }

    [Theory]
    [InlineData(DuplexMode.OneSided, "OneSided")]
    [InlineData(DuplexMode.LongEdge, "TwoSidedLongEdge")]
    [InlineData(DuplexMode.ShortEdge, "TwoSidedShortEdge")]
    public void Nama_pilihan_duplex(DuplexMode d, string expected) => Assert.Equal(expected, PrintSchema.DuplexOption(d));
}

public class PrintSchemaMediaTests
{
    const string Caps = """
        <psf:PrintCapabilities version="1" xmlns:psf="http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework"
            xmlns:psk="http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords"
            xmlns:ns0000="http://www.canon.com/ns/printschema/oip/v200" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
          <psf:Feature name="psk:PageMediaSize">
            <psf:Option name="psk:NorthAmericaGermanLegalFanfold"><psf:ScoredProperty name="psk:MediaSizeWidth"><psf:Value>215900</psf:Value></psf:ScoredProperty></psf:Option>
            <psf:Option name="ns0000:Foolscap" constrained="psk:None">
              <psf:Property name="psk:DisplayName"><psf:Value>Foolscap/Folio</psf:Value></psf:Property>
              <psf:ScoredProperty name="psk:MediaSizeWidth"><psf:Value>215900</psf:Value></psf:ScoredProperty>
              <psf:ScoredProperty name="psk:MediaSizeHeight"><psf:Value>330200</psf:Value></psf:ScoredProperty>
            </psf:Option>
          </psf:Feature>
        </psf:PrintCapabilities>
        """;

    const string Ticket = """
        <psf:PrintTicket version="1" xmlns:psf="http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework"
            xmlns:psk="http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords">
          <psf:Feature name="psk:PageMediaSize"><psf:Option name="psk:ISOA4"/></psf:Feature>
        </psf:PrintTicket>
        """;

    [Fact]
    public void Foolscap_Canon_disalin_ke_tiket_dengan_namespace_dan_ukuran()
    {
        var t = PrintSchema.CopyOptionFromCapabilities(Ticket, Caps, "PageMediaSize", "Foolscap");
        Assert.NotNull(t);
        Assert.Contains("ns0000:Foolscap", t);
        Assert.Contains("xmlns:ns0000=\"http://www.canon.com/ns/printschema/oip/v200\"", t);
        Assert.Contains("330200", t);
        Assert.DoesNotContain("ISOA4", t);
        Assert.DoesNotContain("DisplayName", t);
    }

    [Fact]
    public void Pilihan_tidak_ada_menghasilkan_null() =>
        Assert.Null(PrintSchema.CopyOptionFromCapabilities(Ticket, Caps, "PageMediaSize", "ISOA3"));

    [Fact]
    public void Kertas_F4_mengutamakan_nama_Foolscap() =>
        Assert.Equal("Foolscap", CopyPanel.Core.Models.PaperSize.Flsc.DriverNames[0]);
}
