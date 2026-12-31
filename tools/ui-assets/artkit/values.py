"""Canonical JSON, the design hash, seeded noise and the comparison of two versions of an art file.

Every number that goes into a file or a hash is rounded first, and nothing here uses Python's own hashing, so two
processes get the same bytes.
"""
from __future__ import annotations

import hashlib
import json
import math
from typing import Callable, Mapping, Sequence

import numpy as np

from contracts.artkit import Chart, FormatError

# one rounding step of what the writers round
_POSITION = 1e-5
_WEIGHT = 1 / 65535
_OTHER = 1e-6              # times and every other number
_PIXEL = 2                 # of 255: PNG bytes and the last bit of a colour depend on the machine
_SLACK = 1.001             # one step read back from a float is a hair more than one step


def json_bytes(value) -> bytes:
    """Sorted keys, no spaces, floats to 6 digits, one final LF."""
    text = json.dumps(_plain(value), sort_keys=True, separators=(",", ":"), allow_nan=False)
    return (text + "\n").encode("utf-8")


def _plain(value):
    if value is None or isinstance(value, (bool, str)):
        return value
    if isinstance(value, np.bool_):
        return bool(value)
    if isinstance(value, (int, np.integer)):
        return int(value)
    if isinstance(value, (float, np.floating)):
        if not math.isfinite(value):
            raise FormatError(f"json: {value} is not a finite number")
        return round(float(value), 6) + 0.0  # + 0.0 turns -0.0 into 0.0
    if isinstance(value, np.ndarray):
        return _plain(value.tolist())
    if isinstance(value, Mapping):
        if not all(isinstance(key, str) for key in value):
            raise FormatError("json: a key that is no text")
        return {key: _plain(item) for key, item in value.items()}
    if isinstance(value, (list, tuple)):
        return [_plain(item) for item in value]
    raise FormatError(f"json: cannot write a {type(value).__name__}")


def design_hash(charts: Sequence[Chart], textures: Mapping[str, np.ndarray]) -> str:
    """sha256 of the charts in their order, rounded like the files, and of the textures by role."""
    digest = hashlib.sha256()

    def feed(header: list, *arrays: np.ndarray) -> None:
        digest.update(json_bytes(header))  # names and shapes, so no two designs run together
        for array in arrays:
            digest.update(array.tobytes())

    feed([len(charts), len(textures)])
    for chart in charts:
        arrays = (_steps(chart.points, _POSITION), _steps(chart.normals, _OTHER),
                  np.asarray(chart.weights.joints).astype("<i8"), _steps(chart.weights.weights, _WEIGHT))
        feed([chart.name, chart.material, chart.layer, chart.wrap, [a.shape for a in arrays]], *arrays)
    for role in sorted(textures):
        texture = np.asarray(textures[role])
        if texture.dtype != np.uint8:
            raise FormatError(f"texture {role}: {texture.dtype}, not uint8")
        feed([role, texture.shape], texture)
    return digest.hexdigest()


def _steps(values, step: float) -> np.ndarray:
    values = np.asarray(values, dtype=np.float64)
    if not np.isfinite(values).all():
        raise FormatError("design: not a finite number")
    return np.rint(values / step).astype("<i8")


def rng(name: str) -> np.random.Generator:
    """A new generator seeded by sha256 of the name."""
    return np.random.default_rng(int.from_bytes(hashlib.sha256(name.encode("utf-8")).digest(), "big"))


def same_art(a: bytes, b: bytes, suffix: str) -> str | None:
    """None when two versions of a file are the same art, else the first difference found.

    Equal bytes always are. Otherwise .json is compared as values, .png as pixels and .glb as its JSON part, arrays
    and images, each number within one rounding step and each pixel within 2 of 255. Never raises for a broken file.
    """
    from artkit import glb, store

    if a == b:
        return None
    try:
        if suffix == ".json":
            return _values(json.loads(a), json.loads(b), "json", lambda path: _OTHER, single=False)
        if suffix == ".png":
            return _pictures(store.pixels(a), store.pixels(b), "png")
        if suffix == ".glb":
            return _models(glb.parse(a), glb.parse(b), store.pixels)
    except (ValueError, RecursionError) as error:  # FormatError, bad text, bad JSON
        return f"cannot be compared: {error}"
    return "the bytes differ"


def _values(a, b, at: str, step: Callable[[str], float], single: bool) -> str | None:
    """Two parsed JSON values. `single`: the numbers were stored as float32, which adds its own grain."""
    number = (int, float)
    if isinstance(a, number) and isinstance(b, number) and not isinstance(a, bool) and not isinstance(b, bool):
        if a == b:
            return None
        allowed = step(at) * _SLACK
        if single:
            allowed += float(np.spacing(np.float32(min(max(abs(a), abs(b)), 1e30))))
        return None if abs(a - b) <= allowed else f"{at}: {a} != {b}"
    if isinstance(a, dict) and isinstance(b, dict):
        if a.keys() != b.keys():
            return f"{at}: keys {sorted(a.keys() ^ b.keys())} on one side only"
        found = (_values(a[key], b[key], f"{at}.{key}", step, single) for key in a)
        return next((difference for difference in found if difference), None)
    if isinstance(a, list) and isinstance(b, list):
        if len(a) != len(b):
            return f"{at}: {len(a)} != {len(b)} entries"
        found = (_values(x, y, f"{at}[{i}]", step, single) for i, (x, y) in enumerate(zip(a, b)))
        return next((difference for difference in found if difference), None)
    return None if type(a) is type(b) and a == b else f"{at}: {a!r} != {b!r}"


def _pictures(a: np.ndarray, b: np.ndarray, at: str) -> str | None:
    if a.shape != b.shape:
        return f"{at}: {a.shape} != {b.shape} pixels"
    worst = int(np.abs(a.astype(np.int16) - b).max(initial=0))
    return None if worst <= _PIXEL else f"{at}: pixels differ by up to {worst}"


def _layout_free(doc: dict) -> dict:
    """The JSON part without where the data lies: a texture that compresses otherwise moves everything after it."""
    out = {key: value for key, value in doc.items() if key not in ("buffers", "bufferViews", "accessors")}
    out["accessors"] = [{key: value for key, value in accessor.items() if key != "byteOffset"}
                        for accessor in doc.get("accessors", ())]
    out["targets"] = [view.get("target") for view in doc.get("bufferViews", ())]
    return out


def _roles(doc: dict) -> tuple[set, set, set]:
    """The accessors that hold positions, weights and inverse bind matrices."""
    positions, weights = set(), set()
    for mesh in doc.get("meshes", ()):
        for primitive in mesh.get("primitives", ()):
            for name, accessor in primitive["attributes"].items():
                if name == "POSITION":
                    positions.add(accessor)
                elif name.startswith("WEIGHTS_"):
                    weights.add(accessor)
    for animation in doc.get("animations", ()):
        for channel in animation.get("channels", ()):
            if channel["target"].get("path") == "translation":
                positions.add(animation["samplers"][channel["sampler"]]["output"])
    matrices = {skin["inverseBindMatrices"] for skin in doc.get("skins", ()) if "inverseBindMatrices" in skin}
    return positions, weights, matrices


def _models(a, b, pixels: Callable[[bytes], np.ndarray]) -> str | None:
    positions, weights, matrices = _roles(a.doc)
    # the places in the JSON part that hold positions
    moved = tuple(f"glb.accessors[{i}].{end}[" for i in positions for end in ("min", "max"))

    def step(at: str) -> float:
        in_node = at.startswith("glb.nodes[") and ".translation[" in at
        return _POSITION if in_node or at.startswith(moved) else _OTHER

    difference = _values(_layout_free(a.doc), _layout_free(b.doc), "glb", step, single=True)
    if difference:
        return difference
    for number, (x, y) in enumerate(zip(a.arrays, b.arrays)):
        difference = _arrays(x, y, number in positions, number in weights, number in matrices)
        if difference:
            return f"accessor {number}: {difference}"
    for number, (x, y) in enumerate(zip(a.images, b.images)):
        if x != y:
            difference = _pictures(pixels(x), pixels(y), f"image {number}")
            if difference:
                return difference
    return None


def _arrays(a: np.ndarray, b: np.ndarray, position: bool, weight: bool, matrix: bool) -> str | None:
    if a.shape != b.shape or a.dtype != b.dtype:
        return f"{a.dtype}{a.shape} != {b.dtype}{b.shape}"
    x, y = a.astype(np.float64), b.astype(np.float64)
    step = np.full(a.shape, _POSITION if position else _WEIGHT if weight else _OTHER)
    if matrix:
        step[:, 12:15] = _POSITION  # where a column-major matrix keeps its translation
    if a.dtype.kind == "f":
        allowed = step * _SLACK + np.spacing(np.maximum(np.abs(a), np.abs(b)))
    elif weight:  # stored as a share of the type's largest value
        x, y = x / np.iinfo(a.dtype).max, y / np.iinfo(a.dtype).max
        allowed = step * _SLACK
    else:  # indices and joint numbers
        allowed = np.zeros(a.shape)
    wrong = ~((x == y) | (np.abs(x - y) <= allowed))
    if not wrong.any():
        return None
    at = tuple(int(i) for i in np.argwhere(wrong)[0])
    return f"{a[at]} != {b[at]} at {list(at)}, {int(wrong.sum())} values differ"
