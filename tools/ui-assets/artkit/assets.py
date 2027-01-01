"""Item and body files: the writers item_glb and body_glb and the reader read_asset.

Everything the format allows is read from contracts/actor_asset.json. The writers refuse what it forbids, and the
reader refuses the same in a file; neither repairs anything.
"""
from __future__ import annotations

import io
from typing import NamedTuple

import numpy as np
from PIL import Image

import artkit
import gltfwrite
from contracts import artkit as kit
from contracts.artkit import ArtError, Asset, FormatError, Mesh, Weights

_POSITION_DIGITS = 5
_WEIGHT_STEPS = 65535
_COMPONENTS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
_TYPE_NAMES = {np.float32: "float", np.uint8: "uint8", np.uint16: "uint16", np.uint32: "uint32"}


class _Part(NamedTuple):
    """One primitive on its way into a file."""
    positions: np.ndarray
    normals: np.ndarray
    uvs: np.ndarray
    faces: np.ndarray
    joints: np.ndarray | None
    weights: np.ndarray | None


def _require(ok, name, message):
    if not ok:
        raise FormatError(f"{name}: {message}")


# rules shared by the writers and the reader ----------------------------------------------------

def _limit(fmt, name, key, count):
    limit = fmt["limits"][key]
    _require(count <= limit, name, f"{count} {key}, at most {limit}")


def _check_textures(fmt, name, kind, textures):
    """`textures`: role -> pixels, from the caller or from a file."""
    maps = fmt["maps"]
    _require(set(textures) <= set(maps), name, f"texture roles {sorted(textures)}, only {sorted(maps)}")
    for role, rule in maps.items():
        _require(role in textures or not rule.get("required"), name, f"no {role} texture")
    largest = fmt["limits"]["texturePixels"]
    if kind == "drop":
        largest = min(largest, fmt["sizes"]["drop"])
    for role, pixels in textures.items():
        channels = len(maps[role]["channels"])
        _require(isinstance(pixels, np.ndarray) and pixels.dtype == np.uint8 and pixels.ndim == 3
                 and pixels.shape[2] == channels, name, f"{role} is not (H, W, {channels}) of uint8")
        height, width = pixels.shape[:2]
        _require(height == width and width > 0 and not width & (width - 1), name,
                 f"{role} is {width} x {height}, not a square power of two")
        _require(width <= largest, name, f"{role} has {width} px, at most {largest}")
        if "alpha" in maps[role]:
            _require((pixels[:, :, 3] == maps[role]["alpha"]).all(), name, f"alpha of {role}")
    _limit(fmt, name, "textures", len(set(textures) - {"glow"}))
    _limit(fmt, name, "glowMaps", int("glow" in textures))
    base = textures["base"]
    for role, pixels in textures.items():
        allowed = maps[role].get("sizeOfBase")
        _require(allowed is None or pixels.shape[0] in [base.shape[0] * share for share in allowed], name,
                 f"{role} has {pixels.shape[0]} px beside a base of {base.shape[0]}")
    bright = np.percentile(base[:, :, :3].reshape(-1, 3), fmt["limits"]["albedoPercentile"], axis=0) / 255
    _require((bright <= fmt["albedoCeiling"]).all(), name,
             f"base colour {bright.max():.3f} is above {fmt['albedoCeiling']}")


# writing -----------------------------------------------------------------------------------------

def _rounded_weights(fmt, rig, name, bound, count):
    """Joints and weights of one mesh, the weights in steps of 1/65535 that sum to exactly 1."""
    joints, weights = np.asarray(bound.joints), np.asarray(bound.weights, dtype=np.float64)
    _require(joints.shape == (count, 4) and weights.shape == (count, 4), name,
             f"weights of {count} vertices need (V, 4), got {joints.shape} and {weights.shape}")
    _require(np.issubdtype(joints.dtype, np.integer), name, "joint numbers are not integers")
    _require(((joints >= 0) & (joints < len(rig.joints))).all(), name, "unknown joint")
    _require(np.isfinite(weights).all() and (weights >= 0).all(), name, "a weight is negative or not finite")
    total = weights.sum(axis=1, keepdims=True)
    _require((np.abs(total - 1) <= fmt["weightSumTolerance"]).all(), name, "weights do not sum to 1")
    steps = np.round(weights / total * _WEIGHT_STEPS).astype(np.int64)
    steps[np.arange(count), steps.argmax(axis=1)] += _WEIGHT_STEPS - steps.sum(axis=1)
    return np.where(steps > 0, joints, 0), steps / _WEIGHT_STEPS


def _part(fmt, rig, name, mesh, skinned):
    positions = np.asarray(mesh.positions, dtype=np.float64)
    _require(positions.ndim == 2 and positions.shape[1] == 3 and len(positions) > 0, name,
             f"positions are {positions.shape}, not (V, 3)")
    count = len(positions)
    positions = np.round(positions, _POSITION_DIGITS).astype(np.float32)
    normals = np.asarray(mesh.normals, dtype=np.float32)
    uvs = np.asarray(mesh.uvs, dtype=np.float32)
    for what, array, width in (("positions", positions, 3), ("normals", normals, 3), ("uvs", uvs, 2)):
        _require(array.shape == (count, width), name, f"{what} are {array.shape}, not ({count}, {width})")
        _require(np.isfinite(array).all(), name, f"{what} are not finite")
    faces = np.asarray(mesh.faces)
    _require(faces.ndim == 2 and faces.shape[1] == 3 and len(faces) > 0 and np.issubdtype(faces.dtype, np.integer),
             name, f"faces are {faces.shape} of {faces.dtype}, not (F, 3) of integers")
    _require(((faces >= 0) & (faces < count)).all(), name, "a face names a vertex that does not exist")
    if not skinned:
        _require(mesh.weights is None, name, "a rigid mesh must not have weights")
        return _Part(positions, normals, uvs, faces, None, None)
    _require(mesh.weights is not None, name, "a skinned mesh needs weights")
    joints, weights = _rounded_weights(fmt, rig, name, mesh.weights, count)
    return _Part(positions, normals, uvs, faces, joints, weights)


def _by_region(fmt, rig, name, part, regions):
    """The body sorted by region, with its own vertices for each, and the dreamRegions list."""
    _require(set(regions) <= set(rig.regions), name, f"unknown region among {sorted(regions)}")
    chosen = []
    for region in rig.regions:
        numbers = np.asarray(regions.get(region, ()))
        if numbers.size:
            _require(numbers.ndim == 1 and np.issubdtype(numbers.dtype, np.integer), name,
                     f"{region}: face numbers are not integers")
            chosen.append((region, np.sort(numbers)))
    every = np.sort(np.concatenate([numbers for _, numbers in chosen])) if chosen else np.empty(0)
    _require(np.array_equal(every, np.arange(len(part.faces))), name, "every face must be in exactly one region")
    _limit(fmt, name, "regions", len(chosen))
    vertices, faces, listed, first_vertex, first_index = [], [], [], 0, 0
    for region, numbers in chosen:
        used, local = np.unique(part.faces[numbers], return_inverse=True)
        vertices.append(used)
        faces.append(local.reshape(-1, 3) + first_vertex)
        listed.append([region, first_index, 3 * len(numbers)])
        first_vertex += len(used)
        first_index += 3 * len(numbers)
    order = np.concatenate(vertices)
    sorted_part = _Part(part.positions[order], part.normals[order], part.uvs[order], np.concatenate(faces),
                        part.joints[order], part.weights[order])
    return sorted_part, listed


def _png(pixels):
    stream = io.BytesIO()
    Image.fromarray(pixels).save(stream, format="PNG")
    return stream.getvalue()


def _rig_nodes(rig, name):
    """The joints as nodes in their rest pose, and the inverse bind matrices as glTF stores them."""
    rest = np.asarray(rig.rest, dtype=np.float64)
    _require(np.allclose(rest[:, :3, :3], np.eye(3)), name, "the rest pose of the rig has turned joints")
    nodes = []
    for joint, parent, matrix in zip(rig.joints, rig.parents, rest):
        offset = matrix[:3, 3] - (rest[parent][:3, 3] if parent >= 0 else 0)
        nodes.append(gltfwrite.GltfNode(joint, parent if parent >= 0 else None, translation=tuple(offset)))
    return nodes, np.linalg.inv(rest).transpose(0, 2, 1)


def _write(fmt, asset, rig, kind, regions=None):
    name, rules = asset.name, fmt["kinds"][kind]
    meshes = [asset.mesh] + ([] if asset.second is None else [asset.second])
    _require(len(meshes) <= rules["maxPrimitives"], name, f"{len(meshes)} draws for a {kind}")
    skinned = rules["skin"]
    if skinned:
        _limit(fmt, name, "joints", len(rig.joints))
    parts = [_part(fmt, rig, name, mesh, skinned) for mesh in meshes]
    listed = None
    if rules["regions"]:
        parts[0], listed = _by_region(fmt, rig, name, parts[0], regions)
    _limit(fmt, name, "vertices", sum(len(part.positions) for part in parts))
    _limit(fmt, name, "triangles", sum(len(part.faces) for part in parts))
    textures = {role: np.asarray(pixels) for role, pixels in asset.textures.items()}
    _check_textures(fmt, name, kind, textures)
    if kind in ("body", "drop"):
        textures["surface"] = textures["surface"].copy()
        textures["surface"][:, :, fmt["maps"]["surface"]["channels"].index("trim")] = 0

    material = {"name": name, "metallic": 1.0, "roughness": 1.0, "base_color_png": _png(textures["base"]),
                "surface_png": _png(textures["surface"]), "occlusion": True}
    if "glow" in textures:
        material.update(emissive_png=_png(textures["glow"]), emissive_factor=(1, 1, 1))
    if skinned:
        nodes, inverse_bind = _rig_nodes(rig, name)
        skin_joints, node = list(range(len(nodes))), None
    else:
        nodes, inverse_bind, skin_joints, node = [gltfwrite.GltfNode(name, None)], None, None, 0
    primitives = [gltfwrite.GltfPrimitive(
        part.positions, part.normals, part.uvs, part.faces, part.joints, part.weights, 0, node=node,
        extras=None if listed is None else {fmt["regionsExtra"]: listed}) for part in parts]
    marker = {"version": fmt["version"], "kind": kind, "rig": rig.version}
    data = gltfwrite.build_glb(nodes, primitives, skin_joints, inverse_bind, [], [material],
                               extras={fmt["marker"]["key"]: marker}, mesh_name=name, small_ints=True)
    _limit(fmt, name, "fileBytes", len(data))
    return data


def item_glb(asset, rig, kind):
    fmt = kit.contract("actor_asset")
    _require(kind in fmt["kinds"] and kind != "body", asset.name, f"{kind!r} is no kind of item")
    return _write(fmt, asset, rig, kind)


def body_glb(asset, rig, regions):
    return _write(kit.contract("actor_asset"), asset, rig, "body", regions)


# reading -----------------------------------------------------------------------------------------

def _attribute(fmt, name, glb, semantic, number):
    """The array of one attribute, or of the indices, in a type the format allows."""
    spec, accessor, array = fmt["attributes"][semantic], glb.doc["accessors"][number], glb.arrays[number]
    stored = _TYPE_NAMES.get(array.dtype.type)
    if stored == "uint8" and accessor.get("normalized"):
        stored = "unorm8"
    _require(accessor["type"] == spec["type"] and stored in spec["componentTypes"], name,
             f"{semantic} is {accessor['type']} of {stored}")
    components = _COMPONENTS[spec["type"]]
    _require(array.shape == ((len(array),) if components == 1 else (len(array), components)), name,
             f"{semantic} has the shape {array.shape}")
    if stored == "float":
        _require(np.isfinite(array).all(), name, f"{semantic} is not finite")
    return array / 255 if stored == "unorm8" else array


def _skin(fmt, rig, name, glb, node):
    """Rig index of every joint of the skin."""
    doc = glb.doc
    _require(len(doc.get("skins", ())) == 1 and node.get("skin") == 0, name, "a skinned kind needs one skin")
    skin = doc["skins"][0]
    names = [doc["nodes"][number]["name"] for number in skin["joints"]]
    _require(names and set(names) <= set(rig.joints) and len(set(names)) == len(names), name,
             "a joint of the skin is unknown or named twice")
    _limit(fmt, name, "joints", len(names))
    numbers = np.array([rig.joints.index(joint) for joint in names], dtype=np.int64)
    stored = glb.arrays[skin["inverseBindMatrices"]]
    _require(stored.shape == (len(names), 16), name, "one inverse bind matrix per joint")
    error = np.abs(stored.reshape(-1, 4, 4).transpose(0, 2, 1) - np.linalg.inv(rig.rest[numbers]))
    _require((error <= fmt["inverseBindTolerance"]).all(), name, "an inverse bind matrix is not that of the rest pose")
    return numbers


def _read_mesh(fmt, name, glb, primitive, skin):
    _require(primitive.get("mode", 4) == 4, name, "only triangles")
    wanted = {semantic for semantic, spec in fmt["attributes"].items()
              if semantic != "indices" and (skin is not None or not spec["skinnedOnly"])}
    attributes = primitive["attributes"]
    _require(set(attributes) == wanted, name, f"attributes {sorted(attributes)}, not {sorted(wanted)}")
    arrays = {semantic: _attribute(fmt, name, glb, semantic, attributes[semantic]) for semantic in wanted}
    count = len(arrays["POSITION"])
    _require(count > 0 and all(len(array) == count for array in arrays.values()), name, "vertex counts differ")
    indices = _attribute(fmt, name, glb, "indices", primitive["indices"])
    _require(len(indices) > 0 and len(indices) % 3 == 0 and int(indices.max()) < count, name,
             "the indices are not triangles of these vertices")
    bound = None
    if skin is not None:
        joints = arrays["JOINTS_0"].astype(np.int64)
        weights = arrays["WEIGHTS_0"].astype(np.float64)
        _require((weights >= 0).all() and (np.abs(weights.sum(axis=1) - 1) <= fmt["weightSumTolerance"]).all(), name,
                 "weights do not sum to 1")
        _require(((joints < len(skin)) | (weights == 0)).all(), name, "weight on a joint outside the skin")
        used = weights > 0
        bound = Weights(np.where(used, skin[np.where(used, joints, 0)], 0), weights)
    faces = indices.astype(np.int64).reshape(-1, 3)
    return Mesh(arrays["POSITION"].astype(np.float64), arrays["NORMAL"].astype(np.float64),
                arrays["TEXCOORD_0"].astype(np.float64), faces, bound, ((name, 0, len(faces)),))


def _read_regions(fmt, rig, name, primitive, faces):
    listed = primitive.get("extras", {}).get(fmt["regionsExtra"])
    _require(isinstance(listed, list) and listed, name, "no regions")
    _limit(fmt, name, "regions", len(listed))
    parts, end, last = [], 0, -1
    for region, first, count in listed:
        _require(region in rig.regions and rig.regions.index(region) > last, name,
                 f"region {region!r} is unknown or out of order")
        _require(type(first) is int and type(count) is int and first == end and count > 0 and not count % 3, name,
                 f"region {region!r} leaves a gap, overlaps or cuts a triangle")
        last, end = rig.regions.index(region), first + count
        parts.append((region, first // 3, end // 3))
    _require(end == 3 * faces, name, "the regions do not cover the mesh")
    return tuple(parts)


def _read_textures(fmt, name, kind, glb, material):
    doc, pbr = glb.doc, material["pbrMetallicRoughness"]
    _require(material.get("alphaMode", "OPAQUE") == fmt["container"]["alphaMode"]
             and material.get("doubleSided", False) is fmt["container"]["doubleSided"], name,
             "the material is not opaque and one-sided")
    for factor, value in fmt["texture"]["factors"].items():
        neutral = [value] * 4 if factor == "baseColorFactor" else value
        _require(pbr.get(factor, neutral) == neutral, name, f"{factor} is not {value}")
    used = {"base": pbr.get("baseColorTexture"), "surface": pbr.get("metallicRoughnessTexture"),
            "glow": material.get("emissiveTexture")}
    used = {role: info for role, info in used.items() if info is not None}
    _require("surface" not in used or material.get("occlusionTexture", {}).get("index") == used["surface"]["index"],
             name, "the surface map is not also the occlusion map")
    _require(material.get("emissiveFactor", [0, 0, 0]) == ([1, 1, 1] if "glow" in used else [0, 0, 0]), name,
             "the glow factor is not 1 with a glow map, or there is none without")
    textures = {}
    for role, info in used.items():
        _require(info.get("texCoord", 0) == 0, name, f"{role} uses other texture coordinates")
        textures[role] = artkit.store.pixels(glb.images[doc["textures"][info["index"]]["source"]])
    _check_textures(fmt, name, kind, textures)
    return textures


def _read(fmt, rig, data):
    _limit(fmt, "file", "fileBytes", len(data))
    glb = artkit.glb.parse(data)
    doc = glb.doc
    marker = doc["asset"].get("extras", {}).get(fmt["marker"]["key"])
    _require(isinstance(marker, dict), "file", "no marker")
    kind, version, rig_version = (marker[field] for field in ("kind", "version", "rig"))
    _require(type(version) is int and version == fmt["version"], "file", f"version {version!r}")
    _require(kind in fmt["kinds"], "file", f"kind {kind!r}")
    _require(type(rig_version) is int and rig_version == rig.version, "file", f"made for rig {rig_version!r}")
    rules, container = fmt["kinds"][kind], fmt["container"]

    mesh_nodes = [node for node in doc["nodes"] if "mesh" in node]
    _require(len(mesh_nodes) == rules["meshNodes"] == len(doc["meshes"]), "file", "one mesh on one node")
    node = mesh_nodes[0]
    name = node.get("name", "")
    for key in ("buffers", "scenes"):
        _require(len(doc[key]) == container[key], name, f"{len(doc[key])} {key}")
    for key in ("animations", "cameras", "extensionsRequired"):
        _require(not doc.get(key), name, f"{key} are not allowed")
    _require("KHR_lights_punctual" not in doc.get("extensions", {}), name, "lights are not allowed")
    number = doc["nodes"].index(node)
    _require(not {"matrix", "translation", "rotation", "scale"} & set(node)
             and all(number not in other.get("children", ()) for other in doc["nodes"]), name,
             "the mesh node is moved")

    primitives = doc["meshes"][node["mesh"]]["primitives"]
    _require(1 <= len(primitives) <= rules["maxPrimitives"], name, f"{len(primitives)} primitives for a {kind}")
    if rules["skin"]:
        skin = _skin(fmt, rig, name, glb, node)
    else:
        _require(not doc.get("skins") and "skin" not in node, name, f"a {kind} has no skin")
        skin = None
    meshes = [_read_mesh(fmt, name, glb, primitive, skin) for primitive in primitives]
    _limit(fmt, name, "vertices", sum(len(mesh.positions) for mesh in meshes))
    _limit(fmt, name, "triangles", sum(len(mesh.faces) for mesh in meshes))

    if rules["regions"]:
        parts = _read_regions(fmt, rig, name, primitives[0], len(meshes[0].faces))
        meshes[0] = Mesh(**{**vars(meshes[0]), "parts": parts})
    else:
        _require(all(fmt["regionsExtra"] not in primitive.get("extras", {}) for primitive in primitives), name,
                 f"a {kind} has no regions")

    materials = {primitive["material"] for primitive in primitives}
    _require(len(materials) == 1, name, "the draws of one asset share one material")
    textures = _read_textures(fmt, name, kind, glb, doc["materials"][materials.pop()])
    return Asset(name, meshes[0], textures, meshes[1] if len(meshes) > 1 else None)


def read_asset(data):
    fmt, rig = kit.contract("actor_asset"), kit.load_rig()
    try:
        return _read(fmt, rig, data)
    except ArtError:
        raise
    except (ArithmeticError, AttributeError, IndexError, KeyError, TypeError, ValueError) as error:
        # A file of another making: an entry is missing or of another type than the format says.
        raise FormatError(f"file: {type(error).__name__}: {error}") from error
