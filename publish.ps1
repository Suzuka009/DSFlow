param(
    [switch]$FrameworkDependent,
    [string]$Runtime = "win-x64",
    [string]$OutputDir = ".\dist"
)

$ErrorActionPreference = "Stop"

$project = ".\src\DualSenseFlow\DualSenseFlow.csproj"
$selfContainedFlag = if ($FrameworkDependent) { "--no-self-contained" } else { "--self-contained" }
$compress = if ($FrameworkDependent) { "false" } else { "true" }
$modeLabel = if ($FrameworkDependent) { "framework-dependent" } else { "self-contained standalone" }

Write-Host "Publishing DualSenseFlow ($modeLabel, $Runtime)..." -ForegroundColor Cyan

if (Test-Path $OutputDir) {
    Remove-Item -Recurse -Force $OutputDir
}

dotnet publish $project `
    -c Release `
    -r $Runtime `
    $selfContainedFlag `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:EnableCompressionInSingleFile=$compress `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $OutputDir

Write-Host ""
Write-Host "Build complete! Executable location:" -ForegroundColor Green
Write-Host "  $(Resolve-Path (Join-Path $OutputDir 'DualSenseFlow.exe'))" -ForegroundColor White
Write-Host ""
Write-Host "Tip: Launch silently in the System Tray with: DualSenseFlow.exe --minimized" -ForegroundColor DarkGray
