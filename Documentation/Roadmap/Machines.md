# Site machines: digging, resistance, wear, salvage

Design and progress, from 2026-12-31. The machines' articulation and ground contact are logged in `Drones.md`.

## Goal (the user's)
The machines dig trenches and more, modelled on the real ones. In staked areas damage is limited and kept in line. Digging meets physically accurate resistance: sideways in a trench only works in soft dirt, otherwise the machine strains and moves instead. Full kinematic and reverse-kinematic chain. Use causes wear. Machines found in the world may be operable or salvageable, and parts (cylinders, track plates, ...) are replaced.

## The chain
- Forward (partly built): joint angles to pins, cylinders and bucket teeth (`ExcavatorLinkage`, `RearLinkage`).
- Force: cylinder force = pressure x piston area; times the linkage's moment arm at this pose = joint torque; over the reach = force at the teeth.
- Reverse: when the ground holds the teeth, the cylinder's movement goes into the machine instead (lifts, drags, pivots it). This replaces today's contact points and tuned grip numbers.
- Open: a tip-steering assist (as real grade control has) would be extra; real operators drive the joints.

## Real figures
Excavator, Cat 320 class (maker's sheet): implement relief 35 MPa (38 boost); cylinders boom 120, stick 140, bucket 120 mm bore; bucket force about 150 kN, stick about 107 kN with a 2.9 m stick; swing 82 kN.m. About 22 t.
Backhoe, Case 580M (third-party spec sites): bucket about 50 kN, dipper about 30 kN, swing about 21 kN.m, 3050 psi, about 6 t.
Our excavator model's stick is 2.97 m pin to pin. One hand calculation (stick cylinder, modelled pose) gives 381 kN.m, about 85 kN at the teeth: the right size.

## Resistance
Soil cutting: the Reece/McKyes earthmoving equation, F = (g d^2 Ng + c d Nc) w, from unit weight g, cohesion c, friction angle, bite depth d, width w. Soil values below are typical textbook ones, NOT verified against a source table.

Cutting, 1.2 m bucket, kN (0.2 m / 0.4 m bite): loose sand 1 / 5; topsoil 6 / 13; soft clay 6 / 14; gravel 2 / 8; stiff clay 22 / 45; hard clay or shale 57 / 115. Rock is outside the equation: ripper tooth or breaker.

Sideways, passive push on a bucket side 1.4 m long, kN (buried 0.3 m / 1.0 m): loose sand 3 / 37; topsoil 17 / 80; soft clay 18 / 68; gravel 6 / 64; stiff clay 64 / 223; hard clay 169 / 575.
The excavator's swing gives 82 kN.m / 6 m reach = 14 kN; the backhoe's, at 3 m, 7 kN. So sideways only shifts loose or shallow soil, with no tuning.
These leave out teeth, side shear while cutting and spoil already in the bucket, all of which add.

Reaction on the machine: ground grip is about friction x weight (about 0.6 x 216 kN = 130 kN excavator, 35 kN backhoe). A backhoe's 50 kN bucket can drag it when the stabilisers are up.

Forces are worked out in real units, then applied to the game body as a share of its weight.

## The ground against each part of the bucket (the user, 2026-12-31): built, not yet play-tested
Treat terrain as a real machine would meet it. The flat of the bucket lifts the machine only if forced against the ground. The teeth stick, and pull the machine forward or back, only if it has not the mass (or force) to push them on through.

Built (excavator):
- `BucketShape` (game-free, tested): the convex outline of the bucket side on, split into teeth (within 0.25 m of the point furthest from the pin), mouth and back. Its size and faces are logged on first use; not yet checked against the model in game.
- A stroke (now the boom too) or driving in line with the bucket meets the deepest outline point facing the way it moves. A back as deep as the teeth (within 0.08 m) goes first.
- Teeth and mouth: `SoilForce.Cut`. Back facing down: `SoilForce.Bearing` (strip footing, length = how much of the back is in the ground). Back facing sideways: passive push.
- First play-test (2026-12-31): digging better; no reverse kinematics (a flat just touching cut in, and one stalled cylinder stopped them all). Fixed, awaiting re-test: a flat counts at least 0.3 m long, only the stalled cylinder stops, cylinders that outweigh the machine are not capped in `Bear`, and weight on the arm takes grip off the tracks.
- Second play-test (2026-12-31): the bucket passed through an oil shale boulder (a model block counted as decoration) and the flat sank through sand (a back with force enough "cut", so depth never built). Fixed, awaiting re-test: boulders of stone or metal count as rock and are never removed by the trench; a stroke lowers ground only under the teeth and mouth and a back cuts nothing; a stall cuts nothing; the hardest ground met decides, not the deepest; rock lets the arm in 0.15 m at most; `Bear` caps the force on the flat by the bearing capacity at that depth. Not done: ore boulders cannot be broken out yet.
- On the ground (`Bear`): teeth grip as before; anywhere else only steel-on-soil friction, so it slides.

Simplifications: pushing through with the back lowers the ground as a cut does (no heaping or compaction of its own). Swinging and sideways driving still use the flank only. Turning on the spot checks the flank. The backhoe has no soil forces yet; the mouth does not fill (build step 4).

## The game's ground
- Terrain is smooth: each cell has a density from -128 (full) to 127 (air). Vanilla lowers the fill in proportion to damage (`Block.cs`, about line 2528), so a cell can be part dug.
- Cells are 1 m. Unverified: how neatly a partly dug trench renders and collides.
- Vanilla materials: sand, topsoil/dirt, forest ground, gravel, stone, sandstone, concrete, asphalt, ore. No clay or hard-pan block; a soil type under the surface would be our own rule.

## Machine against material (the user, 2026-12-31)
What the machine can put into the teeth is the least of three things:
1. Hydraulics at this pose (cylinder pressure, area, moment arm).
2. Its weight before it tips. Rough, 22 t excavator, 2.2 m of track ahead and 1.2 m to the side, teeth at 6 m: 125 kN over the front, 54 kN over the side (9 m: 70 and 33).
3. Its grip before it drags: about 130 kN.
The material's resistance is compared with that: less, the bucket cuts; more, the machine moves, tips or stalls instead. A lighter machine gives up sooner with the same ground.

The game's own material numbers are not physical (every hardness is 1, mass 1-20, health 50-7000), so we keep a table of real values keyed by the block's material, with health as the fallback for unknown blocks.

| Class | Blocks | What a bucket does |
|---|---|---|
| Soil | sand, topsoil, forest and desert ground, gravel, snow, rubble | Cuts (earthmoving equation) |
| Clay | none in vanilla (needs our own rule) | Cuts, slowly; holds a trench wall |
| Weak rock | coal, nitrate, oil shale | Rips slowly, wears teeth (assumed strengths, about 5-50 MPa) |
| Hard rock and ore | stone, iron, lead | Scratches; needs a breaker (about 30-250 MPa) |
| Light building | wood, brick, glass, thin metal | Knocks and pulls it down |
| Heavy building | concrete, steel, hardened metal | Needs breaker, crusher or shears |

Strength figures: sandstone 20-170, shale 5-100, limestone 30-250, house concrete 25-40 MPa (sources below); coal, ores, nitrate and brick are unverified estimates.

**Buildings (for trader missions against zombie and bandit nests):** damage goes through the game's own block damage, scaled by the blow, so blocks downgrade and drop as usual, and the game's structural collapse does the rest when supports are taken out. To settle: which places may be wrecked (mission target only, never a trader or another player's claim), and what a quest reset restores.

## Wear (from maintenance sources; hour figures are vendor estimates)
- Cylinder seals (stall, heat, dirt): the arm drifts and loses force.
- Pins and bushings, 2000-3500 h (load, no grease): slop, then side load on rods.
- Rods and barrels (side load, prying): bent, short stroke or stuck.
- Booms and linkage (fatigue at welds; shock): cracks, then failure.
- Swing gear (swinging into banks): slop, stripped.
- Tracks 2000-3000 h, rollers 3000-5000 h (travel): thrown track.
- Teeth and bucket (abrasion, rock): more cutting force needed.
Each part gets a condition, worn by the loads the force model already computes. Hours are compressed to game time (factor to be chosen).

## Found machines
The world's excavator, backhoe and forklift blocks roll once, from their position (same answer for every player): operable, salvageable (named parts missing or broken) or scrap. Salvage and repair use parts as items.

## Build order (each play-tested)
- [x] 1. Trench spike (play-test passed 2026-12-31; boom lowered to -65 degrees for depth): the excavator bucket lowers each column of cells to its lowest point by setting cell densities (`TerrainCut`, `DiggerTrench`). Stick and bucket strokes cut; the boom alone presses. No resistance, no spoil, soft blocks only (health 250 or less), no undercutting, nothing under built blocks or in trader areas.
- [~] 2. Force core (soil table, cutting and side forces; cylinder forces through the linkage, `Hydraulics`, play-test passed 2026-12-31 (held cylinder forced back, machine giving and rock not yet met in play): 146 kN bucket and 88 kN stick at the modelled pose against Cat's 150 and 107; rod sizes assumed): soil table, cutting and side forces, cylinder forces from the linkage (game-free, unit-tested).
- [~] 3. Resistance on the excavator (`SoilForce`; topsoil swing stalls play-test passed 2026-12-31, "lovely"; rock stall, track pivot and lifting under a stall not yet met in play): sideways is the passive push against the swing's 82 kN.m over the reach; strokes slow with load; rock and soft rock are not cut, so the existing bearing drags and lifts the machine; a stalled swing turns the tracks only when their grip is under the swing torque (snow, or weight pressed off them); driving drags the bucket through what the tracks can shift. Strokes now take the first of active cylinder, held cylinder (forced back) or machine (lifts, drags). Not yet: tipping limit under a swing, clay.
- [ ] 4. Bucket load: fill, carry, dump a spoil pile or into the truck.
- [ ] 5. Backhoe on the same model; staked-area limits (plan depth and edges).
- [ ] 6. Wear and part effects.
- [ ] 7. Found machines, parts and repair.

## Not covered
Multiplayer (the machines are single-player today), rock breaker attachment, trench collapse.

## Sources
- https://www.geoengineer.org/education/laboratory-testing/unconfined-compression-test (rock strengths)
- https://dphequipment.com/hire/rock-strength-mpa/ (what breaks what)
- https://arxiv.org/pdf/2505.19330 (earthmoving equation)
- https://s7d2.scene7.com/is/content/Caterpillar/CM20190206-36148-48756 (Cat 320)
- https://www.tractortechspecs.com/case_580m_backhoe_loader.html
- https://lockedgroove.co.uk/common-failures-excavators/
- https://www.ynfmachinery.com/chat-for-excavator-parts-most-replaced-wear-signs-guide/

## Moving and wrecking things, and the scrap trade (the user, 2026-12-31)
The machines should do the damage they can deliver: cacti and small trees must not stop an excavator; a 22 t machine moves a boulder or lifts a car with ease. Solid rock is a job for a breaker attachment (the bucket may try).

Built, awaiting play-test:
- `DiggerCrush`: both excavators flatten plants (cactus, tree, plant materials; up to 600 max damage) under tracks and arm, as block damage, so they fall and drop. Bigger trees still stop it. The other trial vehicles don't yet.
- `DiggerGrab` + `LooseThings` (tested): the grapple takes boulders, cars, couches, air conditioners and large appliances by closing on them; opening puts them down on the grid. Weights are estimates by kind. Too heavy for the reach is refused; what is held pulls on the body. Kept in the save (`tbm-grapple.txt`). Simplifications: a container's contents and loot state are not kept (picking up and putting down may refresh its loot: to fix); no physical piece to swing or push with; single player; the claw arm itself passes through things.

Next ideas, in the user's words' order:
- [ ] Driving over a car turns it into the crushed variant (`crushedCars01*` exist).
- [ ] A tow-along grinder: the grapple drops cars, boulders and the like in, and it yields their materials.
- [ ] Scrap yards: the excavators and car crushers already placed in them work.
- [ ] Trader jobs on top (scrapping, clearing).
- [ ] Soft rock scraped slowly by the bucket; breaker (hydraulic hammer) attachment for rock and for breaking boulders.
- [ ] The bucket pushes and drags loose things (today a car or boulder is immovable to it).


- [~] Lifting and soft rock (play-test 2026-12-31: couldn't dig oil shale, barely lifted): linkage weight (boom 18, stick 10, bucket 9 kN, assumed) added to the cylinders; soft rock's cohesion 1500 -> 200 kPa (jointed in the ground, assumed) with a 5 cm scrape when a full cut is too much; bearing spring's cap raised above gravity; every piece of a part now has contact points. Not yet play-tested.
- [~] Play-test 2026-12-31: grapple (rock) and flattening (cacti, oaks) worked; digging felt much closer to natural (pine forest still to try). Bucket sank at close reach, and the claw could not take a car (it bore on it): both addressed, not yet play-tested. Oil shale scraping still untried.
- [x] Grapple by touch (user 2026-12-31: picking up was too hard): both jaws must touch the thing's colliders; jaws stop on it; eased grip sags the model about the grip until it touches down; opened wide it falls and settles level on the grid (the game cannot hold a tilted block). Play-tested on a minivan 2026-12-31: passed ("That was perfect!").
