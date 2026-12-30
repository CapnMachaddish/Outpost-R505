# Wolfgate agent guidelines

Wolfgate is its own project, built from Monolith's code (itself built on Frontier, Delta-V, CE and other layers).
These rules keep each Wolfgate feature in one place and its edits to the rest of the code easy to find.

## Modularity

Wolfgate code is split into modules. A module is one feature (`Traders`, `ShipPa`, `Tether`, ...), and its
PascalCase name is its folder name in every area:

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
| Scripts and generators | `Tools/_WG/<Module>` |
| Design docs | `Docs/_WG/<Module>` |

Every file under a `_WG` folder sits inside a module folder; below it, any sub-structure is fine. A new feature
gets a new module, not files at a `_WG` root.

Namespaces follow the folder (`Content.Server._WG.Traders`). A partial class that extends an existing system
lives in its module folder but keeps that system's namespace.

Content ported from another fork may keep that fork's folder and IDs (`_HL`, `_Common`, `_Floof`, ...).
Database migrations stay in `Content.Server.Database/Migrations` and are named `Wolfgate<Change>`. Symphony
(the hub integration, `*/Symphony` and `*.Symphony.cs`) is the one module outside `_WG`; its paths are listed in
`Tools/_WG/Ci/modules.yml`.

Any edit to a file outside `_WG` is non-modular. In a file under the Starlight License or MPL-2.0 it must be marked
with the module it serves; the marker shows which lines are Wolfgate's. Elsewhere a marker is optional. Starlight
files are the code in `_Starlight`, `_StarLight` and `_FarHorizons` folders; MPL-2.0 files have an `MPL-2.0` SPDX
header or are listed in `Tools/_WG/Ci/mpl-2.0.txt`. `licenses` in `Tools/_WG/Ci/modules.yml` holds the full rule; a
newly ported Starlight or MPL-2.0 folder is added to its `paths`, and a moved MPL-2.0 file keeps its entry under the
new path. A marker takes one of these forms:

- A single line: `// WOLFGATE(Traders): reason` at the end of the line or on the line above. The reason may be
  left out (`// WOLFGATE(Traders)`) only where the module makes it obvious, such as a `using` line; the
  generated docs still list the file. A marker alone on its line also covers the lines below it up to the next
  blank line, such as a ported prototype or a group of Fluent strings.
- A block: `// WOLFGATE(Traders) START: reason` before it and `// WOLFGATE END` after it.
- A small standalone edit that belongs to no module leaves the module out: `// WOLFGATE: reason`. Its reason
  is required.
- The reason is the rest of the marker's line; the generated docs show nothing past it, so keep it to one
  complete clause and put longer notes on the lines below.
- JavaScript uses the `//` forms. YAML, Fluent, Python and TOML use `#` (`# WOLFGATE(Traders) START: reason` /
  `# WOLFGATE END`). XAML and XML use `<!-- WOLFGATE(Traders): reason -->` and
  `<!-- WOLFGATE(Traders) START: reason -->` / `<!-- WOLFGATE END -->`.
- Added `using` lines count as edits and get `// WOLFGATE(<Module>)`.
- Fluent and `.gitignore` only treat `#` as a comment at the start of a line, so never put a marker at the end
  of a line there. The same goes for YAML block scalars (`|`, `>`).
- A comment can't go inside an XML tag, so an added attribute or `xmlns` on a tag is named in the nearest marker
  instead.
- Guidebook pages (`Resources/ServerInfo`) are Markdown (`.md`, `Docs/_WG/Guidebook/page-format.md`). A converted
  upstream page needs no marker: `Tools/_WG/Ci/modules.yml` lists them under `unmarked`. Inside a page, and in an
  `.xml` page not yet converted, the parser only skips a comment that sits directly before content, so put a marker
  at the start of the line it marks; for the first line of a page, put it on a line of its own at the top (before
  `<Document>` in an `.xml` page). Convert new `.xml` pages from upstream with
  `python Tools/_WG/Guidebook/pages_md.py --all`.
- Files that can't hold comments (JSON, images, audio, rich-text `.txt` such as `Resources/ServerInfo/Rules.txt`)
  and map files (the mapper rewrites them) take no marker. A Starlight or MPL-2.0 one is listed under `unmarked` in
  `Tools/_WG/Ci/modules.yml` instead (see below); for other files an entry is optional. Generated EF migration and
  snapshot files and `Resources/Changelog` are exempt entirely.

Keep a feature's code in its module. Prefer, in order: a new `_WG` system that subscribes to existing events, a
partial class in `_WG`, then a marked edit. In a Starlight or MPL-2.0 file `--pr-check` counts every changed line as
an edit: a reformat goes inside a marked block, and a pull request that only deletes lines from such a file needs a
marker somewhere in that file.

## Documenting changes

Each module has a `README.md` in `Content.Server/_WG/<Module>/`, or in `Content.Shared/_WG/<Module>/` or
`Content.Client/_WG/<Module>/` if it has no server code, or in `Docs/_WG/<Module>/` if it has no C# at all.
Write its overview by hand: what the module does, how players or admins use it and its main entry points, in a
few lines. Longer design notes can follow.

The rest is generated by `python Tools/_WG/Ci/modules.py --write`, from the module folders and the tagged markers:

- In each module README, the sections between the `WOLFGATE-GENERATED` comments: every file in the module, and
  every file outside `_WG` it edits with a marker or an `unmarked` entry, with the reasons.
- `Docs/_WG/NONMODULAR.md`: every standalone edit (untagged markers), with its reasons.

Only Starlight and MPL-2.0 files must mark every edit, so for other files the lists hold the marked edits only.

Never edit generated sections by hand; fix the markers or folders and regenerate. Files that can't hold a
marker are listed under `unmarked` in `Tools/_WG/Ci/modules.yml` (path, module or none, reason), and the
generator adds them to the right list.

Run `--write` after any change that adds, moves or removes a `_WG` file or a marker, and commit the result. CI
runs `--check`, which fails when the generated docs are stale, a marker names an unknown module, `START`/`END`
don't pair, a standalone marker has no reason, a `_WG` file sits outside a module folder or a module has no
README or still has the TODO overview, or a `licenses` path in `modules.yml` matches no file; and
`--pr-check origin/<base>`, which fails when a pull request adds or changes lines in a Starlight or MPL-2.0 file that
no marker covers, or changes such a file that can't hold one and has no `unmarked` entry. A marker elsewhere in the
file doesn't cover a new edit, and lines that match the `fork_point` commit in `modules.yml` need none, such as a
file put back as it was. It prints the marker to add, or an `unmarked` entry with `TODO` for the module and reason;
`--check` fails until both are filled in. `python Tools/_WG/Ci/test_modules.py` tests `--pr-check`.

## Before building

- Check whether the feature already exists in Space Station 14 itself or any fork layer (`_NF`, `_Mono`, `_DV`,
  `_CE`, `_Goobstation`, ...). Grep verbs, commands, components and loc strings. Report what exists and how it
  differs before building anything new.
- When porting from another fork, check that the systems and components it depends on exist here. HardLight
  in particular has renames and systems Wolfgate lacks.

## Saving between rounds

Read `Docs/_WG/Persistence/README.md` before a feature saves anything that outlives a round. The short form:

- Whatever has a value for a player has to be part of the panel's round rollback before it is merged: it was paid for, earned,
  can be sold or spent, or would be asked back from staff.
- Prefer storage that is already covered: an entry in the character's `augments`, or a flag, item or component through
  `PersistentProfileSystem`.
- A new table, or a new column of `profile` or `preference`, fails `RollbackCoverageTest` until it is listed as rolled back
  or as left alone. Rolled back needs a panel change (SSymphony) as well. If you can't make that change, say so to the owner
  and don't list it as rolled back.
- Move money only through the bank and company systems. A transfer needs a ledger row on both sides, else a rollback doubles it.
- State it in the module README and in the PR, in a line that starts with "Rollback:".

## Licensing and ports

Wolfgate as a whole is AGPL-3.0. `LEGAL.md` and the README's License section list the parts under MIT, MPL-2.0,
the Starlight License and others. `Docs/_WG/Contributing/AI_POLICY.md` applies to every port.

- Before porting, read each source file's license: its SPDX header, else the source repository's `REUSE.toml`,
  `LEGAL.md` or README, including any cutoff commit where that fork changed license. Report what you found.
- Code under MIT, MPL-2.0, AGPL-3.0, GPL-3.0 or GPL-2.0-or-later, or the Starlight License, can come in. Code under
  GPL-2.0-only, a non-commercial or custom license, or no stated license can't. Stop and ask the owner.
- Assets under CC0, CC-BY or CC-BY-SA can come in. A CC-BY-NC-SA asset has to be removed for any commercial use, so
  name each one in the PR.
- Credit every port in its module README: the source PR or commit, its author, and the license of its code and its
  assets. MIT code keeps its original copyright line there, and Starlight code names the Starlight project. Give
  the port commit a `Co-authored-by:` trailer for each original author, using their GitHub noreply address.
- Keep each asset's `license` and `copyright` in its `meta.json` or `attributions.yml`. Name the original author
  and source, not Wolfgate.
- Never remove or change an existing SPDX header or copyright line.
- MPL-2.0 is per file. A marked edit to an MPL-2.0 file is MPL-2.0 too. Don't move MPL code into `_WG` or into a
  file under another license. Don't paste AGPL code into an MIT or MPL-2.0 file; put it in a `_WG` system instead.
- `_WG` files take no license header. They are AGPL-3.0 unless their module README says otherwise. `MARKERS.md` is
  Frontier's convention and doesn't apply here.

## Code style

- Comments are short and precise: a one-line `/// <summary>` on types, public members and non-trivial methods;
  a brief `//` only where the intent isn't obvious. No narrative or restating comments.
- Dependencies: `[Dependency] private X _x = default!;`, without `readonly`, in a `partial` class.
- Every player-facing string goes through Fluent in `Resources/Locale/en-US/_WG`. No hard-coded text.
- Title Case for anything a player clicks or reads as a name: verbs and their categories, action and alert names,
  buttons, tabs, window titles, section headers, option, trait and dropdown names ("Point at Location"). Popups,
  tooltips, examine lines, placeholders and prompts are sentences, and item names stay lower case. A string used both
  as a menu entry and inside a sentence gets a `.menu` attribute for the entry. The full rule is "Player-facing text"
  in `Wolfgate Guidelines.md`.
- Generic or simple UI icons come from the shared Font Awesome Free set (module `FontAwesome`), not new sprites:
  `WGFontAwesome.Label(name)` for a font glyph, or where a texture is needed the PNGs in
  `Resources/Textures/_WG/FontAwesome/<Style>` (`WGFontAwesome.Sprite`/`Texture`, or
  `/Textures/_WG/FontAwesome/Solid/<name>.svg.192dpi.png` in YAML). Add a missing texture to `TEXTURES` in
  `Tools/_WG/FontAwesome/font_awesome.py`. Never add another copy of Font Awesome; the module README has the details.
- Wolfgate prototype IDs take a `WG` prefix (`WGTractorBeamEmitter`), unless they deliberately override an
  existing ID or were ported from another fork. Renaming an entity ID needs a `Resources/migration.yml` entry
  (inside its `WOLFGATE` block). Renaming an ID that is saved (profiles, consent rows, loadouts, cvars) needs an
  entry in `Content.Shared/_WG/Prototypes/WGLegacyPrototypeIds.cs`.
- `Content.Server/_WG/SafetyDepositBox` and `Content.Client/_WG/SafetyDepositBox` are the reference for tone and
  density.
- A button whose action can't be undone is a `WGWarnButton` with a short label and the consequence in `Warning`,
  not a `ConfirmButton` with long `ConfirmationText` ("Buttons that can't be undone" in `Wolfgate Guidelines.md`).

## Art direction

Read `Docs/_WG/ArtDirection/README.md` before designing a window, a sprite, a ship or a map. It holds Aphelion's Global Art
and Style Guidance: old-era cassette futurism as the base, new-era cyberpunk fitted on top. Windows take their colours,
fonts and textures from the active `WolfgateSkin`, never from hex values of their own, and work in both skins.

## Engine traps

- Don't edit `RobustToolbox` from a content branch. It is the Lupine submodule (`Docs/_WG/Engine`): engine changes are
  server-only patches on its `wolfgate/v299` branch, filed in the engine docket first, and the gitlink moves with a PR.
- Client and Shared code is checked against `RobustToolbox/Robust.Shared/ContentPack/Sandbox.yml` at client
  load, and the compiler won't catch a violation. Not allowed: `BinaryWriter`, `EndOfStreamException`,
  `ConditionalWeakTable`, `System.Diagnostics.Process`, a collection expression assigned to a `List<T>`, and
  `string += char`. Put these in Server, or use `new List<T> { ... }` and `StringBuilder`.
- Only one system may subscribe a given (component, event) pair. Before subscribing to an existing component's
  event, grep for an existing subscription; a duplicate compiles and then crashes the server at startup.
- `DefaultWindow` subclasses must not name controls `CloseButton`, `ContentsContainer`, `TitleLabel` or
  `WindowHeader`.
- Client builds leave out `Resources/Maps` (`ClientIgnoredResources` in `Robust.Packaging`), while a dev client
  reads all of `Resources`. A grid the client loads, such as a vessel grid for the ship previewer, goes in
  `Resources/SharedMaps` (`/SharedMaps/...`); `VesselGridPathTest` fails a vessel whose grid is anywhere else.
- Files are LF in git but CRLF in a Windows working tree; keep each file's existing line endings. Don't write a
  doubled carriage return (`\r\r\n`); Fluent rejects the file and git treats it as binary.

## Verifying

`Docs/_WG/DevCycle/README.md` maps the cycle from worktree to merge: what to run for which change, what each workflow
checks and what a push costs.

- Build the affected projects. Say so plainly if you didn't.
- A new compiler or analyzer warning in a Wolfgate file fails CI (`Tools/_WG/Ci/build_warnings.py`). Fix it. Record it only
  if the engine made a type obsolete that upstream's own code still needs.
- Prototype changes: start a headless server and grep its log for `[ERRO]`/`[FATL]`, then run
  `dotnet run --project Content.YAMLLinter -c Release`. The linter always crashes in DebugOpt on Windows.
- Logic: add an NUnit test under `Content.IntegrationTests/Tests/_WG` (or `Content.Tests/_WG` for pure logic
  with no server). Never use `PoolSettings { Destructive =
  true }`; each one permanently costs CI about 1.9 GB and the runner is near its limit.
- Write the test by `Docs/_WG/Testing/WRITING_TESTS.md`: wait for a condition and not for a number of ticks, switch
  off or pin whatever else acts on the scene, give living mobs a map with air, assert on what the test made, and put
  presets and prototypes changed in place back in `finally`.
- Run tests with `Tools/_WG/Testing/test.ps1`: `-Changed` for the tests of the modules the branch touches,
  `-Test <Fixture>` for one fixture in about 30 s, no arguments for the whole suite. It builds once, then runs from
  `bin/` with server GC and as many workers as the machine holds; plain `dotnet test` takes 3 times as long. Its
  README in `Docs/_WG/Testing` has the measurements.
- Client or Shared changes: start a real client and grep its log for `Sandbox violation`. Integration tests
  don't run the sandbox check.
- A change a player can see: try it in a real client with `python Tools/_WG/Harness/harness.py` and look at the
  pictures. `Docs/_WG/Harness/README.md` has the commands and worked scenes.
- Before every push, run `python Tools/_WG/DevCycle/preflight.py`. It runs the module, marker and line-ending checks
  on the work as it stands, committed or not, and lists the workflows the push starts.
- Report failures with their output. Don't call something working unless you ran it.

## Git and PRs

- Never commit to `main`. Work on a branch and open a PR against `VanguardControl/Wolfgate`. Pass
  `--repo VanguardControl/Wolfgate` to `gh`, so a clone with another fork's remote can't send it elsewhere.
- Push finished work, in batches. Each push to a ready PR against `main` runs every workflow its paths match, about
  160 runner-minutes for a C# change, and every open PR shares the organization's 20 runner jobs. Keep a PR a draft
  while more pushes are coming: the build, tests, linter and packaging start when it is marked ready.
- Build & Test Debug and Test Packaging run only for a PR whose base is `main`, `staging` or `stable`. A PR stacked
  on another branch gets the YAML Linter and the other lints, with no tests and no packaging. Retargeting it to
  `main` starts no run either; push a commit to start one. Tests Ran fails on it until then.
- Fill in `.github/PULL_REQUEST_TEMPLATE.md`, including a `:cl:` changelog for player-facing changes.
- Read CI results from the PR's checks, not from local re-runs. `python Tools/_WG/DevCycle/ci_failures.py <pr>`
  prints the failed tests and whether `main` fails them the same way. A failure `main` has with the same message is
  not the PR's: leave the test alone and don't push for another run. Several lints and map tests give false results
  on Windows.
- The Wolfgate prefix moved from `WF` to `WG`. A branch cut before the move copies
  `Tools/_WG/Prototypes/wg_prefix_rename.py` from `main`, runs it, commits the result and then merges `main`.
  Nothing new takes a `WF` name, folder or key.
