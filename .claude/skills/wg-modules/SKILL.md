---
name: wg-modules
description: Wolfgate's module, marker and module README rules. Use when adding a module, moving files, editing any file outside a _WG folder, or when modules.py or the Wolfgate Modules check fails.
---

# Modules, markers and module docs

## Where files go

- A module is one feature. Its PascalCase name is its folder name in every area listed in `AGENTS.md`. Any sub-structure below that folder is fine.
- Namespaces follow the folder (`Content.Server._WG.Traders`). A partial class that extends an existing system lives in its module folder but keeps that system's namespace.
- Content ported from another fork may keep that fork's folder and IDs (`_HL`, `_Common`, `_Floof`, ...).
- Database migrations stay in `Content.Server.Database/Migrations` and are named `Wolfgate<Change>`.
- Symphony, the hub integration (`*/Symphony` and `*.Symphony.cs`), is the one module outside `_WG`. Its paths are listed in `Tools/_WG/Ci/modules.yml`.

Keep a feature's code in its module. Prefer, in order: a new `_WG` system that subscribes to existing events, a partial class in `_WG`, then an edit to the upstream file.

## Which edits need a marker

An edit outside `_WG` needs a marker only in a file under the Starlight License or MPL-2.0. It shows which lines are Wolfgate's. Elsewhere it is optional.

- Starlight: the code in `_Starlight`, `_StarLight` and `_FarHorizons` folders.
- MPL-2.0: files with an `MPL-2.0` SPDX header, or listed in `Tools/_WG/Ci/mpl-2.0.txt`.
- `licenses` in `Tools/_WG/Ci/modules.yml` holds the full rule. A newly ported MPL-2.0 folder is added to its `paths`. A moved MPL-2.0 file keeps its entry under the new path.
- In these files every changed line counts as an edit. A reformat goes inside a marked block. A pull request that only deletes lines needs a marker somewhere in that file. A marker elsewhere in the file doesn't cover a new edit.
- Lines that match the `fork_point` commit in `modules.yml` need none, such as a file put back as it was.

## Marker forms

- One line: `// WOLFGATE(Traders): reason`, at the end of the line or on the line above. Leave the reason out only where the module makes it obvious, such as a `using` line: `// WOLFGATE(Traders)`.
- A marker alone on its line also covers the lines below it up to the next blank line, such as a ported prototype or a group of Fluent strings.
- A block: `// WOLFGATE(Traders) START: reason` before it, `// WOLFGATE END` after it.
- A small edit that belongs to no module leaves the module out, and its reason is required: `// WOLFGATE: reason`.
- The reason is the rest of the marker's line. The generated docs show nothing past it, so make it one complete clause and put longer notes on the lines below.
- An added `using` line counts as an edit.

| File | Comment |
|---|---|
| C#, JavaScript | `//` |
| YAML, Fluent, Python, TOML | `#`, as in `# WOLFGATE(Traders) START: reason` and `# WOLFGATE END` |
| XAML, XML | `<!-- WOLFGATE(Traders): reason -->`, with `START` and `<!-- WOLFGATE END -->` for a block |

- Fluent and `.gitignore` treat `#` as a comment only at the start of a line, and a YAML block scalar (`|`, `>`) treats it as text. Never put a marker at the end of a line there.
- A comment can't go inside an XML tag. Name an added attribute or `xmlns` in the nearest marker instead.
- Guidebook pages (`Resources/ServerInfo`) are Markdown. Put a marker at the start of the line it marks. For the first line of a page, put it on a line of its own at the top, before `<Document>` in an `.xml` page. A converted upstream page needs none. Convert a new upstream `.xml` page with `python Tools/_WG/Guidebook/pages_md.py --all`.

## Files that can't hold a marker

JSON, images, audio, rich-text `.txt` such as `Resources/ServerInfo/Rules.txt`, and map files, which the mapper rewrites. A Starlight or MPL-2.0 one is listed under `unmarked` in `Tools/_WG/Ci/modules.yml` with its path, module (or none) and reason. For other files an entry is optional.

Generated EF migration and snapshot files and `Resources/Changelog` are exempt.

## Module READMEs

Each module has one, in the first of these that applies: `Content.Server/_WG/<Module>/`, `Content.Shared/_WG/<Module>/`, `Content.Client/_WG/<Module>/`, or `Docs/_WG/<Module>/` when it has no C#.

- Write the overview by hand, in a few lines: what it does, how players or admins use it, its main entry points. Longer design notes can follow.
- Make the first sentence say what the module is. `modules.py --find` shows it to everyone who looks for the feature.
- `python Tools/_WG/Ci/modules.py --write` generates the rest: the file lists between the `WOLFGATE-GENERATED` comments, and `Docs/_WG/NONMODULAR.md`. Never edit those by hand. Fix the marker or the folder and run it again.
- Run `--write` after adding, moving or removing a `_WG` file or a marker, and commit the result.

## When the check fails

`--check` fails on stale docs, an unknown module name, an unpaired `START` or `END`, a standalone marker with no reason, a `_WG` file outside a module folder, a missing README or one with the TODO overview, and a `licenses` path that matches no file.

`--pr-check origin/<base>` fails when a changed line in a licensed file has no marker, or when such a file can't hold one and has no `unmarked` entry. It prints the marker or entry to add. Fill in any `TODO` it leaves.
