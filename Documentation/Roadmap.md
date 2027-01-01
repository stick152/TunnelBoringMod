# Tunnel Boring Machine — Roadmap and status

Single place for "where are we and what is left". The work is split by area into the files in `Roadmap/` (table below); this index holds the phase table, open questions and the decisions log. The machine-family / add-on module plan is in `Modules.md`. Design rationale and engine findings live in `Design.md`. Update the area file whenever a slice is finished or a new request comes in, and the counts here when convenient.

Last updated: 2026-12-19 (roadmap audit: every `[~]` entry closed or split, closed entries moved under Done, phase table rewritten).

## Phase status

The 2026-11 phases were written for a console block and one window. The work has since grown into the areas below, so the table says what became of each phase and where its open entries now live. The open entries in `Carrier.md` and `Tunnel-Lining-Rails.md` were audited with the user on 2026-12-19; the rest are still open.

| Phase | What | Status |
|---|---|---|
| 0 | Scaffold: net48, refs, ModInfo, deploy, git | Done |
| 1 | Proof of dig: console block, 3x3 bore, server-side | Done, play-tested |
| 2a | Program/path/profile model, stop conditions, pause rule, text programs, `tbm` command | Done, play-tested |
| 2b | Persistence (own save file, stable job IDs, event log) | Done, play-tested |
| 2c | XUi window | Done; the carrier panel and the laptop apps replaced the first window |
| 3a | TBM carrier vehicle: vehicle replaces the console (UI, pick-up, base head, driven by our code) | Built and in use (see `Carrier.md`) |
| 3 | Storage output into the vehicle, ground overflow, multiplayer-safe, status replication to clients | Open entries in `Carrier.md` (multiplayer, status replication, head tiers) |
| 4 | Upgrades (5x5 / 7x7, head tiers), recipes, progression, power/fuel | Open entries in `Carrier.md` (multiplayer, status replication, head tiers); the laptop has its own power and battery |
| 5 | Tunnel lining, smoothing, frames, portals, breaches | Built and play-tested (`Tunnel-Lining-Rails.md`); auto-smelt and Ashen Rails track laying still open |
| 6 | Real model, spinning head, animation (asset bundles) | Not started |
| Laptop | Held laptop, desktop, apps, taskbar, terminal map | UX program done and play-tested; the remaining ideas are backlog entries in `Laptop.md` |
| Drones and survey | Survey drone and gyrocopter flights, runways, gates, survey stations | Built and play-tested; scouts and the tender tunnel run are backlog |
| Roads and plans | Plans as chains of legs, road search, tunnel sections, road and runway building | Built and play-tested; the rest is backlog in `Route-Survey.md` |
| Shaft digger | Rig that stays put, levels, hallways, storage, pipe, refit | Built and play-tested; the rest is backlog in `ShaftDigger.md` |
| Kernel | `FieldbookCore` plus the Fieldbook and TBM children | Built and in use |

## Areas

Each file groups its entries by status (`[~]` built and waiting for a play-test, `[ ]` not started, `[x]` done). Entries are unchanged from the old single file; each entry still carries its own reasoning and dates. Counts are entry counts on 2026-12-19.

| Area | File | `[~]` | `[ ]` | `[x]` | What is in it |
|---|---|---|---|---|---|
| Carrier and machine | `Roadmap/Carrier.md` | 0 | 15 | 37 | Carrier vehicle, panel and program window, job system, History and Records, undo, supplies and storage, speed, settings, multiplayer |
| Shaft digger | `Roadmap/ShaftDigger.md` | 0 | 8 | 43 | Manholes, ladders, hatches, hallways, doors, stationary rig. Interface built and play-tested |
| Laptop | `Roadmap/Laptop.md` | 0 | 9 | 58 | Held laptop, desktop OS, apps and windows, terminal map, power, upgrade parts, hacker tool, base terminal |
| Helmet mods | `Roadmap/Helmet.md` | 0 | 1 | 0 | FPV helmet (only item so far) |
| Drones | `Roadmap/Drones.md` | 6 | 22 | 76 | Drone on the game's `EntityDrone`, several drones, avoidance, hand-flown surveys, picture-in-picture |
| Route planning and survey | `Roadmap/Route-Survey.md` | 7 | 12 | 42 | Plan layer, pins, route search, survey, programmes, projects |
| Tunnel, lining, rails | `Roadmap/Tunnel-Lining-Rails.md` | 0 | 20 | 22 | Lining, smoothing, frames, portals, breaches, junctions, bridges, Ashen Rails, Blender shapes |
| Site machines: digging | `Roadmap/Machines.md` | 0 | 7 | 0 | Trial excavators dig, grab, bear on the ground and run on Cat 320 figures; dragging by the arm parked (2027-01-01); backhoe on Deere 310L figures digs with both buckets, play-tested (2027-01-01). Wear, found machines and parts are design only |
| Mod-wide | `Roadmap/Misc.md` | 9 | 6 | 22 | Esc menu help, global settings, key controls, naming, the bigger construction mod |
| Kernel and child mods | `Roadmap/Kernel.md` | 0 | 3 | 3 | Core mod plus children and a bundle; what the game's mod loader allows; the 2026-12-07 spike; thumb-drive and found-laptop ideas (counts are next steps, not yet in the entry-count convention) |

Overlaps (an entry lives in one file; these touch others): the laptop's DRONES app (Laptop) uses the drone (Drones) and the FPV helmet (Helmet); the terminal map (Laptop) shows plans (Route-Survey); shafts spawned by tunnel programs (ShaftDigger) appear in the route profile (Route-Survey); supplies for frames and lining (Tunnel) are paid from carrier storage (Carrier).

## Open questions
- Saved programs: per console or per player.
- How rail-ready constraints are expressed in a program.
- Lid size (5x5 slab now vs a bare 3x3 cap).

## Decisions log
See `Design.md` ("Open questions" section) for the dated decisions: whole machine travels, no power until Phase 4, server-authoritative, stand-in console block `controlPanelBase01`, queue = list of segments, AFK-near-machine pause rule, persistence in our own save file, build order path -> persistence -> rich UI.
Added during 2c: shafts are 3x3 interior, square to the compass, ladder on the centre of the 3-wide back wall, lid flush with the surface, hatch above the ladder; lining as a final pass.

## Process notes
- Ask before anything outward-facing (pushes); local edits are fine.
- Test in game after each slice; record the result here.
