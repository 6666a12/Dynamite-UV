"""Original AFTERLIGHT timeline. `write_score` emits the canonical UVSB (not a render mock)."""
import math
from pathlib import Path

WIDTH, HEIGHT, FPS, DURATION = 1920, 1080, 60, 36
FRAMES = FPS * DURATION
ATLAS_CROP = (132, 16, 128, 128)
FIREWORKS = (
    # media ms, x, y, screen-clockwise direction, speed, palette
    (1200, 1060, 835, -104, 550, 'gold'),
    (2650, 1470, 832, -103, 610, 'mint'),
    (3750, 812, 857, -67, 620, 'rose'),
    (4930, 1450, 827, -123, 585, 'gold'),
    (6000, 850, 827, -84, 600, 'mint'),
    (6740, 1470, 825, -101, 600, 'rose'),
    (7600, 1100, 845, -91, 674, 'gold'),
    (8190, 840, 860, -79, 565, 'rose'),
    (8380, 1520, 860, -103, 545, 'mint'),
)
PALETTE = {'gold': ('#FFF1BD', '#FFAC58', '#F36348'),
           'mint': ('#D9FFEE', '#54F4C8', '#26A9F1'),
           'rose': ('#FFE5F9', '#F99ED9', '#B662FF')}
CARDS = (('fireworks', 0, 10600), ('fields', 10300, 21500),
         ('gallery', 21200, 27700), ('atlas', 27400, 36000))
FIELDS = (
    # id, x, y, radius, from-ms, until-ms, UI color, acceleration x/y
    ('curl', 1000, 524, 350, 10900, 19700, '#59E4C9', '-2.6*y-0.32*x', '2.6*x-0.32*y'),
    ('well', 1360, 560, 315, 12750, 21200, '#99A6FF', '-3.1*x-0.5*vx', '-3.1*y-0.5*vy'),
    ('pulse', 1205, 723, 277, 15150, 19400, '#FFB67B',
     '310*sin(time*tau/1.42)+0.9*x', '-350*cos(time*tau/1.42)+0.9*y'),
)
LOOKS = (('soft-dot', '#F2C57F'), ('dot', '#80E9CD'), ('spark', '#FF9CCB'),
         ('ring', '#A4B8FF'), ('shard', '#FFB894'))
GALLERY_X = (278, 619, 960, 1301, 1642)
ATLAS_BIRTHS = (28250, 30600, 32950)
CHECKPOINTS = (
    ('01-launch', 97), ('02-branches', 155), ('03-finale', 556),
    ('04-field-single', 718), ('05-fields-overlap', 1038), ('06-shape-gallery', 1471),
    ('07-edge-glow-ab', 1764), ('08-edge-glow-rotated', 1941),
)


def node(kind, ident, args, lines):
    return f'{kind} "{ident}"{args} {{\n' + ''.join(f'    {line}\n' for line in lines) + '}\n'


def emitter(ident, look, order, seed, start, end, lines, blend='add'):
    return node('emitter', ident, f' clock="media-ms" order={order} seed={seed} {look} blend="{blend}"',
                [f'active from={start} until={end}', *lines])


def life(at, scale, color, alpha):
    return f'life at={at} size={scale} color="{color}" opacity={alpha}'


def origin(x, y):
    return f'origin x={x} y={y}'


def speed(angle, spread, low, high):
    return f'velocity angle={angle} spread={spread} speed-min={low} speed-max={high}'


def timing(bounds, size):
    return [f'lifetime min-ms={bounds[0]} max-ms={bounds[1]}', f'size min={size[0]} max={size[1]}']


def death(use, count, delay=0, transfer=0):
    return f'on-death use="{use}" count={count} delay-ms={delay} inherit-velocity={transfer}'


def overlay(ident, asset, order, start, end, x=0, y=0, fade_in=250, fade_out=300):
    return node('sprite', ident, f' asset="{asset}" clock="media-ms" order={order}', [
        f'active from={start} until={end}', 'base "pivot" 0 0', f'base "position.x" {x}',
        f'base "position.y" {y}', 'track "opacity" {',
        f'    key at={start} value=0 ease="sine-out"', f'    key at={start + fade_in} value=1',
        f'    key at={end - fade_out} value=1 ease="sine-in"', f'    key at={end} value=0', '}'])


def fireworks():
    for tint, (pale, mid, end) in PALETTE.items():
        # One parent fans into three independently authored branches; two then have their own descendants.
        yield node('particle-template', f'{tint}-ember', ' look="soft-dot" blend="add"', [
            'area shape="circle" radius=5', speed(0, 180, 23, 115), *timing((370, 860), (7, 20)),
            'physics gravity-y=173 drag=1.8', life(0, 1, pale, 0.9), life(0.36, 0.76, mid, 0.68), life(1, 0.15, end, 0)])
        yield node('particle-template', f'{tint}-branch', ' look="spark" blend="add"', [
            speed(0, 180, 170, 440), *timing((435, 855), (11, 28)), 'physics gravity-y=228 drag=1.22',
            'stretch factor=0.005 max=2.6', life(0, 1, pale, 1), life(0.18, 0.86, mid, 0.96),
            life(0.82, 0.63, end, 0.46), life(1, 0.27, end, 0), death(f'{tint}-ember', 2, 47, 0.44)])
        yield node('particle-template', f'{tint}-filament', ' look="shard" blend="add"', [
            speed(0, 180, 75, 290), *timing((685, 1160), (5, 13)), 'physics gravity-y=218 drag=0.85',
            'spin angle-min=-180 angle-max=180 speed-min=-330 speed-max=330', 'stretch factor=0.002 max=1.8',
            life(0, 1, pale, 0.95), life(0.48, 0.82, mid, 0.72), life(1, 0.25, end, 0),
            death(f'{tint}-ember', 2, 80, 0.35)])
        yield node('particle-template', f'{tint}-shock', ' look="ring" blend="add"', [
            *timing((630, 630), (164, 164)), life(0, 0.04, pale, 0.47), life(0.3, 0.45, mid, 0.25),
            life(1, 1.9, end, 0)])
    for i, (at, x, y, angle, velocity, tint) in enumerate(FIREWORKS):
        pale, mid, end = PALETTE[tint]
        yield emitter(f'launch-{i}', 'look="spark"', 14, 619 + i, at, at + 1, [
            origin(x, y), speed(angle, 0, velocity, velocity), *timing((760, 760), (27, 27)),
            'physics gravity-y=112 drag=0.26', 'stretch factor=0.003 max=2.6', f'burst at={at} count=1',
            life(0, 0.65, mid, 0.75), life(0.2, 1, pale, 1), life(1, 1, pale, 1),
            death(f'{tint}-branch', 33, 0, 0.11), death(f'{tint}-filament', 18, 72, 0.04), death(f'{tint}-shock', 1)])
        # Deterministic booster exhaust follows the (separate) visible rocket during its climb.
        dx, dy = math.cos(math.radians(angle)), math.sin(math.radians(angle))
        for j in range(1, 11):
            t = 0.065 * j
            d = -math.expm1(-0.26 * t) / 0.26
            stamp = at + round(1000 * t)
            yield emitter(f'exhaust-{i}-{j}', 'look="soft-dot"', 11, 910 + 17 * i + j, stamp, stamp + 1, [
                origin(round(x + velocity * dx * d), round(y + velocity * dy * d + 112 * (t - d) / 0.26)),
                'area shape="circle" radius=5', speed(angle + 180, 39, 17, 63), *timing((230, 600), (9, 26)),
                'physics gravity-y=132 drag=1.6', f'burst at={stamp} count=4',
                life(0, 0.92, pale, 0.67), life(0.38, 0.68, mid, 0.38), life(1, 0.3, end, 0)])


def force_fields():
    formulas = []
    for name, x, y, radius, start, end, _, ax, ay in FIELDS:
        formulas.append(f'field "{name}" x={x} y={y} radius={radius} strength=1 from-ms={start} until-ms={end} '
                        f'ax="{ax}" ay="{ay}"')
        yield overlay(f'zone-{name}', f'field-{name}', -56, start, end, fade_in=180, fade_out=210)
    for i, (x, y, tilt, shade) in enumerate([(635, 625, -5, '#80FFE8'), (1605, 398, 157, '#B1AFFF'),
                                             (1200, 879, -99, '#FFE1B2')]):
        start = (10980, 11400, 14650)[i]
        yield emitter(f'field-stream-{i}', 'look="spark"', 11, 111 + i, start, 20420, [
            origin(x, y), 'area shape="circle" radius=22', speed(tilt, 12, 370, 670),
            *timing((1140, 1680), (11, 29)), 'physics drag=0.26', 'stretch factor=0.004 max=3.2', *formulas,
            'rate per-second=16', f'burst at={start + 350} count=9', f'burst at={start + 2550} count=10',
            life(0, 0.79, '#FFFFFF', 0.94), life(0.34, 0.84, shade, 0.91),
            life(0.75, 0.59, shade, 0.75), life(1, 0.18, shade, 0)])


def gallery():
    for i, ((name, shade), x) in enumerate(zip(LOOKS, GALLERY_X)):
        at = 21740 + i * 145
        yield emitter(f'look-reference-{name}', f'look="{name}"', 11, 583, at, at + 1, [
            origin(x, 507), *timing((5310, 5310), (132, 132)), f'burst at={at} count=1',
            life(0, 0.55, shade, 0), life(0.08, 1.08, shade, 1), life(0.22, 1, shade, 0.98),
            life(0.88, 1, shade, 0.98), life(1, 0.86, shade, 0)], blend='normal')
        yield emitter(f'look-motion-{name}', f'look="{name}"', 13, 691, at + 400, 26800, [
            origin(x, 735), 'area shape="rect" width=50 height=12',
            speed(-90, 49, 52, 129), *timing((430, 940), (8, 28)), 'physics gravity-y=80 drag=0.67',
            'spin angle-min=-28 angle-max=28 speed-min=-115 speed-max=115', 'rate per-second=7',
            f'burst at={at + 990} count=9', f'burst at={at + 2600} count=9',
            life(0, 0.81, '#F8FCFF', 0.83), life(0.26, 0.88, shade, 0.85), life(1, 0.31, shade, 0)])


def atlas():
    for i, x in enumerate((1015, 1555)):
        yield emitter(('crop-off', 'crop-on')[i], 'asset="hollow-region"', 13, 17, ATLAS_BIRTHS[0], ATLAS_BIRTHS[-1] + 1, [
            origin(x, 651), speed(-86, 0, 66, 66), *timing((2250, 2250), (193, 193)),
            'physics drag=0.16', 'spin angle-min=23 angle-max=23 speed-min=77 speed-max=77',
            'stretch factor=0.012 max=2', *(['glow width=15 strength=1 color="#54E9FF"'] if i else []),
            *(f'burst at={at} count=1' for at in ATLAS_BIRTHS),
            life(0, 0.72, '#FFFFFF', 0), life(0.13, 1, '#FFFFFF', 1), life(0.83, 1, '#FFFFFF', 1),
            life(1, 0.93, '#E0E6FF', 0)], blend='normal')


def write_score(target: Path):
    x, y, w, h = ATLAS_CROP
    art = ['stage', 'atlas-source', *(f'card-{name}' for name, _, _ in CARDS),
           *(f'field-{name}' for name, *_ in FIELDS)]
    parts = ['storyboard 0\nbackdrop mode="replace" color="#050910"\n',
             *(f'asset "{name}" file="assets/{name}.png"\n' for name in art),
             f'region "hollow-region" asset="atlas-source" x={x} y={y} width={w} height={h}\n',
             node('sprite', 'score-stage', ' asset="stage" clock="media-ms" order=-100', [
                 'active from=0 until=36000', 'base "pivot" 0 0']),
             *(overlay(f'chapter-{name}', f'card-{name}', -65 + i, start, end, fade_in=340 if i == 0 else 310,
                        fade_out=800 if name == 'atlas' else 300) for i, (name, start, end) in enumerate(CARDS)),
             '\n// Three independent on-death branches; two branch again.\n', *fireworks(),
             '\n// Timed, spatially overlapping media-clock force fields.\n', *force_fields(),
             '\n// The five native looks, no image assets.\n', *gallery(),
             '\n// Matched atlas crop, trajectory and spin; only the right specimen adds edge glow.\n', *atlas()]
    target.write_text('\n'.join(parts), encoding='utf-8', newline='\n')
    return target
