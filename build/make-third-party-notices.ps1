<#
.SYNOPSIS
    Schreibt THIRD-PARTY-NOTICES.txt: alle Bibliotheken, die in der MoneyPenny.exe stecken, mit Lizenz und Copyright, dazu
    die Lizenztexte und die Hinweisdateien, die die Pakete selbst mitbringen.

.EXAMPLE
    .\build\make-third-party-notices.ps1 -OutputPath artifacts\publish\win-x64\THIRD-PARTY-NOTICES.txt

.NOTES
    Grundlage sind die aufgelösten Pakete der App (dotnet list package --include-transitive) und ihre .nuspec-Dateien im
    NuGet-Cache. Die Exe ist eigenständig: .NET- und Windows-Desktop-Runtime gehören dazu, ihre Hinweise kommen aus den
    Runtime-Paketen der Version, mit der das SDK veröffentlicht. Ein Paket ohne erkennbare Lizenz bricht ab – lieber kein
    Release als eines mit unvollständigen Hinweisen. Der MCP-Server ist nicht Teil des Releases und fehlt deshalb.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$appProject = Join-Path $root 'src\MoneyPenny.App\MoneyPenny.App.csproj'
$licenses = Join-Path $PSScriptRoot 'licenses'
$packagesFolder = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }

# Pakete, deren .nuspec keinen SPDX-Ausdruck nennt. Quelle jeweils das Projekt-Repo (siehe Kommentar).
$LicenseOverrides = @{
    'OpenTK.GLWpfControl' = 'MIT'          # github.com/opentk/GLWpfControl, LICENSE.md
    'OpenTK.redist.glfw'  = 'file:COPYING.md'  # zlib-Lizenz von GLFW, liegt dem Paket bei
}
$LicenseOverridePrefixes = @{ 'OpenTK.' = 'MIT' }   # github.com/opentk/opentk, LICENSE.md

# Copyright laut Lizenzdatei im Projekt-Repo, wo die .nuspec keines oder ein abweichendes nennt (geprüft 05.12.2026).
$OpenTkCopyright = 'Copyright (c) 2006-2019 Stefanos Apostolopoulos for the Open Toolkit project.'   # opentk/opentk LICENSE.md
$LiveChartsCopyright = 'Copyright (c) 2021 Alberto Rodriguez Orozco'                                  # beto-rodriguez/LiveCharts2 LICENSE
$CopyrightOverrides = @{
    'LiveChartsCore'                   = $LiveChartsCopyright
    'LiveChartsCore.SkiaSharpView'     = $LiveChartsCopyright
    'LiveChartsCore.SkiaSharpView.WPF' = $LiveChartsCopyright
    'OpenTK.GLWpfControl'              = 'Copyright (c) 2019 varon (Lizenzdatei); Copyright (c) 2022 Team OpenTK. (Paket)'   # opentk/GLWpfControl LICENSE.md
    'OpenTK.redist.glfw'               = 'Copyright (c) 2002-2006 Marcus Geelnard, Copyright (c) 2006-2016 Camilla Löwy'     # COPYING.md im Paket
}
$CopyrightOverridePrefixes = @{ 'OpenTK.' = $OpenTkCopyright }

# Hinweise, die ein Paket nicht selbst mitbringt: OpenTK.Mathematics enthält Half-Umrechnungen aus OpenEXR
# (opentk/opentk THIRD_PARTIES.md, wortgetreu in build\licenses).
$ExtraNotices = @{ 'OpenTK.Mathematics' = 'OpenTK-THIRD_PARTIES.txt' }
$NoticeFilePattern = '^(third-?party-?notices|thirdpartynotices)(\.txt|\.md)?$'

function Invoke-Dotnet {
    $output = & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') fehlgeschlagen (Exitcode $LASTEXITCODE)." }
    $output
}

function Get-AppPackages {
    $json = (Invoke-Dotnet list $appProject package --include-transitive --format json) -join "`n" | ConvertFrom-Json
    $packages = foreach ($framework in $json.projects[0].frameworks) {
        foreach ($p in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            if ($p) { [pscustomobject]@{ Id = $p.id; Version = $p.resolvedVersion } }
        }
    }
    $packages | Sort-Object Id, Version -Unique
}

function Get-PackageFolder([string]$id, [string]$version) {
    $folder = Join-Path $packagesFolder (Join-Path $id.ToLowerInvariant() $version.ToLowerInvariant())
    if (-not (Test-Path $folder)) { throw "Paket $id $version fehlt im NuGet-Cache ($folder) – erst dotnet restore." }
    $folder
}

function Get-Copyright([string]$id, $metadata) {
    if ($CopyrightOverrides.ContainsKey($id)) { return $CopyrightOverrides[$id] }
    foreach ($prefix in $CopyrightOverridePrefixes.Keys) {
        if ($id.StartsWith($prefix)) { return $CopyrightOverridePrefixes[$prefix] }
    }
    if ($metadata.copyright) { return ([string]$metadata.copyright).Trim() }
    "Autoren: $($metadata.authors)"
}

function Get-PackageInfo($package) {
    $folder = Get-PackageFolder $package.Id $package.Version
    [xml]$nuspec = Get-Content -Raw -Encoding UTF8 (Get-ChildItem $folder -Filter '*.nuspec' | Select-Object -First 1).FullName
    $metadata = $nuspec.package.metadata
    $license = $null
    if ($metadata.license -and $metadata.license.type -eq 'expression') { $license = $metadata.license.'#text' }
    elseif ($metadata.license -and $metadata.license.type -eq 'file') { $license = "file:$($metadata.license.'#text')" }
    if ($LicenseOverrides.ContainsKey($package.Id)) { $license = $LicenseOverrides[$package.Id] }
    if (-not $license) {
        foreach ($prefix in $LicenseOverridePrefixes.Keys) {
            if ($package.Id.StartsWith($prefix)) { $license = $LicenseOverridePrefixes[$prefix] }
        }
    }
    if (-not $license) { throw "Keine Lizenz für $($package.Id) $($package.Version) erkannt – in `$LicenseOverrides eintragen." }
    $copyright = Get-Copyright $package.Id $metadata
    $notices = @(Get-ChildItem $folder -File | Where-Object { $_.Name -match $NoticeFilePattern })
    if ($ExtraNotices.ContainsKey($package.Id)) { $notices += Get-Item (Join-Path $licenses $ExtraNotices[$package.Id]) }
    [pscustomobject]@{
        Id = $package.Id; Version = $package.Version; License = $license; Copyright = $copyright
        Url = [string]$metadata.projectUrl; Folder = $folder; Notices = $notices
    }
}

function Get-RuntimeInfos {
    $version = (Invoke-Dotnet msbuild $appProject '-getProperty:BundledNETCoreAppPackageVersion') | Select-Object -Last 1
    foreach ($id in 'Microsoft.NETCore.App.Runtime.win-x64', 'Microsoft.WindowsDesktop.App.Runtime.win-x64') {
        $folder = Get-PackageFolder $id $version.Trim()
        [pscustomobject]@{
            Id = $id; Version = $version.Trim(); License = 'MIT'; Copyright = '© .NET Foundation and Contributors / Microsoft Corporation'
            Url = 'https://github.com/dotnet'; Folder = $folder
            Notices = @(Get-ChildItem $folder -File | Where-Object { $_.Name -match '^(third-party-notices\.txt|license(\.txt)?)$' })
        }
    }
}

function Read-Text([string]$path) {
    ([IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)).Replace("`r`n", "`n").TrimEnd()
}

$packages = @(Get-AppPackages | ForEach-Object { Get-PackageInfo $_ }) + @(Get-RuntimeInfos)
$rule = '=' * 100
$text = New-Object Text.StringBuilder
function Add-Line([string]$line = '') { [void]$text.Append($line).Append("`n") }

Add-Line 'MoneyPenny – Hinweise zu Software Dritter / Third-party notices'
Add-Line $rule
Add-Line 'MoneyPenny selbst steht unter der MIT-Lizenz (LICENSE.txt). Die MoneyPenny.exe enthält die folgenden Bibliotheken.'
Add-Line 'Ihre Lizenzen gelten für den jeweiligen Teil; die Lizenztexte und die Hinweise der Pakete folgen unten.'
Add-Line 'MoneyPenny includes the following third-party components. License texts and notices follow below.'
Add-Line
foreach ($p in $packages | Sort-Object Id) {
    Add-Line ("{0} {1}" -f $p.Id, $p.Version)
    Add-Line ("    Lizenz: {0}" -f ($p.License -replace '^file:', 'beiliegende Datei '))
    Add-Line ("    {0}" -f $p.Copyright)
    if ($p.Url) { Add-Line ("    {0}" -f $p.Url) }
}

foreach ($spdx in @($packages.License | Where-Object { $_ -notlike 'file:*' } | Sort-Object -Unique)) {
    $file = Join-Path $licenses "$spdx.txt"
    if (-not (Test-Path $file)) { throw "Lizenztext für $spdx fehlt: $file anlegen." }
    Add-Line; Add-Line $rule
    Add-Line "$spdx – gilt für: $((@($packages | Where-Object License -eq $spdx).Id) -join ', ')"
    Add-Line $rule
    Add-Line (Read-Text $file)
}

foreach ($p in $packages | Where-Object { $_.License -like 'file:*' }) {
    Add-Line; Add-Line $rule
    Add-Line "$($p.Id) $($p.Version) – Lizenz"
    Add-Line $rule
    Add-Line (Read-Text (Join-Path $p.Folder ($p.License -replace '^file:', '')))
}

# Gleiche Hinweisdateien (z. B. in allen Microsoft.Extensions-Paketen) nur einmal.
$seen = @{}
foreach ($p in $packages) {
    foreach ($notice in $p.Notices) {
        $content = Read-Text $notice.FullName
        $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($content)))
        if ($seen.ContainsKey($hash)) { $seen[$hash] += ", $($p.Id)"; continue }
        $seen[$hash] = $p.Id
        Add-Line; Add-Line $rule
        Add-Line "Hinweise aus $($p.Id) $($p.Version) ($($notice.Name))"
        Add-Line $rule
        Add-Line $content
    }
}

$directory = Split-Path $OutputPath -Parent
if ($directory) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
[IO.File]::WriteAllText($OutputPath, $text.ToString().Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding $true))
Write-Host ("{0}: {1} Pakete, {2:N0} KB" -f $OutputPath, $packages.Count, ((Get-Item $OutputPath).Length / 1KB))
