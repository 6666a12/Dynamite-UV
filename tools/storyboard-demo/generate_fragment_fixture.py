"""Generate a local v2.0 pack with reference and expanded Storyboard samples."""

import argparse
from pathlib import Path

from generate import chart_data, prepare_output, put_json, put_text
from music import write_music

HERE = Path(__file__).resolve().parent
DEFAULT_OUTPUT = HERE.parents[1] / '.tmp' / 'storyboard-demo' / 'fragment-fixture'
SCRIPT_DIR = HERE / 'fixtures' / 'fragments'
VARIANTS = (('fragment-refs', 'FRAGMENT REFERENCES'), ('fragment-expanded', 'MANUAL EXPANSION'))


def generate(output: Path) -> None:
    prepare_output(output)
    (output / 'charts').mkdir()
    storyboard = output / 'storyboard'
    storyboard.mkdir()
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
                                   'id': 'fixture.storyboard-fragment', 'revision': 1,
                                   'title': 'Prism Relay: Fragment Study', 'artist': 'Atlas Lab Fixture',
                                   'audio': 'audio.wav', 'preview': {'startSec': 8, 'durationSec': 4},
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
    print(f'Generated Storyboard fragment fixture: {options.output.resolve()}')
    print('Chart IDs: ' + ', '.join(chart_id for chart_id, _ in VARIANTS))


if __name__ == '__main__':
    main()
