"""Helper of the accept_*.py files of the sets: outlines at the game's size, colours in Lab, texel density.

A main colour is the area-weighted mean of an item's base colour with its tier's tint, taken in linear values and then
put into Lab: at 40 px a rig unit the texels of a piece blend to about that. Glow is left out on both sides of every
comparison.
"""
import json
import math
import sys
from itertools import combinations
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[5]
sys.path.insert(0, str(ROOT / "tools" / "ui-assets"))

from contracts import actor_look, artkit  # noqa: E402

EQUIPMENT = ROOT / "dream" / "animations" / "equipment"
BODY = ROOT / "dream" / "animations" / "players" / "human.glb"


def _worn(slot, *names):
    return tuple(f"worn.{slot}.{name}" for name in names)


# D-28
SETS = {
    "leather": (*_worn("head", "leather-cap"), *_worn("body", "leather-vest"), *_worn("hands", "leather-gloves"),
                *_worn("legs", "leather-leggings"), *_worn("feet", "leather-boots"), *_worn("back", "travel-cloak")),
    "iron": (*_worn("head", "iron-helm"), *_worn("body", "chain-hauberk"), *_worn("hands", "iron-gauntlets"),
             *_worn("legs", "chain-chausses", "plated-leggings"), *_worn("feet", "iron-boots"),
             *_worn("back", "hooded-cloak")),
    "plate": (*_worn("head", "greathelm"), *_worn("body", "plate-cuirass"), *_worn("hands", "plate-gauntlets"),
              *_worn("legs", "plate-greaves"), *_worn("feet", "plate-sabatons"), *_worn("back", "grave-mantle")),
    "sorcerer": (*_worn("head", "sorcerer-crown"), *_worn("body", "sorcerer-regalia"),
                 *_worn("hands", "sorcerer-gauntlets"), *_worn("legs", "sorcerer-greaves"),
                 *_worn("feet", "sorcerer-sabatons"), *_worn("back", "sorcerer-mantle")),
}
# The iron set has two legs items; the plated leggings are the second (D-28), so the figure wears the chausses.
SECOND_LEGS = "worn.legs.plated-leggings"
CLOAKS = {"leather": "worn.back.travel-cloak", "iron": "worn.back.hooded-cloak",
          "plate": "worn.back.grave-mantle", "sorcerer": "worn.back.sorcerer-mantle"}
WINGS = "worn.back.gossamer-wings"
WISP = "worn.companion.ember-wisp"
SET_ITEMS = tuple(item for members in SETS.values() for item in members)

# The game's camera (contracts/picture_tool.md): 1440 x 1024, field of view 35 degrees, pitch 50, 18 m, the figure
# 1.2 world units for 2.6805 rig units.
WIDTH, HEIGHT = 1440, 1024
FIELD_OF_VIEW = 35.0
PITCH = 50.0
DISTANCE = 18.0
SCALE = 1.2 / 2.6805
FOOT_OFFSET = -0.5
TURNS = (45, 135, 225, 315)
# A pixel is drawn four times finer and counts when half of it is covered.
SUPERSAMPLE = 4

# Barycentric places of the colour samples of one triangle: the centres of its sixteen equal parts.
_PLACES = np.array([((i + d) / 4, (j + d) / 4) for i in range(4) for j in range(4) for d in (1 / 3, 2 / 3)
                    if i + j + 2 * d < 4])


def require(items, body=False):
    """The manifest and model of every item, and the body when asked: missing ones are named with their count."""
    gone = [i for i in items if not ((EQUIPMENT / f"{i}.json").is_file() and (EQUIPMENT / f"{i}.glb").is_file())]
    assert not gone, (f"{len(items)} models with a manifest expected, {len(items) - len(gone)} found in {EQUIPMENT}; "
                      f"missing: {', '.join(gone[:20])}")
    assert not body or BODY.is_file(), f"the body is expected at {BODY}, no file there"


def manifest(item):
    return json.loads((EQUIPMENT / f"{item}.json").read_text(encoding="utf-8"))


def asset(item):
    return artkit.read_asset((EQUIPMENT / f"{item}.glb").read_bytes())


def meshes(found):
    return [mesh for mesh in (found.mesh, found.second) if mesh is not None]


def _texel(texture, uv):
    height, width = texture.shape[:2]
    column = np.clip((uv[:, 0] % 1.0 * width).astype(int), 0, width - 1)
    row = np.clip((uv[:, 1] % 1.0 * height).astype(int), 0, height - 1)
    return texture[row, column].astype(float) / 255.0


def _areas(corners):
    return np.linalg.norm(np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]), axis=1) / 2


def samples(found, tinted):
    """(N,3) linear colours spread over the surface and (N,) the area each stands for. `tinted(albedo, trim)`."""
    colours, weights = [], []
    u, v = _PLACES[:, 0], _PLACES[:, 1]
    mix = np.stack([1 - u - v, u, v], axis=1)                                   # (P,3)
    for mesh in meshes(found):
        uvs = np.einsum("pc,fcd->fpd", mix, mesh.uvs[mesh.faces]).reshape(-1, 2)
        albedo = _texel(found.textures["base"], uvs)[:, :3]
        trim = _texel(found.textures["surface"], uvs)[:, 3]
        colours.append(np.asarray(tinted(albedo, trim), float))
        weights.append(np.repeat(_areas(mesh.positions[mesh.faces]) / len(_PLACES), len(_PLACES)))
    return np.concatenate(colours), np.concatenate(weights)


def item_samples(item):
    """The samples of a shipped item in the tint of its manifest's tier."""
    tint = actor_look.tint(manifest(item)["tier"])
    return samples(asset(item), lambda albedo, trim: actor_look.tinted(albedo, trim, tint))


def lab(linear):
    """CIE Lab (D65) of linear RGB, any shape (...,3)."""
    matrix = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = np.asarray(linear, float) @ matrix.T / matrix.sum(axis=1)
    f = np.where(xyz > (6 / 29) ** 3, np.cbrt(xyz), xyz / (3 * (6 / 29) ** 2) + 4 / 29)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], axis=-1)


def main_colour(found_samples):
    colours, weights = found_samples
    return lab((colours * weights[:, None]).sum(axis=0) / weights.sum())


def distance(a, b):
    return float(np.linalg.norm(np.asarray(a) - np.asarray(b)))


def suit_faults(colours, sets):
    """For each set, the mean distance among its own items must be smaller than to the items of every other set."""
    faults = []
    for name, members in sets.items():
        own = np.mean([distance(colours[a], colours[b]) for a, b in combinations(members, 2)])
        for other, others in sets.items():
            if other == name:
                continue
            away = np.mean([distance(colours[a], colours[b]) for a in members for b in others])
            if not own < away:
                faults.append(f"{name}: {own:.1f} Lab among its own items, {away:.1f} to those of {other}; "
                              "its own must be smaller")
    return faults


def cloak_faults(colours, sets, cloaks):
    """The same rule for one cloak: nearer to the rest of its own set than to every other set."""
    faults = []
    for name, cloak in cloaks.items():
        own = np.mean([distance(colours[cloak], colours[a]) for a in sets[name] if a != cloak])
        for other, others in sets.items():
            if other == name:
                continue
            away = np.mean([distance(colours[cloak], colours[a]) for a in others])
            if not own < away:
                faults.append(f"{cloak}: {own:.1f} Lab to its set {name}, {away:.1f} to the set {other}; "
                              "its own must be nearer")
    return faults


def colour_range(sampled):
    """Lowest and highest Lab channel of several items' surfaces, each item counting the same, without the outer 1%."""
    colours = lab(np.concatenate([c for c, _ in sampled]))
    weights = np.concatenate([w / w.sum() for _, w in sampled])
    low, high = [], []
    for channel in range(3):
        order = np.argsort(colours[:, channel], kind="stable")
        share = np.cumsum(weights[order]) / weights.sum()
        low.append(colours[order[np.searchsorted(share, 0.01)], channel])
        high.append(colours[order[min(np.searchsorted(share, 0.99), len(order) - 1)], channel])
    return np.array(low), np.array(high)


def share_within(found_samples, bounds):
    colours, weights = found_samples
    values = lab(colours)
    inside = np.all((values >= bounds[0] - 1e-6) & (values <= bounds[1] + 1e-6), axis=1)
    return float(weights[inside].sum() / weights.sum())


def texel_density(found):
    """Texels of the base map per square rig unit of surface."""
    height, width = found.textures["base"].shape[:2]
    texels = area = 0.0
    for mesh in meshes(found):
        uv = mesh.uvs[mesh.faces] * (width, height)
        a, b = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
        texels += float(np.abs(a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]).sum() / 2)
        area += float(_areas(mesh.positions[mesh.faces]).sum())
    return texels / area


def project(points, turn):
    """Rig points of a figure turned by `turn` degrees to pixels of the game's picture."""
    angle, pitch = math.radians(turn), math.radians(PITCH)
    rotation = np.array([[math.cos(angle), 0, math.sin(angle)], [0, 1, 0], [-math.sin(angle), 0, math.cos(angle)]])
    world = np.asarray(points, float) @ rotation.T * SCALE + (0, FOOT_OFFSET, 0)
    forward = np.array([0, -math.sin(pitch), -math.cos(pitch)])
    up = np.array([0, math.cos(pitch), -math.sin(pitch)])
    seen = world + forward * -DISTANCE
    depth = seen @ forward
    focal = HEIGHT / 2 / math.tan(math.radians(FIELD_OF_VIEW) / 2)
    return np.stack([WIDTH / 2 + focal * seen[:, 0] / depth, HEIGHT / 2 - focal * (seen @ up) / depth], axis=1)


def outline(parts, turn):
    """(H,W) bool: the pixels at real size that the parts, (positions, faces) each, cover together."""
    drawn = [(project(positions, turn), faces) for positions, faces in parts]
    # only the middle of the picture: the figure is some 110 px high
    left, top, size = WIDTH // 2 - 160, HEIGHT // 2 - 160, 320
    image = Image.new("L", (size * SUPERSAMPLE, size * SUPERSAMPLE), 0)
    draw = ImageDraw.Draw(image)
    for points, faces in drawn:
        fine = (points - (left, top)) * SUPERSAMPLE
        assert fine.min() >= 0 and fine.max() < size * SUPERSAMPLE, "a part reaches far outside the figure's place"
        for triangle in fine[faces]:
            draw.polygon([tuple(p) for p in triangle], fill=255)
    blocks = np.asarray(image, float).reshape(size, SUPERSAMPLE, size, SUPERSAMPLE)
    return blocks.mean(axis=(1, 3)) >= 127.5


def differing_share(a, b):
    """Pixels in one outline and not in the other, as a share of their union."""
    union = np.count_nonzero(a | b)
    assert union > 0, "both outlines are empty"
    return float(np.count_nonzero(a ^ b) / union)


# examples ------------------------------------------------------------------------------------

class _Mesh:
    def __init__(self, positions, uvs, faces):
        self.positions, self.uvs, self.faces = np.array(positions, float), np.array(uvs, float), np.array(faces)


class _Asset:
    def __init__(self, mesh, textures):
        self.mesh, self.second, self.textures = mesh, None, textures


def _square(side, shift=0.0):
    """An upright square of `side` rig units, moved by `shift` to the side."""
    positions = np.array([[0, 0, 0], [side, 0, 0], [side, side, 0], [0, side, 0]], float) + (shift, 1, 0)
    return positions, np.array([[0, 1, 2], [0, 2, 3]])


def self_check():
    """Each measure accepts a good made-up shape and refuses a bad one."""
    assert np.allclose(lab([1, 1, 1]), [100, 0, 0], atol=0.1), lab([1, 1, 1])
    assert distance(lab([.2, .1, .05]), lab([.2, .1, .05])) == 0
    assert distance(lab([.3, .31, .35]), lab([.13, .08, .06])) > 8

    # one rig unit is about 40 px; a bar 6 px wide moved by 3 px is another outline
    bar = [_square(0.15)]
    same = differing_share(outline(bar, 0), outline([_square(0.15)], 0))
    moved = differing_share(outline(bar, 0), outline([_square(0.15, 3 / 40)], 0))
    assert same == 0 and moved >= 0.2, (same, moved)
    drawn = np.count_nonzero(outline([_square(1.0)], 0))
    assert 900 < drawn < 1500, f"a square of one rig unit covers {drawn} px at pitch 50"

    colours = {"a1": (10, 0, 0), "a2": (12, 0, 0), "b1": (60, 0, 0), "b2": (62, 0, 0)}
    assert not suit_faults(colours, {"a": ("a1", "a2"), "b": ("b1", "b2")})
    assert len(suit_faults(colours, {"a": ("a1", "b2"), "b": ("b1", "a2")})) == 2
    assert not cloak_faults(colours, {"a": ("a1", "a2"), "b": ("b1", "b2")}, {"a": "a2"})
    assert cloak_faults(colours, {"a": ("a1", "b2"), "b": ("b1", "a2")}, {"a": "b2"})

    # a square of one unit on a 16 px map: left half of the map red, right half blue; trim on the right
    positions, faces = _square(1.0)
    base = np.zeros((16, 16, 3), np.uint8)
    base[:, :8, 0], base[:, 8:, 2] = 100, 100
    surface = np.zeros((16, 16, 4), np.uint8)
    surface[:, 8:, 3] = 255
    made = _Asset(_Mesh(positions, [[0, 0], [1, 0], [1, 1], [0, 1]], faces), {"base": base, "surface": surface})
    plain = samples(made, lambda albedo, trim: albedo)
    mean = (plain[0] * plain[1][:, None]).sum(axis=0) / plain[1].sum()
    assert np.allclose(mean, [50 / 255, 0, 50 / 255], atol=1e-3), mean
    trimmed = samples(made, lambda albedo, trim: albedo * (1 - trim)[:, None])
    assert np.allclose(trimmed[0][:, 2], 0), "the trim share did not reach the tint"
    assert abs(texel_density(made) - 256) < 1e-6, texel_density(made)

    bounds = colour_range([plain])
    assert share_within(plain, bounds) == 1
    green = (np.array([[0.0, 0.5, 0.0]]), np.array([1.0]))
    assert share_within(green, bounds) == 0
