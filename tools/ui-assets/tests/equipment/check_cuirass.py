"""The plain plate cuirass: its plates, shirt and sleeves keep the body bands, stay closed, and cover what they hide.

Usage: python check_cuirass.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib.util
import math
import sys
import types
from pathlib import Path
from typing import NamedTuple

import numpy as np

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit

import equipment

GATE = "quick"


class Band(NamedTuple):
    inner: float
    outer: float


def neighbour(name: str, fake: types.ModuleType) -> None:
    """Puts `fake` in the place of a module of the family only while that module does not exist."""
    full = f"equipment.{name}"
    if importlib.util.find_spec(full) is None:
        sys.modules[full] = fake
        setattr(equipment, name, fake)


item = types.ModuleType("equipment._item")
item.steps = lambda n, density: max(2, round(n * density))
neighbour("_item", item)
bands = types.ModuleType("equipment._bands")
for _name, _value in (("BODY_COLLAR", (.008, .036)), ("BODY_CHEST", (.008, .075)), ("BODY_BACK", (.008, .070)),
                      ("BODY_WAIST", (.020, .120)), ("BODY_SKIRT", (.042, .130)), ("BODY_SLEEVE", (.008, .022)),
                      ("BODY_ARM_PLATE", (.024, .034)), ("PAULDRON", (.024, .120))):
    setattr(bands, _name, Band(*_value))
bands.BODY_KEEL, bands.PAULDRON_INNER, bands.TOLERANCE, bands.LAYER_GAP = .095, .070, .002, .004
neighbour("_bands", bands)

from equipment import _bands, _plate

ASSET = "worn.body.plate-cuirass"
SIDES = ("l", "r")
UNDER = ("under.shirt", "under.sleeve-l", "under.sleeve-r")
PLATES = ("main.breast", "main.back", "main.belt", "main.fauld-1", "main.fauld-2", "main.fauld-3",
          *(f"main.{part}-{side}" for part in ("cap", "lame-1", "lame-2", "upperarm") for side in SIDES))
HIDEABLE = ("chest", "belly", *(f"{part}-{side}" for part in ("shoulder", "upper-arm", "elbow", "forearm-upper")
                                for side in SIDES))
FACE_PARTS = ("inner", "edge0", "edge1", "side0", "side1")
TODAY_DROP = .4198 * 1.05          # across today's chest drop at the size the game gives the cuirass, world units
PX = 80.                           # pixels a unit of the fit pictures: twice the real size
ABOVE = 50                         # degrees the game's camera looks down
SHOWING = .002                     # share of the figure's pixels: the goal for show-through
CROSSING = .0015                   # the same for an inner layer in front of an outer one, standing and walking
BENT = .025                        # and its ceiling at the ends of the bends, where rigid plates turn against the mail
NEAR = .05                         # a surface further behind another than this is another place, not the same overlap

failures: list[str] = []


def expect(condition: bool, message: str) -> None:
    if not condition:
        failures.append(message)


def plate_of(chart_name: str) -> str:
    head, _, tail = chart_name.rpartition(".")
    return head if tail in FACE_PARTS else chart_name


_made: dict = {}


def charts(density: float = 1.0):
    if density not in _made:
        _made[density] = list(_plate.cuirass(density))
    expect(bool(_made[density]), f"no charts at density {density}")
    return _made[density]


_built: dict = {}


def built(density: float = 1.0):
    """(mesh, texels) at `density`, in the atlas of the full item."""
    if density not in _built:
        place = kit.layout(charts(1.0), _plate.CUIRASS["texture"])
        _built[density] = kit.build_mesh(charts(density), place)
    return _built[density]


# facts ---------------------------------------------------------------------------------------

def facts() -> None:
    found = _plate.CUIRASS
    for key, value in (("slot", "Body"), ("set", "plate"), ("tier", "Rare"), ("held", None)):
        expect(key in found and found[key] == value, f"CUIRASS[{key!r}] is {found.get(key)!r}, not {value!r}")
    expect(found.get("texture") in (256, 512), f"CUIRASS['texture'] is {found.get('texture')!r}")
    expect(set(found.get("icon", {})) == {"yaw", "pitch", "roll", "omit"}, f"CUIRASS['icon'] is {found.get('icon')!r}")
    expect(isinstance(found.get("colours"), dict), "CUIRASS['colours'] is no dict")
    hides = found.get("hides", [])
    expect(set(hides) <= set(HIDEABLE) and len(set(hides)) == len(hides), f"hides {hides} is more than a body item may")
    expect({"chest", "belly"} <= set(hides), f"hides {hides} lacks the trunk under the shirt")
    for name in hides:
        if name[-2:] in ("-l", "-r"):
            expect({f"{name[:-2]}-l", f"{name[:-2]}-r"} <= set(hides), f"hides {name} on one side only")


# parts ---------------------------------------------------------------------------------------

def parts() -> None:
    found = charts()
    names = [chart.name for chart in found]
    expect(len(names) == len(set(names)), "two charts with one name")
    plates = {plate_of(name) for name in names}
    expect(plates == set(UNDER) | set(PLATES),
           f"missing {sorted(set(UNDER) | set(PLATES) - plates)}, unknown {sorted(plates - set(UNDER) - set(PLATES))}")
    expect(2 <= len(plates) <= 24, f"{len(plates)} plates, the manifest takes 2 to 24")
    for density in (.5, .35):
        expect({chart.name for chart in charts(density)} == set(names), f"other charts at density {density}")


def triangles() -> None:
    mesh = built()[0]
    print(f"triangles: {len(mesh.faces)} (300 to 4500), vertices {len(mesh.positions)}")
    expect(300 <= len(mesh.faces) <= 4500, f"{len(mesh.faces)} triangles")
    expect(len(mesh.positions) <= 40000, f"{len(mesh.positions)} vertices")


def closed() -> None:
    """Every plate, shirt and sleeves: each edge has two triangles of opposite direction, the volume is positive."""
    mesh = built()[0]
    _, joined = np.unique(mesh.positions.round(5), axis=0, return_inverse=True)
    joined = joined.reshape(-1)
    spans: dict = {}
    for name, first, end in mesh.parts:
        spans.setdefault(plate_of(name), []).append(np.arange(first, end))
    for plate, span in spans.items():
        ids = np.concatenate(span)
        faces = joined[mesh.faces[ids]]
        faces = faces[(faces != np.roll(faces, 1, axis=1)).all(1)]
        edges = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
        both, count = np.unique(edges, axis=0, return_counts=True)
        back = {tuple(edge) for edge in both[:, ::-1].tolist()}
        unpaired = sum(tuple(edge) not in back for edge in both.tolist())
        expect(not (count > 1).any() and not unpaired,
               f"{plate}: {unpaired} open edges, {(count > 1).sum()} edges used twice")
        a, b, c = (mesh.positions[mesh.faces[ids][:, i]] for i in range(3))
        volume = np.einsum("ij,ij->", a - a.mean(0), np.cross(b - a.mean(0), c - a.mean(0))) / 6
        expect(volume > 0, f"{plate}: volume {volume:.6f}, its faces look inwards")
        area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
        expect((area > 1e-10).all(), f"{plate}: {(area <= 1e-10).sum()} triangles without area")


def covered_by(plate: str) -> list[str]:
    """The body parts a soft piece covers. The arm is not under the shirt, though it lies close by the armpit."""
    return ["torso", "neck"] if plate == "under.shirt" else base_of(plate)


def binding() -> None:
    rig, form = kit.load_rig(), kit.load_body_form()
    for chart in charts():
        ids, share = chart.weights.joints, chart.weights.weights
        expect(ids.shape == share.shape and ids.shape[1] == 4, f"{chart.name}: weights of shape {ids.shape}")
        expect(np.allclose(share.sum(1), 1, atol=1e-6), f"{chart.name}: weights that do not sum to 1")
        if chart.name.startswith("under."):
            # from the whole body a point by the armpit takes the arm's weights, and a raised arm drags the shirt off
            names = covered_by(plate_of(chart.name))
            some = kit.BodyForm(form.version, form.rig, {name: form.parts[name] for name in names})
            body = kit.body_weights(some, chart.points.reshape(-1, 3))
            same = ids.shape == body.joints.shape and np.array_equal(ids, body.joints) and np.allclose(
                share, body.weights, atol=1e-6)
            expect(same, f"{chart.name}: not the weights of the body it covers, at its points")
        else:
            expect(len(ids) == 1, f"{chart.name}: a hard plate takes one row of weights")
            used = {rig.joints[j] for j in ids[share > 0]}
            expect(len(used) == 1 or (len(used) == 2 and bool(used & set(rig.helpers))),
                   f"{chart.name}: rides {sorted(used)}")


# bands ---------------------------------------------------------------------------------------

def base_of(plate: str) -> list[str]:
    """The body parts a plate sits on: the distance of the bands is measured from these."""
    side = plate[-1] if plate[-2:] in ("-l", "-r") else None
    if plate == "under.shirt":
        return ["torso", "neck", "thigh-l", "thigh-r"]
    if side is None:
        return ["torso", "thigh-l", "thigh-r"] if "fauld" in plate else ["torso", "neck"]
    return [f"shoulder-{side}", f"upperarm-{side}", f"forearm-{side}"]


def limits(plate: str, places: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The smallest and largest distance each place of a plate may have."""
    count, y = len(places), places[:, 1]
    if plate.startswith("under.sleeve"):
        band = _bands.BODY_SLEEVE
    elif plate.startswith(("main.cap", "main.lame", "main.upperarm")):
        band = _bands.PAULDRON
    else:
        low = np.where(y < 1.30, _bands.BODY_SKIRT.inner, np.where(y < 1.50, _bands.BODY_WAIST.inner,
                                                                   _bands.BODY_CHEST.inner))
        high = np.where(y < 1.30, _bands.BODY_SKIRT.outer, np.where(y < 1.50, _bands.BODY_WAIST.outer,
                                                                    _bands.BODY_CHEST.outer))
        if plate == "main.back":
            high = np.minimum(high, _bands.BODY_BACK.outer)
        if plate == "under.shirt":
            high = np.where(y > 2.08, _bands.BODY_COLLAR.outer, high)
        return low, high
    low, high = np.full(count, band.inner), np.full(count, band.outer)
    shoulder_x = .275
    if plate.startswith(("main.cap", "main.lame")):
        high = np.where(np.abs(places[:, 0]) <= .72 * shoulder_x, _bands.PAULDRON_INNER, high)
    return low, high


def clearance() -> None:
    form = kit.load_body_form()
    grouped: dict = {}
    for chart in charts():
        rows, cols = chart.points.shape[:2]
        points = chart.points.reshape(-1, 3)
        ids = np.arange(rows * cols).reshape(rows, cols)
        a, b, c, d = (x.ravel() for x in (ids[:-1, :-1], ids[:-1, 1:], ids[1:, 1:], ids[1:, :-1]))
        middles = np.concatenate([points[np.stack(t, 1)].mean(1) for t in ((a, b, c), (a, c, d))])
        grouped.setdefault(plate_of(chart.name), []).extend([points, middles])
    for plate, places in grouped.items():
        places = np.concatenate(places)
        found = kit.body_field(form, base_of(plate))(places)
        low, high = limits(plate, places)
        under, over = (low - found).max(), (found - high).max()
        print(f"clearance {plate}: {found.min():.4f} to {found.max():.4f}")
        expect(under <= _bands.TOLERANCE, f"{plate}: {under:.4f} inside its band")
        expect(over <= _bands.TOLERANCE, f"{plate}: {over:.4f} outside its band")
        if plate.startswith(("main.cap", "main.lame")):
            expect(np.abs(places[:, 0]).min() >= .60 * .275 - _bands.TOLERANCE, f"{plate}: comes too far in")


def extent() -> None:
    """The soft layer runs from the collar to .10 below the hip and to t = .45 of the forearm."""
    rig = kit.load_rig()
    points = {}
    for chart in charts():
        points.setdefault(plate_of(chart.name), []).append(chart.points.reshape(-1, 3))
    points = {name: np.concatenate(found) for name, found in points.items()}
    shirt = points.get("under.shirt")
    if shirt is None:
        return expect(False, "no shirt")
    expect(shirt[:, 1].min() <= 1.205, f"the shirt ends at y {shirt[:, 1].min():.3f}, not .10 below the hip")
    expect(2.10 <= shirt[:, 1].max() <= 2.19, f"the collar ends at y {shirt[:, 1].max():.3f}")
    for side in SIDES:
        sleeve = points.get(f"under.sleeve-{side}")
        if sleeve is None:
            expect(False, f"no sleeve-{side}")
            continue
        elbow = rig.rest[rig.joints.index(f"forearm-{side}"), :3, 3]
        wrist = rig.rest[rig.joints.index(f"hand-{side}"), :3, 3]
        along = (sleeve - elbow) @ (wrist - elbow) / ((wrist - elbow) @ (wrist - elbow))
        expect(.445 <= along.max() <= .56, f"sleeve-{side} ends at t {along.max():.3f} of the forearm")


# poses and pictures --------------------------------------------------------------------------

def quat(flex: float, side: float, twist: float) -> list[float]:
    """The swing by the rotation vector (flex, 0, side), applied after the twist about Y."""
    angle = math.radians(math.hypot(flex, side))
    per = math.sin(angle / 2) / angle if angle else 0.0
    x, z, w = math.radians(flex) * per, math.radians(side) * per, math.cos(angle / 2)
    ty, tw = math.sin(math.radians(twist) / 2), math.cos(math.radians(twist) / 2)
    return [x * tw - z * ty, w * ty, z * tw + x * ty, w * tw]


def turns(angles: dict) -> dict:
    """Both sides posed alike: the right one negates side and twist."""
    joints, out = kit.load_rig().joints, {}
    for base, (flex, side, twist) in angles.items():
        if base in joints:
            out[base] = quat(flex, side, twist)
        else:
            out[f"{base}-l"], out[f"{base}-r"] = quat(flex, side, twist), quat(flex, -side, -twist)
    return out


def poses() -> list[tuple[str, dict]]:
    """Rest, every end of `jointRange` of the joints that move the trunk and arms, and the deep bends together."""
    ranges = kit.contract("clip_format")["jointRange"]
    found = [("rest", {})]
    for joint in ("pelvis", "spine1", "spine2", "neck", "clavicle", "upperarm", "forearm", "hand", "thigh"):
        for at, part in enumerate(("flex", "side", "twist")):
            for end, word in enumerate(("low", "high")):
                angle = ranges[joint][part][end]
                if angle:
                    angles = [0, 0, 0]
                    angles[at] = angle
                    found.append((f"{joint}-{part}-{word}", {joint: tuple(angles)}))
    for bend in (45, 90, 115):
        found.append((f"bend-{bend}", {"forearm": (-bend, 0, 0), "shin": (bend, 0, 0)}))
    found += [
        ("stride", {"forearm": (-82, 0, 0), "shin": (62, 0, 0), "thigh": (-35, 0, 0), "upperarm": (-30, 0, 0)}),
        ("deep", {"forearm": (-105, 0, 0), "shin": (95, 0, 0), "thigh": (-90, 15, 0), "spine1": (20, 0, 0),
                  "spine2": (20, 0, 0)}),
        ("arms-raised", {"upperarm": (-150, 0, 0), "clavicle": (0, 40, 0), "forearm": (-45, 0, 0)}),
    ]
    return [(name, turns(angles)) for name, angles in found]


# Joint rotations (x, y, z, w) of the shipped clips for standing and walking forward, sampled evenly over each
CLIP_POSES = {
    "stand-0": (
        "pelvis:.01,-.078,-.022,.997 spine1:-.002,.055,.016,.998 spine2:-.003,.067,.019,.998 "
        "neck:.007,-.014,-.01,1 upperarm-l:-.037,-.111,-.012,.993 forearm-l:-.123,-.028,.003,.992 "
        "hand-l:-.067,-.02,-.001,.998 thigh-l:-.155,.131,.061,.977 upperarm-r:-.005,.088,.006,.996 "
        "forearm-r:-.089,.022,-.002,.996 hand-r:-.05,.016,-0,.999 thigh-r:-.091,-.064,.021,.994"),
    "stand-1": (
        "pelvis:.011,-.078,-.026,.997 spine1:-.009,.052,.018,.998 spine2:-.01,.063,.022,.998 "
        "neck:.01,-.021,-.01,1 clavicle-l:0,0,.021,1 upperarm-l:-.035,-.111,0,.993 "
        "forearm-l:-.142,-.031,.004,.989 hand-l:-.067,-.02,-.003,.998 thigh-l:-.15,.131,.07,.977 "
        "clavicle-r:0,0,-.021,1 upperarm-r:-.004,.088,-.006,.996 forearm-r:-.108,.025,-.003,.994 "
        "hand-r:-.05,.016,.001,.999 thigh-r:-.082,-.063,.03,.994"),
    "walk-0": (
        "pelvis:.01,-.061,.028,.998 spine1:.012,.067,-.024,.997 spine2:.003,.063,-.021,.998 "
        "neck:-.004,-.031,.007,.999 clavicle-l:-0,.034,-.004,.999 upperarm-l:.194,.01,-.011,.981 "
        "forearm-l:-.069,-.019,.001,.997 hand-l:-.025,-.01,.001,1 thigh-l:-.234,.118,-.045,.964 "
        "clavicle-r:0,.034,.004,.999 upperarm-r:-.115,.106,.013,.988 forearm-r:-.163,.035,-.006,.986 "
        "hand-r:-.075,.021,.004,.997 thigh-r:-.059,0,.004,.998"),
    "walk-1": (
        "pelvis:.01,-.038,.039,.998 spine1:.005,.044,-.034,.998 spine2:-.007,.048,-.036,.998 "
        "neck:-.002,-.024,.011,1 clavicle-l:-0,.029,-.013,1 upperarm-l:.17,0,-.012,.985 "
        "forearm-l:-.047,-.015,.001,.999 hand-l:.013,-.002,.001,1 thigh-l:-.211,.099,-.071,.97 "
        "clavicle-r:0,.029,.013,1 upperarm-r:-.09,.098,.015,.991 forearm-r:-.184,.038,-.007,.982 "
        "hand-r:-.112,.029,.005,.993 thigh-r:-.04,-.031,-.036,.998"),
    "walk-2": (
        "pelvis:.024,.007,.027,.999 spine1:-.005,-.005,-.024,1 spine2:0,.006,-.03,1 neck:-.009,-.003,.008,1 "
        "clavicle-l:0,.007,.004,1 upperarm-l:.07,-.039,-.016,.997 forearm-l:-.066,-.018,.001,.998 "
        "hand-l:.014,-.002,0,1 thigh-l:-.112,.042,-.079,.99 clavicle-r:-0,.007,-.004,1 "
        "upperarm-r:.011,.061,.017,.998 forearm-r:-.166,.035,-.006,.985 hand-r:-.113,.029,.004,.993 "
        "thigh-r:-.086,-.08,-.043,.992"),
    "walk-3": (
        "pelvis:.024,.048,-0,.999 spine1:.001,-.051,0,.999 spine2:.01,-.04,-.006,.999 neck:-.011,.02,.001,1 "
        "clavicle-l:-0,-.02,.013,1 upperarm-l:-.048,-.083,-.016,.995 forearm-l:-.114,-.026,.003,.993 "
        "hand-l:-.022,-.011,-.001,1 thigh-l:-.04,0,-.05,.998 clavicle-r:0,-.02,-.013,1 "
        "upperarm-r:.129,.016,.014,.991 forearm-r:-.118,.027,-.003,.993 hand-r:-.077,.021,.001,.997 "
        "thigh-r:-.288,-.103,.006,.952"),
    "walk-4": (
        "pelvis:.01,.061,-.028,.998 spine1:.012,-.067,.024,.997 spine2:.003,-.063,.021,.998 "
        "neck:-.004,.031,-.007,.999 clavicle-l:0,-.034,-.004,.999 upperarm-l:-.115,-.106,-.013,.988 "
        "forearm-l:-.163,-.035,.006,.986 hand-l:-.075,-.021,-.004,.997 thigh-l:-.059,-0,-.004,.998 "
        "clavicle-r:-0,-.034,.004,.999 upperarm-r:.194,-.01,.011,.981 forearm-r:-.069,.019,-.001,.997 "
        "hand-r:-.025,.01,-.001,1 thigh-r:-.234,-.118,.045,.964"),
    "walk-5": (
        "pelvis:.01,.038,-.039,.998 spine1:.005,-.044,.034,.998 spine2:-.007,-.048,.036,.998 "
        "neck:-.002,.024,-.011,1 clavicle-l:0,-.029,-.013,1 upperarm-l:-.09,-.098,-.015,.991 "
        "forearm-l:-.184,-.038,.007,.982 hand-l:-.112,-.029,-.005,.993 thigh-l:-.04,.031,.036,.998 "
        "clavicle-r:-0,-.029,.013,1 upperarm-r:.17,-0,.012,.985 forearm-r:-.047,.015,-.001,.999 "
        "hand-r:.013,.002,-.001,1 thigh-r:-.211,-.099,.071,.97"),
    "walk-6": (
        "pelvis:.024,-.007,-.027,.999 spine1:-.005,.005,.024,1 spine2:0,-.006,.03,1 neck:-.009,.003,-.008,1 "
        "clavicle-l:-0,-.007,.004,1 upperarm-l:.011,-.061,-.017,.998 forearm-l:-.166,-.035,.006,.985 "
        "hand-l:-.113,-.029,-.004,.993 thigh-l:-.086,.08,.043,.992 clavicle-r:0,-.007,-.004,1 "
        "upperarm-r:.07,.039,.016,.997 forearm-r:-.066,.018,-.001,.998 hand-r:.014,.002,-0,1 "
        "thigh-r:-.112,-.042,.079,.99"),
    "walk-7": (
        "pelvis:.024,-.048,0,.999 spine1:.001,.051,-0,.999 spine2:.01,.04,.006,.999 neck:-.011,-.02,-.001,1 "
        "clavicle-l:0,.02,.013,1 upperarm-l:.129,-.016,-.014,.991 forearm-l:-.118,-.027,.003,.993 "
        "hand-l:-.077,-.021,-.001,.997 thigh-l:-.288,.103,-.006,.952 clavicle-r:-0,.02,-.013,1 "
        "upperarm-r:-.048,.083,.016,.995 forearm-r:-.114,.026,-.003,.993 hand-r:-.022,.011,.001,1 "
        "thigh-r:-.04,-0,.05,.998"),
}


def clip_poses() -> list[tuple[str, dict]]:
    """What the game shows: standing and walking."""
    return [(name, {joint: [float(v) for v in turn.split(",")]
                    for joint, turn in (entry.split(":") for entry in row.split())})
            for name, row in CLIP_POSES.items()]


def views():
    """(name, the rows of the camera: right, up, towards the eye)."""
    for pitch, step in ((50, 45), (0, 90)):
        for yaw in range(0, 360, step):
            p, a = math.radians(pitch), math.radians(yaw)
            toward = np.array((math.sin(a) * math.cos(p), math.sin(p), math.cos(a) * math.cos(p)))
            right = np.array((math.cos(a), 0, -math.sin(a)))
            yield f"yaw {yaw} pitch {pitch}", np.stack([right, np.cross(toward, right), toward])


def picture(positions: np.ndarray, faces: np.ndarray, camera: np.ndarray, frame):
    """Face number and depth per pixel; smaller depth is nearer."""
    low, width, height = frame
    view = np.eye(4)
    view[:3, :3] = camera * np.array((PX, -PX, -1))[:, None]
    view[:3, 3] = (-low[0] * PX, low[1] * PX, 0)
    triangle, _, depth = kit.raster(positions, faces, view, width, height)
    return triangle, depth


def frame_of(positions: np.ndarray, camera: np.ndarray):
    seen = positions @ camera.T
    low = np.array((seen[:, 0].min() - .02, seen[:, 1].max() + .02))
    return low, int((np.ptp(seen[:, 0]) + .04) * PX) + 1, int((np.ptp(seen[:, 1]) + .04) * PX) + 1


def regions_of(mesh) -> np.ndarray:
    """For each face of the body form its region of HIDEABLE, or -1: the borders of equipment's figure, as planes."""
    rig = kit.load_rig()

    def at(name):
        return rig.rest[rig.joints.index(name), :3, 3]

    def unit(vector):
        return vector / np.linalg.norm(vector)

    middles = mesh.positions[mesh.faces].mean(1)
    found = np.full(len(mesh.faces), -1)
    number = {name: i for i, name in enumerate(HIDEABLE)}
    for part, first, end in mesh.parts:
        ids, at_y = np.arange(first, end), middles[first:end, 1]
        if part in ("torso", "neck"):
            found[ids[(at_y >= 1.42) & (at_y < 1.66)]] = number["belly"]
            found[ids[(at_y >= 1.66) & (at_y < 2.08)]] = number["chest"]
            continue
        kind, _, side = part.rpartition("-")
        if kind not in ("shoulder", "upperarm", "forearm"):
            continue
        shoulder, elbow, wrist = (at(f"{j}-{side}") for j in ("upperarm", "forearm", "hand"))
        points = middles[ids]
        upper = (points - shoulder) @ unit(elbow - shoulder)
        past = (points - elbow) @ unit(unit(elbow - shoulder) + unit(wrist - elbow))
        fore = (points - elbow) @ (wrist - elbow) / ((wrist - elbow) @ (wrist - elbow))
        for i, u, p, f in zip(ids, upper, past, fore):
            if p > .09:
                name = "forearm-upper" if f < .38 else None
            elif p >= -.09:
                name = "elbow"
            else:
                name = "upper-arm" if u > .16 else "shoulder"
            if name:
                found[i] = number[f"{name}-{side}"]
    return found


def group_of(plate: str) -> str:
    """The stack a plate lies in: an arm's ("l" or "r") or the trunk's ("")."""
    return plate[-1] if plate[-2:] in ("-l", "-r") else ""


_posed = None


def posed():
    """For every pose: the worst share of each region seen from any view, and the worst crossing seen from above.

    A crossing is the outer face of a lower layer seen in front of the outer face of a higher one it lies under. Inner
    faces seen into the collar are the inside of a garment, and an arm in front of the hip is not the hip's layer.
    """
    global _posed
    if _posed is not None:
        return _posed
    rig, form = kit.load_rig(), kit.load_body_form()
    body, mesh = kit.body_mesh(form), built()[0]
    of_body = regions_of(body)
    layers = {chart.name: (0 if chart.name.startswith("under.") else chart.layer + 1) for chart in charts()}
    layer, group = np.zeros(len(mesh.faces), int), np.zeros(len(mesh.faces), "U1")
    outer, shirt = np.zeros(len(mesh.faces), bool), np.zeros(len(mesh.faces), bool)
    for name, first, end in mesh.parts:
        layer[first:end], group[first:end] = layers[name], group_of(plate_of(name))
        outer[first:end], shirt[first:end] = name == plate_of(name), plate_of(name) == "under.shirt"
    seen = {name: (0.0, "") for name in HIDEABLE}
    crossing = {}
    for pose_name, pose_turns in poses() + clip_poses():
        joints = kit.pose(rig, pose_turns)
        bare, worn = kit.skin(rig, body, joints)[0], kit.skin(rig, mesh, joints)[0]
        a, b, c = (worn[mesh.faces[:, i]] for i in range(3))
        outward = np.cross(b - a, c - a)
        positions = np.concatenate([bare, worn])
        faces = np.concatenate([body.faces, mesh.faces + len(bare)])
        crossing[pose_name] = (0.0, "")
        for view_name, camera in views():
            frame = frame_of(positions, camera)
            triangle, depth = picture(positions, faces, camera, frame)
            figure = max(1, int((triangle >= 0).sum()))
            front = triangle[(triangle >= 0) & (triangle < len(body.faces))]
            counts = np.bincount(of_body[front][of_body[front] >= 0], minlength=len(HIDEABLE))
            for number, name in enumerate(HIDEABLE):
                share = counts[number] / figure
                if share > seen[name][0]:
                    seen[name] = (share, f"{pose_name}, {view_name}")
            if not view_name.endswith(f"pitch {ABOVE}"):
                continue
            face = np.where(triangle >= len(body.faces), triangle - len(body.faces), -1)
            top = np.maximum(face, 0)
            lying = (face >= 0) & outer[top]
            crossed = np.zeros(face.shape, bool)
            facing = outward @ camera[2] > 0
            for level in np.unique(layer)[1:]:
                over = np.flatnonzero(facing & outer & (layer == level))
                if not len(over):
                    continue
                hit, behind = picture(worn, mesh.faces[over], camera, frame)
                high = over[np.maximum(hit, 0)]
                under = lying & (hit >= 0) & (layer[top] < level) & (shirt[top] | (group[top] == group[high]))
                with np.errstate(invalid="ignore"):
                    further = behind - depth
                    crossed |= under & (further > _bands.LAYER_GAP) & (further < NEAR)
            share = crossed.sum() / figure
            if share > crossing[pose_name][0]:
                crossing[pose_name] = (share, view_name)
    _posed = seen, crossing
    return _posed


def hides() -> None:
    """A region that is listed is covered in every pose; one that is left out is shown uncovered by a pose."""
    seen = posed()[0]
    listed = _plate.CUIRASS.get("hides", [])
    for name, (share, where) in seen.items():
        print(f"hides {name}: {'listed' if name in listed else 'left out'}, seen {share:.4%} ({where or 'never'})")
        if name in listed:
            expect(share <= SHOWING, f"{name} is hidden but seen {share:.4%} in {where}")
        else:
            expect(share > SHOWING, f"{name} is left out of hides, but no pose uncovers it")


def layers_keep_apart() -> None:
    """Nothing crosses in what the game shows; at the ends of the bends crossing stays under its ceiling."""
    found = posed()[1]
    calm = {"rest", *CLIP_POSES}
    for name, (share, view) in sorted(found.items(), key=lambda entry: -entry[1][0]):
        limit = CROSSING if name in calm else BENT
        print(f"crossing {name}: {share:.4%} ({view or 'never'}), limit {limit:.2%}")
        expect(share <= limit, f"layers cross on {share:.4%} of the figure in {name}, {view}")


# paint and drop ------------------------------------------------------------------------------

def paint() -> None:
    mesh, texels = built()
    painter = kit.Painter(texels, ASSET)
    _plate.cuirass_paint(painter)
    textures = painter.textures()
    base = textures["base"][..., :3].reshape(-1, 3)[texels.xy[:, 1] * texels.size + texels.xy[:, 0]] / 255
    high = np.percentile(base, 99.9, axis=0)
    print(f"paint: base colour up to {high.round(3).tolist()}, mean {base.mean():.3f}")
    expect((high <= .42).all(), f"base colour up to {high}")
    expect(base.mean() >= .03, f"mean base colour {base.mean():.3f}")


def drop() -> None:
    mesh = built(.5)[0]
    before = mesh.positions.copy()
    laid = _plate.cuirass_down(mesh)
    expect(np.array_equal(before, mesh.positions), "cuirass_down changes its argument")
    expect(laid.weights is None, "a drop has no weights")
    size = np.ptp(laid.positions, axis=0)
    radius = np.hypot(laid.positions[:, 0], laid.positions[:, 2]).max()
    print(f"drop: {len(laid.faces)} triangles, size {size.round(3).tolist()}, radius {radius:.3f}")
    expect(abs(laid.positions[:, 1].min()) <= 1e-6, f"lies at y {laid.positions[:, 1].min():.6f}")
    expect(300 <= len(laid.faces) <= 1200, f"{len(laid.faces)} triangles")
    expect(abs(max(size[0], size[2]) / TODAY_DROP - 1) <= .15, f"longest side {max(size[0], size[2]):.3f}")
    expect(size[1] <= min(size[0], size[2]) and size[1] <= .45, f"stands {size[1]:.3f} high, not on its back")
    expect(radius <= .7, f"radius {radius:.3f}")
    expect(laid.faces.max() < len(laid.positions) == len(np.unique(laid.faces)), "points that no face uses")
    expect(len(laid.normals) == len(laid.uvs) == len(laid.positions), "one normal and place a point")


CASES = (facts, parts, triangles, closed, binding, clearance, extent, hides, layers_keep_apart, paint, drop)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", default="*")
    arguments = parser.parse_args()
    ran = [case for case in CASES if fnmatch.fnmatch(case.__name__, arguments.only)]
    for case in ran:
        before = len(failures)
        try:
            case()
        except Exception as error:  # a case that cannot run is a failed one, and the others still run
            failures.append(f"{type(error).__name__}: {error}")
        failures[before:] = [f"{case.__name__}: {message}" for message in failures[before:]]
    for message in failures:
        print("FAIL", message)
    print(f"cuirass: {len(ran)} cases, {len(failures)} problems")
    return 1 if failures or not ran else 0


if __name__ == "__main__":
    sys.exit(main())
