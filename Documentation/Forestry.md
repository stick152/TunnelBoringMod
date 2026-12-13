# Forestry (design draft, 2026-12-13)

Idea stage. Nothing here is built. Status lives in `Roadmap/Misc.md`; general engine findings in `Design.md`. Goal: harvesting machines like the real ones (feller-buncher, harvester, forwarder, planter) as part of the construction mod suite.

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
