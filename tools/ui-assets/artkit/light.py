"""A triangle rasteriser, and occlusion per texel from depth pictures of the occluders.

Both faces of a triangle are drawn, whichever way it is wound.
"""
import math
import re
from typing import NamedTuple

import numpy as np

from contracts import artkit as kit
from contracts.artkit import ShapeError

BATCH = 2_000_000  # pixels of bounding boxes tested at once
INSIDE = 1e-9      # a pixel's middle this far outside an edge still belongs to the triangle
PIXELS = 320       # across the occluders, for the depth pictures of occlusion
FINEST = 1e-4      # the smallest pixel of those pictures, in model units
STEEPEST = .05     # a direction closer to a texel's surface than this is not tried: it weighs next to nothing


def _fragments(x, y, z, faces, width: int, height: int):
    """The pixels whose middle lies in a triangle, in batches: (pixel, triangle, b1, b2, depth). The points are
    (x, y, z) on the screen."""
    X, Y, Z = x[faces], y[faces], z[faces]
    area = (X[:, 1] - X[:, 0]) * (Y[:, 2] - Y[:, 0]) - (X[:, 2] - X[:, 0]) * (Y[:, 1] - Y[:, 0])
    left = np.clip(np.ceil(X.min(1) - .5 - INSIDE), 0, width).astype(np.int64)
    right = np.clip(np.floor(X.max(1) - .5 + INSIDE) + 1, 0, width).astype(np.int64)
    top = np.clip(np.ceil(Y.min(1) - .5 - INSIDE), 0, height).astype(np.int64)
    bottom = np.clip(np.floor(Y.max(1) - .5 + INSIDE) + 1, 0, height).astype(np.int64)
    wide = np.maximum(right - left, 0)
    count = wide * np.maximum(bottom - top, 0)
    count[np.abs(area) < 1e-12] = 0
    drawn = np.nonzero(count)[0]
    ends = np.cumsum(count[drawn])
    start = 0
    while start < len(drawn):
        done = ends[start - 1] if start else 0
        stop = max(start + 1, int(np.searchsorted(ends, done + BATCH, "right")))
        batch = drawn[start:stop]
        start = stop
        tri = np.repeat(batch, count[batch])
        k = np.arange(len(tri)) - np.repeat(np.cumsum(count[batch]) - count[batch], count[batch])
        px, py = left[tri] + k % wide[tri], top[tri] + k // wide[tri]
        fx, fy = px + .5 - X[tri, 0], py + .5 - Y[tri, 0]
        b1 = (fx * (Y[tri, 2] - Y[tri, 0]) - (X[tri, 2] - X[tri, 0]) * fy) / area[tri]
        b2 = ((X[tri, 1] - X[tri, 0]) * fy - fx * (Y[tri, 1] - Y[tri, 0])) / area[tri]
        hit = (b1 >= -INSIDE) & (b2 >= -INSIDE) & (b1 + b2 <= 1 + INSIDE)
        tri, b1, b2 = tri[hit], b1[hit], b2[hit]
        depth = Z[tri, 0] + b1 * (Z[tri, 1] - Z[tri, 0]) + b2 * (Z[tri, 2] - Z[tri, 0])
        yield (py * width + px)[hit], tri, b1, b2, depth


def _slopes(x, y, z, faces) -> tuple[np.ndarray, np.ndarray]:
    """How the depth of each triangle changes per pixel to the right and down."""
    X, Y, Z = x[faces], y[faces], z[faces]
    ax, ay, az = X[:, 1] - X[:, 0], Y[:, 1] - Y[:, 0], Z[:, 1] - Z[:, 0]
    bx, by, bz = X[:, 2] - X[:, 0], Y[:, 2] - Y[:, 0], Z[:, 2] - Z[:, 0]
    area = ax * by - bx * ay
    return (az * by - bz * ay) / area, (bz * ax - az * bx) / area


def _mesh_arrays(positions, faces) -> tuple[np.ndarray, np.ndarray]:
    positions, faces = np.asarray(positions, float), np.asarray(faces)
    if positions.ndim != 2 or positions.shape[1] != 3 or not np.isfinite(positions).all():
        raise ShapeError("positions must be finite points (V, 3)")
    if faces.ndim != 2 or faces.shape[1] != 3 or faces.dtype.kind not in "iu":
        raise ShapeError("faces must be point numbers (F, 3)")
    if faces.size and (faces.min() < 0 or faces.max() >= len(positions)):
        raise ShapeError("a face names a point that is not there")
    return positions, faces


def raster(positions, faces, view, width: int, height: int) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    positions, faces = _mesh_arrays(positions, faces)
    view = np.asarray(view, float)
    if view.shape != (4, 4) or not np.isfinite(view).all():
        raise ShapeError("view must be a finite 4 by 4 matrix")
    if width < 1 or height < 1:
        raise ShapeError(f"a picture of {width} by {height} pixels is empty")
    screen = positions @ view[:3, :3].T + view[:3, 3]
    triangle = np.full(width * height, -1, np.int64)
    bary = np.zeros((width * height, 3))
    depth = np.full(width * height, np.inf)
    for pixel, tri, b1, b2, z in _fragments(screen[:, 0], screen[:, 1], screen[:, 2], faces, width, height):
        order = np.lexsort((tri, z, pixel))  # the nearest first; of equally near ones the first face
        first = order[np.r_[True, pixel[order][1:] != pixel[order][:-1]]] if len(order) else order
        first = first[z[first] < depth[pixel[first]]]
        at = pixel[first]
        triangle[at], depth[at] = tri[first], z[first]
        bary[at] = np.stack([1 - b1[first] - b2[first], b1[first], b2[first]], 1)
    return triangle.reshape(height, width), bary.reshape(height, width, 3), depth.reshape(height, width)


def _sphere(count: int) -> np.ndarray:
    """Directions evenly over the sphere."""
    i = np.arange(count) + .5
    z = 1 - 2 * i / count
    r = np.sqrt(1 - z * z)
    a = math.pi * (1 + 5 ** .5) * i
    return np.stack([r * np.cos(a), z, r * np.sin(a)], 1)


# A worn item is a set of pieces, charts named "<group>.<piece>", over a body whose arms hang beside it at rest and
# swing away when it moves.
_GROUPS = ("under", "main", "trim")
_ARM_PART = re.compile(r"(?:shoulder|upperarm|forearm|hand)-([lr])$")   # the body's own parts keep their names
DARKEST_CREASE = .46    # the pieces of a worn item darken each other no further: what covers a piece may move off


class _Mesh(NamedTuple):
    positions: np.ndarray
    faces: np.ndarray


def _piece(chart: str) -> str:
    return ".".join(chart.split(".")[:2])


def _part_arm(part: str) -> str:
    """"l" or "r" for a part of the body on that arm, else ""."""
    found = _ARM_PART.search(part)
    return found.group(1) if found else ""


def _piece_arm(mesh, faces) -> str:
    """"l" or "r" when the joint that carries most of these faces hangs on that arm in the rig, else ""."""
    rig = kit.load_rig()
    at = np.unique(faces)
    weight = np.zeros(len(rig.joints))
    np.add.at(weight, mesh.weights.joints[at], mesh.weights.weights[at])
    joint = int(weight.argmax())
    while joint >= 0:
        if rig.joints[joint].startswith("clavicle-"):
            return rig.joints[joint][-1]
        joint = rig.parents[joint]
    return ""


def _joint(mesh, faces) -> int | None:
    """The one joint that carries all of these faces, or None for a soft piece."""
    at = np.unique(faces)
    joints, weights = mesh.weights.joints[at], mesh.weights.weights[at]
    main = joints[np.arange(len(at)), weights.argmax(1)]
    return int(main[0]) if (weights.max(1) > .999).all() and (main == main[0]).all() else None


def _bound(mesh, faces) -> set[str]:
    """The names of the joints these faces are bound to."""
    at = np.unique(faces)
    used = np.unique(mesh.weights.joints[at][mesh.weights.weights[at] > 0])
    names = kit.load_rig().joints
    return {names[joint] for joint in used}


def _beside(part: str, arm: str, bound: set[str]) -> bool:
    """Whether a part of the body keeps its place beside a piece: off the arms for a piece off the arms; for a piece
    of an arm, that arm's shoulder and the parts it is bound to."""
    if not arm:
        return not _part_arm(part)
    return _part_arm(part) == arm and (part.startswith("shoulder") or part in bound)


def occlusion(texels, occluders, *, directions: int = 72) -> np.ndarray:
    """(N,) 1 = open, 0 = closed in: of the directions above each texel's surface, weighted by the cosine, the share in
    which no occluder lies beyond the texel.

    For a worn item, given with the body below it, a piece is darkened only by what keeps its place beside it: itself,
    the pieces rigid on its joint, and the body parts that keep their place under it (`_beside`). Pieces darken it no further
    than DARKEST_CREASE; the body below shades it as far as it covers it.
    """
    chart = getattr(texels, "chart", None)
    names = None if chart is None or not len(chart) else [str(name) for name in chart["name"]]
    if not names or any("." not in name or name.split(".")[0] not in _GROUPS for name in names):
        return _open(texels, occluders, directions)
    items = [mesh for mesh in occluders if all(part.split(".")[0] in _GROUPS for part, _, _ in mesh.parts)]
    bodies = [mesh for mesh in occluders if not any(mesh is item for item in items)]
    if len(items) != 1 or not bodies or items[0].weights is None:
        return _open(texels, occluders, directions)

    item = items[0]
    faces: dict[str, list] = {}
    for part, first, end in item.parts:
        faces.setdefault(_piece(part), []).append(item.faces[first:end])
    faces = {piece: np.concatenate(found) for piece, found in faces.items()}
    joints = {piece: _joint(item, found) for piece, found in faces.items()}
    of = np.array([_piece(name) for name in names])
    out = np.ones(len(names))
    for piece in np.unique(of):
        mine = of == piece
        beside = [faces[other] for other in faces
                  if other == piece or (joints[piece] is not None and joints[other] == joints[piece])]
        below, bound, arm = [], _bound(item, faces[piece]), _piece_arm(item, faces[piece])
        for body in bodies:
            kept = [body.faces[first:end] for part, first, end in body.parts
                    if _beside(part, arm, bound)]
            below.append(_Mesh(body.positions, np.concatenate(kept)))
        here = type(texels)(texels.xy[mine], texels.positions[mine], texels.normals[mine], chart[mine], texels.size)
        shaded = _open(here, [_Mesh(item.positions, np.concatenate(beside)), *below], directions)
        out[mine] = np.maximum(shaded, np.minimum(_open(here, below, directions), DARKEST_CREASE))
    return out


def _open(texels, occluders, directions: int) -> np.ndarray:
    """The share of open directions above each texel among all of `occluders`."""
    places, normals = np.asarray(texels.positions, float), np.asarray(texels.normals, float)
    if not (np.isfinite(places).all() and np.isfinite(normals).all()):
        raise ShapeError("texels that are not finite")
    if directions < 1:
        raise ShapeError(f"occlusion from {directions} directions")
    meshes = [_mesh_arrays(mesh.positions, mesh.faces) for mesh in occluders]
    if not any(len(faces) for _, faces in meshes):
        return np.ones(len(places))
    points = np.concatenate([p for p, _ in meshes])
    offsets = np.cumsum([0] + [len(p) for p, _ in meshes])
    faces = np.concatenate([f + offset for (_, f), offset in zip(meshes, offsets)])
    used = points[np.unique(faces)]
    cell = max(float(np.linalg.norm(used.max(0) - used.min(0))) / PIXELS, FINEST)
    bias = .5 * cell  # well below the step of one layer of plates

    open_, all_ = np.zeros(len(places)), np.zeros(len(places))
    for toward in _sphere(directions):
        facing = normals @ toward
        tried = np.nonzero(facing > STEEPEST)[0]
        if not len(tried):
            continue
        right = np.cross(toward, (0, 0, 1) if abs(toward[2]) < .9 else (1, 0, 0))
        right /= np.linalg.norm(right)
        up = np.cross(toward, right)
        x, y, z = points @ right / cell, points @ up / cell, -(points @ toward)
        low_x, low_y = math.floor(x[faces].min()), math.floor(y[faces].min())
        width, height = math.ceil(x[faces].max()) - low_x + 1, math.ceil(y[faces].max()) - low_y + 1
        picture, drawn = np.full(width * height, np.inf), np.zeros(width * height, np.int64)
        for pixel, tri, _, _, depth in _fragments(x - low_x, y - low_y, z, faces, width, height):
            np.minimum.at(picture, pixel, depth)
            nearest = picture[pixel] == depth
            drawn[pixel[nearest]] = tri[nearest]

        at = places[tried]
        tx, ty = at @ right / cell - low_x, at @ up / cell - low_y
        px, py = np.floor(tx).astype(np.int64), np.floor(ty).astype(np.int64)
        inside = (px >= 0) & (px < width) & (py >= 0) & (py < height)
        hidden = np.zeros(len(tried), bool)
        near = np.nonzero(inside)[0]
        near = near[np.isfinite(picture[py[near] * width + px[near]])]
        pixel = py[near] * width + px[near]
        off_x, off_y = px[near] + .5 - tx[near], py[near] + .5 - ty[near]  # from the texel to its pixel's middle
        own, depth = -(at[near] @ toward), picture[pixel]
        # The surface must not hide itself. Two things have to agree: what the picture shows is nearer than the
        # texel's tangent plane at that place (not so for the next facet of a curved surface), and the plane of the
        # triangle drawn there passes in front of the texel itself (not so for the facet the texel lies on, whose
        # smooth normal is tilted against it).
        normal = normals[tried[near]]
        tangent = own + cell * ((normal @ right) * off_x + (normal @ up) * off_y) / facing[tried[near]]
        slope_x, slope_y = _slopes(x, y, z, faces[drawn[pixel]])
        plane = depth - slope_x * off_x - slope_y * off_y
        hidden[near] = (depth < tangent - bias) & (plane < own - bias)
        open_[tried] += facing[tried] * ~hidden
        all_[tried] += facing[tried]
    return np.where(all_ > 0, open_ / np.maximum(all_, 1e-12), 1.0)
