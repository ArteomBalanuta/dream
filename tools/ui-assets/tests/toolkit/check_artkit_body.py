"""The body form of ArtKit: the form as loaded, its distance field, its weights and its triangles.

A made-up cylinder gives the known answers; the shipped form is held to what was asked of it.
Usage: python check_artkit_body.py [--full] [--only PATTERN]
"""
from __future__ import annotations

import argparse
import copy
import fnmatch
import importlib
import json
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import numpy as np

import artkit
from contracts import artkit as kit
from contracts.artkit import BodyForm, Rig, RigError, Ring, ShapeError, Weights

GATE = "quick"
CONTRACTS = TOOLS / "contracts"
FULL = False
RADIUS, HEIGHT = 0.2, 1.0
ANGLES = 2.0 * np.pi * np.arange(24) / 24
APOTHEM = RADIUS * np.cos(np.pi / 24)

problems: list[str] = []


def expect(condition: bool, message: str) -> None:
    if not condition:
        problems.append(message)


def near(got, wanted, tolerance: float, message: str) -> None:
    gap = float(np.max(np.abs(np.asarray(got, float) - np.asarray(wanted, float))))
    expect(gap <= tolerance, f"{message}: off by {gap:.6f}")


def refuses(error: type, call, message: str) -> None:
    try:
        call()
    except error:
        return
    except Exception as other:
        problems.append(f"{message}: {type(other).__name__}: {other} for {error.__name__}")
        return
    problems.append(f"{message}: no {error.__name__}")


def body():
    return importlib.import_module("artkit.body")


def contract_json(name: str):
    return json.loads((CONTRACTS / f"{name}.json").read_text(encoding="utf-8"))


def fake_rig() -> Rig:
    data = contract_json("human_rig")
    names = tuple(j["name"] for j in data["joints"])
    return Rig(names, (), np.zeros((len(names), 4, 4)), {}, {}, (), (), data["height"], data["version"])


def install_fakes() -> None:
    """Only for what the library does not have yet."""
    if not hasattr(artkit, "contract"):
        kit.contract = contract_json
    if not hasattr(artkit, "load_rig"):
        kit.load_rig = fake_rig


def weights_of(rows) -> Weights:
    """Rows of up to four (joint, weight) pairs."""
    joints = np.zeros((len(rows), 4), np.int64)
    values = np.zeros((len(rows), 4))
    for i, row in enumerate(rows):
        for k, (joint, value) in enumerate(row):
            joints[i, k], values[i, k] = joint, value
    return Weights(joints, values)


def ring(t: float, centre, radius: float, rows) -> Ring:
    return Ring(t, np.array(centre, float), np.array((1.0, 0.0, 0.0)), np.array((0.0, 0.0, 1.0)),
                np.full(24, radius, float), weights_of(rows))


def cylinder(low=None, high=None, centre=(0.0, 0.0, 0.0), radius=RADIUS) -> tuple[Ring, ...]:
    """A 24-sided stick along y from centre to HEIGHT above it; joint 1 at its foot, joint 2 at its head."""
    x, y, z = centre
    return (ring(0.0, (x, y, z), radius, low or [[(1, 1.0)]] * 24),
            ring(1.0, (x, y + HEIGHT, z), radius, high or [[(2, 1.0)]] * 24))


def made(**parts) -> BodyForm:
    return BodyForm(1, 1, parts)


def outward(angle: float) -> np.ndarray:
    return np.array((np.cos(angle), 0.0, np.sin(angle)))


def row_of(weights: Weights, i: int) -> dict[int, float]:
    found: dict[int, float] = {}
    for joint, value in zip(weights.joints[i], weights.weights[i]):
        if value > 0:
            found[int(joint)] = found.get(int(joint), 0.0) + float(value)
    return found


def lawful(weights: Weights, count: int, joints: int, message: str) -> None:
    expect(weights.joints.shape == (count, 4) and weights.weights.shape == (count, 4), f"{message}: not (V,4)")
    expect(np.issubdtype(weights.joints.dtype, np.integer), f"{message}: joints are not integers")
    expect(bool(np.all(weights.weights >= 0)), f"{message}: a weight below 0")
    near(weights.weights.sum(1), 1.0, 1e-9, f"{message}: sum of a row")
    expect(bool(np.all((weights.joints >= 0) & (weights.joints < joints))), f"{message}: a joint the rig lacks")
    expect(bool(np.all(weights.joints[weights.weights == 0] == 0)), f"{message}: an unused entry is not joint 0")


# the made-up cylinder ------------------------------------------------------------------------

def field_of_cylinder() -> None:
    field = body().body_field(made(rod=cylinder()))
    for angle, surface in ((0.0, RADIUS), (ANGLES[7], RADIUS), (np.pi / 24, APOTHEM)):
        for distance in (0.0, 0.05, 0.7):
            point = outward(angle) * (surface + distance) + (0.0, 0.5, 0.0)
            near(field(point[None]), distance, 1e-9, f"{distance} out at angle {angle:.3f}")
    near(field(np.array([(0.0, 0.5, 0.0)])), -APOTHEM, 1e-9, "on the axis")
    near(field(outward(np.pi / 24)[None] * (APOTHEM - 0.03) + (0.0, 0.5, 0.0)), -0.03, 1e-9, "inside a side")
    near(field(np.array([(0.02, HEIGHT + 0.3, 0.01), (0.0, -0.2, 0.0)])), (0.3, 0.2), 1e-9, "past the caps")
    near(field(np.array([(0.01, 0.04, 0.0)])), -0.04, 1e-9, "just inside the foot")
    points = np.random.default_rng(1).uniform(-1.0, 2.0, (4000, 3))
    together = field(points)
    expect(together.shape == (4000,), f"a field gives {together.shape} for 4000 points")
    near(together[::97], [field(p[None])[0] for p in points[::97]], 1e-12, "many points and one at a time")


def field_of_two_parts() -> None:
    form = made(a=cylinder(), b=cylinder(centre=(0.3, 0.0, 0.0)))
    both = body().body_field(form)
    half = np.array([(0.0, 0.5, 0.0), (0.3, 0.5, 0.0)])
    near(both(half), -APOTHEM, 1e-9, "inside one part and outside the other")
    near(both(np.array([(0.15, 0.5, 0.0)])), -0.05 * np.cos(np.pi / 24), 3e-3, "inside both")
    expect(both(np.array([(0.15, 0.5, 0.0)]))[0] < 0, "inside both is not negative")
    alone = body().body_field(form, ["b"])
    near(alone(half[:1]), 0.3 - RADIUS, 1e-9, "only the second part")
    refuses(RigError, lambda: body().body_field(form, ["c"]), "an unknown part")
    refuses(ShapeError, lambda: body().body_field(form, []), "no part")


def weights_of_cylinder() -> None:
    form = made(rod=cylinder())
    heights = np.array((0.1, 0.25, 0.5, 0.9))
    points = np.array([outward(0.4) * 0.23 + (0.0, h, 0.0) for h in heights])
    got = body().body_weights(form, points)
    lawful(got, 4, 3, "weights of the cylinder")
    for i, h in enumerate(heights):
        row = row_of(got, i)
        near((row.get(1, 0.0), row.get(2, 0.0)), (1.0 - h, h), 1e-9, f"weights at height {h}")
    ends = body().body_weights(form, np.array([(0.0, -0.4, 0.0), (0.05, 1.4, 0.0)]))
    expect(row_of(ends, 0).keys() == {1} and row_of(ends, 1).keys() == {2}, "past the caps the ring's own weights")


def weights_within_a_face() -> None:
    """Samples alternate between two joints round the stick: halfway along an edge of the polygon is half of each."""
    rows = [[(1 + k % 2, 1.0)] for k in range(24)]
    form = made(rod=cylinder(rows, rows))
    for share in (0.0, 0.25, 0.5):
        a, b = outward(ANGLES[0]) * RADIUS, outward(ANGLES[1]) * RADIUS
        point = (a + (b - a) * share) * 1.1 + (0.0, 0.5, 0.0)
        # the foot of the perpendicular from that point lies on the face at the share below
        foot = 0.5 + (share - 0.5) * 1.1
        foot = float(np.clip(foot, 0.0, 1.0))
        row = row_of(body().body_weights(form, point[None]), 0)
        near((row.get(1, 0.0), row.get(2, 0.0)), (1.0 - foot, foot), 1e-9, f"weights {share} along an edge")


def weights_keep_four() -> None:
    low = [[(1, 0.4), (2, 0.3), (3, 0.2), (4, 0.1)]] * 24
    high = [[(5, 0.4), (6, 0.3), (7, 0.2), (8, 0.1)]] * 24
    got = body().body_weights(made(rod=cylinder(low, high)), np.array([(0.25, 0.4, 0.0)]))
    lawful(got, 1, 9, "six joints and more at one point")
    row = row_of(got, 0)
    expect(set(row) == {1, 2, 5, 3}, f"not the four largest: {row}")
    near(row[1], 0.24 / (0.24 + 0.18 + 0.16 + 0.12), 1e-9, "the kept weights are not brought to 1")


def weights_from_the_part_that_measures() -> None:
    form = made(a=cylinder(), b=cylinder([[(3, 1.0)]] * 24, [[(4, 1.0)]] * 24, centre=(0.3, 0.0, 0.0)))
    got = body().body_weights(form, np.array([(0.01, 0.5, 0.0), (0.29, 0.5, 0.0), (-0.3, 0.5, 0.0)]))
    expect([sorted(row_of(got, i)) for i in range(3)] == [[1, 2], [3, 4], [1, 2]],
           f"weights of the wrong part: {[sorted(row_of(got, i)) for i in range(3)]}")


def bad_shapes() -> None:
    good = made(rod=cylinder())
    point = np.array([(0.3, 0.5, 0.0)])
    nan = cylinder()
    nan = (nan[0]._replace(r=np.full(24, np.nan)), nan[1])
    moved = cylinder()
    moved = (moved[0], moved[1]._replace(centre=np.array((0.0, np.inf, 0.0))))
    bad = {"a radius that is NaN": made(rod=nan), "a centre that is not finite": made(rod=moved),
           "inside out": made(rod=cylinder(radius=-RADIUS)), "empty": made(rod=cylinder(radius=0.0)),
           "one ring": made(rod=cylinder()[:1]), "no rings": made(rod=()), "no parts": BodyForm(1, 1, {})}
    for name, form in bad.items():
        refuses(ShapeError, lambda: body().body_weights(form, point), f"weights, {name}")
        refuses(ShapeError, lambda: body().body_field(form)(point), f"field, {name}")
        refuses(ShapeError, lambda: body().body_mesh(form), f"mesh, {name}")
    for name, points in {"NaN": np.full((1, 3), np.nan), "infinite": np.full((1, 3), np.inf),
                         "no points": np.zeros((0, 3)), "points of two numbers": np.zeros((2, 2))}.items():
        refuses(ShapeError, lambda: body().body_weights(good, points), f"body_weights of {name}")
    for name, points in {"NaN": np.full((1, 3), np.nan), "points of two numbers": np.zeros((2, 2))}.items():
        refuses(ShapeError, lambda: body().body_field(good)(points), f"a field at {name}")


def nothing_is_changed() -> None:
    form = made(rod=cylinder())
    held = copy.deepcopy(form)
    points = np.array([(0.3, 0.5, 0.0), (0.0, 0.2, 0.0)])
    before = points.copy()
    body().body_weights(form, points)
    body().body_field(form)(points)
    body().body_mesh(form)
    expect(np.array_equal(points, before), "the points are changed")
    expect(all(np.array_equal(a, b) for x, y in zip(form.parts["rod"], held.parts["rod"])
               for a, b in ((x.centre, y.centre), (x.r, y.r), (x.weights.weights, y.weights.weights))),
           "the form is changed")


# the triangles -------------------------------------------------------------------------------

def closed_and_outward(mesh, name: str, first: int, end: int) -> None:
    faces = mesh.faces[first:end]
    expect(len(faces) > 0, f"{name} has no faces")
    if not len(faces):
        return
    _, joined = np.unique(mesh.positions.round(9), axis=0, return_inverse=True)
    corners = joined.reshape(-1)[faces]
    edges = np.concatenate([corners[:, [0, 1]], corners[:, [1, 2]], corners[:, [2, 0]]])
    expect(bool(np.all(edges[:, 0] != edges[:, 1])), f"{name} has a triangle with two corners in one place")
    expect(len(np.unique(edges, axis=0)) == len(edges), f"{name} has an edge twice in one direction")
    expect(set(map(tuple, edges.tolist())) == set(map(tuple, edges[:, ::-1].tolist())), f"{name} is not closed")
    a, b, c = (mesh.positions[faces[:, i]] for i in range(3))
    volume = np.einsum("ij,ij->i", a, np.cross(b, c)).sum() / 6.0
    expect(volume > 0, f"{name} faces inward, volume {volume:.6f}")


def shaped(mesh, joints: int, message: str) -> None:
    count = len(mesh.positions)
    expect(mesh.positions.shape == (count, 3) and mesh.normals.shape == (count, 3) and mesh.uvs.shape == (count, 2),
           f"{message}: shapes {mesh.positions.shape} {mesh.normals.shape} {mesh.uvs.shape}")
    expect(np.issubdtype(mesh.faces.dtype, np.integer) and mesh.faces.ndim == 2 and mesh.faces.shape[1] == 3,
           f"{message}: faces {mesh.faces.shape}")
    near(np.linalg.norm(mesh.normals, axis=1), 1.0, 1e-9, f"{message}: length of a normal")
    lawful(mesh.weights, count, joints, message)
    ends = [0] + [end for _, _, end in mesh.parts]
    expect([first for _, first, _ in mesh.parts] == ends[:-1] and ends[-1] == len(mesh.faces),
           f"{message}: the parts do not cover the faces in order")


def mesh_of_cylinder() -> None:
    mesh = body().body_mesh(made(rod=cylinder(), other=cylinder(centre=(1.0, 0.0, 0.0))))
    shaped(mesh, 3, "mesh of two sticks")
    expect([name for name, _, _ in mesh.parts] == ["rod", "other"], f"parts {[p[0] for p in mesh.parts]}")
    for name, first, end in mesh.parts:
        expect(end - first == 96, f"{name}: {end - first} faces for 96")
        closed_and_outward(mesh, name, first, end)
        used = np.unique(mesh.faces[first:end])
        side = used[np.linalg.norm(mesh.positions[used][:, [0, 2]] - mesh.positions[used][:, [0, 2]].mean(0),
                                   axis=1) > 0.1]
        away = mesh.positions[side] - mesh.positions[used].mean(0)
        expect(bool(np.all(np.einsum("ij,ij->i", mesh.normals[side], away) > 0)), f"{name}: a normal points inward")
    for i, position in enumerate(mesh.positions):
        row = row_of(mesh.weights, i)
        expect(row.keys() == ({1} if position[1] < 0.5 else {2}), f"vertex {i} has weights {row}")


def mesh_with_a_pointed_end() -> None:
    low, high = cylinder()
    mesh = body().body_mesh(made(rod=(low, high._replace(r=np.zeros(24)))))
    shaped(mesh, 3, "mesh of a cone")
    closed_and_outward(mesh, "cone", 0, len(mesh.faces))
    expect(len(mesh.faces) == 48, f"a cone of {len(mesh.faces)} faces for 48")


# the shipped form ----------------------------------------------------------------------------

SIDED = ("shoulder", "upperarm", "forearm", "hand", "thigh", "shin", "foot")


def shipped() -> BodyForm:
    return body().load_body_form()


def twin(name: str) -> str:
    return name[:-2] + {"-l": "-r", "-r": "-l"}[name[-2:]] if name[-2:] in ("-l", "-r") else name


def ring_points(one: Ring) -> np.ndarray:
    return one.centre + one.r[:, None] * (np.cos(ANGLES)[:, None] * one.u + np.sin(ANGLES)[:, None] * one.v)


def loaded_form() -> None:
    data = contract_json("body_form")
    names = kit.load_rig().joints
    form = shipped()
    wanted = {"torso", "neck", "head"} | {f"{name}-{side}" for name in SIDED for side in "lr"}
    expect(set(form.parts) == wanted, f"parts {sorted(form.parts)}")
    expect((form.version, form.rig) == (data["version"], data["rig"]), f"version {form.version}, rig {form.rig}")
    for part in data["parts"]:
        rings = form.parts[part["name"]]
        expect([r.t for r in rings] == [r["t"] for r in part["rings"]], f"{part['name']}: t of the rings")
        for got, held in zip(rings, part["rings"]):
            near(np.stack([got.centre, got.u, got.v]), np.array([held["centre"], held["u"], held["v"]]), 0.0,
                 f"{part['name']}: frame of a ring")
            near(got.r, held["r"], 0.0, f"{part['name']}: radii")
            lawful(got.weights, 24, len(names), f"{part['name']}: weights")
            for i in (0, 5, 13):
                row = {names[j]: w for j, w in row_of(got.weights, i).items()}
                wanted_row = {name: w for name, w in held["weights"][i] if w > 0}
                expect(row.keys() == wanted_row.keys(), f"{part['name']}: joints {sorted(row)}")
                near([row.get(name, 0.0) for name in wanted_row], list(wanted_row.values()), 1e-5,
                     f"{part['name']}: weights of a sample")


def right_side() -> None:
    names = kit.load_rig().joints
    form = shipped()
    mirror = np.array((-1.0, 1.0, 1.0))
    for name in SIDED:
        for left, right in zip(form.parts[f"{name}-l"], form.parts[f"{name}-r"]):
            expect(left.t == right.t, f"{name}: t differs")
            expect(right.u[0] * left.u[0] >= 0, f"{name}: u does not lean to the same side")
            near(ring_points(right), (ring_points(left) * mirror)[(12 - np.arange(24)) % 24], 1e-9,
                 f"{name}: the right ring is not the mirrored left one")
            for i in range(24):
                a = {twin(names[j]): w for j, w in row_of(left.weights, (12 - i) % 24).items()}
                b = {names[j]: w for j, w in row_of(right.weights, i).items()}
                expect(a.keys() == b.keys() and all(abs(a[k] - b[k]) < 1e-9 for k in a),
                       f"{name}: sample {i} of the right side has weights {b} for {a}")
    # torso, neck and head are stored whole with their quads split one way, so only the limbs mirror exactly:
    # shins and feet lie far enough from the whole parts that those never measure here
    points = np.random.default_rng(2).uniform((-0.3, 0.0, -0.2), (0.3, 0.6, 0.3), (600, 3))
    field = body().body_field(form)
    near(field(points), field(points * mirror), 1e-9, "the field is not the same on both sides")
    here, there = body().body_weights(form, points), body().body_weights(form, points * mirror)
    for i in range(0, 600, 7):
        a = {twin(names[j]): w for j, w in row_of(here, i).items()}
        b = {names[j]: w for j, w in row_of(there, i).items()}
        expect(all(abs(a.get(k, 0.0) - b.get(k, 0.0)) < 1e-6 for k in set(a) | set(b)),
               f"weights differ between the sides at {points[i].round(3)}: {a} and {b}")


def shipped_mesh() -> None:
    form = shipped()
    mesh = body().body_mesh(form)
    shaped(mesh, len(kit.load_rig().joints), "mesh of the body")
    expect({name for name, _, _ in mesh.parts} == set(form.parts), "not every part is in the mesh")
    for name, first, end in mesh.parts:
        closed_and_outward(mesh, name, first, end)


def places(mesh) -> dict[str, np.ndarray]:
    """Faces of chest, thighs and forearms, away from the creases to their neighbours."""
    middle = mesh.positions[mesh.faces].mean(1)
    a, b, c = (mesh.positions[mesh.faces[:, i]] for i in range(3))
    normal = np.cross(b - a, c - a)
    normal /= np.linalg.norm(normal, axis=1, keepdims=True)
    part = np.empty(len(mesh.faces), object)
    for name, first, end in mesh.parts:
        part[first:end] = name
    x, y, z = middle.T
    found = {"chest": (part == "torso") & (y > 1.62) & (y < 1.86) & (np.abs(normal[:, 2]) > 0.8)}
    for side, sign in (("l", 1.0), ("r", -1.0)):
        outer = (normal[:, 0] * sign > -0.2) & (np.abs(normal[:, 1]) < 0.5)
        found[f"thigh-{side}"] = (part == f"thigh-{side}") & (y > 0.84) & (y < 1.02) & outer
        found[f"forearm-{side}"] = (part == f"forearm-{side}") & (y > 1.18) & (y < 1.38) & outer
    return {name: np.flatnonzero(chosen) for name, chosen in found.items()}


def shipped_distances() -> None:
    form = shipped()
    mesh = body().body_mesh(form)
    field = body().body_field(form)
    a, b, c = (mesh.positions[mesh.faces[:, i]] for i in range(3))
    normal = np.cross(b - a, c - a)
    normal /= np.linalg.norm(normal, axis=1, keepdims=True)
    for name, faces in places(mesh).items():
        expect(len(faces) >= 20, f"{name}: only {len(faces)} faces to measure")
        start = ((a + b + c) / 3.0)[faces]
        for distance in (0.0, 0.01, 0.025, 0.05):
            near(field(start + normal[faces] * distance), distance, 0.004, f"{name}, {distance} along the normal")


def surface_weights() -> None:
    """At a vertex of the mesh the weights are the vertex's own, where no other part lies over it."""
    form = shipped()
    mesh = body().body_mesh(form)
    field = body().body_field(form)
    chosen = np.unique(mesh.faces[np.concatenate(list(places(mesh).values()))])
    chosen = chosen[np.abs(field(mesh.positions[chosen])) < 1e-9]
    expect(len(chosen) > 100, f"only {len(chosen)} vertices lie bare")
    got = body().body_weights(form, mesh.positions[chosen])
    lawful(got, len(chosen), len(kit.load_rig().joints), "weights on the surface")
    for i, vertex in enumerate(chosen):
        a, b = row_of(got, i), row_of(mesh.weights, vertex)
        expect(all(abs(a.get(k, 0.0) - b.get(k, 0.0)) < 1e-6 for k in set(a) | set(b)),
               f"weights at a vertex: {a} for {b}")


def far_and_near_points() -> None:
    """The quick way to the nearest triangle gives what trying every triangle gives."""
    form = shipped()
    mesh = body().body_mesh(form)
    count = 1500 if FULL else 250
    random = np.random.default_rng(3)
    points = np.concatenate([random.uniform(-3.0, 3.0, (count // 5, 3)),
                             mesh.positions[random.integers(0, len(mesh.positions), count)]
                             + random.normal(0.0, 0.03, (count, 3))])
    wanted = np.full(len(points), np.inf)
    for name, first, end in mesh.parts:
        triangles = mesh.positions[mesh.faces[first:end]]
        gap = np.full(len(points), np.inf)
        turned = np.zeros(len(points))
        for i, p in enumerate(points):
            gap[i] = unsigned(p, triangles)
            turned[i] = winding(p, triangles)
        wanted = np.minimum(wanted, np.where(np.abs(turned) > 0.5, -gap, gap))
    near(body().body_field(form)(points), wanted, 1e-9, "against every triangle")


def unsigned(p: np.ndarray, triangles: np.ndarray) -> float:
    """Distance from one point to the nearest of the triangles: the plane where it falls inside, else the edges."""
    a, b, c = triangles[:, 0], triangles[:, 1], triangles[:, 2]
    n = np.cross(b - a, c - a)
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    height = np.einsum("ij,ij->i", p - a, n)
    foot = p - height[:, None] * n
    inside = np.ones(len(a), bool)
    edges = np.full(len(a), np.inf)
    for first, second in ((a, b), (b, c), (c, a)):
        edge = second - first
        inside &= np.einsum("ij,ij->i", np.cross(edge, foot - first), n) >= 0
        t = np.clip(np.einsum("ij,ij->i", p - first, edge) / np.einsum("ij,ij->i", edge, edge), 0.0, 1.0)
        edges = np.minimum(edges, np.linalg.norm(p - first - t[:, None] * edge, axis=1))
    return float(np.where(inside, np.abs(height), edges).min())


def winding(p: np.ndarray, triangles: np.ndarray) -> float:
    """How often the closed triangles wrap round a point: 1 inside, 0 outside."""
    a, b, c = (triangles[:, i] - p for i in range(3))
    la, lb, lc = (np.linalg.norm(v, axis=1) for v in (a, b, c))
    top = np.einsum("ij,ij->i", a, np.cross(b, c))
    bottom = (la * lb * lc + np.einsum("ij,ij->i", a, b) * lc + np.einsum("ij,ij->i", b, c) * la
              + np.einsum("ij,ij->i", c, a) * lb)
    return float(np.arctan2(top, bottom).sum() / (2.0 * np.pi))


def refused_forms() -> None:
    body()                                  # a missing module is this case's problem, not a crash
    held = kit.contract

    def changed(edit):
        def contract(name: str):
            data = copy.deepcopy(contract_json(name))
            if name == "body_form":
                edit(data)
            return data
        return contract

    def renamed(data) -> None:
        data["parts"][0]["rings"][0]["weights"][0][0][0] = "tail"

    try:
        kit.contract = changed(lambda data: data.update(rig=data["rig"] + 1))
        refuses(RigError, body().load_body_form, "a form made for another rig")
        kit.contract = changed(renamed)
        refuses(RigError, body().load_body_form, "a weight for a joint the rig lacks")
    finally:
        kit.contract = held


CASES = (field_of_cylinder, field_of_two_parts, weights_of_cylinder, weights_within_a_face, weights_keep_four,
         weights_from_the_part_that_measures, bad_shapes, nothing_is_changed, mesh_of_cylinder,
         mesh_with_a_pointed_end, loaded_form, right_side, shipped_mesh, shipped_distances, surface_weights,
         far_and_near_points, refused_forms)


def main() -> int:
    global FULL
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN")
    arguments = parser.parse_args()
    FULL = arguments.full
    cases = [case for case in CASES if not arguments.only or fnmatch.fnmatch(case.__name__, arguments.only)]
    if not cases:
        print(f"no case matches {arguments.only}")
        return 2
    install_fakes()
    total = 0
    for case in cases:
        before = len(problems)
        try:
            case()
        except Exception as error:
            problems.append(f"{type(error).__name__}: {error}")
        found = problems[before:]
        total += len(found)
        for line in found[:5]:
            print(f"FAIL {case.__name__}: {line}")
        if len(found) > 5:
            print(f"FAIL {case.__name__}: and {len(found) - 5} more")
    print(f"artkit body: {total} problems in {len(cases)} cases")
    return 1 if total else 0


if __name__ == "__main__":
    sys.exit(main())
