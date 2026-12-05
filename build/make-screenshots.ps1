<#
.SYNOPSIS
    Erzeugt die Screenshots der Bedienungsanleitung aus der Beispiel-Datenbank (erfundene Daten, nie echte Daten).

.DESCRIPTION
    1. Beispiel-Datenbank unter artifacts\screenshots\beispiel.db neu erzeugen (build\SampleData, Passwort: test)
    2. MoneyPenny im Debug-Build mit --screenshots starten: die App geht Seiten und Reiter durch,
       speichert sie als PNG und beendet sich (ca. 1-2 Minuten, Fenster dabei nicht bedienen)
    3. Bilder landen in docs\images

.EXAMPLE
    .\build\make-screenshots.ps1
    .\build\make-screenshots.ps1 -OutputFolder C:\Temp\Bilder
#>
[CmdletBinding()]
param(
    [string]$OutputFolder
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutputFolder) { $OutputFolder = Join-Path $root 'docs\images' }
$database = Join-Path $root 'artifacts\screenshots\beispiel.db'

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
        dotnet run --project (Join-Path $root 'src\MoneyPenny.App') --configuration Debug -- --db $database --screenshots $OutputFolder
    }
}
finally {
    Remove-Item Env:\MONEYPENNY_DEV_PASSWORD -ErrorAction SilentlyContinue
}

$images = Get-ChildItem $OutputFolder -Filter *.png
if ($images.Count -eq 0) { throw "Keine Screenshots in $OutputFolder - Protokoll der App pruefen." }
Write-Host "`n$($images.Count) Screenshots in $OutputFolder" -ForegroundColor Green
