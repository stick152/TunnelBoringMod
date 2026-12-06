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

## Step 1 result (2026-12-05, from the decompiled game code; not tried in game)
**Yes, XUi can share a block: templates.**
- The game loads `XUi_InGame/templates` through the same patcher as `windows` and `xui` (`XUi.SetXmlsForUi` calls `PatchAndLoadXuiXml` for each). A mod's `Config/XUi_InGame/templates.xml` with `<append xpath="/templates">` therefore works the way our `windows.xml` and `xui.xml` already do.
- A template is an element named for the control, with default parameters as attributes and exactly one child node (`XUiFromXml.loadTemplates`). More than one child logs a message; none skips it.
- An instance is a tag with that name and attributes only: no child nodes (`createFromTemplate` refuses them). Inside the template, `${name}` is replaced by the instance's attribute or the default. The parent's `width`, `height`, `outerwidth` and `outerheight` are passed in automatically.
- Names must be unique. A repeated name overwrites the earlier one (a warning when XUi debug is on), so ours get a `tbm` prefix.
- **Cost:** a panel becomes one single-rooted template, instantiated in each shell's window with only attributes. Anything that differs per shell must be a parameter (for example `pos`, `width`, `depth`).
- **Not the same as the duplication I assumed:** `windowTbm` has 20 ids of its own, 105 shared with `pnlCarrier`, and `pnlCarrier` has 205 more. The standalone window is an older, smaller subset, so it should be retired, not templated.

**Untested (needs a small prototype):** that `{tbm...}` bindings and `{% %}` expressions inside a template body parse cleanly next to `${...}`, and that a `controller=` on the template's root works for two instances in two windows. Cheapest proof: move the four-button compass cluster into a template and instantiate it twice.

## Step 2 result: what the panel controllers use from their host (2026-12-06, read from the code)
The panels reach the laptop in only **5 lines** (3 in `XUiC_TbmWindow.cs`, 1 in `XUiC_TbmShaftPanel.cs`, 1 in `RowList.cs`). The tangle is structural: statics, a flag, and parent walking.

| # | Where | What it takes from the host | Replace with |
|---|---|---|---|
| 1 | `XUiC_TbmWindow.Init` (line ~150) | Walks `Parent` to find an `XUiC_TbmLaptop`, sets `hosted` and the static `hostedPanel` | A host handed to the panel (see below), no walk |
| 2 | `XUiC_TbmWindow` lines ~159, 162 | `hosted` picks row counts: Route list 7 vs 6, Presets 9 vs 8 | Row counts as parameters of the panel template |
| 3 | `XUiC_TbmWindow` ~294 | `levelsPanel` exists only when `hosted` (the shaft panel nested in the carrier panel) | The nested levels page is part of the panel block in every shell |
| 4 | `XUiC_TbmWindow` ~353 | MAP button calls `XUiC_TbmLaptop.ShowMapAt` | Host capability `ShowMap(x, z, extent)`; the terminal has none, so it hides the button |
| 5 | `XUiC_TbmWindow` ~415, 424 | Not hosted: `OnClose` calls `XUiC_TbmLaptop.PanelClosed`, `OnOpen` loads the carrier | Host calls `Attach` and `Detach`; panel never opens or closes itself |
| 6 | `XUiC_TbmWindow.Update` ~833 | Skips work unless `LaptopWindows.Open[1]`, `Min[1]`, `Settings[1]` | Host property `OnShow` |
| 7 | `XUiC_TbmShaftPanel` line 46 (`Shown`) | Reads `LaptopWindows.Open[1]/[7]` and `Min[1]/[7]` | Same `OnShow` |
| 8 | `RowList.cs` ~165 | `LaptopWindows.Unit != 0` hides the machine list | Goes away with unit mode; the terminal has no list at all |
| 9 | `TbmPanelBase.Find` | Searches up through all parents for controls "elsewhere in the window it is hosted in" | Panel finds only its own controls; anything it needs is a child of the panel block |

**Structural couplings beyond those lines**
- **Static singletons in the carrier panel:** `carrierId`, `consolePos`, `opener`, `hostedPanel`, `carrierPrograms`. With them there can only be one live carrier panel, so a terminal and a laptop can never both be open. `QueueProgram` (called by `MapMenu.cs:387` and `StartMarker.cs:48`) writes through `hostedPanel`.
- **Mode by absence:** `XUiC_TbmShaftPanel.Init` sets `carrierMode = GetChildById("cbxShDir") == null` (line 88). The panel decides what it is by which controls happen to exist. This should be an explicit parameter.
- **Two entry paths for the carrier panel:** `Open(player, pos, carrier)` opens the standalone window group `tbmWindow` (called from `BlockTunnelBoringConsole.cs:89,106`), and `Attach(player, vehicle)` is what the laptop calls. The terminal will replace the first.
- **The seam that is already right:** `XUiC_TbmShaftPanel.AttachSource(get, set, head, step)` hands the panel delegates for its data, and the panel knows nothing of where they come from. That is the shape the whole machine layer should take.

**Laptop side (what has to go):** it finds the panels by id (`pnlCarrier`, `pnlShaft`, lines ~998), re-`Attach`es them when the chosen machine changes and gates them by its own `Open`/`Min` flags (~1216–1239), and runs `UnitSkin.Apply` (~1134, 1184). The `Attach` calls stay (they are the host's job); everything unit-related goes.

**Draft host interface (KISS: three members and one capability)**
```
interface IPanelHost {
    bool OnShow { get; }                    // replaces the Open/Min/Settings checks
    void RequestClose();                    // the panel's own close or X
    bool ShowMap(int x, int z, int extent); // false when the host has no map (terminal)
}
```
A panel is given its host and a machine; it never looks upward and never opens windows.

## Step 3a result: statics removed from the carrier panel (2026-12-06, built, not play-tested)
- `consolePos`, `carrierId`, `opener`, `lastText`, `hostedPanel`, the machine settings (`sizeMode`, `tunnelMode`, `frameMode`, `liningMode`, `speedPct`, `supportEvery`) and the tab, preset, history and records selections are now instance fields of `XUiC_TbmWindow`. There were more of them than step 2 listed.
- The per-carrier program queue moved out of the window into `CarrierQueue.cs` (a plain store with a `Queued` event). `MapMenu` and `StartMarker` call `CarrierQueue.Queue`; each panel subscribes and loads a program queued for the carrier it is showing.
- `CarrierId` is now an instance property (the laptop reads `carPanel.CarrierId`).
- The one static left is a hand-over mailbox (`pendingSet`, `pendingPos`, `pendingCarrier`, `pendingOpener`): the standalone window is opened by name, so `Open` leaves its arguments there for `OnOpen` to take.
- Behaviour change to watch: a panel in its own window that is open on a carrier now also loads a program queued for that carrier (before, only the laptop's did).

## Step 3b result: host interface and shaft panel mode (2026-12-06, built, not play-tested)
- `IPanelHost.cs`: `ManagesPanel`, `ExtraListRows`, `IsShown(PanelKind)`, `RequestClose()`, `ShowMap(x, z, extent)`, and `WindowHost` (a panel that is a window of its own). `TbmPanelBase.Host` finds the nearest ancestor that implements `IPanelHost` (once), else makes a `WindowHost`.
- `XUiC_TbmLaptop` implements `IPanelHost` (explicitly). Both panels now ask the host instead of reading `LaptopWindows` or checking for `XUiC_TbmLaptop` (items 1 to 7 of the step 2 table are done).
- The shaft panel's mode is the XML attribute `mode="segment"` (on `pnlCarShaft`), read by `ParseAttribute`; no more guessing from whether `cbxShDir` exists. The log line `Shaft panel: mode ..., host ...` shows what each instance got.
- Behaviour change to watch: the carrier-mode shaft panel now also pauses while the laptop's carrier settings page is open (the levels page is hidden then anyway).
- Left for later: `RowList` still reads `LaptopWindows.Unit` (item 8, goes with unit mode), `TbmPanelBase.Find` still searches parents for controls (item 9), and the standalone carrier window's `OnClose` still calls `XUiC_TbmLaptop.PanelClosed` (the "return to the laptop" flow).

## Step 4 result: UnitTerminal for the carrier (2026-12-06, built, not play-tested)
- **Shared block:** the carrier panel (`pnlCarrier`, with its nested `pnlCarShaft`; 330 lines) moved out of the laptop's window into the template `tbmCarrierPanel` (`templates.xml`, params `pos` and `depth`). The laptop instantiates it where the block was; the terminal instantiates it too. All 126 bindings in the block were checked as the panel's own (the list ids come from `RowList`), so it does not depend on the laptop.
- **Shell:** `XUiC_TbmUnit.cs` (window group `tbmUnit`, window `windowTbmUnit`): a plain housing (title strip with the carrier's name, X, a black screen inset, a POWER LED), hosts the panel for one carrier, attaches it in `OnOpen`, closes when the carrier is gone or the player is more than 12 m away. It implements `IPanelHost` and does not mention the laptop.
- **Entry:** `OpenCarrierPanel` without a laptop now opens the terminal instead of the laptop's unit mode. The laptop's unit mode is still in the code (used by the shaft digger's panel) and is deleted in the next step.
- **Host interface fix:** `ExtraListRows` was really a choice between two sets of list ids in the XML (6 and 8 in `windowTbm`, 7 and 9 in the shared block), so it is now `ListIdOffset`, and goes away when `windowTbm` is retired. `windowTbm` stays for now: console blocks still open it.
- Not done: soft keys, F-keys and LEDs beyond POWER; the digger terminal; deleting unit mode from the laptop.
- Backups of the XML before this step: `/tmp/windows.pre-unit.xml` and `/tmp/templates.pre-unit.xml` (temporary; `git diff` also works).

### Step 4 fixes after the first play-test (2026-12-06)
1. The terminal window had been appended to the wrong `<append>` of `windows.xml` (the last one in the file is the map's waypoint list), so it loaded inside the map popup. Moved into the `/windows` block. Lesson: add windows only to the first `<append xpath="/windows">`.
2. The terminal still crashed in `XUiC_TbmWindow.Init` (`cbxSpeed` null). The panel's machine settings (`cbxSize`, `cbxTunnel`, `cbxFrame`, `cbxSupport`, `cbxTorch`, `cbxLining`, `cbxSpeed`) were never in the panel block: in the laptop they sit on its carrier settings page, and the panel found them through `TbmPanelBase.Find` (item 9 of the step 2 table, which bit sooner than expected). They are now the template `tbmCarrierMachine`, instantiated on the laptop's settings page (where they were) and in the terminal under a SET button (overlay `grpUnitSet`, binding `tbmunitset`).
3. Checked by script that every control id the two panel controllers look up now exists in the shared blocks, apart from ones built from a prefix (rows, history buttons, compass) and digger-only ones the segment mode never asks for.
- Backups before these fixes: `/tmp/windows.pre-machine.xml`, `/tmp/templates.pre-machine.xml` (temporary).

## Step 5a result: digger terminal (2026-12-06, built, not play-tested)
- `pnlShaft` (97 lines) moved into the template `tbmDiggerPanel` (params `pos`, `depth`); the laptop's Shafts app instantiates it where it was.
- One terminal window serves both machines: `windowTbmUnit` holds the carrier block and the digger block, each in a wrapper shown by `{tbmunitcar}` / `{tbmunitdig}`; the SET button and gear show only for the carrier. `XUiC_TbmUnit` has `OpenCarrier` and `OpenDigger`, picks the title, attaches the right panel, checks the machine is still there and within 12 m, and answers `IsShown(kind)` for the panel in use only.
- `XUiC_TbmLaptop.OpenDiggerPanel` without a laptop opens the digger terminal. Nothing opens the laptop's unit mode any more; it is dead code, deleted in the next step.
- The terminal reaches diggers through `ShaftDiggers.ById` (host and single player, as the laptop does; a remote client has no registry, as before).
- Backups: `windows.pre-digger.xml`, `templates.pre-digger.xml` in the Windows temp folder.

## Step 5b result: the laptop's unit mode is deleted (2026-12-06, built, play-tested only in that the terminals open)
- Removed from `XUiC_TbmLaptop`: `OpenUnit`, `UnitTick`, `FitUnitWindow`, the unit constants and `unitSkinned`, the unit blocks in `OnClose` and `Update`, the carrier and digger list filters, and the bindings `tbmunit`, `tbmnotunit`, `tbmunitname`. `OnClose` had nothing else, so its override is gone.
- Removed elsewhere: `UnitSkin.cs`; `LaptopWindows.Unit`, `UnitId`, `UnitName`, `UnitApp`; the unit checks in `LaptopZoom` and `RowList`; the `grpBezel` block and ten `visible="{tbmnotunit}"` attributes in `windows.xml` (the desktop, taskbar and window buttons are simply always shown).
- Still open: retire `windowTbm` (console blocks open it), remove `ListIdOffset` and `TbmPanelBase.Find` with it, the housing look (soft keys, LEDs), the `XUiC_TbmLaptop.PanelClosed` return flow of the standalone window.

## Step 6 result: `windowTbm` is retired (2026-12-06, built, untested in game)
- Deleted: the `windowTbm` window and its `tbmWindow` window group; `XUiC_TbmWindow.Open`, `OpenCarrier`, the `pending*` hand-over, `hosted`, and its `OnOpen` and `OnClose`; `WindowHost`, `IPanelHost.ManagesPanel` and `ListIdOffset` (the row ids are the template's 7 and 9); the laptop's `PanelClosed`, `ReturnHere` and `Tick` (nothing ever set `ReturnHere`).
- Console blocks: every console is a shaft digger (the block registers itself on add and load), so the terminal needs no console mode; I built one by mistake and removed it. On a remote client the digger registry is empty, so PROGRAM says the digger is not known there (the open remote-client item). The P key and the map's project view close the terminal instead of the old window. `XUiC_TbmWindow` still carries the carrier-id-0 and `consolePos` case (dead now), left for a later cleanup.
- Kept: `TbmPanelBase.Find` still searches ancestors (the carrier settings page sits outside the panel in both hosts).

## Risks and unknowns
- **XUi sharing (step 1)** decides how much DRY is possible in XML.
- **Behaviour regressions** in a 1900-line controller; the user play-tests each slice, so steps 3–5 each ship as a slice, not one big change.
- **The first slice (built 2026-12-05) is not play-tested.** Do not tear it out before the user has seen it; it is the reference for what the panel must do.
- **Network**: remote clients; the terminal must work through the same server paths as the laptop (not verified here).

## Not decided
- Whether the terminal's soft keys do real work or only decorate the bezel.
- Whether a found laptop's first-boot screen belongs to the laptop shell or a shared boot component.
