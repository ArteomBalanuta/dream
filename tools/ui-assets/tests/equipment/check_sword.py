"""Holds the plain sword of equipment/_blades.py to its rules: facts, grip, length, blade, closed surfaces, paint and
drop. Every rule has a made-up bad example that it must refuse.

Usage: python check_sword.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib
import json
import re
import sys
import types
from dataclasses import replace
from pathlib import Path

import numpy as np

TOOLS = Path(__file__).resolve().parents[2]
ROOT = TOOLS.parents[1]
sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit  # noqa: E402

GATE = "quick"
ID = "held.weapon.sword"
UNITS_PER_METRE = 1.408
LENGTH = .95 * UNITS_PER_METRE


def _steps_if_missing():
    """The point count of equipment/_item.py, made up only while that module or function is not there."""
    def steps(n, density):
        return max(2, round(n * density))
    try:
        module = importlib.import_module("equipment._item")
    except ModuleNotFoundError as error:
        if error.name != "equipment._item":
            raise
        module = types.ModuleType("equipment._item")
        sys.modules["equipment._item"] = module
        importlib.import_module("equipment")._item = module
    if not hasattr(module, "steps"):
        module.steps = steps


_steps_if_missing()


def blades():
    return importlib.import_module("equipment._blades")


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def charts(density=1.0):
    found = blades().sword(density)
    expect(found, "sword() gives no chart")
    return found


# geometry ------------------------------------------------------------------------------------

def grid_triangles(rows, cols):
    at = np.arange(rows * cols).reshape(rows, cols)
    a, b, c, d = at[:-1, :-1].ravel(), at[:-1, 1:].ravel(), at[1:, 1:].ravel(), at[1:, :-1].ravel()
    return np.concatenate([np.stack([a, b, c], 1), np.stack([a, c, d], 1)])


def soup(found):
    """Corner places (F,3,3) of the triangles with an area, and the chart number of each."""
    faces, owner = [], []
    for number, chart in enumerate(found):
        rows, cols = chart.points.shape[:2]
        corners = chart.points.reshape(-1, 3)[grid_triangles(rows, cols)]
        edges = np.linalg.norm(corners - np.roll(corners, 1, axis=1), axis=2)
        corners = corners[(edges > 1e-6).all(1)]
        faces.append(corners)
        owner += [number] * len(corners)
    return np.concatenate(faces), np.array(owner)


def areas(faces):
    return np.linalg.norm(np.cross(faces[:, 1] - faces[:, 0], faces[:, 2] - faces[:, 0]), axis=1) / 2


def named(found, prefix):
    got = [c for c in found if c.name == prefix or c.name.startswith(prefix + ".")]
    expect(got, f"no chart {prefix!r}")
    return got


def places(found):
    return np.concatenate([c.points.reshape(-1, 3) for c in found])


def section(found, y):
    """(N,2) the points (x, z) where the edges of the triangles of `found` cross the height y."""
    faces, _ = soup(found)
    start, end = faces.reshape(-1, 3), np.roll(faces, -1, axis=1).reshape(-1, 3)
    cross = (start[:, 1] - y) * (end[:, 1] - y) <= 0
    start, end = start[cross], end[cross]
    span = end[:, 1] - start[:, 1]
    flat = np.abs(span) < 1e-12
    share = np.where(flat, 0, (y - start[:, 1]) / np.where(flat, 1, span))
    return (start + share[:, None] * (end - start))[:, [0, 2]]


# rules: each returns a list of what is wrong --------------------------------------------------

def surface_faults(found):
    """Joined by place: every edge between two triangles of opposite direction, every solid with a volume."""
    faces, _ = soup(found)
    _, place = np.unique(np.round(faces.reshape(-1, 3), 5), axis=0, return_inverse=True)
    ids = place.reshape(-1, 3)
    real = (ids != np.roll(ids, 1, axis=1)).all(1)
    ids, faces = ids[real], faces[real]
    directed = [(int(f[i]), int(f[(i + 1) % 3])) for f in ids for i in range(3)]
    have = set(directed)
    wrong = []
    if len(have) != len(directed):
        wrong.append("an edge is run twice the same way")
    open_edges = sum((b, a) not in have for a, b in have)
    if open_edges:
        wrong.append(f"{open_edges} open edges")
    # solids are the pieces that share places
    parent = list(range(ids.max() + 1))

    def top(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b in have:
        parent[top(a)] = top(b)
    solid = np.array([top(int(f[0])) for f in ids])
    for number in np.unique(solid):
        mine = faces[solid == number]
        mine = mine - mine.reshape(-1, 3).mean(0)
        if not np.einsum("ij,ij->i", mine[:, 0], np.cross(mine[:, 1], mine[:, 2])).sum() > 0:
            wrong.append("a solid is inside out")
    return wrong


def normal_faults(found):
    wrong = []
    for chart in found:
        if not np.allclose(np.linalg.norm(chart.normals, axis=-1), 1, atol=1e-6):
            wrong.append(f"{chart.name}: normals that are not unit")
            continue
        rows, cols = chart.points.shape[:2]
        ids = grid_triangles(rows, cols)
        p, n = chart.points.reshape(-1, 3)[ids], chart.normals.reshape(-1, 3)[ids].mean(1)
        face = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
        big = np.linalg.norm(face, axis=1) > 1e-7
        if (np.einsum("ij,ij->i", face, n)[big] <= 0).any():
            wrong.append(f"{chart.name}: a normal that looks into its face")
    return wrong


def grip_faults(found):
    wrong = []
    grip = named(found, "grip")
    for y in np.linspace(-.055, .065, 13):
        ring = section(grip, y)
        if not len(ring):
            return [f"no grip at y={y:.3f}"]
        radius = np.hypot(ring[:, 0], ring[:, 1])
        # the chord of a ring lies inside its corners, so the corners are what is held to the radius
        width, depth = np.abs(ring).max(0)
        if not (.022 <= width <= .030 and .022 <= depth <= .030 and radius.max() <= .030 + 1e-6):
            wrong.append(f"grip at y={y:.3f} has the half widths {width:.4f}, {depth:.4f}")
        elif depth - width < .002:
            wrong.append(f"grip at y={y:.3f} is not oval")
    return wrong


def length_faults(found):
    y = places(found)[:, 1]
    span = y.max() - y.min()
    wrong = []
    if abs(span - LENGTH) > .02 * LENGTH:
        wrong.append(f"{span:.4f} long, not {LENGTH:.4f} within 2%")
    pommel = places(named(found, "trim.pommel"))[:, 1]
    if pommel.max() > -.05:
        wrong.append(f"the pommel reaches y={pommel.max():.3f}, into the fist")
    return wrong


def _half_width(blade, y):
    return np.abs(section(blade, y)[:, 1]).max()


def blade_faults(found):
    """A lens-shaped, double-edged section with a fuller over two thirds, drawn to a point."""
    blade = named(found, "blade")
    p = places(blade)
    low, high = p[:, 1].min(), p[:, 1].max()
    length = high - low
    wrong = []
    ratio = _half_width(blade, low + .9 * length) / _half_width(blade, low + .1 * length)
    if ratio > .6:
        wrong.append(f"width at 90% is {ratio:.2f} of that at 10%")
    top = p[p[:, 1] >= high - 1e-6]
    if np.abs(top[:, [0, 2]]).max() > 1e-4:
        wrong.append("the blade has no point")
    for share in (.05, .2, .35, .5, .6, .8):
        cut = section(blade, low + share * length)
        width = np.abs(cut[:, 1]).max()
        edge = np.abs(cut[np.abs(cut[:, 1]) > width - 1e-5, 0]).max()
        thick = np.abs(cut[:, 0]).max()
        middle = np.abs(cut[np.abs(cut[:, 1]) < 1e-5, 0]).max() if (np.abs(cut[:, 1]) < 1e-5).any() else thick
        if 2 * edge > .004:
            wrong.append(f"the edge at {share:.0%} is {2 * edge:.4f} thick")
        if not thick > 2 * edge:
            wrong.append(f"no lens section at {share:.0%}")
        if share <= .6 and thick - middle < .003:
            wrong.append(f"the fuller at {share:.0%} is {thick - middle:.4f} deep")
        if share == .8 and thick - middle > .001:
            wrong.append("the fuller runs to the point")
    return wrong


def guard_faults(found):
    guard = named(found, "trim.guard")
    p = places(guard)
    half = np.abs(p[:, 2]).max()
    wrong = []
    if not (half > 3 * np.abs(p[:, 0]).max() and half > .12):
        wrong.append("the quillons do not reach along Z")
    ends, middle = p[np.abs(p[:, 2]) > .9 * half, 1].mean(), p[np.abs(p[:, 2]) < .25 * half, 1].mean()
    if ends - middle < .02:
        wrong.append("the quillons do not droop toward the blade")
    if any(c.material != "gold" for c in guard):
        wrong.append("the quillons are not gilt")
    return wrong


def share_faults(found):
    """Gold at most 12% of the surface."""
    faces, owner = soup(found)
    area = areas(faces)
    gold = np.array([found[i].material == "gold" for i in owner])
    share = area[gold].sum() / area.sum()
    wrong = []
    if not 0 < share <= .12:
        wrong.append(f"gold is {share:.1%} of the surface")
    return wrong


def budget_faults(found, low, high):
    count = len(soup(found)[0])
    return [] if low <= count <= high else [f"{count} triangles, not {low} to {high}"]


RULES = {"surface": surface_faults, "normals": normal_faults, "grip": grip_faults, "length": length_faults,
         "blade": blade_faults, "guard": guard_faults, "gold": share_faults,
         "budget": lambda found: budget_faults(found, 300, 1500)}


def holds(rule):
    wrong = RULES[rule](charts())
    expect(not wrong, "; ".join(wrong[:4]))


# bad examples ----------------------------------------------------------------------------------

def _changed(found, prefix, change):
    return [replace(c, points=change(c.points)) if c.name == prefix or c.name.startswith(prefix + ".") else c
            for c in found]


def bad_examples():
    """rule -> the sword with one thing spoilt."""
    found = charts()
    all_scaled = lambda by: [replace(c, points=c.points * by) for c in found]
    return {
        "surface": found[1:],
        "normals": [replace(found[0], normals=-found[0].normals), *found[1:]],
        "grip": _changed(found, "grip", lambda p: p * (1.4, 1, 1.4)),
        "length": all_scaled((1, 1.05, 1)),
        "blade": _changed(found, "blade", lambda p: p * (0, 1, 1)),
        "guard": _changed(found, "trim.guard", lambda p: p * (1, 0, 1)),
        "gold": [replace(c, material="gold") for c in found],
        "budget": found[:1],
    }


def test_bad_examples_are_refused():
    examples = bad_examples()
    expect(set(examples) == set(RULES), "a rule without a bad example")
    for rule, found in examples.items():
        expect(RULES[rule](found), f"the rule {rule!r} accepts its bad example")


# facts ---------------------------------------------------------------------------------------

def test_facts():
    facts = blades().SWORD
    expect(facts, "SWORD is empty")
    fields = kit.contract("item_manifest")["fields"]
    actions = json.loads((ROOT / "dream" / "animations" / "actions.json").read_text(encoding="utf-8"))
    tints = (ROOT / "dream" / "Rendering" / "Actors" / "EquipmentTintCatalog.cs").read_text(encoding="utf-8")
    scale = (ROOT / "dream" / "Rendering" / "Actors" / "HeldItemScale.cs").read_text(encoding="utf-8")
    tier = re.search(rf'\["{ID}"\] = EquipmentTier\.(\w+)', tints).group(1)
    metres = float(re.search(rf'"{ID}" => ([\d.]+)f', scale).group(1))

    expect(facts["slot"] == "MainHand" and facts["set"] is None, "slot or set")
    expect(facts["tier"] == tier == "Uncommon", f"tier {facts['tier']}, the game has {tier}")
    expect(facts["hides"] == [], "a held item hides nothing")
    held = facts["held"]
    wanted = {name.split(".", 1)[1] for name in fields if name.startswith("held.")}
    expect(set(held) == wanted, f"held has {sorted(held)}, the manifest asks for {sorted(wanted)}")
    expect(held["kind"] == actions["items"][ID] == "one-hand-blade", f"kind {held['kind']}")
    expect(held["grip"] == "Hand" and held["socket"] == "grip" and held["ranged"] is False, "how it is held")
    expect(held["lengthMetres"] == metres, f"length {held['lengthMetres']}, the game has {metres}")
    expect(.022 <= held["gripRadius"] <= .030, "grip radius")
    expect(held["secondHand"] is None and held["flame"] is None, "one hand and no flame")
    expect(set(facts["icon"]) == {"yaw", "pitch", "roll", "omit"} and facts["icon"]["omit"] == [], "icon")
    expect(facts["colours"] == {} and facts["texture"] == 256, "colours or texture size")


# mesh, paint and drop ------------------------------------------------------------------------

def made(density, place=None):
    found = charts(density)
    place = place or kit.layout(found, blades().SWORD["texture"])
    mesh, texels = kit.build_mesh(found, place)
    return found, place, replace(mesh, weights=None), texels


def painted():
    found, place, mesh, texels = made(1.0)
    painter = kit.Painter(texels, ID)
    blades().sword_paint(painter)
    return found, mesh, texels, painter.textures()


def test_same_charts_at_every_density():
    full, half = charts(1.0), charts(.5)
    expect([(c.name, c.material, c.wrap) for c in full] == [(c.name, c.material, c.wrap) for c in half],
           "the drop's charts are not those of the item")
    expect(len(soup(half)[0]) < len(soup(full)[0]), "half the density is no thinner")
    again = charts(1.0)
    expect(all(np.array_equal(a.points, b.points) for a, b in zip(full, again)), "two builds differ")


def test_paint():
    found, mesh, texels, maps = painted()
    x, y = texels.xy[:, 0], texels.xy[:, 1]
    base = maps["base"][y, x, :3] / 255
    surface = maps["surface"][y // 2, x // 2] / 255
    name, material = texels.chart["name"], texels.chart["material"]
    top = np.percentile(base, 99.9, axis=0)
    expect((top <= .42).all(), f"base colour reaches {top.round(3)}")
    expect(base.mean() >= .03, "base colour is black")
    expect("glow" not in maps, "a plain sword does not glow")

    low = texels.positions[:, 1] < .6
    fuller = np.char.startswith(name, "blade.fuller") & low
    bevel = np.char.startswith(name, "blade") & ~np.char.startswith(name, "blade.fuller") & low
    expect(fuller.any() and bevel.any(), "no fuller or bevel texels")
    expect(base[fuller].mean() < .9 * base[bevel].mean(), "the fuller is not darker than the bevels")
    grip = base[name == "grip"].mean(1)
    expect(np.percentile(grip, 98) > 1.8 * np.median(grip), "no wire on the grip")

    faces, owner = soup(found)
    area = areas(faces)
    trimmed = {n for n in np.unique(name) if np.median(surface[name == n, 3]) >= .5}
    share = area[[found[i].name in trimmed for i in owner]].sum() / area.sum()
    expect(.05 <= share <= .25, f"trim is on {share:.1%} of the surface")
    expect(not any(found[i].material == "gold" for i in owner if found[i].name in trimmed), "trim on gold")
    leather = surface[material == "leather", 3].mean()
    expect(abs(leather - .25) <= .03, f"the leather's mean trim is {leather:.3f}")


def today_longest_side():
    """Of the model the long sword drops as today, read straight from its accessors."""
    data = (ROOT / "dream" / "animations" / "drops" / "blade.glb").read_bytes()
    doc = json.loads(data[20:20 + int.from_bytes(data[12:16], "little")])
    boxes = [(a["min"], a["max"]) for a in doc["accessors"] if a.get("type") == "VEC3" and "min" in a]
    return float((np.max([b for _, b in boxes], 0) - np.min([a for a, _ in boxes], 0)).max())


def test_drop():
    rig = kit.load_rig()
    _, place, _, _ = made(1.0)
    textures = painted()[3]
    thin = made(.5, place)[2]
    before = thin.positions.copy()
    lying = blades().sword_down(thin)
    expect(np.array_equal(thin.positions, before), "sword_down changed its argument")
    expect(np.array_equal(lying.faces, thin.faces) and np.array_equal(lying.uvs, thin.uvs), "faces or uvs changed")
    p = lying.positions
    size = np.ptp(p, axis=0)
    expect(abs(p[:, 1].min()) < 1e-6, f"the drop lies at y={p[:, 1].min():.4f}")
    expect(np.abs(p[:, [0, 2]].max(0) + p[:, [0, 2]].min(0)).max() < 1e-6, "the drop is not centred")
    expect(size[1] < .25 * size.max(), "the drop does not lie on its flat side")
    longest, was = size.max(), today_longest_side()
    expect(.85 * was <= longest <= 1.15 * was, f"longest side {longest:.3f}, today {was:.3f}")
    expect(np.hypot(p[:, 0], p[:, 2]).max() <= .7 and size[1] <= .45, "larger than the cull box")
    corners = p[lying.faces]
    corners = corners - p.mean(0)
    expect(np.einsum("ij,ij->i", corners[:, 0], np.cross(corners[:, 1], corners[:, 2])).sum() > 0, "inside out")
    face = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
    expect((np.einsum("ij,ij->i", face, lying.normals[lying.faces].mean(1)) > 0).mean() > .99,
           "the normals were not turned with the mesh")
    expect(len(lying.faces) <= 1200, f"{len(lying.faces)} triangles")
    small = {role: pixels[::2, ::2] for role, pixels in textures.items()}
    data = kit.item_glb(kit.Asset(ID, lying, small), rig, "drop")
    expect(len(data) <= 90_000, f"the drop has {len(data)} bytes")


def test_item_is_written():
    _, _, mesh, _ = made(1.0)
    data = kit.item_glb(kit.Asset(ID, mesh, painted()[3]), kit.load_rig(), "held")
    expect(len(data) <= 500_000, f"the item has {len(data)} bytes")


def tests():
    found = [(f"rule {name}", lambda name=name: holds(name)) for name in RULES]
    found += [(name[5:].replace("_", " "), value) for name, value in globals().items() if name.startswith("test_")]
    return found


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", default="*")
    args = parser.parse_args()
    failed = ran = 0
    for name, test in tests():
        if not fnmatch.fnmatch(name, args.only):
            continue
        ran += 1
        try:
            test()
            print(f"ok    {name}")
        except Exception as error:  # noqa: BLE001 - every failure is reported, and the check goes on
            failed += 1
            print(f"FAIL  {name}: {type(error).__name__}: {error}")
    print(f"check_sword: {failed} of {ran} failed")
    sys.exit(1 if failed or not ran else 0)


if __name__ == "__main__":
    main()
