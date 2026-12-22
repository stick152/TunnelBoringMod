# Worksites: state notes

Copied from the assistant memory file on 2026-12-22. See `Worksites.md` for the design and results.

## State 2026-12-22 (after 3c2b20f, all pushed)
- W4 roads (4ca56c6): `tbm worksite testroad <width> x0 z0 x1 z1 [x z ...]`; bent centreline split into straight-leg sections (`WorksiteMath.SplitLegs`), design profile solved once (`RoadBuild.SolveDesign`, 12 % grade limit) and saved in the worksite file; plan roads are recorded for undo, test roads are not. Sandbox: 202 m bent road with 3 drones took ~20 min. Stop cases seen (cedd130): object on strip, too uneven, trader area. NOT tested: water on the road, land claim (owner can build on own claim).
- Swarm (3c2b20f): all drones work the first section that has work, then move on together, no prompt (`Worksites.NextSection/NextBuild`). Old fewest-drones balancing removed.
- Lumber base crate now persists (`TunnelBoringMod.lumberbase.txt` in the save folder). `Tender.crate` still does NOT persist.
- Surveys window startup NRE fixed (`Survey.WorldBox` try/catch); my 925e90c bug, could have hit the user too.
- Guard rails: built but PARKED, off by default (`RoadRails.WorksiteStage`, `tbm worksite rails on` to test). User verdict: rails ran in lines on both sides but stair-stepped and in unexpected places. To redo: smooth the edge line over height, choose locations from the design (cuttings, bridges, water) not the measured drop, check alignment at bends/diagonals. Model long axis is X at rotation 0 (`ModelAlongZ=false`); 45° rotations render at 45°. Notes in Documentation/Worksites.md "Guard rails: parked".
- Test rules learned: start tests in fly mode (the fly-mode test rule); check `Executing command` in the log after the first console command (keys went to chat once); +z is NORTH.
- Open/untested by the user: W3, shoulders, W4 roads, frame-rate fix, far drones or crash on resume, several worksites; "23k trips in 555 s" counter looks wrong, not investigated.
- Next candidates (user hasn't chosen): earth-moving tools for drones (shovel/auger, sound, heat), status view for all job types, water-stop test (needs a lake), persist `Tender.crate`, redo rails.
