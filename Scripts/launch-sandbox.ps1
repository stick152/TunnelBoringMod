<#
.SYNOPSIS
  Launch 7 Days to Die into an isolated user-data folder and auto-load its last save.

.DESCRIPTION
  Uses the game's own launch arguments (read from the decompiled game code):
    -UserDataFolder=<dir>  saves, logs, prefs and Mods live under <dir> instead of %APPDATA%\7DaysToDie
    -quick-continue        skip the menu and load the last save (GamePrefs from <save>\gameOptions.sdf)
    -skipintro             skip the splash screens
  (-RunAutomation is stubbed out in the retail build; it only logs "Disabled for this build type".)

  Mods are linked into <dir>\Mods as junctions to the deployed copies in
  %APPDATA%\7DaysToDie\Mods (TunnelBoringMod, Fieldbook and FieldbookCore), so a normal
  `dotnet build -c Release` is picked up by the sandbox with no extra step.
  Harmony comes from <game>\Mods\0_TFP_Harmony, which the game loads on its own.

  First run: the sandbox has no save, so quick-continue is dropped. Start a game by hand,
  quit, and every later run auto-loads that save.

.PARAMETER World     World folder of the save to continue (Saves\<World>\<Save>), e.g. 'West Jikonu Valley'. Default: Scripts\sandbox-save.txt, else the most recently saved sandbox save.
.PARAMETER Save      Save name to continue, e.g. 'TBM 01'.
.PARAMETER Sandbox   Sandbox folder (default: %USERPROFILE%\TbmSandbox).
.PARAMETER Build     Run `dotnet build -c Release` first.
.PARAMETER WithSample  Also build, deploy and load the FieldbookSample demo app (the Notes icon). Off by default: the sample is not part of the product.
.PARAMETER NoContinue  Do not pass -quick-continue (stop at the main menu).
.PARAMETER ExtraMods Mod folders (each containing ModInfo.xml) to junction into <dir>\Mods, e.g.
                     -ExtraMods 'D:\Mods\SomeMod','D:\Mods\Other'. Linked by folder name; a junction
                     with the same name is repointed, a real folder with that name is an error.
                     Other folders already in <dir>\Mods are left alone.
.PARAMETER Only      Suite mods to load (TunnelBoringMod, Fieldbook, FieldbookCore, FieldbookSample), e.g. -Only TunnelBoringMod,FieldbookCore
                     for the "TBM without the laptop" check. With -Only, every other junction in <dir>\Mods (the toy mods included) is removed first;
                     -ExtraMods are still added. Without it the three product mods load (plus FieldbookSample with -WithSample) and other junctions are left alone.
.PARAMETER AutoSpawn Skip the "Ready to spawn in the world?" dialog (passes -SkipSpawnButton=true, a game pref the game reads from the command line; GameManager skips the dialog and spawns at once).
.PARAMETER Extra     Extra game arguments, e.g. -Extra '-logfile','D:\x.log'.
#>
param(
    [string]$Sandbox = (Join-Path $env:USERPROFILE 'TbmSandbox'),
    [switch]$Build,
    [switch]$WithSample,
    [switch]$NoContinue,
    [switch]$AutoSpawn,
    [string]$World = '',
    [string]$Save = '',
    [string[]]$Extra = @(),
    [string[]]$ExtraMods = @(),
    [string[]]$Only = @()
)

$ErrorActionPreference = 'Stop'
$game    = 'D:\SteamLibrary\steamapps\common\7 Days To Die'
$exe     = Join-Path $game '7DaysToDie.exe'
$deploy  = Join-Path $env:APPDATA '7DaysToDie\Mods'
$mods    = 'TunnelBoringMod', 'Fieldbook', 'FieldbookCore'
if ($WithSample) { $mods += 'FieldbookSample' }
$Only    = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_.Trim() } | ForEach-Object { $_.Trim() })
if ($Only.Count -gt 0) { $mods = $Only }
$repo    = Split-Path -Parent $PSScriptRoot

if (-not (Test-Path $exe)) { throw "Game not found: $exe" }

# The links point at the deployed copies, which only a build puts there: if one is gone (mods removed from the game's Mods folder), build instead of linking to nothing.
if (-not $Build) {
    $gone = @($mods | Where-Object { $_ -ne 'FieldbookSample' -and -not (Test-Path (Join-Path (Join-Path $env:APPDATA '7DaysToDie\Mods') (Join-Path $_ 'ModInfo.xml'))) })
    if ($gone.Count -gt 0) { Write-Host "Deployed copy missing ($($gone -join ', ')): building first."; $Build = [switch]::new($true) }
}

if ($Build) {
    Push-Location $repo # the solution: the TBM mod, the core, the laptop mod and the sample each deploy their own folder
    try {
        if ($WithSample) { dotnet build -c Release -p:DeploySample=true } else { dotnet build -c Release }
        if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    } finally { Pop-Location }
}

$sandboxMods = Join-Path $Sandbox 'Mods'
New-Item -ItemType Directory -Force $sandboxMods | Out-Null

function Set-ModLink([string]$Src, [string]$Hint) {
    $link = Join-Path $sandboxMods (Split-Path -Leaf $Src)
    if (-not (Test-Path $Src)) { Write-Warning "Not found, skipping: $Src $Hint"; return }
    if (Test-Path $link) {
        $item = Get-Item $link -Force
        if ($item.LinkType -ne 'Junction') { throw "$link exists and is not a junction. Remove it and rerun." }
        if ($item.Target -contains $Src) { return }
        $item.Delete()   # junction only: removes the link, not the target's contents
    }
    New-Item -ItemType Junction -Path $link -Target $Src | Out-Null
    Write-Host "Linked $link -> $Src"
}

if ($Only.Count -gt 0) {
    # remove the links of everything not asked for (junctions only: the target's contents are untouched)
    foreach ($l in Get-ChildItem $sandboxMods -Force | Where-Object { $_.LinkType -eq 'Junction' -and $Only -notcontains $_.Name }) { $l.Delete(); Write-Host "Unlinked $($l.Name)" }
}

foreach ($m in $mods) { Set-ModLink (Join-Path $deploy $m) '(run with -Build)' }

# `pwsh script.ps1 -ExtraMods a,b` from another shell arrives as ONE string 'a,b': split it here (paths here contain no commas).
$ExtraMods = @($ExtraMods | ForEach-Object { $_ -split ',' } | Where-Object { $_.Trim() } | ForEach-Object { $_.Trim().Trim('"') })

foreach ($p in $ExtraMods) {
    $full = [System.IO.Path]::GetFullPath($p).TrimEnd('\')
    if ((Test-Path $full) -and -not (Test-Path (Join-Path $full 'ModInfo.xml'))) {
        Write-Warning "No ModInfo.xml directly in $full; the game will not load it (point at the mod folder itself)."
    }
    Set-ModLink $full ''
}

# Has the sandbox ever saved a game? (Saves\<world>\<name>\gameOptions.sdf, under Roaming or not.)
$hasSave = [bool](Get-ChildItem $Sandbox -Recurse -Filter gameOptions.sdf -ErrorAction SilentlyContinue | Select-Object -First 1)

# Trailing forward slash: the game builds "<root>Roaming" by plain concatenation, and a trailing
# backslash would escape the closing quote on the command line.
$root = ($Sandbox -replace '\\', '/').TrimEnd('/') + '/'
$gameArgs = @("-UserDataFolder=$root", '-skipintro')
if (-not $NoContinue) {
    if ($hasSave) {
        $gameArgs += '-quick-continue'
        # Which save quick-continue loads is the game's "last played" preference, which the normal game also writes (it shares it), so name the save here.
        # Order: -World/-Save, then Scripts\sandbox-save.txt (line 1 world, line 2 save name), then the sandbox save written most recently (new worlds are followed on their own).
        $saveWorld = $World; $saveName = $Save
        $pin = Join-Path $PSScriptRoot 'sandbox-save.txt'
        if (-not $saveWorld -and -not $saveName -and (Test-Path $pin)) {
            $lines = @(Get-Content $pin | Where-Object { $_.Trim() })
            if ($lines.Count -ge 2) { $saveWorld = $lines[0].Trim(); $saveName = $lines[1].Trim() }
        }
        if (-not $saveWorld -or -not $saveName) {
            $newest = Get-ChildItem (Join-Path $Sandbox 'Saves') -Recurse -Filter gameOptions.sdf -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($newest) {
                if (-not $saveWorld) { $saveWorld = $newest.Directory.Parent.Name }
                if (-not $saveName)  { $saveName  = $newest.Directory.Name }
            }
        }
        if ($saveWorld -and $saveName) {
            # quoted: Start-Process does not quote array items, and the unquoted game would see -GameWorld=West and a stray 'Jikonu'
            $gameArgs += "-GameWorld=`"$saveWorld`"", "-GameName=`"$saveName`""
            Write-Host "Save: $saveWorld / $saveName"
        }
    }
    else { Write-Host 'No save in the sandbox yet: starting at the menu. Create one, quit, and the next run auto-loads it.' }
}
# Write the log where every other session's log goes (without -logfile the game writes LocalLow\The Fun Pimps\7 Days To Die\Player.log, overwritten each run).
if (-not ($Extra -contains '-logfile')) {
    $logDir = Join-Path $env:APPDATA '7DaysToDie\logs'
    New-Item -ItemType Directory -Force $logDir | Out-Null
    $gameArgs += '-logfile', (Join-Path $logDir ('output_log_client__' + (Get-Date -Format 'yyyy-MM-dd__HH-mm-ss') + '.txt'))
}
if ($AutoSpawn) { $gameArgs += '-SkipSpawnButton=true' }
# Test sessions always get the debug menu (Q key) and god mode without flight: the mod's DevDefaults reads this argument once the player has spawned.
$gameArgs += '-tbmdebug'
$gameArgs += $Extra

Write-Host "Launching: $exe $($gameArgs -join ' ')"
Start-Process -FilePath $exe -ArgumentList $gameArgs -WorkingDirectory $game
