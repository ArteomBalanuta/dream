"""How worn pieces sit on the body and on each other: the measures of the fit tests, in numpy.

Everything is seen along the rays of the body: a sample point on the body's surface and its outward normal. A piece
lies on a ray where its triangles cross it, and its height there is the outermost crossing, outwards positive. A piece
covers a sample when it has a height there.

The measures take plain arrays, so self_check() proves them on made-up tubes. The loaders at the end read the shipped
files through the contracts.
"""
from __future__ import annotations

import json
import math
import os
import sys
import tempfile
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import NamedTuple

import numpy as np

ROOT = Path(__file__).resolve().parents[5]
if str(ROOT / "tools" / "ui-assets") not in sys.path:
    sys.path.insert(0, str(ROOT / "tools" / "ui-assets"))

EQUIPMENT = ROOT / "dream" / "animations" / "equipment"
BODY = ROOT / "dream" / "animations" / "players" / "human.glb"
CLIPS = ROOT / "dream" / "animations" / "clips"

# The 27 worn models (the ids of items.json worn in a slot, as the game had them at 1fbfac0d).
WORN = {
    "head": ("leather-cap", "iron-helm", "greathelm", "sorcerer-crown"),
    "body": ("leather-vest", "chain-hauberk", "plate-cuirass", "sorcerer-regalia"),
    "hands": ("leather-gloves", "iron-gauntlets", "plate-gauntlets", "sorcerer-gauntlets"),
    "legs": ("leather-leggings", "chain-chausses", "plated-leggings", "plate-greaves", "sorcerer-greaves"),
    "feet": ("leather-boots", "iron-boots", "plate-sabatons", "sorcerer-sabatons"),
    "back": ("travel-cloak", "hooded-cloak", "grave-mantle", "sorcerer-mantle", "gossamer-wings"),
    "companion": ("ember-wisp",),
}
WORN_IDS = tuple(f"worn.{slot}.{name}" for slot, names in WORN.items() for name in names)
PAIR_COUNT = 307  # pairs of worn items of two different slots

PX = 40.0  # pixels in one rig unit at 1440 x 1024 and 18 m (picture_tool.md)
PITCH = math.radians(50.0)  # the game camera (picture_tool.md)
TURNS = tuple(range(0, 360, 45))
OUT_LIMIT = 1.0 / PX  # R098, R100: what a player can see is more than 1 px
AREA_SHARE = .005  # chosen: .5% of a figure of about 1,400 px is 7 px
GAP_LIMIT_PX = 2.0  # R099: chosen; a 1 px line between pieces reads as their edge, 3 px reads as skin
ATTACH_LIMIT = 2.0 / PX  # R099: a cloak this far off the piece under it shows ground between them

SPACING = .03  # sample spacing on the body, a little over 1 px
GAP_SPACING = .02  # finer for gaps, so that every 1 px bin along a limb holds samples
REACH_OUT = .30  # chosen: 12 px, how far a piece may stand off the body it covers
REACH_IN = .12  # chosen: 5 px under the skin; less than a limb is thick, so the far side of a sleeve is not taken
# chosen: 3 px. A piece of one limb covers a point of the trunk, or a trunk piece a point of a limb, only this close,
# so that a sleeve hanging beside the ribs is not taken to cover them
REACH_ACROSS = .08
CELL = .05  # the grid that finds the triangles near a ray; these two only set the speed
RAYS_AT_ONCE = 8192
POSES_AT_ONCE = 64
# chosen: rest height in rig units above which a back piece hangs on the shoulders, the place it must not float off
SHOULDERS = 1.75
# A triangle with more of its weight than this on cloth joints hangs as cloth. R098 and R100 judge cloth at the rest
# pose only, rigid parts in every pose: ClipPlayer's pose_at holds cloth at rest by contract while the game swings it,
# so cloth against a moving limb is a picture the game never shows. Cloth through the legs in motion is R112, which has
# its own test. R099 counts cloth in every pose.
CLOTH_SHARE = .5
MAX_LINES = 20

TRUNK, ARM_L, ARM_R, LEG_L, LEG_R = range(5)
ARM = ("upperarm", "elbow-half", "forearm", "wrist-half", "hand", "fingers")
LEG = ("thigh", "knee-half", "shin", "foot", "toe")


def limb_of(joint: str) -> int:
    stem, side = (joint[:-2], joint[-1]) if joint[-2:] in ("-l", "-r") else (joint, "")
    if side and stem in ARM:
        return ARM_L if side == "l" else ARM_R
    if side and stem in LEG:
        return LEG_L if side == "l" else LEG_R
    return TRUNK


class Samples(NamedTuple):
    """Points spread over a surface. Sample i lies on face[i] at bary[i] and stands for area[i]."""
    face: np.ndarray
    bary: np.ndarray
    area: np.ndarray


def sample(positions: np.ndarray, faces: np.ndarray, spacing: float) -> Samples:
    """Every face cut into n x n equal triangles with no edge over `spacing`; one sample in the middle of each."""
    tri = positions[faces]
    edges = np.linalg.norm(tri - np.roll(tri, 1, axis=1), axis=2).max(axis=1)
    area = np.linalg.norm(np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]), axis=1) / 2
    cuts = np.maximum(1, np.ceil(edges / spacing)).astype(int)
    face_parts, bary_parts, area_parts = [], [], []
    for n in np.unique(cuts):
        up = [(i + 1 / 3, j + 1 / 3) for i in range(n) for j in range(n - i)]
        down = [(i + 2 / 3, j + 2 / 3) for i in range(n) for j in range(n - i - 1)]
        uv = np.array(up + down) / n
        bary = np.column_stack([1 - uv.sum(axis=1), uv])
        chosen = np.nonzero(cuts == n)[0]
        face_parts.append(np.repeat(chosen, len(bary)))
        bary_parts.append(np.tile(bary, (len(chosen), 1)))
        area_parts.append(np.repeat(area[chosen] / len(bary), len(bary)))
    return Samples(np.concatenate(face_parts), np.concatenate(bary_parts), np.concatenate(area_parts))


def on_faces(values: np.ndarray, faces: np.ndarray, at: Samples) -> np.ndarray:
    """Per-vertex values (..., V, 3) at the samples (..., N, 3)."""
    corners = faces[at.face]
    return sum(values[..., corners[:, k], :] * at.bary[:, k, None] for k in range(3))


def unit(v: np.ndarray) -> np.ndarray:
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def _ranges(first: np.ndarray, count: np.ndarray) -> np.ndarray:
    """first[0] .. first[0]+count[0]-1, then the same for the next, as one array."""
    return np.repeat(first, count) + np.arange(count.sum()) - np.repeat(np.cumsum(count) - count, count)


def _key(cell: np.ndarray) -> np.ndarray:
    return ((cell[:, 0] + 4096) * 8192 + cell[:, 1] + 4096) * 8192 + cell[:, 2] + 4096


def near_pairs(points: np.ndarray, normals: np.ndarray, triangles: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Every (ray, triangle) that may cross, and more; a pair may come twice. A ray is walked in steps of one cell, and
    every triangle is entered in the cells within half a step of its box, so a crossing is never missed."""
    low = np.floor((triangles.min(axis=1) - CELL / 2) / CELL).astype(np.int64)
    size = np.floor((triangles.max(axis=1) + CELL / 2) / CELL).astype(np.int64) - low + 1
    count = size.prod(axis=1)
    owner = np.repeat(np.arange(len(triangles)), count)
    number = _ranges(np.zeros(len(count), np.int64), count)
    wide, deep = size[owner, 1], size[owner, 2]
    cell = low[owner] + np.column_stack([number // (wide * deep), number // deep % wide, number % deep])
    keys = _key(cell)
    order = np.argsort(keys)
    keys, owner = keys[order], owner[order]

    steps = np.linspace(-REACH_IN, REACH_OUT, math.ceil((REACH_IN + REACH_OUT) / CELL) + 1)
    along = points[:, None] + normals[:, None] * steps[None, :, None]
    wanted = _key(np.floor(along.reshape(-1, 3) / CELL).astype(np.int64))
    first = np.searchsorted(keys, wanted, "left")
    found = np.searchsorted(keys, wanted, "right") - first
    ray = np.repeat(np.repeat(np.arange(len(points)), len(steps)), found)
    return ray, owner[_ranges(first, found)]


def heights(points: np.ndarray, normals: np.ndarray, sample_limb: np.ndarray, triangles: np.ndarray,
            triangle_limb: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The outermost height of a piece on every ray, and the triangle it is on; -inf and -1 where it has none."""
    count = len(points)
    best = np.full(count, -np.inf)
    on = np.full(count, -1)
    if not len(triangles) or not count:
        return best, on
    found_ray, found_triangle, found_height = [], [], []
    for start in range(0, count, RAYS_AT_ONCE):
        ray, triangle = near_pairs(points[start:start + RAYS_AT_ONCE], normals[start:start + RAYS_AT_ONCE], triangles)
        ray += start
        a = triangles[triangle, 0]
        e1, e2 = triangles[triangle, 1] - a, triangles[triangle, 2] - a
        d = normals[ray]
        p = np.cross(d, e2)
        det = np.sum(e1 * p, axis=1)
        ok = np.abs(det) > 1e-12
        inverse = np.divide(1.0, det, out=np.zeros_like(det), where=ok)
        s = points[ray] - a
        u = np.sum(s * p, axis=1) * inverse
        q = np.cross(s, e1)
        v = np.sum(d * q, axis=1) * inverse
        height = np.sum(e2 * q, axis=1) * inverse
        ok &= (u >= -1e-6) & (v >= -1e-6) & (u + v <= 1 + 1e-6) & (height >= -REACH_IN) & (height <= REACH_OUT)
        mine, theirs = sample_limb[ray], triangle_limb[triangle]
        ok &= (mine == theirs) | (((mine == TRUNK) | (theirs == TRUNK)) & (np.abs(height) <= REACH_ACROSS))
        found_ray.append(ray[ok])
        found_triangle.append(triangle[ok])
        found_height.append(height[ok])
    r, i, h = np.concatenate(found_ray), np.concatenate(found_triangle), np.concatenate(found_height)
    ascending = np.lexsort((h, r))
    r, i, h = r[ascending], i[ascending], h[ascending]
    last = np.r_[r[1:] != r[:-1], True] if len(r) else np.zeros(0, bool)
    best[r[last]], on[r[last]] = h[last], i[last]
    return best, on


# R098 -----------------------------------------------------------------------------------------

def bound_distances(points: np.ndarray, corners: np.ndarray, side: np.ndarray) -> np.ndarray:
    """(P,N): how far point n is outside triangle n in pose p. points (P,N,3), corners (P,N,3,3); `side` (N,) is +1 or
    -1 and turns the triangle's normal away from the body."""
    a = corners[..., 0, :]
    normal = unit(np.cross(corners[..., 1, :] - a, corners[..., 2, :] - a))
    return np.sum((points - a) * normal, axis=-1) * side


def outward_side(normals: np.ndarray, corners: np.ndarray) -> np.ndarray:
    a = corners[:, 0]
    facing = np.sum(np.cross(corners[:, 1] - a, corners[:, 2] - a) * normals, axis=1)
    return np.where(facing >= 0, 1.0, -1.0)


def shows_through(posed_points: np.ndarray, posed_corners: np.ndarray, side: np.ndarray, area: np.ndarray,
                  counted: np.ndarray) -> np.ndarray:
    """(P,): in each pose, the share of the covered area whose points are out by more than the limit. `counted` (P,N)
    says which of the bound points are judged in that pose; the share is always of all bound area."""
    out = (bound_distances(posed_points, posed_corners, side) > OUT_LIMIT) & counted
    return out @ area / max(area.sum(), 1e-12)


# R099 -----------------------------------------------------------------------------------------

class Chain(NamedTuple):
    """The samples along one limb or the trunk: which of all samples, how far along it, which of 16 sectors."""
    name: str
    index: np.ndarray
    along: np.ndarray
    sector: np.ndarray
    segment: np.ndarray  # which segment of the line each sample lies by
    joints: tuple[int, ...]  # the joint that carries each segment
    axes: np.ndarray  # rest direction of each segment


def chain(name: str, line: np.ndarray, joints: tuple[int, ...], points: np.ndarray, index: np.ndarray) -> Chain:
    """`line` (K+1,3) runs down the limb at rest; samples `index` of `points` are placed along it."""
    start, step = line[:-1], np.diff(line, axis=0)
    length = np.linalg.norm(step, axis=1)
    axes = step / length[:, None]
    p = points[index]
    share = np.clip(np.einsum("nkj,kj->nk", p[:, None] - start[None], axes) / length, 0, 1)
    # the two ends run on, so that what lies past them keeps its own place
    raw = np.einsum("nkj,kj->nk", p[:, None] - start[None], axes) / length
    share[:, 0] = np.where(raw[:, 0] < 0, raw[:, 0], share[:, 0])
    share[:, -1] = np.where(raw[:, -1] > 1, raw[:, -1], share[:, -1])
    foot = start[None] + share[..., None] * step[None]
    segment = np.argmin(np.linalg.norm(p[:, None] - foot, axis=2), axis=1)
    row = np.arange(len(p))
    along = (np.r_[0, np.cumsum(length)[:-1]][segment]) + share[row, segment] * length[segment]
    axis = axes[segment]
    aside = p - foot[row, segment]
    first = unit(np.cross(axis, np.where(np.abs(axis[:, 2:]) < .9, [0.0, 0.0, 1.0], [1.0, 0.0, 0.0])))
    second = np.cross(axis, first)
    angle = np.arctan2(np.sum(aside * second, axis=1), np.sum(aside * first, axis=1))
    sector = np.floor((angle + math.pi) / (2 * math.pi) * 16).astype(int) % 16
    return Chain(name, index, along, sector, segment, joints, axes)


def view_directions() -> np.ndarray:
    """Towards the camera, in the figure's own space, for each of the eight turns."""
    turn = np.radians(TURNS)
    return np.column_stack([np.sin(turn) * math.cos(PITCH), np.full(len(turn), math.sin(PITCH)),
                            np.cos(turn) * math.cos(PITCH)])


def widest_gap(limb: Chain, first: np.ndarray, second: np.ndarray, normals: np.ndarray,
               carried: np.ndarray) -> float:
    """The widest stretch in pixels, over the eight turns, that neither piece covers and that has one of them on one
    side and the other on the other. `first` and `second` say which of all samples each piece covers, `normals` are the
    posed normals of all samples and `carried` (J,3,3) the turn of every joint from rest."""
    a, b = first[limb.index], second[limb.index]
    if not a.any() or not b.any():
        return 0.0
    bin_width = 1.0 / PX
    bins = np.floor((limb.along - limb.along.min()) / bin_width).astype(int)
    size = bins.max() + 1
    cell = limb.sector * size + bins
    used = np.bincount(cell, minlength=16 * size) > 0
    has_a = np.bincount(cell[a], minlength=16 * size) > 0
    has_b = np.bincount(cell[b], minlength=16 * size) > 0
    bare = used & ~has_a & ~has_b
    if not bare.any():
        return 0.0
    views = view_directions()
    widest = 0.0
    for sector in range(16):
        filled = np.flatnonzero(used[sector * size:(sector + 1) * size]) + sector * size
        empty = bare[filled]
        edges = np.flatnonzero(np.diff(np.r_[0, empty.astype(int), 0]))
        for start, end in zip(edges[::2], edges[1::2]):
            if start == 0 or end == len(filled):
                continue  # open to one side: no second piece beyond it
            low, high = filled[start - 1], filled[end]
            if not (has_a[low] and has_b[high] or has_b[low] and has_a[high]):
                continue
            inside = np.isin(cell, filled[start:end])
            normal = unit(normals[limb.index[inside]].sum(axis=0))
            segment = np.bincount(limb.segment[inside]).argmax()
            axis = unit(carried[limb.joints[segment]] @ limb.axes[segment])
            facing = views @ normal > 0
            if facing.any():
                seen = np.sqrt(np.maximum(1 - (views[facing] @ axis) ** 2, 0)).max()
                widest = max(widest, float((end - start) * bin_width * PX * seen))
    return widest


# R100 -----------------------------------------------------------------------------------------

def welded_faces(positions: np.ndarray, faces: np.ndarray) -> np.ndarray:
    """The faces with vertices at one place given one number, so that a seam of the texture does not part them."""
    _, number = np.unique(np.round(positions, 5), axis=0, return_inverse=True)
    return number.reshape(-1)[faces]


def face_groups(welded: np.ndarray, chosen: np.ndarray) -> np.ndarray:
    """A label for each chosen face; faces that share a vertex, directly or through others, have one label."""
    corners = welded[chosen]
    label = np.arange(welded.max() + 1)
    while True:
        lowest = label[corners].min(axis=1)
        before = label.copy()
        np.minimum.at(label, corners.reshape(-1), np.repeat(lowest, 3))
        label = label[label]
        if np.array_equal(label, before):
            return label[corners[:, 0]]


def crossing_area(first: np.ndarray, second: np.ndarray, at: Samples, welded: np.ndarray) -> float:
    """The area of body over which two pieces cross. `first` and `second` are their heights on every ray. In each
    connected patch that both cover, one of them is on top; where the other one is on top by more than the limit, it has
    come through."""
    both = np.isfinite(first) & np.isfinite(second)
    index = np.flatnonzero(both)
    difference = first[index] - second[index]
    above, below = difference > OUT_LIMIT, difference < -OUT_LIMIT
    area = at.area[index]
    if min(area[above].sum(), area[below].sum()) <= 0:
        return 0.0
    faces, of_sample = np.unique(at.face[index], return_inverse=True)
    group = face_groups(welded, faces)[of_sample]
    _, group = np.unique(group, return_inverse=True)
    over = np.bincount(group, weights=area * above)
    under = np.bincount(group, weights=area * below)
    return float(np.minimum(over, under).sum())


# the pieces in poses ----------------------------------------------------------------------------

class Prepared(NamedTuple):
    """The body's samples, ready to be posed."""
    body: Body
    at: Samples
    limb: np.ndarray
    points: np.ndarray  # at rest
    normals: np.ndarray


def prepare(body: Body, spacing: float) -> Prepared:
    mesh = body.mesh
    at = sample(mesh.positions, mesh.faces, spacing)
    points = on_faces(mesh.positions, mesh.faces, at)
    normals = unit(on_faces(mesh.normals, mesh.faces, at))
    return Prepared(body, at, mesh.limb[at.face], points, normals)


def with_rest(body: Body, poses: list[tuple[str, np.ndarray]]) -> tuple[list[str], np.ndarray]:
    """The names and joints (P,J,4,4), the rest pose first: fit is bound there and cloth is judged only there."""
    return ["rest"] + [n for n, _ in poses], np.stack([body.rest] + [j for _, j in poses])


def piece_heights(shared, piece: Piece) -> tuple[np.ndarray, np.ndarray]:
    """(P,N) for one piece, on every body ray in every pose: its height with cloth left out of the moving poses, and
    whether it covers the ray with cloth counted. Only the rays named in `shared` are cast."""
    prepared, matrices, rays = shared
    result = np.full((len(matrices), len(prepared.at.face)), -np.inf, np.float32)
    covers = np.zeros(result.shape, bool)
    limb, cloth = prepared.limb[rays], piece.cloth
    for first in range(0, len(matrices), POSES_AT_ONCE):
        part = matrices[first:first + POSES_AT_ONCE]
        points, normals = posed_body(prepared.body, Samples(*(a[rays] for a in prepared.at)), part)
        positions, _ = posed_surface(piece, part)
        for i in range(len(part)):
            triangles = positions[i][piece.faces]
            height, on = heights(points[i], normals[i], limb, triangles, piece.limb)
            covers[first + i, rays] = on >= 0
            if first + i and cloth.any():
                height, _ = heights(points[i], normals[i], limb, triangles[~cloth], piece.limb[~cloth])
            result[first + i, rays] = height
    return result, covers


def through_of_piece(shared, piece: Piece) -> tuple[float, int, float]:
    """R098 for one piece: the worst share over the poses, that pose, and the area of body it lies over at rest,
    hidden or not."""
    prepared, matrices = shared
    body, at = prepared.body, prepared.at
    height, on = heights(prepared.points, prepared.normals, prepared.limb, piece.positions[piece.faces],
                         piece.limb)
    hidden = np.isin(body.region[at.face], list(piece.hides))
    under = float(at.area[on >= 0].sum())
    bound = np.flatnonzero((on >= 0) & ~hidden)
    if not len(bound):
        return 0.0, 0, under
    side = outward_side(prepared.normals[bound], piece.positions[piece.faces[on[bound]]])
    used, corners = np.unique(piece.faces[on[bound]], return_inverse=True)
    corners = corners.reshape(-1, 3)
    cloth = piece.cloth[on[bound]]
    few = Samples(at.face[bound], at.bary[bound], at.area[bound])
    body_used, body_faces = np.unique(body.mesh.faces[few.face], return_inverse=True)
    body_faces = body_faces.reshape(-1, 3)
    near = Samples(np.arange(len(bound)), few.bary, few.area)
    worst, pose = 0.0, 0
    for first in range(0, len(matrices), POSES_AT_ONCE):
        part = matrices[first:first + POSES_AT_ONCE]
        skinned = skin(part, body.mesh.joints[body_used], body.mesh.weights[body_used], body.mesh.positions[body_used])
        points = on_faces(skinned, body_faces, near)
        triangles = skin(part, piece.joints[used], piece.weights[used], piece.positions[used])[:, corners]
        counted = np.ones((len(part), len(bound)), bool)
        counted[1 if first == 0 else 0:, cloth] = False
        share = shows_through(points, triangles, side, few.area, counted)
        if share.max() > worst:
            worst, pose = float(share.max()), first + int(share.argmax())
    return worst, pose, under


# the places where two pieces meet ---------------------------------------------------------------

def junctions(body: Body, prepared: Prepared) -> dict[tuple[str, str], list[Chain]]:
    """For each pair of slots that meet on the body, the chains to search for a gap. The other slots do not meet:
    a back piece lies over the others (see loose_at_shoulders) and the wisp floats."""
    joint = {name: i for i, name in enumerate(body.joints)}
    at = {name: body.rest[i, :3, 3] for name, i in joint.items()}
    region = body.region[prepared.at.face]

    def along(name: str, stops: list[np.ndarray], carriers: tuple[str, ...], chosen: np.ndarray) -> Chain:
        return chain(name, np.array(stops), tuple(joint[c] for c in carriers), prepared.points,
                     np.flatnonzero(chosen))

    top = np.array([0.0, max(body.mesh.positions[:, 1].max(), at["head"][1] + .1), 0.0])
    found = {
        ("head", "body"): [along("neck", [top, at["head"], at["neck"], at["spine2"]], ("head", "neck", "spine2"),
                                 np.isin(region, ["scalp", "neck", "chest"]))],
        ("body", "legs"): [along("waist", [at["spine2"], at["spine1"], at["pelvis"], at["pelvis"] - [0, .3, 0]],
                                 ("spine2", "spine1", "pelvis"), np.isin(region, ["chest", "belly", "hips"]))],
        ("body", "hands"): [], ("legs", "feet"): [],
    }
    for side, arm, leg in (("l", ARM_L, LEG_L), ("r", ARM_R, LEG_R)):
        names = tuple(f"{n}-{side}" for n in ("upperarm", "forearm", "hand"))
        found["body", "hands"].append(along(f"wrist-{side}", [at[n] for n in names] + [at[f"fingers-{side}"]], names,
                                            prepared.limb == arm))
        names = tuple(f"{n}-{side}" for n in ("thigh", "shin", "foot"))
        found["legs", "feet"].append(along(f"ankle-{side}", [at[n] for n in names] + [at[f"toe-{side}"]], names,
                                           prepared.limb == leg))
    return found


def slot_of(name: str) -> str:
    return name.split(".")[1]


def worn_pairs() -> list[tuple[int, int]]:
    """The pairs of worn items of two different slots, as places in WORN_IDS."""
    pairs = [(i, j) for i in range(len(WORN_IDS)) for j in range(i + 1, len(WORN_IDS))
             if slot_of(WORN_IDS[i]) != slot_of(WORN_IDS[j])]
    assert len(pairs) == PAIR_COUNT, f"{PAIR_COUNT} pairs of two slots expected, {len(pairs)} made"
    return pairs


def loose_at_shoulders(back: np.ndarray, under: np.ndarray) -> float:
    """The smallest distance between the two sets of points (N,3)."""
    if not len(back) or not len(under):
        return math.inf
    closest = math.inf
    square = np.sum(under ** 2, axis=1)
    for first in range(0, len(back), 256):
        part = back[first:first + 256]
        d = np.sum(part ** 2, axis=1)[:, None] + square[None] - 2 * part @ under.T
        closest = min(closest, float(d.min()))
    return math.sqrt(max(closest, 0.0))


# the made-up shapes ---------------------------------------------------------------------------

def tube(radius, low: float = 0.0, high: float = 1.0, around: int = 24, rows: int = 20):
    """An open upright tube; `radius` is a number or a function of the height."""
    y = np.linspace(low, high, rows + 1)
    r = np.array([radius(v) if callable(radius) else radius for v in y], float)
    angle = np.linspace(0, 2 * math.pi, around, endpoint=False)
    positions = np.stack([r[:, None] * np.cos(angle), np.repeat(y[:, None], around, 1), r[:, None] * np.sin(angle)],
                         axis=2).reshape(-1, 3)
    faces = []
    for i in range(rows):
        for j in range(around):
            a, b = i * around + j, i * around + (j + 1) % around
            faces += [(a, a + around, b), (b, a + around, b + around)]
    return positions, np.array(faces)


def _rays(mesh, spacing):
    positions, faces = mesh
    at = sample(positions, faces, spacing)
    points = on_faces(positions, faces, at)
    normals = unit(points * [1.0, 0.0, 1.0])
    return at, points, normals


def _on(body_rays, mesh):
    at, points, normals = body_rays
    positions, faces = mesh
    limbs = np.zeros(len(points), int)
    return heights(points, normals, limbs, positions[faces], np.zeros(len(faces), int))


def self_check() -> None:
    """Every measure accepts a good made-up shape and refuses a bad one."""
    at, points, normals = body = _rays(tube(.10), SPACING)
    assert abs(at.area.sum() - 2 * math.pi * .10) < .01, "the samples do not stand for the surface"

    # R098: a sleeve around a limb, then the limb made wider than the sleeve
    sleeve = tube(.13)
    height, on = _on(body, sleeve)
    assert np.isfinite(height).all() and abs(np.median(height) - .03) < .003, "the sleeve is not found over the limb"
    corners = sleeve[0][sleeve[1]][on]
    side = outward_side(normals, corners)
    counted = np.ones((1, len(points)), bool)
    good = shows_through(points[None], corners[None], side, at.area, counted)[0]
    wider = points + normals * .06
    bad = shows_through(wider[None], corners[None], side, at.area, counted)[0]
    assert good == 0, f"a limb inside its sleeve shows through on {good:.1%}"
    assert bad > .9, f"a limb 2 px wider than its sleeve shows through on only {bad:.1%}"
    sunk, on_sunk = _on(body, tube(.06))
    assert np.isfinite(sunk).all() and np.median(sunk) < -OUT_LIMIT, "a sleeve under the skin is not found"

    # R099: two pieces along a limb that meet, then leave a stretch of it bare
    line = np.array([[0.0, 1.0, 0.0], [0.0, 0.0, 0.0]])
    fine = _rays(tube(.10, rows=40), GAP_SPACING)
    limb = chain("limb", line, (0,), fine[1], np.arange(len(fine[1])))
    carried = np.eye(3)[None]

    def gap(low_top, high_bottom):
        lower = np.isfinite(_on(fine, tube(.12, 0.0, low_top))[0])
        upper = np.isfinite(_on(fine, tube(.12, high_bottom, 1.0))[0])
        return widest_gap(limb, lower, upper, fine[2], carried)

    small, large = gap(.50, .52), gap(.40, .60)
    assert small <= GAP_LIMIT_PX, f"pieces under 1 px apart have a gap of {small:.1f} px"
    assert large > GAP_LIMIT_PX, f"pieces 8 px apart have a gap of only {large:.1f} px"
    assert gap(.60, .40) == 0, "overlapping pieces have a gap"

    # R100: one piece worn over another, then one that goes through it
    faces = tube(.10)[1]
    welded = welded_faces(tube(.10)[0], faces)
    inner = _on(body, tube(.12))[0]
    layered = crossing_area(inner, _on(body, tube(.16))[0], at, welded)
    through = crossing_area(inner, _on(body, tube(lambda y: .08 + .10 * y))[0], at, welded)
    assert layered == 0, f"one piece over another crosses it on {layered:.3f}"
    assert through > AREA_SHARE * at.area.sum(), f"a piece that goes through another crosses it on only {through:.3f}"

    # R099, a back piece: one that rests on what is under it, then one that floats 4 px off
    under = tube(.12)[0]
    resting, floating = tube(.14)[0], tube(.22)[0]
    assert loose_at_shoulders(resting, under) <= ATTACH_LIMIT, "a cloak that rests on a piece counts as loose"
    assert loose_at_shoulders(floating, under) > ATTACH_LIMIT, "a cloak 4 px off counts as resting"

    # the shipped clips lie in a folder per rig
    with tempfile.TemporaryDirectory(prefix="clips-self-") as temp:
        shipped = Path(temp) / "human" / "idle.glb"
        shipped.parent.mkdir()
        shipped.write_bytes(b"")
        assert clip_files(Path(temp)) == [shipped], "a clip in a folder of the clips folder is not found"


# the shipped files ----------------------------------------------------------------------------

def report(problems: list[str]) -> None:
    more = [f"... and {len(problems) - MAX_LINES} more"] if len(problems) > MAX_LINES else []
    assert not problems, "\n" + "\n".join(problems[:MAX_LINES] + more)


def empty_pieces(requirement: str, pieces) -> list[str]:
    """A piece without a triangle, rigid or cloth, gives nothing to judge and must not pass for that."""
    return [f"{requirement}: {p.name} has no triangle to judge, rigid or cloth" for p in pieces if not len(p.faces)]


def clip_files(folder: Path) -> list[Path]:
    """Every shipped clip below `folder`."""
    return sorted(folder.rglob("*.glb"))


def require_files(requirement: str, clips: bool) -> None:
    """Fails with the count of what is missing, before any contract is called."""
    found = [i for i in WORN_IDS if (EQUIPMENT / f"{i}.glb").is_file() and (EQUIPMENT / f"{i}.json").is_file()]
    problems = []
    if len(found) != 27:
        missing = next(i for i in WORN_IDS if i not in found)
        problems.append(f"{requirement}: 27 worn models expected, {len(found)} found in {EQUIPMENT} "
                        f"(first missing: {missing}.glb with {missing}.json)")
    if not BODY.is_file():
        problems.append(f"{requirement}: the body is missing: {BODY}")
    if clips and not clip_files(CLIPS):
        problems.append(f"{requirement}: at least one clip expected, 0 found in {CLIPS}")
    report(problems)


class Piece(NamedTuple):
    name: str
    positions: np.ndarray
    normals: np.ndarray
    faces: np.ndarray
    joints: np.ndarray  # (V,4)
    weights: np.ndarray  # (V,4)
    limb: np.ndarray  # per face
    cloth: np.ndarray  # per face
    hides: tuple[str, ...]


class Body(NamedTuple):
    mesh: Piece
    region: np.ndarray  # per face, "" where the file names none
    joints: tuple[str, ...]
    rest: np.ndarray


def make_piece(name: str, meshes, joint_names, cloth_names, hides=()) -> Piece:
    offsets = np.cumsum([0] + [len(m.positions) for m in meshes])
    positions = np.concatenate([m.positions for m in meshes]).astype(float)
    normals = np.concatenate([m.normals for m in meshes]).astype(float)
    faces = np.concatenate([m.faces + o for m, o in zip(meshes, offsets)]).astype(int)
    assert all(m.weights is not None for m in meshes), f"{name}: a worn mesh without weights"
    joints = np.concatenate([m.weights.joints for m in meshes]).astype(int)
    weights = np.concatenate([m.weights.weights for m in meshes]).astype(float)
    total = np.zeros((len(positions), len(joint_names)))
    np.add.at(total, (np.arange(len(positions))[:, None], joints), weights)
    per_face = total[faces].mean(axis=1)
    limbs = np.array([limb_of(j) for j in joint_names])
    hanging = np.array([j in cloth_names for j in joint_names])
    return Piece(name, positions, normals, faces, joints, weights, limbs[per_face.argmax(axis=1)],
                 per_face[:, hanging].sum(axis=1) > CLOTH_SHARE, tuple(hides))


def load() -> tuple[Body, list[Piece]]:
    """The body and the 27 pieces, read through the ArtKit contract."""
    from contracts import artkit
    rig = artkit.load_rig()
    cloth = set(rig.cloth)

    def read(path: Path):
        asset = artkit.read_asset(path.read_bytes())
        return [asset.mesh] + ([asset.second] if asset.second is not None else [])

    body_meshes = read(BODY)
    mesh = make_piece("human", body_meshes, rig.joints, cloth)
    region = np.full(len(mesh.faces), "", dtype=object)
    for name, first, end in body_meshes[0].parts:
        region[first:end] = name
    pieces = []
    for item in WORN_IDS:
        manifest = json.loads((EQUIPMENT / f"{item}.json").read_text(encoding="utf-8"))
        pieces.append(make_piece(item, read(EQUIPMENT / f"{item}.glb"), rig.joints, cloth, manifest.get("hides", [])))
    return Body(mesh, region, tuple(rig.joints), np.asarray(rig.rest, float)), pieces


def skin_matrices(joints: np.ndarray, rest: np.ndarray) -> np.ndarray:
    """(P,J,3,4) from posed joints (P,J,4,4) of the rest pose's space."""
    return (joints @ np.linalg.inv(rest))[:, :, :3, :]


def skin(matrices: np.ndarray, joints: np.ndarray, weights: np.ndarray, values: np.ndarray,
         direction: bool = False) -> np.ndarray:
    """(P,V,3): the vertices in every pose; `direction` turns them without moving them."""
    out = np.zeros((len(matrices), len(values), 3))
    for k in range(joints.shape[1]):
        m = matrices[:, joints[:, k]]
        moved = np.einsum("pvij,vj->pvi", m[..., :3], values, optimize=True)
        if not direction:
            moved += m[..., 3]
        out += moved * weights[None, :, k, None]
    return out


def clip_poses() -> list[tuple[str, np.ndarray]]:
    """Every key of every shipped clip: its name with the time, and the joints."""
    from contracts import artkit, clip_player
    known = set(clip_player.clip_names())
    poses = []
    for path in clip_files(CLIPS):
        name = path.stem
        assert name in known, f"R098: the shipped clip {name} is not one of clip_player.clip_names()"
        clip = artkit.read_clip(path.read_bytes())
        for seconds in np.asarray(clip.times, float):
            if clip.meta["layer"] == "body":
                pose = clip_player.pose_at(name, float(seconds))
            else:
                pose = clip_player.pose_at("idle", 0.0, upper=name, upper_seconds=float(seconds))
            poses.append((f"{name} at {seconds:.3f} s", pose.joints))
    return poses


def quick_poses() -> list[tuple[str, np.ndarray]]:
    from contracts import clip_player
    poses = [(name, pose.joints) for name, pose in clip_player.fit_poses("quick")]
    assert poses, "clip_player.fit_poses(\"quick\") gave no pose"
    return poses


def pool_map(worker, shared, items):
    """worker(shared, item) for every item, on min(8, cpu) processes, results in the order of the items."""
    with ProcessPoolExecutor(max_workers=min(8, os.cpu_count() or 1), initializer=_share,
                             initargs=(shared,)) as pool:
        return list(pool.map(_call, [(worker, item) for item in items]))


_SHARED = None


def _share(shared) -> None:
    global _SHARED
    _SHARED = shared


def _call(job):
    worker, item = job
    return worker(_SHARED, item)


def posed_surface(piece: Piece, matrices: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """(P,V,3) positions and normals of a mesh in every pose."""
    return (skin(matrices, piece.joints, piece.weights, piece.positions),
            unit(skin(matrices, piece.joints, piece.weights, piece.normals, direction=True)))


def posed_body(body: Body, at: Samples, matrices: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """(P,N,3) the body's samples and their normals in every pose."""
    positions, normals = posed_surface(body.mesh, matrices)
    return on_faces(positions, body.mesh.faces, at), unit(on_faces(normals, body.mesh.faces, at))
