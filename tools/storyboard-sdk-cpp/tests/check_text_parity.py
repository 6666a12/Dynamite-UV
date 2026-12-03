"""Build and sample a two-bake managed/native scene. Requires C++20, .NET and stock Python."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

SDK = Path(__file__).resolve().parents[1]
FIXTURE = SDK / 'tests' / 'text-parity'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--compiler', default='clang++')
    args = parser.parse_args()
    compiler = shutil.which(args.compiler)
    if not compiler:
        parser.error('C++ compiler not found: ' + args.compiler)
    env = os.environ.copy()
    env['PATH'] = str(Path(compiler).parent) + os.pathsep + env.get('PATH', '')
    with tempfile.TemporaryDirectory(prefix='uv-text-parity-') as tmp:
        work = Path(tmp).resolve()

        def run(*argv):
            subprocess.run(argv, cwd=work, env=env, check=True)

        def build(project):
            dest = work / 'dotnet'
            run('dotnet', 'build', project, '-c', 'Release', '--artifacts-path', dest, '--nologo')
            return dest / 'bin' / project.stem / 'release' / (project.stem + '.dll')

        def compile_worker(src):
            binary = work / (src.stem + ('.exe' if os.name == 'nt' else ''))
            if Path(compiler).stem.lower() in ('cl', 'clang-cl'):
                run(compiler, '/nologo', '/EHsc', '/std:c++20', '/utf-8', '/I' + str(SDK / 'include'), src, '/Fe:' + str(binary))
            else:
                run(compiler, '-std=c++20', '-I', SDK / 'include', src, '-o', binary)
            return binary

        managed = build(FIXTURE / 'TextParity.csproj')
        host = build(SDK / 'host' / 'StoryboardCppHost.csproj')
        project = work / 'author'
        project.mkdir()
        run('dotnet', managed, 'build', project, work/'managed-out', sys.executable, FIXTURE/'fixture_baker.py')
        # Change the absolute author root, not the original spelling of either relative path.
        relocated = work / 'relocated author'
        shutil.copytree(project, relocated)
        run('dotnet', host, compile_worker(FIXTURE/'worker.cpp'), relocated, work/'cpp-out')
        run('dotnet', managed, 'verify', work/'managed-out', work/'cpp-out')
        one, = (project/'Verse').glob('*.png')
        expected = one.read_bytes()
        for out in ('managed-out', 'cpp-out'):
            for directory in ('Verse', 'Chorus'):
                if (work/out/'assets'/directory/one.name).read_bytes() != expected:
                    raise ValueError('published PNG mismatch')
        shutil.copytree(project/'Verse', relocated/'generated')
        run('dotnet', host, compile_worker(SDK/'examples'/'text_worker.cpp'), relocated, work/'example-out')
        print('PASS: dual-directory PNG bytes preserved and the native text example publishes its handoff')


if __name__ == '__main__':
    main()
