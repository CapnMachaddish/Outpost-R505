"""
Renders the chat channel and radio icons from Font Awesome Free SVGs.

Each icon is written as a white SVG and a 32x32 PNG (`<name>.svg.192dpi.png`, drawn at 16 px) with a sidecar that
turns on linear filtering, as upstream ships its SVG icons. A browser draws the PNGs, so they match the SVGs exactly
and no Python SVG library is needed. It runs in two steps, with a headless screenshot between them:

    npm pack @fortawesome/fontawesome-free@6.7.2 && tar -xzf fortawesome-fontawesome-free-6.7.2.tgz
    python Tools/_WG/ChatInput/gen_chat_icons.py page <package/svgs/solid> <grid.html>
    chrome --headless=new --hide-scrollbars --force-device-scale-factor=1 --default-background-color=00000000
           --window-size=<width>,32 --screenshot=<grid.png> <grid.html>      (the page step prints this line)
    python Tools/_WG/ChatInput/gen_chat_icons.py slice <package/svgs/solid> <grid.png>
"""
import base64
import shutil
import sys
from io import BytesIO
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "Resources/Textures/_WG/ChatInput/Icons"
SIZE = 32
PAD = 1

# Every icon the chat uses: chat channels, radio channels, the input's buttons. The grid is drawn in this order.
ICONS = sorted({
    # chat channels
    "comment", "ear-listen", "masks-theater", "eye-low-vision", "user-secret", "street-view", "comment-dots", "globe",
    "ghost", "shield-halved", "wand-magic-sparkles", "radio", "brain", "terminal", "headset",
    # radio channels
    "tower-broadcast", "satellite-dish", "walkie-talkie", "person-military-rifle", "satellite", "crown",
    "screwdriver-wrench", "kit-medical", "flask", "handcuffs", "bell-concierge", "boxes-stacked", "mask", "compass",
    "chess-king", "sun", "briefcase", "people-group", "phone", "microchip", "microphone-lines", "hourglass-half", "star",
    "staff-snake", "anchor", "skull-crossbones", "building", "building-flag", "worm", "robot", "shuttle-space",
    # input buttons
    "pen-to-square", "circle-question", "filter",
})

SIDECAR = "sample:\n  filter: true\n"


def white_svg(source: Path) -> str:
    """The icon with its fill set to white; Font Awesome's comment, which carries the licence, is kept."""
    return source.read_text(encoding="utf-8").replace("<path ", '<path fill="#ffffff" ', 1)


def page(source: Path, html: Path):
    """Writes the SVGs, their sidecars and the licence, and the page that draws every icon in one row of cells."""
    missing = [name for name in ICONS if not (source / f"{name}.svg").exists()]
    if missing:
        raise SystemExit(f"not in {source}: {', '.join(missing)}")

    OUT.mkdir(parents=True, exist_ok=True)
    cells = []
    for name in ICONS:
        svg = white_svg(source / f"{name}.svg")
        (OUT / f"{name}.svg").write_text(svg, encoding="utf-8", newline="\n")
        (OUT / f"{name}.svg.192dpi.png.yml").write_text(SIDECAR, encoding="utf-8", newline="\n")
        cells.append(f'<div><img src="data:image/svg+xml;base64,{base64.b64encode(svg.encode()).decode()}"></div>')

    licence = source.parents[1] / "LICENSE.txt"
    if licence.exists():
        shutil.copyfile(licence, OUT / "LICENSE-FontAwesome.txt")

    files = ", ".join(f'"{name}.svg", "{name}.svg.192dpi.png"' for name in ICONS)
    (OUT / "attributions.yml").write_text(
        f"- files: [{files}]\n"
        '  license: "CC-BY-4.0"\n'
        '  copyright: "Font Awesome Free 6.7.2 icons by Fonticons, Inc. (https://fontawesome.com), recoloured white and '
        'rendered to PNG by Tools/_WG/ChatInput/gen_chat_icons.py. Full licence in LICENSE-FontAwesome.txt."\n'
        '  source: "https://github.com/FortAwesome/Font-Awesome/tree/6.7.2/svgs/solid"\n',
        encoding="utf-8", newline="\n")

    box = SIZE - PAD * 2
    html.write_text(f"""<!doctype html><html><head><style>
html, body {{ margin:0; padding:0; background:transparent; }}
body {{ display:flex; }}
div {{ width:{SIZE}px; height:{SIZE}px; display:flex; align-items:center; justify-content:center; flex:none; }}
img {{ width:{box}px; height:{box}px; object-fit:contain; }}
</style></head><body>{''.join(cells)}</body></html>""", encoding="utf-8")

    print(f"wrote {len(ICONS)} SVGs; now screenshot the page at --window-size={SIZE * len(ICONS)},{SIZE}:")
    print(f'  chrome --headless=new --hide-scrollbars --force-device-scale-factor=1 --default-background-color=00000000 '
          f'--window-size={SIZE * len(ICONS)},{SIZE} --screenshot=<grid.png> "{html.as_uri()}"')


def slice_grid(shot: Path):
    """Cuts the screenshot into one PNG per icon."""
    from PIL import Image  # only needed here

    row = Image.open(shot).convert("RGBA")
    if row.width < SIZE * len(ICONS) or row.height < SIZE:
        raise SystemExit(f"the screenshot is {row.width}x{row.height}; expected {SIZE * len(ICONS)}x{SIZE}")

    for i, name in enumerate(ICONS):
        cell = row.crop((i * SIZE, 0, (i + 1) * SIZE, SIZE))
        if cell.getbbox() is None:
            raise SystemExit(f"{name} drew nothing")

        buffer = BytesIO()
        cell.save(buffer, "PNG", optimize=True)
        (OUT / f"{name}.svg.192dpi.png").write_bytes(buffer.getvalue())

    print(f"wrote {len(ICONS)} PNGs to {OUT.relative_to(ROOT)}")


def main():
    if len(sys.argv) != 4 or sys.argv[1] not in ("page", "slice"):
        raise SystemExit(__doc__)

    if sys.argv[1] == "page":
        page(Path(sys.argv[2]), Path(sys.argv[3]).resolve())
    else:
        slice_grid(Path(sys.argv[3]))


if __name__ == "__main__":
    main()
