<#
.SYNOPSIS
  Runs the in-game self-tests (Fieldbook\FbSelfTest.cs) in the sandbox and prints the SELFTEST lines.

.DESCRIPTION
  Starts the game through launch-sandbox.ps1 with -fbselftest (windowed: the tests need a loaded world, and the sandbox must have a save to auto-load; see launch-sandbox.ps1),
  waits for it to quit on its own, then prints the SELFTEST lines from the newest log in %APPDATA%\7DaysToDie\logs. Exit code 0 when every check passed,
  1 when one failed, 2 when the run produced no result (the game did not reach the point where the tests run, or timed out).

.PARAMETER Build         Run `dotnet build -c Release` first.
.PARAMETER TimeoutSec    Give up and kill the game after this long (default 300).
#>
param(
    [switch]$Build,
    [switch]$Headless,
    [int]$TimeoutSec = 300
)

$ErrorActionPreference = 'Stop'
if (Get-Process -Name 7DaysToDie -ErrorAction SilentlyContinue) { throw 'The game is already running: close it first (or the self-test would disturb that session).' }

$logs   = Join-Path $env:APPDATA '7DaysToDie\logs'
$before = Get-Date
$extra = @('-fbselftest')
if ($Headless) { $extra += '-batchmode', '-nographics' } # untested: the headless client stays at the main menu, where the item XML is not loaded yet
$launch = @{ Extra = $extra }
if ($Build) { $launch.Build = $true }
& (Join-Path $PSScriptRoot 'launch-sandbox.ps1') @launch

$deadline = (Get-Date).AddSeconds($TimeoutSec)
while ((Get-Process -Name 7DaysToDie -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
if (Get-Process -Name 7DaysToDie -ErrorAction SilentlyContinue) { Get-Process -Name 7DaysToDie | Stop-Process -Force; Write-Warning "Timed out after $TimeoutSec s; the game was killed." }

$log = Get-ChildItem $logs -Filter 'output_log_client__*' | Where-Object { $_.LastWriteTime -ge $before } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $log) { Write-Error 'No log written by this run.'; exit 2 }
$lines = Select-String -Path $log.FullName -Pattern 'SELFTEST' | ForEach-Object { $_.Line -replace '^.*?\[Fieldbook\] ', '' }
$lines
if (-not ($lines -match 'SELFTEST DONE')) { Write-Error "No result in $($log.Name)."; exit 2 }
if ($lines -match 'SELFTEST FAIL') { exit 1 }
exit 0
