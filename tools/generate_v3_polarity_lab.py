#!/usr/bin/env python3
"""Rebuild the original V3 Polarity Lab developer/Internal fixture (stdlib only).

    python -B tools/generate_v3_polarity_lab.py
    python -B tools/generate_v3_polarity_lab.py --check  # no writes

Only this fixture under client/testdata/packs is written. The chart and the original
mono PCM WAV are authored here: no input media, fonts, samples, or other assets.
Times in the score are audio seconds at 120 BPM (one bar = two seconds).

  1.00–3.25   Plain taps on all three tracks.
  4.00–7.00   Center Hold: -1 for the first second, then +1 for two seconds.
  8.50        Left tap approaching through global -1; no visual guide.
 10.50–11.50  Global zero: a tap due at 12.00 waits visibly before continuing.
 13.00        Same-time side taps, local +1.5 vs eased negative multiplier.
 14.50        Center tap slides from 1.0 to 2.0 with sine easing.
 16.00–18.00  Center Hold with whole, head, and node position tracks stacked.
 19.50–21.00  Right Mixer, gently following a simple path.
 21.75–23.50  Plain closing taps; WAV ends at 25.00.
"""

import argparse
from array import array
from fractions import Fraction
import hashlib
import io
import json
import math
from pathlib import Path
import struct
import sys
import wave


PACK = Path(__file__).resolve().parents[1] / "client/testdata/packs/v3-polarity-lab"
TITLE = "V3 Polarity Lab"
PACK_ID = "internal.v3-polarity-lab"
CHART_ID = "motion-test"
WAV_HZ = 22_050
DURATION = 25


def fraction(value):
    return Fraction(str(value))


def bar_at(sec):
    return fraction(sec) / 2


def bar_time(sec):
    bar, remainder = divmod(bar_at(sec), 1)
    return {"bar": bar, "numerator": remainder.numerator, "denominator": remainder.denominator}


def key(relative_seconds, value, curve=None):
    offset = bar_at(relative_seconds)
    obj = {"offset": {"numerator": offset.numerator, "denominator": offset.denominator}, "value": value}
    if curve is not None:
        obj["curveToNext"] = curve
    return obj


def scroll(sec, value, curve=None):
    obj = {"time": bar_time(sec), "value": value}
    if curve is not None:
        obj["curveToNext"] = curve
    return obj


def shape(note_id, sec, center, width, **more):
    return {"id": note_id, "time": bar_time(sec), "center": center, "width": width, **more}


def note(note_id, sec, center, width=1.1, kind="tap", **more):
    return {"type": kind, **shape(note_id, sec, center, width, **more)}


def model():
    by_track = {"left": [], "center": [], "right": []}

    def add(track, *args, **kwargs):
        by_track[track].append(note(*args, **kwargs))

    for index, (track, sec, center) in enumerate([
        ("center", 1, 2.45), ("left", 1.5, 2.15), ("right", 2, 2.85),
        ("center", 2.5, 1.4), ("center", 3, 3.45), ("left", 3.25, 2.7),
        ("right", 7.5, 2.65), ("left", 8.5, 2.3), ("center", 9.5, 2.85),
        ("right", 10, 2.25), ("center", 12, 2.5), ("center", 12.5, 3.05),
        ("right", 15.25, 2.8), ("left", 18.75, 2.1), ("center", 21.75, 2.45),
        ("left", 22.25, 2.25), ("right", 22.75, 2.75), ("center", 23.5, 2.45),
    ], start=1):
        add(track, f"pulse-{index:02}", sec, center)

    add("center", "signed-hold", 4, 2.5, 1.35, "hold", curveToNext="linear", nodes=[
        shape("signed-hold-switch", 5, 2.5, 1.35, judge=False, curveToNext="linear"),
        shape("signed-hold-cross", 6, 2.5, 1.35, judge=True, curveToNext="linear"),
        shape("signed-hold-tail", 7, 2.5, 1.35, judge=True),
    ])
    add("left", "local-forward", 13, 2.7, speedKeys=[key(0, 1.5)])
    add("right", "local-reverse", 13, 2.7, speedKeys=[
        key(-0.5, -0.55, "easeInOutSine"), key(0, -1.15),
    ])
    add("center", "lateral-tap", 14.5, 2.0, 1.15, positionKeys=[
        key(-0.75, -1.0, "easeInOutSine"), key(0, 0),
    ])
    add("center", "stacked-hold", 16, 2.0, 1.4, "hold", curveToNext="linear",
        positionKeys=[key(-0.5, -0.25, "easeInOutSine"), key(0, 0, "linear"),
                      key(0.75, 0.35, "easeInOutSine"), key(1.5, -0.35, "linear"), key(2, 0.1)],
        headPositionKeys=[key(-0.5, -0.4, "linear"), key(0, 0.25)], nodes=[
            shape("stacked-hold-middle", 17, 2.35, 1.35, judge=True, curveToNext="linear",
                  positionKeys=[key(-0.75, 0.55, "easeInOutSine"), key(0, -0.45)]),
            shape("stacked-hold-tail", 18, 2.7, 1.35, judge=True,
                  positionKeys=[key(-0.5, 0.15, "linear"), key(0, 0.3)]),
        ])
    add("right", "side-mixer", 19.5, 2.0, 1.3, "mixer", curveToNext="linear", nodes=[
        shape("side-mixer-middle", 20.25, 2.7, 1.3, curveToNext="linear"),
        shape("side-mixer-tail", 21, 2.35, 1.3),
    ])

    def time_of(obj):
        t = obj["time"]
        return Fraction(t["bar"]) + Fraction(t["numerator"], t["denominator"])

    meta = {
        "format": "dynamite-uv-pack", "formatVersion": 3, "id": PACK_ID, "revision": 1,
        "title": TITLE, "artist": "Dynamite Universe Lab", "audio": "polarity.wav",
        "preview": {"startSec": 12.0, "durationSec": 6.0},
        "charts": [{"id": CHART_ID, "difficulty": "normal", "level": 5,
                    "charters": ["Dynamite Universe Lab"], "file": "motion_test.json"}],
    }
    chart = {
        "format": "dynamite-uv-chart", "formatVersion": 3, "chartId": CHART_ID,
        "audioOffsetSec": 0, "timing": {"bpms": [{"time": bar_time(0), "bpm": 120}]},
        "scrollSpeeds": [scroll(0, 1, "hold"), scroll(3.5, -1, "hold"), scroll(5, 1, "hold"),
                         scroll(8, -1, "hold"), scroll(9, 1, "hold"), scroll(10.5, 0, "hold"),
                         scroll(11.5, 1)],
        **{f"notes{track.title()}": sorted(notes, key=lambda item: (time_of(item), item["id"]))
           for track, notes in by_track.items()},
    }
    return meta, chart


def synthesize(chart):
    mix = array("d", [0.0]) * (DURATION * WAV_HZ)
    tau = math.tau
    rng = 0xA3495E3C

    def noise():
        nonlocal rng
        rng = (1664525 * rng + 1013904223) & 0xFFFFFFFF
        return rng / 2147483648 - 1.0

    def lay(start, length, voice):
        first = round(start * WAV_HZ)
        for index in range(min(round(length * WAV_HZ), len(mix) - first)):
            t = index / WAV_HZ
            # Three-millisecond attack avoids sample discontinuities without hiding the beat.
            mix[first + index] += min(1.0, t * 333) * voice(t)

    def kick(t):
        return 0.45 * math.sin(tau * (49 * t + 3.5 * (1 - math.exp(-25 * t)))) * math.exp(-15 * t)

    def snare(t):
        return (0.105 * noise() + 0.052 * math.sin(tau * 174 * t)) * math.exp(-24 * t)

    def hat(t):
        return 0.044 * (noise() - noise()) * math.exp(-63 * t)

    def tone(frequency, gain, decay):
        def voice(t):
            p = tau * frequency * t
            return gain * (math.sin(p) + 0.25 * math.sin(2 * p) + 0.10 * math.sin(3.01 * p)) * math.exp(-decay * t)
        return voice

    roots = [55.0, 65.4064, 48.9994, 73.4162, 55.0, 65.4064]
    for beat in range(48):
        sec = beat / 2
        root = roots[beat // 8]
        if beat % 4 in (0, 2):
            lay(sec, 0.36, kick)
            lay(sec, 0.47, tone(root * (1.5 if beat % 4 == 2 else 1.0), 0.16, 8))
        else:
            lay(sec, 0.25, snare)
        lay(sec + 0.25, 0.10, hat)
        if beat % 4 == 0:
            for ratio in (3.0, 3.56, 4.5):
                lay(sec, 0.85, tone(root * ratio, 0.024, 5))

    def seconds(item):
        t = item["time"]
        return float(2 * (Fraction(t["bar"]) + Fraction(t["numerator"], t["denominator"])))

    # The same note rows drive audio accents, so visual edits regenerated here stay in sync.
    for track, freq in [("notesLeft", 440.0), ("notesCenter", 523.2511), ("notesRight", 659.2551)]:
        for item in chart[track]:
            lay(seconds(item), 0.25, tone(freq, 0.095, 18))
            for child in item.get("nodes", []):
                lay(seconds(child), 0.21, tone(freq / 2, 0.066, 16))
    for sec in (5, 9, 10.5, 11.5):
        lay(sec, 0.25, tone(293.6648, 0.058, 17))
    lay(24, 0.88, tone(261.6256, 0.11, 6))

    pcm = bytearray(2 * len(mix))
    gain = 0.86 / max(map(abs, mix))
    for index, value in enumerate(mix):
        struct.pack_into("<h", pcm, 2 * index, round(value * gain * 32767))
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        wav.setparams((1, 2, WAV_HZ, 0, "NONE", "not compressed"))
        wav.writeframes(pcm)
    return output.getvalue()


def json_bytes(obj):
    return (json.dumps(obj, indent=2, ensure_ascii=False, allow_nan=False) + "\n").encode("utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--check", action="store_true", help="verify existing generated bytes without writing")
    options = parser.parse_args()
    meta, chart = model()
    assets = {"meta.json": json_bytes(meta), "motion_test.json": json_bytes(chart),
              "polarity.wav": synthesize(chart)}
    if not options.check:
        PACK.mkdir(parents=True, exist_ok=True)
    failed = False
    for name, data in assets.items():
        path = PACK / name
        if options.check:
            if not path.is_file() or path.read_bytes() != data:
                print(f"MISSING OR STALE: {path}", file=sys.stderr)
                failed = True
                continue
        else:
            path.write_bytes(data)
        print(f"{name:16} {len(data):9} bytes  {hashlib.sha256(data).hexdigest()}")
    return int(failed)


if __name__ == "__main__":
    raise SystemExit(main())
