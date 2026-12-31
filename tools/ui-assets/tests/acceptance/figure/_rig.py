"""Reads shipped actor files and item manifests for the acceptance tests of the rig unit.

It has its own GLB reader, so that the files are not judged by the code that wrote them.
"""
import json
import re
import struct
import tempfile
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[5]
CONTRACTS = ROOT / "tools" / "ui-assets" / "contracts"
ANIMATIONS = ROOT / "dream" / "animations"
EQUIPMENT = ANIMATIONS / "equipment"

MAX_LINES = 20
# glTF componentType -> numpy type; a normalized uint8 is the contract's "unorm8".
COMPONENTS = {5121: np.dtype("<u1"), 5123: np.dtype("<u2"), 5125: np.dtype("<u4"), 5126: np.dtype("<f4")}
WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
ITEM_ID = re.compile(r"^(worn\.(head|body|hands|legs|feet|back|companion)|held\.(weapon|shield|tool|gear))\.[a-z0-9-]+$")


def contract(name: str) -> dict:
    return json.loads((CONTRACTS / f"{name}.json").read_text(encoding="utf-8"))


def refuse(requirement: str, problems: list) -> None:
    """Fails with every problem of the requirement at once, at most MAX_LINES lines."""
    assert not problems, f"{requirement}: {len(problems)} problem(s)\n" + "\n".join(problems[:MAX_LINES])


def read_glb(data: bytes) -> tuple:
    """(document, binary chunk). ValueError when the container is not a whole GLB of version 2."""
    if len(data) < 20 or data[:4] != b"glTF" or struct.unpack_from("<II", data, 4) != (2, len(data)):
        raise ValueError("not a whole GLB of version 2")
    chunks, at = [], 12
    while at + 8 <= len(data):
        length, kind = struct.unpack_from("<I4s", data, at)
        if at + 8 + length > len(data):
            raise ValueError("a chunk ends beyond the file")
        chunks.append((kind, data[at + 8:at + 8 + length]))
        at += 8 + length
    if not chunks or chunks[0][0] != b"JSON":
        raise ValueError("no JSON chunk")
    binary = chunks[1][1] if len(chunks) > 1 and chunks[1][0] == b"BIN\0" else b""
    return json.loads(chunks[0][1]), binary


def marker_of(document: dict):
    """The object at asset.extras.dreamActor, or None."""
    return (document.get("asset", {}).get("extras") or {}).get("dreamActor")


def accessor(document: dict, binary: bytes, index: int) -> np.ndarray:
    """(count, width) values of an accessor, as stored."""
    entry = document["accessors"][index]
    view = document["bufferViews"][entry["bufferView"]]
    kind, width, count = COMPONENTS[entry["componentType"]], WIDTHS[entry["type"]], entry["count"]
    start = view.get("byteOffset", 0) + entry.get("byteOffset", 0)
    size = kind.itemsize * width
    stride = view.get("byteStride") or size
    if count and start + stride * (count - 1) + size > len(binary):
        raise ValueError(f"accessor {index} ends beyond the binary chunk")
    raw = np.frombuffer(binary, np.uint8)
    at = start + stride * np.arange(count)[:, None] + np.arange(size)[None, :]
    return raw[at].reshape(-1).view(kind).reshape(count, width)


def png_size(document: dict, binary: bytes, image: int) -> tuple:
    view = document["bufferViews"][document["images"][image]["bufferView"]]
    start = view.get("byteOffset", 0)
    head = binary[start:start + 24]
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG")
    return struct.unpack(">II", head[16:24])


def asset_problems(data: bytes, fmt: dict, rig_names: list, rig_version: int) -> list:
    """What breaks the container, attributes, joint names or limits of actor_asset.json in one marked file."""
    try:
        return _asset_problems(data, fmt, rig_names, rig_version)
    except (KeyError, IndexError, TypeError, ValueError, struct.error) as why:
        return [f"unreadable: {type(why).__name__}: {why}"]


def _asset_problems(data: bytes, fmt: dict, rig_names: list, rig_version: int) -> list:
    document, binary = read_glb(data)
    limits, container, out = fmt["limits"], fmt["container"], []
    marker = marker_of(document) or {}
    for field in fmt["marker"]["fields"]:
        if field not in marker:
            out.append(f"marker has no '{field}'")
    if marker.get("version") != fmt["version"]:
        out.append(f"marker version {marker.get('version')}, expected {fmt['version']}")
    if marker.get("rig") != rig_version:
        out.append(f"marker rig {marker.get('rig')}, expected {rig_version}")
    kind = fmt["kinds"].get(marker.get("kind"))
    if kind is None:
        return out + [f"unknown kind {marker.get('kind')!r}"]

    for name in ("buffers", "scenes", "animations", "cameras"):
        if len(document.get(name, [])) != container[name]:
            out.append(f"{len(document.get(name, []))} {name}, expected {container[name]}")
    lights = document.get("extensions", {}).get("KHR_lights_punctual", {}).get("lights", [])
    if len(lights) != container["lights"]:
        out.append(f"{len(lights)} lights, expected {container['lights']}")
    if len(document.get("extensionsRequired", [])) != container["requiredExtensions"]:
        out.append(f"required extensions {document['extensionsRequired']}")
    for material in document.get("materials", []):
        if material.get("alphaMode", "OPAQUE") != container["alphaMode"]:
            out.append(f"alpha mode {material['alphaMode']}")
        if material.get("doubleSided", False) != container["doubleSided"]:
            out.append("a double-sided material")

    nodes = document.get("nodes", [])
    meshed = [node for node in nodes if "mesh" in node]
    if len(meshed) != kind["meshNodes"]:
        return out + [f"{len(meshed)} mesh nodes, expected {kind['meshNodes']}"]
    node = meshed[0]
    identity = {"translation": [0, 0, 0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1],
                "matrix": [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]}
    if kind["identityTransform"] and any(not np.allclose(node[key], value) for key, value in identity.items()
                                         if key in node):
        out.append("the mesh node is moved, turned or scaled")

    skins, joints = document.get("skins", []), 0
    if kind["skin"] != ("skin" in node) or len(skins) != int(kind["skin"]):
        out.append(f"kind {marker['kind']}: {'needs one skin' if kind['skin'] else 'must have no skin'}")
    if "skin" in node:
        names = [nodes[index].get("name") for index in skins[node["skin"]]["joints"]]
        joints = len(names)
        unknown = [name for name in names if name not in rig_names]
        if unknown:
            out.append(f"joints the rig does not have: {unknown[:5]}")
        if len(set(names)) != joints:
            out.append("a joint is listed twice in the skin")
        if joints > limits["joints"]:
            out.append(f"{joints} joints, limit {limits['joints']}")

    primitives = document["meshes"][node["mesh"]]["primitives"]
    if not 1 <= len(primitives) <= kind["maxPrimitives"]:
        out.append(f"{len(primitives)} primitives, limit {kind['maxPrimitives']}")
    vertices = triangles = 0
    for primitive in primitives:
        count, problems, indices = _primitive_problems(document, binary, primitive, fmt, kind["skin"], joints)
        out += problems
        vertices += count
        triangles += indices // 3

    used = {"glow": set(), "other": set()}
    for material in document.get("materials", []):
        pbr = material.get("pbrMetallicRoughness", {})
        for group, ref in (("other", pbr.get("baseColorTexture")), ("other", pbr.get("metallicRoughnessTexture")),
                           ("other", material.get("occlusionTexture")), ("other", material.get("normalTexture")),
                           ("glow", material.get("emissiveTexture"))):
            if ref is not None:
                used[group].add(document["textures"][ref["index"]]["source"])
    longest = max((max(png_size(document, binary, image)) for image in range(len(document.get("images", [])))),
                  default=0)
    for what, measured, limit in (("bytes", len(data), limits["fileBytes"]), ("vertices", vertices, limits["vertices"]),
                                  ("triangles", triangles, limits["triangles"]),
                                  ("texture pixels", longest, limits["texturePixels"]),
                                  ("textures", len(used["other"]), limits["textures"]),
                                  ("glow maps", len(used["glow"]), limits["glowMaps"])):
        if measured > limit:
            out.append(f"{measured} {what}, limit {limit}")
    return out


def _primitive_problems(document, binary, primitive, fmt, skinned, joints) -> tuple:
    """(vertices, problems, indices) of one primitive."""
    out, attributes = [], dict(primitive.get("attributes", {}))
    if primitive.get("mode", 4) != 4:
        out.append(f"mode {primitive['mode']}, expected {fmt['container']['mode']}")
    for name in fmt["container"]["forbiddenAttributes"]:
        if name in attributes:
            out.append(f"forbidden attribute {name}")
    if "indices" in primitive:
        attributes["indices"] = primitive["indices"]
    values = {}
    for name, rule in fmt["attributes"].items():
        wanted = skinned or not rule["skinnedOnly"]
        if (name in attributes) != wanted:
            out.append(f"{'no' if wanted else 'unwanted'} {name}")
            continue
        if not wanted:
            continue
        entry = document["accessors"][attributes[name]]
        stored = {5121: "uint8", 5123: "uint16", 5125: "uint32", 5126: "float"}.get(entry["componentType"], "?")
        if stored == "uint8" and entry.get("normalized", False):
            stored = "unorm8"
        if entry["type"] != rule["type"] or stored not in rule["componentTypes"]:
            out.append(f"{name} is {entry['type']} of {stored}, expected {rule['type']} of {rule['componentTypes']}")
            continue
        values[name] = accessor(document, binary, attributes[name])
        if values[name].dtype.kind == "f" and not np.isfinite(values[name]).all():
            out.append(f"{name} has a value that is not finite")

    vertices = len(values.get("POSITION", ()))
    for name, array in values.items():
        if name != "indices" and len(array) != vertices:
            out.append(f"{name} has {len(array)} entries for {vertices} vertices")
    indices = values.get("indices", np.zeros((0, 1), np.uint16))
    if len(indices) % 3 or (indices.size and indices.max() >= vertices):
        out.append("indices are not whole triangles of the vertices")
    if "WEIGHTS_0" in values:
        weights = values["WEIGHTS_0"].astype(np.float64)
        if values["WEIGHTS_0"].dtype.kind == "u":
            weights = weights / 255.0
        off = np.abs(weights.sum(axis=1) - 1.0) > fmt["weightSumTolerance"]
        if off.any() or (weights < 0).any():
            out.append(f"weights of {int(off.sum())} vertices do not sum to 1")
    if "JOINTS_0" in values and values["JOINTS_0"].size and values["JOINTS_0"].max() >= joints:
        out.append(f"JOINTS_0 names joint {int(values['JOINTS_0'].max())} of a skin with {joints}")
    return vertices, out, len(indices)


def manifest_problems(folder: Path) -> list:
    """Every item file of the folder against "one manifest for each item": <id>.json beside <id>.glb."""
    out = []
    manifests = {path.stem: path for path in sorted(folder.glob("*.json"))}
    models = {path.stem for path in folder.glob("*.glb") if not path.name.endswith(".drop.glb")}
    for stem, path in manifests.items():
        try:
            document = json.loads(path.read_text(encoding="utf-8"))
        except ValueError as why:
            out.append(f"{path.name}: not JSON: {why}")
            continue
        if not isinstance(document, dict) or document.get("id") != stem or not ITEM_ID.match(stem):
            found = document.get("id") if isinstance(document, dict) else type(document).__name__
            out.append(f"{path.name}: its id is {found!r}, expected the item id of the file name")
        others = sorted(_item_ids(document) - {stem})
        if others:
            out.append(f"{path.name}: lists other items too: {others[:3]}")
    out += [f"{stem}.glb has no {stem}.json" for stem in sorted(models - manifests.keys())]
    out += [f"{stem}.json has no {stem}.glb" for stem in sorted(manifests.keys() - models)]
    return out


def _item_ids(value) -> set:
    """Every string, key or value, that is an item id."""
    if isinstance(value, str):
        return {value} if ITEM_ID.match(value) else set()
    if isinstance(value, dict):
        value = [*value.keys(), *value.values()]
    return set().union(*map(_item_ids, value)) if isinstance(value, list) else set()


def _made_up_glb(*, joint: str = "hand-l", tangent: bool = False, weight: float = 1.0) -> bytes:
    """One skinned triangle marked as worn, with no image."""
    blob, views, accessors = bytearray(), [], []

    def add(array, kind, component) -> int:
        while len(blob) % 4:
            blob.append(0)
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": array.nbytes})
        blob.extend(array.tobytes())
        accessors.append({"bufferView": len(views) - 1, "componentType": component, "count": len(array), "type": kind})
        return len(accessors) - 1

    attributes = {
        "POSITION": add(np.eye(3, dtype="<f4"), "VEC3", 5126),
        "NORMAL": add(np.eye(3, dtype="<f4"), "VEC3", 5126),
        "TEXCOORD_0": add(np.zeros((3, 2), "<f4"), "VEC2", 5126),
        "JOINTS_0": add(np.zeros((3, 4), "<u1"), "VEC4", 5121),
        "WEIGHTS_0": add(np.array([[weight, 0, 0, 0]] * 3, "<f4"), "VEC4", 5126),
    }
    if tangent:
        attributes["TANGENT"] = add(np.zeros((3, 4), "<f4"), "VEC4", 5126)
    indices = add(np.arange(3, dtype="<u2"), "SCALAR", 5123)
    document = {
        "asset": {"version": "2.0", "extras": {"dreamActor": {"version": 1, "kind": "worn", "rig": 1}}},
        "buffers": [{"byteLength": len(blob)}], "bufferViews": views, "accessors": accessors,
        "scenes": [{"nodes": [0, 1]}], "nodes": [{"mesh": 0, "skin": 0}, {"name": joint}],
        "skins": [{"joints": [1]}], "meshes": [{"primitives": [{"attributes": attributes, "indices": indices}]}],
    }
    text = json.dumps(document).encode()
    text += b" " * (-len(text) % 4)
    blob += b"\0" * (-len(blob) % 4)
    body = struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob)
    return struct.pack("<4sII", b"glTF", 2, 12 + len(body)) + body


def self_check() -> None:
    """Each measure accepts a good made-up shape and refuses a bad one."""
    fmt, names = contract("actor_asset"), ["hand-l"]
    good = asset_problems(_made_up_glb(), fmt, names, 1)
    assert good == [], f"the good made-up file is refused: {good}"
    for bad, word in ((_made_up_glb(joint="tail"), "rig does not have"), (_made_up_glb(tangent=True), "TANGENT"),
                      (_made_up_glb(weight=0.5), "sum to 1"), (_made_up_glb()[:-4], "unreadable")):
        found = asset_problems(bad, fmt, names, 1)
        assert any(word in line for line in found), f"'{word}' is not refused: {found}"

    one, two = "held.weapon.made-up", "held.shield.made-up"
    with tempfile.TemporaryDirectory() as temporary:
        folder = Path(temporary)
        for item in (one, two):
            (folder / f"{item}.json").write_text(json.dumps({"id": item}), encoding="utf-8")
            (folder / f"{item}.glb").write_bytes(b"")
        (folder / f"{one}.drop.glb").write_bytes(b"")
        assert manifest_problems(folder) == [], f"two good items are refused: {manifest_problems(folder)}"
        (folder / f"{one}.json").write_text(json.dumps({"id": one, "also": {"id": two}}), encoding="utf-8")
        (folder / f"{two}.json").rename(folder / "items.json")
        found = manifest_problems(folder)
        for word in ("lists other items", "expected the item id", "has no"):
            assert any(word in line for line in found), f"'{word}' is not refused: {found}"
