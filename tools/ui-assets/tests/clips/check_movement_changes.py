"""No change between two clips of movement makes a joint jump (motion.md 6).

Every change among the gaits, idle and its variations, the leap and the deaths is faded as clip_format.json says, at
eight moments of the old clip. No joint may turn more in a frame of the game than the limit beyond what the two clips
turn by themselves. No foot rule, lean or lag of the arms: this is what the clips alone have to keep.
Usage: python check_movement_changes.py [--full] [--only PATTERN]
"""
import argparse
import dataclasses
import fnmatch
import sys
from pathlib import Path

GATE = "quick"

ROOT = Path(__file__).resolve().parents[4]
TOOLS = ROOT / "tools" / "ui-assets"
SHIPPED = ROOT / "dream" / "animations" / "clips" / "human"
sys.path.insert(0, str(TOOLS))

from clips import gaitlib, measure, play  # noqa: E402
from contracts import artkit as kit  # noqa: E402

LIMIT = 12.                 # degrees in a frame beyond what the clips turn by themselves
MOMENTS = 8
STILL = ("idle", "idle-shift", "idle-look", "idle-roll")
DEATHS = ("die-back", "die-front")
GAITS = tuple(f"{sector}-{pace}" for sector in ("forward", "left", "right", "back") for pace in ("walk", "run", "sprint"))
_clips = {}


def blends():
    return kit.contract("clip_format")["blends"]


def clip(name):
    """A shipped clip, or the one a loader mirrors from it."""
    if name not in _clips:
        source = name.replace("right-", "left-")
        path = SHIPPED / f"{source}.glb"
        if not path.is_file():
            raise AssertionError(f"{path.name} is not shipped")
        made = kit.read_clip(path.read_bytes())
        _clips[name] = play._mirrored(made, name) if source != name else made
    return _clips[name]


def moments(name):
    return [i / MOMENTS * float(clip(name).times[-1]) for i in range(MOMENTS)]


def length(name):
    return float(clip(name).times[-1])


def gait_change(old, new):
    """(degrees, joint, blend) of the worst moment of a change from gait to gait, the phase counted as the table says."""
    first, second = clip(old), clip(new)
    name, rule = play._change(blends(), first, second)
    (old_landing, share), (new_landing, _) = play._landing(first), play._landing(second)
    worst = 0., "", name
    for eighth in range(MOMENTS):
        since = eighth / MOMENTS - old_landing
        if rule == "mirror":
            since = share - since
        offset = (new_landing + since) % 1 * length(new)
        at = eighth / MOMENTS * length(old)
        step = measure.change_step(first, second, at, blends()[name]["seconds"], offset, follow=rule == "match")
        worst = max(worst, (*step, name))
    return worst


def change(old, new, blend, ats, offset=0.):
    """(degrees, joint, blend) of the worst of these moments of a change to `new` from `offset` seconds of it."""
    return max((*measure.change_step(clip(old), clip(new), at, blends()[blend]["seconds"], offset), blend) for at in ats)


def start_phase(gait, blend="idle-to-gait"):
    return (play._landing(clip(gait))[0] + blends()[blend]["startPhase"]) % 1 * length(gait)


def changes():
    """(from, to, a function that measures the change) for every change the movement makes."""
    for old in GAITS:
        for new in GAITS:
            if old != new:
                yield old, new, lambda old=old, new=new: gait_change(old, new)
    for gait in GAITS:
        right = -135 <= clip(gait).meta["direction"] <= -45
        out_of_idle = "idle-to-gait-right" if right else "idle-to-gait"
        for still in STILL:
            yield still, gait, lambda still=still, gait=gait, blend=out_of_idle: change(
                still, gait, blend, moments(still), start_phase(gait, blend))
        yield gait, "idle", lambda gait=gait: change(gait, "idle", "gait-to-idle", moments(gait))
        yield "jump-fall", gait, lambda gait=gait: change("jump-fall", gait, "landing-run", (.1, .3, .5, 1.2),
                                                          start_phase(gait, "landing-run"))
        yield "jump-rise", gait, lambda gait=gait: change("jump-rise", gait, "landing-run", (.1, .2, .36),
                                                          start_phase(gait, "landing-run"))
    for old in (*GAITS, *STILL):
        yield old, "jump-takeoff", lambda old=old: change(old, "jump-takeoff", "takeoff", moments(old))
        yield old, "jump-fall", lambda old=old: change(old, "jump-fall", "fall", moments(old))
        for death in DEATHS:
            yield old, death, lambda old=old, death=death: change(old, death, "death-in", moments(old))
    for old in ("jump-takeoff", "jump-rise", "jump-fall", "jump-land"):
        for death in DEATHS:
            yield old, death, lambda old=old, death=death: change(old, death, "death-in", moments(old))
    yield "jump-takeoff", "jump-rise", lambda: change("jump-takeoff", "jump-rise", "takeoff", (length("jump-takeoff"),))
    yield "jump-rise", "jump-fall", lambda: change("jump-rise", "jump-fall", "fall", (.1, .2, .36))
    yield "jump-fall", "jump-land", lambda: change("jump-fall", "jump-land", "landing", (0, .1, .2, .3, .5, .8, 1.2))
    yield "jump-rise", "jump-land", lambda: change("jump-rise", "jump-land", "landing", (.1, .2, .36))
    yield "jump-land", "idle", lambda: change("jump-land", "idle", "landing-out", (.1, .3, .5, .7))
    yield "jump-land", "forward-run", lambda: change("jump-land", "forward-run", "idle-to-gait", (.1, .3, .5, .7),
                                                     start_phase("forward-run"))


def faults(chosen):
    out = []
    for old, new, run in chosen:
        degrees, joint, blend = run()
        if not degrees <= LIMIT:
            out.append((degrees, f"{old} -> {new} ({blend}): {joint} {degrees:.1f} degrees"))
    return [line for _, line in sorted(out, reverse=True)]


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


# the cases ------------------------------------------------------------------------------------------

def among(names):
    def case():
        chosen = [entry for entry in changes() if entry[1] in names]
        found = faults(chosen)
        expect(chosen, "nothing to measure")
        expect(not found, f"{len(found)} of {len(chosen)} changes are over {LIMIT}: " + "; ".join(found[:12]))
    return case


def case_measure_sees_a_short_fade():
    old, new = clip("forward-sprint"), clip("die-back")
    worst = max(measure.change_step(old, new, at, .02, 0.)[0] for at in moments("forward-sprint"))
    expect(worst > LIMIT, f"a fade of .02 s from a sprint into a death passes with {worst:.1f}")


def case_measure_sees_a_pose_that_is_far_off():
    idle, run = clip("idle"), clip("forward-run")
    turned = {joint: gaitlib.mul(turns, gaitlib.qx(150.)) if joint == "upperarm-l" else turns
              for joint, turns in run.rotations.items()}
    step, joint = measure.change_step(idle, dataclasses.replace(run, rotations=turned), 0., .2, 0.)
    expect(step > LIMIT and joint == "upperarm-l", f"an arm thrown round passes: {joint} {step:.1f}")


CASES = {
    "into-gaits": among(GAITS),
    "into-standing": among(("idle",)),
    "into-air": among(("jump-takeoff", "jump-rise", "jump-fall", "jump-land")),
    "into-death": among(DEATHS),
    **{n[5:].replace("_", "-"): f for n, f in list(globals().items()) if n.startswith("case_")},
}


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
    print(f"movement changes: {problems} problems in {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
