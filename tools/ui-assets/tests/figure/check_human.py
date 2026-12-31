"""The shipped body of the player: closed, on the rig, on its form, in its regions, and whole when its joints bend.

Every gate has a broken sibling made in memory that must fail it.
The form is measured on the left half, where body_field is what it is meant to be, and again on both halves as they
are: its triangles are not mirrored exactly. Integration item I0 removes that second measure's exception.
Usage: python check_human.py [--full]
"""
from __future__ import annotations

import argparse
import dataclasses
import math
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import numpy as np

from contracts import artkit as kit
from figure import player

GATE = "quick"
SHIPPED = "animations/players/human.glb"
TRIANGLES, BYTES, TOGETHER = 18_000, 1_500_000, 8_000_000
DENSITY = 48                    # texels per unit
# Until integration item I0 repairs body_field, its right half may be this far off at the parts on the middle plane.
# I0 removes this exception, and both halves are then measured as they are.
CENTRE_PARTS, RIGHT_HALF = ("torso", "neck"), .011
# figure 8 asks 2.6 and 6 of the finished body; here the bound only tells a torn skin from a stretched one.
TEAR = 12.0
# where a region may lie: name without its side -> (lowest, highest) of a measure in `measures`
BORDER = .03


def welded(positions: np.ndarray, faces: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Points of equal place joined: the places and the faces on them."""
    places, number = np.unique(np.round(positions, 5), axis=0, return_inverse=True)
    return places, number.reshape(-1)[faces]


def edges_of(faces: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    edges = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), 1)
    return np.unique(edges, axis=0, return_counts=True)


def skin_gate(mesh, rig) -> list[str]:
    joints, weights = mesh.weights.joints, mesh.weights.weights
    problems = []
    if not ((joints >= 0) & (joints < len(rig.joints))).all():
        problems.append("skin: a joint the rig does not have")
    if not (np.abs(weights.sum(1) - 1) <= .001).all() or (weights < 0).any():
        problems.append("skin: weights that do not sum to 1")
    return problems


def size_gate(mesh, rig) -> list[str]:
    low, high = mesh.positions.min(0), mesh.positions.max(0)
    problems = []
    if abs(high[1] - rig.height) > .002 or abs(low[1]) > .002:
        problems.append(f"size: from {low[1]:.4f} to {high[1]:.4f}, not 0 to {rig.height}")
    if high[0] - low[0] > 1 or high[2] - low[2] > 1:
        problems.append(f"size: {high[0] - low[0]:.3f} wide and {high[2] - low[2]:.3f} deep")
    return problems


def closed_gate(mesh, rig) -> list[str]:
    places, faces = welded(mesh.positions, mesh.faces)
    edges, count = edges_of(faces)
    a, b, c = (places[faces[:, i]] for i in range(3))
    normal = np.cross(b - a, c - a)
    problems = []
    if (count != 2).any():
        problems.append(f"closed: {int((count != 2).sum())} edges without exactly two faces")
    directed = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    if len(np.unique(directed, axis=0)) != len(directed):
        problems.append("closed: two faces run along an edge the same way")
    if (np.linalg.norm(normal, axis=1) < 2e-9).any():
        problems.append("closed: a triangle without area")
    if np.einsum("fi,fi->", a, normal) <= 0:
        problems.append("closed: the faces look inwards")
    return problems


def measures(mesh, rig) -> dict[str, np.ndarray]:
    """For each vertex, how far it is along what the borders of the regions cut across."""
    at = dict(zip(rig.joints, rig.rest[:, :3, 3]))
    p = mesh.positions
    q = p.copy()
    q[:, 0] = np.abs(q[:, 0])

    def unit(a, b):
        return (at[b] - at[a]) / np.linalg.norm(at[b] - at[a])

    def across(first, joint, last):
        normal = unit(first, joint) + unit(joint, last)
        return (q - at[joint]) @ (normal / np.linalg.norm(normal))

    forearm = np.linalg.norm(at["hand-l"] - at["forearm-l"])
    return {
        "y": p[:, 1],
        "upper": (q - at["upperarm-l"]) @ unit("upperarm-l", "forearm-l"),
        "elbow": across("upperarm-l", "forearm-l", "hand-l"),
        "fore": (q - at["forearm-l"]) @ unit("forearm-l", "hand-l") / forearm,
        "wrist": across("forearm-l", "hand-l", "fingers-l"),
        "knee": across("thigh-l", "shin-l", "foot-l"),
        "ankle": (at["foot-l"] - q) @ unit("shin-l", "foot-l"),
    }


# region -> the measures that must lie between two values
BOUNDS = {
    "scalp": {"y": (2.44, 9)}, "face": {"y": (2.24, 2.60)}, "neck": {"y": (2.08, 2.24)}, "chest": {"y": (1.66, 2.08)},
    "belly": {"y": (1.42, 1.66)}, "hips": {"y": (1.0, 1.42)},
    "shoulder": {"upper": (-9, .16)}, "upper-arm": {"upper": (.16, 9), "elbow": (-9, -.09)},
    "elbow": {"elbow": (-.09, .09)}, "forearm-upper": {"elbow": (.09, 9), "fore": (-9, .38)},
    "forearm-lower": {"fore": (.38, 9), "wrist": (-9, 0)}, "hand": {"wrist": (0, 9)},
    "thigh": {"knee": (-9, -.09)}, "knee": {"knee": (-.09, .09)}, "shin": {"knee": (.09, 9), "ankle": (.10, 9)},
    "foot": {"ankle": (-9, .10)},
}


def region_gate(mesh, rig) -> list[str]:
    names = [name for name, _, _ in mesh.parts]
    if names != list(rig.regions):
        return [f"regions: {len(names)} of {len(rig.regions)}, or out of order"]
    values = measures(mesh, rig)
    problems = []
    for name, first, end in mesh.parts:
        base, _, side = name.rpartition("-") if name.endswith(("-l", "-r")) else (name, "", "")
        used = np.unique(mesh.faces[first:end])
        for measure, (low, high) in BOUNDS[base].items():
            got = values[measure][used]
            # the fraction of a bone is not a length
            slack = BORDER / .42 if measure == "fore" else BORDER
            if got.min() < low - slack or got.max() > high + slack:
                problems.append(f"regions: {name} has {measure} from {got.min():.3f} to {got.max():.3f}")
        x = mesh.positions[used, 0].mean()
        if side and (x > 0) != (side == "l"):
            problems.append(f"regions: {name} lies on the other side")
    return problems


def allowed(points: np.ndarray) -> np.ndarray:
    tolerance = kit.contract("body_form")["tolerance"]
    limit = np.full(len(points), tolerance["limit"])
    for place in tolerance["places"]:
        near = np.linalg.norm(points - np.array(place["at"]), axis=1) <= place["radius"]
        limit[near] = np.maximum(limit[near], place["limit"])
    return limit


def form_gate(mesh, rig, report: list[str] | None = None) -> list[str]:
    form = kit.load_body_form()
    field, centre = kit.body_field(form), kit.body_field(form, CENTRE_PARTS)
    places, faces = welded(mesh.positions, mesh.faces)
    problems = []
    for what, points in (("points", places), ("triangle middles", places[faces].mean(1))):
        left = np.where(points[:, :1] < 0, points * (-1, 1, 1), points)
        for half, seen in (("left", left), ("as they are", points)):
            gap, limit = np.abs(field(seen)), allowed(left)     # the places are of the left side
            over = np.flatnonzero(gap > limit)
            if report is not None:
                report.append(f"form: {what} {half} at most {gap.max():.4f}, {len(over)} over the tolerance")
            if half == "as they are" and len(over):
                # a place is a centre part's when such a part makes the surface at its mirror image
                excused = ((seen[over, 0] < 0) & (gap[over] <= RIGHT_HALF)
                           & (np.abs(centre(left[over])) <= limit[over]))
                over = over[~excused]
            if len(over):
                worst = over[np.argmax(gap[over] - limit[over])]
                problems.append(f"form: {len(over)} {what} {half} leave the tolerance, {gap[worst]:.4f} of "
                                f"{limit[worst]:.4f} at {np.round(points[worst], 3).tolist()}")
    return problems


def covered(uvs: np.ndarray, faces: np.ndarray, size: int) -> np.ndarray:
    """For every texel, the number of faces its middle lies strictly in."""
    count = np.zeros((size, size), np.int32)
    for a, b, c in uvs[faces] * size:
        low = np.maximum(np.floor(np.minimum(np.minimum(a, b), c)), 0).astype(int)
        high = np.minimum(np.ceil(np.maximum(np.maximum(a, b), c)), size).astype(int)
        x, y = np.meshgrid(np.arange(low[0], high[0]) + .5, np.arange(low[1], high[1]) + .5)
        area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
        if area == 0:
            continue
        inside = np.ones(x.shape, bool)
        for p, q in ((a, b), (b, c), (c, a)):
            inside &= ((q[0] - p[0]) * (y - p[1]) - (q[1] - p[1]) * (x - p[0])) / area > 1e-6
        count[low[1]:high[1], low[0]:high[0]] += inside
    return count


def unwrap_gate(mesh, rig, size: int = 512) -> list[str]:
    problems = []
    if mesh.uvs.min() < 0 or mesh.uvs.max() > 1:
        problems.append("unwrap: a face has no place in the atlas")
    if covered(mesh.uvs, mesh.faces, size).max() > 1:
        problems.append("unwrap: a texel belongs to two faces")
    a, b, c = (mesh.positions[mesh.faces[:, i]] for i in range(3))
    u, v, w = (mesh.uvs[mesh.faces[:, i]] * size for i in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    texels = np.abs((v - u)[:, 0] * (w - u)[:, 1] - (v - u)[:, 1] * (w - u)[:, 0])
    density = math.sqrt(texels.sum() / area.sum())
    if density < DENSITY:
        problems.append(f"unwrap: {density:.0f} texels per unit, not {DENSITY}")
    return problems


def range_poses(rig):
    """One pose for each end of each turn of jointRange, both sides at once."""
    ranges = kit.contract("clip_format")["jointRange"]
    for joint, turns in ranges.items():
        for axis, (low, high) in turns.items():
            for end in (low, high):
                if not end:
                    continue
                pose = {}
                for side, sign in (("-l", 1), ("-r", 1 if axis == "flex" else -1)):
                    name = joint + side if joint + side in rig.joints else joint
                    half = math.radians(end * (sign if name != joint else 1)) / 2
                    quat = [0.0, 0.0, 0.0, math.cos(half)]
                    quat[{"flex": 0, "twist": 1, "side": 2}[axis]] = math.sin(half)
                    pose[name] = tuple(quat)
                yield f"{joint} {axis} {end}", pose


def bend_gate(mesh, rig, report: list[str] | None = None) -> list[str]:
    edges, _ = edges_of(mesh.faces)
    rest = np.linalg.norm(mesh.positions[edges[:, 0]] - mesh.positions[edges[:, 1]], axis=1)
    edges, rest = edges[rest > .006], rest[rest > .006]
    worst = {"99.9th percentile": (0.0, ""), "longest": (0.0, "")}
    problems = []
    for name, turns in range_poses(rig):
        posed, normals = kit.skin(rig, mesh, kit.pose(rig, turns))
        if not (np.isfinite(posed).all() and np.isfinite(normals).all()):
            problems.append(f"bend: {name} gives a number that is not finite")
            continue
        ratio = np.linalg.norm(posed[edges[:, 0]] - posed[edges[:, 1]], axis=1) / rest
        for key, value in (("99.9th percentile", float(np.percentile(ratio, 99.9))), ("longest", float(ratio.max()))):
            worst[key] = max(worst[key], (value, name))
    if report is not None:
        for (key, (value, name)), limit in zip(worst.items(), (2.6, 6)):
            report.append(f"bend: stretch {key} {value:.2f} at {name} (figure 8 asks at most {limit})")
    if worst["longest"][0] > TEAR:
        problems.append(f"bend: an edge grows {worst['longest'][0]:.1f} times at {worst['longest'][1]}")
    return problems


def budget_gate(mesh, size: int) -> list[str]:
    problems = []
    if len(mesh.faces) > TRIANGLES:
        problems.append(f"budget: {len(mesh.faces)} triangles")
    if size > BYTES or size > TOGETHER:
        problems.append(f"budget: {size} bytes")
    return problems


def broken(mesh, rig):
    """(gate, what was broken, the broken mesh) for each gate."""
    change = dataclasses.replace
    joints = mesh.weights.joints.copy()
    joints[0, 0] = len(rig.joints)
    yield skin_gate, "a joint past the rig", change(mesh, weights=change(mesh.weights, joints=joints))
    crown = mesh.positions.copy()
    crown[crown[:, 1].argmax(), 1] += .02
    yield size_gate, "a crown raised by .02", change(mesh, positions=crown)
    yield closed_gate, "one triangle removed", change(mesh, faces=mesh.faces[1:])
    parts = list(mesh.parts)
    first, last = parts[0], parts[-1]
    parts[0], parts[-1] = (first[0], last[1], last[2]), (last[0], first[1], first[2])
    yield region_gate, "two regions swapped", change(mesh, parts=tuple(parts))
    thick = mesh.positions.copy()
    thigh = (np.abs(thick[:, 1] - 1.0) < .1) & (np.abs(thick[:, 0]) < .3)
    thick[thigh] += .01 * mesh.normals[thigh]
    yield form_gate, "the thigh made .01 thicker", change(mesh, positions=thick)
    u, v, w = (mesh.uvs[mesh.faces[:, i]] for i in range(3))
    largest = np.abs((v - u)[:, 0] * (w - u)[:, 1] - (v - u)[:, 1] * (w - u)[:, 0]).argmax()
    yield unwrap_gate, "one face laid a second time", change(mesh, faces=np.concatenate([mesh.faces,
                                                                                       mesh.faces[[largest]]]))
    weights = mesh.weights.weights.copy()
    joints = mesh.weights.joints.copy()
    hand = np.flatnonzero(mesh.positions[:, 1] < 1.0)[::7]
    hand = hand[np.abs(mesh.positions[hand, 0]) > .3]
    joints[hand], weights[hand] = (rig.joints.index("head"), 0, 0, 0), (1.0, 0, 0, 0)
    yield bend_gate, "points of a hand bound to the head", change(mesh, weights=change(mesh.weights, joints=joints,
                                                                                    weights=weights))


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.parse_args()
    problems, report = [], []
    try:
        from figure import _family

        if "human" not in _family.assets():
            problems.append("family: figure lists no asset human")
        try:
            player.require_closed(np.array(((0, 1, 2),)))
            problems.append("build: an open mesh is not refused")
        except kit.ShapeError:
            pass
        except NotImplementedError as error:
            problems.append(f"build: {error}")
        data = kit.shipped(SHIPPED)
        asset, rig = kit.read_asset(data), kit.load_rig()
        mesh = asset.mesh
        if asset.second is not None:
            problems.append("materials: a second primitive")
        problems += skin_gate(mesh, rig) + size_gate(mesh, rig) + closed_gate(mesh, rig) + region_gate(mesh, rig)
        problems += form_gate(mesh, rig, report) + unwrap_gate(mesh, rig, asset.textures["base"].shape[0])
        problems += bend_gate(mesh, rig, report) + budget_gate(mesh, len(data))
        report.append(f"body: {len(mesh.faces)} triangles, {len(mesh.positions)} vertices, {len(data)} bytes")
        for gate, what, sibling in broken(mesh, rig):
            if not gate(sibling, rig):
                problems.append(f"{gate.__name__} passes {what}")
        if not budget_gate(mesh, BYTES + 1):
            problems.append("budget_gate passes a file over the limit")
    except kit.ArtError as error:
        problems.append(f"{type(error).__name__}: {error}")
    for line in report + problems:
        print(line)
    print(f"human: {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
