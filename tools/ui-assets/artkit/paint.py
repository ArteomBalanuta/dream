"""The painter of one asset's texels, adapted from the painter of an earlier armour generator.

Colours are linear and painted by place in space, so the borders between patches do not show. No light is painted
into the base colour; occlusion has its own channel.
"""
import numpy as np

from contracts import artkit as kit
from contracts.artkit import ShapeError, Texels

_UNPAINTED = (.18, .18, .18)        # the colour of a kind whose colour belongs to the item
_EDGE = .06                         # how far wear reaches in from an edge, in chart coordinates
_SEAM_SAMPLES = 32


class Painter:
    """Paints the texels of one asset; `name` seeds its noise.

    A material names the texels of that kind and, where a texel has none, that texel too. Every call checks all it
    was given before it paints.
    """

    def __init__(self, texels: Texels, name: str):
        rules = kit.contract("actor_asset")
        self._table = rules["materials"]
        self._ceiling = rules["albedoCeiling"]
        self._size = int(texels.size)
        self._xy = np.asarray(texels.xy, int)
        self._positions = np.asarray(texels.positions, float)
        if self._size < 2 or self._size % 2 or not len(self._xy) or self._xy.min() < 0 or self._xy.max() >= self._size:
            raise ShapeError(f"{name}: texels must lie in an atlas of an even size")
        if not np.isfinite(self._positions).all():
            raise ShapeError(f"{name}: a texel has no finite position")

        chart = texels.chart
        self._chart, self._material = chart["name"], chart["material"]
        self._u, self._v = chart["u"].astype(float), chart["v"].astype(float)
        unknown = sorted(set(self._material.tolist()) - set(self._table) - {""})
        if unknown:
            raise ShapeError(f"{name}: unknown material {unknown[0]!r}")

        count = len(self._xy)
        self._kind = self._material.astype(f"U{max(map(len, self._table))}")   # a fill gives a bare texel its kind
        self._colour = np.tile(np.asarray(_UNPAINTED), (count, 1))
        self._roughness = np.full(count, self._table["skin"]["roughness"])
        self._metal, self._trim, self._glow = np.zeros(count), np.zeros(count), np.zeros((count, 3))
        self._occlusion = np.ones(count)
        for kind, row in self._table.items():
            of = self._material == kind
            if row["albedo"] is not None:
                self._colour[of] = row["albedo"]
            self._roughness[of], self._metal[of], self._trim[of] = row["roughness"], row["metal"], row["trim"]
        self._seed = int(kit.rng(name).integers(0, 2**31))
        self._layers = 0

    # paint ---------------------------------------------------------------------------------------

    def fill(self, material, colour):
        """Also roughness, metal and the trim share of the kind, from the material table."""
        of = self._of(material)
        colour = _values(colour, (3,), "colour", high=None)
        row = self._table[material]
        self._kind[of] = material
        self._colour[of] = colour
        self._roughness[of], self._metal[of], self._trim[of] = row["roughness"], row["metal"], row["trim"]

    def shade(self, material, along, dark, light):
        """The colour runs from `dark` to `light` with the place along the direction `along`."""
        of = self._of(material)
        along = _values(along, (3,), "direction", low=None, high=None)
        dark = _values(dark, (3,), "colour", high=None)
        light = _values(light, (3,), "colour", high=None)
        length = np.linalg.norm(along)
        if not 0 < length < np.inf:
            raise ShapeError("shade needs a direction")
        place = self._positions[of] @ (along / length)
        span = np.ptp(place)
        share = (place - place.min()) / span if span > 0 else np.full(len(place), .5)
        self._colour[of] = dark + (light - dark) * share[:, None]

    def noise(self, material, amount, scale):
        """Lighter and darker by up to the share `amount`, with `scale` blots to a unit."""
        of = self._of(material)
        amount = float(_values(amount, (), "amount", high=1))
        scale = float(_values(scale, (), "scale", high=1000))
        if scale == 0:
            raise ShapeError("noise needs a scale above 0")
        self._colour[of] *= (1 + amount * (2 * self._noise(self._positions[of], scale) - 1))[:, None]

    def wear(self, amount):
        """Brighter edges, broken up; a free mesh has no edges of its own and gets scuffs instead."""
        amount = float(_values(amount, (), "amount", high=1))
        broken = self._noise(self._positions, 14)
        worn = np.clip((self._noise(self._positions, 9) - .65) / .25, 0, 1)
        for name in np.unique(self._chart[self._material != ""]):
            of = np.flatnonzero((self._chart == name) & (self._material != ""))
            u, v = self._u[of], self._v[of]
            edge = np.minimum(v, 1 - v)
            if not self._wrapped(of):
                edge = np.minimum(edge, np.minimum(u, 1 - u))
            worn[of] = np.where(edge <= 3 * _EDGE, np.exp(-(edge / _EDGE) ** 2), 0)
        self._colour *= (1 + amount * worn * (.5 + broken))[:, None]

    def line(self, chart, v, width, colour):
        """A band across one chart: `v` and `width` are in the chart's own coordinates, 0 to 1."""
        of = self._chart == chart
        if not of.any():
            raise ShapeError(f"no chart {chart!r}")
        v = float(_values(v, (), "v", high=1))
        width = float(_values(width, (), "width", high=1))
        colour = _values(colour, (3,), "colour", high=None)
        if width == 0:
            raise ShapeError("a line needs a width above 0")
        self._colour[of & (np.abs(self._v - v) <= width / 2)] = colour

    def ao(self, occ, strength):
        """Writes the occlusion channel from `occ` (1 = open), one value per texel."""
        occ = _values(occ, (len(self._xy),), "occlusion", high=1)
        strength = float(_values(strength, (), "strength", high=1))
        self._occlusion = 1 - strength * (1 - occ)

    def trim(self, chart_or_material):
        """Sets the trim share to 1; refuses gold."""
        of = (self._chart == chart_or_material) | (self._kind == chart_or_material)
        if not chart_or_material or not of.any():
            raise ShapeError(f"no chart or material {chart_or_material!r}")
        if chart_or_material == "gold" or (self._kind[of] == "gold").any():
            raise ShapeError(f"trim({chart_or_material!r}): gold takes no trim")
        self._trim[of] = 1

    def put(self, where, *, colour=None, roughness=None, metal=None, trim=None, glow=None):
        """Values per texel: `where` is a mask or a list of rows, a value is one for all or one per row."""
        rows = self._rows(where)
        count = len(rows)
        given = []
        for target, value, width, high in (
                (self._colour, colour, (3,), None), (self._roughness, roughness, (), 1), (self._metal, metal, (), 1),
                (self._trim, trim, (), 1), (self._glow, glow, (3,), 1)):
            if value is None:
                continue
            shape = (count, *width) if np.ndim(value) > len(width) else width
            given.append((target, _values(value, shape, "value", high=high)))
        if trim is not None and np.any(np.broadcast_to(np.asarray(trim), count)[self._kind[rows] == "gold"] > 0):
            raise ShapeError("put: gold takes no trim")
        for target, value in given:
            target[rows] = value

    # result --------------------------------------------------------------------------------------

    def textures(self) -> dict[str, np.ndarray]:
        """`base` at the size of the atlas, `surface` at half of it, `glow` only when some was painted."""
        source = self._spread()
        alpha = np.ones((len(self._xy), 1))
        base = np.concatenate([np.clip(self._colour, 0, self._ceiling), alpha], 1)
        surface = np.stack([self._occlusion, self._roughness, self._metal, self._trim], 1)
        maps = {"base": _bytes(_image(source, base, (0, 0, 0, 1))),
                "surface": _bytes(_halved(_image(source, surface, (1, 0, 0, 0)), source >= 0, (1, 0, 0, 0)))}
        if self._glow.any():
            maps["glow"] = _bytes(_image(source, self._glow, (0, 0, 0)))
        return maps

    # inside --------------------------------------------------------------------------------------

    def _of(self, material) -> np.ndarray:
        of = (self._material == material) | (self._material == "")
        if material not in self._table or not of.any():
            raise ShapeError(f"no texel takes the material {material!r}")
        return of

    def _rows(self, where) -> np.ndarray:
        where = np.asarray(where)
        count = len(self._xy)
        if where.dtype == bool:
            if where.shape != (count,):
                raise ShapeError(f"a mask has {count} entries, not {where.shape}")
            return np.flatnonzero(where)
        if where.ndim != 1 or (where.size and (where.dtype.kind not in "iu" or where.min() < 0 or where.max() >= count)):
            raise ShapeError(f"rows are whole numbers from 0 to {count - 1}")
        return where.astype(int)

    def _wrapped(self, of) -> bool:
        """Whether the first and last column of the chart at rows `of` lie together: a seam, not an edge."""
        u = self._u[of]
        sides = [of[u <= _EDGE], of[u >= 1 - _EDGE], of[np.abs(u - .5) <= _EDGE]]
        if not all(len(side) for side in sides):
            return False
        first, last, middle = (self._positions[side] for side in sides)
        first = first[::max(1, len(first) // _SEAM_SAMPLES)]

        def apart(others):
            return np.median(np.linalg.norm(first[:, None] - others[None], axis=2).min(1))

        return apart(last) < .5 * apart(middle)

    def _noise(self, positions, scale) -> np.ndarray:
        """Value noise 0..1 at `positions`; each call of a paint method has its own layer."""
        self._layers += 1
        q = positions * scale
        cell = np.floor(q)
        t = q - cell
        t = t * t * (3 - 2 * t)
        cell = cell.astype(np.int64)
        total = np.zeros(len(q))
        for corner in np.ndindex(2, 2, 2):
            weight = np.prod(np.where(corner, t, 1 - t), axis=1)
            total += weight * _hash(cell + corner, self._seed + self._layers)
        return total

    def _spread(self) -> np.ndarray:
        """(size,size) the texel each pixel shows, -1 for none: the charts, widened by the gutter."""
        source = np.full((self._size, self._size), -1)
        source[self._xy[:, 1], self._xy[:, 0]] = np.arange(len(self._xy))
        for _ in range(max(4, self._size // 64)):
            around = np.pad(source, 1, constant_values=-1)
            grown = source.copy()
            for dy, dx in ((0, 1), (2, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 0), (2, 2)):
                beside = around[dy:dy + self._size, dx:dx + self._size]
                grown = np.where(grown < 0, beside, grown)
            source = grown
        return source


def _values(value, shape, what, *, low=0, high=1) -> np.ndarray:
    """`value` as finite floats of `shape` within the bounds, else ShapeError."""
    try:
        array = np.broadcast_to(np.asarray(value, float), shape)
    except (TypeError, ValueError):
        raise ShapeError(f"{what}: expected numbers of shape {shape}") from None
    if not np.isfinite(array).all() or (low is not None and (array < low).any()) or (
            high is not None and (array > high).any()):
        raise ShapeError(f"{what} is out of range")
    return array


def _hash(cells, seed) -> np.ndarray:
    """A number 0..1 for each whole cell (N,3), the same on every machine."""
    mixed = np.full(len(cells), seed, np.uint64)
    for axis in range(3):
        mixed = (mixed ^ cells[:, axis].astype(np.uint64)) * np.uint64(0x9E3779B97F4A7C15)
        mixed ^= mixed >> np.uint64(29)
    return (mixed >> np.uint64(40)).astype(float) / float(1 << 24)


def _image(source, values, empty) -> np.ndarray:
    """(H,W,C) the values of the texels at their pixels, `empty` elsewhere."""
    table = np.concatenate([values, np.asarray(empty, float)[None]])
    return table[source]                                          # -1 is the last row


def _halved(image, covered, empty) -> np.ndarray:
    """Half the size: each pixel is the mean of the covered ones among 2 by 2."""
    half = image.shape[0] // 2
    weight = covered.reshape(half, 2, half, 2).sum((1, 3))[..., None]
    total = (image * covered[..., None]).reshape(half, 2, half, 2, -1).sum((1, 3))
    return np.where(weight > 0, total / np.maximum(weight, 1), np.asarray(empty, float))


def _bytes(image) -> np.ndarray:
    return np.floor(image * 255 + .5).astype(np.uint8)
