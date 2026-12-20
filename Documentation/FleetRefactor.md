# Fleet refactor: from one flier with statics to a job per drone (plan, 2026-12-20)

Status: plan only, nothing built. This is "step 4" of the multi-drone plan in `Roadmap/Drones.md` (steps 1 to 3 and the 8-drone spike are done), widened so the chainsaw lumberjack and bodyguard drones in `Worksites.md` have somewhere to live.

## What is there now (read from the code, 2026-12-20)
- `DroneLane` (320 lines), `SurveyFlight` (857) and `Tender` (1146) are `static class`es. Each holds one drone, one chunk observer, one `DroneAvoid`/`Cruise` pair and a pile of per-flight fields as statics, plus an `Active`/`Flying` flag. So only one drone can do one thing at a time; a second `Start` is refused ("already being flown").
- Every caller finds a drone with `Fleet.Drone(who)` (the picked drone, else the nearest). Callers of the three statics: `DroneLane` 10 files, `SurveyFlight` 10 files (`PlanActions` 13 uses, `SurveysApp` 16, `TerminalMap` 11), `Tender` 4 files (`ConsoleCmdTbm` 10). `DroneCam` reads `SurveyFlight.Flying`/`Along` for the minimap.
- `LinkHold` (the radio-link rule) keeps `lost` as a static. `DroneAvoid` and `Cruise` are already instances. `Tender.Crumbs` (the carrier route recordings) is per carrier and shared, so it stays shared.
- `Fleet` already lists drones and the gyrocopter, holds `MaxDrones` and the picked id. The 8-drone spike showed eight drones coexist, follow, and persist.

## Target shape
- `abstract class DroneJob`: the drone (`EntityDrone`), owner, own chunk observer (view radius set per job), own `DroneAvoid`, `Cruise` and link state, a `Kind` string, `Status` text, and `Start / Tick / Stop(why)`. One job per drone at most.
- `Fleet.Jobs`: `Dictionary<int droneId, DroneJob>`; `Fleet.Assign(drone, job)`, `Fleet.JobOf(id)`, and one `Fleet.Tick()` (called where `DroneLane.Tick`, `SurveyFlight.Tick` and `Tender.Tick` are called now) that ticks every job and drops finished ones.
- Jobs: `LaneJob` (from `DroneLane`), `TenderJob` (from `Tender`), `SurveyJob` (the drone case of `SurveyFlight`), then new ones: `LumberJob`, `GuardJob`.
- The old static names stay as thin facades for the first slices (`DroneLane.Start(who, m)` makes a `LaneJob` on `Fleet.Drone(who)`; `DroneLane.Active` means "the picked drone has a lane job"), so the ~25 call sites do not change at once and a single drone behaves exactly as today.

## Slices (each ends with the build, then a play-test; a single drone must behave as before)
1. **Base class and the lane.** `DroneJob`, `Fleet.Jobs/Assign/JobOf/Tick`, `LaneJob` with `DroneLane` as facade. `LinkHold` becomes per job. New console: `tbm drone lane <metres> [droneId]` and `tbm drone jobs` (list every drone and its job). Test: the same lane flown before and after, compare the log lines (distance, time, height); then two lanes at once on two drones from `tbm fleetspike spawn`.
2. **Tender.** `TenderJob` per drone; `Crumbs` stays a shared static; the crate and carrier choices stay settings of the player (they are not per drone). Test: the carrier run as before; a second tender on a second carrier, if one exists.
3. **Survey.** The drone case of `SurveyFlight` becomes a `SurveyJob`. The survey result is one global (`Survey.Has`, one save file), so only ONE survey flight at a time stays true: a survey drone and other jobs coexist, two survey drones do not (splitting lanes across drones is a later step). The gyrocopter and player-flown cases stay in `SurveyFlight` as they are.
4. **Status and UI hooks.** `Fleet.Jobs` feeds the Drones app rail (job chip, status line) and `tbm drone fleet`. `DroneCam` follows the picked drone's job.
5. **First new job: `LumberJob`** (the chainsaw drone from `Worksites.md`): find tree, fly, fell, stop the saw loop, collect wood, base container, refuel. Uses the felling and yield code from `ToolHitSpike`.
6. **Persistence.** Jobs are runtime only today (a drone reloads idle). A lumber or guard job needs a small saved record (like `BoreStore`) so it resumes after a reload.

## Cost and limits to measure, not guess
- Chunk observers: today one observer at `ViewDim` 6 per flying drone. Eight of those is a lot of chunk loading. Plan: a per-job view radius (lumber and guard 2 or 3), measured with eight drones before slice 5.
- Frame cost of eight ticking jobs and eight flying drones (not measured; the stake-box measurement was boxes only).
- Drones beyond 32 m of the owner (`cMaxActiveDronePlayerRange`): a following drone is teleported to its owner, but a drone on a job is not following. Not read yet how the game treats a sentry/job drone beyond that range; a lumberjack far from the player needs this answered first.

## Decisions for the user
1. One survey flight at a time (slice 3), or invest in splitting a survey over several drones now?
2. Jobs run on the owner's client, as flights do today (the flight code uses `EntityPlayerLocal`). A dedicated server would not tick them. Accept for now, or design server-side jobs from the start (much bigger)?
3. Keep the static facades until the last call site is moved (safer, a few extra lines), or move every call site in slice 1?
4. Order: refactor first (slices 1 to 4), or build `LumberJob` as the first user of `DroneJob` right after slice 1?

## Not verified (this is a read of the code)
Nothing here has been built or run. The call-site counts come from `grep`; whether every `SurveyFlight` use can move to a job without touching the gyrocopter path is not yet checked line by line.

## Spike: eight drones to one point and back (2026-12-20, `tbm fleetspike goto [metres]`, `FleetSquad.cs`)
Single player sandbox, eight drones of the player's (ids 3020 to 3022 and 3072 to 3076), 300 m straight ahead over open pine forest and hills. Each drone flew as a lane flight does (sentry point a short step ahead, its own `DroneAvoid`, `Cruise`, a chunk observer of view radius 3), at heights 3 m apart, to its own spot on a 6 m ring, held 5 s, then flew back to the player and was set to follow.
- All eight went out and came back: out 27 to 29 s, back 24 s each (about 11 to 12 m/s), no drone held by the link rule, none stalled, none lost or dead, and the game's follow state took them over again at the end (`status`: 8 loaded).
- The drones are not recalled by the game while on a sentry flight: they stayed up to 312 m from the owner (the 32 m `cMaxActiveDronePlayerRange` rule did not pull them back). This answers the open question for sentry-mode jobs in the open; unloaded chunks around the drone were not an issue because each drone had its own observer.
- Closest pair 0.6 m, measured once both drones were more than 25 m from the player. So 3 m height steps did not always keep them apart on the way (they set off from one spot and fly the same line); the spike has no drone-to-drone avoidance. Not seen: an actual collision or damage (no drone died).
- Frame cost: first run mean frame 3.8 to 4.0 ms (about 260 fps); the second run, at the same height, drifted from 4.5 up to 9.6 ms mean, worst single frame 82 ms. The two runs differ only in when the order was given after loading; the cause of the slower second run is NOT known (chunk loading under eight observers, or the load having just finished, are guesses). The first run's number was measured with the first (broken) return leg, so it includes the out leg only.
- The first version's return leg ended at once (a stale distance after the phase change): found from the log and fixed before the second run.
- Not tested: more than one drone type of job at once, drones in a forest with trees on the route, fewer observer radii, a flight longer than 300 m, a dedicated server.
- What it means for the plan: nothing here needed the refactor; a per-drone record with its own `DroneAvoid`, `Cruise` and observer is enough, which is what `DroneJob` is. Drone-to-drone separation is a real item to add, and the observer radius should be measured at 2 and 3 before eight drones are used for work.
