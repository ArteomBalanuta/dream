"""ArtKit's rig and weights: the joints of HumanRig, posing with helper joints, skinning and the four bindings.

Usage: python check_artkit_rig.py [--full] [--only PATTERN]
"""
import argparse
import copy
import fnmatch
import importlib
import json
import math
import sys
from contextlib import contextmanager
from pathlib import Path

GATE = "quick"

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import numpy as np  # noqa: E402

import artkit  # noqa: E402
from contracts import artkit as kit  # noqa: E402
from contracts.artkit import Mesh, RigError, ShapeError, Weights  # noqa: E402

RIG = json.loads((TOOLS / "contracts" / "human_rig.json").read_text(encoding="utf-8"))
NAMES = [j["name"] for j in RIG["joints"]]
AT = {j["name"]: np.array(j["at"], float) for j in RIG["joints"]}
PARENT = {j["name"]: j["parent"] for j in RIG["joints"]}
CHAINS = {c["name"]: c for c in RIG["chains"]}

rig_module = importlib.import_module("artkit.rig")
bind = importlib.import_module("artkit.bind")

# the real functions, where the library has them; else a stand-in or the module under test
if not hasattr(artkit, "contract"):
    kit.contract = lambda name: json.loads((TOOLS / "contracts" / f"{name}.json").read_text(encoding="utf-8"))
if not hasattr(artkit, "load_rig"):
    kit.load_rig = rig_module.load_rig

FULL = False


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def close(got, expected, message, tolerance=1e-9):
    got, expected = np.asarray(got, float), np.asarray(expected, float)
    expect(got.shape == expected.shape, f"{message}: shape {got.shape}, expected {expected.shape}")
    expect(bool(np.all(np.abs(got - expected) <= tolerance)), f"{message}: {got.tolist()}, expected {expected.tolist()}")


def raises(error, call, message):
    try:
        call()
    except error as raised:
        return str(raised)
    except Exception as other:
        raise AssertionError(f"{message}: {type(other).__name__}: {other}, expected {error.__name__}") from other
    raise AssertionError(f"{message}: no {error.__name__}")


def quat(axis, degrees):
    axis = np.array(axis, float) / np.linalg.norm(axis)
    half = math.radians(degrees) / 2
    return (*(axis * math.sin(half)).tolist(), math.cos(half))


def turn(axis, degrees):
    """Rodrigues, column vectors."""
    x, y, z = np.array(axis, float) / np.linalg.norm(axis)
    a = math.radians(degrees)
    cross = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return np.eye(3) + math.sin(a) * cross + (1 - math.cos(a)) * cross @ cross


def index(name):
    return NAMES.index(name)


def row(weights, vertex=0):
    """joint name -> weight, the entries that carry more than a writer's rounding would keep."""
    out = {}
    for joint, weight in zip(weights.joints[vertex], weights.weights[vertex]):
        if weight > 1e-6:
            out[NAMES[joint]] = out.get(NAMES[joint], 0.0) + float(weight)
    return out


def same_row(weights, expected, message, vertex=0, tolerance=1e-6):
    got = row(weights, vertex)
    expect(set(got) == set(expected) and all(abs(got[k] - expected[k]) <= tolerance for k in got),
           f"{message}: {got}, expected {expected}")


def sound(weights, vertices, message):
    expect(weights.joints.shape == (vertices, 4) and weights.weights.shape == (vertices, 4),
           f"{message}: shapes {weights.joints.shape} and {weights.weights.shape}")
    expect(weights.joints.dtype == np.int64 and weights.weights.dtype == np.float64,
           f"{message}: dtypes {weights.joints.dtype} and {weights.weights.dtype}")
    expect(bool(np.all(weights.weights >= 0)), f"{message}: a negative weight")
    close(weights.weights.sum(axis=1), np.ones(vertices), f"{message}: rows sum")
    expect(bool(np.all((weights.joints >= 0) & (weights.joints < len(NAMES)))), f"{message}: a joint outside the rig")
    expect(bool(np.all(weights.joints[weights.weights == 0] == 0)), f"{message}: an unused entry that is not joint 0")


@contextmanager
def contract_gives(data):
    before = kit.contract
    kit.contract = lambda name: data
    try:
        yield
    finally:
        kit.contract = before


# rig -----------------------------------------------------------------------------------------

def load_rig_joints():
    rig = rig_module.load_rig()
    expect(list(rig.joints) == NAMES and len(NAMES) == 58, f"joints: {rig.joints}")
    expect(list(rig.parents) == [-1 if PARENT[n] is None else index(PARENT[n]) for n in NAMES], "parents")
    expect(rig.rest.shape == (58, 4, 4) and rig.rest.dtype == np.float64, f"rest: {rig.rest.shape} {rig.rest.dtype}")
    for i, name in enumerate(NAMES):
        expected = np.eye(4)
        expected[:3, 3] = AT[name]
        close(rig.rest[i], expected, f"rest of {name}")
    expect(rig.height == RIG["height"] and rig.version == RIG["version"], f"height {rig.height}, version {rig.version}")
    expect(list(rig.regions) == RIG["regions"] and len(rig.regions) == 26, f"regions: {rig.regions}")
    cloth = [j["name"] for j in RIG["joints"] if j["kind"] == "cloth"]
    expect(list(rig.cloth) == cloth and len(cloth) == 24, f"cloth: {rig.cloth}")
    expect(dict(rig.helpers) == {h["joint"]: (h["follows"], 0.5) for h in RIG["halves"]} and len(rig.helpers) == 10,
           f"helpers: {rig.helpers}")


def load_rig_sockets():
    rig = rig_module.load_rig()
    expect(sorted(rig.sockets) == sorted(s["name"] for s in RIG["sockets"]), f"sockets: {list(rig.sockets)}")
    for socket in RIG["sockets"]:
        joint, local = rig.sockets[socket["name"]]
        expect(joint == socket["joint"], f"joint of {socket['name']}: {joint}")
        world = rig.rest[index(joint)] @ local
        x, y, z, w = np.array(socket["rotation"], float) / np.linalg.norm(socket["rotation"])
        angle = math.degrees(2 * math.acos(max(-1.0, min(1.0, w))))
        expected = turn((x, y, z), angle) if angle > 1e-6 else np.eye(3)
        close(world[:3, :3], expected, f"rotation of {socket['name']}", 1e-6)
        close(world[:3, 3], socket["at"], f"place of {socket['name']}")
        close(local[3], [0, 0, 0, 1], f"last row of {socket['name']}")


def load_rig_refuses():
    def broken(field, change):
        data = copy.deepcopy(RIG)
        change(data)
        with contract_gives(data):
            message = raises(RigError, rig_module.load_rig, f"a broken {field}")
        expect(field in message, f"the message does not name {field}: {message}")

    for field in ("version", "height", "joints", "halves", "sockets", "chains", "regions"):
        broken(field, lambda data: data.pop(field))
    broken("joints", lambda data: data["joints"][3].update(parent="no-such"))
    broken("joints", lambda data: data["joints"][3].update(at=[0, 1]))
    broken("joints", lambda data: data["joints"][3].update(at=[0, float("nan"), 0]))
    broken("joints", lambda data: data["joints"][3].update(name="pelvis"))
    broken("halves", lambda data: data["halves"][0].update(follows="no-such"))
    broken("halves", lambda data: data["halves"][0].update(joint="no-such"))
    broken("sockets", lambda data: data["sockets"][0].update(joint="no-such"))
    broken("chains", lambda data: data["chains"][0]["joints"].append("no-such"))


def pose_at_rest():
    rig = rig_module.load_rig()
    close(rig_module.pose(rig, {}), rig.rest, "no turns")
    close(rig_module.pose(rig, {"forearm-l": (0, 0, 0, 1)}), rig.rest, "identity turn")


def pose_helpers():
    rig = rig_module.load_rig()
    axes = [(1, 0, 0), (0, 1, 0), (1, 2, -1)]
    angles = [0, 60, 90, 115]
    if FULL:
        axes += np.random.default_rng(7).normal(size=(12, 3)).tolist()
        angles += list(range(5, 180, 10))
    for helper, (follows, _) in rig.helpers.items():
        for axis in axes:
            for angle in angles:
                joints = rig_module.pose(rig, {follows: quat(axis, angle)})
                parent = joints[index(PARENT[helper])]
                local = parent[:3, :3].T @ joints[index(helper)][:3, :3]
                close(local, turn(axis, angle / 2), f"{helper} with {follows} at {angle} about {axis}")
                close(joints[index(helper)][:3, 3], joints[index(follows)][:3, 3], f"pivot of {helper}")


def pose_helpers_take_the_short_way():
    rig = rig_module.load_rig()
    positive = quat((1, 0, 0), 90)
    negative = tuple(-v for v in positive)
    close(rig_module.pose(rig, {"forearm-l": negative}), rig_module.pose(rig, {"forearm-l": positive}), "-q and q")
    # 200 degrees one way is 160 the other: q.w < 0 must be flipped before the halving
    joints = rig_module.pose(rig, {"forearm-l": quat((1, 0, 0), 200)})
    close(joints[index("elbow-half-l")][:3, :3], turn((1, 0, 0), -80), "half of 200 degrees")


def pose_follows_parents():
    rig = rig_module.load_rig()
    joints = rig_module.pose(rig, {"upperarm-l": quat((0, 0, 1), 90)})
    r = turn((0, 0, 1), 90)
    for name in ("forearm-l", "hand-l", "fingers-l"):
        close(joints[index(name)][:3, 3], AT["upperarm-l"] + r @ (AT[name] - AT["upperarm-l"]), f"place of {name}")
        close(joints[index(name)][:3, :3], r, f"turn of {name}")
    close(joints[index("upperarm-r")], rig.rest[index("upperarm-r")], "the other arm")
    both = rig_module.pose(rig, {"upperarm-l": quat((0, 0, 1), 90), "forearm-l": quat((1, 0, 0), -45)})
    close(both[index("forearm-l")][:3, :3], r @ turn((1, 0, 0), -45), "turns compose parent first")
    close(both[index("hand-l")][:3, 3],
          joints[index("forearm-l")][:3, 3] + r @ turn((1, 0, 0), -45) @ (AT["hand-l"] - AT["forearm-l"]), "hand")
    # a quaternion that is not of unit length turns the same way
    scaled = tuple(3 * v for v in quat((0, 0, 1), 90))
    close(rig_module.pose(rig, {"upperarm-l": scaled}), joints, "length of a quaternion")


def pose_offsets():
    rig = rig_module.load_rig()
    moved = rig_module.pose(rig, {}, pelvis=(0, -0.5, 0.25))
    close(moved[index("root")], rig.rest[index("root")], "pelvis leaves root")
    close(moved[1:, :3, 3], rig.rest[1:, :3, 3] + [0, -0.5, 0.25], "pelvis moves all below it")
    moved = rig_module.pose(rig, {}, root=(1, 2, 3))
    close(moved[:, :3, 3], rig.rest[:, :3, 3] + [1, 2, 3], "root moves everything")


def pose_refuses():
    rig = rig_module.load_rig()
    raises(RigError, lambda: rig_module.pose(rig, {"no-such": (0, 0, 0, 1)}), "an unknown joint")
    for helper in rig.helpers:
        raises(RigError, lambda: rig_module.pose(rig, {helper: (0, 0, 0, 1)}), f"a turn for {helper}")
    nan = float("nan")
    for bad in ((nan, 0, 0, 1), (0, 0, 0, 0), (0, 0, 1), (float("inf"), 0, 0, 1)):
        raises(ShapeError, lambda: rig_module.pose(rig, {"head": bad}), f"the turn {bad}")
    raises(ShapeError, lambda: rig_module.pose(rig, {}, pelvis=(0, nan, 0)), "a pelvis offset of NaN")
    raises(ShapeError, lambda: rig_module.pose(rig, {}, root=(0, 0)), "a root offset of two numbers")


def mesh_of(positions, normals, joints, weights):
    positions, normals = np.array(positions, float), np.array(normals, float)
    bound = Weights(np.array(joints, np.int64), np.array(weights, float))
    return Mesh(positions, normals, np.zeros((len(positions), 2)), np.array([[0, 1, 2]], np.int64), bound,
                (("part", 0, 1),))


def sample_mesh():
    f, u, h = index("forearm-l"), index("upperarm-l"), index("head")
    return mesh_of([[0.4, 1.4, 0], [0.38, 1.55, 0.02], [0, 2.4, 0.1]], [[1, 0, 0], [0, 0, 1], [0, 1, 0]],
                   [[f, 0, 0, 0], [f, u, 0, 0], [h, 0, 0, 0]], [[1, 0, 0, 0], [0.5, 0.5, 0, 0], [1, 0, 0, 0]])


def skin_at_rest():
    rig = rig_module.load_rig()
    mesh = sample_mesh()
    positions, normals = rig_module.skin(rig, mesh, rig_module.pose(rig, {}))
    close(positions, mesh.positions, "positions at rest", 1e-12)
    close(normals, mesh.normals, "normals at rest", 1e-12)


def skin_posed():
    rig = rig_module.load_rig()
    mesh = sample_mesh()
    before = [mesh.positions.copy(), mesh.normals.copy(), mesh.weights.joints.copy(), mesh.weights.weights.copy()]
    joints = rig_module.pose(rig, {"forearm-l": quat((1, 0, 0), -90)})
    given = joints.copy()
    positions, normals = rig_module.skin(rig, mesh, joints)
    r, pivot = turn((1, 0, 0), -90), AT["forearm-l"]
    turned = pivot + (mesh.positions - pivot) @ r.T
    close(positions[0], turned[0], "a vertex of the forearm")
    close(positions[1], (turned[1] + mesh.positions[1]) / 2, "a vertex half on the forearm")
    close(positions[2], mesh.positions[2], "a vertex of the head")
    close(normals[0], r @ mesh.normals[0], "its normal")
    blended = r @ mesh.normals[1] + mesh.normals[1]
    close(normals[1], blended / np.linalg.norm(blended), "a blended normal is of unit length")
    for array, kept in zip((mesh.positions, mesh.normals, mesh.weights.joints, mesh.weights.weights, joints),
                           (*before, given)):
        close(array, kept, "skin changed an argument", 0)


def skin_with_one_row():
    rig = rig_module.load_rig()
    mesh = sample_mesh()
    one = Weights(np.array([[index("head"), 0, 0, 0]], np.int64), np.array([[1.0, 0, 0, 0]]))
    mesh = Mesh(mesh.positions, mesh.normals, mesh.uvs, mesh.faces, one, mesh.parts)
    positions, _ = rig_module.skin(rig, mesh, rig_module.pose(rig, {}, root=(0, 1, 0)))
    close(positions, mesh.positions + [0, 1, 0], "one row holds for every vertex")


def skin_refuses():
    rig = rig_module.load_rig()
    mesh = sample_mesh()
    rest = rig_module.pose(rig, {})

    def with_weights(weights, positions=mesh.positions):
        return Mesh(positions, mesh.normals, mesh.uvs, mesh.faces, weights, mesh.parts)

    joints, weights = mesh.weights.joints, mesh.weights.weights
    raises(ShapeError, lambda: rig_module.skin(rig, with_weights(None), rest), "a mesh without weights")
    raises(ShapeError, lambda: rig_module.skin(rig, with_weights(Weights(joints[:2], weights[:2])), rest), "two rows")
    raises(RigError, lambda: rig_module.skin(rig, with_weights(Weights(joints + 58, weights)), rest), "joint 58")
    raises(RigError, lambda: rig_module.skin(rig, with_weights(Weights(joints - 58, weights)), rest), "a negative joint")
    raises(ShapeError, lambda: rig_module.skin(rig, with_weights(Weights(joints, weights * np.nan)), rest), "NaN weights")
    raises(ShapeError, lambda: rig_module.skin(rig, with_weights(mesh.weights, mesh.positions * np.nan), rest), "NaN")
    raises(ShapeError, lambda: rig_module.skin(rig, mesh, rest[:10]), "ten joints")
    raises(ShapeError, lambda: rig_module.skin(rig, mesh, rest * np.nan), "NaN joints")


# bind ----------------------------------------------------------------------------------------

def rigid_is_one_row():
    for name in NAMES:
        weights = bind.rigid(name)
        sound(weights, 1, f"rigid {name}")
        same_row(weights, {name: 1.0}, f"rigid {name}")
    raises(RigError, lambda: bind.rigid("no-such"), "an unknown joint")


def lame_shares_with_a_helper():
    weights = bind.lame("forearm-l", "elbow-half-l", 0.25)
    sound(weights, 1, "lame")
    same_row(weights, {"forearm-l": 0.75, "elbow-half-l": 0.25}, "the share is the helper's")
    for share, joint in ((0, "upperarm-l"), (1, "elbow-half-l")):
        weights = bind.lame("upperarm-l", "elbow-half-l", share)
        sound(weights, 1, f"share {share}")
        same_row(weights, {joint: 1.0}, f"share {share}")
    weights = bind.lame("elbow-half-l", "elbow-half-l", 0.5)
    sound(weights, 1, "a helper with itself")
    same_row(weights, {"elbow-half-l": 1.0}, "a helper with itself")


def lame_refuses():
    raises(RigError, lambda: bind.lame("no-such", "elbow-half-l", 0.5), "an unknown joint")
    raises(RigError, lambda: bind.lame("forearm-l", "no-such", 0.5), "an unknown helper")
    raises(RigError, lambda: bind.lame("upperarm-l", "forearm-l", 0.5), "a joint that is no helper")
    for share in (-0.1, 1.1, float("nan")):
        raises(ShapeError, lambda: bind.lame("forearm-l", "elbow-half-l", share), f"share {share}")


def ball(centre):
    return lambda points: np.linalg.norm(points - np.array(centre, float), axis=1) - 0.1


def smooth_by_distance():
    reach = {"thigh-l": ball((0, 0, 0)), "shin-l": ball((1, 0, 0))}
    points = np.array([[0, 0, 0], [0.5, 0, 0], [0.45, 0, 0], [1, 0, 0]], float)
    given = points.copy()
    weights = bind.smooth(points, reach, 0.1)
    sound(weights, 4, "smooth")
    close(points, given, "smooth changed its points", 0)
    expect(row(weights, 0)["thigh-l"] > 0.99 and row(weights, 3)["shin-l"] > 0.99, "at a joint's own place")
    same_row(weights, {"thigh-l": 0.5, "shin-l": 0.5}, "half way", 1)
    expect(0.5 < row(weights, 2)["thigh-l"] < 0.99, f"near half way: {row(weights, 2)}")
    wider = bind.smooth(points, reach, 1.0)
    expect(row(wider, 2)["thigh-l"] < row(weights, 2)["thigh-l"], "a wider blend mixes more")
    hard = bind.smooth(points, reach, 0)
    sound(hard, 4, "blend 0")
    same_row(hard, {"thigh-l": 1.0}, "blend 0 takes the nearest", 2)
    same_row(hard, {"thigh-l": 0.5, "shin-l": 0.5}, "blend 0 with two nearest", 1)


def smooth_keeps_four():
    joints = ["pelvis", "spine1", "spine2", "neck", "head", "root"]
    reach = {name: ball((0.1 * i, 0, 0)) for i, name in enumerate(joints)}
    points = np.random.default_rng(3).uniform(-0.2, 0.7, (5000 if FULL else 200, 3))
    weights = bind.smooth(points, reach, 0.3)
    sound(weights, len(points), "six fields")
    at_start = bind.smooth([[0, 0, 0]], reach, 0.3)
    expect(set(row(at_start)) == set(joints[:4]), f"the four nearest: {row(at_start)}")


def smooth_refuses():
    reach = {"head": ball((0, 0, 0))}
    point = np.zeros((1, 3))
    raises(RigError, lambda: bind.smooth(point, {"no-such": ball((0, 0, 0))}, 0.1), "an unknown joint")
    raises(ShapeError, lambda: bind.smooth(point, {}, 0.1), "no fields")
    raises(ShapeError, lambda: bind.smooth(np.zeros((0, 3)), reach, 0.1), "no points")
    raises(ShapeError, lambda: bind.smooth(np.zeros((3,)), reach, 0.1), "one bare point")
    raises(ShapeError, lambda: bind.smooth(point * np.nan, reach, 0.1), "a point of NaN")
    raises(ShapeError, lambda: bind.smooth(point, {"head": lambda p: np.full(len(p), np.nan)}, 0.1), "a field of NaN")
    raises(ShapeError, lambda: bind.smooth(point, {"head": lambda p: np.zeros(len(p) + 1)}, 0.1), "a field too long")
    for blend in (-1, float("nan"), float("inf")):
        raises(ShapeError, lambda: bind.smooth(point, reach, blend), f"blend {blend}")


def chain(name):
    return CHAINS[name]["joints"]


def mid(name, segment):
    """The middle of the segment below joint `segment` of a chain."""
    places = [AT[j] for j in chain(name)] + [np.array(CHAINS[name]["tip"], float)]
    return (places[segment] + places[segment + 1]) / 2


CLOAK = ("cloak-l", "cloak", "cloak-r")


def cloak():
    return [chain(name) for name in CLOAK]


def cloth_down_a_chain():
    joints = chain("cloak")
    above = AT[joints[0]] + [0, 0.2, 0]
    points = np.array([AT[joints[0]], above, *(mid("cloak", i) for i in range(4)), CHAINS["cloak"]["tip"],
                       [0, 0.2, -0.28]], float)
    given = points.copy()
    weights = bind.cloth(points, cloak())
    sound(weights, len(points), "cloth")
    close(points, given, "cloth changed its points", 0)
    same_row(weights, {"spine2": 1.0}, "the top of a cloak", 0)
    same_row(weights, {"spine2": 1.0}, "above the top", 1)
    for i, name in enumerate(joints):
        same_row(weights, {name: 1.0}, f"the middle of {name}", 2 + i)
    same_row(weights, {"cloak-4": 1.0}, "the tip", 6)
    same_row(weights, {"cloak-4": 1.0}, "below the tip", 7)
    between = bind.cloth([(mid("cloak", 1) + mid("cloak", 2)) / 2], cloak())
    expect(set(row(between)) == {"cloak-2", "cloak-3"}, f"between two joints: {row(between)}")


def cloth_without_steps():
    joints = chain("cloak")
    places = [AT[joints[0]] + [0, 0.1, 0], *(AT[j] for j in joints), np.array(CHAINS["cloak"]["tip"], float)]
    count = 2000 if FULL else 200
    points = np.concatenate([np.linspace(a, b, count) for a, b in zip(places, places[1:])])
    weights = bind.cloth(points, cloak())
    dense = np.zeros((len(points), len(NAMES)))
    np.add.at(dense, (np.arange(len(points))[:, None], weights.joints), weights.weights)
    step = np.abs(np.diff(dense, axis=0)).max()
    expect(step < (0.01 if FULL else 0.1), f"weights jump down the cloak by {step:.3f}")


def cloth_between_chains():
    y = float(mid("cloak", 2)[1])
    xs = np.linspace(-0.45, 0.45, 901 if FULL else 181)
    points = np.stack([xs, np.full(len(xs), y), np.full(len(xs), -0.3)], axis=1)
    weights = bind.cloth(points, cloak())
    sound(weights, len(points), "across the cloak")
    allowed = {"spine2", *(j for name in CLOAK for j in chain(name))}
    swapped = {f"{j}-l": f"{j}-r" for j in chain("cloak")} | {f"{j}-r": f"{j}-l" for j in chain("cloak")}
    dense = np.zeros((len(xs), len(NAMES)))
    np.add.at(dense, (np.arange(len(xs))[:, None], weights.joints), weights.weights)
    for i in (0, len(xs) // 4, len(xs) // 2):
        expect(set(row(weights, i)) <= allowed, f"joints at x {xs[i]:.2f}: {row(weights, i)}")
        mirrored = {swapped.get(name, name): value for name, value in row(weights, i).items()}
        same_row(weights, mirrored, f"left and right at x {xs[i]:.2f}", len(xs) - 1 - i)
    step = np.abs(np.diff(dense, axis=0)).max()
    expect(step < (0.02 if FULL else 0.08), f"weights jump across the cloak by {step:.3f}")


def cloth_of_a_skirt():
    front, back = chain("skirt-front"), chain("skirt-back")
    weights = bind.cloth([AT[front[0]], mid("skirt-front", 1), mid("skirt-back", 0)], [front, back])
    sound(weights, 3, "skirt")
    same_row(weights, {"pelvis": 1.0}, "the waist", 0)
    same_row(weights, {"skirt-front-2": 1.0}, "the front hem", 1)
    same_row(weights, {"skirt-back-1": 1.0}, "the back", 2)
    short = bind.cloth([mid("cloak", 0), mid("cloak", 3)], [chain("cloak")[:2]])
    same_row(short, {"cloak-1": 1.0}, "the first joints of a chain", 0)
    same_row(short, {"cloak-2": 1.0}, "below a shortened chain", 1)


def cloth_refuses():
    point = np.zeros((1, 3))
    raises(RigError, lambda: bind.cloth(point, [["no-such"]]), "an unknown joint")
    raises(RigError, lambda: bind.cloth(point, [["thigh-l", "shin-l"]]), "joints that are no cloth")
    raises(RigError, lambda: bind.cloth(point, [["cloak-2", "cloak-1"]]), "a chain upside down")
    raises(RigError, lambda: bind.cloth(point, [["cloak-1", "cloak-3"]]), "a chain with a gap")
    raises(ShapeError, lambda: bind.cloth(point, []), "no chains")
    raises(ShapeError, lambda: bind.cloth(point, [[]]), "an empty chain")
    raises(ShapeError, lambda: bind.cloth(np.zeros((0, 3)), cloak()), "no points")
    raises(ShapeError, lambda: bind.cloth(point * np.nan, cloak()), "a point of NaN")


CASES = [load_rig_joints, load_rig_sockets, load_rig_refuses, pose_at_rest, pose_helpers, pose_helpers_take_the_short_way,
         pose_follows_parents, pose_offsets, pose_refuses, skin_at_rest, skin_posed, skin_with_one_row, skin_refuses,
         rigid_is_one_row, lame_shares_with_a_helper, lame_refuses, smooth_by_distance, smooth_keeps_four,
         smooth_refuses, cloth_down_a_chain, cloth_without_steps, cloth_between_chains, cloth_of_a_skirt, cloth_refuses]


def main():
    global FULL
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="more angles, points and poses")
    parser.add_argument("--only", metavar="PATTERN", help="the cases whose names match")
    options = parser.parse_args()
    FULL = options.full
    cases = [c for c in CASES if options.only is None or fnmatch.fnmatchcase(c.__name__, options.only)]
    if not cases:
        print(f"check_artkit_rig: no case matches {options.only!r}")
        return 2
    problems = 0
    for case in cases:
        try:
            case()
        except Exception as error:
            problems += 1
            print(f"FAIL {case.__name__}: {type(error).__name__}: {' '.join(str(error).split())[:300]}")
    print(f"check_artkit_rig: {problems} problems, {len(cases)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
