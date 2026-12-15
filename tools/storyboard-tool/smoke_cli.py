"""Exercise the built Storyboard CLI and its exit-code/JSON contract without Godot."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import wave

HERE = Path(__file__).resolve().parent


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--configuration', choices=('Debug', 'Release'), default='Debug')
    args = parser.parse_args()
    app = HERE / 'bin' / args.configuration / 'net9.0' / 'storyboard-tool.dll'

    def run(expected: int, *operands: str | Path) -> subprocess.CompletedProcess[str]:
        result = subprocess.run(['dotnet', str(app), *map(str, operands)], text=True,
                                encoding='utf-8', capture_output=True, timeout=30, check=False)
        require(result.returncode == expected, f'{operands}: {result.returncode} != {expected}\n{result.stdout}\n{result.stderr}')
        return result

    with tempfile.TemporaryDirectory(prefix='uvsb-cli-') as directory:
        root = Path(directory).resolve()
        scripts = root / 'storyboard'
        scripts.mkdir()
        source = scripts / 'cue.uvsb'
        source.write_text('storyboard 0\n', encoding='utf-8')
        meta = {'format': 'dynamite-uv-pack', 'formatVersion': 2, 'id': 'uvsb.cli-smoke',
                'revision': 1, 'title': 'UVSB CLI smoke', 'artist': 'Fixture', 'audio': 'tone.wav', 'charts': [
                    {'id': 'cue', 'difficulty': 'casual', 'unrated': True, 'charters': ['Fixture'], 'file': 'cue.json'},
                    {'id': 'unbound', 'difficulty': 'hard', 'unrated': True, 'charters': ['Fixture'], 'file': 'not-opened.json'}]}
        (root / 'meta.json').write_text(json.dumps(meta), encoding='utf-8')
        time = {'bar': 0, 'numerator': 0, 'denominator': 1}
        chart = {'format': 'dynamite-uv-chart', 'formatVersion': 2, 'chartId': 'cue', 'audioOffsetSec': 0,
                 'timing': {'bpms': [{'time': time, 'bpm': 120}]}, 'notesLeft': [], 'notesRight': [],
                 'notesCenter': [{'id': 'tap', 'type': 'tap', 'time': time, 'center': 2.5, 'width': 1}]}
        (root / 'cue.json').write_text(json.dumps(chart), encoding='utf-8')
        with wave.open(str(root / 'tone.wav'), 'wb') as stream:
            stream.setparams((1, 2, 8000, 0, 'NONE', 'not compressed'))
            stream.writeframes(b'\0' * 16000)
        (scripts / 'index.json').write_text('{"version":0,"charts":{"cue":"cue.uvsb","orphan":"not-opened.uvsb"}}', encoding='utf-8')

        def snapshot() -> dict[Path, bytes]:
            return {path.relative_to(root): hashlib.sha256(path.read_bytes()).digest()
                    for path in root.rglob('*') if path.is_file()}

        before = snapshot()
        require('check-pack' in run(0, '--help').stdout, 'help should name both commands')
        require('Usage:' in run(2, 'check-pack', root, '--chart', '--json').stderr, 'bad CLI usage must go to stderr')
        parsed = json.loads(run(0, 'check', source, '--json').stdout)
        require(parsed['isValid'] and not parsed['charts'] and 'Source only' in parsed['scope'], 'source-only report')
        missing = json.loads(run(1, 'check', scripts / 'missing.uvsb', '--json').stdout)
        require(not missing['isValid'] and missing['diagnostics'][0]['code'] == 'UVSB001', 'missing source report')
        result = json.loads(run(0, 'check-pack', root, '--json').stdout)
        statuses = [c['status'] for c in result['charts']]
        require(result['isValid'] and statuses == ['valid', 'notBound'] and
                result['charts'][0]['workingSet']['peakSlots'] == 0 and
                result['charts'][0]['recordingDurationSeconds'] == 1 and result['charts'][0]['playbackEndSeconds'] == 0 and
                result['charts'][1]['playbackEndSeconds'] is None and
                result['diagnostics'][0]['severity'] == 'warning', 'successful pack report with orphan warning')
        bad = json.loads(run(1, 'check-pack', root, '--chart', 'CUE', '--json').stdout)
        require(not bad['isValid'] and bad['diagnostics'][0]['jsonPointer'] == '/charts', 'exact chart filter')
        unbound = json.loads(run(1, 'validate-render', root, '--chart', 'unbound', '--json').stdout)
        require(not unbound['isValid'] and unbound['command'] == 'validate-render' and
                any(d['code'] == 'UVSB_RENDER' for d in unbound['diagnostics']), 'rendering needs a bound chart')
        require(before == snapshot(), 'the tool must not write to the pack')
        for relative, invalid_document, pointer in (
                ('meta.json', dict(meta, title='\ud800'), '/title'),
                ('cue.json', dict(chart, timing={'\ud800': 0}), '/timing'),
                ('cue.json', dict(chart, chartId='\ud800'), '/chartId')):
            path = root / relative
            original = path.read_bytes()
            try:
                path.write_text(json.dumps(invalid_document), encoding='utf-8')
                invalid = json.loads(run(1, 'check-pack', root, '--chart', 'cue', '--json').stdout)
                require(not invalid['isValid'] and any(item['code'] == 'UVSB102' and
                    item['jsonPointer'] == pointer for item in invalid['diagnostics']),
                    f'invalid Unicode in {relative} must retain its JSON location')
            finally:
                path.write_bytes(original)
        source.write_text('storyboard 1\n', encoding='utf-8')
        invalid = json.loads(run(1, 'check-pack', root, '--chart', 'cue', '--json').stdout)
        require(invalid['charts'][0]['status'] == 'invalid' and
                invalid['charts'][0]['recordingDurationSeconds'] is None and
                invalid['charts'][0]['playbackEndSeconds'] is None and any(
            item['code'] == 'UVSB010' and item['chartId'] == 'cue' and item['line'] == 1
            for item in invalid['diagnostics']), 'bound source error must retain location and chart')
    print('STORYBOARD CLI PASS: help, read-only source/pack checks, exact filter, warnings, JSON, exit codes')


if __name__ == '__main__':
    main()
