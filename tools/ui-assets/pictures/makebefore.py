"""Makes pictures/before/: how items, drops, the player, the villagers and the enemies' gaits looked at 1fbfac0d.

Run by hand, from the repository's root:

    python tools/ui-assets/pictures/makebefore.py            writes pictures/before/
    python tools/ui-assets/pictures/makebefore.py --check    compares it with what would be made now; writes nothing

    --out DIR         another folder in place of pictures/before/
    --only KEY ...    these keys alone (patterns); the entries of the other keys stay as they are
    --workers N       processes

Exit: 0 done, or nothing differs; 1 --check found a difference; 2 wrong use.

The art of that commit is still in the tree: the old part models, rigid figures and drops have not changed since, so no
old checkout is needed. All pictures are in the light `neutral`, from 18 m, at yaw 45 and 225, cut to the figure, with
alpha 0 around it. index.json lists for each key its files, and for each file its frames: `x` and `width` of the frame
in the file, `origin` the pixel of the model's (0,0,0) measured from the top left corner of the file, and `ground` in world
units. drops.json names the model and scale of each id's old drop.

Keys: a visual id (alone), set.<name> and player (the old figure), villager.<name>, enemy.<name>.<gait> (12 frames),
drop.<stem>.<scale> (real size) and drop.<stem> (enlarged). A gait is named as clip_format.json names it.
"""
import argparse
import json
import os
import re
import sys
import tempfile
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit  # noqa: E402
from pictures import assets, draw, oldmodels, partmodels, standins  # noqa: E402

COMMIT = "1fbfac0d"
COMMAND = "python tools/ui-assets/pictures/makebefore.py"
BEFORE = TOOLS / "pictures" / "before"
LOOK, YAWS = "neutral", (45, 225)
VILLAGERS = ("vendor", "smith", "warden")
ENEMIES = ("wolf", "hound", "skeleton")
FRAMES = 12
TALL, LONG, STEP = 900, 450, 5  # px of an enlarged figure and drop; the steps of its colours
WORLD_HEIGHT = 1.2  # of the player's figure


def read(path: str) -> bytes:
    return (assets.REPO / path).read_bytes()


def _gaits() -> list[tuple[str, str, str, float]]:
    """(enemy, gait, clip in its file, metres a second) of the gaits whose clip the enemy's file has: the skeleton never had its run."""
    table = kit.contract("clip_format")["enemies"]
    found = []
    for enemy in ENEMIES:
        data = read(f"dream/animations/{table[enemy]['file']}")
        clips = json.loads(data[20:20 + int.from_bytes(data[12:16], "little")])["animations"]
        names = {clip.get("name") for clip in clips}
        found += [(enemy, gait, facts["clip"], facts["speed"]) for gait, facts in table[enemy]["gaits"].items()
                  if facts["clip"] in names]
    return found


def keys() -> dict[str, tuple]:
    """key -> (what is drawn, its name, the sizes)."""
    both = ("real", "enlarged")
    names = partmodels.known(read)
    found = {name: ("item", name, both) for name in names}
    found |= {f"set.{name}": ("set", name, both) for name in partmodels.sets(read)}
    found["player"] = ("player", "", both)
    found |= {f"villager.{name}": ("villager", name, both) for name in VILLAGERS}
    # the key names the gait: a file name cannot hold the `|` of the wolf's clips
    found |= {f"enemy.{enemy}.{gait}": ("enemy", (enemy, clip, speed), both)
              for enemy, gait, clip, speed in _gaits()}
    for name in names:
        _, scale, stem = oldmodels.drop(read, name)
        found[f"drop.{stem}"] = ("drop", name, ("enlarged",))  # 450 px whatever the scale
        found[f"drop.{stem}.{scale:g}"] = ("drop", name, ("real",))
    return found


def _matches(key: str, pattern: str) -> bool:
    """`*` any text, `?` one letter; everything else is itself."""
    return re.fullmatch(re.escape(pattern).replace(r"\*", ".*").replace(r"\?", "."), key) is not None


def _figure_height(parts) -> float:
    return float(np.ptp(np.concatenate([part.positions[:, 1] for part in parts])))


def _subject(kind: str, name) -> tuple[list, float]:
    """The frames (parts, ground in world units) of what is drawn, and its rig_height for the camera."""
    still = np.zeros(3)
    if kind == "item":
        rig = kit.load_rig()
        item = standins.item(read, name)
        posed = assets.pose(rig, [item], None, 0.0)
        return [(assets.figure(assets.Sources(), rig, [item], posed, body=False), still)], rig.height
    if kind == "drop":
        return [(oldmodels.drop(read, name)[0], still)], WORLD_HEIGHT
    if kind == "enemy":
        from pictures import actors

        enemy, clip, speed = name
        frames, rig_height = actors.enemy_frames(assets.Sources(), enemy, clip, FRAMES, speed)
        scale = WORLD_HEIGHT / rig_height
        return [(parts, np.asarray(ground) * scale) for parts, ground in frames], rig_height
    path = f"dream/animations/npcs/villager-{name}.glb" if kind == "villager" else oldmodels.PLAYER
    body = oldmodels.rigid(read, path)
    gear = [] if kind != "set" else oldmodels.worn(read, list(partmodels.sets(read)[name].values()))
    # the game scales the figure to its height, and what it wears with it
    return [(body + gear, still)], _figure_height(body)


def _zoom(frames, camera, rig_height: float, yaw: float, size: str, kind: str) -> float:
    """1 at the real size; enlarged, one zoom for all frames: the tallest 900 px, or a drop's longest side 450."""
    if size == "real":
        return 1.0
    extents = [np.ptp(draw.project(np.concatenate([part.positions for part in parts]), camera, rig_height, yaw), axis=0)
               for parts, _ in frames]
    if kind == "drop":
        return float(LONG / np.max(extents))
    return float(TALL / max(extent[1] for extent in extents))


def _picture(frames, camera, rig_height: float, yaw: float, zoom: float, coarse: bool):
    """The frames side by side on one ground line, and what the index says of each."""
    cuts = [draw.cut(parts, camera, rig_height, LOOK, yaw, zoom) for parts, _ in frames]
    line = max(cut.origin[1] for cut in cuts)
    tops = [int(round(line - cut.origin[1])) for cut in cuts]
    height = max(top + cut.image.shape[0] for top, cut in zip(tops, cuts))
    image = np.zeros((height, sum(cut.image.shape[1] for cut in cuts), 4), np.uint8)
    listed, x = [], 0
    for top, cut, (_, ground) in zip(tops, cuts, frames):
        tall, wide = cut.image.shape[:2]
        image[top:top + tall, x:x + wide] = cut.image
        listed.append({"x": x, "width": wide,
                       "origin": [round(float(cut.origin[0]) + x, 2), round(float(cut.origin[1]) + top, 2)],
                       "ground": [round(float(v), 5) + 0.0 for v in ground]})
        x += wide
    if coarse:  # the kept pictures have to stay small; no colour moves by more than 2
        image[..., :3] = (image[..., :3].astype(int) + STEP // 2) // STEP * STEP
    image[image[..., 3] == 0] = 0
    return image, listed


def make(job: tuple) -> tuple[str, list]:
    """Draws the pictures of one key into a folder; (key, its entries)."""
    key, kind, name, sizes, folder = job
    camera = json.loads(read("tools/ui-assets/pictures/camera.json"))
    frames, rig_height = _subject(kind, name)
    entries = []
    for yaw in YAWS:
        for size in sizes:
            zoom = _zoom(frames, camera, rig_height, yaw, size, kind)
            image, listed = _picture(frames, camera, rig_height, yaw, zoom, size == "enlarged")
            file = f"{key}.{LOOK}.{yaw}.{size}.png"
            Image.fromarray(image).save(Path(folder) / file, format="PNG", optimize=True)
            entries.append({"file": file, "look": LOOK, "yaw": yaw, "size": size, "zoom": round(zoom, 5),
                            "frames": listed})
    return key, entries


def _json(path: Path, value: dict) -> None:
    """One line for each entry of the inner table, so a change shows which moved; no indenting, for the size."""
    def line(item) -> str:
        return f"{json.dumps(item[0])}:{json.dumps(item[1], sort_keys=True, separators=(',', ':'))}"

    def table(found: dict) -> str:
        return "{\n" + ",\n".join(map(line, sorted(found.items()))) + "\n}"

    inner = [f"{json.dumps(name)}:{table(v) if name == 'pictures' else json.dumps(v)}" for name, v in value.items()]
    text = "{" + ",\n".join(inner) + "}" if "pictures" in value else table(value)
    path.write_text(text + "\n", encoding="utf-8", newline="\n")


def _generate(folder: Path, chosen: dict, workers: int) -> dict:
    jobs = [(key, *what, str(folder)) for key, what in chosen.items()]
    if workers == 1:
        return dict(map(make, jobs))
    with ProcessPoolExecutor(workers) as pool:
        return dict(pool.map(make, jobs))


def _drops() -> dict:
    return {name: {"stem": stem, "scale": scale}
            for name in partmodels.known(read) for _, scale, stem in [oldmodels.drop(read, name)]}


def _kept(folder: Path) -> dict:
    path = folder / "index.json"
    return json.loads(path.read_text(encoding="utf-8"))["pictures"] if path.is_file() else {}


def _differences(folder: Path, fresh: Path, made: dict, everything: bool) -> list[str]:
    kept = _kept(folder)
    found = []
    for key, entries in made.items():
        if kept.get(key) != json.loads(json.dumps(entries)):
            found.append(f"index.json: {key}: " + ", ".join(entry["file"] for entry in entries))
        for entry in entries:
            path = folder / entry["file"]
            if not path.is_file():
                found.append(f"{entry['file']}: missing")
            elif not np.array_equal(np.array(Image.open(path)), np.array(Image.open(fresh / entry["file"]))):
                found.append(f"{entry['file']}: other pixels")
    drops = folder / "drops.json"
    if not drops.is_file() or json.loads(drops.read_text(encoding="utf-8")) != _drops():
        found.append("drops.json: differs")
    if everything:
        found += [f"index.json: {key}: no longer made" for key in sorted(set(kept) - set(made))]
        wanted = {entry["file"] for entries in made.values() for entry in entries}
        found += [f"{path.name}: not wanted" for path in sorted(folder.glob("*.png")) if path.name not in wanted]
    return found


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(prog="makebefore", description=__doc__.splitlines()[0], allow_abbrev=False)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--out", type=Path, default=BEFORE)
    parser.add_argument("--only", nargs="+", metavar="KEY")
    parser.add_argument("--workers", type=int, default=min(8, os.cpu_count() or 1))
    try:
        options = parser.parse_args(argv)
    except SystemExit as stop:
        return int(stop.code or 0)

    every = keys()
    chosen = every
    if options.only:
        unmatched = [pattern for pattern in options.only if not any(_matches(key, pattern) for key in every)]
        if unmatched:
            print(f"makebefore: no key matches {', '.join(unmatched)}", file=sys.stderr)
            return 2
        chosen = {key: what for key, what in every.items()
                  if any(_matches(key, pattern) for pattern in options.only)}
    if options.workers < 1:
        print("makebefore: --workers: at least 1", file=sys.stderr)
        return 2

    with tempfile.TemporaryDirectory() as temporary:
        fresh = Path(temporary)
        made = _generate(fresh, chosen, min(options.workers, len(chosen)))
        if options.check:
            found = _differences(options.out, fresh, made, everything=not options.only)
            for line in found:
                print(f"makebefore: {line}")
            print(f"makebefore: {len(made)} keys, {len(found)} differences")
            return 1 if found else 0

        options.out.mkdir(parents=True, exist_ok=True)
        kept = _kept(options.out)
        if not options.only:  # what an earlier run listed and this one does not make; nothing else is ours to remove
            for entries in kept.values():
                for entry in entries:
                    (options.out / Path(entry["file"]).name).unlink(missing_ok=True)
            kept = {}
        for entries in made.values():
            for entry in entries:
                (options.out / entry["file"]).write_bytes((fresh / entry["file"]).read_bytes())
        _json(options.out / "index.json", {"commit": COMMIT, "command": COMMAND, "pictures": kept | made})
        _json(options.out / "drops.json", _drops())
    total = sum(path.stat().st_size for path in options.out.iterdir())
    print(f"makebefore: {len(made)} keys in {options.out}, {total} bytes in all")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
