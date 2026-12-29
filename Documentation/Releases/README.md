# Releases

Patch notes, one file per version. `Scripts/package.ps1` puts them all, newest first, into the zip as `TunnelBoringMod-PatchNotes.md`, and stops if the version being packaged has no file here.

| Version | Date | Notes |
|---|---|---|
| [0.3.0](0.3.0.md) | 2026-12-29 | Party and ally sharing, pick-up keeps storage, smoother runways and roads |
| [0.2.2](0.2.2.md) | 2026-12-29 | Fixes from the first two-player session |
| [0.2.0](0.2.0.md) | 2026-12-28 | First versioned release: multiplayer and dedicated server |

0.1.0 and 0.2.1 were packaged as local zips and not published; what was in 0.2.1 went out in 0.2.2.

## While working
Add a line to [Unreleased.md](Unreleased.md) with each change a player would notice. Write what the player sees, not how it was built (that belongs in the Roadmap), and say what has not been play-tested.

## Version numbers
`major.minor.patch`, the same for all four mods. Before 1.0: **minor** for new features or a change that needs server and players to update together for new behaviour; **patch** for fixes only.

## Making a release (by hand until there is a pipeline)
1. Rename `Unreleased.md` to `<version>.md`, start a new empty `Unreleased.md`, add the row above.
2. Set `<Version>` in the four `.csproj` files and `Version value` in the four `ModInfo.xml` files.
3. `dotnet test Fieldbook.Tests`, `pwsh Scripts/run-selftest.ps1 -Build`, `pwsh Scripts/package.ps1`.
4. Commit, push, then `gh release create v<version> dist/TunnelBoringMod-<version>.zip --notes-file Documentation/Releases/<version>.md`.
