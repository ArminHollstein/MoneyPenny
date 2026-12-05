<#
.SYNOPSIS
    Baut ein Vorführpaket: eigenständige Release-Exe, frische Beispiel-Datenbank und Startskript.

.EXAMPLE
    .\build\make-demo-stick.ps1                                # nur artifacts\demo\
    .\build\make-demo-stick.ps1 -Destination J:\Ulli\MoneyPenny   # zusätzlich dorthin kopieren
    .\build\make-demo-stick.ps1 -Open                          # danach den Ergebnisordner im Explorer zeigen

.NOTES
    Ergebnis immer unter artifacts\demo\, mit -Destination zusätzlich dort; der Pfad steht am Ende der Ausgabe.
    Passwort der Beispiel-Datenbank: test. Die echte Datenbank wird nicht angefasst.
#>
[CmdletBinding()]
param(
    [string]$Destination,
    [switch]$Open
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$demoDir = Join-Path $root 'artifacts\demo'
$publishDir = Join-Path $root 'artifacts\publish\win-x64'
$sampleDb = Join-Path $root 'artifacts\sample\beispiel.db'
$appProject = Join-Path $root 'src\MoneyPenny.App\MoneyPenny.App.csproj'

function Invoke-Step([string]$title, [scriptblock]$action) {
    Write-Host "`n==> $title" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -ne 0) { throw "$title fehlgeschlagen (Exitcode $LASTEXITCODE)." }
}

Invoke-Step 'Beispiel-Datenbank erzeugen' { dotnet run --project (Join-Path $PSScriptRoot 'SampleData') }

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
Invoke-Step 'Veröffentlichen (win-x64, eigenständig, eine Datei)' {
    dotnet publish $appProject -p:PublishProfile=win-x64 -o $publishDir
}

if (Test-Path $demoDir) { Remove-Item $demoDir -Recurse -Force }
New-Item -ItemType Directory -Path $demoDir | Out-Null
Copy-Item (Join-Path $publishDir 'MoneyPenny.exe') $demoDir
Copy-Item $sampleDb $demoDir
Copy-Item (Join-Path $PSScriptRoot 'demo\Start-Demo.*') $demoDir
Invoke-Step 'Bedienungsanleitung als PDF' { & (Join-Path $PSScriptRoot 'make-manual-pdf.ps1') -OutputPath (Join-Path $demoDir 'Bedienungsanleitung.pdf') }

if ($Destination) {
    Write-Host "`n==> Kopieren nach $Destination" -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    Copy-Item (Join-Path $demoDir '*') $Destination -Force
}

$resultDir = if ($Destination) { (Resolve-Path $Destination).Path } else { $demoDir }

Write-Host "`nFertig." -ForegroundColor Green
Write-Host "Ergebnis:      $demoDir"
if ($Destination) {
    Write-Host "Kopiert nach:  $resultDir"
}
Write-Host ''
Get-ChildItem $resultDir -File |
    ForEach-Object { '  {0,-24} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) } |
    Write-Host
Write-Host "`nStarten mit Start-Demo.cmd, Passwort: test" -ForegroundColor Green

if ($Open) {
    Start-Process explorer.exe $resultDir
}
