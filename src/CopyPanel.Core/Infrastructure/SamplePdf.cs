using System.Text;

namespace CopyPanel.Core.Infrastructure;

/// <summary>PDF uji kecil: tiap halaman berukuran (mm) tertentu, kotak hitam 1 inci di kiri-atas dan bingkai tipis.</summary>
public static class SamplePdf
{
    public static void Write(string path, params (double wMm, double hMm)[] pages)
    {
        var objs = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(0, pages.Length).Select(i => $"{3 + i * 2} 0 R"))}] /Count {pages.Length} >>",
        };
        foreach (var (w, h) in pages)
        {
            double pw = w / 25.4 * 72, ph = h / 25.4 * 72;
            int contentId = objs.Count + 2;
            objs.Add(FormattableString.Invariant($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pw:0.##} {ph:0.##}] /Contents {contentId} 0 R >>"));
            var content = FormattableString.Invariant($"0 0 0 rg 0 {ph - 72:0.##} 72 72 re f\n1 w 14.17 14.17 {pw - 28.35:0.##} {ph - 28.35:0.##} re S\n");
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
