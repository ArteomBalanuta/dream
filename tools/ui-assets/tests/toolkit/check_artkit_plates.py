"""Plates, sheets and mirrored forms of ArtKit: they keep their distance from the body, close, and face outward.

Usage: python check_artkit_plates.py [--full] [--only PATTERN]
"""
import argparse
import dataclasses
import fnmatch
import importlib
import sys
from pathlib import Path

import numpy as np

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import artkit
from contracts import artkit as kit
from contracts.artkit import Rig, RigError, ShapeError, Weights

GATE = "quick"
THICK = .012
STEP = .016
ROUND = 1e-9
NAMES = ("root", "upperarm-l", "elbow-half-l", "forearm-l", "upperarm-r", "elbow-half-r", "forearm-r")


class Sphere:
    def __init__(self, centre, radius):
        self.centre, self.radius = np.array(centre, float), float(radius)

    def __call__(self, points):
        return np.linalg.norm(points - self.centre, axis=1) - self.radius

    def gradient(self, points):
        out = points - self.centre
        return out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-12)


class Cylinder:
    """An endless cylinder along y."""

    def __init__(self, radius):
        self.radius = float(radius)

    def __call__(self, points):
        return np.hypot(points[:, 0], points[:, 2]) - self.radius

    def gradient(self, points):
        out = points * np.array([1., 0., 1.])
        return out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-12)


def fake_rig():
    index = {name: i for i, name in enumerate(NAMES)}
    rest = np.tile(np.eye(4), (len(NAMES), 1, 1))
    helpers = {f"elbow-half-{s}": (f"forearm-{s}", .5) for s in "lr"}
    parents = tuple([-1] + [index["root"]] * (len(NAMES) - 1))
    return Rig(NAMES, parents, rest, helpers, {}, (), (), 2.68, 1)


if not hasattr(artkit, "gradient"):
    kit.gradient = lambda field, points, step=2e-3: field.gradient(np.asarray(points, float))
if not hasattr(artkit, "load_rig"):
    kit.load_rig = fake_rig


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def refused(error, call, message=None):
    try:
        call()
    except error as got:
        if message is not None:
            expect(str(got) == message, f"refused with {str(got)!r}, not {message!r}")
        return
    raise AssertionError(f"no {error.__name__}")


def bone(joint="upperarm-l"):
    index = kit.load_rig().joints.index(joint)
    return Weights(np.array([[index, 0, 0, 0]]), np.array([[1., 0., 0., 0.]]))


def pair(first, second, share=.5):
    joints = kit.load_rig().joints
    return Weights(np.array([[joints.index(first), joints.index(second), 0, 0]]),
                   np.array([[1 - share, share, 0., 0.]]))


def rows(radius=.2, top=.3, bottom=-.3, centre=(0., 0.)):
    x, z = centre
    return [(x, top, z, radius * .8, radius * .8), (x, (top + bottom) / 2, z, radius, radius),
            (x, bottom, z, radius * .9, radius * .9)]


def make(name="cuirass", plate_rows=None, weights=None, layer=0, base=None, clear=0., **options):
    plate_rows = rows() if plate_rows is None else plate_rows
    weights = bone() if weights is None else weights
    return artkit_plates().plate(name, "steel", plate_rows, weights, layer=layer, base=base, clear=clear, **options)


def artkit_plates():
    return importlib.import_module("artkit.plates")


def triangles(chart):
    """Both triangles of every quad, wound as columns then rows."""
    p = chart.points
    a, b, c, d = p[:-1, :-1], p[:-1, 1:], p[1:, 1:], p[1:, :-1]
    return np.concatenate([np.stack([a, b, c], -2).reshape(-1, 3, 3), np.stack([a, c, d], -2).reshape(-1, 3, 3)])


def middles(chart):
    """The points of a chart and the middles of its triangles, split along either diagonal."""
    p = chart.points
    a, b, c, d = p[:-1, :-1], p[:-1, 1:], p[1:, 1:], p[1:, :-1]
    split = [(a, b, c), (a, c, d), (a, b, d), (b, c, d)]
    return np.concatenate([p.reshape(-1, 3)] + [(x + y + z).reshape(-1, 3) / 3 for x, y, z in split])


def inner(charts):
    found = [c for c in charts if c.name.endswith(".inner")]
    expect(len(found) == 1, f"inner faces: {[c.name for c in charts]}")
    return found[0]


def closed_outward(charts):
    """Every edge has two faces that run along it in opposite directions, and the volume is positive."""
    faces = np.concatenate([triangles(c) for c in charts])
    keys = np.round(faces.reshape(-1, 3), 6) + 0.
    _, ids = np.unique(keys, axis=0, return_inverse=True)
    ids = ids.reshape(-1, 3)
    edges = {}
    for x, y, z in ids.tolist():
        if x == y or y == z or z == x:
            continue
        for edge in ((x, y), (y, z), (z, x)):
            edges[edge] = edges.get(edge, 0) + 1
    expect(edges, "no faces")
    bad = [e for e, n in edges.items() if n != 1 or edges.get((e[1], e[0]), 0) != 1]
    expect(not bad, f"{len(bad)} edges are open or wound twice the same way")
    volume = np.einsum("ij,ij->i", faces[:, 0], np.cross(faces[:, 1], faces[:, 2])).sum() / 6
    expect(volume > 0, f"inside out, volume {volume:.6f}")


def normals_agree(charts):
    for chart in charts:
        faces = triangles(chart)
        flat = np.cross(faces[:, 1] - faces[:, 0], faces[:, 2] - faces[:, 0])
        quads = (chart.normals[:-1, :-1] + chart.normals[:-1, 1:] + chart.normals[1:, 1:]
                 + chart.normals[1:, :-1]).reshape(-1, 3)
        dots = np.einsum("ij,ij->i", flat, np.concatenate([quads, quads]))
        expect((dots > 0).all(), f"{chart.name}: normals against the winding")
        length = np.linalg.norm(chart.normals, axis=-1)
        expect(np.allclose(length, 1), f"{chart.name}: normals are not unit vectors")


def keeps(charts, base, distance):
    for chart in charts:
        nearest = base(middles(chart)).min()
        expect(nearest >= distance - ROUND, f"{chart.name} at {nearest:.6f}, not {distance:.6f} from the base")


def crossings(first, second):
    """How often an edge of one set of charts passes through a triangle of the other, in both directions."""
    a, b = (np.concatenate([triangles(c) for c in charts]) for charts in (first, second))
    return _edges_through(a, b) + _edges_through(b, a)


def _edges_through(edged, faces):
    start = edged.reshape(-1, 3)
    end = np.roll(edged, -1, axis=1).reshape(-1, 3)
    low, high = faces.min(axis=1), faces.max(axis=1)
    near = ((np.minimum(start, end)[:, None] <= high) & (np.maximum(start, end)[:, None] >= low)).all(axis=2)
    i, j = np.nonzero(near)
    origin, step = start[i], end[i] - start[i]
    corner, one, two = faces[j, 0], faces[j, 1] - faces[j, 0], faces[j, 2] - faces[j, 0]
    across = np.cross(step, two)
    det = np.einsum("ij,ij->i", across, one)
    flat = np.abs(det) <= 1e-14
    scale = 1 / np.where(flat, 1, det)
    offset = origin - corner
    u = np.einsum("ij,ij->i", offset, across) * scale
    turned = np.cross(offset, one)
    v = np.einsum("ij,ij->i", step, turned) * scale
    w = np.einsum("ij,ij->i", two, turned) * scale
    inside = (u > 1e-6) & (v > 1e-6) & (u + v < 1 - 1e-6) & (w > 1e-6) & (w < 1 - 1e-6)
    return int((inside & ~flat).sum())


def inward(chart, base):
    """How many normals and how many triangles of a chart do not face away from `base`."""
    points = chart.points.reshape(-1, 3)
    normals = np.einsum("ij,ij->i", chart.normals.reshape(-1, 3), kit.gradient(base, points))
    faces = triangles(chart)
    flat = np.cross(faces[:, 1] - faces[:, 0], faces[:, 2] - faces[:, 0])
    dots = np.einsum("ij,ij->i", flat, kit.gradient(base, faces.mean(axis=1)))
    return int((normals <= 0).sum()), int((dots <= 0).sum())


def requested(chart, plate_rows, arc=None, nu=20, nv=6):
    """The points the rows ask of an outer face, its columns in the order of `chart`'s."""
    angles = np.radians(np.linspace(*((-180, 180) if arc is None else arc), nu + 1))
    at = np.linspace(0, 1, nv + 1)
    r = artkit_plates().curve(np.linspace(0, 1, len(plate_rows)), plate_rows, at)
    points = np.repeat(r[:, None, :3], nu + 1, axis=1)
    points[..., 0] += r[:, 3:4] * np.sin(angles)
    points[..., 2] += r[:, 4:5] * np.cos(angles)
    return min((points, points[:, ::-1]), key=lambda grid: np.linalg.norm(chart.points - grid, axis=-1).sum())


def turned_from(chart, want):
    """How many normals and how many triangles of a chart do not face the way the requested surface does."""
    if chart.wrap:
        around = np.concatenate([want[:, -2:-1], want, want[:, 1:2]], axis=1)
        across = around[:, 2:] - around[:, :-2]
    else:
        across = np.gradient(want, axis=1)
    normals = np.einsum("rci,rci->rc", chart.normals, np.cross(across, np.gradient(want, axis=0)))
    mine, asked = triangles(chart), triangles(dataclasses.replace(chart, points=want))
    dots = np.einsum("ij,ij->i", np.cross(mine[:, 1] - mine[:, 0], mine[:, 2] - mine[:, 0]),
                     np.cross(asked[:, 1] - asked[:, 0], asked[:, 2] - asked[:, 0]))
    return int((normals <= 0).sum()), int((dots <= 0).sum())


# curve and limb ------------------------------------------------------------------------------

def case_curve_points(full):
    x, y = [0., .5, 2.], [1., 3., 2.]
    got = artkit_plates().curve(x, y, x)
    expect(np.allclose(got, y), f"misses its own points: {got}")
    both = artkit_plates().curve(x, np.stack([y, x], 1), [[0., .5], [.5, 2.]])
    expect(both.shape == (2, 2, 2), f"shape {both.shape}")
    expect(np.allclose(both[1, 1], [2., 2.]), f"last point {both[1, 1]}")
    ends = artkit_plates().curve(x, y, [-1., 5.])
    expect(np.allclose(ends, [1., 2.]), f"outside the points it holds the ends, got {ends}")


def case_curve_monotone(full):
    x, y = [0, 1, 2, 3, 4], [0, 0, 1, 10, 10.1]
    got = artkit_plates().curve(x, y, np.linspace(0, 4, 801))
    expect((np.diff(got) >= -1e-12).all(), "falls although its points only rise")
    expect(got.min() >= -1e-12 and got.max() <= 10.1 + 1e-12, "overshoots its points")
    expect(np.allclose(got[:201], 0), "bulges on a flat stretch")


def case_curve_bad(full):
    curve = artkit_plates().curve
    for x, y, at in (([0, 0], [1, 2], 0), ([1, 0], [1, 2], 0), ([0], [1], 0), ([], [], 0), ([0, 1], [1], 0),
                     ([0, np.nan], [1, 2], 0), ([0, 1], [1, np.inf], 0), ([0, 1], [1, 2], np.nan)):
        refused(ShapeError, lambda: curve(x, y, at))


def case_limb_rows(full):
    got = artkit_plates().limb((1, 2, 3), (1, 0, 5), [(0, .1, .2), (.5, .3, .4, .01, -.02), (1, .5, .6)])
    want = [(1, 2, 3, .1, .2), (1.01, 1, 3.98, .3, .4), (1, 0, 5, .5, .6)]
    expect(got.shape == (3, 5) and np.allclose(got, want), f"rows {got}")


def case_limb_bad(full):
    limb = artkit_plates().limb
    for a, rows_ in (((0, 0, 0), []), ((0, np.nan, 0), [(0, 1, 1)]), ((0, 0, 0), [(0, 1)]),
                     ((0, 0, 0), [(0, 1, np.inf)]), ((0, 0), [(0, 1, 1)])):
        refused(ShapeError, lambda: limb(a, (0, 1, 0), rows_))


# plates --------------------------------------------------------------------------------------

def case_plate_ring(full):
    weights = bone()
    charts = make(weights=weights, layer=2)
    names = [c.name for c in charts]
    expect(names[0] == "cuirass" and len(set(names)) == len(names), f"names {names}")
    expect(all(n.startswith("cuirass.") for n in names[1:]), f"names {names}")
    for chart in charts:
        expect(chart.material == "steel" and chart.layer == 2, f"{chart.name}: material or layer")
        expect(np.array_equal(chart.weights.joints, weights.joints), f"{chart.name}: joints")
        expect(np.array_equal(chart.weights.weights, weights.weights), f"{chart.name}: weights")
        expect(chart.wrap, f"{chart.name}: a ring wraps")
        expect(np.array_equal(chart.points[:, 0], chart.points[:, -1]), f"{chart.name}: last column")
    expect(charts[0].points.shape == (7, 21, 3), f"grid {charts[0].points.shape}")
    closed_outward(charts)
    normals_agree(charts)


def case_plate_outward(full):
    charts = make()
    outer = charts[0]
    radial = outer.points * np.array([1., 0., 1.])
    expect((np.einsum("rci,rci->rc", outer.normals, radial) > 0).all(), "the outer face looks inward")
    face = inner(charts)
    radial = face.points * np.array([1., 0., 1.])
    expect((np.einsum("rci,rci->rc", face.normals, radial) < 0).all(), "the inner face looks outward")
    across = np.linalg.norm(outer.points[3, 0] - face.points[3, -1])
    expect(abs(across - THICK) < 1e-6, f"{across:.6f} thick")


def case_plate_rows_upward(full):
    charts = make(plate_rows=rows(top=-.3, bottom=.3))
    closed_outward(charts)
    normals_agree(charts)
    expect(charts[0].points[0, 0, 1] < charts[0].points[-1, 0, 1], "rows changed their order")


def case_plate_arc(full):
    for arc in ((-60, 60), (100, 260), (-175, 175)):
        for plate_rows in (rows(), rows(top=-.3, bottom=.3)):
            charts = make(plate_rows=plate_rows, arc=arc)
            expect(not charts[0].wrap, "an arc does not wrap")
            closed_outward(charts)
            normals_agree(charts)
    front = make(arc=(30, 90))[0].points
    expect((front[..., 0] > 0).all() and (front[..., 2] > -1e-4).all(), "arc: 0 is the front, 90 the figure's left")


def case_plate_thick(full):
    charts = make(thick=.03)
    across = np.linalg.norm(charts[0].points[3, 4] - inner(charts).points[3, -5])
    expect(abs(across - .03) < 1e-6, f"{across:.6f} thick")
    closed_outward(charts)


def case_plate_no_base_layer(full):
    low, high = make(layer=0), make(layer=1)
    across = np.linalg.norm(high[0].points[3, 4] - low[0].points[3, 4])
    expect(abs(across - STEP) < 1e-5, f"a layer lies {across:.6f} further out")


def case_plate_no_base_clear(full):
    refused(ShapeError, lambda: make(clear=.02))


def case_plate_keeps_rows(full):
    base = Cylinder(.1)
    plate = make(base=base, clear=.01)
    expect(np.allclose(plate[0].points, make()[0].points, atol=1e-4), "moved rows that were clear already")


def case_plate_clear_sphere(full):
    base = Sphere((0, 0, 0), .35)
    for clear, layer in ((.02, 0), (.008, 3), (0., 0)):
        for options in ({}, {"nu": 6, "nv": 2}, {"arc": (-80, 80), "nu": 4, "nv": 1}):
            charts = make(base=base, clear=clear, layer=layer, **options)
            keeps(charts, base, clear + layer * STEP)
            closed_outward(charts)
            normals_agree(charts)


def case_plate_clear_cylinder(full):
    base = Cylinder(.25)
    counts = [(3, 1), (5, 2), (20, 6)] + ([(4, 1), (7, 3), (48, 16)] if full else [])
    for nu, nv in counts:
        charts = make(base=base, clear=.03, nu=nu, nv=nv)
        keeps(charts, base, .03)
        closed_outward(charts)


def case_plate_off_centre(full):
    base = Cylinder(.25)
    charts = make(plate_rows=rows(radius=.1, centre=(.3, 0)), base=base, clear=.01, arc=(20, 160))
    keeps(charts, base, .01)
    closed_outward(charts)


def case_plate_layers(full):
    base = Sphere((0, 0, 0), .35)
    for plate_rows in (rows(), rows(radius=.5)):
        below, above = make(plate_rows=plate_rows, base=base, clear=.01), make(
            plate_rows=plate_rows, base=base, clear=.01, layer=1)
        keeps(above, base, .01 + STEP)
        for row in range(7):
            low, high = base(below[0].points[row]), base(inner(above).points[row])
            apart = high.min() - low.max()
            expect(apart >= STEP - THICK - 1e-4, f"row {row}: layers {apart:.6f} apart")
    deep = rows(radius=.1)
    below, above = make(plate_rows=deep, base=base, clear=.01), make(plate_rows=deep, base=base, clear=.01, layer=1)
    apart = base(inner(above).points[:, ::-1].reshape(-1, 3)) - base(below[0].points.reshape(-1, 3))
    expect(apart.min() >= STEP - THICK - 1e-4, f"layers {apart.min():.6f} apart")
    fine = make(plate_rows=deep, base=base, clear=.01, nu=40, nv=24)
    keeps(fine, base, .01)
    far = base(middles(fine[0])).max()
    expect(far < .03, f"rows from deep inside end {far:.6f} from the base, thrown further than they had to go")


BREAST = ((0, 1.5, 0, .24, .17), (0, 1.75, 0, .27, .2), (0, 2.05, 0, .27, .2))
FRONT = (-80, 80)


def on_body(parts, joint, plate_rows, **options):
    """The shipped body's parts as a base, and a maker of plates over them."""
    base = kit.body_field(kit.load_body_form(), parts)
    return base, lambda layer: make(plate_rows=plate_rows, weights=bone(joint), base=base, clear=.01, layer=layer,
                                    **options)


def greave_rows():
    rig = kit.load_rig()
    at = {name: rig.rest[i][:3, 3] for i, name in enumerate(rig.joints)}
    return kit.limb(at["shin-l"], at["foot-l"], [(.05, .12, .12), (.95, .08, .08)])


def case_plate_layers_on_body(full):
    plates = {
        "breastplate": (["torso"], "spine2", BREAST, {"arc": FRONT}),
        "cuirass": (["torso"], "spine2", BREAST, {}),
        "greave": (["shin-l"], "shin-l", greave_rows(), {}),
        "fine breastplate": (["torso"], "spine2", BREAST, {"arc": FRONT, "nu": 40, "nv": 12}),
    }
    found, folded = [], []
    for label, (parts, joint, plate_rows, options) in plates.items():
        base, build = on_body(parts, joint, plate_rows, **options)
        layers = [build(layer) for layer in range(3)]
        for layer, charts in enumerate(layers):
            normals, faces = turned_from(charts[0], requested(charts[0], plate_rows, **options))
            if normals or faces:
                folded.append(f"{label}, layer {layer}: {normals} normals, {faces} triangles")
            else:
                normals_agree(charts[:1])
        for layer in (1, 2):
            count = crossings(layers[layer - 1], layers[layer])
            if count:
                found.append(f"{label}, layers {layer - 1} and {layer}: {count}")
            keeps(layers[layer], base, .01 + layer * STEP)
    expect(not found, "crossings: " + "; ".join(found))
    expect(not folded, "outer faces turned from the rows' surface: " + "; ".join(folded))


def case_plate_flared_brim(full):
    """Under the widest part of the head the body faces down, while the top of a brim rightly faces up."""
    brim = [(0, 2.62, .01, .09, .10), (0, 2.5, .01, .17, .19), (0, 2.42, .01, .19, .21), (0, 2.38, .01, .33, .35)]
    base = kit.body_field(kit.load_body_form(), ["head"])
    found = []
    for layer in (0, 1):
        outer = make(plate_rows=brim, weights=bone("head"), base=base, clear=.01, layer=layer)[0]
        want = requested(outer, brim)
        axis = want[-1, :-1].mean(axis=0)
        reach = [np.hypot(*(grid[-1] - axis)[:, [0, 2]].T) for grid in (want, outer.points)]
        short = (reach[0] - reach[1]).max()
        if short > .001:
            found.append(f"layer {layer}: the last row falls {short:.4f} short")
    expect(not found, "; ".join(found))


def case_plate_layers_thickness(full):
    """A plate of its own thickness over a standard one."""
    torso = kit.body_field(kit.load_body_form(), ["torso"])
    found = []
    for label, base in (("on the torso", torso), ("without a base", None)):
        options = {"plate_rows": BREAST, "weights": bone("spine2"), "base": base, "clear": 0. if base is None else .01}
        below = make(**options)
        for thick in (.008, .03):
            count = crossings(below, make(layer=1, thick=thick, **options))
            if count:
                found.append(f"{label}, {thick} thick: {count}")
    expect(not found, "crossings: " + "; ".join(found))


def case_plate_outer_in_second_body(full):
    post, knob = Cylinder(.1), Sphere((.215, 0, 0), .02)

    class Both:
        def __call__(self, points):
            return np.minimum(post(points), knob(points))

        def gradient(self, points):
            return np.where((post(points) < knob(points))[:, None], post.gradient(points), knob.gradient(points))

    base = Both()
    try:
        charts = make(base=base, clear=.01)
    except ShapeError as error:
        text = str(error)
        expect(text.startswith("cuirass") and "0.01" in text, f"refused with {text!r}")
    else:
        keeps(charts, base, .01)


def case_plate_outer_in_shoulder(full):
    base, build = on_body(["torso", "neck", "shoulder-l", "shoulder-r"], "spine2", BREAST, arc=FRONT)
    try:
        charts = build(0)
    except ShapeError:
        return
    keeps(charts, base, .01)


def case_plate_lame(full):
    for weights in (pair("upperarm-l", "elbow-half-l"), pair("elbow-half-l", "forearm-l", .25),
                    pair("forearm-r", "elbow-half-r")):
        charts = make(weights=weights)
        expect(np.array_equal(charts[0].weights.weights, weights.weights), "weights changed")


def case_plate_soft_weights(full):
    good = bone()
    many = Weights(np.tile(good.joints, (147, 1)), np.tile(good.weights, (147, 1)))
    three = Weights(np.array([[1, 2, 3, 0]]), np.array([[.4, .3, .3, 0.]]))
    off = Weights(good.joints, good.weights * .5)
    away = Weights(np.array([[10_000, 0, 0, 0]]), good.weights)
    negative = Weights(np.array([[1, 2, 0, 0]]), np.array([[1.5, -.5, 0., 0.]]))
    nan = Weights(good.joints, np.array([[np.nan, 0., 0., 0.]]))
    for weights in (pair("upperarm-l", "forearm-l"), many, three, off, away, negative, nan):
        refused((ShapeError, RigError), lambda: make(weights=weights))


def option(name, value):
    def case(full):
        refused(NotImplementedError, lambda: make(**{name: value}), f"artkit: plate({name})")
    return case


case_plate_keel = option("keel", lambda angle, v: 1.)
case_plate_hem0 = option("hem0", lambda u: 0.)
case_plate_hem1 = option("hem1", lambda u: 1.)
case_plate_rim = option("rim", .008)
case_plate_rim_material = option("rim_material", "brass")


def case_plate_bad_rows(full):
    good = rows()
    point = [good[0], (0, 0, 0, 0., .2), good[2]]
    negative = [(x, y, z, -a, -b) for x, y, z, a, b in good]
    nan = [good[0], (0, np.nan, 0, .2, .2)]
    # an inner face this narrow would pass through its own middle and face the wrong way
    thin = [(x, y, z, .01, .01) for x, y, z, _, _ in good]
    for bad in ([], good[:1], [(0, 0, 0, .1)], point, negative, nan, [good[0], good[0]], thin):
        refused(ShapeError, lambda: make(plate_rows=bad))


def case_plate_narrow_radii(full):
    def narrow(radius, layer, **options):
        plate_rows = [(0, -.05, 0, radius, radius), (0, .05, 0, radius, radius)]
        return make(plate_rows=plate_rows, layer=layer, thick=.005, arc=(-60, 60), **options)

    # a higher layer is inset by the standard thickness, however thin the plate itself is
    for options in ({}, {"base": Sphere((0, 0, 0), .002), "clear": .001}):
        refused(ShapeError, lambda: narrow(.008, 1, **options))
    closed_outward(narrow(.008, 0))
    closed_outward(narrow(.013, 1))


def case_plate_narrow_on_thin_post(full):
    plate_rows = [(0, -.05, 0, .0121, .0121), (0, .05, 0, .0121, .0121)]
    base = Cylinder(.002)
    try:
        outer = make(plate_rows=plate_rows, arc=(-60, 60), nu=12, nv=3, base=base, clear=.001)[0]
    except ShapeError:
        return
    normals, faces = inward(outer, base)
    expect(not normals and not faces, f"turned to the post: {normals} normals, {faces} triangles")


def case_plate_bad_options(full):
    base = Sphere((0, 0, 0), .35)
    bad = [{"nu": 2}, {"nv": 0}, {"nu": 2.5}, {"arc": (10, 10)}, {"arc": (60, -60)}, {"arc": (-180, 180)},
           {"arc": (0, np.nan)}, {"arc": (0,)}, {"layer": -1}, {"layer": .5}, {"thick": 0.}, {"thick": -.01},
           {"thick": np.inf}, {"base": base, "clear": -.01}, {"base": base, "clear": np.nan}]
    for options in bad:
        refused(ShapeError, lambda: make(**options))


def case_plate_bad_base(full):
    class Lost(Sphere):
        def __call__(self, points):
            return np.full(len(points), np.nan)

    class Unreachable(Sphere):
        def __call__(self, points):
            return np.full(len(points), -1.)

    for base in (Lost((0, 0, 0), .1), Unreachable((0, 0, 0), .1)):
        refused(ShapeError, lambda: make(base=base, clear=.01))


def case_plate_arguments_kept(full):
    plate_rows = np.array(rows(radius=.1))
    weights = bone()
    before = plate_rows.copy(), weights.joints.copy(), weights.weights.copy()
    make(plate_rows=plate_rows, weights=weights, base=Sphere((0, 0, 0), .35), clear=.01, layer=1)
    after = plate_rows, weights.joints, weights.weights
    expect(all(np.array_equal(a, b) for a, b in zip(before, after)), "an argument changed")


# sheets --------------------------------------------------------------------------------------

def flat(u, v):
    return np.stack([u, -v * 2, np.zeros_like(u)], -1)


def make_sheet(at=flat, rows_=3, cols=4, weights=None, layer=1):
    weights = bone() if weights is None else weights
    return artkit_plates().sheet("tabard", "cloth", rows_, cols, at, weights, layer=layer)


def per_point(rows_, cols):
    joints = np.zeros((rows_ * cols, 4), int)
    weights = np.zeros((rows_ * cols, 4))
    index = kit.load_rig().joints.index
    joints[:, 0], joints[:, 1] = index("upperarm-l"), index("forearm-l")
    weights[:, 0] = np.linspace(0, 1, rows_ * cols)
    weights[:, 1] = 1 - weights[:, 0]
    return Weights(joints, weights)


def case_sheet_grid(full):
    weights = per_point(3, 4)
    charts = make_sheet(weights=weights)
    expect(len(charts) == 1, "a sheet is one chart")
    chart = charts[0]
    expect((chart.name, chart.material, chart.layer, chart.wrap) == ("tabard", "cloth", 1, False), "its labels")
    u, v = np.meshgrid(np.linspace(0, 1, 4), np.linspace(0, 1, 3))
    expect(np.allclose(chart.points, flat(u, v)), "points: u runs along the columns, v down the rows")
    expect(np.allclose(chart.normals, [0, 0, -1]), "normals: column step crossed with row step")
    expect(np.array_equal(chart.weights.weights, weights.weights), "weights")
    normals_agree(charts)


def case_sheet_point_row(full):
    charts = make_sheet(lambda u, v: np.stack([(u - .5) * (1 - v), v, np.zeros_like(u)], -1))
    expect(np.allclose(np.linalg.norm(charts[0].normals, axis=-1), 1), "a row in one place has no normals")
    charts = make_sheet(lambda u, v: np.stack([u, (v - .5) * (1 - u), np.zeros_like(u)], -1))
    expect(np.allclose(np.linalg.norm(charts[0].normals, axis=-1), 1), "a column in one place has no normals")


def case_sheet_bad(full):
    def lost(u, v):
        return flat(u, v) * np.nan

    bad = [lambda: make_sheet(lost), lambda: make_sheet(lambda u, v: flat(u, v)[:-1]),
           lambda: make_sheet(lambda u, v: flat(u, v) * 0), lambda: make_sheet(rows_=1), lambda: make_sheet(cols=1),
           lambda: make_sheet(rows_=2.5), lambda: make_sheet(weights=per_point(3, 3)), lambda: make_sheet(layer=-1)]
    for call in bad:
        refused(ShapeError, call)


# mirrored ------------------------------------------------------------------------------------

def case_mirrored_plate(full):
    charts = make("pauldron-l", weights=pair("upperarm-l", "elbow-half-l", .25),
                  plate_rows=rows(radius=.1, centre=(.3, 0)), arc=(-40, 120))
    other = artkit_plates().mirrored(charts)
    expect([c.name for c in other] == [c.name.replace("-l", "-r") for c in charts], f"{[c.name for c in other]}")
    closed_outward(other)
    normals_agree(other)
    joints = kit.load_rig().joints
    for chart, image in zip(charts, other):
        expect(np.allclose(image.points[:, ::-1] * [-1, 1, 1], chart.points), "points are not mirrored in x")
        expect([joints[j] for j in image.weights.joints[0, :2]] == ["upperarm-r", "elbow-half-r"], "joints")
        expect(np.array_equal(image.weights.weights, chart.weights.weights), "weights")
        expect(image.weights.joints[0, 2:].tolist() == [0, 0], "an unused entry changed")


def case_mirrored_twice(full):
    for charts in (make("greave-l.front-r", arc=(-40, 120)), make_sheet(weights=per_point(3, 4))):
        twice = artkit_plates().mirrored(artkit_plates().mirrored(charts))
        for chart, back in zip(charts, twice, strict=True):
            expect((back.name, back.material, back.layer, back.wrap)
                   == (chart.name, chart.material, chart.layer, chart.wrap), "labels")
            expect(np.array_equal(back.points, chart.points), "points")
            expect(np.array_equal(back.normals, chart.normals), "normals")
            expect(np.array_equal(back.weights.joints, chart.weights.joints), "joints")
            expect(np.array_equal(back.weights.weights, chart.weights.weights), "weights")


def case_mirrored_per_point(full):
    chart = make_sheet(weights=per_point(3, 4))[0]
    image = artkit_plates().mirrored([chart])[0]
    got, was = image.weights.weights.reshape(3, 4, 4), chart.weights.weights.reshape(3, 4, 4)
    expect(np.array_equal(got[:, ::-1], was), "weights do not stay with their points")


def case_mirrored_names(full):
    chart = make_sheet()[0]
    for name, want in (("a-l.b-r", "a-r.b-l"), ("belt", "belt"), ("a-left.tail", "a-left.tail")):
        got = artkit_plates().mirrored([dataclasses.replace(chart, name=name)])[0].name
        expect(got == want, f"{name} became {got}")


def case_mirrored_empty(full):
    refused(ShapeError, lambda: artkit_plates().mirrored([]))


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN")
    options = parser.parse_args(argv)
    cases = {name.removeprefix("case_"): call for name, call in globals().items() if name.startswith("case_")}
    if options.only is not None:
        cases = {name: call for name, call in cases.items() if fnmatch.fnmatchcase(name, options.only)}
        if not cases:
            print(f"no case matches {options.only!r}")
            return 2
    problems = 0
    for name, call in cases.items():
        try:
            call(options.full)
        except Exception as error:
            problems += 1
            print(f"{name}: {type(error).__name__}: {error}")
    print(f"check_artkit_plates: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
