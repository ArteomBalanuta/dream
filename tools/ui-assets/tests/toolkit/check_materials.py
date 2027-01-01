"""Holds the shipped figures and items to the look limits under `look` in contracts/actor_asset.json.

Each complete set, the bare body and each villager are judged on the whole figure, each worn or held item alone on the
body on its own pixels; all at rest, at real size, with the picture tool's camera. Made-up figures prove each rule first.
Usage: python check_materials.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib.util
import json
import sys
from pathlib import Path
from typing import NamedTuple

import numpy as np

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import actor_look  # noqa: E402
from contracts import artkit as kit  # noqa: E402
from pictures import assets, draw  # noqa: E402

GATE = "quick"
REPO = TOOLS.parents[1]
LIGHTS = ("day", "neutral", "torch", "night")
YAWS = (45.0, 225.0)
# Measured and printed, but not failed: the first body and the two plain items, until their own work repairs them.
UNFINISHED = ("body", "worn.body.plate-cuirass", "held.weapon.sword")


class Figure(NamedTuple):
    name: str
    parts: list             # assets.Part, at rest
    own: int | None         # the first part of a lone item; None: judged as a whole figure
    items: tuple = ()       # the ids of a set


# the pixels ---------------------------------------------------------------------------------------

class Pixels(NamedTuple):
    rows: np.ndarray
    columns: np.ndarray
    owner: np.ndarray       # number of the part
    surface: actor_look.Surface
    view: np.ndarray


def pixels(parts: list, camera: dict, rig_height: float, yaw: float) -> Pixels:
    """What is seen of `parts` at real size. Until the picture tool hands this out itself (`draw.buffers`), it is taken
    from what `draw.render` asks the light to shade: the answer of the recorder is the number of each pixel."""
    if hasattr(draw, "buffers"):
        return draw.buffers(parts, camera, rig_height, yaw)
    calls = []

    def record(surface, view, light, *, tint, **_):
        first = sum(len(seen.albedo) for seen, _, _ in calls)
        number = np.arange(first, first + len(surface.albedo))
        calls.append((surface, view, tint))
        return np.column_stack([np.ones(len(number)), (number >> 8) / 255, (number & 255) / 255])

    real = actor_look.shade, actor_look.tint
    # the tint of a part is its number here, so the recorder knows whose pixels it gets
    actor_look.shade, actor_look.tint = record, lambda tier: tier
    try:
        image, _ = draw.render(draw.Job([part._replace(tier=n) for n, part in enumerate(parts)], camera, rig_height,
                                        "neutral", yaw, "real", [""], ""))
    finally:
        actor_look.shade, actor_look.tint = real
    rows, columns = np.nonzero(image[:, :, 0] == 255)
    order = np.argsort(image[rows, columns, 1].astype(int) * 256 + image[rows, columns, 2])

    def joined(field):
        values = [getattr(surface, field) for surface, _, _ in calls]
        if field == "glow":
            values = [np.zeros((len(s.albedo), 3)) if s.glow is None else s.glow for s, _, _ in calls]
        return np.concatenate(values)

    owner = np.concatenate([np.full(len(surface.albedo), number) for surface, _, number in calls])
    assert len(owner) == len(rows) < 1 << 16, f"recorder: {len(owner)} shaded, {len(rows)} found"
    return Pixels(rows[order], columns[order], owner,
                  actor_look.Surface(*map(joined, actor_look.Surface._fields)),
                  np.concatenate([view for _, view, _ in calls]))


def reports(figure: Figure, camera: dict, rig_height: float, yaw: float) -> dict[str, dict]:
    """`material_report` of the figure, or of the lone item in it, under each light."""
    found = pixels(figure.parts, camera, rig_height, yaw)
    covered = np.zeros((found.rows.max() + 3, found.columns.max() + 3), bool)
    y, x = found.rows + 1, found.columns + 1
    covered[y, x] = True
    edge = ~(covered[y - 1, x] & covered[y + 1, x] & covered[y, x - 1] & covered[y, x + 1])
    chosen = found.owner >= (figure.own or 0)
    if not chosen.any():
        return {}

    def part_of(mask):
        return actor_look.Surface(*(None if values is None else values[mask] for values in found.surface))

    made = {}
    for name in LIGHTS:
        light = actor_look.lights()[name]
        colour = np.zeros((len(found.owner), 3))
        for number in np.unique(found.owner):
            mine = found.owner == number
            colour[mine] = actor_look.shade(part_of(mine), found.view[mine], light,
                                            tint=actor_look.tint(figure.parts[number].tier))
        made[name] = actor_look.material_report(part_of(chosen), colour[chosen], ground=actor_look.ground(light),
                                                edge=edge[chosen])
    return made


# the rules ----------------------------------------------------------------------------------------

def broken(made: dict[str, dict], whole: bool, limits: dict) -> list[tuple[str, str]]:
    """(rule, what was measured) of every limit the numbers miss. A lone item is held to steel contrast, glare and
    creases; kinds and outline are judged on whole figures, which also have to show a crease at all."""
    found = []

    def hold(rule, light, value, ok, wanted):
        if not ok:
            found.append((rule, f"{light}: {'nothing to measure' if value is None else f'{value:.3f}'}, {wanted}"))

    for light, numbers in made.items():
        if "steelContrast" in numbers and light in limits["steelContrast"]["lights"]:
            least = limits["steelContrast"]["min"]
            value = numbers["steelContrast"]
            hold("steelContrast", light, value, value >= least, f"at least {least}")
        most = limits["glare"]["maxShare"]
        hold("glare", light, numbers["glare"], numbers["glare"] <= most, f"at most {most}")
        value, most = numbers.get("crease"), limits["crease"]["max"]
        if value is not None or whole:
            hold("crease", light, value, value is not None and value <= most, f"at most {most}")
        if not whole:
            continue
        if "setKinds" in numbers and light in limits["setKinds"]["lights"]:
            least = limits["setKinds"]["minLab"]
            value = numbers["setKinds"]
            hold("setKinds", light, value, value >= least, f"at least {least}")
        if light in ("day", "night"):
            least, value = limits["outline"][light], numbers.get("outline", 0.0)
            hold(f"outline-{light}", light, value, value >= least, f"at least {least}")
    return found


def measured(figure: Figure, camera: dict, rig_height: float, limits: dict) -> list[tuple[str, str]]:
    """The broken limits of one figure, over both yaws."""
    found = []
    for yaw in YAWS:
        made = reports(figure, camera, rig_height, yaw)
        if not made:
            found.append(("unseen", f"yaw {yaw:g}: no pixel of it is seen"))
        found += [(rule, f"yaw {yaw:g} {said}") for rule, said in broken(made, figure.own is None, limits)]
    return found


def verdict(results: list, shipped: set, unfinished: tuple = UNFINISHED) -> tuple[list[str], list[str]]:
    """(problems, notes) of [(figure, broken)]. A listed asset and a set that holds a listed item are only noted."""
    problems, notes = [], []
    for figure, found in results:
        listed = figure.name in unfinished or any(item in unfinished for item in figure.items)
        into, mark = (notes, "unfinished ") if listed else (problems, "")
        into += [f"{mark}{figure.name}: {rule}: {said}" for rule, said in found]
        if listed and not found:
            notes.append(f"unfinished {figure.name}: breaks no limit any more")
    problems += [f"UNFINISHED names {name}, which is no shipped asset" for name in unfinished if name not in shipped]
    return problems, notes


# the shipped art -----------------------------------------------------------------------------------

def _sets() -> dict[str, dict[str, str]]:
    """set -> slot -> id."""
    if importlib.util.find_spec("pictures.partmodels") is None:
        # not written yet: the sets of PartEquipment.cs, of two items for a slot the first
        names = {
            "leather": ("head.leather-cap", "body.leather-vest", "hands.leather-gloves", "legs.leather-leggings",
                        "feet.leather-boots", "back.travel-cloak"),
            "iron": ("head.iron-helm", "body.chain-hauberk", "hands.iron-gauntlets", "legs.chain-chausses",
                     "feet.iron-boots", "back.hooded-cloak"),
            "plate": ("head.greathelm", "body.plate-cuirass", "hands.plate-gauntlets", "legs.plate-greaves",
                      "feet.plate-sabatons", "back.grave-mantle"),
            "sorcerer": ("head.sorcerer-crown", "body.sorcerer-regalia", "hands.sorcerer-gauntlets",
                         "legs.sorcerer-greaves", "feet.sorcerer-sabatons", "back.sorcerer-mantle")}
        return {name: {item.split(".")[0]: f"worn.{item}" for item in items} for name, items in names.items()}
    return importlib.import_module("pictures.partmodels").sets(lambda path: (REPO / path).read_bytes())


def _items() -> list[str]:
    return sorted(path.stem for path in (REPO / "dream" / "animations" / "equipment").glob("*.json"))


def _villagers() -> dict[str, str]:
    """name -> path below dream/ of the villagers of the new figure."""
    folder = REPO / "dream" / "animations" / "npcs"
    return {f"villager.{path.stem.removeprefix('human-')}": f"animations/npcs/{path.name}"
            for path in sorted(folder.glob("human-*.glb"))}


def shipped_figures(only: str | None) -> tuple[list[Figure], set]:
    """The figures to judge and the names of all shipped assets."""
    sources, rig = assets.Sources(), kit.load_rig()
    items, villagers = _items(), _villagers()
    sets = {f"set.{name}": tuple(slots.values()) for name, slots in _sets().items()
            if set(slots.values()) <= set(items)}
    shipped = {"body", *items, *villagers, *sets}
    names = sorted(name for name in shipped if only is None or fnmatch.fnmatch(name, only))

    def at_rest(chosen, body=True):
        return assets.figure(sources, rig, chosen, assets.pose(rig, chosen, None, 0.0), body=body)

    figures = []
    for name in names:
        if name == "body":
            figures.append(Figure(name, at_rest([]), None))
        elif name in sets:
            figures.append(Figure(name, at_rest([sources.item(item) for item in sets[name]]), None, sets[name]))
        elif name in villagers:
            asset = kit.read_asset(sources.shipped(villagers[name]))
            positions, normals = kit.skin(rig, asset.mesh, kit.pose(rig, {}))
            figures.append(Figure(name, [assets.Part(positions, normals, asset.mesh.uvs, asset.mesh.faces,
                                                     asset.textures, None)], None))
        else:
            item = [sources.item(name)]
            parts = at_rest(item)
            figures.append(Figure(name, parts, len(parts) - len(at_rest(item, body=False))))
    return figures, shipped


def _camera() -> dict:
    return json.loads((TOOLS / "pictures" / "camera.json").read_text(encoding="utf-8"))


def _limits() -> dict:
    return json.loads((TOOLS / "contracts" / "actor_asset.json").read_text(encoding="utf-8"))["look"]


# made-up figures -----------------------------------------------------------------------------------

# Flat panels that face the camera, so that what each one shows follows from its own row and from nothing else.
STEEL = ((.30, .315, .345), 1.0, .30)
LEATHER = ((.125, .068, .043), 0.0, .52)
CLOTH = ((0.0, 0.0, 0.0), 0.0, .95)        # takes any albedo, as lacquer does
LACQUER = ((0.0, 0.0, 0.0), .55, .30)
NOTHING = ((0.0, 0.0, 0.0), 0.0, .60)      # shows its glow alone and is of no kind
UP, AWAY = (.3, .9, .4), (.6, 0.0, 0.0)     # normals: into the sun, out of it
BRIGHT = (.65, .65, .65)


def panel(camera: dict, box: tuple, depth: float, material: tuple, occlusion=1.0, normal=UP, glow=None) -> assets.Part:
    """A rectangle (left, bottom, right, top) in model units as the camera sees it, `depth` units towards it."""
    pitch, yaw = np.radians(camera["pitch"]), np.radians(camera["yaw"])
    back = np.array([np.cos(pitch) * np.cos(yaw), np.sin(pitch), np.cos(pitch) * np.sin(yaw)])
    right = np.cross(-back, (0, 1, 0))
    right /= np.linalg.norm(right)
    up = np.cross(right, -back)
    left, bottom, far, top = box
    positions = np.array([(0, 1.0, 0) + x * right + y * up + depth * back
                          for x, y in ((left, bottom), (far, bottom), (far, top), (left, top))])
    albedo, metal, roughness = material

    def texel(*values):
        return np.round(np.array([[values]]) * 255).astype(np.uint8)

    textures = {"base": texel(*albedo, 1.0), "surface": texel(occlusion, roughness, metal, 0.0)}
    normals = np.tile(np.array(normal) / np.linalg.norm(normal), (4, 1))
    if glow is not None:
        # a texel holds at most 1, and what glares has to be brighter than that on the way to the screen
        textures["glow"] = np.array([[glow]]) * 255
    return assets.Part(positions, normals, np.full((4, 2), .5), np.array([(0, 1, 2), (0, 2, 3)]), textures, None)


def made_up(camera: dict, frame=BRIGHT, flat_steel=False, folds=True, one_colour=False, glare=False) -> list:
    """A good figure: a bright rim, lit and unlit steel, leather and a fold in the leather."""
    parts = [panel(camera, (-.7, -.9, .7, .9), 0.0, NOTHING, occlusion=.8, glow=frame),
             panel(camera, (-.6, .1, 0.0, .8), .05, STEEL),
             panel(camera, (0.0, .1, .6, .8), .05, STEEL, normal=UP if flat_steel else AWAY),
             panel(camera, (-.6, -.8, 0.0, .1), .05, LEATHER),
             panel(camera, (0.0, -.8, .6, .1), .05, LEATHER, occlusion=.2 if folds else 1.0)]
    if one_colour:
        for left, kind in ((-.45, CLOTH), (.05, LACQUER)):
            parts.append(panel(camera, (left, -.6, left + .4, -.1), .1, kind, occlusion=.8, glow=(.4, .4, .4)))
    if glare:
        parts.append(panel(camera, (-.3, -.3, .3, .3), .15, NOTHING, occlusion=.8, glow=(3.0, 3.0, 3.0)))
    return parts


def examples(camera: dict) -> list[tuple[str, Figure, set]]:
    """(what it shows, figure, the rules it breaks)."""
    night, day = (actor_look.ground(actor_look.lights()[name]) for name in ("night", "day"))
    # a lone item: the four panels after the rim, on a "body" (the rim) that alone would glare
    lone = made_up(camera, frame=(3.0, 3.0, 3.0))
    whole = [("a good figure", {}, set()),
             ("two kinds in one colour", {"one_colour": True}, {"setKinds"}),
             ("flat steel", {"flat_steel": True}, {"steelContrast"}),
             ("glare", {"glare": True}, {"glare"}),
             ("no creases", {"folds": False}, {"crease"}),
             ("an outline lost by day", {"frame": day}, {"outline-day"}),
             ("an outline lost by night", {"frame": night}, {"outline-night"})]
    return [(what, Figure(what, made_up(camera, **changes), None), wanted) for what, changes, wanted in whole] + [
        ("a good item on a body that fails", Figure("item", lone, 1), set()),
        ("flat steel on a lone item", Figure("item", made_up(camera, frame=day, flat_steel=True), 1),
         {"steelContrast"}),
        ("glare on a lone item", Figure("item", made_up(camera, glare=True), 1), {"glare"})]


def selftest(limits: dict) -> list[str]:
    """What the rules get wrong on the made-up figures and on a made-up list of unfinished assets."""
    camera = _camera()
    problems = []
    for what, figure, wanted in examples(camera):
        made = reports(figure, camera, 2.0, 0.0)
        found = broken(made, figure.own is None, limits)
        rules = {rule for rule, _ in found}
        if rules != wanted:
            problems.append(f"selftest: {what}: breaks {sorted(rules)}, not {sorted(wanted)}: {found}")

    bad = [("glare", "x")]

    def figure(name, items=()):
        return Figure(name, [], None, items)

    results = [(figure("body"), bad), (figure("held.blade"), bad), (figure("worn.cap"), bad),
               (figure("set.with", ("worn.cap", "worn.coat")), bad), (figure("set.without", ("worn.coat",)), bad)]
    shipped = {found.name for found, _ in results}
    failed, noted = verdict(results, shipped, ("body", "worn.cap"))
    names = [line.split(":")[0] for line in failed]
    if names != ["held.blade", "set.without"] or len(noted) != 3:
        problems.append(f"selftest: the unfinished list fails {names} and notes {noted}")
    failed, _ = verdict([], shipped, ("worn.gone",))
    if len(failed) != 1 or "worn.gone" not in failed[0]:
        problems.append(f"selftest: an entry without an asset gives {failed}")
    return problems


# run -----------------------------------------------------------------------------------------------

def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="the same: every asset is judged in both forms")
    parser.add_argument("--only", metavar="PATTERN", help="only the assets whose name matches")
    options = parser.parse_args()
    problems, notes = [], []
    try:
        limits, camera, rig = _limits(), _camera(), kit.load_rig()
        problems += selftest(limits)
        figures, shipped = shipped_figures(options.only)
        if options.only is not None and not figures:
            print(f"no asset matches {options.only}")
            return 2
        results = [(figure, measured(figure, camera, rig.height, limits)) for figure in figures]
        found, notes = verdict(results, shipped)
        problems += found
    except Exception as error:
        problems.append(f"{type(error).__name__}: {' '.join(str(error).split())}")
    for line in notes + problems:
        print(line)
    print(f"materials: {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
