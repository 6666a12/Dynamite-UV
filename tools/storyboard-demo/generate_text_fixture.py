"""Bake an original typography study into a new local v2 pack and ordinary UVSB."""

import argparse
from dataclasses import dataclass
from pathlib import Path

from generate import chart_data, prepare_output, put_json, put_text
from music import write_music
from text_layout import BakedLine, TextFont

HERE = Path(__file__).resolve().parent
DEFAULT_OUTPUT = HERE.parents[1] / '.tmp' / 'storyboard-demo' / 'type-study'
DEFAULT_FONT = HERE.parents[1] / 'editor' / 'assets' / 'fonts' / 'SourceHanSansCN-Regular.otf'
CHART = 'type-study'
NEUTRAL = '#B0C3D1'
ACCENT = '#83FFE2'


@dataclass(frozen=True)
class Line:
    id: str
    ink: BakedLine

    def aligned_x(self, x: int = 960) -> int:
        return x - self.ink.width // 2


def block(command: str, *body: str) -> str:
    return command + ' {\n' + '\n'.join('    ' + line for part in body for line in part.splitlines()) + '\n}'


def track(prop: str, *keys: tuple[int, int | float | str, str | None]) -> str:
    assert keys and all(a[0] < b[0] for a, b in zip(keys, keys[1:])) and keys[-1][2] is None
    return block(f'track "{prop}"', *(f'key at={at} value={value}' + (f' ease="{ease}"' if ease else '')
                                       for at, value, ease in keys))


def sprite(line: Line, prefix: str, start: int, end: int, tint: str, *extras: str) -> str:
    return block(f'sprite "{prefix}-ink" asset="{line.id}"', f'active from={start} until={end}',
                 'base "pivot" 0 0', f'base "tint" "{tint}"', *extras)


def clipped(line: Line, prefix: str, x: int, y: int, left: int, width: int,
            start: int, end: int, tint: str, *, masks: tuple[str, ...] = (),
            ink_tracks: tuple[str, ...] = (), order: int = 0) -> str:
    rect = f'clip-rect x={left} y=0 width={width} height={line.ink.height}'
    return block(f'group "{prefix}" clock="media-ms" order={order}', f'base "position.x" {x}', f'base "position.y" {y}',
                 block(rect, *masks) if masks else rect, sprite(line, prefix, start, end, tint, *ink_tracks))


def title(line: Line, subtitle: Line) -> str:
    # Independent lines share a parent, so they format and animate together.
    start, entered, release, end = 750, 1350, 2700, 3300
    opacity = track('opacity', (start, 0, 'sine-out'), (entered, 1, 'step'),
                    (release, 1, 'sine-in'), (end, 0, None))
    subtitle_y = line.ink.height + 9  # authored line spacing
    return block('group "title" clock="media-ms"', 'base "position.y" 250',
                 track('position.x', (start, 840, 'cubic-out'), (entered, 960, None)),
                 sprite(line, 'title', start, end, ACCENT, f'base "position.x" {line.aligned_x(0)}', opacity),
                 sprite(subtitle, 'subtitle', start, end, NEUTRAL, f'base "position.x" {subtitle.aligned_x(0)}',
                        f'base "position.y" {subtitle_y}', opacity))


def typewriter(line: Line) -> str:
    # Start on the requested cut, never at a separately shaped substring.
    start, end = 3800, 6400
    widths = line.ink.cuts[1:]
    keys = [(start + i * 180, width, 'step' if i < len(widths) - 1 else None) for i, width in enumerate(widths)]
    return clipped(line, 'typewriter', line.aligned_x(), 295, 0, 0, start, end, ACCENT,
                   masks=(track('width', *keys),))


def highlight(line: Line, label: str, bounds: tuple[int, ...]) -> list[str]:
    # Disjoint windows show the single baked line with one active word at a time.
    assert len(bounds) == len(line.ink.cuts)
    first, last = bounds[0], bounds[-1]
    nodes = []
    for i, (left, right) in enumerate(zip(line.ink.cuts, line.ink.cuts[1:])):
        on, off = bounds[i], bounds[i + 1]
        keys: list[tuple[int, str, str | None]] = []
        if on > first:
            keys.append((first, f'"{NEUTRAL}"', 'step'))
        keys.extend(((on, f'"{ACCENT}"', 'step'), (off, f'"{NEUTRAL}"', None)))
        nodes.append(clipped(line, f'{label}-{i}', line.aligned_x(), 295, left, right - left, first, last, NEUTRAL,
                             ink_tracks=(track('tint', *keys),)))
    return nodes


def karaoke(line: Line) -> list[str]:
    start, end = 10100, 15000
    stops = (start, 10600, 11500, 12400, 14000)
    cuts = line.ink.cuts
    assert len(cuts) == len(stops)
    width = line.ink.width

    def cursor(prop: str, values: tuple[int, ...]) -> str:
        return track(prop, *((at, value, 'linear' if i < len(stops) - 1 else None)
                             for i, (at, value) in enumerate(zip(stops, values))))

    # Complementary masks: neutral and colored pixels use the same image and
    # never double-blend the glyph edges. The final color holds to the cue end.
    return [clipped(line, 'karaoke-neutral', line.aligned_x(), 295, 0, width, start, end, NEUTRAL,
                    masks=(cursor('x', cuts), cursor('width', tuple(width - c for c in cuts)))),
            clipped(line, 'karaoke-fill', line.aligned_x(), 295, 0, 0, start, end, ACCENT,
                    masks=(cursor('width', cuts),), order=1)]


def study(font: TextFont) -> tuple[tuple[Line, ...], str]:
    heading = Line('heading', font.bake(('光的回声',), 76))
    subtitle = Line('subtitle', font.bake(('ECHOES OF LIGHT',), 27))
    typing = Line('typing', font.bake(('听', '见', '光', '，', 'Follow the light'), 55))
    words = Line('words', font.bake(('慢一点 ', 'Follow ', 'the ', 'light'), 57))
    ending = Line('sentence', font.bake(('光 ', '落下 ', 'We can ', 'shine'), 57))
    lines = heading, subtitle, typing, words, ending
    script = ['storyboard 0', 'backdrop mode="replace" color="#112236"',
              *(f'asset "{line.id}" file="assets/{line.id}.png"' for line in lines),
              title(heading, subtitle), typewriter(typing),
              *highlight(words, 'word', (6600, 7400, 7900, 8300, 9900)), *karaoke(ending)]
    return lines, '\n\n'.join(script) + '\n'


def generate(output: Path, font: Path) -> None:
    lines, script = study(TextFont(font))
    prepare_output(output)
    (output / 'charts').mkdir()
    assets = output / 'storyboard' / 'assets'
    assets.mkdir(parents=True)
    for line in lines:
        with (assets / f'{line.id}.png').open('xb') as stream:
            line.ink.image.save(stream, format='PNG')
    write_music(output / 'audio.wav')
    chart_file = f'charts/{CHART}.json'
    put_json(output / chart_file, {'format': 'dynamite-uv-chart', 'formatVersion': 2,
                                  'chartId': CHART, **chart_data()})
    put_text(output / 'storyboard' / 'scene.uvsb', script)
    put_json(output / 'storyboard' / 'index.json', {'version': 0, 'charts': {CHART: 'scene.uvsb'}})
    put_json(output / 'meta.json', {'format': 'dynamite-uv-pack', 'formatVersion': 2,
                                   'id': 'fixture.storyboard-type-study', 'revision': 1,
                                   'title': 'Prism Relay: Type Study', 'artist': 'Atlas Lab Fixture',
                                   'audio': 'audio.wav', 'preview': {'startSec': 7, 'durationSec': 5},
                                   'charts': [{'id': CHART, 'difficulty': 'casual', 'unrated': True,
                                               'charters': ['Atlas Lab Fixture'], 'file': chart_file}]})


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT, metavar='EMPTY_PACK_DIR')
    parser.add_argument('--font', type=Path, default=DEFAULT_FONT, metavar='LICENSED_OTF_OR_TTF')
    options = parser.parse_args()
    try:
        generate(options.output, options.font)
    except (OSError, ValueError) as error:
        parser.exit(1, f'error: {error}\n')
    print(f'Generated {CHART}: {options.output.resolve()}')


if __name__ == '__main__':
    main()
