# TunnelBoringMod: start here (for a fresh session)

C# DLL mod (net48, HarmonyX) for **7 Days to Die V3.4 (b10)**, Unity 2022.3.62. A tunnel boring machine on a minibike-based carrier, growing into a tunnel and construction mod: map route planning, surveys flown by the player's own drone, a drone camera and minimap, and a handheld laptop (planned).
Remote: https://github.com/stick152/TunnelBoringMod (private), branch `main`. Code is in the nested folder `7DaysToDie-TunnelBoringMod/`.

## Read these first
- `Documentation/Roadmap.md`: index (phase table, open questions, decisions) plus the area files in `Documentation/Roadmap/` (Carrier, ShaftDigger, Laptop, Helmet, Drones, Route-Survey, Tunnel-Lining-Rails, Misc): what is built, what is next, the backlog (very long lines; each entry is one `- [ ]`/`- [~]`/`- [x]` bullet with its reasoning). Update the area file whenever a slice finishes or a request comes in.
- `Documentation/Design.md`: engine findings from the game code, design drafts, "Dev workflow", "UI arrangement (sketch)".
- `Documentation/Modules.md`: the machine family and add-on modules.

## Where things are on this machine
- Game: `D:\SteamLibrary\steamapps\common\7 Days To Die` (assemblies in `7DaysToDie_Data\Managed`; vanilla XML in `Data\Config`, which is the reference for XML patching). The csproj property `GamePath` points there.
- **Decompiled game source: `%TEMP%\gamesrc`** (`C:\Users\edwar\AppData\Local\Temp\gamesrc`, ~3400 `.cs` files, one file per class, e.g. `EntityDrone.cs`, `DroneManager.cs`, `XUiC_MapArea.cs`). It is Assembly-CSharp only. Search it with Grep before guessing any game behaviour. Temp can be cleaned; regenerate with
  `ilspycmd.cmd -p -o "%TEMP%\gamesrc" "D:\SteamLibrary\steamapps\common\7 Days To Die\7DaysToDie_Data\Managed\Assembly-CSharp.dll"` (ilspycmd 11.2 is a dotnet tool in `~\.dotnet\tools`, not on the bash PATH: call `ilspycmd.cmd`). Only decompile the game's own code; never decompile other people's mods.
- Mod deploys to `%APPDATA%\7DaysToDie\Mods\TunnelBoringMod\` (the build does it). Harmony comes from `<game>\Mods\0_TFP_Harmony`.
- **Game logs:** `%APPDATA%\7DaysToDie\logs\output_log_client__<date>__<time>.txt` (newest = last session). Our lines are tagged `[TunnelBoringMod]`. Also the in-game F1 console.
- Build: `dotnet build -c Release` in `7DaysToDie-TunnelBoringMod\` (builds and deploys; `-p:DeployMod=false` to skip). Success shows `0 Error(s)`. Launch the game with `7DaysToDie.exe` (not the EAC launcher). The user play-tests. The pure arithmetic is unit-tested: `dotnet test Fieldbook.Tests` (xunit; it compiles in game-free files such as `Fieldbook/BatteryMath.cs`, so put new testable logic in files that use no game types).
- **Sandbox launch:** `pwsh Scripts\launch-sandbox.ps1 [-Build] [-NoContinue] [-ExtraMods <mod folders>]` starts the game in an isolated user-data folder (`%USERPROFILE%\TbmSandbox`) and auto-loads its last save (`-quick-continue`; `-RunAutomation` is disabled in retail). Details in `Documentation/Design.md` "Dev workflow". The script passes `-logfile`, so sandbox runs write their log to `%APPDATA%\7DaysToDie\logs` like any other (before that, the log was only in `%USERPROFILE%\AppData\LocalLow\The Fun Pimps\7 Days To Die\Player.log`, overwritten per run; `Player-prev.log` keeps the last one); saves, mod settings files and carrier data are under the sandbox folder.
- Mod content (XML, `ModInfo.xml`, localization) is in `7DaysToDie-TunnelBoringMod\Mod\`; the UI windows are in `Mod\Config\XUi_InGame\windows.xml`.

## Working rules (the user's)
- **Commit and push only when the user asks.** End commit messages with `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Local edits are fine; anything outward-facing needs a request.
- **Do the math, don't guess.** Verify from the decompiled game code or the logs and say what was verified and what was not. Report failures and untested work plainly.
- The user play-tests each slice and reports; do not call something confirmed until they have.
- Use they/them for people. Keep replies short and plain: what was done, what to check, what is untested.
- Line endings: the working tree is mostly LF here but git normalises to CRLF; do not reformat whole files.
- Tooling quirks (Windows, Git Bash): the bash tool can collapse backslash escapes in heredocs, so for Python edit scripts write the file with the Write tool or use `chr(92)`/`chr(13)`; do not rely on `\t`/`\r` in heredocs.

## How the code is laid out
- **Three projects.** `FieldbookCore/` is the shared core (its own mod, `Mods\FieldbookCore`; see `Documentation/Roadmap/Kernel.md`): the version/registry API, the `fbc` console command, and the panel widgets `RowList`, `HoldRepeater`, `PanelIcons`, `IPanelHost`, `ScaledWindowRectPatch`, and `Logger`. The TBM mod logs with `Tbm.Log.Out("text")` (tag added for you). `7DaysToDie-TunnelBoringMod/` (below) is the TBM mod and the first child; it references the kernel and never ships `FieldbookCore.dll`. `Fieldbook/` is the laptop shell mod (`Mods\Fieldbook`, command `fb`): desktop, taskbar, held model, the laptop item, and the Settings and Everything apps; it references the core only. The core also holds the laptop window state and app-window helpers (`Laptop`, `LaptopWindows`, `LaptopDesktop`, `XUiC_AppWindow`, `AppWindowHost`). TBM brings its own apps (`TbmApps.cs`, `XUiC_Tbm<App>` windows). `Spike/` holds throwaway experiments (not in the solution).
- Entry and wiring: `TunnelBoringModApi.cs` (mod init, Harmony patching, the GameUpdate tick that calls `SurveyFlight.Tick`, `DroneLane.Tick`, `DroneCam.KeyTick`), `ConsoleCmdTbm.cs` (the `tbm ...` console command: the home of every setting until the laptop has a settings tab), `GlobalSettings.cs`, `MachineSettings.cs`.
- The boring machine: `BoringJobs.cs` (server-authoritative jobs: dig, line, shafts, staged placement), `BoreProgram.cs`, `PathWalker.cs`, `BoreStore.cs`, `BoringService.cs`, `CarrierDrive.cs`, `CarrierMarks.cs`, `CarrierSpike.cs`, `CarrierUi.cs`, `UndoHistory.cs`, `UndoJournal.cs`, `ProjectRecords.cs` (plans, sections, shafts, saved in our own file), `PresetNames.cs`, `UserPresets.cs`, `XUiC_TbmWindow.cs`, `XUiC_TbmHelp.cs`, `TbmKey.cs`, `NetPackageTbm*.cs`.
- Route planning (on the terminal map in the laptop; the game's own map is no longer touched): `TerminalMap.cs` and `MapApp.cs` (the map app), `PlanActions.cs` (propose/use route/survey a plan), `MapShared.cs` (route colours, project bounds, hover texts), `RoutePreview.cs`, `RouteSearch.cs`, `RouteGrid.cs`, `RouteProfile.cs` (side view picture for the terminal map), `StartMarker.cs` (START waypoints on the compass).
- Survey: `Survey.cs` (the reading, hazards per column, ore kinds and the ore filter, save file), `SurveyFlight.cs` (the flight, by the drone or the player), `SurveyDrone.cs` (tier numbers).
- Drone: `DroneLane.cs` (the vanilla `EntityDrone` flown along a lane, `Nearest`, `Home`), `DroneCam.cs` (camera, minimap, first/third person, F7).
- Key engine facts are in `Design.md` and the Roadmap entries; the ones that bite most: `Origin.position` is the floating-origin offset (Unity position = world position - Origin.position); a drone's transform is not at `drone.position`; only chunk observers with `bBuildVisualMeshAround` build chunk meshes; `OcclusionManager.forceAllVisible` is needed for a second camera; vanilla allows one `entityJunkDrone` per owner (placement check only).

## Memory
The assistant's own notes (design intent, preferences) are in the Claude memory folder for this project; `Roadmap.md` is the source of truth for status, so keep it current.
