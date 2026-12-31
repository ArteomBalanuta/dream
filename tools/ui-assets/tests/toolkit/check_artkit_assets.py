"""Proves the writers and the reader of item and body files, and the optional fields of gltfwrite.

The parts of the library that this module calls and that may not exist yet (the rig, the contract data, the GLB parser
and the PNG reader) are replaced by small ones only while they are missing.
Usage: python check_artkit_assets.py [--full] [--only PATTERN]
"""
from __future__ import annotations

import argparse
import contextlib
import copy
import fnmatch
import hashlib
import importlib
import io
import json
import struct
import sys
from pathlib import Path
from typing import NamedTuple

TOOLS = Path(__file__).resolve().parents[2]
sys.path[0] = str(TOOLS)

import numpy as np  # noqa: E402
from PIL import Image  # noqa: E402

import artkit  # noqa: E402
import gltfwrite as G  # noqa: E402
from contracts import artkit as kit  # noqa: E402

GATE = "quick"

# The bytes the writer gave for the two made-up files before it gained its optional fields.
OLD_SKINNED = "8e000fd4e1f3d7b0f6f0d06decbf43fa525a02a4a821252bcd31ebe5c7dadf60"
OLD_RIGID = "4b5206d2c18152e6235622be2281065965a7f3536f08c24e6fc503f8f8041cb0"

full = False


# stand-ins -----------------------------------------------------------------------------------

def read_contract(name):
    return json.loads((TOOLS / "contracts" / f"{name}.json").read_text(encoding="utf-8"))


def fake_rig():
    data = read_contract("human_rig")
    names = tuple(j["name"] for j in data["joints"])
    rest = np.tile(np.eye(4), (len(names), 1, 1))
    rest[:, :3, 3] = [j["at"] for j in data["joints"]]
    parents = tuple(-1 if j["parent"] is None else names.index(j["parent"]) for j in data["joints"])
    return kit.Rig(names, parents, rest, {}, {}, (), tuple(data["regions"]), data["height"], data["version"])


class Glb(NamedTuple):
    doc: dict
    arrays: tuple
    images: tuple


def fake_parse(data):
    types = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
    sizes = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
    try:
        magic, version, total, length, kind = struct.unpack_from("<4sIII4s", data)
        start = 28 + length
        if (magic, version, total, kind) != (b"glTF", 2, len(data), b"JSON"):
            raise ValueError("not a GLB")
        doc = json.loads(data[20:20 + length])
        views = [data[start + v["byteOffset"]:start + v["byteOffset"] + v["byteLength"]] for v in doc["bufferViews"]]
        arrays = []
        for accessor in doc["accessors"]:
            flat = np.frombuffer(views[accessor["bufferView"]], types[accessor["componentType"]],
                                 accessor["count"] * sizes[accessor["type"]])
            arrays.append(flat if accessor["type"] == "SCALAR" else flat.reshape(accessor["count"], -1))
        return Glb(doc, tuple(arrays), tuple(views[i["bufferView"]] for i in doc.get("images", [])))
    except Exception as error:
        raise kit.FormatError(f"glb: {error}") from error


def fake_pixels(png):
    try:
        with Image.open(io.BytesIO(png)) as image:
            if image.format != "PNG":
                raise ValueError("not PNG")
            array = np.array(image)
    except Exception as error:
        raise kit.FormatError(f"png: {error}") from error
    return array[:, :, None] if array.ndim == 2 else array


def stand_in():
    for name, fake in (("load_rig", fake_rig), ("contract", read_contract)):
        if not hasattr(artkit, name):
            setattr(kit, name, fake)
    if not hasattr(artkit, "glb"):
        artkit.glb = type("glb", (), {"parse": staticmethod(fake_parse)})
    if not hasattr(artkit, "store"):
        artkit.store = type("store", (), {"pixels": staticmethod(fake_pixels)})


# made-up assets ------------------------------------------------------------------------------

def rig():
    return kit.load_rig()


def joint(name):
    return rig().joints.index(name)


def weights(rows):
    """rows: per vertex a list of (joint name, weight)."""
    joints, values = np.zeros((len(rows), 4), np.int64), np.zeros((len(rows), 4))
    for v, row in enumerate(rows):
        for k, (name, value) in enumerate(row):
            joints[v, k], values[v, k] = joint(name), value
    return kit.Weights(joints, values)


def mesh(skinned, shift=0.0, parts=()):
    positions = np.array([[0, 1.3, 0], [.4, 1.3, 0], [0, 1.7, 0], [0, 1.3, .4]]) + shift + 1.234567e-3
    normals = positions - positions.mean(axis=0)
    normals /= np.linalg.norm(normals, axis=1, keepdims=True)
    uvs = np.array([[0, 0], [1, 0], [0, 1], [.5, .5]], float)
    faces = np.array([[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]], np.int64)
    bound = None
    if skinned:
        bound = weights([[("spine1", 1)], [("spine1", .7), ("spine2", .3)], [("thigh-l", .5), ("hip-half-l", .5)],
                         [("head", .25), ("neck", .25), ("spine2", .25), ("spine1", .25)]])
    return kit.Mesh(positions, normals, uvs, faces, bound, parts)


def picture(size, channels, seed, high=100):
    pixels = np.random.default_rng(seed).integers(0, high, (size, size, channels), dtype=np.uint8)
    if channels == 4:
        pixels[:, :, 3] = 255
    return pixels


def textures(size=16, glow=False):
    surface = picture(size // 2, 4, 2)
    surface[:, :, 3] = 40
    found = {"base": picture(size, 4, 1), "surface": surface}
    if glow:
        found["glow"] = picture(size, 3, 3, high=256)
    return found


def asset(skinned=True, *, glow=False, second=False, size=16):
    return kit.Asset("probe", mesh(skinned), textures(size, glow), mesh(skinned, .5) if second else None)


REGIONS = {"chest": np.array([1, 3]), "belly": np.array([0, 2])}


def written(kind, value=None):
    if kind == "body":
        return kit_module().body_glb(value or asset(), rig(), REGIONS)
    return kit_module().item_glb(value or asset(kind == "worn"), rig(), kind)


def kit_module():
    return importlib.import_module("artkit.assets")


def read(data):
    return kit_module().read_asset(data)


def unpack(data):
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length]), bytearray(data[28 + length:])


def pack(doc, blob):
    text = json.dumps(doc).encode()
    text += b" " * (-len(text) % 4)
    return (struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob)) + struct.pack("<I4s", len(text), b"JSON") + text
            + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))


def span(doc, blob, index):
    accessor = doc["accessors"][index]
    view = doc["bufferViews"][accessor["bufferView"]]
    dtype = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}[accessor["componentType"]]
    count = accessor["count"] * {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[accessor["type"]]
    return np.frombuffer(blob, dtype, count, view["byteOffset"])


def refused(call, what, error=None):
    try:
        call()
    except error or kit.FormatError:
        return
    raise AssertionError(f"{what}: not refused")


@contextlib.contextmanager
def changed_contract(change):
    """The contract data with `change` made to the asset format, to show that a limit is read from it."""
    real = kit.contract

    def other(name):
        data = copy.deepcopy(dict(real(name)))
        if name == "actor_asset":
            change(data)
        return data

    kit.contract = other
    try:
        yield
    finally:
        kit.contract = real


# cases: the old writer -------------------------------------------------------------------------

def old_inputs():
    nodes = [G.GltfNode("root", None), G.GltfNode("tip", 0, translation=(0.0, 1.0, 0.0))]
    pos = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]], dtype=np.float32)
    nrm = np.tile(np.array([0, 0, 1], dtype=np.float32), (4, 1))
    tris = np.array([[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]], dtype=np.uint32)
    joints = np.zeros((4, 4), dtype=np.uint16)
    joints[:, 1] = 1
    w = np.tile(np.array([0.75, 0.25, 0, 0], dtype=np.float32), (4, 1))
    png = b"\x89PNG\r\n\x1a\nnot decoded by the writer"
    mats = [{"name": "body", "base_color_png": png, "roughness": 0.9}]
    times = np.array([0.0, 0.5], dtype=np.float32)
    turn = np.array([[0, 0, 0, 1], [0, 0, 0.6, 0.8]], dtype=np.float32)
    anim = G.GltfAnimation("idle", rotations={1: (times, turn)}, translations={0: (times, pos[:2])})
    ibm = np.stack([np.eye(4, dtype=np.float32)] * 2)
    ibm[1][3, 1] = -1.0
    skinned = G.GltfPrimitive(pos, nrm, pos[:, :2], tris, joints, w, 0)
    rigid = G.GltfPrimitive(pos, nrm, pos[:, :2], tris, None, None, 0, node=1)
    return nodes, skinned, rigid, ibm, anim, mats


def case_old_skinned_bytes():
    nodes, skinned, _, ibm, anim, mats = old_inputs()
    data = G.build_glb(nodes, [skinned], [0, 1], ibm, [anim], mats)
    assert hashlib.sha256(data).hexdigest() == OLD_SKINNED, "the old skinned file changed"


def case_old_rigid_bytes():
    nodes, _, rigid, _, anim, mats = old_inputs()
    data = G.build_glb(nodes, [rigid], None, None, [anim], mats)
    assert hashlib.sha256(data).hexdigest() == OLD_RIGID, "the old rigid file changed"


def case_writer_options():
    nodes, skinned, _, ibm, anim, mats = old_inputs()
    png = mats[0]["base_color_png"]
    skinned.extras = {"part": 1}
    anim.extras = {"clip": 2}
    mats[0].update(surface_png=png, occlusion=True, emissive_png=png)
    data = G.build_glb(nodes, [skinned], [0, 1], ibm, [anim], mats, extras={"of": 3}, mesh_name="named",
                       small_ints=True, shared_times=True)
    doc, _ = unpack(data)
    material, primitive = doc["materials"][0], doc["meshes"][0]["primitives"][0]
    surface = material["pbrMetallicRoughness"]["metallicRoughnessTexture"]
    assert material["occlusionTexture"] == surface and material["emissiveTexture"] != surface
    assert len(doc["images"]) == 3
    assert doc["asset"]["extras"] == {"of": 3} and primitive["extras"] == {"part": 1}
    assert doc["animations"][0]["extras"] == {"clip": 2} and doc["meshes"][0]["name"] == "named"
    assert doc["accessors"][primitive["indices"]]["componentType"] == 5123
    assert doc["accessors"][primitive["attributes"]["JOINTS_0"]]["componentType"] == 5121
    assert len({s["input"] for s in doc["animations"][0]["samplers"]}) == 1, "the time accessor is not shared"


# cases: round trips ----------------------------------------------------------------------------

def same_mesh(got, sent, faces=None):
    order = sent.faces if faces is None else sent.faces[faces]
    assert got.faces.dtype == np.int64 and len(got.faces) == len(order)
    for name, limit in (("positions", 1e-5), ("normals", 1e-6), ("uvs", 1e-6)):
        a, b = getattr(got, name)[got.faces], getattr(sent, name)[order]
        assert a.dtype == np.float64 and np.abs(a - b).max() <= limit, f"{name} differ"
    if sent.weights is None:
        assert got.weights is None
        return
    dense = []
    for bound, corners in ((got.weights, got.faces), (sent.weights, order)):
        table = np.zeros((len(bound.joints), len(rig().joints)))
        np.add.at(table, (np.arange(len(table))[:, None], bound.joints), bound.weights)
        dense.append(table[corners])
    assert np.abs(dense[0] - dense[1]).max() <= 2 / 65535, "weights differ"
    assert np.abs(got.weights.weights.sum(axis=1) - 1).max() <= 1e-4


def same_textures(got, sent):
    assert sorted(got) == sorted(sent)
    for role in sent:
        assert got[role].dtype == np.uint8 and np.array_equal(got[role], sent[role]), f"{role} differs"


def roundtrip(kind, **options):
    sent = asset(kind == "worn", **options)
    data = written(kind, sent)
    assert data == written(kind, sent), "not the same bytes twice"
    got = read(data)
    assert got.name == sent.name
    same_mesh(got.mesh, sent.mesh)
    if sent.second is None:
        assert got.second is None
    else:
        same_mesh(got.second, sent.second)
    expected = dict(sent.textures)
    if kind == "drop":
        expected["surface"] = expected["surface"].copy()
        expected["surface"][:, :, 3] = 0
    same_textures(got.textures, expected)
    assert sent.textures["surface"][0, 0, 3] == 40, "the writer changed its argument"


def case_roundtrip_worn():
    roundtrip("worn", glow=True, second=True)
    roundtrip("worn")


def case_roundtrip_held():
    roundtrip("held", second=True)


def case_roundtrip_drop():
    roundtrip("drop", glow=True)


def case_roundtrip_body():
    sent = asset(glow=True)
    got = read(kit_module().body_glb(sent, rig(), REGIONS))
    assert got.second is None
    assert got.mesh.parts == (("chest", 0, 2), ("belly", 2, 4)), got.mesh.parts
    same_mesh(got.mesh, sent.mesh, np.array([1, 3, 0, 2]))
    assert len(got.mesh.positions) > 4, "vertices are not doubled at the region border"
    assert not got.textures["surface"][:, :, 3].any(), "a body keeps its trim mask"
    assert np.array_equal(got.textures["surface"][:, :, :3], sent.textures["surface"][:, :, :3])
    reversed_order = dict(reversed(list(REGIONS.items())))
    assert kit_module().body_glb(sent, rig(), reversed_order) == kit_module().body_glb(sent, rig(), REGIONS)


def case_file_form():
    for kind in ("body", "worn", "held", "drop"):
        doc, blob = unpack(written(kind))
        assert doc["asset"]["extras"]["dreamActor"] == {"version": 1, "kind": kind, "rig": rig().version}
        assert not {"animations", "cameras", "extensionsRequired"} & set(doc)
        material = doc["materials"][0]
        pbr = material["pbrMetallicRoughness"]
        assert pbr["baseColorFactor"] == [1, 1, 1, 1] and pbr["metallicFactor"] == 1 and pbr["roughnessFactor"] == 1
        assert material["occlusionTexture"] == pbr["metallicRoughnessTexture"]
        assert "alphaMode" not in material and "doubleSided" not in material
        primitive = doc["meshes"][0]["primitives"][0]
        attributes = primitive["attributes"]
        assert "TANGENT" not in attributes and doc["accessors"][primitive["indices"]]["componentType"] == 5123
        assert ("skins" in doc) == ("JOINTS_0" in attributes) == (kind in ("body", "worn"))
        assert ("dreamRegions" in primitive.get("extras", {})) == (kind == "body")
        if kind == "body":
            assert primitive["extras"]["dreamRegions"] == [["chest", 0, 6], ["belly", 6, 6]]
    doc, _ = unpack(written("worn", asset(glow=True)))
    assert doc["materials"][0]["emissiveFactor"] == [1, 1, 1]


def case_rounding():
    for kind in ("held", "worn"):
        doc, blob = unpack(written(kind))
        attributes = doc["meshes"][0]["primitives"][0]["attributes"]
        positions = span(doc, blob, attributes["POSITION"]).astype(float)
        steps = positions * 1e5
        assert np.abs(steps - np.round(steps)).max() < .05, "positions are not rounded to 1e-5"
    values = span(doc, blob, attributes["WEIGHTS_0"]).astype(float) * 65535
    assert np.abs(values - np.round(values)).max() < .01, "weights are not rounded to 1/65535"


# cases: what the writers refuse ----------------------------------------------------------------

def with_mesh(value, **fields):
    return kit.Asset(value.name, kit.Mesh(**{**vars(value.mesh), **fields}), value.textures, value.second)


def with_textures(value, **roles):
    merged = {**value.textures, **roles}
    return kit.Asset(value.name, value.mesh, {k: v for k, v in merged.items() if v is not None}, value.second)


def poked(array, index, value):
    result = array.copy()
    result[index] = value
    return result


def case_refuse_kind():
    refused(lambda: written("held", asset(True)), "held with weights")
    refused(lambda: written("drop", asset(True)), "drop with weights")
    refused(lambda: written("worn", asset(False)), "worn without weights")
    refused(lambda: written("body", asset(False)), "body without weights")
    refused(lambda: written("held", kit.Asset("p", mesh(False), textures(), mesh(True))), "second with weights")
    refused(lambda: written("worn", kit.Asset("p", mesh(True), textures(), mesh(False))), "second without weights")
    for kind in ("body", "npc", ""):
        refused(lambda: kit_module().item_glb(asset(False), rig(), kind), f"item_glb of kind {kind!r}")
    refused(lambda: written("body", asset(second=True)), "body with a second draw")


def case_refuse_mesh():
    good = asset(False)
    for field in ("positions", "normals", "uvs"):
        for bad in (np.nan, np.inf):
            value = with_mesh(good, **{field: poked(getattr(good.mesh, field), (1, 0), bad)})
            refused(lambda: written("held", value), f"{field} {bad}")
        refused(lambda: written("held", with_mesh(good, **{field: getattr(good.mesh, field)[:3]})), f"short {field}")
    faces = good.mesh.faces
    for bad in (poked(faces, (0, 0), 4), poked(faces, (0, 0), -1), faces.astype(float), faces[:, :2], faces[:0]):
        refused(lambda: written("held", with_mesh(good, faces=bad)), f"faces {bad.shape} {bad.dtype}")


def case_refuse_weights():
    good = asset(True)
    bound = good.mesh.weights
    bad = {
        "unknown joint": kit.Weights(poked(bound.joints, (0, 0), len(rig().joints)), bound.weights),
        "negative joint": kit.Weights(poked(bound.joints, (0, 0), -1), bound.weights),
        "five weights": kit.Weights(np.pad(bound.joints, ((0, 0), (0, 1))), np.pad(bound.weights, ((0, 0), (0, 1)))),
        "short": kit.Weights(bound.joints[:3], bound.weights[:3]),
        "not finite": kit.Weights(bound.joints, poked(bound.weights, (0, 0), np.nan)),
        "negative": kit.Weights(bound.joints, poked(poked(bound.weights, (0, 0), 1.5), (0, 1), -.5)),
        "sum": kit.Weights(bound.joints, poked(bound.weights, (0, 0), .9)),
    }
    for what, value in bad.items():
        refused(lambda: written("worn", with_mesh(good, weights=value)), what)
    many = rig()
    extra = 65 - len(many.joints)
    crowd = kit.Rig(many.joints + tuple(f"x{i}" for i in range(extra)), many.parents + (0,) * extra,
                    np.concatenate([many.rest, np.tile(np.eye(4), (extra, 1, 1))]), many.helpers, many.sockets,
                    many.cloth, many.regions, many.height, many.version)
    refused(lambda: kit_module().item_glb(good, crowd, "worn"), "65 joints")


def case_refuse_textures():
    good = asset(False)
    base, surface = good.textures["base"], good.textures["surface"]
    bad = {
        "no base": with_textures(good, base=None),
        "no surface": with_textures(good, surface=None),
        "unknown role": with_textures(good, normal=base),
        "float": with_textures(good, base=base.astype(float)),
        "three channels": with_textures(good, base=base[:, :, :3]),
        "glow with alpha": with_textures(good, glow=picture(16, 4, 3)),
        "not square": with_textures(good, base=base[:8]),
        "not a power of two": with_textures(good, base=picture(12, 4, 1), surface=picture(12, 4, 2)),
        "too large": with_textures(good, base=picture(1024, 4, 1), surface=picture(512, 4, 2)),
        "alpha": with_textures(good, base=poked(base, (0, 0, 3), 254)),
        "surface quarter": with_textures(good, surface=surface[:4, :4]),
        "surface double": with_textures(good, surface=picture(32, 4, 2)),
        "too bright": with_textures(good, base=np.full((16, 16, 4), 255, np.uint8)),
    }
    for what, value in bad.items():
        refused(lambda: written("held", value), what)
    large = kit.Asset("p", mesh(False), textures(256), None)
    written("held", large)
    refused(lambda: written("drop", large), "a drop of 256 px")


def case_limits_from_contract():
    for key, value in (("fileBytes", 100), ("vertices", 3), ("triangles", 3), ("texturePixels", 8),
                       ("textures", 1), ("glowMaps", 0), ("joints", 3)):
        with changed_contract(lambda data: data["limits"].__setitem__(key, value)):
            refused(lambda: written("worn", asset(glow=True)), f"limit {key}")
    with changed_contract(lambda data: data["limits"].__setitem__("regions", 1)):
        refused(lambda: written("body"), "limit regions")
    with changed_contract(lambda data: data.__setitem__("albedoCeiling", .1)):
        refused(lambda: written("held"), "albedo ceiling")
    with changed_contract(lambda data: data["kinds"]["held"].__setitem__("maxPrimitives", 1)):
        refused(lambda: written("held", asset(False, second=True)), "maxPrimitives")


def case_refuse_regions():
    def body(regions):
        return lambda: kit_module().body_glb(asset(), rig(), regions)

    refused(body({"chest": np.array([0, 1]), "belly": np.array([2])}), "a face in no region")
    refused(body({"chest": np.array([0, 1, 2]), "belly": np.array([2, 3])}), "a face in two regions")
    refused(body({"chest": np.array([0, 1, 2, 3, 3])}), "a face twice")
    refused(body({"chest": np.array([0, 1, 2, 4])}), "a face that does not exist")
    refused(body({"chest": np.array([0, 1, 2, -1])}), "a negative face")
    refused(body({"chest": np.array([0., 1, 2, 3])}), "float faces")
    refused(body({"tail": np.array([0, 1, 2, 3])}), "an unknown region")
    refused(body({}), "no region")


# cases: what the reader refuses ----------------------------------------------------------------

def broken(kind, change, value=None):
    doc, blob = unpack(written(kind, value))
    change(doc, blob)
    return pack(doc, blob)


def first(doc):
    return doc["meshes"][0]["primitives"][0]


def marker(doc):
    return doc["asset"]["extras"]["dreamActor"]


def set_span(name, index, value):
    def change(doc, blob):
        at = first(doc)["indices"] if name == "indices" else first(doc)["attributes"][name]
        span(doc, blob, at)[index] = value
    return change


def set_bind(doc, blob):
    span(doc, blob, doc["skins"][0]["inverseBindMatrices"])[12] += .01


def outside_skin(doc, blob):
    """The skin loses its last joint, and a weighted corner names it."""
    count = len(doc["skins"][0]["joints"]) - 1
    doc["skins"][0]["joints"] = doc["skins"][0]["joints"][:count]
    doc["accessors"][doc["skins"][0]["inverseBindMatrices"]]["count"] = count
    span(doc, blob, first(doc)["attributes"]["JOINTS_0"])[0] = count


def node_of(doc, name):
    return next(n for n in doc["nodes"] if n.get("name") == name)


def set_(target, key, value):
    return lambda doc, blob: target(doc).__setitem__(key, value)


def drop_(target, key):
    return lambda doc, blob: target(doc).pop(key)


def mesh_node(doc):
    return next(n for n in doc["nodes"] if "mesh" in n)


def material(doc):
    return doc["materials"][0]


def case_reader_refuses():
    worn = {
        "no marker": drop_(lambda d: d["asset"], "extras"),
        "version": set_(marker, "version", 2),
        "kind": set_(marker, "kind", "npc"),
        "kind held with a skin": set_(marker, "kind", "held"),
        "kind body without regions": set_(marker, "kind", "body"),
        "rig version": set_(marker, "rig", 99),
        "unknown joint": lambda d, b: node_of(d, "spine1").__setitem__("name", "tail"),
        "joint twice": lambda d, b: d["skins"][0]["joints"].__setitem__(1, d["skins"][0]["joints"][0]),
        "no skin": drop_(lambda d: d, "skins"),
        "inverse bind": set_bind,
        "no normals": drop_(lambda d: first(d)["attributes"], "NORMAL"),
        "no weights": drop_(lambda d: first(d)["attributes"], "WEIGHTS_0"),
        "tangent": lambda d, b: first(d)["attributes"].__setitem__("TANGENT", first(d)["attributes"]["WEIGHTS_0"]),
        "component type": lambda d, b: d["accessors"][first(d)["attributes"]["POSITION"]].__setitem__(
            "componentType", 5125),
        "index": set_span("indices", 0, 4),
        "not finite position": set_span("POSITION", 0, np.nan),
        "not finite uv": set_span("TEXCOORD_0", 0, np.inf),
        "not finite weight": set_span("WEIGHTS_0", 0, np.nan),
        "weight sum": set_span("WEIGHTS_0", 0, .9),
        "weight outside skin": outside_skin,
        "mode": set_(first, "mode", 1),
        "no primitive": lambda d, b: d["meshes"][0]["primitives"].clear(),
        "three primitives": lambda d, b: d["meshes"][0]["primitives"].extend([first(d), first(d)]),
        "two mesh nodes": lambda d, b: d["nodes"].append(dict(mesh_node(d))),
        "moved mesh node": set_(mesh_node, "translation", [0, 1, 0]),
        "no base": drop_(lambda d: material(d)["pbrMetallicRoughness"], "baseColorTexture"),
        "no surface": drop_(lambda d: material(d)["pbrMetallicRoughness"], "metallicRoughnessTexture"),
        "occlusion elsewhere": set_(material, "occlusionTexture", {"index": 0}),
        "factor": set_(lambda d: material(d)["pbrMetallicRoughness"], "roughnessFactor", .5),
        "alpha mode": set_(material, "alphaMode", "BLEND"),
        "double sided": set_(material, "doubleSided", True),
        "animation": set_(lambda d: d, "animations", [{"channels": [], "samplers": []}]),
        "camera": set_(lambda d: d, "cameras", [{}]),
        "extension": set_(lambda d: d, "extensionsRequired", ["KHR_x"]),
        "two scenes": lambda d, b: d["scenes"].append({}),
        "not a number where one belongs": set_(marker, "version", "1"),
        "missing list": drop_(lambda d: d, "meshes"),
        "wrong type": set_(lambda d: d, "nodes", 5),
    }
    for what, change in worn.items():
        data = broken("worn", change)
        refused(lambda: read(data), what)
    body = {
        "region unknown": lambda d, b: first(d)["extras"]["dreamRegions"][0].__setitem__(0, "tail"),
        "region order": lambda d, b: first(d)["extras"]["dreamRegions"].reverse(),
        "region gap": lambda d, b: first(d)["extras"]["dreamRegions"].pop(),
        "region overlap": lambda d, b: first(d)["extras"]["dreamRegions"][1].__setitem__(1, 3),
        "region past end": lambda d, b: first(d)["extras"]["dreamRegions"][1].__setitem__(2, 9),
        "region no triangles": lambda d, b: (first(d)["extras"]["dreamRegions"][0].__setitem__(2, 5),
                                             first(d)["extras"]["dreamRegions"][1].__setitem__(1, 5),
                                             first(d)["extras"]["dreamRegions"][1].__setitem__(2, 7)),
        "region form": set_(lambda d: first(d)["extras"], "dreamRegions", [["chest"]]),
        "body with two primitives": lambda d, b: d["meshes"][0]["primitives"].append(first(d)),
    }
    for what, change in body.items():
        data = broken("body", change)
        refused(lambda: read(data), what)
    held = {
        "held with regions": set_(first, "extras", {"dreamRegions": [["chest", 0, 12]]}),
        "held with joints": lambda d, b: first(d)["attributes"].__setitem__("JOINTS_0",
                                                                           first(d)["attributes"]["POSITION"]),
    }
    for what, change in held.items():
        data = broken("held", change)
        refused(lambda: read(data), what)


def case_reader_limits():
    data = written("worn", asset(glow=True))
    body = written("body")
    for key, value, file in (("fileBytes", 100, data), ("vertices", 3, data), ("triangles", 3, data),
                             ("texturePixels", 8, data), ("textures", 1, data), ("glowMaps", 0, data),
                             ("joints", 3, data), ("regions", 1, body)):
        with changed_contract(lambda d: d["limits"].__setitem__(key, value)):
            refused(lambda: read(file), f"limit {key}")


def case_reader_refuses_textures():
    good = written("held")
    doc, blob = unpack(good)
    for what, pixels in (("not square", picture(16, 4, 1)[:8]), ("not a power of two", picture(12, 4, 1)),
                         ("wrong channels", picture(16, 4, 1)[:, :, :3]), ("alpha", picture(16, 4, 1) // 2)):
        stream = io.BytesIO()
        Image.fromarray(pixels).save(stream, format="PNG")
        changed, data = copy.deepcopy(doc), bytearray(blob)
        view = changed["bufferViews"][changed["images"][0]["bufferView"]]
        view["byteOffset"], view["byteLength"] = len(data), len(stream.getvalue())
        data += stream.getvalue() + b"\0" * (-len(stream.getvalue()) % 4)
        changed["buffers"][0]["byteLength"] = len(data)
        file = pack(changed, data)
        refused(lambda: read(file), what)


def with_image(data, number, pixels):
    """The file with one of its pictures replaced."""
    doc, blob = unpack(data)
    stream = io.BytesIO()
    Image.fromarray(pixels).save(stream, format="PNG")
    view = doc["bufferViews"][doc["images"][number]["bufferView"]]
    view["byteOffset"], view["byteLength"] = len(blob), len(stream.getvalue())
    blob += stream.getvalue() + b"\0" * (-len(stream.getvalue()) % 4)
    doc["buffers"][0]["byteLength"] = len(blob)
    return pack(doc, blob)


def case_reader_refuses_content():
    held = written("held")
    refused(lambda: read(with_image(held, 0, np.full((16, 16, 4), 255, np.uint8))), "too bright")
    refused(lambda: read(with_image(held, 1, picture(32, 4, 2))), "surface larger than base")
    refused(lambda: read(with_image(held, 1, picture(4, 4, 2))), "surface a quarter of base")
    doc, blob = unpack(written("held", kit.Asset("p", mesh(False), textures(256), None)))
    doc["asset"]["extras"]["dreamActor"]["kind"] = "drop"
    refused(lambda: read(pack(doc, blob)), "a drop of 256 px")
    glowing = written("held", asset(False, glow=True))
    for what, factor in (("no glow factor", None), ("another glow factor", [2, 2, 2])):
        doc, blob = unpack(glowing)
        material(doc).pop("emissiveFactor")
        if factor:
            material(doc)["emissiveFactor"] = factor
        refused(lambda: read(pack(doc, blob)), what)
    doc, blob = unpack(written("held", asset(False, second=True)))
    doc["materials"].append(dict(material(doc)))
    doc["meshes"][0]["primitives"][1]["material"] = 1
    refused(lambda: read(pack(doc, blob)), "two materials")


def retyped(data, attribute, dtype, code, *, scale=1, normalized=False):
    """The file with one attribute, or the indices, stored in another component type."""
    doc, blob = unpack(data)
    primitive = first(doc)
    number = primitive["indices"] if attribute == "indices" else primitive["attributes"][attribute]
    values = (span(doc, blob, number).astype(float) * scale).round().astype(dtype)
    accessor = doc["accessors"][number]
    view = doc["bufferViews"][accessor["bufferView"]]
    view["byteOffset"], view["byteLength"] = len(blob), values.nbytes
    accessor["componentType"] = code
    if normalized:
        accessor["normalized"] = True
    blob += values.tobytes() + b"\0" * (-values.nbytes % 4)
    doc["buffers"][0]["byteLength"] = len(blob)
    return pack(doc, blob)


def case_reader_other_types():
    sent = asset(True)
    data = written("worn", sent)
    for attribute, dtype, code in (("JOINTS_0", np.uint16, 5123), ("indices", np.uint32, 5125)):
        same_mesh(read(retyped(data, attribute, dtype, code)).mesh, sent.mesh)
    got = read(retyped(data, "WEIGHTS_0", np.uint8, 5121, scale=255, normalized=True)).mesh.weights
    assert np.abs(got.weights.sum(axis=1) - 1).max() <= .01 and got.weights.max() == 1
    refused(lambda: read(retyped(data, "WEIGHTS_0", np.uint8, 5121, scale=255)), "bytes that are not normalised")


def case_writer_edges():
    good = asset(True)
    bound = good.mesh.weights
    refused(lambda: written("worn", with_mesh(good, weights=kit.Weights(bound.joints.astype(float), bound.weights))),
            "joints that are not whole numbers")
    turned = rig()
    rest = turned.rest.copy()
    rest[joint("head"), :3, :3] = [[0, 0, 1], [0, 1, 0], [-1, 0, 0]]
    other = kit.Rig(turned.joints, turned.parents, rest, turned.helpers, turned.sockets, turned.cloth, turned.regions,
                    turned.height, turned.version)
    refused(lambda: kit_module().item_glb(good, other, "worn"), "a rig with a turned rest pose")
    villager = {"chest": np.array([0, 1, 2, 3]), "belly": np.array([])}
    got = read(kit_module().body_glb(good, rig(), villager))
    assert got.mesh.parts == (("chest", 0, 4),), "a region without faces is not left out"


def case_cut_and_foreign():
    good = written("worn")
    for length in range(0, len(good), 1 if full else 97):
        refused(lambda: read(good[:length]), f"cut at {length}")
    refused(lambda: read(good[:-1]), "one byte short")
    png = io.BytesIO()
    Image.fromarray(picture(4, 4, 1)).save(png, format="PNG")
    for what, data in (("empty", b""), ("text", b"not a model" * 20), ("png", png.getvalue()),
                       ("zeros", bytes(400)), ("noise", np.random.default_rng(5).bytes(400)),
                       ("an empty document", pack({}, b"")), ("a plain glTF", pack({"asset": {"version": "2.0"}}, b""))):
        refused(lambda: read(data), what)


def main() -> int:
    global full
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="cut the file at every byte")
    parser.add_argument("--only", metavar="PATTERN", help="names of the cases to run")
    options = parser.parse_args()
    full = options.full
    cases = {name[5:]: value for name, value in globals().items() if name.startswith("case_")}
    chosen = [name for name in cases if options.only is None or fnmatch.fnmatch(name, options.only)]
    if not chosen:
        print(f"no case matches {options.only!r}")
        return 2
    stand_in()
    problems = 0
    for name in chosen:
        try:
            cases[name]()
        except Exception as error:
            problems += 1
            text = " ".join(f"{type(error).__name__}: {error}".split())
            print(f"{name}: {text[:300]}")
    print(f"check_artkit_assets: {len(chosen)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
