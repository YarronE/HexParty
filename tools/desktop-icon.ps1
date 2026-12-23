# Draw the application's own hexagon and star at native taskbar sizes.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16,24,32,48,64,128,256
$blobs = New-Object 'System.Collections.Generic.List[byte[]]'
foreach ($n in $sizes) {
    $img = [Drawing.Bitmap]::new($n, $n)
    $g = [Drawing.Graphics]::FromImage($img)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform(($n / 50.0), ($n / 50.0))
    $hex = [Drawing.Point[]]@([Drawing.Point]::new(25,2),[Drawing.Point]::new(45,13),
        [Drawing.Point]::new(45,37),[Drawing.Point]::new(25,48),[Drawing.Point]::new(5,37),[Drawing.Point]::new(5,13))
    $star = [Drawing.Point[]]@([Drawing.Point]::new(25,8),[Drawing.Point]::new(30,20),[Drawing.Point]::new(42,25),
        [Drawing.Point]::new(30,30),[Drawing.Point]::new(25,42),[Drawing.Point]::new(20,30),
        [Drawing.Point]::new(8,25),[Drawing.Point]::new(20,20))
    $brush = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(6,21,33))
    $outline = [Drawing.Pen]::new([Drawing.Color]::FromArgb(246,213,152),2.7)
    $accent = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(99,239,222))
    $g.FillPolygon($brush,$hex)
    $g.DrawPolygon($outline,$hex)
    $g.FillPolygon($accent,$star)
    $m = [IO.MemoryStream]::new()
    $img.Save($m,[Drawing.Imaging.ImageFormat]::Png)
    $blobs.Add($m.ToArray())
    $m.Dispose()
    $brush.Dispose()
    $outline.Dispose()
    $accent.Dispose()
    $g.Dispose()
    $img.Dispose()
}
$target = Join-Path (Split-Path $PSScriptRoot -Parent) 'desktop/obj/hexparty.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create($target))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset = 6 + $sizes.Length * 16
    for ($i=0; $i -lt $sizes.Length; $i++) {
        $writer.Write([byte]($sizes[$i] % 256))
        $writer.Write([byte]($sizes[$i] % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$blobs[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $blobs[$i].Length
    }
    foreach ($bytes in $blobs) { $writer.Write([byte[]]$bytes) }
} finally { $writer.Dispose() }
