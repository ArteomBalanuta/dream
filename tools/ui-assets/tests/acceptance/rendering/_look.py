"""Measuring helper of the material and light tests: textures, shaded colours, edges and creases.

What a test reads and shades comes from the contracts (read_asset, material, lights, shade, ground); what it measures
is numpy of this file. The rasteriser is this file's own, because ArtKit's `raster` does not say what its `view` is.

Conventions: rig units, +Y up, +Z forward. One unit is 40 px at 1440 x 1024 and 18 m (picture_tool.md). The camera is
IsometricView's (pitch 50, yaw 45), taken orthographic: at 18 m the figure is too small for perspective to matter.
`view` given to `shade` is the unit vector from the surface toward the eye, as in the engine's shaders. Colours are
what `shade` returns, the value the screen shows.
"""
import json
import sys
from pathlib import Path
from typing import NamedTuple

import numpy as np

TOOLS = Path(__file__).resolve().parents[3]
REPO = TOOLS.parents[1]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import actor_look, artkit  # noqa: E402

CONTRACT = json.loads((TOOLS / "contracts" / "actor_asset.json").read_text(encoding="utf-8"))
MANIFEST = json.loads((TOOLS / "contracts" / "item_manifest.json").read_text(encoding="utf-8"))
LOOK = CONTRACT["look"]
ANIMATIONS = REPO / "dream" / "animations"
EQUIPMENT = ANIMATIONS / "equipment"
BODY = ANIMATIONS / "players" / "human.glb"

# --------------------------------------------------------------------------- the items (plan, "Literals"; D-28)


def _ids(prefix: str, names: str) -> list[str]:
    return [f"{prefix}.{name}" for name in names.split()]


WORN = (_ids("worn.head", "leather-cap iron-helm greathelm sorcerer-crown")
        + _ids("worn.body", "leather-vest chain-hauberk plate-cuirass sorcerer-regalia")
        + _ids("worn.hands", "leather-gloves iron-gauntlets plate-gauntlets sorcerer-gauntlets")
        + _ids("worn.legs", "leather-leggings chain-chausses plated-leggings plate-greaves sorcerer-greaves")
        + _ids("worn.feet", "leather-boots iron-boots plate-sabatons sorcerer-sabatons")
        + _ids("worn.back", "travel-cloak hooded-cloak grave-mantle sorcerer-mantle gossamer-wings")
        + _ids("worn.companion", "ember-wisp"))
HELD = (_ids("held.weapon", "dagger short-sword iron-blade sword greatsword axe hand-axe mace hammer spear bow "
             "short-bow staff bone-staff")
        + _ids("held.shield", "buckler kite tower")
        + _ids("held.tool", "blade maul builder torch lantern")
        + _ids("held.gear", "ward-lantern"))
ITEMS = WORN + HELD


def _set(head: str, body: str, hands: str, legs: str, feet: str, back: str) -> list[str]:
    return [f"worn.head.{head}", f"worn.body.{body}", f"worn.hands.{hands}", f"worn.legs.{legs}",
            f"worn.feet.{feet}", f"worn.back.{back}"]


SETS = {
    "leather": _set("leather-cap", "leather-vest", "leather-gloves", "leather-leggings", "leather-boots",
                    "travel-cloak"),
    "iron": _set("iron-helm", "chain-hauberk", "iron-gauntlets", "chain-chausses", "iron-boots", "hooded-cloak"),
    "plate": _set("greathelm", "plate-cuirass", "plate-gauntlets", "plate-greaves", "plate-sabatons", "grave-mantle"),
    "sorcerer": _set("sorcerer-crown", "sorcerer-regalia", "sorcerer-gauntlets", "sorcerer-greaves",
                     "sorcerer-sabatons", "sorcerer-mantle"),
}
CLOAKS = _ids("worn.back", "travel-cloak hooded-cloak grave-mantle sorcerer-mantle")

# --------------------------------------------------------------------------- failing


def report(requirement: str, failures: list[str]) -> None:
    """All failures of a loop together, at most 20 lines."""
    if failures:
        shown = failures[:20]
        if len(failures) > 20:
            shown[-1] = f"... and {len(failures) - 19} more"
        raise AssertionError(f"{requirement}: {len(failures)} failed\n  " + "\n  ".join(shown))


def item_file(visual_id: str) -> Path:
    return EQUIPMENT / f"{visual_id}.glb"


def need_files(requirement: str, paths: list[Path], what: str) -> None:
    """The first assertion of a test, before a contract call that may raise."""
    missing = [p for p in paths if not p.is_file()]
    if missing:
        folder = missing[0].parent.relative_to(REPO).as_posix()
        raise AssertionError(f"{requirement}: {len(paths)} {what} expected, {len(paths) - len(missing)} found in "
                             f"{folder}; first missing: {missing[0].name}")


def contract(requirement: str, what: str, call, *args, **kwargs):
    """A contract call whose failure names the requirement and what is missing."""
    try:
        return call(*args, **kwargs)
    except Exception as error:
        raise AssertionError(f"{requirement}: {what} is not there: {type(error).__name__}: {error}") from error


_ASSETS: dict = {}


def load(requirement: str, path: Path):
    if path not in _ASSETS:
        _ASSETS[path] = contract(requirement, f"reading {path.name}", lambda: artkit.read_asset(path.read_bytes()))
    return _ASSETS[path]


def look_light(requirement: str, name: str):
    return contract(requirement, f"ActorLook light {name!r}", lambda: actor_look.lights()[name])


def unlit_by_points(light):
    return light._replace(points=())


def ground_of(requirement: str, light) -> np.ndarray:
    return np.asarray(contract(requirement, "ActorLook.ground", actor_look.ground, light), dtype=float)


def material_of(requirement: str, kind: str):
    return contract(requirement, f"ActorLook.material({kind!r})", actor_look.material, kind)


def shade(requirement: str, samples: dict, view: np.ndarray, light) -> np.ndarray:
    """(N,3) from a dict of the fields of Surface; `view` is (3,) toward the eye or (N,3)."""
    count = len(samples["albedo"])

    def call():
        surface = actor_look.Surface(**{f: samples.get(f) for f in actor_look.Surface._fields})
        return actor_look.shade(surface, np.broadcast_to(view, (count, 3)).copy(), light)

    rgb = np.asarray(contract(requirement, "ActorLook.shade", call), dtype=float)
    assert rgb.shape == (count, 3), f"{requirement}: shade gave {rgb.shape} for {count} points"
    return rgb


# --------------------------------------------------------------------------- colour

LUMA = np.array((0.2126, 0.7152, 0.0722))


def luminance(rgb: np.ndarray) -> np.ndarray:
    return np.asarray(rgb, dtype=float) @ LUMA


def lab(rgb) -> np.ndarray:
    """CIE Lab (D65) of a colour the screen shows, read as sRGB."""
    c = np.clip(np.asarray(rgb, dtype=float), 0, 1)
    linear = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    xyz = linear @ np.array(((0.4124, 0.2126, 0.0193), (0.3576, 0.7152, 0.1192), (0.1805, 0.0722, 0.9505)))
    xyz = xyz / np.array((0.95047, 1.0, 1.08883))
    f = np.where(xyz > (6 / 29) ** 3, np.cbrt(xyz), xyz / (3 * (6 / 29) ** 2) + 4 / 29)
    return np.stack((116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])), axis=-1)


# look.setKinds.minLab: told apart at a glance.
MIN_LAB = LOOK["setKinds"]["minLab"]


def close_pairs(colours: dict) -> list[str]:
    """The pairs of named colours nearer than MIN_LAB."""
    names = list(colours)
    found = []
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            distance = float(np.linalg.norm(lab(colours[a]) - lab(colours[b])))
            if distance < MIN_LAB:
                found.append(f"{a} and {b} are {distance:.1f} apart in Lab, at least {MIN_LAB} wanted")
    return found


# --------------------------------------------------------------------------- rasteriser


def _cross(a, b, c):
    return (b[..., 0] - a[..., 0]) * (c[..., 1] - a[..., 1]) - (b[..., 1] - a[..., 1]) * (c[..., 0] - a[..., 0])


def raster(points: np.ndarray, faces: np.ndarray, depth: np.ndarray, width: int, height: int, cull: bool):
    """Pixel number, triangle and barycentrics of the nearest triangle per covered pixel centre. `points` are pixel
    coordinates (y down), a larger depth is farther; with `cull` only faces that are counter-clockwise from the eye."""
    tri = points[faces]
    area = _cross(tri[:, 0], tri[:, 1], tri[:, 2])
    keep = area < -1e-12 if cull else np.abs(area) > 1e-12   # y is down, so a front face turns negative
    number = np.nonzero(keep)[0]
    tri, area = tri[keep], area[keep]
    low = np.maximum(np.ceil(tri.min(axis=1) - 0.5).astype(int), 0)
    high = np.minimum(np.floor(tri.max(axis=1) - 0.5).astype(int), np.array((width - 1, height - 1)))
    size = (high - low + 1).max(axis=1) if len(tri) else np.zeros(0, int)
    some = (high >= low).all(axis=1)
    pixels, ids, barys, depths = [], [], [], []
    bucket = 1
    while some.any():
        chosen = np.nonzero(some & (size <= bucket))[0]
        some[chosen] = False
        offsets = np.stack(np.meshgrid(np.arange(bucket), np.arange(bucket)), axis=-1).reshape(-1, 2)
        step = max(1, 400_000 // len(offsets))
        for start in range(0, len(chosen), step):
            c = chosen[start:start + step]
            xy = low[c][:, None, :] + offsets[None, :, :]
            centre = xy + 0.5
            t = tri[c][:, None, :, :]
            w = np.stack((_cross(t[:, :, 1], t[:, :, 2], centre), _cross(t[:, :, 2], t[:, :, 0], centre),
                          _cross(t[:, :, 0], t[:, :, 1], centre)), axis=-1) / area[c][:, None, None]
            inside = (w >= -1e-9).all(axis=-1) & (xy <= high[c][:, None, :]).all(axis=-1)
            face, sample = np.nonzero(inside)
            if not len(face):
                continue
            where = xy[face, sample]
            pixels.append(where[:, 1] * width + where[:, 0])
            ids.append(number[c][face])
            barys.append(w[face, sample])
            depths.append((w[face, sample] * depth[faces[number[c][face]]]).sum(axis=1))
        bucket *= 2
    if not pixels:
        return np.zeros(0, int), np.zeros(0, int), np.zeros((0, 3))
    pixels, ids, barys, depths = (np.concatenate(a) for a in (pixels, ids, barys, depths))
    order = np.lexsort((depths, pixels))
    first = order[np.unique(pixels[order], return_index=True)[1]]
    return pixels[first], ids[first], barys[first]


# --------------------------------------------------------------------------- textures


def _sample(texture: np.ndarray, uv: np.ndarray) -> np.ndarray:
    """Nearest texel, 0..1; v = 0 is the top row, as in glTF."""
    height, width = texture.shape[:2]
    x = np.clip((uv[:, 0] % 1.0 * width).astype(int), 0, width - 1)
    y = np.clip((uv[:, 1] % 1.0 * height).astype(int), 0, height - 1)
    return texture[y, x].astype(float) / 255.0


def surface_values(textures, uv: np.ndarray) -> dict:
    """The fields of Surface that come from the maps (actor_asset.json `maps`)."""
    base = _sample(textures["base"], uv)
    maps = _sample(textures["surface"], uv)
    values = {"albedo": base[:, :3], "occlusion": maps[:, 0], "roughness": maps[:, 1], "metal": maps[:, 2],
              "trim": maps[:, 3] if maps.shape[1] > 3 else np.zeros(len(uv))}
    glow = textures.get("glow")
    values["glow"] = None if glow is None else _sample(glow, uv)[:, :3]
    return values


def meshes_of(asset) -> list:
    return [m for m in (asset.mesh, asset.second) if m is not None]


def texels(asset) -> dict:
    """The maps at every texel of the base map that a face covers, so that unused atlas space does not count."""
    height, width = asset.textures["base"].shape[:2]
    covered = []
    for mesh in meshes_of(asset):
        points = np.asarray(mesh.uvs, dtype=float) * (width, height)
        faces = np.asarray(mesh.faces)
        covered.append(raster(points, faces, np.zeros(len(points)), width, height, cull=False)[0])
    pixel = np.unique(np.concatenate(covered))
    uv = np.stack((pixel % width + 0.5, pixel // width + 0.5), axis=1) / (width, height)
    return surface_values(asset.textures, uv)


def colour_count(albedo: np.ndarray) -> int:
    return len(np.unique(np.round(albedo * 255).astype(int), axis=0))


def map_size_problem(name: str, textures, largest: int, smallest: int) -> list[str]:
    """Base: square, a power of two, within the sizes of the contracts. Surface: square, the base's size or half
    of it (`maps.surface.sizeOfBase`)."""
    problems = []
    for role in ("base", "surface"):
        if role not in textures:
            return [f"{name}: no {role} map"]
    height, width = textures["base"].shape[:2]
    if width != height or width & (width - 1) or not smallest <= width <= largest:
        problems.append(f"{name}: base map {width} x {height}, a square of {smallest} to {largest} px wanted")
    shape = textures["surface"].shape[:2]
    allowed = [(int(width * f),) * 2 for f in CONTRACT["maps"]["surface"]["sizeOfBase"]]
    if shape not in allowed:
        problems.append(f"{name}: surface map {shape[1]} x {shape[0]}, one of {allowed} wanted")
    return problems


def size_range(visual_id: str) -> tuple[int, int]:
    """(largest, smallest): `sizes` of actor_asset.json by the item's kind, and the floor of model.texturePixels."""
    slot = MANIFEST["slotOfPrefix"][visual_id.rsplit(".", 1)[0]]
    sizes = CONTRACT["sizes"]
    largest = sizes["bodySlot"] if slot == "Body" else sizes["wisp"] if slot == "Companion" else sizes["other"]
    return largest, MANIFEST["fields"]["model.texturePixels"]["bySlot"][slot][0]


# --------------------------------------------------------------------------- the kinds of material

SEVEN = ("steel", "iron", "gold", "leather", "cloth", "wood", "bone")
# chosen: painting moves metalness a little and keeps roughness in the kind's range.
METAL_SLACK, ROUGHNESS_SLACK = 0.1, 0.02


def kinds(albedo: np.ndarray, metal: np.ndarray, roughness: np.ndarray) -> np.ndarray:
    """(N,) number in SEVEN, -1 for none: the row whose metalness and roughness fit, and of several the one with the
    nearest albedo."""
    rows = CONTRACT["materials"]
    distance = np.full((len(SEVEN), len(albedo)), np.inf)
    for i, kind in enumerate(SEVEN):
        row = rows[kind]
        low, high = row["roughnessRange"]
        fits = ((np.abs(metal - row["metal"]) <= METAL_SLACK)
                & (roughness >= low - ROUGHNESS_SLACK) & (roughness <= high + ROUGHNESS_SLACK))
        # cloth has no albedo and shares its roughness with no other row
        away = 0.0 if row["albedo"] is None else np.linalg.norm(albedo - row["albedo"], axis=1)
        distance[i] = np.where(fits, away, np.inf)
    return np.where(np.isfinite(distance.min(axis=0)), distance.argmin(axis=0), -1)


def albedo_fits(kind: str, albedo: np.ndarray) -> bool:
    """limits.plateAlbedoMeanTolerance: how far the mean albedo of a surface may be from its material's."""
    row = CONTRACT["materials"][kind]["albedo"]
    if row is None:
        return True
    tolerance = CONTRACT["limits"]["plateAlbedoMeanTolerance"]
    return bool(abs(luminance(np.median(albedo, axis=0)) - luminance(row)) <= tolerance * luminance(row))


# --------------------------------------------------------------------------- pictures

PX_PER_UNIT = 40      # 1440 x 1024 at 18 m (picture_tool.md)
SUPER = 4             # samples per pixel along each axis, averaged as the eye averages them
FACINGS = (45, 135, 225, 315)   # turns of the figure as in picture_tool: 45 faces the camera
FRONT_AND_BACK = (45, 225)


def to_eye() -> np.ndarray:
    pitch, yaw = np.radians(50.0), np.radians(45.0)
    return np.array((np.cos(pitch) * np.cos(yaw), np.sin(pitch), np.cos(pitch) * np.sin(yaw)))


def turned(points: np.ndarray, degrees: float) -> np.ndarray:
    a = np.radians(degrees)
    return np.asarray(points, dtype=float) @ np.array(((np.cos(a), 0, -np.sin(a)), (0, 1, 0),
                                                       (np.sin(a), 0, np.cos(a))))


def camera(positions: np.ndarray):
    """Sample coordinates (y down) and depth of world points, and the width and height of the picture."""
    eye = to_eye()
    right = np.cross(-eye, (0.0, 1.0, 0.0))
    right /= np.linalg.norm(right)
    up = np.cross(right, -eye)
    scale = PX_PER_UNIT * SUPER
    points = np.stack((positions @ right, -(positions @ up)), axis=1) * scale
    # an empty border of two pixels, on a corner of the pixel grid
    points -= (np.floor(points.min(axis=0) / SUPER) - 2) * SUPER
    width, height = ((np.ceil(points.max(axis=0) / SUPER).astype(int) + 2) * SUPER)
    return points, -(positions @ eye), int(width), int(height)


class Samples(NamedTuple):
    pixel: np.ndarray     # (N,) sample number in a picture of width x height
    values: dict          # the fields of Surface, one row per sample
    depth: np.ndarray     # (N,)
    width: int
    height: int


def draw(assets: list, facing: float) -> Samples:
    """The samples of the assets at rest, turned and seen by the camera. Worn meshes stand in rig space already."""
    positions, normals, uvs, faces, owner = [], [], [], [], []
    count = 0
    for asset in assets:
        for mesh in meshes_of(asset):
            positions.append(turned(mesh.positions, facing))
            normals.append(turned(mesh.normals, facing))
            uvs.append(np.asarray(mesh.uvs, dtype=float))
            faces.append(np.asarray(mesh.faces) + count)
            owner.append((asset, len(mesh.faces)))
            count += len(mesh.positions)
    positions, normals, uvs, faces = (np.concatenate(a) for a in (positions, normals, uvs, faces))
    points, depth, width, height = camera(positions)
    pixel, triangle, bary = raster(points, faces, depth, width, height, cull=True)

    def mix(attribute):
        return (attribute[faces[triangle]] * bary[:, :, None]).sum(axis=1)

    normal = mix(normals)
    normal /= np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-12)
    uv = mix(uvs)
    values = {"albedo": np.zeros((len(pixel), 3)), "glow": np.zeros((len(pixel), 3)),
              **{f: np.zeros(len(pixel)) for f in ("occlusion", "roughness", "metal", "trim")}}
    ends = np.cumsum([n for _, n in owner])
    which = np.searchsorted(ends, triangle, side="right")
    for i, (asset, _) in enumerate(owner):
        mine = which == i
        if mine.any():
            for field, got in surface_values(asset.textures, uv[mine]).items():
                if got is not None:
                    values[field][mine] = got
    values["normal"], values["position"] = normal, mix(positions)
    return Samples(pixel, values, mix(depth[:, None])[:, 0], width, height)


def to_pixels(samples: Samples, value: np.ndarray, chosen: np.ndarray | None = None):
    """The real picture: mean of the chosen samples in each pixel, and the share of the pixel they cover."""
    pixel = samples.pixel if chosen is None else samples.pixel[chosen]
    value = value if chosen is None else value[chosen]
    width, height = samples.width // SUPER, samples.height // SUPER
    where = (pixel // samples.width // SUPER) * width + pixel % samples.width // SUPER
    count = np.bincount(where, minlength=width * height).astype(float)
    columns = value.reshape(len(value), -1).T
    mean = np.stack([np.bincount(where, weights=c, minlength=width * height) for c in columns], axis=1)
    mean /= np.maximum(count, 1)[:, None]
    mean = mean.reshape(height, width, -1)
    if value.ndim == 1:
        mean = mean[:, :, 0]
    return mean, (count / SUPER ** 2).reshape(height, width)


# --------------------------------------------------------------------------- detail and occlusion

# chosen: a step of 2/255 is the least that is more than rounding, and one neighbour pair in ten that shows it is
# more than the seam of one flat patch against another (about 3 pairs in 100 on a piece 30 px wide).
DETAIL_STEP, DETAIL_SHARE = 2 / 255, 0.10
# chosen: occlusion that differs by a tenth of the light across what is seen.
OCCLUSION_SPREAD = 0.10


def detail_share(value: np.ndarray, full: np.ndarray) -> float:
    """Share of neighbouring pixel pairs, both fully covered, whose values differ by DETAIL_STEP."""
    differ = total = 0
    for axis in (0, 1):
        both = full & np.roll(full, -1, axis)
        differ += int((both & (np.abs(value - np.roll(value, -1, axis)) >= DETAIL_STEP - 1e-9)).sum())
        total += int(both.sum())
    return differ / total if total else 0.0


def spread(value: np.ndarray) -> float:
    return float(np.percentile(value, 95) - np.percentile(value, 5)) if len(value) else 0.0


def detail_problems(name: str, share: float, occlusion: float) -> list[str]:
    problems = []
    if share < DETAIL_SHARE:
        problems.append(f"{name}: {share:.0%} of neighbouring pixels differ at real size, at least "
                        f"{DETAIL_SHARE:.0%} wanted")
    if occlusion < OCCLUSION_SPREAD:
        problems.append(f"{name}: occlusion of what is seen varies by {occlusion:.2f}, at least "
                        f"{OCCLUSION_SPREAD} wanted")
    return problems


# --------------------------------------------------------------------------- shapes to shade


def sphere(albedo, metal: float, roughness: float, trim: float = 0.0, radius: float = 0.25) -> dict:
    """A ball at chest height, seen by the camera: the half turned to the eye, evenly spread on the screen."""
    eye = to_eye()
    right = np.cross(-eye, (0.0, 1.0, 0.0))
    right /= np.linalg.norm(right)
    up = np.cross(right, -eye)
    x, y = (g.ravel() for g in np.meshgrid(*[np.linspace(-1, 1, 61)] * 2))
    inside = x * x + y * y <= 0.98
    x, y = x[inside], y[inside]
    normal = x[:, None] * right + y[:, None] * up + np.sqrt(1 - x * x - y * y)[:, None] * eye
    n = len(normal)
    return {"albedo": np.tile(np.asarray(albedo, dtype=float), (n, 1)), "normal": normal,
            "position": normal * radius + (0.0, 1.6, 0.0), "occlusion": np.ones(n),
            "roughness": np.full(n, float(roughness)), "metal": np.full(n, float(metal)),
            "trim": np.full(n, float(trim)), "glow": None}


def eyes(normal: np.ndarray, count: int = 48) -> tuple[np.ndarray, np.ndarray]:
    """Directions to the eye all round from above, and for each which points see it well."""
    i = np.arange(count) + 0.5
    y = 0.15 + 0.8 * i / count
    a = i * np.pi * (3 - np.sqrt(5))
    r = np.sqrt(1 - y * y)
    views = np.stack((r * np.sin(a), y, r * np.cos(a)), axis=1)
    return views, views @ normal.T > 0.2


# --------------------------------------------------------------------------- what the light does


def contrast(lum: np.ndarray) -> float:
    """look.steelContrast: the 95th over the 20th percentile."""
    high, low = np.percentile(lum, LOOK["steelContrast"]["percentiles"])
    return float(high / max(low, 1e-6))


def glare_share(lum: np.ndarray) -> float:
    return float(np.mean(lum > LOOK["glare"]["above"]))


def steel_problems(name: str, lum: np.ndarray) -> list[str]:
    problems = []
    if contrast(lum) < LOOK["steelContrast"]["min"]:
        problems.append(f"{name}: 95th to 20th percentile {contrast(lum):.2f}, at least "
                        f"{LOOK['steelContrast']['min']} wanted")
    if glare_share(lum) > LOOK["glare"]["maxShare"]:
        problems.append(f"{name}: {glare_share(lum):.0%} above {LOOK['glare']['above']}, at most "
                        f"{LOOK['glare']['maxShare']:.0%} allowed")
    return problems


# plan R184: no highlight above 1.3 times its median.
HIGHLIGHT = 1.3


def highlight(lum: np.ndarray, sees: np.ndarray) -> float:
    """What moves with the eye: of (V,N) brightness over V directions, a point's brightest over its own median; the
    99th percentile of the points. Light and dark sides of the shape do not count, a matte surface gives 1."""
    seen = np.where(sees, lum, np.nan)[:, sees.any(axis=0)]
    return float(np.percentile(np.nanmax(seen, axis=0) / np.maximum(np.nanmedian(seen, axis=0), 1e-6), 99))


# chosen: two steps of 255, seen on one point in twenty or more.
REFLECTION_STEP, REFLECTION_SHARE = 2 / 255, 0.05


def reflection_problems(name: str, first: np.ndarray, second: np.ndarray) -> list[str]:
    """Brightness of the same points from two sides: more than one, and depending on the eye."""
    problems = []
    if spread(first) < REFLECTION_STEP:
        problems.append(f"{name}: one brightness only ({spread(first):.4f} between 5th and 95th percentile)")
    moved = float(np.mean(np.abs(first - second) >= REFLECTION_STEP))
    if moved < REFLECTION_SHARE:
        problems.append(f"{name}: {moved:.0%} of its points change as the eye moves, at least "
                        f"{REFLECTION_SHARE:.0%} wanted")
    return problems


# --------------------------------------------------------------------------- creases and joints

# chosen, in rig units: a pixel is in a fold or joint when it lies a quarter pixel behind the middle of the pixels two
# away on both sides (half the thinnest rim that shows, R082). A step over .15 (6 px) is a gap between limbs.
VALLEY, VALLEY_STEP = 0.00625, 0.15
# chosen: a line of 20 px, half as long as the figure is wide; less is not a fold one can see.
CREASE_PIXELS = 20


def creases(depth: np.ndarray, full: np.ndarray):
    """Pixels in a fold or joint, and pixels of the flat or rounded surface."""
    deepest = np.full(depth.shape, -np.inf)
    for shift, axis in (((2,), (0,)), ((2,), (1,)), ((2, 2), (0, 1)), ((2, -2), (0, 1))):
        back = tuple(-s for s in shift)
        a, b = np.roll(depth, shift, axis), np.roll(depth, back, axis)
        near = (full & np.roll(full, shift, axis) & np.roll(full, back, axis)
                & (np.abs(a - depth) <= VALLEY_STEP) & (np.abs(b - depth) <= VALLEY_STEP))
        deepest = np.where(near, np.maximum(deepest, depth - (a + b) / 2), deepest)
    measured = np.isfinite(deepest)
    return measured & (deepest >= VALLEY), measured & (deepest <= VALLEY / 4)


def _box(values: np.ndarray, radius: int) -> np.ndarray:
    total = np.pad(values, ((radius + 1, radius), (radius + 1, radius))).cumsum(0).cumsum(1)
    d = 2 * radius + 1
    return total[d:, d:] - total[:-d, d:] - total[d:, :-d] + total[:-d, :-d]


def crease_ratios(lum: np.ndarray, crease: np.ndarray, flat: np.ndarray) -> np.ndarray:
    """For each crease pixel its brightness over the mean of the flat surface within 4 px."""
    number = _box(flat.astype(float), 4)
    around = _box(np.where(flat, lum, 0.0), 4) / np.maximum(number, 1)
    usable = crease & (number >= 3)
    return lum[usable] / np.maximum(around[usable], 1e-6)


def crease_problems(name: str, ratios: np.ndarray) -> list[str]:
    if len(ratios) < CREASE_PIXELS:
        return [f"{name}: {len(ratios)} pixels of folds or joints at real size, at least {CREASE_PIXELS} wanted"]
    ratio = float(np.median(ratios))
    if ratio > LOOK["crease"]["max"]:
        return [f"{name}: folds and joints are {ratio:.2f} times as bright as the surface around, at most "
                f"{LOOK['crease']['max']} wanted"]
    return []


# --------------------------------------------------------------------------- the outline against the ground


def edge(share: np.ndarray) -> np.ndarray:
    """Pixels of the figure (at least half covered) with a neighbour that is ground."""
    inside = share >= 0.5
    enclosed = inside.copy()
    for shift, axis in ((1, 0), (-1, 0), (1, 1), (-1, 1)):
        enclosed &= np.roll(inside, shift, axis)
    return inside & ~enclosed


def over_ground(rgb: np.ndarray, share: np.ndarray, ground: np.ndarray) -> np.ndarray:
    """Luminance of the edge pixels as seen: what the figure does not cover of a pixel shows the ground."""
    seen = rgb * share[..., None] + ground * (1 - share[..., None])
    return luminance(seen[edge(share)])


def separate_share(edge_lum: np.ndarray, ground_lum: float) -> float:
    """Share of the edge with at least look.outline.ratio to the ground, brighter or darker."""
    high = np.maximum(edge_lum, ground_lum)
    low = np.maximum(np.minimum(edge_lum, ground_lum), 1e-6)
    return float(np.mean(high / low >= LOOK["outline"]["ratio"]))


def darker_share(edge_lum: np.ndarray, ground_lum: float) -> float:
    return float(np.mean(edge_lum < ground_lum))


# plan R188: darker than the ground on at least nine tenths of the edge.
DARK_EDGE = 0.9


def outline_figures(requirement: str) -> dict:
    """The bare body and the body in each full set."""
    wanted = [i for ids in SETS.values() for i in ids]
    need_files(requirement, [BODY], "body model")
    need_files(requirement, [item_file(i) for i in wanted], "models of the four sets")
    body = load(requirement, BODY)
    return {"bare": [body], **{s: [body] + [load(requirement, item_file(i)) for i in ids]
                               for s, ids in SETS.items()}}


def outline(requirement: str, assets: list, light, ground: np.ndarray) -> np.ndarray:
    """Edge luminances of the figure over all four turns."""
    found = []
    for facing in FACINGS:
        samples = draw(assets, facing)
        rgb = shade(requirement, samples.values, to_eye(), light)
        colour, share = to_pixels(samples, rgb)
        found.append(over_ground(colour, share, ground))
    return np.concatenate(found)


def outline_problems(requirement: str, light_name: str, wanted: float) -> list[str]:
    figures = outline_figures(requirement)
    light = unlit_by_points(look_light(requirement, light_name))
    ground = ground_of(requirement, light)
    ground_lum = float(luminance(ground))
    problems = []
    for name, assets in figures.items():
        share = separate_share(outline(requirement, assets, light, ground), ground_lum)
        if share < wanted:
            problems.append(f"{name}, {light_name}: {share:.0%} of the edge stands {LOOK['outline']['ratio']} off "
                            f"the ground, at least {wanted:.0%} wanted")
    return problems


# --------------------------------------------------------------------------- examples


def _made_up(n, v, light, metal: float, gloss: float) -> np.ndarray:
    """A small shading of this file's own for the examples: a lamp, a floor, and for metal a sky it mirrors."""
    n_l = np.clip(n @ light, 0, None)
    half = v + light
    lobe = np.clip(n @ (half / np.linalg.norm(half)), 0, None) ** 40 * gloss
    mirrored = 2 * (n @ v)[:, None] * n - v
    env = np.where(mirrored[:, 1] > 0, 0.5, 0.05) * metal
    return 0.12 + 0.3 * n_l * (1 - metal) + lobe + env


def _refused(problems) -> None:
    assert problems, "the refused example was accepted"


def _accepted(problems) -> None:
    assert not problems, f"the accepted example was refused: {problems}"


def self_check() -> None:
    """Each measure accepts a good made-up shape and refuses a bad one. No contract call."""
    # rasteriser: a square facing the eye is covered once; turned away it is culled; the nearer one wins
    square = np.array(((0, 0), (0, 8), (8, 8), (8, 0)), dtype=float)
    faces = np.array(((0, 1, 2), (0, 2, 3)))
    assert len(raster(square, faces, np.zeros(4), 8, 8, True)[0]) == 64
    assert len(raster(square, faces[:, ::-1], np.zeros(4), 8, 8, True)[0]) == 0
    both = raster(np.tile(square, (2, 1)), np.concatenate((faces, faces + 4)), np.repeat((1.0, 0.0), 4), 8, 8, True)
    assert len(both[0]) == 64 and (both[1] >= 2).all()

    # textures
    base = np.full((64, 64, 4), 255, np.uint8)
    good = {"base": base, "surface": base[:32, :32]}
    _accepted(map_size_problem("square", good, 256, 64))
    _refused(map_size_problem("flat", {"base": base, "surface": base[:32]}, 256, 64))
    _refused(map_size_problem("small", good, 256, 128))
    assert colour_count(np.array(((0.1, 0.1, 0.1), (0.2, 0.1, 0.1)))) == 2
    assert colour_count(np.full((5, 3), 0.1)) == 1

    # detail and occlusion
    full = np.ones((20, 20), bool)
    checks = np.indices((20, 20)).sum(axis=0) % 2 * 0.05 + 0.2
    patches = np.where(np.arange(20) < 10, 0.2, 0.3) * np.ones((20, 1))
    _accepted(detail_problems("painted", detail_share(checks, full), spread(checks.ravel() * 4)))
    _refused(detail_problems("two patches", detail_share(patches, full), 0.5))
    _refused(detail_problems("no occlusion", 0.5, spread(np.full(50, 1.0))))

    # colours and kinds
    _accepted(close_pairs({"red": (0.3, 0.05, 0.05), "green": (0.05, 0.3, 0.05)}))
    _refused(close_pairs({"brown": (0.125, 0.068, 0.043), "nearly": (0.13, 0.07, 0.045)}))
    rows = [CONTRACT["materials"][k] for k in SEVEN]
    painted = np.array([r["albedo"] or (0.2, 0.05, 0.05) for r in rows])
    found = kinds(painted, np.array([r["metal"] for r in rows]), np.array([r["roughness"] for r in rows]))
    assert list(found) == list(range(len(SEVEN))), f"the table's own rows are read as {found}"
    assert kinds(np.full((1, 3), 0.2), np.array([0.3]), np.array([0.5]))[0] == -1
    assert albedo_fits("steel", np.tile((0.3, 0.315, 0.345), (3, 1)))
    assert not albedo_fits("steel", np.full((3, 3), 0.15))

    # light on a ball of steel against one of grey clay
    ball = sphere((0.3, 0.3, 0.3), 1.0, 0.3)
    lamp = np.array((0.3, 0.8, 0.5))
    lamp /= np.linalg.norm(lamp)
    views, sees = eyes(ball["normal"])
    steel = np.array([_made_up(ball["normal"], v, lamp, 1.0, 0.5) for v in views])
    clay = np.array([_made_up(ball["normal"], v, lamp, 0.0, 0.0) for v in views])
    front = _made_up(ball["normal"], to_eye(), lamp, 1.0, 0.5)
    grey = _made_up(ball["normal"], to_eye(), lamp, 0.0, 0.0) * 0.3 + 0.2
    _accepted(steel_problems("steel", front))
    _refused(steel_problems("grey plastic", grey))
    _refused(steel_problems("glare", np.concatenate((np.full(80, 0.3), np.full(20, 0.95)))))
    assert highlight(clay, sees) < 1.001, "a matte ball has no highlight"
    assert highlight(steel, sees) > HIGHLIGHT, "a glossy ball has one"
    first, second = (_made_up(ball["normal"], v, lamp * 0, 1.0, 0.0) for v in (views[-1], views[-9]))
    _accepted(reflection_problems("metal", first, second))
    dull = _made_up(ball["normal"], views[0], lamp, 0.0, 0.0)
    _refused(reflection_problems("clay", dull, dull))

    # a groove in a flat plate, painted dark or not
    across = np.abs(np.arange(40) - 20)
    depth = np.tile(np.clip(0.08 - across * 0.02, 0, None), (30, 1))
    crease, flat = creases(depth, np.ones(depth.shape, bool))
    assert crease[:, 20].any() and not crease[:, 5].any()
    dark = np.where(np.tile(across, (30, 1)) <= 3, 0.2, 0.6)
    _accepted(crease_problems("dark groove", crease_ratios(dark, crease, flat)))
    _refused(crease_problems("bright groove", crease_ratios(np.full(depth.shape, 0.6), crease, flat)))
    _refused(crease_problems("no groove", crease_ratios(dark, *creases(depth * 0, np.ones(depth.shape, bool)))))

    # the outline of a square against the ground
    share = np.zeros((12, 12))
    share[2:10, 2:10] = 1
    assert edge(share).sum() == 28
    ground = np.array((0.2, 0.2, 0.2))
    for value, separate, darker in ((0.1, 1.0, 1.0), (0.21, 0.0, 0.0), (0.3, 1.0, 0.0)):
        seen = over_ground(np.full((12, 12, 3), value), share, ground)
        assert separate_share(seen, 0.2) == separate and darker_share(seen, 0.2) == darker
