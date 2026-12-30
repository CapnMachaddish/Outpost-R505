# Wolfgate Guidelines

Wolfgate is its own project, built from Monolith's code. These rules keep each feature in one place, so you can find everything it adds or changes.

New here? SS14 is built as an [entity component system](https://en.wikipedia.org/wiki/Entity_component_system): entities are bare IDs, components hold their data, and systems hold the code. Most of the codebase makes more sense once that clicks. If you want to build with an AI agent, start with [Getting Started With AI](Docs/_WG/Contributing/GETTING_STARTED_WITH_AI.md).

## 1. Put your stuff in `_WG`

Every feature is a module with a [PascalCase](https://en.wikipedia.org/wiki/Camel_case) name (`Traders`, `ShipPa`, `Tether`). The module name is the folder name everywhere:

| What | Where |
|---|---|
| C# | `Content.Client/_WG/<Module>`, `Content.Server/_WG/<Module>`, `Content.Shared/_WG/<Module>` |
| Tests | `Content.IntegrationTests/Tests/_WG/<Module>` |
| Prototypes | `Resources/Prototypes/_WG/<Module>` |
| Locale | `Resources/Locale/en-US/_WG/<Module>` |
| Sprites, audio | `Resources/Textures/_WG/<Module>`, `Resources/Audio/_WG/<Module>` |
| Fonts | `Resources/Fonts/_WG/<Module>` |
| Ship grids | `Resources/SharedMaps/_WG/<Module>` |
| Other maps | `Resources/Maps/_WG/<Module>` |
| Guidebook | `Resources/ServerInfo/_WG/<Module>` |

- New feature, new module. No loose files sitting directly in a `_WG` folder.
- Namespaces follow the folder (`Content.Server._WG.Traders`).
- Stuff ported from another fork can keep that fork's folder (`_HL`, `_Floof`, ...).

## 2. Mark your edits to Starlight and MPL-2.0 files

Files under the Starlight License or MPL-2.0 need a marker on every edit, naming the module it's for. It shows which lines are ours. Everywhere else a marker is optional.

Starlight files are the code in `_Starlight`, `_StarLight` and `_FarHorizons` folders. MPL-2.0 files have an `MPL-2.0` SPDX header or are listed in `Tools/_WG/Ci/mpl-2.0.txt`. The full rule is `licenses` in `Tools/_WG/Ci/modules.yml`.

One line:

```cs
using Content.Shared._WG.Traders; // WOLFGATE(Traders)
DoTheThing(); // WOLFGATE(Traders): traders need this to fire early
```

A block:

```cs
// WOLFGATE(Traders) START: skip the price check for trader vendors
...
// WOLFGATE END
```

- Small edit that belongs to no module: `// WOLFGATE: reason`. The reason is required here.
- YAML, Fluent, Python use `#`. XAML and XML use `<!-- WOLFGATE(Traders): reason -->`.
- In Fluent files put the marker on its own line, never at the end of one.
- A Starlight or MPL-2.0 file that can't hold a comment (JSON, sprites, audio, maps) gets listed under `unmarked` in
  `Tools/_WG/Ci/modules.yml` instead.

Keep a feature's code in its module. Try these in order:

1. A new `_WG` system that subscribes to existing events
2. A partial class in `_WG`
3. A marked edit

In a Starlight or MPL-2.0 file every changed line needs a marker, reformatted lines included. If you only delete lines from one, leave a marker in it.

## 3. Give your module a README

Each module has a `README.md` in `Content.Server/_WG/<Module>/` (or Shared, Client, or `Docs/_WG/<Module>/` if
there's no server code). Write a few lines by hand: what it does and how players or admins use it.

This is all you need before running the script:

```md
# TractorBeam

Ship-mounted tractor beams. A gunner aims the emitter from the gunnery console and holds fire to pull loose
objects or small grids towards the ship. Needs power and overheats if held too long.

Entry points: `TractorBeamSystem` handles the pull, `WGTractorBeamEmitter` is the emitter you map onto ships.
```

The title is the module name, then a short overview and the main entry points. Longer design notes can go
under that if you want. If you skip the README completely the script makes one with a `TODO` overview, and CI
fails until you replace it.

### The autogenerator

You don't write the rest. The script adds its part to the bottom of your README. The autogenerator reads the module folders and your markers and fills in:

- The file lists in each module README (between the `WOLFGATE-GENERATED` comments): every file in the module
  and every file outside `_WG` it edits with a marker, with the reasons from your markers.
- `Docs/_WG/NONMODULAR.md`: every standalone `// WOLFGATE: reason` edit.

An unmarked edit to any other file isn't listed.

Run it after adding, moving or removing files or markers, and commit the result:

```bash
python Tools/_WG/Ci/modules.py --write
```

Never edit the generated parts by hand. If they're wrong, fix the marker or the folder and run it again.

To see what CI will complain about before you push:

```bash
python Tools/_WG/Ci/modules.py --check
```

CI fails if the docs are stale or an edit to a Starlight or MPL-2.0 file has no marker, and it prints the marker to add.

## 4. Check it doesn't already exist

Before building something, look for it: `python Tools/_WG/Ci/modules.py --find tractor beam` lists our modules that match. Then grep. Space Station 14 itself or one of the fork layers (`_NF`, `_Mono`, `_DV`, `_CE`, `_Goobstation`) might already have it. If you're porting from another fork, check the systems it depends on exist here too. HardLight especially has renames that will bite you.

Porting also means checking the license. Code under MIT, MPL-2.0, AGPL, GPL-3.0 or GPL-2.0-or-later is fine. Code under GPL-2.0-only, a non-commercial license or no license at all isn't, so ask first. Name the original author, the source PR and the license in the module README, keep each asset's `license` and `copyright` in its `meta.json`, and add a `Co-authored-by:` line for the original author. Never strip an existing SPDX header or copyright line. The full list is in [`wg-port`](.agents/skills/wg-port/SKILL.md).

**Don't port anything from Starlight,** code or sprites, directly or through another fork. What's already here can stay, and edits to it still need markers (section 2).

## 5. Code style

- No license headers in `_WG` files. They're AGPL-3.0 unless their module README says otherwise.
- Short comments. A one line `/// <summary>` on types and public stuff, and a `//` only where it isn't obvious.
- `[Dependency] private X _x = default!;` with no `readonly`. The engine fills the field in for you ([dependency injection](https://en.wikipedia.org/wiki/Dependency_injection)).
- No hard-coded player text. Everything goes through Fluent in `Resources/Locale/en-US/_WG`.
- Prototype IDs start with `WG` (`WGTractorBeamEmitter`), unless you're overriding an existing ID or porting.
- Renaming an entity ID needs a `Resources/migration.yml` entry.
- `Content.Server/_WG/SafetyDepositBox` is a good example to copy from.

### Player-facing text

How a string is capitalized depends on what it is. If the terms are new, see [letter case](https://en.wikipedia.org/wiki/Letter_case).

- Title Case for anything you click or read as a name: buttons, menu entries, tabs, window titles, section headers, option names and dropdown values. "Show FPS Counter", "Save & Apply", "Report a Bug / Suggest".
- In Title Case, these short words stay lower case unless they come first or last: a, an, the, and, or, nor, but, of, to, in, on, at, as, by, for, from, into, onto, per, via, with. "Point at Location", "Turn in Place (Hold)".
- Sentences for everything else: tooltips, help lines, warnings, prompts ("Press a key..."), placeholders and popups.
- A clause that explains a label stays a sentence, in brackets or after a colon: "Prefer Integer Scaling (might cause black bars/clipping)". A short tag in brackets takes Title Case: "Swap Hands (Next)".
- Counts and readouts stay lower case after the number: "3 selected", "12 pages".
- Acronyms keep their case: FPS, OOC, LOOC, HUD, PDA, AHelp.
- No full stop at the end of a button, label or dropdown value.

### Buttons that can't be undone

Use `WGWarnButton` (`Content.Client/_WG/UserInterface/Controls`) for a button whose action can't be taken back, such
as resigning, denying an application or deleting something. The first press shakes it, turns it red and opens a
popup under it with the warning. The second press does it.

- Keep the label short, the same words it would have without a warning: "Deny", "Stop Being a Mentor".
- Put the consequence in `Warning`, as a sentence: "They'll see your reason and can't apply again for 30 days."
  The popup adds "Press again to confirm." under it, so don't write that yourself.
- Don't use `ConfirmButton` with a long `ConfirmationText`. It swaps the label for the warning, which then runs out
  of the button.

### Icons

Need a generic or simple icon, like a close button, a gear, a lock, an arrow or a channel mark? Use the shared Font Awesome Free set before you draw or import a sprite. It's the `FontAwesome` module, and `Content.Client/_WG/FontAwesome/README.md` has the details.

- In C#, `WGFontAwesome.Label("gear")` gives you a label showing any icon in Font Awesome Free. Look up names at fontawesome.com/search, free icons only.
- Where you need a texture or a `SpriteSpecifier` (a prototype field, a `TextureRect`), use the rendered PNGs: `WGFontAwesome.Sprite("gear")` in C#, `/Textures/_WG/FontAwesome/Solid/gear.svg.192dpi.png` in YAML. If yours isn't rendered yet, add its name to `TEXTURES` in `Tools/_WG/FontAwesome/font_awesome.py` and run the steps at the top of that file.
- Don't add another copy of Font Awesome, whether as a font, SVGs or an RSI.

### Art and look

[Art Direction](Docs/_WG/ArtDirection/README.md) says what Wolfgate should look like: old cassette-futurist equipment with
new technology fitted on top. Read it before you draw a sprite, map a ship or design a window.

## 6. Things that will bite you

- Never edit `RobustToolbox`. Engine changes get talked about first.
- Client and Shared code is sandboxed and the compiler won't warn you. No `BinaryWriter`, no `System.Diagnostics.Process`, no `List<T> x = [...]`, no `string += char`.
- Only one system can subscribe to a given component + event. A duplicate compiles fine and then crashes the server on startup, so grep first.
- In a `DefaultWindow`, don't name controls `CloseButton`, `ContentsContainer`, `TitleLabel` or `WindowHeader`.
- Ship grids go in `Resources/SharedMaps`, since the client doesn't get `Resources/Maps`.
- Saving something between rounds? Staff have to be able to roll it back. Read [Persistence](Docs/_WG/Persistence/README.md) first. `RollbackCoverageTest` fails on a new table or profile column until it's listed.
- Keep each file's existing line endings.

## 7. Test before you PR

- Build it.
- Prototype changes: start a server and check the log for `[ERRO]`, then run `dotnet run --project Content.YAMLLinter -c Release`.
- Logic: add a test under `Content.IntegrationTests/Tests/_WG`. Never use `Destructive = true` in `PoolSettings`, CI runs out of memory.
- Client or Shared changes: start a real client and check its log for `Sandbox violation`.
- Don't say it works if you didn't run it.

## 8. PRs

- Never commit to `main`. Make a branch and PR against `VanguardControl/Wolfgate`.
- Fill in the PR template, with a `:cl:` changelog if players will notice the change.
- Keep it under 100 changed files, or CodeRabbit won't review it. Split bigger work into parts that each build.
- If you used AI, read the [AI policy](Docs/_WG/Contributing/AI_POLICY.md) first. AI and scripts can make recolors of art a person made, basic effects, and extremely simple icons that Font Awesome doesn't have. A person makes everything else, and touching up AI output doesn't count.
- Trust the PR's CI checks over local runs. Some lints and map tests lie on Windows.
