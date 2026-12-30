#Requires -Version 7
<#
.SYNOPSIS
Checks the compiled trainer and puts it in release\, with its SHA-256 and the list of its components. Called by build.ps1.
#>
param([Parameter(Mandatory)][string]$Built, [Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$bytes = [IO.File]::ReadAllBytes($Built)
if ($bytes.Length -gt 5MB) { throw "The trainer has $($bytes.Length) bytes, over the limit of 5 MB" }
# Neither the name of the user nor a folder of this computer may be in the file.
foreach ($encoding in [Text.Encoding]::Latin1, [Text.Encoding]::Unicode) {
    foreach ($offset in 0, 1) { # UTF-16 text may start at an odd position
        $text = $encoding.GetString($bytes, $offset, $bytes.Length - $offset)
        foreach ($unwanted in $env:USERNAME, $env:COMPUTERNAME, $root, ':\Users\') {
            if ($unwanted -and $text.Contains($unwanted, 'OrdinalIgnoreCase')) { throw "The file contains '$unwanted'" }
        }
    }
}
$info = (Get-Item $Built).VersionInfo
$release = (New-Item -ItemType Directory -Force "$root\release").FullName
$name = "${Game}_Trainer_v$($info.ProductVersion).exe"
Copy-Item $Built "$release\$name" -Force
$hash = (Get-FileHash "$release\$name" -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$release\SHA256SUMS.txt", "$hash  $name`n")

$fonts = Get-ChildItem "$root\src\UI\Assets\Fonts\*.ttf" | ForEach-Object {
    [ordered]@{ type = 'file'; name = $_.Name; hashes = @(@{ alg = 'SHA-256'; content = (Get-FileHash $_).Hash.ToLowerInvariant() }); licenses = @(@{ license = @{ id = 'OFL-1.1' } }) }
}
$sbom = [ordered]@{
    bomFormat = 'CycloneDX'; specVersion = '1.5'; version = 1
    metadata = [ordered]@{ component = [ordered]@{ type = 'application'; name = $info.ProductName; version = $info.ProductVersion; licenses = @(@{ license = @{ id = 'MIT' } }); hashes = @(@{ alg = 'SHA-256'; content = $hash }) } }
    components = @($fonts) + @(
        [ordered]@{ type = 'library'; name = 'Microsoft Visual C++ runtime (static)'; publisher = 'Microsoft'; description = 'Linked into Trainer.Native.dll' }
        [ordered]@{ type = 'framework'; name = '.NET Framework'; version = '4.8'; publisher = 'Microsoft'; scope = 'excluded'; description = 'Part of Windows; not included in the file' }
    )
}
[IO.File]::WriteAllText("$release\sbom.cdx.json", ($sbom | ConvertTo-Json -Depth 9) + "`n")
Write-Host "$release\$name`n$([Math]::Round($bytes.Length / 1MB, 2)) MB, SHA-256 $hash"
$readme = "$root\github\README.md" # it shows the SHA-256 to the players
if (Test-Path $readme) { [IO.File]::WriteAllText($readme, ([IO.File]::ReadAllText($readme) -replace '\b[0-9a-f]{64}\b', $hash)) }
if (Test-Path "$root\github") { Copy-Item "$root\LICENSE.txt" "$root\github\LICENSE" -Force }
