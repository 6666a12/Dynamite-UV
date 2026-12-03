"""Windows GPU regression: check gameplay Dim after composition, not source textures or node properties."""
import argparse
import os
from pathlib import Path
import subprocess
import wave

from PIL import Image
from generate import put_json, put_text
from verify_windows import GODOT, ROOT


def fixture(pack):
    (pack / 'storyboard').mkdir(parents=True)
    (pack / 'charts').mkdir()
    with wave.open(str(pack / 'tone.wav'), 'wb') as wav:
        wav.setparams((1, 2, 8000, 0, 'NONE', 'not compressed'))
        wav.writeframes(bytes(2 * 8000 * 10))
    put_json(pack / 'meta.json', {'format': 'dynamite-uv-pack', 'formatVersion': 2, 'id': 'fixture.dim', 'revision': 1,
             'title': 'Dim probe', 'artist': 'QA', 'audio': 'tone.wav', 'charts': [{'id': 'dim', 'difficulty': 'casual',
             'unrated': True, 'charters': ['QA'], 'file': 'charts/dim.json'}]})
    at = lambda bar: {'bar': bar, 'numerator': 0, 'denominator': 1}
    put_json(pack / 'charts/dim.json', {'format': 'dynamite-uv-chart', 'formatVersion': 2, 'chartId': 'dim',
             'audioOffsetSec': 0, 'timing': {'bpms': [{'time': at(0), 'bpm': 120}]}, 'notesLeft': [], 'notesRight': [],
             'notesCenter': [{'id': 'late', 'time': at(4), 'type': 'tap', 'center': 2, 'width': 1}]})
    put_json(pack / 'storyboard/index.json', {'version': 0, 'charts': {'dim': 'dim.uvsb'}})
    put_text(pack / 'storyboard/dim.uvsb', '''storyboard 0
backdrop mode="replace" color="#204060"
shape "additive" kind="rect" clock="media-ms" width=120 height=120 {
    active from=0 until=9000
    base "blend" "add"
    base "tint" "#805020"
    base "position.x" 960
    base "position.y" 540
}
''')


def sample(path):
    # 16:9 logical viewport; sample well inside the solid additive quad and an opaque judgment line.
    with Image.open(path) as source:
        rgb = source.convert('RGB')
        return tuple(rgb.getpixel((int(x * rgb.width / 1920), int(y * rgb.height / 1080)))
                     for x, y in ((720, 540), (960, 540), (184, 540)))


def near(a, b, tolerance=3):
    return all(abs(x - y) <= tolerance for x, y in zip(a, b))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--godot', type=Path, default=GODOT)
    parser.add_argument('--output', type=Path, required=True, help='new evidence directory')
    args = parser.parse_args()
    out = args.output.resolve()
    engine = args.godot.resolve(strict=True)
    out.mkdir(parents=True, exist_ok=False)
    pack = out / 'pack'
    fixture(pack)
    for dim in (0, 50, 100):
        evidence = out / str(dim)
        profile = evidence / 'profile'
        profile.mkdir(parents=True)
        env = {k: v for k, v in os.environ.items() if not k.startswith(('DUV_', 'DYNAMITE_UNIVERSE_'))}
        env.update(APPDATA=str(profile), LOCALAPPDATA=str(profile), DU_DIM_PROFILE=str(profile), DU_DIM_OUTPUT=str(evidence),
                   DUV_VERIFY_PACK=str(pack), DUV_VERIFY_MODE='v2', DUV_VERIFY_AUTO='1', DUV_VERIFY_CHART_ID='dim',
                   DUV_BACKGROUND_DIM=str(dim))
        log = evidence / 'console.log'
        with log.open('xb') as stream:
            result = subprocess.run([engine, '--path', ROOT / 'client', '--windowed', '--resolution', '960x540',
                                     '--audio-driver', 'Dummy', '--fixed-fps', '60', '--script', Path(__file__).with_name('dim_pixels.gd').resolve()],
                                    env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=60)
        text = log.read_text(encoding='utf-8', errors='replace')
        if result.returncode or 'DIM_PIXELS_CAPTURED' not in text or 'STORYBOARD_LOAD' not in text or 'ERROR:' in text:
            raise RuntimeError(f'Dim {dim}: render failed; see {log}')
    values = {pose: [sample(out / str(dim) / (pose + '.png')) for dim in (0, 50, 100)] for pose in ('settled', 'entry')}
    for pose, (clear, half, black) in values.items():
        print(f'{pose}: background/additive/line at Dim 0, 50, 100: {values[pose]}', flush=True)
        for i in (0, 1):
            if not (max(clear[i]) > 30 and near(black[i], (0, 0, 0)) and near(half[i], tuple(v / 2 for v in clear[i]))):
                raise AssertionError(f'{pose}: incorrect Dim for background sample {i}')
    clear, half, black = values['settled']
    if not (near(clear[0], (32, 64, 96)) and clear[1][0] > clear[0][0] + 60 and
            min(clear[2]) > 12 and near(half[2], clear[2]) and near(black[2], clear[2])):
        raise AssertionError('Missing authored backdrop/additive sprite or Dim changed the foreground')
    if near(clear[1], values['entry'][0][1]):
        raise AssertionError('Entry callback did not fade the authored background')
    print('GAMEPLAY_DIM_PIXELS PASS')


if __name__ == '__main__':
    main()
