"""Shows that the shipped checks refuse a plate cuirass that was made worse.

Each run copies tools/ and dream/ once per variant: untouched, harmless (the same mesh and the same pixels,
written anew) and one per damage. Every variant goes through the same writer and its manifest stays true to
its file, so what tells a damaged copy from the harmless one is the damage alone.

A check refuses a damage when it passed for the untouched and the harmless copy and fails for the damaged one.
A check that already fails for the harmless copy (it compares bytes, or has known problems) refuses it only by
printing a new problem line that names the item.
"""
from __future__ import annotations

import io
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Callable, Mapping, NamedTuple

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[5]
ITEM = "worn.body.plate-cuirass"
ITEMS = "dream/animations/equipment"
CLIPS = "dream/animations/clips"
TESTS = "tools/ui-assets/tests"
NEW_CHECKS = ("equipment", "figure")
OLD_CHECKS = ("check_char.py", "check_drops.py", "check_items.py", "check_loader.py")

PROCESSES = 4          # the machine is shared, so no more checks run side by side
CHECK_SECONDS = 540    # a test file has ten minutes; a check that needs more than nine cannot take part
STANDOFF = .15         # rig units, 6 px at 1440x1024 (.025 a px): a gap between plate and body that a player sees
TOO_LARGE = 1.2        # "20% too large"
TOO_SMALL = .9         # "10% too small"
BIG_TEXTURE = 1024     # pixels; twice what the body slot may have (item_manifest.json)
BRIGHT = 153           # of 255, linear .60; the ceiling of actor_asset.json is .42
BRIGHT_SHARE = .01     # ten times what the 99.9th percentile of that ceiling leaves over
WELD = 1e-5            # rig units; vertices closer than this are one point of the surface
SHOWN = 20             # most lines of a failure message

_TYPES = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


# the file ------------------------------------------------------------------------------------

class Glb:
    """A GLB with one buffer and its images inside it, open for changes."""

    def __init__(self, path: Path):
        data = path.read_bytes()
        assert data[:4] == b"glTF", f"{path}: not a GLB"
        length = struct.unpack_from("<I", data, 12)[0]
        self.doc = json.loads(data[20:20 + length])
        start = 20 + length + 8
        blob = data[start:start + struct.unpack_from("<I", data, 20 + length)[0]]
        self.views = [bytearray(blob[v.get("byteOffset", 0):v.get("byteOffset", 0) + v["byteLength"]])
                      for v in self.doc["bufferViews"]]
        self.images = {}
        for number, image in enumerate(self.doc.get("images", [])):
            assert "bufferView" in image, f"{path}: image {number} is not inside the file"
            picture = Image.open(io.BytesIO(bytes(self.views[image["bufferView"]])))
            self.images[number] = np.array(picture.convert("RGBA") if picture.mode == "P" else picture)

    def _layout(self, number: int):
        accessor = self.doc["accessors"][number]
        view = self.doc["bufferViews"][accessor["bufferView"]]
        kind = np.dtype(_TYPES[accessor["componentType"]]).newbyteorder("<")
        width = _WIDTHS[accessor["type"]]
        stride = view.get("byteStride", kind.itemsize * width)
        offset = accessor.get("byteOffset", 0)
        at = offset + np.arange(accessor["count"])[:, None] * stride + np.arange(width * kind.itemsize)[None, :]
        return self.views[accessor["bufferView"]], kind, width, at

    def read(self, number: int) -> np.ndarray:
        view, kind, width, at = self._layout(number)
        return np.frombuffer(np.frombuffer(bytes(view), np.uint8)[at].tobytes(), kind).reshape(-1, width).copy()

    def write(self, number: int, values: np.ndarray) -> None:
        """`values` may be shorter than the accessor, which then shrinks; never longer."""
        accessor = self.doc["accessors"][number]
        assert len(values) <= accessor["count"], "an accessor cannot grow"
        accessor["count"] = len(values)
        view, kind, width, at = self._layout(number)
        raw = np.asarray(values).reshape(-1, width).astype(kind)
        np.frombuffer(view, np.uint8)[at] = np.frombuffer(raw.tobytes(), np.uint8).reshape(at.shape)

    def primitives(self) -> list[dict]:
        return [p for mesh in self.doc["meshes"] for p in mesh["primitives"]]

    def shared(self, attribute: str) -> list[int]:
        """The accessors of an attribute, each once."""
        return list(dict.fromkeys(p["attributes"][attribute] for p in self.primitives()))

    def positions(self) -> np.ndarray:
        return np.concatenate([self.read(n) for n in self.shared("POSITION")]).astype(np.float64)

    def box(self) -> tuple[np.ndarray, np.ndarray]:
        points = self.positions()
        return points.min(0), points.max(0)

    def move(self, change: Callable[[np.ndarray], np.ndarray]) -> None:
        for number in self.shared("POSITION"):
            points = change(self.read(number).astype(np.float64)).astype(np.float32)
            self.write(number, points)
            self.doc["accessors"][number].update(min=points.min(0).tolist(), max=points.max(0).tolist())

    def faces(self) -> list[np.ndarray]:
        """(F,3) vertex numbers of each primitive."""
        return [self.read(p["indices"]).astype(np.int64).reshape(-1, 3) for p in self.primitives()]

    def triangles(self) -> int:
        return sum(len(f) for f in self.faces())

    def base_images(self) -> dict[int, list[dict]]:
        """Image number of each base colour map -> the primitives painted with it."""
        found: dict[int, list[dict]] = {}
        for primitive in self.primitives():
            material = self.doc["materials"][primitive["material"]]
            texture = material.get("pbrMetallicRoughness", {}).get("baseColorTexture")
            assert texture, f"{ITEM}: a part has no base colour texture"
            found.setdefault(self.doc["textures"][texture["index"]]["source"], []).append(primitive)
        return found

    def texture_width(self) -> int:
        return max(self.images[n].shape[1] for n in self.base_images())

    def save(self, path: Path) -> None:
        for number, pixels in self.images.items():
            out = io.BytesIO()
            Image.fromarray(pixels).save(out, "PNG", compress_level=6)
            self.views[self.doc["images"][number]["bufferView"]] = bytearray(out.getvalue())
        blob = bytearray()
        for view, data in zip(self.doc["bufferViews"], self.views):
            view.update(byteOffset=len(blob), byteLength=len(data))
            blob += data + bytes(-len(data) % 4)
        self.doc["buffers"][0]["byteLength"] = len(blob)
        # four blanks more than needed, so that a file written anew never has the bytes it was read from
        text = json.dumps(self.doc, sort_keys=True).encode()
        text += b" " * (-len(text) % 4 + 4)
        path.write_bytes(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob))
                         + struct.pack("<I4s", len(text), b"JSON") + text
                         + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))


# surface measures ----------------------------------------------------------------------------

def welded(glb: Glb) -> np.ndarray:
    """(F,3) faces of the whole item, with vertices at one place counted as one point."""
    points, faces, first = [], [], 0
    for primitive, own in zip(glb.primitives(), glb.faces()):
        here = glb.read(primitive["attributes"]["POSITION"]).astype(np.float64)
        points.append(here)
        faces.append(own + first)
        first += len(here)
    _, same = np.unique(np.round(np.concatenate(points) / WELD), axis=0, return_inverse=True)
    return same.reshape(-1)[np.concatenate(faces)]


def edge_uses(faces: np.ndarray) -> np.ndarray:
    """(F,3): how many faces share each edge of each face."""
    edges = np.sort(np.stack([faces, np.roll(faces, -1, 1)], 2), axis=2).reshape(-1, 2)
    _, which, count = np.unique(edges, axis=0, return_inverse=True, return_counts=True)
    return count[which.reshape(-1)].reshape(-1, 3)


def open_edges(glb: Glb) -> int:
    return int((edge_uses(welded(glb)) == 1).sum())


def inner_face(glb: Glb) -> int:
    """The largest face with a neighbour on all three edges: without it the surface has a hole."""
    points = np.concatenate([glb.read(p["attributes"]["POSITION"])[f]
                             for p, f in zip(glb.primitives(), glb.faces())]).astype(np.float64)
    area = np.linalg.norm(np.cross(points[:, 1] - points[:, 0], points[:, 2] - points[:, 0]), axis=1)
    inner = (edge_uses(welded(glb)) >= 2).all(1)
    assert inner.any(), f"{ITEM}: no triangle has a neighbour on all three edges, so it is open everywhere"
    return int(np.where(inner, area, -1).argmax())


def drop_faces(glb: Glb, gone: np.ndarray) -> None:
    """Removes the faces marked in `gone`, numbered through all primitives."""
    first = 0
    for primitive, faces in zip(glb.primitives(), glb.faces()):
        keep = ~gone[first:first + len(faces)]
        first += len(faces)
        glb.write(primitive["indices"], faces[keep].reshape(-1, 1))


def covered_texels(glb: Glb, image: int, primitives: list[dict]) -> np.ndarray:
    """(N,2) x, y of texels that the surface shows."""
    height, width = glb.images[image].shape[:2]
    steps = 12
    weights = np.array([(a, b, steps - a - b) for a in range(steps + 1) for b in range(steps + 1 - a)]) / steps
    found = []
    for primitive in primitives:
        uv = glb.read(primitive["attributes"]["TEXCOORD_0"]).astype(np.float64)
        corners = uv[glb.read(primitive["indices"]).astype(np.int64).reshape(-1, 3)]
        found.append(np.einsum("sc,fcd->fsd", weights, corners).reshape(-1, 2))
    texels = np.floor(np.concatenate(found) * (width, height)).astype(np.int64)
    return np.unique(np.clip(texels, 0, (width - 1, height - 1)), axis=0)


def value_at(pixels: np.ndarray, percentile: float) -> float:
    """The given percentile of the largest colour channel, 0..1."""
    return float(np.percentile(pixels[..., :3].max(-1), percentile, method="lower")) / 255


# the damages ---------------------------------------------------------------------------------

def untouched_mesh(glb: Glb) -> None:
    """The harmless change: nothing but being written anew."""


def a_hole(glb: Glb) -> None:
    """A patch is gone: an inner face and every face that touches it. No point moves, so the box stays."""
    faces = welded(glb)
    gone = np.isin(faces, faces[inner_face(glb)]).any(1)
    assert not gone.all(), f"{ITEM}: the hole would take the whole mesh"
    drop_faces(glb, gone)


def one_triangle_less(glb: Glb) -> None:
    gone = np.zeros(glb.triangles(), bool)
    gone[inner_face(glb)] = True
    drop_faces(glb, gone)


def standing_off(glb: Glb) -> None:
    """Points move away from the middle axis by up to STANDOFF, by at most half their way to the box.

    So the box stays, and the inner and outer face of a plate never land on each other.
    """
    low, high = glb.box()
    middle = (low + high) / 2
    farthest = [0.]

    def out(points: np.ndarray) -> np.ndarray:
        away = (points - middle) * (1, 0, 1)
        length = np.linalg.norm(away, axis=1, keepdims=True)
        away = np.divide(away, length, out=np.zeros_like(away), where=length > WELD)
        side = np.where(away > 0, high, low)
        room = np.divide(side - points, away, out=np.full_like(away, np.inf), where=away != 0).min(1)
        step = np.where(np.isfinite(room), np.minimum(STANDOFF, room / 2), 0)
        farthest.append(float(step.max()))
        return points + away * step[:, None]

    glb.move(out)
    assert max(farthest) >= STANDOFF / 2, f"{ITEM}: no point has room to stand off inside the box"


def sized(factor: float) -> Callable[[Glb], None]:
    def change(glb: Glb) -> None:
        low, high = glb.box()
        middle = (low + high) / 2
        glb.move(lambda points: middle + (points - middle) * factor)

    return change


def bound_to_the_pelvis(glb: Glb) -> None:
    """Right at rest, where every joint leaves the mesh in place; wrong as soon as the body moves."""
    assert glb.doc.get("skins"), f"{ITEM}: has no skin"
    names = [glb.doc["nodes"][n].get("name") for n in glb.doc["skins"][0]["joints"]]
    assert "pelvis" in names, f"{ITEM}: its skin has no joint named pelvis"
    for number in glb.shared("JOINTS_0"):
        joints = np.zeros_like(glb.read(number))
        joints[:, 0] = names.index("pelvis")
        glb.write(number, joints)
    for number in glb.shared("WEIGHTS_0"):
        weights = np.zeros_like(glb.read(number))
        weights[:, 0] = 1 if weights.dtype.kind == "f" else np.iinfo(weights.dtype).max
        glb.write(number, weights)


def a_big_texture(glb: Glb) -> None:
    """Every map grows by the same factor, so the maps keep their sizes relative to the base map."""
    factor = BIG_TEXTURE / glb.texture_width()
    for number, pixels in glb.images.items():
        size = (round(pixels.shape[1] * factor), round(pixels.shape[0] * factor))
        glb.images[number] = np.array(Image.fromarray(pixels).resize(size, Image.NEAREST))


def too_bright(glb: Glb) -> None:
    """BRIGHT_SHARE of the base map turns to BRIGHT, on texels that the surface shows."""
    for image, primitives in glb.base_images().items():
        texels = covered_texels(glb, image, primitives)
        pixels = glb.images[image]
        wanted = int(np.ceil(pixels.shape[0] * pixels.shape[1] * BRIGHT_SHARE))
        assert len(texels) >= wanted, f"{ITEM}: only {len(texels)} texels are used, {wanted} needed"
        x, y = texels[:wanted].T
        pixels[y, x, :3] = BRIGHT


# the copies and the checks -------------------------------------------------------------------

def damage(root: Path, change: Callable[[Glb], None]) -> None:
    """Applies `change` to the item below `root` and lets its manifest say what the new file holds."""
    path = root / ITEMS / f"{ITEM}.glb"
    glb = Glb(path)

    def facts() -> dict:
        low, high = glb.box()
        return {"triangles": glb.triangles(), "vertices": len(glb.positions()),
                "texturePixels": glb.texture_width(), "min": low.tolist(), "max": high.tolist()}

    before = facts()
    change(glb)
    after = facts()
    glb.save(path)
    manifest = path.with_suffix(".json")
    doc = json.loads(manifest.read_text(encoding="utf-8"))
    model = doc.get("model", {})
    model.update({k: v for k, v in after.items() if k in model and v != before[k]})
    if "bytes" in model:
        model["bytes"] = path.stat().st_size
    manifest.write_text(json.dumps(doc, indent=1), encoding="utf-8")


def copy_tree(source: Path, target: Path) -> None:
    library = os.path.normcase(source / "dream" / "animations" / "library")

    def ignore(folder: str, names: list[str]) -> list[str]:
        return [n for n in names if n in ("bin", "obj", "__pycache__")
                or os.path.normcase(os.path.join(folder, n)) == library]

    for name in ("tools", "dream"):
        shutil.copytree(source / name, target / name, ignore=ignore)


def new_checks(root: Path) -> list[str]:
    return [p.relative_to(root).as_posix() for folder in NEW_CHECKS
            for p in sorted((root / TESTS / folder).rglob("check_*.py"))]


def old_checks(root: Path) -> list[str]:
    return [f"{TESTS}/{name}" for name in OLD_CHECKS if (root / TESTS / name).is_file()]


class Result(NamedTuple):
    code: int | None            # None: stopped after CHECK_SECONDS
    lines: tuple[str, ...]


def run_check(copy: Path, check: str) -> Result:
    env = {k: v for k, v in os.environ.items() if k not in ("DREAM_ACCEPTANCE", "DREAM_ASSET_ROOT")}
    env.update(PYTHONDONTWRITEBYTECODE="1", PYTHONIOENCODING="utf-8")
    # a file, not a pipe: a worker a stopped check leaves behind would hold a pipe open for ever
    with tempfile.TemporaryFile() as out:
        process = subprocess.Popen([sys.executable, str(copy / check)], cwd=copy, env=env, stdout=out,
                                   stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
        try:
            code = process.wait(CHECK_SECONDS)
        except subprocess.TimeoutExpired:
            if os.name == "nt":
                subprocess.run(["taskkill", "/F", "/T", "/PID", str(process.pid)], capture_output=True)
            process.kill()
            process.wait()
            code = None
        out.seek(0)
        text = out.read().decode("utf-8", "replace")
    for spelling in (str(copy), copy.as_posix()):
        text = text.replace(spelling, "")
    return Result(code, tuple(line.strip() for line in text.splitlines() if line.strip()))


def _without_numbers(line: str) -> str:
    """So that a line which only repeats itself with another size or hash is not a new problem."""
    return re.sub(r"\d+", "#", re.sub(r"\b[0-9a-f]{8,}\b", "#", line))


def refuses(untouched: Result, harmless: Result, worse: Result) -> bool:
    """Whether a check turns down the damaged copy. It has to print its refusal: one that lets an exception
    escape has crashed, and looked for no fault."""
    if None in (harmless.code, worse.code) or worse.code == 0:
        return False
    if any("Traceback (most recent call last)" in line for line in worse.lines):
        return False
    if harmless.code == 0:
        return untouched.code == 0
    known = {_without_numbers(line) for line in harmless.lines}
    name = ITEM.rsplit(".", 1)[1]
    return any(name in line and _without_numbers(line) not in known for line in worse.lines)


def missing(root: Path, clips: bool = False) -> list[str]:
    """What is not there yet, in the words of the failure message."""
    found = []
    if not list((root / TESTS / "equipment").rglob("check_*.py")):
        found.append("no check below tests/equipment (no check_*.py)")
    for suffix in ("json", "glb"):
        path = root / ITEMS / f"{ITEM}.{suffix}"
        if not path.is_file():
            found.append(f"missing {path}")
    if clips and not list((root / CLIPS).rglob("*.glb")):
        found.append(f"no clip (*.glb) below {root / CLIPS}")
    return found


def must_be_refused(requirement: str, damages: Mapping[str, Callable[[Glb], None]], root: Path = ROOT,
                    clips: bool = False) -> None:
    """Fails unless some shipped check refuses every damage and the new checks pass the untouched copy.

    The old checks run only when the new ones leave a damage accepted: check_items.py alone takes minutes.
    """
    absent = missing(root, clips)
    assert not absent, f"{requirement}: " + "; ".join(absent)
    variants = {"untouched": None, "harmless": untouched_mesh, **damages}
    with tempfile.TemporaryDirectory(prefix="broken-", ignore_cleanup_errors=True) as temp:
        copies = {name: Path(temp) / str(number) for number, name in enumerate(variants)}
        with ThreadPoolExecutor(PROCESSES) as pool:
            list(pool.map(lambda copy: copy_tree(root, copy), copies.values()))
            for name, change in variants.items():
                if change is not None:
                    damage(copies[name], change)
            wrong, accepted, seen = [], list(damages), []
            for stage, checks in (("new", new_checks(root)), ("old", old_checks(root))):
                if not accepted:
                    break
                wanted = ["untouched", "harmless", *accepted]
                jobs = [(check, name) for check in checks for name in wanted]
                results = dict(zip(jobs, pool.map(lambda job: run_check(copies[job[1]], job[0]), jobs)))
                for check in checks:
                    base = results[check, "untouched"]
                    if stage == "new" and base.code != 0:
                        wrong.append(f"{check} does not pass the untouched copy (exit {base.code}): "
                                     + " | ".join(base.lines[-3:]))
                    for name in wanted[2:]:
                        worse = results[check, name]
                        if name in accepted and refuses(base, results[check, "harmless"], worse):
                            accepted.remove(name)
                        seen.append(f"{check} on '{name}': exit {worse.code}"
                                    + (", stopped after its time limit" if worse.code is None else ""))
    wrong += [f"{ITEM} with {name}: no shipped check refuses it" for name in accepted]
    if accepted:
        wrong += [line for line in seen if any(f"'{name}'" in line for name in accepted)]
    assert not wrong, f"{requirement}:\n" + "\n".join(wrong[:SHOWN])


# the helper's own examples -------------------------------------------------------------------

def made_up_item(folder: Path) -> Path:
    """A closed tube with a waist, skinned to `chest`, with a 64 px base map and a manifest."""
    sides, radii = 8, (1., .9, .6, .6, .9, 1.)
    angle = np.arange(sides) * 2 * np.pi / sides
    points = [(r * np.cos(a), y * .4, r * np.sin(a)) for y, r in enumerate(radii) for a in angle]
    uvs = [(.05 + .9 * s / sides, .05 + .9 * y / (len(radii) - 1)) for y in range(len(radii)) for s in range(sides)]
    faces = []
    for y in range(len(radii) - 1):
        for s in range(sides):
            a, b = y * sides + s, y * sides + (s + 1) % sides
            faces += [(a, a + sides, b), (b, a + sides, b + sides)]
    for ring, height in ((0, 0), (len(radii) - 1, (len(radii) - 1) * .4)):
        centre = len(points)
        points.append((0, height, 0))
        uvs.append((.98, .98))
        faces += [(centre, ring * sides + s, ring * sides + (s + 1) % sides) for s in range(sides)]
    count = len(points)
    arrays = [(np.array(points, "<f4"), 5126, "VEC3"), (np.array(uvs, "<f4"), 5126, "VEC2"),
              (np.tile(np.array([1, 0, 0, 0], "u1"), (count, 1)) * 2, 5121, "VEC4"),
              (np.tile(np.array([1, 0, 0, 0], "<f4"), (count, 1)), 5126, "VEC4"),
              (np.array(faces, "<u2").reshape(-1, 1), 5123, "SCALAR")]
    png = io.BytesIO()
    Image.new("RGBA", (64, 64), (40, 40, 40, 255)).save(png, "PNG")
    blob, views = bytearray(), []
    for data in [a[0].tobytes() for a in arrays] + [png.getvalue()]:
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(data)})
        blob += data + bytes(-len(data) % 4)
    doc = {
        "asset": {"version": "2.0"}, "buffers": [{"byteLength": len(blob)}], "bufferViews": views,
        "accessors": [{"bufferView": n, "componentType": kind, "count": len(a), "type": shape}
                      for n, (a, kind, shape) in enumerate(arrays)],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "TEXCOORD_0": 1, "JOINTS_0": 2, "WEIGHTS_0": 3},
                                    "indices": 4, "material": 0}]}],
        "materials": [{"pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}],
        "textures": [{"source": 0}], "images": [{"bufferView": len(arrays), "mimeType": "image/png"}],
        "nodes": [{"name": "root"}, {"name": "pelvis"}, {"name": "chest"}], "skins": [{"joints": [0, 1, 2]}],
    }
    text = json.dumps(doc).encode()
    text += b" " * (-len(text) % 4)
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / f"{ITEM}.glb"
    path.write_bytes(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob))
                     + struct.pack("<I4s", len(text), b"JSON") + text
                     + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))
    model = {"bytes": path.stat().st_size, "triangles": len(faces), "vertices": count, "texturePixels": 64}
    path.with_suffix(".json").write_text(json.dumps({"id": ITEM, "model": model}), encoding="utf-8")
    return path


_MADE_UP_CHECK = f"""
import json, sys
from pathlib import Path
path = Path(__file__).resolve().parents[4] / "{ITEMS}" / "{ITEM}.json"
if json.loads(path.read_text())["model"]["triangles"] != 96:
    print("FAIL {ITEM}: triangles are missing")
    sys.exit(1)
"""


def _self_check_damages(folder: Path) -> None:
    source = made_up_item(folder)
    good = Glb(source)
    low, high = good.box()
    assert open_edges(good) == 0 and good.triangles() == 96, "the made-up shape is not closed"

    def after(change: Callable[[Glb], None]) -> Glb:
        glb = Glb(source)
        change(glb)
        out = folder / "out.glb"
        glb.save(out)
        return Glb(out)

    same = after(untouched_mesh)
    assert (folder / "out.glb").read_bytes() != source.read_bytes(), "written anew, but with the same bytes"
    assert np.array_equal(same.positions(), good.positions()) and np.array_equal(same.faces()[0], good.faces()[0])
    assert np.array_equal(same.images[0], good.images[0]), "written anew, but with other pixels"
    for change, fewer in ((a_hole, 2), (one_triangle_less, 1)):
        bad = after(change)
        assert bad.triangles() <= 96 - fewer and open_edges(bad) >= 3, f"{change.__name__}: no hole"
        assert np.array_equal(bad.box(), (low, high)), f"{change.__name__}: the box changed"
    off = after(standing_off)
    moved = np.linalg.norm(off.positions() - good.positions(), axis=1)
    assert np.allclose(off.box(), (low, high)), "standing off changed the box"
    assert moved.max() >= .9 * STANDOFF and open_edges(off) == 0, "the waist did not move out"
    for factor in (TOO_LARGE, TOO_SMALL):
        size = np.subtract(*after(sized(factor)).box()[::-1])
        assert np.allclose(size, (high - low) * factor), f"not {factor} times as large"
    pelvis = after(bound_to_the_pelvis)
    assert (pelvis.read(2)[:, 0] == 1).all() and (good.read(2)[:, 0] == 2).all(), "not bound to the pelvis"
    assert (pelvis.read(3) == (1, 0, 0, 0)).all() and np.array_equal(pelvis.positions(), good.positions())
    assert after(a_big_texture).texture_width() == BIG_TEXTURE and good.texture_width() == 64
    assert value_at(after(too_bright).images[0], 99.9) == .6 and value_at(good.images[0], 99.9) < .42


def _self_check_verdicts() -> None:
    fine, name = Result(0, ()), ITEM.rsplit(".", 1)[1]
    stale = Result(1, (f"FAIL {name}: 1200 bytes differ",))
    assert refuses(fine, fine, Result(1, ("FAIL",))) and not refuses(fine, fine, fine)
    assert not refuses(fine, stale, Result(1, (f"FAIL {name}: 1304 bytes differ",))), "a byte check counts"
    assert refuses(fine, stale, Result(1, (*stale.lines, f"FAIL {name}: open surface")))
    assert not refuses(fine, fine, Result(None, ())), "a check that was stopped counts"
    crash = Result(1, ("Traceback (most recent call last):", f"IndexError: {name}"))
    assert not refuses(fine, fine, crash), "a check that crashed counts"
    assert not refuses(fine, stale, crash), "a check that crashed counts"


def self_check() -> None:
    """Every damage does what it says on a made-up shape, and a made-up check is heard both ways."""
    with tempfile.TemporaryDirectory(prefix="broken-self-") as temp:
        _self_check_damages(Path(temp) / "shape")
        _self_check_verdicts()
        root = Path(temp) / "root"
        made_up_item(root / ITEMS)
        check = root / TESTS / "equipment" / "check_made_up.py"
        check.parent.mkdir(parents=True)
        check.write_text(_MADE_UP_CHECK, encoding="utf-8")
        must_be_refused("self check", {"one triangle less": one_triangle_less}, root)
        try:
            must_be_refused("self check", {"nothing changed": untouched_mesh}, root)
        except AssertionError as why:
            assert "no shipped check refuses it" in str(why), why
        else:
            raise AssertionError("an unchanged item was taken as refused")
