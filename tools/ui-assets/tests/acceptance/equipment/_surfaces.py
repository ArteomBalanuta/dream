"""Measures of the surfaces and outlines of the worn models, with numpy only.

Rig units everywhere: +Y up, +Z forward, +X the figure's left. One unit is 40 px at 1440 x 1024 and 18 m
(contracts/picture_tool.md), so 1 px is 0.025 units. The contracts are used to read a GLB, nothing else.
"""
import sys
from pathlib import Path
from types import SimpleNamespace
from typing import NamedTuple

import numpy as np

TOOLS = Path(__file__).resolve().parents[3]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import artkit  # noqa: E402

ANIMATIONS = TOOLS.parents[1] / "dream" / "animations"
EQUIPMENT = ANIMATIONS / "equipment"
BODY = ANIMATIONS / "players" / "human.glb"

PIXEL = 0.025
MAX_LINES = 20

# The 27 worn models, by slot (plan: "Literals several units need").
WORN = {
    "Head": ["worn.head." + n for n in ("leather-cap", "iron-helm", "greathelm", "sorcerer-crown")],
    "Body": ["worn.body." + n for n in ("leather-vest", "chain-hauberk", "plate-cuirass", "sorcerer-regalia")],
    "Hands": ["worn.hands." + n for n in ("leather-gloves", "iron-gauntlets", "plate-gauntlets", "sorcerer-gauntlets")],
    "Legs": ["worn.legs." + n for n in ("leather-leggings", "chain-chausses", "plated-leggings", "plate-greaves",
                                        "sorcerer-greaves")],
    "Feet": ["worn.feet." + n for n in ("leather-boots", "iron-boots", "plate-sabatons", "sorcerer-sabatons")],
    "Back": ["worn.back." + n for n in ("travel-cloak", "hooded-cloak", "grave-mantle", "sorcerer-mantle",
                                        "gossamer-wings")],
    "Companion": ["worn.companion.ember-wisp"],
}
WORN_IDS = [i for ids in WORN.values() for i in ids]

# model.triangles of contracts/item_manifest.json.
TRIANGLES = {"Head": (300, 2000), "Body": (300, 4500), "Hands": (300, 2400), "Legs": (300, 2200),
             "Feet": (300, 1900), "Back": (300, 1800), "Companion": (300, 600)}


class Mesh(NamedTuple):
    points: np.ndarray   # (V,3), welded
    faces: np.ndarray    # (F,3), counter-clockwise from outside, none degenerate
    part: np.ndarray     # (F,), the chart of each face; 0 where the file names none


# ---- reading ----------------------------------------------------------------------------------

def weld(positions, faces, part=None, tolerance=1e-4) -> Mesh:
    """Vertices in the same place become one (writers round to 1e-5 units); faces without area go."""
    positions = np.asarray(positions, float)
    faces = np.asarray(faces, np.int64)
    part = np.zeros(len(faces), np.int64) if part is None else np.asarray(part)
    _, first, inverse = np.unique(np.round(positions / tolerance).astype(np.int64), axis=0,
                                  return_index=True, return_inverse=True)
    points, faces = positions[first], inverse.reshape(-1)[faces]
    a, b, c = points[faces[:, 0]], points[faces[:, 1]], points[faces[:, 2]]
    keep = np.linalg.norm(np.cross(b - a, c - a), axis=1) > 1e-10
    return Mesh(points, faces[keep], part[keep])


def require(requirement, ids, body=False):
    """Fails by an assertion that names every missing model, before any contract is called."""
    missing = [i for i in ids if not (EQUIPMENT / f"{i}.glb").is_file()]
    problems = []
    if missing:
        problems.append(f"{len(ids)} worn models expected, {len(ids) - len(missing)} found in {EQUIPMENT}; "
                        f"first missing: {missing[0]}.glb")
    if body and not BODY.is_file():
        problems.append(f"the body is missing: {BODY}")
    assert not problems, f"{requirement}: " + "; ".join(problems)


def joined(asset) -> Mesh:
    """Everything an asset draws, as one welded mesh."""
    meshes = [asset.mesh] + ([asset.second] if asset.second is not None else [])
    faces, parts, vertices, charts = [], [], 0, 0
    for mesh in meshes:
        part = np.zeros(len(mesh.faces), np.int64)
        for number, (_, first, end) in enumerate(mesh.parts):
            part[first:end] = number
        faces.append(np.asarray(mesh.faces) + vertices)
        parts.append(part + charts)
        vertices += len(mesh.positions)
        charts += max(len(mesh.parts), 1)
    return weld(np.concatenate([m.positions for m in meshes]), np.concatenate(faces), np.concatenate(parts))


def read(path: Path) -> Mesh:
    return joined(artkit.read_asset(path.read_bytes()))


def model(visual_id) -> Mesh:
    return read(EQUIPMENT / f"{visual_id}.glb")


def body() -> Mesh:
    return read(BODY)


def report(requirement, problems):
    assert not problems, "\n".join([f"{requirement}: {len(problems)} problem(s)"] + problems[:MAX_LINES])


# ---- basics -----------------------------------------------------------------------------------

def corners(mesh):
    return mesh.points[mesh.faces[:, 0]], mesh.points[mesh.faces[:, 1]], mesh.points[mesh.faces[:, 2]]


def normals_and_areas(mesh):
    a, b, c = corners(mesh)
    cross = np.cross(b - a, c - a)
    length = np.linalg.norm(cross, axis=1)
    return cross / length[:, None], length / 2


def edges(faces):
    """Every edge once, with how many faces use it and the first two of them."""
    pairs = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=1)
    face = np.tile(np.arange(len(faces)), 3)
    unique, inverse, count = np.unique(pairs, axis=0, return_inverse=True, return_counts=True)
    order = np.argsort(inverse.reshape(-1), kind="stable")
    start = np.concatenate([[0], np.cumsum(count)[:-1]])
    first = face[order][start]
    second = face[order][start + np.minimum(1, count - 1)]
    return unique, count, first, second


def pieces(mesh):
    """The connected pieces, each as a Mesh."""
    label = np.arange(len(mesh.points))
    while True:
        low = label[mesh.faces].min(axis=1)
        new = label.copy()
        for k in range(3):
            np.minimum.at(new, mesh.faces[:, k], low)
        new = new[new]
        if np.array_equal(new, label):
            break
        label = new
    of_face = label[mesh.faces[:, 0]]
    return [Mesh(mesh.points, mesh.faces[of_face == v], mesh.part[of_face == v]) for v in np.unique(of_face)]


def samples(mesh, n):
    """n*n points spread over each face, each with its share of the area and its face's normal."""
    weights = []
    for i in range(n):
        for j in range(n - i):
            weights.append(((i + 1 / 3) / n, (j + 1 / 3) / n))
            if j < n - i - 1:
                weights.append(((i + 2 / 3) / n, (j + 2 / 3) / n))
    u, v = np.array(weights).T
    a, b, c = corners(mesh)
    points = a[:, None] + u[None, :, None] * (b - a)[:, None] + v[None, :, None] * (c - a)[:, None]
    normals, areas = normals_and_areas(mesh)
    count = len(u)
    return points.reshape(-1, 3), np.repeat(areas / count, count), np.repeat(normals, count, axis=0)


# ---- R080: how many ways the faces look -------------------------------------------------------

def face_directions(mesh, degrees=10.0):
    """The number of face directions that lie more than `degrees` from one another."""
    normals, _ = normals_and_areas(mesh)
    limit = np.cos(np.radians(degrees))
    kept = np.empty((0, 3))
    for n in np.unique(np.round(normals, 3), axis=0):
        if not len(kept) or (kept @ n).max() / np.linalg.norm(n) < limit:
            kept = np.vstack([kept, n / np.linalg.norm(n)])
    return len(kept)


# ---- R081: smooth and close to the body -------------------------------------------------------

def gentle_edge_share(mesh, degrees=40.0):
    """Of the edges between two faces of one part, the share that bends by less than `degrees`."""
    normals, _ = normals_and_areas(mesh)
    _, count, first, second = edges(mesh.faces)
    inner = (count == 2) & (mesh.part[first] == mesh.part[second])
    if not inner.any():
        return 0.0
    cos = np.einsum("ij,ij->i", normals[first[inner]], normals[second[inner]])
    return float((cos > np.cos(np.radians(degrees))).mean())


def distance_to(points, surface):
    """For each point the distance to the nearest place of the surface."""
    points = np.asarray(points, float)
    a, b, c = corners(surface)
    normal, _ = normals_and_areas(surface)
    centre = (a + b + c) / 3
    radius = np.max([np.linalg.norm(v - centre, axis=1) for v in (a, b, c)], axis=0)
    order = np.lexsort(np.floor(points / 0.08).astype(int).T)
    out = np.empty(len(points))
    for at in range(0, len(order), 128):
        pick = order[at:at + 128]
        chosen = points[pick]
        middle = (chosen.min(axis=0) + chosen.max(axis=0)) / 2
        spread = np.linalg.norm(chosen - middle, axis=1).max()
        # no point of the group is farther than `bound` from the surface, so a face that stays beyond it is left out
        bound = np.linalg.norm(a - middle, axis=1).min() + spread
        near = np.linalg.norm(centre - middle, axis=1) - radius - spread <= bound
        out[pick] = _distance(chosen, a[near], b[near], c[near], normal[near])
    return out


def _distance(points, a, b, c, normal):
    """For each point the distance to the nearest of the faces."""
    p = points[:, None]
    # inside the prism over the face: the height above its plane; else the nearest of its three sides
    height = np.einsum("pfk,fk->pf", p - a[None], normal)
    foot = p - height[..., None] * normal[None]
    inside_prism = np.ones(height.shape, bool)
    side = np.full(height.shape, np.inf)
    for start, end in ((a, b), (b, c), (c, a)):
        edge = end - start
        inside_prism &= np.einsum("pfk,fk->pf", np.cross(edge[None], foot - start[None]), normal) >= 0
        t = np.clip(np.einsum("pfk,fk->pf", p - start[None], edge) / np.einsum("fk,fk->f", edge, edge), 0, 1)
        side = np.minimum(side, np.linalg.norm(p - start[None] - t[..., None] * edge[None], axis=2))
    return np.where(inside_prism, np.abs(height), side).min(axis=1)


def median_distance(mesh, surface):
    """Half of the mesh's area lies nearer to the surface than this."""
    points, areas, _ = samples(mesh, 1)
    distance = distance_to(points, surface)
    order = np.argsort(distance)
    total = np.cumsum(areas[order])
    return float(distance[order][np.searchsorted(total, total[-1] / 2)])


def inside(points, surface):
    """Whether the first thing a ray upwards meets is the far side of the surface."""
    a, b, c = corners(surface)
    normal, _ = normals_and_areas(surface)
    direction = np.array([1e-4, 1.0, 2e-4])
    direction /= np.linalg.norm(direction)
    out = []
    for p in points:
        t = _ray(p[None], direction[None], a, b, c)[0]
        nearest = int(np.argmin(t))
        out.append(bool(np.isfinite(t[nearest]) and normal[nearest] @ direction > 0))
    return np.array(out)


def _ray(origins, directions, a, b, c):
    """(R,F) distance along each ray to each face; inf where it misses or lies behind."""
    e1, e2 = b - a, c - a
    p = np.cross(directions[:, None], e2[None])
    det = np.einsum("rfk,fk->rf", p, e1)
    safe = np.where(np.abs(det) < 1e-12, np.inf, det)
    s = origins[:, None] - a[None]
    u = np.einsum("rfk,rfk->rf", s, p) / safe
    q = np.cross(s, e1[None])
    v = np.einsum("rfk,rk->rf", q, directions) / safe
    t = np.einsum("rfk,fk->rf", q, e2) / safe
    hit = (np.abs(det) >= 1e-12) & (u >= -1e-9) & (v >= -1e-9) & (u + v <= 1 + 1e-9) & (t >= -1e-9)
    return np.where(hit, t, np.inf)


# ---- R082: closed, and thick where it ends ----------------------------------------------------

def open_edges(mesh):
    _, count, _, _ = edges(mesh.faces)
    return int((count == 1).sum())


def folded_edges(mesh, degrees=150.0):
    """Edges where the surface turns back on itself: two sides that meet with nothing between them."""
    normals, _ = normals_and_areas(mesh)
    _, count, first, second = edges(mesh.faces)
    two = count == 2
    cos = np.einsum("ij,ij->i", normals[first[two]], normals[second[two]])
    return int((cos < np.cos(np.radians(degrees))).sum())


def thin_share(mesh, thickness):
    """The share of the surface from which a ray inwards leaves the same piece again within `thickness`."""
    thin_area = total = 0.0
    for piece in pieces(mesh):
        points, areas, normals = samples(piece, 2)
        a, b, c = corners(piece)
        face_normals, _ = normals_and_areas(piece)
        low = np.minimum(np.minimum(a, b), c) - thickness
        high = np.maximum(np.maximum(a, b), c) + thickness
        cell = np.floor(points / 0.08).astype(int)
        order = np.lexsort(cell.T)
        for at in range(0, len(order), 256):
            pick = order[at:at + 256]
            p, n = points[pick], normals[pick]
            near = np.all((high >= p.min(axis=0)) & (low <= p.max(axis=0)), axis=1)
            t = _ray(p, -n, a[near], b[near], c[near])
            leaving = -n @ face_normals[near].T > 1e-6
            thin = ((t < thickness - 1e-9) & leaving).any(axis=1)
            thin_area += areas[pick][thin].sum()
        total += areas.sum()
    return float(thin_area / total) if total else 1.0


# ---- R087: does a piece read as a plain solid -------------------------------------------------

def _frames(piece):
    """Frames to try: along the piece's spread, and along the two ways most of its area looks."""
    points, areas, _ = samples(piece, 2)
    mean = (points * areas[:, None]).sum(axis=0) / areas.sum()
    _, spread = np.linalg.eigh(((points - mean) * areas[:, None]).T @ (points - mean))
    frames = [spread.T, np.eye(3)]
    normals, face_areas = normals_and_areas(piece)
    keys, inverse = np.unique(np.round(normals, 3), axis=0, return_inverse=True)
    weight = np.bincount(inverse.reshape(-1), face_areas)
    keys = keys[np.argsort(-weight, kind="stable")]
    keys /= np.linalg.norm(keys, axis=1)[:, None]
    for first in keys[:3]:
        square = keys[np.abs(keys @ first) < 0.2]
        if len(square):
            second = square[0] - first * (square[0] @ first)
            second /= np.linalg.norm(second)
            frames.append(np.array([first, second, np.cross(first, second)]))
    return frames


def _to_box(offset, half):
    """Distance from points, given from the middle of a box, to its surface."""
    q = np.abs(offset) - half
    outside = np.linalg.norm(np.maximum(q, 0), axis=1)
    return np.where(outside > 0, outside, -q.max(axis=1))


def plain_solid_share(piece, tolerance):
    """The largest share of the piece's surface within `tolerance` of one box (a slab is a flat one), one
    cylinder or one ring of square section; and which of them."""
    points, areas, _ = samples(piece, 3)
    used = piece.points[np.unique(piece.faces)]
    best, name = 0.0, "none"
    for frame in _frames(piece):
        p, v = points @ frame.T, used @ frame.T
        low, high = v.min(axis=0), v.max(axis=0)
        middle, half = (low + high) / 2, (high - low) / 2
        tries = [("box", _to_box(p - middle, half))]
        for axis in range(3):
            across = [k for k in range(3) if k != axis]
            radius = np.linalg.norm(p[:, across] - middle[across], axis=1)
            outer = np.linalg.norm(v[:, across] - middle[across], axis=1)
            height = p[:, axis] - middle[axis]
            solid = np.stack([radius, height], axis=1)
            q = np.abs(solid) - [outer.max(), half[axis]]
            outside = np.linalg.norm(np.maximum(q, 0), axis=1)
            tries.append(("cylinder", np.where(outside > 0, outside, -q.max(axis=1))))
            inner = outer[outer > tolerance]
            if len(inner):
                centre = np.array([(outer.max() + inner.min()) / 2, 0.0])
                tries.append(("ring", _to_box(solid - centre, [(outer.max() - inner.min()) / 2, half[axis]])))
        for what, distance in tries:
            share = float(areas[distance <= tolerance].sum() / areas.sum())
            if share > best:
                best, name = share, what
    return best, name


def size_across(piece):
    """The two longest sides of the piece's tightest of the tried boxes, longest first."""
    used = piece.points[np.unique(piece.faces)]
    boxes = [np.ptp(used @ frame.T, axis=0) for frame in _frames(piece)]
    side = np.sort(min(boxes, key=np.prod))[::-1]
    return float(side[0]), float(side[1])


# ---- R088: the sole ---------------------------------------------------------------------------

def _cut(mesh, faces, coordinate, at):
    """Where the edges of the faces cross coordinate == at."""
    pairs = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    a, b = coordinate[pairs[:, 0]], coordinate[pairs[:, 1]]
    cross = (a - at) * (b - at) <= 0
    cross &= a != b
    t = ((at - a[cross]) / (b[cross] - a[cross]))[:, None]
    return mesh.points[pairs[cross, 0]] * (1 - t) + mesh.points[pairs[cross, 1]] * t


class Sole(NamedTuple):
    waist_to_ball: float   # the narrowest width under the middle of the foot over the widest under its ball
    arch: float            # how far the inner side of the middle stands above the ball


def sole(mesh, side, forward=(0.017, 0.16)):
    """One foot's sole, `side` +1 for the left (x > 0), -1 for the right. `forward` is the way from the foot
    joint to the toe joint in x and z (contracts/human_rig.json); it is mirrored with the side."""
    ahead = np.array([side * forward[0], 0.0, forward[1]])
    ahead /= np.linalg.norm(ahead)
    across = np.array([ahead[2], 0.0, -ahead[0]])
    normals, _ = normals_and_areas(mesh)
    centre_x = mesh.points[mesh.faces][:, :, 0].mean(axis=1)
    height = mesh.points[mesh.faces][:, :, 1].min(axis=1)
    # the underside: faces that look down, on this side, no higher than the ankle joint allows a sole to be
    under = mesh.faces[(normals[:, 1] < -0.3) & (centre_x * side > 0) & (height < 0.12)]
    if not len(under):
        return None
    along = mesh.points @ ahead
    heel, toe = along[under].min(), along[under].max()

    def section(share):
        return _cut(mesh, under, along, heel + share * (toe - heel))

    def width(share):
        cut = section(share)
        return float(np.ptp(cut @ across)) if len(cut) else 0.0

    ball_at = max(np.linspace(0.6, 0.8, 9), key=width)
    ball = width(ball_at)
    waist = min(width(s) for s in np.linspace(0.3, 0.55, 11))
    ground = section(ball_at)[:, 1].min()
    arch = 0.0
    for share in np.linspace(0.32, 0.5, 7):
        cut = section(share)
        if len(cut):
            inward = -side * cut[:, 0]
            inner = cut[inward >= inward.min() + 0.85 * np.ptp(inward)]
            arch = max(arch, float(inner[:, 1].min() - ground))
    return Sole(waist / ball if ball else 1.0, arch)


# ---- R091, R092: seen from the front and the side ---------------------------------------------

def depth_map(mesh, xs, ys, view="front"):
    """(len(ys), len(xs)) the depth of the nearest surface seen at each grid point, -inf where none. "front"
    looks along -Z and measures z; "side" looks along -X and measures x."""
    across, depth = (0, 2) if view == "front" else (2, 0)
    out = np.full((len(ys), len(xs)), -np.inf)
    for tri in mesh.points[mesh.faces]:
        px, py, pz = tri[:, across], tri[:, 1], tri[:, depth]
        i0, i1 = np.searchsorted(xs, px.min()), np.searchsorted(xs, px.max(), side="right")
        j0, j1 = np.searchsorted(ys, py.min()), np.searchsorted(ys, py.max(), side="right")
        det = (py[1] - py[2]) * (px[0] - px[2]) + (px[2] - px[1]) * (py[0] - py[2])
        if i0 == i1 or j0 == j1 or abs(det) < 1e-12:
            continue
        gx, gy = np.meshgrid(xs[i0:i1], ys[j0:j1])
        u = ((py[1] - py[2]) * (gx - px[2]) + (px[2] - px[1]) * (gy - py[2])) / det
        v = ((py[2] - py[0]) * (gx - px[2]) + (px[0] - px[2]) * (gy - py[2])) / det
        w = 1 - u - v
        z = np.where((u >= -1e-9) & (v >= -1e-9) & (w >= -1e-9), u * pz[0] + v * pz[1] + w * pz[2], -np.inf)
        out[j0:j1, i0:i1] = np.maximum(out[j0:j1, i0:i1], z)
    return out


def overlap(first, second, view):
    """Shared over joint area of two outlines, both where they sit on the figure, at 4 x real size."""
    across = 0 if view == "front" else 2
    both = np.concatenate([first.points[np.unique(first.faces)], second.points[np.unique(second.faces)]])
    step = PIXEL / 4
    xs = np.arange(both[:, across].min(), both[:, across].max() + step, step)
    ys = np.arange(both[:, 1].min(), both[:, 1].max() + step, step)
    a = np.isfinite(depth_map(first, xs, ys, view))
    b = np.isfinite(depth_map(second, xs, ys, view))
    return float((a & b).sum() / max(1, (a | b).sum()))


def face_opening(helm, head, xs, ys):
    """Of the rays from the front that meet the head, the share that meets it before the helm."""
    skin = depth_map(head, xs, ys)
    metal = depth_map(helm, xs, ys)
    face = np.isfinite(skin)
    return float((metal[face] < skin[face]).mean()) if face.any() else 0.0


def steps_across(helm, xs, ys, step):
    """How many columns of the grid meet a jump of at least `step` in the helm's depth between two neighbouring
    grid points, or how many rows do, whichever is more, as a share of the grid. A visor's edge is such a jump."""
    seen = depth_map(helm, xs, ys)
    with np.errstate(invalid="ignore"):
        rows = np.abs(np.diff(seen, axis=0))
        columns = np.abs(np.diff(seen, axis=1))
    by_column = (np.where(np.isfinite(rows), rows, 0) >= step).any(axis=0).mean()
    by_row = (np.where(np.isfinite(columns), columns, 0) >= step).any(axis=1).mean()
    return float(max(by_column, by_row))


# ---- made-up shapes, and the check of every measure -------------------------------------------

def lathe(profile, sides=32) -> Mesh:
    """A closed (radius, height) loop turned about +Y; faces look outwards."""
    profile = np.asarray(profile, float)
    angle = np.arange(sides) * 2 * np.pi / sides + np.pi / sides
    rings = np.stack([profile[:, None, 0] * np.cos(angle), np.repeat(profile[:, None, 1], sides, 1),
                      profile[:, None, 0] * np.sin(angle)], axis=2)
    n = len(profile)
    faces = []
    for i in range(n):
        for j in range(sides):
            a, b = i * sides + j, i * sides + (j + 1) % sides
            c, d = (i + 1) % n * sides + j, (i + 1) % n * sides + (j + 1) % sides
            faces += [(a, b, d), (a, d, c)]
    mesh = weld(rings.reshape(-1, 3), np.array(faces))
    a, b, c = corners(mesh)
    if np.einsum("ij,ij->", a, np.cross(b, c)) < 0:
        mesh = Mesh(mesh.points, mesh.faces[:, ::-1], mesh.part)
    return mesh


def drum(radius=0.2, half=0.15, sides=16):
    return lathe([(0, -half), (radius, -half), (radius, half), (0, half)], sides)


def washer(inner=0.12, outer=0.2, half=0.03):
    return lathe([(inner, -half), (outer, -half), (outer, half), (inner, half)])


def dome(radius=0.2, thickness=0.02, open_to=85.0, rows=16):
    """A shell over a head, open below, with a flat rim of the shell's thickness."""
    angle = np.radians(np.linspace(0, open_to, rows))
    outer = np.stack([radius * np.sin(angle), radius * np.cos(angle)], axis=1)
    inner = outer[::-1] * (radius - thickness) / radius
    return lathe(np.concatenate([outer, inner]))


def lens(radius=0.2, thickness=0.03, rows=12):
    """A shell whose two sides meet at its rim: no thickness there."""
    r = np.linspace(0, radius, rows)
    bulge = 1 - (r / radius) ** 2
    top = np.stack([r, 0.1 * bulge + thickness * bulge], axis=1)
    bottom = np.stack([r, 0.1 * bulge], axis=1)[::-1][1:]
    return lathe(np.concatenate([top, bottom]))


def made_sole(side=1, waist=0.7, arch=0.03):
    """The underside of one foot, outline narrowed in the middle and lifted on the inner side."""
    zs, xs = np.linspace(-0.1, 0.2, 31), np.linspace(-1, 1, 9)
    points, faces = [], []
    for z in zs:
        s = (z + 0.1) / 0.3
        middle = np.exp(-((s - 0.42) / 0.12) ** 2)
        half = 0.07 * (1 - (1 - waist) * middle)
        for u in xs:
            inward = max(0.0, -u * side)
            points.append((side * 0.155 + side * 0.017 / 0.16 * z + u * half, arch * middle * inward, z))
    for i in range(len(zs) - 1):
        for j in range(len(xs) - 1):
            a, b, c, d = i * 9 + j, i * 9 + j + 1, (i + 1) * 9 + j, (i + 1) * 9 + j + 1
            faces += [(a, b, d), (a, d, c)]
    return weld(points, np.array(faces))


def _join(first, second) -> Mesh:
    return Mesh(np.concatenate([first.points, second.points]),
                np.concatenate([first.faces, second.faces + len(first.points)]),
                np.concatenate([first.part, second.part + first.part.max() + 1]))


def _plate(x, y, z, half_x, half_y) -> Mesh:
    points = [(x - half_x, y - half_y, z), (x + half_x, y - half_y, z), (x + half_x, y + half_y, z),
              (x - half_x, y + half_y, z)]
    return weld(points, np.array([(0, 1, 2), (0, 2, 3)]))


def self_check():
    """Every measure accepts a good made-up shape and refuses a bad one."""
    shell, box, slab = dome(), drum(sides=4), lathe([(0, -.01), (.3, -.01), (.3, .01), (0, .01)], 4)
    ball = lathe([(0.2 * np.sin(a), 0.2 * np.cos(a)) for a in np.linspace(0, np.pi, 16)])

    assert face_directions(ball) >= 40 > face_directions(drum(sides=8)), "face_directions"
    assert gentle_edge_share(shell) >= 0.8 > gentle_edge_share(box), "gentle_edge_share"

    near = lathe([(0.17 * np.sin(a), 0.17 * np.cos(a)) for a in np.linspace(0, np.pi, 16)])
    assert median_distance(shell, near) < 0.04 < median_distance(dome(radius=0.5), near), "median_distance"
    assert inside(np.zeros((1, 3)), ball)[0] and not inside(np.array([[0.5, 0.0, 0.0]]), ball)[0], "inside"

    holed = Mesh(shell.points, shell.faces[1:], shell.part[1:])
    assert open_edges(shell) == 0 < open_edges(holed), "open_edges"
    assert thin_share(shell, 0.0125) <= 0.02 < thin_share(dome(thickness=0.005), 0.0125), "thin_share"
    assert folded_edges(shell) == 0 < folded_edges(lens(thickness=0.004)), "folded_edges"

    def drawn(mesh, move=0.0):
        return SimpleNamespace(positions=mesh.points + (move, 0, 0), faces=mesh.faces,
                               parts=(("part", 0, len(mesh.faces)),))

    whole = joined(SimpleNamespace(mesh=drawn(shell), second=drawn(shell, 1.0)))
    assert open_edges(whole) == 0 and len(whole.faces) == 2 * len(shell.faces), "a closed second mesh is not measured"
    assert set(whole.part) == {0, 1}, "the parts of two meshes share a number"
    assert open_edges(joined(SimpleNamespace(mesh=drawn(shell), second=drawn(holed, 1.0)))) > 0, \
        "an open second mesh is accepted"
    assert len(joined(SimpleNamespace(mesh=drawn(shell), second=None)).faces) == len(shell.faces), "one mesh alone"

    assert plain_solid_share(shell, 0.01)[0] < 0.95, "a shell taken for a plain solid"
    for shape, what in ((box, "box"), (drum(), "drum"), (washer(), "washer"), (slab, "slab")):
        assert plain_solid_share(shape, 0.01)[0] >= 0.95, f"a {what} not taken for a plain solid"
    assert min(size_across(shell)) > 0.1 > min(size_across(drum(radius=0.02))), "size_across"

    good, flat = sole(made_sole(), 1), sole(made_sole(waist=1.0, arch=0.0), 1)
    assert good.waist_to_ball <= 0.88 < flat.waist_to_ball, "sole waist"
    assert good.arch >= 0.0125 > flat.arch, "sole arch"
    assert sole(made_sole(side=-1), -1).arch >= 0.0125, "sole arch, right foot"

    xs, ys = np.arange(-0.08, 0.0801, 0.005), np.arange(-0.02, 0.1401, 0.005)
    face = _plate(0.0, 0.06, 0.1, 0.09, 0.09)
    wall = _plate(0.0, 0.06, 0.2, 0.2, 0.2)
    slit = _join(_plate(0.0, 0.17, 0.2, 0.2, 0.08), _plate(0.0, -0.1, 0.2, 0.2, 0.12))
    assert face_opening(slit, face, xs, ys) > 0.08 > face_opening(wall, face, xs, ys), "face_opening"
    visor = _join(wall, _plate(0.0, 0.06, 0.23, 0.06, 0.03))
    assert steps_across(visor, xs, ys, 0.025) >= 0.5 > steps_across(wall, xs, ys, 0.025), "steps_across"

    assert overlap(shell, shell, "front") > 0.99, "an outline against itself"
    for view in ("front", "side"):
        assert overlap(shell, drum(radius=0.1, half=0.3), view) <= 0.85, "two different outlines"
