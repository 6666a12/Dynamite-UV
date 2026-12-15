"""Opt-in Godot GPU checks. Run after building storyboard-tool in Debug."""
from pathlib import Path
import struct
import subprocess
import tempfile
import json


ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'tools/storyboard-tool/bin/Debug/net9.0/storyboard-tool.dll'


def run(pack: Path, expected: str = '') -> dict:
    result = subprocess.run(['dotnet', str(APP), 'validate-render', str(pack), '--chart', 'switchyard', '--json'],
                            cwd=ROOT, text=True, encoding='utf-8', capture_output=True, timeout=270, check=False)
    report = json.loads(result.stdout)
    if (result.returncode != int(bool(expected)) or report['isValid'] != (not expected) or
            report['charts'][0]['status'] != ('invalid' if expected else 'valid')):
        raise RuntimeError(result.stdout + result.stderr)
    for key in ('recordingDurationSeconds', 'playbackEndSeconds'):
        if (report['charts'][0][key] is None) != bool(expected):
            raise RuntimeError(result.stdout)
    if not expected:
        return report
    issue = next(d for d in report['diagnostics'] if d['severity'] == 'error')
    if issue['code'] != 'UVSB_RENDER' or expected not in issue['message'] or issue['chartId'] != 'switchyard':
        raise RuntimeError(str(issue))
    return issue


def main() -> None:
    with tempfile.TemporaryDirectory(prefix='UVSB render ') as folder:
        pack = Path(folder) / 'stage pack'
        subprocess.run(['dotnet', 'run', '--project', 'tools/storyboard-sdk-demo', '--no-restore', '--',
                        str(pack), '--ensemble'], cwd=ROOT, check=True)
        run(pack)
        script = pack / 'storyboard/scene.uvsb'
        shader = pack / 'storyboard/assets/split.gdshader'
        model = pack / 'storyboard/assets/diamond.glb'
        code = shader.read_text(encoding='utf-8')
        shader.write_text(code.replace('c.g *= gain;', 'c.g = ;'), encoding='utf-8')
        issue = run(pack, 'split')
        if issue['sourceName'] != 'storyboard/assets/split.gdshader' or issue['line'] != 6:
            raise RuntimeError(str(issue))
        shader.write_text(code.replace('float gain;', 'vec2 gain;').replace('*= gain;', '*= gain.x;'), encoding='utf-8')
        run(pack, 'does not match Vector2')
        shader.write_text(code, encoding='utf-8')
        scene = script.read_text(encoding='utf-8')
        script.write_text(scene.replace('slot 0', 'slot 5'), encoding='utf-8')
        run(pack, 'GLB slot 5')
        script.write_text(scene, encoding='utf-8')
        # Two primitives in a single GLB mesh become two independently addressable surfaces.
        original = model.read_bytes()
        length = struct.unpack_from('<I', original, 12)[0]
        document = json.loads(original[20:20+length])
        def write_model() -> None:
            data = json.dumps(document).encode()
            data += b' ' * (-len(data) % 4)
            payload = struct.pack('<I4s', len(data), b'JSON') + data + original[20+length:]
            model.write_bytes(original[:8] + struct.pack('<I', 12 + len(payload)) + payload)

        clip = document['animations'][0]
        name, clip['name'] = clip['name'], '\ud800'
        write_model()
        result = subprocess.run(['dotnet', str(APP), 'check-pack', str(pack), '--chart', 'switchyard', '--json'],
                                cwd=ROOT, text=True, encoding='utf-8', capture_output=True, timeout=30)
        report = json.loads(result.stdout)
        if result.returncode != 1 or report['isValid'] or not any(
                d['code'] == 'UVSB100' and d['objectId'] == 'gem' and d['chartId'] == 'switchyard' and
                d['line'] > 1 and d['column'] > 1 and 'diamond.glb' in d['message'] for d in report['diagnostics']):
            raise RuntimeError(result.stdout + result.stderr)
        clip['name'] = name
        primitives = document['meshes'][0]['primitives']
        primitives.append(primitives[0])
        write_model()
        script.write_text(scene.replace('slot 0 "gold"', 'slot 0 "gold"; slot 1 "ice"'), encoding='utf-8')
        run(pack)
        script.write_text(scene, encoding='utf-8')
        model.write_bytes(original.replace(b'"POSITION":0', b'"POSITION":9'))
        run(pack, 'diamond.glb')
    print('RENDER PASS: valid scene, shader source line, uniform type, GLB Unicode, slots, import errors and durations')


if __name__ == '__main__':
    main()
