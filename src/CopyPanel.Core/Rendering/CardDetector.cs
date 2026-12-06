using CopyPanel.Core.Models;

namespace CopyPanel.Core.Rendering;

/// <summary>
/// Mencari kartu (KTP / ID card) pada hasil scan kaca berlatar putih. Hasilnya bagian halaman dalam mm,
/// termasuk kemiringannya, dan dipaskan ke ukuran KTP bila hampir sama (supaya tercetak tepat 85,6 × 54 mm).
/// </summary>
public static class CardDetector
{
    /// <summary>Resolusi yang cukup untuk deteksi (cepat, ±0,5 mm per piksel).</summary>
    public const double DetectDpi = 60;
    const double MinSideMm = 30;
    /// <summary>Sisi terpanjang benda yang masih dianggap kartu (mm). Halaman sekecil ini dianggap sudah berupa kartu.</summary>
    public const double MaxSideMm = 130;

    /// <summary>
    /// Cari kartu di halaman dokumen. Halaman yang sendirinya seukuran kartu (scan dengan ukuran khusus) tidak perlu dipotong: null.
    /// </summary>
    public static PageRegion? DetectOnPage(IDocumentSource source, int pageIndex)
    {
        var size = source.GetPageSize(pageIndex);
        if (Math.Max(size.Width, size.Height) <= MaxSideMm) return null;
        return Detect(source.Render(pageIndex, DetectDpi, grayscale: true));
    }

    /// <summary>Null bila tidak ada benda seukuran kartu.</summary>
    public static PageRegion? Detect(RasterImage image)
    {
        var gray = image.ToGray();
        int w = gray.Width, h = gray.Height;
        var px = gray.Pixels;
        double mmPerPx = 25.4 / gray.Dpi;

        int threshold = BackgroundThreshold(px, w, h, gray.Stride);
        var mask = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) mask[y * w + x] = px[y * gray.Stride + x] < threshold;
        // Tutup celah kecil (tulisan putih di kartu, tepi pucat) dengan dilasi 2×.
        mask = Dilate(Dilate(mask, w, h), w, h);

        var best = LargestCardSizedComponent(mask, w, h, mmPerPx);
        if (best == null) return null;

        var hull = ConvexHull(EdgePoints(best, w, h));
        if (hull.Count < 3) return null;
        var r = MinAreaRect(hull);
        // Dilasi menambah ±2 piksel di tiap sisi.
        double width = (r.Width - 4) * mmPerPx, height = (r.Height - 4) * mmPerPx;
        if (Math.Min(width, height) < MinSideMm || Math.Max(width, height) > MaxSideMm) return null;
        var region = new PageRegion(r.CenterX * mmPerPx, r.CenterY * mmPerPx, width, height, r.AngleDeg);
        return region.SnapToIdCard();
    }

    /// <summary>Batas gelap: sedikit di bawah tingkat putih latar (persentil 90).</summary>
    static int BackgroundThreshold(byte[] px, int w, int h, int stride)
    {
        var hist = new int[256];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) hist[px[y * stride + x]]++;
        long total = (long)w * h, acc = 0;
        int bg = 255;
        for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= total * 0.90) { bg = i; break; } }
        return Math.Max(60, bg - 22);
    }

    static List<int>? LargestCardSizedComponent(bool[] mask, int w, int h, double mmPerPx)
    {
        var seen = new bool[mask.Length];
        var stack = new Stack<int>();
        List<int>? best = null;
        for (int s = 0; s < mask.Length; s++)
        {
            if (!mask[s] || seen[s]) continue;
            var comp = new List<int>();
            stack.Push(s); seen[s] = true;
            int minx = int.MaxValue, maxx = 0, miny = int.MaxValue, maxy = 0;
            while (stack.Count > 0)
            {
                int p = stack.Pop(); comp.Add(p);
                int x = p % w, y = p / w;
                minx = Math.Min(minx, x); maxx = Math.Max(maxx, x); miny = Math.Min(miny, y); maxy = Math.Max(maxy, y);
                if (x > 0 && mask[p - 1] && !seen[p - 1]) { seen[p - 1] = true; stack.Push(p - 1); }
                if (x < w - 1 && mask[p + 1] && !seen[p + 1]) { seen[p + 1] = true; stack.Push(p + 1); }
                if (y > 0 && mask[p - w] && !seen[p - w]) { seen[p - w] = true; stack.Push(p - w); }
                if (y < h - 1 && mask[p + w] && !seen[p + w]) { seen[p + w] = true; stack.Push(p + w); }
            }
            double bw = (maxx - minx + 1) * mmPerPx, bh = (maxy - miny + 1) * mmPerPx;
            // Kotak pembatas kartu miring bisa sampai ±1,4× sisi panjang.
            if (Math.Min(bw, bh) < MinSideMm * 0.8 || Math.Max(bw, bh) > MaxSideMm * 1.4) continue;
            if (best == null || comp.Count > best.Count) best = comp;
        }
        return best != null && best.Count >= 50 ? best : null;
    }

    static List<(double X, double Y)> EdgePoints(List<int> comp, int w, int h)
    {
        var inComp = new HashSet<int>(comp);
        var pts = new List<(double, double)>();
        foreach (int p in comp)
        {
            int x = p % w, y = p / w;
            bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1 ||
                        !inComp.Contains(p - 1) || !inComp.Contains(p + 1) || !inComp.Contains(p - w) || !inComp.Contains(p + w);
            if (!edge) continue;
            pts.Add((x, y)); pts.Add((x + 1, y)); pts.Add((x, y + 1)); pts.Add((x + 1, y + 1));
        }
        return pts;
    }

    static List<(double X, double Y)> ConvexHull(List<(double X, double Y)> pts)
    {
        var p = pts.Distinct().OrderBy(v => v.X).ThenBy(v => v.Y).ToList();
        if (p.Count < 3) return p;
        static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<(double X, double Y)>();
        foreach (var v in p) { while (hull.Count >= 2 && Cross(hull[^2], hull[^1], v) <= 0) hull.RemoveAt(hull.Count - 1); hull.Add(v); }
        int lower = hull.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--)
        {
            var v = p[i];
            while (hull.Count >= lower && Cross(hull[^2], hull[^1], v) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(v);
        }
        hull.RemoveAt(hull.Count - 1);
        return hull;
    }

    readonly record struct Rect(double CenterX, double CenterY, double Width, double Height, double AngleDeg);

    /// <summary>Persegi panjang terkecil yang membungkus (rotating calipers); sisi "lebar" = yang paling mendatar (sudut −45°..45°).</summary>
    static Rect MinAreaRect(List<(double X, double Y)> hull)
    {
        double bestArea = double.MaxValue;
        Rect best = default;
        for (int i = 0; i < hull.Count; i++)
        {
            var (ax, ay) = hull[i];
            var (bx, by) = hull[(i + 1) % hull.Count];
            double ang = Math.Atan2(by - ay, bx - ax);
            if (Math.Abs(bx - ax) + Math.Abs(by - ay) < 1e-9) continue;
            while (ang > Math.PI / 4) ang -= Math.PI / 2;
            while (ang <= -Math.PI / 4) ang += Math.PI / 2;
            double ux = Math.Cos(ang), uy = Math.Sin(ang), vx = -uy, vy = ux;
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var (x, y) in hull)
            {
                double a = x * ux + y * uy, b = x * vx + y * vy;
                minU = Math.Min(minU, a); maxU = Math.Max(maxU, a); minV = Math.Min(minV, b); maxV = Math.Max(maxV, b);
            }
            double area = (maxU - minU) * (maxV - minV);
            if (area < bestArea)
            {
                bestArea = area;
                double cu = (minU + maxU) / 2, cv = (minV + maxV) / 2;
                best = new Rect(cu * ux + cv * vx, cu * uy + cv * vy, maxU - minU, maxV - minV, ang * 180 / Math.PI);
            }
        }
        return best;
    }

    static bool[] Dilate(bool[] m, int w, int h)
    {
        var r = new bool[m.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int p = y * w + x;
                r[p] = m[p] || (x > 0 && m[p - 1]) || (x < w - 1 && m[p + 1]) || (y > 0 && m[p - w]) || (y < h - 1 && m[p + w]);
            }
        return r;
    }
}
