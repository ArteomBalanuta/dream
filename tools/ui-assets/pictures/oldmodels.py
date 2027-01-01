"""The old rigid models: the player and villagers with their gear on their nodes, and the drops.

They are glTF files of one node per body part, unskinned, drawn with a texture times a base colour factor.
"""
import json
import re

import numpy as np

import artkit.glb
import artkit.store
from pictures import assets, partmodels, standins

PLAYER = "dream/animations/players/player-grim.glb"
CONTENT = "dream/config/content/items.json"
DROPS = "dream/Rendering/Drops/GroundDropCatalog.cs"

# mount -> the nodes of the old figure, the left side first, as WornArmourRenderer.Draw hangs the armour
_NODES = {"Head": ("head",), "Arms": ("arm-left", "arm-right"), "Legs": ("leg-left", "leg-right"),
          "Feet": ("leg-left", "leg-right")}


def _local(node: dict) -> np.ndarray:
    """A node's own matrix, points as columns."""
    if "matrix" in node:
        return np.array(node["matrix"], float).reshape(4, 4).T
    x, y, z, w = node.get("rotation", (0, 0, 0, 1))
    turn = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    matrix = np.eye(4)
    matrix[:3, :3] = turn * node.get("scale", (1, 1, 1))
    matrix[:3, 3] = node.get("translation", (0, 0, 0))
    return matrix


def _places(nodes: list) -> list[np.ndarray]:
    """The matrix of each node at rest, in the model."""
    parent = {child: number for number, node in enumerate(nodes) for child in node.get("children", ())}

    def place(number: int) -> np.ndarray:
        own = _local(nodes[number])
        return place(parent[number]) @ own if number in parent else own

    return [place(number) for number in range(len(nodes))]


def _textures(found, material: dict) -> dict:
    surface = material.get("pbrMetallicRoughness", {})
    factor = np.array(surface.get("baseColorFactor", (1, 1, 1, 1))[:3])
    if "baseColorTexture" in surface:
        image = found.doc["textures"][surface["baseColorTexture"]["index"]]["source"]
        colours = artkit.store.pixels(found.images[image])[..., :3] / 255
    else:
        colours = np.ones((1, 1, 3))

    def bytes_of(values) -> np.ndarray:
        return np.round(np.clip(values, 0, 1) * 255).astype(np.uint8)

    textures = {"base": bytes_of(colours * factor),
                "surface": bytes_of([[(1, surface.get("roughnessFactor", 1), surface.get("metallicFactor", 1), 0)]])}
    glow = material.get("emissiveFactor", (0, 0, 0))
    if any(glow):
        textures["glow"] = bytes_of([[glow]])
    return textures


def rigid(read: partmodels.Read, path: str) -> list[assets.Part]:
    """An old GLB at rest, one part for each primitive."""
    found = artkit.glb.parse(read(path))
    doc = found.doc
    textures = [_textures(found, material) for material in doc.get("materials", ())]
    parts = []
    for node, place in zip(doc["nodes"], _places(doc["nodes"])):
        if "mesh" not in node:
            continue
        linear = place[:3, :3]
        for primitive in doc["meshes"][node["mesh"]]["primitives"]:
            attributes = primitive["attributes"]
            points = found.arrays[attributes["POSITION"]].astype(float)
            normals = found.arrays[attributes["NORMAL"]].astype(float) @ np.linalg.inv(linear)
            uvs = (found.arrays[attributes["TEXCOORD_0"]].astype(float) if "TEXCOORD_0" in attributes
                   else np.zeros((len(points), 2)))
            parts.append(assets.Part(
                points @ linear.T + place[:3, 3], normals / np.linalg.norm(normals, axis=1, keepdims=True), uvs,
                found.arrays[primitive["indices"]].astype(np.int64).reshape(-1, 3),
                textures[primitive["material"]], None, two_sided=True))
    return parts


def worn(read: partmodels.Read, names: list[str], path: str = PLAYER) -> list[assets.Part]:
    """The part models of worn items on the nodes of an old figure at rest."""
    nodes = artkit.glb.parse(read(path)).doc["nodes"]
    places = {node.get("name"): place for node, place in zip(nodes, _places(nodes))}
    source = partmodels.text(read(partmodels.ARMOUR))
    models = partmodels.catalogue(source, "ArmourMaterial")
    colours, shape, offset = standins.paints(read, "ArmourMaterial"), partmodels.shapes(read), standins.arm_offset(read)
    parts = []
    for name in names:
        model = models[name]
        sides = _NODES.get(model.kind, ("torso",))
        pieces = []
        for centre, size, material, how in model.parts:
            for node, side in zip(sides, (1.0, -1.0)):
                attach = (standins.side_attach(side, offset if model.kind == "Arms" else 0.0) if len(sides) == 2
                          else np.eye(4))
                matrix = standins.part_matrix(centre, size, how) @ attach @ places[node].T
                pieces.append((how["shape"], matrix, material, -1))
        built, textures = standins.mesh(name, pieces, colours, shape, bound=False)
        parts.append(assets.Part(built.positions, built.normals, built.uvs, built.faces, textures,
                                 partmodels.tier(read, name)))
    return parts


# drops -----------------------------------------------------------------------------------------

def _chosen(read: partmodels.Read, name: str) -> tuple[str, float]:
    """The file stem and scale GroundDropCatalog gives the first item of the content that shows this id."""
    source = re.sub(r"//[^\n]*", "", partmodels.text(read(DROPS)))
    models = re.findall(r"\w+", re.search(r"enum GroundDropModel\s*\{(.*?)\}", source, re.S).group(1))
    stems = re.findall(r'"(\w+)"', re.search(r"FileStems\s*=\s*\[(.*?)\];", source, re.S).group(1))
    stem = dict(zip(models, stems))
    content = json.loads(partmodels.text(read(CONTENT)))["items"]
    key = next((item["key"] for item in content if item.get("visualId") == name), None)
    for model, scale, keys in re.findall(r"Add\(GroundDropModel\.(\w+),\s*([\d.]+)f,([^;]*)\);", source):
        if key in re.findall(r'"([^"]+)"', keys):
            return stem[model], float(scale)
    for prefix, model in re.findall(r'\("([a-z.]+)",\s*GroundDropModel\.(\w+)\)', source):
        if name.startswith(prefix):
            return stem[model], 1.0
    return stem["Sack"], 1.0


def drop(read: partmodels.Read, name: str) -> tuple[list[assets.Part], float, str]:
    """The old drop of an id: its parts at the catalogue's scale, the scale, and the file's stem."""
    stem, scale = _chosen(read, name)
    parts = rigid(read, f"dream/animations/drops/{stem}.glb")
    return [part._replace(positions=part.positions * scale) for part in parts], scale, stem
