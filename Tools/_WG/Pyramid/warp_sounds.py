"""Makes the Pyramid's antimatter, flicker and arrival sounds out of sounds the game already has, bent out of shape.

Sources: the standard explosions (vgstation), the tesla's consume crackle (egomassive, CC0), Wolfgate's shield impacts,
the Pyramid's own laser fire (Paragon-Moon) and the Monolith fragment's "seeing" announcement (Drift). Each is
reversed, repitched, crushed, phased and echoed by FFmpeg.
Run from the repository root:  python Tools/_WG/Pyramid/warp_sounds.py [--ffmpeg PATH]
"""

import argparse
import os
import re
import subprocess
import tempfile

AUDIO = os.path.join("Resources", "Audio")
OUT = os.path.join(AUDIO, "_WG", "Pyramid")
RATE = 44100

EXPLOSION = os.path.join(AUDIO, "Effects", "explosion{}.ogg")
EXPLOSION_SMALL = os.path.join(AUDIO, "Effects", "explosion_small1.ogg")
EXPLOSION_FAR = os.path.join(AUDIO, "Effects", "explosionfar.ogg")
CRACKLE = os.path.join(AUDIO, "Effects", "tesla_consume.ogg")
IMPACT = os.path.join(AUDIO, "_WG", "ShipShields", "impact_{}.ogg")
LASER = os.path.join(OUT, "laser_fire.ogg")
SEEING = os.path.join(AUDIO, "_WG", "Fragments", "seeing.ogg")
LIMIT = "alimiter=limit=0.95:attack=2:release=40:level=disabled"


def pitch(factor):
    """Plays a sound faster or slower, pitch and all, like tape."""
    return f"aresample={RATE},asetrate={int(RATE * factor)},aresample={RATE}"


def wobble(speed):
    """A pitch wobble: only the swept, delayed copy of the sound. FFmpeg's vibrato filter gave garbage at random here."""
    return f"flanger=delay=6:depth=8:regen=0:width=100:speed={speed}"


def run(ffmpeg, name, inputs, graph, echoes, length, fade, squash=False, loudness=None):
    """
    Renders a filter graph ending in [mix], adds echoes as (milliseconds, gain) pairs, trims and fades it, brings its
    loudest moment to just under full scale and encodes it. Squashed, it is compressed hard first so it stays loud
    all the way through. Given a loudness in LUFS, it is pushed into a limiter until it measures that instead: the game
    can't play a sound above full scale, so one that has to carry over others must be loud in the file.
    """
    command = [ffmpeg, "-y", "-hide_banner", "-loglevel", "error"]
    for path in inputs:
        command += ["-i", path]

    taps = "".join(f"[tap{i}]" for i in range(len(echoes)))
    graph += f";[mix]asplit={len(echoes) + 1}[dry]{taps}"
    for i, (delay, gain) in enumerate(echoes):
        graph += f";[tap{i}]adelay={delay},volume={gain}[echo{i}]"
    graph += ";[dry]" + "".join(f"[echo{i}]" for i in range(len(echoes)))
    # Slowed and phased sound drifts off centre; a high-pass at 25 Hz puts it back.
    graph += f"amix=inputs={len(echoes) + 1}:duration=longest:normalize=0,highpass=f=25,highpass=f=25,"
    if squash:
        graph += "acompressor=threshold=0.05:ratio=12:attack=3:release=180:makeup=6,"
    graph += f"atrim=0:{length},afade=t=out:st={length - fade}:d={fade}[out]"

    with tempfile.TemporaryDirectory() as folder:
        raw = os.path.join(folder, "raw.wav")
        subprocess.run(command + ["-filter_complex", graph, "-map", "[out]", "-ac", "1", "-ar", str(RATE), "-c:a", "pcm_f32le", raw],
                       check=True)
        report = subprocess.run([ffmpeg, "-hide_banner", "-i", raw, "-af", "volumedetect", "-f", "null", "-"],
                                capture_output=True, text=True, check=True).stderr
        peak = float(re.search(r"max_volume: (-?[0-9.]+) dB", report).group(1))
        target = os.path.join(OUT, name)
        gain = -1.0 - peak
        if loudness is not None:
            # The limiter takes some loudness back, so the gain is raised until the limited sound measures right.
            for _ in range(6):
                measured = subprocess.run([ffmpeg, "-hide_banner", "-nostats", "-i", raw, "-af",
                                           f"volume={gain}dB,{LIMIT},ebur128=framelog=quiet", "-f", "null", "-"],
                                          capture_output=True, text=True, check=True).stderr
                got = float(re.findall(r"I:\s+(-?[0-9.]+) LUFS", measured)[-1])
                if abs(got - loudness) < 0.3:
                    break
                gain += loudness - got
        subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", raw, "-af", f"volume={gain}dB,{LIMIT}",
                        "-ac", "1", "-ar", str(RATE), "-c:a", "libvorbis", "-b:a", "96k", "-map_metadata", "-1", target], check=True)
    print("wrote", target)


def antimatter(ffmpeg, name, source, low):
    """An explosion played backwards into a dead stop, then the same explosion far too low and breaking into steps."""
    graph = (
        # The breath in: the blast's first second backwards and sped up, so it rises to a cut.
        f"[0:a]atrim=0:1.1,{pitch(1.9)},areverse,afade=t=in:d=0.4:curve=qua,volume=0.5[suck];"
        # The floor going out: the whole blast slowed, wobbling, crushed, and a beat late.
        f"[0:a]{pitch(low)},{wobble(5.5)},acrusher=bits=6:samples=14:mix=0.55:mode=log,"
        f"aphaser=in_gain=0.7:out_gain=0.9:delay=4:decay=0.6:speed=0.35,adelay=640,volume=1.0[drop];"
        # The Pyramid's own laser, an octave and more down and backwards, smeared under it.
        f"[1:a]{pitch(0.42)},areverse,flanger=delay=9:depth=6:regen=55:speed=0.6,adelay=560,volume=0.45[voice];"
        # A crackle that should not be there, pitched to a rattle.
        f"[2:a]{pitch(0.5)},acrusher=bits=4:samples=30:mix=0.8,adelay=700,volume=0.3[rattle];"
        "[suck][drop][voice][rattle]amix=inputs=4:duration=longest:normalize=0[mix]"
    )
    run(ffmpeg, name, [source, LASER, CRACKLE], graph, [(97, 0.4), (211, 0.32), (383, 0.3)], 5.2, 0.8, squash=True)


def antimatter_far(ffmpeg):
    graph = (
        f"[0:a]{pitch(0.55)},lowpass=f=480,{wobble(3)},aphaser=delay=5:decay=0.6:speed=0.2,volume=1.0[drop];"
        f"[1:a]{pitch(0.3)},areverse,lowpass=f=600,adelay=300,volume=0.3[voice];"
        "[drop][voice]amix=inputs=2:duration=longest:normalize=0[mix]"
    )
    run(ffmpeg, "antimatter_far.ogg", [EXPLOSION_FAR, LASER], graph, [(260, 0.5), (540, 0.35)], 7.0, 1.5, squash=True)


def shear(ffmpeg, name, source, high):
    """A shield impact pitched up to glass and chopped by a fast tremolo, with the crackle running backwards into it."""
    graph = (
        f"[0:a]{pitch(high)},tremolo=f=68:d=0.9,flanger=delay=3:depth=8:regen=70:speed=2.5,"
        f"acrusher=bits=7:samples=6:mix=0.4,volume=1.0[glass];"
        f"[0:a]{pitch(0.45)},{wobble(9)},volume=0.6[under];"
        f"[1:a]{pitch(1.6)},areverse,volume=0.45[zip];"
        "[glass][under][zip]amix=inputs=3:duration=longest:normalize=0[mix]"
    )
    run(ffmpeg, name, [source, CRACKLE], graph, [(41, 0.4), (97, 0.25)], 2.6, 0.8)


def launch(ffmpeg):
    """
    The rack opening: twelve small blasts backwards, one for each missile 0.14 s apart, each higher than the last and
    ending in the crackle, over one explosion slowed to a groan and played backwards so it swells.
    """
    parts = [
        f"[0:a]{pitch(0.4)},atrim=0:2.6,areverse,afade=t=in:d=1.6,aphaser=delay=4:decay=0.5:speed=0.5,volume=0.5[bed]"
    ]
    names = ["[bed]"]
    for i in range(12):
        at = 100 + i * 140
        parts.append(
            f"[1:a]atrim=0:0.5,{pitch(1.5 + 0.11 * i)},areverse,afade=t=in:d=0.15:curve=qua,"
            f"acrusher=bits=6:samples=8:mix=0.5,adelay={at},volume=0.6[pluck{i}]")
        parts.append(f"[2:a]atrim=0:0.25,{pitch(1.3 + 0.08 * i)},adelay={at + 230},volume=0.35[tick{i}]")
        names += [f"[pluck{i}]", f"[tick{i}]"]

    graph = ";".join(parts) + ";" + "".join(names) + (
        f"amix=inputs={len(names)}:duration=longest:normalize=0,flanger=delay=5:depth=4:regen=40:speed=0.8[mix]")
    run(ffmpeg, "swarm_launch.ogg", [EXPLOSION.format(2), EXPLOSION_SMALL, CRACKLE], graph, [(53, 0.35), (127, 0.22)], 3.4, 0.7,
        squash=True)


def flicker(ffmpeg, name, start, low):
    """
    The "seeing" announcement, wrecked: a piece of it backwards and fast, running into a cut, then another piece far
    too low, crushed to a few levels, chopped by a tremolo and overdriven until it squares off.
    """
    graph = (
        f"[0:a]atrim={start}:{start + 0.9},{pitch(2.1)},areverse,afade=t=in:d=0.3:curve=qua,"
        f"flanger=delay=2:depth=9:regen=80:speed=6,volume=0.7[gone];"
        f"[0:a]atrim={start + 0.4}:{start + 1.3},{pitch(low)},acrusher=bits=3:samples=22:mix=0.85,tremolo=f=37:d=1,"
        f"volume=9,asoftclip=type=hard,aphaser=delay=3:decay=0.5:speed=1.5,adelay=470,volume=0.8[here];"
        f"[0:a]atrim={start}:{start + 0.25},{pitch(low * 0.5)},volume=6,asoftclip=type=tanh,adelay=470,volume=0.6[thud];"
        "[gone][here][thud]amix=inputs=3:duration=longest:normalize=0[mix]"
    )
    run(ffmpeg, name, [SEEING], graph, [(62, 0.55), (124, 0.3), (186, 0.17)], 2.2, 0.6, squash=True)


def arrive(ffmpeg):
    """
    The "seeing" announcement as the Pyramid's arrival: itself, an octave under itself, itself again overdriven in
    the band a ship's hum doesn't fill, and its own opening backwards as a short run-up. It is mastered far louder
    than the Pyramid's ambience, which it has to be heard over.
    """
    graph = (
        f"[0:a]pan=mono|c0=0.5*c0+0.5*c1,asplit=4[a][b][c][d];"
        f"[c]atrim=0:1.0,areverse,afade=t=in:d=0.5:curve=tri,volume=1.0[runup];"
        f"[a]adelay=900,volume=1.0[self];"
        f"[b]{pitch(0.5)},flanger=delay=6:depth=5:regen=45:speed=0.3,adelay=900,volume=0.6[under];"
        f"[d]highpass=f=700,lowpass=f=5000,volume=8,asoftclip=type=tanh,adelay=900,volume=0.7[edge];"
        "[runup][self][under][edge]amix=inputs=4:duration=longest:normalize=0[mix]"
    )
    run(ffmpeg, "arrive.ogg", [SEEING], graph, [(140, 0.35), (310, 0.25)], 10.0, 2.0, squash=True, loudness=-8.0)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--ffmpeg", default="ffmpeg")
    parser.add_argument("--only", choices=["arrive"], help="make just this sound")
    args = parser.parse_args()
    if args.only == "arrive":
        arrive(args.ffmpeg)
        return

    antimatter(args.ffmpeg, "antimatter1.ogg", EXPLOSION.format(1), 0.5)
    antimatter(args.ffmpeg, "antimatter2.ogg", EXPLOSION.format(3), 0.42)
    antimatter(args.ffmpeg, "antimatter3.ogg", EXPLOSION.format(5), 0.58)
    antimatter_far(args.ffmpeg)
    shear(args.ffmpeg, "shear1.ogg", IMPACT.format(1), 1.7)
    shear(args.ffmpeg, "shear2.ogg", IMPACT.format(3), 1.35)
    launch(args.ffmpeg)
    flicker(args.ffmpeg, "flicker1.ogg", 0.6, 0.5)
    flicker(args.ffmpeg, "flicker2.ogg", 2.4, 0.38)
    arrive(args.ffmpeg)


if __name__ == "__main__":
    main()
