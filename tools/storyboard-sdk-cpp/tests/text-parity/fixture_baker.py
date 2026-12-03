"""Trusted test-only rasterizer: deterministic 2×2 image and layout, no font stack needed."""
import argparse
import hashlib
import json
from pathlib import Path
import struct
import zlib


def chunk(kind, data):
    return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    for arg in ('project', 'request', 'output'):
        p.add_argument('--' + arg, type=Path, required=True)
    args = p.parse_args()
    line, = json.loads(args.request.read_text(encoding='utf-8'))['lines']
    pixels = bytes((50, 100, 200, 255)) * 4
    name = hashlib.sha256(struct.pack('>II', 2, 2) + pixels).hexdigest() + '.png'
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', 2, 2, 8, 6, 0, 0, 0))
    (args.output / name).write_bytes(png + chunk(b'IDAT', zlib.compress(b'\0' + pixels[:8] + b'\0' + pixels[8:])) + chunk(b'IEND', b''))
    common = dict(file=name, width=2, height=2, scale=2)
    layers = [dict(common, scope='back', span='', id='a', x=-4.5, y=3),
              dict(common, scope='span', span='text', id='independent-very-long', x=1.5, y=-6)]
    (args.output / 'manifest.json').write_text(json.dumps(dict(version=1, lines=[dict(id=line['id'], advance=8,
        inkBounds=[-4.5, -6, 2.5, 4], layers=layers)])), encoding='utf-8')
