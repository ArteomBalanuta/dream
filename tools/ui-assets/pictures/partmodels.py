"""Today's part models and the tables beside them, read from the text of the C# catalogues and the unit shapes.

The path-taking functions serve the sheets in tests/; the tool reads through a `Read`, which notes what it used.
"""
import re
from pathlib import Path
from typing import Callable, NamedTuple

import numpy as np

Read = Callable[[str], bytes]  # a path from the repository root: "dream/...", "tools/ui-assets/..."

_ACTORS = "dream/Rendering/Actors"
ARMOUR = f"{_ACTORS}/ArmourMeshCatalog.cs"
WEAPONS = f"{_ACTORS}/WeaponMeshCatalog.cs"
SURFACES = f"{_ACTORS}/EquipmentSurface.cs"
TINTS = f"{_ACTORS}/EquipmentTintCatalog.cs"
HELD_SCALE = f"{_ACTORS}/HeldItemScale.cs"
SETS = "dream/Rendering/Equipment/PartEquipment.cs"
RENDERER = f"{_ACTORS}/WornArmourRenderer.cs"
SHAPES = "tools/ui-assets/pictures/shapes"
CATALOGUES = ((ARMOUR, "ArmourMaterial"), (WEAPONS, "WeaponMaterial"))


class Model(NamedTuple):
    kind: str    # of armour the ArmourMount, of a held item "Hand" or "Shield"
    parts: list  # (centre, size, material, {"pitch", "roll", "yaw", "shape"}), as the catalogue's Box(...)


def text(data: bytes) -> str:
    return data.decode("utf-8-sig").replace("\r\n", "\n")


def _number(word: str) -> float:
    return float(word.strip().rstrip("f"))


def _vectors(source: str, head: str, enum_name: str, size: int) -> dict:
    """The arms `Enum.Name => new VectorN(...)` of the switch that follows `head`."""
    start = source.find(head)
    if start < 0:
        return {}
    block = source[start:source.index("};", start)]
    found = re.finditer(rf"{enum_name}\.(\w+)\s*=>\s*new Vector{size}\(([^)]*)\)", block)
    return {m.group(1): np.array([_number(word) for word in m.group(2).split(",")][:3]) for m in found}


def palette(source: str, enum_name: str) -> dict:
    return _vectors(source, f"BaseColor({enum_name} material)", enum_name, 4)


def glows(source: str, enum_name: str) -> dict:
    """The materials that glow; the others are not named."""
    return _vectors(source, f"Emissive({enum_name} material)", enum_name, 3)


def catalogue(source: str, enum_name: str) -> dict[str, Model]:
    """Every Add(...), Hand(...) and Shield(...) block by visual id, in the order of the file."""
    source = re.sub(r"//[^\n]*", "", source)
    # `const ArmourMaterial Iron = ArmourMaterial.DarkIron;` lets a block write a short name
    aliases = dict(re.findall(rf"const\s+{enum_name}\s+(\w+)\s*=\s*{enum_name}\.(\w+)\s*;", source))
    models = {}
    blocks = r'\b(Add|Hand|Shield)\(\s*"((?:worn|held)\.[a-z]+\.[a-z0-9-]+)"(.*?)\);[ \t]*\n'
    for block in re.finditer(blocks, source, re.S):
        call, name, body = block.groups()
        parts = []
        for box in re.finditer(r"\bBox\(([^()]*)\)", body):
            words = [word.strip() for word in box.group(1).split(",")]
            numbers = [_number(word) for word in words[:6]]
            material = words[6].split(".")[-1]
            how = {"pitch": 0.0, "roll": 0.0, "yaw": 0.0, "shape": "Box"}
            for word in words[7:]:
                key, value = (half.strip() for half in word.split(":", 1))
                how[key] = value.split(".")[-1] if key == "shape" else _number(value)
            parts.append((np.array(numbers[:3]), np.array(numbers[3:]), aliases.get(material, material), how))
        if call == "Add":
            kind = re.search(r"ArmourMount\.(\w+)", body).group(1)
        else:
            kind = call
        models[name] = Model(kind, parts)
    return models


def obj(source: str) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Points, normals and triangles of a unit shape, as EquipmentShapeLibraryTests dumps them."""
    rows = {"v": [], "vn": [], "f": []}
    for line in source.splitlines():
        words = line.split()
        if words and words[0] in rows:
            corner = (lambda word: int(word.split("/")[0]) - 1) if words[0] == "f" else float
            rows[words[0]].append([corner(word) for word in words[1:4]])
    return np.array(rows["v"]), np.array(rows["vn"]), np.array(rows["f"], dtype=np.int64)


# for the sheets ------------------------------------------------------------------------------

def read_palette(path, enum_name):
    return palette(text(Path(path).read_bytes()), enum_name)


def read_models(path, enum_name):
    """(visual id, parts) of every model of a catalogue."""
    return [(name, model.parts) for name, model in catalogue(text(Path(path).read_bytes()), enum_name).items()]


def load_obj(path):
    return obj(text(Path(path).read_bytes()))


# for the tool --------------------------------------------------------------------------------

def known(read: Read) -> list[str]:
    """The ids that have a part model."""
    return sorted(name for path, enum_name in CATALOGUES for name in catalogue(text(read(path)), enum_name))


def members(read: Read) -> dict[str, list[str]]:
    """set -> all its ids, in the order of PartEquipment.Sets."""
    blocks = re.findall(r'\(\s*"([a-z]+)",\s*"[^"]*",\s*\[(.*?)\]', text(read(SETS)), re.S)
    return {name: re.findall(r'"(worn\.[a-z]+\.[a-z0-9-]+)"', body) for name, body in blocks}


def sets(read: Read) -> dict[str, dict[str, str]]:
    """set -> slot (as a manifest names it) -> id; of two items for one slot the first by id."""
    found = {}
    for name, ids in members(read).items():
        pieces = found[name] = {}
        for item in sorted(ids):
            pieces.setdefault(item.split(".")[1].capitalize(), item)
    return found


def tier(read: Read, name: str) -> str:
    """The tier EquipmentTintCatalog gives an id; Common for one it does not name."""
    return dict(re.findall(r'\["([^"]+)"\]\s*=\s*EquipmentTier\.(\w+)', text(read(TINTS)))).get(name, "Common")


def surfaces(read: Read, enum_name: str) -> dict[str, tuple[float, float, float]]:
    """material -> (metal, roughness, share of the tint's accent)."""
    found = re.finditer(rf"{enum_name}\.(\w+)\s*=>\s*new EquipmentSurface\(([^)]*)\)", text(read(SURFACES)))
    result = {}
    for match in found:
        words = match.group(2).split(",")
        metal, roughness, _, accent = (_number(word) for word in words[:4])
        result[match.group(1)] = (metal, roughness, accent)
    return result


def shapes(read: Read) -> Callable[[str], tuple]:
    """The unit shape of a name, each file read once."""
    loaded = {}

    def shape(name: str):
        if name not in loaded:
            loaded[name] = obj(text(read(f"{SHAPES}/{name}.txt")))
        return loaded[name]

    return shape
