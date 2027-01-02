"""Clip files: one skeleton-only GLB per clip, held to contracts/clip_format.json.

One function, `_check`, holds the rules for a clip. The writer runs it on the values as the file will store them and the
reader on what it has decoded, so both refuse the same clips.
"""
from __future__ import annotations

import json
import math
import re
import struct

import numpy as np

from contracts import artkit as kit
from contracts.artkit import ClipData, FormatError, Rig

_FLOAT = 5126
_TIME = 2e-6            # seconds: rounding to 1e-6 on both sides of a comparison
_UNIT = 1e-4            # length of a quaternion, and a loop's last key against its first
_UNITS = 1e-5           # rig units
_DEGREES = 1e-3
# what a damaged file can make the decoding raise
_DAMAGE = (KeyError, IndexError, TypeError, ValueError, AttributeError, OverflowError)


def _require(condition, message: str) -> None:
    if not condition:
        raise FormatError(f"clip: {message}")


def _number(value) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value)


def _local_rest(rig: Rig, joint: str) -> np.ndarray:
    """The joint's position in its parent at rest."""
    index = rig.joints.index(joint)
    parent = rig.parents[index]
    matrix = rig.rest[index] if parent < 0 else np.linalg.inv(rig.rest[parent]) @ rig.rest[index]
    return np.round(matrix[:3, 3], 5)


# the rules ---------------------------------------------------------------------------------------

def _check_value(name: str, field, value, form) -> None:
    kind = field["type"]
    pattern = form["namePattern"]
    if kind == "integer":
        # `version` is the only integer field
        _require(type(value) is int and value == form["version"], f"{name} is {value!r}")
    elif kind == "enum":
        _require(isinstance(value, str) and value in field["values"], f"{name} is {value!r}")
    elif kind == "number":
        _require(_number(value), f"{name} is {value!r}, not a number")
    elif kind == "numbers":
        _require(isinstance(value, list) and value and all(_number(v) for v in value)
                 and all(a < b for a, b in zip(value, value[1:])), f"{name} is not a list of ascending numbers")
    elif kind == "feet":
        _require(isinstance(value, dict), f"{name} is not an object of feet")
        for foot, stances in value.items():
            _require(foot in field["feet"],
                     f"{name} names a foot {foot!r}, not {' or '.join(field['feet'])}")
            _require(isinstance(stances, list), f"{name} of {foot} is not a list")
            for stance in stances:
                _require(isinstance(stance, list) and len(stance) == 2 and all(_number(v) for v in stance)
                         and 0 <= stance[0] <= 1 and stance[0] <= stance[1], f"{name} of {foot} has {stance!r}")
    elif kind == "string":
        _require(isinstance(value, str) and re.fullmatch(pattern, value), f"{name} is {value!r}, not a clip name")
    else:
        _require(False, f"{name} has a type that is not known: {kind}")


def _check_meta(meta, form) -> None:
    """The fields, and a clip type that has all of them: a file does not say which type it is."""
    fields = form["fields"]
    types = {t for field in fields.values() for t in field["for"]}
    for name, value in meta.items():
        _require(name in fields, f"unknown field {name!r}")
        _check_value(name, fields[name], value, form)
        types &= set(fields[name]["for"])
    complete = [t for t in types if all(
        name in meta for name, field in fields.items()
        if t in field["for"] and (field["required"] or t in field.get("requiredFor", ())))]
    _require(complete, f"no clip type has these fields: {sorted(meta)}")
    _require(meta.get("legs") != "led" or "contacts" in meta, "led legs need contacts")
    _require("chainAt" not in meta or "settleAt" in meta, "a chained swing needs settleAt")


def _check_times(times: np.ndarray, limits) -> None:
    _require(times.ndim == 1 and 1 <= len(times) <= limits["keys"], f"1 to {limits['keys']} keys, one time each")
    _require(np.isfinite(times).all(), "a time is not finite")
    _require(times[0] == 0 and (np.diff(times) > 0).all(), "times do not ascend from 0")
    _require(np.abs(times - np.linspace(0, times[-1], len(times))).max() <= _TIME, "keys are not on a uniform grid")
    _require(times[-1] <= limits["seconds"], f"longer than {limits['seconds']} s")


def _swing_twist(turns: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Flex, side and twist in degrees of local turns, each the swing applied after the twist about Y."""
    q = turns / np.linalg.norm(turns, axis=1, keepdims=True)
    x, y, z, w = np.where(q[:, 3:] < 0, -q, q).T
    length = np.hypot(y, w)
    safe = np.where(length > 1e-9, length, 1.0)
    ty, tw = np.where(length > 1e-9, y / safe, 0.0), np.where(length > 1e-9, w / safe, 1.0)
    sx, sz, sw = x * tw + z * ty, z * tw - x * ty, w * tw + y * ty
    across = np.hypot(sx, sz)
    angle = np.degrees(2 * np.arctan2(across, sw))
    per = angle / np.where(across > 1e-12, across, 1.0)
    return sx * per, sz * per, np.degrees(2 * np.arctan2(ty, tw))


def _ranges_of(name: str, form) -> dict:
    """The limits of `jointRange` for a clip of this name, with those of the exceptions that hold for it."""
    ranges = dict(form["jointRange"])
    for exception in form["jointRangeExceptions"]:
        if re.fullmatch(exception["names"], name):
            for joint, parts in exception["jointRange"].items():
                ranges[joint] = {**ranges[joint], **parts}
    return ranges


def _check_ranges(name: str, rotations, form) -> None:
    ranges = _ranges_of(name, form)
    measured = {}
    for joint, turns in rotations.items():
        base, sign = (joint[:-2], -1 if joint.endswith("-r") else 1) if joint.endswith(("-l", "-r")) else (joint, 1)
        if base not in ranges:
            continue
        flex, side, twist = _swing_twist(turns)
        measured[joint] = flex, side, twist
        # the limits are for the left side; the right side negates side and twist
        for part, angles in (("flex", flex), ("side", sign * side), ("twist", sign * twist)):
            low, high = ranges[base][part]
            _require(angles.min() >= low - _DEGREES and angles.max() <= high + _DEGREES,
                     f"{joint} {part} runs from {angles.min():.2f} to {angles.max():.2f} degrees, "
                     f"outside {low} to {high}")
    for limit in form["jointRangeSums"]:
        parts = [measured[j] for j in limit["joints"] if j in measured]
        if parts:
            flex, side, twist = (sum(p[i] for p in parts) for i in range(3))
            _require(np.abs(twist).max() <= limit["twist"] + _DEGREES,
                     f"{' and '.join(limit['joints'])} twist more than {limit['twist']} degrees together")
            _require(np.hypot(flex, side).max() <= limit["bend"] + _DEGREES,
                     f"{' and '.join(limit['joints'])} bend more than {limit['bend']} degrees together")


def _check_root(clip: ClipData, form) -> None:
    turns = clip.rotations.get("root")
    if clip.root is None and turns is None:
        return
    _require("marks" in clip.meta, "only a clip with marks moves or turns root")
    limits = form["root"]
    if clip.root is not None:
        x, y, z = clip.root.T
        _require(np.hypot(x, z).max() <= limits["side"] + _UNITS, f"root goes over {limits['side']} sideways")
        _require(y.max() <= limits["up"] + _UNITS, f"root goes over {limits['up']} up")
        _require(y.min() >= limits["min"] - _UNITS, "root goes below the ground")
        _require(np.abs(clip.root[[0, -1]]).max() <= _UNITS, "root does not start and end at rest")
    if turns is not None:
        dots = np.clip(np.abs((turns[1:] * turns[:-1]).sum(axis=1)), 0, 1)
        _require((np.degrees(2 * np.arccos(dots)) < limits["turnPerKey"] - _DEGREES).all(),
                 f"root turns {limits['turnPerKey']} degrees or more from one key to the next")
        _require(np.linalg.norm(turns[[0, -1], :3], axis=1).max() <= _UNITS,
                 "root does not start and end at rest or a whole turn")


def _check(clip: ClipData, rig: Rig, form) -> None:
    _require(isinstance(clip.name, str) and re.fullmatch(form["namePattern"], clip.name), f"name {clip.name!r}")
    _require(isinstance(clip.meta, dict), "meta is not an object")
    _check_meta(clip.meta, form)
    times = clip.times
    _check_times(times, form["limits"])
    keys = len(times)
    tracks = form["tracks"]
    loop = clip.meta["kind"] == "loop"
    for joint, turns in clip.rotations.items():
        _require(joint in rig.joints, f"unknown joint {joint!r}")
        _require(not any(joint == n or joint.startswith(f"{n}-") for n in tracks["neverKeyed"]),
                 f"{joint} is computed and never keyed")
        _require(turns.shape == (keys, 4), f"{joint} needs {keys} turns of four numbers")
        _require(np.isfinite(turns).all(), f"{joint} has a turn that is not finite")
        _require(np.abs(np.linalg.norm(turns, axis=1) - 1).max() <= _UNIT, f"{joint} has a turn that is not unit")
        _require(((turns[1:] * turns[:-1]).sum(axis=1) >= -1e-6).all(), f"{joint} has neighbours of opposite sign")
        _require(not loop or np.abs(turns[-1] - turns[0]).max() <= _UNIT, f"loop: {joint} does not end as it starts")
    for name, offsets in (("pelvis", clip.pelvis), ("root", clip.root)):
        if offsets is None and name == "root":
            continue
        _require(offsets is not None and offsets.shape == (keys, 3), f"{name} needs {keys} places")
        _require(np.isfinite(offsets).all(), f"{name} has a place that is not finite")
        _require(not loop or np.abs(offsets[-1] - offsets[0]).max() <= _UNIT, f"loop: {name} does not end as it starts")
    _check_root(clip, form)
    _check_ranges(clip.name, clip.rotations, form)
    for name in ("strike", "chainAt"):
        if name in clip.meta:
            _require(np.abs(times - clip.meta[name]).min() <= _TIME, f"no key lies on {name}")


# writing -----------------------------------------------------------------------------------------

def _floats(value, what: str) -> np.ndarray:
    try:
        return np.asarray(value, dtype=np.float64)
    except (TypeError, ValueError) as error:
        raise FormatError(f"clip: {what} is not an array of numbers") from error


def _as_stored(values: np.ndarray, digits: int) -> np.ndarray:
    """Rounded, then through the float32 of the file."""
    return np.round(np.round(values, digits).astype(np.float32).astype(np.float64), digits) + 0.0


def _plain(value):
    """`value` as JSON gives it back, floats rounded to 6 digits."""
    if isinstance(value, (np.ndarray, np.generic)):
        value = value.tolist()
    if isinstance(value, float):
        return round(value, 6)
    if isinstance(value, (list, tuple)):
        return [_plain(v) for v in value]
    if isinstance(value, dict) or hasattr(value, "items"):
        _require(all(isinstance(k, str) for k in value), "a key of meta is not text")
        return {k: _plain(v) for k, v in value.items()}
    _require(value is None or isinstance(value, (bool, int, str)), f"meta holds {type(value).__name__}")
    return value


def _stored(clip: ClipData, rig: Rig) -> ClipData:
    """The clip as its file will give it back, joints in the order of the rig."""
    def offsets(value, joint):
        if value is None:
            return None
        array = _floats(value, joint)
        if array.ndim != 2 or array.shape[1] != 3:
            return array                            # refused by the rules
        rest = _local_rest(rig, joint)
        return np.round(_as_stored(array + rest, 5) - rest, 5) + 0.0

    order = {joint: i for i, joint in enumerate(rig.joints)}
    rotations = {joint: _floats(q, joint).astype(np.float32).astype(np.float64)
                 for joint, q in sorted(clip.rotations.items(), key=lambda item: order.get(item[0], len(order)))}
    return ClipData(name=clip.name, times=_as_stored(_floats(clip.times, "times"), 6), rotations=rotations,
                    pelvis=offsets(clip.pelvis, "pelvis"), meta=_plain(clip.meta), root=offsets(clip.root, "root"))


def _nodes_for(rig: Rig, joints) -> list[int]:
    """The joints and their ancestors, in the order of the rig."""
    used = set()
    for joint in joints:
        index = rig.joints.index(joint)
        while index >= 0 and index not in used:
            used.add(index)
            index = rig.parents[index]
    return sorted(used)


def _pack(clip: ClipData, rig: Rig, key: str) -> bytes:
    binary = bytearray()
    views, accessors = [], []

    def accessor(array: np.ndarray, kind: str) -> int:
        raw = np.ascontiguousarray(array, dtype="<f4").tobytes()      # every element is 4 bytes, so views stay aligned
        views.append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(raw)})
        binary.extend(raw)
        accessors.append({"bufferView": len(views) - 1, "componentType": _FLOAT, "count": len(array), "type": kind})
        return len(accessors) - 1

    moved = {"pelvis": clip.pelvis} | ({} if clip.root is None else {"root": clip.root})
    used = _nodes_for(rig, [*clip.rotations, *moved])
    number = {rig.joints[j]: i for i, j in enumerate(used)}
    nodes = []
    for j in used:
        node = {"name": rig.joints[j]}
        rest = _local_rest(rig, rig.joints[j])
        if rest.any():
            node["translation"] = [float(v) for v in rest]
        children = [number[rig.joints[c]] for c in used if rig.parents[c] == j]
        if children:
            node["children"] = children
        nodes.append(node)

    clock = accessor(clip.times, "SCALAR")
    accessors[clock]["min"] = [float(np.float32(clip.times[0]))]
    accessors[clock]["max"] = [float(np.float32(clip.times[-1]))]
    samplers, channels = [], []

    def track(joint: str, path: str, values: np.ndarray, kind: str) -> None:
        samplers.append({"input": clock, "output": accessor(values, kind), "interpolation": "LINEAR"})
        channels.append({"sampler": len(samplers) - 1, "target": {"node": number[joint], "path": path}})

    for joint, turns in clip.rotations.items():
        track(joint, "rotation", turns, "VEC4")
    for joint in sorted(moved, key=rig.joints.index):
        track(joint, "translation", np.round(moved[joint] + _local_rest(rig, joint), 5), "VEC3")

    doc = {
        "asset": {"version": "2.0", "generator": "dream artkit"},
        "scene": 0,
        "scenes": [{"nodes": [i for i, j in enumerate(used) if rig.parents[j] < 0]}],
        "nodes": nodes,
        "accessors": accessors,
        "bufferViews": views,
        "buffers": [{"byteLength": len(binary)}],
        "animations": [{"name": clip.name, "samplers": samplers, "channels": channels, "extras": {key: clip.meta}}],
    }
    text = json.dumps(doc, separators=(",", ":"), sort_keys=True, allow_nan=False).encode("utf-8")
    text += b" " * (-len(text) % 4)
    total = 28 + len(text) + len(binary)
    return (struct.pack("<4sII", b"glTF", 2, total) + struct.pack("<I4s", len(text), b"JSON") + text
            + struct.pack("<I4s", len(binary), b"BIN\x00") + bytes(binary))


def clip_glb(clip: ClipData, rig: Rig) -> bytes:
    """One shared time accessor; `meta` in the animation's extras; translations of `pelvis` and `root` as local
    positions."""
    form = kit.contract("clip_format")
    stored = _stored(clip, rig)
    _check(stored, rig, form)
    data = _pack(stored, rig, form["extrasKey"])
    _require(len(data) <= form["limits"]["bytes"], f"{clip.name} takes {len(data)} bytes")
    return data


# reading -----------------------------------------------------------------------------------------

def _at(items, index):
    """`items[index]` for an index from a file: Python's negative indices are refused."""
    _require(type(index) is int and 0 <= index < len(items), f"index {index!r} is out of range")
    return items[index]


def _read_nodes(doc, rig: Rig) -> list[str]:
    """The joint of every node, after checking that the nodes are the rig's own, at rest."""
    nodes = doc["nodes"]
    names = [node["name"] for node in nodes]
    _require(len(set(names)) == len(names) and all(n in rig.joints for n in names), "a node is not a joint of the rig")
    above: dict[int, int] = {}
    for i, node in enumerate(nodes):
        for child in node.get("children", []):
            _at(nodes, child)
            _require(child not in above, "a node has two parents")
            above[child] = i
    for i, node in enumerate(nodes):
        name = names[i]
        parent = rig.parents[rig.joints.index(name)]
        expected = rig.joints[parent] if parent >= 0 else None
        _require((names[above[i]] if i in above else None) == expected, f"{name} hangs under the wrong node")
        _require(not {"mesh", "skin", "camera", "matrix"} & set(node), f"{name} is more than a joint")
        _require(list(node.get("rotation", [0, 0, 0, 1])) == [0, 0, 0, 1]
                 and list(node.get("scale", [1, 1, 1])) == [1, 1, 1], f"{name} is turned or scaled at rest")
        rest = np.asarray(node.get("translation", [0, 0, 0]), dtype=np.float64)
        _require(np.abs(rest - _local_rest(rig, name)).max() <= 1e-4, f"{name} is not where the rig has it")
    return names


def _decode(data: bytes, form) -> ClipData:
    import artkit

    glb = artkit.glb.parse(data)
    doc = glb.doc
    _require(not {"meshes", "skins", "materials", "textures", "images"} & set(doc), "holds more than a skeleton")
    _require(len(doc["animations"]) == 1, "needs exactly one animation")
    animation = doc["animations"][0]
    rig = kit.load_rig()
    names = _read_nodes(doc, rig)

    times = None
    rotations, moved = {}, {}
    for channel in animation["channels"]:
        sampler = _at(animation["samplers"], channel["sampler"])
        joint = _at(names, channel["target"]["node"])
        path = channel["target"]["path"]
        _require(sampler.get("interpolation", "LINEAR") == "LINEAR", f"{joint}: keys are not LINEAR")
        clock, values = _at(glb.arrays, sampler["input"]), _at(glb.arrays, sampler["output"])
        _require(clock.dtype == np.float32 and values.dtype == np.float32, f"{joint}: keys are not floats")
        if times is None:
            times = clock
        _require(np.array_equal(clock, times, equal_nan=True), "tracks are on different time grids")
        if path == "rotation":
            table, value = rotations, values.astype(np.float64)
        else:
            _require(path == "translation" and joint in form["tracks"]["translation"], f"{joint}: a {path} track")
            _require(values.ndim == 2 and values.shape[1] == 3, f"{joint}: a translation is three numbers")
            table, value = moved, np.round(values.astype(np.float64) - _local_rest(rig, joint), 5) + 0.0
        _require(joint not in table, f"{joint} has two {path} tracks")
        table[joint] = value
    _require(times is not None and "pelvis" in moved, "no track of pelvis")
    _require(_nodes_for(rig, [*rotations, *moved]) == sorted(rig.joints.index(n) for n in names),
             "has nodes that no track moves")

    meta = animation["extras"][form["extrasKey"]]
    clip = ClipData(name=animation["name"], times=np.round(times.astype(np.float64), 6),
                    rotations={j: rotations[j] for j in sorted(rotations, key=rig.joints.index)},
                    pelvis=moved["pelvis"], meta=meta, root=moved.get("root"))
    _check(clip, rig, form)
    return clip


def read_clip(data: bytes) -> ClipData:
    """Offsets from rest again; `root` is None when the file has no such track."""
    form = kit.contract("clip_format")
    _require(len(data) <= form["limits"]["bytes"], f"a file of {len(data)} bytes")
    try:
        return _decode(data, form)
    except FormatError:
        raise
    except _DAMAGE as error:
        raise FormatError(f"clip: not a clip file ({type(error).__name__}: {error})") from error
