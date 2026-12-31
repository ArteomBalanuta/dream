"""Measures of the held models, for the accept_r116..r123 and accept_r270 files beside this one.

The frame of a held item, in rig units (1 px at 1440 x 1024 and 18 m is .025 of them): the grip is at the origin, the
length runs along +Y, the face of a shield looks along +Z. The measures use numpy only; ArtKit just reads the files.
self_check() proves each of them on a made-up shape it accepts and one it refuses.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path
from typing import Iterable, NamedTuple, Sequence

import numpy as np

TOOLS = Path(__file__).resolve().parents[3]
REPO = TOOLS.parents[1]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import artkit, clip_player  # noqa: E402

FOLDER = "dream/animations/equipment"

WEAPONS = tuple("held.weapon." + n for n in (
    "dagger", "short-sword", "iron-blade", "sword", "greatsword", "axe", "hand-axe", "mace", "hammer", "spear",
    "bow", "short-bow", "staff", "bone-staff"))
SHIELDS = tuple("held.shield." + n for n in ("buckler", "kite", "tower"))
TOOLS_HELD = tuple("held.tool." + n for n in ("blade", "maul", "builder", "torch", "lantern"))
HELD = WEAPONS + SHIELDS + TOOLS_HELD + ("held.gear.ward-lantern",)          # the 23 held models
BLADES = WEAPONS[:5] + ("held.tool.blade",)
AXES = ("held.weapon.axe", "held.weapon.hand-axe")
BOWS = ("held.weapon.bow", "held.weapon.short-bow")
LIGHTS = ("held.tool.torch", "held.tool.lantern", "held.gear.ward-lantern")

PIXEL = 0.025                    # one rig unit is 40 px at 1440 x 1024 and 18 m (picture_tool.md)

# model.triangles of item_manifest.json by slot: shields are OffHand, everything else held is MainHand.
TRIANGLES_MAIN_HAND = (300, 1500)
TRIANGLES_OFF_HAND = (300, 1200)
AXIS_DEGREES = 5.0               # chosen: a face of a box is exact; 5 degrees allows rounding, not a curve
MAX_AXIS_SHARE = 0.60            # plan R116: a box faces the six directions with all of its surface

MAX_TAPER = 0.75                 # plan R117: width at 90% of the blade against that at 15%
TAPER_AT = (0.15, 0.90)
SECTIONS_AT = (0.30, 0.45)       # chosen: the stretch of a blade that a fuller and an edge always cover
FULLER_DEPTH = 0.10              # plan R117: the middle against the thickest place beside it
EDGE_BAND = 0.05                 # plan R117: the outermost part of the width
EDGE_THICKNESS = 0.25            # plan R117
GUARD_SEARCH = 0.45              # chosen: a guard lies in the lower part of a blade weapon
GUARD_OVER_BLADE = 1.15          # chosen: less than 1 px on a 6 px blade each side does not read as a guard
NO_GUARD_START = 0.15            # chosen: where a blade without a guard is taken to begin, above the fist

MIN_GUARD_OVER_GRIP = 1.8        # plan R118
MAX_GUARD_FILL = 0.92            # plan R118: a box fills 100% of its box, a round bar 79%
MIN_GRIP_VARIATION = 0.08        # plan R118
GRIP_RADIUS = (0.022, 0.030)     # held.gripRadius of item_manifest.json
GRIP_SLACK = 0.002               # chosen: the facets of an eight-sided grip lie 5% inside its corners
GRIP_END = 1.5                   # chosen: a section half again as thick as at the fist is pommel or guard
MIN_GRIP_LENGTH = 0.08           # chosen: 3 px, less than a fist
MAX_GRIP_AREA = 0.02             # chosen: a circle of radius .08, no fist closes round more; a board's cut is larger

MIN_EDGE_RISE = 0.08             # plan R119: rise of the cutting edge against its chord
MIN_EDGE_CHORD = 0.10            # chosen: 4 px; a shorter edge is a spike
EDGE_REACH = 0.75                # chosen: the edge is what reaches at least this far of the furthest point
EDGE_STEEPEST = 1.2              # chosen: a cutting edge runs within 50 degrees of the haft
EDGE_QUARTERS = 0.6              # chosen: an arc stands at 3/4 of its rise at the quarters, two straight lines at 1/2

MIN_LIMB_CURVE = 0.08            # plan R120
MAX_TIP_THICKNESS = 0.65         # plan R120: at least 35% thinner at the tip
MIN_LIMB_LENGTH = 0.30           # chosen: 12 px; the shortest bow is 1.1 m, 1.5 units

MIN_DOME = 0.05                  # plan R121: rise of the front against the width
RIM_RATIO = 1.3                  # plan R122
RIM_ROUND = 0.90                 # plan R122
RIM_BAND = (0.006, 0.015, 0.025, 0.035)          # chosen: in from the outline, within 1.5 px of the edge
INSIDE_BAND = (0.10, 0.12, 0.14, 0.16)           # chosen: in from the outline, past any rim

FIST_REACH = 0.03                # plan R123
ARM_DEPTH = PIXEL                # plan R123: the item stays out of the forearm by all but 1 px

# R125, today's flame points times today's item scale (1fbfac0d: WeaponMeshCatalog, HeldItemScale). A model whose
# held.grip is Hanging has the top of its bail at the origin, so its point is lower by today's bail top.
FLAME_IN_HAND = {"held.tool.torch": (0.0, 0.617, 0.0), "held.tool.lantern": (0.0, 0.0, 0.0),
                 "held.gear.ward-lantern": (0.0, -0.018, 0.0)}
FLAME_HANGING = {"held.tool.lantern": (0.0, -0.346, 0.0), "held.gear.ward-lantern": (0.0, -0.376, 0.0)}
FLAME_TOLERANCE = 0.05           # plan R125: 2 px
RIGID_TOLERANCE = 0.01           # chosen: under half a pixel


class Model(NamedTuple):
    item: str
    positions: np.ndarray        # (V,3)
    faces: np.ndarray            # (F,3), counter-clockwise seen from outside
    manifest: dict

    @property
    def held(self) -> dict:
        return self.manifest.get("held") or {}


# files ---------------------------------------------------------------------------------------

def load(requirement: str, items: Sequence[str]) -> list[Model]:
    folder = REPO / FOLDER
    missing = [i for i in items if not ((folder / f"{i}.glb").is_file() and (folder / f"{i}.json").is_file())]
    assert not missing, (f"{requirement}: {len(items)} held models expected, {len(items) - len(missing)} found in "
                         f"{folder} (GLB and manifest); missing: {', '.join(missing)}")
    models = []
    for item in items:
        asset = artkit.read_asset((folder / f"{item}.glb").read_bytes())
        positions, faces = join([(m.positions, m.faces) for m in (asset.mesh, asset.second) if m is not None])
        models.append(Model(item, positions, faces, json.loads((folder / f"{item}.json").read_text("utf-8"))))
    return models


def report(requirement: str, problems: Sequence[str]) -> None:
    shown = list(problems[:20])
    if len(problems) > len(shown):
        shown.append(f"... and {len(problems) - len(shown)} more")
    assert not problems, f"{requirement}: {len(problems)} problem(s)\n  " + "\n  ".join(shown)


# mesh ----------------------------------------------------------------------------------------

def join(meshes: Iterable[tuple[np.ndarray, np.ndarray]]) -> tuple[np.ndarray, np.ndarray]:
    positions, faces, count = [], [], 0
    for p, f in meshes:
        positions.append(np.asarray(p, float))
        faces.append(np.asarray(f, np.int64).reshape(-1, 3) + count)
        count += len(p)
    return np.concatenate(positions), np.concatenate(faces)


def face_normals(positions, faces) -> tuple[np.ndarray, np.ndarray]:
    """Unit normals and areas."""
    a, b, c = (positions[faces[:, k]] for k in range(3))
    cross = np.cross(b - a, c - a)
    length = np.linalg.norm(cross, axis=1)
    return cross / np.maximum(length, 1e-12)[:, None], length / 2


def axis_share(positions, faces) -> float:
    """Share of the surface that faces one of the six directions of the item's frame."""
    normals, areas = face_normals(positions, faces)
    aligned = np.abs(normals).max(axis=1) >= np.cos(np.radians(AXIS_DEGREES))
    return float(areas[aligned].sum() / areas.sum())


class Section(NamedTuple):
    """The cut of a mesh by the plane y = height, in (x, z)."""
    segments: np.ndarray         # (N,2,2), the outside on the right hand going from the first point to the second
    normals: np.ndarray          # (N,2)


def cut(positions, faces, height: float) -> Section:
    height += 1.7e-7                                     # never exactly through a vertex
    corners = positions[faces]
    above = corners[:, :, 1] > height
    crossed = above.any(axis=1) & ~above.all(axis=1)
    corners, above = corners[crossed], above[crossed]
    normals = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])[:, [0, 2]]
    ends = np.empty((len(corners), 3, 2))
    used = np.zeros((len(corners), 3), bool)
    for k, (i, j) in enumerate(((0, 1), (1, 2), (2, 0))):
        used[:, k] = above[:, i] != above[:, j]
        rise = corners[:, j, 1] - corners[:, i, 1]
        t = (height - corners[:, i, 1]) / np.where(rise == 0, 1, rise)
        ends[:, k] = (corners[:, i] + (corners[:, j] - corners[:, i]) * t[:, None])[:, [0, 2]]
    segments = ends[used].reshape(-1, 2, 2)
    length = np.linalg.norm(normals, axis=1)
    keep = length > 1e-12
    segments, normals = segments[keep], normals[keep] / length[keep, None]
    along = segments[:, 1] - segments[:, 0]
    wrong = along[:, 0] * -normals[:, 1] + along[:, 1] * normals[:, 0] < 0
    segments[wrong] = segments[wrong][:, ::-1]
    return Section(segments, normals)


def extent(section: Section, axis: int) -> float:
    """Width of the cut along x (0) or z (1); 0 where there is none."""
    if not len(section.segments):
        return 0.0
    values = section.segments[:, :, axis]
    return float(values.max() - values.min())


def loops(section: Section) -> list[Section]:
    """The cut split into its connected outlines."""
    if not len(section.segments):
        return []
    keys = np.round(section.segments.reshape(-1, 2), 5)
    _, ids = np.unique(keys, axis=0, return_inverse=True)
    ids = ids.reshape(-1, 2)
    parent = list(range(int(ids.max()) + 1))

    def root(i: int) -> int:
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b in ids:
        parent[root(int(a))] = root(int(b))
    names = np.array([root(int(a)) for a in ids[:, 0]])
    return [Section(section.segments[names == n], section.normals[names == n]) for n in np.unique(names)]


def centre(section: Section) -> np.ndarray:
    points = section.segments.reshape(-1, 2)
    return (points.min(axis=0) + points.max(axis=0)) / 2


def area(section: Section) -> float:
    a, b = section.segments[:, 0], section.segments[:, 1]
    return abs(float((a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]).sum())) / 2


def thickness(section: Section, axis: int, at: float) -> float:
    """Length inside the cut along the other axis, on the line where coordinate `axis` is `at`. Overlapping parts
    count once."""
    if not len(section.segments):
        return 0.0
    u = section.segments[:, :, axis]
    v = section.segments[:, :, 1 - axis]
    crossed = (u[:, 0] > at) != (u[:, 1] > at)
    u, v, normal = u[crossed], v[crossed], section.normals[crossed, 1 - axis]
    hits = v[:, 0] + (v[:, 1] - v[:, 0]) * (at - u[:, 0]) / (u[:, 1] - u[:, 0])
    order = np.argsort(hits)
    hits, step = hits[order], np.where(normal[order] < 0, 1, -1)
    inside = np.cumsum(step)[:-1] > 0
    return float(np.diff(hits)[inside].sum())


# blades --------------------------------------------------------------------------------------

class Blade(NamedTuple):
    wide: int                    # 0: the blade is wide in x, 1: in z
    start: float
    tip: float
    guard: tuple[float, float] | None


def blade_of(positions, faces) -> Blade:
    tip = float(positions[:, 1].max())
    middle = cut(positions, faces, 0.6 * tip)
    wide = 0 if extent(middle, 0) >= extent(middle, 1) else 1
    reference = extent(middle, wide)
    step = 0.001
    heights = np.arange(-0.05, GUARD_SEARCH * tip, step)
    widths = np.array([extent(cut(positions, faces, h), wide) for h in heights])
    peak = int(widths.argmax()) if len(widths) else 0
    if not len(widths) or widths[peak] < GUARD_OVER_BLADE * reference or widths[peak] == 0:
        return Blade(wide, NO_GUARD_START, tip, None)
    threshold = (widths[peak] + reference) / 2
    low = high = peak
    while low > 0 and widths[low - 1] >= threshold:
        low -= 1
    while high < len(widths) - 1 and widths[high + 1] >= threshold:
        high += 1
    guard = (float(heights[low] - step / 2), float(heights[high] + step / 2))
    return Blade(wide, guard[1], tip, guard)


def blade_section(positions, faces, blade: Blade, share: float) -> Section:
    return cut(positions, faces, blade.start + share * (blade.tip - blade.start))


def blade_problems(positions, faces) -> list[str]:
    """R117: taper, fuller and edge."""
    blade = blade_of(positions, faces)
    problems = []
    low, high = (extent(blade_section(positions, faces, blade, s), blade.wide) for s in TAPER_AT)
    if low <= 0 or high > MAX_TAPER * low:
        problems.append(f"no taper: {high:.3f} wide at 90% of the blade, {low:.3f} at 15%, "
                        f"limit {MAX_TAPER:.0%} of it")
    for share in SECTIONS_AT:
        section = blade_section(positions, faces, blade, share)
        if not len(section.segments):
            problems.append(f"no blade at {share:.0%} of its length")
            continue
        points = section.segments[:, :, blade.wide]
        left, right = float(points.min()), float(points.max())
        width, mid = right - left, (left + right) / 2
        middle = thickness(section, blade.wide, mid + 1e-6)
        beside = [max(thickness(section, blade.wide, mid + side * f * width / 2) for f in np.linspace(0.2, 0.7, 26))
                  for side in (-1, 1)]
        if middle > (1 - FULLER_DEPTH) * min(beside):
            problems.append(f"no fuller at {share:.0%}: {middle:.4f} thick in the middle, {min(beside):.4f} beside "
                            f"it, limit {1 - FULLER_DEPTH:.0%} of that")
        thickest = max(thickness(section, blade.wide, u)
                       for u in np.linspace(left + 0.001 * width, right - 0.001 * width, 101))
        edges = [thickness(section, blade.wide, u)
                 for u in (left + EDGE_BAND * width, right - EDGE_BAND * width)]
        if min(edges) > EDGE_THICKNESS * thickest:          # one edge is enough: a blade may have a back
            problems.append(f"no edge at {share:.0%}: {min(edges):.4f} thick {EDGE_BAND:.0%} in from the side, "
                            f"limit {EDGE_THICKNESS:.0%} of {thickest:.4f}")
    return problems


def grip_loop(positions, faces, height: float) -> Section | None:
    """The outline of the cut around the item's axis: the largest of those centred on it, so that a tang inside a grip
    does not count; with none there, the nearest."""
    found = loops(cut(positions, faces, height))
    on_axis = [s for s in found if np.linalg.norm(centre(s)) <= FIST_REACH and area(s) < MAX_GRIP_AREA]
    if on_axis:
        return max(on_axis, key=area)
    return min(found, key=lambda s: float(np.linalg.norm(centre(s))), default=None)


def grip_radii(positions, faces, ceiling: float) -> np.ndarray:
    """Radius of a circle of the same area, along the middle 70% of the stretch of grip around the fist."""
    def radius(height: float) -> float:
        loop = grip_loop(positions, faces, height)
        return 0.0 if loop is None else float(np.sqrt(area(loop) / np.pi))

    step = 0.004
    fist = radius(0.0)
    if fist <= 0:
        return np.array([])
    ends = []
    for direction in (-1, 1):
        height = 0.0
        while abs(height) < 1.5:
            following = height + direction * step
            value = radius(following)
            if value <= 0 or value > GRIP_END * fist or following >= ceiling:
                break
            height = following
        ends.append(height)
    low, high = ends
    if high - low < MIN_GRIP_LENGTH:
        return np.array([])
    margin = 0.15 * (high - low)
    return np.array([radius(h) for h in np.linspace(low + margin, high - margin, 40)])


def guard_and_grip_problems(positions, faces) -> list[str]:
    """R118."""
    blade = blade_of(positions, faces)
    problems = []
    fist = grip_loop(positions, faces, 0.0)
    if fist is None:
        return ["nothing at the origin: no grip"]
    if blade.guard is None:
        problems.append(f"no guard: nothing in the lower {GUARD_SEARCH:.0%} is {GUARD_OVER_BLADE} times as wide "
                        "as the blade")
    else:
        low, high = blade.guard
        slices = 40
        heights = low + (np.arange(slices) + 0.5) * (high - low) / slices
        cuts = [cut(positions, faces, h) for h in heights]
        points = np.concatenate([c.segments.reshape(-1, 2) for c in cuts])
        lowest, highest = points.min(axis=0), points.max(axis=0)
        width = float((highest - lowest)[blade.wide])
        grip = extent(fist, blade.wide)
        if width < MIN_GUARD_OVER_GRIP * grip:
            problems.append(f"guard {width:.3f} wide, grip {grip:.3f}: under {MIN_GUARD_OVER_GRIP} times")
        lines = 80
        at = lowest[blade.wide] + (np.arange(lines) + 0.5) * width / lines
        volume = sum(thickness(c, blade.wide, u) for c in cuts for u in at) * (width / lines) * (high - low) / slices
        box = float(np.prod(highest - lowest)) * (high - low)
        if volume > MAX_GUARD_FILL * box:
            problems.append(f"guard is a block: it fills {volume / box:.0%} of its box, limit {MAX_GUARD_FILL:.0%}")
    radii = grip_radii(positions, faces, blade.guard[0] if blade.guard else blade.start)
    if not len(radii):
        problems.append(f"no grip of at least {MIN_GRIP_LENGTH} around the origin")
        return problems
    low, high = float(radii.min()), float(radii.max())
    if (high - low) / high < MIN_GRIP_VARIATION:
        problems.append(f"grip is a plain rod: radius {low:.4f} to {high:.4f}, varies under {MIN_GRIP_VARIATION:.0%}")
    if low < GRIP_RADIUS[0] - GRIP_SLACK or high > GRIP_RADIUS[1] + GRIP_SLACK:
        problems.append(f"grip radius {low:.4f} to {high:.4f}, outside held.gripRadius {GRIP_RADIUS}")
    return problems


# axes and bows -------------------------------------------------------------------------------

def cutting_edge_problems(positions, faces) -> list[str]:
    """R119: the side that reaches furthest from the haft ends in an arc."""
    reach = {(axis, sign): float((sign * positions[:, axis]).max()) for axis in (0, 2) for sign in (-1, 1)}
    (axis, sign), furthest = max(reach.items(), key=lambda kv: kv[1])
    step = 0.004
    heights = np.arange(positions[:, 1].min() + step / 2, positions[:, 1].max(), step)
    out = np.full(len(heights), -np.inf)
    for i, height in enumerate(heights):
        section = cut(positions, faces, height)
        if len(section.segments):
            out[i] = (sign * section.segments[:, :, 0 if axis == 0 else 1]).max()
    peak = int(out.argmax())
    low = high = peak

    def on_edge(i: int, previous: int) -> bool:
        return out[i] >= EDGE_REACH * out[peak] and abs(out[i] - out[previous]) <= EDGE_STEEPEST * step

    while low > 0 and on_edge(low - 1, low):
        low -= 1
    while high < len(out) - 1 and on_edge(high + 1, high):
        high += 1
    ys, xs = heights[low:high + 1], out[low:high + 1]
    chord = float(np.hypot(ys[-1] - ys[0], xs[-1] - xs[0])) if len(ys) > 2 else 0.0
    if chord < MIN_EDGE_CHORD:
        return [f"no cutting edge: its chord is {chord:.3f}, at least {MIN_EDGE_CHORD} expected "
                f"(furthest point {furthest:.3f} from the haft)"]
    along = np.array([ys[-1] - ys[0], xs[-1] - xs[0]]) / chord
    place = (ys - ys[0]) * along[0] + (xs - xs[0]) * along[1]
    stands = (xs - xs[0]) * along[0] - (ys - ys[0]) * along[1]      # towards the side the head points to
    rise = float(stands.max())
    if rise < MIN_EDGE_RISE * chord:
        return [f"straight edge: rises {rise:.4f} over a chord of {chord:.3f}, at least {MIN_EDGE_RISE:.0%} expected"]
    order = np.argsort(place)
    quarters = [float(np.interp(q * chord, place[order], stands[order])) for q in (0.25, 0.75)]
    if min(quarters) < EDGE_QUARTERS * rise:
        return [f"the edge is no arc: {min(quarters):.4f} high at a quarter of its chord, {rise:.4f} at its top"]
    return []


def limb_problems(positions, faces) -> list[str]:
    """R120: two limbs, each curved and thinner at the tip. The thickest outline of a cut is the limb, not the string."""
    problems = []
    for sign, name in ((1, "upper"), (-1, "lower")):
        length = float((sign * positions[:, 1]).max())
        if length < MIN_LIMB_LENGTH:
            problems.append(f"no {name} limb: it ends {length:.3f} from the grip")
            continue

        def limb(share: float) -> Section | None:
            return max(loops(cut(positions, faces, sign * share * length)), key=area, default=None)

        shares = np.linspace(0.1, 0.95, 35)
        cuts = [limb(s) for s in shares]
        if any(c is None for c in cuts):
            problems.append(f"{name} limb is broken: nothing at some height")
            continue
        line = np.array([[s * length, *centre(c)] for s, c in zip(shares, cuts)])
        chord = line[-1] - line[0]
        size = float(np.linalg.norm(chord))
        off = line - line[0]
        rise = float(np.linalg.norm(off - np.outer(off @ chord / size ** 2, chord), axis=1).max())
        if rise < MIN_LIMB_CURVE * size:
            problems.append(f"{name} limb is straight: curved by {rise:.3f} over {size:.3f}, at least "
                            f"{MIN_LIMB_CURVE:.0%} expected")
        root, tip = (float(np.sqrt(area(limb(s)) / np.pi)) for s in (0.2, 0.9))
        if tip > MAX_TIP_THICKNESS * root:
            problems.append(f"{name} limb does not thin: radius {tip:.4f} near the tip, {root:.4f} near the grip, "
                            f"limit {MAX_TIP_THICKNESS:.0%}")
    return problems


# shields -------------------------------------------------------------------------------------

def hits(positions, faces, origin, direction) -> tuple[np.ndarray, np.ndarray]:
    """Distances along a ray and the faces it goes through, nearest first."""
    a = positions[faces[:, 0]]
    e1, e2 = positions[faces[:, 1]] - a, positions[faces[:, 2]] - a
    p = np.cross(direction, e2)
    det = (e1 * p).sum(axis=1)
    ok = np.abs(det) > 1e-12
    inverse = np.where(ok, 1 / np.where(ok, det, 1), 0)
    s = origin - a
    u = (s * p).sum(axis=1) * inverse
    q = np.cross(s, e1)
    v = (q @ direction) * inverse
    t = (e2 * q).sum(axis=1) * inverse
    found = np.flatnonzero(ok & (u >= -1e-9) & (v >= -1e-9) & (u + v <= 1 + 1e-9) & (t > 1e-7))
    order = np.argsort(t[found])
    return t[found][order], found[order]


def front(positions, faces, x: float, y: float) -> tuple[float, int] | None:
    """Height in z and face of the frontmost surface at (x, y)."""
    far = float(positions[:, 2].max()) + 1
    t, found = hits(positions, faces, np.array([x + 1.3e-6, y + 0.7e-6, far]), np.array([0.0, 0.0, -1.0]))
    return (far - float(t[0]), int(found[0])) if len(t) else None


def dome_rise(positions, faces) -> tuple[float, float]:
    """How far the front stands up in the middle against the sides, and the width. A parabola is fitted to the front
    between 30% and 75% of the way out, so neither a boss nor a rim counts."""
    size = positions.max(axis=0) - positions.min(axis=0)
    wide = 0 if size[0] <= size[1] else 1
    tall = 1 - wide
    rises, widths = [], []
    for share in (0.4, 0.5, 0.6):
        row = positions[:, tall].min() + share * size[tall]

        def at(value: float):
            point = [0.0, 0.0]
            point[wide], point[tall] = value, row
            return front(positions, faces, *point)

        covered = [u for u in np.linspace(positions[:, wide].min(), positions[:, wide].max(), 201) if at(u)]
        if len(covered) < 20:
            continue
        mid, half = (covered[0] + covered[-1]) / 2, (covered[-1] - covered[0]) / 2
        samples = [(u, at(mid + u * half)) for s in (-1, 1) for u in s * np.linspace(0.3, 0.75, 16)]
        samples = [(u, hit[0]) for u, hit in samples if hit]
        u, z = np.array(samples).T
        bend = np.linalg.lstsq(np.stack([np.ones_like(u), u, u * u], axis=1), z, rcond=None)[0][2]
        rises.append(float(-bend))
        widths.append(float(2 * half))
    return (float(np.median(rises)), float(np.median(widths))) if rises else (0.0, float(size[wide]))


def depth_from(positions, faces, normals, point, direction) -> float:
    """How far a ray that just entered the solid stays inside; overlapping parts count once."""
    t, found = hits(positions, faces, point, direction)
    inside = 1
    for distance, face in zip(t, found):
        inside += 1 if normals[face] @ direction < 0 else -1
        if inside <= 0:
            return float(distance)
    return 0.0


def turns(a, b) -> np.ndarray:
    """The z of the cross product of 2D vectors."""
    return a[..., 0] * b[..., 1] - a[..., 1] * b[..., 0]


def rim_ratios(positions, faces, angles: int = 72) -> np.ndarray:
    """Per direction from the middle of the face: thickness at the outline against thickness inside."""
    normals, _ = face_normals(positions, faces)
    mid = (positions.max(axis=0) + positions.min(axis=0)) / 2
    reach = float(np.linalg.norm((positions - mid)[:, :2], axis=1).max())
    corners = positions[faces][:, :, :2]
    ratios = []
    for angle in np.linspace(0, 2 * np.pi, angles, endpoint=False):
        way = np.array([np.cos(angle), np.sin(angle)])
        radii = np.arange(reach, 0, -0.004)
        points = mid[:2] + radii[:, None] * way + 1.1e-6
        sides = [turns(corners[:, (k + 1) % 3] - corners[:, k], points[:, None] - corners[:, k]) for k in range(3)]
        covered = (((sides[0] >= 0) & (sides[1] >= 0) & (sides[2] >= 0))
                   | ((sides[0] <= 0) & (sides[1] <= 0) & (sides[2] <= 0)))
        covered &= np.abs(sides[0] + sides[1] + sides[2]) > 1e-9
        drawn = np.flatnonzero(covered.any(axis=1))
        outline = float(radii[drawn[0]]) if len(drawn) else 0.0

        def surface(inward: float):
            x, y = mid[:2] + (outline - inward) * way
            hit = front(positions, faces, x, y)
            return None if hit is None else (np.array([x + 1.3e-6, y + 0.7e-6, hit[0]]), hit[1])

        inner = [s for s in (surface(d) for d in INSIDE_BAND if d < outline) if s]
        if not inner:
            ratios.append(0.0)
            continue
        # Both bands are measured through the board, along the way the face points there.
        direction = -np.mean([normals[face] for _, face in inner], axis=0)
        direction /= np.linalg.norm(direction)

        def deep(sample) -> float:
            return depth_from(positions, faces, normals, sample[0] + direction * 2e-6, direction)

        inside = float(np.median([deep(s) for s in inner]))
        rim = max((deep(s) for s in (surface(d) for d in RIM_BAND if d < outline) if s), default=0.0)
        ratios.append(rim / inside if inside > 0 else 0.0)
    return np.array(ratios)


# the rig -------------------------------------------------------------------------------------

def rig() -> dict:
    return json.loads((TOOLS / "contracts" / "human_rig.json").read_text("utf-8"))


def socket_local(name: str) -> tuple[str, np.ndarray]:
    """Joint and 4x4 frame of a socket on it, column vectors."""
    data = rig()
    socket = next(s for s in data["sockets"] if s["name"] == name)
    joint = next(j for j in data["joints"] if j["name"] == socket["joint"])
    x, y, z, w = socket["rotation"]
    local = np.eye(4)
    local[:3, :3] = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
    local[:3, 3] = np.subtract(socket["at"], joint["at"])
    return socket["joint"], local


def socket_at_rest(name: str) -> np.ndarray:
    joint, local = socket_local(name)
    world = np.eye(4)
    world[:3, 3] = next(j for j in rig()["joints"] if j["name"] == joint)["at"]
    return world @ local


def forearm(side: str) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Elbow, wrist, and the radius of the body's forearm along them (contracts/body_form.json)."""
    form = json.loads((TOOLS / "contracts" / "body_form.json").read_text("utf-8"))
    part = next(p for p in form["parts"] if p["name"] == "forearm-l")
    joints = {j["name"]: np.array(j["at"], float) for j in rig()["joints"]}
    at = np.array([r["t"] for r in part["rings"]])
    radius = np.array([np.mean(r["r"]) for r in part["rings"]])
    return joints[f"forearm-{side}"], joints[f"hand-{side}"], at, radius


def surface_points(positions, faces, spacing: float = 0.008) -> np.ndarray:
    a, b, c = (positions[faces[:, k]] for k in range(3))
    longest = np.max([np.linalg.norm(b - a, axis=1), np.linalg.norm(c - a, axis=1),
                      np.linalg.norm(c - b, axis=1)], axis=0)
    steps = np.clip(np.ceil(longest / spacing).astype(int), 1, 400)
    out = []
    for n in np.unique(steps):
        i, j = np.meshgrid(np.arange(n + 1), np.arange(n + 1), indexing="ij")
        keep = i + j <= n
        u, v = i[keep] / n, j[keep] / n
        pick = steps == n
        out.append((a[pick, None] + u[None, :, None] * (b - a)[pick, None]
                    + v[None, :, None] * (c - a)[pick, None]).reshape(-1, 3))
    return np.concatenate(out)


def arm_depth(points, side: str) -> float:
    """How deep the deepest of the points lies in the forearm; 0 or less when none is in it."""
    elbow, wrist, at, radius = forearm(side)
    axis = wrist - elbow
    share = np.clip((points - elbow) @ axis / (axis @ axis), 0, 1)
    distance = np.linalg.norm(points - (elbow + share[:, None] * axis), axis=1)
    return float((np.interp(share, at, radius) - distance).max())


def placing(item: str, grip: str) -> tuple[str, str]:
    """Socket and side an item is drawn on: shields in the off hand, bows in the left, the rest in the right."""
    if item in SHIELDS:
        return "shield-l", "l"
    return ("grip-l", "l") if item in BOWS else ("grip-r", "r")


def placement_problems(item: str, positions, faces, grip: str) -> list[str]:
    """R123, at rest. A hanging light hangs upright below the socket; everything else turns with the socket."""
    name, side = placing(item, grip)
    frame = socket_at_rest(name)
    if grip == "Hanging":
        frame[:3, :3] = np.eye(3)
    fist = frame[:3, 3]
    problems = []
    if grip == "Hanging":
        top = float(positions[:, 1].max())
        bail = positions[positions[:, 1] >= top - PIXEL]
        aside = float(np.linalg.norm((bail.min(axis=0) + bail.max(axis=0))[[0, 2]] / 2))
        if abs(top) > FIST_REACH or aside > FIST_REACH:
            problems.append(f"the bail's top is {top:.3f} above and {aside:.3f} beside the fist, limit {FIST_REACH}")
    else:
        loop = grip_loop(positions, faces, 0.0)
        aside = np.inf if loop is None else float(np.linalg.norm(centre(loop)))
        if aside > FIST_REACH:
            problems.append("nothing to grip at the origin" if loop is None else
                            f"the grip's axis passes the fist by {aside:.3f}, limit {FIST_REACH}")
    world = surface_points(positions, faces) @ frame[:3, :3].T + fist
    depth = arm_depth(world, side)
    if depth > ARM_DEPTH:
        problems.append(f"goes {depth:.3f} into the forearm, limit {ARM_DEPTH}")
    if item in SHIELDS:
        normals, areas = face_normals(positions, faces)
        middle = (positions[faces].mean(axis=1) * areas[:, None]).sum(axis=0) / areas.sum()
        outwards = float((frame[:3, :3] @ middle)[0]) * (1 if side == "l" else -1)
        if outwards <= 0:
            problems.append(f"the shield's middle lies {-outwards:.3f} on the body's side of the fist, not outside")
    return problems


# flames --------------------------------------------------------------------------------------

def flame_problems(item: str, positions, held: dict) -> list[str]:
    """R270: the flame keeps its place on the item."""
    flame = held.get("flame")
    if flame is None:
        return ["held.flame is missing"]
    hanging = held.get("grip") == "Hanging"
    expected = np.array((FLAME_HANGING if hanging and item in FLAME_HANGING else FLAME_IN_HAND)[item])
    problems = []
    off = float(np.linalg.norm(np.subtract(flame, expected)))
    if off > FLAME_TOLERANCE:
        problems.append(f"held.flame {np.round(flame, 3).tolist()} is {off:.3f} from today's place "
                        f"{expected.tolist()} ({'hanging' if hanging else 'in the hand'}), limit {FLAME_TOLERANCE}")
    low, high = positions.min(axis=0) - FLAME_TOLERANCE, positions.max(axis=0) + FLAME_TOLERANCE
    if ((np.array(flame) < low) | (np.array(flame) > high)).any():
        problems.append(f"held.flame {np.round(flame, 3).tolist()} is not on the model")
    return problems


def carried(joints: np.ndarray, side: str, flame, hanging: bool) -> tuple[np.ndarray, float]:
    """Where the flame is in a pose, and how far that is from the socket."""
    joint, local = socket_local(f"grip-{side}")
    index = [j["name"] for j in rig()["joints"]].index(joint)
    socket = joints[index] @ local
    at = socket[:3, 3] + (np.asarray(flame) if hanging else socket[:3, :3] @ np.asarray(flame))
    return at, float(np.linalg.norm(at - socket[:3, 3]))


def hand_problems(poses, side: str, flame, hanging: bool) -> list[str]:
    """R270: the flame moves with the hand as one piece with it."""
    names = [j["name"] for j in rig()["joints"]]
    hand = names.index(f"hand-{side}")
    problems, places = [], []
    for name, sample in poses:
        joints = np.asarray(sample.joints)
        turn = joints[hand][:3, :3]
        _, away = carried(joints, side, flame, hanging)
        places.append(joints[hand][:3, 3])
        if np.abs(turn @ turn.T - np.eye(3)).max() > 0.001:
            problems.append(f"{name}: hand-{side} is stretched, so the flame does not move rigidly with it")
        elif abs(away - float(np.linalg.norm(flame))) > RIGID_TOLERANCE:
            problems.append(f"{name}: the flame is {away:.3f} from the grip, {np.linalg.norm(flame):.3f} on the item")
    if not places or float(np.ptp(places, axis=0).max()) < 0.1:
        problems.append(f"hand-{side} does not move in the {len(places)} poses, so nothing is shown")
    return problems


def fit_poses():
    return clip_player.fit_poses("quick")


# made-up shapes ------------------------------------------------------------------------------

def loft(rings: Sequence[np.ndarray]) -> tuple[np.ndarray, np.ndarray]:
    """A closed solid through rings of equal length, counter-clockwise seen from the far end of the loft."""
    n = len(rings[0])
    points = [np.asarray(r, float) for r in rings]
    points += [np.array([points[0].mean(axis=0)]), np.array([points[-1].mean(axis=0)])]
    positions = np.concatenate(points)
    faces = []
    for k in range(len(rings) - 1):
        for i in range(n):
            a, b, c, d = k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i
            faces += [(a, b, c), (a, c, d)]
    first, last = len(rings) * n, len(rings) * n + 1
    for i in range(n):
        faces.append((first, (i + 1) % n, i))
        faces.append((last, (len(rings) - 1) * n + i, (len(rings) - 1) * n + (i + 1) % n))
    faces = np.array(faces)
    a, b, c = (positions[faces[:, k]] for k in range(3))
    if (a * np.cross(b, c)).sum() < 0:
        faces = faces[:, ::-1]
    return positions, faces


def ring(y: float, half: Sequence[tuple[float, float]], x: float = 0.0, z: float = 0.0) -> np.ndarray:
    return np.array([(x + u, y, z + w) for u, w in half])


def circle(radius: float, sides: int = 12) -> list[tuple[float, float]]:
    return [(radius * np.cos(a), radius * np.sin(a)) for a in np.linspace(0, 2 * np.pi, sides, endpoint=False)]


def rod(low: float, high: float, radius: float, x: float = 0.0, z: float = 0.0):
    return loft([ring(y, circle(radius), x, z) for y in (low, high)])


def box(lo, hi):
    half = [(lo[0], lo[2]), (hi[0], lo[2]), (hi[0], hi[2]), (lo[0], hi[2])]
    return loft([ring(y, half) for y in (lo[1], hi[1])])


def made_up_sword(shaped: bool):
    grip = loft([ring(y, circle(r)) for y, r in
                 ((-0.14, 0.026), (-0.07, 0.0235), (0.0, 0.026), (0.07, 0.029), (0.11, 0.027))]
                ) if shaped else rod(-0.14, 0.11, 0.026)
    if shaped:
        pommel = rod(-0.18, -0.13, 0.05)
        guard = loft([ring(y, [(c * w, s * w * 0.25) for c, s in circle(1.0)]) for y, w in
                      ((0.10, 0.07), (0.125, 0.12), (0.15, 0.07))])
        profile = ((-1.0, 0.0), (-0.75, 0.012), (-0.35, 0.02), (0.0, 0.012), (0.35, 0.02), (0.75, 0.012),
                   (1.0, 0.0), (0.75, -0.012), (0.35, -0.02), (0.0, -0.012), (-0.35, -0.02), (-0.75, -0.012))
        blade = loft([ring(y, [(u * w, v) for u, v in profile]) for y, w in
                      ((0.14, 0.055), (0.6, 0.048), (0.95, 0.038), (1.2, 0.008))])
    else:
        pommel = box((-0.04, -0.18, -0.04), (0.04, -0.13, 0.04))
        guard = box((-0.12, 0.10, -0.025), (0.12, 0.15, 0.025))
        blade = box((-0.05, 0.14, -0.012), (0.05, 1.2, 0.012))
    return join([grip, pommel, guard, blade])


def made_up_axe(curved: bool):
    ys = np.linspace(-0.15, 0.15, 31)
    out = [0.30 - (1.4 * y * y if curved else 0.0) for y in ys]
    outline = [(0.02, 0.55)] + list(zip(out, ys + 0.6)) + [(0.02, 0.65)]
    head = loft([np.array([(u, y, z) for u, y in outline]) for z in (-0.02, 0.02)])
    return join([rod(-0.2, 0.9, 0.03), head])


def made_up_bow(real: bool):
    def at(y: float) -> np.ndarray:
        share = abs(y) / 0.8
        radius = 0.03 * (1 - 0.6 * share) if real else 0.03
        return ring(y, circle(radius), z=-0.45 * share ** 2 if real else 0.0)

    return join([loft([at(y) for y in np.linspace(-0.8, 0.8, 41)]), rod(-0.8, 0.8, 0.004, z=-0.5)])


def made_up_shield(domed: bool, rimmed: bool, out: float = 0.0):
    """A round board of radius .35 facing +Z, its back at `out` in the middle."""
    def disc(radius: float, height: float) -> np.ndarray:
        points = circle(radius, 48)
        return np.array([(x, y, out + height) for x, y in points])

    def bulge(radius: float) -> float:
        return 0.12 * (1 - (radius / 0.35) ** 2) if domed else 0.0

    radii = (0.01, 0.08, 0.16, 0.24, 0.30, 0.32, 0.35)
    fat = [0.042 if rimmed and r >= 0.30 else 0.02 for r in radii]
    rings = [disc(r, bulge(r)) for r in radii] + [disc(r, bulge(r) + t) for r, t in zip(radii[::-1], fat[::-1])]
    board = loft(rings)
    boss = loft([disc(r, bulge(0) + h) for r, h in ((0.05, 0.015), (0.04, 0.05), (0.01, 0.07))])
    return join([board, boss])


def self_check() -> None:
    """Each measure accepts one made-up shape and refuses another."""
    good, flat = made_up_sword(True), made_up_sword(False)
    tanged = join([good, rod(-0.14, 0.11, 0.008)])
    assert not guard_and_grip_problems(*tanged), f"a grip round a tang is refused: {guard_and_grip_problems(*tanged)}"
    assert axis_share(*good) <= MAX_AXIS_SHARE, f"a shaped sword faces the axes: {axis_share(*good):.0%}"
    assert axis_share(*flat) > MAX_AXIS_SHARE, f"a sword of boxes passes: {axis_share(*flat):.0%}"
    assert not blade_problems(*good), f"a blade with a fuller is refused: {blade_problems(*good)}"
    refused = " ".join(blade_problems(*flat))
    assert all(word in refused for word in ("no taper", "no fuller", "no edge")), f"a flat bar: {refused}"
    assert not guard_and_grip_problems(*good), f"a shaped hilt is refused: {guard_and_grip_problems(*good)}"
    refused = " ".join(guard_and_grip_problems(*flat))
    assert "guard is a block" in refused and "plain rod" in refused, f"a hilt of boxes: {refused}"

    assert not cutting_edge_problems(*made_up_axe(True)), cutting_edge_problems(*made_up_axe(True))
    assert cutting_edge_problems(*made_up_axe(False)), "a square axe head passes"
    assert not limb_problems(*made_up_bow(True)), limb_problems(*made_up_bow(True))
    refused = " ".join(limb_problems(*made_up_bow(False)))
    assert "straight" in refused and "does not thin" in refused, f"two straight rods: {refused}"

    domed, board = made_up_shield(True, True), made_up_shield(False, False)
    rise, width = dome_rise(*domed)
    assert rise >= MIN_DOME * width, f"a domed board is refused: {rise:.3f} of {width:.3f}"
    rise, width = dome_rise(*board)
    assert rise < MIN_DOME * width, f"a flat board with a boss passes: {rise:.3f} of {width:.3f}"
    round_share = float((rim_ratios(*domed) >= RIM_RATIO).mean())
    assert round_share >= RIM_ROUND, f"a rimmed board is refused: {round_share:.0%}"
    round_share = float((rim_ratios(*made_up_shield(True, False)) >= RIM_RATIO).mean())
    assert round_share < RIM_ROUND, f"a board without a rim passes: {round_share:.0%}"

    held = placement_problems("held.weapon.sword", *good, "Hand")
    assert not held, f"a sword in the fist is refused: {held}"
    stuck = join([rod(-0.1, 0.1, 0.025, x=0.1), box((-0.02, -0.02, -0.3), (0.02, 0.02, 0.02))])
    refused = " ".join(placement_problems("held.weapon.sword", *stuck, "Hand"))
    assert "passes the fist" in refused and "forearm" in refused, f"a rod beside the fist, up the arm: {refused}"
    handle = rod(-0.1, 0.1, 0.025)
    worn = placement_problems("held.shield.kite", *join([handle, made_up_shield(True, True, out=0.08)]), "Shield")
    assert not worn, f"a shield outside the arm is refused: {worn}"
    centred = join([handle, made_up_shield(False, True, out=-0.01)])
    assert any("forearm" in p for p in placement_problems("held.shield.kite", *centred, "Shield")), \
        "a board through the forearm passes"
    inward = join([handle, made_up_shield(False, True, out=-0.2)])
    assert any("not outside" in p for p in placement_problems("held.shield.kite", *inward, "Shield")), \
        "a shield on the body's side passes"

    torch = good[0]
    assert not flame_problems("held.tool.torch", torch, {"flame": [0, 0.62, 0], "grip": "Hand"})
    assert flame_problems("held.tool.torch", torch, {"flame": [0, 0.9, 0], "grip": "Hand"}), "a moved flame passes"

    class Pose(NamedTuple):
        joints: np.ndarray

    def posed(shift: float, stretch: float) -> Pose:
        joints = np.tile(np.eye(4), (len(rig()["joints"]), 1, 1))
        for i, joint in enumerate(rig()["joints"]):
            joints[i, :3, 3] = np.add(joint["at"], (0, shift, 0))
            joints[i, :3, :3] *= stretch
        return Pose(joints)

    flame = (0.0, 0.62, 0.0)
    moving = [("low", posed(0.0, 1.0)), ("high", posed(0.5, 1.0))]
    assert not hand_problems(moving, "r", flame, False), hand_problems(moving, "r", flame, False)
    stretched = [("low", posed(0.0, 1.0)), ("long", posed(0.5, 1.3))]
    assert hand_problems(stretched, "r", flame, False), "a stretched hand passes"
