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
Backhoe, John Deere 310L (Deere's own sheet), standard dipperstick: cylinders bore x rod x stroke, mm: boom 110x56x821, crowd 110x63x553, bucket 80x50x892, swing (2) 80x45x310, stabilisers (2) 80x50x500, loader arms (2) 80x50x790, loader bucket 90x50x744; one 106 L/min pump; relief 24,993 kPa (loader 22,063); bucket 48.2 kN, crowd 31.1 kN; 6,545 kg; swing arc 180; stabiliser spread 3.10 m; travel 5.4/9.9/20.4/37.1 km/h forward, 12.5 back in second; reach 5.42 m from the swing pivot, dig depth 4.30 m. A Deere 310 (older) tests at: boom up 4.5 s, down 4.1, crowd 3.6/3.3, curl 2.3, dump 1.9, swing 180 in 3-5 s.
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

Simplifications: pushing through with the back lowers the ground as a cut does (no heaping or compaction of its own). Swinging and sideways driving still use the flank only. Turning on the spot checks the flank. The backhoe has its own since 2027-01-01; the mouth does not fill (build step 4).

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
- [ ] 4. Bucket load: fill, carry, dump a spoil pile or into the truck. Dirt and rock show in the buckets and the piles, and their weight counts (user, 2027-01-01).
- [~] 5. Backhoe on the same model (built and play-tested 2027-01-01; staked-area limits still open): Deere 310L figures (`Hydraulics.Backhoe`), rear bucket cuts, stalls, scrapes and plants (`DiggerRearDig`, `ArmGround` shared with the excavator, `PlantMath`), simulated and unit-tested offline (`BackhoeSim`). Calibrated: stick x0.83 and bucket x1.148 so the model's pins give 31.1 and 48.2 kN. Cylinder times come out boom 4.4 up/3.3 down, crowd 3.0, curl 2.5. Assumed: boom cylinder leverage (the model has none: stroke over boom travel), parts' own weights (250/150/130 kg), house inertia, swing at 45 deg/s, what it holds by along the ground with the stabilisers up (rolls) or down. Not matched: the model's arm is shorter than a 310L's and its pads span about 2.5 m against 3.10; the truck's mass is unchanged; the front loader and pads still bear by springs, with the new times but not the loader's published forces (41.6 kN breakout). Play-test (2027-01-01): digging works and feels good; resting on the flat of the front bucket with the stabilisers up it would not drag (the bucket gripped at 1.2 of its load). A flat bucket now slides at steel-on-soil friction (0.34 topsoil, 0.47 rock and paving), a lip or corner still holds (`GroundContact`); reproduced and fixed in `BackhoeSim`, not yet play-tested. Further drag fixes (2027-01-01, from the log): the truck braked each time the bucket let go for a moment (wheels now stay free with the stabilisers up), front wheels keep a trace of torque when the rear lifts, a bucket dragged backward only slides, pad sticks have a dead zone. Front bucket digging built (`DiggerFront`): the lip cuts by breakout force (41.6 kN), tyre grip or half the weight, the truck crawls by the load; dug soil vanishes, nothing is carried. First front-bucket test: far too deep, rolling into its own cut; it now cuts only down to the back wheels' level (0.2 m below with the lip tipped down) and only slides while driven. Play-test (2027-01-01): "felt a lot better". Play-test passed (2027-01-01): dragging by the rear bucket, driving out of holes and up a small embankment. Open: nothing is carried in the front bucket; its dirt weight comes with showing dirt and rock in buckets and in spoil piles (user, 2027-01-01).
- [ ] Rock breaker attachment, for digging through roads and rock (user, 2027-01-01).
- [~] Undo for the machines (user, 2027-01-01). Built, not yet play-tested: `MachineUndo` on the jobs' journal, `tbm digger undo`, stints ended by 15 s of no changes, 20 kept. Blocks only (digging, breaking, flattening); not drops, container contents or grapple moves; no redo, not in the History tab yet.
- [ ] **Research before more tuning:** real feel of demolition (user, 2027-01-01, after the first resistance build: "not even close to real"; which part missed most is not yet said). To study: what a hit feels like from the seat (ask the user and their father-in-law), real demolition footage and breakout/impact figures; a solid arm with mass (today it is animated, with no physical body; resistance and shove are faked) proven against one wall first, with the risk of snagging or flinging the machine; debris, dust, walls sagging or toppling; hydraulic, engine and material sounds. Limit: 1 m blocks can't bend or tear.
- [~] Resistance and reaction against things (user, 2027-01-01: demolition "felt like a Tonka toy"). Excavators, built, not yet play-tested: the arm is held at what it meets until it breaks (`WreckMath.Seconds`, forces per material are estimates), a swing's momentum goes through (`Through`), heavy building stops it, and the body takes impulses. Cells are 1 m, so thin pieces stop the arm early. Later: sound and dust, the backhoe, tracks driven into walls.
- [~] Demolish buildings with the excavators and backhoe, above all with the jackhammer/breaker (user, 2027-01-01). Today neither damages anything built. Plan under "Machine against material": the game's block damage and structural collapse; light blocks by bucket or claw, concrete and steel by breaker. Rule (user, 2027-01-01): tied to the Trader Protection sandbox option; while traders are safe so are land claims, otherwise both are fair game. Built, not yet play-tested: whole arm, boom and stick included (excavators), rear bucket (backhoe), 60 damage per 0.1 s of moving contact, no strain on the machine, loose things the grapple takes are left whole (`WreckMath`). Not built: breaker, front loader.
- [ ] 6. Wear and part effects.
- [ ] 7. Found machines, parts and repair.

## Not covered
Multiplayer (the machines are single-player today), rock breaker attachment, trench collapse.

## Sources
- https://www.geoengineer.org/education/laboratory-testing/unconfined-compression-test (rock strengths)
- https://dphequipment.com/hire/rock-strength-mpa/ (what breaks what)
- https://arxiv.org/pdf/2505.19330 (earthmoving equation)
- https://s7d2.scene7.com/is/content/Caterpillar/CM20190206-36148-48756 (Cat 320)
- https://www.deere.com/assets/pdfs/common/products/backhoes/310l-310sl-t3-410l-t3-global-english-dkalbhlap.pdf (Deere 310L)
- https://www.deere.com/assets/pdfs/common/products/backhoes/backhoe-310.pdf (Deere 310 cycle times)
- https://lockedgroove.co.uk/common-failures-excavators/
- https://www.ynfmachinery.com/chat-for-excavator-parts-most-replaced-wear-signs-guide/

## Moving and wrecking things, and the scrap trade (the user, 2026-12-31)
The machines should do the damage they can deliver: cacti and small trees must not stop an excavator; a 22 t machine moves a boulder or lifts a car with ease. Solid rock is a job for a breaker attachment (the bucket may try).

Built, awaiting play-test:
- `DiggerCrush`: both excavators flatten plants (cactus, tree, plant materials; up to 600 max damage) under tracks and arm, as block damage, so they fall and drop. Play-test 2027-01-01: some trees were passed through (over 600 health skipped; boom and stick never checked). Fixed, not yet play-tested: the excavators check along boom, stick and claw or bucket, and bigger trees take 60 damage per 0.1 s until they fall. Nothing makes the arm strain against a tree yet. The backhoe checks its rear bucket only.
- `DiggerGrab` + `LooseThings` (tested): the grapple takes boulders, cars, couches, air conditioners and large appliances by closing on them; opening puts them down on the grid. Weights are estimates by kind. Too heavy for the reach is refused; what is held pulls on the body. Kept in the save (`tbm-grapple.txt`). Simplifications: a container's contents and loot state are not kept (picking up and putting down may refresh its loot: to fix); no physical piece to swing or push with; single player; the claw arm itself passes through things.

Next ideas, in the user's words' order:
- [ ] Pick up felled trees with the grapple and pile them off to the side (user, 2027-01-01; later). Needs something left on the ground to grip: today a felled tree falls and is gone.
- [ ] Driving over a car turns it into the crushed variant (`crushedCars01*` exist).
- [ ] A tow-along grinder: the grapple drops cars, boulders and the like in, and it yields their materials.
- [ ] Scrap yards: the excavators and car crushers already placed in them work.
- [ ] Trader jobs on top (scrapping, clearing).
- [ ] Soft rock scraped slowly by the bucket; breaker (hydraulic hammer) attachment for rock and for breaking boulders.
- [ ] The bucket pushes and drags loose things (today a car or boulder is immovable to it).


- [~] Lifting and soft rock (play-test 2026-12-31: couldn't dig oil shale, barely lifted): linkage weight (boom 18, stick 10, bucket 9 kN, assumed) added to the cylinders; soft rock's cohesion 1500 -> 200 kPa (jointed in the ground, assumed) with a 5 cm scrape when a full cut is too much; bearing spring's cap raised above gravity; every piece of a part now has contact points. Not yet play-tested.
- [~] Play-test 2026-12-31: grapple (rock) and flattening (cacti, oaks) worked; digging felt much closer to natural (pine forest still to try). Bucket sank at close reach, and the claw could not take a car (it bore on it): both addressed, not yet play-tested. Oil shale scraping still untried.
- [x] Grapple by touch (user 2026-12-31: picking up was too hard): both jaws must touch the thing's colliders; jaws stop on it; eased grip sags the model about the grip until it touches down; opened wide it falls and settles level on the grid (the game cannot hold a tilted block). Play-tested on a minivan 2026-12-31: passed ("That was perfect!").

## The machine as one balance of forces (user 2026-12-31: "amazing feats" like the real ones)

- [~] Slice 1: footing on the tracks' flat run (wheels were 1.5 m inside its front end), a planted bucket as a force-limited point (PlantMath) in place of the spring, tracks braked with tracks' grip. Not yet play-tested. Test: lift the front; drag itself on the stick.
- [ ] Real weight distribution: arm and load move the centre of mass.
- [~] Backhoe on the same solver, stabilisers and loader as supports (built 2027-01-01, not play-tested).
- [ ] Feats to judge by: walk across a trench, climb a ledge or onto a trailer, free itself when stuck.
- [~] Play-test of slice 1 (2026-12-31): no shaking or bucking; lifted the nose 10 degrees; self-drag not seen (desert). Soft-ground tooth bite and paved-road grip under the teeth may be too weak (unverified).
- [~] Cutting now needs the teeth in the ground (the sides and mouth dug while the flat was pushed into sand). Not yet play-tested.
- [~] (fix built 2027-01-01, not play-tested: the rollback needed 2 mm growth a frame, so a slow arm crept in; lead now 0.15 m. That alone failed in play-test: the machine fell onto a still arm; the boom now gives way. Play-test: the stick still went wholly underground, as depth was read by a ray that finds nothing past 1 m; now read from the terrain as well, not play-tested. The heel would not lift (play-test 2027-01-01): force was worked out at the teeth whatever touched; now at the touching point, not play-tested. Dragging the machine still stalls: on flat topsoil it needs about 100 kN and the stick gives 45-100. On asphalt the teeth held only by steel friction (31 kN at most); teeth on rock or paving now hook (to 2.7 times the down force). The bucket then pulled 97 kN and the machine still did not move: the locked truck wheels held it with their own grip; planted, they now only carry weight and track friction (0.55 on paving) is applied by us, not play-tested. Still frozen in play-test: a check that the teeth could cut the ground zeroed the stick before the planted physics saw it (asphalt needs 22,000 kN and up); that freeze is removed, not play-tested. Offline simulation built (`Fieldbook.Tests/PlantSim.cs`), running the same solver as the game (each cylinder its own limit, tracks and friction solved with the bucket): lifting on teeth and heel at both ends, dragging on paving from 7-8 m, folding not sinking, resting still. Not play-tested. Pushing back with the stick alone is beyond the cylinders (rod side). Play-tested 2027-01-01: the excavator drags itself when the ground is hard enough.) Bucket sinks up to 0.9 m while the cylinders stall with weight on them: the arm should give way instead.
- [ ] (PARKED 2027-01-01, user: enough for now; backhoe next) Dragging still does not work in play. The log of that session shows, at 9 m with the teeth planted, up to 101 kN along with the tracks carrying about 166 kN (they should slide at about 75) and the machine going 0.00 to 0.09 m/s, 0.3 at best. So something in game holds it that the offline simulation lacks. Not yet checked, suspects only: the wheel colliders still gripping with stiffness 0, the body's own collider resting on the ground once the nose is up, or the direction of "along" (it includes sideways force, and the swing is often at its limit). Next step when resumed: log the force along the tracks apart from sideways, what the ground contacts of the rigidbody are, and the wheels' own ground forces.
- [~] (built 2027-01-01, not enough in play) Dragging with the arm out: it only crawled, because two assumed figures were off. The model's pins gave 90 kN at the stick and 123 kN at the bucket against the Cat 320's published 107 and 141 (ISO), now scaled to match (none published for the boom). Track grip now from Caterpillar's traction table (via Nunnally): paving and rock 0.45 (was 0.55), dry loose sand 0.30 (was 0.45). In the simulation boom down plus stick in drags 1.8 to 3.4 m in 5 s from 8 to 9 m out. The same table has dry clay loam at 0.90 (our topsoil 0.6) and loose gravel at 0.50 (ours 0.55): not applied. Rock and paving share one figure (quarry pit would be 0.55).
- [~] (built 2027-01-01; play-test: driving better, drag still fails) Published figures throughout (Cat 320, AEXQ3757-02): bores, strokes, 35/38 MPa, two 214.5 L/min pumps (boom up 4.0 s, down 2.0; stick in 3.2, out 1.6; curl 3.5, dump 1.7; levers together share flow), swing 11.25 rpm against 82 kN.m, travel 5.7 km/h, gauge 2.38 m (spin 76 deg/s, one track 38), rollers 3.65 m, operating weight 21.9 t, boom/stick/bucket 1710/1080/960 kg, climbs 35 deg. Still assumed: rod diameters, the house's inertia, how fast the tracks spool up, return-side metering (so stick out and boom down are likely quicker than real), grapple jaw and turn speeds. Not matched: the model is bigger than a 320 (boom 6.8 m against 5.7, tracks about 3.8 m apart against 2.38, and it tips on its own 5.2 m of wheels), the rigidbody keeps the truck mass (our forces scale with it). Planted, driving still goes through the truck's wheels.
- [ ] Test bed, made by us in the sandbox world (not a shipped flat world): pick a spot in a biome, level it, clear every tree, grass and prop (user 2026-12-31). Biome still to choose. Built, not play-tested: `tbm testpad [size]|redo|undo` levels a square of the spot's own ground and clears it (`TestPad.cs`).
