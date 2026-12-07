# Tunnel Boring Machine — Roadmap and status

Single place for "where are we and what is left". The work is split by area into the files in `Roadmap/` (table below); this index holds the phase table, open questions and the decisions log. The machine-family / add-on module plan is in `Modules.md`. Design rationale and engine findings live in `Design.md`. Update the area file whenever a slice is finished or a new request comes in, and the counts here when convenient.

Last updated: 2026-12-04 (backlog split by area).

## Phase status

| Phase | What | Status |
|---|---|---|
| 0 | Scaffold: net48, refs, ModInfo, deploy, git | Done |
| 1 | Proof of dig: console block, 3x3 bore, server-side | Done, play-tested |
| 2a | Program/path/profile model, stop conditions, pause rule, text programs, `tbm` command | Done, play-tested, pushed |
| 2b | Persistence (`TunnelBoringMod.jobs.txt`, stable job IDs, event log) | Done, play-tested, pushed |
| 2c | XUi window | In progress (see below). First slice pushed (`98ed789`); everything after is **uncommitted** |
| 3a | TBM carrier vehicle: vehicle replaces the console (UI, pick-up, base head, driven by our code) | Planned, next |
| 3 | Storage output into the vehicle, ground overflow, multiplayer-safe, status replication to clients | Not started (moves up with 3a) |
| 4 | Upgrades (5x5 / 7x7, head tiers), recipes, progression, power/fuel | Not started |
| 5 | Auto-smelt, tunnel lining (round / half-round / square), Ashen Rails track laying | Not started |
| 6 | Real model, spinning head, animation (asset bundles) | Not started |

## Areas

Each file groups its entries by status (`[~]` built and waiting for a play-test, `[ ]` not started, `[x]` done). Entries are unchanged from the old single file; each entry still carries its own reasoning and dates. Counts are entry counts on 2026-12-04.

| Area | File | `[~]` | `[ ]` | `[x]` | What is in it |
|---|---|---|---|---|---|
| Carrier and machine | `Roadmap/Carrier.md` | 6 | 34 | 9 | Carrier vehicle, panel and program window, job system, History and Records, undo, supplies and storage, speed, settings, multiplayer |
| Shaft digger | `Roadmap/ShaftDigger.md` | 3 | 20 | 12 | Manholes, ladders, hatches, hallways, doors, stationary rig. **Interface not modified yet** (first entry) |
| Laptop | `Roadmap/Laptop.md` | 9 | 15 | 5 | Held laptop, desktop OS, apps and windows, terminal map, power, upgrade parts, hacker tool, base terminal |
| Helmet mods | `Roadmap/Helmet.md` | 0 | 1 | 0 | FPV helmet (only item so far) |
| Drones | `Roadmap/Drones.md` | 1 | 7 | 1 | Drone on the game's `EntityDrone`, several drones, avoidance, hand-flown surveys, picture-in-picture |
| Route planning and survey | `Roadmap/Route-Survey.md` | 3 | 12 | 1 | Plan layer, pins, route search, survey, programmes, projects |
| Tunnel, lining, rails | `Roadmap/Tunnel-Lining-Rails.md` | 2 | 20 | 15 | Lining, smoothing, frames, portals, breaches, junctions, bridges, Ashen Rails, Blender shapes |
| Mod-wide | `Roadmap/Misc.md` | 2 | 6 | 0 | Esc menu help, global settings, key controls, naming, the bigger construction mod |
| Kernel and child mods | `Roadmap/Kernel.md` | 0 | 5 | 0 | Core mod plus children and a bundle; what the game's mod loader allows; the 2026-12-07 spike; thumb-drive and found-laptop ideas (counts are next steps, not yet in the entry-count convention) |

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
