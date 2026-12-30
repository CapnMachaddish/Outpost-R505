---
name: wg-prototypes
description: Rules and traps for YAML prototypes, prototype IDs, renames, migrations and ship grids. Use when adding, renaming or removing prototypes, vessels or grids, or when the YAML linter fails.
---

# Prototypes

## IDs and renames

- Wolfgate IDs take a `WG` prefix (`WGTractorBeamEmitter`), unless they deliberately override an existing ID or were ported from another fork.
- Renaming an entity ID needs an entry in `Resources/migration.yml`, inside its `WOLFGATE` block.
- Renaming an ID that is saved (profiles, consent rows, loadouts, cvars) needs an entry in `Content.Shared/_WG/Prototypes/WGLegacyPrototypeIds.cs`.
- Nothing new takes a `WF` name, folder or key.

## Writing them

- `abstract` and `parent` only work on a kind whose class implements `IInheritingPrototype`. Entities do; `JobPrototype`, for one, doesn't. Check the class first, and write the fields out when it doesn't.
- Quote a string that contains a colon and a space. Unquoted, the file fails to parse, and nothing says so until something looks for the prototype.
- List an RSI's states before you name one.

## Grids and maps

- Read `Docs/_WG/ArtDirection/README.md` before designing a ship or a map.
- A grid the client loads, such as a vessel's `shuttlePath`, goes in `Resources/SharedMaps/_WG/<Module>` and is named `/SharedMaps/...`. Client builds leave out `Resources/Maps`, while a dev client reads all of `Resources`, so a wrong path only shows in a real build. `VesselGridPathTest` fails a vessel whose grid is anywhere else.
- Stations and points of interest go in `Resources/Maps/_WG/<Module>`.
- A script that writes a map must leave entities with `noRot: true` in their Transform unrotated, or the grid fails to load.
- Map checks give false results on Windows. Read them from the pull request.

## Checking

1. Start a headless server and search its log for `[ERRO]` and `[FATL]`.
2. Run `dotnet run --project Content.YAMLLinter -c Release`. It always crashes in DebugOpt on Windows. Never run it beside a test run, and rebuild DebugOpt after it.
