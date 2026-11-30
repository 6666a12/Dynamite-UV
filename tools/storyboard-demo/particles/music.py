"""Original 36-second stereo synth cue for AFTERLIGHT. No samples or MIDI files."""
import wave

import numpy as np

from choreography import ATLAS_BIRTHS, DURATION, FIELDS, FIREWORKS

RATE = 48_000
TAU = 2 * np.pi
BEAT = 0.5
CHORDS = ((45, 52, 57, 60, 64), (41, 48, 53, 57, 64), (48, 55, 59, 62, 67), (43, 50, 55, 60, 62))


def hz(midi):
    return 440 * 2 ** ((midi - 69) / 12)


def timeline(duration):
    return np.arange(round(duration * RATE), dtype=np.float64) / RATE


def envelope(t, attack, decay):
    return (-np.expm1(-t / attack)) * np.exp(-t / decay)


def write_music(path):
    stereo = np.zeros((RATE * DURATION, 2))
    rng = np.random.default_rng(731420)

    def put(at, signal, amp, pan=0):
        start = round(at * RATE)
        length = min(len(signal), len(stereo) - start)
        if length <= 0:
            return
        angle = (1 + pan) * np.pi / 4
        stereo[start:start + length] += signal[:length, None] * amp * np.array([np.cos(angle), np.sin(angle)])

    def ping(at, note, amp, pan=0, length=0.8, bright=0.32):
        t = timeline(length)
        f = hz(note)
        carrier = np.sin(TAU * f * t + bright * np.sin(TAU * f * 2.004 * t) * np.exp(-9 * t))
        s = (carrier + 0.16 * np.sin(TAU * f * 2.999 * t) * np.exp(-11 * t)) * envelope(t, 0.004, length / 4.1)
        put(at, s, amp, pan)
        if amp >= 0.031:
            put(at + .1875, s, amp * .19, -pan * .7)
            put(at + .375, s, amp * .11, pan * .9)

    def smooth_noise(t, smooth=18):
        n = rng.standard_normal(len(t))
        return np.convolve(n, np.hanning(smooth) / (smooth / 2), mode='same')

    for bar in range(18):
        start = bar * 4 * BEAT
        chord = CHORDS[(bar + (bar >= 11)) % len(CHORDS)]
        t = timeline(2.9)
        rise = np.clip(t / .75, 0, 1)
        pad_env = rise * rise * np.clip((2.9 - t) / .94, 0, 1) ** 1.5
        for voice, note in enumerate(chord[1:]):
            f = hz(note)
            tone = (np.sin(TAU * f * t + .38 * np.sin(t * (1.5 + .19 * voice))) +
                    .24 * np.sin(TAU * (f * 2 + .23) * t) + .10 * np.sin(TAU * (f * 3 - .21) * t))
            put(start, tone * pad_env, .038 if bar < 14 else .033, -.58 + .38 * voice)
        if bar < 17:
            pattern = [1, 3, 2, 4, 2, 3, 2, 4] if 5 <= bar <= 10 else [2, 0, 4, 2, 3, 2, 4, 3]
            for i, tone in enumerate(pattern):
                if (bar < 2 or bar > 13) and i not in (0, 3, 6):
                    continue
                note = chord[tone] + (12 if i in (3, 7) or bar > 10 else 0)
                ping(start + i * BEAT / 2, note, .045 if 5 <= bar <= 13 else .036,
                     [-.43, .2, .43, -.18][i % 4])
        for j in range(4):
            if j not in ((0, 2, 3) if 5 <= bar <= 13 else (0, 2)) or bar < 2 or bar > 16:
                continue
            at = start + j * BEAT
            t = timeline(.48)
            kick = (np.sin(TAU * (44 * t + 38 * (-np.expm1(-48 * t)) / 48)) +
                    .2 * np.sin(TAU * (53 * t + 93 * (-np.expm1(-74 * t)) / 74))) * envelope(t, .002, .082)
            put(at, kick, .22 if bar <= 13 else .145)
            t = timeline(.58)
            bass = (np.sin(TAU * hz(chord[0] - 12) * t) + .16 * np.sin(TAU * hz(chord[0]) * t))
            put(at + .029, bass * envelope(t, .013, .12), .088)
        if 5 <= bar <= 13:
            for i in (1, 3, 5, 7):
                t = timeline(.16)
                n = rng.standard_normal(len(t))
                put(start + i * BEAT / 2, np.diff(n, prepend=0) * envelope(t, .002, .025), .027, .35 - (i % 4) * .18)
            for i in (1, 3):
                t = timeline(.24)
                tap = smooth_noise(t, 6) * envelope(t, .002, .054)
                put(start + i * BEAT, tap, .078, -.13)

    for start, x, _y, _angle, _v, tint in FIREWORKS:
        start /= 1000
        pan = (x - 1150) / 800
        t = timeline(.77)
        lift = np.sin(TAU * (82 * t + 117 * t * t + 126 * t ** 3))
        put(start, (lift * .25 + smooth_noise(t, 7)) * np.sin(np.pi * t / .77) ** 1.5, .113, pan)
        pop = start + .76
        t = timeline(.87)
        low = np.sin(TAU * (44 * t + 3 * (-np.expm1(-27 * t))))
        put(pop, (low * .75 + smooth_noise(t, 7)) * envelope(t, .002, .16), .25, pan)
        melody = {'gold': (76, 81, 84), 'mint': (74, 79, 83), 'rose': (72, 79, 88)}[tint]
        for j, note in enumerate(melody):
            ping(pop + .04 + j * .073, note, .084 - .016 * j, float(np.clip(pan + (j - 1) * .19, -.95, .95)))
    for i, (_name, _x, _y, _r, start, _end, *_rest) in enumerate(FIELDS):
        at = start / 1000
        t = timeline(1.35)
        b = np.sin(TAU * (62 * t + 41 * t * t)) + .22 * np.sin(TAU * (120 * t + 34 * t * t))
        put(at, b * envelope(t, .049, .39), .11, (i - 1) * .57)
        ping(at + .18, (64, 69, 72)[i], .086, (i - 1) * -.4)
    for i, note in enumerate((69, 72, 76, 79, 84)):
        ping(21.74 + i * .145, note, .095, (i - 2) * .31)
    for at in ATLAS_BIRTHS:
        for j, note in enumerate((72, 76, 84)):
            ping(at / 1000 + j * .063, note, .074 - j * .013, (j - 1) * .5, length=1.6)
    for j, note in enumerate((57, 64, 69, 72)):
        ping(34.48 + .083 * j, note, .082 - .010 * j, (j - 1.5) * .3, length=1.58)

    t = timeline(DURATION)
    stereo *= (np.clip(t / .5, 0, 1) * np.clip((DURATION - t) / .8, 0, 1) ** 1.65)[:, None]
    stereo = np.tanh(stereo * 1.5)
    stereo *= 0.89 / np.max(np.abs(stereo))
    data = np.rint(stereo * 32767).astype('<i2')
    with wave.open(str(path), 'wb') as target:
        target.setparams((2, 2, RATE, 0, 'NONE', 'not compressed'))
        target.writeframes(data.tobytes())
