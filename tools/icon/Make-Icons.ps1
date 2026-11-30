# Makes the launcher's icons from the Wars & Zombies logo (design/icon/wz-logo.png, the owner's pick, 30.11.2026).
# The logo is wide, so it sits on a dark rounded tile in the launcher's Steel colours.
#   src/WzSync.App/Assets/icon.ico      Windows exe icon (16-256 px)
#   src/WzSync.App/Assets/icon.png      window icon on Windows and Linux (256 px)
#   src/WzSync.App/Assets/AppIcon.icns  macOS app bundle icon (Apple's margins, 32-1024 px)
# Windows PowerShell 5.1: powershell -NoProfile -ExecutionPolicy Bypass -File tools/icon/Make-Icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$logo = [Drawing.Image]::FromFile((Join-Path $root 'design/icon/wz-logo.png'))
$assets = Join-Path $root 'src/WzSync.App/Assets'
[void][IO.Directory]::CreateDirectory($assets)

# One square icon of $size pixels: a tile inset by $margin (fraction of the size) with corner radius $radius (fraction of
# the tile), filled Surface #1C232B with a Line #33404C edge, and the logo fitted across it.
function New-Icon([int] $size, [double] $margin, [double] $radius) {
    $bitmap = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
    $inset = [Math]::Round($size * $margin); $tile = $size - 2 * $inset; $r = [Math]::Max(1.0, $tile * $radius)
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc($inset, $inset, 2 * $r, 2 * $r, 180, 90)
    $path.AddArc($inset + $tile - 2 * $r, $inset, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($inset + $tile - 2 * $r, $inset + $tile - 2 * $r, 2 * $r, 2 * $r, 0, 90)
    $path.AddArc($inset, $inset + $tile - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 0x1C, 0x23, 0x2B))), $path)
    $edge = [Math]::Max(1.0, $size / 128.0)
    $g.DrawPath((New-Object Drawing.Pen ([Drawing.Color]::FromArgb(255, 0x33, 0x40, 0x4C)), $edge), $path)
    $width = $tile * 0.88; $height = $width * $logo.Height / $logo.Width
    $g.DrawImage($logo, [single]($inset + ($tile - $width) / 2), [single]($inset + ($tile - $height) / 2), [single]$width, [single]$height)
    $g.Dispose()
    $stream = New-Object IO.MemoryStream
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png); $bitmap.Dispose()
    return ,$stream.ToArray()
}

function Write-BigEndian([IO.BinaryWriter] $w, [uint32] $value) {
    $w.Write([byte](($value -shr 24) -band 0xFF)); $w.Write([byte](($value -shr 16) -band 0xFF))
    $w.Write([byte](($value -shr 8) -band 0xFF)); $w.Write([byte]($value -band 0xFF))
}

# Windows: a tile that nearly fills the square. ICO with PNG entries (Windows Vista and later read them at every size).
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @($sizes | ForEach-Object { ,(New-Icon $_ 0.02 0.16) })
$ico = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$edge); $w.Write([byte]$edge); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $w.Write($image) }
$w.Flush(); [IO.File]::WriteAllBytes((Join-Path $assets 'icon.ico'), $ico.ToArray())
[IO.File]::WriteAllBytes((Join-Path $assets 'icon.png'), $images[-1])

# macOS: Apple's icon grid (the tile is 824 of 1024 with a 185 corner). ICNS with PNG entries.
$types = [ordered]@{ ic11 = 32; ic12 = 64; ic07 = 128; ic13 = 256; ic08 = 256; ic14 = 512; ic09 = 512; ic10 = 1024 }
$entries = @($types.GetEnumerator() | ForEach-Object { [pscustomobject]@{ Type = $_.Key; Data = (New-Icon $_.Value 0.09765625 0.2245) } })
$icns = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $icns
$w.Write([Text.Encoding]::ASCII.GetBytes('icns'))
Write-BigEndian $w ([uint32](8 + ($entries | ForEach-Object { 8 + $_.Data.Length } | Measure-Object -Sum).Sum))
foreach ($entry in $entries) {
    $w.Write([Text.Encoding]::ASCII.GetBytes($entry.Type)); Write-BigEndian $w ([uint32](8 + $entry.Data.Length)); $w.Write($entry.Data)
}
$w.Flush(); [IO.File]::WriteAllBytes((Join-Path $assets 'AppIcon.icns'), $icns.ToArray())
[IO.File]::WriteAllBytes((Join-Path $root 'design/icon/preview-mac-1024.png'), (New-Icon 1024 0.09765625 0.2245))
$logo.Dispose()
Get-ChildItem -LiteralPath $assets | ForEach-Object { '{0}  {1:N0} bytes' -f $_.Name, $_.Length }
