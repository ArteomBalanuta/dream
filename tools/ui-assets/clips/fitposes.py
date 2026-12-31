"""The range poses of the fit checks (D-40): what clips/_fit_poses.json holds.

Sixteen poses that pose both sides alike and together reach every end of `jointRange`. An angle set is
(flex, side, twist) in degrees for the left side, as `jointRangeRule` of ClipFormat reads it; the right side negates
side and twist. Helper joints are not in the table: `kit.pose` works them out.
"""
import math

from contracts import artkit as kit

_ELBOW_AND_KNEE = (("bend-0", 0, 0), ("bend-45", 45, 45), ("bend-60", 60, 60), ("bend-90", 90, 90),
                   ("bend-115", 115, 115), ("bend-end", 135, 138))


def _bent(elbow, knee):
    """Elbows and knees by their bend: an elbow flexes forwards (negative), a knee backwards."""
    return {"forearm": (-elbow, 0, 0), "shin": (knee, 0, 0)}


def _end_of_each(part, end):
    """Every joint at one end of one part of its range; `end`: 0 the lowest, 1 the highest."""
    ranges = kit.contract("clip_format")["jointRange"]
    at = ("flex", "side", "twist").index(part)
    out = {}
    for joint, limits in ranges.items():
        angles = [0, 0, 0]
        angles[at] = limits[part][end]
        out[joint] = tuple(angles)
    return out


def _designs():
    """(name, {joint of jointRange: angles}) in the order `quick` keeps."""
    for name, elbow, knee in _ELBOW_AND_KNEE:
        yield name, _bent(elbow, knee)
    yield "stride", {**_bent(82, 62), "thigh": (-35, 0, 0), "upperarm": (-30, 0, 0)}
    yield "deep", {**_bent(105, 95), "thigh": (-90, 15, 0), "spine1": (20, 0, 0), "spine2": (20, 0, 0),
                   "foot": (-25, 0, 0)}
    for part in ("flex", "side", "twist"):
        for end, word in enumerate(("low", "high")):
            yield f"{part}-{word}", _end_of_each(part, end)
    yield "arms-raised", {"upperarm": (-150, 0, 0), "clavicle": (0, 40, 0), "forearm": (-45, 0, 0)}
    yield "arms-out-turned", {"upperarm": (0, 90, 45), "spine1": (0, 30, 36), "spine2": (0, 30, 36),
                              "pelvis": (0, 10, -65)}


def _quat(flex, side, twist):
    """The swing by the rotation vector (flex, 0, side), applied after the twist about Y."""
    angle = math.radians(math.hypot(flex, side))
    per = math.sin(angle / 2) / angle if angle else 0.0
    x, z, w = math.radians(flex) * per, math.radians(side) * per, math.cos(angle / 2)
    ty, tw = math.sin(math.radians(twist) / 2), math.cos(math.radians(twist) / 2)
    return [x * tw - z * ty, w * ty, z * tw + x * ty, w * tw]


def _turns(angles):
    """The turns of the rig's joints: a joint of `jointRange` with a left and a right side gets both."""
    names = [joint["name"] for joint in kit.contract("human_rig")["joints"]]
    turns = {}
    for base, (flex, side, twist) in angles.items():
        if not (flex or side or twist):
            continue
        if base in names:
            turns[base] = _quat(flex, side, twist)
        else:
            turns[f"{base}-l"] = _quat(flex, side, twist)
            turns[f"{base}-r"] = _quat(flex, -side, -twist)
    return turns


def table_bytes() -> bytes:
    """The table as canonical JSON."""
    poses = [{"name": name, "turns": _turns(angles), "pelvis": [0, 0, 0]} for name, angles in _designs()]
    return kit.json_bytes({"schema": "dream.fit-poses/1", "rig": kit.contract("human_rig")["version"], "poses": poses})
