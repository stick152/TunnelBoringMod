# "Load me in": start the sandbox on the play-test save, spawn the player, and print the log path for the assistant to watch.
# The user plays from there; the assistant only reads the log (no keystrokes, teleports or screenshots).
# Does not build: deploy first (dotnet build -c Release in 7DaysToDie-TunnelBoringMod\, game closed).
param([string]$World = 'North Sufeu Valley', [string]$Save = 'zz props')

if (Get-Process 7DaysToDie* -ErrorAction SilentlyContinue) { 'a game is running: not launching'; exit 1 }
Set-Location (Split-Path $PSScriptRoot -Parent)
. .\Scripts\drive-game.ps1   # $TbmCmdFile and Wait-Log
$out = & .\Scripts\launch-sandbox.ps1 -AutoSpawn -World $World -Save $Save -Extra "-tbmcmdfile=$TbmCmdFile" *>&1
$log = [regex]::Match(($out -join "`n"), 'output_log_client__[0-9_\-]+\.txt').Value
if (-not $log) { 'no log name in the launch output:'; $out; exit 2 }
$full = "$env:APPDATA\7DaysToDie\logs\$log"
if (Wait-Log $full 'PlayerSpawnedInWorld' 300) { 'spawned' } else { 'no spawn seen' }
"LOG=$full"
