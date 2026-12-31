"""Reads a binary glTF file into its JSON part, one array per accessor and its images.

It takes what ArtKit and the game's generators write and the shipped enemies are: one buffer inside the file, tightly
packed accessors, no extension the reader would have to know. Everything else is a FormatError, so no caller meets an
index that leads nowhere.
"""
from __future__ import annotations

import json
import struct
from typing import NamedTuple

import numpy as np

from contracts.artkit import FormatError

_COMPONENTS = {5120: "<i1", 5121: "<u1", 5122: "<i2", 5123: "<u2", 5125: "<u4", 5126: "<f4"}
_WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
_MATERIAL_TEXTURES = ("normalTexture", "occlusionTexture", "emissiveTexture")
_PBR_TEXTURES = ("baseColorTexture", "metallicRoughnessTexture")


class Glb(NamedTuple):
    doc: dict                              # the JSON part
    arrays: tuple[np.ndarray, ...]         # one per accessor: (N,) or (N,C), MAT4 (N,16) as stored; own dtype
    images: tuple[bytes, ...]


def parse(data: bytes) -> Glb:
    """FormatError for a cut, foreign, sparse or strided file and any index out of range."""
    try:
        doc, binary = _chunks(bytes(data))
        views = _views(doc, binary)
        arrays = _arrays(doc, binary, views)
        images = _images(doc, binary, views)
        _materials(doc, len(images))
        _nodes(doc, arrays, _meshes(doc, arrays))
        _animations(doc, len(arrays))
    except FormatError:
        raise
    except (AttributeError, IndexError, KeyError, OverflowError, RecursionError, TypeError, ValueError,
            struct.error) as error:
        raise FormatError(f"glb: {type(error).__name__}: {error}") from error
    return Glb(doc, arrays, images)


def _need(condition: bool, what: str) -> None:
    if not condition:
        raise FormatError(f"glb: {what}")


def _natural(value, what: str) -> int:
    _need(type(value) is int and value >= 0, f"{what} is {value!r}")
    return value


def _index(value, length: int, what: str) -> int:
    _need(type(value) is int and 0 <= value < length, f"{what} {value!r} of {length}")
    return value


def _ref(owner: dict, key: str, length: int, what: str) -> int | None:
    """An index the file may leave out."""
    return _index(owner[key], length, f"{what}.{key}") if key in owner else None


def _list(owner: dict, key: str) -> list:
    value = owner.get(key, [])
    _need(isinstance(value, list), f"{key} is no list")
    return value


def _object(value, what: str) -> dict:
    _need(isinstance(value, dict), f"{what} is no object")
    return value


def _objects(owner: dict, key: str) -> list[dict]:
    return [_object(item, key) for item in _list(owner, key)]


def _no_constant(name: str):
    raise FormatError(f"glb: {name} in the JSON")


def _chunks(data: bytes) -> tuple[dict, bytes]:
    _need(len(data) >= 20, "shorter than its header")
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    _need(magic == b"glTF" and version == 2, "not a binary glTF 2 file")
    _need(length == len(data), f"{len(data)} bytes where the header says {length}")
    size, kind = struct.unpack_from("<I4s", data, 12)
    end = 20 + size
    _need(kind == b"JSON" and size % 4 == 0 and end <= length, "no whole JSON chunk")
    binary = b""
    if end < length:
        _need(end + 8 <= length, "a cut chunk header")
        size, kind = struct.unpack_from("<I4s", data, end)
        _need(kind == b"BIN\0" and end + 8 + size == length, "not one whole BIN chunk after the JSON")
        binary = data[end + 8:]
    doc = _object(json.loads(data[20:end].decode("utf-8"), parse_constant=_no_constant), "the JSON part")
    _need(str(_object(doc.get("asset"), "asset").get("version")).startswith("2."), "asset.version is not 2")
    _need(not doc.get("extensionsRequired"), "needs an extension")
    return doc, binary


def _views(doc: dict, binary: bytes) -> list[tuple[int, int, object]]:
    """(offset, length, stride or None) of each buffer view."""
    buffers = _objects(doc, "buffers")
    _need(len(buffers) <= 1, "more than one buffer")
    size = 0
    if buffers:
        _need("uri" not in buffers[0], "a buffer outside the file")
        size = _natural(buffers[0].get("byteLength"), "buffer.byteLength")
        _need(size <= len(binary), "the buffer is longer than the BIN chunk")
    views = []
    for view in _objects(doc, "bufferViews"):
        _index(view.get("buffer"), len(buffers), "bufferView.buffer")
        offset = _natural(view.get("byteOffset", 0), "bufferView.byteOffset")
        length = _natural(view.get("byteLength"), "bufferView.byteLength")
        _need(offset + length <= size, "a buffer view past the end of the buffer")
        views.append((offset, length, view.get("byteStride")))
    return views


def _arrays(doc: dict, binary: bytes, views: list) -> tuple[np.ndarray, ...]:
    arrays = []
    for accessor in _objects(doc, "accessors"):
        _need("sparse" not in accessor, "a sparse accessor")
        offset, length, stride = views[_index(accessor.get("bufferView"), len(views), "accessor.bufferView")]
        start = _natural(accessor.get("byteOffset", 0), "accessor.byteOffset")
        kind = accessor.get("componentType")
        _need(type(kind) is int and kind in _COMPONENTS, f"component type {kind!r}")
        dtype = np.dtype(_COMPONENTS[kind])
        width = _WIDTHS.get(accessor.get("type"))
        _need(width is not None, f"accessor type {accessor.get('type')!r}")
        count = _natural(accessor.get("count"), "accessor.count")
        element = width * dtype.itemsize
        _need(stride is None or stride == element, "a strided buffer view")
        _need(count > 0 and start + count * element <= length, "an accessor past the end of its view")
        values = np.frombuffer(binary, dtype, count * width, offset + start).copy()
        arrays.append(values if width == 1 else values.reshape(count, width))
    return tuple(arrays)


def _images(doc: dict, binary: bytes, views: list) -> tuple[bytes, ...]:
    images = []
    for image in _objects(doc, "images"):
        _need("uri" not in image, "an image outside the file")
        offset, length, _ = views[_index(image.get("bufferView"), len(views), "image.bufferView")]
        images.append(binary[offset:offset + length])
    return tuple(images)


def _materials(doc: dict, images: int) -> None:
    samplers = len(_objects(doc, "samplers"))
    textures = _objects(doc, "textures")
    for texture in textures:
        _ref(texture, "source", images, "texture")
        _ref(texture, "sampler", samplers, "texture")
    for material in _objects(doc, "materials"):
        pbr = _object(material.get("pbrMetallicRoughness", {}), "pbrMetallicRoughness")
        for owner, keys in ((material, _MATERIAL_TEXTURES), (pbr, _PBR_TEXTURES)):
            for key in keys:
                if key in owner:
                    _index(_object(owner[key], key).get("index"), len(textures), key)


def _meshes(doc: dict, arrays: tuple) -> list[list[np.ndarray]]:
    """Checks every primitive; gives the joint arrays of each mesh."""
    materials = len(_objects(doc, "materials"))
    joints = []
    for mesh in _objects(doc, "meshes"):
        joints.append([])
        for primitive in _objects(mesh, "primitives"):
            attributes = _object(primitive.get("attributes"), "attributes")
            counts = set()
            for name, accessor in attributes.items():
                array = arrays[_index(accessor, len(arrays), name)]
                counts.add(len(array))
                if name.startswith("JOINTS_"):
                    _need(array.dtype.kind == "u", f"{name} are not unsigned integers")
                    joints[-1].append(array)
            _need(len(counts) <= 1, "attributes of different lengths")
            for target in _objects(primitive, "targets"):
                for name, accessor in target.items():
                    _index(accessor, len(arrays), name)
            _ref(primitive, "material", materials, "primitive")
            if _ref(primitive, "indices", len(arrays), "primitive") is not None:
                indices = arrays[primitive["indices"]]
                _need(indices.ndim == 1 and indices.dtype.kind == "u", "indices are not unsigned scalars")
                _need(int(indices.max()) < max(counts, default=0), "a vertex index past the last vertex")
    return joints


def _nodes(doc: dict, arrays: tuple, joints: list) -> None:
    nodes = _objects(doc, "nodes")
    skins = _objects(doc, "skins")
    cameras = len(_objects(doc, "cameras"))
    for skin in skins:
        members = _list(skin, "joints")
        for joint in members:
            _index(joint, len(nodes), "skin joint")
        _ref(skin, "skeleton", len(nodes), "skin")
        if _ref(skin, "inverseBindMatrices", len(arrays), "skin") is not None:
            matrices = arrays[skin["inverseBindMatrices"]]
            _need(matrices.shape[1:] == (16,) and len(matrices) >= len(members), "not one matrix per joint")
    parents: list[int | None] = [None] * len(nodes)
    for number, node in enumerate(nodes):
        for child in _list(node, "children"):
            _need(parents[_index(child, len(nodes), "child")] is None, "a node with two parents")
            parents[child] = number
        _ref(node, "camera", cameras, "node")
        mesh = _ref(node, "mesh", len(joints), "node")
        skin = _ref(node, "skin", len(skins), "node")
        if mesh is not None and skin is not None:
            for array in joints[mesh]:
                _need(int(array.max()) < len(skins[skin]["joints"]), "a joint index past the skin's last joint")
    _need_trees(parents)
    scenes = _objects(doc, "scenes")
    for scene in scenes:
        for node in _list(scene, "nodes"):
            _index(node, len(nodes), "scene node")
    _ref(doc, "scene", len(scenes), "the file")


def _need_trees(parents: list) -> None:
    """No node is below itself, so a reader may walk up from any node."""
    rooted: set[int] = set()
    for node in range(len(parents)):
        path: set[int] = set()
        while node is not None and node not in rooted:
            _need(node not in path, "a node below itself")
            path.add(node)
            node = parents[node]
        rooted |= path


def _animations(doc: dict, accessors: int) -> None:
    nodes = len(_list(doc, "nodes"))
    for animation in _objects(doc, "animations"):
        samplers = _objects(animation, "samplers")
        for sampler in samplers:
            _index(sampler.get("input"), accessors, "sampler.input")
            _index(sampler.get("output"), accessors, "sampler.output")
        for channel in _objects(animation, "channels"):
            _index(channel.get("sampler"), len(samplers), "channel.sampler")
            _ref(_object(channel.get("target"), "channel.target"), "node", nodes, "channel.target")
