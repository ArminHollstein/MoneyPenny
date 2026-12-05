<#
.SYNOPSIS
    Erzeugt die Screenshots der Bedienungsanleitung aus der Beispiel-Datenbank (erfundene Daten, nie echte Daten).

.DESCRIPTION
    1. Beispiel-Datenbank unter artifacts\screenshots\beispiel.db neu erzeugen (build\SampleData, Passwort: test)
    2. MoneyPenny im Debug-Build mit --screenshots starten: die App geht Seiten und Reiter durch,
       speichert sie als PNG und beendet sich (ca. 1-2 Minuten, Fenster dabei nicht bedienen)
    3. Bilder landen in docs\images

    Mit -Only nur die genannten Bilder (Dateinamen ohne .png); Seiten und Dialoge fuer andere Bilder ueberspringt der Lauf.

.EXAMPLE
    .\build\make-screenshots.ps1
    .\build\make-screenshots.ps1 -OutputFolder C:\Temp\Bilder
    .\build\make-screenshots.ps1 -Only einstellungen,auswertungen-depots
#>
[CmdletBinding()]
param(
    [string]$OutputFolder,
    [string[]]$Only
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutputFolder) { $OutputFolder = Join-Path $root 'docs\images' }
$database = Join-Path $root 'artifacts\screenshots\beispiel.db'
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() -replace '\.png$', '' } | Where-Object { $_ })
$filterArguments = if ($Only.Count -gt 0) { @('--screenshots-only', ($Only -join ',')) } else { @() }
$started = Get-Date

function Invoke-Step([string]$title, [scriptblock]$action) {
    Write-Host "`n==> $title" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -ne 0) { throw "$title fehlgeschlagen (Exitcode $LASTEXITCODE)." }
}

Invoke-Step 'Beispiel-Datenbank erzeugen' { dotnet run --project (Join-Path $PSScriptRoot 'SampleData') -- $database }

# Debug-Build: nur dort entsperrt MONEYPENNY_DEV_PASSWORD die Datenbank ohne Login-Fenster.
$env:MONEYPENNY_DEV_PASSWORD = 'test'
try {
    Invoke-Step 'Screenshots aufnehmen (Fenster nicht bedienen)' {
        dotnet run --project (Join-Path $root 'src\MoneyPenny.App') --configuration Debug -- --db $database --screenshots $OutputFolder @filterArguments
    }
}
finally {
    Remove-Item Env:\MONEYPENNY_DEV_PASSWORD -ErrorAction SilentlyContinue
}

$images = @(Get-ChildItem $OutputFolder -Filter *.png | Where-Object LastWriteTime -ge $started)
if ($images.Count -eq 0) { throw "Keine Screenshots in $OutputFolder - Protokoll der App pruefen." }
$missing = @($Only | Where-Object { $_ -notin $images.BaseName })
if ($missing.Count -gt 0) { Write-Warning "Nicht aufgenommen: $($missing -join ', ') - Name pruefen (siehe ScreenshotRunner)." }
Write-Host "`n$($images.Count) Screenshots in $OutputFolder neu geschrieben" -ForegroundColor Green
