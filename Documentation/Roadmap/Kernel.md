# Kernel: a small core with child mods

The plan to turn the TBM from one mod into a shared core (the kernel) plus child mods that can be installed alone or together, with a bundle that unpacks all of them. Nothing in the real mod has been split yet; this file records the decision, what the game allows (verified), what the spike proved, and the order of work.

Part of the roadmap; the index is in `../Roadmap.md`. Written 2026-12-07 from a design conversation. Everything marked **verified** was read in the decompiled game code (`ModManager.cs`, `Mod.cs`, `XmlPatcher.cs`) or seen in a game log; everything else is a plan or a guess.

## Intent (decided 2026-12-07, not started)

- One core mod (the kernel), small on purpose, that every child depends on. Children are separate mods that work alone with the kernel or together.
- A bundle download unpacks the kernel and every child side by side. It holds no code of its own, so it costs nothing to keep in sync.
- Candidate children (from the existing code, none split yet): drone camera and minimap, survey and ore scanning, route planning, the laptop and its apps, the boring machine, shaft digger, lining/rails/corner classifier, project records and undo, found-loot content (laptops, thumb drives), the FPV helmet.
- The kernel keeps only what every child needs: the laptop shell and app slots, the media/drive model (an item with a typed payload), a registry children add apps, payload types and loot to, settings, save records, the industrial UI kit (see the industrial-HMI memory), a version number and a "what is installed" check, and a `diag` console command. Features go in children. The reference model we looked at, Mazriq Vehicle Core, is at version 1.24 and carries paint, ammo, turrets and an aircraft module; that is the trap to avoid.
- Names are placeholders (see `Misc.md`). Every mod `Name` must be unique and match `[0-9a-zA-Z_-]+`, and the bundle and the single downloads must use the same names.

## What the game allows (verified from the decompiled code)

1. Mods are the immediate subfolders of `Mods/`, each with its own `ModInfo.xml`. A bundle therefore cannot be a folder of mods; it is a zip that unpacks side by side.
2. There is no dependency field in `ModInfo.xml` (v2 reads Name, DisplayName, Version, Description, Author, Website, SkipWithAntiCheat). Dependency checks have to be ours.
3. Load order, `InitMod` order and XML patch order all follow the sorted folder names (with `TFP_Harmony` forced first). Under Vortex the folder names are set by the manager (`AAH-`, `ABW-`...), so we cannot depend on any order. The kernel and children must work in either order.
4. Only DLLs in a mod folder's top level are loaded (`Assembly.LoadFrom`; on a dedicated Windows server `Assembly.Load` of the bytes). Every `IModApi` in them gets `InitMod`.
5. XML patches can test whether another mod is loaded (`XmlPatchConditionEvaluator` calls `ModManager.ModLoaded`), so a child's XML can depend on the kernel being present.
6. A duplicate mod `Name` is rejected (`DuplicateModName`).
7. Any mod with a DLL needs EAC off: the v2 parser never sets `AntiCheatCompatible`. Say so on every download page.

## Spike results (2026-12-07, verified in game logs; client and dedicated server)

Toy projects in `Spike/` (outside the main solution): `ToyKernel`, `ToyChild` (version-guarded, with conditional XML and a Harmony patch applied through the kernel), `ToyChildCopy` (wrongly ships its own kernel DLL), `ToyChildNaive` (no version guard). Deployed with folder names that sort children before the kernel (`AA_`, `AB_`, `AC_`, `ZZ_`), the hard order that Vortex-ordered children have against a core. The dedicated server was run by starting `7DaysToDie.exe -batchmode -nographics -dedicated` with a temp config and a throwaway save (deleted afterwards). All toy mods are removed from the Mods folder; the source stays in `Spike/`.

1. **Basic binding (client, first spike).** A child's reference to the kernel DLL in another mod's folder resolves even when the child initialises first; the call works and the kernel's static state still holds the registration when the kernel initialises later. Also holds on the dedicated server.
2. **Version mismatch (server).** With a breaking v2 kernel (`RegisterApp` gone, `ApiVersion` "2.0"): the guarded child read `Kernel.ApiVersion`, logged a refusal and the game carried on; the unguarded child failed with `Method not found: void ToyKernel.Kernel.RegisterApp(string,string)`, which the game logged as a failed `InitMod`, and went on. Two rules came out of it: (a) the guard has to be in a different method from the kernel calls, because the missing-member error is thrown when the calling method is JIT-compiled, so the unguarded child's own first log line never printed; (b) the version must be a property or static readonly, never a `const`, which is baked into the child at compile time and cannot detect anything.
3. **Conditional XML and Harmony through the kernel (server and client).** `<conditional><if cond="mod_loaded('ToyKernel')">` appended an item (present) and `mod_loaded('NoSuchModAnywhere')` did not (absent). `Kernel.PatchAssembly` ran `new Harmony(id).PatchAll(childAssembly)`, and the child's postfix fired during game load. Not tested: patches from different children colliding.
4. **A child that ships its own kernel copy goes wrong silently, differently on each side.** Same assembly identity (name and version) in two folders:
   - **Client (`LoadFrom`):** the second load returns the first-loaded assembly, so there is one kernel instance, but it is whichever copy loaded first (here the stray one in `AB_`, not the one in `ZZ_`), and the real kernel mod's `InitMod` ran on that copy. The kernel's `InitMod` also ran twice (once per mod folder that contained it). A stray copy that is older or different but has the same assembly version would silently win.
   - **Server (`Assembly.Load` of bytes):** two separate kernel instances. All children bound to the first (the stray copy), the real kernel in `ZZ_` initialised alone and reported 0 apps while 3 sat in the other copy. No error anywhere.
   - Not tested: the same DLL name with a different assembly version on the client (probably two instances too).
5. **Server detail.** `Assembly.Location` is an empty string for assemblies loaded from bytes. Use `Mod.Path` to find files next to a DLL.

## Slice 1: the kernel project exists (built 2026-12-07, loads on a dedicated server, waiting for a client play-test)

`TbmKernel/` (assembly and mod name `TbmKernel`, folder in Mods `TbmKernel`, namespace `TbmKernel`) is a real project in the solution; `7DaysToDie-TunnelBoringMod` references it with copy-local off, and a build target fails if a `TbmKernel.dll` ever lands in the TBM mod's folder. The TBM mod is the first child.
- **Kernel API (`Kernel.cs`):** `Kernel.ApiVersion` (a property), `IsCompatible(major)`, `RegisterChild(name, version)`, `Children`, `IsInstalled(modName)`; the mod entry point (`KernelApi`, idempotent, patches its own assembly with Harmony and reports a stray copy at startup); and the console command `tbmk` (version, which mod folder the loaded kernel came from, how many kernel assemblies are loaded, registered children, a warning on a stray copy).
- **Moved in (git history kept, namespace changed from `TunnelBoringMod` to `TbmKernel`):** `RowList` (now public), `PanelIcons`, `IPanelHost` with `PanelKind`, `ScaledWindowRectPatch`, `HoldRepeater`. `HoldRepeater` used to name the TBM windows; a child now says which controllers are its own with `HoldRepeater.RegisterOwner(...)`.
- **Child side:** `TunnelBoringModApi.InitMod` checks `Kernel.IsCompatible(1)` and refuses with a clear log line, then runs `Start` (a separate method so the check can run first), which registers the child and the hold-repeat owner.
- **Not done:** the TBM mod's XML (windows, items) is not yet wrapped in `mod_loaded('TbmKernel')` conditions, so with the kernel missing the DLL fails to start but the XML still patches in. Wrap it when the XML is next touched.

### What could move next (from a quick dependency scan; type-name matches, so some links are false)
- **Log tag decoupled (built 2026-12-07, builds, server log text unchanged, not yet play-tested in a client).** `TbmKernel.Logger` (`Logger.For(tag)`, `Out`/`Warning`/`Error`) puts a mod's tag in front of every line; the TBM mod has `Tbm.Log` and `Tbm.Tag` (`Tbm.cs`). 145 hand-written `Log.X($"[{TunnelBoringModApi.ModId}] ...")` calls became `Tbm.Log.X($"...")` and the 11 `Diag.Out` ones use `Tbm.Tag`; nothing outside `TunnelBoringModApi.cs` and `Tbm.cs` names `ModId` any more. My earlier note that this coupling "blocks most other moves" was overstated: only about 14 of the 156 uses were in files that are kernel candidates (`GlobalSettings` 2, `HeldLaptop` 6, `MachineSettings` 5, `XUiC_TbmHelp` 1). The kernel's own code and `HoldRepeater` still write `[TbmKernel]` by hand and can switch to a `Logger` when touched. `Diag.Out` still takes the tag in its text; it takes a `Logger` when `GlobalSettings` moves.
- A moved class must keep working through the game's XML. `BlockShaftDigger` is named in XML as `TunnelBoringMod.ShaftDigger, TunnelBoringMod` (namespace and assembly), so moving it needs the XML changed to match; `XUiC_*` controllers are found by name across all mod assemblies, so those can move.
- **Settings store split out (built 2026-12-07, builds, not yet play-tested).** `TbmKernel.SettingsFile.For(fileName, logger)` is a generic per-mod settings file: a mod registers `Add(key, getter, setter)` per setting (setters clamp), plus optional `OnFirstRun`, `Unregistered` and `WriteExtra` hooks; the store loads, notices changes every 2 s and writes. `GlobalSettings` stays in the TBM mod as the registration of TBM's own keys (same file `TunnelBoringMod-settings.txt`, same keys and order, so existing files read the same) and keeps its public API. A child makes its own store and file, so settings are keyed per child. `Diag` stays in TBM for now: it reads `DetailedLog`, which is a TBM setting.
- `GlobalSettings`/`Diag` (settings store, detailed log) and `TbmPanelBase` look like the next kernel candidates, but `GlobalSettings` still points at `BoringJobs`, `DroneCam`, `LaptopDesktop`, `LaptopZoom`, `Survey`, `SurveyFlight` and `MachineSettings`, so it needs the settings split into a kernel store plus per-child registration before it moves.
- `TbmKey` (key bindings) and `UserPresets`/`PresetNames` are small but tied to carrier code.
- The laptop shell (`LaptopDesktop`, `LaptopWindows`, `LaptopWindowsUi`, `LaptopDesktopUi`, `LaptopZoom`, `HeldLaptop`) is the biggest kernel piece by design. `XUiC_TbmLaptop` (1458 lines, 29 outgoing links) holds every app's code in one class and has to be split into a shell plus apps that register with the kernel before the shell can move. That is a design task, not a mechanical move.
- `BoringJobs` (7588 lines, 15 outgoing, 24 incoming) is the machine's heart and stays in the TBM child.

## Reference: how Mazriq's vehicle mods do it (read from folders, ModInfo, readmes, XML and the log; their DLLs were not decompiled)

- Core `MazriqVehicleCore` (shared code, paint, ammo, UI windows, asset bundles) and many children (`MazriqDefender110` and others). Children loaded before the core under Vortex and still initialised correctly.
- A child is mostly data: game XML plus a plain config file (`MazriqVehicle.txt`: controls, drive power, ram weight) the core reads; some children ship a small DLL for vehicle-specific behaviour, the aircraft ones none.
- Dependency is by documentation only ("Needs Mazriq Vehicle Core"); the core stays backward-compatible with old children (a child asking for core 1.0.18 runs on 1.24.2).
- A `mzdiag` console command reports on the mods and errors. We want the equivalent.
- The Gears mod loads a `ModSettings.xml` per mod; it may be a ready-made settings UI for children. Not looked at.

## Design rules for the kernel

- **Order independence.** Children register in their `InitMod`; the kernel finishes its own setup later and must accept registrations made before it initialises.
- **Version check.** The kernel exposes a version (a property, never a `const`) and a compatible range; a child checks it in `InitMod`, in a method separate from any kernel calls, and logs a clear refusal instead of failing. Stay backward-compatible where we can.
- **Kernel `InitMod` must be idempotent**, since it can run more than once if a copy of the DLL is in another folder. The kernel can also detect a duplicate at runtime (compare the loaded assembly's path with `Mod.Path`, not `Location` on a server) and log a loud warning.
- **Build-time guard.** The bundle script and the child build fail if a kernel DLL is found anywhere but the core's folder. A stray copy fails silently otherwise (see Spike results, point 4).
- **Graceful absence.** A child asks the kernel what is installed and degrades (no drone app without the drone mod). No child depends on another child; shared types live in the kernel.
- **One kernel copy.** The kernel DLL lives only in the core's folder; children reference it with copy-local off (`Private=false`) and never ship it.
- **Saves.** Each child saves under its own key; removing a child must not corrupt the rest. Nothing may touch character or world data except through the machines' normal jobs.
- **Server authority.** Drives, installs and anything with consequences are server-authoritative, as the boring jobs already are.
- **Cheap to add a child.** A child should need only its XML, a small config file and perhaps a small DLL, as with Mazriq.

## Game-content ideas that depend on the kernel (brainstormed 2026-12-06/07, none built or verified)

The thumb-drive and found-laptop ideas live here until they are firm enough for `Laptop.md`.

- **Thumb drives as discoverable loot, a typed payload per drive** (kernel owns the item; children register payload types): empty or junk, loot map, software/install disk, and (Hacker child only) malware. Malware is an opt-in risk: whoever installs the Hacker mod signs up for it, so the risk can be real. It should stay learnable: clues before plugging in, hits only when ignored.
- **Sandboxing as a skill:** plug an unknown drive into a scratch (cheap or dead) laptop with an inspect app that reveals clues, better with tools or perks. What a virus does should depend on the player's setup and map to learnable symptoms (a miner that drains the battery, a leak of route plans, a payload that calls a horde, a fake corruption message).
- **Found laptops** (construction-site containers; states dead, locked, booted) with quality setting the app slots; trader refurbs with visible flaws (soft risk); crafting later. OS builds as lootable install drives. Only the first OS (SiteOS, what is built) is real; the rest are ideas.
- **Hard limits I set myself:** a virus may only affect the laptop's own state, never world or character data; no unannounced save loss.
- **Vanilla facts seen in the decompiled code (2026-12-06):** `EntityBandit : EntityHuman : EntityEnemy` exists; faction/standing code exists (`NPCInfo`, `QuestClass`, `XUiC_TraderWindow`, `UAIConsiderationTargetFactionStanding`) and any reputation feature should reuse it; `TileEntityPoweredTrigger` exists. Not checked: whether bandits spawn, how loot items get per-instance data when generated (needed for a drive that rolls its payload on creation), doors and keypads, secure containers.

## Next steps (none started)

- [x] Test the four points left open by the first spike (done 2026-12-07, see Spike results). Still open: a version mismatch on the client (tested on the server only); a stray kernel copy with a different assembly version; patches from two children colliding.
- [~] List what the current code would put in the kernel versus each child (namespaces and project references first, in this one solution; one build, separate DLLs; packaging is a script afterwards). Slice 1 built; see "What could move next".
- [ ] Decide the placeholder names and the folder-name rule for a manual (non-Vortex) install.
- [~] Add the `diag` console command and the version check as the first real kernel pieces. Built in slice 1 (`tbmk`, `Kernel.IsCompatible`), untested in a client.
- [ ] Look at Gears' `ModSettings.xml` as a possible settings route.
