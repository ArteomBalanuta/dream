"""The old look of the picture tool: stand-ins, old rigid models, pictures/before and the two sheets.

placement.json says what the game builds for every part model (PictureShapeTests holds it to the C# code); the
stand-ins and drops are compared with it. draw.cut, draw.project and actors.enemy_frames belong to other parts of the
tool; where one is missing, a fake built on today's draw.render stands in, and where it exists the real one is used.
Pictures go to temporary folders only.

Usage: python check_picture_old.py [--full] [--only PATTERN]
"""
import argparse
import contextlib
import fnmatch
import io
import json
import math
import shutil
import subprocess
import sys
import tempfile
import types
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import NamedTuple

import numpy as np
from PIL import Image

GATE = "quick"

TOOLS = Path(__file__).resolve().parents[2]
REPO = TOOLS.parents[1]
PICTURES = TOOLS / "pictures"
SHAPES = PICTURES / "shapes"
LIMIT_BYTES = 10_000_000

sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit  # noqa: E402
from pictures import assets, draw, errors, makebefore, oldmodels, partmodels, standins  # noqa: E402

SWORD, SHIELD, LANTERN, RING = "held.weapon.sword", "held.shield.kite", "held.tool.lantern", "worn.ring.iron-band"
SETS = ("leather", "iron", "plate", "sorcerer")
VILLAGERS = ("vendor", "smith", "warden")
GAITS = (("wolf", "walk"), ("wolf", "gallop"), ("hound", "walk"), ("hound", "gallop"), ("skeleton", "walk"))
ARMOUR = "dream/Rendering/Actors/ArmourMeshCatalog.cs"

failures: list[str] = []


def check(ok, what: str) -> None:
    if not ok:
        failures.append(what)


def read(path: str) -> bytes:
    return (REPO / path).read_bytes()


def placement() -> dict:
    return json.loads((SHAPES / "placement.json").read_text(encoding="utf-8"))["items"]


def raises(kind, work) -> bool:
    try:
        work()
    except kind:
        return True
    return False


# fakes of neighbours ---------------------------------------------------------------------------

class _Cut(NamedTuple):
    image: np.ndarray
    origin: tuple


def _project(points, camera, rig_height, yaw, zoom=1.0):
    turn = math.radians(yaw)
    rotation = np.array([[math.cos(turn), 0, math.sin(turn)], [0, 1, 0], [-math.sin(turn), 0, math.cos(turn)]])
    job = draw.Job([], camera, rig_height, "neutral", yaw, "real", [""], "")
    pixels = draw._projected(job, np.vstack([np.zeros(3), np.asarray(points) @ rotation.T]))[0]
    return (pixels[1:] - pixels[0]) * zoom


def _cut(parts, camera, rig_height, look, yaw, zoom=1.0):
    """draw.render's enlarged picture, which is as large as the figure needs, its ground made see-through."""
    points = np.concatenate([part.positions for part in parts])
    pixels = _project(points, camera, rig_height, yaw)
    # render measures the faces that look at the camera; the outline of closed meshes is theirs
    wide = dict(camera, enlargedFigure=float(np.ptp(pixels[:, 1]) * zoom))
    image, box = draw.render(draw.Job(parts, wide, rig_height, look, yaw, "enlarged", [""], ""))
    x, y, width, height = box["x"], box["y"], box["width"], box["height"]
    crop = image[y:y + height, x:x + width]
    alpha = (crop != image[0, 0]).any(axis=2)
    low = pixels.min(axis=0) * zoom
    return _Cut(np.dstack([crop, np.where(alpha, 255, 0)]).astype(np.uint8), (float(-low[0]), float(-low[1])))


def _enemy_frames(sources, enemy, clip, count=12, speed=None):
    """A box that walks: enough for a strip of the right shape. As the real one, it takes the file's clip names."""
    data = read(f"dream/animations/{kit.contract('clip_format')['enemies'][enemy]['file']}")
    clips = json.loads(data[20:20 + int.from_bytes(data[12:16], "little")])["animations"]
    if clip not in {found["name"] for found in clips}:
        raise ValueError(f"enemy {enemy} has no clip {clip!r}")
    box = partmodels.obj((SHAPES / "Box.txt").read_text(encoding="utf-8"))
    textures = {"base": np.full((1, 1, 3), 128, np.uint8), "surface": np.array([[[255, 200, 0, 0]]], np.uint8)}
    frames = []
    for number in range(count):
        part = assets.Part(box[0] * (0.15, 0.6, 0.15) + (0, 0.3 + 0.02 * number, 0), box[1], np.zeros((len(box[0]), 2)), box[2],
                           textures, None)
        frames.append(([part], np.array([0.0, 0.0, 0.1 * number])))
    return frames, 1.2


def fake_neighbours() -> None:
    for name, value in (("cut", _cut), ("project", _project)):
        if not hasattr(draw, name):
            setattr(draw, name, value)
    try:
        from pictures import actors  # noqa: F401
    except ImportError:
        import pictures

        fake = types.ModuleType("pictures.actors")
        fake.enemy_frames = _enemy_frames
        sys.modules["pictures.actors"] = pictures.actors = fake


# cases -----------------------------------------------------------------------------------------

def readers(tmp: Path) -> None:
    for name, enum in (("ArmourMeshCatalog", "ArmourMaterial"), ("WeaponMeshCatalog", "WeaponMaterial")):
        path = REPO / "dream" / "Rendering" / "Actors" / f"{name}.cs"
        palette, models = partmodels.read_palette(path, enum), partmodels.read_models(path, enum)
        check(len(models) > 20, f"{name}: {len(models)} models")
        unnamed = sorted({material for _, parts in models for _, _, material, _ in parts} - set(palette))
        check(not unnamed, f"{name}: parts of no colour of their own: {unnamed}")
    box = (SHAPES / "Box.txt").read_text(encoding="utf-8").replace("\r\n", "\n")
    plain, windows = partmodels.obj(box), partmodels.obj(box.replace("\n", "\r\n"))
    check(all(np.array_equal(a, b) for a, b in zip(plain, windows)), "a shape with CRLF reads otherwise")
    (tmp / "box.obj").write_text(box, encoding="utf-8")
    check(all(np.array_equal(a, b) for a, b in zip(plain, partmodels.load_obj(tmp / "box.obj"))),
          "load_obj and obj disagree")


def known_and_sets(tmp: Path) -> None:
    items = placement()
    known = partmodels.known(read)
    check(len(known) == 50 and known == sorted(items), f"known: {len(known)} ids")
    sets = partmodels.sets(read)
    check(tuple(sets) == SETS, f"sets {tuple(sets)}")
    check(sets["iron"]["Legs"] == "worn.legs.chain-chausses", f"iron legs {sets['iron'].get('Legs')}")
    for name, pieces in sets.items():
        for slot, piece in pieces.items():
            check(items[piece]["slot"] == slot and items[piece]["set"] == name, f"{name}.{slot}: {piece}")
    for name, facts in items.items():
        check(partmodels.tier(read, name) == facts["tier"], f"{name}: tier {partmodels.tier(read, name)}")


def _differs(first, second) -> bool:
    return bool(np.abs(np.asarray(first) - np.asarray(second)).max() > 2e-4)


def stand_ins(tmp: Path) -> None:
    rig = kit.load_rig()
    for name, facts in placement().items():
        item = standins.item(read, name)
        mesh = item.asset.mesh
        check(item.name == name and item.facts["hides"] == [], f"{name}: {item.facts}")
        check((item.facts["slot"], item.facts["tier"]) == (facts["slot"], facts["tier"]), f"{name}: slot or tier")
        check((len(mesh.positions), len(mesh.faces)) == (facts["points"], facts["triangles"]),
              f"{name}: {len(mesh.positions)} points, {len(mesh.faces)} triangles")
        check(not _differs(mesh.positions.min(axis=0), facts["min"])
              and not _differs(mesh.positions.max(axis=0), facts["max"]),
              f"{name}: bounds {mesh.positions.min(axis=0)} {mesh.positions.max(axis=0)}")
        bound = {}
        if mesh.weights is not None:
            for joint in mesh.weights.joints[:, 0]:
                bound[rig.joints[joint]] = bound.get(rig.joints[joint], 0) + 1
            check(np.allclose(mesh.weights.weights, (1, 0, 0, 0)), f"{name}: not bound whole")
        check(bound == facts["joints"], f"{name}: joints {bound}")
        check(np.allclose(np.linalg.norm(mesh.normals, axis=1), 1, atol=1e-6), f"{name}: normals")
        held = facts["slot"] in assets.HANDS
        check((mesh.weights is None) == held, f"{name}: weights")
        if held:
            check(item.facts["held"]["grip"] == facts["grip"], f"{name}: grip {item.facts['held']}")
        surface = item.asset.textures["surface"]
        check(surface.shape[2] == 4 and (surface[..., 0] == 255).all(), f"{name}: surface {surface.shape}")
    for name in (RING, "held.weapon.nothing"):
        check(raises(errors.Missing, lambda: standins.item(read, name)), f"{name}: no Missing")


def stand_in_in_the_hand(tmp: Path) -> None:
    """The figure code takes a stand-in as it takes a shipped item, and the ClipPlayer knows how it is held."""
    rig, sources = kit.load_rig(), assets.Sources()
    for name, facts in placement().items():
        if facts["slot"] in assets.HANDS:
            item = standins.item(read, name)
            posed = assets.pose(rig, [item], "idle", 0.0)
            parts = assets.figure(sources, rig, [item], posed, body=False)
            side = "l" if facts["slot"] == "OffHand" or posed.main_hand_left else "r"
            joint, local = rig.sockets[f"{'shield' if facts['grip'] == 'Shield' else 'grip'}-{side}"]
            matrix = posed.joints[rig.joints.index(joint)] @ local
            want = item.asset.mesh.positions @ matrix[:3, :3].T + matrix[:3, 3]
            check(len(parts) == 1 and np.allclose(parts[0].positions, want), f"{name}: not on its socket")


def reads_through_the_caller(tmp: Path) -> None:
    asked = []

    def windows(path):
        asked.append(path)
        return read(path).replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")

    def moved(path):
        data = read(path)
        if path == ARMOUR:  # the cap's dome, one unit higher
            data = data.replace(b"Box(0f, 0.22f, 0f, 0.32f, 0.44f, 0.30f, Leather",
                                b"Box(0f, 1.22f, 0f, 0.32f, 0.44f, 0.30f, Leather", 1)
        return data

    cap = "worn.head.leather-cap"
    mesh = standins.item(read, cap).asset.mesh
    plain = mesh.positions
    check(np.array_equal(plain, standins.item(windows, cap).asset.mesh.positions), "CRLF changes a stand-in")
    check(all(path.startswith(("dream/", "tools/ui-assets/")) for path in asked), f"asked {asked}")
    check(ARMOUR in asked and any(path.endswith(".txt") for path in asked), f"not read through the caller: {asked}")
    rise = standins.item(moved, cap).asset.mesh.positions - plain
    dome = np.unique(mesh.faces[mesh.parts[0][1]:mesh.parts[0][2]])  # the first Box of the block
    check(np.allclose(rise[dome], (0, 1, 0), atol=1e-5), f"a changed catalogue moves the dome by {rise[dome][0]}")
    check(np.allclose(np.delete(rise, dome, axis=0), 0), "a changed catalogue moves another piece")


def old_rigid(tmp: Path) -> None:
    for path in ["dream/animations/players/player-grim.glb"] + [
            f"dream/animations/npcs/villager-{name}.glb" for name in VILLAGERS]:
        parts = oldmodels.rigid(read, path)
        points = np.concatenate([part.positions for part in parts])
        low, high = points.min(axis=0), points.max(axis=0)
        check(abs(low[1]) < 0.05 and 2.2 < high[1] < 3.4 and abs(low[0] + high[0]) < 0.4,
              f"{path}: from {low} to {high}")
        for part in parts:
            check(part.tier is None and part.textures["base"].shape[2] >= 3 and part.faces.max() < len(part.positions)
                  and np.allclose(np.linalg.norm(part.normals, axis=1), 1, atol=1e-3), f"{path}: a part is broken")


def drops(tmp: Path) -> None:
    for name, facts in placement().items():
        parts, scale, stem = oldmodels.drop(read, name)
        check((stem, round(scale, 4)) == (facts["drop"]["stem"], facts["drop"]["scale"]), f"{name}: {stem} {scale}")
    parts, scale, stem = oldmodels.drop(read, SWORD)
    flat = oldmodels.rigid(read, f"dream/animations/drops/{stem}.glb")
    check(np.allclose(parts[0].positions, flat[0].positions * scale), f"{SWORD}: the drop is not at its scale")
    check(oldmodels.drop(read, RING)[1:] == (1.0, "ring"), f"{RING}: {oldmodels.drop(read, RING)[1:]}")


def _run(*words) -> tuple[int, str]:
    said = io.StringIO()
    with contextlib.redirect_stdout(said), contextlib.redirect_stderr(said):
        code = makebefore.main([str(word) for word in words])
    return code, said.getvalue()


def before_made(tmp: Path) -> None:
    fake_neighbours()
    scale = f"{placement()[SWORD]['drop']['scale']:g}"
    keys = [SWORD, "set.iron", "player", "villager.smith", "enemy.wolf.walk", "drop.blade", f"drop.blade.{scale}"]
    out = tmp / "before"
    code, said = _run("--out", out, "--workers", 1, "--only", *keys)
    check(code == 0, f"makebefore ended {code}: {said}")
    if code:
        return
    index = json.loads((out / "index.json").read_text(encoding="utf-8"))
    check(index["commit"] == "1fbfac0d" and "makebefore.py" in index["command"], f"index says {index['commit']}")
    check(sorted(index["pictures"]) == sorted(keys), f"keys {sorted(index['pictures'])}")
    written = json.loads((out / "drops.json").read_text(encoding="utf-8"))
    check(written == {name: facts["drop"] for name, facts in placement().items()}, "drops.json differs")
    heights = {}
    for key, entries in index["pictures"].items():
        sizes = ("enlarged",) if key == "drop.blade" else ("real",) if key.startswith("drop.") else ("real", "enlarged")
        check(sorted((e["look"], e["yaw"], e["size"]) for e in entries)
              == sorted(("neutral", yaw, size) for yaw in (45, 225) for size in sizes), f"{key}: its pictures")
        for entry in entries:
            image = np.array(Image.open(out / entry["file"]))
            check(image.ndim == 3 and image.shape[2] == 4 and set(np.unique(image[..., 3])) <= {0, 255},
                  f"{entry['file']}: {image.shape}")
            frames = entry["frames"]
            check(len(frames) == (12 if key.startswith("enemy.") else 1), f"{key}: {len(frames)} frames")
            check([f["x"] for f in frames] == list(np.cumsum([0] + [f["width"] for f in frames[:-1]]))
                  and sum(f["width"] for f in frames) == image.shape[1], f"{entry['file']}: frames {frames}")
            tall, wide = 0, 0
            for frame in frames:
                rows, columns = np.nonzero(image[:, frame["x"]:frame["x"] + frame["width"], 3])
                tall, wide = max(tall, np.ptp(rows) + 1), max(wide, np.ptp(columns) + 1)
            if entry["size"] == "enlarged":
                check((image[..., :3] % 5 == 0).all(), f"{entry['file']}: colours not in steps of 5")
                if key == "drop.blade":
                    check(abs(max(tall, wide) - 450) <= 4, f"{entry['file']}: longest side {max(tall, wide)}")
                else:
                    check(abs(tall - 900) <= 8, f"{entry['file']}: {tall} px high")
                check(entry["zoom"] > 1.5, f"{entry['file']}: zoom {entry['zoom']}")
            else:
                check(entry["zoom"] == 1.0, f"{entry['file']}: zoom {entry['zoom']}")
                heights[key, entry["yaw"]] = tall
            ground = [frame["ground"] for frame in frames]
            if key.startswith("enemy."):
                check(all(b[2] > a[2] for a, b in zip(ground, ground[1:])), f"{key}: ground {ground}")
                # one ground line: the pixel of the model's (0,0,0) is in one row for every frame
                lines = [f["origin"][1] for f in frames]
                check(max(lines) - min(lines) <= 1, f"{key}: ground lines {min(lines)} to {max(lines)}")
            else:
                check(ground == [[0, 0, 0]], f"{key}: ground {ground}")
                x, y = frames[0]["origin"]
                if not key.startswith("drop.") and key != SWORD:  # the feet stand on the origin
                    rows = np.nonzero(image[..., 3])[0]
                    check(0 <= x <= image.shape[1] and abs(y - rows.max()) <= 0.2 * np.ptp(rows),
                          f"{entry['file']}: origin {x}, {y}")
    for name in ("player", "villager.smith"):
        for yaw in (45, 225):
            check(70 <= heights.get((name, yaw), 0) <= 150, f"{name}: {heights.get((name, yaw))} px at the real size")
    picture = {key: np.array(Image.open(out / f"{key}.neutral.45.real.png")) for key in ("player", "set.iron")}
    check(picture["player"].shape != picture["set.iron"].shape
          or not np.array_equal(picture["player"], picture["set.iron"]), "the set does not show on the player")

    before = {path.name: path.read_bytes() for path in out.iterdir()}
    keys = [SWORD]  # enough for what --check has to notice
    code, said = _run("--out", out, "--workers", 1, "--check", "--only", *keys)
    check(code == 0, f"--check of what was just made ended {code}: {said}")
    check({path.name: path.read_bytes() for path in out.iterdir()} == before, "--check wrote into the folder")
    victim = out / f"{SWORD}.neutral.45.real.png"
    image = np.array(Image.open(victim))
    image[image.shape[0] // 2, image.shape[1] // 2] ^= 255
    Image.fromarray(image).save(victim)
    code, said = _run("--out", out, "--workers", 1, "--check", "--only", *keys)
    check(code == 1 and victim.name in said, f"a changed pixel: {code}, {said}")
    victim.unlink()
    code, said = _run("--out", out, "--workers", 1, "--check", "--only", *keys)
    check(code == 1 and victim.name in said, f"a missing file: {code}, {said}")
    code, said = _run("--out", out, "--only", "no-such-key")
    check(code == 2, f"an unknown key ended {code}")


def before_made_again(tmp: Path) -> None:
    """A full run takes away what an earlier one made and no longer makes, and nothing it did not make."""
    fake_neighbours()
    out = tmp / "before"
    out.mkdir()
    (out / "mine.png").write_bytes(b"not a picture of this tool")
    (out / "old.neutral.45.real.png").write_bytes(b"made by an earlier run")
    (out / "index.json").write_text(json.dumps({"pictures": {"old": [{"file": "old.neutral.45.real.png"}]}}),
                                    encoding="utf-8")
    every = makebefore.keys
    makebefore.keys = lambda: {SWORD: every()[SWORD]}  # a full run, of one key
    try:
        code, said = _run("--out", out, "--workers", 1)
    finally:
        makebefore.keys = every
    check(code == 0, f"makebefore ended {code}: {said}")
    check((out / "mine.png").is_file(), "a file of somebody else's was removed")
    check(not (out / "old.neutral.45.real.png").exists(), "a picture that is no longer made is still there")


# the rules of pictures/before -------------------------------------------------------------------

def before_problems(folder: Path) -> list[str]:
    items = placement()
    index = json.loads((folder / "index.json").read_text(encoding="utf-8"))["pictures"]
    listed = json.loads((folder / "drops.json").read_text(encoding="utf-8"))
    found = []
    total = sum(path.stat().st_size for path in folder.iterdir())
    if total > LIMIT_BYTES:
        found.append(f"size: {total} bytes, at most {LIMIT_BYTES}")
    files = {path.name for path in folder.glob("*.png")}
    named = {entry["file"] for entries in index.values() for entry in entries}
    found += [f"no entry: {name}" for name in sorted(files - named)]
    found += [f"no file: {name}" for name in sorted(named - files)]
    both = [(yaw, size) for yaw in (45, 225) for size in ("real", "enlarged")]
    wanted = {name: both for name in
              [*items, *(f"set.{s}" for s in SETS), "player", *(f"villager.{v}" for v in VILLAGERS),
               *(f"enemy.{enemy}.{gait}" for enemy, gait in GAITS)]}
    for facts in items.values():
        stem, scale = facts["drop"]["stem"], facts["drop"]["scale"]
        wanted[f"drop.{stem}"] = [(45, "enlarged"), (225, "enlarged")]
        wanted[f"drop.{stem}.{scale:g}"] = [(45, "real"), (225, "real")]
    for key, pictures in wanted.items():
        have = sorted((e["yaw"], e["size"]) for e in index.get(key, []) if e["look"] == "neutral")
        if have != sorted(pictures):
            found.append(f"key: {key} has {have}")
    found += [f"key: {key} is not wanted" for key in sorted(set(index) - set(wanted))]
    if listed != {name: facts["drop"] for name, facts in items.items()}:
        found.append("drops.json: not what the game's catalogue says")
    return found


def _made_up(folder: Path) -> None:
    items = placement()
    folder.mkdir()
    index = {}

    def add(key, yaw, size):
        name = f"{key}.neutral.{yaw}.{size}.png"
        Image.new("RGBA", (2, 2)).save(folder / name)
        index.setdefault(key, []).append({"file": name, "look": "neutral", "yaw": yaw, "size": size})

    for yaw in (45, 225):
        for key in [*items, *(f"set.{s}" for s in SETS), "player", *(f"villager.{v}" for v in VILLAGERS),
                    *(f"enemy.{enemy}.{gait}" for enemy, gait in GAITS)]:
            add(key, yaw, "real")
            add(key, yaw, "enlarged")
        for stem in sorted({facts["drop"]["stem"] for facts in items.values()}):
            add(f"drop.{stem}", yaw, "enlarged")
        for stem, scale in sorted({(f["drop"]["stem"], f["drop"]["scale"]) for f in items.values()}):
            add(f"drop.{stem}.{scale:g}", yaw, "real")
    (folder / "index.json").write_text(json.dumps({"pictures": index}), encoding="utf-8")
    drops_of = {name: facts["drop"] for name, facts in items.items()}
    (folder / "drops.json").write_text(json.dumps(drops_of), encoding="utf-8")


def before_rules(tmp: Path) -> None:
    good = tmp / "good"
    _made_up(good)
    check(before_problems(good) == [], f"a good folder: {before_problems(good)[:3]}")
    one = f"{SWORD}.neutral.45.real.png"

    def large(folder):
        (folder / one).write_bytes(bytes(LIMIT_BYTES))

    def extra(folder):
        shutil.copy(folder / one, folder / "stray.png")

    def lost(folder):
        (folder / one).unlink()

    def unlisted_key(folder):
        index = json.loads((folder / "index.json").read_text(encoding="utf-8"))
        for entry in index["pictures"].pop("set.iron"):
            (folder / entry["file"]).unlink()
        (folder / "index.json").write_text(json.dumps(index), encoding="utf-8")

    def wrong_drop(folder):
        listed = json.loads((folder / "drops.json").read_text(encoding="utf-8"))
        listed[SWORD]["scale"] = 2.0
        (folder / "drops.json").write_text(json.dumps(listed), encoding="utf-8")

    for breaking, said in ((large, "size:"), (extra, "no entry:"), (lost, "no file:"), (unlisted_key, "key:"),
                           (wrong_drop, "drops.json:")):
        folder = tmp / breaking.__name__
        shutil.copytree(good, folder)
        breaking(folder)
        found = before_problems(folder)
        check(found and all(line.startswith(said) for line in found), f"{breaking.__name__}: {found[:3]}")


def before_kept(tmp: Path) -> None:
    """The committed pictures, once they are there."""
    folder = PICTURES / "before"
    if folder.is_dir():
        for line in before_problems(folder)[:10]:
            check(False, line)


def sheets(tmp: Path) -> None:
    dump = tmp / "dump"
    dump.mkdir()
    for path in SHAPES.glob("*.txt"):
        shutil.copy(path, dump / f"{path.stem}.obj")
    check(len(list(dump.iterdir())) == 20, f"{len(list(dump.iterdir()))} shapes")
    # the weapons alone: the armour's colours are held by `readers`, and all fifty models take half a minute
    for script, more in (("modelsheet.py", ["weapons"]), ("shapesheet.py", [])):
        out = tmp / f"{script}.png"
        done = subprocess.run([sys.executable, str(TOOLS / "tests" / script), str(dump), str(out), *more],
                              capture_output=True, text=True, timeout=90, cwd=tmp)
        check(done.returncode == 0 and out.is_file(), f"{script}: {done.returncode} {done.stderr[-300:]}")


CASES = (readers, known_and_sets, stand_ins, stand_in_in_the_hand, reads_through_the_caller, old_rigid, drops,
         before_made, before_made_again, before_rules, before_kept, sheets)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="nothing more than without it")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    arguments = parser.parse_args()
    cases = [case for case in CASES if fnmatch.fnmatch(case.__name__, arguments.only or "*")]
    if not cases:
        print(f"no case matches {arguments.only!r}")
        return 2
    problems = 0
    with ProcessPoolExecutor(min(4, len(cases))) as pool:
        for case, found in zip(cases, pool.map(_outcome, cases)):
            for message in found[:10]:
                line = " ".join(message.split())[:300]
                print(f"FAIL {case.__name__}: {line}")
            problems += len(found)
    print(f"picture old: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


def _outcome(case) -> list[str]:
    failures.clear()
    try:
        with tempfile.TemporaryDirectory() as tmp:
            case(Path(tmp))
    except Exception as error:  # noqa: BLE001 - any exception is a problem of its case
        failures.append(f"{type(error).__name__}: {error}")
    return list(failures)


if __name__ == "__main__":
    sys.exit(main())
