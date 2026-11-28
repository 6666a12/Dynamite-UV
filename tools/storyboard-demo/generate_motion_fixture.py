"""Generate the two original Storyboard motion samples as a separate local v2.0 pack."""

import argparse
from pathlib import Path

from PIL import Image

from artwork import Plate
from generate import chart_data, prepare_output, put_json, put_text
from music import write_music

HERE = Path(__file__).resolve().parent
DEFAULT_OUTPUT = HERE.parents[1] / '.tmp' / 'storyboard-demo' / 'motion-fixture'
SCRIPT_DIR = HERE / 'fixtures' / 'motion'
VARIANTS = (('cross-bpm-easing', 'CROSS-BPM EASING'), ('animated-window', 'ANIMATED WINDOW'))
# The plate covers the overlap of both rectangles even at the furthest offset.
GRATICULE_SIZE = (520, 360)


def write_graticule(path: Path) -> None:
    width, height = GRATICULE_SIZE
    plate = Plate(width, height, '#1C4056')
    for x in range(0, width, 16):
        color = '#478094' if x % 64 == 0 else '#2E637A'
        plate.line([(x, 0), (x, height)], color)
    for y in range(0, height, 16):
        color = '#478094' if y % 64 == 0 else '#2E637A'
        plate.line([(0, y), (width, y)], color)
    joints = [(104, 244), (168, 132), (288, 132), (362, 196)]
    plate.line([(0, 244), *joints, (width, 196)], '#77EBD4', 4)
    for x, y in joints:
        plate.ellipse((x - 5, y - 5, x + 5, y + 5), '#FFAA60')
    with path.open('xb') as stream:
        plate.finish().save(stream, format='PNG')
    with Image.open(path) as image:
        if image.size != GRATICULE_SIZE or image.mode != 'RGBA':
            raise ValueError(f'unexpected graticule PNG dimensions or mode: {path}')
        image.verify()


def generate(output: Path) -> None:
    prepare_output(output)
    charts = output / 'charts'
    storyboard = output / 'storyboard'
    assets = storyboard / 'assets'
    charts.mkdir()
    assets.mkdir(parents=True)
    write_graticule(assets / 'graticule.png')
    write_music(output / 'audio.wav')

    gameplay = chart_data()
    entries, bindings = [], {}
    for chart_id, label in VARIANTS:
        chart_file, script_file = f'charts/{chart_id}.json', f'{chart_id}.uvsb'
        put_json(output / chart_file, {'format': 'dynamite-uv-chart', 'formatVersion': 2,
                                       'chartId': chart_id, **gameplay})
        put_text(storyboard / script_file, (SCRIPT_DIR / script_file).read_text(encoding='utf-8'))
        entries.append({'id': chart_id, 'difficulty': 'custom', 'difficultyKey': label, 'unrated': True,
                        'charters': ['Atlas Lab Fixture'], 'file': chart_file})
        bindings[chart_id] = script_file

    put_json(storyboard / 'index.json', {'version': 0, 'charts': bindings})
    put_json(output / 'meta.json', {'format': 'dynamite-uv-pack', 'formatVersion': 2,
                                   'id': 'fixture.storyboard-motion', 'revision': 1,
                                   'title': 'Prism Relay: Motion Study', 'artist': 'Atlas Lab Fixture',
                                   'audio': 'audio.wav', 'preview': {'startSec': 7, 'durationSec': 6},
                                   'charts': entries})


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT, metavar='EMPTY_PACK_DIR',
                        help=f'create the pack in a new or empty directory (default: {DEFAULT_OUTPUT})')
    options = parser.parse_args()
    try:
        generate(options.output)
    except (OSError, ValueError) as error:
        parser.exit(1, f'error: {error}\n')
    print(f'Generated Storyboard motion fixture: {options.output.resolve()}')
    print('Chart IDs: ' + ', '.join(chart_id for chart_id, _ in VARIANTS))


if __name__ == '__main__':
    main()
