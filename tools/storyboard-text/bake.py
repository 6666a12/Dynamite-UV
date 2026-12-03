"""Private v1 author-time worker: horizontal LTR outlines → cropped straight-RGBA PNGs.

The caller owns scratch isolation, span/group targeting, and scene placement. All
manifest positions and bounds are logical px from the line's advance-aligned
anchor and common baseline; positive y is down. The PNG offsets include a one
physical pixel transparent, RGB-bled gutter; inkBounds excludes it.
"""

from __future__ import annotations

import argparse
from array import array as packed_array
from bisect import bisect_right
from dataclasses import dataclass, replace
from hashlib import sha256
from io import BytesIO
import json
import math
import os
from pathlib import Path, PureWindowsPath
import re
import struct
import sys
import unicodedata

try:
    import freetype as ft
    from PIL import Image, ImageChops, ImageFilter
    import uharfbuzz as hb
    import regex  # UAX #29 extended grapheme clusters, including Indic conjuncts (GB9c).
except ImportError as exc:
    if __name__ == "__main__":
        sys.exit(f"storyboard text bake: missing dependency ({exc}); install tools/storyboard-text/requirements.txt")
    raise


MAX_REQUEST = 2 * 1024 * 1024
MAX_FONT = 32 * 1024 * 1024
MAX_FONT_TOTAL = 48 * 1024 * 1024
MAX_FACES = 16
MAX_LINES = 128
MAX_SPANS = 64
MAX_LAYERS = 16
MAX_GRADIENT_STOPS = 32
MAX_PAINT_TEXTURES = 16
MAX_PAINT_TEXTURE_BYTES = 16 * 1024 * 1024
MAX_PAINT_TEXTURE_TOTAL_BYTES = 32 * 1024 * 1024
MAX_PAINT_TEXTURE_TOTAL_PIXELS = 16 * 1024 * 1024
MAX_LINE_CHARS = 2048
MAX_TOTAL_CHARS = 16_384
MAX_GLYPHS = 4096
MAX_TEXTURE_SIDE = 4096
MAX_TILE_PIXELS = 8 * 1024 * 1024
MAX_GLYPH_PIXELS = 1536 * 1536
MAX_WORK_PIXELS = 256 * 1024 * 1024
MAX_OUTPUT_PIXELS = 32 * 1024 * 1024
MAX_OUTPUT_BYTES = 96 * 1024 * 1024
MAX_PNG_BYTES = 16 * 1024 * 1024  # StoryboardAttachment.MaxPngBytes, for each published asset.
GRAPHEME = regex.compile(r"\X")
MAX_OUTPUT_LAYERS = 1024
MAX_PEN = 16_384 * 64  # pixels in 26.6 units, distinct from any single PNG dimension
ID = re.compile(r"[A-Za-z0-9_-]{1,64}\Z")
AXIS_TAG = re.compile(r"[\x20-\x7E]{4}\Z")
HEX = re.compile(r"#[0-9A-Fa-f]{8}\Z")
RESERVED_WINDOWS = re.compile(r"(?:CON(?:IN\$|OUT\$)?|PRN|AUX|NUL|(?:COM|LPT)[1-9¹²³])\Z", re.IGNORECASE)
COLOR_TABLES = {"COLR", "CPAL", "CBDT", "CBLC", "sbix", "SVG "}
Box = tuple[int, int, int, int]
Color = tuple[int, int, int, int]


class BakeError(ValueError):
    pass


def obj(value, where, required, optional=()):
    if not isinstance(value, dict):
        raise BakeError(f"{where}: expected an object")
    unknown = value.keys() - set(required) - set(optional)
    missing = set(required) - value.keys()
    if unknown:
        raise BakeError(f"{where}: unsupported field {min(unknown)!r}")
    if missing:
        raise BakeError(f"{where}: missing field {min(missing)!r}")
    return value


def array(value, where, limit):
    if not isinstance(value, list) or len(value) > limit:
        raise BakeError(f"{where}: expected an array of at most {limit} items")
    return value


def ident(value, where):
    if not isinstance(value, str) or ID.fullmatch(value) is None:
        raise BakeError(f"{where}: expected a safe ID (1–64 ASCII letters, digits, _ or -)")
    return value


def choice(value, where, values):
    if value not in values:
        raise BakeError(f"{where}: expected one of {', '.join(values)}")
    return value


def number(value, where, low, high):
    if type(value) not in (int, float) or not low <= value <= high:
        raise BakeError(f"{where}: expected a finite number in [{low}, {high}]")
    return float(value)


def color(value, where):
    if not isinstance(value, str) or HEX.fullmatch(value) is None:
        raise BakeError(f"{where}: expected #RRGGBBAA")
    return tuple(bytes.fromhex(value[1:]))


def unique(items, where):
    keys = set()
    for item in items:
        if item.id in keys:
            raise BakeError(f"{where}: duplicate ID {item.id!r}")
        keys.add(item.id)
    return tuple(items)


def bounded_bytes(path, size, where):
    if not path.is_file() or path.stat().st_size > size:
        raise BakeError(f"{where}: expected a file of at most {size} bytes")
    with path.open("rb") as stream:
        data = stream.read(size + 1)
    if len(data) > size:
        raise BakeError(f"{where}: exceeds {size} bytes")
    return data


@dataclass(frozen=True)
class Layer:
    id: str
    kind: str
    color: Color
    end_color: Color
    radius: float
    dx: float
    dy: float
    space: str
    independent: bool
    stops: tuple[tuple[float, Color], ...] = ()
    vector: tuple[float, float, float, float] = (0, 0, 1, 0)
    texture: Path | None = None
    fit: str = "cover"
    pattern: str = ""
    period: float = 8
    strength: float = 1

    @property
    def gradient_stops(self):
        return self.stops or ((0, self.color), (1, self.end_color))

    def needs_vertical_frame(self):
        return self.kind in ("bitmap", "pattern") or (self.kind == "gradient" and self.vector[1] != self.vector[3])

    def paint_key(self):
        # IDs on static layers aren't externally addressable. Irrelevant
        # parameters do not create false paint boundaries across ligatures.
        if self.kind == "gradient":
            return self.kind, self.gradient_stops, self.vector, self.space, self.dx, self.dy
        if self.kind == "bitmap":
            return self.kind, self.texture, self.fit, self.space
        if self.kind == "pattern":
            return self.kind, self.pattern, self.color, self.end_color, self.period, self.strength, self.space
        return (self.kind, self.color, self.dx, self.dy,
                self.radius if self.kind in ("stroke", "inner-stroke", "shadow", "glow") else None)


@dataclass(frozen=True)
class Span:
    id: str
    codepoints: tuple[int, ...]
    font: Path
    size: float
    tracking: float
    baseline: float
    layers: tuple[Layer, ...]
    axes: tuple[tuple[str, int | float], ...] = ()


@dataclass(frozen=True)
class Line:
    id: str
    align: str
    scale: int
    spans: tuple[Span, ...]
    back: tuple[Layer, ...]
    front: tuple[Layer, ...]


def parse_layers(value, where, root):
    extras = {"gradient": ("stops", "vector"), "bitmap": ("texture", "fit"),
              "pattern": ("pattern", "period", "strength")}
    basic = ("color", "endColor", "radius", "dx", "dy", "space", "independent")

    def parse_layer(raw, label):
        d = obj(raw, label, ("id", "kind"), basic + tuple(f for fields in extras.values() for f in fields))
        key = ident(d["id"], f"{label}.id")
        if key.startswith("__"):
            raise BakeError(f"{label}.id: IDs starting with '__' are reserved for baked static layers")
        kind = choice(d["kind"], f"{label}.kind",
                      ("fill", "gradient", "stroke", "shadow", "glow", "inner-stroke", "bitmap", "pattern"))
        obj(d, label, ("id", "kind"), basic + extras.get(kind, ()))
        if kind != "bitmap" and "color" not in d:
            raise BakeError(f"{label}: missing field 'color'")
        if kind in ("gradient", "pattern") and "endColor" not in d:
            raise BakeError(f"{label}: {kind} requires endColor")
        independent = d.get("independent", False)
        if type(independent) is not bool:
            raise BakeError(f"{label}.independent: expected a boolean")
        radius = number(d.get("radius", 0), f"{label}.radius", 0, 64)
        if kind == "inner-stroke" and not radius:
            raise BakeError(f"{label}.radius: inner stroke requires a positive width")
        dx = number(d.get("dx", 0), f"{label}.dx", -1024, 1024)
        dy = number(d.get("dy", 0), f"{label}.dy", -1024, 1024)
        if kind in ("inner-stroke", "bitmap", "pattern") and (dx or dy):
            raise BakeError(f"{label}: {kind} must not offset the glyph core")
        options = {}
        if "stops" in d:
            name = f"{label}.stops"
            stops = []
            for i, stop in enumerate(array(d["stops"], name, MAX_GRADIENT_STOPS)):
                field = f"{name}[{i}]"
                stop = obj(stop, field, ("at", "color"))
                stops.append((number(stop["at"], f"{field}.at", 0, 1), color(stop["color"], f"{field}.color")))
            if (len(stops) < 2 or stops[0][0] != 0 or stops[-1][0] != 1 or
                    any(a[0] >= b[0] for a, b in zip(stops, stops[1:]))):
                raise BakeError(f"{name}: stops must be strictly increasing from 0 to 1")
            options["stops"] = tuple(stops)
        if "vector" in d:
            name = f"{label}.vector"
            v = tuple(number(p, f"{name}[{i}]", 0, 1) for i, p in enumerate(array(d["vector"], name, 4)))
            if len(v) != 4 or v[:2] == v[2:]:
                raise BakeError(f"{name}: expected two distinct normalized (x, y) points")
            options["vector"] = v
        if kind == "bitmap":
            options["texture"] = project_file(root, d.get("texture"), f"{label}.texture", (".png",), "texture")
            options["fit"] = choice(d.get("fit", "cover"), f"{label}.fit", ("cover", "contain", "stretch"))
        elif kind == "pattern":
            options["pattern"] = choice(d.get("pattern"), f"{label}.pattern", ("grain", "brushed", "dots", "scanlines", "glint"))
            options["period"] = number(d.get("period", 8), f"{label}.period", 0, 4096)
            if not options["period"]:
                raise BakeError(f"{label}.period: expected a positive period")
            options["strength"] = number(d.get("strength", 1), f"{label}.strength", 0, 1)
        return Layer(key, kind, color(d.get("color", "#FFFFFFFF"), f"{label}.color"),
                     color(d.get("endColor", "#00000000"), f"{label}.endColor"), radius, dx, dy,
                     choice(d.get("space", "span"), f"{label}.space", ("span", "line")), independent, **options)

    return unique([parse_layer(raw, f"{where}[{i}]")
                   for i, raw in enumerate(array(value, where, MAX_LAYERS))], where)


def project_file(root, value, where, suffixes, role):
    slash = value.replace("\\", "/") if isinstance(value, str) else ""
    parts = slash.split("/")
    if (not slash or len(slash) > 1024 or PureWindowsPath(slash).anchor or
            any(not p or p in (".", "..") or p.endswith((".", " ")) or
                any(ord(c) < 32 or c in '<>:"|?*' for c in p) or
                RESERVED_WINDOWS.fullmatch(p.partition(".")[0].rstrip()) for p in parts) or
            Path(parts[-1]).suffix.lower() not in suffixes):
        raise BakeError(f"{where}: expected a project-relative {'/'.join(suffixes)} file")
    try:
        path = root.joinpath(*parts).resolve(strict=True)
    except (OSError, ValueError, RuntimeError) as exc:
        raise BakeError(f"{where}: cannot resolve {role} {value!r}: {exc}") from exc
    if not path.is_relative_to(root) or not path.is_file():
        raise BakeError(f"{where}: {role} must be a file inside the project: {value!r}")
    return path


def font_path(root, value, where):
    return project_file(root, value, where, (".ttf", ".otf"), "font")


def parse_axes(value, where):
    if not isinstance(value, list):
        raise BakeError(f"{where}.axes: expected an array")
    axes = {}
    for i, raw in enumerate(value):
        label = f"{where}, axis {raw['tag']!r}" if isinstance(raw, dict) and "tag" in raw else f"{where}.axes[{i}]"
        d = obj(raw, label, ("tag", "value"))
        tag = d["tag"]
        if not isinstance(tag, str) or AXIS_TAG.fullmatch(tag) is None:
            raise BakeError(f"{label}.tag: expected four printable ASCII characters")
        if tag in axes:
            raise BakeError(f"{label}: duplicate axis tag")
        coord = d["value"]
        if type(coord) not in (int, float) or (type(coord) is float and not math.isfinite(coord)):
            raise BakeError(f"{label}.value: expected a finite number")
        axes[tag] = coord
    return tuple(axes.items())


def parse_request(request, root):
    def object_pairs(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise BakeError(f"request: duplicate JSON field {key!r}")
            result[key] = value
        return result

    try:
        value = json.loads(bounded_bytes(request, MAX_REQUEST, "request").decode("utf-8-sig"),
                           object_pairs_hook=object_pairs)
    except BakeError:
        raise
    except (ValueError, RecursionError) as exc:
        raise BakeError(f"request: invalid UTF-8 JSON: {exc}") from exc
    d = obj(value, "request", ("version", "lines"))
    if type(d["version"]) is not int or d["version"] != 1:
        raise BakeError("request.version: only version 1 is supported")
    lines, total = [], 0
    for i, raw_line in enumerate(array(d["lines"], "request.lines", MAX_LINES)):
        label = f"request.lines[{i}]"
        raw_line = obj(raw_line, label, ("id", "spans"), ("align", "scale", "back", "front"))
        key = ident(raw_line["id"], f"{label}.id")
        label = f"line {key!r}"
        scale = raw_line.get("scale", 1)
        if type(scale) is not int or scale not in (1, 2):
            raise BakeError(f"{label}.scale: expected integer 1 or 2")
        align = choice(raw_line.get("align", "left"), f"{label}.align", ("left", "center", "right"))
        spans, line_chars = [], 0
        for j, raw_span in enumerate(array(raw_line["spans"], f"{label}.spans", MAX_SPANS)):
            where = f"{label}.spans[{j}]"
            raw_span = obj(raw_span, where, ("id", "text", "font", "size"), ("tracking", "baselineOffset", "layers", "axes"))
            span_id = ident(raw_span["id"], f"{where}.id")
            where = f"{label}, span {span_id!r}"
            text = raw_span["text"]
            if not isinstance(text, str) or not text:
                raise BakeError(f"{where}.text: expected non-empty text")
            line_chars += len(text)
            total += len(text)
            if line_chars > MAX_LINE_CHARS or total > MAX_TOTAL_CHARS:
                raise BakeError(f"{where}.text: request exceeds the text length budget")
            for c in text:
                if (unicodedata.category(c) in ("Cc", "Cf", "Cs", "Zl", "Zp") or
                        unicodedata.bidirectional(c) in ("R", "AL", "AN") or c == "\ufe0f"):
                    raise BakeError(f"{where}.text: U+{ord(c):04X} is not supported in a horizontal LTR line")
            font = font_path(root, raw_span["font"], f"{where}.font")
            axes = parse_axes(raw_span.get("axes", []), f"{where}, font {raw_span['font']!r}")
            spans.append(Span(span_id, tuple(map(ord, text)), font,
                              number(raw_span["size"], f"{where}.size", 1, 512),
                              number(raw_span.get("tracking", 0), f"{where}.tracking", -256, 256),
                              number(raw_span.get("baselineOffset", 0), f"{where}.baselineOffset", -1024, 1024),
                              parse_layers(raw_span.get("layers", []), f"{where}.layers", root), axes=axes))
        if not spans:
            raise BakeError(f"{label}.spans: expected at least one span")
        lines.append(Line(key, align, scale, unique(spans, label),
                          parse_layers(raw_line.get("back", []), f"{label}.back", root),
                          parse_layers(raw_line.get("front", []), f"{label}.front", root)))
    return unique(lines, "request.lines")


@dataclass(frozen=True)
class AxisBounds:
    minimum: float
    default: float
    maximum: float


def variation_axes(face, label):
    # Read the exact signed 16.16 bounds, not HarfBuzz's float32 metadata.
    # freetype-py's convenience API also decodes named instances and can fail
    # on multilingual names, which have no bearing on numeric axis settings.
    table = face.reference_table("fvar").data
    if len(table) < 16:
        raise BakeError(f"{label}: truncated fvar header")
    offset, count, stride = struct.unpack_from(">H2xHH", table, 4)
    if not count or offset < 16 or stride < 20 or offset + count * stride > len(table):
        raise BakeError(f"{label}: invalid fvar axis records")
    axes = {}
    for i in range(count):
        tag, lo, default, hi = struct.unpack_from(">4siii", table, offset + i * stride)
        tag = tag.decode("ascii")
        if tag in axes or not lo <= default <= hi:
            raise BakeError(f"{label}, axis {tag!r}: invalid fvar axis record")
        axes[tag] = AxisBounds(lo / 65536, default / 65536, hi / 65536)
    if tuple(axes) != tuple(axis.tag for axis in face.axis_infos):
        raise BakeError(f"{label}: inconsistent fvar axis records")
    return axes


@dataclass(eq=False)
class FontSource:
    hb_face: hb.Face
    ft_face: ft.Face
    axes: dict[str, AxisBounds]  # fvar order
    label: str
    active_coords: tuple[float, ...] | None = None

    def normalize(self, settings):
        defaults = tuple(axis.default for axis in self.axes.values())
        if not settings:
            return (0.0,) * len(defaults)
        for tag, value in settings:
            label = f"{self.label}, axis {tag!r}"
            if not self.axes:
                raise BakeError(f"{label}: axes are not allowed on a static font")
            axis = self.axes.get(tag)
            if axis is None:
                raise BakeError(f"{label}: unknown axis tag")
            if not axis.minimum <= value <= axis.maximum:
                raise BakeError(f"{label}: design value {value!r} outside [{axis.minimum}, {axis.maximum}]")
        requested = dict(settings)
        design = tuple(requested.get(tag, axis.default) for tag, axis in self.axes.items())
        if design == defaults:
            return (0.0,) * len(defaults)
        # Resolve fvar and avar in HarfBuzz once, then reuse the resulting
        # 2.14 values exactly in both engines (also exact in FT's 16.16).
        font = hb.Font(self.hb_face)
        font.set_var_coords_design(list(design))
        return tuple(font.get_var_coords_normalized())

    def raster_face(self, coords):
        # Never retain a native face per instance. Glyphs carry immutable
        # coordinates, and this single face is reactivated before use.
        if coords != self.active_coords:
            if coords:
                try:
                    self.ft_face.set_var_blend_coords(coords)
                except (ft.FT_Exception, RuntimeError) as exc:
                    raise BakeError(f"{self.label}: cannot activate variable instance ({exc})") from exc
            self.active_coords = coords
        return self.ft_face


class FontCache:
    def __init__(self, root):
        self.root = root
        self.faces = {}
        self.bytes = 0
        self.scripts = {}

    def faces_for(self, path):
        if path not in self.faces:
            label = f"font {path.relative_to(self.root).as_posix()!r}"
            if len(self.faces) >= MAX_FACES:
                raise BakeError(f"{label}: too many different fonts in the request")
            try:
                data = bounded_bytes(path, min(MAX_FONT, MAX_FONT_TOTAL - self.bytes), label)
                if data[:4] not in (b"\x00\x01\x00\x00", b"OTTO"):
                    raise BakeError(f"{label}: expected a standalone TTF/OTF, not a collection or another format")
                ft_face = ft.Face.from_bytes(data)
                hb_face = hb.Face(data)
                if not ft_face.is_sfnt or not ft_face.is_scalable or hb_face.count != 1 or not hb_face.glyph_count:
                    raise BakeError(f"{label}: expected a non-empty standalone scalable font")
                if COLOR_TABLES.intersection(hb_face.table_tags):
                    raise BakeError(f"{label}: color fonts are not supported; use a monochrome face")
                axes = {}
                if hb_face.has_var_data or ft_face.has_multiple_masters:
                    if not hb_face.has_var_data or not ft_face.has_multiple_masters:
                        raise BakeError(f"{label}: inconsistent variation support between font engines")
                    axes = variation_axes(hb_face, label)
            except (ft.FT_Exception, RuntimeError, OSError, UnicodeError) as exc:
                raise BakeError(f"{label}: cannot read font ({exc})") from exc
            self.bytes += len(data)
            self.faces[path] = FontSource(hb_face, ft_face, axes, label)
        return self.faces[path]

    def script(self, cp):
        if cp not in self.scripts:
            if unicodedata.category(chr(cp)).startswith("M"):
                self.scripts[cp] = None  # A combining mark stays with its base.
            else:
                buf = hb.Buffer()
                buf.add_codepoints([cp])
                buf.guess_segment_properties()
                self.scripts[cp] = buf.script
        return self.scripts[cp]


def script_ranges(fonts, codepoints):
    scripts = [fonts.script(cp) for cp in codepoints]
    script = next((value for value in scripts if value is not None), None)
    start = 0
    for i, value in enumerate(scripts):
        if value is not None and value != script:
            yield start, i, script
            start, script = i, value
    yield start, len(scripts), script


def paint_groups(spans):
    groups, owners = [], []
    last_key = None
    for i, span in enumerate(spans):
        isolated = any(layer.independent or (layer.kind in ("gradient", "bitmap", "pattern") and layer.space == "span")
                       for layer in span.layers)
        key = None if isolated else tuple(layer.paint_key() for layer in span.layers)
        if key is None or key != last_key:
            groups.append([])
        groups[-1].append(i)
        owners.append(len(groups) - 1)
        last_key = key
    return groups, owners


@dataclass(frozen=True)
class Glyph:
    source: FontSource
    coords: tuple[float, ...]
    ascender: int  # font units, captured at this glyph's instance
    descender: int
    size: int  # physical 26.6
    index: int
    x: int
    y: int  # physical 26.6 raster offset (baseline minus HarfBuzz glyph y_offset)
    baseline: int  # authored physical 26.6 baseline, used by the material frame

    @property
    def face(self):
        return self.source.ft_face


def layout(line, fonts, owners):
    """Shape at output scale, retain codepoint clusters, then add tracking/baselines."""
    spans, scale = line.spans, line.scale
    starts, codepoints, instances = [], [], []
    for span in spans:
        starts.append(len(codepoints))
        codepoints.extend(span.codepoints)
        try:
            source = fonts.faces_for(span.font)
            instances.append((source, source.normalize(span.axes), span.size))
        except BakeError as exc:
            raise BakeError(f"line {line.id!r}, span {span.id!r}, {exc}") from exc
    placed = [[] for _ in range(max(owners) + 1)]
    logical_ranges = [None] * len(placed)
    count = pen = 0

    def boundary_error(a, b, cluster):
        raise BakeError(f"line {line.id!r}: unsafe boundary between spans {spans[a].id!r} and "
                        f"{spans[b].id!r} at codepoint {starts[b]} inside cluster {cluster!r}; "
                        "merge the spans or move the boundary")

    def codepoint_text(start, end):
        return "".join(chr(cp) for cp in codepoints[start:end])

    # Check whole-line graphemes *before* splitting by font/size/axes: HarfBuzz
    # cannot report a cluster crossing two buffers. Identical authored styles
    # may still span a grapheme. Font-specific ligatures are checked below.
    if len(spans) > 1:
        text = codepoint_text(0, len(codepoints))
        for cluster in GRAPHEME.finditer(text):
            a = bisect_right(starts, cluster.start()) - 1
            b = bisect_right(starts, cluster.end() - 1) - 1
            for k in range(a + 1, b + 1):
                if (instances[a] != instances[k] or owners[a] != owners[k] or
                        spans[a].tracking != spans[k].tracking or spans[a].baseline != spans[k].baseline):
                    boundary_error(k - 1, k, cluster.group())

    run_start = 0
    while run_start < len(spans):
        source, coords, logical_size = instances[run_start]
        run_end = run_start + 1
        while run_end < len(spans) and instances[run_end] == instances[run_start]:
            run_end += 1
        start = starts[run_start]
        end = starts[run_end] if run_end < len(spans) else len(codepoints)
        try:
            face = source.raster_face(coords)
        except BakeError as exc:
            raise BakeError(f"line {line.id!r}, span {spans[run_start].id!r}, {exc}") from exc
        ascender, descender = face.ascender, face.descender
        size = round(logical_size * scale * 64)
        font = hb.Font(source.hb_face)
        hb.ot_font_set_funcs(font)
        font.scale = size, size
        if coords:
            font.set_var_coords_normalized(list(coords))
        run_cps = codepoints[start:end]
        for local_start, local_end, script in script_ranges(fonts, run_cps):
            buf = hb.Buffer()
            # Offset form retains run-relative codepoint clusters and context.
            buf.add_codepoints(run_cps, local_start, local_end - local_start)
            buf.direction = "ltr"
            buf.language = "und"  # Don't consult the machine's language/locale.
            if script is not None:
                buf.script = script
            buf.cluster_level = hb.BufferClusterLevel.MONOTONE_GRAPHEMES
            hb.shape(font, buf)
            infos = buf.glyph_infos or ()
            positions = buf.glyph_positions or ()
            count += len(infos)
            if count > MAX_GLYPHS:
                raise BakeError(f"line {line.id!r}: too many shaped glyphs")
            i = 0
            while i < len(infos):
                cluster = start + infos[i].cluster
                j = i + 1
                while j < len(infos) and infos[j].cluster == infos[i].cluster:
                    j += 1
                cluster_end = start + (infos[j].cluster if j < len(infos) else local_end)
                a = bisect_right(starts, cluster) - 1
                b = bisect_right(starts, cluster_end - 1) - 1
                span = spans[a]
                owner = owners[a]
                for k in range(a + 1, b + 1):
                    other = spans[k]
                    if (owners[k], other.tracking, other.baseline) != (owner, span.tracking, span.baseline):
                        boundary_error(k - 1, k, codepoint_text(cluster, cluster_end))
                before = pen
                for info, position in zip(infos[i:j], positions[i:j]):
                    if not info.codepoint:
                        path = span.font.relative_to(fonts.root).as_posix()
                        chars = " ".join(f"U+{cp:04X}" for cp in codepoints[cluster:cluster_end])
                        raise BakeError(f"line {line.id!r}, span {span.id!r}, font {path!r}: missing glyph for {chars}")
                    x = pen + position.x_offset
                    baseline = round(span.baseline * scale * 64)
                    y = baseline - position.y_offset
                    if max(abs(x), abs(y)) > MAX_PEN:
                        raise BakeError(f"line {line.id!r}, span {span.id!r}: glyph position exceeds the coordinate budget")
                    placed[owner].append(Glyph(source, coords, ascender, descender, size, info.codepoint, x, y, baseline))
                    pen += position.x_advance
                bounds = logical_ranges[owner]
                # Spacing between this paint block and the next block moves
                # the next start, but doesn't extend this block's gradient.
                logical_ranges[owner] = (before if bounds is None else bounds[0], pen)
                if cluster_end < len(codepoints):
                    pen += round(span.tracking * scale * 64)
                if abs(pen) > MAX_PEN:
                    raise BakeError(f"line {line.id!r}: advance exceeds the coordinate budget")
                i = j
        run_start = run_end
    if pen < 0:
        raise BakeError(f"line {line.id!r}: negative advance; reduce negative tracking")
    anchor = {"left": 0, "center": pen / 2, "right": pen}[line.align]
    # Gradient bounds follow unrounded advances; FT raster offsets are 26.6.
    def relative(r):
        return (r[0] - anchor) / 64, (r[1] - anchor) / 64

    return (pen / (64 * scale), relative((0, pen)),
            [([replace(g, x=round(g.x - anchor)) for g in glyphs],
              relative(bounds) if bounds is not None else relative((0, 0)))
             for glyphs, bounds in zip(placed, logical_ranges)])


@dataclass(frozen=True)
class Tile:
    image: Image.Image
    x: int
    y: int

    @property
    def box(self):
        return self.x, self.y, self.x + self.image.width, self.y + self.image.height


def union(a: Box | None, b: Box) -> Box:
    if a is None:
        return b
    return min(a[0], b[0]), min(a[1], b[1]), max(a[2], b[2]), max(a[3], b[3])


def check_tile(w, h, limit=MAX_TILE_PIXELS):
    if w < 1 or h < 1 or max(w, h) > MAX_TEXTURE_SIDE or w * h > limit:
        raise BakeError(f"raster {w}×{h} exceeds the texture or memory budget; split the paint range or reduce the effect")
    return w * h


def crop(tile, band=None):
    box = (tile.image.getchannel(band) if band else tile.image).getbbox()
    if box is None:
        return None
    return Tile(tile.image.crop(box), tile.x + box[0], tile.y + box[1])


def combine_masks(items, box):
    image = Image.new("L", (box[2] - box[0], box[3] - box[1]))
    for tile in items:
        l, t, r, b = tile.box
        target = l - box[0], t - box[1], r - box[0], b - box[1]
        image.paste(ImageChops.lighter(image.crop(target), tile.image), target)
    return Tile(image, box[0], box[1])


def raster(glyphs, writer, radius=0):
    items, bounds, retained = [], None, 0
    matrix = ft.Matrix(65536, 0, 0, 65536)
    stroker = None
    if radius:
        stroker = ft.Stroker()
        stroker.set(radius, ft.FT_STROKER_LINECAP_ROUND, ft.FT_STROKER_LINEJOIN_ROUND, 0)
    last_instance = None
    for g in glyphs:
        instance = g.source, g.coords, g.size
        if instance != last_instance:
            face = g.source.raster_face(g.coords)
            face.set_char_size(0, g.size, 72, 72)
            last_instance = instance
        x, frac_x = divmod(g.x, 64)
        up, frac_up = divmod(-g.y, 64)
        face.set_transform(matrix, ft.Vector(frac_x, frac_up))
        face.load_glyph(g.index, ft.FT_LOAD_NO_HINTING | ft.FT_LOAD_NO_BITMAP)
        slot = face.glyph
        if slot.format != ft.FT_GLYPH_FORMAT_OUTLINE:
            raise BakeError("font produced a non-outline glyph")
        if not slot.outline.n_points:
            continue  # Spaces and other advance-only glyphs.
        cbox = slot.outline.get_cbox()
        w = math.ceil((cbox.xMax + radius) / 64) - math.floor((cbox.xMin - radius) / 64)
        h = math.ceil((cbox.yMax + radius) / 64) - math.floor((cbox.yMin - radius) / 64)
        if max(w, h) > MAX_TEXTURE_SIDE or w * h > MAX_GLYPH_PIXELS:
            raise BakeError("font outline exceeds the per-glyph raster budget")
        if stroker is None:
            slot.render(ft.FT_RENDER_MODE_NORMAL)
            bitmap, left, top = slot.bitmap, slot.bitmap_left, slot.bitmap_top
        else:
            glyph = slot.get_glyph()
            glyph.stroke(stroker, True)
            bitmap_glyph = glyph.to_bitmap(ft.FT_RENDER_MODE_NORMAL, 0, True)
            bitmap, left, top = bitmap_glyph.bitmap, bitmap_glyph.left, bitmap_glyph.top
        w, h = bitmap.width, bitmap.rows
        if not w or not h:
            continue
        if bitmap.pixel_mode != ft.FT_PIXEL_MODE_GRAY or bitmap.num_grays != 256 or not w <= bitmap.pitch <= w + 4:
            raise BakeError("unexpected glyph bitmap layout; only 8-bit FreeType outline coverage is supported")
        retained += check_tile(w, h, MAX_GLYPH_PIXELS)
        if retained > MAX_TILE_PIXELS:
            raise BakeError("glyph coverage exceeds the paint range memory budget")
        writer.work(w * h)
        image = Image.frombytes("L", (w, h), bytes(bitmap.buffer), "raw", "L", bitmap.pitch, 1)
        tile = crop(Tile(image, x + left, -up - top))
        if tile is not None:
            items.append(tile)
            bounds = union(bounds, tile.box)
    if bounds is None:
        return None
    writer.work(check_tile(bounds[2] - bounds[0], bounds[3] - bounds[1]))
    return combine_masks(items, bounds)


def outside_stroke(dilated, raw):
    if dilated is None:
        return None
    image = Image.new("L", dilated.image.size)
    image.paste(raw.image, (raw.x - dilated.x, raw.y - dilated.y))
    return crop(Tile(ImageChops.subtract(dilated.image, image), dilated.x, dilated.y))


def inner_stroke(raw, width, writer):
    """Keep an inward Euclidean band of the core mask, including hole boundaries."""
    w, h = raw.image.size
    w, h = w + 2, h + 2   # A transparent pixel outside every edge is a distance site.
    peak = min(255, round(width * 255))
    if not peak:
        return None
    writer.work(8 * check_tile(w, h))
    padded = Image.new("L", (w, h))
    padded.paste(raw.image, (1, 1))
    alpha = padded.tobytes()
    # First pass: square the distance to the nearest outside pixel in each
    # column. Distances beyond the band can be capped, keeping storage at 2 B/px.
    cap = math.ceil(width + 1)
    squared = [i * i for i in range(cap + 1)]
    vertical = packed_array("H", [0]) * (w * h)
    for x in range(w):
        distance = cap
        for i in range(x, len(alpha), w):
            distance = min(cap, distance + 1) if alpha[i] >= 128 else 0
            vertical[i] = squared[distance]
        distance = cap
        for i in range(x + (h - 1) * w, x - 1, -w):
            distance = min(cap, distance + 1) if alpha[i] >= 128 else 0
            vertical[i] = min(vertical[i], squared[distance])
    # Second pass: along each row, the minimum of dy² + (x - site)² is
    # an envelope of parabolas. Compute integer crossover points in O(w).
    sites, starts = [0] * w, [0] * w
    coverage = [min(peak, max(0, round((width + 1 - math.sqrt(d)) * 255))) for d in range(cap * cap)]
    result = bytearray((w - 2) * (h - 2))
    for y in range(1, h - 1):
        offset = y * w
        n = 0
        starts[0] = -w
        for x in range(1, w):
            while True:
                p = sites[n]
                step = 2 * (x - p)
                numerator = vertical[offset + x] + x * x - vertical[offset + p] - p * p
                start = -(-numerator // step)
                if n == 0 or start > starts[n]:
                    break
                n -= 1
            n += 1
            sites[n], starts[n] = x, start
        k = 0
        index = (y - 1) * (w - 2)
        for x in range(1, w - 1):
            while k < n and starts[k + 1] <= x:
                k += 1
            if alpha[offset + x]:
                p = sites[k]
                distance = vertical[offset + p] + (x - p) ** 2
                if distance < len(coverage):
                    result[index + x - 1] = min(alpha[offset + x], coverage[distance])
    image = Image.frombytes("L", raw.image.size, bytes(result))
    return crop(Tile(image, raw.x, raw.y))


def move_and_blur(mask, dx, dy, radius, writer):
    x, frac_x = divmod(dx, 64)
    y, frac_y = divmod(dy, 64)
    border = math.ceil(4 * radius) + 2 if radius else int(bool(frac_x or frac_y))
    w, h = mask.image.size
    if border:
        size = w + 2 * border, h + 2 * border
        writer.work(check_tile(*size))
        image = Image.new("L", size)
        image.paste(mask.image, (border, border))
        if frac_x or frac_y:
            image = image.transform(size, Image.Transform.AFFINE,
                                    (1, 0, -frac_x / 64, 0, 1, -frac_y / 64), Image.Resampling.BILINEAR)
        if radius:
            image = image.filter(ImageFilter.GaussianBlur(radius))
    else:
        image = mask.image
    return crop(Tile(image, mask.x + x - border, mask.y + y - border))


class PaintTextures:
    def __init__(self):
        self.images = {}
        self.bytes = self.pixels = 0

    def load(self, path):
        if path not in self.images:
            where = f"texture {path.name!r}"
            if len(self.images) >= MAX_PAINT_TEXTURES:
                raise BakeError(f"{where}: too many different PNG textures in the request")
            data = bounded_bytes(path, min(MAX_PAINT_TEXTURE_BYTES, MAX_PAINT_TEXTURE_TOTAL_BYTES - self.bytes), where)
            try:
                with Image.open(BytesIO(data), formats=("PNG",)) as source:
                    w, h = source.size
                    pixels = w * h
                    if (min(w, h) < 1 or max(w, h) > MAX_TEXTURE_SIDE or pixels > MAX_TILE_PIXELS or
                            self.pixels + pixels > MAX_PAINT_TEXTURE_TOTAL_PIXELS):
                        raise BakeError(f"{where}: PNG {w}×{h} exceeds the texture input budget")
                    if source.get_format_mimetype() != "image/png" or source.n_frames != 1:
                        raise BakeError(f"{where}: expected a static PNG texture")
                    # Pillow otherwise premultiplies the entire source again for
                    # every bilinear transform. Cache only the premultiplied copy.
                    image = source.convert("RGBA").convert("RGBa")
            except (OSError, SyntaxError, Image.DecompressionBombError) as exc:
                raise BakeError(f"{where}: cannot decode PNG ({exc})") from exc
            self.images[path] = image
            self.bytes += len(data)
            self.pixels += pixels
        return self.images[path]


def bitmap_image(layer, mask, frame, texture):
    l, r, t, b = frame
    # Advance-only coordinate intervals can collapse with zero-width marks.
    if r <= l:
        l, r = mask.box[0::2]
    if b <= t:
        t, b = mask.box[1::2]
    sx, sy = (r - l) / texture.width, (b - t) / texture.height
    if layer.fit != "stretch":
        factor = (max if layer.fit == "cover" else min)(sx, sy)
        l = (l + r - texture.width * factor) / 2
        t = (t + b - texture.height * factor) / 2
        sx = sy = factor
    dx, dy = (mask.x - l) / sx, (mask.y - t) / sy
    ax, ay = 1 / sx, 1 / sy

    def transform(size, u, ox, v, oy):
        return texture.transform(size, Image.Transform.AFFINE, (u, 0, ox, 0, v, oy),
                                 Image.Resampling.BILINEAR).convert("RGBA")

    if layer.fit == "contain":
        return transform(mask.image.size, ax, dx, ay, dy)
    # Stretch/cover sample edge texels for outline overhangs; contain keeps
    # its letterbox transparent. Render only the mask-sized destination.
    def segments(n, step, offset, bound):
        first = max(0, min(n, math.ceil(-offset / step - 0.5)))
        last = max(first, min(n, math.ceil((bound - offset) / step - 0.5)))
        return [(i, j, a, d) for i, j, a, d in ((0, first, 0, 0.5), (first, last, step, offset + first * step),
                                                 (last, n, 0, bound - 0.5)) if j > i]

    xs = segments(mask.image.width, ax, dx, texture.width)
    ys = segments(mask.image.height, ay, dy, texture.height)
    if len(xs) == len(ys) == 1:
        return transform(mask.image.size, *xs[0][2:], *ys[0][2:])
    image = Image.new("RGBA", mask.image.size)
    for x0, x1, px, tx in xs:
        for y0, y1, py, ty in ys:
            image.paste(transform((x1 - x0, y1 - y0), px, tx, py, ty), (x0, y0))
    return image


def mix(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def gradient_image(layer, mask, frame, writer):
    l, r, t, b = frame
    x0, y0, x1, y1 = layer.vector
    dx, dy = x1 - x0, y1 - y0
    # Normalize first to keep even tiny nonzero user vectors well-conditioned.
    base = max(abs(dx), abs(dy))
    ux, uy = dx / base, dy / base
    length = base * (ux * ux + uy * uy)
    stops = layer.gradient_stops
    positions = tuple(at for at, _ in stops)
    w, h = mask.image.size

    def pixel(u, v):
        proj = (u - x0) * ux + (v - y0) * uy
        if proj <= 0:
            return stops[0][1]
        if proj >= length:
            return stops[-1][1]
        value = proj / length
        i = min(bisect_right(positions, value), len(stops) - 1)
        left, a = stops[i - 1]
        right, b = stops[i]
        return mix(a, b, (value - left) / (right - left))

    xs = [(mask.x + x + 0.5 - l) / (r - l) if l != r else 0 for x in range(w)] if ux else [0]
    ys = [(mask.y + y + 0.5 - t) / (b - t) if t != b else 0 for y in range(h)] if uy else [0]
    if ux and uy:
        writer.work(7 * w * h)
    data = bytearray()
    for y in ys:
        for x in xs:
            data.extend(pixel(x, y))
    image = Image.frombytes("RGBA", (len(xs), len(ys)), bytes(data))
    return image if image.size == mask.image.size else image.resize(mask.image.size, Image.Resampling.NEAREST)


def noise(x, y):
    # Integer hash, independent of Python hash randomization and process seeds.
    h = (x * 0x1f123bb5 + y * 0x5f356495 + 0x9e3779b9) & 0xffffffff
    h = ((h ^ (h >> 16)) * 0x7feb352d) & 0xffffffff
    h = ((h ^ (h >> 15)) * 0x846ca68b) & 0xffffffff
    return (h ^ (h >> 16)) & 255


def pattern_image(layer, mask, frame, scale, writer):
    w, h = mask.image.size
    mode = layer.pattern
    period = layer.period * scale
    if period < 1 or not layer.strength:
        # Subpixel repeats converge to a fixed representative shade instead of
        # aliasing through platform-dependent floating point or overflowing.
        average = {"grain": 0.5, "brushed": 0.5, "dots": 0.32, "scanlines": 0.25, "glint": 0.095}[mode]
        return Image.new("RGBA", (w, h), mix(layer.color, layer.end_color, layer.strength * average))
    palette = tuple(bytes(mix(layer.color, layer.end_color, layer.strength * i / 255)) for i in range(256))
    l, _, t, _ = frame
    ys = [(mask.y + y + 0.5 - t) / period for y in range(h)]
    if mode == "scanlines":
        data = b"".join(palette[round(255 * max(0, 1 - 4 * abs(y % 1 - 0.5)))] for y in ys)
        image = Image.frombytes("RGBA", (1, h), data)
        return image.resize((w, h), Image.Resampling.NEAREST)
    writer.work(7 * w * h)
    xs = [(mask.x + x + 0.5 - l) / period for x in range(w)]
    data = bytearray()
    if mode == "grain":
        xs = tuple(map(math.floor, xs))
        for y in map(math.floor, ys):
            for x in xs:
                data.extend(palette[noise(x, y)])
    elif mode == "brushed":
        xs = tuple((math.floor(x / 8), x / 8 % 1) for x in xs)
        for y in ys:
            iy = math.floor(y * 4)
            for x, frac in xs:
                a, b = noise(x, iy), noise(x + 1, iy)
                data.extend(palette[round(a + (b - a) * frac)])
    elif mode == "dots":
        xs = tuple((x % 1 - 0.5) ** 2 for x in xs)
        for y in ys:
            dy2 = (y % 1 - 0.5) ** 2
            for dx2 in xs:
                shade = min(1, max(0, (0.32 - math.sqrt(dx2 + dy2)) * 8 + 0.5))
                data.extend(palette[round(255 * shade)])
    else:  # Narrow repeated diagonal glints.
        for y in ys:
            phase = 0.65 * y
            for x in xs:
                shade = max(0, 1 - 7 * abs((x + phase) % 1 - 0.5)) ** 2
                data.extend(palette[round(255 * shade)])
    return Image.frombytes("RGBA", (w, h), bytes(data))


def paint(layer, raw, glyphs, line_range, span_range, scale, writer):
    # Validate referenced PNGs even for a whitespace-only paint range.
    texture = writer.paint_textures.load(layer.texture) if layer.kind == "bitmap" else None
    if raw is None:
        return None
    if layer.kind == "gradient":
        if not any(c[3] for _, c in layer.gradient_stops):
            return None
    elif layer.kind == "pattern":
        if not (layer.color[3] or layer.strength and layer.end_color[3]):
            return None
    elif texture is None and not layer.color[3]:
        return None
    mask = raw
    if layer.kind == "stroke":
        radius = round(layer.radius * scale * 64)
        if not radius:
            return None
        mask = outside_stroke(raster(glyphs, writer, radius), raw)
    elif layer.kind == "inner-stroke":
        mask = inner_stroke(raw, layer.radius * scale, writer)
    if mask is None:
        return None
    blur = layer.radius * scale if layer.kind in ("shadow", "glow") else 0
    dx, dy = round(layer.dx * scale * 64), round(layer.dy * scale * 64)
    if dx or dy or blur:
        mask = move_and_blur(mask, dx, dy, blur, writer)
        if mask is None:
            return None
    writer.work(mask.image.width * mask.image.height)
    frame = line_range if layer.space == "line" else span_range
    if layer.kind == "gradient":
        image = gradient_image(layer, mask, frame, writer)
    elif texture is not None:
        image = bitmap_image(layer, mask, frame, texture)
    elif layer.kind == "pattern":
        image = pattern_image(layer, mask, frame, scale, writer)
    else:
        image = Image.new("RGBA", mask.image.size, layer.color)
        alpha = layer.color[3]
        opacity = mask.image.point(tuple((coverage * alpha + 127) // 255 for coverage in range(256)))
        image.putalpha(opacity)
        return crop(Tile(image, mask.x, mask.y), "A")
    image.putalpha(ImageChops.multiply(mask.image, image.getchannel("A")))
    return crop(Tile(image, mask.x, mask.y), "A")


def over(bottom, top, writer):
    if bottom is None or top is None:
        return bottom if top is None else top
    l, t, r, b = union(bottom.box, top.box)
    writer.work(check_tile(r - l, b - t))
    image = Image.new("RGBA", (r - l, b - t))
    image.paste(bottom.image, (bottom.x - l, bottom.y - t))
    image.alpha_composite(top.image, (top.x - l, top.y - t))
    return Tile(image, l, t)


def extrude(tile):
    """One transparent perimeter; propagate nearest RGB into one physical pixel of zero alpha."""
    image = Image.new("RGBA", (tile.image.width + 2, tile.image.height + 2))
    image.paste(tile.image, (1, 1))
    alpha = image.getchannel("A")
    source = image.copy()
    filled = alpha.point((0,) + (255,) * 255)
    # Cardinal neighbors precede diagonals; fixed tie order is deterministic.
    for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)):
        moved = ImageChops.offset(source, dx, dy)
        valid = moved.getchannel("A").point((0,) + (255,) * 255)
        image.paste(moved, (0, 0), ImageChops.subtract(valid, filled))
        filled = ImageChops.lighter(filled, valid)
    image.putalpha(alpha)
    return Tile(image, tile.x - 1, tile.y - 1)


class RasterWork:
    def __init__(self):
        self.working_pixels = 0

    def work(self, count):
        self.working_pixels += count
        if self.working_pixels > MAX_WORK_PIXELS:
            raise BakeError("request exceeds the aggregate raster work budget")


class Writer(RasterWork):
    def __init__(self, directory):
        super().__init__()
        self.directory = directory
        self.created = []
        self.hashes = set()
        self.paint_textures = PaintTextures()
        self.layers = self.output_pixels = self.output_bytes = 0

    def new_file(self, name):
        path = self.directory / name
        mode = os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_BINARY", 0)
        fd = os.open(path, mode, 0o600)
        self.created.append(path)
        return os.fdopen(fd, "wb")

    def save(self, tile, scope, span, key, scale):
        self.layers += 1
        if self.layers > MAX_OUTPUT_LAYERS:
            raise BakeError("request exceeds the manifest layer count budget")
        if tile is None:
            # Keep truly independent layers addressable even when whitespace,
            # zero radius or zero alpha made them empty.
            padded = Tile(Image.new("RGBA", (1, 1)), 0, 0)
            pixels = 1
        else:
            pixels = check_tile(tile.image.width + 2, tile.image.height + 2)
            self.work(pixels)
            padded = extrude(tile)
        w, h = padded.image.size
        digest = sha256(struct.pack(">II", w, h))
        digest.update(padded.image.tobytes())
        name = digest.hexdigest() + ".png"
        if name not in self.hashes:
            self.output_pixels += pixels
            if self.output_pixels > MAX_OUTPUT_PIXELS:
                raise BakeError("request exceeds the output pixel budget")
            with self.new_file(name) as stream:
                padded.image.save(stream, format="PNG", compress_level=6)
                size = stream.tell()
                if size > MAX_PNG_BYTES:
                    raise BakeError(f"{scope} layer {key!r}: encoded PNG has {size} bytes; "
                                    f"single PNG limit is {MAX_PNG_BYTES} bytes")
                self.output_bytes += size
            if self.output_bytes > MAX_OUTPUT_BYTES:
                raise BakeError("request exceeds the PNG byte budget")
            self.hashes.add(name)
        return {"scope": scope, "span": span, "id": key, "file": name, "x": padded.x / scale,
                "y": padded.y / scale, "width": w, "height": h, "scale": scale}

    def cleanup(self):
        for path in reversed(self.created):
            try:
                path.unlink(missing_ok=True)
            except OSError as exc:
                print(f"storyboard text bake: could not remove partial scratch file: {exc}", file=sys.stderr)


def vertical_paint_bounds(glyphs, metrics):
    top, bottom = math.inf, -math.inf
    for g in glyphs:
        key = (id(g.face), g.size, g.ascender, g.descender)
        if key not in metrics:
            physical_per_unit = g.size / (64 * max(1, g.face.units_per_EM))
            y0, y1 = -g.ascender * physical_per_unit, -g.descender * physical_per_unit
            metrics[key] = (y0, y1) if y1 > y0 else (-g.size / 64, 0)
        y0, y1 = metrics[key]
        y = g.baseline / 64
        top, bottom = min(top, y + y0), max(bottom, y + y1)
    return (top, bottom) if bottom > top else (0, 0)


def bake_line(line, fonts, writer):
    groups, owners = paint_groups(line.spans)
    advance, line_range, layout_groups = layout(line, fonts, owners)
    # X retains precise layout advances; Y follows full ascent/descent at the
    # glyph baselines, not the cropped mask or per-run painted bounds. A line
    # frame therefore stays identical for merged and independently painted spans.
    stacks = (line.back, line.front, *(span.layers for span in line.spans))
    needs_y = any(layer.needs_vertical_frame() for stack in stacks for layer in stack)
    metrics = {}
    vertical = [vertical_paint_bounds(glyphs, metrics) if needs_y else (0, 0) for glyphs, _ in layout_groups]
    nonempty = [(t, b) for t, b in vertical if t < b]
    line_range += (min(t for t, _ in nonempty), max(b for _, b in nonempty)) if nonempty else (0, 0)
    layers = []
    ink = None
    used_ids = set()

    def emit(stack, glyphs, raw, scope, span_ids, span_range):
        nonlocal ink
        span = span_ids[0] if len(span_ids) == 1 else ""
        merged = None
        static_ids = []

        def save(tile, key):
            nonlocal ink
            if tile is not None:
                ink = union(ink, tile.box)
            layers.append(writer.save(tile, scope, span, key, line.scale))

        def flush():
            nonlocal merged
            if merged is not None:
                # Based on persistent author keys, not volatile glyph indices or colors.
                signature = "\0".join((scope, *span_ids, "", *static_ids))
                suffix = 0
                while True:
                    key = "__baked-" + sha256(f"{signature}\0{suffix}".encode("ascii")).hexdigest()[:24]
                    if key not in used_ids:
                        break
                    suffix += 1
                used_ids.add(key)
                save(merged, key)
            merged = None
            static_ids.clear()

        for layer in stack:
            try:
                tile = paint(layer, raw, glyphs, line_range, span_range, line.scale, writer)
                if layer.independent:
                    flush()
                    save(tile, layer.id)
                else:
                    merged = over(merged, tile, writer)
                    static_ids.append(layer.id)
            except (BakeError, ft.FT_Exception) as exc:
                raise BakeError(f"{scope} layer {layer.id!r}, span range {span_ids}: {exc}") from exc
        flush()

    try:
        all_glyphs = [g for glyphs, _ in layout_groups for g in glyphs] if line.back or line.front else []
        line_raw = raster(all_glyphs, writer) if all_glyphs else None
        emit(line.back, all_glyphs, line_raw, "back", (), line_range)
        for indices, (glyphs, span_range), span_y in zip(groups, layout_groups, vertical):
            first = line.spans[indices[0]]
            if first.layers:
                span_ids = tuple(line.spans[i].id for i in indices)
                try:
                    raw = raster(glyphs, writer)
                except (BakeError, ft.FT_Exception) as exc:
                    raise BakeError(f"span range {span_ids}: {exc}") from exc
                emit(first.layers, glyphs, raw, "span", span_ids, span_range + span_y)
        emit(line.front, all_glyphs, line_raw, "front", (), line_range)
    except (BakeError, ft.FT_Exception) as exc:
        raise BakeError(f"line {line.id!r}: {exc}") from exc
    return {"id": line.id, "advance": advance, "inkBounds": [v / line.scale for v in ink] if ink else [0, 0, 0, 0],
            "layers": layers}


def abs_path(value, field):
    path = Path(value)
    if not path.is_absolute():
        raise BakeError(f"{field}: expected an absolute path")
    return path.resolve(strict=True)


def bake(project, request, output):
    project = abs_path(project, "project")
    request = abs_path(request, "request")
    output = abs_path(output, "output")
    if not project.is_dir():
        raise BakeError("project: expected a project directory")
    if not output.is_dir() or next(output.iterdir(), None) is not None:
        raise BakeError("output: expected a caller-created, empty private directory")
    lines = parse_request(request, project)
    writer = Writer(output)
    try:
        fonts = FontCache(project)
        manifest = {"version": 1, "lines": [bake_line(line, fonts, writer) for line in lines]}
        with writer.new_file("manifest.json") as stream:
            stream.write((json.dumps(manifest, separators=(",", ":"), allow_nan=False) + "\n").encode("utf-8"))
    except BaseException:
        writer.cleanup()
        raise


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", required=True)
    parser.add_argument("--request", required=True)
    parser.add_argument("--output", required=True)
    args = parser.parse_args()
    try:
        bake(args.project, args.request, args.output)
    except (ValueError, OSError, RuntimeError, ft.FT_Exception) as exc:
        print(f"storyboard text bake: {exc}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
