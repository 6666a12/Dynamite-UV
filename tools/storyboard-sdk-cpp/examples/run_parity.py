#!/usr/bin/env python3
"""Compare compiled storyboard behavior and non-script files from two independent emitters."""

import argparse
import base64
import difflib
import hashlib
import os
from pathlib import Path
import shlex
import shutil
import struct
import subprocess
import sys
import wave
import zlib

EXAMPLES = Path(__file__).resolve().parent
SDK = EXAMPLES.parent
CHART = "pulse"
SEED = 0x123456789ABCDEF0
MOVIE_SHA256 = "3ad0c078543d91b8ec7e49981f755bebf4cf121be06731ec53c93b975aef79d1"
SCENE = "storyboard/scene.uvsb"
EXPECTED_FILES = {
    "charts/pulse.json",
    "meta.json",
    "silence.wav",
    "storyboard/assets/art/atlas.png",
    "storyboard/assets/art/particle.png",
    "storyboard/assets/art/signal.mp4",
    "storyboard/assets/art/template-only.png",
    "storyboard/index.json",
    SCENE,
}


def run(*args, cwd, env=None):
    argv = [os.fspath(arg) for arg in args]
    display = subprocess.list2cmdline(argv) if os.name == "nt" else shlex.join(argv)
    print(f"+ {display}", flush=True)
    subprocess.run(argv, cwd=cwd, env=env, check=True)


def write_media(project, pack):
    art = project / "art"
    art.mkdir(parents=True)
    pack.mkdir(exist_ok=True)

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body))

    # Two different 4x4 RGBA tiles, one row filter byte per scanline.
    width, height = 8, 4
    scanlines = b"".join(
        b"\0" + b"".join(bytes((40 + 20 * x, 90 + 20 * y, 200 - 12 * x, 255)) for x in range(width))
        for y in range(height)
    )
    atlas = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
             + chunk(b"IDAT", zlib.compress(scanlines)) + chunk(b"IEND", b""))
    (art / "atlas.png").write_bytes(atlas)
    (art / "particle.png").write_bytes(atlas)
    (art / "template-only.png").write_bytes(atlas)
    (art / "unused.png").write_bytes(atlas)

    with wave.open(str(pack / "silence.wav"), "wb") as audio:
        audio.setparams((1, 2, 8000, 0, "NONE", "not compressed"))
        audio.writeframes(bytes(12 * 8000 * 2))

    encoded = (EXAMPLES / "signal.mp4.base64").read_text(encoding="ascii")
    movie = base64.b64decode("".join(encoded.split()), validate=True)
    if hashlib.sha256(movie).hexdigest() != MOVIE_SHA256:
        raise ValueError("Synthetic MP4 does not match the fixture SHA-256.")
    (art / "signal.mp4").write_bytes(movie)


def build_dotnet(dotnet, project, work):
    artifacts = work / "dotnet"
    run(dotnet, "build", project, "--configuration", "Release", "--artifacts-path", artifacts, "--nologo", cwd=work)
    return artifacts / "bin" / project.stem / "release" / f"{project.stem}.dll"


def compile_worker(compiler, work):
    worker = work / ("parity-worker.exe" if os.name == "nt" else "parity-worker")
    include = SDK / "include"
    source = EXAMPLES / "parity_worker.cpp"
    env = os.environ.copy()
    # A fully qualified MinGW compiler may have its runtime DLLs beside it, not on the caller's PATH.
    env["PATH"] = str(Path(compiler).parent) + os.pathsep + env.get("PATH", "")
    if Path(compiler).stem.lower() in {"cl", "clang-cl"}:
        run(compiler, "/nologo", "/EHsc", "/std:c++20", "/utf-8", "/W4", "/I" + str(include), source,
            "/Fe:" + str(worker), cwd=work, env=env)
    else:
        run(compiler, "-std=c++20", "-Wall", "-Wextra", "-Wpedantic", "-I", include, source, "-o", worker,
            cwd=work, env=env)
    return worker, env


def snapshot(root):
    return {path.relative_to(root).as_posix(): path.read_bytes() for path in root.rglob("*") if path.is_file()}


def compare(managed, native, project, pack, original_project, original_pack):
    outputs = snapshot(managed), snapshot(native)
    for root, files in zip((managed, native), outputs):
        if files.keys() != EXPECTED_FILES:
            raise ValueError(f"{root.name} output paths differ: missing {sorted(EXPECTED_FILES - files.keys())}; "
                             f"unexpected {sorted(files.keys() - EXPECTED_FILES)}")

    for name in sorted(EXPECTED_FILES - {SCENE}):
        left, right = (files[name] for files in outputs)
        if left == right:
            continue
        if name.endswith(".json"):
            diff = difflib.unified_diff(left.decode("utf-8", errors="replace").splitlines(keepends=True),
                                        right.decode("utf-8", errors="replace").splitlines(keepends=True),
                                        f"managed/{name}", f"cpp/{name}")
            sys.stderr.writelines(diff)
        first = next((i for i, (a, b) in enumerate(zip(left, right)) if a != b), min(len(left), len(right)))
        raise ValueError(f"{name} differs at byte {first} (managed {len(left)} bytes; C++ {len(right)} bytes).")

    # Both tools must preserve the inputs and copy the original media bytes verbatim.
    if snapshot(project) != original_project or snapshot(pack) != original_pack:
        raise ValueError("The source pack or author project was modified.")
    for name, original in original_pack.items():
        if original != outputs[0][name]:
            raise ValueError(f"Source pack file changed in the output: {name}")
    for name in ("art/atlas.png", "art/particle.png", "art/signal.mp4", "art/template-only.png"):
        if original_project[name] != outputs[0][f"storyboard/assets/{name}"]:
            raise ValueError(f"Copied asset differs from synthetic input: {name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work-dir", type=Path, required=True, help="new or empty temporary directory; retained afterward")
    parser.add_argument("--cxx", required=True, help="C++20 compiler command or absolute path (GCC, Clang, or MSVC)")
    parser.add_argument("--dotnet", default="dotnet", help=".NET SDK command or absolute path")
    options = parser.parse_args()
    compiler = shutil.which(options.cxx)
    dotnet = shutil.which(options.dotnet)
    if not compiler or not dotnet:
        parser.error("--cxx and --dotnet must identify executable commands on this machine")
    compiler, dotnet = os.path.abspath(compiler), os.path.abspath(dotnet)
    work = options.work_dir.resolve()
    try:
        work.mkdir(parents=True, exist_ok=True)
        if any(work.iterdir()):
            raise ValueError(f"Use a fresh work directory, not {work} (not empty).")
        project, pack = work / "author project", work / "source pack"
        managed, native = work / "managed-out", work / "cpp-out"
        print(f"Parity work directory: {work}", flush=True)
        write_media(project, pack)
        generator = build_dotnet(dotnet, EXAMPLES / "managed" / "ParityManaged.csproj", work)
        run(dotnet, generator, "prepare", pack, cwd=work)
        original_project, original_pack = snapshot(project), snapshot(pack)
        run(dotnet, generator, "build", project, pack, managed, cwd=work)
        worker, env = compile_worker(compiler, work)
        host = build_dotnet(dotnet, SDK / "host" / "StoryboardCppHost.csproj", work)
        run(dotnet, host, worker, project, native, "--pack", pack, "--chart", CHART, "--seed", str(SEED), cwd=work, env=env)
        compare(managed, native, project, pack, original_project, original_pack)
        run(dotnet, generator, "verify", managed, native, cwd=work)
        print(f"PASS: equivalent compiled scenes and {len(EXPECTED_FILES) - 1} identical non-script files")
        return 0
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        print(f"Parity failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
