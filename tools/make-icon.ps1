# Draws src\hallow.ico (the app icon): a rose folder with two "pane" lines on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1)
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A))), (RoundRect 0 0 $w $w ([single]($s * 0.22))))
    $rose = [Drawing.Color]::FromArgb(0xF5, 0x90, 0xB8); $deep = [Drawing.Color]::FromArgb(0xC9, 0x5F, 0x8C)
    # the tab, then the folder body
    $g.FillPath((New-Object Drawing.SolidBrush $deep), (RoundRect ([single]($s * 0.16)) ([single]($s * 0.24)) ([single]($s * 0.34)) ([single]($s * 0.2)) ([single][Math]::Max(1, $s * 0.05))))
    $g.FillPath((New-Object Drawing.SolidBrush $rose), (RoundRect ([single]($s * 0.16)) ([single]($s * 0.33)) ([single]($s * 0.68)) ([single]($s * 0.45)) ([single][Math]::Max(1, $s * 0.07))))
    if ($s -ge 24) {
        $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)), ([single][Math]::Max(1.2, $s * 0.05)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawLine($pen, [single]($s * 0.28), [single]($s * 0.50), [single]($s * 0.72), [single]($s * 0.50))
        $g.DrawLine($pen, [single]($s * 0.28), [single]($s * 0.63), [single]($s * 0.58), [single]($s * 0.63))
    }
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\hallow.ico'), $out.ToArray())
"Wrote src\hallow.ico"
