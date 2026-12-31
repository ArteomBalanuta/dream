"""The player's body: one closed skin on the rig, in plain colours.

The skin is surface nets on the sculpted field, brought onto it, then eased until every point and every triangle
middle is inside the tolerances of the body form. body_field's right half is not quite the mirror of its left, so the
form is asked for the left half.
"""
from __future__ import annotations

import numpy as np

from contracts import artkit as kit
from figure import form, sculpt

NAME = "human"
CELL = .0235                                    # of the surface nets; closure hangs on this and the origin
LOW, HIGH = (-.60, -.05, -.40), (.60, 2.78, .40)
STEPS_ONTO_FIELD = 2
EASING_ROUNDS = 30
MARGIN = .0004                                  # how far inside its limit an eased place is aimed
SMOOTHING_ROUNDS = 12                           # of the weights
ATLAS = 512
SHADE = .8                                      # strength of the baked occlusion

# linear albedo, roughness
COLOURS = {
    "skin": ((.36, .21, .15), .6), "hair": ((.075, .045, .028), .7), "shirt": ((.33, .29, .22), .95),
    "trousers": ((.055, .050, .048), .95), "boots": ((.110, .060, .038), .52),
}
BOOT_TOP = .34                                  # the cuff, below the calf


def require_closed(faces) -> None:
    """Every edge of the triangles belongs to exactly two of them, else ShapeError."""
    faces = np.asarray(faces)
    edges = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), 1)
    count = np.unique(edges, axis=0, return_counts=True)[1]
    if (count != 2).any():
        raise kit.ShapeError(f"{NAME}: {int((count != 2).sum())} edges have not two faces")


# the mesh ------------------------------------------------------------------------------------

def _left(points: np.ndarray) -> np.ndarray:
    return np.where(points[:, :1] < 0, points * (-1, 1, 1), points)


def _limits(points: np.ndarray) -> np.ndarray:
    tolerance = kit.contract("body_form")["tolerance"]
    limit = np.full(len(points), tolerance["limit"])
    for place in tolerance["places"]:
        near = np.linalg.norm(_left(points) - np.array(place["at"]), axis=1) <= place["radius"]
        limit[near] = np.maximum(limit[near], place["limit"])
    return limit


def _flip_diagonals(points: np.ndarray, faces: np.ndarray, field, outward) -> np.ndarray:
    """Where a triangle's middle leaves the form or it looks inwards, the two triangles beside one of its edges take
    the other diagonal, if that is better."""
    faces = faces.copy()

    def judge(triangles: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """For each triangle: whether it looks inwards, and how far its middle is past the limit."""
        a, b, c = (points[triangles[:, i]] for i in range(3))
        middles = points[triangles].mean(1)
        inwards = (np.cross(b - a, c - a) * kit.gradient(outward, middles)).sum(1) <= 0
        return inwards, np.maximum(np.abs(field(middles)) - _limits(middles), 0)

    for _ in range(4):
        inwards, excess = judge(faces)
        beside = {(face[k], face[(k + 1) % 3]): (number, face[(k + 2) % 3])
                  for number, face in enumerate(faces.tolist()) for k in range(3)}
        pairs, turned = [], []
        for number in np.flatnonzero(inwards | (excess > 0)).tolist():
            face = faces[number].tolist()
            for k in range(3):
                a, b, c = face[k], face[(k + 1) % 3], face[(k + 2) % 3]
                other, d = beside[(b, a)]
                if c != d and (c, d) not in beside and (d, c) not in beside:
                    pairs.append((number, other))
                    turned += [(a, d, c), (d, b, c)]
        if not pairs:
            break
        turned = np.array(turned).reshape(-1, 2, 3)
        new_inwards, new_excess = (value.reshape(-1, 2) for value in judge(turned.reshape(-1, 3)))
        score = list(zip(new_inwards.sum(1).tolist(), new_excess.sum(1).tolist()))
        changed: set[int] = set()
        for i in sorted(range(len(pairs)), key=score.__getitem__):
            number, other = pairs[i]
            before = (int(inwards[number]) + int(inwards[other]), float(excess[number] + excess[other]))
            if number not in changed and other not in changed and score[i] < before:
                faces[number], faces[other] = turned[i]
                changed |= {number, other}
        if not changed:
            break
    return faces


def _ease(points: np.ndarray, faces: np.ndarray, field, outward) -> np.ndarray:
    """Moves points along the field's direction until every point and triangle middle is within its limit."""
    points = points.copy()
    for _ in range(EASING_ROUNDS):
        move, count = np.zeros_like(points), np.zeros(len(points))
        for places, members in ((points[faces].mean(1), faces), (points, np.arange(len(points))[:, None])):
            gap, limit = field(places), _limits(places)
            over = np.flatnonzero(np.abs(gap) > limit - MARGIN / 4)
            if not len(over):
                continue
            step = -(gap[over] - np.sign(gap[over]) * (limit[over] - MARGIN))[:, None] * kit.gradient(
                outward, places[over])
            for corner in range(members.shape[1]):
                np.add.at(move, members[over, corner], step)
                np.add.at(count, members[over, corner], 1)
        if not count.any():
            return points
        points += move / np.maximum(count, 1)[:, None]
    raise kit.ShapeError(f"{NAME}: the skin does not come within the tolerances of the body form")


def _form_distance(body_form):
    """body_field of the left half; a place asked before is not measured again."""
    measured, known = kit.body_field(body_form), {}

    def field(points) -> np.ndarray:
        keys = [row.tobytes() for row in np.ascontiguousarray(_left(points))]
        new = {key: i for i, key in enumerate(keys) if key not in known}
        if new:
            known.update(zip(new, measured(_left(points)[list(new.values())]).tolist()))
        return np.array([known[key] for key in keys])

    return field


def _surface(rig, body_form) -> tuple[np.ndarray, np.ndarray]:
    sculpted = sculpt.body(rig)
    field = _form_distance(body_form)
    points, faces = kit.surface_nets(sculpted, LOW, HIGH, CELL)
    for _ in range(STEPS_ONTO_FIELD):
        points = points - kit.gradient(sculpted, points) * sculpted(points)[:, None]
    faces = _flip_diagonals(points, faces, field, sculpted)
    points = _ease(points, faces, field, sculpted)
    faces = _flip_diagonals(points, faces, field, sculpted)
    points = _ease(points, faces, field, sculpted)
    require_closed(faces)
    return points, faces


# weights and regions -------------------------------------------------------------------------

def _weights(rig, points: np.ndarray, faces: np.ndarray) -> kit.Weights:
    """The weights of the body form, spread over the mesh and cut to the four largest."""
    dense = form.weights(rig, points)
    ends = np.unique(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=0)
    count = np.bincount(ends[:, 0], minlength=len(points))[:, None]
    for _ in range(SMOOTHING_ROUNDS):
        total = np.zeros_like(dense)
        np.add.at(total, ends[:, 0], dense[ends[:, 1]])
        dense = .5 * dense + .5 * total / count
    joints = np.argsort(-dense, axis=1, kind="stable")[:, :4]
    values = np.take_along_axis(dense, joints, 1)
    values /= values.sum(1, keepdims=True)
    return kit.Weights(joints, values)


def _regions(rig, points: np.ndarray) -> np.ndarray:
    """The region of each place, as its number in the rig: planes across the bones, on the limb that is nearest."""
    at = {joint["name"]: np.array(joint["at"], float) for joint in rig["joints"]}
    parts = sculpt.parts(rig)
    nearest = np.array(list(parts))[np.stack([field(points) for field in parts.values()], 1).argmin(1)]
    q = np.abs(points[:, :1]) * (1, 0, 0) + points * (0, 1, 1)        # the left side; the right one mirrors it
    y = points[:, 1]

    def unit(a, b):
        return (at[b] - at[a]) / np.linalg.norm(at[b] - at[a])

    def across(first, joint, last):
        normal = unit(first, joint) + unit(joint, last)
        return (q - at[joint]) @ (normal / np.linalg.norm(normal))

    arm, leg = np.char.startswith(nearest, "arm"), np.char.startswith(nearest, "leg")
    leg = (leg & (y < 1.42)) | (~arm & (y < 1.187))                  # the thighs start below the crotch
    side = np.where(points[:, 0] >= 0, "-l", "-r")

    hairline = np.minimum(2.505 + .55 * points[:, 2], 2.545)        # behind it, and above the brow
    trunk = np.select([y < 1.42, y < 1.66, y < 2.08, y < 2.24, y > hairline],
                      ["hips", "belly", "chest", "neck", "scalp"], "face")

    upper = (q - at["upperarm-l"]) @ unit("upperarm-l", "forearm-l")
    elbow = across("upperarm-l", "forearm-l", "hand-l")
    fore = (q - at["forearm-l"]) @ unit("forearm-l", "hand-l") / np.linalg.norm(at["hand-l"] - at["forearm-l"])
    arms = np.select([across("forearm-l", "hand-l", "fingers-l") > 0, (elbow > .09) & (fore >= .38), elbow > .09,
                      elbow >= -.09, upper > .16],
                     ["hand", "forearm-lower", "forearm-upper", "elbow", "upper-arm"], "shoulder")

    knee = across("thigh-l", "shin-l", "foot-l")
    above_ankle = (at["foot-l"] - q) @ unit("shin-l", "foot-l")
    hips = (q - at["thigh-l"]) @ unit("thigh-l", "shin-l") < .11
    legs = np.select([(knee > .09) & (above_ankle < .10), knee > .09, knee >= -.09, hips & (y >= 1.187)],
                     ["foot", "shin", "knee", "hips"], "thigh")

    names = np.where(arm, np.char.add(arms, side),
                     np.where(leg, np.where(legs == "hips", legs, np.char.add(legs, side)), trunk))
    number = {name: i for i, name in enumerate(rig["regions"])}
    return np.array([number[name] for name in names.tolist()])


def _cloth_of(rig, points: np.ndarray) -> np.ndarray:
    """The colour each place takes."""
    names = np.array(rig["regions"])[_regions(rig, points)]
    base = np.char.partition(names, "-")[:, 0]
    base = np.where(np.char.startswith(names, "upper-arm"), "upper-arm", base)
    base = np.where(np.char.startswith(names, "forearm"), "forearm", base)
    boots = (base == "foot") | ((base == "shin") & (points[:, 1] < BOOT_TOP))
    return np.select([boots, base == "scalp", np.isin(base, ("face", "neck", "hand")),
                      np.isin(base, ("hips", "thigh", "knee", "shin"))],
                     ["boots", "hair", "skin", "trousers"], "shirt")


# the file ------------------------------------------------------------------------------------

def build() -> bytes:
    """animations/players/human.glb."""
    rig = kit.contract("human_rig")
    points, faces = _surface(rig, kit.load_body_form())
    normals = kit.gradient(sculpt.body(rig), points)
    weights = _weights(rig, points, faces)
    of_face = _regions(rig, points[faces].mean(1))
    groups = tuple((name, np.flatnonzero(of_face == number)) for number, name in enumerate(rig["regions"]))
    empty = [name for name, members in groups if not len(members)]
    if empty:
        raise kit.ShapeError(f"{NAME}: no triangle in {', '.join(empty)}")
    mesh, texels = kit.unwrap(kit.Skin(points, normals, faces, weights, groups), ATLAS)

    painter = kit.Painter(texels, NAME)
    cloth = _cloth_of(rig, texels.positions)
    for kind, (colour, roughness) in COLOURS.items():
        painter.put(cloth == kind, colour=colour, roughness=roughness, metal=0)
    painter.ao(kit.occlusion(texels, [mesh]), SHADE)

    regions = {name: np.arange(first, end) for name, first, end in mesh.parts}
    return kit.body_glb(kit.Asset(NAME, mesh, painter.textures()), kit.load_rig(), regions)
