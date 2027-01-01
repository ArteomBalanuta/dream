"""GLB files as the forge reads and writes them: nodes, arrays, the joints of a clip file and a finished model posed.

Axes as in the GLBs: y up, +z ahead, +x the enemy's left.
"""
import json
import struct

import numpy as np

from contracts.artkit import ArtError

COMPONENTS = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}
WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def unit(vectors):
    """The vectors at length 1; a vector of no length stays one."""
    return vectors / np.maximum(np.linalg.norm(vectors, axis=-1, keepdims=True), 1e-12)


def pack_glb(document, binary):
    """The bytes of a GLB with this JSON and this binary chunk."""
    text = json.dumps(document, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    binary = bytes(binary) + b"\0" * (-len(binary) % 4)
    head = struct.pack("<4sIIII", b"glTF", 2, 28 + len(text) + len(binary), len(text), 0x4E4F534A)
    return head + text + struct.pack("<II", len(binary), 0x004E4942) + binary


class Glb:
    """A GLB with its arrays: the nodes, their rest pose and the clips."""

    def __init__(self, data):
        if len(data) < 28 or data[:4] != b"glTF":
            raise ArtError("not a GLB")
        try:
            length = struct.unpack_from("<I", data, 12)[0]
            self.doc = json.loads(data[20:20 + length])
            nodes = self.doc["nodes"]
            self.names = [node["name"] for node in nodes]
        except (ValueError, KeyError, TypeError) as error:
            raise ArtError(f"not a GLB with named nodes ({error})") from error
        self.binary = data[28 + length:]
        self.parent = [-1] * len(nodes)
        for number, node in enumerate(nodes):
            for child in node.get("children", ()):
                if self.parent[child] >= 0:
                    raise ArtError(f"node {self.names[child]} has two parents")
                self.parent[child] = number
        self.moved = np.array([node.get("translation", (0, 0, 0)) for node in nodes], float)
        self.turned = np.array([node.get("rotation", (0, 0, 0, 1)) for node in nodes], float)
        self.scaled = np.array([node.get("scale", (1, 1, 1)) for node in nodes], float)
        self.order = []
        todo = [number for number in range(len(nodes)) if self.parent[number] < 0][::-1]
        while todo:
            number = todo.pop()
            self.order.append(number)
            todo += nodes[number].get("children", ())[::-1]
        if len(self.order) != len(nodes):      # with one parent at most, only a ring is out of the roots' reach
            raise ArtError("the nodes form a ring")

    def array(self, number):
        """The values of an accessor, (count, width)."""
        accessor = self.doc["accessors"][number]
        view = self.doc["bufferViews"][accessor["bufferView"]]
        width = WIDTHS[accessor["type"]]
        kind = np.dtype(COMPONENTS[accessor["componentType"]])
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        values = np.frombuffer(self.binary, kind, accessor["count"] * width, start).reshape(accessor["count"], width)
        if accessor.get("normalized"):
            return values / np.iinfo(kind).max
        return values.astype(float) if kind.kind == "f" else values.astype(np.int64)

    def clip(self, name):
        """The animation of this name, or of this name behind a `|`; None when the file has none."""
        clips = self.doc.get("animations", ())
        found = next((clip for clip in clips if clip["name"] == name), None)
        return found or next((clip for clip in clips if clip["name"].split("|")[-1] == name), None)

    def world(self, turned=None, moved=None):
        """Each node's matrix in the file's space, for these local turns and places or those at rest."""
        turned = self.turned if turned is None else turned
        moved = self.moved if moved is None else moved
        x, y, z, w = turned.T
        matrices = np.zeros((len(turned), 4, 4))
        matrices[:, 3, 3] = 1
        rows = [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w),
                2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w),
                2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]
        matrices[:, :3, :3] = np.stack(rows, 1).reshape(-1, 3, 3) * self.scaled[:, None]
        matrices[:, :3, 3] = moved
        for number in self.order:
            if self.parent[number] >= 0:
                matrices[number] = matrices[self.parent[number]] @ matrices[number]
        return matrices


class Joints:
    """The joints of a clip file in their rest pose.

    `height` is the height the enemy is drawn at, `authored` the height of its file; their quotient is the scale.
    `leave_out` names nodes the model does not take over; `needs` the joints the enemy's form asks for.
    """

    def __init__(self, glb, authored, height, leave_out=(), needs=()):
        self.glb = glb
        self.scale = height / authored
        self.leave_out = tuple(leave_out)
        self.names = list(glb.names)
        self.index = {name: number for number, name in enumerate(self.names)}
        missing = [name for name in needs if name not in self.index]
        if missing:
            raise ArtError(f"no joint {', '.join(missing)}")
        self.rest = glb.world()
        self.at = {name: self.rest[number][:3, 3] * self.scale for name, number in self.index.items()}


def blend_turns(first, second, share):
    """Between two quaternions, the short way, at length 1."""
    dot = (first * second).sum(-1)
    second = np.where(dot < 0, -1, 1)[..., None] * second
    return unit(first * (1 - share) + second * share)


class Actor:
    """A finished model posed by a clip, without its colours.

    `clips` are further GLBs whose clips move the nodes of the same names; a later one wins over an earlier one.
    """

    def __init__(self, data, scale, clips=()):
        self.glb = Glb(data)
        self.scale = scale
        self.sources = [self.glb, *clips]
        skin = self.glb.doc["skins"][0]
        self.joints = np.array(skin["joints"])
        self.inverse_binds = self.glb.array(skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
        places, joints, weights = [], [], []
        for node in self.glb.doc["nodes"]:
            if "mesh" not in node:
                continue
            for primitive in self.glb.doc["meshes"][node["mesh"]]["primitives"]:
                attributes = primitive["attributes"]
                places.append(self.glb.array(attributes["POSITION"]))
                joints.append(self.glb.array(attributes["JOINTS_0"]).astype(int))
                shares = self.glb.array(attributes["WEIGHTS_0"])
                weights.append(shares / shares.sum(1, keepdims=True))
        self.places = np.concatenate(places)
        self.point_joints = np.concatenate(joints)
        self.weights = np.concatenate(weights)

    def pose(self, name, time):
        """The skin's matrices at a time of a clip, which does not loop."""
        glb = self.glb
        for source in self.sources[::-1]:
            clip = source.clip(name)
            if clip:
                break
        else:
            raise ArtError(f"no clip {name}")
        numbers = {node: number for number, node in enumerate(glb.names)}
        turned, moved = glb.turned.copy(), glb.moved.copy()
        length = max(source.array(sampler["input"])[-1, 0] for sampler in clip["samplers"])
        time = min(time, length)
        for channel in clip["channels"]:
            node = numbers.get(source.names[channel["target"]["node"]])
            sampler = clip["samplers"][channel["sampler"]]
            if node is None:
                continue
            times = source.array(sampler["input"])[:, 0]
            values = source.array(sampler["output"])
            first = min(max(int(np.searchsorted(times, time, "right")) - 1, 0), len(times) - 1)
            second = min(first + 1, len(times) - 1)
            share = 0.0 if second == first else (time - times[first]) / (times[second] - times[first])
            if channel["target"]["path"] == "rotation":
                turned[node] = blend_turns(values[first], values[second], share)
            elif channel["target"]["path"] == "translation":
                moved[node] = values[first] * (1 - share) + values[second] * share
        return (glb.world(turned, moved)[self.joints] @ self.inverse_binds)[:, :3].copy()

    def posed(self, matrices):
        """The points' places for the matrices of `pose`, in world units."""
        blend = np.einsum("vk,vkab->vab", self.weights, matrices[self.point_joints])
        return (np.einsum("vab,vb->va", blend[:, :, :3], self.places) + blend[:, :, 3]) * self.scale
