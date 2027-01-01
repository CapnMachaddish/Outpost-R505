"""Makes the Field of Dreams' music out of the Choir's own voices: low, slow, and a long way off.

Each track is one of the Choir's pieces (Resources/Audio/_WG/CodaSong) with only its low voices left, the turned
ones among them, and its soprano brought in an octave under itself as something half heard. The whole is slowed and
dropped several semitones, set swaying, and put in a very large, dark room, so that more of what is heard is the
room than the singing.
Run from the repository root:  python Tools/_WG/FieldOfDreams/warp_music.py [--out DIR] [--ffmpeg PATH]
"""

import argparse
import os
import re
import subprocess
import tempfile

SONG = os.path.join("Resources", "Audio", "_WG", "CodaSong")
OUT = os.path.join("Resources", "Audio", "_WG", "FieldOfDreams")
RATE = 44100
# Ambient music sits under speech and footsteps.
LOUDNESS = -18.0
LIMIT = "alimiter=limit=0.9:attack=5:release=80:level=disabled"

# The room: seconds its sound takes to die away, and how much louder the room is than the singing in it (in dB).
ROOM_SECONDS = 8.0
ROOM_OVER_DRY = 5.0

# Each track: the piece, how far it is dropped (as a ratio of pitch), how much it is slowed, and what is done to the
# half-heard soprano on its way in.
TRACKS = {
    # A lullaby from the bottom of a well.
    "nocturne.ogg": ("nocturne", 0.841, 0.8, "rubberband=pitch=0.5"),
    # The lowest and slowest: four semitones down, a quarter slow.
    "lament.ogg": ("lament", 0.794, 0.75, "rubberband=pitch=0.5"),
    # The soprano runs backwards under the rest, so it is always arriving and never sung.
    "kyrie.ogg": ("kyrie", 0.817, 0.78, "areverse,rubberband=pitch=0.5"),
}


def graph(pitch, tempo, ghost):
    """Takes the profondo, the turned bass, the turned tenor and the turned soprano, and ends in [mix]."""
    return (
        "[0:a]volume=1.0[deep];"
        "[1:a]volume=0.8[bass];"
        "[2:a]adelay=300|300,volume=0.45[tenor];"
        f"[3:a]{ghost},lowpass=f=1800,adelay=900|900,volume=0.3[ghost];"
        "[deep][bass][tenor][ghost]amix=inputs=4:duration=first:normalize=0,"
        f"rubberband=pitch={pitch}:tempo={tempo},"
        # Its pitch sways, slowly, like something breathing in its sleep.
        "flanger=delay=10:depth=8:regen=20:width=55:speed=0.1,"
        "tremolo=f=0.1:d=0.2,"
        "lowpass=f=3200[mix]"
    )


def room():
    """The sound of a clap in a huge dark hall, made from two bursts of noise dying away, for [mix] to be played into."""
    side = "anoisesrc=d={d}:c=white:r={r}:seed={seed},volume='exp(-{k}*t)':eval=frame"
    k = 6.9 / ROOM_SECONDS
    return (
        side.format(d=ROOM_SECONDS, r=RATE, seed=7, k=k) + "[left];"
        + side.format(d=ROOM_SECONDS, r=RATE, seed=19, k=k) + "[right];"
        # Dark, and without the rumble: no bright hiss and no mud.
        "[left][right]amerge=inputs=2,highpass=f=110,lowpass=f=3000[room]"
    )


def loudness(ffmpeg, path):
    report = subprocess.run([ffmpeg, "-hide_banner", "-nostats", "-i", path, "-af", "ebur128=framelog=quiet", "-f", "null", "-"],
                            capture_output=True, text=True, check=True).stderr
    return float(re.findall(r"I:\s+(-?[0-9.]+) LUFS", report)[-1])


def make(ffmpeg, out, name, piece, pitch, tempo, ghost):
    voices = [os.path.join(SONG, piece, voice + ".ogg") for voice in ("profondo", "bass_turned", "tenor_turned", "soprano_turned")]
    with tempfile.TemporaryDirectory() as folder:
        dry = os.path.join(folder, "dry.wav")
        wet = os.path.join(folder, "wet.wav")
        raw = os.path.join(folder, "raw.wav")
        flags = ["-ac", "2", "-ar", str(RATE), "-c:a", "pcm_f32le"]
        quiet = [ffmpeg, "-y", "-hide_banner", "-loglevel", "error"]
        inputs = []
        for voice in voices:
            inputs += ["-i", voice]

        # The singing on its own, then the room's answer to it on its own, so the two can be weighed.
        subprocess.run(quiet + inputs + ["-filter_complex", graph(pitch, tempo, ghost), "-map", "[mix]"] + flags + [dry], check=True)
        subprocess.run(quiet + ["-i", dry, "-filter_complex", f"{room()};[0:a][room]afir=dry=0:wet=1[out]", "-map", "[out]"] + flags + [wet],
                       check=True)
        lift = loudness(ffmpeg, dry) + ROOM_OVER_DRY - loudness(ffmpeg, wet)
        subprocess.run(quiet + ["-i", dry, "-i", wet, "-filter_complex",
                                f"[1:a]volume={lift}dB[room];[0:a][room]amix=inputs=2:duration=longest:normalize=0,afade=t=in:d=6[out]",
                                "-map", "[out]"] + flags + [raw], check=True)

        length = float(subprocess.run([ffmpeg.replace("ffmpeg", "ffprobe"), "-v", "error", "-show_entries", "format=duration",
                                       "-of", "csv=p=0", raw], capture_output=True, text=True, check=True).stdout)
        gain = LOUDNESS - loudness(ffmpeg, raw)
        target = os.path.join(out, name)
        # Faded at both ends, so one track runs into the next without a click.
        subprocess.run(quiet + ["-i", raw, "-af", f"volume={gain}dB,{LIMIT},afade=t=out:st={length - 8}:d=8", "-ac", "2",
                                "-ar", str(RATE), "-c:a", "libvorbis", "-q:a", "4", "-map_metadata", "-1", target], check=True)
        print(f"wrote {target}: {length:.0f} s at {loudness(ffmpeg, target):.1f} LUFS")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--ffmpeg", default="ffmpeg")
    parser.add_argument("--out", default=OUT, help="where to write them, to try a change without touching the game's")
    args = parser.parse_args()
    os.makedirs(args.out, exist_ok=True)
    for name, (piece, pitch, tempo, ghost) in TRACKS.items():
        make(args.ffmpeg, args.out, name, piece, pitch, tempo, ghost)


if __name__ == "__main__":
    main()
