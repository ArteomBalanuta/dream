"""Atlas and light of the art library: layout and build_mesh of artkit.charts, occlusion and raster of artkit.light.

Usage: python check_artkit_atlas.py [--full] [--only PATTERN]
--full also times occlusion for 60,000 texels and 20,000 triangles.
"""
import argparse
import fnmatch
import importlib
import math
import sys
import time
from pathlib import Path

GATE = "quick"

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

import numpy as np  # noqa: E402

from contracts import artkit as kit  # noqa: E402
from contracts.artkit import Chart, Layout, Mesh, ShapeError, Texels, Weights  # noqa: E402

failures: list[str] = []


def charts_module():
    return importlib.import_module("artkit.charts")


def light_module():
    return importlib.import_module("artkit.light")


def expect(condition, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def refused(call, what: str) -> None:
    try:
        call()
    except ShapeError:
        return
    raise AssertionError(f"{what}: no ShapeError")


# made-up charts ------------------------------------------------------------------------------

def one_row(joint: int = 3) -> Weights:
    return Weights(np.array([[joint, 0, 0, 0]]), np.array([[1.0, 0, 0, 0]]))


def chart(name: str, points, normals, material: str = "steel", weights=None, wrap: bool = False) -> Chart:
    return Chart(name, np.asarray(points, float), np.asarray(normals, float), material, weights or one_row(), 0, wrap)


def flat(name: str, width: float, height: float, rows: int = 4, cols: int = 5, origin=(0, 0, 0), **more) -> Chart:
    """A rectangle in a plane of constant z that faces +z: columns go to +x, rows to +y."""
    u, v = np.meshgrid(np.linspace(0, 1, cols), np.linspace(0, 1, rows))
    points = np.stack([u * width, v * height, np.zeros_like(u)], -1) + np.asarray(origin, float)
    return chart(name, points, np.broadcast_to([0.0, 0.0, 1.0], points.shape), **more)


def tube(name: str, radius: float, height: float, rows: int = 5, cols: int = 21, turn: float = 2 * math.pi,
         top: float | None = None) -> Chart:
    """Around the y axis, outward; `top` is the radius of the last row."""
    a, v = np.meshgrid(np.linspace(0, turn, cols), np.linspace(0, 1, rows))
    r = radius + ((radius if top is None else top) - radius) * v
    points = np.stack([r * np.sin(a), v * height, r * np.cos(a)], -1)
    normals = np.stack([np.sin(a), np.zeros_like(a), np.cos(a)], -1)
    return chart(name, points, normals, wrap=turn >= 2 * math.pi)


def gap(a, b) -> int:
    """Texels between two rectangles, negative when they overlap."""
    return max(max(a[0], b[0]) - min(a[0] + a[2], b[0] + b[2]), max(a[1], b[1]) - min(a[1] + a[3], b[1] + b[3]))


def many() -> list[Chart]:
    return [flat(f"p{i}", .1 + .03 * (i % 5), .1 + .05 * (i % 3)) for i in range(17)] + [tube("arm", .1, .6)]


# layout --------------------------------------------------------------------------------------

def layout_places() -> None:
    layout = charts_module().layout
    pieces = many()
    for size, gutter in ((128, 2), (256, 4), (512, 8)):
        found = layout(pieces, size)
        expect(found.size == size and set(found.rects) == {c.name for c in pieces}, f"{size}: wrong names or size")
        rects = list(found.rects.values())
        for x, y, w, h in rects:
            inside = x >= gutter // 2 and y >= gutter // 2 and x + w <= size - gutter // 2 and y + h <= size - gutter // 2
            expect(inside and w >= 2 and h >= 2, f"{size}: {(x, y, w, h)} leaves the atlas or its margin")
        closest = min(gap(a, b) for i, a in enumerate(rects) for b in rects[i + 1:])
        expect(closest >= gutter, f"{size}: two charts are {closest} texels apart, the gutter is {gutter}")
        expect(sum(w * h for _, _, w, h in rects) > .35 * size * size, f"{size}: the atlas is mostly empty")
    expect(layout(pieces[::-1], 256).rects == layout(pieces, 256).rects, "the order of the charts changes the places")


def layout_by_surface() -> None:
    layout = charts_module().layout
    rects = layout([flat("big", .8, .4), flat("small", .4, .2), tube("ring", .2, .3)], 256).rects
    big, small, ring = rects["big"], rects["small"], rects["ring"]
    expect(abs(big[2] - 2 * small[2]) <= 1 and abs(big[3] - 2 * small[3]) <= 1, f"not by size: {big} and {small}")
    expect(abs(ring[2] / big[2] - 2 * math.pi * .2 / .8) < .04, f"not by the way round: {ring} and {big}")
    coarse = [flat("plate", .5, .3, 6, 9), tube("round", .2, .4, 7, 21), tube("part", .25, .2, 5, 13, math.pi)]
    fine = [flat("plate", .5, .3, 3, 2), tube("round", .2, .4, 3, 11), tube("part", .25, .2, 2, 7, math.pi)]
    expect(layout(coarse, 256) == layout(fine, 256), f"fewer points, other places: {layout(fine, 256).rects}")


def layout_refuses() -> None:
    layout = charts_module().layout
    refused(lambda: layout([flat("a", 1, 1), flat("a", 1, 1)], 256), "two charts with one name")
    refused(lambda: layout([], 256), "no chart")
    refused(lambda: layout([flat(f"p{i}", 1, 1) for i in range(40)], 16), "a full atlas")
    refused(lambda: layout([flat("a", math.nan, 1)], 256), "a point that is not a number")
    refused(lambda: layout([flat("a", 0, 0)], 256), "a chart without a surface")
    refused(lambda: layout([flat("a", 1, 1, rows=1)], 256), "a grid of one row")


# build_mesh ----------------------------------------------------------------------------------

def mesh_faces() -> None:
    charts = charts_module()
    pieces = [tube("round", .2, .4), flat("plate", .3, .2, origin=(1, 0, 0), material="gold")]
    place = charts.layout(pieces, 256)
    mesh, _ = charts.build_mesh(pieces, place)
    expect(mesh.parts == (("round", 0, 160), ("plate", 160, 184)), f"parts {mesh.parts}")
    expect(mesh.faces.dtype == np.int64 and len(mesh.faces) == 184, f"{len(mesh.faces)} faces, {mesh.faces.dtype}")
    corners = mesh.positions[mesh.faces]
    facing = (np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]) * mesh.normals[mesh.faces].sum(1))
    expect((facing.sum(1) > 0).all(), "a face is not counter-clockwise seen from outside")
    for name, first, end in mesh.parts:
        x, y, w, h = place.rects[name]
        uv = mesh.uvs[mesh.faces[first:end]].reshape(-1, 2) * 256
        expect(np.allclose(uv.min(0), (x, y)) and np.allclose(uv.max(0), (x + w, y + h)), f"{name}: UV {uv.min(0)}")
    expect(len(mesh.positions) == len(mesh.normals) == len(mesh.uvs) == len(mesh.weights.joints), "row counts differ")


def mesh_places_by_grid() -> None:
    charts = charts_module()
    full = [flat("plate", .3, .2, 5, 9), tube("round", .2, .4, 5, 21)]
    half = [flat("plate", .3, .2, 3, 5), tube("round", .2, .4, 3, 11)]
    place = charts.layout(full, 256)
    meshes = [charts.build_mesh(pieces, place)[0] for pieces in (full, half)]
    corners = []
    for mesh in meshes:
        of = {}
        for name, first, end in mesh.parts:
            used = np.unique(mesh.faces[first:end])
            uv = mesh.uvs[used]
            of[name] = [mesh.positions[used][np.abs(uv - at).sum(1).argmin()].tolist() + at.tolist()
                        for at in (uv.min(0), uv.max(0), np.array([uv.min(0)[0], uv.max(0)[1]]))]
        corners.append(of)
    for name in ("plate", "round"):
        expect(np.allclose(corners[0][name], corners[1][name]), f"{name}: the corners move with the density")
    uv = meshes[1].uvs[:5] * 256
    x, y, w, h = place.rects["plate"]
    expect(np.allclose(uv[:, 0], x + np.arange(5) / 4 * w) and np.allclose(uv[:, 1], y), f"UV of a row {uv}")


def mesh_caps() -> None:
    charts = charts_module()
    cone = tube("cone", .2, .3, 3, 9, top=0.0)
    cone.points[-1] += np.random.default_rng(1).normal(0, 1e-12, cone.points[-1].shape)
    mesh, texels = charts.build_mesh([cone], charts.layout([cone], 128))
    expect(len(mesh.faces) == 24, f"{len(mesh.faces)} faces: the triangles without area stay")
    _, joined = np.unique(mesh.positions.round(8) + 0.0, axis=0, return_inverse=True)
    edges = np.sort(joined[mesh.faces][:, [[0, 1], [1, 2], [2, 0]]].reshape(-1, 2), axis=1)
    _, uses = np.unique(edges, axis=0, return_counts=True)
    expect((uses == 1).sum() == 8 and (uses <= 2).all(), "the cone is not closed but for its rim")
    w, h = charts.layout([cone], 128).rects["cone"][2:]
    expect(.5 * w * h < len(texels.xy) < w * h, f"{len(texels.xy)} texels of {w}x{h}: left-out faces own none")
    refused(lambda: charts.build_mesh([flat("a", 1, 0)], Layout(64, {"a": (2, 2, 8, 8)})), "no face is left")


def mesh_weights() -> None:
    charts = charts_module()
    each = Weights(np.tile([[1, 2, 0, 0]], (20, 1)), np.tile([[.25, .75, 0, 0]], (20, 1)))
    each.joints[:, 0] = np.arange(20)
    pieces = [flat("own", .3, .2, weights=each), flat("one", .3, .2, weights=one_row(7))]
    mesh, _ = charts.build_mesh(pieces, charts.layout(pieces, 128))
    expect((mesh.weights.joints[:20] == each.joints).all() and (mesh.weights.weights[:20] == each.weights).all(),
           "rows of their own are not kept")
    expect((mesh.weights.joints[20:] == [7, 0, 0, 0]).all() and (mesh.weights.weights[20:] == [1, 0, 0, 0]).all(),
           "one row is not spread")
    wrong = flat("bad", .3, .2, weights=Weights(np.zeros((3, 4), int), np.tile([1.0, 0, 0, 0], (3, 1))))
    refused(lambda: charts.build_mesh([wrong], charts.layout([wrong], 128)), "3 rows of weights for 20 points")


def mesh_unknown_and_left_out() -> None:
    charts = charts_module()
    pieces = [flat("a", .3, .2), flat("b", .3, .2, origin=(1, 0, 0))]
    place = charts.layout(pieces, 128)
    mesh, texels = charts.build_mesh(pieces[1:], place)
    expect(mesh.parts == (("b", 0, 24),) and set(texels.chart["name"]) == {"b"}, "a chart left out is not fine")
    refused(lambda: charts.build_mesh([flat("c", .3, .2)], place), "a chart the layout does not know")
    refused(lambda: charts.build_mesh([pieces[0], pieces[0]], place), "one chart twice")
    refused(lambda: charts.build_mesh([], place), "no chart")


def mesh_texels() -> None:
    charts = charts_module()
    pieces = [flat("plate", .5, .3, material="gold"), flat("back", .2, .2, origin=(1, 0, 0), material="leather")]
    place = charts.layout(pieces, 128)
    _, texels = charts.build_mesh(pieces, place)
    expect(texels.size == 128 and texels.chart.dtype.names == ("name", "material", "u", "v"), "wrong fields")
    expect(texels.xy.shape == (len(texels.chart), 2) and texels.xy.dtype.kind == "i", "xy")
    expect(len(np.unique(texels.xy, axis=0)) == len(texels.xy), "a texel has two owners")
    for name, material, width, height, left in (("plate", "gold", .5, .3, 0), ("back", "leather", .2, .2, 1)):
        x, y, w, h = place.rects[name]
        mine = texels.chart["name"] == name
        expect(mine.sum() == w * h, f"{name}: {mine.sum()} texels of {w}x{h}, also those on the shared edges")
        expect((texels.chart["material"][mine] == material).all(), f"{name}: material")
        u, v = texels.chart["u"][mine], texels.chart["v"][mine]
        expect(np.allclose(u, (texels.xy[mine, 0] + .5 - x) / w) and np.allclose(v, (texels.xy[mine, 1] + .5 - y) / h),
               f"{name}: u, v are not the place of the texel's middle in the grid")
        expect(np.allclose(texels.positions[mine], np.stack([left + u * width, v * height, 0 * u], 1)), f"{name}: place")
        expect(np.allclose(texels.normals[mine], [0, 0, 1]), f"{name}: normal")
    around = tube("round", .2, .4)
    _, texels = charts.build_mesh([around], charts.layout([around], 128))
    expect(np.allclose(np.linalg.norm(texels.normals, axis=1), 1), "normals of texels are not unit vectors")


# raster --------------------------------------------------------------------------------------

TWO = np.array([[0, 0, 5], [8, 0, 5], [0, 8, 5], [0, 0, 2], [4, 0, 2], [0, 4, 2]], float)


def raster_nearer_wins() -> None:
    raster = light_module().raster
    for faces in ([[0, 1, 2], [3, 4, 5]], [[0, 2, 1], [3, 5, 4]]):
        tri, bary, depth = raster(TWO, np.array(faces), np.eye(4), 10, 9)
        expect(tri.shape == depth.shape == (9, 10) and bary.shape == (9, 10, 3), "shapes")
        expect(tri[0, 0] == 1 and depth[0, 0] == 2 and tri[1, 5] == 0 and depth[1, 5] == 5, "the nearer is not in front")
        expect(tri[8, 9] == -1 and depth[8, 9] == np.inf, "an empty pixel")
        y, x = np.nonzero(tri >= 0)
        at = np.einsum("nk,nkc->nc", bary[y, x], TWO[np.array(faces)[tri[y, x]]])
        expect(np.allclose(at, np.stack([x + .5, y + .5, depth[y, x]], 1)), "barycentrics miss the pixel's middle")


def raster_shared_edge() -> None:
    raster = light_module().raster
    square = np.array([[1, 1, 0], [7, 1, 0], [7, 7, 0], [1, 7, 0]], float)
    faces = np.array([[0, 1, 2], [0, 2, 3]])
    first, second = raster(square, faces, np.eye(4), 8, 8), raster(square, faces, np.eye(4), 8, 8)
    expect((first[0][1:7, 1:7] >= 0).all() and (first[0] >= 0).sum() == 36, "holes or spill along the edges")
    expect(all((a == b).all() for a, b in zip(first, second)), "two runs differ")


def raster_view() -> None:
    raster = light_module().raster
    square = np.array([[0, 0, 0], [1, 0, 0], [1, 1, 0], [0, 1, 0]], float)
    view = np.array([[4, 0, 0, 2], [0, -4, 0, 6], [0, 0, 1, 3], [0, 0, 0, 1]], float)
    tri, _, depth = raster(square, np.array([[0, 1, 2], [0, 2, 3]]), view, 16, 16)
    expect((tri[2:6, 2:6] >= 0).all() and (tri >= 0).sum() == 16 and np.allclose(depth[2:6, 2:6], 3), "the view")
    tri = raster(square * 100 - 50, np.array([[0, 1, 2], [0, 2, 3]]), np.eye(4), 6, 4)[0]
    expect((tri >= 0).all(), "a triangle larger than the picture")


def raster_refuses() -> None:
    raster = light_module().raster
    face = np.array([[0, 1, 2]])
    refused(lambda: raster(TWO * math.nan, face, np.eye(4), 4, 4), "not a number")
    refused(lambda: raster(TWO, np.array([[0, 1, 6]]), np.eye(4), 4, 4), "an index out of range")
    refused(lambda: raster(TWO, np.array([[0, 1, -1]]), np.eye(4), 4, 4), "a negative index")
    refused(lambda: raster(TWO, face, np.eye(4), 0, 4), "no width")
    tri = raster(TWO, np.zeros((0, 3), int), np.eye(4), 4, 4)[0]
    expect((tri == -1).all(), "no faces give an empty picture")


# occlusion -----------------------------------------------------------------------------------

def built(pieces, size: int = 128):
    charts = charts_module()
    return charts.build_mesh(pieces, charts.layout(pieces, size))


def corner() -> list[Chart]:
    """A floor in z = 0 facing +z, with a wall on its edge x = 0 that faces +x."""
    floor = flat("floor", 1, 1, 9, 9)
    u, v = np.meshgrid(np.linspace(0, 1, 9), np.linspace(0, 1, 9))
    points = np.stack([0 * u, u, v], -1)
    return [floor, chart("wall", points, np.broadcast_to([1.0, 0, 0], points.shape))]


def occlusion_open_plane() -> None:
    occlusion = light_module().occlusion
    for turn in (0.0, .4, 1.3):
        plate = flat("plate", 1, .7)
        c, s = math.cos(turn), math.sin(turn)
        m = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]]) @ np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
        mesh, texels = built([chart("plate", plate.points @ m.T, plate.normals @ m.T)])
        got = occlusion(texels, [mesh])
        expect(got.shape == (len(texels.xy),) and (got == 1).all(), f"a lone plane turned {turn}: {got.min()}")
    expect((occlusion(texels, []) == 1).all(), "nothing occludes")


def occlusion_corner() -> None:
    occlusion = light_module().occlusion
    mesh, texels = built(corner())
    floor = texels.chart["name"] == "floor"
    x = texels.positions[floor, 0]
    got = occlusion(texels, [mesh])
    expect((got >= 0).all() and (got <= 1).all(), "outside 0..1")
    near, far = got[floor][x < .08].mean(), got[floor][x > .9].mean()
    expect(near < .7 and far > .85, f"corner {near:.2f}, away from it {far:.2f}")
    turned = Mesh(mesh.positions, mesh.normals, mesh.uvs, mesh.faces[:, ::-1], mesh.weights, mesh.parts)
    expect((occlusion(texels, [turned]) == got).all(), "the back of an occluder does not block")
    expect((occlusion(texels, [mesh]) == got).all(), "two runs differ")
    refused(lambda: occlusion(texels, [mesh], directions=0), "no direction")


def occlusion_cover() -> None:
    """A lid a layer's step above a plane darkens it: the bias is smaller than a layer."""
    occlusion = light_module().occlusion
    mesh, texels = built([flat("under", 1, 1)])
    lid, _ = built([flat("lid", 1.2, 1.2, origin=(-.1, -.1, .016))])
    body, _ = built([flat("far", .1, .1, origin=(0, 0, -2.5))])
    got = occlusion(texels, [mesh, lid, body])
    middle = np.abs(texels.positions[:, :2] - .5).max(1) < .3
    expect(got[middle].max() < .1, f"under a lid: {got[middle].max():.2f}")


def occlusion_convex() -> None:
    """A curved surface of flat facets with smooth normals hides next to nothing of itself."""
    occlusion = light_module().occlusion
    a, b = np.meshgrid(np.linspace(0, 2 * math.pi, 9), np.linspace(-math.pi / 2, math.pi / 2, 5))
    points = .3 * np.stack([np.cos(b) * np.sin(a), np.sin(b), np.cos(b) * np.cos(a)], -1)
    for piece in (tube("round", .2, .6, 4, 9), chart("ball", points, points / .3, wrap=True)):
        mesh, texels = built([piece], 256)
        got = occlusion(texels, [mesh])
        expect(got.min() > .83 and got.mean() > .97, f"{piece.name}: min {got.min():.2f}, mean {got.mean():.3f}")


# the time of a large bake --------------------------------------------------------------------

def occlusion_by_joints() -> None:
    """A piece is of an arm when its main joint hangs on that arm in the rig; what it is called says nothing."""
    charts, light = charts_module(), light_module()
    rig = kit.load_rig()
    body = kit.body_mesh(kit.load_body_form())

    def shade(name: str, joint: str, x: float, y: float) -> np.ndarray:
        """A small plate that faces the side of the body, close to it."""
        weights = one_row(rig.joints.index(joint))
        piece = flat(name, .14, .2, origin=(x, y, .06), weights=weights)
        mesh, texels = charts.build_mesh([piece], charts.layout([piece], 64))
        return light.occlusion(texels, [mesh, body], directions=32)

    # where the body's own upper arm stands between the plate and the light
    for joint, x in (("hand-l", .36), ("upperarm-l", .22), ("shoulder-half-l", .22), ("upperarm-r", -.36)):
        side = joint[-1]
        named = shade(f"main.upperarm-{side}", joint, x, 1.6)
        other = shade("main.guard", joint, x, 1.6)
        expect((named == other).all(), f"{joint}: the name changes the shade by {np.abs(named - other).max():.2f}")
    # and a piece of the trunk is none of an arm, whatever it is called
    named, other = shade("main.cap-l", "spine2", .22, 1.6), shade("main.breast", "spine2", .22, 1.6)
    expect((named == other).all(), f"spine2: the name changes the shade by {np.abs(named - other).max():.2f}")
    arm = shade("main.guard", "upperarm-l", .22, 1.6)
    expect(np.abs(arm - other).max() > .05, "the made pieces cannot tell an arm from the trunk")


def occlusion_time() -> None:
    occlusion = light_module().occlusion
    around = tube("round", .4, 2.6, 101, 101)
    mesh = Mesh(around.points.reshape(-1, 3), around.normals.reshape(-1, 3), np.zeros((101 * 101, 2)),
                np.array([f for r in range(100) for c in range(100) for i in [r * 101 + c]
                          for f in ((i, i + 1, i + 102), (i, i + 102, i + 101))]), None, ())
    pick = np.random.default_rng(0).integers(0, 101 * 101, 60000)
    texels = Texels(np.zeros((60000, 2), int), mesh.positions[pick], mesh.normals[pick], np.zeros(60000), 512)
    started = time.perf_counter()
    got = occlusion(texels, [mesh])
    print(f"occlusion: 60000 texels, {len(mesh.faces)} triangles, {time.perf_counter() - started:.1f} s, "
          f"mean {got.mean():.2f}")
    expect(got.mean() > .7, "the outside of a tube is mostly open")


CASES = [layout_places, layout_by_surface, layout_refuses, mesh_faces, mesh_places_by_grid, mesh_caps, mesh_weights,
         mesh_unknown_and_left_out, mesh_texels, raster_nearer_wins, raster_shared_edge, raster_view, raster_refuses,
         occlusion_open_plane, occlusion_corner, occlusion_cover, occlusion_convex,
         occlusion_by_joints]
FULL_CASES = [occlusion_time]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN")
    options = parser.parse_args()
    cases = CASES + (FULL_CASES if options.full else [])
    if options.only:
        cases = [case for case in CASES + FULL_CASES if fnmatch.fnmatch(case.__name__, options.only)]
        if not cases:
            print(f"no case matches {options.only!r}")
            return 2
    for case in cases:
        try:
            case()
        except Exception as error:  # a case that breaks is a problem of that case, not of the check
            failures.append(f"{case.__name__}: {type(error).__name__}: {error}".replace("\n", " "))
    for line in failures:
        print("FAIL", line)
    print(f"artkit atlas: {len(failures)} problems in {len(cases)} cases")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
