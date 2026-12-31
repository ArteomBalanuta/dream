"""Helper of the accept_r2xx files about the changed budgets and gates.

A test copies tools/ and dream/ into a temporary folder, makes one asset better or worse there and runs the shipped
checks on the copy. Every check also runs on the untouched copy and on a copy whose asset is only written anew: a
check that fails for that one too compares bytes, so only a new problem line about the changed asset counts.

A refusal counts only when its line names the limit (the `words` of a case). Without that, a mutation that upsets
some other rule would pass for the limit, and the test would stay green with the limit gone.
"""
from __future__ import annotations

import io
import json
import os
import re
import shutil
import signal
import struct
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field
from pathlib import Path
from typing import Callable, NamedTuple

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[5]
TESTS = "tools/ui-assets/tests"
EQUIPMENT = f"{TESTS}/equipment"
FIGURE = f"{TESTS}/figure"
EQUIPMENT_ASSETS = "dream/animations/equipment"
OLD_DROPS = f"{TESTS}/check_drops.py"
OLD_LOADER = f"{TESTS}/check_loader.py"
OLD_CHAR = f"{TESTS}/check_char.py"
OLD_ITEMS = f"{TESTS}/check_items.py"

PROCESSES = 4                  # checks side by side, so a test leaves the machine usable
CHECK_TIMEOUT_S = 8 * 60       # a file may take 10 minutes; a check that hangs must end as a failure inside them
ITEMS_TIMEOUT_S = 18 * 60      # check_items.py alone took 11 minutes here; its file may take 20
REPORT_LINES = 20


# checks ----------------------------------------------------------------------------------------------------------------
class Result(NamedTuple):
    code: int | None           # None: stopped at the time limit
    output: str


@dataclass(frozen=True)
class Case:
    """One changed asset. `change` edits a copy of the repository; `refused` says what the checks must do with it."""
    name: str                              # for the message: the asset and the measured value
    change: Callable[[Path], None]
    refused: bool
    words: str                             # regular expression a problem line about this limit matches
    about: tuple[str, ...]                 # names of the changed asset in a problem line


@dataclass
class Judged:
    failures: list[str] = field(default_factory=list)

    def report(self, requirement: str) -> None:
        lines = self.failures[:REPORT_LINES]
        if len(self.failures) > REPORT_LINES:
            lines.append(f"... and {len(self.failures) - REPORT_LINES} more")
        assert not self.failures, f"{requirement}:\n  " + "\n  ".join(lines)


def checks_in(root: Path, folder: str) -> list[str]:
    return sorted(f"{folder}/{p.name}" for p in (root / folder).glob("check_*.py"))


def _ignore(directory: str, names: list[str]) -> set[str]:
    skip = {n for n in names if n in ("bin", "obj", "__pycache__")}
    if Path(directory).name == "animations":
        skip.add("library")    # 450 MB of source art no check reads
    return skip


def copy_tree(root: Path, out: Path) -> None:
    for part in ("tools", "dream"):
        if (root / part).is_dir():
            shutil.copytree(root / part, out / part, ignore=_ignore)


def run_check(root: Path, check: str, log: Path, timeout: float) -> Result:
    env = {k: v for k, v in os.environ.items() if k not in ("PYTHONPATH", "DREAM_ACCEPTANCE")}
    env.update(PYTHONDONTWRITEBYTECODE="1", PYTHONIOENCODING="utf-8")
    # to a file, not a pipe: a worker process left behind would keep a pipe open for ever
    with open(log, "wb") as out:
        process = subprocess.Popen([sys.executable, str(root / check)], cwd=root, env=env, stdout=out,
                                   stderr=subprocess.STDOUT, start_new_session=os.name != "nt")
        try:
            code = process.wait(timeout)
        except subprocess.TimeoutExpired:
            if os.name == "nt":    # the check and the workers it started, nothing else
                subprocess.run(["taskkill", "/T", "/F", "/PID", str(process.pid)], capture_output=True, check=False)
            else:
                os.killpg(process.pid, signal.SIGKILL)
            process.wait()
            code = None
    return Result(code, log.read_text(encoding="utf-8", errors="replace"))


def problems(result: Result) -> list[str]:
    """The lines in which a failed check says what is wrong."""
    if result.code == 0:
        return []
    lines = [line.strip() for line in result.output.splitlines() if line.strip()]
    marked = [line for line in lines if line.startswith("FAIL")]
    return marked or [line for line in lines if not re.match(r"(ok|info)\b", line)]


def crashed(result: Result) -> bool:
    return "Traceback (most recent call last)" in result.output


def normal(line: str, root: Path) -> str:
    """A problem line without what differs between two runs that found the same thing: the folder, hashes, numbers."""
    for spelling in (str(root), root.as_posix(), str(root).replace("\\", "\\\\")):
        line = line.replace(spelling, "<root>")
    line = re.sub(r"\b(?=[0-9a-f]*\d)[0-9a-f]{8,}\b", "#", line)
    return re.sub(r"\d+(?:[.,]\d+)*", "#", line)


def refusal(case: Case, baseline: list[tuple[Result, Path]], changed: Result, root: Path) -> list[str]:
    """The lines with which one check refuses the case for its limit; none when it does not. `baseline`: the check's
    runs on the untouched and on the rewritten asset."""
    if changed.code in (0, None) or crashed(changed):
        return []
    lines = [line for line in problems(changed) if re.search(case.words, line, re.IGNORECASE)]
    if all(result.code == 0 for result, _ in baseline):
        return lines
    known = {normal(line, folder) for result, folder in baseline for line in problems(result)}
    return [line for line in lines
            if normal(line, root) not in known and any(name in line for name in case.about)]


def missing_checks(root: Path, folders: tuple[str, ...]) -> list[str]:
    if any(checks_in(root, folder) for folder in folders):
        return []
    return ["no check below " + " or ".join(folder.removeprefix("tools/ui-assets/") for folder in folders)]


def judge(cases: list[Case], harmless: Callable[[Path], None], old: tuple[str, ...], root: Path = ROOT,
          timeout: float = CHECK_TIMEOUT_S) -> Judged:
    """Runs the new checks and the `old` ones that exist on every copy and holds the verdicts against the cases."""
    judged = Judged()
    new = checks_in(root, EQUIPMENT) + checks_in(root, FIGURE)
    checks = new + [check for check in old if (root / check).is_file()]
    if not checks:
        judged.failures.append("no check to run")
        return judged
    work = Path(tempfile.mkdtemp(prefix="dream-gates-"))
    try:
        changes = [lambda _: None, harmless] + [case.change for case in cases]
        copies = [work / f"copy{i}" for i in range(len(changes))]
        with ThreadPoolExecutor(PROCESSES) as pool:
            def prepare(i: int) -> None:
                copy_tree(root, copies[i])
                changes[i](copies[i])

            list(pool.map(prepare, range(len(copies))))
            jobs = {(i, c): pool.submit(run_check, copies[i], check, work / f"run{i}-{c}.log", timeout)
                    for i in range(len(copies)) for c, check in enumerate(checks)}
            results = {key: job.result() for key, job in jobs.items()}

        def tail(result: Result) -> str:
            if result.code is None:
                return f"still running after {timeout:.0f} s"
            lines = problems(result)
            return (lines[-1] if crashed(result) else lines[0])[:200] if lines else f"exit {result.code}"

        # a check that fails what ships still judges a case, by the problem lines the case adds to its own
        witnesses = []
        for c, check in enumerate(checks):
            unfinished = [results[i, c] for i in (0, 1) if results[i, c].code is None or crashed(results[i, c])]
            if unfinished:
                judged.failures.append(f"{check} did not judge what ships: {tail(unfinished[0])}")
                continue
            witnesses.append(c)
            if check in new and results[0, c].code != 0:
                judged.failures.append(f"{check} does not accept what ships: {tail(results[0, c])}")
        for i, case in enumerate(cases, start=2):
            refusals, said = [], []
            for c in witnesses:
                result = results[i, c]
                lines = refusal(case, [(results[0, c], copies[0]), (results[1, c], copies[1])], result, copies[i])
                refusals += [f"{checks[c]}: {line[:200]}" for line in lines]
                if result.code is None or crashed(result):
                    judged.failures.append(f"{case.name}: {checks[c]} did not judge it: {tail(result)}")
                elif result.code != 0 and not lines:
                    said.append(f"{checks[c]} says only: {tail(result)}")
            if case.refused and not refusals:
                why = "; ".join(said) if said else f"{len(witnesses)} checks judged it and none names the limit"
                judged.failures.append(f"{case.name}: must be refused and is not ({why})")
            elif not case.refused and refusals:
                judged.failures.append(f"{case.name}: must pass and is refused ({refusals[0]})")
    finally:
        shutil.rmtree(work, ignore_errors=True)
    return judged


# GLB -------------------------------------------------------------------------------------------------------------------
_DTYPES = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_SHAPES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT2": 4, "MAT3": 9, "MAT4": 16}


class Glb:
    """A GLB as its JSON, one array per accessor and the bytes of each image, so any of them can be changed."""

    def __init__(self, data: bytes):
        magic, _, _ = struct.unpack_from("<4sII", data)
        assert magic == b"glTF", "not a GLB"
        length, _ = struct.unpack_from("<II", data, 12)
        self.doc = json.loads(data[20:20 + length])
        blob = data[28 + length:]
        views = self.doc.get("bufferViews", [])
        self.arrays: list[np.ndarray] = []
        for accessor in self.doc.get("accessors", []):
            assert "sparse" not in accessor, "sparse accessors are not read"
            view = views[accessor["bufferView"]]
            dtype = np.dtype(_DTYPES[accessor["componentType"]])
            count, width = accessor["count"], _SHAPES[accessor["type"]]
            item = dtype.itemsize * width
            stride = view.get("byteStride", item)
            start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
            raw = np.frombuffer(blob, np.uint8, stride * (count - 1) + item if count else 0, start)
            packed = raw[(np.arange(count)[:, None] * stride + np.arange(item)).ravel()]
            self.arrays.append(packed.view(dtype).reshape(count, width).copy())
        self.images = [blob[views[i["bufferView"]].get("byteOffset", 0):][:views[i["bufferView"]]["byteLength"]]
                       for i in self.doc.get("images", [])]

    def add(self, array: np.ndarray, like: int) -> int:
        """A new accessor with the type of accessor `like`."""
        self.doc["accessors"].append(dict(self.doc["accessors"][like]))
        self.arrays.append(array)
        return len(self.arrays) - 1

    def primitives(self) -> list[dict]:
        return [p for mesh in self.doc["meshes"] for p in mesh["primitives"]]

    def triangles(self) -> int:
        return sum(len(self.arrays[p["indices"]]) // 3 for p in self.primitives())

    def _references(self):
        """(holder, key) of every place that names an accessor."""
        for p in self.primitives():
            yield p, "indices"
            for attributes in [p["attributes"], *p.get("targets", [])]:
                for name in attributes:
                    yield attributes, name
        for skin in self.doc.get("skins", []):
            if "inverseBindMatrices" in skin:
                yield skin, "inverseBindMatrices"
        for animation in self.doc.get("animations", []):
            for sampler in animation["samplers"]:
                yield sampler, "input"
                yield sampler, "output"

    def bytes(self, size: int = 0) -> bytes:
        """The file; padded with spaces in its JSON up to `size` bytes when it is smaller."""
        doc = json.loads(json.dumps(self.doc))
        kept, self.doc = self.doc, doc
        try:
            used = sorted({holder[key] for holder, key in self._references()})
            index = {old: new for new, old in enumerate(used)}
            for holder, key in list(self._references()):
                holder[key] = index[holder[key]]
            indices = {p["indices"] for p in self.primitives()}
            vertices = {a for p in self.primitives() for a in p["attributes"].values()}
        finally:
            self.doc = kept
        blob, views, accessors = bytearray(), [], []

        def view(data: bytes, target: int | None) -> int:
            blob.extend(b"\0" * (-len(blob) % 4))
            views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(data),
                          **({"target": target} if target else {})})
            blob.extend(data)
            return len(views) - 1

        for new, old in enumerate(used):
            array = self.arrays[old]
            accessor = dict(doc["accessors"][old])
            accessor.pop("byteOffset", None)
            target = 34963 if new in indices else 34962 if new in vertices else None
            accessor.update(bufferView=view(array.tobytes(), target), count=len(array))
            if "min" in accessor or "max" in accessor:
                accessor.update(min=array.min(axis=0).tolist(), max=array.max(axis=0).tolist())
            accessors.append(accessor)
        for image, data in zip(doc.get("images", []), self.images):
            image["bufferView"] = view(data, None)
        blob.extend(b"\0" * (-len(blob) % 4))
        doc.update(accessors=accessors, bufferViews=views, buffers=[{"byteLength": len(blob)}])
        text = json.dumps(doc, separators=(",", ":")).encode()
        text += b" " * (-len(text) % 4)
        short = size - (28 + len(text) + len(blob))
        if short > 0:
            text += b" " * (short + (-short % 4))
        return (struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob)) + struct.pack("<I4s", len(text), b"JSON")
                + text + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))


def _append_vertices(glb: Glb, primitive: dict, sources: np.ndarray) -> dict[str, np.ndarray]:
    """Appends, for each row of `sources` (vertex numbers), a vertex at their mean; joints and weights are the first
    one's, since numbers of joints cannot be averaged."""
    out = {}
    for name, accessor in primitive["attributes"].items():
        array = glb.arrays[accessor]
        if name.startswith(("JOINTS", "WEIGHTS")) or array.dtype != np.float32:
            new = array[sources[:, 0]]
        else:
            new = array[sources].mean(axis=1).astype(np.float32)
            if name == "NORMAL":
                new /= np.maximum(np.linalg.norm(new, axis=1, keepdims=True), 1e-9)
        out[name] = np.concatenate([array, new])
    return out


def _store(glb: Glb, primitive: dict, attributes: dict[str, np.ndarray], faces: np.ndarray) -> None:
    primitive["attributes"] = {n: glb.add(a, primitive["attributes"][n]) for n, a in attributes.items()}
    old = primitive["indices"]
    dtype = np.uint32 if faces.max() > 65535 else glb.arrays[old].dtype
    primitive["indices"] = glb.add(faces.reshape(-1, 1).astype(dtype), old)
    glb.doc["accessors"][primitive["indices"]]["componentType"] = next(k for k, v in _DTYPES.items() if v == dtype)


def faces_of(glb: Glb, primitive: dict) -> np.ndarray:
    return glb.arrays[primitive["indices"]].reshape(-1, 3).astype(np.int64)


def grow_triangles(glb: Glb, count: int) -> None:
    """At least `count` triangles (one more at most) on the same surface: the largest are split at their centre, which
    leaves every edge as it was; an open edge is split in two when exactly one triangle is missing."""
    primitive = max(glb.primitives(), key=lambda p: len(glb.arrays[p["indices"]]))
    while glb.triangles() < count:
        faces = faces_of(glb, primitive)
        positions = glb.arrays[primitive["attributes"]["POSITION"]].astype(np.float64)
        missing = count - glb.triangles()
        if missing == 1:
            _, inverse = np.unique(np.round(positions, 5), axis=0, return_inverse=True)
            edges = np.sort(inverse.ravel()[faces][:, [[0, 1], [1, 2], [2, 0]]], axis=2).reshape(-1, 2)
            _, first, uses = np.unique(edges, axis=0, return_index=True, return_counts=True)
            open_edges = first[uses == 1]
            if len(open_edges):
                face, side = divmod(int(open_edges[0]), 3)
                a, b, c = faces[face][[side, (side + 1) % 3, (side + 2) % 3]]
                m = len(positions)
                attributes = _append_vertices(glb, primitive, np.array([[a, b]]))
                faces = np.concatenate([np.delete(faces, face, axis=0), [[a, m, c], [m, b, c]]])
                _store(glb, primitive, attributes, faces)
                continue
        corners = positions[faces]
        areas = np.linalg.norm(np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]), axis=1)
        chosen = np.argsort(-areas, kind="stable")[:max(1, missing // 2)]
        m = len(positions) + np.arange(len(chosen))
        a, b, c = faces[chosen].T
        attributes = _append_vertices(glb, primitive, faces[chosen])
        split = np.concatenate([np.stack([a, b, m], 1), np.stack([b, c, m], 1), np.stack([c, a, m], 1)])
        _store(glb, primitive, attributes, np.concatenate([np.delete(faces, chosen, axis=0), split]))


def count_pieces(glb: Glb) -> int:
    """Connected pieces of the surface, vertices at one place counting as one."""
    corners, offset = [], 0
    for p in glb.primitives():
        positions = glb.arrays[p["attributes"]["POSITION"]]
        corners.append(positions[faces_of(glb, p)].reshape(-1, 3))
        offset += len(positions)
    points, inverse = np.unique(np.round(np.concatenate(corners).astype(np.float64), 4), axis=0, return_inverse=True)
    faces = inverse.reshape(-1, 3)
    label = np.arange(len(points))
    while True:
        low = label[faces].min(axis=1)
        new = label.copy()
        for k in range(3):
            np.minimum.at(new, faces[:, k], low)
        new = new[new]
        if (new == label).all():
            return len(np.unique(label))
        label = new


def add_pieces(glb: Glb, count: int, side: float = 0.02) -> None:
    """`count` small closed tetrahedra just off the surface, spread over it, each moving with the vertex it sits on."""
    primitive = glb.primitives()[0]
    faces = faces_of(glb, primitive)
    positions = glb.arrays[primitive["attributes"]["POSITION"]]
    anchors = faces[:, 0][np.linspace(0, len(faces) - 1, count).astype(int)]
    attributes = _append_vertices(glb, primitive, np.repeat(anchors, 4)[:, None])
    corners = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]], dtype=np.float32) * side
    normals = glb.arrays[primitive["attributes"]["NORMAL"]][anchors]
    # apart from each other even when two anchors are one vertex
    offsets = normals * (side * (1 + 1.5 * np.arange(count)[:, None] / max(count, 1)))
    attributes["POSITION"][len(positions):] += (np.tile(corners, (count, 1)) + np.repeat(offsets, 4, axis=0)).astype(np.float32)
    tetrahedron = np.array([[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]])
    added = (len(positions) + 4 * np.arange(count))[:, None, None] + tetrahedron
    _store(glb, primitive, attributes, np.concatenate([faces, added.reshape(-1, 3)]))


def split_primitives(glb: Glb, parts: int) -> None:
    """The one mesh in `parts` primitives with a material each, on the same surface."""
    mesh = glb.doc["meshes"][0]
    first = mesh["primitives"][0]
    faces = faces_of(glb, first)
    material = glb.doc["materials"][first["material"]]
    for k, chunk in enumerate(np.array_split(faces, parts)):
        primitive = first if k == 0 else json.loads(json.dumps(first))
        if k:
            mesh["primitives"].append(primitive)
            glb.doc["materials"].append({**material, "name": f"{material.get('name', 'material')}-{k + 1}"})
            primitive["material"] = len(glb.doc["materials"]) - 1
        primitive["indices"] = glb.add(chunk.reshape(-1, 1).astype(glb.arrays[first["indices"]].dtype),
                                       first["indices"])


def drop_skin(glb: Glb) -> None:
    glb.doc.pop("skins", None)
    for node in glb.doc["nodes"]:
        node.pop("skin", None)
    for p in glb.primitives():
        for name in [n for n in p["attributes"] if n.startswith(("JOINTS", "WEIGHTS"))]:
            del p["attributes"][name]


def grow_joints(glb: Glb, count: int) -> None:
    """More joints, unused by any vertex, children of the first one, with an identity bind matrix."""
    skin = glb.doc["skins"][0]
    root = glb.doc["nodes"][skin["joints"][0]]
    more = count - len(skin["joints"])
    for k in range(more):
        glb.doc["nodes"].append({"name": f"extra_{k}"})
        skin["joints"].append(len(glb.doc["nodes"]) - 1)
        root.setdefault("children", []).append(len(glb.doc["nodes"]) - 1)
    old = skin["inverseBindMatrices"]
    identity = np.tile(np.eye(4, dtype=np.float32).reshape(1, 16), (more, 1))
    skin["inverseBindMatrices"] = glb.add(np.concatenate([glb.arrays[old], identity]), old)


# paint -----------------------------------------------------------------------------------------------------------------
def png_bytes(pixels: np.ndarray, level: int = 6) -> bytes:
    out = io.BytesIO()
    Image.fromarray(pixels).save(out, "PNG", compress_level=level)
    return out.getvalue()


def base_images(glb: Glb) -> list[int]:
    found = []
    for material in glb.doc.get("materials", []):
        texture = material.get("pbrMetallicRoughness", {}).get("baseColorTexture")
        if texture:
            found.append(glb.doc["textures"][texture["index"]]["source"])
    return sorted(set(found))


def paint_base(glb: Glb, paint: Callable[[np.ndarray], np.ndarray]) -> None:
    """`paint` on the colour channels (0..1) of every base texture; alpha stays."""
    images = base_images(glb)
    assert images, "no base colour texture to paint"
    for i in images:
        pixels = np.array(Image.open(io.BytesIO(glb.images[i])).convert("RGBA"))
        pixels[..., :3] = np.round(paint(pixels[..., :3] / 255.0) * 255).astype(np.uint8)
        glb.images[i] = png_bytes(pixels)


def tinted(rgb: np.ndarray, saturation: float, brightest: float) -> np.ndarray:
    """Every texel a warm brown of the given HSV saturation that keeps its brightness up to `brightest`, so the grain
    of the texture stays and no forbidden hue appears."""
    value = np.clip(rgb.max(axis=-1, keepdims=True), 0.0, brightest)
    return value * np.array([1.0, 1.0 - saturation / 2, 1.0 - saturation])


def saturation_p95(rgb: np.ndarray) -> float:
    """HSV saturation, 95th percentile over the texels of value .10 and up, as check_props.py takes it."""
    high, low = rgb.max(axis=-1), rgb.min(axis=-1)
    lit = high >= 0.10
    return float(np.percentile((high - low)[lit] / high[lit], 95)) if lit.any() else 0.0


def peaked(rgb: np.ndarray, peak: float) -> np.ndarray:
    """Rows of colours scaled so that the brightest tenth has its largest channel at `peak`: hue and saturation stay,
    and the 99th percentile is the peak itself. Rounded down to whole bytes."""
    high = np.maximum(rgb.max(axis=1, keepdims=True), 1 / 255)
    wanted = np.minimum(high * peak / np.percentile(high, 90), peak)
    return np.floor(rgb * wanted / high * 255 + 1e-6) / 255


# files -----------------------------------------------------------------------------------------------------------------
def missing_files(*paths: str) -> list[str]:
    return [f"file missing: {ROOT / path}" for path in paths if not (ROOT / path).is_file()]


def edit_glb(root: Path, path: str, change: Callable[[Glb], None] | None = None, size: int = 0,
             section: str | None = None) -> None:
    """Writes a GLB anew, changed or not, and brings the numbers of its `section` ("model" or "drop") in the item's
    manifest up to date: a stale manifest would be refused whatever the limit says."""
    target = root / path
    original = target.read_bytes()
    glb = Glb(original)
    if change:
        change(glb)
    data = glb.bytes(size)
    if data == original:
        data = glb.bytes(len(original) + 4)
    target.write_bytes(data)
    if section:
        manifest = target.with_name(target.name.removesuffix(".glb").removesuffix(".drop") + ".json")
        update_manifest(manifest, section, glb, len(data))


def update_manifest(manifest: Path, section: str, glb: Glb, size: int) -> None:
    """Only the numbers the manifest already states."""
    doc = json.loads(manifest.read_text(encoding="utf-8"))
    positions = np.concatenate([glb.arrays[p["attributes"]["POSITION"]] for p in glb.primitives()])
    values = {"bytes": size, "triangles": glb.triangles(), "vertices": len(positions)}
    if section == "model":
        values.update(min=[round(float(v), 5) for v in positions.min(axis=0)],
                      max=[round(float(v), 5) for v in positions.max(axis=0)],
                      draws=len(glb.primitives()))
    else:
        values.update(radius=round(float(np.hypot(positions[:, 0], positions[:, 2]).max()), 5),
                      height=round(float(positions[:, 1].max()), 5))
    holder = doc.get(section, {})
    for key, value in values.items():
        if key in holder:
            holder[key] = value
    manifest.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")


def declare(root: Path, manifest: str, section: str, key: str, value: object) -> None:
    path = root / manifest
    doc = json.loads(path.read_text(encoding="utf-8"))
    doc.setdefault(section, {})[key] = value
    path.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")


# the C# limits ---------------------------------------------------------------------------------------------------------
def asserts_old_part_count(source: str) -> bool:
    """Whether ArmourMeshCatalogTests still holds a worn model to 3 to 14 parts."""
    return re.search(r"InRange\(\s*model\.Parts\.Count\s*,\s*3\s*,\s*14\s*\)", source) is not None


def keeps_old_triangle_cap(source: str) -> bool:
    """Whether the triangle budgets of EquipmentShapeLibraryTests still run from 40 to 360."""
    budgets = [int(n) for n in re.findall(r"\[EquipmentShape\.\w+\]\s*=\s*(\d+)", source)]
    return bool(budgets) and (min(budgets), max(budgets)) == (40, 360)


# examples --------------------------------------------------------------------------------------------------------------
def made_up_glb(skinned: bool = False) -> Glb:
    """A closed box of 12 triangles with one textured material, and two joints when skinned."""
    positions = np.array([[x, y, z] for x in (0, 1) for y in (0, 1) for z in (0, 1)], dtype=np.float32) * 0.2
    faces = np.array([[0, 1, 3], [0, 3, 2], [4, 6, 7], [4, 7, 5], [0, 4, 5], [0, 5, 1], [2, 3, 7], [2, 7, 6],
                      [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3]], dtype=np.uint16)
    normals = (positions - positions.mean(axis=0)) / np.linalg.norm(positions - positions.mean(axis=0), axis=1)[:, None]
    arrays = [(positions, "VEC3", 5126), (normals.astype(np.float32), "VEC3", 5126), (faces.reshape(-1, 1), "SCALAR", 5123)]
    attributes = {"POSITION": 0, "NORMAL": 1}
    doc = {"asset": {"version": "2.0"}, "nodes": [{"name": "item", "mesh": 0}],
           "meshes": [{"primitives": [{"attributes": attributes, "indices": 2, "material": 0}]}],
           "materials": [{"pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}],
           "textures": [{"source": 0}], "images": [{"mimeType": "image/png"}]}
    if skinned:
        arrays += [(np.zeros((8, 4), np.uint8), "VEC4", 5121), (np.tile(np.float32([1, 0, 0, 0]), (8, 1)), "VEC4", 5126),
                   (np.tile(np.eye(4, dtype=np.float32).reshape(1, 16), (2, 1)), "MAT4", 5126)]
        attributes.update(JOINTS_0=3, WEIGHTS_0=4)
        doc["nodes"][0]["skin"] = 0
        doc["nodes"] += [{"name": "root", "children": [2]}, {"name": "tip"}]
        doc["skins"] = [{"joints": [1, 2], "inverseBindMatrices": 5}]
    glb = object.__new__(Glb)
    glb.doc = doc
    glb.doc["accessors"] = [{"componentType": kind, "type": shape, "count": len(a)} for a, shape, kind in arrays]
    glb.arrays = [a for a, _, _ in arrays]
    pixels = np.zeros((16, 16, 4), np.uint8)
    pixels[..., :3] = np.linspace(40, 110, 16).astype(np.uint8)[:, None, None]
    pixels[..., 3] = 255
    glb.images = [png_bytes(pixels)]
    return glb


_TOY_CHECK = '''import pathlib, sys
data = (pathlib.Path(__file__).resolve().parents[4] / "dream" / "thing.txt").read_bytes()
errs = []
if int(data.split()[0]) > 10:
    errs.append(f"thing: {int(data.split()[0])} triangles over the 10 budget")
if BYTES and data != b"5":
    errs.append(f"thing.txt differs from the generator: {len(data)} bytes")
if data.split()[0] == b"7":
    raise ValueError("triangles")
for e in errs:
    print("FAIL", e)
sys.exit(1 if errs else 0)
'''


def _examples_of_judge() -> None:
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        (root / EQUIPMENT).mkdir(parents=True)
        (root / "dream").mkdir()
        (root / "dream" / "thing.txt").write_bytes(b"5")

        def writes(text: bytes) -> Callable[[Path], None]:
            return lambda copy: (copy / "dream" / "thing.txt").write_bytes(text)

        def case(text: bytes, refused: bool, words: str = "triangles") -> Case:
            return Case(f"thing {text!r}", writes(text), refused, words, ("thing",))

        for compares_bytes in (False, True):
            check = _TOY_CHECK.replace("BYTES", str(compares_bytes))
            (root / EQUIPMENT / "check_toy.py").write_text(check, encoding="utf-8")
            good = judge([case(b"11", True), case(b"9", False)], writes(b"5 "), (), root)
            assert not good.failures, f"a check that keeps its budget is faulted: {good.failures}"
            bad = judge([case(b"9", True), case(b"11", False), case(b"11", True, "plates"), case(b"7", True)],
                        writes(b"5 "), (), root)
            text = "\n".join(bad.failures)
            for expected in ("b'9': must be refused", "b'11': must pass", "b'11': must be refused",
                             "b'7': must be refused", "did not judge"):
                assert expected in text, f"compares bytes {compares_bytes}: {expected!r} not reported in {text}"


def _example_of_an_old_check_that_fails_what_ships() -> None:
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        old = f"{TESTS}/check_old.py"
        (root / TESTS).mkdir(parents=True)
        (root / "dream").mkdir()
        (root / "dream" / "thing.txt").write_bytes(b"5")
        source = _TOY_CHECK.replace("parents[4]", "parents[3]").replace("BYTES", "False")
        (root / old).write_text(source.replace("errs = []", 'errs = ["something else is wrong"]'), encoding="utf-8")
        change = lambda copy: (copy / "dream" / "thing.txt").write_bytes(b"11")
        over = Case("thing at 11", change, False, "triangles", ("thing",))
        judged = judge([over], lambda copy: None, (old,), root)
        assert "must pass" in "\n".join(judged.failures), f"an old limit goes unseen: {judged.failures}"
        slow = judge([over], lambda copy: None, (old,), root, timeout=0.001)
        assert "did not judge what ships" in "\n".join(slow.failures), f"a stopped check passes: {slow.failures}"


def self_check() -> None:
    """Every measure on a made-up shape it must accept and one it must refuse."""
    box = made_up_glb()
    assert (box.triangles(), count_pieces(box)) == (12, 1), "the made-up box is read wrong"
    again = Glb(box.bytes(5000))
    assert again.triangles() == 12 and len(again.bytes(5000)) == 5000, "a GLB does not survive writing and reading"
    for wanted in (13, 20, 101):
        grown = Glb(box.bytes())
        grow_triangles(grown, wanted)
        grown = Glb(grown.bytes())
        assert wanted <= grown.triangles() <= wanted + 1, f"{grown.triangles()} triangles, {wanted} wanted"
        assert count_pieces(grown) == 1, "splitting triangles took the surface apart"
    many = Glb(box.bytes())
    add_pieces(many, 24)
    assert count_pieces(Glb(many.bytes())) == 25, "24 added pieces and the box are not counted as 25"
    split = Glb(box.bytes())
    split_primitives(split, 3)
    split = Glb(split.bytes())
    assert (len(split.primitives()), len(split.doc["materials"]), split.triangles()) == (3, 3, 12), "split in 3 wrong"
    skinned = Glb(made_up_glb(skinned=True).bytes())
    grow_joints(skinned, 65)
    skinned = Glb(skinned.bytes())
    assert len(skinned.doc["skins"][0]["joints"]) == 65, "65 joints are not there"
    drop_skin(skinned)
    bare = Glb(skinned.bytes())
    assert "skins" not in bare.doc and len(bare.arrays) == 3, "the skin is not gone"
    grey = np.full((4, 4, 3), 0.3)
    assert abs(saturation_p95(tinted(grey, 0.40, 0.35)) - 0.40) < 1e-9, "a texture of saturation .40 reads wrong"
    assert saturation_p95(grey) == 0.0, "grey reads as saturated"
    colours = np.linspace(0.05, 0.3, 300).reshape(100, 3)
    assert abs(np.percentile(peaked(colours, 0.48).max(axis=1), 99) - 0.48) < 1 / 255, "an icon at .48 reads wrong"
    assert np.percentile(peaked(colours, 1.0).max(axis=1), 99) > 0.99, "an icon at 1.0 reads wrong"
    assert asserts_old_part_count("Assert.InRange(model.Parts.Count, 3, 14);"), "3 to 14 parts is not seen"
    assert not asserts_old_part_count("Assert.InRange(model.Parts.Count, 2, 24);"), "2 to 24 parts reads as 3 to 14"
    table = "[EquipmentShape.Spike] = 40, [EquipmentShape.Lame] = {},"
    assert keeps_old_triangle_cap(table.format(360)), "the cap of 40 to 360 is not seen"
    assert not keeps_old_triangle_cap(table.format(900)), "a changed cap reads as the old one"
    _examples_of_judge()
    _example_of_an_old_check_that_fails_what_ships()
