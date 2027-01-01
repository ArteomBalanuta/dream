"""The broken assets and their siblings: made-up items by ActorAssetFormat, padded and altered GLBs, clips whose
keys are changed, and the lines added to a copy's generators so that they build what was made absurd."""
from __future__ import annotations

import hashlib
import io
import json
import math
import struct

import numpy as np
from PIL import Image

FLOAT, USHORT = 5126, 5123
SIZES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


# container -----------------------------------------------------------------------------------

def read_glb(data: bytes) -> tuple[dict, bytes]:
    magic, _, _ = struct.unpack_from("<4sII", data, 0)
    assert magic == b"glTF", "not a GLB"
    length, _ = struct.unpack_from("<I4s", data, 12)
    doc = json.loads(data[20:20 + length])
    at = 20 + length
    binary = data[at + 8:at + 8 + struct.unpack_from("<I", data, at)[0]] if at < len(data) else b""
    return doc, binary


def write_glb(doc: dict, binary: bytes) -> bytes:
    text = json.dumps(doc, separators=(",", ":")).encode("utf-8")
    text += b" " * (-len(text) % 4)
    binary += b"\0" * (-len(binary) % 4)
    total = 12 + 8 + len(text) + 8 + len(binary)
    return (struct.pack("<4sII", b"glTF", 2, total) + struct.pack("<I4s", len(text), b"JSON") + text
            + struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def pad_glb(data: bytes, size: int) -> bytes:
    """The same model in a file of exactly `size` bytes (a multiple of 4)."""
    assert size % 4 == 0, f"a GLB is a multiple of 4 bytes, not {size}"
    doc, binary = read_glb(data)
    extras = doc["asset"].setdefault("extras", {})
    extras["limitsPad"] = ""
    short = size - len(write_glb(doc, binary))
    assert short >= 0, f"{len(data)} bytes cannot be padded to {size}"
    extras["limitsPad"] = "x" * short
    out = write_glb(doc, binary)
    assert len(out) == size, f"padded to {len(out)} bytes, not {size}"
    return out


def values(doc: dict, binary: bytes, accessor: int) -> tuple[np.ndarray, int]:
    """A float accessor as a (count, n) array, and where it starts in the buffer."""
    a = doc["accessors"][accessor]
    view = doc["bufferViews"][a["bufferView"]]
    n = SIZES[a["type"]]
    assert a["componentType"] == FLOAT and view.get("byteStride", 4 * n) == 4 * n, "cannot rewrite these keys"
    at = view.get("byteOffset", 0) + a.get("byteOffset", 0)
    return np.frombuffer(binary, np.float32, a["count"] * n, at).reshape(a["count"], n).copy(), at


# made-up items -------------------------------------------------------------------------------

def _png(width: int, height: int, colour: tuple[int, ...]) -> bytes:
    out = io.BytesIO()
    Image.new("RGBA", (width, height), colour).save(out, "PNG")
    return out.getvalue()


def _tube(sides: int, rings: int) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """A closed capped tube along +Y with 2 * sides * rings + 2 * (sides - 2) triangles."""
    angle = np.arange(sides) * math.tau / sides
    y = np.linspace(-.1, .7, rings + 1)
    points = np.array([[.025 * math.cos(a), h, .025 * math.sin(a)] for h in y for a in angle], np.float32)
    normals = np.array([[math.cos(a), 0, math.sin(a)] for _ in y for a in angle], np.float32)
    uvs = np.array([[i / sides, k / rings] for k in range(rings + 1) for i in range(sides)], np.float32)
    faces = []
    for k in range(rings):
        for i in range(sides):
            a, b = k * sides + i, k * sides + (i + 1) % sides
            faces += [(a, a + sides, b), (b, a + sides, b + sides)]
    top = rings * sides
    for i in range(1, sides - 1):
        faces += [(0, i, i + 1), (top, top + i + 1, top + i)]
    return points, normals, uvs, np.array(faces, np.uint16)


def item_glb(kind: str, rings: int, sides: int = 24) -> tuple[bytes, int, np.ndarray]:
    """A rigid item of `kind` "held" or "drop": the file, its triangle count and its points."""
    points, normals, uvs, faces = _tube(sides, rings)
    if kind == "drop":
        points = points[:, [0, 2, 1]] * np.array([1, 1, -1], np.float32) + np.array([0, .025, .3], np.float32)
        normals = normals[:, [0, 2, 1]] * np.array([1, 1, -1], np.float32)
    binary, views, accessors = bytearray(), [], []

    def view(raw: bytes) -> int:
        binary.extend(b"\0" * (-len(binary) % 4))
        views.append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(raw)})
        binary.extend(raw)
        return len(views) - 1

    def accessor(array: np.ndarray, ctype: int, atype: str, bounds: bool = False) -> int:
        entry = {"bufferView": view(array.tobytes()), "componentType": ctype, "type": atype,
                 "count": array.size // SIZES[atype]}
        if bounds:
            entry.update(min=array.min(0).tolist(), max=array.max(0).tolist())
        accessors.append(entry)
        return len(accessors) - 1

    primitive = {"attributes": {"POSITION": accessor(points, FLOAT, "VEC3", True),
                                "NORMAL": accessor(normals, FLOAT, "VEC3"),
                                "TEXCOORD_0": accessor(uvs, FLOAT, "VEC2")},
                 "indices": accessor(faces.reshape(-1), USHORT, "SCALAR"), "mode": 4, "material": 0}
    images = [{"bufferView": view(_png(128, 128, (70, 70, 80, 255))), "mimeType": "image/png"},
              {"bufferView": view(_png(128, 64, (255, 140, 200, 0))), "mimeType": "image/png"}]
    doc = {
        "asset": {"version": "2.0", "extras": {"dreamActor": {"version": 1, "kind": kind, "rig": 1}}},
        "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"name": "item", "mesh": 0}],
        "meshes": [{"primitives": [primitive]}],
        "materials": [{"pbrMetallicRoughness": {"baseColorTexture": {"index": 0},
                                                "metallicRoughnessTexture": {"index": 1}},
                       "occlusionTexture": {"index": 1}}],
        "textures": [{"source": 0}, {"source": 1}], "images": images,
        "accessors": accessors, "bufferViews": views, "buffers": [{"byteLength": len(binary)}],
    }
    return write_glb(doc, bytes(binary)), len(faces), points


ITEM = "held.weapon.zz-limits-probe"
ITEMS_AT = "dream/animations/equipment"


def item_files(model_rings: int = 20, drop_rings: int = 12, drop_bytes: int | None = None) -> dict[str, bytes]:
    """A made-up one-hand blade: model, drop and manifest, the manifest telling the truth about both files."""
    model, triangles, points = item_glb("held", model_rings)
    drop, drop_triangles, lying = item_glb("drop", drop_rings)
    if drop_bytes:
        drop = pad_glb(drop, drop_bytes)
    manifest = {
        "schema": "dream.equipment/1", "id": ITEM, "slot": "MainHand", "set": None, "tier": "Common",
        "design": hashlib.sha256(ITEM.encode()).hexdigest(),
        "model": {"bytes": len(model), "triangles": triangles, "vertices": len(points), "plates": 0, "draws": 1,
                  "texturePixels": 128, "min": [float(v) for v in points.min(0)],
                  "max": [float(v) for v in points.max(0)]},
        "hides": [],
        "held": {"grip": "Hand", "kind": "one-hand-blade", "ranged": False, "lengthMetres": .57, "socket": "grip",
                 "gripRadius": .025, "secondHand": None, "flame": None},
        "drop": {"bytes": len(drop), "triangles": drop_triangles,
                 "radius": float(np.hypot(lying[:, 0], lying[:, 2]).max()), "height": float(lying[:, 1].max()),
                 "from": "design"},
        "icon": {"yaw": 0, "pitch": 0, "roll": 0, "omit": []},
    }
    return {f"{ITEMS_AT}/{ITEM}.glb": model, f"{ITEMS_AT}/{ITEM}.drop.glb": drop,
            f"{ITEMS_AT}/{ITEM}.json": (json.dumps(manifest, indent=2, sort_keys=True) + "\n").encode()}


def split_primitives(data: bytes, parts: int) -> bytes:
    """The same triangles drawn as `parts` primitives, each with a material of its own."""
    doc, binary = read_glb(data)
    mesh = next(m for m in doc["meshes"] if m["primitives"])
    first = mesh["primitives"][0]
    source = doc["accessors"][first["indices"]]
    width = {5121: 1, 5123: 2, 5125: 4}[source["componentType"]]
    each = source["count"] // parts // 3 * 3
    assert each >= 3, f"{source['count']} indices cannot be split into {parts} primitives"
    primitives = []
    for part in range(parts):
        count = each if part < parts - 1 else source["count"] - each * (parts - 1)
        doc["accessors"].append(dict(source, count=count, byteOffset=source.get("byteOffset", 0) + part * each * width))
        doc["materials"].append(dict(doc["materials"][first.get("material", 0)]))
        primitives.append(dict(first, indices=len(doc["accessors"]) - 1, material=len(doc["materials"]) - 1))
    mesh["primitives"] = primitives + mesh["primitives"][1:]
    return write_glb(doc, binary)


# clips ---------------------------------------------------------------------------------------

def multiply(a, b) -> np.ndarray:
    """Quaternions, xyzw: b first, then a. Either may be a (K, 4) array."""
    ax, ay, az, aw = np.moveaxis(np.asarray(a, np.float64), -1, 0)
    bx, by, bz, bw = np.moveaxis(np.asarray(b, np.float64), -1, 0)
    return np.stack((aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                     aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz), -1)


def about(axis: int, degrees: float) -> np.ndarray:
    q = np.zeros(4)
    q[axis], q[3] = math.sin(math.radians(degrees) / 2), math.cos(math.radians(degrees) / 2)
    return q


def channel(data: bytes, joint: str, path: str) -> int | None:
    """The accessor of the keys of one track, or None when the clip has none."""
    doc, _ = read_glb(data)
    names = [n.get("name") for n in doc["nodes"]]
    for animation in doc.get("animations", []):
        for c in animation["channels"]:
            if c["target"]["path"] == path and names[c["target"]["node"]] == joint:
                return animation["samplers"][c["sampler"]]["output"]
    return None


def edit_keys(data: bytes, joint: str, path: str, edit) -> bytes:
    """The clip with `edit(keys) -> keys` applied to one track; the file changes nowhere else."""
    accessor = channel(data, joint, path)
    assert accessor is not None, f"the clip keys no {path} of {joint}"
    doc, binary = read_glb(data)
    keys, at = values(doc, binary, accessor)
    raw = np.asarray(edit(keys), np.float32).tobytes()
    return write_glb(doc, binary[:at] + raw + binary[at + len(raw):])


def turned(data: bytes, joint: str, axis: int, degrees: float, key: int | None = None) -> bytes:
    """One joint turned further on every key, or on one key only."""
    def edit(keys):
        out = keys.astype(np.float64)
        rows = slice(None) if key is None else key
        out[rows] = multiply(out[rows], about(axis, degrees))
        return out

    return edit_keys(data, joint, "rotation", edit)


def raised(data: bytes, joint: str, up: float) -> bytes:
    return edit_keys(data, joint, "translation", lambda keys: keys + np.array([0, up, 0], np.float32))


# lines added to the generators of a copy ----------------------------------------------------

# The generators rebuild a shipped file byte for byte, so the file they are about to make is known by its hash.
PAD_HOOK = """

import base64 as _b64, hashlib as _hl, os as _os
_limits_build = build_glb


def build_glb(*args, **kwargs):
    data = _limits_build(*args, **kwargs)
    stored = _os.environ.get("LIMITS_PAD")
    if not stored:
        return data
    size = json.loads(stored).get(_hl.sha1(data).hexdigest())
    if size is None:
        return data
    doc = json.loads(data[20:20 + struct.unpack_from("<I", data, 12)[0]])
    rest = data[20 + struct.unpack_from("<I", data, 12)[0]:]
    extras = doc["asset"].setdefault("extras", {})

    def whole():
        text = _pad(json.dumps(doc, separators=(",", ":")).encode("utf-8"), b" ")
        return struct.pack("<4sII", b"glTF", 2, 20 + len(text) + len(rest)) + struct.pack("<I4s", len(text), b"JSON") + text + rest

    extras["limitsPad"] = ""
    extras["limitsPad"] = "x" * (size - len(whole()))
    with open(_os.environ["LIMITS_MARK"], "a") as mark:
        mark.write("pad\\n")
    return whole()
"""

# LIMITS_DROP is "stem:what:amount": the drop `stem` is built with `amount` times the triangles, or with that share of
# its green and blue-to-red balance taken away (a saturated, forbidden hue), its light and detail kept.
DROP_HOOK = """

import dataclasses as _dc, os as _os
_limits_asset = build_ground_asset


def build_ground_asset(family, stem, spec):
    asset = _limits_asset(family, stem, spec)
    wanted = _os.environ.get("LIMITS_DROP", "").split(":")
    if wanted[0] != stem:
        return asset
    what, amount = wanted[1], float(wanted[2])
    first = asset["primitives"][0]
    if what == "tris":
        asset["primitives"][0] = _dc.replace(first, indices=np.concatenate([first.indices] * int(amount)))
    else:
        atlas = asset["atlas"].copy()
        value = atlas[..., :3].max(axis=-1)
        atlas[..., 0] = atlas[..., 0] + (value - atlas[..., 0]) * amount
        atlas[..., 1] = atlas[..., 1] * (1 - amount)
        atlas[..., 2] = atlas[..., 2] + (value - atlas[..., 2]) * amount
        asset["atlas"] = atlas
    with open(_os.environ["LIMITS_MARK"], "a") as mark:
        mark.write(what + "\\n")
    return asset
"""
