"""Real outlines and GPOS anchors for boundaries invisible to advance-only tests."""

import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest

from PIL import Image

try:
    from fontTools.feaLib.builder import addOpenTypeFeaturesFromString
    from fontTools.fontBuilder import FontBuilder
    from fontTools.pens.ttGlyphPen import TTGlyphPen
except ImportError as exc:
    raise unittest.SkipTest('generated glyph fixtures require requirements-test.txt') from exc

import bake

DEMO = Path(__file__).resolve().parents[1] / 'storyboard-demo'
sys.path.insert(0, str(DEMO))
from text_layout import PADDING, TextFont


def glyph(*boxes):
    p = TTGlyphPen(None)
    for left, bottom, right, top in boxes:
        p.moveTo((left, bottom))
        for point in ((left, top), (right, top), (right, bottom)):
            p.lineTo(point)
        p.closePath()
    return p.glyph()


def make_font(path):
    # B overlaps A even though the nominal boundary is a transparent column
    # inside B. D clears A but extends left of that same misleading column.
    box = glyph((0, 0, 400, 500))
    glyphs = {'.notdef': glyph(), 'A': box, 'B': glyph((-200, 0, -100, 500), (80, 0, 140, 500)),
              'D': glyph((-60, 0, -30, 500), (80, 0, 140, 500)), 'acute': glyph((0, 0, 50, 100)),
              'ka': box, 'virama': glyph((0, -100, 40, 0)), 'ssa': box, 'AB': box}
    fb = FontBuilder(1000, isTTF=True)
    fb.setupGlyphOrder(list(glyphs))
    fb.setupCharacterMap({65: 'A', 66: 'B', 68: 'D', 0x301: 'acute', 0x915: 'ka', 0x94d: 'virama', 0x937: 'ssa'})
    fb.setupGlyf(glyphs)
    fb.setupHorizontalMetrics({key: (0 if key in ('acute', 'virama') else 500,
                                    {'B': -200, 'D': -60}.get(key, 0)) for key in glyphs})
    fb.setupHorizontalHeader(ascent=800, descent=-200)
    fb.setupNameTable({'familyName': 'Boundary Fixture', 'styleName': 'Regular'})
    fb.setupOS2(sTypoAscender=800, sTypoDescender=-200)
    fb.setupPost()
    addOpenTypeFeaturesFromString(fb.font, '''
        languagesystem DFLT dflt; languagesystem latn dflt;
        markClass acute <anchor 0 0> @TOP;
        feature mark { pos base A <anchor 100 700> mark @TOP; } mark;
        feature liga { sub D D by AB; } liga;
    ''')
    fb.save(path)


class GlyphBoundaryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        scratch = tempfile.TemporaryDirectory(prefix='storyboard-glyph-boundaries-')
        cls.addClassCleanup(scratch.cleanup)
        cls.root = bake.abs_path(scratch.name, 'project')
        cls.path = cls.root / 'test.ttf'
        make_font(cls.path)

    def test_timed_parts_reject_ligatures_and_overlapping_ink(self):
        font = TextFont(self.path)
        for parts, error in [(('D', 'D'), 'unsafe boundary'), (('A', '\u0301'), 'unsafe boundary'),
                             (('A', 'B'), 'overlapping ink')]:
            with self.subTest(parts=parts), self.assertRaisesRegex(ValueError, error):
                font.bake(parts, 100)
        # One timing unit owns the entire overlap and needs no cut.
        self.assertEqual(len(font.bake(('AB',), 100).cuts), 2)

    def test_cut_excludes_negative_bearing_and_keeps_pixels(self):
        font = TextFont(self.path)
        split = font.bake(('A', 'D'), 100)
        self.assertEqual(split.image.tobytes(), font.bake(('AD',), 100).image.tobytes())
        _, cut, _ = split.cuts
        alpha = split.image.getchannel('A')
        # A ends at 40. D's first stroke begins at 44, before the advance 50.
        self.assertTrue(PADDING + 40 <= cut < PADDING + 44)
        self.assertEqual(alpha.crop((0, 0, cut, split.height)).getbbox()[2], PADDING + 40)
        self.assertEqual(alpha.getpixel((PADDING + 45, PADDING + 5)), 255)
        self.assertEqual(alpha.getpixel((PADDING + 50, PADDING + 5)), 0)

    def test_indic_conjunct_valid_whole_but_not_split_by_size_face_or_paint(self):
        other_font = self.root / 'other.ttf'
        other_font.write_bytes(self.path.read_bytes())
        colors = [{'id': 'face', 'kind': 'fill', 'color': '#FFFFFFFF'}]
        a = {'font': self.path.name, 'size': 100, 'id': 'left', 'text': '\u0915\u094d', 'layers': colors}
        b = {**a, 'id': 'right', 'text': '\u0937'}
        for i, (word, override, reject) in enumerate([
                ('\u0915\u094d', {}, False), ('\u0915', {'size': 90}, False),
                ('\u0915\u094d', {'size': 90}, True), ('\u0915\u094d', {'font': other_font.name}, True),
                ('\u0915\u094d', {'layers': [{**colors[0], 'independent': True}]}, True)]):
            req = self.root / 'indic.json'
            req.write_text(json.dumps({'version': 1, 'lines': [{'id': 'indic', 'spans': [{**a, 'text': word}, {**b, **override}]}]}))
            out = self.root / f'indic-{i}'
            out.mkdir()
            if reject:
                with self.assertRaisesRegex(bake.BakeError, "unsafe boundary between spans 'left' and 'right'"):
                    bake.bake(self.root, req, out)
                self.assertFalse(list(out.iterdir()))
            else:
                bake.bake(self.root, req, out)
                self.assertTrue((out / 'manifest.json').is_file())

    def test_positioned_mark_moves_ink_not_material_frame(self):
        gradient = {'id': 'wash', 'kind': 'gradient', 'color': '#FF0000FF', 'endColor': '#0000FFFF',
                    'space': 'line', 'vector': [0, 0, 0, 1]}
        req = self.root / 'mark.json'
        req.write_text(json.dumps({'version': 1, 'lines': [
            {'id': key, 'spans': [{'id': 's', 'text': text, 'font': self.path.name,
                                  'size': 100, 'baselineOffset': 9, 'layers': [gradient]}]}
            for key, text in [('base', 'A'), ('marked', 'A\u0301')]]}))
        _, marked = bake.parse_request(req, self.root)
        _, _, ((glyphs, _),) = bake.layout(marked, bake.FontCache(self.root), (0,))
        self.assertEqual(len(glyphs), 2)
        self.assertNotEqual(glyphs[1].y, glyphs[0].y)  # Real GPOS positioning, not an inert mark.
        out = self.root / 'mark-out'
        out.mkdir()
        bake.bake(self.root, req, out)
        base, marked = json.loads((out / 'manifest.json').read_text())['lines']
        self.assertLess(marked['inkBounds'][1], base['inkBounds'][1])
        rows = []
        for line in (base, marked):
            r, = line['layers']
            with Image.open(out / r['file']) as image:
                rows.append([image.getpixel((int(20-r['x']), int(y-r['y']))) for y in range(-36, 7)])
        self.assertEqual(rows[0], rows[1])
        self.assertGreater(len(set(rows[0])), 30)

    def test_truncated_font_cli_reports_path_without_output(self):
        bad = self.root / 'truncated.ttf'
        bad.write_bytes(struct.pack('>IHHHH', 0x10000, 1, 16, 0, 0))  # Missing table directory.
        output = self.root / 'invalid-font-output'
        run = subprocess.run([sys.executable, '-B', str(DEMO / 'generate_text_fixture.py'), '--font', str(bad),
                              '--output', str(output)], capture_output=True, text=True, timeout=20)
        self.assertEqual(run.returncode, 1)
        self.assertIn(bad.name, run.stderr)
        self.assertNotIn('Traceback', run.stderr)
        self.assertFalse(output.exists())


if __name__ == '__main__':
    unittest.main()
