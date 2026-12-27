#!/usr/bin/env python3
"""Cuts the interaction sounds out of the OpenNSFW pack (https://opennsfw.carrd.co/).

Usage: python Tools/_WG/Intimacy/sounds.py "OpenNSFW SFX.zip"
Needs numpy and soundfile. Only folders whose creator states terms that allow it are listed in BANKS.
"""
import io
import posixpath
import sys
import zipfile
from pathlib import Path

import numpy as np
import soundfile as sf

OUT = Path(__file__).resolve().parents[3] / "Resources/Audio/_WG/Intimacy"
SQUISH = "OpenNSFW SFX/All-In-One Packs/SquishSuccubus/"
CC0 = "OpenNSFW SFX/Oral - Mouth/Recordings/Kisses & Licking/Kisses Regular (cc0)"
BLOWJOB = SQUISH + "Oral/Tracks & Layers/"
HANDJOB = SQUISH + "Handjob & Rubbing/Handjob/"
GRIND = SQUISH + "Grinding/Grinding/"

# Bank: (folder, takes).
BANKS = {
    "kiss": (CC0, 6),
    "lick": (SQUISH + "Oral/One Shots/Salivary Open Mouth/Soft", 6),
    "suck_gentle": (BLOWJOB + "Wet Blowjob/Soft/Cut Up", 5),
    "suck_firm": (BLOWJOB + "Wet Blowjob/Sloppy/Cut Up", 6),
    "suck_rough": (BLOWJOB + "Facefuck/Hard/Cut Up", 5),
    "hand_gentle": (HANDJOB + "Handjob Normal", 5),
    "hand_firm": (HANDJOB + "Handjob Fast", 6),
    "hand_rough": (HANDJOB + "Handjob Faster", 6),
    "slick": (SQUISH + "Wet Sounds/Wet Slides/Wet Slides Slow", 6),
    "finger": (SQUISH + "Wet Sounds/Wet Slides/Wet Slides Fast", 6),
    "grind_gentle": (GRIND + "Grinding Soft", 3),
    "grind_firm": (GRIND + "Grinding Deep", 5),
    "grind_rough": (GRIND + "Grinding Intense", 3),
    "breasts": (SQUISH + "Paizuri/[Designed] Lubed Titfuck", 6),
    "skin": (SQUISH + "Skin Slides/Normal", 6),
    "spank": (SQUISH + "Spanks", 6),
    "plap": (SQUISH + "Plaps/Doggy Plaps", 8),
    "wet": (SQUISH + "Riding Wet/Riding Wet - Soft", 5),
    "swallow": (SQUISH + "Oral/Gags/Swallow Normal", 5),
    "fill": (SQUISH + "Cum/Womb Fill Cum", 5),
    "shoot": (SQUISH + "Cum/Wet Soft Cum", 6),
    "drip": (SQUISH + "Cum/Drippy Soft Cum", 6),
}

LOUDNESS = -24.0  # As loud as the older sounds they play next to.
PEAK = -1.0


def level(x):
    return 20 * np.log10(np.sqrt(np.mean(x**2)) + 1e-9)


def prepare(data):
    """One mono take without the silence around it, at the common loudness, with how loud its quietest part is."""
    x, rate = sf.read(io.BytesIO(data), always_2d=True)
    x = x.mean(axis=1)
    loud = np.flatnonzero(np.abs(x) > np.abs(x).max() * 0.02)
    x = x[loud[0]:loud[-1] + 1]
    before = level(x)
    gain = min(LOUDNESS - before, PEAK - 20 * np.log10(np.abs(x).max()))
    x = x * 10 ** (gain / 20)
    frame = rate // 100
    frames = [level(x[i:i + frame]) for i in range(0, max(1, len(x) - frame), frame)]
    for size, edge in ((rate * 3 // 1000, slice(None)), (rate // 50, slice(None, None, -1))):
        size = min(size, len(x) // 2)
        x[edge][:size] *= np.linspace(0, 1, size)
    return x, rate, before, float(np.percentile(frames, 10))


def pick(takes, count):
    """Takes of a usual length and the lowest noise, in the order of the pack."""
    lengths = np.array([len(x) / rate for _, x, rate, _, _ in takes])
    usual = np.median(lengths)
    fit = [take for take, length in zip(takes, lengths) if 0.6 * usual <= length <= 1.5 * usual and len(take[1])]
    if len(fit) < count:
        fit = takes
    fit = sorted(fit, key=lambda take: -take[3])[:max(count, len(fit) * 2 // 3)]
    fit = sorted(fit, key=lambda take: take[4])[:max(count, len(fit) * 2 // 3)]
    return sorted(fit, key=lambda take: take[0])[:: max(1, len(fit) // count)][:count]


def main():
    with zipfile.ZipFile(sys.argv[1]) as pack:
        for bank, (folder, count) in BANKS.items():
            takes = [(name, *prepare(pack.read(name))) for name in pack.namelist()
                     if posixpath.dirname(name) == folder and name.lower().endswith(".wav")]
            for index, (name, x, rate, before, floor) in enumerate(pick(takes, count), 1):
                sf.write(OUT / f"{bank}{index}.ogg", x, rate, format="OGG", subtype="VORBIS")
                print(f"{bank}{index}: {len(x) / rate:.2f} s, {before:.0f} to {level(x):.0f} dB, quietest {floor:.0f} dB, "
                      f"{posixpath.basename(name)}")


if __name__ == "__main__":
    main()
