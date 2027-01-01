"""Measures of enemy movement, and a small reader of the enemy clips that shipped at 1fbfac0d.

Every measure works on poses as contracts/clip_player.py gives them: (frames, joints, 4, 4) matrices in model space,
column vectors, +y up, the enemy facing +z. `model` is what contracts/artkit.read_enemy returns, or `read_glb` below.
"""
import json
import struct
from types import SimpleNamespace

import numpy as np

PIXEL = 0.025  # world units in one pixel at the game's size (picture_tool.md)
FRAME = 1.0 / 60.0
CONTACT_RATE = 120  # frames a second for foot contacts


def skinned_joints(model) -> np.ndarray:
    """The joints that move a part of the mesh. Pole targets and other helpers draw nothing."""
    weights = model.mesh.weights
    return np.unique(weights.joints[weights.weights > 0])


def skin(model, poses: np.ndarray, vertices: np.ndarray | None = None) -> np.ndarray:
    """The mesh (or the given vertices of it) in each pose: (frames, V, 3) in model space."""
    mesh = model.mesh
    pick = slice(None) if vertices is None else vertices
    points = np.c_[mesh.positions[pick], np.ones(len(mesh.positions[pick]))]
    joints, weights = mesh.weights.joints[pick], mesh.weights.weights[pick]
    out = []
    for pose in poses:
        matrices = pose @ model.inverse_bind
        out.append(np.einsum("vk,vkij,vj->vi", weights, matrices[joints], points)[:, :3])
    return np.array(out)


def scale_of(model, size: float) -> float:
    """World units in one model unit: `size` is the enemy's height in the world, at rest."""
    height = np.ptp(skin(model, model.rest[None])[0][:, 1])
    assert height > 0, "the model's mesh has no height"
    return size / height


def _rotations(poses: np.ndarray, parents) -> np.ndarray:
    """Each joint's turn against its parent: (frames, joints, 3, 3)."""
    turns = poses[..., :3, :3] / np.linalg.norm(poses[..., :3, :3], axis=-2, keepdims=True)
    local = turns.copy()
    for joint, parent in enumerate(parents):
        if parent >= 0:
            local[:, joint] = np.swapaxes(turns[:, parent], -1, -2) @ turns[:, joint]
    return local


def frame_turns(poses: np.ndarray, parents) -> np.ndarray:
    """Degrees each joint turns from one frame to the next: (frames - 1, joints)."""
    local = _rotations(poses, parents)
    step = np.swapaxes(local[:-1], -1, -2) @ local[1:]
    skew = np.stack([step[..., 2, 1] - step[..., 1, 2], step[..., 0, 2] - step[..., 2, 0],
                     step[..., 1, 0] - step[..., 0, 1]], axis=-1)
    trace = np.trace(step, axis1=-1, axis2=-2)
    return np.degrees(np.arctan2(np.linalg.norm(skew, axis=-1), trace - 1.0))


def added_turn(change: np.ndarray, first: np.ndarray, second: np.ndarray, parents, joints) -> tuple[float, int, int]:
    """The most a change adds to one joint's turn in a frame, over the larger turn of the two clips running alone.

    All three have the same frames. A clip alone may be a frame early or late against its part of the change, since no
    contract fixes the phase below a frame, so the larger of the neighbouring frames counts. Returns (degrees, frame,
    joint).
    """
    alone = np.maximum(frame_turns(first, parents), frame_turns(second, parents))
    near = np.maximum(alone, np.maximum(np.r_[alone[:1], alone[:-1]], np.r_[alone[1:], alone[-1:]]))
    added = (frame_turns(change, parents) - near)[:, joints]
    frame, column = np.unravel_index(np.argmax(added), added.shape)
    return float(added[frame, column]), int(frame), int(joints[column])


def soles(model, size: float, feet: int) -> list[np.ndarray]:
    """The vertex numbers of each sole: those within a pixel of the lowest point at rest, by side, and for four feet
    by front and hind."""
    rest = skin(model, model.rest[None])[0]
    low = np.flatnonzero(rest[:, 1] <= rest[:, 1].min() + PIXEL / scale_of(model, size))
    left = rest[low, 0] > 0
    groups = [low[left], low[~left]]
    if feet == 4:
        middle = (rest[low, 2].max() + rest[low, 2].min()) / 2
        groups = [g[side] for g in groups for side in (rest[g, 2] > middle, rest[g, 2] <= middle)]
    assert len(groups) == feet and all(len(g) for g in groups), f"the mesh does not show {feet} soles at rest"
    return groups


def sole_paths(model, poses: np.ndarray, size: float, feet: int) -> list[np.ndarray]:
    """For each foot, its sole's vertices in each pose, in world units: (frames, vertices, 3)."""
    scale = scale_of(model, size)
    return [skin(model, poses, sole) * scale for sole in soles(model, size, feet)]


def stances(path: np.ndarray, speed: float, rate: float = CONTACT_RATE) -> list[tuple[float, float]]:
    """For each stance of one foot: how far it ends up over the ground from where it landed, and the ground covered.

    `path` is the sole against the body, which runs towards +z at `speed`. The point that carries the foot is the lowest
    of the sole in the first of two frames. The foot stands while that point is within a pixel of the lowest the foot
    reaches and is carried backwards against the body, which a swinging foot never is.
    """
    frames = np.arange(len(path) - 1)
    carrier = path[:-1, :, 1].argmin(axis=1)
    before, after = path[frames, carrier], path[frames + 1, carrier]
    step = (after - before)[:, [0, 2]]
    planted = (before[:, 1] <= path[..., 1].min() + PIXEL) & (step[:, 1] < 0)
    step[:, 1] += speed / rate
    edges = np.flatnonzero(np.diff(np.r_[False, planted, False])).reshape(-1, 2)
    return [(float(np.linalg.norm(step[a:b].sum(axis=0))), float((b - a) * speed / rate)) for a, b in edges]


def slide(paths: list[np.ndarray], speed: float, rate: float = CONTACT_RATE) -> float:
    """The way planted feet move over the ground, as a share of the ground covered while they stand."""
    total = np.zeros(2)
    for foot, path in enumerate(paths):
        found = stances(path, speed, rate)
        assert sum(covered for _, covered in found) >= 3 * speed / rate, f"foot {foot} never stands: no stance was found"
        total += np.sum(found, axis=0)
    return float(total[0] / total[1])


def slide_bound(old: float, paths: list[np.ndarray], speed: float, rate: float = CONTACT_RATE) -> float:
    """The most a gait may slide: half of what it slid at 1fbfac0d, but never less than a pixel in a stance, since
    less cannot be seen. A long stance counts for more, so that slivers of a frame or two do not raise the floor."""
    covered = np.array([ground for path in paths for _, ground in stances(path, speed, rate)])
    return max(old / 2, float(PIXEL * covered.sum() / np.square(covered).sum()))


def ground_error(ground: np.ndarray, seconds: np.ndarray, speed: float, scale: float) -> float:
    """The most the ground moved under the enemy differs from `speed` times the time, in world units."""
    return float(np.max(np.abs(np.linalg.norm(ground, axis=1) * scale - speed * seconds)))


def farthest_move(points: np.ndarray, others: np.ndarray, scale: float) -> float:
    """The farthest any point of one run of the mesh lies from the same point of the other, in world units."""
    return float(np.max(np.linalg.norm(points - others, axis=-1)) * scale)


def sink(points: np.ndarray, standing: np.ndarray, scale: float) -> float:
    """The most the middle of the mesh lies below where it is in `standing`, frame for frame, in world units."""
    return float(np.max(standing[..., 1].mean(axis=-1) - points[..., 1].mean(axis=-1)) * scale)


def weighted_to(model, names: list[str]) -> np.ndarray:
    """The vertices that follow the named joints for the most part."""
    joints = [model.joints.index(name) for name in names]
    weights = model.mesh.weights
    found = np.flatnonzero((weights.weights * np.isin(weights.joints, joints)).sum(axis=1) > 0.5)
    assert len(found), f"no vertex follows {names}"
    return found


def blow(reach: np.ndarray, seconds: np.ndarray, strike: float) -> tuple[float, float, float]:
    """A blow is drawn back and then goes forward until it stops. `reach` is how far forward the striking part is at
    each moment. Returns (reach drawn back, the farthest the blow gets, the farthest within a frame of `strike`)."""
    drawn = int(np.argmin(np.where(seconds <= strike + 1e-9, reach, np.inf)))
    farthest = reach[drawn]
    for value in reach[drawn:]:
        if value < farthest - PIXEL:
            break
        farthest = max(farthest, value)
    near = reach[np.abs(seconds - strike) <= FRAME + 1e-9]
    return float(reach[drawn]), float(farthest), float(near.max())


# The clips of 1fbfac0d, which no locked contract can read before read_enemy exists.

_COMPONENTS = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def read_glb(data: bytes) -> SimpleNamespace:
    """A GLB with one skin and LINEAR keys, in the shape of artkit's EnemyModel; scale keys are left out."""
    length = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + length])
    binary = data[28 + length:]

    def accessor(number: int) -> np.ndarray:
        entry = doc["accessors"][number]
        view = doc["bufferViews"][entry["bufferView"]]
        kind, width = np.dtype(_COMPONENTS[entry["componentType"]]), _WIDTHS[entry["type"]]
        start = view.get("byteOffset", 0) + entry.get("byteOffset", 0)
        stride = view.get("byteStride", kind.itemsize * width)
        rows = np.frombuffer(binary, np.uint8, (entry["count"] - 1) * stride + kind.itemsize * width, start)
        at = np.arange(entry["count"])[:, None] * stride + np.arange(kind.itemsize * width)
        out = rows[at].copy().view(kind).reshape(entry["count"], width)
        return out / np.iinfo(kind).max if entry.get("normalized") else out

    nodes = doc["nodes"]
    parents = [-1] * len(nodes)
    for number, node in enumerate(nodes):
        for child in node.get("children", []):
            parents[child] = number
    local = [(np.array(n.get("translation", (0, 0, 0)), float), np.array(n.get("rotation", (0, 0, 0, 1)), float),
              np.array(n.get("scale", (1, 1, 1)), float)) for n in nodes]

    skin_data = doc["skins"][0]
    inverse_bind = np.tile(np.eye(4), (len(nodes), 1, 1))
    # glTF stores matrices by column
    inverse_bind[skin_data["joints"]] = accessor(skin_data["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
    positions, joints, weights = [], [], []
    for node in nodes:
        if "skin" not in node:
            continue
        for primitive in doc["meshes"][node["mesh"]]["primitives"]:
            attributes = primitive["attributes"]
            positions.append(accessor(attributes["POSITION"]))
            joints.append(np.array(skin_data["joints"])[accessor(attributes["JOINTS_0"]).astype(int)])
            weights.append(accessor(attributes["WEIGHTS_0"]))

    names = [n.get("name", str(i)) for i, n in enumerate(nodes)]
    clips = {}
    for animation in doc["animations"]:
        times, turns, moves = np.zeros(1), {}, {}
        for channel in animation["channels"]:
            sampler = animation["samplers"][channel["sampler"]]
            path, joint = channel["target"]["path"], names[channel["target"]["node"]]
            if path in ("rotation", "translation"):
                keys = accessor(sampler["input"])[:, 0]
                (turns if path == "rotation" else moves)[joint] = (keys, accessor(sampler["output"]))
                times = keys if keys[-1] > times[-1] else times
        clips[animation["name"]] = (times, turns, moves)

    mesh = SimpleNamespace(positions=np.concatenate(positions),
                           weights=SimpleNamespace(joints=np.concatenate(joints), weights=np.concatenate(weights)))
    model = SimpleNamespace(joints=tuple(names), parents=tuple(parents), inverse_bind=inverse_bind, mesh=mesh,
                            clips=clips, local=local)
    model.rest = _compose(model, local)
    return model


def _compose(model, local) -> np.ndarray:
    matrices: list[np.ndarray | None] = [None] * len(local)

    def world(number: int) -> np.ndarray:
        if matrices[number] is None:
            move, (x, y, z, w), scale = local[number]
            matrix = np.eye(4)
            matrix[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                                       [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                                       [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]) * scale
            matrix[:3, 3] = move
            parent = model.parents[number]
            matrices[number] = matrix if parent < 0 else world(parent) @ matrix
        return matrices[number]

    return np.array([world(number) for number in range(len(local))])


def loop_poses(model, clip: str, seconds: np.ndarray, rate: float = 1.0) -> np.ndarray:
    """A clip of a `read_glb` model, looping, played at `rate`."""
    times, turns, moves = model.clips[clip]
    out = []
    for at in (np.asarray(seconds) * rate) % times[-1]:
        local = []
        for number, (move, turn, scale) in enumerate(model.local):
            name = model.joints[number]
            if name in turns:
                keys, values = turns[name]
                i = int(np.clip(np.searchsorted(keys, at, side="right") - 1, 0, len(keys) - 2))
                share = float(np.clip((at - keys[i]) / (keys[i + 1] - keys[i]), 0, 1))
                a, b = values[i], values[i + 1]
                turn = a * (1 - share) + (b if a @ b >= 0 else -b) * share
                turn = turn / np.linalg.norm(turn)
            if name in moves:
                keys, values = moves[name]
                move = np.array([np.interp(at, keys, values[:, axis]) for axis in range(3)])
            local.append((move, turn, scale))
        out.append(_compose(model, local))
    return np.array(out)
