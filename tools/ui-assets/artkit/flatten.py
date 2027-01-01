"""Unwraps a free mesh into the atlas.

The faces of a group are sorted by the axis direction their normal mostly points in, each connected piece is laid
flat by looking along that direction, a piece that lies over itself is halved, and the patches are packed as large as
the atlas allows.

A face only takes a direction its normal has at least FACING along. The largest part of a unit vector is at least
.577, so there always is one, no face is mirrored, and none is stretched more than 1 / FACING.
"""
from __future__ import annotations

import numpy as np
from numpy.lib.stride_tricks import sliding_window_view

from contracts.artkit import Mesh, ShapeError, Skin, Texels, Weights

FACING = .52
STRETCH = 2.0
NEIGHBOUR_PULL = .35                  # how much one neighbour counts when directions are evened out
EVENING_ROUNDS = 12
FLAT = 1e-9                           # a face has no area below this share of its longest side squared
SCALE_STEPS = 24
DIRECTIONS = np.concatenate([np.eye(3), -np.eye(3)])


def unwrap(skin: Skin, size: int, *, gutter=4) -> tuple[Mesh, Texels]:
    """Faces come out group after group. ShapeError when the mesh is not sound or does not fit."""
    faces, group = _checked(skin, size, gutter)
    positions = np.asarray(skin.positions, float)
    corners = positions[faces]
    cross = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
    double_area = np.linalg.norm(cross, axis=1)
    longest = np.max([((corners[:, i] - corners[:, i - 1]) ** 2).sum(1) for i in range(3)], axis=0)
    solid = double_area > FLAT * longest
    if not solid.any():
        raise ShapeError("unwrap: no face has an area")
    normals = cross / np.where(solid, double_area, 1)[:, None]

    first, second = _neighbours(faces, group)
    direction = _directions(normals, solid, first, second)
    patch, pixels, scale = _lay_out(corners, direction, first, second, solid, size, gutter)
    return _result(skin, size, faces, group, pixels, patch, solid, scale)


def _checked(skin: Skin, size: int, gutter: int) -> tuple[np.ndarray, np.ndarray]:
    """The faces in the order of the groups, and the group of each."""
    if size < 1 or gutter < 0:
        raise ShapeError(f"unwrap: size {size} with gutter {gutter}")
    positions, normals = np.asarray(skin.positions, float), np.asarray(skin.normals, float)
    faces = np.asarray(skin.faces)
    count = len(positions)
    if positions.ndim != 2 or positions.shape[1:] != (3,) or normals.shape != positions.shape:
        raise ShapeError("unwrap: positions and normals must both be (V,3)")
    if np.shape(skin.weights.joints) != (count, 4) or np.shape(skin.weights.weights) != (count, 4):
        raise ShapeError("unwrap: weights must have one row of 4 for each vertex")
    if not (np.isfinite(positions).all() and np.isfinite(normals).all() and np.isfinite(skin.weights.weights).all()):
        raise ShapeError("unwrap: a number is not finite")
    if faces.ndim != 2 or faces.shape[1:] != (3,) or not len(faces) or faces.min() < 0 or faces.max() >= count:
        raise ShapeError("unwrap: faces must be (F,3) numbers of vertices, at least one")
    lists = [np.asarray(members, np.int64).reshape(-1) for _, members in skin.groups]
    order = np.concatenate(lists) if lists else np.zeros(0, np.int64)
    if not np.array_equal(np.sort(order), np.arange(len(faces))):
        raise ShapeError("unwrap: every face must be in exactly one group")
    group = np.repeat(np.arange(len(lists)), [len(members) for members in lists])
    return faces[order].astype(np.int64), group


def _neighbours(faces: np.ndarray, group: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Pairs of faces of one group that share an edge."""
    edges = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), 1)
    owner = np.tile(np.arange(len(faces)), 3)
    groups = group[owner]
    by = np.lexsort((owner, edges[:, 1], edges[:, 0], groups))
    edges, owner, groups = edges[by], owner[by], groups[by]
    shared = (edges[1:] == edges[:-1]).all(1) & (groups[1:] == groups[:-1])
    return owner[:-1][shared], owner[1:][shared]


def _directions(normals: np.ndarray, solid: np.ndarray, first: np.ndarray, second: np.ndarray) -> np.ndarray:
    """A direction 0 to 5 per face, evened out over neighbours among those the face may take."""
    along = normals @ DIRECTIONS.T
    allowed = along >= FACING
    label = along.argmax(1)
    both = solid[first] & solid[second]
    a, b = first[both], second[both]
    for _ in range(EVENING_ROUNDS):
        score = along.copy()
        np.add.at(score, (a, label[b]), NEIGHBOUR_PULL)
        np.add.at(score, (b, label[a]), NEIGHBOUR_PULL)
        label = np.where(allowed, score, -np.inf).argmax(1)
    # a face without area takes the direction of a neighbour, and so joins its patch
    label = np.where(solid, label, 6)
    while True:
        fresh = label.copy()
        for here, there in ((first, second), (second, first)):
            take = (label[here] == 6) & (label[there] < 6)
            np.minimum.at(fresh, here[take], label[there[take]])
        if np.array_equal(fresh, label):
            return np.where(label == 6, 0, label)
        label = fresh


def _connected(tag: np.ndarray, first: np.ndarray, second: np.ndarray) -> np.ndarray:
    """Patch numbers 0..n-1: faces that are reached from one another over neighbours with the same tag."""
    keep = tag[first] == tag[second]
    a, b = first[keep], second[keep]
    root = np.arange(len(tag))
    while True:
        low = np.minimum(root[a], root[b])
        fresh = root.copy()
        np.minimum.at(fresh, a, low)
        np.minimum.at(fresh, b, low)
        fresh = fresh[fresh]
        if np.array_equal(fresh, root):
            return np.unique(root, return_inverse=True)[1]
        root = fresh


def _project(corners: np.ndarray, direction: np.ndarray) -> np.ndarray:
    """(F,3,2): each face seen along its direction, so that it is counter-clockwise in these two numbers."""
    axis = (direction % 3)[:, None, None]
    u = np.take_along_axis(corners, (axis + 1) % 3, 2)[..., 0] * np.where(direction < 3, 1.0, -1.0)[:, None]
    v = np.take_along_axis(corners, (axis + 2) % 3, 2)[..., 0]
    return np.stack([u, v], 2)


def _boxes(flat: np.ndarray, patch: np.ndarray, count: int) -> tuple[np.ndarray, np.ndarray]:
    low = np.full((count, 2), np.inf)
    high = np.full((count, 2), -np.inf)
    for corner in range(3):
        np.minimum.at(low, patch, flat[:, corner])
        np.maximum.at(high, patch, flat[:, corner])
    return low, high - low


def _pack(extent: np.ndarray, scale: float, size: int, gutter: int) -> np.ndarray | None:
    """The corner of each patch's box, placed bottom-left along a skyline, the tallest first; None: they do not fit."""
    box = np.ceil(extent * scale).astype(np.int64) + 1 + gutter
    if box.max() > size or (box[:, 0] * box[:, 1]).sum() > size * size:
        return None
    order = np.lexsort((np.arange(len(box)), -box[:, 0], -box[:, 1]))
    skyline = np.zeros(size, np.int64)
    places = np.zeros_like(box)
    for i in order:
        width, height = box[i]
        tops = sliding_window_view(skyline, width).max(1)
        x = int(tops.argmin())
        if tops[x] + height > size:
            return None
        places[i] = x, tops[x]
        skyline[x:x + width] = tops[x] + height
    return places


def _place(flat: np.ndarray, patch: np.ndarray, size: int, gutter: int) -> tuple[np.ndarray, float]:
    """The corners in texels, at the largest scale at which all patches fit, and that scale."""
    count = int(patch.max()) + 1
    low, extent = _boxes(flat, patch, count)
    turn = extent[:, 1] > extent[:, 0]                      # long sides lie flat
    turned = np.stack([-flat[..., 1], flat[..., 0]], 2)
    flat = np.where(turn[patch][:, None, None], turned, flat)
    low, extent = _boxes(flat, patch, count)
    too_large = size / max(float(extent.max()), 1e-30)      # here the longest patch alone is as wide as the atlas
    fits = too_large * 1e-9                                 # next to nothing, yet every patch keeps a texel
    places = _pack(extent, fits, size, gutter)
    if places is None:
        raise ShapeError(f"unwrap: atlas full, {count} patches do not fit {size} texels with gutter {gutter}")
    for _ in range(SCALE_STEPS):
        middle = (fits + too_large) / 2
        found = _pack(extent, middle, size, gutter)
        if found is None:
            too_large = middle
        else:
            fits, places = middle, found
    pixels = (flat - low[patch][:, None]) * fits + (places[patch] + gutter / 2 + .5)[:, None]
    return pixels, fits


def _cover(pixels: np.ndarray, faces: np.ndarray, size: int):
    """For the faces named: every texel centre in or on them, as face, texel number, barycentrics, strictly inside."""
    triangles = pixels[faces]
    low = np.clip(np.ceil(triangles.min(1) - .5), 0, size).astype(np.int64)
    span = np.maximum(np.clip(np.floor(triangles.max(1) - .5) + 1, 0, size).astype(np.int64) - low, 0)
    count = span[:, 0] * span[:, 1]
    at = np.repeat(np.arange(len(faces)), count)
    step = np.arange(len(at)) - np.repeat(np.cumsum(count) - count, count)
    x = low[at, 0] + step % np.maximum(span[at, 0], 1)
    y = low[at, 1] + step // np.maximum(span[at, 0], 1)
    a, b, c = triangles[at, 0], triangles[at, 1], triangles[at, 2]
    point = np.stack([x + .5, y + .5], 1)

    def cross(u, v):
        return u[:, 0] * v[:, 1] - u[:, 1] * v[:, 0]

    area = cross(b - a, c - a)
    bary = np.stack([cross(c - b, point - b), cross(a - c, point - c), cross(b - a, point - a)], 1)
    bary /= np.where(area > 0, area, 1)[:, None]
    near = (area > 0) & (bary >= -1e-9).all(1)
    return faces[at[near]], (y * size + x)[near], bary[near], (bary[near] > 1e-9).all(1)


def _halve(tag: np.ndarray, patch: np.ndarray, bad: np.ndarray, corners, flat, direction, by_depth: bool) -> np.ndarray:
    """Gives one half of every bad patch a new tag: the half further along the view, or along the longer side."""
    tag = tag.copy()
    for number in bad:
        members = np.flatnonzero(patch == number)
        if by_depth:
            key = corners[members, :, direction[members[0]] % 3].mean(1)
        else:
            middle = flat[members].mean(1)
            key = middle[:, int(np.ptp(middle, axis=0).argmax())]
        upper = members[np.argsort(key, kind="stable")[len(members) // 2:]]
        tag[upper] = tag.max() + 1
    return tag


def _lay_out(corners, direction, first, second, solid, size, gutter):
    """Packs the patches and halves those in which a texel has two faces, until none has."""
    flat = _project(corners, direction)
    tag = direction.copy()
    by_depth = True
    while True:
        patch = _connected(tag, first, second)
        pixels, scale = _place(flat, patch, size, gutter)
        face, texel, _, strict = _cover(pixels, np.flatnonzero(solid), size)
        twice = np.bincount(texel[strict], minlength=size * size)[texel] > 1
        bad = np.unique(patch[face[strict & twice]])
        if not len(bad):
            return patch, pixels, scale
        # each round cuts at least one patch into two parts that are not empty, so this ends
        tag = _halve(tag, patch, bad, corners, flat, direction, by_depth)
        by_depth = not by_depth


def _result(skin, size, faces, group, pixels, patch, solid, scale) -> tuple[Mesh, Texels]:
    """Doubles the vertices at patch borders, lists the texels and checks what is about to be returned."""
    vertices = len(skin.positions)
    keys, first_use, corner_vertex = np.unique(patch[:, None] * vertices + faces, return_index=True, return_inverse=True)
    old = keys % vertices
    new_faces = corner_vertex.reshape(faces.shape)
    uvs = pixels.reshape(-1, 2)[first_use] / size
    positions = np.asarray(skin.positions, float)[old]
    normals = np.asarray(skin.normals, float)[old]
    weights = Weights(np.asarray(skin.weights.joints)[old], np.asarray(skin.weights.weights)[old])
    ends = np.cumsum(np.bincount(group, minlength=len(skin.groups)))
    starts = np.concatenate([[0], ends[:-1]])
    parts = tuple((name, int(start), int(end)) for (name, _), start, end in zip(skin.groups, starts, ends))
    mesh = Mesh(positions, normals, uvs, new_faces, weights, parts)

    face, texel, bary, strict = _cover(uvs[new_faces] * size, np.flatnonzero(solid), size)
    _verify(mesh, size, solid, scale, np.bincount(texel[strict], minlength=1))
    # one owner per texel: the face it lies strictly in, else the first of those it lies on the edge of
    by = np.lexsort((face, ~strict, texel))
    texel, at = np.unique(texel[by], return_index=True)
    face, bary = face[by][at], bary[by][at]
    xy = np.stack([texel % size, texel // size], 1)
    where = np.einsum("tk,tkd->td", bary, positions[new_faces[face]])
    normal = np.einsum("tk,tkd->td", bary, normals[new_faces[face]])
    length = np.linalg.norm(normal, axis=1)
    lost = length < 1e-12
    if lost.any():                                          # opposed vertex normals: take the face's own
        corner = positions[new_faces[face[lost]]]
        normal[lost] = np.cross(corner[:, 1] - corner[:, 0], corner[:, 2] - corner[:, 0])
        length[lost] = np.linalg.norm(normal[lost], axis=1)
    names = np.array([name for name, _ in skin.groups])
    chart = np.zeros(len(texel), [("name", names.dtype), ("material", "U16"), ("u", float), ("v", float)])
    chart["name"] = names[group[face]]
    chart["u"], chart["v"] = (xy[:, 0] + .5) / size, (xy[:, 1] + .5) / size
    return mesh, Texels(xy, where, normal / length[:, None], chart, size)


def _verify(mesh: Mesh, size: int, solid: np.ndarray, scale: float, faces_per_texel: np.ndarray) -> None:
    """The promises of the contract, measured on the result itself."""
    if not (np.isfinite(mesh.uvs).all() and mesh.uvs.min() >= 0 and mesh.uvs.max() <= 1):
        raise ShapeError("unwrap: a face has no place in the atlas")
    if faces_per_texel.max() > 1:
        raise ShapeError("unwrap: a texel belongs to two faces")
    corner = mesh.positions[mesh.faces[solid]]
    pixel = mesh.uvs[mesh.faces[solid]] * size
    e1, e2 = corner[:, 1] - corner[:, 0], corner[:, 2] - corner[:, 0]
    length = np.linalg.norm(e1, axis=1)
    local = np.zeros((len(e1), 2, 2))                       # the face in its own plane
    local[:, 0, 0] = length
    local[:, 0, 1] = np.einsum("fi,fi->f", e1, e2) / length
    local[:, 1, 1] = np.linalg.norm(np.cross(e1, e2), axis=1) / length
    edges = np.stack([pixel[:, 1] - pixel[:, 0], pixel[:, 2] - pixel[:, 0]], 2)
    least = np.linalg.svd(edges @ np.linalg.inv(local), compute_uv=False)[:, 1]
    if scale <= 0 or (least * STRETCH < scale * (1 - 1e-9)).any():
        raise ShapeError("unwrap: a face is stretched more than 2")
