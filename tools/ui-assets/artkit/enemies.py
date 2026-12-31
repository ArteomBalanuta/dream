"""The enemies' GLBs as they ship, read and never written."""
from __future__ import annotations

import numpy as np

from contracts.artkit import EnemyModel, FormatError, Mesh, Weights

# what a damaged file can make the decoding raise
_DAMAGE = (KeyError, IndexError, TypeError, ValueError, AttributeError, OverflowError)
_WIDTHS = {"rotation": 4, "translation": 3}


def _require(condition, message: str) -> None:
    if not condition:
        raise FormatError(f"enemy: {message}")


def _at(items, index):
    """`items[index]` for an index from a file: Python's negative indices are refused."""
    _require(type(index) is int and 0 <= index < len(items), f"index {index!r} is out of range")
    return items[index]


def _local(node) -> np.ndarray:
    """The node's matrix in its parent, column vectors."""
    if "matrix" in node:
        return np.asarray(node["matrix"], dtype=np.float64).reshape(4, 4).T
    q = np.asarray(node.get("rotation", (0, 0, 0, 1)), dtype=np.float64)
    length = np.linalg.norm(q)
    _require(length > 0, "a turn of zero length")
    x, y, z, w = q / length
    out = np.eye(4)
    out[:3, :3] = ((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)),
                   (2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)),
                   (2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)))
    out[:3, :3] *= np.asarray(node.get("scale", (1, 1, 1)), dtype=np.float64)
    out[:3, 3] = node.get("translation", (0, 0, 0))
    return out


def _tree(nodes) -> tuple[list[int], dict[int, int]]:
    """All nodes, each after its parent, and the parent of each."""
    above: dict[int, int] = {}
    for i, node in enumerate(nodes):
        for child in node.get("children", []):
            _at(nodes, child)
            _require(child not in above, "a node has two parents")
            above[child] = i
    order: list[int] = []
    waiting = [i for i in range(len(nodes)) if i not in above][::-1]
    while waiting:
        i = waiting.pop()
        order.append(i)
        waiting.extend(nodes[i].get("children", [])[::-1])
    _require(len(order) == len(nodes), "the nodes form a ring")
    return order, above


def _unit_range(array: np.ndarray) -> np.ndarray:
    """Floats as they are; unsigned integers as the shares they stand for."""
    _require(array.dtype.kind in "fu", "an attribute has a type that is not read")
    out = array.astype(np.float64)
    return out if array.dtype.kind == "f" else out / np.iinfo(array.dtype).max


def _rows(array: np.ndarray, rows: int, width: int, what: str) -> np.ndarray:
    _require(array.shape == (rows, width), f"{what} must be {rows} rows of {width}")
    _require(np.isfinite(array).all(), f"{what} is not finite")
    return array


class _Surface:
    """All primitives gathered into one mesh."""

    def __init__(self, glb, joint_numbers: np.ndarray):
        self.glb = glb
        self.joint_numbers = joint_numbers          # skin joint -> index in EnemyModel.joints
        self.positions, self.normals, self.uvs, self.faces = [], [], [], []
        self.joints, self.weights, self.colours, self.parts = [], [], [], []
        self.images: set = set()                    # the base colour image of each primitive, or None
        self.points = self.triangles = 0

    def add(self, primitive, name: str) -> None:
        arrays, doc = self.glb.arrays, self.glb.doc
        attributes = primitive["attributes"]
        _require(primitive.get("mode", 4) == 4 and "targets" not in primitive, "only plain triangles are read")
        _require(not {"COLOR_0", "JOINTS_1", "WEIGHTS_1"} & set(attributes), "vertex colours or a fifth weight")
        position = _at(arrays, attributes["POSITION"]).astype(np.float64)
        count = len(position)
        self.positions.append(_rows(position, count, 3, "POSITION"))
        normal = _at(arrays, attributes["NORMAL"]).astype(np.float64)
        self.normals.append(_rows(normal, count, 3, "NORMAL"))
        uv = attributes.get("TEXCOORD_0")
        self.uvs.append(np.zeros((count, 2)) if uv is None
                        else _rows(_unit_range(_at(arrays, uv)), count, 2, "TEXCOORD_0"))

        joints = _at(arrays, attributes["JOINTS_0"])
        _require(joints.dtype.kind == "u" and joints.shape == (count, 4), "JOINTS_0 must be 4 whole numbers a point")
        _require(int(joints.max(initial=0)) < len(self.joint_numbers), "a joint index is outside the skin")
        weights = _rows(_unit_range(_at(arrays, attributes["WEIGHTS_0"])), count, 4, "WEIGHTS_0")
        total = weights.sum(axis=1, keepdims=True)
        _require((weights >= 0).all() and (total > 0).all(), "a point has no weight or a negative one")
        weights = weights / total
        self.weights.append(weights)
        self.joints.append(np.where(weights > 0, self.joint_numbers[joints.astype(np.int64)], 0))

        index = primitive.get("indices")
        indices = np.arange(count) if index is None else _at(arrays, index)
        _require(indices.dtype.kind in "iu" and indices.ndim == 1 and len(indices) % 3 == 0, "indices are not triangles")
        _require(int(indices.max(initial=0)) < count, "an index is past the last point")
        faces = indices.astype(np.int64).reshape(-1, 3)
        self.faces.append(faces + self.points)

        material = _at(doc["materials"], primitive["material"]) if "material" in primitive else {}
        surface = material.get("pbrMetallicRoughness", {})
        factor = np.asarray(surface.get("baseColorFactor", (1, 1, 1, 1)), dtype=np.float64)
        _require(factor.shape == (4,) and np.isfinite(factor).all(), "a base colour is four numbers")
        self.colours.append(np.tile(factor[:3], (len(faces), 1)))
        texture = surface.get("baseColorTexture")
        if texture is None:
            self.images.add(None)
        else:
            _require(texture.get("texCoord", 0) == 0 and uv is not None, "a texture without its coordinates")
            self.images.add(_at(doc["textures"], texture["index"])["source"])

        self.parts.append((name, self.triangles, self.triangles + len(faces)))
        self.points += count
        self.triangles += len(faces)

    def mesh(self) -> Mesh:
        return Mesh(positions=np.concatenate(self.positions), normals=np.concatenate(self.normals),
                    uvs=np.concatenate(self.uvs), faces=np.concatenate(self.faces),
                    weights=Weights(np.concatenate(self.joints), np.concatenate(self.weights)),
                    parts=tuple(self.parts))

    def texture(self) -> np.ndarray | None:
        """The one base colour image of the model, (H,W,3)."""
        import artkit

        # a model has one texture or none: a face without it would be multiplied with another's
        _require(len(self.images) == 1, "the primitives do not share one texture")
        source = next(iter(self.images))
        if source is None:
            return None
        pixels = artkit.store.pixels(_at(self.glb.images, source))
        if pixels.shape[2] < 3:
            pixels = np.repeat(pixels[:, :, :1], 3, axis=2)
        return np.array(pixels[:, :, :3])


def _clip(animation, arrays, names: dict[int, str]):
    """(times, turns, positions) of one animation; every track has the same times."""
    times = None
    tables: dict[str, dict] = {"rotation": {}, "translation": {}}
    for channel in animation["channels"]:
        sampler = _at(animation["samplers"], channel["sampler"])
        node = channel["target"]["node"]
        _require(node in names, "a track moves a node outside the skeleton")
        path = channel["target"]["path"]
        _require(path in _WIDTHS, f"a {path} track: only turns and positions are read")
        _require(sampler.get("interpolation", "LINEAR") == "LINEAR", "only LINEAR keys are read")
        clock, values = _at(arrays, sampler["input"]), _at(arrays, sampler["output"])
        _require(clock.dtype.kind == "f" and values.dtype.kind == "f", "keys are not floats")
        clock = clock.astype(np.float64)
        if times is None:
            _require(clock.ndim == 1 and len(clock) and np.isfinite(clock).all() and (np.diff(clock) > 0).all(),
                     "times do not ascend")
            times = clock
        _require(np.array_equal(clock, times), "the tracks of a clip have different times")
        _require(names[node] not in tables[path], f"{names[node]} has two {path} tracks")
        tables[path][names[node]] = _rows(values.astype(np.float64), len(times), _WIDTHS[path], names[node])
    _require(times is not None, "a clip without tracks")
    return times, tables["rotation"], tables["translation"]


def _decode(data: bytes) -> EnemyModel:
    import artkit

    glb = artkit.glb.parse(data)
    doc = glb.doc
    nodes = doc["nodes"]
    order, above = _tree(nodes)
    _require(len(doc["skins"]) == 1, "needs exactly one skin")
    skin = doc["skins"][0]

    wanted: set[int] = set()
    for joint in skin["joints"]:
        _at(nodes, joint)
        while joint is not None:
            wanted.add(joint)
            joint = above.get(joint)
    kept = [i for i in order if i in wanted]
    number = {node: j for j, node in enumerate(kept)}
    names = {node: nodes[node]["name"] for node in kept}
    _require(len(set(names.values())) == len(names), "two joints share a name")

    worlds: dict[int, np.ndarray] = {}
    with np.errstate(invalid="ignore"):             # a file's infinities are refused below, by name
        for i in order:
            worlds[i] = worlds[above[i]] @ _local(nodes[i]) if i in above else _local(nodes[i])
    rest = np.stack([worlds[i] for i in kept])
    _require(np.isfinite(rest).all(), "the rest pose is not finite")
    # nodes above the skin carry no points; their bind matrix only has to undo their rest
    inverse_bind = np.linalg.inv(rest)
    bound = [number[j] for j in skin["joints"]]
    _require(len(set(bound)) == len(bound), "a joint is in the skin twice")
    if "inverseBindMatrices" in skin:
        stored = _at(glb.arrays, skin["inverseBindMatrices"]).astype(np.float64)
        stored = _rows(stored, len(bound), 16, "inverseBindMatrices")
        inverse_bind[bound] = stored.reshape(-1, 4, 4).transpose(0, 2, 1)     # the file has columns first
    else:
        inverse_bind[bound] = np.eye(4)

    surface = _Surface(glb, np.asarray(bound, dtype=np.int64))
    for i in order:
        if "mesh" not in nodes[i]:
            continue
        _require(nodes[i].get("skin") == 0, "a mesh that no skin moves")
        mesh = _at(doc["meshes"], nodes[i]["mesh"])
        for primitive in mesh["primitives"]:
            surface.add(primitive, f"{mesh.get('name', 'mesh')}.{len(surface.parts)}")
    _require(surface.parts, "no mesh")

    clips = {}
    for animation in doc.get("animations", []):
        name = animation["name"]
        _require(name not in clips, f"two clips are named {name}")
        clips[name] = _clip(animation, glb.arrays, names)

    return EnemyModel(joints=tuple(names[i] for i in kept),
                      parents=tuple(number[above[i]] if i in above else -1 for i in kept),
                      rest=rest, inverse_bind=inverse_bind, mesh=surface.mesh(),
                      colour=np.concatenate(surface.colours), texture=surface.texture(), clips=clips)


def read_enemy(data: bytes) -> EnemyModel:
    """LINEAR keys, turns and positions; anything else is a FormatError."""
    try:
        return _decode(data)
    except FormatError:
        raise
    except _DAMAGE as error:
        raise FormatError(f"enemy: not an enemy model ({type(error).__name__}: {error})") from error
