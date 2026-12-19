# Laptop apps: UX review and design plans (2026-12-18)

Principal-level UX pass over every laptop app. Method: launched the sandbox (`launch-sandbox.ps1 -AutoSpawn`), opened the laptop with a left click on the held item, took the bare desktop, then every app in its default and maximized state, every tab, and the apps' own settings pages (gear). Screenshots are in `%TEMP%` as `ux_<app>_<state>.png` (default, max, gear, one per tab, `ux_stack*.png` for overlapping windows). They are 1080p window grabs, not committed.

**What I could not verify.** Colours: the screenshots are over-exposed (sky blown out, the desktop reads cyan where the roadmap says blue), so use hues only relatively (A looks different from B), not as values. Nothing here was play-tested by the user. Behaviour with a running carrier, a flying drone or a survey in progress was not looked at (the sandbox had idle carriers only). Engine claims marked *(untried)* are not yet proven in this mod.

## 1. The reference design (Settings + Drones), as a vocabulary

Read from the two finished apps; everything below is to be reused, not reinvented.

| Element | Reference behaviour |
|---|---|
| Header row | Context picker or status line on the left, ONE primary action (yellow, full width of its column) on the right (Drones: `< Drone 2677 >`, `OPEN VIEW`). |
| Sections | Small yellow caps heading + one-line grey hint (`VIEW / Defaults when the view opens`). |
| Settings rows | Label, hint under it, control in an aligned right column; per-row reset (↺) shown only when changed; Reset this page / Reset all. |
| Two-way choices | Highlighted pairs (`EYE | CHASE`, `MAP ON | MAP OFF`, `Off | On`), never a button whose label flips. |
| Many pages | Left tab rail (Settings: 4 pages, "advanced" sub-label). |
| Disabled | Dimmed and still present (minimap zoom greyed when the map is off). |
| Messages | Status text by cause ("No drone view. Press OPEN VIEW."), danger action red (CANCEL SURVEY, DELETE). |

**Inconsistencies inside the references themselves (fix when the vocabulary is made a shared widget set):**
- Three different "lit" colours: Settings' selected rail item and segment are a pale yellow, Drones' EYE / MAP ON are orange, OPEN VIEW and the title bar are strong yellow. One "selected" colour, one "primary" colour.
- Settings mixes segmented pairs (`Off | On`) with the old `< value >` stepper for what looks like a short choice (Window solidity, Reacts at; option counts not checked). Anything with 5 or fewer options is a segmented row; steppers are for numbers.
- The `Off | On` pairs differ in which side is lit by default between rows (Snap icons: On lit; Press twice: Off lit). Fine as data, but the lit segment needs a stronger edge than the fill alone.
- Settings > Safety is two rows and 70% empty; Settings > Screen is dense. Page weight is uneven (acceptable, but Safety could merge into Desktop).
- The "advanced" sub-labels on the rail are about 6 px tall and unreadable.

## 2. Findings that apply to every app

1. **Maximize is a magnifier, not a layout.** It scales the unchanged layout (~1.45x) to fill the 774 x 658 screen. Evidence: Everything at max still shows "1 to 7 of 12" with half the window empty; Map at max keeps the same map to side-panel proportions; Drones max leaves the same gap under the picture. So today the only thing maximize buys is legibility.
2. **Which means the real problem is default text size.** At the default 0.64-0.68 scale, body and hint text lands at roughly 6-8 px on a 1080p screen (Projects detail card, Carriers route hint, Shafts supplies footer, Settings hints), against ~11 px for row titles. A person maximizes an app to *read* it. Fix the type scale and most of the maximize demand goes away. Proposed scale (on-screen at default size, not native units): window title 14 px, section heading 11 px bold caps, row title / label 10 px, hint minimum 8 px, nothing below 8 px. Hint text goes into the footer hint line (below), not under every control, wherever it would be the smallest thing in the window.
3. **Stacked windows are indistinguishable.** Every window has the same amber title bar, the same 3 px amber body edge and the same dark body (`ux_stack4.png`, `ux_stack5.png`: six windows, you cannot tell which is in front or where the top of the one behind ends). See section 3.
4. **Tooltips are the wrong size and in the wrong place.** The game's tooltip is drawn at 100% scale over a 64%-scale window (`ux_carriers_levels.png`): it is bigger than the controls it explains, covers the content next to the cursor, and stays up after the click. Use a one-line hint in the window footer (the strip that already shows "Add a segment to the route to start.") and turn the popup tooltip off inside laptop windows.
5. **Disabled controls vary.** Carriers START is a clear grey; Map's disabled buttons are dark teal on dark green and nearly invisible (`ux_map_default.png`: PLAN ROUTE, USE ROUTE, SIDE VIEW, SURVEY, DELETE). Define one disabled look: 40% opacity of the normal state, no hover, and always a reason in the hint line.
6. **Buttons appear and vanish.** Projects hides USE when a plan or leg is selected and MAP slides right, leaving a hole (`ux_projects_plan.png`). Keep every slot where it is and grey it out instead.
7. **Lists page with ^ / v buttons and "1 to 5 of 13"** at every window size. Rows should fit the window height (that is what makes a bigger window useful), and the mouse wheel scrolls (already built); keep the pager only as a fallback.
8. **Dead space is uneven.** Carriers > Route (a 100 px gap between the button row and the hint), Shafts > History (half the pane empty with UNDO/REDO floating in the middle), Everything (an empty band above the search box), Surveys (list area for 2 rows is 150 px high).
9. **Shaft Diggers > Supplies showed "Torches: 0 of -1"** (read in the first review as a negative need). It was never negative: the text was "of ~7" (levels + 1 torch under the hatch; it does not depend on depth) and the game font draws "~" like a dash. Fixed 2026-12-18 by writing "of about N" in all the supply lines (user play-tested and said it passed).
10. **Desktop shows a "Notes" icon** that is the FieldbookSample demo app ("This app comes from the FieldbookSample mod"). It is not part of the product; make sure the shipped bundle never loads the sample (and remove it from screenshots).

## 3. Telling the active window from the one behind

Goal: at a glance, which window is in front, where each window's top edge is, and (secondary) which app a window belongs to, without breaking the amber-on-black industrial look.

Three changes, cheapest first. Do A and B together; C is optional.

- **A. Dim every window that is not in front.** The front window keeps the full amber title bar (214,160,40), dark title text, and a 3 px amber body edge. Every other window gets a dull bar (about 96,76,34), light title text (232,226,212) and a dull edge (about 80,64,30). The change is a *inversion of text colour* as well as a dimming, so it reads even for someone who cannot tell the two ambers apart. The window bodies are NOT dimmed (a back window can still be read, which matters when watching a carrier's status while working in another window). `LaptopWindows.IsFront(a)` already exists (it is only defined, never read for display); expose it as a binding `{tbmwinfront}` and bind the three colours in the `tbmLaptopChrome` template. *(untried: colour binding on a sprite in this template; `visible="{tbmwin}"` already proves a per-window binding works.)*
- **B. A hard shadow and a gap line.** One black sprite behind each window, offset +6 right / -6 down at about 55% opacity, plus a 1 px black line between the title bar and the body edge. This is what shows "where the top of the one behind is": today two same-coloured windows fuse into one shape where they overlap, and the shadow breaks the shape. It also helps the maximized window against the laptop bezel.
- **C. A per-app accent, small.** A 4 px stripe on the left end of the title bar (or under it) in an app colour: Carriers amber-orange, Shafts brown, Drones teal, Map green (already the Map's palette), Projects/Surveys/Everything blue-grey, Settings grey. Colour only identifies the app, never the active state (state is A). Tie the same colour to the taskbar icon underline so the taskbar and the windows agree. Do not recolour the whole title bar per app: it would fight the amber HMI canon.

Also: the taskbar's active marker is a thin underline; make it the same full amber as the front title bar and dim the rest the same way, so the taskbar is a legend for the windows.

Clicking anywhere in a window already brings it to the front; add a 100 ms bar flash on the title when it comes forward so the swap is visible.

## 4. Maximize policy

**Rule:** maximize is enabled only for an app with a spatial or live surface that gets better with pixels (map, camera, route queue, level diagram) or a master-detail list whose row count and detail visibly grow. Forms and simple pick-lists do not maximize. Every window keeps the button in the same place; when it is not allowed the button is drawn at 35% opacity (glyph 120,114,104 on the normal button), has no hover, and its hint line says "This window has a fixed size." That needs one flag on the app registration (`LaptopApp.CanMaximize`, default true) and one line in the click handler; the button sprites are in the shared `tbmLaptopChrome` template.

A maximized window that is allowed to maximize must *re-lay out*, not scale. The shared mechanism: each app's window XML gets a second, "wide" arrangement (the existing `ScaleHint` machinery decides the size; the app decides what to show at it). Until an app has its wide layout the button is disabled rather than a magnifier, except for the ones marked "scale is fine".

| App | Maximize | Reason |
|---|---|---|
| Terminal Map | **Yes, real relayout** | The one app that is spatial. Map fills the window; the side panel becomes a fixed 220 px rail. |
| Carriers | **Yes, real relayout** | The operating console. Wide mode shows route queue and supplies together. |
| Shaft Diggers | **Yes, light relayout** | The level diagram gets the height; exits and level detail sit beside it. |
| Projects | **Yes, relayout** | Tree rows fit the height (13 rows, not 5); detail card beside the tree. |
| Drones | **Yes, scale is fine** | It is a viewer; a 1.45x picture is the point. The 2026-12-08 decision (no full-screen view inside the laptop; full screen belongs to FPV) stands. |
| Surveys | No (disabled) | Fixed small lists and a text report; fix the default layout instead. |
| Everything | No (disabled) | A pick-and-go directory; 7 rows is the right amount. |
| System Settings | No (disabled) | A form. It fits its biggest page at the default size. |
| Notes (sample) | No (disabled) | A demo; also the example of "minimal app, fixed size". |

## 5. Design plans, app by app

Layouts are sketches in native proportion (window 720 x 544 default unless said). `[ ]` = button, `[*]` = primary yellow, `(.)`/`( )` = segmented lit/unlit, `v` = drop-down.

### 5.1 Terminal Map (780 x 560, no tabs, no gear)
Observed: map left ~72%, a narrow right panel stacking PLAN, ROUTE, GROUND blocks with five buttons whose disabled state is invisible; the cursor/help text ("CURSOR OFF THE MAP. CLICK: PICK A PLAN DRAG A START OR END...") is in a 5-line block under the map; "NO PLAN YET" at the top right contradicts "2 PLAN(S)" at the bottom while two plans exist (it means none is picked: say so).
Plan:
```
+-------------------------------------------------------+--------------+
| TERMINAL MAP                         [_][]x           |              |
+-------------------------------------------------------+ PLAN         |
|                                                       | [<] Plan 2 [>]|
|            MAP (fills)                                | [New][Delete]|
|                                                       | ROUTE        |
|                                                       | [< 1 of 4 >] |
|                                                       | [*Use route] |
|                                                       | [Side view]  |
|                                                       | GROUND       |
|                                                       | [Survey]     |
+-------------------------------------------------------+--------------+
| hint line: cursor/context sentence (one line)   2 plans   1px=2.00 b |
+----------------------------------------------------------------------+
```
- Right rail is fixed width, same section/hint vocabulary as 1. The plan picker reads "No plan picked (2 plans)" until one is.
- One-line hint bar; the long key legend becomes a `?` button that opens it as a popover.
- Disabled buttons use the shared disabled look; each says why in the hint bar on hover.
- Map keeps its green phosphor palette for the map body (deliberate, per the roadmap), but the window chrome, the rail buttons and the lit/primary colours follow the shared set so it stops looking like a different program. Its cyan edge is the one chrome difference and stays (it doubles as the per-app accent from section 3C).
- Maximize: map and rail grow; nothing is rearranged. Default window: same, smaller.

### 5.2 Carriers (880 x 662, list + 5 tabs, gear)
Observed: left list of carriers (rows two lines: name + distance, state, a tiny square at the right whose meaning is unclear), tabs ROUTE / LEVELS / SUPPLIES / PRESETS / HISTORY, a bottom action bar (status + START) shared by every tab. Route is mostly empty space. Presets is a library of all carriers' programs inside one carrier's window. The tab buttons are bigger than Shafts' and the lit tab is marked by an underline only.
Plan:
- Tabs become **Route | Levels | Supplies | History**. Presets leaves the tab strip and becomes a panel opened from Route ("Load preset", "Save as preset"), because a preset is used while building a route.
- Action bar stays docked and identical to Shaft Diggers: status line (one sentence, by cause), START (primary), and the disabled reason in the same place.
- The unlabeled square on each carrier row becomes a state LED with a legend in the hint line.
- Same tab-bar template as Shaft Diggers (one `tbmTabBar`, section 1 colours).
- Wide (maximized) layout: list left, Route queue centre, a right "live" column (supplies bars, progress, the last 3 history lines), tabs reduce to the three that need the space (Levels, Presets, History).
- Empty states: Levels says "Choose a manhole" in the middle of 90% blank; give it the same empty-state block as Drones' picture area (icon, one sentence, one action).
- Type: the route hint and Presets table are the smallest text in the suite; raise to the scale in section 2.

### 5.3 Shaft Diggers (880 x 680, list + 3 tabs)
Observed: same shell as Carriers but with smaller tab buttons and a different heading ("Shaft digger 6, placed by hand at 1220 41 -264" in large yellow, vs Carriers having none). Levels tab: Direction and Shaft lining steppers crowd the diagram's label ("DIGGER Y41" sits on top of the stepper), diagram in the middle, exits cross on the right, ADD LEVEL / REMOVE far from the thing they edit. History: one sentence, then UNDO/REDO floating. Supplies: the red/white dots (ok/short) are good; the paragraph at the bottom is 6 px.
Plan:
- Header row like Drones: `< Shaft digger 6 >` picker (or the list if more than one), status LED line, one primary (START) in the action bar.
- Levels tab: left column = settings (Direction, Lining as segmented rows with the shared label+hint layout), centre = the level diagram with ADD LEVEL / REMOVE directly under it, right = exits cross for the *selected* level. Selected level highlighted in the diagram and named in the right column title.
- Supplies: dots + "need / have" in a two-column table, short paragraph moved to the hint line. "of -1" shows "-" until a depth is set (bug, finding 9).
- History: same table as Carriers History (one component); UNDO/REDO sit in the table header, not mid-pane.
- Maximize (light): diagram height grows (so 10+ levels do not need scrolling), exits and level detail stay on the right.

### 5.4 Projects (720 x 544, tree + detail, no tabs, no gear)
Observed: a three-level tree (project / plan / leg) with fold markers, `1 to 5 of 13` paging, a detail block under it in the smallest type in the suite, a name text box + RENAME + DELETE, then USE / MAP / NEW PLAN / NEW PROJECT. The rename box shows "Plan 2" while a *leg* is selected, so you cannot tell what RENAME would rename. Buttons change with selection (USE disappears, MAP moves).
Plan: master-detail.
```
+----------------------------------+-------------------------+
| tree (rows fit height)           | DETAIL                  |
|  - NB Nojiri Bore 2 plans IN USE | Plan 2  building        |
|    - Plan 2  building 3 legs ... |  3 legs, 551 m, surveyed|
|        Leg 1 road built 170 m    | Leg 2: tunnel, chosen   |
|      > Leg 2 tunnel chosen 200 m | from 1832,-296 -> ...   |
|        Leg 3 road built 182 m    | [*Use] [Map] [Rename...] |
|  [+ Project][+ Plan]  [Delete]   | rename box (selected row)|
+----------------------------------+-------------------------+
| hint line                                                    |
+--------------------------------------------------------------+
```
- The detail card is titled with the selected row's kind and name; the rename box is bound to that row and labelled ("Rename plan:").
- Fixed button slots, greyed with a reason when they do not apply (finding 6). USE is the primary only when it applies; MAP is a neutral button, not a bright cyan (cyan is reserved for the map accent).
- Tree rows fit the window height; at default size about 8, maximized about 16.
- The "[IN USE]" tag becomes a lit LED/chip at the row end instead of bracketed text.
- Why no tabs: one object kind per row, the detail card handles the rest.

### 5.5 Surveys (720 x 544, list + report, gear)
Observed: 2-row list in a 150 px area, four equal buttons (ORE: LEAD, SURVEY AGAIN, DELETE SURVEY, MAP), then a report: counts coloured per kind (void/structure/water/iron/lead) and, when a survey is selected, "Needed for a road: [ ] ground heights ... 97% ... Survey more before building" in orange. The first view showed totals "753152 columns read" while the row says "133888 columns" (the report was an aggregate, then after selecting it read "Plan 2: 119296 of 123392 columns read"; the row figure also changed between my two looks, not investigated). The gear page is a plain label + old stepper list (Survey flight, Cost, Deepest survey, Survey type, Lanes each side, Station radius, Station overlap, Cache chance, Perfect within), ungrouped.
Plan: master-detail, report as first-class.
- Left: list of surveys (plan name, depth, coverage as a bar, read day). Right: report with a coverage bar per requirement ("Ground heights 97% | Water crossings 97%") instead of `#########-` text bars, and the verdict as the headline ("Survey more before building" amber, "Ready to build" green).
- Buttons in the footer: SURVEY AGAIN (primary when coverage is incomplete), ORE filter as a segmented row of the ore kinds (not a cycling `ORE: LEAD` button, which breaks finding "a label flips"), MAP, DELETE (red).
- Always say which survey the numbers belong to.
- Gear page uses the Drones settings layout: sections FLIGHT (Survey flight, Cost), COVERAGE (Deepest survey, Survey type, Lanes each side, Station radius, Station overlap), ORE CACHES (Cache chance, Perfect within), RESET ALL, one-line hints, segmented rows where there are 5 or fewer options.
- Max: disabled.

### 5.6 Everything (720 x 544, search + list + GO TO IT)
Observed: a clear and simple window: search box, mixed list (Plan, Carrier, Drone, Shaft rows with a yellow kind prefix), `1 to 7 of 12`, GO TO IT. No gear, no tabs. Empty band above the search box. The kind prefix is the same yellow as selection.
Plan: keep it simple; this is the model of "a window that should not maximize".
- Rows fit the height (default 9-10) and scroll with the wheel; the "1 to 7 of 12" counter stays as the footer text.
- Kind becomes a small coloured chip (the app accent colours from 3C), so the same colour language appears in the taskbar, title stripe and list. Selection stays the shared lit colour.
- Filter chips under the search (All | Plans | Carriers | Drones | Shafts), segmented, instead of making the player type to filter.
- GO TO IT becomes the primary action; double-click a row does the same thing.
- Remove the dead band; search box at the top edge.
- Max: disabled.

### 5.7 Drones (reference, 720 x 544, gear)
Already redesigned. Small remaining items only:
- Under the picture there is ~90 px of dead space in the default window; use it for the status line plus the active job chip and a "Current job" line (survey / tender / idle) once the job work from the tender plan lands, instead of making the window taller.
- Make the section vocabulary explicit even without a heading: group the right column visually into VIEW (open, eye/chase, map on/off), FLEET (bring home), MINIMAP.
- Settings gear already follows 1; apply the shared "lit" colour (orange EYE / MAP ON become the shared selected colour).
- Max: enabled, scale is fine (section 4).

### 5.8 System Settings (reference, 720 x 544, rail)
Already redesigned. Small remaining items only:
- Safety page is thin: fold it into Desktop as a section, leaving three pages (Desktop, Screen, Held laptop), or keep Safety and add the 4 other safety-adjacent settings when they exist. Today one rail item buys two rows.
- Replace the two steppers with segmented rows (finding in 1): Window solidity, Reacts at (check their option counts first; segmented only if 5 or fewer).
- Make the rail's "advanced" sub-label legible (8 px minimum) or replace it with an "ADVANCED" section divider between the two groups on the rail.
- Max: disabled. Window fits Screen (its densest page) at default size, so a fixed size is right.

### 5.9 Notes (FieldbookSample demo)
Not a product app. Keep as the minimal example of an app registration with `CanMaximize = false`; make sure it is not loaded in a shipping profile (finding 10).

## 6. Suggested order of work (each slice can be play-tested)

1. **Chrome slice (smallest, biggest payoff):** active/inactive title colours, window shadow, `CanMaximize` flag with the disabled look, tooltip-to-hint line. One template and one flag; touches every window at once and fixes the stacking complaint. Set `CanMaximize = false` on Settings, Surveys, Everything, Notes.
2. **Shared widgets:** segmented row, section header with hint, disabled look, state LED, `tbmTabBar`, "fit rows to height" in `RowList`. These exist informally in Settings and Drones; make them reusable templates.
3. **Type scale pass:** raise the smallest text in Projects, Carriers, Shafts, Settings.
4. **Map relayout (rail + hint bar)**, then **Projects master-detail**, then **Surveys**, then **Carriers / Shafts shared shell** (the biggest change; do last, with the Presets panel move).
5. Per-app wide layouts for maximize (Map, Carriers, Shafts, Projects).

## 7. Open questions for you

1. Per-app accent colours (3C): yes or no? It adds identity to the taskbar and the windows but is the one change that moves away from "everything amber".
2. Presets out of the Carriers tab strip into a panel from Route: agreed?
3. Should Safety stay its own Settings page?
4. Is a legibility setting wanted (Window size: Compact / Normal / Large, scaling the default window scale 0.64 / 0.8 / 1.0) as an alternative to making everything bigger by default?

## 8. Decisions and build status (2026-12-18)

Decided by the user: per-app accent colours **yes** (try it); Presets out of the Carriers tab strip **yes**; Safety folded into the Settings Desktop tab **yes**; a Window size setting **yes**; maximize must add real viewing area at the same magnification (map first), not zoom.

Built this session (builds clean, 247 unit tests pass, seen in a screenshot in the sandbox, NOT play-tested by the user):
- **Chrome (all three mods' `*LaptopChrome` templates, `LaptopChrome` in the core):** the front window keeps the full amber bar and edge; every other window's bar and edge are dimmed to 45 % with light title text. A hard drop shadow sits behind each window (not clearly visible against the dark night screen; check by day). A 16 px accent stripe plus a dark separator sits at the left of the title bar, in the app's colour (`LaptopApp.Accent`: Carriers orange, Shafts brown, Drones teal, Map green, Projects blue, Surveys violet, Settings grey, Everything blue-grey). The taskbar underline does not use the accent yet.
- **`LaptopApp.CanMaximize`:** false for Settings, Surveys, Everything, Notes: the button is dimmed and does nothing.
- **`LaptopApp.RealMax` + `Relayout(w, h)`:** a maximized real-max window keeps its scale and gets a larger native size; the frame follows and the app moves its own controls. First user: the Terminal Map. The picture grows to fill the window (at the same blocks per pixel, so more ground is visible), the right rail moves to the new right edge and the cursor and status lines move under the picture. Seen working: a second route that was off-screen is in view.
- **Settings:** Safety is a section of the Desktop tab (the rail is Desktop, Screen, Held laptop); the window is 720 x 620; new Window size row (Compact 0.85, Normal 1.0, Large 1.2; saved as `winSize`; `SettingDefaults` key `winSize`, last in the table so the reset buttons keep their numbers).

Former known gaps, all closed later on 2026-12-18: (1) open windows refit when Window size changes; (2) Carriers, Shafts and Projects have wide layouts (Drones keeps scale-up); (3) Presets moved out of the Carriers strip; (4) the taskbar underline takes the accent (window shadow by day still unchecked). Also built since: window icons, the Start menu rework, shared widgets (segment, disabled look, LED, section header, tabs), and the Surveys, Everything, Drones and Settings reworks. Still open: the type scale pass and `RowList` fit-rows-to-height (see `Roadmap/Laptop.md`, "UX next").

**Presets (built and play-tested 2026-12-18; the note below is the original plan):** it is not a tab move. The PRESETS tab is part of the shared `tbmDiggerPanel` template (`templates.xml`) and also holds the program-as-text box and the Save as / Rename / Copy / Delete controls; the Shafts panel shares the template. It needs its own slice: a Route-tab "Presets" button opening the library as a panel, the program text staying with Route, and Shafts checked after.

**Added by the user after the build:** every window needs a small app icon (the taskbar icon) to the left of its title. Roadmap entry "UX next: window icons left of the title" in `Roadmap/Laptop.md`; the accent stripe and title text positions in the chrome templates (stripe 0-19 px, title text at x=28) must be made room for it.

Status: window icons built and play-tested 2026-12-18 (see the Laptop roadmap).
