"""The body form as a distance field, weights and triangles.

A part is its rings joined sample to sample, each quad split in two, with a fan to the centre of its first and of its
last ring. The body is the union of the parts; negative is inside. The form stores the left limbs, and the right ones
are their mirror images, triangle for triangle.
"""
from __future__ import annotations

from typing import NamedTuple

import numpy as np

from contracts import artkit as kit
from contracts.artkit import BodyForm, Mesh, RigError, Ring, ShapeError, Weights

SAMPLES = 24
HALF = SAMPLES // 2
CELL = 0.08                  # points this close together share their candidate triangles
BLOCK = 128                  # at most so many of them at once
PAIRS = 200_000              # point and triangle pairs worked on in one step
RAY = np.array((0.5377, 0.2113, 0.8161)) / np.linalg.norm((0.5377, 0.2113, 0.8161))


# the form ------------------------------------------------------------------------------------

def _twin(name: str) -> str:
    """The same name on the other side."""
    end = {"-l": "-r", "-r": "-l"}.get(name[-2:])
    return name[:-2] + end if end else name


def _mirrored(ring: Ring, other: np.ndarray) -> Ring:
    """The ring on the other side. u keeps leaning to +X and v forward, as for the left side, so sample k of the
    result is the mirror image of sample 12 - k; `other` gives each joint's number on the other side."""
    flip = np.array((-1.0, 1.0, 1.0))
    order = (HALF - np.arange(SAMPLES)) % SAMPLES
    weights = Weights(other[ring.weights.joints[order]], ring.weights.weights[order].copy())
    return Ring(ring.t, ring.centre * flip, -ring.u * flip, ring.v * flip, ring.r[order].copy(), weights)


def load_body_form() -> BodyForm:
    data = kit.contract("body_form")
    rig = kit.load_rig()
    if data["rig"] != rig.version:
        raise RigError(f"body form: made for rig {data['rig']}, the rig is {rig.version}")
    if data["samples"] != SAMPLES:
        raise ShapeError(f"body form: rings of {data['samples']} samples for {SAMPLES}")
    index = {name: i for i, name in enumerate(rig.joints)}

    def number(name: str) -> int:
        if name not in index:
            raise RigError(f"body form: the rig has no joint {name!r}")
        return index[name]

    def ring(held) -> Ring:
        joints = np.zeros((SAMPLES, 4), np.int64)
        weights = np.zeros((SAMPLES, 4))
        for i, row in enumerate(held["weights"]):
            for k, (name, value) in enumerate(row):
                joints[i, k], weights[i, k] = number(name), value
        return Ring(held["t"], *(np.array(held[key], float) for key in ("centre", "u", "v", "r")),
                    Weights(joints, weights))

    parts = {part["name"]: tuple(ring(held) for held in part["rings"]) for part in data["parts"]}
    other = np.array([index.get(_twin(name), i) for i, name in enumerate(rig.joints)], np.int64)
    for name in [name for name in parts if name.endswith("-l")]:
        parts[_twin(name)] = tuple(_mirrored(one, other) for one in parts[name])
    return BodyForm(data["version"], data["rig"], parts)


# triangles -----------------------------------------------------------------------------------

class _Part(NamedTuple):
    positions: np.ndarray        # (V,3)
    weights: np.ndarray          # (V,J), one column per joint
    faces: np.ndarray            # (F,3), outward


def _part(name: str, rings: tuple[Ring, ...], joints: int) -> _Part:
    if len(rings) < 2:
        raise ShapeError(f"body form, {name}: {len(rings)} rings make no solid")
    angles = 2.0 * np.pi * np.arange(SAMPLES) / SAMPLES
    loops, dense = [], []
    for ring in rings:
        radii = np.asarray(ring.r, float)
        if radii.shape != (SAMPLES,):
            raise ShapeError(f"body form, {name}: a ring of {radii.shape} radii for {SAMPLES}")
        if not all(np.all(np.isfinite(x)) for x in (radii, ring.centre, ring.u, ring.v, ring.weights.weights)):
            raise ShapeError(f"body form, {name}: a ring is not finite")
        if np.any(radii < 0):
            raise ShapeError(f"body form, {name}: a radius below 0 turns a ring inside out")
        loops.append(ring.centre + radii[:, None] * (np.cos(angles)[:, None] * ring.u + np.sin(angles)[:, None] * ring.v))
        rows = np.zeros((SAMPLES, joints))
        np.add.at(rows, (np.arange(SAMPLES)[:, None], ring.weights.joints), ring.weights.weights)
        dense.append(rows)

    # the samples of all rings, then the centres of the first and of the last ring
    positions = np.concatenate(loops + [np.array((rings[0].centre, rings[-1].centre), float)])
    weights = np.concatenate(dense + [np.stack((dense[0].mean(0), dense[-1].mean(0)))])
    k = np.arange(SAMPLES)
    n = (k + 1) % SAMPLES
    # The mirror image of a quad splits it along its other diagonal: that is every quad of a right limb, and of a part
    # on the middle plane each column of quads on its right.
    if name.endswith(("-l", "-r")):
        other = np.full(SAMPLES, name.endswith("-r"))
    else:
        across = sum(loop[:, 0] for loop in loops)
        other = across + across[n] < 0
    faces = []
    for low in range(0, SAMPLES * (len(rings) - 1), SAMPLES):
        high = low + SAMPLES
        faces += [np.stack((low + k, high + k, np.where(other, low + n, high + n)), 1),
                  np.stack((np.where(other, high + k, low + k), high + n, low + n), 1)]
    first, last = SAMPLES * len(rings), SAMPLES * len(rings) + 1
    top = SAMPLES * (len(rings) - 1)
    faces += [np.stack((np.full(SAMPLES, first), k, n), 1), np.stack((np.full(SAMPLES, last), top + n, top + k), 1)]
    faces = np.concatenate(faces)

    # a ring of radius 0 is one point: join the points in one place and drop the triangles that become a line
    _, joined = np.unique(positions.round(9), axis=0, return_inverse=True)
    joined = joined.reshape(-1)
    faces = joined[faces]
    faces = faces[(faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 2] != faces[:, 0])]
    used, faces = np.unique(faces, return_inverse=True)
    faces = faces.reshape(-1, 3)
    count = np.bincount(joined)
    summed = np.zeros((len(count), joints))
    np.add.at(summed, joined, weights)
    placed = np.zeros((len(count), 3))
    placed[joined] = positions
    positions, weights = placed[used], summed[used] / count[used, None]

    a, b, c = (positions[faces[:, i]] for i in range(3))
    volume = np.einsum("ij,ij->", a, np.cross(b, c)) / 6.0
    if not abs(volume) > 1e-12:
        raise ShapeError(f"body form, {name}: the part is empty")
    if volume < 0:                   # which way round u and v run differs from part to part
        faces = faces[:, ::-1]
    return _Part(positions, weights, faces)


def _solids(form: BodyForm, names=None) -> dict[str, _Part]:
    names = list(form.parts if names is None else names)
    if not names:
        raise ShapeError("body form: no parts")
    unknown = [name for name in names if name not in form.parts]
    if unknown:
        raise RigError(f"body form: no part {unknown[0]!r}")
    joints = 1 + max((int(ring.weights.joints.max()) for name in names for ring in form.parts[name]), default=0)
    return {name: _part(name, form.parts[name], joints) for name in names}


def _top_four(dense: np.ndarray) -> Weights:
    """The four largest of each row, brought to a sum of 1; unused entries are joint 0 with weight 0."""
    rows = np.zeros((len(dense), max(dense.shape[1], 4)))
    rows[:, :dense.shape[1]] = dense
    joints = np.argsort(-rows, axis=1, kind="stable")[:, :4]
    weights = np.take_along_axis(rows, joints, 1)
    weights /= weights.sum(1, keepdims=True)
    joints[weights == 0] = 0
    return Weights(joints.astype(np.int64), weights)


def body_mesh(form: BodyForm) -> Mesh:
    positions, normals, dense, faces, spans = [], [], [], [], []
    points = count = 0
    for name, part in _solids(form).items():
        a, b, c = (part.positions[part.faces[:, i]] for i in range(3))
        summed = np.zeros_like(part.positions)
        for i in range(3):
            np.add.at(summed, part.faces[:, i], np.cross(b - a, c - a))
        length = np.linalg.norm(summed, axis=1, keepdims=True)
        positions.append(part.positions)
        normals.append(np.where(length > 0, summed / np.where(length > 0, length, 1.0), (0.0, 1.0, 0.0)))
        dense.append(part.weights)
        faces.append(part.faces + points)
        spans.append((name, count, count + len(part.faces)))
        points += len(part.positions)
        count += len(part.faces)
    positions = np.concatenate(positions)
    return Mesh(positions, np.concatenate(normals), np.zeros((len(positions), 2)), np.concatenate(faces),
                _top_four(np.concatenate(dense)), tuple(spans))


# distance ------------------------------------------------------------------------------------

def _dot(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    return np.einsum("...i,...i->...", a, b)


def _closest(p: np.ndarray, triangles: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Squared distance from p to each triangle (..,3,3) and the shares of its second and third corner at the nearest
    place. p broadcasts against the triangles."""
    a = triangles[..., 0, :]
    ab, ac = triangles[..., 1, :] - a, triangles[..., 2, :] - a
    ap = p - a
    d00, d01, d11 = _dot(ab, ab), _dot(ab, ac), _dot(ac, ac)
    d20, d21 = _dot(ap, ab), _dot(ap, ac)
    area = d00 * d11 - d01 * d01
    safe = np.where(area > 1e-18, area, 1.0)
    v = (d11 * d20 - d01 * d21) / safe
    w = (d00 * d21 - d01 * d20) / safe
    off = ap - v[..., None] * ab - w[..., None] * ac
    best = np.where((area > 1e-18) & (v >= 0) & (w >= 0) & (v + w <= 1), _dot(off, off), np.inf)
    # each edge: where it starts, where it runs, and the shares of the second and third corner at its two ends
    for start, edge, from_v, from_w, to_v, to_w in ((0.0, ab, 0, 0, 1, 0), (0.0, ac, 0, 0, 0, 1),
                                                    (ab, ac - ab, 1, 0, 0, 1)):
        q = ap - start
        t = np.clip(_dot(q, edge) / np.maximum(_dot(edge, edge), 1e-30), 0.0, 1.0)
        r = q - t[..., None] * edge
        squared = _dot(r, r)
        better = squared < best
        best = np.where(better, squared, best)
        v = np.where(better, from_v + t * (to_v - from_v), v)
        w = np.where(better, from_w + t * (to_w - from_w), w)
    return best, v, w


def _blocks(points: np.ndarray):
    """The points' numbers in groups that lie close together."""
    cells = np.floor(points / CELL).astype(np.int64)
    order = np.lexsort(cells.T)
    changes = np.flatnonzero(np.any(np.diff(cells[order], axis=0) != 0, axis=1)) + 1
    for group in np.split(order, changes):
        for begin in range(0, len(group), BLOCK):
            yield group[begin:begin + BLOCK]


def _nearest(points: np.ndarray, triangles: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """For each point its nearest triangle and the distance to it. A triangle is left out for a block when its
    bounding sphere lies farther from all of the block than some triangle's centre does."""
    centres = triangles.mean(1)
    radii = np.linalg.norm(triangles - centres[:, None], axis=2).max(1)
    found = np.zeros(len(points), np.int64)
    distance = np.zeros(len(points))
    for block in _blocks(points):
        some = points[block]
        middle = 0.5 * (some.min(0) + some.max(0))
        reach = np.linalg.norm(some - middle, axis=1).max()
        away = np.linalg.norm(centres - middle, axis=1)
        chosen = np.flatnonzero(away - radii - reach <= away.min() + reach)
        step = max(1, PAIRS // len(chosen))
        for begin in range(0, len(block), step):
            squared = _closest(some[begin:begin + step, None], triangles[chosen])[0]
            best = squared.argmin(1)
            found[block[begin:begin + step]] = chosen[best]
            distance[block[begin:begin + step]] = np.sqrt(squared[np.arange(len(best)), best])
    return found, distance


def _contained(points: np.ndarray, triangles: np.ndarray) -> np.ndarray:
    """Whether each point lies inside the closed triangles: a ray from it crosses them an odd number of times."""
    result = np.zeros(len(points), bool)
    corners = triangles.reshape(-1, 3)
    boxed = np.flatnonzero(np.all((points >= corners.min(0)) & (points <= corners.max(0)), axis=1))
    if not len(boxed):
        return result
    a = triangles[:, 0]
    ab, ac = triangles[:, 1] - a, triangles[:, 2] - a
    p = np.cross(RAY, ac)
    det = _dot(ab, p)
    inverse = 1.0 / np.where(np.abs(det) < 1e-14, 1e-14, det)
    # seen along the ray, only the triangles around a block's outline can be hit
    across = np.stack((np.cross(RAY, (1.0, 0.0, 0.0)), np.cross(RAY, np.cross(RAY, (1.0, 0.0, 0.0)))))
    flat, depth = triangles @ across.T, triangles @ RAY
    low, high, deepest = flat.min(1), flat.max(1), depth.max(1)
    for local in _blocks(points[boxed]):
        block = boxed[local]
        some = points[block]
        seen = some @ across.T
        chosen = np.flatnonzero(np.all((high >= seen.min(0)) & (low <= seen.max(0)), axis=1)
                                & (deepest >= (some @ RAY).min()))
        s = some[:, None] - a[chosen]
        u = _dot(s, p[chosen]) * inverse[chosen]
        q = np.cross(s, ab[chosen])
        v = (q @ RAY) * inverse[chosen]
        t = _dot(q, ac[chosen]) * inverse[chosen]
        result[block] = ((u >= 0) & (v >= 0) & (u + v <= 1) & (t > 0)).sum(1) % 2 == 1
    return result


def _measure(points: np.ndarray, parts: list[np.ndarray]) -> tuple[np.ndarray, np.ndarray]:
    """The signed distance from the union of the parts and the triangle that gives it, numbered through all parts.
    Outside every part that is the nearest triangle of all; inside, the nearest one of the part the point is deepest
    in."""
    together = np.concatenate(parts)
    found, distance = _nearest(points, together)
    depth = np.full(len(points), -1.0)
    offset = 0
    for triangles in parts:
        inside = np.flatnonzero(_contained(points, triangles))
        if len(inside):
            nearest, gap = _nearest(points[inside], triangles)
            deeper = gap > depth[inside]
            depth[inside[deeper]] = gap[deeper]
            found[inside[deeper]] = nearest[deeper] + offset
        offset += len(triangles)
    return np.where(depth >= 0, -depth, distance), found


def _points(points) -> np.ndarray:
    points = np.asarray(points, float)
    if points.ndim != 2 or points.shape[1] != 3 or not np.all(np.isfinite(points)):
        raise ShapeError(f"body form: points must be finite and (N,3), got {points.shape}")
    return points


def body_field(form: BodyForm, parts=None):
    triangles = [part.positions[part.faces] for part in _solids(form, parts).values()]

    def field(points) -> np.ndarray:
        points = _points(points)
        if not len(points):
            return np.zeros(0)
        return _measure(points, triangles)[0]

    return field


def body_weights(form: BodyForm, points) -> Weights:
    points = _points(points)
    if not len(points):
        raise ShapeError("body form: no points to weigh")
    solids = list(_solids(form).values())
    found = _measure(points, [part.positions[part.faces] for part in solids])[1]
    offsets = np.cumsum([0] + [len(part.positions) for part in solids[:-1]])
    faces = np.concatenate([part.faces + offset for part, offset in zip(solids, offsets)])
    positions = np.concatenate([part.positions for part in solids])
    dense = np.concatenate([part.weights for part in solids])
    corners = faces[found]
    _, v, w = _closest(points, positions[corners])
    shares = np.stack((1.0 - v - w, v, w), 1)
    return _top_four(np.einsum("nc,ncj->nj", shares, dense[corners]))
