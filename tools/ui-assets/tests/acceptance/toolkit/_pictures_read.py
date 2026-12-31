"""What the picture tests share: calling the picture tool, and reading its pictures without knowing their layout.

Contract PictureTool fixes the command line, not the layout of a picture or the keys of pictures.json. So a figure is
found by its pixels: the background is what the border of the picture is made of, and the figure is what is left.
"""
import atexit
import json
import math
import os
import shutil
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

TOOLS = Path(__file__).resolve().parents[3]
ROOT = TOOLS.parents[1]
DREAM = ROOT / "dream"
TOOL = TOOLS / "pictures"
BODY = "animations/players/human.glb"                      # HumanFigure.PlayerModelPath, under dream/
CLIPS = DREAM / "animations" / "clips" / "human"           # one file per clip (D-03)
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))                         # for contracts.*
# Pictures the user is asked to look at stay here (git-ignored); the rest goes to the temporary folder.
KEPT = ROOT / "artifacts" / "pictures" / "acceptance"

# picture_tool.md, "Camera": perspective, pitch 50, field of view 35 degrees, default yaw 45, the figure 1.2 world
# units tall, 1440x1024 at 18 m.
PITCH, FOV, CAMERA_YAW, DISTANCE, SCREEN_HEIGHT = 50.0, 35.0, 45.0, 18.0, 1024
WORLD_HEIGHT = 1.2
REST_HEIGHT = 2.6805                                       # HumanFigure.RestHeight, model units
# The height the camera looks at: cameraFocusHeight of human_rig.json, 1.899 rig units.
EYE = 1.899 * WORLD_HEIGHT / REST_HEIGHT

# REQ-4: visible means 2 px.
VISIBLE = 2
# A colour step smaller than this is shading noise, not a shape.
BACKGROUND_STEP = 6
PIXEL_STEP = 16


# the tool -------------------------------------------------------------------------------------

def need_tool():
    assert (TOOL / "__main__.py").is_file(), f"no picture tool: {TOOL.relative_to(ROOT).as_posix()}/__main__.py"


def scratch():
    """A new empty folder that is removed when the test file ends."""
    folder = Path(tempfile.mkdtemp(prefix="dream-pictures-"))
    atexit.register(shutil.rmtree, folder, ignore_errors=True)
    return folder


def call(args, env=None, timeout=900):
    need_tool()
    return subprocess.run([sys.executable, "-B", str(TOOL), *args], cwd=ROOT, env=env, capture_output=True,
                          text=True, errors="replace", timeout=timeout)


def render(args, out=None, env=None, timeout=900):
    """Runs one command into an empty folder and gives that folder; red with the tool's answer if it fails."""
    need_tool()
    if out is None:
        out = scratch()
    elif out.exists():
        shutil.rmtree(out)                                 # a picture of an earlier run proves nothing
    done = call([*args, "--out", str(out)], env=env, timeout=timeout)
    assert done.returncode == 0, (f"pictures {' '.join(args)}: exit {done.returncode}\n"
                                  f"{(done.stdout + done.stderr)[-1500:]}")
    assert list(out.glob("*.png")), f"pictures {' '.join(args)}: exit 0, but no picture in {out}"
    note = out / "pictures.json"
    assert note.is_file(), f"pictures {' '.join(args)}: no pictures.json"
    json.loads(note.read_text(encoding="utf-8"))
    return out


def pictures(folder, size=None):
    found = sorted(folder.glob(f"*.{size}.png" if size else "*.png"))
    assert found, f"no {size or ''} picture in {folder}: {[p.name for p in folder.iterdir()]}"
    return found


def picture(args, size="real", out=None, env=None):
    """The one picture of a command for one look, one yaw and one size."""
    found = pictures(render([*args, "--size", size], out=out, env=env), size)
    assert len(found) == 1, f"pictures {' '.join(args)}: one picture expected, got {[p.name for p in found]}"
    return load(found[0])


def load(path):
    with Image.open(path) as image:
        return np.asarray(image.convert("RGB"), dtype=np.int16).copy()


# masks ----------------------------------------------------------------------------------------

def foreground(image):
    """What is not one of the colours the border of the picture is made of (at least 1 % of the border each)."""
    border = np.concatenate([image[0], image[-1], image[:, 0], image[:, -1]])
    colours, counts = np.unique(border, axis=0, return_counts=True)
    mask = np.ones(image.shape[:2], bool)
    for colour in colours[counts >= .01 * len(border)]:
        mask &= np.abs(image - colour).max(axis=2) > BACKGROUND_STEP
    return mask


def _grow(mask):
    out = mask.copy()
    out[1:] |= mask[:-1]
    out[:-1] |= mask[1:]
    wide = out.copy()
    wide[:, 1:] |= out[:, :-1]
    wide[:, :-1] |= out[:, 1:]
    return wide


def _shrink(mask):
    return ~_grow(~mask)


def opened(mask):
    """Without lines thinner than 3 px: ruled ground and frames between cells."""
    return _grow(_shrink(mask)) & mask


def components(mask):
    """The connected parts of a mask, largest first, as (area, (y0, y1, x0, x1), runs); a run is (row, from, to)."""
    parent, runs, above = [], [], []

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for y, row in enumerate(mask):
        edges = np.flatnonzero(np.diff(np.concatenate(([0], row.view(np.int8), [0]))))
        here = []
        for start, end in zip(edges[::2].tolist(), edges[1::2].tolist()):
            here.append((start, end, len(runs)))
            parent.append(len(runs))
            runs.append((y, start, end))
            for other_start, other_end, other in above:
                if other_start <= end and start <= other_end:          # touching at a corner counts
                    parent[root(other)] = root(here[-1][2])
        above = here
    groups = {}
    for i, run in enumerate(runs):
        groups.setdefault(root(i), []).append(run)
    found = []
    for group in groups.values():
        box = (min(r[0] for r in group), max(r[0] for r in group) + 1,
               min(r[1] for r in group), max(r[2] for r in group))
        found.append((sum(r[2] - r[1] for r in group), box, group))
    return sorted(found, key=lambda part: -part[0])


def part_mask(part, shape):
    mask = np.zeros(shape, bool)
    for y, start, end in part[2]:
        mask[y, start:end] = True
    return mask


def figure(image):
    """The mask of the largest shape in a picture; the label's letters are far smaller."""
    mask = foreground(image)
    assert mask.mean() < .7, "the background is not flat: more than 70 % of the picture differs from its border"
    parts = components(mask)
    # a figure stands about 91 px high at real size (D-69); a tenth of that is no figure and no item
    assert parts and parts[0][1][1] - parts[0][1][0] >= 9, "no figure in the picture"
    return part_mask(parts[0], mask.shape)


def box(mask):
    ys, xs = np.nonzero(mask)
    assert len(ys), "an empty shape"
    return int(ys.min()), int(ys.max()) + 1, int(xs.min()), int(xs.max()) + 1


def height(mask):
    y0, y1, _, _ = box(mask)
    return y1 - y0


def width(mask):
    _, _, x0, x1 = box(mask)
    return x1 - x0


def crop(mask):
    y0, y1, x0, x1 = box(mask)
    return mask[y0:y1, x0:x1]


def stand(a, b):
    """Two cut-out arrays on canvases of one size, standing on the same ground with their middles above each other."""
    high = max(a.shape[0], b.shape[0]) + 8
    wide = max(a.shape[1], b.shape[1]) + 8
    out = []
    for part in (a, b):
        canvas = np.zeros((high, wide, *part.shape[2:]), part.dtype)
        top, left = high - 4 - part.shape[0], (wide - part.shape[1]) // 2
        canvas[top:top + part.shape[0], left:left + part.shape[1]] = part
        out.append(canvas)
    return out


# differences ----------------------------------------------------------------------------------

def changed(a, b, inside=None):
    """The pixels that differ visibly; `inside` limits where to look."""
    assert a.shape == b.shape, f"the pictures differ in size, {a.shape[1]}x{a.shape[0]} and {b.shape[1]}x{b.shape[0]}"
    mask = np.abs(a - b).max(axis=2) > PIXEL_STEP
    return mask & inside if inside is not None else mask


def differ(a, b):
    """Whether two pictures of one framing show something else around the figure: a patch of 2x2 px at least.

    The label lies outside the figures' boxes, so its text does not count.
    """
    both = figure(a) | figure(b)
    y0, y1, x0, x1 = box(both)
    around = np.zeros(both.shape, bool)
    around[y0:y1, x0:x1] = True
    return int(changed(a, b, around).sum()) >= VISIBLE * VISIBLE


def outline_difference(a, b):
    """The share of the one outline that lies more than 2 px from the other, both shapes standing on one ground."""
    a, b = stand(crop(a), crop(b))
    edges = [m & ~_shrink(m) for m in (a, b)]
    far = []
    for mine, other in (edges, edges[::-1]):
        near = other
        for _ in range(VISIBLE):
            near = _grow(near)
        far.append(float((mine & ~near).sum()) / float(mine.sum()))
    return sum(far) / 2


# film strips ----------------------------------------------------------------------------------

def frames(image):
    """The figures of a film strip as cut-out pictures, in reading order: every shape of a figure's size."""
    mask = opened(foreground(image))
    parts = components(mask)
    assert parts, "nothing in the strip"
    tallest = max(p[1][1] - p[1][0] for p in parts)
    largest = parts[0][0]
    # a figure that lies down or is seen from the side still covers more than a third of the largest; text does not
    figures = [p for p in parts if p[0] >= .35 * largest]
    out = []
    for part in sorted(figures, key=lambda p: (p[1][0] + p[1][1]) // (2 * max(tallest, 1)) * 10 ** 6 + p[1][2]):
        y0, y1, x0, x1 = part[1]
        cut = image[y0:y1, x0:x1].copy()
        cut[~part_mask(part, mask.shape)[y0:y1, x0:x1]] = 0
        out.append(cut)
    return out


def distinct(cuts):
    """How many of the cut-out frames differ visibly from every one kept before."""
    kept = []
    for cut in cuts:
        for other in kept:
            a, b = stand(cut, other)
            if int((np.abs(a - b).max(axis=2) > PIXEL_STEP).sum()) < VISIBLE * VISIBLE:
                break
        else:
            kept.append(cut)
    return len(kept)


# the game's camera ----------------------------------------------------------------------------

def project(points, yaw):
    """Rig points to pixels of a 1440x1024 picture by the game's camera, the figure turned by `yaw` degrees.

    Yaw 0 looks along +Z and grows towards +X, as the game turns a player, so 45 faces the camera.
    """
    turn, pitch, around = math.radians(yaw), math.radians(PITCH), math.radians(CAMERA_YAW)
    points = np.asarray(points, float) * (WORLD_HEIGHT / REST_HEIGHT)
    x, y, z = points[:, 0], points[:, 1], points[:, 2]
    world = np.stack([math.cos(turn) * x + math.sin(turn) * z, y, -math.sin(turn) * x + math.cos(turn) * z], 1)
    towards = np.array([math.cos(pitch) * math.cos(around), math.sin(pitch), math.cos(pitch) * math.sin(around)])
    target = np.array([0.0, EYE, 0.0])
    eye = target + towards * DISTANCE
    forward = -towards
    right = np.cross(forward, [0.0, 1.0, 0.0])
    right /= np.linalg.norm(right)
    up = np.cross(right, forward)
    seen = world - eye
    focal = SCREEN_HEIGHT / 2 / math.tan(math.radians(FOV) / 2)
    depth = seen @ forward
    return np.stack([720 + focal * (seen @ right) / depth, 512 - focal * (seen @ up) / depth], 1)


def silhouette(points, faces, scale=1.0):
    """The mask of a mesh given in projected pixels, `scale` times as large."""
    points = np.asarray(points) * scale
    points = points - points.min(axis=0) + 2
    size = tuple(int(v) + 3 for v in points.max(axis=0))
    canvas = Image.new("L", size, 0)
    draw = ImageDraw.Draw(canvas)
    for face in faces:
        draw.polygon([(float(points[i, 0]), float(points[i, 1])) for i in face], fill=255, outline=255)
    return np.asarray(canvas) > 0


def overlap(a, b):
    """Intersection over union of two shapes standing on one ground."""
    a, b = stand(crop(a), crop(b))
    return float((a & b).sum()) / float((a | b).sum())


# the posed body ------------------------------------------------------------------------------

def shipped_clips():
    """The names of the human clips that ship; never an empty list."""
    found = sorted(path.stem for path in CLIPS.glob("*.glb"))
    assert found, f"no human clip ships: {CLIPS.relative_to(ROOT).as_posix()}/*.glb is empty"
    return found


def clip(name):
    from contracts import artkit
    return artkit.read_clip(artkit.shipped(f"animations/clips/human/{name}.glb"))


def a_gait(names):
    """Two gaits that walk forward, the slowest and the fastest, known by the speed in their file."""
    speeds = {name: clip(name).meta for name in names}
    gaits = sorted((float(meta["speed"]), name) for name, meta in speeds.items()
                   if "speed" in meta and float(meta.get("direction", 0)) == 0)
    assert len(gaits) >= 2, f"two forward gaits are needed, the shipped clips give {[g[1] for g in gaits]}"
    return gaits[0][1], gaits[-1][1]


def posed(name, seconds):
    """The body mesh in the pose ClipPlayer gives, and the grips: (points, faces, {"grip-l": point, "grip-r": point})."""
    from contracts import artkit, clip_player
    rig = artkit.load_rig()
    assert (DREAM / BODY).is_file(), f"no body of the new figure: dream/{BODY}"
    mesh = artkit.read_asset(artkit.shipped(BODY)).mesh
    joints = clip_player.pose_at(name, seconds).joints
    points, _ = artkit.skin(rig, mesh, joints)
    grips = {}
    for socket in ("grip-l", "grip-r"):
        joint, local = rig.sockets[socket]
        grips[socket] = (joints[rig.joints.index(joint)] @ local)[:3, 3]
    return points, mesh.faces, grips


def in_parallel(work, cases):
    """Runs work(case) for every case, a few at a time, and reports every red one together."""
    assert cases, "no case to try"

    def one(case):
        try:
            return case, work(case), None
        except Exception as error:                         # each case is reported by name
            return case, None, f"{case}: {type(error).__name__}: {error}"

    with ThreadPoolExecutor(min(6, os.cpu_count() or 1)) as pool:
        done = list(pool.map(one, cases))
    red = [why for _, _, why in done if why]
    assert not red, f"{len(red)} of {len(cases)} failed, the first three:\n" + "\n".join(red[:3])
    return {case: result for case, result, _ in done}
