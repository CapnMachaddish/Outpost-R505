"""
Updates Wolfgate's Font Awesome Free set from the npm package.

`fonts` copies the three webfonts (solid, regular, brands) and the licence into Resources/Fonts/_WG/FontAwesome and
writes icons.txt, the name-to-codepoint map the client helper reads. `page` and `slice` render the icons listed in
TEXTURES to white 32x32 PNGs (`<name>.svg.192dpi.png`, drawn at 16 px) with a sidecar that turns on linear filtering,
for the places that need a texture rather than a font glyph. A browser draws the PNGs from the package's SVGs, so no
Python SVG library is needed; the SVGs aren't kept, as nothing loads them:

    npm pack @fortawesome/fontawesome-free@6.7.2 && tar -xzf fortawesome-fontawesome-free-6.7.2.tgz
    python Tools/_WG/FontAwesome/font_awesome.py fonts <package>
    python Tools/_WG/FontAwesome/font_awesome.py page <package> <grid.html> [--all]
    chrome --headless=new --hide-scrollbars --force-device-scale-factor=1 --default-background-color=00000000
           --window-size=<width>,32 --screenshot=<grid.png> <grid.html>      (the page step prints this line)
    python Tools/_WG/FontAwesome/font_awesome.py slice <grid.html> <grid.png>

`page` draws only the icons that have no PNG yet; `--all` redraws every one, as after a version change. Set VERSION
to the package's version before running `fonts` or `page`.
"""
import base64
import re
import shutil
import sys
from io import BytesIO
from pathlib import Path

VERSION = "6.7.2"

ROOT = Path(__file__).resolve().parents[3]
FONTS = ROOT / "Resources/Fonts/_WG/FontAwesome"
TEXTURES_OUT = ROOT / "Resources/Textures/_WG/FontAwesome"
SIZE = 32
PAD = 1

STYLES = {"solid": ("Solid", "fa-solid-900.ttf", "s"),
          "regular": ("Regular", "fa-regular-400.ttf", "r"),
          "brands": ("Brands", "fa-brands-400.ttf", "b")}

# Every icon drawn as a texture, by style. Add a name here and run `page` and `slice` to get a new one.
TEXTURES = {
    "solid": sorted({
        # ChatInput: chat channels
        "comment", "ear-listen", "masks-theater", "eye-low-vision", "user-secret", "street-view", "comment-dots",
        "globe", "ghost", "shield-halved", "wand-magic-sparkles", "radio", "brain", "terminal", "headset",
        # ChatInput: radio channels
        "tower-broadcast", "satellite-dish", "walkie-talkie", "person-military-rifle", "satellite", "crown",
        "screwdriver-wrench", "kit-medical", "flask", "handcuffs", "bell-concierge", "boxes-stacked", "mask", "compass",
        "chess-king", "sun", "briefcase", "people-group", "phone", "microchip", "microphone-lines", "hourglass-half",
        "star", "staff-snake", "anchor", "skull-crossbones", "building", "building-flag", "worm", "robot",
        "shuttle-space",
        # ChatInput: input buttons
        "pen-to-square", "circle-question", "filter",
        # PdaUi: window chrome
        "house", "gear", "circle-info", "lightbulb", "pen-nib", "id-card", "robot", "xmark", "clock", "power-off",
        "table-list", "hard-drive", "eject", "paw",
        # PdaUi: programs
        "note-sticky", "newspaper", "users", "network-wired", "clipboard-list", "magnifying-glass", "stethoscope",
        "compass", "comment", "gavel", "gamepad", "palette", "scroll", "store", "tower-broadcast", "scale-balanced",
        "envelope", "coins", "tag", "file-signature",
        # Modsuits
        "lock", "lock-open", "wifi", "arrow-up", "arrow-down", "plug", "bolt", "floppy-disk", "thumbtack",
        # Cyborgs: the View Alarm action
        "triangle-exclamation",
    }),
    "regular": sorted({
        # Modsuits
        "square-check", "square",
    }),
    "brands": [],
}

SIDECAR = "sample:\n  filter: true\n"
SOURCE = f"https://github.com/FortAwesome/Font-Awesome/tree/{VERSION}"


def write_text(path: Path, text: str):
    """Writes with the file's existing line endings; a new file gets the checkout's usual ones, as modules.py does."""
    if path.exists():
        newline = "\r\n" if b"\r\n" in path.read_bytes() else "\n"
    else:
        newline = "\r\n" if sys.platform == "win32" else "\n"
        path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(text.replace("\r\n", "\n").replace("\n", newline).encode("utf-8"))


def copy_text(source: Path, dest: Path):
    """Copies a text file, keeping the line endings the copy already has."""
    write_text(dest, source.read_text(encoding="utf-8"))


def load_icons(package: Path) -> dict:
    import yaml  # only needed here

    return yaml.safe_load((package / "metadata/icons.yml").read_text(encoding="utf-8"))


def fonts(package: Path):
    """Copies the webfonts and licence, and writes icons.txt: one `name codepoint styles` line per icon and alias."""
    FONTS.mkdir(parents=True, exist_ok=True)
    for _, file, _ in STYLES.values():
        shutil.copyfile(package / "webfonts" / file, FONTS / file)
    copy_text(package / "LICENSE.txt", FONTS / "LICENSE.txt")

    icons = load_icons(package)
    lines = {}
    aliases = {}
    for name, entry in icons.items():
        styles = "".join(STYLES[s][2] for s in STYLES if s in entry.get("styles", []))
        if not styles:
            continue
        lines[name] = f"{name} {entry['unicode']} {styles}"
        for alias in entry.get("aliases", {}).get("names", []):
            aliases.setdefault(alias, f"{alias} {entry['unicode']} {styles}")

    for alias, line in aliases.items():
        lines.setdefault(alias, line)

    header = [f"# Font Awesome Free {VERSION}: icon name or alias, codepoint (hex), styles (s solid, r regular, b brands).",
              "# Generated by Tools/_WG/FontAwesome/font_awesome.py fonts; don't edit by hand."]
    text = "\n".join(header + [lines[name] for name in sorted(lines)]) + "\n"
    write_text(FONTS / "icons.txt", text)

    files = ", ".join(f'"{file}"' for _, file, _ in STYLES.values())
    write_text(FONTS / "attributions.yml",
        f"- files: [{files}]\n"
        '  license: "OFL-1.1"\n'
        f'  copyright: "Font Awesome Free {VERSION} webfonts by Fonticons, Inc. (https://fontawesome.com). Fonts are '
        'SIL OFL 1.1, icons CC BY 4.0, code MIT; full licence in LICENSE.txt."\n'
        f'  source: "{SOURCE}/webfonts"\n'
        '- files: ["icons.txt"]\n'
        '  license: "MIT"\n'
        f'  copyright: "Generated from Font Awesome Free {VERSION} metadata/icons.yml by Fonticons, Inc. '
        '(https://fontawesome.com)."\n'
        f'  source: "{SOURCE}/metadata"\n')
    print(f"wrote 3 fonts and {len(lines)} names to {FONTS.relative_to(ROOT)}")


def white_svg(source: Path) -> str:
    """The icon with its fill set to white."""
    return source.read_text(encoding="utf-8").replace("<path ", '<path fill="#ffffff" ', 1)


def page(package: Path, html: Path, everything: bool):
    """Writes the sidecars, licence and attributions, and the page that draws the icons in one row of cells."""
    cells = []
    copy_text(package / "LICENSE.txt", TEXTURES_OUT / "LICENSE.txt")
    for style, names in TEXTURES.items():
        folder, _, _ = STYLES[style]
        source = package / "svgs" / style
        missing = [name for name in names if not (source / f"{name}.svg").exists()]
        if missing:
            raise SystemExit(f"not in {source}: {', '.join(missing)}")
        if not names:
            continue

        out = TEXTURES_OUT / folder
        out.mkdir(parents=True, exist_ok=True)
        for name in names:
            write_text(out / f"{name}.svg.192dpi.png.yml", SIDECAR)
            if everything or not (out / f"{name}.svg.192dpi.png").exists():
                data = base64.b64encode(white_svg(source / f"{name}.svg").encode()).decode()
                cells.append(f'<div data-name="{folder}/{name}"><img src="data:image/svg+xml;base64,{data}"></div>')

        files = ", ".join(f'"{name}.svg.192dpi.png"' for name in names)
        write_text(out / "attributions.yml",
            f"- files: [{files}]\n"
            '  license: "CC-BY-4.0"\n'
            f'  copyright: "Font Awesome Free {VERSION} icons by Fonticons, Inc. (https://fontawesome.com), recoloured '
            'white and rendered to PNG by Tools/_WG/FontAwesome/font_awesome.py. Full licence in ../LICENSE.txt."\n'
            f'  source: "{SOURCE}/svgs/{style}"\n')

    if not cells:
        print("every texture has its PNG; pass --all to redraw them")
        return

    box = SIZE - PAD * 2
    html.write_text(f"""<!doctype html><html><head><style>
html, body {{ margin:0; padding:0; background:transparent; }}
body {{ display:flex; }}
div {{ width:{SIZE}px; height:{SIZE}px; display:flex; align-items:center; justify-content:center; flex:none; }}
img {{ width:{box}px; height:{box}px; object-fit:contain; }}
</style></head><body>{''.join(cells)}</body></html>""", encoding="utf-8")

    print(f"{len(cells)} icons to draw; now screenshot the page at --window-size={SIZE * len(cells)},{SIZE}:")
    print(f'  chrome --headless=new --hide-scrollbars --force-device-scale-factor=1 --default-background-color=00000000 '
          f'--window-size={SIZE * len(cells)},{SIZE} --screenshot=<grid.png> "{html.as_uri()}"')


def slice_grid(html: Path, shot: Path):
    """Cuts the screenshot into one PNG per cell of the page."""
    from PIL import Image  # only needed here

    names = re.findall(r'data-name="([^"]+)"', html.read_text(encoding="utf-8"))
    row = Image.open(shot).convert("RGBA")
    if row.width < SIZE * len(names) or row.height < SIZE:
        raise SystemExit(f"the screenshot is {row.width}x{row.height}; expected {SIZE * len(names)}x{SIZE}")

    for i, name in enumerate(names):
        cell = row.crop((i * SIZE, 0, (i + 1) * SIZE, SIZE))
        if cell.getbbox() is None:
            raise SystemExit(f"{name} drew nothing")

        buffer = BytesIO()
        cell.save(buffer, "PNG", optimize=True)
        (TEXTURES_OUT / f"{name}.svg.192dpi.png").write_bytes(buffer.getvalue())

    print(f"wrote {len(names)} PNGs to {TEXTURES_OUT.relative_to(ROOT)}")


def main():
    args = [a for a in sys.argv[1:] if a != "--all"]
    if args[:1] == ["fonts"] and len(args) == 2:
        fonts(Path(args[1]))
    elif args[:1] == ["page"] and len(args) == 3:
        page(Path(args[1]), Path(args[2]).resolve(), "--all" in sys.argv)
    elif args[:1] == ["slice"] and len(args) == 3:
        slice_grid(Path(args[1]), Path(args[2]))
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main()
