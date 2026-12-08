$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fw = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path $csc)) {
    throw "未找到 C# 编译器: $csc"
}

$srcDir = Join-Path $root "src"
$binDir = Join-Path $root "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null

$utf8bom = New-Object System.Text.UTF8Encoding $true
Get-ChildItem $srcDir -Filter *.cs | ForEach-Object {
    $text = [System.IO.File]::ReadAllText($_.FullName)
    [System.IO.File]::WriteAllText($_.FullName, $text, $utf8bom)
}

$sources = Get-ChildItem $srcDir -Filter *.cs | ForEach-Object { $_.FullName }
$out = Join-Path $binDir "ExplorerTabs.exe"
$manifest = Join-Path $root "app.manifest"

$refs = @(
    "/reference:$fw\System.dll",
    "/reference:$fw\System.Core.dll",
    "/reference:$fw\System.Windows.Forms.dll",
    "/reference:$fw\System.Drawing.dll",
    "/reference:$fw\System.Web.Extensions.dll"
)

$icon = Join-Path $root "pack\app.ico"
$iconSrc = Join-Path $root "pack\icon-source.jpg"
$makeIconCs = Join-Path $root "pack\MakeIcon.cs"
if (Test-Path $iconSrc) {
    $makeIconExe = Join-Path $binDir "MakeIcon.exe"
    & $csc /nologo /t:exe /out:$makeIconExe /reference:$fw\System.dll /reference:$fw\System.Drawing.dll $makeIconCs
    if ($LASTEXITCODE -eq 0) {
        & $makeIconExe $iconSrc $icon
    }
}
if (-not (Test-Path $icon)) {
    try {
        Add-Type -AssemblyName System.Drawing
        $ico = [System.Drawing.Icon]::ExtractAssociatedIcon("$env:WINDIR\explorer.exe")
        $fs = [System.IO.File]::Create($icon)
        $ico.Save($fs)
        $fs.Close()
        $ico.Dispose()
    } catch {
        $icon = $null
    }
}

Write-Host "Compiling ExplorerTabs.exe ..."
$iconArg = @()
if ($icon -and (Test-Path $icon)) { $iconArg = @("/win32icon:$icon") }
& $csc /nologo /utf8output /t:winexe /platform:x64 /optimize+ /debug- /out:$out /win32manifest:$manifest @iconArg @refs @sources
if ($LASTEXITCODE -ne 0) {
    throw "编译失败 (exit $LASTEXITCODE)"
}

Write-Host "OK: $out"
Get-Item $out | Format-List FullName, Length, LastWriteTime
