"""One picture: the game's perspective camera, the rasteriser of ArtKit and the light of ActorLook."""
import math
import os
import time
from pathlib import Path
from typing import NamedTuple

import numpy as np
from PIL import Image

from contracts import actor_look
from contracts import artkit as kit
from pictures import label

MARGIN = 40  # around the figure of an enlarged picture
TRIES, PAUSE_SECONDS = 10, .1


class Job(NamedTuple):
    parts: list            # assets.Part, posed
    camera: dict           # camera.json, with the distance of this run
    rig_height: float
    look: str
    yaw: float
    size: str              # "real" or "enlarged"
    lines: list            # of the label
    path: str
    longest: bool = False  # an enlarged picture is measured by its longer side, not by its height


class Buffers(NamedTuple):
    """One row per covered pixel."""
    rows: np.ndarray       # in a picture of `shape`
    columns: np.ndarray
    owner: np.ndarray      # number of the part
    surface: actor_look.Surface
    view: np.ndarray       # (N,3) unit, towards the camera
    shape: tuple[int, int]  # height, width: just the figure
    origin: tuple[float, float]  # pixel x, y of the model's (0,0,0), from the top left corner; may lie outside


class Cut(NamedTuple):
    image: np.ndarray      # (h,w,4) uint8: alpha 255 on the figure, else 0
    origin: tuple[float, float]


def buffers(parts, camera: dict, rig_height: float, yaw: float, zoom: float = 1.) -> Buffers:
    """What the camera sees of `parts` before any light. Zoom 1 is the real size."""
    raise NotImplementedError


def shaded(found: Buffers, parts, look: str) -> np.ndarray:
    """(N,3) 0..1, each part with the tint of its tier."""
    raise NotImplementedError


def cut(parts, camera: dict, rig_height: float, look: str, yaw: float, zoom: float = 1.) -> Cut:
    """The figure alone: no ground, label or margin."""
    raise NotImplementedError


def project(points: np.ndarray, camera: dict, rig_height: float, yaw: float, zoom: float = 1.) -> np.ndarray:
    """(N,2) pixels of model points from the pixel of (0,0,0)."""
    raise NotImplementedError


def _projected(camera: dict, rig_height: float, points: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Pixels (N,2) at the real size, depths (N,) and the eye, all for points already turned, in rig units."""
    scale = camera["figureHeight"] / rig_height
    pitch, yaw = math.radians(camera["pitch"]), math.radians(camera["yaw"])
    back = np.array([math.cos(pitch) * math.cos(yaw), math.sin(pitch), math.cos(pitch) * math.sin(yaw)])
    eye = (np.array([0, camera["eyeHeight"], 0]) + camera["distance"] * back) / scale
    right = np.cross(-back, (0, 1, 0))
    right /= np.linalg.norm(right)
    up = np.cross(right, -back)
    seen = points - eye
    depth = seen @ -back
    focal = camera["height"] / 2 / math.tan(math.radians(camera["fieldOfView"]) / 2)
    pixels = np.stack([camera["width"] / 2 + focal * (seen @ right) / depth,
                       camera["height"] / 2 - focal * (seen @ up) / depth], axis=1)
    return pixels, depth, eye


def _turn(yaw: float) -> np.ndarray:
    turn = math.radians(yaw)
    return np.array([[math.cos(turn), 0, math.sin(turn)], [0, 1, 0], [-math.sin(turn), 0, math.cos(turn)]])


def _sample(texture: np.ndarray, uvs: np.ndarray) -> np.ndarray:
    """The nearest texel of each uv, 0..1."""
    height, width = texture.shape[:2]
    x = np.clip((uvs[:, 0] * width).astype(np.int64), 0, width - 1)
    y = np.clip((uvs[:, 1] * height).astype(np.int64), 0, height - 1)
    return texture[y, x] / 255


def _unit(vectors: np.ndarray) -> np.ndarray:
    length = np.linalg.norm(vectors, axis=1, keepdims=True)
    return np.where(length > 1e-12, vectors / np.maximum(length, 1e-12), (0.0, 1.0, 0.0))


def _bytes(colour) -> np.ndarray:
    return np.round(np.clip(colour, 0, 1) * 255).astype(np.uint8)


class _Scene(NamedTuple):
    """The meshes of one figure, turned and projected at the real size; only the faces the game would draw."""
    positions: np.ndarray
    normals: np.ndarray
    uvs: np.ndarray
    faces: np.ndarray
    owner: np.ndarray      # number of the part of each face
    pixels: np.ndarray
    depth: np.ndarray
    eye: np.ndarray


def _scene(parts, camera: dict, rig_height: float, yaw: float) -> _Scene:
    rotation = _turn(yaw)
    positions = np.concatenate([part.positions for part in parts]) @ rotation.T
    normals = np.concatenate([part.normals for part in parts]) @ rotation.T
    uvs = np.concatenate([part.uvs for part in parts])
    firsts = np.cumsum([0] + [len(part.positions) for part in parts])
    faces = np.concatenate([part.faces + first for part, first in zip(parts, firsts)])
    owner = np.repeat(np.arange(len(parts)), [len(part.faces) for part in parts])

    pixels, depth, eye = _projected(camera, rig_height, positions)
    # as the game: only faces that turn their front to the camera, and all of a two-sided part
    a, b, c = (positions[faces[:, i]] for i in range(3))
    front = np.einsum("fi,fi->f", np.cross(b - a, c - a), eye - a) > 0
    front |= np.array([part.two_sided for part in parts])[owner]
    return _Scene(positions, normals, uvs, faces[front], owner[front], pixels, depth, eye)


def _covered(parts, scene: _Scene, pixels: np.ndarray, window, zero=(0., 0.)) -> tuple[Buffers, tuple[int, int]]:
    """The pixels of `window` (left, top, right, bottom) that the figure covers, and the corner (x, y) of the box that
    holds just these. `pixels` are the places of the points and `zero` that of the model's (0,0,0)."""
    left, top, right, bottom = window
    # rasterise only where the figure is; -1/depth is linear on the screen and grows with distance
    screen = np.column_stack([pixels[:, 0] - left, pixels[:, 1] - top, -1 / scene.depth])
    triangle, bary, _ = kit.raster(screen, scene.faces, np.eye(4), int(right - left), int(bottom - top))

    rows, columns = np.nonzero(triangle >= 0)
    hit = triangle[rows, columns]
    corners = scene.faces[hit]
    weights = bary[rows, columns] / scene.depth[corners]  # perspective correct
    weights /= weights.sum(axis=1, keepdims=True)
    owner = scene.owner[hit]

    albedo, normal, position, glow = (np.zeros((len(rows), 3)) for _ in range(4))
    occlusion, roughness, metal, trim = (np.zeros(len(rows)) for _ in range(4))
    glows = False
    for number, part in enumerate(parts):
        chosen = np.nonzero(owner == number)[0]
        if not len(chosen):
            continue

        def between(values):
            return np.einsum("nc,nci->ni", weights[chosen], values[corners[chosen]])

        position[chosen], uv = between(scene.positions), between(scene.uvs)
        normal[chosen] = _unit(between(scene.normals))
        albedo[chosen] = _sample(part.textures["base"], uv)[:, :3]
        maps = _sample(part.textures["surface"], uv)
        occlusion[chosen], roughness[chosen], metal[chosen], trim[chosen] = maps.T
        if part.textures.get("glow") is not None:
            glows = True
            glow[chosen] = _sample(part.textures["glow"], uv)[:, :3]

    surface = actor_look.Surface(albedo, normal, position, occlusion, roughness, metal, trim, glow if glows else None)
    first_row, first_column = (rows.min(), columns.min()) if len(rows) else (0, 0)
    shape = (int(rows.max() - first_row + 1), int(columns.max() - first_column + 1)) if len(rows) else (0, 0)
    x, y = int(left + first_column), int(top + first_row)
    found = Buffers(rows - first_row, columns - first_column, owner, surface, _unit(scene.eye - position), shape,
                    (float(zero[0] - x), float(zero[1] - y)))
    return found, (x, y)


def _window(pixels: np.ndarray, faces: np.ndarray):
    used = pixels[np.unique(faces)]
    return used.min(axis=0), used.max(axis=0)


def buffers(parts, camera: dict, rig_height: float, yaw: float, zoom: float = 1.) -> Buffers:
    """What the camera sees of `parts` before any light. Zoom 1 is the real size."""
    scene = _scene(parts, camera, rig_height, yaw)
    pixels = scene.pixels * zoom
    low, high = _window(pixels, scene.faces)
    window = (*np.floor(low).astype(int), *(np.ceil(high).astype(int) + 1))
    return _covered(parts, scene, pixels, window, _projected(camera, rig_height, np.zeros((1, 3)))[0][0] * zoom)[0]


def shaded(found: Buffers, parts, look: str) -> np.ndarray:
    """(N,3) 0..1, each part with the tint of its tier."""
    light = actor_look.lights()[look]
    colours = np.zeros((len(found.rows), 3))
    for number, part in enumerate(parts):
        chosen = np.nonzero(found.owner == number)[0]
        if not len(chosen):
            continue
        values = [None if value is None else value[chosen] for value in found.surface]
        surface = actor_look.Surface(*values)
        if part.textures.get("glow") is None:
            surface = surface._replace(glow=None)
        colours[chosen] = actor_look.shade(surface, found.view[chosen], light, tint=actor_look.tint(part.tier))
    return colours


def cut(parts, camera: dict, rig_height: float, look: str, yaw: float, zoom: float = 1.) -> Cut:
    """The figure alone: no ground, label or margin."""
    found = buffers(parts, camera, rig_height, yaw, zoom)
    image = np.zeros((*found.shape, 4), np.uint8)
    image[found.rows, found.columns, :3] = _bytes(shaded(found, parts, look))
    image[found.rows, found.columns, 3] = 255
    return Cut(image, found.origin)


def project(points: np.ndarray, camera: dict, rig_height: float, yaw: float, zoom: float = 1.) -> np.ndarray:
    """(N,2) pixels of model points from the pixel of (0,0,0)."""
    turned = np.asarray(points, float) @ _turn(yaw).T
    zero = _projected(camera, rig_height, np.zeros((1, 3)))[0]
    return (_projected(camera, rig_height, turned)[0] - zero) * zoom


def render(job: Job) -> tuple[np.ndarray, dict]:
    """(H,W,3) pixels and the box of the figure in them."""
    scene = _scene(job.parts, job.camera, job.rig_height, job.yaw)
    pixels = scene.pixels
    low, high = _window(pixels, scene.faces)

    if job.size == "real":
        width, height = job.camera["width"], job.camera["height"]
    else:
        if job.longest:
            zoom = job.camera["enlargedDrop"] / (high - low).max()
        else:
            zoom = job.camera["enlargedFigure"] / (high[1] - low[1])
        strip_width, strip_height = label.size(job.lines)
        span = (high - low) * zoom
        width = max(math.ceil(span[0]) + 2 * MARGIN, strip_width)
        height = math.ceil(span[1]) + 2 * MARGIN + strip_height
        pixels = (pixels - low) * zoom + ((width - span[0]) / 2, MARGIN)
        low, high = _window(pixels, scene.faces)

    left, top = np.maximum(np.floor(low).astype(int), 0)
    right, bottom = np.minimum(np.ceil(high).astype(int) + 1, (width, height))
    found, (x, y) = _covered(job.parts, scene, pixels, (left, top, right, bottom))

    image = np.empty((height, width, 3), np.uint8)
    image[:] = _bytes(actor_look.ground(actor_look.lights()[job.look]))
    image[found.rows + y, found.columns + x] = _bytes(shaded(found, job.parts, job.look))

    box = {"x": x, "y": y, "width": found.shape[1], "height": found.shape[0]}
    label.draw(image, job.lines)
    return image, box


def _write(path: Path, image: np.ndarray) -> None:
    """Beside its target and renamed into place, so a reader sees the old picture or the whole new one."""
    beside = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    try:
        Image.fromarray(image).save(beside, format="PNG")
        for attempt in range(1, TRIES + 1):
            try:
                os.replace(beside, path)
                return
            except OSError:  # somebody holds the target open
                if attempt == TRIES:
                    raise
                time.sleep(PAUSE_SECONDS)
    finally:
        beside.unlink(missing_ok=True)


def make(job: Job) -> dict:
    """Draws and writes one picture; what pictures.json says of it beyond its name."""
    image, box = render(job)
    _write(Path(job.path), image)
    return {"width": image.shape[1], "height": image.shape[0], "figure": box}
