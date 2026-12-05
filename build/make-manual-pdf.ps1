<#
.SYNOPSIS
    Erzeugt aus docs\Bedienungsanleitung.md ein PDF (Pandoc -> HTML -> Edge headless).

.EXAMPLE
    .\build\make-manual-pdf.ps1                       # schreibt artifacts\demo\Bedienungsanleitung.pdf
    .\build\make-manual-pdf.ps1 -OutputPath C:\Temp\Anleitung.pdf
#>
[CmdletBinding()]
param(
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$source = Join-Path $root 'docs\Bedienungsanleitung.md'
$css = Join-Path $PSScriptRoot 'demo\anleitung.css'
if (-not $OutputPath) { $OutputPath = Join-Path $root 'artifacts\demo\Bedienungsanleitung.pdf' }

function Find-Browser {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
    )
    $found = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $found) { throw 'Weder Edge noch Chrome gefunden.' }
    $found
}

if (-not (Get-Command pandoc -ErrorAction SilentlyContinue)) {
    throw 'Pandoc fehlt (winget install JohnMacFarlane.Pandoc).'
}

$outDir = Split-Path $OutputPath -Parent
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$html = Join-Path ([IO.Path]::GetTempPath()) 'MoneyPenny-Bedienungsanleitung.html'

pandoc $source --standalone --metadata pagetitle='MoneyPenny - Bedienungsanleitung' `
    --metadata lang=de --css $css --resource-path (Split-Path $source -Parent) --embed-resources -o $html
if ($LASTEXITCODE -ne 0) { throw "Pandoc fehlgeschlagen (Exitcode $LASTEXITCODE)." }

if (Test-Path $OutputPath) { Remove-Item $OutputPath -Force }
$htmlUri = ([Uri]$html).AbsoluteUri
& (Find-Browser) --headless --disable-gpu --no-pdf-header-footer "--print-to-pdf=$OutputPath" $htmlUri | Out-Null
for ($i = 0; $i -lt 20 -and -not (Test-Path $OutputPath); $i++) { Start-Sleep -Milliseconds 500 }
Remove-Item $html -Force -ErrorAction SilentlyContinue
if (-not (Test-Path $OutputPath)) { throw 'PDF wurde nicht erzeugt.' }

Write-Host "PDF: $OutputPath" -ForegroundColor Green
