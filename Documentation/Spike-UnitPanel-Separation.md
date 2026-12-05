# Spike: separate the on-device terminal from the laptop (SOLID, DRY, KISS)

Status: proposed 2026-12-05, nothing built. Canon: [[device-panels-canon]] in the assistant's notes, and `Roadmap/Laptop.md`.

## The ask
Two products that share nothing but the machine logic:
- **On-device terminal**: the minimal, industrial panel found on real machines (PanelView / SIMATIC style: one machine, soft keys, amber on black). Works only at the unit.
- **Laptop**: the remote upgrade (all machines, desktop, apps, map, drones).

Their codebases must be separate. Where they are not, this spike says how to split them.

## Findings (what the code does today)
They are **not** separate. The on-device panel is the laptop in a mode:
- `LaptopWindows.Unit` / `UnitId` / `UnitName` / `UnitApp` are static globals on the laptop's window manager. The laptop code reads them in 4 files (18 references in `XUiC_TbmLaptop.cs`, plus `LaptopZoom.cs`, `RowList.cs`, `LaptopWindows.cs`).
- `XUiC_TbmLaptop.OpenUnit` closes every laptop app, sets the mode, then shows app 1 (Carriers) or 7 (Shafts) maximized inside the laptop window (`windowTbmLaptop`).
- `UnitSkin.cs` re-lays out the laptop's controls at runtime (tabs to a left rail, buttons to a bottom rail, hides the machine list) and puts them back on close. It stores "original" positions in a dictionary so it can undo itself.
- `RowList` special-cases the mode (`!(LaptopWindows.Unit != 0 && ...)`). `LaptopZoom` resets itself after a panel. `UnitTick` scales the whole laptop window by 0.95 and re-fits it if something resets it.
- The bezel (`grpBezel`, `visible="{tbmunit}"`) is a block inside the laptop window.
- The panel controllers (`XUiC_TbmWindow`, `XUiC_TbmShaftPanel`) have a `hosted` flag (13 uses in `XUiC_TbmWindow.cs`) and `TbmPanelBase.Find` walks up parents to find controls that "sit elsewhere in the window it is hosted in". So the panel content also depends on its host.
- A third surface still exists: `windowTbm` (the standalone carrier window), so the carrier panel XML lives in two places (`windowTbm` and `pnlCarrier` inside the laptop).

## Principle-by-principle
| Principle | Today | Target |
|---|---|---|
| Single responsibility | `XUiC_TbmLaptop` (1624 lines) is desktop shell, app host, unit-panel host, reach check and scaling | Laptop shell only does laptop things; a separate `UnitTerminal` owns reach, scale, bezel, soft keys |
| Open/closed | Adding a unit panel means editing the laptop (new `Unit` kind, `UnitApp`, `UnitSkin` spots) | A new machine adds a terminal definition; no laptop edit |
| Liskov | Laptop apps behave differently when `Unit != 0` | An app behaves the same in any host |
| Interface segregation | Panels take the whole laptop window as their world | Panels depend on a small interface: "the machine I edit", "show status", "close" |
| Dependency inversion | Panels and laptop depend on static `LaptopWindows` | Both depend on a machine-editing layer with no UI in it |
| DRY | Carrier panel XML twice (`windowTbm`, `pnlCarrier`); layout moved by code instead of declared | One definition of each panel's controls, hosted by either shell |
| KISS | Runtime re-layout plus restore, a mode flag across 4 files | The terminal is its own window with its own fixed layout; no undo code |

## Proposed shape
1. **Machine layer (no XUi).** Plain C# per machine: its settings, program, live state, and the actions (start, stop, resume, clear, undo). Today much of this is inside the panel controllers (`XUiC_TbmWindow` is 1914 lines). The settings pieces already exist in `MachineSettings`, `BoringService`, `BoringJobs`; the panel logic that remains is the target of the extraction.
2. **Panel content (XUi).** The controls for one machine, written once, as a hostable block with no knowledge of a laptop. No `hosted` flag; it gets its machine handed to it.
3. **Terminal shell (new, on-device).** Own window (`windowTbmUnit`), own controller, own XML. Fixed layout, bezel, soft keys, amber palette. Owns the reach check, scale and open/close. Hosts one panel for one machine. Knows nothing of the laptop.
4. **Laptop shell (existing).** Desktop, taskbar, app windows, zoom, lists. Hosts the same panel content for the chosen machine. Loses every `Unit` branch, `UnitSkin`, `UnitTick`, `FitUnitWindow`, `grpBezel`.

The one thing that cannot be settled by reading: how XUi lets two windows include the same XML block. See spike step 1.

## Spike steps (time-boxed, in order)
1. **Can XUi share a block?** Check the vanilla `Data\Config\XUi\controls.xml` and the decompiled `XUiFromXml` for reusable templates (a `controls.xml` entry with attributes), and whether a mod may add one (XML patch on `XUi/controls.xml`). Deliverable: yes or no, and the exact form. If no, the fallback is one generator that writes the panel block into both windows at load.
2. **Inventory what the panel controllers use from their host.** List every `hosted`, `Parent`, `GetChildById` hop and every laptop static they touch. Deliverable: the list that becomes the small host interface.
3. **Extract the machine layer for the carrier panel first** (the bigger one), moving logic out of `XUiC_TbmWindow` without changing behaviour. Success: the file shrinks, the laptop and the standalone window both still work, same screens.
4. **Build `UnitTerminal` for the carrier**, minimal and industrial (see the PanelView and SIMATIC references), beside the laptop version. Both open from their own entry points. Delete `windowTbm` once the terminal replaces it.
5. **Delete the unit mode from the laptop**: `LaptopWindows.Unit*`, `UnitSkin`, `OpenUnit`, `UnitTick`, `FitUnitWindow`, `grpBezel`, and the `RowList` and `LaptopZoom` special cases. Then repeat for the shaft digger.

## Risks and unknowns
- **XUi sharing (step 1)** decides how much DRY is possible in XML.
- **Behaviour regressions** in a 1900-line controller; the user play-tests each slice, so steps 3–5 each ship as a slice, not one big change.
- **The first slice (built 2026-12-05) is not play-tested.** Do not tear it out before the user has seen it; it is the reference for what the panel must do.
- **Network**: remote clients; the terminal must work through the same server paths as the laptop (not verified here).

## Not decided
- Whether the terminal's soft keys do real work or only decorate the bezel.
- Whether a found laptop's first-boot screen belongs to the laptop shell or a shared boot component.
