# Renders the C1 design (section 33) to the PNG files used by the visual tests. Needs Edge and internet (Google Fonts).
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
$dir = Resolve-Path "$PSScriptRoot\..\assets\References"
$url = ([Uri]"$dir\C1. Janela de vidro.html").AbsoluteUri
$jobs = foreach ($scale in 1, 2) { foreach ($state in 'on', 'off') {
    $out = "$dir\C1-reference-$state@${scale}x.png"; $query = $state -eq 'off' ? '?off' : ''
    $data = Join-Path ([IO.Path]::GetTempPath()) "trainer-edge-$state-$scale"
    Start-Process $edge -PassThru -WindowStyle Hidden -ArgumentList '--headless=new', '--disable-gpu', '--disable-lcd-text', "--user-data-dir=`"$data`"", '--hide-scrollbars', "--force-device-scale-factor=$scale", '--window-size=768,740', '--virtual-time-budget=8000', "--screenshot=`"$out`"", "`"$url$query`""
} }
$jobs | Wait-Process -Timeout 60
Get-ChildItem "$dir\*.png" | Select-Object Name, Length
