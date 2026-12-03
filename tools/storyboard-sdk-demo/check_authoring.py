"""Build fresh author samples and sample their published packs; no Godot or user data."""
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from unittest.mock import patch

import material_inputs

ROOT = Path(__file__).resolve().parents[2]


def run(*command):
    subprocess.run(command, check=True, cwd=ROOT)


def main():
    py = sys.executable
    run(py, '-B', '-m', 'unittest', 'discover', '-s', 'tools/storyboard-text', '-p', 'test_*.py')
    demo = ('dotnet', 'run', '-c', 'Release', '--no-build', '--project', 'tools/storyboard-sdk-demo', '--')
    check = ('dotnet', 'run', '-c', 'Release', '--no-build', '--project', 'tools/core-tests', '--')
    for project in ('tools/storyboard-sdk-demo', 'tools/core-tests'):
        run('dotnet', 'build', '-c', 'Release', project)
    with TemporaryDirectory(prefix='du-author-samples-') as directory:
        root = Path(directory)
        inputs = root / 'inputs'
        # A decoder/render error after the first file must permit a retry at the same destination.
        with patch.object(material_inputs, 'artwork', side_effect=ValueError('fixture failure')):
            try:
                material_inputs.write_inputs(inputs)
            except ValueError as exc:
                if str(exc) != 'fixture failure':
                    raise
            else:
                raise AssertionError('expected the simulated preparation failure')
        material_inputs.write_inputs(inputs)
        run(py, '-B', 'tools/storyboard-demo/generate_text_fixture.py', '--output', root / 'type')
        run(*demo, root / 'sweep', '--sweep')
        run(*check, '--storyboard-author-samples', root / 'type', root / 'sweep')
        run(*demo, root / 'gallery', '--typography', py)
        run(*check, '--storyboard-typography', root / 'gallery')
        run(*demo, root / 'materials', '--typography-materials', py,
            inputs / 'Orbitron-Variable.ttf', inputs / 'circuit-foil.png')
        run(*check, '--storyboard-typography-materials', root / 'materials')


if __name__ == '__main__':
    main()
