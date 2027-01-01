"""The picture tool's strips, enemies, villagers and `compare`: pictures/film.py, actors.py and compare.py.

The command line is not joined here: a case builds the options with `arguments`, calls `plan` and then `make`, as the
command line does. Body, items and clips are made up in a temporary folder that stands for dream/; the enemies are
the shipped ones. `run` and the kept pictures are made up here, so that a case decides what is asked for and what is kept.

Usage: python check_picture_strips.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import io
import json
import math
import os
import runpy
import sys
import tempfile
import types
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image

GATE = "quick"

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import artkit  # noqa: E402
import artkit.store  # noqa: E402
from contracts import actor_look, clip_player  # noqa: E402
from contracts import artkit as kit  # noqa: E402
from pictures import actors, assets, compare, draw, film, label  # noqa: E402
from pictures.errors import Missing, Usage, unknown  # noqa: E402

SHIPPED = TOOLS.parents[1] / "dream"
SWORD, UNBUILT = "held.weapon.sword", "held.tool.builder"
MAGENTA = (255, 0, 255)
ENEMIES = ("hound", "skeleton", "wolf")
SPACING = .25                                 # world units between the lines of the ruled ground

# The real clip players are found by their names, which a file in tests/toolkit may not write as imports.
SEAM = """
import importlib

family, enemies, player = (importlib.import_module(f"clips.{name}") for name in ("_family", "enemyplay", "play"))
"""

failures: list[str] = []


def expect(condition: bool, message: str) -> None:
    if not condition:
        failures.append(message)


def refused(kind, call, what: str, *words: str) -> None:
    """`call` raises `kind`, and its message holds `words`."""
    try:
        call()
    except kind as error:
        for word in words:
            expect(word in str(error), f"{what}: the answer does not name {word!r}: {error}")
    except Exception as error:  # noqa: BLE001 - the wrong kind is the problem
        failures.append(f"{what}: {type(error).__name__} instead of {kind}: {error}")
    else:
        failures.append(f"{what}: accepted")


# made-up files --------------------------------------------------------------------------------

def box(low, high):
    """Positions, normals, uvs and faces of a box with flat sides, seen from outside."""
    low, high = np.array(low, float), np.array(high, float)
    positions, normals, faces = [], [], []
    for axis in range(3):
        for side in (0, 1):
            a, b = (axis + 1) % 3, (axis + 2) % 3
            first = len(positions)
            for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                point = np.empty(3)
                point[axis] = (low, high)[side][axis]
                point[a], point[b] = (high if u else low)[a], (high if v else low)[b]
                positions.append(point)
                normals.append(np.eye(3)[axis] * (1 if side else -1))
            order = (0, 1, 2, 0, 2, 3) if side else (0, 2, 1, 0, 3, 2)
            faces += [[first + order[i] for i in triple] for triple in ((0, 1, 2), (3, 4, 5))]
    return np.array(positions), np.array(normals), np.zeros((len(positions), 2)), np.array(faces, dtype=np.int64)


def textures(colour):
    base = np.full((8, 8, 4), 255, np.uint8)
    base[:, :, :3] = colour
    surface = np.zeros((8, 8, 4), np.uint8)
    surface[:, :, 0], surface[:, :, 1] = 255, 160
    return {"base": base, "surface": surface}


def body_glb(rig, colour):
    mesh = kit.body_mesh(kit.load_body_form())
    mesh = kit.Mesh(mesh.positions, mesh.normals, np.zeros((len(mesh.positions), 2)), mesh.faces, mesh.weights,
                    mesh.parts)
    middle = mesh.positions[mesh.faces].mean(axis=1)
    chest = (middle[:, 1] > 1.65) & (middle[:, 1] < 2.0) & (np.abs(middle[:, 0]) < .22)
    return kit.body_glb(kit.Asset("human", mesh, textures(colour)), rig,
                        {"chest": np.nonzero(chest)[0], "hips": np.nonzero(~chest)[0]})


def rigid_glb(rig, name, low, high, kind):
    positions, normals, uvs, faces = box(low, high)
    mesh = kit.Mesh(positions, normals, uvs, faces, None, ((name, 0, len(faces)),))
    asset = kit.Asset(name, mesh, textures((78, 82, 90)))
    return kit.item_glb(asset, rig, kind)


def turn(axis, degrees):
    half = math.radians(degrees) / 2
    return tuple(math.sin(half) * (1 if i == axis else 0) for i in range(3)) + (math.cos(half),)


def clip_glb(rig, name, meta, tracks, seconds=1.0, pelvis=None):
    keys = len(next(iter(tracks.values())))
    times = np.linspace(0, seconds, keys)
    rotations = {joint: np.array([turn(0, d) for d in degrees]) for joint, degrees in tracks.items()}
    moved = np.zeros((keys, 3)) if pelvis is None else np.array([(0, y, 0) for y in pelvis], float)
    return kit.clip_glb(kit.ClipData(name, times, rotations, moved, meta), rig)


def make_clips(rig, folder: Path) -> None:
    loop = {"version": 1, "kind": "loop", "layer": "body"}
    once = {"version": 1, "kind": "once", "layer": "body"}
    feet = {"contacts": {"left": [[0, .6]], "right": [[.5, 1.1]]}, "direction": 0}
    walk = [-35, 5, 22, -8, -35]
    other = [22, -8, -35, 5, 22]
    for name, speed, scale, seconds in (("forward-walk", 1.25, 1, .8), ("forward-run", 3.6, 1.4, .6)):
        swing = {"thigh-l": [d * scale for d in walk], "thigh-r": [d * scale for d in other],
                 "upperarm-r": [d * scale for d in walk]}
        (folder / f"{name}.glb").write_bytes(clip_glb(rig, name, loop | feet | {"speed": speed}, swing, seconds))
    (folder / "idle.glb").write_bytes(clip_glb(rig, "idle", loop, {"spine1": [0, 0, 0, 0, 0]}))
    crouch = {"thigh-l": [0, -60, -80, -60, 0], "thigh-r": [0, -60, -80, -60, 0],
              "shin-l": [0, 90, 120, 90, 0], "shin-r": [0, 90, 120, 90, 0]}
    (folder / "crouch.glb").write_bytes(clip_glb(rig, "crouch", once, crouch, pelvis=[0, -.4, -.6, -.4, 0]))
    fall = {"pelvis": [0, -20, -55, -88, -88], "upperarm-r": [0, -40, -80, -120, -120]}
    (folder / "die-made-up.glb").write_bytes(
        clip_glb(rig, "die-made-up", once, fall, pelvis=[0, -.2, -.6, -1.15, -1.15]))
    swing = {"version": 1, "kind": "once", "layer": "upper", "strike": .2}
    (folder / "attack-made-up.glb").write_bytes(
        clip_glb(rig, "attack-made-up", swing, {"upperarm-r": [0, -120, -30, -50, -50]}, .4))


def make_game(folder: Path) -> None:
    rig = kit.load_rig()
    game = folder / "game"
    equipment, clips = game / "animations/equipment", game / "animations/clips/human"
    for place in (equipment, clips, game / "animations/players", game / "animations/npcs",
                  game / "animations/enemies"):
        place.mkdir(parents=True)
    (game / "animations/players/human.glb").write_bytes(body_glb(rig, (40, 100, 40)))
    (game / "animations/actions.json").write_bytes((SHIPPED / "animations/actions.json").read_bytes())
    for enemy in ENEMIES:
        (game / f"animations/enemies/{enemy}.glb").write_bytes((SHIPPED / f"animations/enemies/{enemy}.glb")
                                                               .read_bytes())
    (equipment / f"{SWORD}.glb").write_bytes(rigid_glb(rig, SWORD, (-.03, 0, -.03), (.03, 1.0, .03), "held"))
    (equipment / f"{SWORD}.drop.glb").write_bytes(rigid_glb(rig, SWORD, (-.25, 0, -.03), (.25, .06, .03), "drop"))
    facts = {"schema": "dream.equipment/1", "id": SWORD, "slot": "MainHand", "set": None, "tier": "Uncommon",
             "hides": [], "held": {"grip": "Hand", "kind": "one-hand-blade", "secondHand": None}}
    (equipment / f"{SWORD}.json").write_text(json.dumps(facts), encoding="utf-8")
    make_clips(rig, clips)


# the kept pictures ------------------------------------------------------------------------------

def _png(pixels) -> bytes:
    out = io.BytesIO()
    Image.fromarray(pixels).save(out, format="PNG")
    return out.getvalue()


def _block(frames: int, wide: int, high: int):
    """A magenta block per frame, standing with its foot in the middle of its cell."""
    pixels = np.zeros((high + 8, (wide + 8) * frames, 4), np.uint8)
    cells = []
    for i in range(frames):
        left = i * (wide + 8)
        pixels[4:high + 4, left + 4:left + 4 + wide] = (*MAGENTA, 255)
        cells.append({"x": left, "width": wide + 8, "origin": [left + 4 + wide / 2, high + 4.0],
                      "ground": [0, 0, .1 * i]})
    return pixels, cells


def kept_pictures() -> dict[str, bytes]:
    """before/ as the contract of the index writes it, by its path in the repository."""
    root = "tools/ui-assets/pictures/before/"
    files, index = {}, {}
    for key, frames, wide, high, zoom in (
            (SWORD, 1, 12, 40, 9.0), ("set.made-up", 1, 30, 90, 9.0), ("player", 1, 30, 90, 9.0),
            (f"drop.{SWORD.split('.')[-1]}.0.5", 1, 20, 8, 1.0), (f"drop.{SWORD.split('.')[-1]}", 1, 400, 100, 20.0),
            ("enemy.wolf.AnimalArmature|Walk", 4, 40, 30, 9.0), ("enemy.wolf.AnimalArmature|Gallop", 5, 40, 30, 9.0),
            ("villager.smith", 1, 30, 90, 9.0), (UNBUILT, 1, 10, 30, 9.0)):
        index[key] = []
        for yaw in (45, 225):
            for size in ("real", "enlarged"):
                if key.startswith("drop.") and (key.count(".") == 1) != (size == "enlarged"):
                    continue
                pixels, cells = _block(frames, wide, high)
                name = f"{key.replace('|', '-')}.{yaw}.{size}.png"
                files[root + name] = _png(pixels)
                index[key].append({"file": name, "look": "neutral", "yaw": yaw, "size": size,
                                   "zoom": 1.0 if size == "real" else zoom, "frames": cells})
    files[root + "index.json"] = json.dumps({"commit": "1fbfac0d", "command": "made up",
                                             "pictures": index}).encode("utf-8")
    files[root + "drops.json"] = json.dumps({SWORD: {"stem": "sword", "scale": .5}}).encode("utf-8")
    return files


def _index_without(key: str) -> dict[str, bytes]:
    files = kept_pictures()
    root = "tools/ui-assets/pictures/before/"
    index = json.loads(files[root + "index.json"])
    del index["pictures"][key]
    return {root + "index.json": json.dumps(index).encode("utf-8"), root + "drops.json": files[root + "drops.json"]}


# what the command line gives ----------------------------------------------------------------

def make_run(*, wear=(), allow_missing=False, looks=None, yaws=None, sizes=("real",), distance=18, kept=None):
    sources = assets.Sources()
    camera = sources.tool_json("pictures/camera.json")
    camera["distance"] = distance
    kept = kept_pictures() if kept is None else kept

    def read(path):
        if path in kept:
            return kept[path]
        if path.startswith("tools/ui-assets/pictures/before/"):
            raise FileNotFoundError(path)
        return (TOOLS.parents[1] / path).read_bytes()

    def one(name):
        try:
            return sources.item(name)
        except Missing:
            if not allow_missing:
                raise
            return sources.item(SWORD)._replace(name=name)

    def resolve(entries):
        out = []
        for entry in entries:
            if entry.startswith("set."):
                if entry != "set.made-up":
                    raise unknown("set", entry[4:], ["made-up"])
                out.append(one(SWORD))
            else:
                out.append(one(entry))
        return out

    return types.SimpleNamespace(sources=sources, rig=kit.load_rig(), camera=camera, items=resolve(wear),
                                 allow_missing=allow_missing, looks=looks, yaws=yaws,
                                 sizes=None if sizes is None else tuple(sizes), resolve=resolve, read=read)


class _Parser(argparse.ArgumentParser):
    def error(self, message):
        raise Usage(message)


MODULES = {"strip clip": film, "strip transition": film, "strip enemy": film, "enemy": actors, "villager": actors,
           "compare": compare}


def planned(command: str, words: str, run=None):
    parser = _Parser(prog=command, allow_abbrev=False)
    MODULES[command].arguments(command, parser)
    options = parser.parse_args(words.split())
    return MODULES[command].plan(command, options, make_run() if run is None else run)


def drawn(tmp: Path, entry) -> tuple[dict, np.ndarray]:
    name, moment, look, yaw, size, make, given = entry
    path = tmp / f"{name}.{look}.{yaw:g}.{size}.png"
    answer = make(*given, [f"{name}  {moment}"], str(path))
    with Image.open(path) as image:
        pixels = np.array(image.convert("RGB"))
    expect(pixels.shape[:2] == (answer["height"], answer["width"]), f"{path.name}: answers {answer}, is {pixels.shape}")
    return answer, pixels


def sheet(tmp: Path, command: str, words: str, run=None):
    entries = planned(command, words, run)
    assert len(entries) == 1, f"{command} {words}: {len(entries)} pictures planned, not one"
    return entries[0], drawn(tmp, entries[0])[1]


def ground_colour(look="neutral"):
    return np.round(np.array(actor_look.ground(actor_look.lights()[look])) * 255).astype(int)


def cells_of(pixels, scene):
    """The cells of the first row, without the text below the figures and the label of the sheet."""
    row = scene.rows[0]
    wide = pixels.shape[1] // len(row)
    text = label.size(list(row[0].texts))[1] if row[0].texts else 0
    high = (pixels.shape[0] - label.size([""])[1]) // len(scene.rows) - text
    return [pixels[:high, i * wide:(i + 1) * wide].astype(int) for i in range(len(row))]


def lines_of(cell):
    """The mask of the ruled ground: the colour a shade darker than the ground."""
    return (np.abs(cell - ground_colour() * film.RULE).max(axis=2) <= 1)


def figure_of(cell):
    return (np.abs(cell - ground_colour()).max(axis=2) > 2) & ~lines_of(cell)


def box_of(mask):
    rows, columns = np.nonzero(mask)
    assert len(rows), "no figure"
    return int(rows.min()), int(rows.max()) + 1, int(columns.min()), int(columns.max()) + 1


def different(cells) -> int:
    kept = []
    for cell in cells:
        mine = figure_of(cell)
        if all((mine != other).sum() >= 4 for other in kept):
            kept.append(mine)
    return len(kept)


# cases ----------------------------------------------------------------------------------------

def options(tmp: Path) -> None:
    run = make_run(sizes=None)
    entries = planned("strip clip", "forward-walk", run)
    expect(sorted((e[2], e[3], e[4]) for e in entries) == [("neutral", 45, "enlarged"), ("neutral", 45, "real")],
           f"a strip's defaults: {[e[2:5] for e in entries]}")
    entries = planned("enemy", "wolf --clip walk", run)
    expect(len(entries) == 16, f"an enemy's defaults are every look, two yaws, both sizes: {len(entries)}")
    for command, words in (("strip clip", ""), ("strip clip", "idle --frames 0"), ("strip clip", "idle --at 1"),
                           ("strip transition", "idle"), ("strip transition", "idle crouch --phase 2"),
                           ("enemy", "wolf"), ("enemy", "bear --clip walk"), ("enemy", "wolf --clip walk --at -1"),
                           ("enemy", "wolf --clip walk --speed nan"), ("strip enemy", "wolf"),
                           ("strip enemy", "wolf walk gallop --hit walk"), ("villager", "baker"),
                           ("villager", "smith --at -1"), ("compare", ""), ("compare", "player --at 1")):
        refused(Usage, lambda: planned(command, words), f"{command} {words}")
    refused(Usage, lambda: planned("strip clip", "idel"), "an unknown clip", "idle")
    refused(Usage, lambda: planned("enemy", "wolf --clip wlak"), "an unknown enemy clip", "Walk")
    refused(Usage, lambda: planned("enemy", "wolf --clip walk", make_run(wear=[SWORD])), "--wear on an enemy")
    refused(Usage, lambda: planned("strip enemy", "wolf walk", make_run(wear=[SWORD])), "--wear on an enemy strip")


def planning_draws_nothing(tmp: Path) -> None:
    kept = draw.cut, draw.render

    def no(*_, **__):
        raise AssertionError("plan draws")

    draw.cut = draw.render = no
    try:
        for command, words in (("strip clip", "forward-walk"), ("strip transition", "idle forward-walk"),
                               ("strip enemy", "wolf walk"), ("enemy", "hound --clip walk"),
                               ("compare", "player")):
            planned(command, words)
    finally:
        draw.cut, draw.render = kept


def strip_of_a_clip(tmp: Path) -> None:
    for count, words in ((12, "forward-walk"), (8, "forward-walk --frames 8")):
        entry, pixels = sheet(tmp, "strip clip", words)
        cells = cells_of(pixels, entry[6][0])
        expect(len(cells) == count, f"{words}: {len(cells)} frames")
        expect(different(cells) == count, f"{words}: only {different(cells)} frames differ")
        heads = [box_of(figure_of(cell))[0] for cell in cells]
        expect(max(heads) - min(heads) <= 2, f"{words}: the frames do not stand on one line: {heads}")
        rulings = [lines_of(cell) & ~figure_of(cell) for cell in cells]
        expect((rulings[0] ^ rulings[1]).sum() > 20, f"{words}: the ruled ground does not move")
        walked = [cell.ground[2] for cell in entry[6][0].rows[0]]
        steps = np.diff(walked)
        truth = clip_player.pose_at("forward-walk", .8 / count).ground[2]
        expect(np.allclose(steps, truth) and truth > 0, f"{words}: ground {np.round(walked, 3)}, a step is {truth}")
    entry, pixels = sheet(tmp, "strip clip", "idle --frames 3")
    rulings = [lines_of(cell) for cell in cells_of(pixels, entry[6][0])]
    expect(np.array_equal(rulings[0], rulings[2]) and rulings[0].sum() > 50, "a still clip's ground moves or is bare")


def one_zoom(tmp: Path) -> None:
    entry, pixels = sheet(tmp, "strip clip", "idle --frames 1")
    standing = box_of(figure_of(cells_of(pixels, entry[6][0])[0]))
    tall = standing[1] - standing[0]
    for clip in ("crouch", "die-made-up"):
        entry, pixels = sheet(tmp, "strip clip", f"{clip} --frames 6")
        scene = entry[6][0]
        boxes = [box_of(figure_of(cell)) for cell in cells_of(pixels, scene)]
        heights = [b[1] - b[0] for b in boxes]
        expect(abs(heights[0] - tall) <= 1, f"{clip}: the standing frame is {heights[0]} px, alone it is {tall}")
        true = [np.ptp(draw.project(np.concatenate([p.positions for p in c.parts]), scene.camera, c.rig_height,
                                    45)[:, 1]) for c in scene.rows[0]]
        expect(all(abs(h - t) <= 2.5 for h, t in zip(heights, true)),
               f"{clip}: not all at the game's size: {heights} for {np.round(true)}")
        expect(clip != "crouch" or heights[2] < tall - 5, f"{clip}: a low figure was enlarged: {heights}")
        expect(all(b[2] > 0 and b[3] < pixels.shape[1] // len(boxes) for b in boxes), f"{clip}: a figure is cut")
    entry = planned("strip clip", "crouch --frames 3", make_run(sizes=("enlarged",)))[0]
    _, pixels = drawn(tmp, entry)
    heights = [box_of(figure_of(c))[1] - box_of(figure_of(c))[0] for c in cells_of(pixels, entry[6][0])]
    expect(abs(max(heights) - 900) <= 4, f"enlarged: the tallest frame is {max(heights)} px, not 900: {heights}")


def with_gear(tmp: Path) -> None:
    entry, bare = sheet(tmp, "strip clip", "idle --frames 2")
    other, worn = sheet(tmp, "strip clip", "idle --frames 2", make_run(wear=[SWORD]))
    bare_, worn_ = (figure_of(cells_of(bare, entry[6][0])[0]), figure_of(cells_of(worn, other[6][0])[0]))
    expect(worn_.sum() > bare_.sum() + 20, "--wear adds nothing to a strip")
    entry = planned("strip transition", "idle forward-walk --frames 3", make_run(wear=[SWORD]))[0]
    expect(len(entry[6][0].rows[0][0].parts) == 2, "--wear is not in a transition strip")


def _asked(words: str):
    """The times and the change that a transition strip asks of ClipPlayer.transition for its frames."""
    entry = planned("strip transition", words)[0]
    return entry, [float(c.texts[0].split()[0]) for c in entry[6][0].rows[0]]


def the_window_of_a_transition(tmp: Path) -> None:
    """From .1 s before the change to .1 s after the blend; the blend is the one of the table."""
    blends = kit.contract("clip_format")["blends"]
    lengths = {name: planned_length(name) for name in
               ("idle", "forward-walk", "forward-run", "crouch", "die-made-up", "attack-made-up")}
    for first, second, blend, phase in (
            ("idle", "forward-walk", "idle-to-gait", .25), ("forward-walk", "forward-run", "gait", .25),
            ("forward-run", "forward-walk", "gait", .6), ("forward-walk", "idle", "gait-to-idle", .25),
            ("forward-walk", "attack-made-up", "action-in", .25), ("attack-made-up", "idle", "action-out", 1),
            ("idle", "die-made-up", "death-in", .25), ("crouch", "forward-walk", "idle-to-gait", 0),
            ("forward-walk", "crouch", "gait-to-idle", 0)):
        words = f"{first} {second} --phase {phase} --frames 5"
        switch = phase * lengths[first]
        if switch < .1 and first in ("idle", "forward-walk", "forward-run"):
            switch += lengths[first]
        _, times = _asked(words)
        start, end = max(switch - .1, 0), switch + blends[blend]["seconds"] + .1
        expect(abs(times[0] - start) <= .006 and abs(times[-1] - end) <= .02,
               f"{words}: frames from {times[0]} to {times[-1]}, expected {start:.3f} to {end:.3f}")


def planned_length(name: str) -> float:
    return make_run().sources.clip(name).length


def the_added_turn(tmp: Path) -> None:
    """Below each frame, as D-17 measures it, computed here again for each frame."""
    entry = planned("strip transition", "forward-walk forward-run --frames 12")[0]
    cells = entry[6][0].rows[0]
    said = [float(c.texts[1].split()[0]) for c in cells]
    expect(said[0] == 0 and min(said) >= 0 and max(said) > 0, f"added turns: {said}")
    expect(all(c.texts[1].endswith("DEG") for c in cells), f"no unit: {cells[0].texts}")
    entry, pixels = sheet(tmp, "strip transition", "idle forward-walk --frames 6")
    rig = kit.load_rig()

    def locals_of(joints):
        return [np.linalg.solve(joints[p], joints[i])[:3, :3] if p >= 0 else joints[i][:3, :3]
                for i, p in enumerate(rig.parents)]

    def steps(before, after):
        return np.array([math.degrees(math.acos(max(-1, min(1, (np.trace(a.T @ b) - 1) / 2))))
                         for a, b in zip(locals_of(before), locals_of(after))])

    length = planned_length("idle")
    switch = .25 * length
    for cell in entry[6][0].rows[0]:
        t = float(cell.texts[0].split()[0])
        if not switch + .03 < t < switch + .18:
            continue
        both = [s.joints for s in clip_player.transition("idle", "forward-walk", np.array([t - 1 / 60, t]),
                                                         switch_at=switch)]
        entry_ = kit.contract("clip_format")["blends"]["idle-to-gait"]["startPhase"] * planned_length("forward-walk")
        old = [clip_player.pose_at("idle", s).joints for s in (t - 1 / 60, t)]
        new = [clip_player.pose_at("forward-walk", entry_ + s - switch).joints for s in (t - 1 / 60, t)]
        truth = max(0.0, float((steps(*both) - np.maximum(steps(*old), steps(*new))).max()))
        expect(abs(float(cell.texts[1].split()[0]) - truth) <= .1,
               f"at {t}: says {cell.texts[1]}, the turn added is {truth:.2f}")
    bottom = pixels[pixels.shape[0] - label.size([""])[1] - label.size(["0", "0"])[1]:-label.size([""])[1]]
    expect((bottom == (220, 220, 220)).all(axis=2).sum() > 100, "no text below the frames")


def the_added_turn_with_a_held_item(tmp: Path) -> None:
    """The numbers below the frames are of the pose that is shown, with the arm that holds."""
    rig = kit.load_rig()
    hold = {"version": 1, "kind": "hold", "layer": "right-arm"}
    (tmp / "game/animations/clips/human/hold-one-hand.glb").write_bytes(
        clip_glb(rig, "hold-one-hand", hold, {"upperarm-r": [-70, -70], "forearm-r": [-60, -60]}))
    hands = {"main_hand": "one-hand-blade", "off_hand": None, "second_hand": None}

    def steps(before, after):
        def locals_of(joints):
            return [np.linalg.solve(joints[p], joints[i])[:3, :3] if p >= 0 else joints[i][:3, :3]
                    for i, p in enumerate(rig.parents)]

        return np.array([math.degrees(math.acos(max(-1, min(1, (np.trace(a.T @ b) - 1) / 2))))
                         for a, b in zip(locals_of(before), locals_of(after))])

    def asked(run):
        real, times = film._window, []

        def window(*given):
            times.extend(real(*given))
            return np.array(times)

        film._window = window
        try:
            entry = planned("strip transition", "idle attack-made-up --frames 12", run)[0]
        finally:
            film._window = real
        return [c.texts[0] for c in entry[6][0].rows[0]], [float(c.texts[1].split()[0])
                                                           for c in entry[6][0].rows[0]], times

    frames, bare, _ = asked(make_run())
    frames_held, said, times = asked(make_run(wear=[SWORD]))
    expect(frames == frames_held, f"a held item moves the frames: {frames} and {frames_held}")
    expect(said != bare, f"the turns with a sword are those of empty hands: {said}")

    switch = .25 * planned_length("idle")
    truth = []
    for t in times:
        before = max(t - 1 / 60, 0)
        both = [s.joints for s in clip_player.transition("idle", "attack-made-up", np.array([before, t]),
                                                         switch_at=switch, **hands)]
        old = [clip_player.pose_at("idle", s, **hands).joints for s in (before, t)]
        new = [clip_player.pose_at("attack-made-up", max(s - switch, 0), **hands).joints for s in (before, t)]
        truth.append(max(0.0, float((steps(*both) - np.maximum(steps(*old), steps(*new))).max())))
    expect(np.allclose(said, truth, atol=.06), f"with a sword says {said}, the turn added is {np.round(truth, 1)}")


def strips_of_enemies(tmp: Path) -> None:
    for words in ("wolf walk", "wolf walk --speed 2", "hound gallop", "skeleton walk --hit idle",
                  "wolf walk gallop", "skeleton walk attack"):
        entry, pixels = sheet(tmp, "strip enemy", words)
        cells = cells_of(pixels, entry[6][0])
        expect(len(cells) == 12 and different(cells) >= 11, f"{words}: {len(cells)} frames, {different(cells)} differ")
        walked = [c.ground[2] for c in entry[6][0].rows[0]]
        expect(np.all(np.diff(walked) >= 0) and walked[-1] > walked[0], f"{words}: ground {np.round(walked, 2)}")
        expect("|" not in entry[0] and ":" not in entry[0], f"{words}: name {entry[0]!r}")
    refused(Usage, lambda: planned("strip enemy", "wolf walk gallop --hit walk"), "<to> with --hit", "--hit")
    refused(Usage, lambda: planned("strip enemy", "skeleton walk run"), "a gait the file does not hold", "walk")
    plain, hit = (planned("strip enemy", f"skeleton walk{more}")[0][6][0].rows[0] for more in ("", " --hit idle"))
    expect(any(not np.allclose(a.parts[0].positions, b.parts[0].positions) for a, b in zip(plain, hit)),
           "--hit changes no frame")
    entry = planned("strip enemy", "wolf walk gallop")[0]
    said = [float(c.texts[1].split()[0]) for c in entry[6][0].rows[0]]
    expect(said[0] == 0 and min(said) >= 0 and max(said) > 0, f"added turns of an enemy: {said}")
    times = [float(c.texts[0].split()[0]) for c in entry[6][0].rows[0]]
    over = kit.contract("clip_format")["blends"]["enemy-gait"]["seconds"]
    expect(abs(times[-1] - times[0] - (over + .2)) <= .02, f"an enemy's window: {times[0]} to {times[-1]}")


def enemies(tmp: Path) -> None:
    sizes = kit.contract("clip_format")["enemies"]
    for name in ENEMIES:
        entry, pixels = sheet(tmp, "enemy", f"{name} --clip walk",
                              make_run(looks=("neutral",), yaws=(45.0,)))
        expect(pixels.shape[:2] == (1024, 1440), f"{name}: {pixels.shape}")
        rows = box_of((np.abs(pixels[:900].astype(int) - ground_colour()).max(axis=2) > 2))
        expect(15 <= rows[1] - rows[0] <= 140, f"{name}: {rows[1] - rows[0]} px high at real size")
        expect("0.8" in entry[1], f"{name}: the caption does not say the roughness: {entry[1]}")
        frames, rig_height = actors.enemy_frames(make_run().sources, name, "walk", count=6)
        expect(len(frames) == 6, f"{name}: {len(frames)} frames")
        high = np.ptp(np.concatenate([p.positions for p in frames[0][0]])[:, 1]) * 1.2 / rig_height
        expect(abs(high - sizes[name]["size"]) <= .15 * sizes[name]["size"], f"{name}: {high:.2f} world units high")
        walked = [ground[2] for _, ground in frames]
        cycle = clip_player.enemy_pose_at(name, sizes[name]["gaits"]["walk"]["clip"], 1.0).ground[2]
        expect(walked[0] == 0 and np.all(np.diff(walked) > 0) and cycle > 0, f"{name}: ground {walked}")
    colours = {p.textures["base"][0, 0].tobytes() for p in
               actors.enemy_frames(make_run().sources, "wolf", "walk", count=1)[0][0][0]}
    expect(len(colours) > 1, "the wolf has one colour, its primitives have their own")
    fast = actors.enemy_frames(make_run().sources, "wolf", "walk", count=6, speed=2)[0]
    slow = actors.enemy_frames(make_run().sources, "wolf", "walk", count=6)[0]
    expect(fast[-1][1][2] > slow[-1][1][2], "--speed changes no ground")
    for words in ("wolf --clip gallop --at .2 --speed 2", "skeleton --clip walk --hit idle --at .1"):
        entries = planned("enemy", words)
        expect(len(entries) == 8, f"enemy {words}: {len(entries)} pictures")
        drawn(tmp, entries[0])


def villagers(tmp: Path) -> None:
    refused(Missing, lambda: planned("villager", "smith"), "a villager without a model", "human-smith")
    refused(Missing, lambda: planned("villager", "smith --fresh"), "a villager no module builds", "human-smith")
    rig = kit.load_rig()
    (tmp / "game/animations/npcs/human-smith.glb").write_bytes(body_glb(rig, (100, 30, 30)))
    entry, pixels = sheet(tmp, "villager", "smith", make_run(looks=("neutral",), yaws=(45.0,)))
    expect("idle" in entry[1], f"a villager's default clip: {entry[1]}")
    red = (pixels[:, :, 0].astype(int) - pixels[:, :, 1] > 30).sum()
    expect(red > 300, f"the villager's own mesh is not drawn: {red} red pixels")
    walking = planned("villager", "smith --clip forward-walk --at .2", make_run(looks=("neutral",), yaws=(45.0,)))
    expect("forward-walk" in walking[0][1], f"moment: {walking[0][1]}")
    real = kit.fresh
    asked = []

    def family(name, asset):
        asked.append((name, asset))
        return [kit.Output(f"animations/npcs/{asset}.glb", body_glb(rig, (30, 30, 100)))]

    kit.fresh = family
    try:
        entry, pixels = sheet(tmp, "villager", "warden --fresh", make_run(looks=("neutral",), yaws=(45.0,)))
    finally:
        kit.fresh = real
    expect(asked == [("figure", "human-warden")], f"--fresh asks {asked}")
    expect("not shipped" in entry[1], f"--fresh does not say so: {entry[1]}")
    expect((pixels[:, :, 2].astype(int) - pixels[:, :, 0] > 30).sum() > 300, "--fresh draws something else")


def _halves(pixels):
    middle = pixels.shape[1] // 2
    body = pixels[:-label.size([""])[1]].astype(int)
    magenta = (np.abs(body - MAGENTA).max(axis=2) <= 1)
    return body, magenta, middle


def compare_old_and_new(tmp: Path) -> None:
    for what, words in (("the sword", SWORD), ("the player", "player"), ("a set", "made-up")):
        for size in ("real", "enlarged"):
            run = make_run(looks=("neutral",), yaws=(45.0,), sizes=(size,))
            entry, pixels = sheet(tmp, "compare", words, run)
            body, magenta, middle = _halves(pixels)
            expect(magenta[:, :middle].sum() > 200 and not magenta[:, middle:].any(),
                   f"{what} {size}: the old picture is not on the left alone")
            new = (np.abs(body - ground_colour()).max(axis=2) > 20)[:, middle:]
            expect(new.sum() > 30, f"{what} {size}: nothing new on the right")
    # both halves of an item at the kept zoom
    entry, pixels = sheet(tmp, "compare", SWORD, make_run(looks=("neutral",), yaws=(45.0,), sizes=("enlarged",)))
    expect([c.zoom for c in entry[6][0].rows[0]] == [9.0, 9.0], f"zooms: {[c.zoom for c in entry[6][0].rows[0]]}")
    entries = planned("compare", "player", make_run(sizes=None))
    expect(sorted((e[2], e[3], e[4]) for e in entries) ==
           [("neutral", y, s) for y in (45, 225) for s in ("enlarged", "real")],
           f"compare draws what is kept: {[e[2:5] for e in entries]}")
    entry, _ = sheet(tmp, "compare", "player --clip forward-walk --at .25",
                     make_run(looks=("neutral",), yaws=(45.0,)))
    expect("new" in entry[1] and "forward-walk" in entry[1], f"the label does not say who is posed: {entry[1]}")


def compare_what_is_not_kept(tmp: Path) -> None:
    for what, run, words, named in (
            ("--look night", make_run(looks=("night",)), "player", "neutral"),
            ("--yaw 90", make_run(yaws=(90.0,)), "player", "225"),
            ("--distance 12", make_run(distance=12), "player", "18"),
            ("nothing kept", make_run(kept={}), "player", "before"),
            ("an id without a picture", make_run(kept={p: d for p, d in kept_pictures().items() if not p.endswith("json")}
                                                    | _index_without(SWORD)), SWORD, "player")):
        refused((Missing, Usage), lambda: planned("compare", words, run), what, named)
    refused(Missing, lambda: planned("compare", "made-up", make_run(looks=("day",))), "--look day", "neutral")
    refused(Usage, lambda: planned("compare", "playr"), "an unknown name", "player")
    refused(Usage, lambda: planned("compare", "made-up", make_run(wear=[SWORD])), "--wear on a set", "--wear")
    refused(Missing, lambda: planned("compare", UNBUILT), "no new model", UNBUILT)
    entry, _ = sheet(tmp, "compare", UNBUILT, make_run(allow_missing=True, looks=("neutral",), yaws=(45.0,)))
    expect("stand-in" in entry[1], f"the stand-in is not named: {entry[1]}")
    refused(Missing, lambda: planned("compare", "smith"), "a villager without a model", "human-smith")


def compare_a_villager(tmp: Path) -> None:
    (tmp / "game/animations/npcs/human-smith.glb").write_bytes(body_glb(kit.load_rig(), (100, 30, 30)))
    for size in ("real", "enlarged"):
        entry, pixels = sheet(tmp, "compare", "smith", make_run(looks=("neutral",), yaws=(45.0,), sizes=(size,)))
        expect(entry[0] == "smith", f"name of a villager: {entry[0]!r}")
        body, magenta, middle = _halves(pixels)
        expect(magenta[:, :middle].sum() > 200 and not magenta[:, middle:].any(),
               f"smith {size}: the old picture is not on the left alone")
        new = (np.abs(body - ground_colour()).max(axis=2) > 20)[:, middle:]
        expect(new.sum() > 30, f"smith {size}: no figure on the right")


def compare_a_drop(tmp: Path) -> None:
    for size, long_side in (("real", None), ("enlarged", 450)):
        run = make_run(looks=("neutral",), yaws=(45.0,), sizes=(size,))
        entry, pixels = sheet(tmp, "compare", f"drop:{SWORD}", run)
        expect(entry[0] == f"drop.{SWORD}", f"name of a drop: {entry[0]!r}")
        body, magenta, middle = _halves(pixels)
        expect(magenta[:, :middle].any() and not magenta[:, middle:].any(), f"drop {size}: halves")
        if long_side:
            new = entry[6][0].rows[0][1]
            points = draw.project(np.concatenate([p.positions for p in new.parts]), entry[6][0].camera,
                                  new.rig_height, 45, new.zoom)
            expect(abs(np.ptp(points, axis=0).max() - long_side) <= 1, f"the new drop: {np.ptp(points, axis=0)}")
    equipment = tmp / "game/animations/equipment"
    shipped = (equipment / f"{SWORD}.drop.glb").read_bytes()
    for what, broken in (("a held model as a drop", (equipment / f"{SWORD}.glb").read_bytes()),
                         ("half a drop file", shipped[:len(shipped) // 2])):
        (equipment / f"{SWORD}.drop.glb").write_bytes(broken)
        refused((Missing, kit.ArtError), lambda: planned("compare", f"drop:{SWORD}", make_run(allow_missing=True)),
                what)
    (equipment / f"{SWORD}.drop.glb").unlink()
    refused((Missing, kit.ArtError), lambda: planned("compare", f"drop:{SWORD}"), "no new drop")
    from pictures import oldmodels

    real = oldmodels.drop
    positions, normals, uvs, faces = box((-.1, 0, -.1), (.1, .1, .1))
    oldmodels.drop = lambda read, name: ([assets.Part(positions, normals, uvs, faces, textures((200, 200, 40)), None)],
                                         1.0, "sword")
    try:
        entry, _ = sheet(tmp, "compare", f"drop:{SWORD}", make_run(allow_missing=True, looks=("neutral",),
                                                                   yaws=(45.0,)))
    finally:
        oldmodels.drop = real
    expect("stand-in" in entry[1], f"the category drop is not named: {entry[1]}")


def compare_an_enemy(tmp: Path) -> None:
    entry, pixels = sheet(tmp, "compare", "wolf", make_run(looks=("neutral",), yaws=(45.0,)))
    rows = entry[6][0].rows
    expect([len(row) for row in rows] == [10, 10], f"rows of {[len(row) for row in rows]}, not halves of one width")
    expect(len(rows) == 2, f"{len(rows)} rows for the two gaits")
    body, magenta, middle = _halves(pixels)
    expect(magenta[:, :middle].sum() > 1000 and not magenta[:, middle:].any(), "the old strips are not on the left")
    for row, kept in zip(rows, (4, 5)):
        old = [c for c in row if c.old is not None]
        new = [c for c in row if c.parts is not None]
        expect(len(old) == kept and len(new) == kept, f"{len(old)} old and {len(new)} new frames, {kept} are kept")
        scale = old[1].rig_height / 1.2
        expect(abs(old[1].ground[2] - .1 * scale) < 1e-6, f"the old ground is not in world units: {old[1].ground}")
    refused(Usage, lambda: planned("compare", "wolf --clip walk"), "--clip on an enemy")


CASES = [options, planning_draws_nothing, strip_of_a_clip, one_zoom, with_gear, the_window_of_a_transition,
         the_added_turn, the_added_turn_with_a_held_item, strips_of_enemies, enemies, villagers, compare_old_and_new, compare_what_is_not_kept,
         compare_a_villager, compare_a_drop, compare_an_enemy]


_seam: dict = {}


def _prepare() -> None:
    """What every process of the check needs once."""
    with tempfile.TemporaryDirectory() as folder:
        (Path(folder) / "seam.py").write_text(SEAM, encoding="utf-8")
        _seam.update(runpy.run_path(str(Path(folder) / "seam.py")))


def run_case(name: str) -> list[str]:
    """The problems of one case, which has its own made-up game folder."""
    case = next(case for case in CASES if case.__name__ == name)
    failures.clear()
    try:
        with tempfile.TemporaryDirectory() as folder:
            tmp = Path(folder)
            make_game(tmp)
            artkit.store._GAME = tmp / "game"
            _seam["family"].assets = lambda: sorted(
                p.stem for p in (tmp / "game/animations/clips/human").glob("*.glb"))
            _seam["player"].forget()
            _seam["enemies"]._LOADED.clear()
            case(tmp)
    except Exception as error:  # noqa: BLE001 - any exception is a problem of its case
        failures.append(f"{type(error).__name__}: {error}")
    return list(failures)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="nothing more than without it")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    asked = parser.parse_args()
    names = [case.__name__ for case in CASES if fnmatch.fnmatch(case.__name__, asked.only or "*")]
    if not names:
        print(f"no case matches {asked.only!r}")
        return 2
    with ProcessPoolExecutor(min(4, os.cpu_count() or 1, len(names)), initializer=_prepare) as pool:
        found = list(pool.map(run_case, names))
    problems = 0
    for name, messages in zip(names, found):
        for message in messages[:8]:
            line = " ".join(message.split())[:300]
            print(f"FAIL {name}: {line}")
        problems += len(messages)
    print(f"picture strips: {len(names)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
