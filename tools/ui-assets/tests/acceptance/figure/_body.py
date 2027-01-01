"""Helper of the accept_*.py files about the body: it reads the shipped GLB files itself and cuts meshes with planes.

Rig space: +Y up, +Z forward, +X the figure's left. One unit is 40 px at 1440x1024 and 18 m (picture_tool.md).
"""
import io
import json
import struct
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[5]
ANIMATIONS = ROOT / "dream" / "animations"
HUMAN = ANIMATIONS / "players" / "human.glb"
RIG = ROOT / "tools" / "ui-assets" / "contracts" / "human_rig.json"
PIXEL = 1 / 40                     # rig units in one pixel at the game's size
WELD = 1e-4                        # vertices this close are one: ten times the rounding of the writers (1e-5)
HEIGHT = 2.6805                    # human_rig.json height: today's height in rig units

_COMPONENTS = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def shipped(path: Path) -> bytes:
    """The bytes of a file that a slice has to bring; a missing one is the failure, with its full path."""
    assert path.is_file(), f"missing: {path}"
    return path.read_bytes()


# reading -------------------------------------------------------------------------------------

class Glb:
    def __init__(self, data: bytes):
        assert data[:4] == b"glTF", "not a GLB file"
        length = struct.unpack_from("<I", data, 12)[0]
        self.json = json.loads(data[20:20 + length])
        self.blob = data[28 + length:]

    def accessor(self, number: int) -> np.ndarray:
        a = self.json["accessors"][number]
        view = self.json["bufferViews"][a["bufferView"]]
        kind, width, count = _COMPONENTS[a["componentType"]], _WIDTHS[a["type"]], a["count"]
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        size = kind().itemsize * width
        stride = view.get("byteStride", size)
        raw = np.frombuffer(self.blob, np.uint8, (count - 1) * stride + size, start)
        rows = raw[(np.arange(count) * stride)[:, None] + np.arange(size)]
        return np.frombuffer(rows.tobytes(), kind).reshape(count, width)

    def primitives(self) -> list[dict]:
        return [p for mesh in self.json.get("meshes", []) for p in mesh["primitives"]]

    def triangles(self, primitive: dict) -> tuple[np.ndarray, np.ndarray]:
        """Positions and faces of one primitive."""
        points = self.accessor(primitive["attributes"]["POSITION"]).astype(float)
        if "indices" in primitive:
            faces = self.accessor(primitive["indices"]).astype(np.int64).reshape(-1, 3)
        else:
            faces = np.arange(len(points)).reshape(-1, 3)
        return points, faces

    def mesh(self) -> tuple[np.ndarray, np.ndarray]:
        """All primitives as one mesh."""
        points, faces, base = [], [], 0
        for primitive in self.primitives():
            p, f = self.triangles(primitive)
            points.append(p)
            faces.append(f + base)
            base += len(p)
        assert points, "the file has no mesh"
        return np.concatenate(points), np.concatenate(faces)

    def image(self, texture: int) -> Image.Image:
        source = self.json["images"][self.json["textures"][texture]["source"]]
        view = self.json["bufferViews"][source["bufferView"]]
        start = view.get("byteOffset", 0)
        return Image.open(io.BytesIO(self.blob[start:start + view["byteLength"]]))


def texels(uvs: np.ndarray, faces: np.ndarray, width: int, height: int) -> list[tuple[np.ndarray, np.ndarray]]:
    """Per face the columns and rows of the texels whose centre its UV triangle holds."""
    corners = uvs[faces] * (width, height)
    found = []
    for a, b, c in corners:
        low = np.clip(np.floor(np.minimum(np.minimum(a, b), c)).astype(int), 0, (width - 1, height - 1))
        high = np.clip(np.ceil(np.maximum(np.maximum(a, b), c)).astype(int), 0, (width, height))
        x, y = np.meshgrid(np.arange(low[0], high[0]), np.arange(low[1], high[1]))
        x, y = x.ravel(), y.ravel()
        area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
        if abs(area) < 1e-9 or not len(x):
            found.append((x[:0], y[:0]))
            continue
        px, py = x + .5 - a[0], y + .5 - a[1]
        v = (px * (c[1] - a[1]) - py * (c[0] - a[0])) / area
        w = (py * (b[0] - a[0]) - px * (b[1] - a[1])) / area
        inside = (v >= -1e-6) & (w >= -1e-6) & (v + w <= 1 + 1e-6)
        found.append((x[inside], y[inside]))
    return found


# colours -------------------------------------------------------------------------------------

# chosen, muted: median of largest less smallest channel. Of the contract's materials only gold (.285) lies above;
# leather is at .082. Not saturation, which is .66 for the contract's own leather.
SPREAD = .20
DARK = .42                # actor_asset.json albedoCeiling, held at the 99.9th percentile (albedoPercentile)
PERCENTILE = 99.9
COLOURS = 64              # chosen: fewer read as flat fills, as today's part colours do
TEXELS = 4                # chosen: a face holding fewer texels has nothing to paint a change on


def loudness(colours: np.ndarray) -> list[str]:
    """Why texel colours (N,3) of 0..1 are not muted and dark; empty when they are."""
    spread = float(np.median(colours.max(1) - colours.min(1)))
    brightest = float(np.percentile(colours.max(1), PERCENTILE))
    faults = []
    if spread > SPREAD:
        faults.append(f"median channel spread {spread:.3f}, at most {SPREAD} expected")
    if brightest > DARK:
        faults.append(f"value at the {PERCENTILE}th percentile {brightest:.3f}, at most {DARK} expected")
    return faults


def flatness(faces: list[np.ndarray]) -> list[str]:
    """Why the texel colours per face are not a painted body; empty when they are."""
    distinct = len(np.unique(np.concatenate(faces), axis=0))
    judged = [c for c in faces if len(c) >= TEXELS]
    flat_ones = sum(bool((c == c[0]).all()) for c in judged)
    faults = []
    if distinct < COLOURS:
        faults.append(f"{distinct} colours, at least {COLOURS} expected")
    if not judged:
        faults.append(f"no face holds {TEXELS} texels")
    elif flat_ones:
        faults.append(f"{flat_ones} of {len(judged)} faces with {TEXELS} texels or more lie in one flat colour, "
                      "none expected")
    return faults


# surfaces ------------------------------------------------------------------------------------

def weld(points: np.ndarray, faces: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Vertices at one place become one; faces that collapse are dropped."""
    _, first, index = np.unique(np.round(points / WELD).astype(np.int64), axis=0, return_index=True,
                                return_inverse=True)
    welded = index.reshape(-1)[faces]
    good = (welded[:, 0] != welded[:, 1]) & (welded[:, 1] != welded[:, 2]) & (welded[:, 2] != welded[:, 0])
    return points[first], welded[good]


def shells(points: np.ndarray, faces: np.ndarray) -> list[np.ndarray]:
    """The connected surfaces of a welded mesh, each as its faces."""
    parent = np.arange(len(points))

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b, c in faces:
        ra = root(a)
        parent[root(b)] = ra
        parent[root(c)] = ra
    owner = np.array([root(f[0]) for f in faces])
    return [faces[owner == r] for r in np.unique(owner)]


def depth_inside(probes: np.ndarray, mesh: np.ndarray) -> float:
    """How deep the deepest probe lies inside a closed mesh of triangles (T,3,3); 0 when none is inside."""
    direction = np.array((.5377, .2113, .8161)) / np.linalg.norm((.5377, .2113, .8161))
    low, high = mesh.reshape(-1, 3).min(0), mesh.reshape(-1, 3).max(0)
    probes = probes[np.all((probes > low) & (probes < high), 1)]
    a, ab, ac = mesh[:, 0], mesh[:, 1] - mesh[:, 0], mesh[:, 2] - mesh[:, 0]
    normal = np.cross(ab, ac)
    normal = normal / np.maximum(np.linalg.norm(normal, axis=1), 1e-12)[:, None]
    p = np.cross(direction, ac)
    det = np.einsum("ij,ij->i", ab, p)
    inverse = 1 / np.where(np.abs(det) < 1e-14, 1e-14, det)
    d00, d01, d11 = (ab * ab).sum(1), (ab * ac).sum(1), (ac * ac).sum(1)
    den = np.maximum(d00 * d11 - d01 * d01, 1e-30)
    deepest = 0.
    for point in probes:
        s = point - a
        u = np.einsum("ij,ij->i", s, p) * inverse
        q = np.cross(s, ab)
        v = q @ direction * inverse
        t = np.einsum("ij,ij->i", ac, q) * inverse
        if ((u >= 0) & (v >= 0) & (u + v <= 1) & (t > 0)).sum() % 2 == 0:
            continue
        height = np.einsum("ij,ij->i", s, normal)
        d20, d21 = (s * ab).sum(1), (s * ac).sum(1)
        bv, bw = (d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den
        distance = np.where((bv >= 0) & (bw >= 0) & (bv + bw <= 1), np.abs(height), np.inf)
        for origin, edge in ((a, ab), (a, ac), (a + ab, ac - ab)):
            r = point - origin
            along = np.clip((r * edge).sum(1) / np.maximum((edge * edge).sum(1), 1e-30), 0, 1)
            distance = np.minimum(distance, np.linalg.norm(r - along[:, None] * edge, axis=1))
        deepest = max(deepest, float(distance.min()))
    return deepest


def pieces(points: np.ndarray, faces: np.ndarray, overlap: float = PIXEL) -> int:
    """How many separate things a mesh is: connected surfaces, those that reach `overlap` into each other counted as
    one."""
    points, faces = weld(points, faces)
    parts = shells(points, faces)
    group = list(range(len(parts)))

    def root(i):
        while group[i] != i:
            i = group[i]
        return i

    boxes = [(points[np.unique(s)].min(0), points[np.unique(s)].max(0)) for s in parts]
    for i in range(len(parts)):
        for j in range(i + 1, len(parts)):
            if root(i) == root(j) or np.any(boxes[i][0] > boxes[j][1]) or np.any(boxes[j][0] > boxes[i][1]):
                continue
            for inner, outer in ((i, j), (j, i)):
                probes = np.concatenate([points[np.unique(parts[inner])], points[parts[inner]].mean(1)])
                if depth_inside(probes, points[parts[outer]]) >= overlap:
                    group[root(i)] = root(j)
                    break
    return len({root(i) for i in range(len(parts))})


# cross-sections ------------------------------------------------------------------------------

def section(points: np.ndarray, faces: np.ndarray, origin, normal) -> list[tuple[np.ndarray, bool]]:
    """The curves where a plane cuts a welded mesh: (N,3) points in order, and whether the curve closes."""
    normal = np.asarray(normal, float) / np.linalg.norm(normal)
    height = (points - np.asarray(origin, float)) @ normal
    height = np.where(np.abs(height) < 1e-9, 1e-9, height)
    above = height > 0
    crossed = faces[above[faces].any(1) & ~above[faces].all(1)]
    links: dict = {}
    places: dict = {}
    for face in crossed:
        ends = []
        for i, j in ((face[0], face[1]), (face[1], face[2]), (face[2], face[0])):
            if above[i] != above[j]:
                key = (min(i, j), max(i, j))
                t = height[i] / (height[i] - height[j])
                places[key] = points[i] + t * (points[j] - points[i])
                ends.append(key)
        links.setdefault(ends[0], []).append(ends[1])
        links.setdefault(ends[1], []).append(ends[0])
    curves, seen = [], set()
    # open curves first, from an end, so that each is walked whole
    for start in sorted(links, key=lambda k: len(links[k]) != 1):
        if start in seen:
            continue
        walk, here = [start], start
        seen.add(start)
        while True:
            onward = [k for k in links[here] if k not in seen]
            if not onward:
                break
            here = onward[0]
            seen.add(here)
            walk.append(here)
        closed = len(walk) > 2 and walk[0] in links[walk[-1]] and all(len(links[k]) == 2 for k in walk)
        curves.append((np.array([places[k] for k in walk]), closed))
    return curves


def flat(curve: np.ndarray, normal) -> np.ndarray:
    """A curve's points in two coordinates of its plane."""
    normal = np.asarray(normal, float) / np.linalg.norm(normal)
    side = np.cross(normal, (0., 0., 1.) if abs(normal[2]) < .9 else (1., 0., 0.))
    side /= np.linalg.norm(side)
    return np.stack([curve @ side, curve @ np.cross(normal, side)], 1)


def clip_below(curve: np.ndarray, top: float) -> np.ndarray:
    """A closed curve cut off at the height `top`."""
    kept = []
    for a, b in zip(curve, np.roll(curve, -1, 0)):
        if a[1] <= top:
            kept.append(a)
        if (a[1] <= top) != (b[1] <= top):
            kept.append(a + (top - a[1]) / (b[1] - a[1]) * (b - a))
    return np.array(kept).reshape(-1, 3)


def area(loop: np.ndarray) -> float:
    x, y = loop[:, 0], loop[:, 1]
    return abs(float(x @ np.roll(y, -1) - y @ np.roll(x, -1))) / 2


def width(loop: np.ndarray) -> float:
    """The largest extent of a flat loop."""
    angles = np.linspace(0, np.pi, 90, endpoint=False)
    along = loop @ np.stack([np.cos(angles), np.sin(angles)])
    return float(np.ptp(along, axis=0).max())


def roundness_error(loop: np.ndarray) -> float:
    """The largest share by which the outline's distance from its centre differs from the mean distance."""
    step = np.linalg.norm(np.roll(loop, -1, 0) - loop, axis=1)
    at = np.concatenate([[0], np.cumsum(step)])
    closed = np.concatenate([loop, loop[:1]])
    even = np.linspace(0, at[-1], 180, endpoint=False)
    outline = np.stack([np.interp(even, at, closed[:, 0]), np.interp(even, at, closed[:, 1])], 1)
    radius = np.linalg.norm(outline - outline.mean(0), axis=1)
    return float(np.abs(radius - radius.mean()).max() / radius.mean())


def box_share(loop: np.ndarray) -> float:
    """The loop's area over that of the smallest rectangle around it, in any direction."""
    angles = np.linspace(0, np.pi / 2, 180, endpoint=False)
    u = loop @ np.stack([np.cos(angles), np.sin(angles)])
    v = loop @ np.stack([-np.sin(angles), np.cos(angles)])
    return area(loop) / float((np.ptp(u, axis=0) * np.ptp(v, axis=0)).min())


WIDTH_CHANGE = .15     # R055: a part of constant width reads as a tube
PLAIN = .03            # R055, chosen: within 3 % of a circle or rectangle is 1 px on a 6 px limb, which nobody sees


def shape_faults(loops: list[np.ndarray]) -> list[str]:
    """Why the flat cross-sections along a part are not a shaped one; empty when they are."""
    if len(loops) < 4:
        return [f"only {len(loops)} of at least 4 cross-sections found"]
    widths = [width(loop) for loop in loops]
    faults = []
    change = (max(widths) - min(widths)) / max(widths)
    if change < WIDTH_CHANGE:
        faults.append(f"width changes by {change:.0%}, at least {WIDTH_CHANGE:.0%} expected")
    round_error = max(roundness_error(loop) for loop in loops)
    if round_error <= PLAIN:
        faults.append(f"a circle all along (within {round_error:.1%}, more than {PLAIN:.0%} expected)")
    fill = min(box_share(loop) for loop in loops)
    if fill >= 1 - PLAIN:
        faults.append(f"a rectangle all along (fills {fill:.1%} of its box, under {1 - PLAIN:.0%} expected)")
    return faults


def joints() -> dict[str, np.ndarray]:
    """Rest positions of the rig's joints by name."""
    rig = json.loads(RIG.read_text(encoding="utf-8"))
    return {j["name"]: np.array(j["at"], float) for j in rig["joints"]}


def body() -> tuple[np.ndarray, np.ndarray]:
    """The shipped body, welded, at rest."""
    return weld(*Glb(shipped(HUMAN)).mesh())


# the body's own places -----------------------------------------------------------------------

LEVEL = (0., 1., 0.)


def clusters(points, faces, y: float) -> list[tuple[np.ndarray, np.ndarray, bool]]:
    """The separate outlines of a level section as (low, high, closed); curves whose boxes overlap, as parts that
    reach into each other give them, are one."""
    found = [(c.min(0), c.max(0), closed) for c, closed in section(points, faces, (0, y, 0), LEVEL)]
    merged = True
    while merged:
        merged = False
        for i in range(len(found)):
            for j in range(i + 1, len(found)):
                a, b = found[i], found[j]
                if np.all(a[0][[0, 2]] <= b[1][[0, 2]]) and np.all(b[0][[0, 2]] <= a[1][[0, 2]]):
                    found[i] = (np.minimum(a[0], b[0]), np.maximum(a[1], b[1]), a[2] and b[2])
                    del found[j]
                    merged = True
                    break
            if merged:
                break
    return found


def central(points, faces, y: float) -> tuple[np.ndarray, np.ndarray, bool] | None:
    """The outline around the figure's middle line at height y, None when there is none."""
    for low, high, closed in clusters(points, faces, y):
        if low[0] <= 0 <= high[0]:
            return low, high, closed
    return None


def front(points, faces, y: float, half: float = .05) -> float:
    """How far forward the middle of the figure reaches at height y."""
    reach = -np.inf
    for curve, closed in section(points, faces, (0, y, 0), LEVEL):
        ends = np.roll(curve, -1, 0) if closed else curve[1:]
        for a, b in zip(curve, ends):
            for t in np.linspace(0, 1, 9):
                p = a + t * (b - a)
                if abs(p[0]) <= half:
                    reach = max(reach, p[2])
    return float(reach)


def chin(points, faces, neck=(2.14, 2.3), face=(2.34, 2.55)) -> float:
    """The lowest height, coming down from the face, at which the front still stands halfway out between the throat
    and the face. The bands lie above the neck joint (2.12) and around the head joint (2.25)."""
    step = .005
    throat = min(front(points, faces, y) for y in np.arange(*neck, step))
    nose = max(front(points, faces, y) for y in np.arange(*face, step))
    assert np.isfinite(throat) and np.isfinite(nose), "no surface at the neck or the face"
    assert nose - throat >= PIXEL, f"the face stands {nose - throat:.3f} before the throat, no chin to find"
    middle = (nose + throat) / 2
    y = face[0]
    while y > neck[0] and front(points, faces, y - step) >= middle:
        y -= step
    return float(y)


def span(points, faces, low: float, high: float, step: float = .01) -> list[float]:
    """The width across of everything level with each height, outermost to outermost."""
    found = []
    for y in np.arange(low, high, step):
        curves = [c for c, _ in section(points, faces, (0, y, 0), LEVEL)]
        if curves:
            xs = np.concatenate(curves)[:, 0]
            found.append(float(xs.max() - xs.min()))
    return found


def part_loops(points, faces, start, end, first: float, last: float, reach: float = .25, count: int = 9):
    """Flat cross-sections square to the bone start->end, from `first` to `last` of its length: at each height the
    closed loop around the bone. Loops that run further than `reach` from it, into the trunk, are not the part's."""
    bone = np.asarray(end, float) - np.asarray(start, float)
    loops = []
    for t in np.linspace(first, last, count):
        at = np.asarray(start, float) + t * bone
        near = [c for c, closed in section(points, faces, at, bone)
                if closed and np.linalg.norm(c - at, axis=1).max() <= reach]
        if near:
            best = min(near, key=lambda c: np.linalg.norm(c.mean(0) - at))
            loops.append(flat(best, bone))
    return loops


def shoulder_loops(points, faces, side: float, inner: float = .2, outer: float = .34, floor: float = 1.82,
                   count: int = 9):
    """Flat cross-sections of the shoulder from the trunk out to the deltoid, square to the line of the shoulders and
    cut off below the armpit; `side` is +1 left, -1 right. The upper arm alone may well be round."""
    loops = []
    for x in np.linspace(inner, outer, count):
        cut = [clip_below(c * (1, -1, 1), -floor) * (1, -1, 1)
               for c, closed in section(points, faces, (side * x, 0, 0), (1, 0, 0)) if closed]
        cut = [c for c in cut if len(c) > 2]
        if cut:
            loops.append(flat(max(cut, key=lambda c: area(flat(c, (1, 0, 0)))), (1, 0, 0)))
    return loops


def boot_loops(points, faces, side: float, ankle: float = .24, reach: float = .25, count: int = 9):
    """Flat cross-sections of the foot from heel to toe, cut off above the ankle; `side` is +1 left, -1 right."""
    foot = points[(points[:, 1] < ankle) & (points[:, 0] * side > 0)]
    if not len(foot):
        return []
    heel, toe, middle = foot[:, 2].min(), foot[:, 2].max(), np.median(foot[:, 0])
    loops = []
    for z in np.linspace(heel + .1 * (toe - heel), toe - .1 * (toe - heel), count):
        cut = [clip_below(c, ankle) for c, closed in section(points, faces, (0, 0, z), (0, 0, 1)) if closed]
        near = [c for c in cut if len(c) > 2 and abs(c[:, 0].mean() - middle) < reach / 2]
        if near:
            loops.append(flat(max(near, key=lambda c: area(flat(c, (0, 0, 1)))), (0, 0, 1)))
    return loops


# the measures on made-up shapes --------------------------------------------------------------

def tube(radii, squash=1., sides=24, length=1.) -> tuple[np.ndarray, np.ndarray]:
    """A closed tube along +Y with one radius per ring; `squash` flattens it in Z."""
    angles = np.linspace(0, 2 * np.pi, sides, endpoint=False) + np.pi / sides
    points = [np.stack([r * np.cos(angles), np.full(sides, length * i / (len(radii) - 1)),
                        r * squash * np.sin(angles)], 1) for i, r in enumerate(radii)]
    points = np.concatenate(points + [[[0, 0, 0], [0, length, 0]]])
    faces = []
    last = (len(radii) - 1) * sides
    for i in range(len(radii) - 1):
        for k in range(sides):
            a, b = i * sides + k, i * sides + (k + 1) % sides
            faces += [(a, a + sides, b), (b, a + sides, b + sides)]
    for k in range(sides):
        faces += [(len(points) - 2, k, (k + 1) % sides), (len(points) - 1, last + (k + 1) % sides, last + k)]
    return points, np.array(faces)


def along(points, faces, heights=(.1, .3, .5, .7, .9)) -> list[np.ndarray]:
    return [flat(curve, (0, 1, 0)) for y in heights for curve, _ in section(points, faces, (0, y, 0), (0, 1, 0))]


def self_check():
    cylinder = tube([.1] * 5)
    cut = section(*cylinder, (0, .5, 0), (0, 1, 0))
    assert len(cut) == 1 and cut[0][1], "a cylinder's cross-section is one closed loop"
    assert abs(width(flat(cut[0][0], (0, 1, 0))) - .2) < .003, "width of a cylinder"
    assert shape_faults(along(*cylinder)), "a cylinder is no shaped part"
    box = tube([.1] * 5, sides=4)
    faults = shape_faults(along(*box))
    assert any("rectangle" in f for f in faults) and any("width" in f for f in faults), f"a box was taken: {faults}"
    calf = tube([.07, .11, .1, .075, .05], squash=.75)
    assert not shape_faults(along(*calf)), f"a shaped calf was refused: {shape_faults(along(*calf))}"
    open_tube = section(cylinder[0], cylinder[1][:-20], (0, .9, 0), (0, 1, 0))
    assert len(open_tube) == 1 and open_tube[0][1], "removing a cap leaves the side closed"
    holed = section(cylinder[0], np.delete(cylinder[1], np.s_[96:104], 0), (0, .6, 0), (0, 1, 0))
    assert not all(closed for _, closed in holed), "a hole in the side was not seen"

    one = tube([.1, .1])
    deep = (np.concatenate([one[0], one[0] + (0, .9, 0)]), np.concatenate([one[1], one[1] + len(one[0])]))
    apart = (np.concatenate([one[0], one[0] + (0, 1.1, 0)]), deep[1])
    assert pieces(*deep) == 1, "parts that reach into each other are one figure"
    assert pieces(*apart) == 2, "parts with a gap are two"

    square = np.array([(0, 0), (1, 0), (1, 1), (0, 1)], float)
    found = texels(square, np.array([(0, 1, 2), (0, 2, 3)]), 8, 8)
    covered = {(x, y) for xs, ys in found for x, y in zip(xs, ys)}
    assert len(covered) == 64, "two triangles over the whole map hold every texel"
    assert not len(texels(square, np.array([(0, 0, 1)]), 8, 8)[0][0]), "a face without area holds none"

    head = tube([.07, .07, .07, .07, .07, .14, .14, .14, .14, .14, .14])          # throat below .45, face above
    assert abs(chin(*head, neck=(.2, .4), face=(.6, .9)) - .45) < .03, "the chin of a head on a neck"
    try:
        chin(*tube([.1] * 5), neck=(.2, .4), face=(.6, .9))
        raise RuntimeError("a plain tube has no chin")
    except AssertionError:
        pass
    taper = tube([.2, .3])
    widths = span(*taper, .05, .96)
    assert widths[-1] / widths[0] > 1.3 and max(span(*tube([.2, .2]), .05, .96)) / .4 < 1.001, "widths across"
    middle = central(*taper, .5)
    assert middle and middle[2] and central(taper[0] + (1, 0, 0), taper[1], .5) is None, "the middle outline"
    assert len(clusters(np.concatenate([taper[0], taper[0] + (1, 0, 0)]),
                        np.concatenate([taper[1], taper[1] + len(taper[0])]), .5)) == 2, "two outlines apart"
    assert len(part_loops(*cylinder, (0, 0, 0), (0, 1, 0), .1, .9)) == 9, "cuts along a bone"
    assert not part_loops(*cylinder, (1, 0, 0), (1, 1, 0), .1, .9), "cuts far from the bone were taken"
    beam = cylinder[0][:, [1, 0, 2]] + (0, 2.0, 0)                               # a round bar along the shoulder line
    assert len(shoulder_loops(beam, cylinder[1][:, ::-1], 1)) == 9, "cuts across a shoulder"
    assert not shoulder_loops(beam - (0, 1, 0), cylinder[1][:, ::-1], 1), "cuts below the armpit were taken"
    assert len(boot_loops(cylinder[0][:, [0, 2, 1]] + (.3, .1, 0), cylinder[1][:, ::-1], 1)) > 4, "cuts of a foot"

    leather = np.tile((.125, .068, .043), (999, 1))
    assert not loudness(leather), f"the contract's leather was refused: {loudness(leather)}"
    assert len(loudness(np.tile((.9, .1, .1), (999, 1)))) == 2, "a bright red was taken"
    painted = list(np.arange(20 * 8 * 3).reshape(20, 8, 3))
    assert not flatness(painted), f"painted faces were refused: {flatness(painted)}"
    assert any("flat" in f for f in flatness(painted + [np.zeros((8, 3))])), "a flat face was taken"
    assert any("colours" in f for f in flatness(painted[:2])), "sixteen colours were taken"
