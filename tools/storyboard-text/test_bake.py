"""Direct backend regressions with the repository's licensed static TTF/OTFs."""

from copy import deepcopy
from hashlib import sha256
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from PIL import Image

import bake


TOOL = Path(__file__).resolve().with_name("bake.py")
ROOT = TOOL.parents[2]
TTF = "fonts/SpaceGrotesk-Medium.ttf"
OTF = "fonts/SourceHanSansCN-Regular.otf"
BOLD = "fonts/SourceHanSansCN-Bold.otf"


def layer(key="face", kind="fill", color="#FFFFFFFF", **params):
    return {"id": key, "kind": kind, "color": color, **params}


def span(key, text, font=TTF, size=64, layers=None, **params):
    return {"id": key, "text": text, "font": font, "size": size,
            "layers": layers if layers is not None else [layer()], **params}


def line(key, *spans, **params):
    return {"id": key, "spans": spans, **params}


def png(out, record):
    with Image.open(out / record["file"]) as image:
        image.load()
        return image.copy()


def visible_box(out, record):
    box = png(out, record).getchannel("A").getbbox()
    if box is None:
        return None
    return (record["x"] + box[0] / record["scale"], record["y"] + box[1] / record["scale"],
            record["x"] + box[2] / record["scale"], record["y"] + box[3] / record["scale"])


def at(out, record, x, y):
    sx, sy = round((x - record["x"]) * record["scale"]), round((y - record["y"]) * record["scale"])
    image = png(out, record)
    if 0 <= sx < image.width and 0 <= sy < image.height:
        return image.getpixel((sx, sy))
    return 0, 0, 0, 0


class BakeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        scratch = tempfile.TemporaryDirectory(prefix="uvsb-text-tests-")
        cls.addClassCleanup(scratch.cleanup)
        cls.root = Path(scratch.name)
        cls.project = cls.root / "author project 授权"
        for font in (TTF, OTF, BOLD):
            dest = cls.project / font
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / "editor" / "assets" / font, dest)

    def setUp(self):
        scratch = tempfile.TemporaryDirectory(dir=self.root)
        self.addCleanup(scratch.cleanup)
        self.scratch = Path(scratch.name)
        self.serial = 0

    def invoke_paths(self, *lines, raw=None):
        self.serial += 1
        out = self.scratch / f"output {self.serial}"
        out.mkdir()
        request = self.scratch / f"request {self.serial}.json"
        request.write_text(raw if raw is not None else json.dumps({"version": 1, "lines": lines}, ensure_ascii=False),
                           encoding="utf-8")
        return request, out

    def bake(self, *lines):
        request, out = self.invoke_paths(*lines)
        bake.bake(self.project, request, out)
        manifest = json.loads((out / "manifest.json").read_text(encoding="utf-8"))
        self.assertEqual(manifest["version"], 1)
        self.assertEqual({p.name for p in out.iterdir()},
                         {"manifest.json"} | {r["file"] for ln in manifest["lines"] for r in ln["layers"]})
        return manifest["lines"], out

    def rejects(self, pattern, *lines, raw=None):
        req, out = self.invoke_paths(*lines, raw=raw)
        with self.assertRaisesRegex(bake.BakeError, pattern):
            bake.bake(self.project, req, out)
        self.assertEqual(list(out.iterdir()), [])

    def test_real_kerning_and_positions_across_paint_spans(self):
        (word, split, a, v), out = self.bake(
            line("word", span("together", "AV")),
            line("split", span("a", "A"), span("v", "V", layers=[layer(color="#FF803FFF")])),
            line("A", span("a", "A")), line("V", span("v", "V")))
        self.assertEqual(word["advance"], split["advance"])
        self.assertLess(word["advance"], a["advance"] + v["advance"])  # Real GPOS kerning.
        self.assertEqual(word["inkBounds"], split["inkBounds"])
        self.assertEqual([r["span"] for r in split["layers"]], ["a", "v"])
        self.assertEqual(visible_box(out, word["layers"][0]), tuple(word["inkBounds"]))

    def test_same_static_stack_can_cross_ligature_or_grapheme(self):
        (whole, split, isolated_f, isolated_i, nfc, nfd), _ = self.bake(
            line("whole", span("fi", "fi")),
            line("split", span("f", "f", layers=[layer("static-a")]),
                 span("i", "i", layers=[layer("static-b")])),
            line("isolated-f", span("f", "f")), line("isolated-i", span("i", "i")),
            line("nfc", span("accent", "é")), line("nfd", span("base", "e"), span("mark", "\u0301")))
        self.assertNotEqual(whole["advance"], isolated_f["advance"] + isolated_i["advance"])
        self.assertEqual(whole["advance"], split["advance"])
        self.assertEqual(whole["layers"][0]["file"], split["layers"][0]["file"])
        self.assertEqual(split["layers"][0]["span"], "")
        self.assertEqual(nfc["layers"][0]["file"], nfd["layers"][0]["file"])

    def test_unsafe_paint_tracking_baseline_and_font_boundaries(self):
        touch = r"line 'title'.*unsafe boundary.*'left'.*'right'.*cluster"
        for right in (span("right", "i", layers=[layer(color="#FF0000FF")]),
                      span("right", "i", tracking=1),
                      span("right", "i", baselineOffset=1),
                      span("right", "i", layers=[layer(independent=True)])):
            with self.subTest(right=right):
                self.rejects(touch, line("title", span("left", "f"), right))
        self.rejects(touch, line("title", span("left", "a"),
                                  span("right", "\u0327", layers=[layer(color="#00FF00FF")])))
        self.rejects(touch, line("title", span("left", "e"), span("right", "\u0301", font=OTF)))
        self.rejects(touch, line("title", span("left", "e"), span("right", "\u0301", size=49)))

    def test_mixed_faces_sizes_tracking_and_common_baseline(self):
        a = span("a", "A", size=43, tracking=3.25, layers=[layer(color="#FFFFFFFE")])
        han = span("han", "听见", font=OTF, size=50, baselineOffset=-7, tracking=0,
                   layers=[layer(color="#88C5FFFF")])
        b = span("b", "的光", font=BOLD, size=37, baselineOffset=5, layers=[layer(color="#B1FFFFFF")])
        g = span("g", "g", size=29, layers=[layer(color="#AAAAAAFF")])
        (mixed, single_a, single_han, unshifted_han, single_b, single_g), out = self.bake(
            line("mix", a, han, b, g, scale=2), line("latin", a, scale=2),
            line("han", han, scale=2), line("unshifted", {**han, "baselineOffset": 0}, scale=2),
            line("bold", b, scale=2), line("g", g, scale=2))
        a1, h1, b1, g1 = (v["advance"] for v in (single_a, single_han, single_b, single_g))
        self.assertEqual(mixed["advance"], a1 + 3.25 + h1 + b1 + g1)
        by_span = {r["span"]: r for r in mixed["layers"]}
        self.assertEqual(list(by_span), ["a", "han", "b", "g"])
        for key, only in (("a", single_a), ("han", single_han), ("b", single_b), ("g", single_g)):
            self.assertAlmostEqual(by_span[key]["y"], only["layers"][0]["y"], delta=0.5)
        self.assertAlmostEqual(by_span["han"]["x"] - single_han["layers"][0]["x"], a1 + 3.25, delta=0.5)
        self.assertEqual(single_han["layers"][0]["file"], unshifted_han["layers"][0]["file"])
        self.assertEqual(single_han["layers"][0]["y"], unshifted_han["layers"][0]["y"] - 7)
        self.assertGreater(visible_box(out, by_span["g"])[3], 0)  # Descender below the common baseline.

    def test_span_gradient_resets_and_line_gradient_does_not(self):
        colors = {"color": "#FF0000FF", "endColor": "#0000FFFF"}
        local = layer("color", "gradient", **colors)
        shared = layer("color", "gradient", space="line", **colors)
        (local_line, shared_line, exposed_line), out = self.bake(
            line("local", span("a", "H", layers=[local]), span("b", "中", font=OTF, layers=[local])),
            line("shared", span("a", "H", layers=[shared]), span("b", "中", font=OTF, layers=[shared])),
            line("exposed", span("a", "H", layers=[{**shared, "independent": True}]),
                 span("b", "中", font=OTF, layers=[{**shared, "independent": True}])))
        self.assertEqual([r["span"] for r in local_line["layers"]], ["a", "b"])
        self.assertEqual([r["span"] for r in shared_line["layers"]], [""])
        self.assertEqual([r["span"] for r in exposed_line["layers"]], ["a", "b"])
        # Recompute the exact line-space gradient at each opaque sample. Each
        # independently emitted span must agree with the combined paint block.
        merged, = shared_line["layers"]
        combined = png(out, merged)
        for rec, local_rec in zip(exposed_line["layers"], local_line["layers"]):
            image = png(out, rec)
            local_image = png(out, local_rec)
            self.assertNotEqual(rec["file"], local_rec["file"])
            n = 0
            for py in range(image.height):
                for px in range(image.width):
                    pixel = image.getpixel((px, py))
                    if pixel[3] != 255:
                        continue
                    x = px + rec["x"]
                    t = min(1, max(0, (x + 0.5) / exposed_line["advance"]))
                    self.assertEqual(pixel, (round(255 * (1 - t)), 0, round(255 * t), 255))
                    self.assertEqual(pixel, combined.getpixel((round(x - merged["x"]),
                                                                py + round(rec["y"] - merged["y"]))))
                    self.assertEqual(local_image.getpixel((px, py))[3], 255)
                    n += 1
            self.assertGreater(n, 100)
        (tracked, one), _ = self.bake(
            line("tracked", span("a", "H", tracking=21, layers=[local]), span("b", "中", font=OTF, layers=[local])),
            line("one", span("a", "H", layers=[local])))
        self.assertEqual(tracked["layers"][0]["file"], one["layers"][0]["file"])
        self.rejects("unsafe boundary", line("ligature", span("lead", "f", layers=[local]),
                                               span("tail", "i", layers=[local])))

    def test_order_static_composite_and_independent_effects(self):
        red = layer("red", color="#FF0000FF")
        blue = layer("blue", color="#0000FFFF")
        green = layer("green", color="#00FF0080")
        effects = [layer("shadow", "shadow", "#282030FF", dx=7, dy=9, independent=True),
                   layer("glow", "glow", "#55AAFFFF", radius=6, independent=True)]
        stroke = layer("rim", "stroke", "#FF5500FF", radius=3, independent=True)
        front = layer("front", color="#00000000", independent=True)
        (styled, swapped, raw, plain_shadow), out = self.bake(
            line("styled", span("word", "H", layers=[stroke, red, green]), back=effects, front=[front]),
            line("swapped", span("word", "H", layers=[red, blue])),
            line("raw", span("word", "H")),
            line("shadow", span("word", "H"), back=[layer("shadow", independent=True)]))
        shadow, glow, rim, chip, placeholder = styled["layers"]
        self.assertEqual([(r["scope"], r["span"]) for r in styled["layers"]],
                         [("back", ""), ("back", ""), ("span", "word"), ("span", "word"), ("front", "")])
        self.assertEqual([r["id"] for r in (shadow, glow, rim, placeholder)], ["shadow", "glow", "rim", "front"])
        self.assertRegex(chip["id"], r"^__baked-[0-9a-f]{24}$")
        self.assertEqual((placeholder["width"], placeholder["height"]), (1, 1))
        self.assertIsNone(visible_box(out, placeholder))
        ref = raw["layers"][0]
        self.assertEqual(visible_box(out, shadow), tuple(v + d for v, d in zip(visible_box(out, ref), (7, 9, 7, 9))))
        self.assertEqual(png(out, plain_shadow["layers"][0]).getchannel("A").tobytes(),
                         png(out, shadow).getchannel("A").tobytes())
        ref_box = visible_box(out, ref)
        for record in (rim, glow):
            box = visible_box(out, record)
            self.assertLess(box[0], ref_box[0])
            self.assertLess(box[1], ref_box[1])
            self.assertGreater(box[2], ref_box[2])
            self.assertGreater(box[3], ref_box[3])
        self.assertEqual(visible_box(out, glow), tuple(styled["inkBounds"]))
        img = png(out, ref)
        sx, sy = next((x, y) for x in range(1, img.width - 1) for y in range(1, img.height - 1)
                      if img.getpixel((x, y))[3] == 255)
        x, y = ref["x"] + sx, ref["y"] + sy
        self.assertEqual(at(out, rim, x, y)[3], 0)  # External ring, not a filled glyph.
        self.assertEqual(at(out, chip, x, y), (127, 128, 0, 255))
        self.assertEqual(at(out, swapped["layers"][0], x, y), (0, 0, 255, 255))

    def test_line_effect_uses_union_of_raw_glyphs_not_painted_spans(self):
        glow = layer("halo", "glow", "#19AAFFFF", radius=10, independent=True)
        (whole, split), out = self.bake(
            line("whole", span("whole", "AV"), back=[glow]),
            line("split", span("A", "A", layers=[layer("gone", color="#FFFFFFFF", dx=-300)]),
                 span("V", "V", layers=[]), back=[glow]))
        self.assertEqual(whole["layers"][0]["file"], split["layers"][0]["file"])
        self.assertEqual(visible_box(out, whole["layers"][0]), visible_box(out, split["layers"][0]))
        self.assertLess(split["inkBounds"][0], whole["inkBounds"][0])  # Only local paint moved left.

    def test_anchor_gutter_pixel_hash_and_repeatability(self):
        s = span("text", "  AV  ", font=TTF, size=49, baselineOffset=-2,
                 layers=[layer(color="#33CC99FF")])
        lines = [line(key, s, align=key.split("-")[0], scale=2) for key in ("left-1", "center-1", "right-1")]
        (left, center, right), out = self.bake(*lines)
        (_, _, _), again = self.bake(*deepcopy(lines))
        self.assertEqual(left["advance"], center["advance"])
        self.assertEqual(left["advance"], right["advance"])
        self.assertEqual(left["inkBounds"][1::2], right["inkBounds"][1::2])
        self.assertGreater(left["inkBounds"][0], 0)
        self.assertLess(right["inkBounds"][2], 0)
        self.assertAlmostEqual(left["inkBounds"][0] - center["inkBounds"][0], left["advance"] / 2, delta=0.5)
        self.assertAlmostEqual(left["inkBounds"][0] - right["inkBounds"][0], left["advance"], delta=0.5)
        self.assertEqual({p.name: p.read_bytes() for p in out.iterdir()},
                         {p.name: p.read_bytes() for p in again.iterdir()})
        rec, = center["layers"]
        image = png(out, rec)
        self.assertEqual(image.mode, "RGBA")
        self.assertEqual(image.size, (rec["width"], rec["height"]))
        self.assertEqual(image.getchannel("A").getbbox(), (1, 1, image.width - 1, image.height - 1))
        self.assertEqual(visible_box(out, rec), tuple(center["inkBounds"]))
        stamp = sha256(struct.pack(">II", *image.size) + image.tobytes()).hexdigest()
        self.assertEqual(rec["file"], stamp + ".png")
        top = [image.getpixel((x, 0)) for x in range(image.width)]
        self.assertTrue(all(p[3] == 0 for p in top))
        self.assertIn((0x33, 0xCC, 0x99, 0), top)

    def test_clip_dimension_edge_and_transactional_budget_failure(self):
        # Merge identical masks at distant origins: exactly 4096 physical px
        # including gutters succeeds, while 4097 must fail after line one.
        (base,), _ = self.bake(line("baseline", span("a", "H"), scale=2))
        width = base["layers"][0]["width"]
        # Offset per layer is bounded; stretch the range using symmetric shifts.
        half = (bake.MAX_TEXTURE_SIDE - width) / 4
        a = layer("left", dx=-half)
        b = layer("right", dx=half)
        edge = line("edge", span("a", "H", layers=[a, b]), scale=2)
        (exact,), out = self.bake(edge)
        rec, = exact["layers"]
        self.assertEqual(rec["width"], bake.MAX_TEXTURE_SIDE)
        self.assertEqual(png(out, rec).getchannel("A").getbbox()[2], bake.MAX_TEXTURE_SIDE - 1)
        too_wide = line("too-wide", span("a", "H", layers=[a, {**b, "dx": half + 0.5}]), scale=2)
        self.rejects(r"line 'too-wide'.*4097.*budget", edge, too_wide)

    def test_encoded_png_limit_is_inclusive_and_rolls_back_previous_lines(self):
        small = line("small", span("blank", " ", layers=[layer(independent=True)]))
        large = line("large", span("title", "Repeated glyphs", layers=[layer(independent=True)]))
        records, out = self.bake(small, large)
        lengths = [(out / r["layers"][0]["file"]).stat().st_size for r in records]
        self.assertLess(lengths[0], lengths[1])
        self.assertEqual(bake.MAX_PNG_BYTES, 16 * 1024 * 1024)
        with patch.object(bake, "MAX_PNG_BYTES", lengths[1]):
            self.bake(small, large)
        with patch.object(bake, "MAX_PNG_BYTES", lengths[1] - 1):
            self.rejects(r"line 'large'.*layer 'face'.*single PNG limit", small, large)

    def test_invalid_font_paths_formats_text_and_json(self):
        for path in ("../outside.ttf", "fonts/../work.ttf", "C:\\Windows\\A.ttf", "fonts/a.ttf:stream",
                     "\\\\server\\x.ttf", "fonts/NUL.ttf", "fonts/missing.ttf", "fonts/here.ttc"):
            with self.subTest(path=path):
                self.rejects(r"line 'bad'.*span 'a'.*font", line("bad", span("a", "X", font=path)))
        escaped = self.project / "fonts" / "escape.ttf"
        outside = self.root / "external.ttf"
        shutil.copyfile(self.project / TTF, outside)
        try:
            escaped.symlink_to(outside)
        except OSError:
            pass  # Some Windows test runners cannot make symlinks.
        else:
            self.addCleanup(escaped.unlink)
            self.rejects("must be a file inside the project", line("bad", span("a", "X", font="fonts/escape.ttf")))
        invalid = self.project / "fonts" / "collection.ttf"
        invalid.write_bytes(b"ttcf" + bytes(128))
        self.addCleanup(invalid.unlink)
        self.rejects("not a collection", line("bad", span("a", "X", font="fonts/collection.ttf")))
        self.rejects(r"missing glyph for U\+4E2D", line("bad", span("a", "中")))
        for text in ("a\nb", "x\u200dy", "שלום", "x\uFE0F"):
            with self.subTest(text=text):
                self.rejects("not supported in a horizontal LTR line", line("bad", span("a", text)))
        self.rejects("finite number", raw=json.dumps({"version": 1, "lines": [line("bad", span("a", "x", size=float("nan")))]}))
        self.rejects("duplicate JSON field 'version'", raw='{"version":1,"version":1,"lines":[]}')
        self.rejects("unsupported field 'vertical'", line("bad", span("a", "x"), vertical=True))
        self.rejects("expected a safe ID", line("bad.line", span("a", "x")))
        self.rejects("starting with '__' are reserved", line("bad", span("a", "x", layers=[layer("__baked-key")])))
        (native_ids,), _ = self.bake(line("-line", span("-span", "x", layers=[layer("-layer", independent=True)])))
        self.assertEqual(native_ids["layers"][0]["id"], "-layer")

    def test_cli_scratch_confinement_and_clear_diagnostics(self):
        request, out = self.invoke_paths(line("test", span("text", "A", font=TTF.replace("/", "\\"))))
        args = [sys.executable, "-B", str(TOOL), "--project", str(self.project), "--request", str(request),
                "--output", str(out)]
        result = subprocess.run(args, capture_output=True, text=True, timeout=20)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stderr, "")
        original = {p.name: p.read_bytes() for p in out.iterdir()}
        fail = subprocess.run(args, capture_output=True, text=True, timeout=20)
        self.assertNotEqual(fail.returncode, 0)
        self.assertIn("empty private directory", fail.stderr)
        self.assertNotIn("Traceback", fail.stderr)
        self.assertEqual({p.name: p.read_bytes() for p in out.iterdir()}, original)
        args[-1] = "relative-directory"
        fail = subprocess.run(args, capture_output=True, text=True, timeout=20)
        self.assertNotEqual(fail.returncode, 0)
        self.assertIn("expected an absolute path", fail.stderr)


if __name__ == "__main__":
    unittest.main(verbosity=2)
