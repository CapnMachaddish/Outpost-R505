# Wolfgate agent guidelines

Wolfgate is its own project, built from Monolith's code (itself built on Frontier, Delta-V, CE and other layers). It is a
Space Station 14 server: C# on the Robust Toolbox engine, YAML prototypes and Fluent strings.

This file holds what nearly every task needs. Load the skill for your task before you start on it.

## Skills

They are in `.agents/skills/<name>/SKILL.md`. If your tool doesn't load skills by itself, open the file.

| If you are | Use |
|---|---|
| Adding a module, or editing any file outside `_WG` | `wg-modules` |
| Bringing in code or assets from another project, or rebuilding its feature | `wg-port` |
| Adding or renaming prototypes, vessels or grids | `wg-prototypes` |
| Changing anything a player sees, reads or clicks | `wg-ui` |
| Saving anything between rounds, or moving money | `wg-persistence` |
| Writing or running tests, or trying a change in the game | `wg-testing` |
| Pushing, opening or reviewing a pull request, or reading CI | `wg-pull-request` |

## Before building

- Check whether the feature already exists: `python Tools/_WG/Ci/modules.py --find <words>`. Then grep verbs, commands,
  components and loc strings in Space Station 14's own code and every fork layer (`_NF`, `_Mono`, `_DV`, `_CE`,
  `_Goobstation`, ...). Report what exists and how it differs before building anything new.
- Don't port anything from Starlight, code or assets, directly or through another fork.

## Where files go

Wolfgate code is split into modules. A module is one feature (`Traders`, `ShipPa`, `Tether`, ...), and its PascalCase name
is its folder name in every area. A new feature gets a new module, never files at a `_WG` root.

| Area | Module folder |
|---|---|
| C# | `Content.Client/_WG/<Module>`, `Content.Server/_WG/<Module>`, `Content.Shared/_WG/<Module>` |
| Tests | `Content.IntegrationTests/Tests/_WG/<Module>`, `Content.Tests/_WG/<Module>` |
| Prototypes | `Resources/Prototypes/_WG/<Module>` |
| Localization | `Resources/Locale/en-US/_WG/<Module>` |
| Textures, audio | `Resources/Textures/_WG/<Module>`, `Resources/Audio/_WG/<Module>` |
| Fonts | `Resources/Fonts/_WG/<Module>` |
| Ship grids (a vessel's `shuttlePath`) | `Resources/SharedMaps/_WG/<Module>` |
| Other maps (stations, POIs) | `Resources/Maps/_WG/<Module>` |
| Guidebook pages | `Resources/ServerInfo/_WG/<Module>` |
| Data clients download on demand, not shipped | `Resources/GameData/_WG/<Module>` |
| Server config presets (`config.presets`) | `Resources/ConfigPresets/_WG/<Module>` |
| Scripts and generators | `Tools/_WG/<Module>` |
| Design docs | `Docs/_WG/<Module>` |

- Keep a feature's code in its module. Prefer, in order: a new `_WG` system that subscribes to existing events, a partial
  class in `_WG`, then an edit to the upstream file.
- An edit to a file under the Starlight License or MPL-2.0 needs a marker, `// WOLFGATE(<Module>): reason`. `wg-modules`
  says which files those are and has every form.
- Each module has a `README.md` with an overview written by hand. After adding, moving or removing a `_WG` file or a
  marker, run `python Tools/_WG/Ci/modules.py --write` and commit the result.

## Code style

- Comments are short and precise: a one-line `/// <summary>` on types, public members and non-trivial methods; a brief `//`
  only where the intent isn't obvious. No narrative or restating comments.
- Dependencies: `[Dependency] private X _x = default!;`, without `readonly`, in a `partial` class.
- Every player-facing string goes through Fluent in `Resources/Locale/en-US/_WG`. No hard-coded text.
- Wolfgate prototype IDs take a `WG` prefix (`WGTractorBeamEmitter`). `wg-prototypes` has the exceptions.
- `Content.Server/_WG/SafetyDepositBox` and `Content.Client/_WG/SafetyDepositBox` are the reference for tone and density.
- The rest, with examples, is in section 5 of `Wolfgate Guidelines.md`.

## What AI doesn't write

`Docs/_WG/Contributing/AI_POLICY.md` is the full policy.

- A person writes descriptions, lore, books, guidebook pages, dialogue, radio chatter, announcements, and the names of
  characters, places and factions. You may draft these for a person to rewrite. List every draft or placeholder in the
  pull request. Titles, labels, plain item names and short working messages are fine.
- A person makes sprites, music and voice lines. Recolors of art a person made and basic effects are fine, and so are
  extremely simple icons that Font Awesome doesn't have.

## Traps

- Don't edit `RobustToolbox`. It is the Lupine submodule: engine changes are server-only patches on its own branch, filed
  in the engine docket first (`Docs/_WG/Engine/README.md`), and the gitlink moves with a pull request. Never stage it otherwise.
- Client and Shared code is checked against `RobustToolbox/Robust.Shared/ContentPack/Sandbox.yml` at client load, and the
  compiler won't catch a violation. Not allowed: `BinaryWriter`, `EndOfStreamException`, `ConditionalWeakTable`,
  `System.Diagnostics.Process`, a collection expression assigned to a `List<T>`, and `string += char`. Put these in
  Server, or use `new List<T> { ... }` and `StringBuilder`.
- Only one system may subscribe a given (component, event) pair. Grep for an existing subscription first: a duplicate
  compiles and then crashes the server at startup.
- Files are LF in git but CRLF in a Windows working tree. Keep each file's line endings. Don't write a doubled carriage
  return (`\r\r\n`): Fluent rejects the file and git treats it as binary.

## Verifying

- Build the affected projects, and say so plainly if you didn't.
- A new compiler or analyzer warning in a Wolfgate file fails CI. Fix it.
- Logic gets a test. Run the touched modules' tests with `Tools/_WG/Testing/test.ps1 -Changed`.
- Prototypes: start a headless server and search its log for `[ERRO]` and `[FATL]`, then run
  `dotnet run --project Content.YAMLLinter -c Release`.
- Client or Shared code: start a real client and search its log for `Sandbox violation`.
- Report failures with their output. Don't call something working unless you ran it.

## Git

- Never commit to `main`. Work on a branch and open a pull request against `VanguardControl/Wolfgate`. Pass
  `--repo VanguardControl/Wolfgate` to `gh`.
- Keep a pull request under 100 changed files, or CodeRabbit won't review it.
- Before every push, run `python Tools/_WG/DevCycle/preflight.py`, or install the hook that does it:
  `python BuildChecker/git_helper.py --pre-push`.
- A person reads a change before it merges. Agents never approve one, and merge only when a maintainer asks.

## Changing this guidance

Put a new rule in the skill it belongs to. It goes here only if nearly every task needs it. `Docs/_WG/Agents/README.md` says how.
