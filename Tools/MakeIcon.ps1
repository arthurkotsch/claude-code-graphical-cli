# Erzeugt Assets\app.ico: pixeliges Orange-Maskottchen im Claude-Code-Stil + "2" daneben (eigene Nachzeichnung)
Add-Type -AssemblyName System.Drawing
$out = Join-Path (Split-Path $PSScriptRoot) 'Assets\app.ico'
# Pixelkarte (X = Koerper, E = Auge, . = leer)
$map = @(
 '.XXXXXXXXXXX.',
 '.XXEXXXXXEXX.',
 'XXXEXXXXXEXXX',
 'XXXXXXXXXXXXX',
 '.XXXXXXXXXXX.',
 '..X.X...X.X..',
 '..X.X...X.X..'
)
function Render([int]$s) {
    $bmp = New-Object Drawing.Bitmap $s, $s, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.Clear([Drawing.Color]::Transparent)
    # dunkles Rundquadrat
    $m = [single]($s * 0.03); $w = $s - 2 * $m; $r = [single]($s * 0.22)
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, $r, $r, 180, 90); $path.AddArc($m + $w - $r, $m, $r, $r, 270, 90)
    $path.AddArc($m + $w - $r, $m + $w - $r, $r, $r, 0, 90); $path.AddArc($m, $m + $w - $r, $r, $r, 90, 90); $path.CloseFigure()
    $bgb = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Rectangle 0,0,$s,$s), ([Drawing.Color]::FromArgb(255, 48, 46, 44)), ([Drawing.Color]::FromArgb(255, 24, 23, 22)), 90; $g.FillPath($bgb, $path)
    $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(255, 70, 68, 64)), ([single]([Math]::Max(1, $s * 0.012))); $g.DrawPath($pen, $path)
    # Maskottchen
    $u = $s * 0.056; $ox = ($s - 13 * $u) / 2; $oy = ($s - 7 * $u) / 2 - $s * 0.01
    $orange = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 217, 119, 87))
    $dark = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 31, 30, 29))
    for ($y = 0; $y -lt $map.Count; $y++) {
        for ($x = 0; $x -lt 13; $x++) {
            $c = $map[$y][$x]
            if ($c -eq 'X') { $g.FillRectangle($orange, [single]($ox + $x * $u), [single]($oy + $y * $u), [single]($u + 0.6), [single]($u + 0.6)) }
            elseif ($c -eq 'E') { $g.FillRectangle($dark, [single]($ox + $x * $u), [single]($oy + $y * $u), [single]($u + 0.6), [single]($u + 0.6)) }
        }
    }
    $g.Dispose()
    $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    ,$ms.ToArray()
}
$sizes = 16, 24, 32, 48, 64, 128, 256
$imgs = foreach ($s in $sizes) { ,(Render $s) }
$fs = [IO.File]::Create($out); $bw = New-Object IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = $imgs[$i]; $d = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$d); $bw.Write([byte]$d); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$b.Length); $bw.Write([uint32]$off); $off += $b.Length
}
foreach ($b in $imgs) { $bw.Write($b) }
$bw.Close(); $fs.Close()
# Vorschau
$prev = Join-Path $PSScriptRoot 'icon-preview.png'
[IO.File]::WriteAllBytes($prev, $imgs[6])
"ICO: $out"
