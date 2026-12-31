"""Measures for the "one design per item" requirements: outlines over turns, proportions, shares of colours, and the
files an item ships. Every measure is proved on made-up shapes by self_check(), which each file runs first.

The measures are this folder's own: the contracts are used only to read an asset.
"""
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

TOOLS = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(TOOLS))

from contracts import artkit  # noqa: E402

REPO = TOOLS.parents[1]
EQUIPMENT = REPO / "dream" / "animations" / "equipment"
ICON_ATLAS = REPO / "dream" / "ui" / "items"

# The 50 items with a worn or held model (spec 3.1: 27 worn, spec 4: 23 held), each with the content key of its icon.
WORN = {
    "head": "leather-cap iron-helm greathelm sorcerer-crown",
    "body": "leather-vest chain-hauberk plate-cuirass sorcerer-regalia",
    "hands": "leather-gloves iron-gauntlets plate-gauntlets sorcerer-gauntlets",
    "legs": "leather-leggings chain-chausses plated-leggings plate-greaves sorcerer-greaves",
    "feet": "leather-boots iron-boots plate-sabatons sorcerer-sabatons",
    "back": "travel-cloak hooded-cloak grave-mantle sorcerer-mantle gossamer-wings",
    "companion": "ember-wisp",
}
HELD_KEYS = {
    "held.weapon.dagger": "gear.iron-dagger", "held.weapon.short-sword": "gear.short-sword",
    "held.weapon.iron-blade": "gear.iron-blade", "held.weapon.sword": "gear.long-sword",
    "held.weapon.greatsword": "gear.greatsword", "held.weapon.axe": "gear.battle-axe",
    "held.weapon.hand-axe": "gear.hand-axe", "held.weapon.mace": "gear.flanged-mace",
    "held.weapon.hammer": "gear.war-hammer", "held.weapon.spear": "gear.hunting-spear",
    "held.weapon.bow": "gear.long-bow", "held.weapon.short-bow": "gear.short-bow",
    "held.weapon.staff": "gear.ash-staff", "held.weapon.bone-staff": "gear.bone-staff",
    "held.shield.buckler": "gear.wooden-buckler", "held.shield.kite": "gear.kite-shield",
    "held.shield.tower": "gear.tower-shield", "held.tool.blade": "tool.field-blade",
    "held.tool.maul": "tool.stone-maul", "held.tool.builder": "tool.builder-hammer",
    "held.tool.torch": "tool.torch", "held.tool.lantern": "tool.survey-lantern",
    "held.gear.ward-lantern": "gear.ward-lantern",
}
ICON_KEY = {f"worn.{slot}.{name}": f"gear.{name}" for slot, names in WORN.items() for name in names.split()}
ICON_KEY.update(HELD_KEYS)
ITEMS = tuple(ICON_KEY)

# The eight amulets and rings have a drop and an icon but no model (D-29).
JEWELLERY = ("gear.ward-pendant", "gear.bone-amulet", "gear.iron-torc", "gear.hollow-locket",
             "gear.iron-band", "gear.silver-ring", "gear.bone-ring", "gear.blood-ring")

COLOUR_SHARE_LIMIT = 0.25        # the plan's limit: a quarter of the surface may show another colour
PROPORTION_LIMIT = 0.15          # the plan's limit: the two ratios of a held item may differ by 15% of the model's
OUTLINE_MARGIN = 0.05            # the plan's limit: an icon may fit another model of its slot better by this much
ALBEDO_CEILING = 0.42            # actor_asset.json albedoCeiling

GRID = 40                        # cells of a normalised outline; 40 is a figure's height in pixels per rig unit
SAMPLES = 8000                   # surface points: about five a covered cell, so an outline has no holes
ROLLS = 36                       # in-plane turns of the first search, 10 degrees apart
DIRECTIONS = 120                 # view directions of the first search, about 18 degrees apart


# files -----------------------------------------------------------------------------------------

def paths(vid: str) -> tuple[Path, Path, Path]:
    """Manifest, model and drop of an item; only here are they looked for."""
    return EQUIPMENT / f"{vid}.json", EQUIPMENT / f"{vid}.glb", EQUIPMENT / f"{vid}.drop.glb"


def require_files(requirement: str, items=ITEMS) -> None:
    """Red with a count before any contract call: manifest, model and drop of every item."""
    for what, number in (("manifests", 0), ("models", 1), ("drops", 2)):
        missing = [paths(v)[number] for v in items if not paths(v)[number].is_file()]
        assert not missing, (f"{requirement}: {len(items)} {what} expected, {len(items) - len(missing)} found in "
                             f"{EQUIPMENT}; first missing: {missing[0]}")


def manifest(vid: str) -> dict:
    return json.loads(paths(vid)[0].read_text(encoding="utf-8"))


def read(path: Path):
    return artkit.read_asset(path.read_bytes())


def meshes(asset) -> list:
    return [asset.mesh] + ([asset.second] if asset.second is not None else [])


def report(requirement: str, problems: list[str]) -> None:
    """All failures of a loop in one message, at most 20 lines."""
    shown = "\n".join(problems[:20])
    assert not problems, f"{requirement}: {len(problems)} failure(s)\n{shown}"


# surface ---------------------------------------------------------------------------------------

def sample(positions, faces, count=SAMPLES):
    """Points spread over the surface by area: (points, face of each, barycentric weights). The same every time."""
    positions = np.asarray(positions, float)
    faces = np.asarray(faces)
    a, b, c = (positions[faces[:, k]] for k in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    rng = np.random.default_rng(1)
    pick = np.searchsorted(np.cumsum(area) / area.sum(), (np.arange(count) + 0.5) / count)
    u, v = np.sqrt(rng.random(count)), rng.random(count)
    bary = np.stack([1 - u, u * (1 - v), u * v], axis=1)
    points = (positions[faces[pick]] * bary[:, :, None]).sum(axis=1)
    return points, pick, bary


def surface(asset, count=SAMPLES, omit=()):
    """(points, linear base colour) over all draws of an asset; `omit` names parts left out."""
    points, colours = [], []
    base = np.asarray(asset.textures["base"])
    for mesh in meshes(asset):
        faces = np.asarray(mesh.faces)
        keep = np.ones(len(faces), bool)
        for name, first, end in mesh.parts:
            if name in omit:
                keep[first:end] = False
        faces = faces[keep]
        if not len(faces):
            continue
        p, pick, bary = sample(mesh.positions, faces, count)
        uv = (np.asarray(mesh.uvs, float)[faces[pick]] * bary[:, :, None]).sum(axis=1)
        points.append(p)
        colours.append(texels(base, uv))
    return np.concatenate(points), np.concatenate(colours)


def texels(texture, uv) -> np.ndarray:
    """Linear colour (N,3) of the nearest texel; the textures of an actor are linear."""
    height, width = texture.shape[:2]
    x = np.clip((uv[:, 0] * width).astype(int), 0, width - 1)
    y = np.clip((uv[:, 1] * height).astype(int), 0, height - 1)
    return texture[y, x, :3].astype(float) / 255.0


def brightest(texture) -> float:
    return float(np.asarray(texture)[..., :3].max()) / 255.0


# colour ----------------------------------------------------------------------------------------

def lab(linear) -> np.ndarray:
    matrix = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = np.asarray(linear, float) @ matrix.T / np.array([0.95047, 1.0, 1.08883])
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[:, 1] - 16, 500 * (f[:, 0] - f[:, 1]), 200 * (f[:, 1] - f[:, 2])], axis=1)


def colour_shares(linear) -> np.ndarray:
    """Share of the samples near each colour of a Lab grid of step 20. A sample is split between its neighbours,
    so a colour that moves a little moves its share a little and does not jump."""
    size = np.array([6, 9, 9])
    at = np.clip((lab(linear) - np.array([0.0, -80.0, -80.0])) / 20.0, 0, size - 1.000001)
    low = at.astype(int)
    part = at - low
    shares = np.zeros(size.prod())
    for corner in range(8):
        step = np.array([(corner >> 2) & 1, (corner >> 1) & 1, corner & 1])
        weight = np.where(step, part, 1 - part).prod(axis=1)
        index = np.ravel_multi_index((low + step).T, size)
        shares += np.bincount(index, weights=weight, minlength=len(shares))
    return shares / len(at)


def colours_apart(one, other) -> float:
    """0: the same shares of the same colours; 1: no colour in common."""
    return float(np.abs(colour_shares(one) - colour_shares(other)).sum() / 2)


# outlines --------------------------------------------------------------------------------------

def _directions(count) -> np.ndarray:
    k = np.arange(count) + 0.5
    z = 1 - 2 * k / count
    angle = k * np.pi * (3 - 5 ** 0.5)
    r = np.sqrt(1 - z * z)
    return np.stack([r * np.cos(angle), r * np.sin(angle), z], axis=1)


def _basis(direction):
    d = direction / np.linalg.norm(direction)
    helper = np.array([0.0, 1.0, 0.0]) if abs(d[1]) < 0.9 else np.array([1.0, 0.0, 0.0])
    right = np.cross(helper, d)
    right /= np.linalg.norm(right)
    return right, np.cross(d, right)


def _masks(flat, rolls) -> np.ndarray:
    """(R, GRID*GRID) outlines of the 2D points (N,2) turned by each roll, centred and fitted to the grid."""
    c, s = np.cos(rolls), np.sin(rolls)
    x = np.outer(c, flat[:, 0]) - np.outer(s, flat[:, 1])
    y = np.outer(s, flat[:, 0]) + np.outer(c, flat[:, 1])
    lo_x, hi_x, lo_y, hi_y = x.min(1), x.max(1), y.min(1), y.max(1)
    scale = (GRID - 1e-6) / np.maximum(np.maximum(hi_x - lo_x, hi_y - lo_y), 1e-12)
    column = ((x - ((lo_x + hi_x) / 2)[:, None]) * scale[:, None] + GRID / 2).astype(int).clip(0, GRID - 1)
    row = ((y - ((lo_y + hi_y) / 2)[:, None]) * scale[:, None] + GRID / 2).astype(int).clip(0, GRID - 1)
    masks = np.zeros((len(rolls), GRID * GRID), bool)
    masks[np.arange(len(rolls))[:, None], row * GRID + column] = True
    return masks


def alpha_outline(alpha) -> np.ndarray:
    """The outline of a picture's opaque pixels, as `_masks` makes them. Row 0 of a picture is its top."""
    row, column = np.nonzero(np.asarray(alpha) > 127)
    assert len(row), "the picture has no opaque pixel"
    return _masks(np.stack([column, -row], axis=1).astype(float), np.zeros(1))[0]


def _overlaps(masks, targets) -> np.ndarray:
    """(targets, masks) intersection over union."""
    m, t = masks.astype(np.float32), targets.astype(np.float32)
    both = t @ m.T
    return both / (t.sum(1)[:, None] + m.sum(1)[None, :] - both)


def outline_fits(targets, points) -> np.ndarray:
    """For each target outline, the best overlap (0..1) that any view of the points reaches with it: a search over
    view directions and turns, then a finer one around the best."""
    targets = np.atleast_2d(targets)
    rolls = np.arange(ROLLS) * 2 * np.pi / ROLLS
    directions = _directions(DIRECTIONS)
    coarse = np.zeros((len(targets), DIRECTIONS, ROLLS), np.float32)
    for i, direction in enumerate(directions):
        right, up = _basis(direction)
        coarse[:, i] = _overlaps(_masks(np.stack([points @ right, points @ up], axis=1), rolls), targets)
    best = coarse.reshape(len(targets), -1).max(axis=1).astype(float)
    for t, target in enumerate(targets):
        for start in np.argsort(coarse[t].max(axis=1))[-4:]:
            direction, roll = directions[start], rolls[coarse[t, start].argmax()]
            step = np.radians(8.0)
            for _ in range(4):
                right, up = _basis(direction)
                found = (-1.0, direction, roll)
                for dx, dy in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
                    view = direction + step * (dx * right + dy * up)
                    r, u = _basis(view)
                    near = roll + np.array([-step, 0.0, step])
                    got = _overlaps(_masks(np.stack([points @ r, points @ u], axis=1), near), target[None])[0]
                    if got.max() > found[0]:
                        found = (float(got.max()), view / np.linalg.norm(view), near[got.argmax()])
                best[t] = max(best[t], found[0])
                direction, roll, step = found[1], found[2], step / 2
    return best


# proportions -----------------------------------------------------------------------------------

def _widths(points, directions) -> np.ndarray:
    along = [points @ directions[i:i + 256].T for i in range(0, len(directions), 256)]
    return np.concatenate([a.max(axis=0) - a.min(axis=0) for a in along])


def extents(vertices) -> tuple[float, float, float]:
    """Length, width and thickness whichever way the shape lies: the thickness is its least width in any direction,
    the width the least across that, the length what remains."""
    points = np.unique(np.asarray(vertices, float).round(6), axis=0)
    directions = _directions(2000)
    # several starts: the narrowest direction of the first search may lie beside another, narrower one
    starts = []
    for i in np.argsort(_widths(points, directions)):
        if all(abs(directions[i] @ s) < np.cos(0.15) for s in starts):
            starts.append(directions[i])
        if len(starts) == 24:
            break
    found = []
    for best in starts:
        spread = 0.06
        for _ in range(9):
            right, up = _basis(best)
            grid = np.linspace(-spread, spread, 7)
            near = best + (grid[:, None, None] * right + grid[None, :, None] * up).reshape(-1, 3)
            near /= np.linalg.norm(near, axis=1)[:, None]
            widths = _widths(points, near)
            best, width = near[widths.argmin()], widths.min()
            spread /= 3
        found.append((width, tuple(best)))
    best = np.array(min(found)[1])
    right, up = _basis(best)
    angle = np.linspace(0, np.pi, 1440, endpoint=False)
    across = np.outer(np.cos(angle), right) + np.outer(np.sin(angle), up)
    widths = _widths(points, across)
    narrow = widths.argmin()
    length = _widths(points, np.cross(best, across[narrow])[None])[0]
    return float(length), float(widths[narrow]), float(_widths(points, best[None])[0])


def proportions_apart(model, drop) -> float:
    """The larger difference of the two ratios width/length and thickness/length, as a share of the model's ratio."""
    a, b = extents(model), extents(drop)
    return max(abs(b[k] / b[0] - a[k] / a[0]) / max(a[k] / a[0], 1e-9) for k in (1, 2))


def vertices_of(asset) -> np.ndarray:
    return np.concatenate([np.asarray(m.positions, float) for m in meshes(asset)])


def fingerprint(vertices) -> str:
    """The same for the same set of vertices, wherever it stands and in whatever order it is listed."""
    v = np.asarray(vertices, float)
    return hashlib.sha256(np.unique(np.round((v - v.min(axis=0)) * 1e4).astype(np.int64), axis=0).tobytes()).hexdigest()


# a drop against its model ----------------------------------------------------------------------

def drop_problems(vid: str) -> list[str]:
    """What keeps the item's drop from showing the design of its model: made from another design, other main
    colours, and for a held item other proportions."""
    data = manifest(vid)
    problems = []
    design = data.get("design")
    made_from = (data.get("drop") or {}).get("from")
    if not design or made_from != design:
        problems.append(f"{vid}: drop.from is {str(made_from)[:12]!r}, the design is {str(design)[:12]!r}")
    model, drop = read(paths(vid)[1]), read(paths(vid)[2])
    apart = colours_apart(surface(model)[1], surface(drop)[1])
    if apart > COLOUR_SHARE_LIMIT:
        problems.append(f"{vid}: colour shares of drop and model differ by {apart:.2f}, limit {COLOUR_SHARE_LIMIT}")
    if vid.startswith("held."):
        apart = proportions_apart(vertices_of(model), vertices_of(drop))
        if apart > PROPORTION_LIMIT:
            problems.append(f"{vid}: proportions of drop and model differ by {apart:.0%}, limit {PROPORTION_LIMIT:.0%}")
    return problems


# icons -----------------------------------------------------------------------------------------

def icons() -> dict[str, np.ndarray]:
    """The RGBA pixels of every item icon by content key; fully transparent pixels count as black."""
    sprites = json.loads((ICON_ATLAS / "items.json").read_text(encoding="utf-8"))["sprites"]
    sheet = np.array(Image.open(ICON_ATLAS / "items.png").convert("RGBA"))
    found = {}
    for name, r in sprites.items():
        if name.startswith("item."):
            crop = sheet[r["y"]:r["y"] + r["h"], r["x"]:r["x"] + r["w"]].copy()
            crop[crop[..., 3] == 0] = 0
            found[name[len("item."):]] = crop
    return found


def picture_hash(rgba) -> str:
    rgba = np.asarray(rgba, np.uint8)
    return hashlib.sha256(f"{rgba.shape[1]}x{rgba.shape[0]}:".encode() + rgba.tobytes()).hexdigest()


def file_hash(path: Path) -> str:
    """A JSON is hashed with LF line ends, however it was checked out."""
    data = path.read_bytes()
    if path.suffix == ".json":
        data = data.replace(b"\r\n", b"\n")
    return hashlib.sha256(data).hexdigest()


# made-up shapes --------------------------------------------------------------------------------

def _box(lo, hi):
    corners = np.array([[(lo, hi)[(i >> k) & 1][k] for k in range(3)] for i in range(8)], float)
    quads = ((0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5))
    return corners, np.array([t for a, b, c, d in quads for t in ((a, b, c), (a, c, d))])


def _join(*shapes):
    offset = np.cumsum([0] + [len(p) for p, _ in shapes[:-1]])
    return np.concatenate([p for p, _ in shapes]), np.concatenate([f + o for (_, f), o in zip(shapes, offset)])


def _turned(points, x=0.7, y=1.9, z=0.4):
    def about(a, i, j):
        m = np.eye(3)
        m[i, i] = m[j, j] = np.cos(a)
        m[i, j], m[j, i] = -np.sin(a), np.sin(a)
        return m
    return points @ (about(x, 1, 2) @ about(y, 2, 0) @ about(z, 0, 1)).T + np.array([0.3, -2.0, 1.0])


def self_check():
    """Each measure accepts a good made-up shape and refuses a bad one."""
    # an axe: a haft with a head on one side; the other shape is a square shield
    axe = _join(_box((-0.05, -1.0, -0.05), (0.05, 1.0, 0.05)), _box((0.05, 0.45, -0.04), (0.65, 0.95, 0.04)))
    shield = _box((-0.6, -0.6, -0.05), (0.6, 0.6, 0.05))
    axe_points = sample(*axe)[0]
    picture = _masks(sample(_turned(axe[0]), axe[1], 6000)[0][:, :2], np.array([1.1]))[0]
    good = outline_fits(picture, axe_points)[0]
    bad = outline_fits(picture, sample(*shield)[0])[0]
    assert good > 0.75 and good > bad + 0.2, f"outline: the turned shape fits {good:.2f}, another shape {bad:.2f}"
    alpha = np.zeros((60, 40), np.uint8)
    alpha[5:55, 15:25] = 255
    bar = alpha_outline(alpha)
    fits = outline_fits(bar, sample(*_box((0, 0, 0), (1.0, 0.2, 0.2)))[0])[0]
    # a cube, not the shield: a plate seen nearly edge on is a bar too
    cube = outline_fits(bar, sample(*_box((0, 0, 0), (1.0, 1.0, 1.0)))[0])[0]
    assert fits > 0.85 and cube < 0.6, f"outline of a bar: the bar fits {fits:.2f}, a cube {cube:.2f}"

    blade = _box((0, 0, 0), (2.0, 0.3, 0.05))[0]
    found = extents(_turned(blade))
    assert np.allclose(found, (2.0, 0.3, 0.05), rtol=0.02), f"extents of a turned blade: {found}"
    assert proportions_apart(blade, _turned(blade) * 0.4) < 0.03, "a turned, smaller copy has the same proportions"
    # crossing boxes have more than one narrow direction: a turned copy must still measure alike
    lump = _join(_box((-0.5, -0.1, -0.2), (0.6, 0.3, 0.1)), _box((-0.1, -0.6, -0.1), (0.2, 0.5, 0.5)),
                 _box((-0.3, -0.2, -0.6), (0.1, 0.1, 0.3)))[0]
    for turn in ((0.7, 1.9, 0.4), (2.6, 0.3, 4.1), (5.0, 3.3, 1.2)):
        apart = proportions_apart(lump, _turned(lump, *turn) * 0.4)
        assert apart < 0.05, f"proportions of a turned copy differ by {apart:.0%}"
    assert proportions_apart(blade, blade * (1.0, 1.4, 1.0)) > PROPORTION_LIMIT, "a wider blade is refused"

    steel, leather = [0.30, 0.315, 0.345], [0.125, 0.068, 0.043]
    two = np.array([steel] * 700 + [leather] * 300)
    assert colours_apart(two, np.clip(two[::-1] * 1.04, 0, 1)) < COLOUR_SHARE_LIMIT, "a slightly lighter copy"
    assert colours_apart(two, np.array([steel] * 300 + [leather] * 700)) > COLOUR_SHARE_LIMIT, "other shares"
    assert colours_apart(two, np.array([leather] * 1000)) > COLOUR_SHARE_LIMIT, "a colour gone"

    texture = np.zeros((2, 2, 3), np.uint8)
    texture[0, 1] = 255
    assert texels(texture, np.array([[0.75, 0.25]]))[0, 0] == 1.0 and texels(texture, np.array([[0.25, 0.75]]))[0, 0] == 0
    assert brightest(np.full((2, 2, 3), 100, np.uint8)) <= ALBEDO_CEILING < brightest(texture)

    assert fingerprint(blade) == fingerprint(blade[::-1] + 5.0), "a moved copy has the same vertices"
    moved = blade.copy()
    moved[0, 0] -= 0.01
    assert fingerprint(blade) != fingerprint(moved), "one vertex moved"

    icon = np.zeros((4, 4, 4), np.uint8)
    changed = icon.copy()
    changed[0, 0, 0] = 1
    assert picture_hash(icon) == picture_hash(icon.copy()) != picture_hash(changed)
