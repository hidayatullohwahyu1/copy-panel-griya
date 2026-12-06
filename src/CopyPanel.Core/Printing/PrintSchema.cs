using System.Xml.Linq;
using CopyPanel.Core.Models;

namespace CopyPanel.Core.Printing;

/// <summary>
/// Membaca/menulis fitur Print Schema (XML PrintTicket/PrintCapabilities) secara langsung.
/// Diperlukan karena driver Canon Generic Plus UFR II menaruh bolak-balik di <c>psk:DocumentDuplex</c>,
/// yang tidak dibaca oleh properti <c>PrintTicket.Duplexing</c> milik .NET (hanya tingkat job).
/// </summary>
public static class PrintSchema
{
    public static readonly XNamespace Psf = "http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework";
    public static readonly XNamespace Psk = "http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords";

    public const string DocumentDuplex = "DocumentDuplex";
    public const string JobDuplex = "JobDuplexAllDocumentsContiguously";

    public static string DuplexOption(DuplexMode d) => d switch
    {
        DuplexMode.LongEdge => "TwoSidedLongEdge",
        DuplexMode.ShortEdge => "TwoSidedShortEdge",
        _ => "OneSided",
    };

    /// <summary>Nama pilihan (tanpa prefix) dari sebuah fitur keyword psk di PrintCapabilities.</summary>
    public static IReadOnlyList<string> FeatureOptions(string capabilitiesXml, string pskFeature)
    {
        var doc = XDocument.Parse(capabilitiesXml);
        var f = FindFeature(doc, pskFeature);
        return f == null ? Array.Empty<string>() :
            f.Elements(Psf + "Option").Select(o => Resolve(o, (string?)o.Attribute("name"))).Where(n => n.ns == Psk).Select(n => n.local).ToList();
    }

    /// <summary>Nama pilihan (tanpa prefix, namespace apa pun — mis. Cassette1 milik Canon) dari fitur psk.</summary>
    public static IReadOnlyList<string> FeatureOptionLocalNames(string capabilitiesXml, string pskFeature)
    {
        var f = FindFeature(XDocument.Parse(capabilitiesXml), pskFeature);
        return f == null ? Array.Empty<string>() :
            f.Elements(Psf + "Option").Select(o => Resolve(o, (string?)o.Attribute("name")).local).ToList();
    }

    public static string? GetOption(string ticketXml, string pskFeature)
    {
        var f = FindFeature(XDocument.Parse(ticketXml), pskFeature);
        var o = f?.Element(Psf + "Option");
        if (o == null) return null;
        var (ns, local) = Resolve(o, (string?)o.Attribute("name"));
        return ns == Psk ? local : null;
    }

    /// <summary>Nama pilihan (tanpa prefix, namespace apa pun) dari fitur psk di PrintTicket.</summary>
    public static string? GetOptionLocalName(string ticketXml, string pskFeature)
    {
        var o = FindFeature(XDocument.Parse(ticketXml), pskFeature)?.Element(Psf + "Option");
        return o == null ? null : Resolve(o, (string?)o.Attribute("name")).local;
    }

    /// <summary>Tetapkan pilihan fitur (mengganti yang lama). Hasilnya XML PrintTicket baru.</summary>
    public static string SetOption(string ticketXml, string pskFeature, string pskOption)
    {
        var doc = XDocument.Parse(ticketXml);
        var root = doc.Root ?? throw new InvalidDataException("PrintTicket kosong.");
        var prefix = root.GetPrefixOfNamespace(Psk);
        if (prefix == null) { prefix = "psk"; root.SetAttributeValue(XNamespace.Xmlns + prefix, Psk.NamespaceName); }
        FindFeature(doc, pskFeature)?.Remove();
        root.Add(new XElement(Psf + "Feature", new XAttribute("name", $"{prefix}:{pskFeature}"),
            new XElement(Psf + "Option", new XAttribute("name", $"{prefix}:{pskOption}"))));
        return doc.Declaration + doc.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// Salin pilihan <paramref name="optionLocalName"/> (namespace apa pun, mis. ns0000:Foolscap milik Canon) dari
    /// PrintCapabilities ke PrintTicket, lengkap dengan properti ukurannya. Null bila pilihan tidak ada.
    /// </summary>
    public static string? CopyOptionFromCapabilities(string ticketXml, string capabilitiesXml, string pskFeature, string optionLocalName)
    {
        var caps = XDocument.Parse(capabilitiesXml);
        var capFeature = FindFeature(caps, pskFeature);
        var capOption = capFeature?.Elements(Psf + "Option").FirstOrDefault(o =>
            string.Equals(Resolve(o, (string?)o.Attribute("name")).local, optionLocalName, StringComparison.OrdinalIgnoreCase));
        if (capFeature == null || capOption == null) return null;

        var doc = XDocument.Parse(ticketXml);
        var root = doc.Root ?? throw new InvalidDataException("PrintTicket kosong.");
        // Prefix yang dipakai di nilai QName harus dikenal di tiket; salin deklarasinya dari capabilities.
        foreach (var a in caps.Root!.Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.Xmlns))
        {
            var existing = root.GetNamespaceOfPrefix(a.Name.LocalName);
            if (existing == null) root.SetAttributeValue(a.Name, a.Value);
            else if (existing.NamespaceName != a.Value) return null; // bentrok prefix: jangan ambil risiko
        }
        FindFeature(doc, pskFeature)?.Remove();
        var option = new XElement(capOption);
        option.Elements(Psf + "Property").Where(p => ((string?)p.Attribute("name"))?.EndsWith("DisplayName") == true).Remove();
        option.Attributes("constrained").Remove();
        root.Add(new XElement(Psf + "Feature", new XAttribute("name", (string)capFeature.Attribute("name")!), option));
        return doc.Declaration + doc.ToString(SaveOptions.DisableFormatting);
    }

    static XElement? FindFeature(XDocument doc, string pskFeature) =>
        doc.Root?.Elements(Psf + "Feature").FirstOrDefault(f =>
        {
            var (ns, local) = Resolve(f, (string?)f.Attribute("name"));
            return ns == Psk && local == pskFeature;
        });

    static (XNamespace? ns, string local) Resolve(XElement context, string? qname)
    {
        if (string.IsNullOrEmpty(qname)) return (null, "");
        int i = qname.IndexOf(':');
        if (i < 0) return (null, qname);
        return (context.GetNamespaceOfPrefix(qname[..i]), qname[(i + 1)..]);
    }
}
