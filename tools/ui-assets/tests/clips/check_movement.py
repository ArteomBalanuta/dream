"""The clips of movement: that they are shipped as built, say what they are, stand on the ground and move as a body does.

Every measure is also proved on a spoilt clip, so a measure that sees nothing fails here. The changes between the clips
are check_movement_changes.py.
Usage: python check_movement.py [--full] [--only PATTERN]
"""
import argparse
import dataclasses
import fnmatch
import importlib.util
import sys
from pathlib import Path

import numpy as np

GATE = "quick"

ROOT = Path(__file__).resolve().parents[4]
TOOLS = ROOT / "tools" / "ui-assets"
SHIPPED = ROOT / "dream" / "animations" / "clips" / "human"
sys.path.insert(0, str(TOOLS))

from clips import gaitlib, measure  # noqa: E402
from contracts import artkit as kit  # noqa: E402

PACES = {"walk": .64, "run": 1.72, "sprint": 4.0}          # world units/s
SECTORS = {"forward": 0, "left": 90, "back": 180}          # degrees, positive to the left
GAITS = {f"{sector}-{pace}": (direction, speed)
         for sector, direction in SECTORS.items() for pace, speed in PACES.items()}
VARIATIONS = ("idle-shift", "idle-look", "idle-roll")
AIR = ("jump-takeoff", "jump-rise", "jump-fall", "jump-land")
HITS = ("hit-front", "hit-back", "hit-left")
DEATHS = ("die-back", "die-front")
# name -> (kind, layer) of everything that is no gait
OTHERS = {
    "idle": ("loop", "body"), **{name: ("once", "body") for name in VARIATIONS},
    "jump-takeoff": ("once", "body"), "jump-rise": ("hold", "body"), "jump-fall": ("hold", "body"),
    "jump-land": ("once", "body"), "jump-land-run": ("additive", "body"), "start": ("additive", "body"),
    "stop": ("additive", "body"), "turn-left": ("additive", "upper"),
    **{name: ("additive", "upper") for name in HITS}, **{name: ("hold", "body") for name in DEATHS},
}
NAMES = (*GAITS, *OTHERS)
MIRRORS = {**{f"left-{pace}": f"right-{pace}" for pace in PACES}, "turn-left": "turn-right", "hit-left": "hit-right"}

TOTAL_BYTES = 2_500_000
SLIDE_SHARE = .08                   # of the ground speed
DEEPEST = .005                      # rig units below the ground
HIGHEST = .010                      # rig units above it for a planted sole
STILL_SLIDE = .02                   # rig units/s, half a pixel of the screen in a second
CORNER = .45
LEGS_APART = .10                      # rig units between the middle lines of the legs of a gait
HIT_STEP = 12.                      # degrees in a frame
FASTER = 1.05                       # each third of a fall against the one before
PIXEL = .025
FEET = {"left": "l", "right": "r"}


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def family():
    """clips/_family.py, imported as the build imports it."""
    spec = importlib.util.find_spec("clips._family")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def shipped(name):
    path = SHIPPED / f"{name}.glb"
    expect(path.is_file(), f"{path.name} is not shipped")
    return kit.read_clip(path.read_bytes())


def units_per_world():
    rig = kit.contract("human_rig")
    return rig["height"] / rig["worldHeight"]


def sampled(clip):
    return measure.sample(clip, kit.load_rig())


def each(names, faults_of):
    """The faults of every named clip at once, each with the clip's name."""
    faults = []
    for name in names:
        try:
            faults += [f"{name}: {fault}" for fault in faults_of(name, shipped(name))]
        except Exception as error:      # noqa: BLE001 - one clip must not hide the next
            faults.append(f"{name}: {error}")
    expect(not faults, "; ".join(faults))


# what is wrong, as lists: the spoilt copies ask the same functions ----------------------------------

def ground_faults(clip):
    """Of a body clip that stands or walks: sinking, planted soles that float and soles that slide."""
    motion = sampled(clip)
    speed = clip.meta.get("speed", 0) * units_per_world()
    faults = []
    low = measure.depth(motion)
    if not low >= -DEEPEST:
        faults.append(f"sink: a sole is {-low:.4f} under the ground, at most {DEEPEST}")
    contacts = {foot: stances for foot, stances in clip.meta.get("contacts", {f: [[0, 1]] for f in FEET}).items()
                if stances}
    if not contacts:
        return faults
    for foot, height in measure.float_height(motion, contacts).items():
        if not height <= HIGHEST:
            faults.append(f"float: the planted {foot} foot is {height:.4f} above the ground, at most {HIGHEST}")
    slid = measure.slide(measure.turned(motion, clip.meta.get("direction", 0)), speed)
    limit = SLIDE_SHARE * speed if speed else STILL_SLIDE
    if not slid <= limit:
        faults.append(f"slide: a standing sole moves {slid:.4f} units/s, at most {limit:.4f}")
    return faults


def gait_faults(clip):
    """Knee lift, the order in which heel and toe meet and leave the ground, the hips, the shoulders and joints that do
    not run at a constant speed. Backwards the toe reaches back: it lands first and the heel leaves last."""
    motion = sampled(clip)
    backwards = abs(clip.meta["direction"]) > 100
    faults = []

    def ask(what, value):
        if not value >= measure.VISIBLE:
            faults.append(f"{what} is {value:.4f}, at least {measure.VISIBLE}")

    for foot, side in FEET.items():
        ask(f"the lift of the {foot} knee", measure.knee_lift(motion, side))
        if backwards:
            ask(f"the {foot} heel above the toe at landing", measure.toe_first(motion, side))
            ask(f"the {foot} toe above the heel at lift-off", measure.heel_last(motion, side))
        else:
            ask(f"the {foot} toe above the heel at landing", measure.heel_first(motion, side))
            ask(f"the {foot} heel above the toe at lift-off", measure.toe_last(motion, side))
    sideways, height = measure.pelvis_way(motion, clip.meta["direction"])
    ask("the pelvis's way from side to side", sideways)
    ask("the pelvis's way up and down", height)
    ask("the turn of the shoulders against the hips", abs(measure.counter_turn(motion)))
    for joint in ("thigh-l", "thigh-r", "upperarm-l", "upperarm-r"):
        turned = measure.swing(motion, joint)
        if not turned >= 5:
            faults.append(f"{joint} turns {turned:.1f} degrees only")
        corner = measure.sharpest_corner(motion, joint)
        if not corner < CORNER:
            faults.append(f"the speed of {joint} has a corner of {corner:.2f} of its range, under {CORNER}")
    return faults


def leg_faults(clip):
    gap = measure.leg_gap(sampled(clip))
    return [] if gap >= LEGS_APART else [f"legs: they come {gap:.4f} close, at least {LEGS_APART}"]


def jump_faults(clip):
    turned_by, joint = measure.joint_step(clip)
    return [] if turned_by <= HIT_STEP else [f"jump: {joint} turns {turned_by:.1f} degrees in a frame, at most {HIT_STEP}"]


def breath_faults(clip):
    rig = kit.contract("human_rig")
    shares = measure.breath(sampled(clip), rig["height"], rig["worldHeight"])
    return [f"breath: the chest moves {share:.2f} of what {seconds} s ask" for share, seconds in zip(shares, (5, 1))
            if not share >= 1]


def fall_faults(clip, knees):
    """A fall that gathers speed: each third faster than the one before and the hips never up again. With `knees` they
    touch the ground on the way, while the hips drop faster than they began to: in passing."""
    fall = measure.fall(sampled(clip))
    first, middle, last = fall.speeds
    faults = []
    if not (middle > FASTER * first and last > FASTER * middle):
        faults.append(f"speed: the thirds of the fall go {first:.3f}, {middle:.3f}, {last:.3f} units/s")
    if not fall.rise <= PIXEL / 10:
        faults.append(f"rise: the hips go {fall.rise:.4f} up while falling")
    if knees and not fall.knees_down > first:
        faults.append(f"knees: the hips drop at {fall.knees_down:.3f} units/s as a knee meets the ground, over {first:.3f}")
    return faults


# the cases ------------------------------------------------------------------------------------------

def case_shipped():
    missing = [name for name in NAMES if not (SHIPPED / f"{name}.glb").is_file()]
    expect(not missing, f"{len(missing)} clips are not shipped: {', '.join(sorted(missing))}")
    listed = family().assets()
    expect(set(NAMES) <= set(listed), f"no module for {sorted(set(NAMES) - set(listed))}")


def case_built():
    module = family()

    def faults(name, _):
        outputs = module.build(name)
        if [o.path for o in outputs] != [f"animations/clips/human/{name}.glb"]:
            return [f"writes {[o.path for o in outputs]}"]
        return [] if outputs[0].data == (SHIPPED / f"{name}.glb").read_bytes() else ["differs from a fresh build"]

    each(NAMES, faults)


def case_size():
    total = sum(path.stat().st_size for path in SHIPPED.glob("*.glb"))
    expect(total <= TOTAL_BYTES, f"{total} bytes together, at most {TOTAL_BYTES}")


def case_facts():
    def faults(name, clip):                 # read_clip holds every rule of clip_format.json, jointRange too
        wanted = {}
        if name in GAITS:
            direction, speed = GAITS[name]
            wanted = {"kind": "loop", "layer": "body", "speed": speed, "direction": direction}
        else:
            wanted["kind"], wanted["layer"] = OTHERS[name]
        if name in MIRRORS:
            wanted["mirror"] = MIRRORS[name]
        found = [f"{key} is {clip.meta.get(key)!r}, not {value!r}" for key, value in wanted.items()
                 if clip.meta.get(key) != value]
        if name not in MIRRORS and "mirror" in clip.meta:
            found.append(f"is mirrored to {clip.meta['mirror']}")
        contacts = clip.meta.get("contacts", {})
        if name in GAITS and not (set(contacts) == set(FEET) and all(contacts.values())
                                  and contacts["left"][0][0] == 0 and contacts["right"][0][0] == .5):
            found.append(f"the left foot lands at 0 and the right at .5: {contacts}")
        if (name in AIR or name in DEATHS or name == "turn-left") and set(contacts) != set(FEET):
            found.append(f"contacts of both feet: {contacts}")
        if clip.name != name:
            found.append(f"calls its animation {clip.name!r}")
        return found

    each(NAMES, faults)


def case_ground():
    each((*GAITS, "idle", *VARIATIONS, "jump-land"), lambda _, clip: ground_faults(clip))


def case_ground_in_the_air_and_lying():
    def faults(_, clip):
        low = measure.depth(sampled(clip))
        return [] if low >= -DEEPEST else [f"sink: a sole is {-low:.4f} under the ground"]

    each((*(name for name in AIR if name != "jump-land"), *DEATHS), faults)


def case_gait_shape():
    each(GAITS, lambda _, clip: gait_faults(clip))


def case_legs_pass_each_other():
    each(GAITS, lambda _, clip: leg_faults(clip))


def case_hit_jumps():
    each(HITS, lambda _, clip: jump_faults(clip))


def case_idle_breathes():
    each(("idle",), lambda _, clip: breath_faults(clip))


def case_falls():
    each(DEATHS, lambda name, clip: fall_faults(clip, knees=name == "die-front"))


# the spoilt copies ------------------------------------------------------------------------------------

def seen(word, faults):
    expect(any(f.startswith(word) for f in faults), f"a clip that should fail on '{word}' passes: {faults}")


def case_ground_measures_see():
    walk = shipped("forward-walk")
    seen("slide", ground_faults(dataclasses.replace(walk, meta={**walk.meta, "speed": walk.meta["speed"] * 1.3})))
    seen("slide", ground_faults(dataclasses.replace(walk, meta={**walk.meta, "direction": 90})))
    seen("float", ground_faults(dataclasses.replace(walk, pelvis=walk.pelvis + (0, .03, 0))))
    seen("sink", ground_faults(dataclasses.replace(walk, pelvis=walk.pelvis - (0, .03, 0))))


def case_gait_measures_see():
    for name in ("forward-walk", "back-walk"):
        walk = shipped(name)
        still = {joint: np.repeat(turns[:1], len(turns), axis=0) for joint, turns in walk.rotations.items()}
        faults = gait_faults(dataclasses.replace(walk, rotations=still))
        for word in ("the lift", "the turn", "thigh-l turns"):
            seen(word, faults)
    # a foot that lands the wrong end first: the same clip claimed to travel the other way
    walk = shipped("forward-walk")
    seen("the left heel above", gait_faults(dataclasses.replace(walk, meta={**walk.meta, "direction": 180})))


def case_leg_measure_sees():
    walk = shipped("forward-walk")
    turns = {**walk.rotations}
    for side, roll in (("l", -20.), ("r", 20.)):       # both thighs turned in, across each other
        turns[f"thigh-{side}"] = gaitlib.mul(gaitlib.qz(roll), turns[f"thigh-{side}"])
    seen("legs", leg_faults(dataclasses.replace(walk, rotations=turns)))


def case_jump_measure_sees():
    hit = shipped("hit-front")
    turns = hit.rotations["head"].copy()
    turns[len(turns) // 2] = gaitlib.mul(turns[len(turns) // 2], gaitlib.qx(30.))
    seen("jump", jump_faults(dataclasses.replace(hit, rotations={**hit.rotations, "head": turns})))


def case_breath_measure_sees():
    idle = shipped("idle")
    rest = {joint: np.repeat(turns[:1], len(turns), axis=0) for joint, turns in idle.rotations.items()}
    seen("breath", breath_faults(dataclasses.replace(
        idle, rotations=rest, pelvis=np.repeat(idle.pelvis[:1], len(idle.pelvis), axis=0))))


def case_fall_measure_sees():
    die = shipped("die-front")
    height = die.pelvis[:, 1]
    # the hips stop half way down, then go on
    half = height[-1] / 2
    first = int(np.argmax(height <= half))
    held = die.pelvis.copy()
    held[first:first + 25, 1] = held[first, 1]
    held[first + 25:, 1] = die.pelvis[first:-25, 1]
    seen("speed", fall_faults(dataclasses.replace(die, pelvis=held), knees=False))
    bounced = die.pelvis.copy()
    bounced[first:first + 4, 1] += .05
    seen("rise", fall_faults(dataclasses.replace(die, pelvis=bounced), knees=False))
    # a body that is thrown onto its back never has a knee on the ground
    seen("knees", fall_faults(shipped("die-back"), knees=True))


# run ------------------------------------------------------------------------------------------------

CASES = {n[5:].replace("_", "-"): f for n, f in list(globals().items()) if n.startswith("case_")}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="the same cases; there is no shorter form")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    args = parser.parse_args(argv)
    chosen = {n: f for n, f in CASES.items() if args.only is None or fnmatch.fnmatch(n, args.only)}
    if not chosen:
        print(f"no case matches {args.only!r}; cases: {', '.join(CASES)}")
        return 2
    problems = 0
    for name, case in chosen.items():
        try:
            case()
        except Exception as error:      # noqa: BLE001 - every failing case is reported
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {' '.join(str(error).split())[:1500]}")
    print(f"movement: {problems} problems in {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
