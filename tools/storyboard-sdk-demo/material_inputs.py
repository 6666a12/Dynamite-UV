"""Prepare original bitmap art and the game's existing OFL font for Chromatic Type Lab."""

import argparse
from contextlib import ExitStack
import math
from pathlib import Path

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[2]


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="fresh output directory with an existing parent")
    args = parser.parse_args()
    write_inputs(args.output)


def write_inputs(output: Path) -> None:
    with ExitStack() as rollback:
        output.mkdir(exist_ok=False)
        rollback.callback(output.rmdir)

        def create(name):
            path = output / name
            stream = path.open('xb')
            rollback.callback(path.unlink, missing_ok=True)
            return stream

        with TTFont(ROOT / "client/assets/fonts/Orbitron.woff2", recalcTimestamp=False) as font:
            font.flavor = None
            with create('Orbitron-Variable.ttf') as stream:
                font.save(stream)
        with create('circuit-foil.png') as stream:
            artwork().save(stream, format='PNG')
        rollback.pop_all()


def artwork() -> Image.Image:
    # Original portrait-format decal: different fit policies visibly crop or deform it.
    width, height = 144, 224
    image = Image.new("RGBA", (width, height))
    image.putdata([pixel(x, y) for y in range(height) for x in range(width)])
    pen = ImageDraw.Draw(image)
    for x, y in ((21, 20), (94, 71), (50, 181)):
        pen.line([(x, y), (x + 32, y), (x + 51, y + 19), (x + 79, y + 19)], fill=(232, 254, 250, 210), width=2)
        pen.ellipse((x + 76, y + 16, x + 82, y + 22), fill=(255, 227, 161, 255))
    return image


def pixel(x: int, y: int) -> tuple[int, int, int, int]:
    phase = .5 + .5 * math.cos(x * .09 - y * .060 + math.cos(y * .088))
    grid = 22 if (x - y // 2) % 26 <= 1 else 0
    pale = 37 if (x + y) % 3 == 0 else 0
    alpha = 90 if (x - y) % 59 < 7 else 255
    return (int(36 + 167 * phase) + grid, int(96 + 126 * (1 - phase)) + grid,
            min(255, 158 + int(79 * phase) + pale), alpha)


if __name__ == "__main__":
    main()
