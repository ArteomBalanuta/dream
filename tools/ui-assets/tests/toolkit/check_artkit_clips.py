"""Clip files are written as ClipFormat allows and read back; the shipped enemies are read as glTF places them."""
import argparse
import copy
import fnmatch
import importlib
import io
import json
import math
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image

GATE = "quick"

ROOT = Path(__file__).resolve().parents[4]
TOOLS = ROOT / "tools" / "ui-assets"
ENEMIES = ROOT / "dream" / "animations" / "enemies"
sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit  # noqa: E402
from contracts.artkit import ClipData, FormatError, Rig  # noqa: E402

FULL = False
COMPONENTS = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


# the check's own GLB reader and writer -----------------------------------------------------------

def unpack(data):
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    assert magic == b"glTF" and version == 2 and length == len(data), "not a whole GLB"
    json_length, tag = struct.unpack_from("<I4s", data, 12)
    assert tag == b"JSON", "no JSON chunk"
    doc = json.loads(data[20:20 + json_length].decode("utf-8"))
    at = 20 + json_length
    binary = b""
    if at < len(data):
        size, tag = struct.unpack_from("<I4s", data, at)
        assert tag == b"BIN\x00" and at + 8 + size == len(data), "bad BIN chunk"
        binary = data[at + 8:at + 8 + size]
    return doc, bytearray(binary)


def pack(doc, binary):
    text = json.dumps(doc, separators=(",", ":")).encode("utf-8")
    text += b" " * (-len(text) % 4)
    binary = bytes(binary) + b"\0" * (-len(binary) % 4)
    total = 28 + len(text) + len(binary)
    return (struct.pack("<4sII", b"glTF", 2, total) + struct.pack("<I4s", len(text), b"JSON") + text
            + struct.pack("<I4s", len(binary), b"BIN\x00") + binary)


def span(doc, index):
    """(offset, dtype, rows, columns) of an accessor."""
    accessor = doc["accessors"][index]
    view = doc["bufferViews"][accessor["bufferView"]]
    offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
    return offset, np.dtype(COMPONENTS[accessor["componentType"]]), accessor["count"], WIDTHS[accessor["type"]]


def values(doc, binary, index):
    offset, dtype, rows, columns = span(doc, index)
    out = np.frombuffer(bytes(binary), dtype, rows * columns, offset)
    return out.copy() if columns == 1 else out.reshape(rows, columns).copy()


def overwrite(doc, binary, index, array):
    offset, dtype, _, _ = span(doc, index)
    raw = np.ascontiguousarray(array, dtype=dtype).tobytes()
    binary[offset:offset + len(raw)] = raw


def add_accessor(doc, binary, array, kind):
    binary.extend(b"\0" * (-len(binary) % 4))
    raw = np.ascontiguousarray(array, dtype=np.float32).tobytes()
    doc["bufferViews"].append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(raw)})
    binary.extend(raw)
    doc["accessors"].append({"bufferView": len(doc["bufferViews"]) - 1, "componentType": 5126,
                             "count": len(array), "type": kind})
    doc["buffers"][0]["byteLength"] = len(binary)
    return len(doc["accessors"]) - 1


# fakes, only where the real function is missing --------------------------------------------------

def fake_contract(name):
    return json.loads((TOOLS / "contracts" / f"{name}.json").read_text(encoding="utf-8"))


def fake_load_rig():
    data = fake_contract("human_rig")
    names = tuple(j["name"] for j in data["joints"])
    rest = np.tile(np.eye(4), (len(names), 1, 1))
    for i, joint in enumerate(data["joints"]):
        rest[i, :3, 3] = joint["at"]
    return Rig(joints=names,
               parents=tuple(-1 if j["parent"] is None else names.index(j["parent"]) for j in data["joints"]),
               rest=rest, helpers={h["joint"]: (h["follows"], 0.5) for h in data["halves"]}, sockets={},
               cloth=tuple(j["name"] for j in data["joints"] if j["kind"] == "cloth"),
               regions=tuple(data["regions"]), height=data["height"], version=data["version"])


class FakeGlb:
    def __init__(self, doc, arrays, images):
        self.doc, self.arrays, self.images = doc, arrays, images


def fake_parse(data):
    try:
        doc, binary = unpack(data)
        arrays = tuple(values(doc, binary, i) for i in range(len(doc.get("accessors", []))))
        images = []
        for image in doc.get("images", []):
            view = doc["bufferViews"][image["bufferView"]]
            start = view.get("byteOffset", 0)
            images.append(bytes(binary[start:start + view["byteLength"]]))
        return FakeGlb(doc, arrays, tuple(images))
    except Exception as error:
        raise FormatError(f"not a GLB: {error!r}") from error


def fake_pixels(png):
    image = np.asarray(Image.open(io.BytesIO(png)))
    return image[:, :, None] if image.ndim == 2 else image


def set_fakes():
    import artkit
    import types
    for name, fake in (("contract", fake_contract), ("load_rig", fake_load_rig)):
        if not hasattr(artkit, name):
            setattr(kit, name, fake)
    if not hasattr(artkit, "glb"):
        artkit.glb = types.SimpleNamespace(parse=fake_parse)
    if not hasattr(artkit, "store"):
        artkit.store = types.SimpleNamespace(pixels=fake_pixels)


def clips_module():
    set_fakes()
    return importlib.import_module("artkit.clips")


def enemies_module():
    set_fakes()
    return importlib.import_module("artkit.enemies")


# made-up clips -----------------------------------------------------------------------------------

def turn(axis, degrees):
    half = math.radians(degrees) / 2
    q = [0.0, 0.0, 0.0, math.cos(half)]
    q["xyz".index(axis)] = math.sin(half)
    return np.array(q)


def times_of(keys, seconds=0.5):
    return np.arange(keys) * (seconds / (keys - 1))


def held(q, keys=5):
    return np.tile(np.asarray(q, dtype=float), (keys, 1))


def wave(axis, peak, keys=5):
    """From rest to `peak` degrees and back, so that a loop closes."""
    return np.stack([turn(axis, peak * math.sin(math.pi * k / (keys - 1))) for k in range(keys)])


GAIT = {"version": 1, "kind": "loop", "layer": "body", "speed": 1.72, "direction": 0.0,
        "contacts": {"left": [[0.0, 0.55]], "right": [[0.5, 1.05]]}}
SKILL = {"version": 1, "kind": "once", "layer": "body", "marks": [0.25, 0.5], "legs": "clip"}
IDLE = {"version": 1, "kind": "loop", "layer": "body"}


def gait(**changes):
    keys = 5
    pelvis = np.zeros((keys, 3))
    pelvis[:, 1] = [0.0, 0.031234567, 0.0, 0.031234567, 0.0]
    clip = {"name": "forward-run", "times": times_of(keys),
            "rotations": {"thigh-l": wave("x", -40), "shin-l": wave("x", 90), "spine1": wave("y", 12),
                          "upperarm-r": wave("z", 30)},
            "pelvis": pelvis, "meta": copy.deepcopy(GAIT), "root": None}
    clip.update(changes)
    return ClipData(**clip)


def plain(meta=None, keys=5, **changes):
    clip = {"name": "stand", "times": times_of(keys), "rotations": {"head": wave("y", 10, keys)},
            "pelvis": np.zeros((keys, 3)), "meta": copy.deepcopy(IDLE if meta is None else meta), "root": None}
    clip.update(changes)
    return ClipData(**clip)


def skill(**changes):
    """pelvis and root move by different curves; the root makes a whole turn."""
    keys = 9
    pelvis = np.zeros((keys, 3))
    pelvis[:, 1] = -0.1 * np.sin(np.linspace(0, math.pi, keys))
    pelvis[:, 2] = 0.05 * np.sin(np.linspace(0, 2 * math.pi, keys))
    root = np.zeros((keys, 3))
    root[:, 1] = 2.0 * np.sin(np.linspace(0, math.pi, keys))
    root[:, 0] = 0.5 * np.sin(np.linspace(0, math.pi, keys)) ** 2
    root[0] = root[-1] = 0
    clip = {"name": "leap", "times": times_of(keys),
            "rotations": {"root": np.stack([turn("y", 45 * k) for k in range(keys)]), "head": wave("x", 10, keys)},
            "pelvis": pelvis, "meta": copy.deepcopy(SKILL), "root": root}
    clip.update(changes)
    return ClipData(**clip)


def swing_meta(**extra):
    return {"version": 1, "kind": "once", "layer": "upper", "strike": 0.25, **extra}


def refused(call, what):
    try:
        call()
    except FormatError:
        return
    except Exception as error:
        raise AssertionError(f"{what}: {type(error).__name__}: {error} instead of FormatError") from error
    raise AssertionError(f"{what}: accepted")


def writes(clip):
    module = clips_module()
    return module.clip_glb(clip, kit.load_rig())


def no_write(clip, what):
    module = clips_module()
    rig = kit.load_rig()
    refused(lambda: module.clip_glb(clip, rig), what)


def same_clip(got, want):
    assert got.name == want.name, f"name {got.name!r}"
    np.testing.assert_allclose(got.times, want.times, atol=1e-6, rtol=0)
    assert set(got.rotations) == set(want.rotations), f"joints {sorted(got.rotations)}"
    for joint, q in want.rotations.items():
        np.testing.assert_allclose(got.rotations[joint], q, atol=2e-7, rtol=0, err_msg=joint)
    np.testing.assert_allclose(got.pelvis, want.pelvis, atol=1.0001e-5, rtol=0, err_msg="pelvis")
    assert (got.root is None) == (want.root is None), "root"
    if want.root is not None:
        np.testing.assert_allclose(got.root, want.root, atol=1.0001e-5, rtol=0, err_msg="root")
    assert dict(got.meta) == dict(want.meta), f"meta {got.meta}"


# cases: writing and reading ----------------------------------------------------------------------

def case_roundtrip_gait():
    want = gait()
    data = writes(want)
    same_clip(clips_module().read_clip(data), want)


def case_roundtrip_skill_with_root():
    want = skill()
    got = clips_module().read_clip(writes(want))
    same_clip(got, want)
    assert not np.allclose(got.pelvis, got.root), "pelvis and root are the same curve"


def case_roundtrip_root_turn_without_track():
    want = skill(root=None)
    same_clip(clips_module().read_clip(writes(want)), want)


def case_every_clip_type():
    feet = {"left": [[0.0, 1.0]], "right": []}
    base = {"version": 1, "layer": "body"}
    metas = {
        "gait": GAIT, "hold": {**base, "kind": "hold", "chest": "rig", "grip": "main"},
        "idle": {**IDLE, "fallback": "idle", "mirror": "stand-mirrored"},
        "air": {**base, "kind": "once", "contacts": feet}, "turn": {**base, "kind": "once", "contacts": feet},
        "hit": {**base, "kind": "additive"}, "death": {**base, "kind": "once"},
        "swing": swing_meta(chainAt=0.375, settleAt=0.4, length=0.45, chest="rig"),
        "skill": {**SKILL, "legs": "led", "contacts": feet},
    }
    for kind, meta in metas.items():
        want = plain(meta=meta)
        try:
            same_clip(clips_module().read_clip(writes(want)), want)
        except Exception as error:
            raise AssertionError(f"{kind}: {type(error).__name__}: {error}") from error


def case_container():
    clip = gait()
    data = writes(clip)
    assert data == writes(clip), "two writes differ"
    reordered = gait(rotations=dict(reversed(list(clip.rotations.items()))))
    assert data == writes(reordered), "the order of the given joints changes the bytes"
    doc, binary = unpack(data)
    for key in ("meshes", "skins", "materials", "images", "textures"):
        assert key not in doc, f"has {key}"
    rig = fake_load_rig()
    names = [n["name"] for n in doc["nodes"]]
    expected = {"root", "pelvis", "thigh-l", "shin-l", "spine1", "spine2", "clavicle-r", "upperarm-r"}
    assert set(names) == expected and len(names) == len(expected), f"nodes {names}"
    for i, node in enumerate(doc["nodes"]):
        for child in node.get("children", []):
            assert rig.joints[rig.parents[rig.joints.index(names[child])]] == names[i], f"parent of {names[child]}"
        assert "mesh" not in node and "skin" not in node
    children = [c for n in doc["nodes"] for c in n.get("children", [])]
    assert len(children) == len(names) - 1 and doc["scenes"][0]["nodes"] == [names.index("root")], "not one tree"
    assert len(doc["animations"]) == 1
    animation = doc["animations"][0]
    assert animation["name"] == clip.name and animation["extras"]["dreamClip"] == clip.meta
    assert len({s["input"] for s in animation["samplers"]}) == 1, "more than one time accessor"
    assert all(s["interpolation"] == "LINEAR" for s in animation["samplers"])
    clock = doc["accessors"][animation["samplers"][0]["input"]]
    assert clock["min"] == [0.0] and abs(clock["max"][0] - 0.5) < 1e-6, f"time bounds {clock}"
    moved = {(names[c["target"]["node"]], c["target"]["path"]) for c in animation["channels"]}
    assert moved == {(j, "rotation") for j in clip.rotations} | {("pelvis", "translation")}, f"channels {moved}"


def case_pelvis_is_local_in_the_file():
    for want in (plain(), skill(pelvis=np.zeros((9, 3)), root=np.zeros((9, 3)))):
        data = writes(want)
        doc, binary = unpack(data)
        names = [n["name"] for n in doc["nodes"]]
        animation = doc["animations"][0]
        for channel in animation["channels"]:
            if channel["target"]["path"] != "translation":
                continue
            stored = values(doc, binary, animation["samplers"][channel["sampler"]]["output"])
            rest = [0, 1.3, 0] if names[channel["target"]["node"]] == "pelvis" else [0, 0, 0]
            np.testing.assert_allclose(stored, np.tile(rest, (len(stored), 1)), atol=1e-6, rtol=0)
        got = clips_module().read_clip(data)
        assert np.array_equal(got.pelvis, np.zeros_like(got.pelvis)), "rest does not come back as 0"
        assert got.root is None or np.array_equal(got.root, np.zeros_like(got.root))


def case_rounding():
    times = times_of(4, 1.0)                        # 1/3 s apart
    pelvis = np.full((4, 3), 0.123456789)
    data = writes(plain(keys=4, times=times, pelvis=pelvis))
    got = clips_module().read_clip(data)
    assert np.array_equal(got.times, np.round(times, 6)), f"times {got.times!r}"
    assert np.allclose(got.pelvis, np.round(pelvis, 5), atol=1e-9, rtol=0), f"pelvis {got.pelvis!r}"


# cases: what the writer refuses ------------------------------------------------------------------

def case_refuse_name():
    for name in ("", "Forward", "a b", "a/b", "a|b", "a\n"):
        no_write(gait(name=name), f"name {name!r}")


def case_refuse_key_and_time_limits():
    writes(plain(keys=160, times=times_of(160, 2.0)))
    no_write(plain(keys=161, times=times_of(161, 2.0)), "161 keys")
    writes(plain(times=times_of(5, 4.0)))
    no_write(plain(times=times_of(5, 4.001)), "4.001 s")
    no_write(plain(times=np.zeros(0), rotations={}, pelvis=np.zeros((0, 3))), "no key")


def case_refuse_bytes():
    # the joints of the rig cannot fill 96000 bytes in 160 keys; a long list of stances can
    def stances(count):
        return plain(meta={**IDLE, "contacts": {"left": [[0.0, 0.5]] * count}})

    writes(stances(1000))
    no_write(stances(10000), "more than 96000 bytes")


def case_refuse_times():
    good = times_of(5)
    no_write(plain(times=good[::-1].copy()), "descending times")
    no_write(plain(times=np.array([0, 0.1, 0.1, 0.3, 0.4])), "a repeated time")
    no_write(plain(times=np.array([0, 0.1, 0.2, 0.3, 0.5])), "an uneven grid")
    no_write(plain(times=good + 0.1), "a grid that starts late")
    no_write(plain(times=np.where(np.arange(5) == 2, np.nan, good)), "NaN time")
    no_write(plain(times=good.reshape(5, 1)), "times of two dimensions")


def case_refuse_shapes():
    no_write(plain(rotations={"head": held(turn("x", 0), 4)}), "a track one key short")
    no_write(plain(rotations={"head": np.zeros((5, 3))}), "a turn of three numbers")
    no_write(plain(pelvis=np.zeros((4, 3))), "pelvis one key short")
    no_write(plain(pelvis=np.zeros((5, 4))), "pelvis of four numbers")
    no_write(skill(root=np.zeros((5, 3))), "root short")
    no_write(plain(pelvis=None), "no pelvis")


def case_refuse_what_is_no_array():
    no_write(plain(rotations={"head": [["a"] * 4] * 5}), "turns of text")
    no_write(plain(rotations={"head": None}), "no turns")
    no_write(plain(meta=[1]), "facts that are a list")


def case_refuse_not_finite():
    bad = held(turn("x", 0))
    bad[2, 0] = np.nan
    no_write(plain(rotations={"head": bad}), "NaN turn")
    pelvis = np.zeros((5, 3))
    pelvis[1, 1] = np.inf
    no_write(plain(pelvis=pelvis), "infinite pelvis")
    root = np.zeros((9, 3))
    root[3, 1] = np.nan
    no_write(skill(root=root), "NaN root")
    no_write(plain(meta={**GAIT, "speed": float("nan")}), "NaN speed")


def case_refuse_joints():
    still = held(turn("x", 0))
    for joint in ("tail", "elbow-half-l", "wrist-half-r", "cloak-1", "skirt-front-1", "wing-2-l"):
        no_write(plain(rotations={joint: still}), f"a track of {joint}")


def case_refuse_quaternions():
    no_write(plain(rotations={"head": held([0, 0, 0, 1.01])}), "not unit length")
    flipped = held(turn("y", 5))
    flipped[2] *= -1
    no_write(plain(rotations={"head": flipped}), "neighbours with a negative dot product")


def case_refuse_open_loop():
    opened = wave("y", 10)
    opened[-1] = turn("y", 3)
    no_write(plain(rotations={"head": opened}), "a loop whose last turn differs")
    pelvis = np.zeros((5, 3))
    pelvis[-1, 1] = 0.02
    no_write(plain(pelvis=pelvis), "a loop whose last pelvis differs")
    writes(plain(meta={**IDLE, "kind": "once"}, rotations={"head": opened}, pelvis=pelvis))


def case_refuse_root_without_marks():
    keys = 5
    no_write(gait(root=np.zeros((keys, 3))), "a gait with a root track")
    no_write(plain(meta={**IDLE, "kind": "once"}, root=np.zeros((keys, 3))), "a root track without marks")
    no_write(plain(rotations={"root": wave("y", 20)}), "a root turn without marks")


def case_refuse_root_limits():
    def moved(row, axis, amount):
        root = np.zeros((9, 3))
        root[row, axis] = amount
        return skill(root=root)

    for clip in (moved(4, 0, 1.5), moved(4, 2, -1.5), moved(4, 1, 4.0)):
        writes(clip)
    no_write(moved(4, 0, 1.51), "root too far to the side")
    no_write(moved(4, 2, -1.51), "root too far forward")
    both = np.zeros((9, 3))
    both[4] = [1.2, 0, 1.2]
    no_write(skill(root=both), "root too far sideways, on two axes")
    no_write(moved(4, 1, 4.01), "root too high")
    no_write(moved(4, 1, -0.01), "root below the ground")
    no_write(moved(0, 1, 0.1), "root that starts off rest")
    no_write(moved(8, 0, 0.1), "root that ends off rest")
    quarter = np.stack([turn("y", 90 * min(k, 4)) for k in range(9)])
    no_write(skill(rotations={"root": quarter}), "root turns of 90 degrees from key to key")
    half = np.stack([turn("y", 22.5 * k) for k in range(9)])
    no_write(skill(rotations={"root": half}), "root that ends half turned")
    turned = np.stack([turn("y", 45 + 22.5 * min(k, 8)) for k in range(9)])
    no_write(skill(rotations={"root": turned}), "root that starts turned")


def of(joint, q):
    return plain(meta={**IDLE, "kind": "once"}, rotations={joint: held(q)})


def case_refuse_joint_range():
    data = fake_contract("clip_format")["jointRange"]
    rig = fake_load_rig()
    axes = {"flex": "x", "side": "z", "twist": "y"}
    for base, ranges in data.items():
        for joint, sign in ((base, 1), (f"{base}-l", 1), (f"{base}-r", -1)):
            if joint not in rig.joints:
                continue
            for part, (low, high) in ranges.items():
                mirrored = -1 if sign < 0 and part != "flex" else 1
                for end, past in ((low, -0.5), (high, 0.5)):
                    writes(of(joint, turn(axes[part], mirrored * end)))
                    no_write(of(joint, turn(axes[part], mirrored * (end + past))),
                             f"{joint} {part} at {mirrored * (end + past)}")
            if not FULL and base not in ("fingers", "forearm"):
                break


def multiply(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return np.array([aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                     aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz])


def swing(flex, side):
    """The rotation whose vector is (flex, 0, side) degrees."""
    angle = math.radians(math.hypot(flex, side))
    if angle == 0:
        return np.array([0.0, 0, 0, 1])
    s = math.sin(angle / 2) / angle
    return np.array([math.radians(flex) * s, 0, math.radians(side) * s, math.cos(angle / 2)])


def case_range_is_swing_after_twist():
    writes(of("upperarm-l", multiply(swing(-140, 80), turn("y", 100))))
    no_write(of("upperarm-l", multiply(swing(-140, 80), turn("y", 110))), "twist past its end under a swing")
    no_write(of("upperarm-l", multiply(swing(-155, 0), turn("y", 100))), "flex past its end over a twist")
    writes(of("upperarm-l", -multiply(swing(-140, 80), turn("y", 100))))


def case_refuse_range_sum():
    def spine(flex, side, twist):
        q = multiply(swing(flex, side), turn("y", twist))
        return plain(meta={**IDLE, "kind": "once"}, rotations={"spine1": held(q), "spine2": held(q)})

    writes(spine(30, 0, 36))
    writes(spine(21, 21, 0))
    no_write(spine(30, 30, 0), "a spine bent 85 degrees over both joints")
    no_write(spine(22, 22, 0), "a spine bent 62 degrees over both joints")
    writes(plain(meta={**IDLE, "kind": "once"},
                 rotations={"spine1": held(swing(30, 30)), "spine2": held(swing(-30, -30))}))


def lying(name, pelvis, **rotations):
    """A body that stays down: the pelvis turned as given, other joints as in `rotations`."""
    turns = {"pelvis": held(pelvis), **{joint.replace("_", "-"): held(q) for joint, q in rotations.items()}}
    return plain(name=name, meta={**IDLE, "kind": "hold"}, rotations=turns)


def case_a_dying_body_lies_down():
    for name, pelvis in (("die-back", swing(-84, -13)), ("die-front", swing(87, 9)), ("die-back", swing(-90, 0)),
                         ("die-front", swing(90, 0)), ("die-side", swing(0, 15)), ("die-side", swing(0, -15))):
        clip = lying(name, pelvis)
        same_clip(clips_module().read_clip(writes(clip)), clip)


def case_refuse_lying_under_another_name():
    for name in ("stand", "fall", "die", "die-", "diet", "undie-back", "hit-die-back", "jump-land"):
        for degrees in (-84, 87, 20.5):
            no_write(lying(name, turn("x", degrees)), f"{name} with the pelvis at {degrees}")
    for degrees in (-84, 87):
        read_refused(lambda doc, _: doc["animations"][0].update(name="fall-back"),
                     f"a file that lies at {degrees} under the name fall-back", lying("die-back", turn("x", degrees)))


def case_a_dying_body_keeps_all_other_limits():
    down = turn("x", -84)
    for axis, degrees in (("x", -90.5), ("x", 90.5), ("z", -15.5), ("z", 15.5), ("y", -65.5), ("y", 65.5)):
        no_write(lying("die-back", turn(axis, degrees)), f"die-back with the pelvis {degrees} about {axis}")
    writes(lying("die-back", down, thigh_l=turn("x", -100)))
    no_write(lying("die-back", down, thigh_l=turn("x", -100.5)), "die-back with a thigh over its limit")
    no_write(lying("die-back", down, thigh_r=turn("z", -45.5)), "die-back with a right thigh over its limit")
    no_write(lying("die-back", down, spine1=swing(25, 20), spine2=swing(25, 20)), "die-back with a spine bent 64 degrees")


def case_refuse_meta():
    feet = {"left": [[0.0, 0.5]]}
    once = {"version": 1, "kind": "once", "layer": "body"}
    bad = {
        "no version": {"kind": "loop", "layer": "body"},
        "no kind": {"version": 1, "layer": "body"},
        "no layer": {"version": 1, "kind": "loop"},
        "version 2": {**IDLE, "version": 2},
        "version as text": {**IDLE, "version": "1"},
        "an unknown kind": {**IDLE, "kind": "bounce"},
        "an unknown layer": {**IDLE, "layer": "legs"},
        "an unknown field": {**IDLE, "tempo": 1.0},
        "an unknown grip": {**IDLE, "grip": "off"},
        "an unknown chest": {**once, "chest": "pelvis"},
        "a speed that is text": {**GAIT, "speed": "fast"},
        "a speed that is a truth value": {**GAIT, "speed": True},
        "a gait without speed": {k: v for k, v in GAIT.items() if k != "speed"},
        "a gait without contacts": {k: v for k, v in GAIT.items() if k != "contacts"},
        "marks and strike": swing_meta(marks=[0.25]),
        "speed and strike": swing_meta(speed=1.0),
        "legs on a gait": {**GAIT, "legs": "clip"},
        "led legs without contacts": {**SKILL, "legs": "led"},
        "chainAt without settleAt": swing_meta(chainAt=0.375),
        "a strike between keys": swing_meta(strike=0.3),
        "a strike after the clip": swing_meta(strike=0.625),
        "a chainAt between keys": swing_meta(chainAt=0.3, settleAt=0.4),
        "marks that descend": {**SKILL, "marks": [0.5, 0.25]},
        "marks that are no list": {**SKILL, "marks": 0.5},
        "contacts that are no object": {**once, "contacts": [[0, 1]]},
        "a contact of one number": {**once, "contacts": {"left": [[0.5]]}},
        "a contact that ends first": {**once, "contacts": {"left": [[0.5, 0.25]]}},
        "a contact that starts after the clip": {**once, "contacts": {"left": [[1.5, 1.75]]}},
        "a fallback that is no name": {**IDLE, "fallback": "Idle 2"},
        "a mirror that is no text": {**IDLE, "mirror": 3},
    }
    writes(plain(meta=swing_meta()))
    writes(plain(meta={**once, "contacts": feet}))
    for what, meta in bad.items():
        no_write(plain(meta=meta), what)


# cases: what the reader refuses ------------------------------------------------------------------

def case_refuse_foot_names():
    once = {"version": 1, "kind": "once", "layer": "body"}
    for foot in ("foot-l", "Left", "left ", "", "tail"):
        for feet in ({foot: [[0.0, 0.5]]}, {"left": [[0.0, 0.5]], "right": [], foot: []}):
            for meta in ({**once, "contacts": feet}, {**GAIT, "contacts": feet}):
                try:
                    writes(plain(meta=meta))
                except FormatError as error:
                    assert repr(foot) in str(error), f"the message does not name {foot!r}: {error}"
                else:
                    raise AssertionError(f"foot {foot!r}: accepted")


def case_read_refuses_foot_names():
    doc, binary = unpack(writes(gait()))
    contacts = doc["animations"][0]["extras"]["dreamClip"]["contacts"]
    contacts["foot-l"] = contacts.pop("left")
    try:
        clips_module().read_clip(pack(doc, binary))
    except FormatError as error:
        assert "'foot-l'" in str(error), f"the message does not name foot-l: {error}"
    else:
        raise AssertionError("foot-l: accepted")


def read_refused(change, what, clip=None):
    """A good file, changed by `change(doc, binary)`."""
    doc, binary = unpack(writes(gait() if clip is None else clip))
    change(doc, binary)
    data = pack(doc, binary)
    module = clips_module()
    refused(lambda: module.read_clip(data), what)


def sampler_of(doc, joint, path="rotation"):
    animation = doc["animations"][0]
    for channel in animation["channels"]:
        target = channel["target"]
        if doc["nodes"][target["node"]]["name"] == joint and target["path"] == path:
            return animation["samplers"][channel["sampler"]]
    raise AssertionError(f"no {path} of {joint}")


def channel_of(doc, joint, path="rotation"):
    sampler = doc["animations"][0]["samplers"].index(sampler_of(doc, joint, path))
    return next(c for c in doc["animations"][0]["channels"] if c["sampler"] == sampler)


def case_read_repacked_and_split_clocks():
    want = gait()
    doc, binary = unpack(writes(want))
    for sampler in doc["animations"][0]["samplers"]:
        sampler["input"] = add_accessor(doc, binary, values(doc, binary, sampler["input"]), "SCALAR")
    same_clip(clips_module().read_clip(pack(doc, binary)), want)


def case_read_cut_and_foreign():
    data = writes(gait())
    module = clips_module()
    step = 1 if FULL else max(1, len(data) // 40)
    for length in [*range(0, len(data), step), len(data) - 1]:
        refused(lambda: module.read_clip(data[:length]), f"cut at {length}")
    png = io.BytesIO()
    Image.new("RGB", (2, 2)).save(png, format="PNG")
    for what, foreign in (("text", b"hello, not a model"), ("a picture", png.getvalue()),
                          ("an enemy", (ENEMIES / "hound.glb").read_bytes()),
                          ("JSON that is a list", pack([1], b"")), ("an empty object", pack({}, b""))):
        refused(lambda: module.read_clip(foreign), what)


def case_read_refuses_structure():
    def add(key, value):
        return lambda doc, binary: doc.__setitem__(key, value)

    read_refused(add("meshes", [{"primitives": []}]), "a mesh")
    read_refused(add("skins", [{"joints": [0]}]), "a skin")
    read_refused(add("materials", [{}]), "a material")
    read_refused(add("animations", []), "no animation")
    read_refused(lambda d, b: d["animations"].append(copy.deepcopy(d["animations"][0])), "two animations")
    read_refused(lambda d, b: d["animations"][0].__setitem__("name", "Bad Name"), "a bad name")
    read_refused(lambda d, b: d["animations"][0].pop("extras"), "no facts")
    read_refused(lambda d, b: d["animations"][0]["extras"].__setitem__("dreamClip", [1]), "facts that are a list")
    read_refused(lambda d, b: d.pop("nodes"), "no nodes")
    read_refused(lambda d, b: d.pop("accessors"), "no accessors")
    read_refused(lambda d, b: d["animations"][0].pop("samplers"), "no samplers")
    read_refused(lambda d, b: d["animations"][0]["channels"][0].__setitem__("sampler", 99), "a sampler out of range")
    read_refused(lambda d, b: d["animations"][0]["channels"][0]["target"].__setitem__("node", -1), "node -1")
    read_refused(add("extras", {"pad": "x" * 96000}), "a file over 96000 bytes")


def case_read_refuses_nodes():
    def rename(joint, to):
        def change(doc, binary):
            next(n for n in doc["nodes"] if n["name"] == joint)["name"] = to
        return change

    read_refused(rename("spine1", "tail"), "an unknown joint")
    read_refused(rename("upperarm-r", "elbow-half-r"), "a helper joint")
    read_refused(rename("thigh-l", "thigh-r"), "a joint under another parent")
    read_refused(lambda d, b: d["nodes"].append({"name": "head"}), "a node that nothing moves")
    read_refused(lambda d, b: d["nodes"][0].__setitem__("scale", [2, 2, 2]), "a scaled node")

    def moved(doc, binary):
        next(n for n in doc["nodes"] if n["name"] == "pelvis")["translation"] = [0, 1.0, 0]

    read_refused(moved, "another rest position")


def case_read_refuses_tracks():
    read_refused(lambda d, b: sampler_of(d, "spine1").__setitem__("interpolation", "STEP"), "STEP")
    read_refused(lambda d, b: sampler_of(d, "spine1").__setitem__("interpolation", "CUBICSPLINE"), "CUBICSPLINE")
    read_refused(lambda d, b: channel_of(d, "spine1")["target"].__setitem__("path", "scale"), "a scale track")
    read_refused(lambda d, b: d["animations"][0]["channels"].append(
        copy.deepcopy(d["animations"][0]["channels"][0])), "a track twice")

    def translate(doc, binary):
        sampler = copy.deepcopy(sampler_of(doc, "pelvis", "translation"))
        doc["animations"][0]["samplers"].append(sampler)
        node = [n["name"] for n in doc["nodes"]].index("spine1")
        doc["animations"][0]["channels"].append(
            {"sampler": len(doc["animations"][0]["samplers"]) - 1,
             "target": {"node": node, "path": "translation"}})

    read_refused(translate, "a translation of spine1")

    def no_pelvis(doc, binary):
        doc["animations"][0]["channels"].remove(channel_of(doc, "pelvis", "translation"))

    read_refused(no_pelvis, "no pelvis track")

    def other_clock(doc, binary):
        sampler = sampler_of(doc, "spine1")
        sampler["input"] = add_accessor(doc, binary, values(doc, binary, sampler["input"]) * 0.5, "SCALAR")

    read_refused(other_clock, "a second time grid")

    def short(doc, binary):
        sampler = sampler_of(doc, "spine1")
        sampler["output"] = add_accessor(doc, binary, values(doc, binary, sampler["output"])[:-1], "VEC4")

    read_refused(short, "a track one key short")


def case_read_refuses_values():
    def put(joint, path, change):
        def apply(doc, binary):
            index = sampler_of(doc, joint, path)["output"]
            array = values(doc, binary, index)
            change(array)
            overwrite(doc, binary, index, array)
        return apply

    def nan(array):
        array[1, 0] = np.nan

    def long(array):
        array[1] *= 1.05

    def flip(array):
        array[2] *= -1

    def bend(array):
        array[:] = turn("x", -20)

    def open_loop(array):
        array[-1] = turn("x", 5)

    read_refused(put("spine1", "rotation", nan), "NaN turn")
    read_refused(put("pelvis", "translation", nan), "NaN pelvis")
    read_refused(put("spine1", "rotation", long), "a turn that is not unit length")
    read_refused(put("spine1", "rotation", flip), "a negative dot product")
    read_refused(put("shin-l", "rotation", bend), "a knee bent backwards")
    read_refused(put("thigh-l", "rotation", open_loop), "a loop that does not close")

    def clock(change):
        def apply(doc, binary):
            index = sampler_of(doc, "spine1")["input"]
            array = values(doc, binary, index)
            change(array)
            overwrite(doc, binary, index, array)
        return apply

    read_refused(clock(lambda t: t.__setitem__(2, 0.2)), "an uneven grid")
    read_refused(clock(lambda t: t.__setitem__(4, np.nan)), "NaN time")
    read_refused(clock(lambda t: t.__imul__(10)), "a clip of 5 s")


def case_read_refuses_facts():
    def meta(change):
        return lambda doc, binary: change(doc["animations"][0]["extras"]["dreamClip"])

    read_refused(meta(lambda m: m.pop("speed")), "a gait without speed")
    read_refused(meta(lambda m: m.pop("contacts")), "a gait without contacts")
    read_refused(meta(lambda m: m.__setitem__("tempo", 1)), "an unknown field")
    read_refused(meta(lambda m: m.__setitem__("kind", "bounce")), "an unknown kind")
    read_refused(meta(lambda m: m.pop("marks")), "a root track without marks", clip=skill())
    read_refused(meta(lambda m: m.pop("marks")), "a root turn without marks", clip=skill(root=None))


# cases: the shipped enemies ----------------------------------------------------------------------

def world_matrices(doc):
    """Every node's matrix as the glTF rules place it, column vectors, and each node's parent."""
    nodes = doc["nodes"]
    parent = {c: i for i, n in enumerate(nodes) for c in n.get("children", [])}
    done = {}

    def local(node):
        if "matrix" in node:
            return np.array(node["matrix"], dtype=float).reshape(4, 4).T
        x, y, z, w = np.array(node.get("rotation", [0, 0, 0, 1]), dtype=float)
        x, y, z, w = np.array([x, y, z, w]) / math.sqrt(x * x + y * y + z * z + w * w)
        out = np.eye(4)
        out[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                                [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                                [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
        out[:3, :3] *= np.array(node.get("scale", [1, 1, 1]), dtype=float)
        out[:3, 3] = node.get("translation", [0, 0, 0])
        return out

    def world(i):
        if i not in done:
            done[i] = world(parent[i]) @ local(nodes[i]) if i in parent else local(nodes[i])
        return done[i]

    return [world(i) for i in range(len(nodes))], parent


def primitives_of(doc):
    return [p for n in doc["nodes"] if "mesh" in n for p in doc["meshes"][n["mesh"]]["primitives"]]


def check_enemy(name):
    data = (ENEMIES / f"{name}.glb").read_bytes()
    model = enemies_module().read_enemy(data)
    doc, binary = unpack(data)
    worlds, parent = world_matrices(doc)
    node_names = [n.get("name") for n in doc["nodes"]]
    skin = doc["skins"][0]
    wanted = set()
    for j in skin["joints"]:
        while j is not None:
            wanted.add(j)
            j = parent.get(j)
    assert sorted(model.joints) == sorted(node_names[i] for i in wanted), f"joints {model.joints}"
    number = {n: i for i, n in enumerate(model.joints)}
    for i in wanted:
        above = model.parents[number[node_names[i]]]
        assert above == (number[node_names[parent[i]]] if i in parent else -1), f"parent of {node_names[i]}"
        assert above < number[node_names[i]], "a child before its parent"
        np.testing.assert_allclose(model.rest[number[node_names[i]]], worlds[i], atol=1e-6, rtol=1e-6,
                                   err_msg=f"rest of {node_names[i]}")
    ibm = values(doc, binary, skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
    for k, j in enumerate(skin["joints"]):
        np.testing.assert_allclose(model.inverse_bind[number[node_names[j]]], ibm[k], atol=1e-6, rtol=1e-6)

    primitives = primitives_of(doc)
    mesh = model.mesh
    placed, colours, spans, first, base = [], [], [], 0, 0
    for p in primitives:
        position = values(doc, binary, p["attributes"]["POSITION"]).astype(float)
        joints = values(doc, binary, p["attributes"]["JOINTS_0"]).astype(int)
        weights = values(doc, binary, p["attributes"]["WEIGHTS_0"]).astype(float)
        weights /= weights.sum(axis=1, keepdims=True)
        matrices = np.stack([worlds[j] @ ibm[k] for k, j in enumerate(skin["joints"])])
        homogeneous = np.c_[position, np.ones(len(position))]
        placed.append(np.einsum("vk,vkab,vb->va", weights, matrices[joints], homogeneous)[:, :3])
        faces = values(doc, binary, p["indices"]).astype(np.int64).reshape(-1, 3)
        assert np.array_equal(mesh.faces[first:first + len(faces)], faces + base), "faces"
        factor = doc["materials"][p["material"]]["pbrMetallicRoughness"].get("baseColorFactor", [1, 1, 1, 1])
        colours.append(np.tile(factor[:3], (len(faces), 1)))
        spans.append((first, first + len(faces)))
        first += len(faces)
        base += len(position)
    assert len(mesh.faces) == first and len(mesh.positions) == base, "not all primitives"
    assert mesh.faces.dtype == np.int64 and mesh.positions.dtype == np.float64
    assert [(a, b) for _, a, b in mesh.parts] == spans, f"parts {mesh.parts}"
    assert len({n for n, _, _ in mesh.parts}) == len(spans), "parts share a name"
    np.testing.assert_allclose(model.colour, np.concatenate(colours), atol=1e-9, rtol=0)
    assert mesh.normals.shape == mesh.positions.shape and mesh.uvs.shape == (base, 2)
    np.testing.assert_allclose(mesh.weights.weights.sum(axis=1), 1, atol=1e-9)
    assert mesh.weights.joints.shape == (base, 4) and mesh.weights.weights.min() >= 0

    matrices = model.rest @ model.inverse_bind
    homogeneous = np.c_[mesh.positions, np.ones(len(mesh.positions))]
    skinned = np.einsum("vk,vkab,vb->va", mesh.weights.weights, matrices[mesh.weights.joints], homogeneous)[:, :3]
    np.testing.assert_allclose(skinned, np.concatenate(placed), atol=2e-5, rtol=0, err_msg="rest pose")

    animations = doc["animations"]
    assert sorted(model.clips) == sorted(a["name"] for a in animations), f"clips {sorted(model.clips)}"
    for animation in animations:
        times, turns, positions = model.clips[animation["name"]]
        seen = {"rotation": set(), "translation": set()}
        for channel in animation["channels"]:
            sampler = animation["samplers"][channel["sampler"]]
            joint = node_names[channel["target"]["node"]]
            path = channel["target"]["path"]
            seen[path].add(joint)
            table = turns if path == "rotation" else positions
            np.testing.assert_allclose(table[joint], values(doc, binary, sampler["output"]), atol=1e-7, rtol=0)
            assert np.array_equal(times, values(doc, binary, sampler["input"])), "times"
        assert set(turns) == seen["rotation"] and set(positions) == seen["translation"], animation["name"]
    return model, doc, binary


def case_enemy_wolf():
    model, doc, _ = check_enemy("wolf")
    assert model.texture is None and len(model.mesh.parts) == 5
    assert "Walk" in model.clips and "AnimalArmature|Walk" in model.clips, "double clip names"
    assert "RootNode" in model.joints and "AnimalArmature" in model.joints, "nodes above the skin's joints"
    armature = model.joints.index("AnimalArmature")
    np.testing.assert_allclose(np.linalg.norm(model.rest[armature, :3, :3], axis=0), 100, rtol=1e-5)
    matrices = model.rest @ model.inverse_bind
    homogeneous = np.c_[model.mesh.positions, np.ones(len(model.mesh.positions))]
    skinned = np.einsum("vk,vkab,vb->va", model.mesh.weights.weights, matrices[model.mesh.weights.joints],
                        homogeneous)[:, :3]
    height = np.ptp(skinned[:, 1])
    assert 2 < height < 5, f"the wolf stands {height} high"


def check_textured(name):
    model, doc, binary = check_enemy(name)
    view = doc["bufferViews"][doc["images"][0]["bufferView"]]
    png = bytes(binary[view.get("byteOffset", 0):view.get("byteOffset", 0) + view["byteLength"]])
    want = np.asarray(Image.open(io.BytesIO(png)).convert("RGB"))
    assert model.texture is not None and model.texture.dtype == np.uint8
    assert np.array_equal(model.texture, want), "texture"


def case_enemy_hound():
    check_textured("hound")


def case_enemy_skeleton():
    check_textured("skeleton")


def enemy_refused(name, change, what):
    doc, binary = unpack((ENEMIES / f"{name}.glb").read_bytes())
    change(doc, binary)
    data = pack(doc, binary)
    module = enemies_module()
    refused(lambda: module.read_enemy(data), what)


def case_enemy_refuses_tracks():
    def sampler(doc):
        return doc["animations"][0]["samplers"][0]

    def scale(doc, binary):
        doc["animations"][0]["channels"][0]["target"]["path"] = "scale"

    def morph(doc, binary):
        doc["animations"][0]["channels"][0]["target"]["path"] = "weights"

    enemy_refused("hound", scale, "a track of scale")
    enemy_refused("hound", morph, "a track of morph weights")
    for kind in ("STEP", "CUBICSPLINE"):
        enemy_refused("hound", lambda d, b: sampler(d).__setitem__("interpolation", kind), kind)

    def other_time(doc, binary):
        index = sampler(doc)["input"]
        times = values(doc, binary, index)
        times[-1] += 0.01
        overwrite(doc, binary, index, times)

    enemy_refused("skeleton", other_time, "tracks of one clip with different times")

    def one_key_less(doc, binary):
        s = sampler(doc)
        s["input"] = add_accessor(doc, binary, values(doc, binary, s["input"])[:-1], "SCALAR")
        kind = doc["accessors"][s["output"]]["type"]
        s["output"] = add_accessor(doc, binary, values(doc, binary, s["output"])[:-1], kind)

    enemy_refused("skeleton", one_key_less, "tracks of one clip with different key counts")
    enemy_refused("hound", lambda d, b: d["animations"][1].__setitem__("name", d["animations"][0]["name"]),
                  "two clips of one name")
    enemy_refused("hound", lambda d, b: d["animations"][0]["channels"][0]["target"].__setitem__("node", 22),
                  "a track of a node outside the skeleton")


def case_enemy_refuses_files():
    module = enemies_module()
    data = (ENEMIES / "skeleton.glb").read_bytes()
    step = len(data) // (400 if FULL else 25)
    for length in [*range(0, len(data), step), len(data) - 1]:
        refused(lambda: module.read_enemy(data[:length]), f"cut at {length}")
    for what, foreign in (("text", b"hello, not a model"), ("an empty object", pack({}, b"")),
                          ("a clip", writes(gait()))):
        refused(lambda: module.read_enemy(foreign), what)
    enemy_refused("hound", lambda d, b: d.pop("skins"), "no skin")
    enemy_refused("hound", lambda d, b: d["skins"][0]["joints"].__setitem__(0, 99), "a joint out of range")
    enemy_refused("hound", lambda d, b: d["meshes"][0]["primitives"][0]["attributes"].pop("WEIGHTS_0"),
                  "no weights")
    enemy_refused("hound", lambda d, b: d["meshes"][0]["primitives"][0].__setitem__("mode", 1), "lines")

    def index_past_end(doc, binary):
        index = doc["meshes"][0]["primitives"][0]["indices"]
        indices = values(doc, binary, index)
        indices[0] = np.iinfo(indices.dtype).max
        overwrite(doc, binary, index, indices)

    enemy_refused("hound", index_past_end, "an index past the end")

    def joint_past_end(doc, binary):
        index = doc["meshes"][0]["primitives"][0]["attributes"]["JOINTS_0"]
        joints = values(doc, binary, index)
        joints[0, 0] = 40
        overwrite(doc, binary, index, joints)

    enemy_refused("hound", joint_past_end, "a joint index outside the skin")


def case_enemy_refuses_values():
    def node(key, value):
        return lambda doc, binary: doc["nodes"][1].__setitem__(key, value)

    enemy_refused("hound", node("translation", [float("nan"), 0, 0]), "a node at NaN")
    enemy_refused("hound", node("rotation", [0, 0, 0, 0]), "a turn of zero length")
    enemy_refused("hound", node("scale", [float("inf"), 1, 1]), "an infinite scale")

    def point(doc, binary):
        index = doc["meshes"][0]["primitives"][0]["attributes"]["POSITION"]
        array = values(doc, binary, index)
        array[0, 0] = np.nan
        overwrite(doc, binary, index, array)

    def colours(doc, binary):
        doc["meshes"][0]["primitives"][0]["attributes"]["COLOR_0"] = 0

    def unskinned(doc, binary):
        del next(n for n in doc["nodes"] if "mesh" in n)["skin"]

    def one_texture_of_two(doc, binary):
        doc["materials"].append({})
        second = dict(doc["meshes"][0]["primitives"][0], material=len(doc["materials"]) - 1)
        doc["meshes"][0]["primitives"].append(second)

    enemy_refused("hound", point, "a point at NaN")
    enemy_refused("hound", colours, "vertex colours")
    enemy_refused("hound", unskinned, "a mesh that no skin moves")
    enemy_refused("hound", one_texture_of_two, "a textured and an untextured primitive")


# run ---------------------------------------------------------------------------------------------

CASES = {n[5:].replace("_", "-"): f for n, f in list(globals().items()) if n.startswith("case_")}


def main(argv=None):
    global FULL
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="every length, every joint")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    args = parser.parse_args(argv)
    FULL = args.full
    chosen = {n: f for n, f in CASES.items() if args.only is None or fnmatch.fnmatch(n, args.only)}
    if not chosen:
        print(f"no case matches {args.only!r}; cases: {', '.join(CASES)}")
        return 2
    problems = 0
    for name, case in chosen.items():
        try:
            case()
        except Exception as error:
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {' '.join(str(error).split())[:300]}")
    print(f"artkit clips: {problems} problems in {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
