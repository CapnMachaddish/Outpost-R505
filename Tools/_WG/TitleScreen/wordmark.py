"""Draws the bloom round the lobby title's pixel letters: Aphelion's near and far bloom, in white, one cell a letter.

The client draws the letters themselves pixel by pixel (WGWordmarkLetters) and tints each cell with its letter's colour,
so a letter can move, turn or change colour and take its light with it.

Run from the repository root:  python Tools/_WG/TitleScreen/wordmark.py
Requires Pillow. Writes Resources/Textures/_WG/TitleScreen/wordmark_bloom.png.
"""
import os

from PIL import Image, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Resources", "Textures", "_WG", "TitleScreen", "wordmark_bloom.png")

# 12 px caps, 2 px strokes, clipped outer corners, after logo.png's letters. WGWordmarkLetters (client) has the same
# shapes, so change both together.
GLYPHS = {
    "W": ["##...##...##"] * 10 + ["############", ".##########."],
    "O": [".########.", "##########"] + ["##......##"] * 8 + ["##########", ".########."],
    "L": ["##......."] * 10 + ["#########", ".########"],
    "F": [".########", "#########"] + ["##......."] * 3 + ["########."] * 2 + ["##......."] * 5,
    "G": [".#########", "##########"] + ["##........"] * 3 + ["##...#####"] * 2 + ["##......##"] * 3
         + ["##########", ".########."],
    "A": [".########.", "##########"] + ["##......##"] * 3 + ["##########"] * 2 + ["##......##"] * 5,
    "T": ["##########"] * 2 + ["....##...."] * 10,
    "E": [".#########", "##########"] + ["##........"] * 3 + ["########.."] * 2 + ["##........"] * 3
         + ["##########", ".#########"],
}
WORD = "WOLFGATE"
CAP = 12
# Room for the far bloom on every side of each letter.
PAD = 4


def main():
    for letter in WORD:
        rows = GLYPHS[letter]
        assert len(rows) == CAP and len({len(r) for r in rows}) == 1, letter

    width = sum(len(GLYPHS[c][0]) + 2 * PAD for c in WORD)
    out = Image.new("RGBA", (width, CAP + 2 * PAD), (255, 255, 255, 0))
    x = 0
    for letter in WORD:
        rows = GLYPHS[letter]
        shape = Image.new("L", (len(rows[0]) + 2 * PAD, CAP + 2 * PAD), 0)
        for y, row in enumerate(rows):
            for dx, ch in enumerate(row):
                if ch == "#":
                    shape.putpixel((PAD + dx, PAD + y), 255)

        # Aphelion's title bloom: a wide one at half strength under a tight one.
        far = shape.filter(ImageFilter.GaussianBlur(2.2)).point(lambda v: int(v * 0.5))
        near = shape.filter(ImageFilter.GaussianBlur(0.8)).point(lambda v: int(v * 0.56))
        for cy in range(shape.height):
            for cx in range(shape.width):
                a, b = far.getpixel((cx, cy)) / 255, near.getpixel((cx, cy)) / 255
                out.putpixel((x + cx, cy), (255, 255, 255, round(255 * (1 - (1 - a) * (1 - b)))))
        x += shape.width

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    out.save(OUT)
    print(f"wrote {os.path.relpath(OUT, ROOT)} ({out.width}x{out.height})")


if __name__ == "__main__":
    main()
