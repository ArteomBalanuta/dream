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


def _projected(job: Job, points: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Pixels (N,2) at the real size, depths (N,) and the eye, all for points already turned, in rig units."""
    camera = job.camera
    scale = camera["figureHeight"] / job.rig_height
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


def render(job: Job) -> tuple[np.ndarray, dict]:
    """(H,W,3) pixels and the box of the figure in them."""
    turn = math.radians(job.yaw)
    rotation = np.array([[math.cos(turn), 0, math.sin(turn)], [0, 1, 0], [-math.sin(turn), 0, math.cos(turn)]])
    positions = np.concatenate([part.positions for part in job.parts]) @ rotation.T
    normals = np.concatenate([part.normals for part in job.parts]) @ rotation.T
    uvs = np.concatenate([part.uvs for part in job.parts])
    firsts = np.cumsum([0] + [len(part.positions) for part in job.parts])
    faces = np.concatenate([part.faces + first for part, first in zip(job.parts, firsts)])
    owner = np.repeat(np.arange(len(job.parts)), [len(part.faces) for part in job.parts])

    pixels, depth, eye = _projected(job, positions)
    # as the game: only faces that turn their front to the camera
    a, b, c = (positions[faces[:, i]] for i in range(3))
    front = np.einsum("fi,fi->f", np.cross(b - a, c - a), eye - a) > 0
    faces, owner = faces[front], owner[front]
    used = pixels[np.unique(faces)]
    low, high = used.min(axis=0), used.max(axis=0)

    if job.size == "real":
        width, height = job.camera["width"], job.camera["height"]
    else:
        zoom = job.camera["enlargedFigure"] / (high[1] - low[1])
        strip_width, strip_height = label.size(job.lines)
        span = (high - low) * zoom
        width = max(math.ceil(span[0]) + 2 * MARGIN, strip_width)
        height = math.ceil(span[1]) + 2 * MARGIN + strip_height
        pixels = (pixels - low) * zoom + ((width - span[0]) / 2, MARGIN)
        low, high = (pixels[np.unique(faces)].min(axis=0), pixels[np.unique(faces)].max(axis=0))

    # rasterise only where the figure is; -1/depth is linear on the screen and grows with distance
    left, top = np.maximum(np.floor(low).astype(int), 0)
    right, bottom = np.minimum(np.ceil(high).astype(int) + 1, (width, height))
    screen = np.column_stack([pixels[:, 0] - left, pixels[:, 1] - top, -1 / depth])
    triangle, bary, _ = kit.raster(screen, faces, np.eye(4), int(right - left), int(bottom - top))

    light = actor_look.lights()[job.look]
    image = np.empty((height, width, 3), np.uint8)
    image[:] = _bytes(actor_look.ground(light))
    rows, columns = np.nonzero(triangle >= 0)
    hit = triangle[rows, columns]
    corners = faces[hit]
    weights = bary[rows, columns] / depth[corners]  # perspective correct
    weights /= weights.sum(axis=1, keepdims=True)

    def between(values, chosen):
        return np.einsum("nc,nci->ni", weights[chosen], values[corners[chosen]])

    for number, part in enumerate(job.parts):
        chosen = np.nonzero(owner[hit] == number)[0]
        if not len(chosen):
            continue
        at, uv = between(positions, chosen), between(uvs, chosen)
        maps = _sample(part.textures["surface"], uv)
        glow = part.textures.get("glow")
        surface = actor_look.Surface(
            albedo=_sample(part.textures["base"], uv)[:, :3], normal=_unit(between(normals, chosen)), position=at,
            occlusion=maps[:, 0], roughness=maps[:, 1], metal=maps[:, 2], trim=maps[:, 3],
            glow=None if glow is None else _sample(glow, uv)[:, :3])
        colour = actor_look.shade(surface, _unit(eye - at), light, tint=actor_look.tint(part.tier))
        image[rows[chosen] + top, columns[chosen] + left] = _bytes(colour)

    box = {"x": int(left + columns.min()), "y": int(top + rows.min()),
           "width": int(columns.max() - columns.min() + 1), "height": int(rows.max() - rows.min() + 1)}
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
