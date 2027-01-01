"""Offline end-to-end axis checks using a tiny, generated TrueType variable font."""

import json
from pathlib import Path
import tempfile
import unittest

from PIL import Image

try:
    from fontTools.colorLib.builder import buildCOLR, buildCPAL
    from fontTools.designspaceLib import AxisDescriptor, DesignSpaceDocument, SourceDescriptor
    from fontTools.fontBuilder import FontBuilder
    from fontTools.pens.ttGlyphPen import TTGlyphPen
    from fontTools.ttLib import TTFont
    from fontTools.ttLib.tables._f_v_a_r import NamedInstance
    from fontTools.varLib import build
except ImportError as exc:
    raise unittest.SkipTest("variable font fixtures require requirements-test.txt") from exc

import bake


VARIABLE = "AxisFixture.ttf"
STATIC = "AxisStatic.ttf"
COLOR = "AxisColor.ttf"
NAMED = "AxisNamed.ttf"
COLOR_RGB = (0x32, 0x63, 0x94)


def rectangle(x0, y0, x1, y1):
    pen = TTGlyphPen(None)
    pen.moveTo((x0, y0))
    for pt in ((x0, y1), (x1, y1), (x1, y0)):
        pen.lineTo(pt)
    pen.closePath()
    return pen.glyph()


def master(path, delta):
    glyphs = {".notdef": TTGlyphPen(None).glyph(), "A": rectangle(0, 0, 300 + delta, 600),
              "acute": rectangle(0, 620, 60, 680)}
    builder = FontBuilder(1000, isTTF=True)
    builder.setupGlyphOrder(list(glyphs))
    builder.setupCharacterMap({65: "A", 0x301: "acute"})
    builder.setupGlyf(glyphs)
    builder.setupHorizontalMetrics({".notdef": (400, 0), "A": (500 + delta, 0), "acute": (0, 0)})
    builder.setupHorizontalHeader(ascent=800, descent=-200)
    builder.setupNameTable({"familyName": "Axis Fixture", "styleName": "Regular",
                            "psName": "AxisFixture-Regular"})
    builder.setupOS2(version=4, fsSelection=1 << 7, sTypoAscender=800 + delta // 2,
                     sTypoDescender=-200 - delta // 4)
    builder.setupPost()
    builder.save(path)


def generate_fonts(root):
    design = DesignSpaceDocument()
    design.addAxis(AxisDescriptor(name="Weight", tag="wght", minimum=100, default=400, maximum=900,
                                  map=[(100, 100), (400, 400), (650, 775), (900, 900)]))
    # A custom, space-padded tag also checks that wire tags aren't case-folded or stripped.
    design.addAxis(AxisDescriptor(name="Custom Width", tag="WDH ", minimum=0, default=0, maximum=1))
    for file, weight, width, delta in ((STATIC, 400, 0, 0), ("Thin.ttf", 100, 0, -100),
                                       ("Heavy.ttf", 900, 0, 400), ("Wide.ttf", 400, 1, 200)):
        path = root / file
        master(path, delta)
        design.addSource(SourceDescriptor(path=str(path), name=file, location={"Weight": weight, "Custom Width": width}))
    font, _, _ = build(design)
    font.save(root / VARIABLE)
    named = NamedInstance()
    named.subfamilyNameID = font["name"].addMultilingualName({"en": "Medium", "zh": "中等"}, font,
                                                            mac=False, minNameID=256)
    named.coordinates = {"wght": 650, "WDH ": 0}
    font["fvar"].instances.append(named)
    font.save(root / NAMED)
    with TTFont(root / VARIABLE) as color_font:
        color_font["COLR"] = buildCOLR({"A": [("acute", 0)]})
        color_font["CPAL"] = buildCPAL([[(1.0, 0.0, 0.0, 1.0)]])
        color_font.save(root / COLOR)


def settings(**values):
    return [{"tag": tag, "value": value} for tag, value in values.items()]


def span(key, text="A", **kwargs):
    return {"id": key, "text": text, "font": VARIABLE, "size": 250,
            "layers": [{"id": "face", "kind": "fill", "color": "#326394FF"}], **kwargs}


def line(key, *spans, **kwargs):
    return {"id": key, "spans": spans, **kwargs}


class AxisTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        project = tempfile.TemporaryDirectory(prefix="uvsb-axis-project-")
        cls.addClassCleanup(project.cleanup)
        cls.project = bake.abs_path(project.name, "project")
        generate_fonts(cls.project)

    def setUp(self):
        work = tempfile.TemporaryDirectory(prefix="uvsb-axis-work-")
        self.addCleanup(work.cleanup)
        self.work = Path(work.name)
        self.serial = 0

    def request(self, *lines):
        self.serial += 1
        request = self.work / f"request-{self.serial}.json"
        out = self.work / f"out-{self.serial}"
        request.write_text(json.dumps({"version": 1, "lines": lines}), encoding="utf-8")
        out.mkdir()
        return request, out

    def render(self, *lines):
        request, out = self.request(*lines)
        bake.bake(self.project, request, out)
        return json.loads((out / "manifest.json").read_text(encoding="utf-8"))["lines"], out

    def rejects(self, pattern, font=VARIABLE, **wire):
        # Exercise rollback when a face/range validation error follows an already painted line.
        request, out = self.request(line("valid", span("before")), line("invalid", span("check", font=font, **wire)))
        label = rf"line 'invalid', span 'check', font '{font.replace('.', '[.]')}'"
        with self.assertRaisesRegex(bake.BakeError, label + pattern):
            bake.bake(self.project, request, out)
        self.assertEqual(list(out.iterdir()), [])

    def test_avar_and_fractional_axes_change_visible_ink_and_advance(self):
        (default, mapped, fractional), out = self.render(
            line("default", span("a")), line("mapped", span("a", axes=settings(wght=650))),
            line("fractional", span("a", axes=settings(wght=650, **{"WDH ": 0.5}))))
        # wght 650 maps to 0.75 via avar, not the linearly normalized 0.5.
        for rendered, advance, width in ((default, 125, 75), (mapped, 200, 150), (fractional, 225, 175)):
            with self.subTest(line=rendered["id"]):
                self.assertEqual(rendered["advance"], advance)
                self.assertEqual(rendered["inkBounds"], [0, -150, width, 0])
                with Image.open(out / rendered["layers"][0]["file"]) as image:
                    self.assertEqual(image.getchannel("A").getbbox(), (1, 1, width + 1, 151))
                    self.assertEqual(image.getpixel((10, 10)), (*COLOR_RGB, 255))

    def test_default_empty_and_explicit_default_agree_across_graphemes(self):
        (omitted, empty, explicit, joined, split), _ = self.render(
            line("omitted", span("a")), line("empty", span("a", axes=[])),
            line("explicit", span("a", axes=settings(**{"WDH ": 0, "wght": 400}))),
            line("joined", span("a", "A\u0301")),
            line("split", span("base"), span("mark", "\u0301", axes=settings(wght=400))))
        for expected, other in ((omitted, empty), (omitted, explicit), (joined, split)):
            self.assertEqual(expected["advance"], other["advance"])
            self.assertEqual(expected["inkBounds"], other["inkBounds"])
            self.assertEqual(expected["layers"][0]["file"], other["layers"][0]["file"])
        request, out = self.request(line("unsafe", span("base"), span("mark", "\u0301", axes=settings(wght=650))))
        with self.assertRaisesRegex(bake.BakeError, r"unsafe boundary.*'base'.*'mark'.*cluster"):
            bake.bake(self.project, request, out)

    def test_mixed_instances_do_not_leak_across_runs_or_lines(self):
        heavy_axes = settings(wght=900)
        lines = (line("mixed", span("default", tracking=5), span("heavy", axes=heavy_axes, tracking=5), span("reset")),
                 line("heavy-alone", span("a", axes=heavy_axes)), line("default-alone", span("a")))
        (mixed, heavy, default), out = self.render(*lines)
        self.assertEqual(mixed["advance"], default["advance"] * 2 + heavy["advance"] + 10)
        with Image.open(out / mixed["layers"][0]["file"]) as image:
            alpha = image.getchannel("A")
            # The default's 75px width, then the heavy's 175px, then the default again.
            columns = [i for i in range(image.width) if alpha.getpixel((i, 10))]
            self.assertEqual(columns, [*range(1, 76), *range(131, 306), *range(361, 436)])
        _, again = self.render(*lines)
        self.assertEqual({p.name: p.read_bytes() for p in out.iterdir()},
                         {p.name: p.read_bytes() for p in again.iterdir()})

    def test_layout_captures_each_instances_metrics_for_paint(self):
        request, _ = self.request(line("metrics", span("regular"), span("heavy", axes=settings(wght=900))))
        parsed, = bake.parse_request(request, self.project)
        fonts = bake.FontCache(self.project)
        _, _, ((glyphs, _),) = bake.layout(parsed, fonts, (0, 0))
        regular, heavy = glyphs
        self.assertIs(regular.face, heavy.face)
        self.assertEqual((regular.ascender, regular.descender), (800, -200))
        self.assertEqual((heavy.ascender, heavy.descender), (1000, -300))

    def test_cache_reuses_one_native_face_and_exact_normalized_coordinates(self):
        fonts = bake.FontCache(self.project)
        path = self.project / VARIABLE
        source = fonts.faces_for(path)
        for weight in range(400, 900, 7):
            coords = source.normalize((("wght", weight + 0.25), ("WDH ", 0.333)))
            self.assertIs(source.raster_face(coords), source.ft_face)
            self.assertEqual(source.ft_face.get_var_blend_coords(), coords)
            self.assertIs(fonts.faces_for(path), source)
        self.assertEqual(len(fonts.faces), 1)
        self.assertEqual(source.normalize((("wght", 650), ("WDH ", 0.5))), (0.75, 0.5))
        self.assertEqual(source.normalize((("WDH ", 0.5), ("wght", 650))), (0.75, 0.5))

    def test_multilingual_named_styles_do_not_affect_numeric_axes(self):
        axes = settings(wght=650)
        (plain, named), _ = self.render(line("plain", span("a", axes=axes)),
                                        line("named", span("a", font=NAMED, axes=axes)))
        self.assertEqual(plain["advance"], named["advance"])
        self.assertEqual(plain["layers"][0]["file"], named["layers"][0]["file"])

    def test_strict_axes_errors_and_color_fonts_remain_unsupported(self):
        self.rejects(r", axis 'wght':.*static font", font=STATIC, axes=settings(wght=400))
        self.rejects(r", axis 'wght': duplicate", axes=settings(wght=500) * 2)
        self.rejects(r", axis 'WGHT': unknown", axes=settings(WGHT=500))
        self.rejects(r", axis 'wdth': unknown", axes=settings(wdth=100))
        for invalid in (None, "650", True, float("nan"), float("inf"), float("-inf")):
            with self.subTest(value=invalid):
                self.rejects(r", axis 'wght'[.]value: expected a finite number", axes=settings(wght=invalid))
        for invalid in (-1, 99.999, 900.000001, 10 ** 400):
            with self.subTest(value=invalid):
                self.rejects(r", axis 'wght': design value .* outside", axes=settings(wght=invalid))
        for invalid in ("wgh", "wght ", "éƃht", "wgh\t"):
            with self.subTest(tag=invalid):
                self.rejects(r", axis .* expected four printable ASCII", axes=settings(**{invalid: 400}))
        self.rejects(r"[.]axes: expected an array", axes=None)
        self.rejects(r", axis 'wght': missing field 'value'", axes=[{"tag": "wght"}])
        self.rejects(r", axis 'wght': unsupported field 'extra'", axes=[{"tag": "wght", "value": 400, "extra": 1}])
        self.rejects(r": color fonts are not supported", font=COLOR, axes=settings(wght=500))
        (plain, empty), _ = self.render(line("plain", span("a", font=STATIC)),
                                        line("empty", span("a", font=STATIC, axes=[])))
        self.assertEqual(plain["layers"][0]["file"], empty["layers"][0]["file"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
