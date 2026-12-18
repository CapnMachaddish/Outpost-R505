"""Makes the note the lobby title's letters play: a soft plucked C4, pitched up for the others by the client.

Run from the repository root:  python Tools/_WG/TitleScreen/letter_note.py
Writes Resources/Audio/_WG/TitleScreen/letter_note.wav, mono 16-bit.
"""
import math
import os
import struct
import wave

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Resources", "Audio", "_WG", "TitleScreen", "letter_note.wav")

RATE = 44100
SECONDS = 1.1
PITCH = 261.63
# Each overtone's multiple, loudness, and how fast it dies away: the high ones go first, as in a plucked string.
OVERTONES = [(1, 1.0, 4.5), (2, 0.35, 7.0), (3, 0.16, 10.0), (4, 0.07, 14.0)]


def main():
    frames = bytearray()
    count = int(RATE * SECONDS)
    total = sum(loud for _, loud, _ in OVERTONES)
    for i in range(count):
        t = i / RATE
        value = sum(loud * math.exp(-fade * t) * math.sin(2 * math.pi * PITCH * multiple * t)
                    for multiple, loud, fade in OVERTONES) / total
        # A few milliseconds in and a short tail out, so it neither clicks at the start nor at the end.
        value *= min(1.0, t / 0.004) * min(1.0, (SECONDS - t) / 0.08)
        frames += struct.pack("<h", int(value * 0.7 * 32767))

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with wave.open(OUT, "wb") as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes(bytes(frames))
    print(f"wrote {os.path.relpath(OUT, ROOT)} ({count} samples)")


if __name__ == "__main__":
    main()
