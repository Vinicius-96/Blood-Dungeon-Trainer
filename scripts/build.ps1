<# Release build: native core, tests, trainer in one small file, and its checksum.
   Needs Visual Studio Build Tools (C++ and CMake) and the .NET 10 SDK. #>
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$dotnet = (Test-Path "$env:LOCALAPPDATA\Microsoft\dotnet\sdk") ? "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" : 'dotnet'
function Assert-Ok($what) { if ($LASTEXITCODE -ne 0) { throw "$what failed ($LASTEXITCODE)" } }

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = (Test-Path $vswhere) ? (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath) : $null
if (-not $vs) { throw 'Visual Studio Build Tools with the C++ workload was not found. See docs/BUILD.md.' }
$cmake = "$vs\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
if (-not (Test-Path $cmake)) { $cmake = 'cmake' }

& $cmake -S $root -B "$root\artifacts\native" -A x64; Assert-Ok 'CMake configure'
& $cmake --build "$root\artifacts\native" --config Release --parallel; Assert-Ok 'Native build'
& "$root\artifacts\native\Release\native_tests.exe" --gtest_brief=1; Assert-Ok 'Native tests'
New-Item -ItemType Directory -Force "$root\builds\native" | Out-Null
Copy-Item "$root\artifacts\native\Release\Trainer.Native.dll" "$root\builds\native" -Force

& $dotnet build "$root\Trainer.sln" -c Release --no-incremental --nologo -v q; Assert-Ok 'Build'
# Independent groups, so they run at the same time.
$results = 'Unit', 'Integration', 'VisualRegression' | ForEach-Object -Parallel {
    $text = & $using:dotnet test "$using:root\tests\$_" -c Release --no-build --nologo 2>&1 | Out-String
    [pscustomobject]@{ Name = $_; Failed = $LASTEXITCODE -ne 0; Text = $text }
}
foreach ($result in $results) { Write-Host "-- $($result.Name)`n$($result.Text)" }
if ($results | Where-Object Failed) { throw 'Some tests failed' }
# One file is everything there is to send: the native core, the fonts, the sounds and the licenses are inside.
& "$PSScriptRoot\release.ps1" -Built "$root\src\Games\BloodDungeon\bin\Release\net48\Trainer.exe" -Game BloodDungeon