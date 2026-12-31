"""How joints and worn pieces bend: the measures of R049 to R052, R089, R090 and R095 to R097.

The measures are plain numpy on rest and posed positions; the contracts only read, pose and skin.
self_check() holds each of them to a made-up shape it accepts and one it refuses.
Rig space: +Y up, +Z forward, +X the figure's left; one unit is 40 px at real size, so 1 px is .025 units.
"""
import json
import struct
import sys
from pathlib import Path
from types import SimpleNamespace

import numpy as np

TOOLS = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(TOOLS))

from contracts import artkit, clip_player  # noqa: E402

DREAM = TOOLS.parents[1] / "dream"
BODY = DREAM / "animations" / "players" / "human.glb"
CLIPS = DREAM / "animations" / "clips"
EQUIPMENT = DREAM / "animations" / "equipment"
RIG_JSON = TOOLS / "contracts" / "human_rig.json"

PIXEL = .025

# R049 to R052. A limb is 6 px wide, so losing 40% of its section is 2 px.
# The edge limits were set against the rings and weights of contracts/body_form.json, posed alone at each extreme of
# `jointRange` in clip_format.json: at every extreme at least 93.2% of the edges stay within the two lengths.
# A share of .99 would refuse that body at the elbow from 45 degrees on.
EDGE_SHORTEST = .5      # posed length over rest length: below it the surface folds into itself
EDGE_LONGEST = 2.       # above it the surface is visibly pulled apart
EDGE_SHARE = .93        # of the edges around the joint; the inside of a bend shortens, which is natural
# The share of edges that may be longer than EDGE_LONGEST, which is tearing: 1% where that body holds it, else what it
# measured rounded up to the next half percent, and never above 3%.
STRETCHED_SHARE = {
    "elbow": .03,       # 2.503% at flex -135
    "knee": .01,        # 0% at every extreme
    "shoulder": .03,    # 3.74% at flex -150, held at the ceiling; the next worst is 2.08% at side -90
    "hip": .015,        # 1.15% at side 45
}
SECTION_KEPT = .60      # of the rest area of the section at the joint
OPENING = .5 * PIXEL    # two copies of one rest point that part further than half a pixel show a slit
WELD = 1e-4             # rest points this close are one point; writers round positions to 1e-5
RAYS = 32               # directions in which the section is measured
FEWEST_RAYS = 8         # with fewer, there is no surface around the joint to speak of
WEIGHTS_SUM = .01       # weightSumTolerance of contracts/actor_asset.json

# name of the joint -> (bone before it, joint, bone after it, radius around it that bends with it)
# The radius is about twice the half-width of the limb there, so the rigid rest of the figure cannot hide a bad bend.
JOINTS = {
    "elbow": ("upperarm", "forearm", "hand", .15),
    "knee": ("thigh", "shin", "foot", .20),
    "shoulder": ("clavicle", "upperarm", "forearm", .22),
    "hip": ("pelvis", "thigh", "shin", .25),
}
SIDES = (("l", "left"), ("r", "right"))


def report(problems):
    """Fails with every problem of a loop at once, at most 20 lines."""
    lines = list(problems)
    if len(lines) > 20:
        lines = lines[:19] + [f"... and {len(lines) - 19} more"]
    assert not lines, "\n" + "\n".join(lines)


def missing_files(requirement, paths, what):
    """One line naming what is not there, or none. Asked before any contract call, which could raise instead."""
    gone = [p for p in paths if not p.is_file()]
    if not gone:
        return []
    names = ", ".join(p.name for p in gone[:6]) + (", ..." if len(gone) > 6 else "")
    return [f"{requirement}: {len(paths)} {what} expected, {len(paths) - len(gone)} found in "
            f"{gone[0].parent}; missing: {names}"]


def item_paths(ids):
    return [EQUIPMENT / f"{i}.glb" for i in ids]


def unit(v):
    return v / max(float(np.linalg.norm(v)), 1e-12)


def weld(points):
    """A number per vertex, equal for vertices that lie on one rest point."""
    return np.unique(np.round(np.asarray(points) / WELD).astype(np.int64), axis=0, return_inverse=True)[1].reshape(-1)


def edges_of(faces):
    pairs = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=1)
    return np.unique(pairs, axis=0)


# a joint of one skinned surface -------------------------------------------------------------

def section_radii(points, faces, centre, normal, axis_u):
    """How far the surface is from `centre` in RAYS directions of the plane through it; inf where it is not met."""
    u = unit(axis_u - normal * float(axis_u @ normal))
    v = np.cross(normal, u)
    triangles = points[faces] - centre
    height = triangles @ normal
    above = height >= 0
    crossing = above.any(axis=1) & ~above.all(axis=1)
    triangles, height, above = triangles[crossing], height[crossing], above[crossing]
    radii = np.full(RAYS, np.inf)
    if not len(triangles):
        return radii
    # of the three edges of a crossing triangle exactly two change side
    ends = []
    for a, b in ((0, 1), (1, 2), (2, 0)):
        change = above[:, a] != above[:, b]
        share = np.where(change, height[:, a] / np.where(change, height[:, a] - height[:, b], 1.), 0.)
        ends.append((change, triangles[:, a] + share[:, None] * (triangles[:, b] - triangles[:, a])))
    changes = np.stack([c for c, _ in ends], axis=1)
    cuts = np.stack([p for _, p in ends], axis=1)[changes].reshape(-1, 2, 3)
    flat = np.stack([cuts @ u, cuts @ v], axis=2)
    start, along = flat[:, 0], flat[:, 1] - flat[:, 0]
    angles = np.arange(RAYS) * 2 * np.pi / RAYS + .01     # off the axes, where made-up shapes have their corners
    ray = np.stack([np.cos(angles), np.sin(angles)], axis=1)
    cross = ray[:, 0, None] * along[None, :, 1] - ray[:, 1, None] * along[None, :, 0]
    safe = np.where(np.abs(cross) < 1e-12, np.inf, cross)
    distance = (start[:, 0] * along[:, 1] - start[:, 1] * along[:, 0])[None, :] / safe
    where = (start[None, :, 0] * ray[:, 1, None] - start[None, :, 1] * ray[:, 0, None]) / safe
    hit = np.isfinite(safe) & (distance >= 0) & (where >= -1e-9) & (where <= 1 + 1e-9)
    return np.where(hit, distance, np.inf).min(axis=1)


class Joint:
    """One joint of a mesh. `chain` numbers the joints before, at and after it; `rest` is (J,4,4)."""

    def __init__(self, positions, faces, rest, chain, reach):
        self.rest_points, self.rest, self.chain, self.reach = positions, rest, chain, reach
        centre = rest[chain[1]][:3, 3]
        near = np.linalg.norm(positions[faces].mean(axis=1) - centre, axis=1)
        self.faces = faces[near <= reach]
        self.edges = edges_of(self.faces)
        self.lengths = np.linalg.norm(positions[self.edges[:, 0]] - positions[self.edges[:, 1]], axis=1)
        self.edges, self.lengths = self.edges[self.lengths > 1e-6], self.lengths[self.lengths > 1e-6]
        self.vertices = np.unique(self.faces)
        self.groups = weld(positions[self.vertices]) if len(self.vertices) else np.zeros(0, int)
        self.around = faces[near <= reach * 1.3]           # a little wider, so that no ray runs past a rim
        self.radii = self._radii(positions, rest)
        self.seen = self.radii <= reach                    # further off is the trunk, not the limb

    def _radii(self, points, matrices):
        before, at, after = (matrices[j][:3, 3] for j in self.chain)
        normal = unit(unit(at - before) + unit(after - at))
        if not normal.any():
            normal = unit(after - at)
        # the direction that was forward at rest, carried by the bone before the joint
        turn = matrices[self.chain[0]][:3, :3] @ self.rest[self.chain[0]][:3, :3].T
        return section_radii(points, self.around, at, normal, turn @ np.array([0., 0., 1.]))

    def measure(self, posed, matrices):
        """(share of edges within the limits, share too long, share of the section's area left, widest opening)."""
        now = np.linalg.norm(posed[self.edges[:, 0]] - posed[self.edges[:, 1]], axis=1) / self.lengths
        share = float(np.mean((now >= EDGE_SHORTEST) & (now <= EDGE_LONGEST))) if len(now) else 0.
        stretched = float(np.mean(now > EDGE_LONGEST)) if len(now) else 0.
        radii = self._radii(posed, matrices)
        radii = np.where(np.isfinite(radii), np.minimum(radii, self.reach), 0.)
        area = float(np.sum(radii[self.seen] ** 2) / np.sum(self.radii[self.seen] ** 2)) if self.seen.any() else 0.
        opening = 0.
        if len(self.vertices):
            points = posed[self.vertices]
            low = np.full((self.groups.max() + 1, 3), np.inf)
            high = -low
            np.minimum.at(low, self.groups, points)
            np.maximum.at(high, self.groups, points)
            opening = float(np.linalg.norm(high - low, axis=1).max())
        return share, stretched, area, opening

    def measurable(self):
        return len(self.edges) > 0 and int(self.seen.sum()) >= FEWEST_RAYS


def bend_faults(joint_name, share, stretched, area, opening):
    """What is wrong with a bent joint, by measure; empty when it bends well. Each value is (text, limit)."""
    faults = {}
    if share < EDGE_SHARE:
        faults["edges"] = (f"{share:.1%} of the edges keep {EDGE_SHORTEST} to {EDGE_LONGEST:g} times their length",
                           f"at least {EDGE_SHARE:.0%} expected")
    if stretched > STRETCHED_SHARE[joint_name]:
        faults["stretched"] = (f"{stretched:.2%} of the edges are longer than {EDGE_LONGEST:g} times their rest length",
                               f"at most {STRETCHED_SHARE[joint_name]:.1%}")
    if area < SECTION_KEPT:
        faults["section"] = (f"the section keeps {area:.0%} of its area", f"at least {SECTION_KEPT:.0%} expected")
    if opening > OPENING:
        faults["opening"] = (f"an edge opens by {opening:.4f} units", f"at most {OPENING:.4f}")
    return faults


def shipped_poses(problems):
    """Every key of every shipped clip as (clip, seconds, pose); a clip of another layer is played over `idle`."""
    names = set(clip_player.clip_names())
    for path in sorted(CLIPS.rglob("*.glb")):
        name = path.stem
        if name not in names:
            problems.append(f"{name}: {path} is no clip of clip_player.clip_names()")
            continue
        clip = artkit.read_clip(path.read_bytes())
        for seconds in clip.times:
            seconds = float(seconds)
            if clip.meta["layer"] == "body":
                yield name, seconds, clip_player.pose_at(name, seconds)
            else:
                yield name, seconds, clip_player.pose_at("idle", 0, upper=name, upper_seconds=seconds)


def judge_bend(requirement, joint_name):
    """The whole of R049 to R052: both sides of one joint of the body, in every key of every shipped clip."""
    problems = missing_files(requirement, [BODY], "body model")
    if not list(CLIPS.rglob("*.glb")):
        problems.append(f"{requirement}: at least 1 clip expected, 0 found below {CLIPS}")
    report(problems)

    rig = artkit.load_rig()
    mesh = artkit.read_asset(BODY.read_bytes()).mesh
    before, at, after, reach = JOINTS[joint_name]
    number = {name: i for i, name in enumerate(rig.joints)}
    joints = {}
    for side, word in SIDES:
        chain = [number[b if b == "pelvis" else f"{b}-{side}"] for b in (before, at, after)]
        joint = Joint(mesh.positions, mesh.faces, rig.rest, chain, reach)
        if joint.measurable():
            joints[word] = joint
        else:
            problems.append(f"{requirement}: no {word} {joint_name} to measure: no surface of {BODY.name} within "
                            f"{reach} units around the joint")
    # per side and measure, the worst value and where: edges and section by their least, the others by their most
    pick = (min, max, min, max)
    worst = {word: [None] * 4 for word in joints}
    posed_count = 0
    for clip, seconds, sample in shipped_poses(problems):
        posed_count += 1
        points, _ = artkit.skin(rig, mesh, sample.joints)
        for word, joint in joints.items():
            for i, value in enumerate(joint.measure(points, sample.joints)):
                seen = (value, f"{clip} at {seconds:.2f} s")
                worst[word][i] = seen if worst[word][i] is None else pick[i](worst[word][i], seen, key=lambda w: w[0])
    if not posed_count:
        problems.append(f"{requirement}: no key of a shipped clip was posed")
        report(problems)
    for word, found in worst.items():
        faults = bend_faults(joint_name, *(value for value, _ in found))
        for i, measure in enumerate(("edges", "stretched", "section", "opening")):
            if measure in faults:
                what, limit = faults[measure]
                problems.append(f"{requirement} {word} {joint_name}: {what} in {found[i][1]}, {limit}")
    report(problems)


# worn pieces --------------------------------------------------------------------------------

def quaternion(axis, degrees):
    """xyzw, about a unit axis."""
    half = np.radians(degrees) / 2
    return tuple(float(x) for x in np.append(np.asarray(axis, float) * np.sin(half), np.cos(half)))


def dense_weights(weights, joint_count):
    """(V,4) indices and weights -> (V,joint_count)."""
    out = np.zeros((len(weights.joints), joint_count))
    rows = np.repeat(np.arange(len(out)), weights.joints.shape[1])
    np.add.at(out, (rows, np.asarray(weights.joints, int).reshape(-1)), np.asarray(weights.weights, float).reshape(-1))
    return out


def parts(positions, faces):
    """The connected parts of a mesh, seams welded: a list of vertex numbers each."""
    point = weld(positions)
    label = np.arange(point.max() + 1)
    triangles = point[faces]
    while True:
        low = label[triangles].min(axis=1)
        new = label.copy()
        np.minimum.at(new, triangles.reshape(-1), np.repeat(low, 3))
        new = new[new]
        if np.array_equal(new, label):
            break
        label = new
    used = np.unique(faces)
    of_vertex = label[point]
    return [used[of_vertex[used] == k] for k in np.unique(of_vertex[used])]


def shoulder_pieces(positions, faces, weights, allowed, shoulder, elbow):
    """Parts bound rigidly (the same weights everywhere) to `allowed` joints only, on the upper half of the arm."""
    found = []
    for part in parts(positions, faces):
        mine = weights[part]
        rigid = np.ptp(mine, axis=0).max() <= 1e-3
        outside = np.delete(mine[0], allowed).sum()
        centre = positions[part].mean(axis=0)
        if rigid and outside <= 1e-3 and np.linalg.norm(centre - shoulder) < np.linalg.norm(centre - elbow):
            found.append(part)
    return found


def turn_degrees(rest, posed):
    """The angle of the rotation that best carries `rest` to `posed`."""
    a, b = rest - rest.mean(axis=0), posed - posed.mean(axis=0)
    u, _, vt = np.linalg.svd(a.T @ b)
    flip = np.diag([1., 1., np.sign(np.linalg.det(u @ vt))])
    turn = vt.T @ flip @ u.T
    return float(np.degrees(np.arccos(np.clip((np.trace(turn) - 1) / 2, -1, 1))))


def distance_to_surface(points, triangles):
    """The nearest distance from any of `points` to any of `triangles` (T,3,3)."""
    if not len(points) or not len(triangles):
        return np.inf
    best = np.inf
    a = triangles[:, 0]
    normal = np.cross(triangles[:, 1] - a, triangles[:, 2] - a)
    size = np.linalg.norm(normal, axis=1)
    normal = normal / np.maximum(size, 1e-12)[:, None]
    for chunk in np.array_split(points, max(1, len(points) // 128)):
        inside = np.ones((len(chunk), len(a)), bool)
        for i in range(3):
            start, end = triangles[:, i], triangles[:, (i + 1) % 3]
            edge = end - start
            from_start = chunk[:, None, :] - start[None]
            inside &= np.einsum("ptk,tk->pt", np.cross(edge[None], from_start), normal) >= 0
            share = np.clip(np.einsum("ptk,tk->pt", from_start, edge) / np.maximum((edge ** 2).sum(1), 1e-18), 0, 1)
            best = min(best, float(np.linalg.norm(from_start - share[..., None] * edge[None], axis=2).min()))
        height = np.abs(np.einsum("ptk,tk->pt", chunk[:, None, :] - a[None], normal))
        on_face = inside & (size > 1e-12)[None]
        if on_face.any():
            best = min(best, float(height[on_face].min()))
    return best


def limb_vertices(positions, joints, radius, side_sign):
    """Vertices on one side that lie within `radius` of the bones that run through `joints`."""
    near = np.full(len(positions), np.inf)
    for a, b in zip(joints[:-1], joints[1:]):
        share = np.clip((positions - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
        near = np.minimum(near, np.linalg.norm(positions - a - share[:, None] * (b - a), axis=1))
    return (near <= radius) & (positions[:, 0] * side_sign > 0)


def follows(rest, posed, delta, joint, axis, band, chosen):
    """The chosen vertices more than `band` past `joint` along `axis` should move by `delta` (4x4), those more than
    `band` short of it should stay. Returns (count before, worst before, count beyond, worst beyond)."""
    along = (rest - joint) @ axis
    before, beyond = chosen & (along < -band), chosen & (along > band)
    moved = rest @ delta[:3, :3].T + delta[:3, 3]

    def worst(mask, expected):
        return float(np.linalg.norm(posed[mask] - expected[mask], axis=1).max()) if mask.any() else 0.

    return int(before.sum()), worst(before, rest), int(beyond.sum()), worst(beyond, moved)


# the shipped items --------------------------------------------------------------------------

BODY_ITEMS = ("worn.body.leather-vest", "worn.body.chain-hauberk", "worn.body.plate-cuirass",
              "worn.body.sorcerer-regalia")
ALWAYS_PAULDRONS = "worn.body.plate-cuirass"
LEGS_ITEMS = ("worn.legs.leather-leggings", "worn.legs.chain-chausses", "worn.legs.plated-leggings",
              "worn.legs.plate-greaves", "worn.legs.sorcerer-greaves")
HANDS_ITEMS = ("worn.hands.leather-gloves", "worn.hands.iron-gauntlets", "worn.hands.plate-gauntlets",
               "worn.hands.sorcerer-gauntlets")
SHOULDER_REACH = .25    # the body's surface this close to the shoulder joint is its shoulder
PIECE_ON = 2 * PIXEL    # R089: a piece that sits on the shoulder is this close to it
PIECE_STAYS = 3 * PIXEL  # R090: one pixel more once the arm is raised, for the gap a turning shell opens
RAISE_DEGREES = 60      # R090: the arm lifted to the side
PIECE_TURNS = 25        # degrees; a half joint turns by 30 of the arm's 60, a piece on the clavicle by none


def whole_mesh(asset):
    """Everything an asset draws, as one mesh: a part may lie in either of its meshes."""
    first, second = asset.mesh, asset.second
    if second is None:
        return first
    vertices, triangles = len(first.positions), len(first.faces)
    weights = artkit.Weights(np.concatenate([first.weights.joints, second.weights.joints]),
                             np.concatenate([first.weights.weights, second.weights.weights]))
    return artkit.Mesh(np.concatenate([first.positions, second.positions]),
                       np.concatenate([first.normals, second.normals]),
                       np.concatenate([first.uvs, second.uvs]),
                       np.concatenate([first.faces, second.faces + vertices]), weights,
                       (*first.parts, *((name, a + triangles, b + triangles) for name, a, b in second.parts)))


def shoulders(requirement):
    """The body and the four body items with their pauldrons:
    (rig, body mesh, [(item, its mesh, {side word: [parts]})], {side: (body faces, shoulder, spine joint numbers)})."""
    paths = item_paths(BODY_ITEMS)
    report(missing_files(requirement, [BODY], "body model") + missing_files(requirement, paths, "body item models"))

    rig = artkit.load_rig()
    body = artkit.read_asset(BODY.read_bytes()).mesh
    number = {name: i for i, name in enumerate(rig.joints)}
    sides = {}
    for side, word in SIDES:
        shoulder = rig.rest[number[f"upperarm-{side}"]][:3, 3]
        near = np.linalg.norm(body.positions[body.faces].mean(axis=1) - shoulder, axis=1) <= SHOULDER_REACH
        sides[word] = (body.faces[near], shoulder, number[f"forearm-{side}"],
                       [number[f"{b}-{side}"] for b in ("clavicle", "shoulder-half", "upperarm")])
    items = []
    for name, path in zip(BODY_ITEMS, paths):
        mesh = whole_mesh(artkit.read_asset(path.read_bytes()))
        weights = dense_weights(mesh.weights, len(rig.joints))
        pieces = {}
        for side, word in SIDES:
            _, shoulder, elbow, allowed = sides[word]
            found = shoulder_pieces(mesh.positions, mesh.faces, weights, allowed, shoulder,
                                    rig.rest[elbow][:3, 3])
            if found:
                pieces[word] = found
        items.append((name, mesh, pieces))
    return rig, body, items, sides


def shoulder_problems(requirement, items):
    """The cuirass has pauldrons on both sides; the other three items may have none."""
    return [f"{requirement} {name}: no {word} shoulder piece: no part bound rigidly to clavicle, shoulder-half or "
            f"upperarm on the upper half of the arm"
            for name, _, pieces in items if name == ALWAYS_PAULDRONS for _, word in SIDES if word not in pieces]


def surface_of(mesh, pieces):
    """The faces of a mesh that belong to any of the parts."""
    wanted = np.zeros(len(mesh.positions), bool)
    wanted[np.concatenate(pieces)] = True
    return mesh.faces[wanted[mesh.faces].all(axis=1)]


def area_centre(positions, faces):
    corners = positions[faces]
    area = np.linalg.norm(np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]), axis=1)
    return (corners.mean(axis=1) * area[:, None]).sum(axis=0) / max(area.sum(), 1e-12)


# R096, R097: how far past a joint its blend reaches, the `bands` of contracts/human_rig.json
BAND = {b["joint"]: b["halfWidth"] for b in json.loads(RIG_JSON.read_text(encoding="utf-8"))["bands"]}
# joint -> (bone before it, joint, bone after it, degrees, axis it turns about for the left side,
#           sign for the right side, radius around the bones that holds the limb)
BENDS = {
    "shin": ("thigh", "shin", "foot", 90, (1, 0, 0), 1, .25),        # the knee: the foot goes back
    "hand": ("forearm", "hand", "fingers", 45, (0, 0, -1), -1, .20),  # the wrist: the palm turns inward
}
CLOTH_SHARE = .5        # a vertex mostly on cloth joints swings by the springs of its chain, not with the limb


def judge_follow(requirement, ids, bent):
    """R096 and R097: each item bends at the joint; what is past it goes with the limb, what is before it stays."""
    paths = item_paths(ids)
    report(missing_files(requirement, paths, "worn models"))

    rig = artkit.load_rig()
    number = {name: i for i, name in enumerate(rig.joints)}
    before, at, after, degrees, axis, mirror, radius = BENDS[bent]
    where = "knee" if bent == "shin" else "wrist"
    turns = {f"{at}-{side}": quaternion(axis, degrees * (1 if side == "l" else mirror)) for side, _ in SIDES}
    posed_joints = artkit.pose(rig, turns)
    cloth = [number[j] for j in rig.cloth]
    problems = []
    for name, path in zip(ids, paths):
        mesh = whole_mesh(artkit.read_asset(path.read_bytes()))
        posed, _ = artkit.skin(rig, mesh, posed_joints)
        soft = dense_weights(mesh.weights, len(rig.joints))[:, cloth].sum(axis=1) > CLOTH_SHARE
        for side, word in SIDES:
            start, joint, end = (rig.rest[number[f"{b}-{side}"]][:3, 3] for b in (before, at, after))
            bones = [start, joint, end]
            if bent == "hand":
                bones.append(2 * end - joint)           # to the finger tips
            chosen = limb_vertices(mesh.positions, np.array(bones), radius, 1 if side == "l" else -1) & ~soft
            index = number[f"{at}-{side}"]
            delta = posed_joints[index] @ np.linalg.inv(rig.rest[index])
            n_before, worst_before, n_beyond, worst_beyond = follows(
                mesh.positions, posed, delta, joint, unit(end - start), BAND[at], chosen)
            label = f"{requirement} {name} {word}"
            if not n_before or not n_beyond:
                problems.append(f"{label}: does not span the {where}: {n_before} vertices before it and {n_beyond} "
                                f"past it, both expected (band of {BAND[at]} units left out)")
                continue
            if worst_beyond > PIXEL:
                problems.append(f"{label}: past the {where} a vertex is {worst_beyond:.3f} units from where the "
                                f"{at} carries it at {degrees} degrees, at most {PIXEL}")
            if worst_before > PIXEL:
                problems.append(f"{label}: before the {where} a vertex moves {worst_before:.3f} units at {degrees} "
                                f"degrees, at most {PIXEL}")
    report(problems)


# the skin of a GLB, read without the contracts ----------------------------------------------

_TYPES = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def _accessor(document, binary, index):
    accessor = document["accessors"][index]
    view = document["bufferViews"][accessor["bufferView"]]
    kind, width = _TYPES[accessor["componentType"]], _WIDTHS[accessor["type"]]
    size = kind().itemsize * width
    stride = view.get("byteStride") or size
    start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
    raw = np.frombuffer(binary, np.uint8, stride * (accessor["count"] - 1) + size, start)
    rows = np.stack([raw[i * stride:i * stride + size] for i in range(accessor["count"])])
    values = np.frombuffer(rows.tobytes(), kind).reshape(-1, width)
    return values / np.iinfo(kind).max if accessor.get("normalized") else values


def skin_problems(data, rig_joints):
    """Why a GLB is not skinned to joints of the rig only, with weights that sum to 1. Empty when it is."""
    if len(data) < 20 or data[:4] != b"glTF":
        return ["not a GLB file"]
    length = struct.unpack_from("<I", data, 12)[0]
    document = json.loads(data[20:20 + length])
    binary = data[28 + length:]
    skins = document.get("skins") or []
    if not skins:
        return ["it has no skin"]
    out = []
    for node in document.get("nodes", []):
        if "mesh" not in node:
            continue
        if "skin" not in node:
            out.append("a mesh without a skin")
            continue
        names = [document["nodes"][j].get("name") for j in skins[node["skin"]]["joints"]]
        foreign = sorted({str(n) for n in names if n not in rig_joints})
        if foreign:
            out.append(f"joints the rig does not have: {', '.join(foreign[:5])}")
        for primitive in document["meshes"][node["mesh"]]["primitives"]:
            attributes = primitive["attributes"]
            if "JOINTS_0" not in attributes or "WEIGHTS_0" not in attributes:
                out.append("a primitive without JOINTS_0 and WEIGHTS_0")
                continue
            joints = _accessor(document, binary, attributes["JOINTS_0"])
            weights = _accessor(document, binary, attributes["WEIGHTS_0"]).astype(float)
            total = weights.sum(axis=1)
            wrong = np.abs(total - 1) > WEIGHTS_SUM
            if wrong.any():
                out.append(f"{int(wrong.sum())} vertices whose weights sum to {total[wrong][0]:.3f}, not 1")
            if (joints[weights > 0] >= len(names)).any():
                out.append("a weight on a joint number the skin does not have")
    if not any("mesh" in n for n in document.get("nodes", [])):
        out.append("it has no mesh")
    return out


def rig_joint_names():
    return {j["name"] for j in json.loads(RIG_JSON.read_text(encoding="utf-8"))["joints"]}


# made-up shapes -----------------------------------------------------------------------------

def _tube(split=False):
    """A limb of radius .07 along Y, its joint at the origin. With `split` the ring at the joint is there twice."""
    heights = list(np.linspace(.4, -.4, 33))
    if split:
        heights.insert(17, heights[16])
    angles = np.arange(16) * np.pi / 8
    positions = np.array([[.07 * np.cos(a), y, .07 * np.sin(a)] for y in heights for a in angles])
    faces = []
    for r in range(len(heights) - 1):
        if split and r == 16:
            continue                                       # the two copies of the ring are not joined
        for s in range(16):
            a, b = r * 16 + s, r * 16 + (s + 1) % 16
            faces += [[a, b, a + 16], [b, b + 16, a + 16]]
    return positions, np.array(faces)


def _at(point, degrees=0.):
    """A joint at `point`, turned about X."""
    c, s = np.cos(np.radians(degrees)), np.sin(np.radians(degrees))
    m = np.eye(4)
    m[1:3, 1:3] = [[c, -s], [s, c]]
    m[:3, 3] = point
    return m


def _rig(degrees):
    """The joints before, half, after and the end of the limb, bent by `degrees` at the origin."""
    end = _at((0, 0, 0), degrees) @ _at((0, -.4, 0))
    return np.array([_at((0, .4, 0)), _at((0, 0, 0), degrees / 2), _at((0, 0, 0), degrees), end])


def _skin(positions, weights, matrices):
    rest = _rig(0)
    moved = np.array([m @ np.linalg.inv(r) for m, r in zip(matrices, rest)])
    blended = np.einsum("vj,jab->vab", weights, moved[:3])
    return np.einsum("vab,vb->va", blended[:, :3, :3], positions) + blended[:, :3, 3]


def _smooth(positions):
    """Before -> half -> after over a band of .1 to each side."""
    t = np.clip(positions[:, 1] / .1, -1, 1)
    return np.stack([np.maximum(t, 0), 1 - np.abs(t), np.maximum(-t, 0)], axis=1)


def _sharp(positions, upper):
    return np.stack([upper, np.zeros(len(positions)), 1 - upper], axis=1).astype(float)


def _glb(joint_name, weight):
    """A skinned triangle: one joint, one weight per vertex."""
    joints = np.zeros((3, 4), np.uint8).tobytes()
    weights = np.array([[weight, 0, 0, 0]] * 3, np.float32).tobytes()
    binary = joints + weights
    document = {
        "nodes": [{"mesh": 0, "skin": 0}, {"name": joint_name}],
        "skins": [{"joints": [1]}],
        "meshes": [{"primitives": [{"attributes": {"JOINTS_0": 0, "WEIGHTS_0": 1}}]}],
        "bufferViews": [{"buffer": 0, "byteOffset": 0, "byteLength": 12},
                        {"buffer": 0, "byteOffset": 12, "byteLength": 48}],
        "accessors": [{"bufferView": 0, "componentType": 5121, "type": "VEC4", "count": 3},
                      {"bufferView": 1, "componentType": 5126, "type": "VEC4", "count": 3}],
    }
    text = json.dumps(document).encode()
    text += b" " * (-len(text) % 4)
    chunks = struct.pack("<II", len(text), 0x4E4F534A) + text + struct.pack("<II", len(binary), 0x004E4942) + binary
    return struct.pack("<4sII", b"glTF", 2, 12 + len(chunks)) + chunks


def self_check():
    """Each measure accepts a good made-up shape and refuses a bad one."""
    positions, faces = _tube()
    joint = Joint(positions, faces, _rig(0), (0, 2, 3), .15)
    assert joint.measurable()
    bent = _skin(positions, _smooth(positions), _rig(60))
    for name in JOINTS:
        assert not bend_faults(name, *joint.measure(bent, _rig(60))), f"a good bend is refused as a {name}"

    # folded: the section at the joint pressed flat
    flat = bent.copy()
    flat[np.abs(positions[:, 1]) < .15, 0] *= .1
    # torn: around the joint every other vertex is carried off by the wrong bone
    near = np.abs(positions[:, 1]) < .08
    wrong = _smooth(positions)
    wrong[near] = np.where((np.arange(len(positions))[near] % 2 == 0)[:, None], [1., 0, 0], [0, 0, 1.])
    torn = _skin(positions, wrong, _rig(90))
    # split: the ring at the joint is there twice and each copy goes with its own side
    halves, open_faces = _tube(split=True)
    split_joint = Joint(halves, open_faces, _rig(0), (0, 2, 3), .15)
    upper = np.arange(len(halves)) < 17 * 16
    split = _skin(halves, _sharp(halves, upper), _rig(60))
    for name in JOINTS:     # also at the joint with the widest limits
        assert "section" in bend_faults(name, *joint.measure(flat, _rig(60))), "a folded joint is accepted"
        faults = bend_faults(name, *joint.measure(torn, _rig(90)))
        assert "edges" in faults and "stretched" in faults, f"a torn joint is accepted: {faults}"
        assert "opening" in bend_faults(name, *split_joint.measure(split, _rig(60))), "a split seam is accepted"

    # a shell on the shoulder: a strip of two triangles and one far down the arm
    strip = np.array([[0, 0, 0], [.1, 0, 0], [0, 0, .1], [1, -.5, 0], [1.1, -.5, 0], [1, -.5, .1]], float)
    two = np.array([[0, 2, 1], [3, 5, 4]])
    assert len(parts(strip, two)) == 2
    weights = np.tile([0., 1., 0.], (6, 1))
    near = shoulder_pieces(strip, two, weights, [1], np.zeros(3), np.array([1., -.5, 0]))
    assert len(near) == 1 and near[0].tolist() == [0, 1, 2], "the piece on the shoulder alone is expected"
    mixed = weights.copy()
    mixed[1] = [.5, .5, 0]
    assert not shoulder_pieces(strip, two, mixed, [1], np.zeros(3), np.array([1., -.5, 0])), "a soft part is rigid"

    triangle = strip[:3][None]
    assert distance_to_surface(np.array([[.02, .01, .02]]), triangle) <= .011
    assert distance_to_surface(np.array([[.02, .2, .02]]), triangle) > 2 * PIXEL
    turned = strip[:3] @ _at((0, 0, 0), 60)[:3, :3].T
    assert abs(turn_degrees(strip[:3], turned) - 60) < .1 and turn_degrees(strip[:3], strip[:3] + .3) < .1

    chosen = limb_vertices(positions + (.2, 0, 0), np.array([[.2, .4, 0], [.2, -.4, 0]]), .2, 1)
    assert chosen.all() and not limb_vertices(positions + (.2, 0, 0), np.array([[.2, .4, 0], [.2, -.4, 0]]),
                                              .2, -1).any()
    down, everywhere = np.array([0., -1., 0.]), np.ones(len(positions), bool)
    rigid = _skin(positions, _sharp(positions, positions[:, 1] > 0), _rig(90))
    n_before, before, n_beyond, beyond = follows(positions, rigid, _rig(90)[2], np.zeros(3), down, .075, everywhere)
    assert n_before and n_beyond and max(before, beyond) <= PIXEL, "a piece that bends at the joint is refused"
    stiff = follows(positions, positions, _rig(90)[2], np.zeros(3), down, .075, everywhere)
    assert stiff[3] > PIXEL, "a piece that does not follow is accepted"
    dragged = _skin(positions, _sharp(positions, positions[:, 1] > .2), _rig(90))
    assert follows(positions, dragged, _rig(90)[2], np.zeros(3), down, .075, everywhere)[1] > PIXEL, \
        "a piece that is dragged along before the joint is accepted"

    # a second mesh, a trim on one side of the joint only, is judged with the first
    def drawn(chosen, joint_of, radius=1.):
        at = positions[chosen] * (radius, 1, radius)
        number = np.cumsum(chosen) - 1
        bound = np.zeros((len(at), 4), int)
        bound[:, 0] = joint_of(at)
        return artkit.Mesh(at, at, at[:, :2], number[faces[chosen[faces].all(axis=1)]],
                           artkit.Weights(bound, np.tile([1., 0, 0, 0], (len(at), 1))), (("part", 0, 1),))

    def judged(second):
        limb = drawn(everywhere, lambda at: np.where(at[:, 1] > 0, 0, 2))
        whole = whole_mesh(SimpleNamespace(mesh=limb, second=second))
        posed = _skin(whole.positions, dense_weights(whole.weights, 3), _rig(90))
        found = follows(whole.positions, posed, _rig(90)[2], np.zeros(3), down, .075,
                        np.ones(len(whole.positions), bool))
        return len(whole.positions), len(whole.faces), max(found[1], found[3])

    trim = drawn(positions[:, 1] > .2, lambda at: 0, 1.1)
    count, triangles, worst = judged(trim)
    assert count == len(positions) + len(trim.positions) and triangles > len(faces), "the second mesh is left out"
    assert worst <= PIXEL, "a good trim on one side of the joint is refused"
    assert judged(drawn(positions[:, 1] < -.2, lambda at: 0, 1.1))[2] > PIXEL, \
        "a trim that stays behind past the joint is accepted"

    assert not skin_problems(_glb("hand-l", 1.), {"hand-l"})
    assert skin_problems(_glb("tail", 1.), {"hand-l"}), "a foreign joint is accepted"
    assert skin_problems(_glb("hand-l", .5), {"hand-l"}), "weights that sum to .5 are accepted"
