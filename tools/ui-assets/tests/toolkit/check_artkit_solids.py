"""Holds artkit.field and artkit.solids to their rules: distances, closed outward surfaces and refused shapes.

Usage: python check_artkit_solids.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from contracts.artkit import Chart, ShapeError, Weights  # noqa: E402

GATE = "quick"
FULL = False
NAN = float("nan")

WEIGHTS = Weights(np.array([[3, 0, 0, 0]]), np.array([[1., 0., 0., 0.]]))


def field_module():
    return importlib.import_module("artkit.field")


def solids_module():
    return importlib.import_module("artkit.solids")


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def refused(call, what):
    try:
        call()
    except ShapeError:
        return
    raise AssertionError(f"{what} is not a ShapeError")


# meshes --------------------------------------------------------------------------------------

def grid_triangles(rows, cols):
    """The two triangles of every cell of a grid, wound so that column step x row step is the front."""
    at = np.arange(rows * cols).reshape(rows, cols)
    a, b, c, d = at[:-1, :-1].ravel(), at[:-1, 1:].ravel(), at[1:, 1:].ravel(), at[1:, :-1].ravel()
    return np.concatenate([np.stack([a, b, c], 1), np.stack([a, c, d], 1)])


def joined(points, faces):
    """One number per place, and no triangle with two corners in one place."""
    _, place = np.unique(np.round(points, 7), axis=0, return_inverse=True)
    place = place.reshape(-1)
    mapped = place[faces]
    real = ((mapped[:, 0] != mapped[:, 1]) & (mapped[:, 1] != mapped[:, 2]) & (mapped[:, 2] != mapped[:, 0]))
    return mapped[real], faces[real]


def edges(faces):
    return [(int(f[i]), int(f[(i + 1) % 3])) for f in faces for i in range(3)]


def open_edge_count(faces):
    """Directed edges without their one opposite; also an error when an edge is used twice the same way."""
    directed = edges(faces)
    expect(len(directed) == len(set(directed)), "two faces run one edge the same way")
    have = set(directed)
    return sum((b, a) not in have for a, b in directed)


def volume(points, faces):
    a, b, c = (points[faces[:, i]] - points.mean(0) for i in range(3))
    return float((a * np.cross(b, c)).sum() / 6)


def soup(charts):
    points, faces, offset = [], [], 0
    for chart in charts:
        rows, cols = chart.points.shape[:2]
        points.append(chart.points.reshape(-1, 3))
        faces.append(grid_triangles(rows, cols) + offset)
        offset += rows * cols
    return np.concatenate(points), np.concatenate(faces)


def check_charts(charts, name, material, layer):
    expect(len(charts) > 0, "no charts")
    names = [chart.name for chart in charts]
    expect(names[0] == name, f"the first chart is {names[0]!r}, not {name!r}")
    expect(all(other.startswith(name + ".") for other in names[1:]), f"chart names {names}")
    expect(len(set(names)) == len(names), f"two charts share a name: {names}")
    for chart in charts:
        expect(isinstance(chart, Chart), "not a Chart")
        rows, cols = chart.points.shape[:2]
        expect(rows >= 2 and cols >= 2 and chart.points.shape == (rows, cols, 3), f"{chart.name}: grid shape")
        expect(chart.normals.shape == chart.points.shape, f"{chart.name}: normals shape")
        expect(np.isfinite(chart.points).all() and np.isfinite(chart.normals).all(), f"{chart.name}: not finite")
        expect(np.allclose(np.linalg.norm(chart.normals, axis=-1), 1), f"{chart.name}: normals are not unit")
        expect(chart.material == material and chart.layer == layer, f"{chart.name}: material or layer")
        expect(chart.weights.joints.shape[0] in (1, rows * cols), f"{chart.name}: weight rows")
        expect(chart.weights.weights.shape == chart.weights.joints.shape == (chart.weights.joints.shape[0], 4),
               f"{chart.name}: weight shape")
        if chart.wrap:
            expect(np.allclose(chart.points[:, 0], chart.points[:, -1]), f"{chart.name}: wrap does not repeat")
        # the shading normals lie on the side the grid faces
        points, faces = chart.points.reshape(-1, 3), grid_triangles(rows, cols)
        a, b, c = (points[faces[:, i]] for i in range(3))
        front = np.cross(b - a, c - a)
        normals = chart.normals.reshape(-1, 3)[faces]
        real = np.linalg.norm(front, axis=1) > 1e-10
        expect(((normals * front[:, None]).sum(-1)[real] > 0).all(), f"{chart.name}: a normal points inward")


def closed_outward(charts):
    """Closed with every face outward; returns the volume."""
    points, faces = soup(charts)
    places, real = joined(points, faces)
    expect(len(places) > 0, "no faces")
    expect(open_edge_count(places) == 0, "the surface has open edges")
    inside = volume(points, real)
    expect(inside > 0, f"the surface faces inward, volume {inside}")
    return inside


def polygon_area(sides, radius):
    return .5 * sides * radius * radius * math.sin(2 * math.pi / sides)


# field ---------------------------------------------------------------------------------------

def case_cone_distances():
    d = field_module().cone((0, 0, 0), (0, 1, 0), .2, .2)(np.array([[0, .5, 0], [.5, .5, 0], [0, 1.5, 0], [0, -.2, 0]]))
    expect(np.allclose(d, [-.2, .3, .3, 0]), f"a capsule gives {d}")
    d = field_module().cone((0, 0, 0), (1, 0, 0), .3, .1)(np.array([[0, .3, 0], [1, 0, .1], [.5, .2, 0]]))
    expect(np.allclose(d, 0, atol=1e-9), f"the surface of a tapered cone gives {d}")


def case_cone_refuses():
    f = field_module()
    refused(lambda: f.cone((0, 0, NAN), (0, 1, 0), .1, .1), "a NaN end")
    refused(lambda: f.cone((0, 0, 0), (0, 1, 0), NAN, .1), "a NaN radius")
    refused(lambda: f.cone((0, 0, 0), (0, 1, 0), -.1, .1), "a negative radius")
    refused(lambda: f.cone((0, 0, 0), (0, 1, 0), 0, 0), "a cone without radius")
    refused(lambda: f.cone((0, 1, 0), (0, 1, 0), .1, .1), "a cone without length")


def case_ellipsoid_distances():
    field = field_module().ellipsoid((1, 2, 3), (.5, .3, .2))
    d = field(np.array([[1.5, 2, 3], [1, 2.3, 3], [1, 2, 2.8], [1, 2, 3], [3, 2, 3]]))
    expect(np.allclose(d[:3], 0, atol=1e-9), f"the surface gives {d[:3]}")
    expect(math.isclose(d[3], -.2), f"the centre gives {d[3]}, not minus the least radius")
    expect(d[4] > 1, f"a far point gives {d[4]}")
    ball = field_module().ellipsoid((0, 0, 0), (.4, .4, .4))
    expect(np.allclose(ball(np.array([[1., 0, 0], [0, .1, 0]])), [.6, -.3]), "a ball is not exact")


def case_ellipsoid_refuses():
    f = field_module()
    refused(lambda: f.ellipsoid((0, 0, 0), (.1, 0, .1)), "a flat ellipsoid")
    refused(lambda: f.ellipsoid((0, 0, 0), (.1, -.1, .1)), "a negative radius")
    refused(lambda: f.ellipsoid((0, 0, 0), (.1, NAN, .1)), "a NaN radius")
    refused(lambda: f.ellipsoid((NAN, 0, 0), (.1, .1, .1)), "a NaN centre")


def two_balls():
    f = field_module()
    return f, f.ellipsoid((-.2, 0, 0), (.3, .3, .3)), f.ellipsoid((.2, 0, 0), (.3, .3, .3))


def case_union_of_two():
    f, left, right = two_balls()
    points = np.random.default_rng(1).uniform(-.8, .8, (500, 3))
    low = np.minimum(left(points), right(points))
    expect(np.array_equal(f.union([left, right], 0)(points), low), "blend 0 is not the plain minimum")
    soft = f.union([left, right], .1)(points)
    expect((soft <= low + 1e-12).all() and (soft >= low - .1 / 4 - 1e-12).all(), "a blend leaves its band")
    expect((soft < low - 1e-3).any(), "a blend changes nothing")
    expect(np.array_equal(f.union([left], .1)(points), left(points)), "one field is not itself")


def case_union_refuses():
    f, left, right = two_balls()
    refused(lambda: f.union([], 0), "an empty union")
    refused(lambda: f.union([left, right], -.1), "a negative blend")
    refused(lambda: f.union([left, right], NAN), "a NaN blend")


def check_surface(field, lo, hi, cell, expected_volume):
    f = field_module()
    points, faces = f.surface_nets(field, lo, hi, cell)
    expect(points.ndim == 2 and points.shape[1] == 3 and points.dtype == np.float64, "points are not (N,3) floats")
    expect(faces.ndim == 2 and faces.shape[1] == 3 and faces.dtype == np.int64, "faces are not (F,3) int64")
    expect(faces.min() >= 0 and faces.max() < len(points), "a face points outside")
    expect(np.abs(field(points)).max() <= cell, "a point is more than one cell from the surface")
    expect(open_edge_count(faces) == 0, "the surface has open edges")
    inside = volume(points, faces)
    expect(abs(inside - expected_volume) < .15 * expected_volume, f"volume {inside}, expected about {expected_volume}")
    a, b, c = (points[faces[:, i]] for i in range(3))
    front, middle = np.cross(b - a, c - a), (a + b + c) / 3
    real = np.linalg.norm(front, axis=1) > 1e-9
    outward = (front * f.gradient(field, middle)).sum(1)[real]
    expect((outward > 0).mean() > .999, "faces do not face outward")


def case_surface_of_a_cone():
    radius, length = .15, .5
    field = field_module().cone((0, 0, 0), (0, length, 0), radius, radius)
    body = math.pi * radius ** 2 * length + 4 / 3 * math.pi * radius ** 3
    for cell in (.03, .013) if FULL else (.03,):
        check_surface(field, (-.25, -.25, -.25), (.25, .75, .25), cell, body)


def case_surface_of_an_ellipsoid():
    field = field_module().ellipsoid((.1, -.2, .05), (.3, .2, .12))
    for cell in (.02, .011) if FULL else (.02,):
        check_surface(field, (-.3, -.5, -.2), (.5, .1, .3), cell, 4 / 3 * math.pi * .3 * .2 * .12)


def case_surface_refuses():
    f = field_module()
    ball = f.ellipsoid((0, 0, 0), (.3, .3, .3))
    box = ((-.5, -.5, -.5), (.5, .5, .5))
    refused(lambda: f.surface_nets(lambda p: np.ones(len(p)), *box, .1), "an empty field")
    refused(lambda: f.surface_nets(lambda p: -ball(p), *box, .05), "an inside-out field")
    refused(lambda: f.surface_nets(ball, (0, -.5, -.5), (.5, .5, .5), .05), "a box that cuts the shape")
    refused(lambda: f.surface_nets(lambda p: np.full(len(p), NAN), *box, .1), "a NaN field")
    refused(lambda: f.surface_nets(ball, *box, 0), "a cell of 0")
    refused(lambda: f.surface_nets(ball, *box, NAN), "a NaN cell")
    refused(lambda: f.surface_nets(ball, box[1], box[0], .1), "a box turned round")
    refused(lambda: f.surface_nets(ball, (NAN, 0, 0), box[1], .1), "a NaN corner")


def case_gradient_of_a_ball():
    f = field_module()
    centre = np.array([.1, .2, .3])
    points = np.random.default_rng(2).uniform(-1, 1, (200, 3))
    before = points.copy()
    found = f.gradient(f.ellipsoid(centre, (.4, .4, .4)), points)
    away = (points - centre) / np.linalg.norm(points - centre, axis=1)[:, None]
    expect(found.shape == points.shape and np.allclose(found, away, atol=1e-4), "not the outward unit vector")
    expect(np.array_equal(points, before), "the points were changed")
    expect(f.gradient(f.ellipsoid(centre, (.4, .4, .4)), np.zeros((0, 3))).shape == (0, 3), "no points")


def case_gradient_refuses():
    f = field_module()
    ball = f.ellipsoid((0, 0, 0), (.4, .4, .4))
    refused(lambda: f.gradient(ball, np.array([[NAN, 0, 0]])), "a NaN point")
    refused(lambda: f.gradient(ball, np.array([[0., 0, 0]])), "a point without a direction")
    refused(lambda: f.gradient(ball, np.array([[1., 0, 0]]), step=0), "a step of 0")


# prism ---------------------------------------------------------------------------------------

SQUARE = [(-.2, -.1), (.2, -.1), (.2, .1), (-.2, .1)]


def make_prism(outline=SQUARE, thick=.06, **more):
    return solids_module().prism("guard", "iron", outline, (1, 2, 3), (2, 0, 0), (1, 3, 0), thick, WEIGHTS, **more)


def case_prism_box():
    charts = make_prism(layer=2)
    check_charts(charts, "guard", "iron", 2)
    expect(math.isclose(closed_outward(charts), .4 * .2 * .06), "wrong volume")
    points = soup(charts)[0]
    expect(np.allclose(points.min(0), (.8, 1.9, 2.97)) and np.allclose(points.max(0), (1.2, 2.1, 3.03)),
           f"wrong place {points.min(0)} {points.max(0)}")
    # flat faces with hard edges: every chart has one normal
    expect(all(np.allclose(c.normals, c.normals[0, 0]) for c in charts), "an edge is rounded")


def case_prism_either_winding():
    outline = np.array(SQUARE)
    before = outline.copy()
    charts = make_prism(outline[::-1])
    check_charts(charts, "guard", "iron", 0)
    expect(math.isclose(closed_outward(charts), .4 * .2 * .06), "wrong volume")
    expect(np.array_equal(outline, before), "the outline was changed")


def case_prism_bulge():
    charts = make_prism(bulge=.03)
    check_charts(charts, "guard", "iron", 0)
    expect(math.isclose(closed_outward(charts), .4 * .2 * .06 + .4 * .2 * .03 / 3), "wrong volume")
    expect(math.isclose(soup(charts)[0][:, 2].max(), 3.06), "no apex on the front")
    expect(all(np.allclose(c.normals, c.normals[0, 0]) for c in charts), "a facet is rounded")


def case_prism_refuses():
    refused(lambda: make_prism(thick=0), "a flat prism")
    refused(lambda: make_prism(thick=-.06), "a negative thickness")
    refused(lambda: make_prism(thick=NAN), "a NaN thickness")
    refused(lambda: make_prism(bulge=-.01), "a negative bulge")
    refused(lambda: make_prism(SQUARE[:2]), "an outline of two points")
    refused(lambda: make_prism([(0, 0), (1, 0), (2, 0)]), "an outline without area")
    refused(lambda: make_prism([(0, 0), (1, 1), (1, 0), (0, 1)]), "an outline that crosses itself")
    refused(lambda: make_prism([(0, 0), (NAN, 0), (0, 1)]), "a NaN outline")
    s = solids_module()
    refused(lambda: s.prism("p", "iron", SQUARE, (0, 0, 0), (1, 0, 0), (2, 0, 0), .1, WEIGHTS), "parallel axes")
    refused(lambda: s.prism("p", "iron", SQUARE, (0, 0, 0), (0, 0, 0), (0, 1, 0), .1, WEIGHTS), "an axis of 0")


# loft ----------------------------------------------------------------------------------------

def square_section(y, half):
    """Counter-clockwise seen from +Y."""
    return np.array([(half, y, half), (half, y, -half), (-half, y, -half), (-half, y, half)], float)


def blade():
    return [square_section(0, .1), square_section(.5, .1), square_section(1, .1)]


def make_loft(sections=None, weights=WEIGHTS, **more):
    return solids_module().loft("blade", "steel", blade() if sections is None else sections, weights, **more)


def case_loft_closed():
    charts = make_loft(layer=1)
    check_charts(charts, "blade", "steel", 1)
    expect(math.isclose(closed_outward(charts), .2 * .2 * 1), "wrong volume")
    expect(charts[0].points.shape == (3, 5, 3) and charts[0].wrap, "the side is one wrapped grid")


def case_loft_open():
    charts = make_loft(caps=False)
    check_charts(charts, "blade", "steel", 0)
    places, _ = joined(*soup(charts))
    expect(open_edge_count(places) == 8, "both ends must be open, and nothing else")


def case_loft_to_a_point():
    charts = make_loft([square_section(0, .1), square_section(.6, .05), square_section(1, 0)])
    check_charts(charts, "blade", "steel", 0)
    closed_outward(charts)


def case_loft_weights_per_point():
    sections = blade()
    joints = np.zeros((12, 4), np.int64)
    joints[:, 0] = np.arange(12)
    charts = make_loft(sections, Weights(joints, np.tile([1., 0, 0, 0], (12, 1))))
    check_charts(charts, "blade", "steel", 0)
    points = np.concatenate(sections)
    for chart in charts:
        rows = chart.weights.joints.shape[0]
        expect(rows == chart.points.shape[0] * chart.points.shape[1], f"{chart.name}: not a row for every point")
        for point, row in zip(chart.points.reshape(-1, 3), chart.weights.joints[:, 0]):
            own = np.flatnonzero(np.isclose(points, point).all(1))
            expect(not len(own) or row == own[0], f"{chart.name}: a point lost its weights")


def case_loft_refuses():
    refused(lambda: make_loft([s[::-1] for s in blade()]), "an inside-out loft")
    refused(lambda: make_loft([s[::-1] for s in blade()], caps=False), "an inside-out open loft")
    refused(lambda: make_loft(blade()[:1]), "a single section")
    refused(lambda: make_loft([s[:2] for s in blade()]), "sections of two points")
    refused(lambda: make_loft([blade()[0], blade()[1][:3]]), "sections of different lengths")
    refused(lambda: make_loft([square_section(0, 0), square_section(1, 0)]), "an empty loft")
    refused(lambda: make_loft([square_section(0, .1), square_section(0, .1)]), "a loft without length")
    refused(lambda: make_loft([square_section(0, .1), square_section(NAN, .1)]), "a NaN section")
    refused(lambda: make_loft(weights=Weights(np.zeros((5, 4), np.int64), np.tile([1., 0, 0, 0], (5, 1)))),
            "five weight rows")


# tube ----------------------------------------------------------------------------------------

def make_tube(path=((0, 0, 0), (0, .5, 0), (0, 1, 0)), radii=(.1, .1, .1), weights=WEIGHTS, **more):
    return solids_module().tube("haft", "wood", path, radii, weights, **more)


def case_tube_straight():
    for sides in (3, 8, 13) if FULL else (3, 8):
        charts = make_tube(sides=sides, layer=1)
        check_charts(charts, "haft", "wood", 1)
        expect(math.isclose(closed_outward(charts), polygon_area(sides, .1)), f"{sides} sides: wrong volume")
        ends = [soup([c])[0][:, 1] for c in charts[1:]]
        expect(sorted(float(e.mean()) for e in ends) == [0, 1], "a cap at each end")
    expect(make_tube()[0].points.shape == (3, 9, 3), "eight sides unless told")


def case_tube_every_way():
    ways = [(1, 0, 0), (-1, 0, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1), (1, 2, -3)]
    for way in ways:
        way = np.array(way, float) / np.linalg.norm(way)
        charts = make_tube([(0, 0, 0), way], (.1, .05))
        check_charts(charts, "haft", "wood", 0)
        closed_outward(charts)


def case_tube_bent_and_pointed():
    angle = np.linspace(0, math.pi, 12)
    path = np.stack([np.cos(angle), np.sin(angle), np.zeros(12)], 1)
    charts = make_tube(path, np.linspace(.12, 0, 12))
    check_charts(charts, "haft", "wood", 0)
    closed_outward(charts)
    for ring, centre in zip(charts[0].points, path):
        expect(np.allclose(np.linalg.norm(ring - centre, axis=1), np.linalg.norm(ring[0] - centre)), "not a ring")


def case_tube_refuses():
    refused(lambda: make_tube(path=((0, 0, 0),), radii=(.1,)), "a path of one point")
    refused(lambda: make_tube(path=((0, 0, 0), (0, 0, 0), (0, 1, 0))), "a point twice")
    refused(lambda: make_tube(path=((0, 0, 0), (0, 1, 0), (0, 0, 0))), "a path that turns straight back")
    refused(lambda: make_tube(radii=(.1, -.1, .1)), "a negative radius")
    refused(lambda: make_tube(radii=(0, 0, 0)), "an empty tube")
    refused(lambda: make_tube(radii=(.1, .1)), "a radius too few")
    refused(lambda: make_tube(radii=(.1, NAN, .1)), "a NaN radius")
    refused(lambda: make_tube(path=((0, 0, 0), (0, NAN, 0), (0, 1, 0))), "a NaN path")
    refused(lambda: make_tube(sides=2), "two sides")


# spike ---------------------------------------------------------------------------------------

def make_spike(base=(1, 0, 0), direction=(0, 3, 0), radius=.1, length=.4, **more):
    return solids_module().spike("tip", "gold", base, direction, radius, length, WEIGHTS, **more)


def case_spike_three_sides():
    charts = make_spike(layer=3)
    check_charts(charts, "tip", "gold", 3)
    expect(math.isclose(closed_outward(charts), polygon_area(3, .1) * .4 / 3), "wrong volume")
    points = soup(charts)[0]
    expect(math.isclose(points[:, 1].max(), .4) and math.isclose(points[:, 1].min(), 0), "not the given length")
    expect(np.allclose(points[points[:, 1] > .39], (1, .4, 0)), "the apex is not above the base")
    expect(all(np.allclose(c.normals, c.normals[0, 0]) for c in charts), "an edge is rounded")


def case_spike_every_way():
    for way in [(1, 0, 0), (-1, 0, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1), (1, 2, -3)]:
        charts = make_spike(direction=way, sides=5)
        check_charts(charts, "tip", "gold", 0)
        expect(math.isclose(closed_outward(charts), polygon_area(5, .1) * .4 / 3), f"{way}: wrong volume")


def case_spike_refuses():
    refused(lambda: make_spike(direction=(0, 0, 0)), "no direction")
    refused(lambda: make_spike(radius=0), "no radius")
    refused(lambda: make_spike(radius=-.1), "a negative radius")
    refused(lambda: make_spike(length=0), "no length")
    refused(lambda: make_spike(length=-.4), "a negative length")
    refused(lambda: make_spike(base=(NAN, 0, 0)), "a NaN base")
    refused(lambda: make_spike(length=NAN), "a NaN length")
    refused(lambda: make_spike(sides=2), "two sides")


def case_forms_refuse_bad_weights():
    nan = Weights(np.array([[0, 0, 0, 0]]), np.array([[NAN, 0, 0, 0]]))
    two = Weights(np.zeros((2, 4), np.int64), np.tile([1., 0, 0, 0], (2, 1)))
    s = solids_module()
    for bad, what in ((nan, "a NaN weight"), (two, "two rows")):
        refused(lambda: s.prism("p", "iron", SQUARE, (0, 0, 0), (1, 0, 0), (0, 1, 0), .1, bad), f"prism: {what}")
        refused(lambda: s.tube("t", "iron", ((0, 0, 0), (0, 1, 0)), (.1, .1), bad), f"tube: {what}")
        refused(lambda: s.spike("s", "iron", (0, 0, 0), (0, 1, 0), .1, .1, bad), f"spike: {what}")


def main() -> int:
    global FULL
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    args = parser.parse_args()
    FULL = args.full
    cases = {name[5:]: value for name, value in globals().items() if name.startswith("case_")}
    if args.only:
        cases = {name: case for name, case in cases.items() if fnmatch.fnmatch(name, args.only)}
    if not cases:
        print(f"no case matches {args.only!r}")
        return 2
    problems = 0
    for name, case in cases.items():
        try:
            case()
        except Exception as error:  # every exception is a problem of its case
            problems += 1
            print(f"{name}: {type(error).__name__}: {' '.join(str(error).split())}")
    print(f"{len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
