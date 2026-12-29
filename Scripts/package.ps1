<#
.SYNOPSIS
  Build the release zip: dist\TunnelBoringMod-<version>.zip holding the three mod folders.

.DESCRIPTION
  The same zip is for players and for a dedicated server: unzip it into the Mods folder of each. Built from the repo (not from the
  deployed copies), so nothing left over in a Mods folder gets in; no .pdb files. Does not deploy, so it can run while the game is open.
  The version is TunnelBoringMod's <Version> in ModInfo.xml. The patch notes (Documentation\Releases) go into the zip as
  TunnelBoringMod-PatchNotes.md; there must be a file for that version.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$mods = [ordered]@{ FieldbookCore = 'FieldbookCore'; Fieldbook = 'Fieldbook'; TunnelBoringMod = '7DaysToDie-TunnelBoringMod' }

Push-Location $repo
try {
    foreach ($m in $mods.GetEnumerator()) {
        dotnet build (Join-Path $m.Value "$($m.Value).csproj") -c Release -p:DeployMod=false --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw "Build failed: $($m.Key)" }
    }
} finally { Pop-Location }

$dist  = Join-Path $repo 'dist'
$stage = Join-Path $dist 'stage'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
foreach ($m in $mods.GetEnumerator()) {
    $project = Join-Path $repo $m.Value
    $to = Join-Path $stage $m.Key
    New-Item -ItemType Directory -Force $to | Out-Null
    Copy-Item -Recurse (Join-Path $project 'Mod\*') $to
    Copy-Item (Join-Path $project "bin\Release\$($m.Key).dll") $to
}

$version = ([xml](Get-Content (Join-Path $stage 'TunnelBoringMod\ModInfo.xml'))).xml.Version.value
$releases = Join-Path $repo 'Documentation\Releases'
if (-not (Test-Path (Join-Path $releases "$version.md"))) { throw "No patch notes: Documentation\Releases\$version.md" }
$notes = Get-ChildItem $releases -Filter '*.md' | Where-Object BaseName -Match '^\d+\.\d+\.\d+$' |
    Sort-Object { [version]$_.BaseName } -Descending | ForEach-Object { Get-Content -Raw $_.FullName }
Set-Content (Join-Path $stage 'TunnelBoringMod-PatchNotes.md') ($notes -join "`n")
$zip = Join-Path $dist "TunnelBoringMod-$version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Remove-Item -Recurse -Force $stage
Write-Host "Packaged $zip"
