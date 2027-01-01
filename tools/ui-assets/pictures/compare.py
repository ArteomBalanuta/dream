"""`compare`: left the kept picture of the art at 1fbfac0d, right the new art, same camera and size.

The old pictures are read from pictures/before/ by its index.json: crops without ground and label, each frame with the
pixel of (0,0,0), counted from the top left of its file, and the way the ground has moved, in world units. Only what is
kept can be compared. Items stand alone on both sides; a drop's halves are each measured at their own 450 px; the gaits
of an enemy are rows.
"""
import io
import json
from typing import NamedTuple

import numpy as np
from PIL import Image

from contracts import artkit as kit
from pictures import actors, assets, draw, film
from pictures.errors import Missing, Usage, unknown

BEFORE = "tools/ui-assets/pictures/before/"
DISTANCE = 18          # of the camera, metres: all old pictures are kept at it
LONGEST_DROP = 450     # pixels of an enlarged drop
SIZES = ("real", "enlarged")


class Row(NamedTuple):
    old: str               # the key of the old picture, None where the size has its own (drops)
    parts: list            # per frame of the new side: parts, and the ground moved in rig units
    rig_height: float


def arguments(command: str, parser) -> None:
    """The command's own options."""
    parser.add_argument("what", help="visual id, set, enemy, villager, player or drop:<visual id>")
    parser.add_argument("--clip", help="pose of the new side")
    parser.add_argument("--at", type=actors.seconds, help="seconds into the clip")


def _kept_json(run, name: str):
    try:
        return json.loads(run.read(BEFORE + name).decode("utf-8"))
    except (OSError, ValueError, Missing, kit.ArtError) as error:
        raise Missing(f"nothing is kept to compare with: {BEFORE}{name}: {error}") from error


def _entry(index: dict, key: str, look: str, yaw: float, size: str) -> dict:
    """The kept picture of one look, turn and size."""
    if key not in index:
        raise Missing(f"{key}: no old picture is kept; kept: {', '.join(sorted(index))}")
    for entry in index[key]:
        if (entry["look"], entry["yaw"], entry["size"]) == (look, yaw, size):
            return entry
    has = {name: ", ".join(sorted({f"{entry[name]:g}" if name == "yaw" else entry[name] for entry in index[key]}))
           for name in ("look", "yaw", "size")}
    raise Missing(f"{key}: not kept at look {look}, yaw {yaw:g}, {size}; kept: look {has['look']}, "
                  f"yaw {has['yaw']}, size {has['size']}")


def _old_cells(run, entry: dict, rig_height: float) -> list[film.Cell]:
    try:
        with Image.open(io.BytesIO(run.read(BEFORE + entry["file"]))) as image:
            pixels = np.array(image.convert("RGBA"))
    except (OSError, Missing, kit.ArtError) as error:
        raise Missing(f"{BEFORE}{entry['file']}: {error}") from error
    cells = []
    for frame in entry["frames"]:
        left, wide = frame["x"], frame["width"]
        origin = (frame["origin"][0] - left, frame["origin"][1])
        ground = np.array(frame["ground"], float) * rig_height / 1.2
        cells.append(film.Cell(None, rig_height, ground, old=(pixels[:, left:left + wide], origin),
                               zoom=float(entry["zoom"])))
    return cells


def _stand_ins(run, names: list[str]) -> list[str]:
    """Those of `names` that have no new model."""
    missing = []
    for name in names:
        try:
            run.sources.item(name)
        except Missing:
            missing.append(name)
    return missing


def _posed(run, items: list, options, *, body: bool) -> list[assets.Part]:
    if options.clip is not None:
        run.sources.clip(options.clip)
    posed = assets.pose(run.rig, items, options.clip, options.at or 0.0)
    return assets.figure(run.sources, run.rig, items, posed, body=body)


def _drop(run, name: str) -> tuple[list, list[str]]:
    """The new drop's parts, or today's drop of its category as a stand-in."""
    try:
        return assets.drop(run.sources, name), []
    except (Missing, kit.ArtError) as error:
        if not run.allow_missing:
            raise Missing(f"{name}: no new drop: {error}") from error
    from pictures import oldmodels

    run.sources.stand_ins.add(name)
    return oldmodels.drop(run.read, name)[0], [name]


def _refuse(options, what: str, *, wear: bool, clip: bool, run) -> None:
    if not clip and options.clip is not None:
        raise Usage(f"--clip does not apply to {what}")
    if not wear and run.items:
        raise Usage(f"--wear does not apply to {what}")


def plan(command: str, options, run) -> list[tuple]:
    """(name, moment, look, yaw, size, make, arguments) of every picture; draws nothing."""
    what = options.what
    if options.at is not None and options.clip is None:
        raise Usage("--at needs --clip")
    index = _kept_json(run, "index.json")["pictures"]
    name, stand_ins, rows, enemy = what, [], [], None

    def still(key, parts, rig_height):
        return Row(key, [(parts, np.zeros(3))], rig_height)

    if what.startswith("drop:"):
        item = what[len("drop:"):]
        _refuse(options, "a drop", wear=False, clip=False, run=run)
        drops = _kept_json(run, "drops.json")
        if item not in drops:
            raise unknown("drop", item, drops)
        stem, scale = drops[item]["stem"], float(drops[item]["scale"])
        parts, stand_ins = _drop(run, item)
        name = f"drop.{item}"
        # enlarged, one kept picture serves every scale of a stem; a real one is kept for each
        real = next((key for key in index if key.startswith(f"drop.{stem}.")
                     and float(key[len(f"drop.{stem}."):]) == scale), f"drop.{stem}.{scale:g}")
        rows = [still({"real": real, "enlarged": f"drop.{stem}"}, parts, 1.2)]
    elif what in actors.enemy_names():
        _refuse(options, "an enemy", wear=False, clip=False, run=run)
        enemy = what
        prefix = f"enemy.{what}."
        keys = [key for key in index if key.startswith(prefix)]
        if not keys:
            raise Missing(f"{what}: no old strip is kept; kept: {', '.join(sorted(index))}")
        rows = [Row(key, [], 0.0) for key in keys]
    elif what in actors.VILLAGERS:
        parts = actors.villager_parts(run, what, options.clip, options.at or 0.0)
        rows = [still(f"villager.{what}", parts, run.rig.height)]
    elif what == "player":
        rows = [still("player", _posed(run, run.items, options, body=True), run.rig.height)]
    elif "." in what:
        _refuse(options, "an item alone", wear=False, clip=True, run=run)
        items = run.resolve([what])
        stand_ins = _stand_ins(run, [what])
        rows = [still(what, _posed(run, items, options, body=False), run.rig.height)]
    else:
        if f"set.{what}" not in index:
            known = ["player", *actors.VILLAGERS, *actors.enemy_names(),
                     *(key[len("set."):] for key in index if key.startswith("set."))]
            raise unknown("name", what, known)
        _refuse(options, "a set", wear=False, clip=True, run=run)      # a set fills its slots itself
        items = run.resolve([f"set.{what}"])
        stand_ins = _stand_ins(run, [item.name for item in items])
        rows = [still(f"set.{what}", _posed(run, items, options, body=True), run.rig.height)]

    def keys_of(row, size):
        return row.old[size] if isinstance(row.old, dict) else row.old

    first = index.get(keys_of(rows[0], "enlarged"), [])
    looks = run.looks or sorted({entry["look"] for entry in first}) or ["neutral"]
    yaws = run.yaws or sorted({entry["yaw"] for entry in first}) or [45.0, 225.0]
    sizes = run.sizes or SIZES
    if run.camera["distance"] != DISTANCE:
        raise Missing(f"--distance {run.camera['distance']:g}: old pictures are kept at {DISTANCE} m only")

    planned, frames = [], {}
    for look in looks:
        for yaw in yaws:
            for size in sizes:
                sheet, said = [], ["old left, new right"]
                for row in rows:
                    key = keys_of(row, size)
                    entry = _entry(index, key, look, yaw, size)
                    parts, rig_height = row.parts, row.rig_height
                    if enemy is not None:
                        clip = key[len(f"enemy.{enemy}."):]
                        count = len(entry["frames"])
                        if (clip, count) not in frames:
                            frames[clip, count] = actors.enemy_frames(run.sources, enemy, clip, count)
                        parts, rig_height = frames[clip, count]
                        said.append(actors.short(clip))
                    old = _old_cells(run, entry, rig_height)
                    new = [film.Cell(part, rig_height, ground, zoom=float(entry["zoom"])) for part, ground in parts]
                    if what.startswith("drop:") and size == "enlarged":
                        points = np.concatenate([part.positions for part in new[0].parts])
                        across = np.ptp(draw.project(points, run.camera, rig_height, yaw), axis=0).max()
                        new = [new[0]._replace(zoom=float(LONGEST_DROP / across))]
                    sheet.append((old, new))
                if options.clip is not None:
                    said.append(f"new side: clip {options.clip} at {options.at or 0.0:.2f} s")
                if stand_ins:
                    said.append(f"stand-in: {', '.join(stand_ins)}")
                if enemy is not None:
                    said.append(actors.CAPTION)
                # an item alone floats where it is worn; down to the feet its enlarged picture would be mostly ground
                alone = "." in what and what not in actors.VILLAGERS and not what.startswith("drop:")
                scene = film.Scene(_halves(sheet), run.camera, look, yaw, size, grounded=not alone)
                planned.append((name, ", ".join(said), look, yaw, size, film.make_sheet, (scene,)))
    return planned


def _halves(sheet: list) -> list[list[film.Cell]]:
    """Rows of one length whose left half is old and whose right half is new; a short strip ends in empty ground."""
    longest = max(len(half) for row in sheet for half in row)
    empty = film.Cell(None, 1.2, np.zeros(3))
    return [[cell for half in row for cell in half + [empty] * (longest - len(half))] for row in sheet]
