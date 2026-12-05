<#
.SYNOPSIS
    Baut ein Release von MoneyPenny: Tests, eigenständige Exe, portables Zip und (falls Inno Setup installiert) Installer.

.EXAMPLE
    .\build\publish.ps1                  # Version aus Directory.Build.props
    .\build\publish.ps1 -Version 0.3.0   # Version überschreiben
    .\build\publish.ps1 -SkipTests

.NOTES
    Ergebnis unter artifacts\:
      publish\win-x64\MoneyPenny.exe
      publish\win-x64\Bedienungsanleitung.pdf   (nur mit Pandoc und Edge/Chrome, siehe make-manual-pdf.ps1)
      publish\win-x64\THIRD-PARTY-NOTICES.txt   (Lizenzen der Bibliotheken, siehe make-third-party-notices.ps1)
      publish\win-x64\LICENSE.txt               (MIT-Lizenz von MoneyPenny)
      MoneyPenny-<Version>-win-x64.zip
      MoneyPenny-<Version>-Setup.exe     (nur mit Inno Setup 6: winget install JRSoftware.InnoSetup)
#>
[CmdletBinding()]
param(
    [string]$Version,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $root 'artifacts'
$publishDir = Join-Path $artifacts 'publish\win-x64'
$appProject = Join-Path $root 'src\MoneyPenny.App\MoneyPenny.App.csproj'

function Invoke-Step([string]$title, [scriptblock]$action) {
    Write-Host "`n==> $title" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -ne 0) { throw "$title fehlgeschlagen (Exitcode $LASTEXITCODE)." }
}

if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
    $Version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
}
Write-Host "MoneyPenny $Version" -ForegroundColor Green

if (-not $SkipTests) {
    Invoke-Step 'Tests' { dotnet test --solution (Join-Path $root 'MoneyPenny.sln') --configuration Release }
}

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
Invoke-Step 'Veröffentlichen (win-x64, eigenständig, eine Datei)' {
    dotnet publish $appProject -p:PublishProfile=win-x64 -p:Version=$Version -o $publishDir
}

# Die Anleitung liegt neben der Exe: Hilfe in der App oeffnet sie, Zip und Installer nehmen sie mit.
Write-Host "`n==> Bedienungsanleitung (PDF)" -ForegroundColor Cyan
try {
    & (Join-Path $PSScriptRoot 'make-manual-pdf.ps1') -OutputPath (Join-Path $publishDir 'Bedienungsanleitung.pdf')
}
catch {
    Write-Host "Bedienungsanleitung übersprungen: $($_.Exception.Message) - der Menuepunkt Hilfe in der App meldet dann, dass sie fehlt." -ForegroundColor Yellow
}

# Lizenzen gehören zu jeder Weitergabe der Exe: Zip und Installer nehmen alles aus dem Veröffentlichungsordner mit.
Write-Host "`n==> Lizenzhinweise" -ForegroundColor Cyan
& (Join-Path $PSScriptRoot 'make-third-party-notices.ps1') -OutputPath (Join-Path $publishDir 'THIRD-PARTY-NOTICES.txt')
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $publishDir 'LICENSE.txt')

$zip = Join-Path $artifacts "MoneyPenny-$Version-win-x64.zip"
Write-Host "`n==> Portables Zip" -ForegroundColor Cyan
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zip

$iscc = @(
    (Get-Command iscc -ErrorAction SilentlyContinue).Source,
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($iscc) {
    Invoke-Step 'Installer (Inno Setup)' {
        & $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$publishDir" "/DOutputDir=$artifacts" (Join-Path $PSScriptRoot 'installer\MoneyPenny.iss')
    }
}
else {
    Write-Host "`nInno Setup 6 nicht gefunden – Installer übersprungen. Installation: winget install JRSoftware.InnoSetup" -ForegroundColor Yellow
}

Write-Host "`nFertig:" -ForegroundColor Green
Get-ChildItem $artifacts -File | ForEach-Object { '  {0,-40} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
Get-Item (Join-Path $publishDir 'MoneyPenny.exe') | ForEach-Object { '  {0,-40} {1,8:N1} MB' -f "publish\win-x64\$($_.Name)", ($_.Length / 1MB) }
