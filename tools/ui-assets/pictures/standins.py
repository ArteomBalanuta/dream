"""The stand-in of an item without a model: its part model, placed and bound as the game's StandInBuilder does it.

A worn part lies in the old body part's frame, which the old-* socket of the rig lays into the rest pose, and is bound
whole to the joint its centre lies at. A held item stays in its own frame, at the size it is drawn. Every material is
one texel, so the tint and the light reach a stand-in the way they reach a shipped model.

Matrices here are as the C# writes them: points are rows and stand on the left.
"""
import json
import math
import re
from typing import Callable, NamedTuple

import numpy as np

from contracts import artkit as kit
from pictures import assets, partmodels
from pictures.errors import Missing

ACTIONS = "dream/animations/actions.json"


class Paint(NamedTuple):
    colour: np.ndarray
    glow: np.ndarray | None
    metal: float
    roughness: float
    accent: float


def paints(read: partmodels.Read, enum_name: str) -> dict[str, Paint]:
    path = next(path for path, name in partmodels.CATALOGUES if name == enum_name)
    source = partmodels.text(read(path))
    glows = partmodels.glows(source, enum_name)
    surfaces = partmodels.surfaces(read, enum_name)
    return {name: Paint(colour, glows.get(name), *surfaces[name])
            for name, colour in partmodels.palette(source, enum_name).items()}


# matrices ------------------------------------------------------------------------------------

def scaled(x: float, y: float, z: float) -> np.ndarray:
    return np.diag((x, y, z, 1.0))


def moved(offset) -> np.ndarray:
    matrix = np.eye(4)
    matrix[3, :3] = offset
    return matrix


def _turned(degrees: float, first: int, second: int) -> np.ndarray:
    """The turn that takes the `first` axis towards the `second`."""
    angle = math.radians(degrees)
    matrix = np.eye(4)
    matrix[first, first] = matrix[second, second] = math.cos(angle)
    matrix[first, second], matrix[second, first] = math.sin(angle), -math.sin(angle)
    return matrix


def part_matrix(centre, size, how: dict) -> np.ndarray:
    """Size, then pitch about X, roll about Z, yaw about Y, then the place."""
    return (scaled(*size) @ _turned(how["pitch"], 1, 2) @ _turned(how["roll"], 0, 1) @ _turned(how["yaw"], 2, 0)
            @ moved(centre))


def side_attach(side: float, offset: float) -> np.ndarray:
    """Mirrored in X for the right side, then out to the limb's own axis."""
    return scaled(side, 1, 1) @ moved((side * offset, 0, 0))


def arm_offset(read: partmodels.Read) -> float:
    return float(re.search(r"ArmOffsetX\s*=\s*([\d.]+)f", partmodels.text(read(partmodels.RENDERER))).group(1))


def mesh(name: str, pieces: list, colours: dict[str, Paint], shape: Callable, bound: bool):
    """(kit.Mesh, textures) of pieces (unit shape, matrix, material, joint). `bound`: weighted to the joints."""
    used = list(dict.fromkeys(material for _, _, material, _ in pieces))
    points, normals, uvs, faces, joints, parts = [], [], [], [], [], []
    first = first_face = 0
    for number, (unit, matrix, material, joint) in enumerate(pieces):
        positions, directions, triangles = shape(unit)
        linear = matrix[:3, :3]
        turned = directions @ np.linalg.inv(linear).T
        points.append(positions @ linear + matrix[3, :3])
        normals.append(turned / np.linalg.norm(turned, axis=1, keepdims=True))
        uvs.append(np.tile(((used.index(material) + 0.5) / len(used), 0.5), (len(positions), 1)))
        # a mirrored piece turns its triangles round, so they still face outward
        faces.append((triangles[:, [0, 2, 1]] if np.linalg.det(linear) < 0 else triangles) + first)
        joints.append(np.tile((joint, 0, 0, 0), (len(positions), 1)))
        parts.append((f"{name}.{number}", first_face, first_face + len(triangles)))
        first += len(positions)
        first_face += len(triangles)

    def texels(value) -> np.ndarray:
        return np.round(np.clip([[value(colours[material]) for material in used]], 0, 1) * 255).astype(np.uint8)

    textures = {"base": texels(lambda p: p.colour),
                "surface": texels(lambda p: (1.0, p.roughness, p.metal, p.accent))}
    if any(colours[material].glow is not None for material in used):
        textures["glow"] = texels(lambda p: (0.0, 0.0, 0.0) if p.glow is None else p.glow)
    weights = None
    if bound:
        held = np.tile((1.0, 0.0, 0.0, 0.0), (first, 1))
        weights = kit.Weights(np.concatenate(joints).astype(np.int64), held)
    built = kit.Mesh(np.concatenate(points), np.concatenate(normals), np.concatenate(uvs), np.concatenate(faces),
                     weights, tuple(parts))
    return built, textures


# held items ------------------------------------------------------------------------------------

def _held_scale(read: partmodels.Read, name: str, parts: list) -> float:
    """HeldItemScale: the item's real length over the height of its part model."""
    source = partmodels.text(read(partmodels.HELD_SCALE))
    length = re.search(rf'"{re.escape(name)}"\s*=>\s*([\d.]+)f', source) or re.search(r"_\s*=>\s*([\d.]+)f", source)
    per_metre = re.search(r"ModelUnitsPerMetre\s*=\s*([\d.]+)f", source)
    corners = np.array([[x, y, z, 1] for x in (-.5, .5) for y in (-.5, .5) for z in (-.5, .5)])
    heights = np.concatenate([(corners @ part_matrix(c, s, how))[:, 1] for c, s, _, how in parts])
    return float(length.group(1)) * float(per_metre.group(1)) / np.ptp(heights)


def _kind(read: partmodels.Read, name: str, shield: bool) -> str:
    """The kind the ClipPlayer holds it by, from the game's action table."""
    listed = json.loads(partmodels.text(read(ACTIONS))).get("items", {})
    return listed.get(name, "shield" if shield else "unarmed")


# worn items ------------------------------------------------------------------------------------

# mount -> the sockets of the rig, the left side first
_SOCKETS = {"Head": ("old-head",), "Arms": ("old-arm-l", "old-arm-r"), "Legs": ("old-leg-l", "old-leg-r"),
            "Feet": ("old-foot-l", "old-foot-r")}


def _joint(mount: str, height: float, side: str, rest) -> str:
    """The joint a part is bound to, by the height of its centre at rest."""
    if mount == "Head":
        return "head"
    if mount == "Torso":
        return "spine2" if height > 1.5 else "pelvis"
    if mount == "Arms":
        if height > rest("forearm-l"):
            return "upperarm" + side
        return ("forearm" if height >= rest("hand-l") else "hand") + side
    if mount == "Legs":
        return ("thigh" if height > rest("shin-l") else "shin") + side
    if mount == "Feet":
        return ("shin" if height > rest("foot-l") else "foot") + side
    return "spine2"


def _worn_pieces(read: partmodels.Read, model: partmodels.Model) -> list:
    rig = kit.load_rig()

    def rest(joint: str) -> float:
        return float(rig.rest[rig.joints.index(joint), 1, 3])

    offset = arm_offset(read) if model.kind == "Arms" else 0.0
    sockets = _SOCKETS.get(model.kind, ("old-torso",))
    pieces = []
    for centre, size, material, how in model.parts:
        for name, side, letter in zip(sockets, (1.0, -1.0), ("-l", "-r")):
            joint, local = rig.sockets[name]
            attach = side_attach(side, offset) if len(sockets) == 2 else np.eye(4)
            matrix = (part_matrix(centre, size, how) @ attach @ np.asarray(local).T
                      @ moved(rig.rest[rig.joints.index(joint), :3, 3]))
            bound = _joint(model.kind, float(matrix[3, 1]), letter, rest)
            pieces.append((how["shape"], matrix, material, rig.joints.index(bound)))
    return pieces


def item(read: partmodels.Read, name: str) -> assets.Item:
    """The item as a manifest would describe it, with its part model for its asset. Missing without a part model."""
    for path, enum_name in partmodels.CATALOGUES:
        model = partmodels.catalogue(partmodels.text(read(path)), enum_name).get(name)
        if model is not None:
            break
    else:
        raise Missing(f"{name}: no part model, so there is no stand-in")

    held = model.kind in ("Hand", "Shield")
    slot = ("OffHand" if model.kind == "Shield" else "MainHand") if held else name.split(".")[1].capitalize()
    worn_by = next((key for key, ids in partmodels.members(read).items() if name in ids), None)
    facts = {"id": name, "slot": slot, "set": worn_by, "tier": partmodels.tier(read, name), "hides": []}

    if held:
        facts["held"] = {"grip": model.kind, "kind": _kind(read, name, model.kind == "Shield"), "secondHand": None}
        scale = _held_scale(read, name, model.parts)
        size = scaled(scale, scale, scale)
        pieces = [(how["shape"], part_matrix(centre, extent, how) @ size, material, -1)
                  for centre, extent, material, how in model.parts]
    else:
        pieces = _worn_pieces(read, model)
    built, textures = mesh(name, pieces, paints(read, enum_name), partmodels.shapes(read), bound=not held)
    return assets.Item(name, facts, kit.Asset(name, built, textures))
