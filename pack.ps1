$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

function From-U([int[]]$codes) {
    -join ($codes | ForEach-Object { [char]$_ })
}

& powershell -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1")
if ($LASTEXITCODE -ne 0) { throw "build failed" }

$ver = "2.1.0"
$dist = Join-Path $root "dist"
$stage = Join-Path $dist "YeJia"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

$exeName = (From-U @(0x9875, 0x5939)) + ".exe"
Copy-Item (Join-Path $root "bin\ExplorerTabs.exe") (Join-Path $stage $exeName) -Force

$zipName = "YeJia-Win10-v$ver.zip"
$zip = Join-Path $dist $zipName
Compress-Archive -Path $stage -DestinationPath $zip -Force

Write-Host ""
Write-Host "Packaged:"
Get-Item $zip | Format-List FullName, Length, LastWriteTime
Write-Host "Folder: $stage"
Get-ChildItem $stage | Format-Table Name, Length
