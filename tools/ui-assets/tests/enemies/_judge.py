"""What a finished enemy model is held to, read from its file alone: a GLB reader of its own, posing, the rules.

Nothing here knows how the forge works. A rule returns a list of findings, each "<rule>: what is wrong".
"""
import io
import json
import math
import struct

import numpy as np
from PIL import Image

import enginelook
from contracts import actor_look
from contracts.artkit import raster

CEILING = .42                   # base colour, 99.9th percentile
MOST_JOINTS = 32
MOST_TEXTURE = 512
DEEPEST = .016                  # world units below the ground
MOMENTS = 61                    # of each movement
BRIGHT = .25                    # weighted brightness of the finished pixel
SIDES = tuple(range(0, 360, 30))
LUMINANCE = np.array((.2126, .7152, .0722))
PIXELS = 1024 / (2 * 18 * math.tan(math.radians(17.5)))     # in one world unit, at the game's size
COMPONENTS = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}
WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def split(data):
    """The JSON and the binary chunk of a GLB."""
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length]), bytes(data[28 + length:])


def join(document, binary):
    """A GLB of the two chunks."""
    binary += b"\0" * (-len(binary) % 4)
    document["buffers"] = [{"byteLength": len(binary)}]
    text = json.dumps(document, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    head = struct.pack("<4sIIII", b"glTF", 2, 28 + len(text) + len(binary), len(text), 0x4E4F534A)
    return head + text + struct.pack("<II", len(binary), 0x004E4942) + binary


def unit(vectors):
    return vectors / np.maximum(np.linalg.norm(vectors, axis=-1, keepdims=True), 1e-12)


class Model:
    """A GLB: its nodes, parts, skin, textures and clips."""

    def __init__(self, data):
        self.size = len(data)
        self.doc, self.binary = split(data)
        nodes = self.doc["nodes"]
        self.names = [node["name"] for node in nodes]
        self.parents = [-1] * len(nodes)
        for number, node in enumerate(nodes):
            for child in node.get("children", ()):
                self.parents[child] = number
        self.moved = np.array([node.get("translation", (0, 0, 0)) for node in nodes], float)
        self.turned = np.array([node.get("rotation", (0, 0, 0, 1)) for node in nodes], float)
        self.scaled = np.array([node.get("scale", (1, 1, 1)) for node in nodes], float)
        self.order = [number for number in range(len(nodes)) if self.parents[number] < 0]
        for number in self.order:
            self.order.extend(nodes[number].get("children", ()))

    def array(self, number):
        accessor = self.doc["accessors"][number]
        view = self.doc["bufferViews"][accessor["bufferView"]]
        width = WIDTHS[accessor["type"]]
        kind = np.dtype(COMPONENTS[accessor["componentType"]])
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        values = np.frombuffer(self.binary, kind, accessor["count"] * width, start).reshape(-1, width)
        if accessor.get("normalized"):
            return values / np.iinfo(kind).max
        return values.astype(float if kind.kind == "f" else np.int64)

    def image(self, texture):
        view = self.doc["bufferViews"][self.doc["images"][self.doc["textures"][texture]["source"]]["bufferView"]]
        start = view.get("byteOffset", 0)
        return Image.open(io.BytesIO(self.binary[start:start + view["byteLength"]])).convert("RGB")

    def parts(self):
        """Name of each mesh node to its primitives, each a dict of arrays."""
        found = {}
        for node in self.doc["nodes"]:
            if "mesh" not in node:
                continue
            primitives = []
            for primitive in self.doc["meshes"][node["mesh"]]["primitives"]:
                arrays = {name: self.array(number) for name, number in primitive["attributes"].items()}
                arrays["faces"] = self.array(primitive["indices"]).reshape(-1, 3)
                primitives.append(arrays)
            found[node["name"]] = primitives
        return found

    def world(self, moved=None, turned=None):
        moved = self.moved if moved is None else moved
        turned = self.turned if turned is None else turned
        x, y, z, w = turned.T
        matrices = np.zeros((len(turned), 4, 4))
        matrices[:, 3, 3] = 1
        rows = [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w),
                2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w),
                2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]
        matrices[:, :3, :3] = np.stack(rows, 1).reshape(-1, 3, 3) * self.scaled[:, None]
        matrices[:, :3, 3] = moved
        for number in self.order:
            if self.parents[number] >= 0:
                matrices[number] = matrices[self.parents[number]] @ matrices[number]
        return matrices

    def binds(self):
        skin = self.doc["skins"][0]
        return np.array(skin["joints"]), self.array(skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)


def movements(sources):
    """Name of each movement to (file, clip); of two with one name the later file wins."""
    found = {}
    for source in sources:
        for clip in source.doc.get("animations", ()):
            found[clip["name"]] = (source, clip)
    return found


def length_of(source, clip):
    return max(float(source.array(sampler["input"])[-1, 0]) for sampler in clip["samplers"])


def skin_matrices(model, source, clip, time):
    """The skin's matrices at a time of a clip, which moves the nodes of the same names."""
    moved, turned = model.moved.copy(), model.turned.copy()
    numbers = {name: number for number, name in enumerate(model.names)}
    for channel in clip["channels"]:
        node = numbers.get(source.names[channel["target"]["node"]])
        if node is None:
            continue
        sampler = clip["samplers"][channel["sampler"]]
        times = source.array(sampler["input"])[:, 0]
        values = source.array(sampler["output"])
        first = min(max(int(np.searchsorted(times, time, "right")) - 1, 0), len(times) - 1)
        second = min(first + 1, len(times) - 1)
        share = 0.0 if second == first else (time - times[first]) / (times[second] - times[first])
        start, end = values[first], values[second]
        if channel["target"]["path"] == "rotation":
            end = -end if (start * end).sum() < 0 else end
            turned[node] = unit(start * (1 - share) + end * share)
        elif channel["target"]["path"] == "translation":
            moved[node] = start * (1 - share) + end * share
    joints, inverse = model.binds()
    return (model.world(moved, turned)[joints] @ inverse)[:, :3]


def posed(primitive, matrices):
    """Places and normals of a primitive's points, in the file's units."""
    weights = primitive["WEIGHTS_0"] / primitive["WEIGHTS_0"].sum(1, keepdims=True)
    blend = np.einsum("vk,vkab->vab", weights, matrices[primitive["JOINTS_0"]])
    places = np.einsum("vab,vb->va", blend[:, :, :3], primitive["POSITION"]) + blend[:, :, 3]
    return places, unit(np.einsum("vab,vb->va", blend[:, :, :3], primitive["NORMAL"]))


def file_faults(model, most_bytes, rest_height=None):
    """The rules of the file itself: size, closed parts, shares, skin, draws, colour, textures, rest height."""
    faults = []
    if model.size > most_bytes:
        faults.append(f"bytes: {model.size:,} of {most_bytes:,}")
    skins = model.doc.get("skins", [])
    if len(skins) != 1:
        return faults + [f"skin: {len(skins)} skins, one wanted"]
    joints, inverse = model.binds()
    if len(joints) > MOST_JOINTS:
        faults.append(f"joints: {len(joints)} of {MOST_JOINTS}")
    if np.abs(inverse @ model.world()[joints] - np.eye(4)).max() >= 1e-4:
        faults.append("bind: the skin is not bound in the rest pose")
    parts = model.parts()
    for name, primitives in parts.items():
        if len(primitives) != 1:
            faults.append(f"draws: {name} has {len(primitives)} draws")
        faults.extend(_mesh_faults(name, primitives, len(joints)))
    base = model.image(model.doc["materials"][0]["pbrMetallicRoughness"]["baseColorTexture"]["index"])
    colour = float(np.percentile(np.asarray(base, float) / 255, 99.9))
    if colour > CEILING:
        faults.append(f"colour: {colour:.3f} above {CEILING}")
    for texture in range(len(model.doc["textures"])):
        width, height = model.image(texture).size
        if any(side & (side - 1) or side > MOST_TEXTURE for side in (width, height)):
            faults.append(f"texture: {width} x {height}, a power of two and at most {MOST_TEXTURE} wanted")
    if rest_height is not None:
        places = next(iter(parts.values()))[0]["POSITION"]
        height = float(places[:, 1].max() - places[:, 1].min())
        if abs(height - rest_height) >= 1e-5:
            faults.append(f"rest-height: {height:.6f} for {rest_height:.6f}")
    return faults


def _mesh_faults(name, primitives, joint_count):
    faults = []
    places = np.concatenate([p["POSITION"] for p in primitives])
    starts = np.cumsum([0] + [len(p["POSITION"]) for p in primitives])
    faces = np.concatenate([p["faces"] + start for p, start in zip(primitives, starts)])
    _, welded = np.unique(places, axis=0, return_inverse=True)
    faces = welded.reshape(-1)[faces]
    faces = faces[(faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 2] != faces[:, 0])]
    edges = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    uses = np.unique(np.sort(edges, 1), axis=0, return_counts=True)[1]
    if (uses % 2).any():
        faults.append(f"open-edge: {name} has {int((uses % 2).sum())} edges with an open side")
    for p in primitives:
        if np.abs(p["WEIGHTS_0"].sum(1) - 1).max() >= .002:
            faults.append(f"shares: {name} has points whose shares do not sum to 1")
        if p["JOINTS_0"].max() >= joint_count:
            faults.append(f"shares: {name} names a joint the skin does not have")
        if not np.isfinite(p["POSITION"]).all() or np.abs(np.linalg.norm(p["NORMAL"], axis=1) - 1).max() >= .01:
            faults.append(f"points: {name} has places or normals that are no such thing")
        if p["TEXCOORD_0"].min() < 0 or p["TEXCOORD_0"].max() > 1:
            faults.append(f"points: {name} has texture places outside the picture")
    return faults


def look_faults(model, looks, most_triangles):
    """Whole looks: every part belongs to one, and a look's parts together stay within the triangles."""
    counts = {name: sum(len(p["faces"]) for p in primitives) for name, primitives in model.parts().items()}
    faults = []
    used = {part for parts in looks.values() for part in parts}
    for part in sorted(set(counts) - used):
        faults.append(f"look-parts: {part} belongs to no look")
    for part in sorted(used - set(counts)):
        faults.append(f"look-parts: a look names {part}, which the file does not have")
    for look, parts in looks.items():
        total = sum(counts.get(part, 0) for part in parts)
        if total > most_triangles:
            faults.append(f"triangles: look {look} has {total:,} of {most_triangles:,}")
    return faults


def lowest_points(model, sources, looks, scale):
    """(look, movement) to (lowest height in world units, time). The points of a part are posed once for all looks."""
    parts = model.parts()
    found = {}
    for name, (source, clip) in movements(sources).items():
        for time in np.linspace(0, length_of(source, clip), MOMENTS):
            matrices = skin_matrices(model, source, clip, float(time))
            low = {part: min(posed(p, matrices)[0][:, 1].min() for p in ps) * scale for part, ps in parts.items()}
            for look, wanted in looks.items():
                height = min(low[part] for part in wanted if part in low)
                if (look, name) not in found or height < found[look, name][0]:
                    found[look, name] = (float(height), float(time))
    return found


def ground_faults(model, sources, looks, scale):
    faults = []
    for (look, name), (height, time) in lowest_points(model, sources, looks, scale).items():
        if height < -DEEPEST:
            faults.append(f"ground: look {look} is {-height * 1000:.1f} mm deep in {name} at {time:.2f} s")
    return faults


def view_matrix(yaw=45.0, pitch=50.0):
    """Rows: right, up and towards the eye of the camera."""
    cy, sy = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    cp, sp = math.cos(math.radians(pitch)), math.sin(math.radians(pitch))
    tilt = np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]])
    return tilt @ np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])


def turn_about_y(degrees):
    c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
    return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def bilinear(picture, places):
    height, width = picture.shape[:2]
    x = places[:, 0] * width - .5
    y = places[:, 1] * height - .5
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    u, v = (x - i)[:, None], (y - j)[:, None]
    left, right = np.clip(i, 0, width - 1), np.clip(i + 1, 0, width - 1)
    top, bottom = np.clip(j, 0, height - 1), np.clip(j + 1, 0, height - 1)
    upper = picture[top, left] * (1 - u) * (1 - v) + picture[top, right] * u * (1 - v)
    return upper + picture[bottom, left] * (1 - u) * v + picture[bottom, right] * u * v


def night_counts(model, sources, idle, looks, scale, box, focus):
    """Look to the bright points of each side: at night, at the game's size, on black ground, no shadow."""
    material = model.doc["materials"][0]
    pbr = material["pbrMetallicRoughness"]

    def picture(slot):
        return np.asarray(model.image(slot["index"]), float) / 255

    base = picture(pbr["baseColorTexture"])
    surface = picture(pbr["metallicRoughnessTexture"])
    glow = picture(material["emissiveTexture"]) if "emissiveTexture" in material else np.zeros((1, 1, 3))
    clips = movements(sources)
    name = next(n for n in clips if n == idle or n.split("|")[-1] == idle)
    matrices = skin_matrices(model, *clips[name], .4 % length_of(*clips[name]))
    parts = model.parts()
    stood = {part: [posed(p, matrices) for p in ps] for part, ps in parts.items()}
    light = actor_look.lights()["night"]
    camera = view_matrix()
    width, height = box
    found = {}
    for look, wanted in looks.items():
        primitives = [(p, s) for part in wanted for p, s in zip(parts[part], stood[part])]
        starts = np.cumsum([0] + [len(p["POSITION"]) for p, _ in primitives])
        faces = np.concatenate([p["faces"] + start for (p, _), start in zip(primitives, starts)])
        uvs = np.concatenate([p["TEXCOORD_0"] for p, _ in primitives])
        places = np.concatenate([s[0] for _, s in primitives]) * scale
        normals = np.concatenate([s[1] for _, s in primitives])
        counts = []
        for side in SIDES:
            turn = turn_about_y(side)
            turned, facing = places @ turn.T, normals @ turn.T
            centre = (camera @ (turn @ np.array(focus)))[:2]
            view = np.eye(4)
            view[0, :3] = camera[0] * PIXELS
            view[1, :3] = -camera[1] * PIXELS
            view[2, :3] = -camera[2]
            view[0, 3] = width / 2 - centre[0] * PIXELS
            view[1, 3] = height / 2 + centre[1] * PIXELS
            triangle, shares, _ = raster(turned, faces, view, width, height)
            hit = triangle >= 0
            corners = faces[triangle[hit]]
            weights = shares[hit][..., None]
            uv = (uvs[corners] * weights).sum(1)
            texel = bilinear(surface, uv)
            seen = actor_look.Surface(
                bilinear(base, uv), unit((facing[corners] * weights).sum(1)),
                (turned[corners] * weights).sum(1) * enginelook.RIG_PER_WORLD, texel[:, 0],
                np.clip(texel[:, 1], .18, 1), texel[:, 2], np.zeros(len(uv)), bilinear(glow, uv))
            colour = actor_look.shade(seen, camera[2], light) if len(uv) else np.zeros((0, 3))
            pixels = np.floor(np.clip(colour, 0, 1) * 255 + .5) / 255
            counts.append(int((pixels @ LUMINANCE > BRIGHT).sum()))
        found[look] = counts
    return found


def night_faults(counts, least):
    return [f"night: look {look} has {min(sides)} bright points on its darkest side, {least} wanted; by side {sides}"
            for look, sides in counts.items() if min(sides) < least]
