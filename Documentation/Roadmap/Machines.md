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

## NEXT: the ground against each part of the bucket (the user, 2026-12-31)
Treat terrain as a real machine would meet it. The flat of the bucket lifts the machine only if forced against the ground. The teeth stick, and pull the machine forward or back, only if it has not the mass (or force) to push them on through.

Starting point (what the code does now):
- `DiggerExcavator.Probe/Deepest/Bear` treats 12 outermost bucket points alike: any of them into the ground pushes up and grips, whichever part it is.
- `Meets` and `DiggerTrench` take each column's lowest bucket vertex: the back of the bucket cuts as well as the teeth.
- The backhoe (`DiggerRear`, `GroundContact`) has no soil forces at all yet.

To design:
- Tell the parts apart on the mesh: teeth, cutting edge, flat/heel (the back), sides, mouth; and which way each is moving.
- Teeth and edge leading: small area, high pressure; they penetrate when the force behind them (hydraulics or weight, whichever is less) beats the soil's resistance, else they hook and the machine moves.
- Flat or back leading: large area, bearing capacity of the soil (Terzaghi: c Nc + q Nq + 0.5 g B Ng); it presses and compacts, barely sinks in firm ground, sinks in loose; the reaction lifts the machine. It never cuts.
- Sides: the passive push already in `SoilForce.Side`.
- Mouth: what it fills with (build step 4).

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
