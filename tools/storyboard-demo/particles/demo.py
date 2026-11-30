#!/usr/bin/env python3
"""Prepare or validate AFTERLIGHT. Neither command launches Godot."""
import argparse
import hashlib
import json
import subprocess
import wave
from fractions import Fraction
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from artwork import font, write_art
from choreography import CHECKPOINTS, DURATION, FPS, FRAMES, HEIGHT, WIDTH, write_score
from music import RATE, write_music

REPO = Path(__file__).resolve().parents[3]
DEFAULT_ROOT = REPO / '.tmp' / 'afterlight-particles'
DEFAULT_VIDEO = DEFAULT_ROOT / 'AFTERLIGHT - UVSB Particle Studies 1080p60.mp4'


def run(*argv):
    return subprocess.check_output([str(s) for s in argv])


def require(ok, message):
    if not ok:
        raise ValueError(message)


def checkpoint_manifest():
    return [{'name': name, 'frame': frame, 'seconds': frame / FPS} for name, frame in CHECKPOINTS]


def prepare(bundle):
    assets = bundle / 'assets'
    assets.mkdir(parents=True, exist_ok=True)
    write_score(bundle / 'afterlight.uvsb')
    write_art(assets)
    write_music(bundle / 'afterlight.wav')
    (bundle / 'checkpoints.json').write_text(json.dumps(checkpoint_manifest(), indent=2) + '\n', encoding='utf-8')
    print(f'AFTERLIGHT bundle: {bundle}')
    print(f'{WIDTH}x{HEIGHT} / {FPS} fps / {DURATION}s / {FRAMES} frames; {len(CHECKPOINTS)} checkpoints')


def read_rgb(path):
    with Image.open(path) as im:
        require(im.size == (WIDTH, HEIGHT), f'Wrong checkpoint size: {path}')
        return np.asarray(im.convert('RGB'), dtype=np.int16)


def pixels(image, bounds, predicate):
    x0, y0, x1, y1 = bounds
    rgb = image[y0:y1, x0:x1]
    return int(np.count_nonzero(predicate(rgb[..., 0], rgb[..., 1], rgb[..., 2])))


def atlas_checks(image):
    def trap(r, g, b):
        return (r > 150) & (r - g > 75) & (b - g > 37)

    def cyan(r, g, b):
        return (g > 74) & (g - r > 48) & (b - r > 54)

    src = pixels(image, (142, 547, 638, 710), trap)
    left = (795, 492, 1240, 766)
    right = (1335, 492, 1780, 766)
    leak = pixels(image, left, trap) + pixels(image, right, trap)
    off, on = pixels(image, left, cyan), pixels(image, right, cyan)
    require(src > 10_000, 'The full-atlas inset is missing its conspicuous magenta neighbors.')
    require(leak < 24, f'Magenta from the atlas appears in live specimen panels ({leak} px).')
    require(on - off >= 100, f'The glow-on specimen did not add visible cyan edge pixels (off {off}, on {on}).')
    return {'neighbor_pixels': src, 'leak_pixels': leak, 'cyan_off': off, 'cyan_on': on}


def audio_source(bundle):
    audio = bundle / 'afterlight.wav'
    with wave.open(str(audio), 'rb') as src:
        require((src.getnchannels(), src.getsampwidth(), src.getframerate(), src.getnframes()) ==
                (2, 2, RATE, DURATION * RATE), 'Original WAV is not exactly 36 s of 48 kHz stereo PCM.')
        pcm = np.frombuffer(src.readframes(src.getnframes()), dtype='<i2').astype(np.float32) / 32768
        require(float(np.max(np.abs(pcm))) > .4 and float(np.sqrt(np.mean(pcm ** 2))) > .06,
                'Unexpectedly quiet source audio.')
    return hashlib.sha256(audio.read_bytes()).hexdigest()


def make_contact_sheet(paths, target):
    w, h = 640, 360
    sheet = Image.new('RGB', (2 * w, ((len(paths) + 1) // 2) * (h + 38)), '#080F19')
    draw = ImageDraw.Draw(sheet)
    for i, (info, png) in enumerate(paths):
        pos = ((i % 2) * w, (i // 2) * (h + 38))
        with Image.open(png) as frame:
            sheet.paste(frame.resize((w, h), Image.Resampling.LANCZOS), pos)
        label = f'{info["name"]}  /  {info["seconds"]:05.2f} s  /  {info["frame"]:04d}'
        draw.text((pos[0] + 13, pos[1] + h + 9), label, font=font(17, 'mono'), fill='#C8DFED')
    sheet.save(target)


def validate(video, bundle, ffmpeg, ffprobe, start, count):
    require(0 <= start < FRAMES and 0 < count <= FRAMES - start, 'Frame range must lie inside [0,2160).')
    require(video.is_file(), f'Recording does not exist: {video}')
    want_duration = count / FPS
    probe = json.loads(run(ffprobe, '-v', 'error', '-count_frames', '-show_streams', '-show_format', '-of', 'json', video))
    streams = probe['streams']
    require(len(streams) == 2, 'Expected exactly one video and one audio stream.')
    visual, audio = streams
    require((visual['codec_name'], visual['width'], visual['height'], visual['pix_fmt']) ==
            ('h264', WIDTH, HEIGHT, 'yuv420p'), 'Expected 1080p H.264 yuv420p.')
    require(all(visual.get(tag) == 'bt709' for tag in ('color_space', 'color_transfer', 'color_primaries')),
            'Expected BT.709 metadata.')
    require(all(Fraction(visual[rate]) == FPS for rate in ('r_frame_rate', 'avg_frame_rate')), 'Expected CFR 60 fps.')
    require(int(visual['nb_read_frames']) == count and int(visual['nb_frames']) == count, 'Wrong decoded or indexed frame count.')
    require(abs(float(visual['start_time'])) < 1e-6 and abs(float(visual['duration']) - want_duration) < 1e-5,
            'Unexpected video PTS origin or duration.')
    require(audio['codec_name'] == 'aac' and int(audio['sample_rate']) == RATE and audio['channels'] == 2,
            'Expected 48 kHz stereo AAC.')
    require(abs(float(audio['start_time'])) < .002 and abs(float(audio['duration']) - want_duration) < .04,
            'Unexpected audio PTS origin or duration.')
    require(abs(float(probe['format']['duration']) - want_duration) < .04, 'Wrong output container duration.')
    run(ffmpeg, '-hide_banner', '-v', 'error', '-xerror', '-i', video, '-map', '0:v:0', '-map', '0:a:0', '-f', 'null', '-')

    report = {'video': str(video), 'width': WIDTH, 'height': HEIGHT, 'fps': FPS, 'frames': count,
              'start_frame': start, 'duration_seconds': want_duration, 'video_codec': 'h264', 'audio_codec': 'aac',
              'source_wav_sha256': audio_source(bundle), 'checkpoints': []}
    raw = video.with_name(video.stem + '-raw')
    chosen = [c for c in checkpoint_manifest() if start <= c['frame'] < start + count]
    paths = []
    if chosen:
        selection = '+'.join(f'eq(n,{item["frame"] - start})' for item in chosen)
        decoded = run(ffmpeg, '-v', 'error', '-xerror', '-i', video, '-an', '-vf', f"select='{selection}'",
                      '-fps_mode', 'passthrough', '-pix_fmt', 'rgb24', '-threads:v', '1', '-f', 'rawvideo', 'pipe:1')
        require(len(decoded) == len(chosen) * WIDTH * HEIGHT * 3, 'Could not decode every selected frame.')
        frames = np.frombuffer(decoded, dtype=np.uint8).reshape(len(chosen), HEIGHT, WIDTH, 3)
        for i, item in enumerate(chosen):
            path = raw / f'{item["frame"]:04d}-{item["name"]}.png'
            drawn = read_rgb(path)
            # Broad bounds intentionally tolerate H.264 chroma subsampling while rejecting the wrong
            # checkpoint frame, a solid readback, or a gross color/format mismatch.
            mae = float(np.abs(drawn - frames[i]).mean())
            require(mae < 5.0, f'Checkpoint differs from capture: {path.name} (MAE {mae:.3f}).')
            require(float(drawn.std()) > 11, f'Checkpoint appears blank: {path.name}')
            evidence = {**item, 'capture_png': str(path), 'encoded_rgb_mae': round(mae, 3)}
            if 'edge-glow' in item['name']:
                evidence['atlas'] = atlas_checks(drawn)
            paths.append((item, path))
            report['checkpoints'].append(evidence)
            print(f'  frame {item["frame"]:04d}  {item["name"]:<24} RGB MAE={mae:.3f}')
    if paths:
        sheet = video.with_name(video.stem + '-checkpoints.jpg')
        make_contact_sheet(paths, sheet)
        report['contact_sheet'] = str(sheet)
    proof = video.with_name(video.stem + '-verification.json')
    proof.write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(f'PASS: {count} frames at {FPS} fps, {want_duration:.6f} s, H.264 + AAC; {len(chosen)} checkpoints')
    print(f'Proof: {proof}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(required=True, dest='mode')
    p = commands.add_parser('prepare', help='generate canonical UVSB, original PNGs and music')
    p.add_argument('--bundle', type=Path, default=DEFAULT_ROOT / 'bundle')
    p = commands.add_parser('verify', help='verify the encoded file, source audio and native checkpoints')
    p.add_argument('--video', type=Path, default=DEFAULT_VIDEO)
    p.add_argument('--bundle', type=Path, default=DEFAULT_ROOT / 'bundle')
    p.add_argument('--ffmpeg', default='ffmpeg')
    p.add_argument('--ffprobe', default='ffprobe')
    p.add_argument('--slice', type=int, nargs=2, metavar=('START', 'COUNT'), default=(0, FRAMES))
    args = parser.parse_args()
    try:
        if args.mode == 'prepare':
            prepare(args.bundle.resolve())
        else:
            validate(args.video.resolve(), args.bundle.resolve(), args.ffmpeg, args.ffprobe, *args.slice)
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError) as exc:
        parser.exit(1, f'AFTERLIGHT: {exc}\n')


if __name__ == '__main__':
    main()
