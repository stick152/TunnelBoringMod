# Forestry (design draft, 2026-12-13)

Mostly idea stage: only the lumberjack replant option (see the end) is built. Status lives in `Roadmap/Misc.md`; general engine findings in `Design.md`. Goal: harvesting machines like the real ones (feller-buncher, harvester, forwarder, planter) as part of the construction mod suite.

All findings below come from reading the decompiled `EntityFallingTree.cs`, `BlockModelTree.cs` and the vanilla `Data\Config\blocks.xml` (`treeMaster`, `treeMasterGrowing`). **Nothing has been tested in game.** Not yet checked: how the biome decorator places and regrows trees, and the `DistantDecoTree` shape path in multiplayer.

## What a tree is (engine facts)
- A standing tree is a **block**, `Class="ModelTree"` (`BlockModelTree : BlockPlantGrowing`), shape `DistantDecoTree`, `BlockTag` `TreeTrunk`, `IsDistantDecoration` true. It is not an entity.
- Drops are plain XML `<drop>` lines: `Destroy` count 0, `Harvest` a small honey chance, `Fall` yucca fibres. XML-patchable. Wood from chopping comes from the harvest tool and material settings, not from the tree.
- `FallOver` block property (default true). False means the block downgrades in place and never falls.
- Growth: `PlantGrowing` property (`Next`, `GrowthRate`, `IsRandom`, `FertileLevel`). `treeMasterGrowing` is dev-only; planted stages (`treePlantedMountainPine1m` ... `19m`) form a growth chain we can use for replanting.
- `CanPlaceBlockAt` refuses a tree within 3 blocks horizontally and 6 vertically of another tree (spacing rule a planter would hit; Harmony can relax it).

## What happens when it falls
- `OnBlockDestroyedBy` -> `startToFall`: sets the block to max damage and spawns an `EntityFallingTree` (entity class `fallingTree`) with the fall direction (away from the causing entity, or random).
- `EntityFallingTree` is a Rigidbody, mass `(15 + 7*height)*5`, impulse `(80 + 8*height)*5` at 0.65 height. It crushes entities for mass*0.36 damage (never players or supply crates).
- **Despawn is hard-coded:** `lifetime = 3 s`; then, once velocity and angular velocity are small (sqr < 0.1), `timeToRemoveTree = 1 s` with a fade (`NetPackageTreeFade` to clients); then `DestroyTree()` (entity dead, block set to air, model destroyed). Also destroyed below y = 1. Never saved to file; unloading the chunk removes it.
- No XML control over any of that.

## Control we have
| Want | How | Effort |
|---|---|---|
| Change drops, spacing, growth rate, hit points | XML patch on the tree blocks | small |
| Fell a tree on command | call the block's destroy path (`OnBlockDestroyedBy` / `startToFall`) from our server-side job code | small |
| Longer or no despawn, or hold the felled tree | Harmony prefix/postfix on `EntityFallingTree.OnUpdateEntity` / `CreateMesh`, or our own entity class derived from it | medium |
| Carry the felled tree (grapple, forwarder bunk) | keep entity alive, make the rigidbody kinematic and parent it to the machine | medium to large; physics ownership and multiplayer sync are the risk |
| Delimb and buck into logs | no engine support: the tree is one model and one block. We remove the falling entity and drop log items or place log blocks ourselves | design choice, see below |
| Replant | place the planted-stage block on fertile ground; relax the spacing check | small to medium |

## Machine ideas (draft)
1. **Feller (felling head on a carrier):** drive to a tree, fell it in a chosen direction (controls fall direction by passing a causing position), optionally bunch. First slice.
2. **Harvester head:** fell, then convert the tree into logs in one action: remove the tree, spawn log items (count by tree height), cheap and robust.
3. **Forwarder:** collect log items or held trees and carry them to a landing; sits on the carrier family with the existing drive code.
4. **Planter:** places planted-stage blocks on a grid, respects the spacing rule.
5. Tie-ins: survey/route tools could report tree cover along a route; the TBM entry could clear trees at the portal.

## Open questions
- **Logs: items or physical?** Items are simple and multiplayer safe. Physical felled trees look right but need entity ownership, sync and cleanup.
- Does a tree felled by our code behave identically for clients (the block change goes through `SetBlocksRPC`, the entity through `RequestToSpawnEntityServer`, both server side)? Test in multiplayer.
- How does the decorator regrow trees on its own, and does clear-cutting upset it?
- What does the wood economy look like (balance of drops versus the vanilla axe)?
- Power and module choice: does a forestry head fit the existing module system in `Modules.md`?

## Proposed spike (first step)
1. Console command `tbm tree fell` that fells the nearest tree through the block path and logs the spawned entity.
2. Harmony patch to extend `lifetime` and skip the removal on that entity; log how long it persists and whether clients see it.
3. Try parenting that entity to a carrier (kinematic) and see if it holds in play.
4. Result: a short note in `Design.md` and a go/no-go on physical trees versus log items.

## Tree growth, replanting, mushroom cleanup (asked 2026-12-22)

Read from `blocks.xml`, `materials.xml`, `biomes.xml`, `BlockPlantGrowing.cs`, `BlockModelTree.cs`, `Lumber.cs` and `LumberJob.cs`. Nothing tested in game.

### Tree growth
- Three families grow when planted: oak (1m, 8m, 16m, 27m, 41m), mountain pine (1m, 12m, 19m, 27m, 41m), winter pine (1m, 6m, 13m, 19m, 28m). `GrowthRate` 63 (minutes per stage).
- Ground: the next stage's `FertileLevel` must be met: 1 up to the third size, 3 for the fourth, 5 for the last. Forest ground and dirt are 5; `Mrubble` (destroyed stone and grass) and sand are 1, so there oak stops at 16m and mountain pine at 19m.
- In vanilla, wild trees of the same families (`treeOak*`, `treeMountainPine*`, `treeWinterPine*`, juniper, fir, ever-greens) have no `Next`: they never grow. Dead, burnt and maple trees have no chain at all.
- **Wild growth: built and play-tested 2026-12-22.** `Mod/Config/blocks.xml` gives wild oak, mountain pine and winter pine a `PlantGrowing` class; `WildTrees.cs` holds the headroom rule. Self-test checks the chains loaded (9/9 passed); the user play-tested it.
  - Chains: oak `Sml01` > `Med01` > `Lrg01` (and `Med02` > `Lrg01`); mountain pine 12m > 19m > 27m > 41m; winter pine 13m > 19m > 28m. Juniper, fir, 31m, 48m and ever-greens do not grow.
  - `GrowthRate` 420 real minutes: 7 game days at 60-minute days, spread about 3.5 to 10.5 days per tree, times the Crop Growth setting. `IsRandom` stays true: with false, a failed ground or light check deletes the tree.
  - Headroom: a taller trunk overwrites any non-terrain block (`MultiBlockArray.AddChilds`), so a wild tree grows only if every cell it adds is air; otherwise it waits and tries a stage later. Planted trees keep the game's behaviour (they do overwrite).
  - `World-placed` trees are ticked because `Chunk` rebuilds its ticked-block list on load, so existing forests and POI trees grow too. The three tree placeholder helpers are kept from inheriting the growth.
  - Test aid: `tbm trees grow [radius]` grows nearby wild trees one stage at once.
  - Unchecked: save size (scheduled ticks mark their chunks modified).
- **Planted tree timing (from code):** 63 real minutes of game running per stage at the default Crop Growth setting, about 4 h 12 min from sapling to full size. Overdue stages catch up when a chunk reloads.
- Vanilla quirk: `treePlantedWinterPine1m` inherits the mountain pine sapling's `Destroy` drop, so digging one up returns a mountain pine seed.

### Lumberjack replant option (built and play-tested 2026-12-22; the notes below are the plan it followed)
- The drone gets **no seeds today**: `Lumber.Yield` reads only `Harvest` drops; tree seeds are `Destroy` drops (1 or 2 per wild or grown oak and pine; none from dead trees or burnt maples).
- Build: roll the `Destroy` drops into the drone's storage; a "Replant" toggle on the Lumberjack tab (saved in settings); after the falling tree is gone (its block stays until then), set the matching 1m sapling where the tree stood if the ground is fertile and no tree is within the 3-block spacing rule, and use up one seed. Spare seeds go to the base crate.
- Worksite clearing must never replant.

### Mushroom cleanup of the wasteland (idea)
- Planting already works there: `plantedMushroom1` has `FertileLevel` 0 and no light need. Wasteland decoration already includes radiated mushrooms.
- Decided by the user (2026-12-22): one mushroom cleans a 3x3 area (read as 3x3 **blocks**, not chunks; to confirm), and mushrooms planted next to each other have more cleaning power (read as: overlapping ones clean faster).
- Sketch: a planted mushroom in the wasteland cleans the ground in its 3x3 as it grows (`terrDestroyedGrass` and similar to dirt or forest ground), then turns into a radiated mushroom (`mushroomRadiated02`, harvest gives radiated mushrooms) instead of the normal ripe one. Needs a Harmony patch on `BlockPlantGrowing.UpdateTick`.
- Open: whether radiated mushrooms stop cleaning; lifting the biome hazard is unchecked.
- Tie-in: cleaned ground lets trees reach full size.
- Limit: the wasteland hazard buff and spawns belong to the biome, not the blocks. Changing the biome id per column (`Chunk.SetBiomeId`) may lift them; persistence, client sync and the map colour are unchecked. First slice: blocks only.
- To decide: radius; whether radiated mushrooms keep cleaning (or are spent, so each patch costs a new planting); POI and player-built blocks left alone (terrain only).
- Engine fact (from the first play test): a felled tree's block is air at once, but `EntityFallingTree.MarkToUnload` sets it to air again when the falling tree is removed. Plant only after no `EntityFallingTree` has that `treeBlockPos`.
