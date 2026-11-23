# Tunnel Boring Machine — Design (draft)

Target: 7 Days to Die V3.4 (b10), Unity 2022.3.62, Mono, net48 DLL mod + HarmonyX (game-provided).

## Vision
- Bore sizes 3x3 -> 5x5 -> 7x7; cutting-head tiers = dig speed vs. block hardness.
- Instruction-queue UI ("North: 1000m, Northeast: 500m, Down: 5 ...").
- Spinning cutting head removes blocks as it advances.
- Conveyor: rubble (vanilla harvest/destroy drops) to ground debris or attached storage.
- Optional auto-smelting (vanilla forge recipes).
- Higher tiers line walls with vanilla 3mTube*/3mTunnel* shapes (native 3x3; 5x5/7x7 need tiling).

## Phases
0. Scaffold (done): net48, refs, ModInfo, IModApi entry, deploy, git.
1. Proof of dig: custom console block (XML + Class), activation digs 3x3 x ~20 north, one slice/tick, server-side.
2. Queue UI (XUi window + controller), job persistence, start/stop.
3. Output to adjacent storage, ground overflow, multiplayer-safe.
4. Upgrades, recipes, progression, power/fuel.
5. Auto-smelt + lining.
6. Real model/animation (Unity 2022.3.62 asset bundles).

## Architecture principles
- Server-authoritative; block changes via the game's network-safe paths (e.g. SetBlocksRPC).
- Job state lives in a persisted TileEntity/save data, not in behaviour objects.
- Spread removal across ticks (7x7 = 49 blocks/slice).

## Risks
- Chunk unloading at distance (chunk observer vs. require proximity).
- Protection: trader areas, land claims, bedrock, water, POIs.
- Diagonals stair-step on the voxel grid; lining probably straight runs only.

## Open questions
- DECIDED (2026-11-23): whole machine travels (console + machine move with the dig). Needs a moving entity or block-relocation logic.
- DECIDED: no power in early phases; revisit in Phase 4.
- DECIDED: dedicated-server/multiplayer support, server-authoritative from the start.
- Which stand-in console block (powerSwitch01/02, controlPanelBase01-08, controlPanelTop01-07)? Confirm in-game.

## Dev workflow
- `dotnet build 7DaysToDie-TunnelBoringMod` builds and deploys to `%APPDATA%\7DaysToDie\Mods\TunnelBoringMod\`
  (`-p:DeployMod=false` to skip, `-p:GamePath=...` to override install path).
- Launch via `7DaysToDie.exe` (not the EAC launcher). Check the log / F1 console for `[TunnelBoringMod]`.
- Mod content (ModInfo.xml, Config/*.xml, Resources/) lives in `7DaysToDie-TunnelBoringMod/Mod/`.

## Engine findings (from decompiled Assembly-CSharp, V3.4 b10)
Decompiled source lives outside the repo: `C:\Users\edwar\repo\_decompiled\Assembly-CSharp\` (ilspycmd; regenerate with `ilspycmd -p -o <dir> Assembly-CSharp.dll`).

- **Block class lookup:** `ReflectionHelpers.GetTypeWithPrefix("Block", name)` tries `Block<name>` then raw `<name>` via `Type.GetType`,
  so `<property name="Class" value="TunnelBoringMod.TunnelBoringConsole, TunnelBoringMod"/>` -> class `TunnelBoringMod.BlockTunnelBoringConsole` (namespace required). No `[Preserve]` needed for mod types.
- **Activation:** `Block.OnBlockActivated(string cmd, World, pos, BlockValue, EntityPlayerLocal)` runs on the *client* that interacted.
  Commands come from `GetBlockActivationCommands`/`HasBlockActivationCommands`. Vanilla switches just call `SetBlockRPC` from there.
- **Client -> server:** define a `NetPackage` subclass in our assembly (read/write/ProcessPackage, `PackageDirection`).
  `NetPackageManager` finds subclasses in mod assemblies by `Type.Name` (via `ModManager.GetLoadedAssemblies`), so no manual registration;
  keep the class name unique. Must exist on both server and client (mod is required on both).
- **Block edits:** `World.SetBlocksRPC(List<BlockChangeInfo>)` applies locally and broadcasts (client sends to server). Call it on the server.
- **Server tick:** `ModEvents.GameUpdate` (per frame) / `UnityUpdate`; `Block.UpdateTick` (default rate 10) also available. Gate on `ConnectionManager.Instance.IsServer`.
- **Drops:** `SetBlocksRPC` alone does NOT drop items. Vanilla destruction goes through `Block.DamageBlock` -> `OnBlockDestroyedBy`;
  falling/tree code calls `block.DropItemsOnEvent(world, bv, EnumDropEvent.Destroy, prob, pos, randomOffset, lifetime, entityId, getSameItemIfNoneFound)`.
  Plan: for each block, call `DropItemsOnEvent(... Destroy ...)` (or collect `itemsDropped` for the conveyor), then `SetBlocksRPC` to Air.
- Still unverified: where `itemsDropped` ends up / whether it returns a list we can redirect into containers (Phase 3); terrain-density blocks need `SetBlockRPC(pos, bv, density)`.
- **Localization (3.4):** mods must ship `Config/Localization.csv` (`Localization.LoadPatchDictionaries` only reads `.csv`; `.txt` is silently ignored). Radial command labels use keys `blockcommand_<cmd>`.
- **Moving console:** the console block's position changes every step, so commands from a radial may carry a stale position; the server matches the nearest job (`BoringJobs.FindJobKey`). Phase 2 should give jobs stable IDs.
