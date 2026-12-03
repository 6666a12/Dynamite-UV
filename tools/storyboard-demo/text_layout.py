"""Author-side layout for the Type Study. The game receives only PNG and UVSB."""

from dataclasses import dataclass
from math import ceil
from pathlib import Path
import sys
import unicodedata

from PIL import Image

# Use the same engine for shaping, measuring AND drawing. Prefixes shaped
# separately (or measured with a different rasterizer) can't identify ownership.
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'storyboard-text'))
try:
    from bake import FontCache, Line, RasterWork, Span, check_tile, combine_masks, ft, layout, raster
finally:
    sys.path.pop(0)

PADDING = 6


@dataclass(frozen=True)
class BakedLine:
    image: Image.Image
    # Full-width partition, including edge padding. Interior cuts are clear
    # columns between complete positioned glyphs, never through a glyph.
    cuts: tuple[int, ...]

    @property
    def width(self) -> int:
        return self.image.width

    @property
    def height(self) -> int:
        return self.image.height


class TextFont:
    def __init__(self, path: Path) -> None:
        if path.suffix.lower() not in ('.ttf', '.otf'):
            raise ValueError('use a local .ttf or .otf font with suitable artwork rights')
        self.path = path.resolve(strict=True)
        self.fonts = FontCache(self.path.parent)
        # Validate the actual face now, before any output directory is created.
        self.face = self.fonts.faces_for(self.path).ft_face

    def bake(self, parts: tuple[str, ...], size: int) -> BakedLine:
        """Shape all units together; assign glyphs to units only at safe clusters."""
        text = ''.join(parts)
        if not parts or any(not part.strip(' ') for part in parts) or len(text) > 256 or not 1 <= size <= 256:
            raise ValueError('use a visible line of at most 256 characters and a font size of 1–256 px')
        for char in text:
            if (unicodedata.category(char).startswith('C') or char.isspace() and char != ' ' or
                    unicodedata.bidirectional(char) in ('R', 'AL', 'AN') or char == '\ufe0f'):
                raise ValueError('Type Study supports only left-to-right printable lines and ASCII spaces')
            if not self.face.get_char_index(ord(char)):
                raise ValueError(f'font {self.path.name!r} is missing {char!r} (U+{ord(char):04X})')
        spans = tuple(Span(f'cue-{i+1}', tuple(map(ord, part)), self.path, size, 0, 0, ())
                      for i, part in enumerate(parts))
        try:
            # Separate owners do not split shaping runs. A cross-cue ligature
            # or grapheme is rejected before its glyph could be assigned twice.
            line = Line('type-study', 'left', 1, spans, (), ())
            advance, _, groups = layout(line, self.fonts, range(len(parts)))
            work = RasterWork()
            masks = [raster(glyphs, work) for glyphs, _ in groups]
        except ft.FT_Exception as exc:
            raise ValueError(f'cannot rasterize font {self.path.name!r}: {exc}') from exc
        if any(mask is None for mask in masks):
            raise ValueError('one or more timed units produced no ink')
        left = min(0, *(mask.x for mask in masks)) - PADDING
        top = min(mask.y for mask in masks) - PADDING
        right = max(ceil(advance), *(mask.box[2] for mask in masks)) + PADDING
        bottom = max(mask.box[3] for mask in masks) + PADDING
        work.work(check_tile(right - left, bottom - top))

        # A transparent column between strokes of the next glyph isn't safe.
        # Include ALL previous and following ink, even non-adjacent overhangs.
        suffix_left = [right] * (len(masks) + 1)
        for i in reversed(range(len(masks))):
            suffix_left[i] = min(masks[i].x, suffix_left[i + 1])
        cuts = [0]
        prefix_right = left
        for i, mask in enumerate(masks[:-1]):
            prefix_right = max(prefix_right, mask.box[2])
            last_clear = suffix_left[i + 1] - 1
            if prefix_right > last_clear:
                raise ValueError(f'no clear glyph boundary after timed unit {i + 1} ({parts[i]!r}); '
                                 'keep overlapping ink in one timed unit')
            advance_end = groups[i][1][1]
            cut = max(prefix_right, min(round(advance_end), last_clear))
            cuts.append(cut - left)
        alpha = combine_masks(masks, (left, top, right, bottom)).image
        image = Image.new('RGBA', alpha.size, (255, 255, 255, 0))
        image.putalpha(alpha)
        return BakedLine(image, (*cuts, image.width))
