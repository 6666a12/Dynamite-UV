"""Isolated text-paint validation and exact raster samples (no game runtime)."""

import json
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch

from PIL import Image, ImageChops, ImageDraw

import bake


RED = "#FF0000FF"
BLUE = "#0000FFFF"
STOPS = [{"at": 0, "color": RED}, {"at": 0.5, "color": "#00FF0080"}, {"at": 1, "color": BLUE}]
FONT = Path(__file__).resolve().parents[2] / "editor" / "assets" / "fonts" / "SpaceGrotesk-Medium.ttf"


def sample(tile, x, y):
    if tile is None or not (tile.x <= x < tile.box[2] and tile.y <= y < tile.box[3]):
        return 0, 0, 0, 0
    return tile.image.getpixel((x - tile.x, y - tile.y))


def core(w, h, x=0, y=0):
    return bake.Tile(Image.new("L", (w, h), 255), x, y)


class PaintTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="uvsb-paint-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name).resolve()
        self.project = self.root / "project"
        self.project.mkdir()
        self.writer = bake.Writer(self.root)
        self.serial = 0

    def layer(self, kind, **options):
        d = {"id": "paint", "kind": kind, **options}
        return bake.parse_layers([d], "test.layers", self.project)[0]

    def render(self, layer, raw, span=None, line=None, scale=1):
        if span is None:
            l, t, r, b = raw.box
            span = l, r, t, b
        return bake.paint(layer, raw, (), line if line is not None else span, span, scale, self.writer)

    def texture(self, name="surface.png"):
        path = self.project / name
        path.parent.mkdir(exist_ok=True, parents=True)
        image = Image.new("RGBA", (4, 2))
        image.putdata([(0, 0, 255, 255), (255, 0, 0, 255), (255, 0, 0, 255), (0, 255, 0, 128)] * 2)
        image.save(path)
        return path

    def bake_fixture(self, *lines):
        if not (self.project / FONT.name).exists():
            shutil.copyfile(FONT, self.project / FONT.name)
        self.serial += 1
        req = self.root / f"request-{self.serial}.json"
        req.write_text(json.dumps({"version": 1, "lines": lines}), encoding="utf-8")
        out = self.root / f"output-{self.serial}"
        out.mkdir()
        bake.bake(self.project, req, out)
        return json.loads((out / "manifest.json").read_text(encoding="utf-8"))["lines"], out

    def test_gradient_legacy_direction_and_stop_alpha_exact_pixels(self):
        legacy = self.layer("gradient", color=RED, endColor=BLUE)
        raw = core(8, 4)
        img = self.render(legacy, raw)
        self.assertEqual(sample(img, 1, 2), (207, 0, 48, 255))
        self.assertEqual(sample(img, 1, 0), sample(img, 1, 3))
        diagonal = self.layer("gradient", color=RED, endColor=BLUE, vector=[0, 0, 1, 1])
        self.assertEqual(sample(self.render(diagonal, raw), 1, 2), (151, 0, 104, 255))
        backward = self.layer("gradient", color=RED, endColor=BLUE, vector=[1, 0, 0, 0])
        self.assertEqual(sample(self.render(backward, raw), 1, 2), (48, 0, 207, 255))

        # Stop colors override the serialized legacy endpoints, including alpha.
        raw = core(9, 9)
        raw.image.putpixel((3, 4), 128)
        raw.image.putpixel((4, 4), 0)
        vertical = self.layer("gradient", color="#00000000", endColor="#00000000", stops=STOPS,
                              vector=[0, 0, 0, 1])
        img = self.render(vertical, raw, span=(0, 9, 0.5, 8.5))
        self.assertEqual(sample(img, 3, 0), (255, 0, 0, 255))
        self.assertEqual(sample(img, 3, 2), (128, 128, 0, 192))
        self.assertEqual(sample(img, 3, 4), (0, 255, 0, 64))
        self.assertEqual(sample(img, 4, 4)[3], 0)
        self.assertEqual(sample(img, 3, 6), (0, 128, 128, 192))
        self.assertEqual(sample(img, 3, 8), (0, 0, 255, 255))

    def test_gradient_validation(self):
        for vector in ([0, 0, 0, 0], [0, 1, 0], [0, 0, 1, 2], [0, 0, float("nan"), 1]):
            with self.subTest(vector=vector), self.assertRaisesRegex(bake.BakeError, "vector"):
                self.layer("gradient", color=RED, endColor=BLUE, vector=vector)
        for stops in ([], STOPS[:-1], STOPS[1:], [*STOPS[:2], *STOPS[1:]],
                      [{"at": i / 32, "color": RED} for i in range(33)],
                      [{"at": 0, "color": "red"}, STOPS[-1]]):
            with self.subTest(stops=stops), self.assertRaisesRegex(bake.BakeError, "stops"):
                self.layer("gradient", color=RED, endColor=BLUE, stops=stops)
        with self.assertRaisesRegex(bake.BakeError, "endColor"):
            self.layer("gradient", color=RED, stops=STOPS)
        with self.assertRaisesRegex(bake.BakeError, "unsupported field 'vector'"):
            self.layer("fill", color=RED, vector=[0, 0, 1, 1])

    def test_inner_stroke_stays_inside_and_follows_holes(self):
        image = Image.new("L", (13, 13))
        draw = ImageDraw.Draw(image)
        draw.rectangle((2, 2, 10, 10), fill=255)
        draw.rectangle((5, 5, 7, 7), fill=0)
        draw.point((2, 3), fill=112)
        raw = bake.Tile(image, 0, 0)
        inner = self.layer("inner-stroke", color=RED, radius=1)
        img = self.render(inner, raw)
        self.assertEqual(img.box, (2, 2, 11, 11))
        self.assertEqual(sample(img, 2, 6), (255, 0, 0, 255))
        self.assertEqual(sample(img, 2, 3), (255, 0, 0, 112))
        self.assertEqual(sample(img, 4, 6), (255, 0, 0, 255))
        self.assertEqual(sample(img, 4, 4), (255, 0, 0, 149))
        self.assertEqual(sample(img, 5, 6)[3], 0)
        self.assertEqual(sample(img, 3, 6)[3], 0)
        self.assertEqual(sample(img, 1, 6)[3], 0)
        actual = Image.new("L", image.size)
        actual.paste(img.image.getchannel("A"), (img.x, img.y))
        self.assertIsNone(ImageChops.subtract(actual, image).getbbox())
        wide = self.layer("inner-stroke", color=RED, radius=64)
        self.assertEqual(self.render(wide, raw).image.getchannel("A").tobytes(), image.crop(img.box).tobytes())
        fractional = self.layer("inner-stroke", color=RED, radius=0.5)
        self.assertEqual(sample(self.render(fractional, raw), 4, 6), (255, 0, 0, 128))
        self.assertEqual(sample(self.render(fractional, raw, scale=2), 4, 6), (255, 0, 0, 255))
        for options in ({"radius": 0}, {"radius": 65}, {"radius": 1, "dx": 1}, {"radius": 1, "dy": -1}):
            with self.subTest(options=options), self.assertRaises(bake.BakeError):
                self.layer("inner-stroke", color=RED, **options)

    def test_bitmap_fit_project_and_core_alpha(self):
        path = self.texture("surfaces/嵌图.PNG")
        raw = core(8, 8)
        raw.image.putpixel((3, 3), 0)
        raw.image.putpixel((7, 4), 128)
        relative = r"surfaces\嵌图.PNG"
        default = self.layer("bitmap", texture=relative)
        self.assertEqual(default.texture, path)
        cover = self.render(default, raw)
        contain = self.render(self.layer("bitmap", texture=relative, fit="contain"), raw)
        stretch = self.render(self.layer("bitmap", texture=relative, fit="stretch"), raw)
        self.assertEqual(sample(cover, 3, 0), (255, 0, 0, 255))
        self.assertEqual(sample(cover, 3, 3)[3], 0)
        self.assertEqual(sample(contain, 3, 0)[3], 0)
        self.assertEqual(sample(contain, 3, 7)[3], 0)
        self.assertEqual(sample(contain, 0, 3), (0, 0, 255, 255))
        self.assertEqual(sample(stretch, 0, 0), (0, 0, 255, 255))
        self.assertEqual(sample(stretch, 7, 4), (0, 255, 0, 64))
        self.assertEqual(sample(self.render(default, raw, span=(2, 6, 2, 6)), 7, 0), (0, 255, 0, 128))
        self.assertEqual(sample(self.render(self.layer("bitmap", texture=relative, fit="stretch"), raw,
                                          span=(2, 6, 2, 6)), 0, 0), (0, 0, 255, 255))

    def test_bitmap_converts_source_once_across_overhangs_and_spans(self):
        path = self.texture()
        layer = self.layer("bitmap", texture=path.name)
        raw = core(16, 12)
        original = Image.Image.convert
        premultiplied_sizes = []

        def count(image, mode=None, *args, **kwargs):
            if mode == "RGBa":
                premultiplied_sizes.append(image.size)
            return original(image, mode, *args, **kwargs)

        with patch.object(Image.Image, "convert", count):
            for _ in range(8):
                tile = self.render(layer, raw, span=(4, 8, 4, 8))
                self.assertEqual(sample(tile, 15, 11), (0, 255, 0, 128))
        self.assertEqual(premultiplied_sizes, [(4, 2)])

    def test_bitmap_rejects_outside_paths_formats_and_budget_excess(self):
        path = self.texture()
        outside = self.root / "outside.png"
        shutil.copyfile(path, outside)
        for candidate in ("../outside.png", str(outside), "./surface.png", "surfaces/../surface.png",
                          "NUL.png", "surface.png:stream", "missing.png", "x.jpg", r"\server\share\x.png"):
            with self.subTest(path=candidate), self.assertRaisesRegex(bake.BakeError, "texture"):
                self.layer("bitmap", texture=candidate)
        with self.assertRaisesRegex(bake.BakeError, "fit"):
            self.layer("bitmap", texture=path.name, fit="tile")
        escape = self.project / "escape.png"
        try:
            escape.symlink_to(outside)
        except (OSError, NotImplementedError):
            pass  # Symbolic links can require privileges on Windows test runners.
        else:
            with self.assertRaisesRegex(bake.BakeError, "inside the project"):
                self.layer("bitmap", texture=escape.name)
        Image.new("RGB", (4, 4)).save(self.project / "fake.png", format="JPEG")
        with self.assertRaisesRegex(bake.BakeError, "PNG"):
            self.render(self.layer("bitmap", texture="fake.png"), core(4, 4))
        red, blue = (Image.new("RGBA", (4, 4), c) for c in ("red", "blue"))
        red.save(self.project / "animated.png", save_all=True, append_images=[blue], duration=100)
        with self.assertRaisesRegex(bake.BakeError, "static PNG"):
            self.render(self.layer("bitmap", texture="animated.png"), core(4, 4))
        with patch.object(bake, "MAX_PAINT_TEXTURE_BYTES", 32), self.assertRaisesRegex(bake.BakeError, "bytes"):
            self.render(self.layer("bitmap", texture=path.name), core(4, 4))
        with patch.object(bake, "MAX_PAINT_TEXTURE_TOTAL_PIXELS", 7), self.assertRaisesRegex(bake.BakeError, "budget"):
            self.render(self.layer("bitmap", texture=path.name), core(4, 4))

    def test_builtin_patterns_are_distinct_reproducible_and_core_clipped(self):
        raw = core(32, 24, -7, -12)
        raw.image.putpixel((2, 2), 0)
        raw.image.putpixel((3, 2), 117)
        outputs = set()
        for mode in ("grain", "brushed", "dots", "scanlines", "glint"):
            with self.subTest(mode=mode):
                layer = self.layer("pattern", pattern=mode, color="#000000FF", endColor="#FFFFFFFF", period=4)
                a = self.render(layer, raw)
                b = self.render(layer, raw)
                outputs.add(a.image.tobytes())
                self.assertGreater(len(set(a.image.get_flattened_data())), 2)
                self.assertEqual(a.image.tobytes(), b.image.tobytes())
                self.assertEqual(a.image.getchannel("A").tobytes(), raw.image.tobytes())
                zero = self.layer("pattern", pattern=mode, color=RED, endColor=BLUE, strength=0)
                self.assertEqual(sample(self.render(zero, raw), 0, 0), (255, 0, 0, 255))
        self.assertEqual(len(outputs), 5)
        for fields in ({"pattern": "external"}, {"period": 0}, {"period": 4097}, {"strength": -0.01}, {"strength": 1.01}):
            options = {"pattern": "grain", "color": RED, "endColor": BLUE, **fields}
            with self.subTest(options=options), self.assertRaises(bake.BakeError):
                self.layer("pattern", **options)
        tiny = self.layer("pattern", pattern="grain", color=RED, endColor=BLUE, period=5e-324)
        self.assertIsNotNone(self.render(tiny, raw))

    def test_line_surface_framing_survives_paint_groups_and_keeps_span_restart(self):
        # Different sizes and baselines create two HarfBuzz runs with distinct
        # metrics. Separately emitted line-space paint must match the joined paint.
        d = {"id": "wash", "kind": "gradient", "color": RED, "endColor": BLUE,
             "vector": [0, 0, 1, 1], "space": "line"}

        def span(key, text, size, baseline, paint):
            return {"id": key, "text": text, "font": FONT.name, "size": size,
                    "baselineOffset": baseline, "layers": [paint]}

        lines = []
        for align in ("left", "center", "right"):
            for key, extra in (("joined", {}), ("split", {"independent": True}), ("local", {"space": "span"})):
                paint = {**d, **extra}
                lines.append({"id": f"{align}-{key}", "align": align, "scale": 2,
                              "spans": [span("a", "H", 42, -8, paint), span("b", "g", 67, 5, paint)]})
        painted, out = self.bake_fixture(*lines)
        repeat, again = self.bake_fixture(*lines)
        self.assertEqual(painted, repeat)
        self.assertEqual({p.name: p.read_bytes() for p in out.iterdir()},
                         {p.name: p.read_bytes() for p in again.iterdir()})

        def tile(record):
            with Image.open(out / record["file"]) as src:
                return bake.Tile(src.copy(), round(record["x"] * 2), round(record["y"] * 2))

        for joined, split, local in zip(painted[::3], painted[1::3], painted[2::3]):
            self.assertEqual(joined["advance"], split["advance"])
            self.assertEqual(joined["inkBounds"], split["inkBounds"])
            self.assertEqual(len(joined["layers"]), 1)
            joined_image = tile(joined["layers"][0])
            for split_rec, local_rec in zip(split["layers"], local["layers"]):
                split_image, local_image = tile(split_rec), tile(local_rec)
                distinct = 0
                for y in range(split_image.y, split_image.box[3]):
                    for x in range(split_image.x, split_image.box[2]):
                        src = sample(split_image, x, y)
                        if src[3] == 255:
                            self.assertEqual(src, sample(joined_image, x, y))
                            local_px = sample(local_image, x, y)
                            self.assertEqual(local_px[3], 255)
                            distinct += src != local_px
                self.assertGreater(distinct, 100)


if __name__ == "__main__":
    unittest.main(verbosity=2)
