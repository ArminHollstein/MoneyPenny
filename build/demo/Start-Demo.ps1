<#
.SYNOPSIS
    Startet MoneyPenny mit der mitgelieferten Beispiel-Datenbank (erfundene Daten). Läuft von jedem Ordner/Laufwerk.
#>
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'MoneyPenny.exe'
$db = Join-Path $PSScriptRoot 'beispiel.db'

Write-Host 'MoneyPenny Demo - Passwort: test' -ForegroundColor Green
Start-Process -FilePath $exe -ArgumentList '--db', "`"$db`"" -WorkingDirectory $PSScriptRoot
