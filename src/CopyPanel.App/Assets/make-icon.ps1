param([string]$OutIco, [string]$PreviewPng)
# Ikon "Rp" Kasir Griya: kotak membulat hijau emerald, tulisan Rp putih tebal. Menghasilkan .ico multi-ukuran (PNG di dalamnya).
Add-Type -AssemblyName System.Drawing

function New-RpBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)

    $m = [Math]::Max(0, [Math]::Round($s * 0.03))
    $w = $s - 2 * $m
    $r = [Math]::Max(2, $w * 0.22)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($m, $m, $d, $d, 180, 90)
    $path.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $path.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90)
    $path.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF $m, $m, $w, $w
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.ColorTranslator]::FromHtml('#475569')), ([System.Drawing.ColorTranslator]::FromHtml('#0F172A')), 60
    $g.FillPath($brush, $path)

    # Tulisan "Rp" sebesar mungkin di dalam kotak (lebar ±78%).
    $fmt = [System.Drawing.StringFormat]::GenericTypographic
    $size = [single]($s * 0.6)
    while ($true) {
        $font = New-Object System.Drawing.Font 'Segoe UI', $size, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
        $ts = $g.MeasureString('CP', $font, 10000, $fmt)
        if ($ts.Width -le $w * 0.80 -or $size -le 4) { break }
        $font.Dispose(); $size -= [single]([Math]::Max(0.25, $s / 128))
    }
    # Pusatkan berdasarkan bentuk huruf (bukan kotak teks) agar benar-benar di tengah.
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $gp.AddString('CP', $font.FontFamily, [int]$font.Style, $size, (New-Object System.Drawing.PointF 0, 0), $fmt)
    $b = $gp.GetBounds()
    $mx = New-Object System.Drawing.Drawing2D.Matrix
    $mx.Translate(($s - $b.Width) / 2 - $b.X, ($s - $b.Height) / 2 - $b.Y)
    $gp.Transform($mx)
    $g.FillPath([System.Drawing.Brushes]::White, $gp)
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
# 256 px disimpan sebagai PNG; ukuran lain sebagai bitmap 32-bit klasik (dibaca semua versi Windows/WinForms).
function Get-DibBytes($bmp) {
    $s = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ms)
    $w.Write([UInt32]40); $w.Write([Int32]$s); $w.Write([Int32]($s * 2)); $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]0); $w.Write([UInt32]0); $w.Write([Int32]0); $w.Write([Int32]0); $w.Write([UInt32]0); $w.Write([UInt32]0)
    for ($y = $s - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $s; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
    $w.Write((New-Object byte[] ($maskRow * $s)))
    $w.Flush()
    return , $ms.ToArray()
}

$pngs = foreach ($s in $sizes) {
    $bmp = New-RpBitmap $s
    if ($s -ge 256) {
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        if ($PreviewPng) { $bmp.Save($PreviewPng, [System.Drawing.Imaging.ImageFormat]::Png) }
        $bytes = $ms.ToArray()
    } else { $bytes = Get-DibBytes $bmp }
    $bmp.Dispose()
    , $bytes
}

$fs = [System.IO.File]::Create($OutIco)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset); $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
"ok $OutIco"
