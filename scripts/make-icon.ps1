# Draws the bolt of the logo (Components.xaml) on its dark tile into a multi-size icon.
Add-Type -AssemblyName PresentationCore, WindowsBase
$root = Resolve-Path "$PSScriptRoot\.."
$xaml = [IO.File]::ReadAllText("$root\src\UI\Components\Components.xaml")
$data = [regex]::Match($xaml, '(?s)<ControlTemplate x:Key="BrandLogo">.*?Data="([^"]+)"').Groups[1].Value
# The bolt is the first outline plus the hole inside it: the outlines left of the letters.
$outlines = [regex]::Matches($data, 'M[^Z]+Z') | ForEach-Object Value
$bolt = [Windows.Media.Geometry]::Parse((($outlines | Where-Object { [Windows.Media.Geometry]::Parse($_).Bounds.Right -lt 180 }) -join ''))
$brush = { param($html) [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($html)) }
$pngs = foreach ($s in 16, 20, 24, 32, 40, 48, 64, 128, 256) {
    $mark, $share = $bolt, 0.74
    $box = $mark.Bounds; $k = $s * $share / [Math]::Max($box.Width, $box.Height)
    $visual = [Windows.Media.DrawingVisual]::new(); $c = $visual.RenderOpen()
    $c.DrawRoundedRectangle((& $brush '#09090B'), $null, [Windows.Rect]::new(0, 0, $s, $s), $s * 0.18, $s * 0.18)
    $c.PushTransform([Windows.Media.MatrixTransform]::new($k, 0, 0, $k, $s / 2 - ($box.X + $box.Width / 2) * $k, $s / 2 - ($box.Y + $box.Height / 2) * $k))
    $c.DrawGeometry((& $brush '#65E2F4'), $null, $mark); $c.Pop(); $c.Close()
    $image = [Windows.Media.Imaging.RenderTargetBitmap]::new($s, $s, 96, 96, [Windows.Media.PixelFormats]::Pbgra32); $image.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new(); $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $m = [IO.MemoryStream]::new(); $encoder.Save($m); , @($s, $m.ToArray())
    if ($s -eq 256) { [IO.File]::WriteAllBytes("$root\assets\Branding\trainer-256.png", $m.ToArray()) }
}
$out = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $offset = 6 + 16 * $pngs.Count
foreach ($i in $pngs) { $w.Write([byte]($i[0] % 256)); $w.Write([byte]($i[0] % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$offset); $offset += $i[1].Length }
foreach ($i in $pngs) { $w.Write([byte[]]$i[1]) }
foreach ($t in 'assets\Icons\trainer.ico', 'src\Games\BloodDungeon\Assets\trainer.ico') { [IO.File]::WriteAllBytes("$root\$t", $out.ToArray()) }
