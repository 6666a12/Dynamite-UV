#!/usr/bin/env python3
"""Prepare the pinned Omega ProtocoL author fixture and v2 rehearsal base, locally only.

Run from the community root:
  python -B tools/storyboard-sdk-cpp/examples/omega-protocol/prepare.py \
    --pool .tmp/osu-storyboard-candidates/mwc7k-gf.zip --work-dir .tmp/omega-protocol

Python 3.10+ and either locally installed Pillow (preferred) or FFmpeg on PATH are
needed; only the eight source JPEGs are transcoded, without resizing or EXIF
rotation. Existing PNGs, the source MP3, .osb and .osu remain byte-for-byte.
Output is confined to new sibling author/ and base-pack/ below this checkout's
ignored .tmp/. To regenerate, choose another fresh work directory there. Neither
source materials nor derived local author/build outputs are for distribution.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import math
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import struct
import subprocess
import sys
from fractions import Fraction
from zipfile import BadZipFile, ZipFile, ZipInfo


ROOT = Path(__file__).resolve().parents[4]
NESTED_NAME = '2508606 Genesis - Omega ProtocoL.osz'
NESTED_SHA256 = '6c47e00e2630f1541fe12f2e87c8b8652e859ddf5e811fef5c8a9c81cc220c04'
CHART_ID = 'omega-rehearsal'
# Pinned track: FFmpeg decoded 7,636,608 mono sample frames at 44.1 kHz.
AUDIO_DURATION = Fraction(7_636_608, 44_100)
MAX_TEXTURE_DIMENSION = 4096  # shared StoryboardLimits.MaxTextureDimension
MIB = 1024 * 1024
PNG = b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR'
WINDOWS_DEVICE = re.compile(r'(?i:con|prn|aux|nul|conin\$|conout\$|(?:com|lpt)[0-9¹²³])\Z')


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def member_path(raw: str) -> PurePosixPath:
    # Check raw components before PurePosixPath can collapse separators or dots.
    parts = raw.replace('\\', '/').split('/')
    if any(not p or p in {'.', '..'} or p[-1] in ' .' or
           WINDOWS_DEVICE.fullmatch(p.split('.')[0].rstrip(' ')) or
           any(ord(c) < 32 or c in ':<>"|?*\x7f' for c in p) for p in parts):
        raise ValueError(f'Unsafe archive path: {raw!r}')
    return PurePosixPath(*parts)


def member_info(info: ZipInfo, limit: int) -> PurePosixPath:
    path = member_path(info.orig_filename)
    unix_type = stat.S_IFMT(info.external_attr >> 16)
    dos_attributes = info.external_attr & 0xFFFF
    if (info.is_dir() or unix_type not in (0, stat.S_IFREG) or
            dos_attributes & (stat.FILE_ATTRIBUTE_REPARSE_POINT | stat.FILE_ATTRIBUTE_DEVICE |
                              stat.FILE_ATTRIBUTE_DIRECTORY) or
            info.flag_bits & 1 or not 0 < info.file_size <= limit):
        raise ValueError(f'Unsupported archive member: {info.orig_filename!r}')
    return path


def archive_index(archive: ZipFile) -> dict[str, tuple[PurePosixPath, ZipInfo]]:
    entries = archive.infolist()
    if len(entries) > 1024 or sum(info.file_size for info in entries) > 64 * MIB:
        raise ValueError('Nested archive exceeds the fixture limits')
    index = {}
    spellings = {}
    for info in entries:
        path = member_info(info, 16 * MIB)
        key = path.as_posix().casefold()
        if key in index:
            raise ValueError(f'Duplicate or case-colliding member: {path}')
        index[key] = (path, info)
        for item in (path, *path.parents):
            item_key = item.as_posix().casefold()
            if spellings.setdefault(item_key, item) != item:
                raise ValueError(f'Case-colliding archive paths: {item}')
    if any(parent.as_posix().casefold() in index for path, _ in index.values() for parent in path.parents):
        raise ValueError('Archive member is both a file and an ancestor directory')
    return index


def single_source(index, extension: str):
    options = [(path, info) for path, info in index.values() if path.suffix.lower() == extension]
    if len(options) != 1:
        raise ValueError(f'Expected a single canonical {extension} file')
    return options[0]


def source_sections(data: bytes, *, stop: str | None = None) -> dict[str, list[str]]:
    sections = {}
    section = ''
    for raw in data.decode('utf-8-sig').split('\n'):
        line = raw.strip()
        if line.startswith('[') and line.endswith(']'):
            section = line[1:-1]
            if section == stop:
                break
            if section in sections:
                raise ValueError(f'Duplicate source section: {section}')
            sections[section] = []
        elif section and line and not line.startswith('//'):
            sections[section].append(raw.rstrip())
    return sections


def source_fields(lines: list[str]) -> dict[str, str]:
    return {key.strip(): value.strip() for key, value in (line.split(':', 1) for line in lines)}


def osu_source(data: bytes):
    # Deliberately do not read [HitObjects]; this gameplay chart is not a conversion.
    sections = source_sections(data, stop='HitObjects')
    general = source_fields(sections['General'])
    metadata = source_fields(sections['Metadata'])
    events = list(csv.reader(sections['Events'], strict=True))
    backgrounds = [member_path(row[2]) for row in events if row[:2] == ['0', '0']]
    reds = [row for row in csv.reader(sections['TimingPoints'], strict=True) if row[6] == '1']
    if len(backgrounds) != 1 or len(reds) != 1 or reds[0][2] != '4':
        raise ValueError('Expected a single default background and source red point in 4/4')
    red_start_ms, red_beat_ms = map(Fraction, reds[0][:2])
    bpm = 60_000 / red_beat_ms
    # The .osu serializes 60_000 / 190 as a rounded decimal.
    if abs(bpm - round(bpm)) < Fraction(1, 100_000_000):
        bpm = Fraction(round(bpm))
    if bpm <= 0:
        raise ValueError('Invalid source beat length')
    return general, metadata, backgrounds[0], red_start_ms, red_beat_ms, bpm


def image_references(data: bytes) -> set[PurePosixPath]:
    needed = set()
    for row in csv.reader((line for line in source_sections(data)['Events']
                           if not line.startswith((' ', '_', '\t'))), strict=True):
        if row[0] not in ('Sprite', 'Animation'):
            raise ValueError(f'Unexpected OSB event: {row[0]!r}')
        path = member_path(row[3])
        if row[0] == 'Sprite':
            needed.add(path)
            continue
        count = int(row[6])
        if not 0 < count <= 1024:
            raise ValueError(f'Invalid OSB frame count for {path}')
        needed.update(path.with_name(f'{path.stem}{i}{path.suffix}') for i in range(count))
    return needed


def png_dimensions(data: bytes) -> tuple[int, int]:
    if len(data) < 33 or not data.startswith(PNG):
        raise ValueError('Invalid PNG header')
    width, height = struct.unpack_from('>II', data, len(PNG))
    if not (0 < width <= MAX_TEXTURE_DIMENSION and 0 < height <= MAX_TEXTURE_DIMENSION):
        raise ValueError(f'Image dimensions {width}x{height} exceed storyboard limits; no auto-scaling')
    return width, height


def jpeg_converter():
    try:
        from PIL import Image
    except ImportError:
        ffmpeg = shutil.which('ffmpeg')
        if ffmpeg is None:
            raise ValueError('JPEG conversion requires local Pillow or ffmpeg on PATH') from None

        def convert(data: bytes) -> bytes:
            return subprocess.run([ffmpeg, '-nostdin', '-v', 'error', '-noautorotate', '-f', 'image2pipe',
                                   '-c:v', 'mjpeg', '-i', 'pipe:0', '-frames:v', '1', '-pix_fmt', 'rgb24',
                                   '-threads', '1', '-f', 'image2pipe', '-c:v', 'png', 'pipe:1'],
                                  input=data, capture_output=True, check=True, timeout=20).stdout
    else:
        def convert(data: bytes) -> bytes:
            with Image.open(io.BytesIO(data), formats=['JPEG']) as src, io.BytesIO() as out:
                src.convert('RGB').save(out, format='PNG')
                return out.getvalue()
    return convert


def json_bytes(value) -> bytes:
    return (json.dumps(value, indent=2, ensure_ascii=False, allow_nan=False) + '\n').encode('utf-8')


def bar_time(bar: int, beat: int = 0) -> dict[str, int]:
    fraction = Fraction(beat, 4)
    return {'bar': bar, 'numerator': fraction.numerator, 'denominator': fraction.denominator}


def rehearsal_chart(bpm: Fraction, offset_sec: Fraction):
    chart = {'format': 'dynamite-uv-chart', 'formatVersion': 2, 'chartId': CHART_ID,
             'audioOffsetSec': float(offset_sec), 'timing': {'bpms': [{'time': bar_time(0), 'bpm': float(bpm)}]},
             'notesLeft': [], 'notesCenter': [], 'notesRight': []}
    lanes = ('notesLeft', 'notesCenter', 'notesRight')
    # Four-bar tap phrase; move the lead one track per phrase. Only the grid
    # and audio are shared with the source. No osu!mania gameplay is adapted.
    phrase = (((0, 0, 2.5), (2, 1, 2.5)), ((0, 2, 2.5), (3, 1, 1.75)),
              ((1, 0, 3.25), (2, 2, 2.5)), ((0, 1, 2.5),))
    # Finish the rehearsal pattern before the credits, retaining the audio tail.
    last_bar_limit = math.floor((AUDIO_DURATION - 5 - offset_sec) * bpm / 240)
    for bar in range(2, last_bar_limit):
        cycle, phase = divmod(bar - 2, len(phrase))
        for beat, lane, center in phrase[phase]:
            chart[lanes[(lane + cycle) % len(lanes)]].append({
                'id': f'tap-{bar:03d}-{beat + 1}', 'type': 'tap', 'time': bar_time(bar, beat),
                'center': center, 'width': 1.4,
            })
    return chart


def prepare_bytes(pool: Path):
    with ZipFile(pool) as archive:
        nested = [info for info in archive.infolist() if info.filename == NESTED_NAME]
        if len(nested) != 1:
            raise ValueError(f'Expected one exact nested entry: {NESTED_NAME}')
        member_info(nested[0], 32 * MIB)
        source = archive.read(nested[0])
    actual_hash = sha(source)
    if actual_hash != NESTED_SHA256:
        raise ValueError(f'Nested OSZ SHA256 mismatch: {actual_hash}; expected {NESTED_SHA256}')

    with ZipFile(io.BytesIO(source)) as osz:
        index = archive_index(osz)
        osu_path, osu_info = single_source(index, '.osu')
        osb_path, osb_info = single_source(index, '.osb')
        osu, osb = osz.read(osu_info), osz.read(osb_info)
        general, metadata, cover_ref, red_start, red_beat, bpm = osu_source(osu)
        audio_ref = member_path(general['AudioFilename'])
        audio_path, audio_info = index[audio_ref.as_posix().casefold()]
        if audio_path.suffix.lower() != '.mp3':
            raise ValueError('The pinned source audio must be MP3')
        audio = osz.read(audio_info)
        needed = image_references(osb) | {cover_ref}
        report = {'localOnly': True, 'nestedOsz': NESTED_NAME, 'nestedSha256': actual_hash,
                  'sourceOsb': {'member': str(osb_path), 'sha256': sha(osb)},
                  'sourceOsu': {'member': str(osu_path), 'sha256': sha(osu), 'creator': metadata['Creator']},
                  'audio': {'member': str(audio_path), 'sha256': sha(audio), 'decodedSeconds': float(AUDIO_DURATION)},
                  'redPoint': {'offsetMs': float(red_start), 'beatLengthMs': float(red_beat), 'meter': 4,
                               'chartBpm': float(bpm)},
                  'assets': {}, 'references': {}}
        author = {'source.osb': osb, 'source.osu': osu}
        image_members = {}
        convert = jpeg_converter()
        for ref in sorted(needed):
            source_path, info = index[ref.as_posix().casefold()]
            extension = source_path.suffix.lower()
            if extension not in ('.png', '.jpg', '.jpeg'):
                raise ValueError(f'Unsupported OSB image: {source_path}')
            # Use archive capitalization as the single output spelling on all
            # filesystems. references records the source OSB's aliases verbatim.
            mapped = 'art/' + source_path.with_suffix('.png').as_posix()
            if image_members.setdefault(mapped.casefold(), source_path) != source_path:
                raise ValueError(f'PNG conversion collision: {mapped}')
            report['references'][str(ref)] = mapped
            if mapped in author:
                continue
            original = osz.read(info)
            author[mapped] = original if extension == '.png' else convert(original)
            width, height = png_dimensions(author[mapped])
            report['assets'][mapped] = {'member': str(source_path), 'width': width, 'height': height,
                                        'sha256': sha(author[mapped])}

    report['defaultBackground'] = report['references'][str(cover_ref)]
    report['referenceSource'] = metadata['Source']
    author['fixture.json'] = json_bytes(report)
    meta = {'format': 'dynamite-uv-pack', 'formatVersion': 2, 'id': 'omega-protocol-local', 'revision': 1,
            'title': metadata['Title'] + ' (Local Rehearsal)', 'artist': metadata['Artist'],
            'audio': 'audio.mp3', 'cover': 'cover.png',
            'preview': {'startSec': int(general['PreviewTime']) / 1000, 'durationSec': 12},
            'charts': [{'id': CHART_ID, 'difficulty': 'normal', 'unrated': True,
                        'charters': ['Local Rehearsal Fixture'], 'file': f'{CHART_ID}.json'}]}
    return author, {'meta.json': json_bytes(meta), f'{CHART_ID}.json': json_bytes(rehearsal_chart(bpm, red_start / 1000)),
                    'audio.mp3': audio, 'cover.png': author[report['defaultBackground']]}


def work_destinations(work: Path) -> tuple[Path, Path]:
    # Do not write outside ignored workspace staging, or through preexisting
    # symlinks/junctions. Use lexical normalization so links are not hidden.
    work = Path(os.path.abspath(work))
    scratch = ROOT / '.tmp'
    if scratch not in work.parents:
        raise ValueError(f'--work-dir must be beneath the ignored directory {scratch}')
    for check in (*reversed(work.parents), work):
        try:
            attributes = check.lstat()
        except FileNotFoundError:
            continue
        if not stat.S_ISDIR(attributes.st_mode) or (
                getattr(attributes, 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
            raise ValueError(f'Unsafe work directory component: {check}')
    outputs = (work / 'author', work / 'base-pack')
    for output in outputs:
        if os.path.lexists(output):
            raise ValueError(f'Refusing to overwrite existing fixture entry: {output}')
    return outputs


def write_tree(root: Path, files: dict[str, bytes]) -> None:
    root.mkdir(parents=True, exist_ok=False)
    for name, data in files.items():
        output = root / member_path(name)
        output.parent.mkdir(parents=True, exist_ok=True)
        with output.open('xb') as stream:
            stream.write(data)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--pool', required=True, type=Path, help='Official local MWC7K grand-finals ZIP')
    parser.add_argument('--work-dir', required=True, type=Path, help='Ignored workspace directory for the two new siblings')
    args = parser.parse_args()
    try:
        work_destinations(args.work_dir)
        author, pack = prepare_bytes(args.pool)
        author_root, pack_root = work_destinations(args.work_dir)
        write_tree(author_root, author)
        write_tree(pack_root, pack)
    except (OSError, ValueError, LookupError, ArithmeticError, BadZipFile, csv.Error, subprocess.SubprocessError) as exc:
        print(f'Omega preparation failed: {exc}', file=sys.stderr)
        return 1
    print(f'Private author fixture: {author_root}')
    print(f'Private strict-v2 base pack: {pack_root} [{CHART_ID}]')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
