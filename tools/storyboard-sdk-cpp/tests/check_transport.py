"""Standalone transport failures and atomic-output regression. No Godot, dependencies, or pack input."""
from pathlib import Path
import argparse
import base64
import os
import re
import shutil
import signal
import struct
import subprocess
import tempfile
import time
import zlib

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
# Not the SDK's spelling: comments, Unicode, CRLF, tabs, semicolons, leading signs/zeros,
# a KDL escape inside the path, reordered parameters, and no final newline.
AUTHORED = ('  // C++ authored: \u03b1\r\n'
            'storyboard\t0 ;   // preserve this spacing\r\n'
            'asset\t"ice" file = "assets/\\u{69}ce.png"; sprite "odd-sprite" clock = "media-ms" asset="ice" '
            '{ active until=+010 from=+0; }\r\n'
            'video-asset "signal" file="assets/signal.mp4"; video "cue" use="signal" at=0 until=500\r\n'
            '  // last line is deliberately unterminated').encode('utf-8')


def prepare_assets(author: Path) -> None:
    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    png = (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', 1, 1, 8, 6, 0, 0, 0)) +
           chunk(b'IDAT', zlib.compress(b'\0\xff\xff\xff\xff')) + chunk(b'IEND', b''))
    (author / 'ice.png').write_bytes(png)
    (author / 'frost.png').write_bytes(png)
    video = base64.b64decode((HERE.parent / 'examples/signal.mp4.base64').read_bytes())
    (author / 'signal.mp4').write_bytes(video)
    (author / 'spare.mp4').write_bytes(video)
    (author / 'authored.uvsb').write_bytes(AUTHORED)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--compiler', required=True, help='existing C++20 clang++ or g++ driver')
    parser.add_argument('--configuration', choices=('Debug', 'Release'), default='Release')
    parser.add_argument('--no-build', action='store_true', help='use the existing managed host binary')
    args = parser.parse_args()
    if not args.no_build:
        subprocess.run(['dotnet', 'build', str(HERE.parent / 'host/StoryboardCppHost.csproj'), '-c',
                        args.configuration], cwd=ROOT, check=True)
    host = HERE.parent / 'host/bin' / args.configuration / 'net9.0/StoryboardCppHost.dll'
    compiler = shutil.which(args.compiler) or args.compiler
    with tempfile.TemporaryDirectory(prefix='du-cpp-transport-') as temporary:
        root = Path(temporary).resolve(strict=True)
        author = root / 'author'
        author.mkdir()
        prepare_assets(author)
        exe = root / ('fault worker.exe' if os.name == 'nt' else 'fault worker')
        subprocess.run([compiler, '-std=c++20', '-O2', str(HERE / 'worker_faults.cpp'), '-o', str(exe)], check=True)
        common = ['dotnet', str(host), str(exe), str(author)]
        cases = {
            'no-handshake': ('protocol hex',), 'wrong-version': ('protocol v3 handshake',), 'truncated': ('Truncated',),
            'huge': ('size limit',), 'missing-done': ('complete scene',), 'wrong-utf8': ('invalid UTF-8',),
            'huge-chunk': ('size limit',), 'empty-chunk': ('nonempty scene chunk',), 'query-during-scene': ('scene terminator',),
            'missing-end': ('complete scene',), 'duplicate-scene': ('Only done or fail',),
            'fail-during-scene': ('partial transfer failure',), 'unknown': ('Unknown or out-of-order',),
            'author-error': ('test exception',), 'unbound-query': ('without a bound chart',), 'unsafe-asset': ('../bad.png',),
            'no-scene': ('out-of-order',), 'unfinished-geometry': ('SourceCheck: scene.uvsb:2:', 'UVSB020', 'bad'),
            'unknown-hud': ('SourceCheck: scene.uvsb:2:', 'UVSB080', "Unknown HUD target 'no-such-target'"),
            'declared-asset': ('SourceCheck: scene.uvsb:2:', 'UVSDK004', "Image asset 'ice' was not registered"),
            'mismatched-asset': ('SourceCheck: scene.uvsb:2:', 'UVSDK004', "ice", "registered export path 'assets/ice.png'"),
            'declared-video': ('SourceCheck: scene.uvsb:2:', 'UVSDK004', "Video asset 'signal' was not registered"),
            'mismatched-video': ('SourceCheck: scene.uvsb:2:', 'UVSDK004', "signal", "registered export path 'assets/signal.mp4'"),
            'crop-bounds': ('SourceCheck: scene.uvsb:3:', 'UVSB051', 'oversized', 'outside asset dimensions'),
            'video-bounds': ('SourceCheck: scene.uvsb:3:', 'UVSB106', 'overrun', 'extends past source'),
            'trailing': ('after done',), 'crash-after-done': ('code 7',), 'stall': ('timed out',),
        }
        for case, evidence in cases.items():
            (author / 'fault.txt').write_text(case, encoding='ascii')
            output = root / ('output-' + case)
            started = time.monotonic()
            run = subprocess.run([*common, str(output), '--timeout-ms', '500' if case == 'stall' else '15000'],
                                 capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=20)
            missing = [text for text in evidence if text.lower() not in run.stderr.lower()]
            if run.returncode != 1 or missing or output.exists():
                raise RuntimeError(f'{case}: code={run.returncode}, stderr={run.stderr!r}, missing={missing}, output={output.exists()}')
            if list(root.glob('.uvsb-build-*')):
                raise RuntimeError(f'{case}: staging leaked')
            if case == 'stall' and time.monotonic() - started > 8:
                raise RuntimeError('worker timeout did not promptly exit')
            print('PASS', case)
        (author / 'fault.txt').write_text('cancel', encoding='ascii')
        cancelled = root / 'output-cancelled'
        options = {'creationflags': subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == 'nt' else {'start_new_session': True}
        with subprocess.Popen([*common, str(cancelled), '--timeout-ms', '15000'], stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, **options) as run:
            try:
                deadline = time.monotonic() + 8
                while not (author / 'worker.ready').exists() and run.poll() is None and time.monotonic() < deadline:
                    time.sleep(.025)
                if not (author / 'worker.ready').exists():
                    raise RuntimeError('cancel worker did not reach its open protocol wait')
                run.send_signal(signal.CTRL_BREAK_EVENT if os.name == 'nt' else signal.SIGINT)
                stdout, stderr = run.communicate(timeout=8)
                if run.returncode != 130 or cancelled.exists() or list(root.glob('.uvsb-build-*')):
                    raise RuntimeError(f'cancel: code={run.returncode}, stdout={stdout!r}, stderr={stderr!r}')
            finally:
                if run.poll() is None:
                    run.kill()
        print('PASS cancellation')
        (author / 'fault.txt').write_text('valid', encoding='ascii')
        output = root / 'new output'
        subprocess.run([*common, str(output), '--seed', '18446744073709551615'], check=True, timeout=20)
        expected = {'scene.uvsb': AUTHORED, 'assets/ice.png': (author / 'ice.png').read_bytes(),
                    'assets/signal.mp4': (author / 'signal.mp4').read_bytes()}

        def published():
            return {p.relative_to(output).as_posix(): p.read_bytes() for p in output.rglob('*') if p.is_file()}

        if published() != expected or list(root.glob('.uvsb-build-*')):
            raise RuntimeError('raw authored scene or declared original media differs; unused assets must not be copied')
        print('PASS authored bytes and asset RPC responses')
        collision = subprocess.run([*common, str(output)], capture_output=True, timeout=20)
        if collision.returncode != 1 or published() != expected or list(root.glob('.uvsb-build-*')):
            raise RuntimeError('output collision replaced the original or leaked staging')
        print('PASS output collision')
        facade = root / ('author values.exe' if os.name == 'nt' else 'author values')
        subprocess.run([compiler, '-std=c++20', '-O2', '-Wall', '-Wextra', '-Wpedantic', '-Werror',
                        '-I', str(HERE.parent / 'include'), str(HERE / 'author_semantics.cpp'), '-o', str(facade)], check=True)
        for mode, diagnostic in [('exact', None), ('large', None), ('escaped-ease', None), ('escaped-ease-over', 'token is too long'),
                                 ('unused-region-trim', 'Storyboard ID'), ('unused-region-format', 'Storyboard ID'),
                                 ('unused-region-tag', 'Storyboard ID'),
                                 ('nonfinite', 'finite'),
                                 ('caught-callback', 'intentional callback exception'),
                                 ('caught-instances', 'second instance failed'),
                                 ('duplicate-anchor', 'Duplicate placement anchor key'),
                                 ('anchor-budget', 'Total clip repetition limit exceeded'),
                                 ('anchor-end', 'Clip series end exceeds the timeline limit'),
                                 ('grid-index', 'Grid cell index 1 is out of range'),
                                 ('grid-bounds', 'Grid sheet does not fit'),
                                 ('grid-duration', 'Sequence duration limit exceeded')]:
            (author / 'fault.txt').write_text(mode, encoding='ascii')
            target = root / ('facade-' + mode)
            run = subprocess.run(['dotnet', str(host), str(facade), str(author), str(target)],
                                 capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=20)
            if diagnostic is None:
                if run.returncode != 0:
                    raise RuntimeError(f'{mode}: code={run.returncode}, stderr={run.stderr!r}')
                content = (target / 'scene.uvsb').read_bytes()
                if mode == 'exact' and content != b'storyboard 0\n':
                    raise RuntimeError('exact-value checks unexpectedly generated scene content')
                if mode == 'large' and not (len(content) > 4 * 1024 * 1024
                                            and len(re.findall(rb'(?m)^[ \t]*key[ \t]', content)) == 12_010
                                            and content.count('\u3000'.encode('utf-8')) == 900 * 1600):
                    raise RuntimeError('large scene lost bytes, keys or multi-byte formula characters')
            elif run.returncode != 1 or diagnostic not in run.stderr or target.exists() or list(root.glob('.uvsb-build-*')):
                raise RuntimeError(f'{mode}: code={run.returncode}, stderr={run.stderr!r}, output={target.exists()}')
            print('PASS', mode)
        print('STORYBOARD CPP TRANSPORT PASS')


if __name__ == '__main__':
    main()
