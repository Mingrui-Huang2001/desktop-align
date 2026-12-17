$ErrorActionPreference='Stop'
# Rebuilds ..\align.ico as a multi-size icon: 16..128 as 32bpp BGRA DIB entries,
# 256 as a PNG entry. Each size is drawn at its own resolution (never downscaled).
Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot '..\align.ico'
$bg  = [System.Drawing.Color]::FromArgb(26,46,62)
$fg  = [System.Drawing.Color]::FromArgb(108,218,183)

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size,$size,([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $radius = $size * 0.18
    $d = $radius * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0,0,$d,$d,180,90)
    $path.AddArc($size-$d,0,$d,$d,270,90)
    $path.AddArc($size-$d,$size-$d,$d,$d,0,90)
    $path.AddArc(0,$size-$d,$d,$d,90,90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush $bg),$path)
    # Original 64px design: 9px squares at offsets 13/28/43 -> scale to this size.
    $sq  = 9.0*$size/64.0
    $off = @(13,28,43) | ForEach-Object { $_*$size/64.0 }
    if($size -le 24) { $sq=[double][int][Math]::Round($sq); $off=@($off | ForEach-Object {[double][int][Math]::Round($_)}) }
    $brush = New-Object System.Drawing.SolidBrush $fg
    foreach($x in $off) { foreach($y in $off) { $g.FillRectangle($brush,[single]$x,[single]$y,[single]$sq,[single]$sq) } }
    $brush.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

function Get-DibEntry([System.Drawing.Bitmap]$bmp) {
    $w=$bmp.Width; $h=$bmp.Height
    $rect = New-Object System.Drawing.Rectangle 0,0,$w,$h
    $data = $bmp.LockBits($rect,[System.Drawing.Imaging.ImageLockMode]::ReadOnly,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride=[Math]::Abs($data.Stride)
    $topDown=New-Object byte[] ($stride*$h)
    [Runtime.InteropServices.Marshal]::Copy($data.Scan0,$topDown,0,$topDown.Length)
    $bmp.UnlockBits($data)
    $maskStride=[int][Math]::Floor(($w+31)/32)*4
    $ms=New-Object IO.MemoryStream
    $bw=New-Object IO.BinaryWriter $ms
    $bw.Write([int]40)          # BITMAPINFOHEADER size
    $bw.Write([int]$w)
    $bw.Write([int]($h*2))      # XOR + AND heights
    $bw.Write([int16]1)         # planes
    $bw.Write([int16]32)        # bpp
    $bw.Write([int]0)           # BI_RGB
    $bw.Write([int]($w*$h*4 + $maskStride*$h))
    $bw.Write([int]0);$bw.Write([int]0);$bw.Write([int]0);$bw.Write([int]0)
    for($y=$h-1;$y -ge 0;$y--) { $bw.Write($topDown,$y*$stride,$w*4) }   # bottom-up BGRA
    $bw.Write((New-Object byte[] ($maskStride*$h)))                      # AND mask: all zero -> use alpha
    $bw.Flush()
    return ,$ms.ToArray()
}

function Get-PngEntry([System.Drawing.Bitmap]$bmp) {
    $ms=New-Object IO.MemoryStream
    $bmp.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

$entries=@()
foreach($s in 16,20,24,32,40,48,64,96,128) { $b=New-IconBitmap $s; $entries+=,@($s,(Get-DibEntry $b)); $b.Dispose() }
$b256=New-IconBitmap 256; $entries+=,@(256,(Get-PngEntry $b256)); $b256.Dispose()

$fs=[IO.File]::Create($out)
$bw=New-Object IO.BinaryWriter $fs
$bw.Write([int16]0);$bw.Write([int16]1);$bw.Write([int16]$entries.Count)
$offset=6+16*$entries.Count
foreach($e in $entries) {
    $size=$e[0]; $img=$e[1]
    $bw.Write([byte]($size -band 0xFF)); $bw.Write([byte]($size -band 0xFF))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]$img.Length); $bw.Write([int]$offset)
    $offset+=$img.Length
}
foreach($e in $entries) { $bw.Write($e[1]) }
$bw.Flush(); $fs.Dispose()
Write-Output "Wrote $out ($((Get-Item $out).Length) bytes, $($entries.Count) frames)"
