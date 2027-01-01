"""Holds artkit.flatten.unwrap to what the contract says, on meshes made here.

The texels two faces cover, the stretch, the borders and the gutter are counted here on their own, not with the
functions of the unit.
Usage: python check_artkit_flatten.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib
import json
import sys
import time
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import numpy as np

from contracts.artkit import ShapeError, Skin, Weights

GATE = "quick"
BODY_SECONDS = 60.0
CASES = {}


def case(function):
    CASES[function.__name__.replace("_", "-")] = function
    return function


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def unwrap(skin, size, **more):
    return importlib.import_module("artkit.flatten").unwrap(skin, size, **more)


# meshes ---------------------------------------------------------------------------------------

def normals_of(positions, faces):
    cross = np.cross(positions[faces[:, 1]] - positions[faces[:, 0]], positions[faces[:, 2]] - positions[faces[:, 0]])
    total = np.zeros_like(positions)
    for corner in range(3):
        np.add.at(total, faces[:, corner], cross)
    length = np.linalg.norm(total, axis=1)
    total[length == 0] = (0, 1, 0)
    return total / np.maximum(np.linalg.norm(total, axis=1), 1e-30)[:, None]


def make_skin(positions, faces, groups=None):
    """Weights that differ from vertex to vertex, so a doubled vertex that takes another's is seen."""
    positions, faces = np.asarray(positions, float), np.asarray(faces, np.int64)
    count = len(positions)
    joints = np.stack([np.arange(count) % 7, np.arange(count) % 5 + 7, np.zeros(count), np.zeros(count)], 1).astype(np.int64)
    first = (np.arange(count) % 11 + 1) / 16.0
    weights = np.stack([first, 1 - first, np.zeros(count), np.zeros(count)], 1)
    if groups is None:
        groups = (("all", np.arange(len(faces))),)
    return Skin(positions, normals_of(positions, faces), faces, Weights(joints, weights), tuple(groups))


def surface_nets(field, lo, hi, cell):
    lo, hi = np.array(lo, float), np.array(hi, float)
    n = np.ceil((hi - lo) / cell).astype(int) + 1
    axes = [lo[i] + cell * np.arange(n[i]) for i in range(3)]
    values = field(np.stack(np.meshgrid(*axes, indexing="ij"), -1))
    inside = values < 0
    total, hits = np.zeros(tuple(n - 1) + (3,)), np.zeros(tuple(n - 1))
    corners = [(x, y, z) for x in (0, 1) for y in (0, 1) for z in (0, 1)]
    window = lambda c: tuple(slice(c[k], n[k] - 1 + c[k]) for k in range(3))
    for i, one in enumerate(corners):
        for other in corners[i + 1:]:
            if sum(abs(a - b) for a, b in zip(one, other)) != 1:
                continue
            a, b = values[window(one)], values[window(other)]
            cut = (a < 0) != (b < 0)
            t = np.where(cut, a / np.where(cut, a - b, 1), 0)[..., None]
            total += cut[..., None] * (np.array(one, float) + t * (np.array(other, float) - np.array(one, float)))
            hits += cut
    used = hits > 0
    number = -np.ones(used.shape, int)
    number[used] = np.arange(used.sum())
    points = lo + cell * (np.argwhere(used) + total[used] / hits[used][:, None])
    faces = []
    for k in range(3):
        offset = [1, 1, 1]
        offset[k] = 0
        first = [slice(1, n[q] - 1) for q in range(3)]
        first[k] = slice(0, n[k] - 1)
        second = list(first)
        second[k] = slice(1, n[k])
        crossing = inside[tuple(first)] != inside[tuple(second)]
        edges = np.argwhere(crossing) + np.array(offset)
        outward = inside[tuple(first)][crossing]
        u, v = np.eye(3, dtype=int)[(k + 1) % 3], np.eye(3, dtype=int)[(k + 2) % 3]
        quad = np.stack([number[tuple((edges - d).T)] for d in (u + v, v, 0 * u, u)], 1)
        quad[~outward] = quad[~outward][:, ::-1]
        faces += [quad[:, [0, 1, 2]], quad[:, [0, 2, 3]]]
    return points, np.concatenate(faces)


def cone(p, a, b, ra, rb):
    a, b = np.array(a, float), np.array(b, float)
    t = np.clip((p - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
    return np.linalg.norm(p - a - t[..., None] * (b - a), axis=-1) - (ra + (rb - ra) * t)


def figure(p):
    """A trunk with a head, two arms and two legs, softly joined."""
    shapes = [cone(p, (0, 1.3, 0), (0, 1.95, 0), .17, .22), cone(p, (0, 2.0, 0), (0, 2.3, 0), .09, .08),
              cone(p, (0, 2.42, 0), (0, 2.52, 0), .13, .12)]
    for side in (1, -1):
        shapes += [cone(p, (.2 * side, 2.0, 0), (.36 * side, 1.56, -.03), .09, .06),
                   cone(p, (.36 * side, 1.56, -.03), (.44 * side, 1.02, .03), .065, .04),
                   cone(p, (.12 * side, 1.3, 0), (.15 * side, .73, 0), .12, .07),
                   cone(p, (.15 * side, .73, 0), (.16 * side, .1, 0), .072, .05),
                   cone(p, (.16 * side, .07, -.05), (.17 * side, .05, .17), .06, .05)]
    distance = shapes[0]
    for other in shapes[1:]:
        h = np.clip(.5 + .5 * (other - distance) / .03, 0, 1)
        distance = other + (distance - other) * h - .03 * h * (1 - h)
    return distance


_body = []


def body_skin():
    """A closed figure of body size in the 26 regions, each the faces nearest one of 26 spread points."""
    if not _body:
        points, faces = surface_nets(figure, (-.6, -.04, -.3), (.6, 2.72, .3), .0243)
        names = json.loads((TOOLS / "contracts" / "human_rig.json").read_text(encoding="utf-8"))["regions"]
        middle = points[faces].mean(1)
        seeds = [0]
        away = np.linalg.norm(middle - middle[0], axis=1)
        for _ in range(len(names) - 1):
            seeds.append(int(away.argmax()))
            away = np.minimum(away, np.linalg.norm(middle - middle[seeds[-1]], axis=1))
        nearest = np.stack([np.linalg.norm(middle - middle[s], axis=1) for s in seeds], 1).argmin(1)
        groups = [(str(name), np.flatnonzero(nearest == i)) for i, name in enumerate(names)]
        _body.append(make_skin(points, faces, groups))
    return _body[0]


def grid_faces(rows, columns):
    i = (np.arange(rows - 1)[:, None] * columns + np.arange(columns - 1)[None]).ravel()
    return np.concatenate([np.stack([i, i + columns, i + columns + 1], 1), np.stack([i, i + columns + 1, i + 1], 1)])


def coil_skin(turns=2.5):
    """A flat ribbon wound upwards: seen from above its turns lie on one another."""
    angle = np.linspace(0, turns * 2 * np.pi, int(turns * 40) + 1)
    radius = np.linspace(.6, 1.0, 5)
    r, a = np.meshgrid(radius, angle)
    points = np.stack([r * np.cos(a), .05 * a, r * np.sin(a)], -1).reshape(-1, 3)
    faces = grid_faces(len(angle), len(radius))
    if normals_of(points, faces)[:, 1].mean() < 0:
        faces = faces[:, ::-1]
    return make_skin(points, faces)


def sheet_skin(quads=8, side=10.0, groups=None):
    """A flat square in the XZ plane that faces up."""
    line = np.linspace(0, side, quads + 1)
    x, z = np.meshgrid(line, line)
    points = np.stack([x, np.zeros_like(x), z], -1).reshape(-1, 3)
    faces = grid_faces(quads + 1, quads + 1)
    if normals_of(points, faces)[:, 1].mean() < 0:
        faces = faces[:, ::-1]
    return make_skin(points, faces, groups)


def quad_groups(quads):
    half = quads * quads
    return [(f"q{i}", np.array([i, i + half])) for i in range(half)]


def sliver_skin(alone=False):
    """A sheet of two triangles and one triangle without area: three points on one edge of the sheet."""
    points = [(0, 0, 0), (0, 0, 1), (1, 0, 1), (1, 0, 0), (.5, 0, 0)]
    faces = [(0, 1, 2), (0, 2, 3), (0, 3, 4)]
    groups = (("sheet", np.array([0, 1])), ("sliver", np.array([2]))) if alone else None
    return make_skin(points, faces, groups)


# what a result must hold ----------------------------------------------------------------------

def cover(corners, size):
    """Per triangle in texel coordinates: face, texel number, barycentrics, and whether the centre is strictly inside."""
    lo = np.clip(np.ceil(corners.min(1) - .5), 0, size).astype(int)
    hi = np.clip(np.floor(corners.max(1) - .5) + 1, 0, size).astype(int)
    span = np.maximum(hi - lo, 0)
    count = span[:, 0] * span[:, 1]
    face = np.repeat(np.arange(len(corners)), count)
    k = np.arange(len(face)) - np.repeat(np.cumsum(count) - count, count)
    px = lo[face, 0] + k % np.maximum(span[face, 0], 1)
    py = lo[face, 1] + k // np.maximum(span[face, 0], 1)
    a, b, c = corners[face, 0], corners[face, 1], corners[face, 2]
    point = np.stack([px + .5, py + .5], 1)
    cross = lambda u, v: u[:, 0] * v[:, 1] - u[:, 1] * v[:, 0]
    area = cross(b - a, c - a)
    area = np.where(np.abs(area) < 1e-12, np.nan, area)
    with np.errstate(invalid="ignore"):
        bary = np.stack([cross(c - b, point - b), cross(a - c, point - c), cross(b - a, point - a)], 1) / area[:, None]
        near = (bary >= -1e-9).all(1)
        strict = (bary > 1e-9).all(1)
    return face[near], (py * size + px)[near], bary[near], strict[near]


def patches_of(faces, count):
    """A patch number per face: faces that share a vertex belong to one patch."""
    root = np.arange(count)
    while True:
        low = root[faces].min(1)
        fresh = root.copy()
        for corner in range(3):
            np.minimum.at(fresh, faces[:, corner], low)
        fresh = fresh[fresh]
        if np.array_equal(fresh, root):
            return root[faces[:, 0]]
        root = fresh


def verify(skin, size, mesh, texels, gutter=4):
    order = np.concatenate([np.asarray(g, int) for _, g in skin.groups])
    faces = np.asarray(mesh.faces)
    expect(faces.shape == (len(order), 3), f"{len(faces)} faces for {len(order)}")
    ends = np.cumsum([len(g) for _, g in skin.groups])
    parts = tuple((name, int(end - len(g)), int(end)) for (name, g), end in zip(skin.groups, ends))
    expect(tuple(mesh.parts) == parts, "parts do not follow the groups")
    expect(np.array_equal(mesh.positions[faces], skin.positions[skin.faces[order]]), "faces moved or out of group order")

    # doubled vertices: each new one stands for one old one and takes its normal and weights
    old = np.full(len(mesh.positions), -1)
    old[faces.ravel()] = skin.faces[order].ravel()
    expect((old >= 0).all(), "a vertex no face uses")
    expect(np.array_equal(old[faces], skin.faces[order]), "one vertex stands for two")
    expect(np.array_equal(mesh.normals, skin.normals[old]), "normals changed")
    expect(np.array_equal(mesh.weights.joints, skin.weights.joints[old]), "joints changed")
    expect(np.array_equal(mesh.weights.weights, skin.weights.weights[old]), "weights changed")
    group_of = np.repeat(np.arange(len(skin.groups)), [len(g) for _, g in skin.groups])
    seen = np.full(len(mesh.positions), -1)
    seen[faces.ravel()] = np.repeat(group_of, 3)
    expect((seen[faces] == group_of[:, None]).all(), "a vertex is shared across groups")

    uvs = np.asarray(mesh.uvs)
    expect(uvs.shape == (len(mesh.positions), 2) and np.isfinite(uvs).all(), "uvs are not finite pairs")
    expect(uvs.min() >= 0 and uvs.max() <= 1, "uvs outside the atlas")

    # stretch: how much less than the atlas density any direction on a face gets
    pixel = uvs[faces] * size
    corner = mesh.positions[faces]
    e1, e2 = corner[:, 1] - corner[:, 0], corner[:, 2] - corner[:, 0]
    length = np.linalg.norm(e1, axis=1)
    cross = np.linalg.norm(np.cross(e1, e2), axis=1)
    longest = np.maximum(length, np.maximum(np.linalg.norm(e2, axis=1), np.linalg.norm(e2 - e1, axis=1)))
    real = cross > 1e-9 * longest ** 2
    expect(real.any(), "no face with area")
    local = np.zeros((int(real.sum()), 2, 2))
    local[:, 0, 0] = length[real]
    local[:, 0, 1] = np.einsum("fi,fi->f", e1[real], e2[real]) / length[real]
    local[:, 1, 1] = cross[real] / length[real]
    edges = np.stack([pixel[:, 1] - pixel[:, 0], pixel[:, 2] - pixel[:, 0]], 2)[real]
    values = np.linalg.svd(edges @ np.linalg.inv(local), compute_uv=False)
    density = values[:, 0].max()
    stretch = density / max(values[:, 1].min(), 1e-30)
    expect(stretch <= 2.0 + 1e-6, f"stretch {stretch:.3f}")

    # texels
    face, number, bary, strict = cover(pixel, size)
    twice = np.bincount(number[strict], minlength=size * size)
    expect(twice.max(initial=0) <= 1, f"{int((twice > 1).sum())} texels with two faces")
    xy = np.asarray(texels.xy)
    expect(xy.ndim == 2 and xy.shape[1] == 2 and xy.dtype.kind in "iu", "xy is not whole (N,2)")
    expect(texels.size == size, "wrong size of texels")
    rows = len(xy)
    expect(len(texels.positions) == len(texels.normals) == len(texels.chart) == rows, "texel columns differ in length")
    expect(rows and xy.min() >= 0 and xy.max() < size, "texels outside the atlas")
    own = xy[:, 1] * size + xy[:, 0]
    expect(len(np.unique(own)) == rows, "a texel is listed twice")
    expect(np.isin(number[strict], own).all(), "a covered texel is missing")
    expect(np.isin(own, number).all(), "a texel no face covers")
    row_of = np.full(size * size, -1)
    row_of[own] = np.arange(rows)
    f, at, b = face[strict], row_of[number[strict]], bary[strict]
    place = np.einsum("tk,tkd->td", b, mesh.positions[faces[f]])
    expect(np.abs(texels.positions[at] - place).max(initial=0) < 1e-6, "a texel has the wrong position")
    names = np.array([name for name, _ in skin.groups])
    expect((texels.chart["name"][at] == names[group_of[f]]).all(), "a texel has the wrong chart name")
    expect((texels.chart["material"] == "").all(), "a material")
    expect(np.allclose(texels.chart["u"], (xy[:, 0] + .5) / size) and np.allclose(texels.chart["v"], (xy[:, 1] + .5) / size),
           "u and v are not the place in the atlas")
    expect(np.allclose(np.linalg.norm(texels.normals, axis=1), 1), "normals of texels are not unit")

    # gutter between patches and to the edge of the atlas
    patch = patches_of(faces, len(mesh.positions))
    image = np.full((size, size), -1)
    image[number // size, number % size] = patch[face]
    for dy in range(0, gutter + 1):
        for dx in range(-gutter, gutter + 1):
            one = image[:size - dy, max(-dx, 0):size - max(dx, 0)]
            other = image[dy:, max(dx, 0):size - max(-dx, 0)]
            expect(not ((one >= 0) & (other >= 0) & (one != other)).any(), f"patches closer than the gutter at {dx},{dy}")
    edge = gutter // 2
    expect(xy.min() >= edge and xy.max() < size - edge, "a texel in the gutter at the edge")
    return len(np.unique(patch))


def same(one, other):
    (mesh_a, texels_a), (mesh_b, texels_b) = one, other
    pairs = [(mesh_a.faces, mesh_b.faces), (mesh_a.uvs, mesh_b.uvs), (mesh_a.positions, mesh_b.positions),
             (texels_a.xy, texels_b.xy), (texels_a.positions, texels_b.positions), (texels_a.chart, texels_b.chart)]
    return all(a.dtype == b.dtype and a.shape == b.shape and a.tobytes() == b.tobytes() for a, b in pairs)


# cases ----------------------------------------------------------------------------------------

@case
def body():
    skin = body_skin()
    expect(15000 <= len(skin.faces) <= 18000 and len(skin.groups) == 26, f"made mesh: {len(skin.faces)} faces")
    expect(min(len(g) for _, g in skin.groups) > 0, "an empty region")
    start = time.process_time()
    mesh, texels = unwrap(skin, 512, gutter=4)
    seconds = time.process_time() - start
    expect(seconds < BODY_SECONDS, f"took {seconds:.1f} s")
    verify(skin, 512, mesh, texels)
    expect(len(texels.xy) > .25 * 512 * 512, f"only {len(texels.xy)} texels used")


@case
def same_bytes_again():
    skin = body_skin()
    expect(same(unwrap(skin, 512), unwrap(skin, 512)), "two runs differ")


@case
def coil():
    skin = coil_skin()
    mesh, texels = unwrap(skin, 256)
    expect(verify(skin, 256, mesh, texels) >= 2, "the coil was not halved")


@case
def long_coil():
    skin = coil_skin(6)
    mesh, texels = unwrap(skin, 512)
    expect(verify(skin, 512, mesh, texels) >= 4, "the coil was not halved")


@case
def input_is_not_changed():
    skin = coil_skin()
    before = [a.copy() for a in (skin.positions, skin.normals, skin.faces, skin.weights.joints, skin.weights.weights)]
    unwrap(skin, 256)
    after = (skin.positions, skin.normals, skin.faces, skin.weights.joints, skin.weights.weights)
    expect(all(np.array_equal(a, b) for a, b in zip(before, after)), "an argument was changed")


@case
def sheet():
    skin = sheet_skin()
    mesh, texels = unwrap(skin, 128)
    expect(verify(skin, 128, mesh, texels) == 1, "a flat sheet is one patch")
    expect(len(texels.xy) > .7 * 128 * 128, f"a lone square should fill the atlas, got {len(texels.xy)} texels")


@case
def groups_and_gutters():
    skin = sheet_skin(quads=4, groups=quad_groups(4))
    for gutter in (0, 2, 4, 8):
        mesh, texels = unwrap(skin, 128, gutter=gutter)
        expect(verify(skin, 128, mesh, texels, gutter) == 16, "one patch a group")


@case
def faces_keep_group_order():
    groups = (("far", np.array([5, 1, 7, 3])), ("near", np.array([6, 0, 2, 4])))
    skin = sheet_skin(quads=2, groups=groups)
    mesh, texels = unwrap(skin, 64)
    verify(skin, 64, mesh, texels)


@case
def atlas_too_small():
    for skin, size in ((sheet_skin(quads=8, groups=quad_groups(8)), 32), (sheet_skin(), 4)):
        try:
            unwrap(skin, size)
        except ShapeError:
            continue
        raise AssertionError(f"no ShapeError at {size} texels")


@case
def every_direction():
    points, faces = surface_nets(lambda p: np.linalg.norm(p, axis=-1) - .5, (-.6, -.6, -.6), (.6, .6, .6), .08)
    skin = make_skin(points, faces)
    mesh, texels = unwrap(skin, 256)
    expect(verify(skin, 256, mesh, texels) >= 6, "a ball needs six directions")


@case
def face_without_area():
    skin = sliver_skin()
    mesh, texels = unwrap(skin, 64)
    expect(verify(skin, 64, mesh, texels) == 1, "the face without area did not join its neighbour")


@case
def face_without_area_alone_in_its_group():
    skin = sliver_skin(alone=True)
    mesh, texels = unwrap(skin, 64)
    verify(skin, 64, mesh, texels)


@case
def bad_input():
    good = sheet_skin(quads=2)
    w = good.weights
    positions = good.positions.copy()
    positions[0, 0] = np.nan
    normals = good.normals.copy()
    normals[0, 0] = np.inf
    faces = good.faces.copy()
    faces[0, 0] = len(good.positions)
    negative = good.faces.copy()
    negative[0, 0] = -1
    every = np.arange(len(good.faces))
    bad = {
        "nan position": Skin(positions, good.normals, good.faces, w, good.groups),
        "infinite normal": Skin(good.positions, normals, good.faces, w, good.groups),
        "index too high": Skin(good.positions, good.normals, faces, w, good.groups),
        "negative index": Skin(good.positions, good.normals, negative, w, good.groups),
        "no face": Skin(good.positions, good.normals, good.faces[:0], w, ()),
        "face in no group": Skin(good.positions, good.normals, good.faces, w, (("a", every[1:]),)),
        "face in two groups": Skin(good.positions, good.normals, good.faces, w, (("a", every), ("b", every[:1]))),
        "group of an unknown face": Skin(good.positions, good.normals, good.faces, w, (("a", every + 1),)),
        "fewer weights": Skin(good.positions, good.normals, good.faces, Weights(w.joints[1:], w.weights[1:]), good.groups),
        "fewer normals": Skin(good.positions, good.normals[1:], good.faces, w, good.groups),
        "only faces without area": make_skin([(0, 0, 0), (1, 0, 0), (2, 0, 0)], [(0, 1, 2)]),
    }
    for name, skin in bad.items():
        try:
            unwrap(skin, 64)
        except ShapeError:
            continue
        raise AssertionError(f"{name}: no ShapeError")
    for size, gutter in ((0, 4), (64, -1)):
        try:
            unwrap(good, size, gutter=gutter)
        except ShapeError:
            continue
        raise AssertionError(f"size {size}, gutter {gutter}: no ShapeError")


def full_sizes():
    for size in (256, 1024):
        skin = body_skin()
        mesh, texels = unwrap(skin, size)
        verify(skin, size, mesh, texels)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN")
    options = parser.parse_args()
    cases = dict(CASES)
    if options.full:
        cases["body-other-sizes"] = full_sizes
    if options.only:
        cases = {name: run for name, run in cases.items() if fnmatch.fnmatch(name, options.only)}
        if not cases:
            print(f"no case matches {options.only!r}")
            return 2
    problems = 0
    for name, run in cases.items():
        try:
            run()
        except Exception as error:
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {error}")
    print(f"artkit flatten: {problems} problems in {len(cases)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
