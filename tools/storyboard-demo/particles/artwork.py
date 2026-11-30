"""Procedural original plates, diagram overlays, and one diagnostic alpha atlas."""
import math
import os
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image, ImageColor, ImageDraw, ImageFont

from choreography import ATLAS_CROP, FIELDS, GALLERY_X, HEIGHT, LOOKS, WIDTH

INK = '#E6F0FA'
MUTED = '#91A6BC'
RULE = '#26384D'
PANEL = (8, 17, 30, 222)
ACCENTS = ('#FFC578', '#73ECCD', '#B1BBFF', '#63D9F5')


@lru_cache
def font(size, style='regular'):
    files = {'regular': ('segoeui.ttf', 'DejaVuSans.ttf'), 'light': ('segoeuil.ttf', 'DejaVuSans.ttf'),
             'bold': ('segoeuib.ttf', 'DejaVuSans-Bold.ttf'), 'mono': ('consola.ttf', 'DejaVuSansMono.ttf')}
    win, system = files[style]
    for name in (str(Path(os.environ.get('WINDIR', 'C:/Windows')) / 'Fonts' / win), system):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            continue
    raise RuntimeError('Install Segoe UI or DejaVu Sans; no font files are copied to the bundle.')


def text(draw, x, y, value, size, color=INK, style='regular', tracking=0):
    face = font(size, style)
    if not tracking:
        draw.text((x, y), value, font=face, fill=color, anchor='lt')
        return
    for ch in value:
        draw.text((x, y), ch, font=face, fill=color, anchor='lt')
        x += draw.textlength(ch, font=face) + tracking


def plate():
    return Image.new('RGBA', (WIDTH, HEIGHT))


def background():
    yy, xx = np.ogrid[:HEIGHT, :WIDTH]
    def haze(x, y, sx, sy):
        return np.exp(-(((xx - x) / sx) ** 2 + ((yy - y) / sy) ** 2))
    center = haze(1230, 565, 1050, 710)
    far = haze(1690, 225, 680, 500)
    low = haze(960, 907, 1375, 170)
    rng = np.random.default_rng(510922)
    dither = rng.uniform(-0.82, 0.82, (HEIGHT, WIDTH))
    rgb = np.stack((6 + 7 * center + 4 * far + 3 * low + dither,
                    10 + 12 * center + 5 * far + 5 * low + dither,
                    17 + 21 * center + 12 * far + 9 * low + dither), axis=2)
    image = Image.fromarray(rgb.round().clip(0, 255).astype(np.uint8))
    d = ImageDraw.Draw(image)
    for x in range(94, 1828, 38):
        for y in range(139, 949, 38):
            if (x // 38 + y // 38) % 4 != 0:
                d.point((x, y), fill=(34, 46, 63))
    for yy in (94, 984):
        d.line((96, yy, 1824, yy), fill=RULE, width=1)
    d.rectangle((96, 51, 104, 58), fill=ACCENTS[1]); text(d, 119, 45, 'AFTERLIGHT / PARTICLE STUDIES', 19, INK, 'mono', 2.3)
    text(d, 1381, 45, 'UVSB     RENDER SERIES     01', 18, MUTED, 'mono', 1.5)
    text(d, 96, 1016, 'STORYBOARD / NATIVE 2D PIPELINE', 17, MUTED, 'mono', 1.55)
    text(d, 1370, 1016, '1920 × 1080  /  60 FPS  /  MEDIA CLOCK', 17, MUTED, 'mono', 1.15)
    return image


def heading(d, index, label, titles):
    accent = ACCENTS[index]
    text(d, 99, 146, f'0{index + 1} / {label}', 19, accent, 'mono', 2.5)
    for i, title in enumerate(titles):
        text(d, 90, 187 + i * 87, title, 96, INK, 'light')
    return accent


def cross(d, x, y, color, size=7):
    d.line((x - size, y, x + size, y), fill=color, width=1)
    d.line((x, y - size, x, y + size), fill=color, width=1)


def details(d, x, y, width, accent, lines):
    for i, (k, value) in enumerate(lines):
        row = y + i * 46
        d.line((x, row - 11, x + width, row - 11), fill=RULE)
        text(d, x, row + 1, k, 18, accent, 'mono', 1)
        text(d, x + 40, row, value, 18, MUTED, 'mono')


def fireworks_card():
    im = plate(); d = ImageDraw.Draw(im)
    accent = heading(d, 0, 'CHAIN REACTION', ('A bloom', 'after death.'))
    text(d, 99, 403, 'One rocket opens three branches.', 25, MUTED)
    text(d, 99, 444, 'Their sparks seed a second bloom.', 25, MUTED)
    details(d, 100, 567, 390, accent, [('A', 'LIFT / SPARK'), ('B', 'FILAMENTS + SHOCK RING'), ('C', 'DELAYED EMBERS')])
    d.line((578, 851, 1823, 851), fill=RULE)
    d.line((578, 853, 1823, 853), fill=(22, 32, 48, 170))
    for x in (635, 805, 975, 1145, 1315, 1485, 1655, 1817):
        d.line((x, 848, x, 859), fill=(75, 95, 114, 165))
    text(d, 578, 880, 'LAUNCH PLANE  /  DESCENDANTS SPAWN AT THE PARENT’S DEATH POSITION', 16, MUTED, 'mono', 1.1)
    return im


def fields_card():
    im = plate(); d = ImageDraw.Draw(im)
    accent = heading(d, 1, 'FORCE FIELDS', ('Three fields,', 'one flow.'))
    text(d, 99, 399, 'The same streams bend as', 25, MUTED)
    text(d, 99, 439, 'the forces overlap in space.', 25, MUTED)
    for i, (name, _, _, _, start, end, color, _, _) in enumerate(FIELDS):
        y = 565 + i * 83
        d.line((102, y - 14, 510, y - 14), fill=RULE)
        text(d, 102, y, f'0{i + 1} / {name.upper()}', 21, color, 'mono', 1.3)
        text(d, 102, y + 33, f'{start/1000:05.2f} – {end/1000:05.2f} s', 17, MUTED, 'mono', 1)
    text(d, 608, 916, 'DASHED CONTOURS SHOW EACH FIELD’S RANGE', 16, accent, 'mono', 1.35)
    return im


def field_overlay(index, x, y, radius, color):
    im = plate(); d = ImageDraw.Draw(im)
    rgb = ImageColor.getrgb(color)
    rect = (x - radius, y - radius, x + radius, y + radius)
    for angle in range(0, 360, 8):
        d.arc(rect, angle, angle + (4 if angle % 32 else 6), fill=(*rgb, 95), width=2)
    for angle in (0, 90, 180, 270):
        r = math.radians(angle)
        cross(d, round(x + radius * math.cos(r)), round(y + radius * math.sin(r)), (*rgb, 140), 8)
    cross(d, x, y, (*rgb, 165), 12)
    if index == 0:
        lx, ly = x - radius + 4, y - radius + 59
    elif index == 1:
        lx, ly = x + 102, y - radius + 54
    else:
        lx, ly = x + 135, y + 116
    text(d, lx, ly, f'0{index + 1} {FIELDS[index][0].upper()}', 17, color, 'mono', 1.3)
    return im


def gallery_card():
    im = plate(); d = ImageDraw.Draw(im)
    accent = heading(d, 2, 'NATIVE SHAPES', ('Five looks. No textures.',))
    text(d, 100, 309, 'One enlarged reference above each live emitter.', 24, MUTED)
    descriptors = ('SOFT FALLOFF', 'SOLID DISC', 'DIRECTIONAL', 'HOLLOW RADIAL', 'FACETED')
    for i, ((kind, shade), x) in enumerate(zip(LOOKS, GALLERY_X)):
        d.rounded_rectangle((x - 156, 409, x + 156, 871), radius=16, fill=PANEL, outline=RULE, width=1)
        d.line((x - 132, 606, x + 132, 606), fill=RULE)
        d.line((x - 132, 794, x + 132, 794), fill=RULE)
        cross(d, x, 507, (91, 115, 143, 75), 99)
        text(d, x - 130, 437, f'0{i + 1}', 17, accent, 'mono')
        text(d, x - 130, 813, kind.upper(), 21, shade, 'mono', 1.2)
        text(d, x - 130, 843, descriptors[i], 16, MUTED, 'mono', 1.5)
    return im


def atlas_texture():
    # Three neighboring tiles share exact edges. Transparent holes vary independently of color.
    s = 4
    x, y, w, h = ATLAS_CROP
    im = Image.new('RGBA', (392 * s, 160 * s))
    d = ImageDraw.Draw(im)
    def poly(points, fill):
        d.polygon([(px * s, py * s) for px, py in points], fill=fill)
    poly([(0, 16), (x - 1, 16), (x - 1, 143), (0, 143)], '#FF007C')
    poly([(x + w, 16), (391, 16), (391, 143), (x + w, 143)], '#FD227D')
    for lo in (0, x + w):
        for k in range(0, 13, 2):
            poly([(lo + k * 10, 16), (lo + k * 10 + 3, 16), (lo + k * 10 + 9, 143),
                  (lo + k * 10 + 6, 143)], '#9C1456')
    def tile(points, fill):
        poly([(x + px, y + py) for px, py in points], fill)
    tile([(64, 1), (83, 16), (120, 22), (116, 49), (126, 68), (115, 92), (110, 113), (82, 118),
          (56, 127), (42, 112), (12, 111), (17, 87), (1, 69), (16, 45), (23, 23), (46, 17)], '#B6DBEA')
    tile([(64, 2), (83, 16), (119, 22), (116, 41), (89, 40), (73, 22), (48, 35), (23, 43), (23, 23), (46, 17)], '#EAF6F8')
    tile([(17, 86), (34, 84), (52, 103), (75, 108), (84, 95), (109, 90), (114, 93), (110, 113),
          (82, 118), (56, 127), (42, 112), (12, 111)], '#799FB9')
    tile([(116, 49), (125, 67), (114, 92), (108, 83), (91, 79), (101, 59)], '#FCFEFF')
    tile([(55, 33), (78, 31), (89, 49), (102, 57), (88, 72), (85, 93), (66, 100), (49, 88),
          (34, 79), (39, 61), (35, 48)], (0, 0, 0, 0))
    tile([(17, 45), (30, 53), (23, 68), (2, 69)], (0, 0, 0, 0))
    tile([(102, 92), (114, 92), (110, 113), (96, 112)], (0, 0, 0, 0))
    # Filter the full drawing, then restore hard tile ownership: the visible magenta must not
    # already have been filtered into the authored crop before the runtime ever sees it.
    final = im.resize((392, 160), Image.Resampling.LANCZOS)
    box = (x, y, x + w, y + h)
    cut = im.crop(tuple(coord * s for coord in box)).resize((w, h), Image.Resampling.LANCZOS)
    final.paste(cut, (x, y))
    return final


def atlas_card(atlas):
    im = plate(); d = ImageDraw.Draw(im)
    accent = heading(d, 3, 'ATLAS FILTERING', ('Edge glow: off / on.',))
    text(d, 99, 309, 'The same hollow crop, velocity stretch and spin. Only the glow changes.', 24, MUTED)
    for x, width in ((98, 590), (755, 520), (1296, 520)):
        d.rounded_rectangle((x, 411, x + width, 880), radius=18, fill=PANEL, outline=RULE, width=2)
    text(d, 127, 445, 'SOURCE ATLAS', 20, INK, 'mono', 2.25)
    text(d, 127, 482, 'MAGENTA = NEIGHBORING SPRITES', 17, '#FF80BA', 'mono', 1.15)
    scale = 1.25
    pos = (145, 528)
    im.alpha_composite(atlas.resize(tuple(round(v * scale) for v in atlas.size), Image.Resampling.NEAREST), pos)
    x, y, w, h = ATLAS_CROP
    cx, cy, cw, ch = [round(n * scale) for n in (x, y, w, h)]
    l, t, r, b = pos[0] + cx, pos[1] + cy, pos[0] + cx + cw, pos[1] + cy + ch
    d.rectangle((l - 1, t - 1, r, b), outline='#63D9F5', width=2)
    d.line((l, b + 8, l, 782, 127, 782), fill=accent, width=1)
    text(d, 127, 801, 'REGION  132,16  /  128 × 128', 18, accent, 'mono', 0.8)
    for i, (xx, center) in enumerate(((755, 1015), (1296, 1555))):
        label = 'OFF / ORIGINAL' if i == 0 else 'ON / CYAN EDGE'
        text(d, xx + 32, 445, label, 20, accent if i else INK, 'mono', 1.6)
        d.line((xx + 32, 783, xx + 485, 783), fill=RULE, width=1)
        text(d, xx + 32, 811, 'WIDTH 0 PX' if i == 0 else 'WIDTH 15 LOCAL PX', 18, MUTED, 'mono', 0.75)
        for yd in (530, 590, 650, 710, 760):
            cross(d, center, yd, (78, 113, 147, 110), 5)
    text(d, 100, 918, 'THE HOLE STAYS OPEN. NO MAGENTA IN THE LIVE CROP.', 17, accent, 'mono', 1.55)
    return im


def write_art(assets):
    atlas = atlas_texture()
    images = {'stage': background(), 'atlas-source': atlas, 'card-fireworks': fireworks_card(),
              'card-fields': fields_card(), 'card-gallery': gallery_card(), 'card-atlas': atlas_card(atlas),
              **{f'field-{name}': field_overlay(i, x, y, r, color)
                 for i, (name, x, y, r, _start, _end, color, _ax, _ay) in enumerate(FIELDS)}}
    for name, im in images.items():
        im.save(assets / f'{name}.png', compress_level=7)
