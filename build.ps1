param(
    [switch]$Run
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx "csc.exe"
$wpf = Join-Path $fx "WPF"
$winmd = "C:\Windows\System32\WinMetadata"
$outExe = Join-Path $dist "NotchFlow.exe"
$iconPath = Join-Path $root "src\app.ico"

$sources = Get-ChildItem -Path (Join-Path $root "src") -Filter "*.cs" | ForEach-Object { $_.FullName }

$argsList = @(
    "-nologo",
    "-target:winexe",
    "-optimize+",
    "-out:$outExe",
    "-win32icon:$iconPath",
    "-r:$wpf\PresentationFramework.dll",
    "-r:$wpf\PresentationCore.dll",
    "-r:$wpf\WindowsBase.dll",
    "-r:$fx\System.Xaml.dll",
    "-r:$fx\System.Drawing.dll",
    "-r:$fx\System.Windows.Forms.dll",
    "-r:$fx\System.Web.Extensions.dll",
    "-r:$fx\System.Runtime.dll",
    "-r:$fx\System.Threading.Tasks.dll",
    "-r:$fx\System.Runtime.WindowsRuntime.dll",
    "-r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll",
    "-r:$winmd\Windows.Foundation.winmd",
    "-r:$winmd\Windows.Media.winmd",
    "-r:$winmd\Windows.Storage.winmd"
) + $sources

Write-Host "Compiling NotchFlow ($($sources.Count) source files)..." -ForegroundColor Cyan
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$sizeKb = [math]::Round((Get-Item $outExe).Length / 1KB, 1)
Write-Host "Build succeeded: $outExe ($sizeKb KB)" -ForegroundColor Green

if ($Run) {
    Write-Host "Launching NotchFlow..." -ForegroundColor Cyan
    Start-Process -FilePath $outExe
}
