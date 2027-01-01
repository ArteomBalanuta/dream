"""The picture tool keeps picture_tool.md for `item` and `clip`: options, names, sizes, camera, label and exit codes.

Everything is drawn from made-up files in a temporary folder that stands for dream/, with the body form as the body.
A neighbour that is missing (the pose functions of ClipPlayer, the functions of ActorLook) is replaced by a small
fake; where it exists, the real one is used.

Usage: python check_pictures.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import hashlib
import json
import math
import os
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image

GATE = "quick"

TOOLS = Path(__file__).resolve().parents[2]
CHILD_SECONDS = 90

sys.path.insert(0, str(TOOLS))

import artkit  # noqa: E402
from contracts import artkit as kit  # noqa: E402

SWORD, CUIRASS, SHIELD, BOW = "held.weapon.sword", "worn.body.plate-cuirass", "held.shield.kite", "held.weapon.bow"
LANTERN, UNBUILT = "held.gear.lantern", "held.tool.builder"
LOOKS = ("neutral", "day", "night", "torch")
STEEL, GOLD, CLOTH = (78, 82, 90), (92, 62, 20), (40, 100, 40)

# The action table of a tree that ships none: the kinds the made-up items are held by.
ACTIONS = {"schema": "dream.actions/1", "kinds": {
    "one-hand-blade": {"carry": "one-hand", "hold": "hold-one-hand", "swings": []},
    "bow": {"carry": "bow", "hold": "hold-bow", "holdFull": "hold-bow-one", "hand": "left", "swings": []},
    "shield": {"carry": "one-hand", "hold": "hold-shield", "swings": []},
    "light": {"carry": "one-hand", "hold": "hold-light", "holdHanging": "hold-lantern", "swings": []}}}

# The command under test, run the way its own __main__ runs it, after the fakes are in place. The workers of a pool
# import this file again, so they get the same fakes.
DRIVER = '''
import importlib.util
import json
import os
import sys
import types
from pathlib import Path

sys.path.insert(0, os.environ["CHECK_TOOLS"])

import numpy as np

import artkit.store
import enginelook
from contracts import actor_look
from contracts import artkit as kit

GAME = Path(os.environ["CHECK_GAME"])
artkit.store._GAME = GAME


def log(name, record):
    with open(GAME / f"{name}.{os.getpid()}.log", "a", encoding="utf-8") as out:
        out.write(json.dumps(record) + "\\n")


def fake(owner, name, value):
    if not hasattr(owner, name):
        setattr(owner, name, value)


def tint(tier):
    if tier is None:
        return actor_look.NEUTRAL
    row = kit.contract("actor_asset")["tints"][tier]
    return actor_look.Tint(tuple(row["primary"]), tuple(row["accent"]))


def tinted(albedo, trim, colours):
    primary, accent = np.array(colours.primary), np.array(colours.accent)
    mixed = primary + (accent - primary) * np.asarray(trim)[:, None]
    return np.minimum(albedo * mixed, kit.contract("actor_asset")["albedoCeiling"])


def lights():
    def light(name, level):
        return actor_look.Light(name, 1.0, (level,) * 3, (level / 2,) * 3, 1.0, 0.1, (0.0, 1.0, 0.0), (level,) * 3,
                                (0.0, 1.0, 0.0), (0.0,) * 3, ())
    return {name: light(name, level) for name, level in
            (("neutral", .9), ("day", .8), ("night", .3), ("torch", .6), ("brazier", .5))}


def shade(surface, view, light, *, tint=actor_look.NEUTRAL, flash=0.0, rim=(0, 0, 0), sun_visibility=1.0):
    up = np.maximum(surface.normal @ np.array(light.sun_direction), 0.0)
    level = np.array(light.ambient_sky) * .5 + up[:, None] * np.array(light.sun_colour) * .75
    return np.clip(enginelook.tinted(surface.albedo, surface.trim, tint) * level, 0.0, 1.0)


fake(enginelook, "tint", tint)
fake(enginelook, "tinted", tinted)
fake(enginelook, "lights", lights)
fake(enginelook, "ground", lambda light, albedo=(.20, .19, .15): tuple(c * light.ambient_sky[0] for c in albedo))
fake(enginelook, "shade", shade)

if importlib.util.find_spec("clips.play") is None:
    def shipped_clip(name):
        return artkit.read_clip(kit.shipped(f"animations/clips/human/{name}.glb"))

    def clip_names():
        return sorted(path.stem for path in (GAME / "animations/clips/human").glob("*.glb"))

    def pose_at(clip, seconds, *, upper=None, upper_seconds=0.0, main_hand=None, off_hand=None, second_hand=None):
        if clip not in clip_names():
            raise ValueError(f"unknown clip {clip!r}")
        kinds = (None, "bow", "lantern", "light", "one-hand-blade", "shield")
        if main_hand not in kinds or off_hand not in kinds:
            raise ValueError(f"unknown kind {main_hand!r} or {off_hand!r}")
        data = shipped_clip(clip)
        key = int(np.abs(data.times - seconds % max(float(data.times[-1]), 1e-9)).argmin())
        joints = kit.pose(kit.load_rig(), {joint: turns[key] for joint, turns in data.rotations.items()},
                          pelvis=data.pelvis[key])
        from contracts.clip_player import PoseSample

        return PoseSample(joints, np.zeros(3), main_hand == "bow" and off_hand is None)

    player = types.ModuleType("clips.play")
    player.clip_names, player.pose_at = clip_names, pose_at
    sys.modules["clips.play"] = player
else:
    # the real player knows the clips that have a module; here the made-up game's files are the clips
    from clips import _family

    _family.assets = lambda: sorted(path.stem for path in (GAME / "animations/clips/human").glob("*.glb"))

import clips_play_seam

# what the tool asks of its neighbours
player = clips_play_seam.load()
posed = player.pose_at


def pose_at(clip, seconds, **how):
    log("pose", {"clip": clip, "seconds": seconds, **how})
    return posed(clip, seconds, **how)


player.pose_at = pose_at

if os.environ.get("CHECK_UNLIT"):
    enginelook.shade = lambda surface, view, light, *, tint=actor_look.NEUTRAL, **_: enginelook.tinted(
        surface.albedo, surface.trim, tint)
shaded = enginelook.shade


def shade_logged(surface, view, light, **how):
    colours = how.get("tint", actor_look.NEUTRAL)
    length = np.linalg.norm(view, axis=1)
    log("shade", {"light": light.name, "primary": list(colours.primary), "accent": list(colours.accent),
                  "points": len(surface.albedo), "unitView": bool(np.allclose(length, 1.0)),
                  "unitNormal": bool(np.allclose(np.linalg.norm(surface.normal, axis=1), 1.0))})
    return shaded(surface, view, light, **how)


enginelook.shade = shade_logged

if __name__ == "__main__":
    from pictures import cli

    sys.exit(cli.main(sys.argv[1:]))
'''

# A real clips.play is found by its name, which a file in tests/toolkit may not write as an import.
SEAM = '''
import importlib


def load():
    return importlib.import_module("clips.play")
'''

failures: list[str] = []
full = False


def expect(condition: bool, message: str) -> None:
    if not condition:
        failures.append(message)


# made-up files --------------------------------------------------------------------------------


def box(low, high):
    """Positions, normals, uvs and faces of a box with flat sides, seen from outside. Each side spans the texture."""
    low, high = np.array(low, float), np.array(high, float)
    positions, normals, uvs, faces = [], [], [], []
    for axis in range(3):
        for side in (0, 1):
            a, b = (axis + 1) % 3, (axis + 2) % 3
            corners = []
            for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                point = np.empty(3)
                point[axis] = (low, high)[side][axis]
                point[a], point[b] = (high if u else low)[a], (high if v else low)[b]
                corners.append(point)
                uvs.append((u, v))
            order = (0, 1, 2, 0, 2, 3) if side else (0, 2, 1, 0, 3, 2)
            first = len(positions)
            positions += corners
            normals += [np.eye(3)[axis] * (1 if side else -1)] * 4
            faces += [[first + order[i] for i in triple] for triple in ((0, 1, 2), (3, 4, 5))]
    return np.array(positions), np.array(normals), np.array(uvs, float), np.array(faces, dtype=np.int64)


def plain(colour, size=16):
    out = np.full((size, size, 4), 255, np.uint8)
    out[:, :, :3] = colour
    return out


def surface(trim_of_left=0, size=16):
    """Open, rough, no metal; the left half of the texture has the trim share given."""
    out = np.zeros((size, size, 4), np.uint8)
    out[:, :, 0], out[:, :, 1] = 255, 160
    out[:, : size // 2, 3] = trim_of_left
    return out


def bound(rig, joint, count):
    joints = np.zeros((count, 4), np.int64)
    joints[:, 0] = rig.joints.index(joint)
    weights = np.zeros((count, 4))
    weights[:, 0] = 1
    return kit.Weights(joints, weights)


def item_glb(rig, name, low, high, colour, *, joint=None, trim=0):
    positions, normals, uvs, faces = box(low, high)
    weights = None if joint is None else bound(rig, joint, len(positions))
    mesh = kit.Mesh(positions, normals, uvs, faces, weights, ((name, 0, len(faces)),))
    textures = {"base": plain(colour), "surface": surface(trim)}
    return kit.item_glb(kit.Asset(name, mesh, textures), rig, "held" if joint is None else "worn")


def manifest(name, slot, *, tier="Common", hides=(), grip=None, kind=None, second=None):
    out = {"schema": "dream.equipment/1", "id": name, "slot": slot, "set": None, "tier": tier, "hides": list(hides)}
    if grip:
        out["held"] = {"grip": grip, "kind": kind, "secondHand": second}
    return out


def body_glb(rig):
    """The body form itself, so the figure has the game's size; `chest` is a region of its own."""
    mesh = kit.body_mesh(kit.load_body_form())
    middle = mesh.positions[mesh.faces].mean(axis=1)
    chest = (middle[:, 1] > 1.65) & (middle[:, 1] < 2.0) & (np.abs(middle[:, 0]) < .22)
    mesh = kit.Mesh(mesh.positions, mesh.normals, np.zeros((len(mesh.positions), 2)), mesh.faces, mesh.weights,
                    mesh.parts)
    asset = kit.Asset("human", mesh, {"base": plain(CLOTH), "surface": surface()})
    return kit.body_glb(asset, rig, {"chest": np.nonzero(chest)[0], "hips": np.nonzero(~chest)[0]})


def turn_x(degrees):
    half = math.radians(degrees) / 2
    return (math.sin(half), 0.0, 0.0, math.cos(half))


def clip_glb(rig, name, meta, degrees, seconds=1.0):
    """A clip that swings the left thigh and the right upper arm; `degrees` at its keys."""
    times = np.linspace(0, seconds, len(degrees))
    rotations = {"thigh-l": np.array([turn_x(-d) for d in degrees]),
                 "upperarm-r": np.array([turn_x(-d) for d in degrees])}
    return kit.clip_glb(kit.ClipData(name, times, rotations, np.zeros((len(times), 3)), meta), rig)


def make_game(folder: Path) -> None:
    rig = kit.load_rig()
    game = folder / "game"
    equipment, clips = game / "animations/equipment", game / "animations/clips/human"
    for place in (equipment, clips, game / "animations/players"):
        place.mkdir(parents=True)
    (game / "animations/players/human.glb").write_bytes(body_glb(rig))
    shipped = TOOLS.parents[1] / "dream/animations/actions.json"
    actions = shipped.read_bytes() if shipped.is_file() else json.dumps(ACTIONS).encode("utf-8")
    (game / "animations/actions.json").write_bytes(actions)
    items = {
        SWORD: (item_glb(rig, SWORD, (-.03, 0, -.03), (.03, 1.0, .03), STEEL, trim=255),
                manifest(SWORD, "MainHand", tier="Uncommon", grip="Hand", kind="one-hand-blade")),
        BOW: (item_glb(rig, BOW, (-.03, -.5, -.03), (.03, .5, .03), GOLD),
              manifest(BOW, "MainHand", grip="Hand", kind="bow", second=[0, .2, 0])),
        LANTERN: (item_glb(rig, LANTERN, (-.1, -.3, -.1), (.1, -.05, .1), GOLD),
                  manifest(LANTERN, "MainHand", grip="Hanging", kind="light")),
        SHIELD: (item_glb(rig, SHIELD, (-.3, -.4, -.04), (.3, .4, .04), GOLD),
                 manifest(SHIELD, "OffHand", grip="Shield", kind="shield")),
        CUIRASS: (item_glb(rig, CUIRASS, (-.05, 1.75, .2), (.05, 1.85, .25), STEEL, joint="spine2"),
                  manifest(CUIRASS, "Body", tier="Rare", hides=["chest"])),
    }
    for name, (glb, facts) in items.items():
        (equipment / f"{name}.glb").write_bytes(glb)
        (equipment / f"{name}.json").write_text(json.dumps(facts), encoding="utf-8")
    loop = {"version": 1, "kind": "loop", "layer": "body"}
    (clips / "idle.glb").write_bytes(clip_glb(rig, "idle", loop, [0, 0, 0, 0, 0]))
    (clips / "forward-walk.glb").write_bytes(clip_glb(rig, "forward-walk", loop, [0, 35, 0, -20, 0], seconds=.8))
    swing = {"version": 1, "kind": "once", "layer": "upper", "strike": .25}
    (clips / "attack-made-up.glb").write_bytes(clip_glb(rig, "attack-made-up", swing, [0, 60, 20, 0, 0]))
    (folder / "driver.py").write_text(DRIVER, encoding="utf-8")
    (folder / "clips_play_seam.py").write_text(SEAM, encoding="utf-8")


# running --------------------------------------------------------------------------------------


def run(tmp: Path, *arguments: str, out: str | None = "out", workers: int | None = 1, unlit: bool = False):
    """(exit code, what was printed, the folder of the pictures), with the made-up files and the fakes."""
    command = [sys.executable, str(tmp / "driver.py"), *arguments]
    target = None if out is None else tmp / out
    if target is not None:
        command += ["--out", str(target)]
    if workers is not None:
        command += ["--workers", str(workers)]
    environment = dict(os.environ, CHECK_TOOLS=str(TOOLS), CHECK_GAME=str(tmp / "game"), PYTHONDONTWRITEBYTECODE="1")
    if unlit:
        environment["CHECK_UNLIT"] = "1"
    done = subprocess.run(command, capture_output=True, text=True, errors="replace", timeout=CHILD_SECONDS,
                          env=environment, cwd=tmp)
    return done.returncode, done.stdout + done.stderr, target


def made(tmp: Path, *arguments: str, **how):
    """A run that must succeed: (pictures.json, folder)."""
    code, output, folder = run(tmp, *arguments, **how)
    assert code == 0, f"{' '.join(arguments)} exits {code}: {output[-600:]}"
    return json.loads((folder / "pictures.json").read_text(encoding="utf-8")), folder


def records(tmp: Path, name: str) -> list[dict]:
    found = []
    for path in sorted((tmp / "game").glob(f"{name}.*.log")):
        found += [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines()]
        path.unlink()
    return found


def pixels(path: Path) -> np.ndarray:
    with Image.open(path) as image:
        return np.array(image.convert("RGB"))


def figure_pixels(folder: Path, picture: dict) -> np.ndarray:
    """The figure's box cut out of its picture."""
    box_ = picture["figure"]
    image = pixels(folder / picture["file"])
    return image[box_["y"]:box_["y"] + box_["height"], box_["x"]:box_["x"] + box_["width"]]


def count(image: np.ndarray, colour) -> int:
    return int((np.abs(image.astype(int) - np.array(colour)) <= 1).all(axis=2).sum())


def one(tmp: Path, *arguments: str, out: str, **how):
    """One picture at one look and yaw: (its entry, its pixels, folder)."""
    how_many = list(arguments)
    for option, value in (("--look", "neutral"), ("--yaw", "45"), ("--size", "real")):
        if option not in how_many:
            how_many += [option, value]
    listed, folder = made(tmp, *how_many, out=out, **how)
    assert len(listed["pictures"]) == 1, f"{arguments}: {len(listed['pictures'])} pictures, not one"
    picture = listed["pictures"][0]
    return picture, pixels(folder / picture["file"]), folder


# cases ----------------------------------------------------------------------------------------


def wrong_use(tmp: Path) -> None:
    """Exit 2, each with a reason; commands and options of later work say so."""
    later = [["set", "plate"], ["strip", "clip", "idle"], ["strip", "transition", "idle", "forward-walk"],
             ["compare", "player"], ["enemy", "wolf", "--clip", "idle"], ["strip", "enemy", "wolf", "idle"],
             ["villager", "smith"], ["drop", SWORD], ["item", SWORD, "--wear", CUIRASS],
             ["item", SWORD, "--with", CUIRASS], ["clip", "idle", "--at", "0", "--wear", CUIRASS],
             ["item", SWORD, "--allow-missing"], ["clip", "idle", "--at", "0", "--with=" + SWORD]]
    bad = [[], ["itme", SWORD], ["item"], ["clip"], ["clip", "idle"], ["clip", "idle", "--at", "0", "--strike"],
           ["clip", "idle", "--at", "0", "--phase", ".5"], ["clip", "idle", "--phase", "1.5"],
           ["clip", "idle", "--at", "-1"], ["clip", "idle", "--at", "nan"], ["item", SWORD, "--at", "1"],
           ["item", SWORD, "--distance", "9"], ["item", SWORD, "--distance", "23"], ["item", SWORD, "--size", "big"],
           ["item", SWORD, "--look", "dusk"], ["item", SWORD, "--yaw", "inf"], ["item", SWORD, "--workers", "0"],
           ["clip", "idle", "--at", "0", "--alone"], ["clip", "idle", "--at", "0", "--clip", "idle"],
           ["item", SWORD, "--frames", "3"]]

    def real(arguments):
        done = subprocess.run([sys.executable, str(TOOLS / "pictures"), *arguments], capture_output=True, text=True,
                              errors="replace", timeout=CHILD_SECONDS, cwd=tmp,
                              env=dict(os.environ, PYTHONDONTWRITEBYTECODE="1"))
        return arguments, done.returncode, done.stdout + done.stderr

    with ThreadPoolExecutor(8) as threads:
        for arguments, code, output in threads.map(real, later + bad):
            expect(code == 2 and output.strip() != "", f"{arguments}: exit {code}, not 2 with a reason: {output[-200:]}")
            expect("Traceback" not in output, f"{arguments}: a traceback")
            if arguments in later:
                expect("not there yet" in output, f"{arguments}: does not say it is not there yet: {output[-200:]}")
            if arguments[:1] == ["itme"]:
                expect("item" in output.replace("itme", ""), f"no nearest command: {output[-200:]}")
    expect(not any(tmp.glob("artifacts")), "wrong use made files")


def unknown_names(tmp: Path) -> None:
    for arguments, near in ((["item", "held.weapon.swrod"], SWORD), (["item", SWORD, "../secret"], None),
                            (["clip", "forward-wlak", "--at", "0"], "forward-walk"),
                            (["item", SWORD, "--clip", "idel"], "idle"), (["clip", "idle", "--strike"], "strike")):
        code, output, folder = run(tmp, *arguments)
        expect(code == 2, f"{arguments}: exit {code}: {output[-300:]}")
        expect(near is None or near in output, f"{arguments}: does not name {near}: {output[-300:]}")
        expect(not folder.exists(), f"{arguments}: made files")


def missing_or_broken(tmp: Path) -> None:
    equipment = tmp / "game/animations/equipment"
    sword, facts = (equipment / f"{SWORD}.glb").read_bytes(), (equipment / f"{SWORD}.json").read_text("utf-8")

    def refused(what: str, *arguments: str) -> None:
        code, output, folder = run(tmp, *arguments)
        expect(code == 3 and "Traceback" not in output, f"{what}: exit {code}: {output[-300:]}")
        expect(not (folder.exists() and any(folder.glob("*.png"))), f"{what}: made pictures")

    refused("a known item without a model", "item", UNBUILT)
    refused("one of two items without a model", "item", SWORD, UNBUILT)
    for what, name, text in (("a cut manifest", "json", facts[:20]),
                             ("a manifest of another id", "json", facts.replace(SWORD, BOW)),
                             ("a manifest without tier", "json", facts.replace('"tier"', '"rank"')),
                             ("an unknown region", "json", facts.replace('"hides": []', '"hides": ["tail"]'))):
        (equipment / f"{SWORD}.{name}").write_text(text, encoding="utf-8")
        refused(what, "item", SWORD)
    (equipment / f"{SWORD}.json").write_text(facts.replace("one-hand-blade", "spoon"), encoding="utf-8")
    refused("a held kind the ClipPlayer does not know", "item", SWORD, "--clip", "idle")
    (equipment / f"{SWORD}.json").write_text(facts, encoding="utf-8")
    for what, data in (("a cut model", sword[:100]), ("a worn model for a hand", (equipment / f"{CUIRASS}.glb")
                                                      .read_bytes())):
        (equipment / f"{SWORD}.glb").write_bytes(data)
        refused(what, "item", SWORD)
    (equipment / f"{SWORD}.glb").write_bytes(sword)
    (tmp / "game/animations/players/human.glb").unlink()
    refused("no body", "item", SWORD)
    refused("no body for a clip", "clip", "idle", "--at", "0")


def item_files(tmp: Path) -> None:
    """Names, sizes and pictures.json with the defaults: every look, yaw 45 and 225, both sizes."""
    listed, folder = made(tmp, "item", SWORD, workers=4)
    wanted = {f"{SWORD}.{look}.{yaw}.{size}.png" for look in LOOKS for yaw in (45, 225) for size in
              ("real", "enlarged")}
    found = {path.name for path in folder.glob("*")}
    expect(found == wanted | {"pictures.json"}, f"files: {sorted(found ^ (wanted | {'pictures.json'}))[:6]}")
    expect({p["file"] for p in listed["pictures"]} == wanted, "pictures.json does not list the files")
    expect("item" in listed["command"] and SWORD in listed["command"], f"command: {listed['command']}")
    hashes = {Path(path).name: value for path, value in listed["inputs"].items()}
    for path in (tmp / "game/animations/players/human.glb", tmp / "game/animations/equipment" / f"{SWORD}.glb",
                 tmp / "game/animations/equipment" / f"{SWORD}.json"):
        expect(hashes.get(path.name) == hashlib.sha256(path.read_bytes()).hexdigest(), f"input hash of {path.name}")
    notes = " ".join(listed["notes"]).lower()
    for word in ("shadow", "cloud", "fog", "bloom", "cloth at rest"):
        expect(word in notes, f"notes do not name {word!r}: {notes}")
    for picture in listed["pictures"]:
        image = pixels(folder / picture["file"])
        figure = picture["figure"]
        if picture["size"] == "real":
            expect(image.shape[:2] == (1024, 1440), f"{picture['file']}: {image.shape[1]}x{image.shape[0]}")
        else:
            expect(abs(figure["height"] - 900) <= 2, f"{picture['file']}: the figure is {figure['height']} px high")
            expect(image.shape[0] >= 900 and image.shape[1] >= figure["width"], f"{picture['file']}: cut")
    real = {(p["look"], p["yaw"]): pixels(folder / p["file"]) for p in listed["pictures"] if p["size"] == "real"}
    expect(not np.array_equal(real["neutral", 45], real["night", 45]), "night looks like neutral")
    expect(not np.array_equal(real["neutral", 45], real["neutral", 225]), "the yaw changes nothing")
    calls = records(tmp, "shade")
    expect(bool(calls) and all(c["unitView"] and c["unitNormal"] for c in calls), "views or normals are not unit")
    expect({c["light"] for c in calls} == set(LOOKS), f"lights used: {sorted({c['light'] for c in calls})}")


def projected(points: np.ndarray, yaw: float, distance: float) -> np.ndarray:
    """Pixels at 1440x1024 as the game draws a model point: perspective of 35 degrees from `distance`, pitch 50 and yaw
    45, looking at the eye, 1.2 world units for the rig's height; the matrices of actorbox."""
    rig = json.loads((TOOLS / "contracts/human_rig.json").read_text(encoding="utf-8"))
    scale = 1.2 / rig["height"]
    turn = math.radians(yaw)
    model = np.array([[math.cos(turn), 0, math.sin(turn)], [0, 1, 0], [-math.sin(turn), 0, math.cos(turn)]]) * scale
    world = points @ model.T
    pitch, heading = math.radians(50), math.radians(45)
    focus = np.array([0, rig["cameraFocusHeight"] * scale, 0])
    eye = focus + distance * np.array([math.cos(pitch) * math.cos(heading), math.sin(pitch),
                                       math.cos(pitch) * math.sin(heading)])
    forward = (focus - eye) / np.linalg.norm(focus - eye)
    right = np.cross(forward, (0, 1, 0))
    right /= np.linalg.norm(right)
    up = np.cross(right, forward)
    seen = world - eye
    f = 1 / math.tan(math.radians(35) / 2)
    depth = seen @ forward
    x = seen @ right * f / (1440 / 1024) / depth
    y = seen @ up * f / depth
    return np.stack([(x + 1) * 720, (1 - y) * 512], axis=1)


def the_games_camera(tmp: Path) -> None:
    body = kit.body_mesh(kit.load_body_form()).positions
    for number, (yaw, distance) in enumerate(((45, 18), (225, 18), (100, 10), (45, 22))):
        picture, image, folder = one(tmp, "clip", "idle", "--at", "0", "--yaw", str(yaw), "--distance", str(distance),
                                     out=f"c{number}")
        at = projected(body, yaw, distance)
        low, high = at.min(axis=0), at.max(axis=0)
        got = picture["figure"]
        ends = (got["x"], got["y"], got["x"] + got["width"], got["y"] + got["height"])
        off = max(abs(a - b) for a, b in zip(ends, (*low, *high)))
        expect(off <= 1.0, f"yaw {yaw} at {distance} m: box {ends}, expected {np.round([*low, *high], 1)}")
        if distance == 18 and yaw in (45, 225):  # what the game's camera gives the bare figure, not fitted
            expect(70 <= got["height"] <= 79, f"the bare figure is {got['height']} px high at 18 m")
        ground = image[5, 5]
        inside = figure_pixels(folder, picture)
        expect((np.abs(inside.astype(int) - ground.astype(int)).sum(axis=2) > 8).mean() > .2, "the box holds no figure")


def tints_and_materials(tmp: Path) -> None:
    """Without light, an item's trim and plain parts have the colour of `tinted` for its tier; the body is neutral."""
    contract = json.loads((TOOLS / "contracts/actor_asset.json").read_text(encoding="utf-8"))

    def shown(colour, tier, trim):
        row = contract["tints"][tier]
        mix = row["accent" if trim else "primary"]
        return tuple(round(255 * min(colour[i] / 255 * mix[i], contract["albedoCeiling"])) for i in range(3))

    for name, colour, tier in ((SWORD, STEEL, "Uncommon"), (BOW, GOLD, "Common")):
        picture, _, folder = one(tmp, "item", name, "--alone", "--size", "enlarged", out=f"t-{name}", unlit=True)
        inside = figure_pixels(folder, picture)
        trimmed = (True, False) if name == SWORD else (False,)
        for trim in trimmed:
            expect(count(inside, shown(colour, tier, trim)) > 100,
                   f"{name}: no {'trim' if trim else 'plain'} colour {shown(colour, tier, trim)}")
        expect(count(inside, CLOTH) == 0, f"{name} alone shows the body")
        calls = records(tmp, "shade")
        row = contract["tints"][tier]
        expect([(c["primary"], c["accent"]) for c in calls] == [(row["primary"], row["accent"])],
               f"{name}: tints {calls}")

    one(tmp, "item", SWORD, out="t-both", unlit=True)
    primaries = sorted(tuple(c["accent"]) for c in records(tmp, "shade"))
    expect(primaries == sorted([(1.0, 1.0, 1.0), tuple(contract["tints"]["Uncommon"]["accent"])]),
           f"body neutral and sword Uncommon expected, got {primaries}")


def hidden_regions_and_hands(tmp: Path) -> None:
    def shot(name: str, out: str, *more: str):
        picture, _, folder = one(tmp, "item", name, *more, "--size", "enlarged", out=out, unlit=True)
        return picture, figure_pixels(folder, picture)

    _, with_sword = shot(SWORD, "h-sword")
    _, with_cuirass = shot(CUIRASS, "h-cuirass")
    expect(count(with_cuirass, CLOTH) < count(with_sword, CLOTH) - 500, "the hidden region is still drawn")

    def side(name: str, colour, out: str, *more: str) -> float:
        """Where the item is across the figure's box, 0 left and 1 right; facing the camera."""
        _, inside = shot(name, out, *more)
        columns = np.nonzero((np.abs(inside.astype(int) - np.array(colour)) <= 8).all(axis=2))[1]
        assert len(columns) > 50, f"{name} is not seen"
        return float(columns.mean() / inside.shape[1])

    gold = tuple(round(c) for c in GOLD)
    expect(side(SWORD, (75, 82, 86), "h-right") < .4, "the main hand's item is not on the figure's right")
    expect(side(SHIELD, gold, "h-left") > .6, "the shield is not on the figure's left")
    records(tmp, "pose")
    expect(side(BOW, gold, "h-bow", "--clip", "idle") > .6, "a bow is not in the left hand")
    asked = records(tmp, "pose")
    expect(len(asked) == 1 and asked[0]["main_hand"] == "bow" and asked[0]["off_hand"] is None
           and asked[0]["second_hand"] == [0, .2, 0] and asked[0]["clip"] == "idle" and asked[0]["seconds"] == 0,
           f"pose asked for the bow: {asked}")
    one(tmp, "item", LANTERN, "--clip", "forward-walk", "--at", ".2", out="h-lantern")
    one(tmp, "item", SHIELD, "--clip", "forward-walk", out="h-shield")
    asked = records(tmp, "pose")  # one log file per process, so in no order
    expect(sorted(((a["main_hand"], a["off_hand"], a["seconds"]) for a in asked), key=str)
           == sorted([("lantern", None, .2), (None, "shield", 0.0)], key=str), f"kinds asked: {asked}")


def moments(tmp: Path) -> None:
    def walk(out: str, *moment: str):
        picture, image, folder = one(tmp, "clip", "forward-walk", *moment, out=out)
        return picture, figure_pixels(folder, picture), image

    _, start, whole = walk("m0", "--at", "0")
    _, quarter, _ = walk("m1", "--at", ".2")
    _, phase, _ = walk("m2", "--phase", ".25")
    expect(start.shape != quarter.shape or not np.array_equal(start, quarter), "the moment changes nothing")
    expect(np.array_equal(phase, quarter), "--phase .25 of .8 s is not --at .2")
    strip = whole[-20:]
    expect(len(np.unique(strip.reshape(-1, 3), axis=0)) > 1, "no label strip at the foot of the picture")
    records(tmp, "pose")
    one(tmp, "clip", "attack-made-up", "--strike", out="m3")
    asked = records(tmp, "pose")
    expect(len(asked) == 1 and abs(asked[0]["seconds"] - .25) < 1e-6, f"--strike asks {asked}")


def same_pixels_twice(tmp: Path) -> None:
    """Two runs, from one process and from four, give equal files."""
    arguments = ("item", SWORD, CUIRASS, "--look", "day", "--size", "both")
    first, one_folder = made(tmp, *arguments, out="s1", workers=1)
    second, four_folder = made(tmp, *arguments, out="s4", workers=4)
    names = sorted(p["file"] for p in first["pictures"])
    expect(len(names) == 8 and names == sorted(p["file"] for p in second["pictures"]), f"files: {names}")
    for name in names:
        expect(np.array_equal(pixels(one_folder / name), pixels(four_folder / name)), f"{name} differs")
    expect(first["pictures"] == second["pictures"] and first["inputs"] == second["inputs"], "pictures.json differs")
    expect(not list(four_folder.glob("*tmp*")), "temporary files stay")


CASES = [wrong_use, unknown_names, missing_or_broken, item_files, the_games_camera, tints_and_materials,
         hidden_regions_and_hands, moments, same_pixels_twice]


def main() -> int:
    global full
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="nothing more than without it")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    arguments = parser.parse_args()
    full = arguments.full
    cases = [case for case in CASES if fnmatch.fnmatch(case.__name__, arguments.only or "*")]
    if not cases:
        print(f"no case matches {arguments.only!r}")
        return 2
    problems = 0
    for case in cases:
        failures.clear()
        try:
            with tempfile.TemporaryDirectory() as tmp:
                make_game(Path(tmp))
                case(Path(tmp))
        except Exception as error:  # noqa: BLE001 - any exception is a problem of its case
            failures.append(f"{type(error).__name__}: {error}")
        for message in failures[:10]:
            line = " ".join(message.split())[:300]
            print(f"FAIL {case.__name__}: {line}")
        problems += len(failures)
    print(f"pictures: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
