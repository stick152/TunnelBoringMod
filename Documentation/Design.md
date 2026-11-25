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
2. Programs, persistence and UI, in sub-phases (decided 2026-11-23):
   - 2a: path/profile/program model, stop conditions, pause-when-no-player-near, text programs (F1 `tbm` command + radial preset cycling). **Done, play-tested, pushed.**
   - 2b: persistence (own save file `TunnelBoringMod.jobs.txt` in the save-game dir, stable job IDs, event log in `tbm status`). **Done, play-tested, pushed.**
   - 2c (in progress; see `Roadmap.md`): XUi window with a draft segment editor and queue; manhole shafts added. Path preview, gauges and saved-program picker still to do.
3. Output to adjacent storage, ground overflow, multiplayer-safe.
4. Upgrades, recipes, progression, power/fuel.
5. Auto-smelt + lining.
6. Real model/animation (Unity 2022.3.62 asset bundles).

## Architecture principles
- Server-authoritative; block changes via the game's network-safe paths (e.g. SetBlocksRPC).
- Job state lives in persisted save data (our own file in the save-game dir), not in behaviour objects. A custom TileEntity is not practical: `TileEntityType` is a fixed enum.
- Three independent layers: **path** (`PathWalker`: centerline cells from a program), **profile** (`BoreProfile`: cross-section stamp), **lining/extras** (post-step passes: lining, rails, storage). Round/half-round finishes and rails plug into the last two without touching the path.
- Programs are text (`BoreProgram`): the same string is the save format, the network payload and the future UI's output.
- Directions are relative where possible (turns, F = forward) so saved programs are reusable anywhere; the start heading is the player's facing snapped to 45 degrees.
- Spread removal across ticks (7x7 = 49 blocks/slice); only the *new* cells of the stamp are processed each step.

> Status, backlog and test checklists live in `Roadmap.md`.

## Program syntax (Phase 2a)
Tokens separated by spaces, e.g. `N1000 NE500 D5 L90/8 F50 D1:4x*`.
- `N NE E SE S SW W NW` + metres or `*` (until stopped): absolute compass heading. `F` = keep heading. `U`/`D` + metres are no longer accepted (vertical shafts are manholes `M`/`MD`); slopes are `U`/`D1:<run>x<metres|*>` with run 8, 6, 4, 3, 2 or 1 only; climbing is limited to 1:3.
- `L`/`R` + `degrees/radius`: arc turn relative to the current heading (radius 3-64).
- `U`/`D` + `rise:run` + `x` + metres or `*`: slope along the current heading (fixed grades only: 1:8, 1:6, 1:4, 1:3, 1:2, 1:1; 1:1 is 45 degrees). Length counts horizontal metres.
- Nothing may follow an until-stopped (`*`) segment. Lengths are metric (a 10 m diagonal is about 7 cells each way).
- Stop conditions: program complete, bedrock block or y < 3, trader area / land claim (`World.CanPlaceBlockAt`), water ahead, console removed, job length cap (4000 m).
- **Pause rule (decided):** the machine runs only while a player is within 48 m of it; otherwise it pauses and resumes when a player returns. No chunk force-loading (`ChunkManager.AddChunkObserver` exists if ever wanted).
- Known limit: the profile is an axis-aligned box swept along the path, so diagonal tunnels come out wider (about 4 blocks across for a 3-wide bore). A true oriented/round profile comes with the finishes work.

## Ashen Rails integration (Phase 5, soft dependency)
Mod `AshenRails` v3.4.1.3 by Red_Torch_TV (assembly `AD2Railroads`, all blocks `ad2Rail*`). Detect with `ModManager.GetMod("AshenRails")`; look blocks up by name, never reference its DLL. Keep block names in a small adapter config.
- Track pieces are multi-blocks: straight 2x1x2, short 2x1x1, 90-degree curve 7x1x7, 45-degree curves/diagonals/offsets/switches/crossings. Ramps rise 1 over 4 / 6 / 8 blocks (`ad2RailTrackRamp4`, `ad2RailTrackRamp`, `ad2RailTrackRamp8`, plus `...Free` variants); ramps use a concrete subgrade (`RailSubgrade` = `concreteShapes:ramp6m0` / `ramp8m0`).
- Placement rules (public `AD2RailPlacement.CheckPiece`): cells free, not trader-protected, claim rights, solid level ground. A rail-ready program must use rail-compatible radii and slopes (steepest ramp is 1:4, about 14 degrees).
- Recipes: `ad2RailTrackVariantHelper` = 1 forged iron + 3 wood (workbench); ramp helper = 3 track helpers + 60 concrete mix. Source from the machine's storage in Phase 3+.
- Ashen Rails has a ~6000-line track planner (`AD2RailPlanner`); read it before writing our own rail layout.

## Lining shapes (Phase 5)
Vanilla shapes: `3mTunnelCenter` (+ Corner, Cross, Tee, Inside/Outside variants), `3mTubeCenter`/`3mTubeCorner`/`3mTubeCenterStraight`, `cube5mArch01-05`, `cube5mRound01-04`. 3 m shapes fit a 3x3 bore; the 5 m shapes suit 5x5. Rotation/orientation values still to be worked out.

## UI (Phase 2c) - XUi capabilities
Window layout is XML (mod `Config/XUi_InGame/windows.xml` + `xui.xml` appends) with C# controllers. Available: `XUiC_List`, `XUiC_TextInput`, `XUiC_SimpleButton`, `XUiC_ToggleButton`, combo boxes (`ComboBoxInt/Float/Enum/List/Bool`; stepper style, controller friendly), `XUiV_Texture` (takes a runtime `Texture2D`, so a side-profile / plan-view path preview and gauges can be drawn from code with no art assets), rotatable sprites for dials/compass. No ready-made free-drag slider: use stepper combo boxes. UI is client-only; it reads server-replicated state.

## Risks
- Chunk unloading at distance: handled by the pause rule (no force-loading).
- Protection: trader areas, land claims, bedrock, water, POIs.
- Diagonals stair-step on the voxel grid; lining probably straight runs only.

## Open questions
- DECIDED (2026-11-23): whole machine travels (console + machine move with the dig). Needs a moving entity or block-relocation logic.
- DECIDED: no power in early phases; revisit in Phase 4.
- DECIDED: dedicated-server/multiplayer support, server-authoritative from the start.
- DECIDED: stand-in console block is `controlPanelBase01`.
- DECIDED (2026-11-23): queue format = ordered list of segments; direction set = 8 compass + up/down (plus relative turns and slopes); jobs are saved; several saved programs per user/console to pick from.
- DECIDED: "unattended" means AFK near the machine, not far away: the machine pauses when no player is within range.
- DECIDED: build order = path/profile/program model first with a simple UI, then persistence, then the rich UI.
- Open: where saved programs live (per console vs per player); how rail-ready constraints are expressed in a program.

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

## Ashen Rails: curve clearance (findings, 2026-11-23)
- `ad2RailTrackCurve` (the 90-degree piece) is a 7x1x7 multiblock with an explicit footprint mask `MultiBlockLayer0 = XX,XXX,XXX,XXXX,XXXXXX,XXXXXXX,XXXXXXX` (32 cells). Vanilla multiblock placement needs *every* masked cell free, including the wedge on the inside of the bend that the rail never touches. That is why the inside corner has to be squared off before it will place.
- The newer 45-degree curves/offsets use `RailAutoCells=true`: the footprint is computed from the cells the rail actually crosses (sampled along the path +/-0.7 m, or `RailOwnedCells` with `RailOwnedHalfWidth`), so they need far less clearance.
- `AD2RailPlacement.CheckPiece` itself only checks the rail cells: y 1..253 and chunk loaded, cell air or replaceable, not trader-protected, claim rights, no collider (entities) on the cells, and the parent `CanPlaceBlockAt`. Ground rule: every rail cell needs a full-top solid block directly below (`HasFullTop`: terrain or solid cube); ramps need matching support shapes; `RailSupportAny` pieces also accept air with solid two below.
- Implication for a rail-ready bore: a 90-degree turn must clear the full 7x7 wedge (plus floor support under rail cells), not just the 3-wide tunnel; prefer 45-degree curves (auto cells) where possible.
- Checked against the 3.4.1.3 "Hotfix RailColliders" DLL (decompiled to `_decompiled/AD2Railroads_hotfix`; the earlier `AD2Railroads` folder is the 3.3.4.0 DLL). The only difference is one added line in `BlockAD2RailTrack` (collider child gets a `RootTransformRefParent`), so placement and clearance rules are unchanged. The hotfix ships only the DLL; block XML still comes from the 3.3.4.0 mod folder in Vortex.

## Manhole shafts (added during 2c, 2026-11-23)
- Tokens: `M` / `MU` up, `MD` down, metres or `*` (`M*` to the surface, `MD*` to the bedrock layer). Segments of kind Go with `GoDir.Manhole` / `GoDir.ManholeDown`.
- Manhole options, after the length, each optional and in any order: `:L` / `:R` / `:A` side of the tunnel (auto picks the side with more rock, and joins a shaft that is already there), `:<3-24>` metres of hallway between the tunnel and the shaft (default and minimum 3), `:s` / `:s` / `:c` / `:-` lining stone (cobblestone) / concrete / none, `:dw` / `:di` / `:ds` a wood / iron / steel (vault) door at the tunnel end of the hallway (10 wood or 10 forged iron, or a door item; the hallway is also lined when the shaft is) (default: the window Lining setting). Example: `M*:L:10:s`. The shaft centre sits hallway + 4 cells from the tunnel axis; frames and torches keep 3 cells clear of the hallway.
- Shape: 3x3 interior, square to N/E/S/W (local frame: `u` toward the back wall = tunnel heading snapped to a cardinal, `l` across). Console at the centre, ladder at `(0,1)` = middle of the 3-wide back wall, one-block lining ring (5x5 outside), lined floor, lid.
- Digging is a plain vertical 3x3 bore with the ladder placed as it goes. **Lining is a final pass, bottom to top** (`FinishShaft`): placing lining under blocks that already stand makes the stability system re-run upward and collapse the top row. Own block `tbmLining` has `StabilityFull`.
- Console support: the machine rides on one terrain voxel (terrain is exempt from structural stability); level / sloped moves get a terrain floor across the bore width where the floor would be air.
- Terrain is a density field: placing a block with the plain `BlockChangeInfo(pos, bv)` constructor leaves the old rock density, which bulges into the cell. Always pass `MarchingCubes.DensityAir` when placing blocks over rock.
- `World.GetHeight(x, z)` is the layer of the topmost non-air block (Chunk.RecalcHeightAt; plants, grass and trees count). `GroundTop` walks down to the first terrain / solid-cube block; the cover layer is `GroundTop` of the shaft's centre column + 1 (the hatch sits on top of the ground; the ladder reaches the layer under it). Ring lining is only placed on solid ground cells, never on plants.
- Ladder rotation follows vanilla `TowardsPlacerInverted`: the ladder faces its placer (0 faces +Z, 1 +X, 2 -Z, 3 -X). `tbm ladder <n>` adds a calibration offset.
- Continuing from an existing box: a new shaft inherits the side of an existing ladder next to the console; the final pass fills ladder gaps and adds platforms (floor except the ladder cell) at every layer where a doorway opens into the shaft.
- Lining `tbmLining` and ladders/hatch (`ladderSteel`, `manholeHatch`) are free for now; costs come with storage (Phase 3/4).
