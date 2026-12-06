using System.Text;

namespace CopyPanel.Core.Tests;

/// <summary>Membuat PDF uji kecil: tiap halaman punya ukuran (mm) sendiri dan satu kotak hitam di pojok kiri-atas.</summary>
public static class TestPdf
{
    public static void Write(string path, params (double wMm, double hMm)[] pages)
    {
        var objs = new List<string>();
        int n = pages.Length;
        // 1 catalog, 2 pages, lalu per halaman: page obj + content obj
        objs.Add("<< /Type /Catalog /Pages 2 0 R >>");
        var kids = string.Join(" ", Enumerable.Range(0, n).Select(i => $"{3 + i * 2} 0 R"));
        objs.Add($"<< /Type /Pages /Kids [{kids}] /Count {n} >>");
        foreach (var (w, h) in pages)
        {
            double pw = w / 25.4 * 72, ph = h / 25.4 * 72;
            int contentId = objs.Count + 2;
            objs.Add(FormattableString.Invariant($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pw:0.##} {ph:0.##}] /Contents {contentId} 0 R >>"));
            var content = FormattableString.Invariant($"0 0 0 rg 0 {ph - 72:0.##} 72 72 re f\n");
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
        File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
    }
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cptest_" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}
