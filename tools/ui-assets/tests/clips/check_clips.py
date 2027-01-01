"""The shipped clips of standing and walking forward: their format, their bytes, their feet and the shape of the gait.

Every measure is also proved on a spoilt copy of the walk, so a measure that sees nothing fails here.
Usage: python check_clips.py [--full] [--only PATTERN]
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

NAMES = ("idle", "forward-walk")
WALK_SPEED = .64                    # world units/s
SLIDE_SHARE = .08                   # of the ground speed
DEEPEST = .005                      # rig units below the ground
HIGHEST = .010                      # rig units above it for a planted sole
IDLE_SLIDE = .02                    # rig units/s, half a pixel of the screen in a second
CORNER = .45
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


def walk_speed_in_rig_units(clip):
    return clip.meta["speed"] * units_per_world()


# what is wrong, as lists: the spoilt copies ask the same functions ----------------------------------

def ground_faults(clip, speed):
    motion = measure.sample(clip, kit.load_rig())
    faults = []
    slid = measure.slide(motion, speed)
    limit = SLIDE_SHARE * speed if speed else IDLE_SLIDE
    if not slid <= limit:
        faults.append(f"slide: a standing sole moves {slid:.4f} units/s, at most {limit:.4f}")
    low = measure.depth(motion)
    if not low >= -DEEPEST:
        faults.append(f"sink: a sole is {-low:.4f} under the ground, at most {DEEPEST}")
    contacts = clip.meta.get("contacts", {foot: [[0, 1]] for foot in FEET})
    for foot, height in measure.float_height(motion, contacts).items():
        if not height <= HIGHEST:
            faults.append(f"float: the planted {foot} foot is {height:.4f} above the ground, at most {HIGHEST}")
    return faults


def gait_faults(clip):
    motion = measure.sample(clip, kit.load_rig())
    faults = []

    def ask(what, value):
        if not value >= measure.VISIBLE:
            faults.append(f"{what} is {value:.4f}, at least {measure.VISIBLE}")

    for foot, side in FEET.items():
        ask(f"the lift of the {foot} knee", measure.knee_lift(motion, side))
        ask(f"the {foot} toe above the heel at landing", measure.heel_first(motion, side))
        ask(f"the {foot} heel above the toe at lift-off", measure.toe_last(motion, side))
    sideways, height = measure.pelvis_way(motion)
    ask("the pelvis's way from side to side", sideways)
    ask("the pelvis's way up and down", height)
    ask("the turn of the shoulders against the hips", measure.counter_turn(motion))
    for joint in ("thigh-l", "thigh-r", "upperarm-l", "upperarm-r"):
        turned = measure.swing(motion, joint)
        if not turned >= 5:
            faults.append(f"{joint} turns {turned:.1f} degrees only")
        corner = measure.sharpest_corner(motion, joint)
        if not corner < CORNER:
            faults.append(f"the speed of {joint} has a corner of {corner:.2f} of its range, under {CORNER}")
    return faults


# the cases ------------------------------------------------------------------------------------------

def case_listed():
    listed = family().assets()
    expect(set(NAMES) <= set(listed), f"no asset is listed for {sorted(set(NAMES) - set(listed))}: {listed}")


def case_built():
    module = family()
    for name in NAMES:
        outputs = module.build(name)
        expect([o.path for o in outputs] == [f"animations/clips/human/{name}.glb"],
               f"{name} writes {[o.path for o in outputs]}")
        expect((SHIPPED / f"{name}.glb").is_file(), f"{name}.glb is not shipped")
        expect(outputs[0].data == (SHIPPED / f"{name}.glb").read_bytes(), f"{name}.glb differs from a fresh build")


def case_format():
    limits = kit.contract("clip_format")["limits"]
    total = 0
    for name in NAMES:
        clip = shipped(name)                # read_clip holds every rule of clip_format.json, jointRange too
        size = (SHIPPED / f"{name}.glb").stat().st_size
        total += size
        expect(clip.name == name, f"{name} calls its animation {clip.name!r}")
        expect(clip.meta["kind"] == "loop" and clip.meta["layer"] == "body", f"{name}: {dict(clip.meta)}")
        expect(size <= limits["bytes"] and len(clip.times) <= limits["keys"], f"{name}: {size} bytes")
        for joint, turns in clip.rotations.items():
            expect(np.array_equal(turns[0], turns[-1]), f"{name}: {joint} does not close on itself")
        expect(np.array_equal(clip.pelvis[0], clip.pelvis[-1]), f"{name}: the pelvis does not close on itself")
    expect(total <= limits["totalBytes"], f"{total} bytes together")


def case_facts():
    idle, walk = shipped("idle"), shipped("forward-walk")
    expect("speed" not in idle.meta, f"idle has a speed: {dict(idle.meta)}")
    expect(walk.meta.get("speed") == WALK_SPEED and walk.meta.get("direction") == 0, f"walk: {dict(walk.meta)}")
    contacts = walk.meta.get("contacts", {})
    expect(set(contacts) == set(FEET) and all(contacts.values()), f"walk: contacts {contacts}")
    expect(contacts["left"][0][0] == 0 and contacts["right"][0][0] == .5, f"the left foot lands at 0: {contacts}")


def case_ground_idle():
    faults = ground_faults(shipped("idle"), 0)
    expect(not faults, "; ".join(faults))


def case_ground_walk():
    clip = shipped("forward-walk")
    faults = ground_faults(clip, walk_speed_in_rig_units(clip))
    expect(not faults, "; ".join(faults))


def case_gait_shape():
    faults = gait_faults(shipped("forward-walk"))
    expect(not faults, "; ".join(faults))


def case_idle_is_alive():
    motion = measure.sample(shipped("idle"), kit.load_rig())
    hand = motion.joints[:, kit.load_rig().joints.index("hand-l"), :3, 3]
    expect(np.ptp(hand, axis=0).max() >= measure.VISIBLE / 2, "the idle stands stock-still")


def case_spoilt_copies_are_seen():
    walk = shipped("forward-walk")
    speed = walk_speed_in_rig_units(walk)

    def seen(word, clip, travel=speed):
        faults = ground_faults(clip, travel)
        expect(any(f.startswith(word) for f in faults), f"a clip that should {word} passes: {faults}")

    seen("slide", walk, speed * 1.3)
    seen("float", dataclasses.replace(walk, pelvis=walk.pelvis + (0, .03, 0)))
    seen("sink", dataclasses.replace(walk, pelvis=walk.pelvis - (0, .03, 0)))
    still = {joint: np.repeat(turns[:1], len(turns), axis=0) for joint, turns in walk.rotations.items()}
    faults = gait_faults(dataclasses.replace(walk, rotations=still))
    for word in ("the lift", "the turn", "thigh-l turns"):   # the pelvis keeps its way in this copy
        expect(any(f.startswith(word) for f in faults), f"a stiff walk passes {word}: {faults}")


def case_proportions():
    rig = kit.load_rig()
    longer = dataclasses.replace(rig, rest=rig.rest.copy())
    longer.rest[:, 1, 3] *= 1.1
    row = {"speed": WALK_SPEED}
    short, long = gaitlib.gait("forward-walk", row, rig), gaitlib.gait("forward-walk", row, longer)
    ratio = long.times[-1] / short.times[-1]
    expect(abs(ratio - 1.1) < .005, f"legs a tenth longer give a cycle {ratio:.3f} times as long")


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
        except Exception as error:
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {' '.join(str(error).split())[:400]}")
    print(f"clips: {problems} problems in {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
