using System.Text;

namespace CopyPanel.Core.Infrastructure;

/// <summary>PDF uji kecil: tiap halaman berukuran (mm) tertentu, kotak hitam 1 inci di kiri-atas dan bingkai tipis.</summary>
public static class SamplePdf
{
    public static void Write(string path, params (double wMm, double hMm)[] pages) =>
        WriteCore(path, pages.Select(p => (p.wMm, p.hMm, (string?)null)).ToArray());

    /// <summary>Scan kaca A4 tiruan berisi satu kartu abu-abu seukuran KTP (pusat mm dari kiri-atas, miring searah jarum jam).</summary>
    public static void WriteCardScan(string path, double cxMm, double cyMm, double angleDeg)
    {
        const double pt = 72 / 25.4;
        double a = -angleDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        double w = 85.6 * pt, h = 53.98 * pt;
        var content = FormattableString.Invariant(
            $"q {c:0.#####} {s:0.#####} {-s:0.#####} {c:0.#####} {cxMm * pt:0.##} {(297 - cyMm) * pt:0.##} cm 0.6 g {-w / 2:0.##} {-h / 2:0.##} {w:0.##} {h:0.##} re f 1 g -60 -5 120 6 re f Q\n");
        WriteCore(path, new[] { (210.0, 297.0, (string?)content) });
    }

    static void WriteCore(string path, (double wMm, double hMm, string? content)[] pages)
    {
        var objs = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(0, pages.Length).Select(i => $"{3 + i * 2} 0 R"))}] /Count {pages.Length} >>",
        };
        foreach (var (w, h, custom) in pages)
        {
            double pw = w / 25.4 * 72, ph = h / 25.4 * 72;
            int contentId = objs.Count + 2;
            objs.Add(FormattableString.Invariant($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pw:0.##} {ph:0.##}] /Contents {contentId} 0 R >>"));
            var content = custom ?? FormattableString.Invariant($"0 0 0 rg 0 {ph - 72:0.##} 72 72 re f\n1 w 14.17 14.17 {pw - 28.35:0.##} {ph - 28.35:0.##} re S\n");
            objs.Add($"<< /Length {content.Length} >>\nstream\n{content}endstream");
        }
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objs.Count; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n");
        }
        int xref = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
    }
}
