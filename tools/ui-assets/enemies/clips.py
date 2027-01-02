"""The six clips of the enemies' own: copies of clips of a clip file with a few tracks changed so that no look goes into
the ground. Each function takes the clip file (`source`, a Glb) and returns the new GLB's bytes; those of the wolves
also take the finished model, which they pose.
"""
import math

import numpy as np

from contracts.artkit import ArtError
from enemies import hound, wolf
from enemies._form import euler, smoothstep, vec
from enemies._rig import Actor, Glb, pack_glb, unit

DEATH = "AnimalArmature|Death"
SKIN_KEYS = ("name", "translation", "rotation", "scale", "children")
HOUND_SCALE = hound.HEIGHT / hound.AUTHORED
DIRE_SCALE = 0.81 / wolf.AUTHORED              # the prowler too is posed as large as the dire wolf


def tracks(source, name):
    """The animation and its tracks [(node name, path, times, values)]."""
    animation = next((a for a in source.doc.get("animations", ()) if a["name"] == name), None)
    if animation is None:
        raise ArtError(f"no clip {name}")
    found = []
    for channel in animation["channels"]:
        sampler = animation["samplers"][channel["sampler"]]
        times = source.array(sampler["input"])[:, 0].astype("<f4")
        values = source.array(sampler["output"]).astype("<f4")
        found.append((source.names[channel["target"]["node"]], channel["target"]["path"], times, values))
    return animation, found


def _clip_glb(source, name, changed, extras):
    """The nodes of the rig without mesh and skin, and this one clip."""
    data = bytearray()
    document = dict(asset=dict(version="2.0", generator="dream enemy drafts"), scene=0,
                    scenes=[dict(nodes=[i for i, parent in enumerate(source.parent) if parent < 0])],
                    nodes=[{k: v for k, v in node.items() if k in SKIN_KEYS} for node in source.doc["nodes"]],
                    bufferViews=[], accessors=[])
    seen = {}

    def accessor(values, kind):
        key = (values.tobytes(), kind)
        if key not in seen:
            document["bufferViews"].append(dict(buffer=0, byteOffset=len(data), byteLength=values.nbytes))
            data.extend(key[0])
            bounds = dict(min=[float(values.min())], max=[float(values.max())]) if kind == "SCALAR" else {}
            document["accessors"].append(dict(bufferView=len(document["bufferViews"]) - 1, componentType=5126,
                                              count=len(values), type=kind, **bounds))
            seen[key] = len(document["accessors"]) - 1
        return seen[key]

    samplers, channels = [], []
    for node, path, times, values in changed:
        samplers.append(dict(input=accessor(times, "SCALAR"),
                             output=accessor(values, "VEC4" if path == "rotation" else "VEC3"),
                             interpolation="LINEAR"))
        channels.append(dict(sampler=len(samplers) - 1, target=dict(node=source.names.index(node), path=path)))
    extra = {"extras": extras} if extras else {}
    document["animations"] = [dict(name=name, channels=channels, samplers=samplers, **extra)]
    document["buffers"] = [dict(byteLength=len(data))]
    return pack_glb(document, data)


def _turned(first, second):
    """The product of quaternions: `second`, then `first`."""
    x1, y1, z1, w1 = np.moveaxis(first, -1, 0)
    x2, y2, z2, w2 = np.moveaxis(second, -1, 0)
    return np.stack([w1 * x2 + x1 * w2 + y1 * z2 - z1 * y2, w1 * y2 - x1 * z2 + y1 * w2 + z1 * x2,
                     w1 * z2 + x1 * y2 - y1 * x2 + z1 * w2, w1 * w2 - x1 * x2 - y1 * y2 - z1 * z2], -1)


def _about(axis, angle):
    return np.concatenate([vec(*axis) * math.sin(angle / 2), [math.cos(angle / 2)]])


def _lifted(source, name, times_of_lift, lift):
    """The hound's clip with its root raised by `lift` (world units) at these times."""
    animation, found = tracks(source, name)
    changed = []
    for node, path, times, values in found:
        if (node, path) == ("root", "translation"):
            raised = np.interp(times, times_of_lift, lift)[:, None] * vec(0, 1 / HOUND_SCALE, 0)
            values = (values + raised).astype("<f4")
        changed.append((node, path, times, values))
    return _clip_glb(source, name, changed, animation.get("extras"))


def hound_die(source):
    """Only the height of the root, by 27 mm at most while it falls."""
    return _lifted(source, "die", [0.27, 0.34, 0.42, 0.48, 0.54, 0.6, 0.66, 0.71, 0.76, 0.8, 0.84, 0.9],
                   [0, 0.01, 0.016, 0.027, 0.016, 0.012, 0.005, 0.004, 0.012, 0.018, 0.012, 0])


def hound_gallop(source):
    """Only the height of the root, 6 mm all the time."""
    return _lifted(source, "gallop", [0, 1], [0.006, 0.006])


def skeleton_die(source):
    """The left upper arm turns up to 24 degrees outward, so that the shield lands on its face, not in the ground."""
    animation, found = tracks(source, "die")
    changed = []
    for node, path, times, values in found:
        if (node, path) == ("arm-l-upper", "rotation"):
            falling, landed = smoothstep(0.5, 0.74, times), smoothstep(1.0, 1.35, times)
            half = np.radians(-24 * falling * (1 - 0.55 * landed)) / 2
            turn = np.zeros((len(times), 4))
            turn[:, 2] = np.sin(half)
            turn[:, 3] = np.cos(half)
            values = _turned(values, turn).astype("<f4")
        changed.append((node, path, times, values))
    return _clip_glb(source, "die", changed, animation.get("extras"))


def _track(found, node, path):
    for name, kind, times, values in found:
        if (name, kind) == (node, path):
            return times, values
    raise ArtError(f"no {path} track of {node} in {DEATH}")


def check_death(source):
    """Refuses a wolf file whose death lacks a track that a wolf's own death changes."""
    _, found = tracks(source, DEATH)
    _track(found, "AnimalArmature", "translation")
    _track(found, "Neck1", "rotation")


def _lowest(actor, times):
    return np.array([actor.posed(actor.pose(DEATH, t))[:, 1].min() for t in times])


def _fine(times, steps):
    """`steps` moments to each key of the clip."""
    return np.linspace(0, times[-1], steps * (len(times) - 1) + 1)


def _smoothed(values):
    return np.convolve(np.pad(values, 1, mode="edge"), (0.25, 0.5, 0.25), "valid")


def _at_keys(need, fine, times, reach):
    """What each key has to give: the most that is missing within `reach` seconds of it."""
    return np.array([need[np.abs(fine - t) < reach].max() for t in times])


def greywolf_death(source, model):
    """The body some millimetres higher while it falls."""
    animation, found = tracks(source, DEATH)
    scale = wolf.HEIGHT / wolf.AUTHORED
    actor = Actor(model, scale, [source])
    times, _ = _track(found, "AnimalArmature", "translation")
    fine = _fine(times, 4)
    need = np.maximum(0, -0.011 - _lowest(actor, fine))
    up = _at_keys(need, fine, times, 0.05)
    up = np.maximum(_smoothed(up), np.interp(times, fine, need))
    up[0] = 0
    changed = []
    for node, path, keys, values in found:
        if (node, path) == ("AnimalArmature", "translation"):
            values = (values + up[:, None] * vec(0, 1 / scale, 0)).astype("<f4")
        changed.append((node, path, keys, values))
    return _clip_glb(source, DEATH, changed, animation.get("extras"))


def _skin_matrices(actor, times):
    """The skin joints' own matrices at these times, 4 by 4."""
    count = len(actor.joints)
    last = np.tile([[[0, 0, 0, 1.0]]], (count, 1, 1))
    inverse = np.linalg.inv(actor.inverse_binds)
    return [np.einsum("jab,jbc->jac", np.concatenate([actor.pose(DEATH, t), last], 1), inverse) for t in times]


def _joint_numbers(actor, *names):
    listed = [actor.glb.names[i] for i in actor.joints]
    return [listed.index(name) for name in names]


def _unscaled(matrix):
    turn = matrix[:3, :3]
    return turn / np.linalg.norm(turn, axis=0)


def prowler_death(source, model):
    """The head higher, for the long ears: raised by what is missing, then looked at again."""
    animation, found = tracks(source, DEATH)
    scale = DIRE_SCALE
    actor = Actor(model, scale, [source])
    times, _ = _track(found, "Neck1", "rotation")
    torso, neck, head = _joint_numbers(actor, "Torso3", "Neck1", "Head")
    axes = []
    for joints in _skin_matrices(actor, times):
        axis = unit(np.cross(joints[head][:3, 3] - joints[neck][:3, 3], vec(0, 1, 0)))
        axes.append(_unscaled(joints[torso]).T @ axis)
    angles = np.zeros(len(times))
    fine = _fine(times, 3)
    for _ in range(7):
        smooth = np.maximum(_smoothed(angles), angles)
        raised = np.stack([np.concatenate([a * math.sin(b / 2), [math.cos(b / 2)]]) for a, b in zip(axes, smooth)])
        changed = []
        for node, path, keys, values in found:
            if (node, path) == ("Neck1", "rotation"):
                values = _turned(raised, values).astype("<f4")
            changed.append((node, path, keys, values))
        made = _clip_glb(source, DEATH, changed, animation.get("extras"))
        need = np.maximum(0, -0.011 - _lowest(Actor(model, scale, [Glb(made)]), fine))
        if need.max() < 0.002:
            break
        angles = smooth + _at_keys(need, fine, times, 0.03) / 0.3
    return made


def _roll_and_pitch(roll, pitch):
    return euler(x=math.degrees(pitch)) @ euler(z=math.degrees(roll))


def _lie_down(actor, end):
    """Which way the body must lie so that hips, head and lower paws come nearest to the ground."""
    names = np.array([actor.glb.names[i] for i in actor.joints])
    strongest = names[actor.point_joints[np.arange(len(actor.point_joints)), actor.weights.argmax(1)]]
    points = actor.posed(actor.pose(DEATH, end))
    resting = [strongest == n for n in
               ("BackLeg.L", "Head", "FFB.L", "FF.L", "FrontLowerLeg.L", "BackLowerLeg.L")]
    tried = []
    for roll in np.radians(np.arange(-24, 25, 3)):
        for pitch in np.radians(np.arange(-15, 16, 3)):
            y = (points @ _roll_and_pitch(roll, pitch).T)[:, 1]
            y = y - y.min()
            tried.append((sum(y[part].min() for part in resting) + 0.1 * (abs(roll) + abs(pitch)), roll, pitch))
    _, roll, pitch = min(tried)
    return roll, pitch


def direwolf_death(source, model):
    """The whole body is turned and set on the ground with its broad shoulder, and the head sinks."""
    animation, found = tracks(source, DEATH)
    scale = DIRE_SCALE
    actor = Actor(model, scale, [source])
    times, _ = _track(found, "AnimalArmature", "translation")
    roll, pitch = _lie_down(actor, times[-1])
    share = smoothstep(0.18, 0.52, times)
    turns = np.stack([_turned(_about((1, 0, 0), pitch * f), _about((0, 0, 1), roll * f)) for f in share])
    found = list(found)
    if ("AnimalArmature", "rotation") not in {(node, path) for node, path, *_ in found}:
        rest = np.asarray(source.turned[source.names.index("AnimalArmature")], "<f4")
        found.append(("AnimalArmature", "rotation", times, np.tile(rest, (len(times), 1))))
    skin = _skin_matrices(actor, times)
    torso, neck, head = _joint_numbers(actor, "Torso3", "Neck1", "Head")
    droop = math.radians(45)

    def sink(values):
        """The head falls: the first joint of the neck turns towards the ground, seen in the world."""
        out = []
        for turn, joints, f, t in zip(values, skin, share, times):
            body = _roll_and_pitch(roll * f, pitch * f)
            ahead = body @ (joints[head][:3, 3] - joints[neck][:3, 3])
            axis = unit(np.cross(ahead, vec(0, -1, 0)))
            local = _unscaled(joints[torso]).T @ body.T @ axis
            out.append(_turned(_about(local, droop * smoothstep(0.3, 0.8, t)), turn))
        return np.stack(out).astype("<f4")

    def made(up):
        changed = []
        for node, path, keys, values in found:
            if node == "AnimalArmature" and path == "translation":
                values = np.stack([_roll_and_pitch(roll * f, pitch * f) @ x + vec(0, u / scale, 0)
                                   for x, f, u in zip(values, share, up)]).astype("<f4")
            if node == "AnimalArmature" and path == "rotation":
                values = _turned(turns, values).astype("<f4")
            if node == "Neck1" and path == "rotation":
                values = sink(values)
            if node in ("AnimalArmature", "Neck1") and len(keys) != len(times):
                raise ArtError(f"the tracks of {node} in {DEATH} have keys of their own")
            changed.append((node, path, keys, values))
        return _clip_glb(source, DEATH, changed, animation.get("extras"))

    fine = _fine(times, 4)
    lows = _lowest(Actor(model, scale, [Glb(made(np.zeros(len(times))))]), fine)
    need = np.maximum(0, -0.004 - lows)
    last = -0.004 - lows[-1]
    up = _at_keys(need, fine, times, 0.05)
    up = np.maximum(_smoothed(up), np.interp(times, fine, need))
    f = smoothstep(0.7, 1.0, times)
    up = up * (1 - f) + last * f
    up[0] = 0
    return made(up)
