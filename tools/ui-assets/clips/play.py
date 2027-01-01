"""ClipPlayer: the poses the game shows, worked out in Python. contracts/clip_player.py forwards here.

The functions that end in `_of` take the clips and the action table as arguments; those of the contract hand in the
shipped ones. A pose is built in the game's order: the base clip or the cross-fade of two, the hold of each hand, the
clip on top, the second hand, the helper joints. Cloth stays at rest. During a change the figure is moved up or down
until its lowest sole stands on the ground, as the game does it; a pose of one clip is left as the clip has it.

`ground` is the way the actor has gone, so it grows towards +Z while walking forward.
"""
from __future__ import annotations

import json
from typing import Mapping, NamedTuple

import numpy as np

from contracts import artkit as kit
from contracts.artkit import ArtError, ClipData
from contracts.clip_player import PoseSample

_IDENTITY = np.array([0.0, 0.0, 0.0, 1.0])
_SIDES = ("l", "r")
_ARM = ("clavicle", "upperarm", "forearm", "hand", "fingers")
_LOWER = ("root", "pelvis", "thigh", "shin", "foot", "toe")
_TWO_HANDED = ("two-hand", "staff")
_HOLD_WHILE_MOVING = 0.75
_LET_GO_OVER = 0.15             # rig units past the arm's reach in which the second hand comes off the shaft
_OTHER_FOOT = {"left": "right", "right": "left"}
_CACHE: dict = {}
# Heel, inner ball, outer ball and tip of the left boot at rest, rig units, as the game's foot stage has them.
_SOLE = (("foot", 0.155, -0.08), ("toe", 0.12, 0.13), ("toe", 0.215, 0.13), ("toe", 0.17, 0.18))


class _Body(NamedTuple):
    """Local turns by joint and the two offsets; a joint that is not named is at rest."""
    turns: dict
    pelvis: np.ndarray
    root: np.ndarray


# quaternions -------------------------------------------------------------------------------------

def _mul(a, b) -> np.ndarray:
    return np.array([a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
                     a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
                     a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
                     a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]])


def _inverse(q) -> np.ndarray:
    return q * (-1.0, -1.0, -1.0, 1.0)


def _slerp(a, b, weight: float) -> np.ndarray:
    """The shorter way from `a` to `b`."""
    dot = float(np.dot(a, b))
    if dot < 0:
        b, dot = -b, -dot
    if dot > 0.9995:
        out = a + (b - a) * weight
        return out / np.linalg.norm(out)
    angle = np.arccos(dot)
    return (a * np.sin((1 - weight) * angle) + b * np.sin(weight * angle)) / np.sin(angle)


def _about(axis, angle: float) -> np.ndarray:
    return np.append(axis * np.sin(angle / 2), np.cos(angle / 2))


def _turned(q, v) -> np.ndarray:
    return _mul(_mul(q, np.append(v, 0.0)), _inverse(q))[:3]


def _unit(v) -> np.ndarray | None:
    length = np.linalg.norm(v)
    return v / length if length > 1e-9 else None


# clips -------------------------------------------------------------------------------------------

def _base(joint: str) -> str:
    return joint[:-2] if joint.endswith(("-l", "-r")) else joint


def _other(name: str) -> str:
    """The same name on the other side."""
    for a, b in (("-l", "-r"), ("-r", "-l")):
        if name.endswith(a):
            return name[:-2] + b
    return name


def _mirrored(clip: ClipData, name: str) -> ClipData:
    meta = {key: value for key, value in clip.meta.items() if key != "mirror"}
    if "direction" in meta:
        meta["direction"] = -meta["direction"]
    if "contacts" in meta:
        meta["contacts"] = {_OTHER_FOOT.get(foot, foot): stances for foot, stances in meta["contacts"].items()}
    meta["layer"] = {"left-arm": "right-arm", "right-arm": "left-arm"}.get(meta["layer"], meta["layer"])
    flip = np.array([-1.0, 1.0, 1.0])
    return ClipData(name=name, times=clip.times, meta=meta, pelvis=clip.pelvis * flip,
                    root=None if clip.root is None else clip.root * flip,
                    rotations={_other(joint): turns * (1.0, -1.0, -1.0, 1.0) for joint, turns in clip.rotations.items()})


def _expanded(clips: Mapping[str, ClipData]) -> dict:
    """The clips and those the loader makes of them by swapping left and right."""
    made = {clip.meta["mirror"]: _mirrored(clip, clip.meta["mirror"])
            for clip in clips.values() if "mirror" in clip.meta}
    return {**made, **clips}


def _find(clips, name: str) -> ClipData:
    if name not in clips:
        raise ValueError(f"clip_player: unknown clip {name!r}")
    return clips[name]


def _length(clip: ClipData) -> float:
    return float(clip.times[-1])


def _sample(clip: ClipData, seconds: float) -> _Body:
    times, length = clip.times, _length(clip)
    if clip.meta["kind"] == "loop" and length > 0 and seconds > length:
        seconds %= length
    seconds = min(max(float(seconds), 0.0), length)
    after = min(int(np.searchsorted(times, seconds, side="right")), len(times) - 1)
    before = max(after - 1, 0)
    span = times[after] - times[before]
    weight = float((seconds - times[before]) / span) if span > 0 else 0.0

    def place(track):
        return np.zeros(3) if track is None else track[before] + (track[after] - track[before]) * weight

    turns = {joint: _slerp(keys[before], keys[after], weight) for joint, keys in clip.rotations.items()}
    return _Body(turns, place(clip.pelvis), place(clip.root))


def _in_actor(body: _Body, clip: ClipData) -> _Body:
    """`chest: rig` gives spine2 as seen from the actor: what pelvis and spine1 turn is taken out of it."""
    if clip.meta.get("chest") != "rig" or "spine2" not in clip.rotations:
        return body
    below = _mul(body.turns.get("pelvis", _IDENTITY), body.turns.get("spine1", _IDENTITY))
    return body._replace(turns={**body.turns, "spine2": _mul(_inverse(below), body.turns["spine2"])})


def _blend(a: _Body, b: _Body, weight: float) -> _Body:
    turns = {joint: _slerp(a.turns.get(joint, _IDENTITY), b.turns.get(joint, _IDENTITY), weight)
             for joint in a.turns.keys() | b.turns.keys()}
    return _Body(turns, a.pelvis + (b.pelvis - a.pelvis) * weight, a.root + (b.root - a.root) * weight)


def _is_gait(clip: ClipData) -> bool:
    return "speed" in clip.meta


def _is_action(clip: ClipData) -> bool:
    return "strike" in clip.meta or "marks" in clip.meta


# layers ------------------------------------------------------------------------------------------

def _arm(side: str) -> list[str]:
    return [f"{part}-{side}" for part in _ARM]


def _hold(body: _Body, clip: ClipData, seconds: float, sides, weight: float) -> _Body:
    """The arms of `sides` take the pose of a hold."""
    held = _sample(clip, seconds)
    joints = [joint for side in sides for joint in _arm(side)]
    if clip.meta.get("chest") == "rig" and "spine2" in held.turns:
        joints.append("spine2")
    turns = dict(body.turns)
    source = _in_actor(held._replace(turns={**held.turns, "pelvis": turns.get("pelvis", _IDENTITY),
                                            "spine1": turns.get("spine1", _IDENTITY)}), clip).turns
    for joint in joints:
        turns[joint] = _slerp(turns.get(joint, _IDENTITY), source.get(joint, _IDENTITY), weight)
    return body._replace(turns=turns)


def _on_top(rig, body: _Body, clip: ClipData, seconds: float, moving: float) -> _Body:
    """A clip over the base: an action, a flinch, a hold."""
    top = _sample(clip, seconds)
    turns, pelvis, root = dict(body.turns), body.pelvis, body.root
    if clip.meta["kind"] == "additive":
        first = _sample(clip, 0.0)
        for joint, turn in top.turns.items():
            change = _mul(_inverse(first.turns[joint]), turn)
            turns[joint] = _mul(turns.get(joint, _IDENTITY), change)
        return _Body(turns, pelvis + top.pelvis - first.pelvis, root)
    layer = clip.meta["layer"]
    if layer in ("left-arm", "right-arm"):
        weights = {joint: 1.0 for joint in _arm(layer[0])}
    else:
        # the legs of a whole-body clip join in as far as no gait has them
        legs = 1.0 if clip.meta.get("legs") in ("clip", "led") else 1.0 - moving
        legs = legs if layer == "body" else 0.0
        weights = {joint: legs if _base(joint) in _LOWER else 1.0 for joint in rig.joints if joint not in rig.helpers}
        pelvis = pelvis + (top.pelvis - pelvis) * legs
        root = root + (top.root - root) * legs
    for joint, weight in weights.items():
        if weight > 0:
            turns[joint] = _slerp(turns.get(joint, _IDENTITY), top.turns.get(joint, _IDENTITY), weight)
    return _in_actor(_Body(turns, pelvis, root), clip)


def _held(body: _Body, clip: ClipData, hands, seconds: float) -> _Body:
    """The clip with the hold of each hand on it. A swing or a cast has the arms itself."""
    if _is_action(clip):
        return body
    weight = _HOLD_WHILE_MOVING if _is_gait(clip) else 1.0
    for hold, sides in hands:
        body = _hold(body, hold, seconds, sides, weight)
    return body


# hands -------------------------------------------------------------------------------------------

def _kind(table, name: str | None):
    """(row of the action table, whether it is a light that hangs); (None, False) for an empty hand."""
    if name is None:
        return None, False
    hanging = name == "lantern"
    key = "light" if hanging else name
    if key not in table["kinds"]:
        raise ValueError(f"clip_player: unknown kind {name!r}")
    return table["kinds"][key], hanging


class _Hands(NamedTuple):
    holds: list                 # (clip, sides) in the order they are laid on
    left: bool                  # the main hand's item is in the left
    reaches: bool               # the left hand goes to the second grip point


def _hands(clips, table, main_hand: str | None, off_hand: str | None) -> _Hands:
    main, main_hangs = _kind(table, main_hand)
    off, off_hangs = _kind(table, off_hand)
    two = main is not None and off is None and main["carry"] in (*_TWO_HANDED, "bow")
    holds = []

    def add(row, hanging, full, sides):
        name = row.get("holdHanging") if hanging else None
        name = name or (full and row.get("holdFull")) or row.get("hold")
        if name is None:
            return
        clip = clips.get(name) or clips.get("hold-one-hand")
        if clip is None:
            return
        if len(sides) == 1 and clip.meta["layer"] == ("left-arm" if sides[0] == "r" else "right-arm"):
            clip = _mirrored(clip, clip.name)
        holds.append((clip, sides))

    if main is not None:
        add(main, main_hangs, off is not None, _SIDES if two else ("r",))
    if off is not None:
        add(off, off_hangs, False, ("l",))
    left = main is not None and off is None and main.get("hand") == "left"
    return _Hands(holds, left, two and main["carry"] in _TWO_HANDED)


def _world(rig, turns, joint: str) -> np.ndarray:
    index, out = rig.joints.index(joint), _IDENTITY
    while index >= 0:
        out = _mul(turns.get(rig.joints[index], _IDENTITY), out)
        index = rig.parents[index]
    return out


def _turn_in_world(rig, turns, joint: str, turn) -> None:
    """Turns `joint` by `turn`, given in rig space, and with it everything that hangs on it."""
    parent = _world(rig, turns, rig.joints[rig.parents[rig.joints.index(joint)]])
    local = turns.get(joint, _IDENTITY)
    turns[joint] = _mul(_mul(_mul(_inverse(parent), turn), parent), local)


def _reach(rig, body: _Body, point) -> _Body:
    """Two-bone IK of the left arm, the hand kept as the clip has it, to `point` in the main item's frame."""
    joints = kit.pose(rig, body.turns, pelvis=body.pelvis, root=body.root)

    def socket(all_joints, name, at=(0, 0, 0)):
        joint, local = rig.sockets[name]
        return (all_joints[rig.joints.index(joint)] @ local @ (*at, 1.0))[:3]

    shoulder = joints[rig.joints.index("upperarm-l")][:3, 3]
    elbow = joints[rig.joints.index("forearm-l")][:3, 3]
    grip = socket(joints, "grip-l")
    goal = socket(joints, "grip-r", point)
    upper, lower = np.linalg.norm(elbow - shoulder), np.linalg.norm(grip - elbow)
    far = np.linalg.norm(goal - shoulder)
    weight = 1.0 - min(max((far - upper - lower) / _LET_GO_OVER, 0.0), 1.0)
    axis = _unit(np.cross(elbow - shoulder, grip - elbow))
    if axis is None:            # a straight arm bends forward
        axis = _unit(np.cross(elbow - shoulder, (0.0, 0.0, 1.0)))
    if weight <= 0 or axis is None:
        return body

    def bend(distance):
        cosine = (upper ** 2 + lower ** 2 - distance ** 2) / (2 * upper * lower)
        return np.pi - np.arccos(np.clip(cosine, -1.0, 1.0))

    turns = dict(body.turns)
    _turn_in_world(rig, turns, "forearm-l", _about(axis, bend(far) - bend(np.linalg.norm(grip - shoulder))))
    moved = socket(kit.pose(rig, turns, pelvis=body.pelvis, root=body.root), "grip-l")
    a, b = _unit(moved - shoulder), _unit(goal - shoulder)
    if a is not None and b is not None:
        cross = _unit(np.cross(a, b))
        if cross is not None:
            _turn_in_world(rig, turns, "upperarm-l", _about(cross, np.arccos(np.clip(a @ b, -1.0, 1.0))))
    for joint in ("forearm-l", "upperarm-l"):
        turns[joint] = _slerp(body.turns.get(joint, _IDENTITY), turns.get(joint, _IDENTITY), weight)
    return body._replace(turns=turns)


def _finish(rig, body: _Body, hands: _Hands, clip: ClipData, second_hand, ground) -> PoseSample:
    if hands.reaches and second_hand is not None and clip.meta.get("grip", "both") != "main":
        body = _reach(rig, body, second_hand)
    return PoseSample(kit.pose(rig, body.turns, pelvis=body.pelvis, root=body.root), ground, hands.left)


def _grounded(rig, sample: PoseSample) -> PoseSample:
    """The pose with the pelvis and all it carries moved so that the lowest point of the soles is on the ground."""
    rest = kit.pose(rig, {})
    heights = []
    for side, sign in zip(_SIDES, (1.0, -1.0)):
        for part, x, z in _SOLE:
            name = f"{part}-{side}"
            if name not in rig.joints:      # a made-up rig without feet
                return sample
            index = rig.joints.index(name)
            offset = np.array([sign * x, 0.0, z]) - rest[index][:3, 3]
            heights.append(sample.joints[index][1, 3] + sample.joints[index][1, :3] @ offset)
    carried = [rig.joints.index("pelvis")]
    carried += [i for i in range(len(rig.joints)) if i != carried[0] and _hangs_on(rig, i, carried[0])]
    joints = sample.joints.copy()
    joints[carried, 1, 3] -= min(heights)
    return sample._replace(joints=joints)


def _hangs_on(rig, joint: int, on: int) -> bool:
    while joint >= 0 and joint != on:
        joint = rig.parents[joint]
    return joint == on


# poses -------------------------------------------------------------------------------------------

def _travel(rig, clip: ClipData, seconds: float) -> np.ndarray:
    """The way an actor goes in `seconds` at the speed of this gait, in rig units."""
    if not _is_gait(clip):
        return np.zeros(3)
    scale = rig.height / kit.contract("human_rig")["worldHeight"]
    angle = np.radians(clip.meta["direction"])
    return np.array([np.sin(angle), 0.0, np.cos(angle)]) * clip.meta["speed"] * scale * max(seconds, 0.0)


def clip_names_of(clips: Mapping[str, ClipData]) -> list[str]:
    return sorted(_expanded(clips))


def pose_of(clips, table, clip: str, seconds: float, *, upper: str | None = None, upper_seconds: float = 0.0,
            main_hand: str | None = None, off_hand: str | None = None, second_hand=None) -> PoseSample:
    rig, clips = _rig(), _expanded(clips)
    base = _find(clips, clip)
    top = None if upper is None else _find(clips, upper)
    hands = _hands(clips, table, main_hand, off_hand)
    moving = 1.0 if _is_gait(base) else 0.0
    body = _held(_in_actor(_sample(base, seconds), base), base, hands.holds, seconds)
    if top is not None:
        body = _on_top(rig, body, top, upper_seconds, moving)
    return _finish(rig, body, hands, top or base, second_hand, _travel(rig, base, seconds))


def _change(blends, first: ClipData, second: ClipData):
    """(entry of the blend table, phase rule) for a change from `first` to `second`."""
    if _is_gait(first) and _is_gait(second):
        turn = (second.meta["direction"] - first.meta["direction"] + 180) % 360 - 180
        return ("gait-reversal", "mirror") if abs(turn) > blends["gait-reversal"]["overDegrees"] else ("gait", "match")
    if second.name.startswith("die-"):
        return "death-in", None
    if first.name.startswith("die-"):
        return "death-out", None
    airborne = {"jump-takeoff": "takeoff", "jump-rise": "takeoff", "jump-fall": "fall", "jump-land": "landing"}
    if second.name in airborne:
        return airborne[second.name], None
    if first.name == "jump-land":
        return "landing-out", None
    if _is_action(second):
        if not _is_action(first):
            return "action-in", None
        return "chain" if "chainAt" in first.meta and "strike" in second.meta else "action-to-action", None
    if _is_action(first):
        return "action-out", None
    if _is_gait(second):
        right = -135 <= second.meta["direction"] <= -45
        return "idle-to-gait-right" if right else "idle-to-gait", "start"
    return "gait-to-idle", None


def _landing(gait: ClipData) -> tuple[float, float]:
    """(phase at which the left foot lands, share of the cycle it then stands), from its first stance.

    A gait's phase counts from this landing: a mirrored gait lands half a stride after the one it is made of.
    """
    stances = gait.meta.get("contacts", {}).get("left")
    if not stances:
        raise ValueError(f"clip_player: the left foot of the gait {gait.name!r} never stands")
    start, end = stances[0]
    return start, end - start


def transition_of(clips, table, first: str, second: str, seconds, *, switch_at: float, main_hand: str | None = None,
                  off_hand: str | None = None, second_hand=None) -> list[PoseSample]:
    """`first` from time 0, `second` from `switch_at`, as the game fades from one to the other."""
    rig, clips = _rig(), _expanded(clips)
    old, new = _find(clips, first), _find(clips, second)
    hands = _hands(clips, table, main_hand, off_hand)
    blends = kit.contract("clip_format")["blends"]
    name, phase = _change(blends, old, new)
    fade = blends[name]["seconds"]

    offset = 0.0
    if phase == "start":
        offset = blends[name]["startPhase"] * _length(new)
    elif phase in ("match", "mirror"):
        (old_landing, share), (new_landing, _) = _landing(old), _landing(new)
        since_landing = switch_at / _length(old) - old_landing
        if phase == "mirror":
            since_landing = share - since_landing
        offset = (new_landing + since_landing) % 1.0 * _length(new)

    samples = []
    for moment in np.asarray(seconds, dtype=np.float64).reshape(-1):
        since = float(moment) - switch_at
        weight = 0.0 if since < 0 else 1.0 if fade <= 0 else min(since / fade, 1.0)
        weight = weight * weight * (3 - 2 * weight)
        old_time = float(moment)
        if since >= 0 and phase == "match":
            since_landing = (offset + since) / _length(new) - new_landing      # one stride phase for both
            old_time = (old_landing + since_landing) % 1.0 * _length(old)
        elif since >= 0 and _is_gait(old) and not _is_gait(new):
            old_time = switch_at                                                # no way gone, no stride
        body = _held(_in_actor(_sample(old, old_time), old), old, hands.holds, float(moment))
        if since >= 0:
            to = _held(_in_actor(_sample(new, offset + since), new), new, hands.holds, float(moment))
            body = _blend(body, to, weight)
        ground = _travel(rig, old, min(float(moment), switch_at)) + _travel(rig, new, since)
        sample = _finish(rig, body, hands, new if since >= 0 else old, second_hand, ground)
        samples.append(_grounded(rig, sample) if 0.0 < weight < 1.0 else sample)
    return samples


def _keys(clips, table, name: str):
    """Every key of a clip; one that covers only a part of the body is shown over idle."""
    clip = clips[name]
    for seconds in (float(t) for t in clip.times):
        if clip.meta["layer"] == "body" or "idle" not in clips:
            yield f"{name}@{seconds:.3f}", pose_of(clips, table, name, seconds)
        else:
            yield f"{name}@{seconds:.3f}", pose_of(clips, table, "idle", 0.0, upper=name, upper_seconds=seconds)


def _combined(clips, table):
    """Every gait with every swing and skill that leaves it the legs, and with every hold."""
    rig = _rig()
    gaits = [clip for _, clip in sorted(clips.items()) if _is_gait(clip)]
    actions = [clip for _, clip in sorted(clips.items()) if _is_action(clip) and clip.meta.get("legs", "gait") == "gait"]
    holds = [clip for name, clip in sorted(clips.items()) if name.startswith("hold-")]
    for gait in gaits:
        for action in actions:
            strike = action.meta["strike"] if "strike" in action.meta else action.meta["marks"][0]
            for phase in (0.0, 0.25, 0.5, 0.75):
                for seconds in (0.0, float(strike), _length(action)):
                    yield (f"{gait.name}+{action.name}@{phase:.2f}/{seconds:.3f}",
                           pose_of(clips, table, gait.name, phase * _length(gait), upper=action.name,
                                   upper_seconds=seconds))
        for hold in holds:
            sides = {"left-arm": ("l",), "right-arm": ("r",)}.get(hold.meta["layer"], _SIDES)
            for step in range(8):
                seconds = step / 8 * _length(gait)
                body = _hold(_in_actor(_sample(gait, seconds), gait), hold, seconds, sides, _HOLD_WHILE_MOVING)
                yield (f"{gait.name}+{hold.name}@{step / 8:.3f}",
                       PoseSample(kit.pose(rig, body.turns, pelvis=body.pelvis, root=body.root),
                                  _travel(rig, gait, seconds), False))


def fit_poses_of(clips, table, group: str, poses: Mapping | None) -> list[tuple[str, PoseSample]]:
    """`poses` is the table of fit poses, which only the group "quick" reads."""
    clips = _expanded(clips)
    if group == "quick":
        rig = _rig()
        return [(pose["name"], PoseSample(kit.pose(rig, pose["turns"], pelvis=pose["pelvis"]), np.zeros(3), False))
                for pose in poses["poses"]]
    if group == "full":
        keys = [item for name in sorted(clips) for item in _keys(clips, table, name)]
        return keys + list(_combined(clips, table))
    if group.startswith("clip:"):
        name = group[len("clip:"):]
        _find(clips, name)
        return list(_keys(clips, table, name))
    raise ValueError(f"clip_player: unknown group of poses {group!r}")


# the shipped files -------------------------------------------------------------------------------

def forget() -> None:
    """Drops what was read, so that the next call reads the files again."""
    _CACHE.clear()


def _rig():
    if "rig" not in _CACHE:
        _CACHE["rig"] = kit.load_rig()
    return _CACHE["rig"]


def _shipped() -> tuple[dict, Mapping]:
    """The shipped clips, with the mirrored ones, and the action table."""
    if "shipped" not in _CACHE:
        from clips import _family

        clips = {}
        for name in _family.assets():
            try:
                data = kit.shipped(f"animations/clips/human/{name}.glb")
            except ArtError:            # a module whose file is not built yet
                continue
            clips[name] = kit.read_clip(data)
        table = json.loads(kit.shipped("animations/actions.json").decode("utf-8"))
        _CACHE["shipped"] = _expanded(clips), table
    return _CACHE["shipped"]


def clip_names() -> list[str]:
    return clip_names_of(_shipped()[0])


def pose_at(clip: str, seconds: float, **how) -> PoseSample:
    clips, table = _shipped()
    return pose_of(clips, table, clip, seconds, **how)


def transition(first: str, second: str, seconds, **how) -> list[PoseSample]:
    clips, table = _shipped()
    return transition_of(clips, table, first, second, seconds, **how)


def fit_poses(group: str) -> list[tuple[str, PoseSample]]:
    clips, table = _shipped()
    return fit_poses_of(clips, table, group, kit.table("clips", "fit_poses") if group == "quick" else None)


def enemy_clips(model: str) -> list[str]:
    from clips import enemyplay

    return enemyplay.enemy_clips(model)


def enemy_pose_at(model: str, clip: str, seconds: float, **how):
    from clips import enemyplay

    return enemyplay.enemy_pose_at(model, clip, seconds, **how)


def enemy_transition(model: str, first: str, second: str, seconds, **how):
    from clips import enemyplay

    return enemyplay.enemy_transition(model, first, second, seconds, **how)
