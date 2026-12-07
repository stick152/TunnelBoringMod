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

## Spike result (2026-12-07, verified in the game log)

A toy kernel (`ZZ_ToyKernel`) and a toy child (`AA_ToyChild`) were built, deployed and loaded. The child's folder sorts before the kernel's, so the child loaded and initialised first, the hard order (it matches Vortex-ordered children against a core). Result: the child's reference to the kernel DLL resolved from the other mod's folder, the child called `Kernel.RegisterApp` in its own `InitMod` before the kernel's `InitMod` ran, the call worked, and the kernel's static state still held it when the kernel initialised later. The kernel DLL was loaded from one path only, and the child folder did not contain a copy. The toy projects were in `Spike/` (untracked) and the toy mods were removed from the Mods folder; the source stays in `Spike/` unless deleted.

Not tested, and worth testing before relying on it:
- A child that ships its own copy of the kernel DLL (rule: nobody does; the bundle script should check).
- A child built against kernel API v1 running with a v2 kernel: what the game does, and a clear failure message.
- A child registering Harmony patches or XML through the kernel (only the plain C# call was tested).
- The dedicated-server load path (`Assembly.Load` of bytes instead of `LoadFrom`), where reference resolution may differ.

## Reference: how Mazriq's vehicle mods do it (read from folders, ModInfo, readmes, XML and the log; their DLLs were not decompiled)

- Core `MazriqVehicleCore` (shared code, paint, ammo, UI windows, asset bundles) and many children (`MazriqDefender110` and others). Children loaded before the core under Vortex and still initialised correctly.
- A child is mostly data: game XML plus a plain config file (`MazriqVehicle.txt`: controls, drive power, ram weight) the core reads; some children ship a small DLL for vehicle-specific behaviour, the aircraft ones none.
- Dependency is by documentation only ("Needs Mazriq Vehicle Core"); the core stays backward-compatible with old children (a child asking for core 1.0.18 runs on 1.24.2).
- A `mzdiag` console command reports on the mods and errors. We want the equivalent.
- The Gears mod loads a `ModSettings.xml` per mod; it may be a ready-made settings UI for children. Not looked at.

## Design rules for the kernel

- **Order independence.** Children register in their `InitMod`; the kernel finishes its own setup later and must accept registrations made before it initialises.
- **Version check.** The kernel exposes a version and a compatible range; a child checks it in `InitMod` and logs a clear refusal instead of crashing. Stay backward-compatible where we can.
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

- [ ] Test the four untested points above (a second spike, `Spike/` is still there).
- [ ] List what the current code would put in the kernel versus each child (namespaces and project references first, in this one solution; one build, separate DLLs; packaging is a script afterwards).
- [ ] Decide the placeholder names and the folder-name rule for a manual (non-Vortex) install.
- [ ] Add the `diag` console command and the version check as the first real kernel pieces.
- [ ] Look at Gears' `ModSettings.xml` as a possible settings route.
