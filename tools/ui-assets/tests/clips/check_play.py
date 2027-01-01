"""Proves ClipPlayer on made-up clips and an action table of its own.

What another part of the toolkit delivers is faked only while it is missing.
Usage: python check_play.py [--full] [--only PATTERN]
"""
import argparse
import dataclasses
import fnmatch
import importlib
import json
import sys
import types
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import numpy as np

from contracts import artkit as kit
from contracts import clip_player
from contracts.artkit import ClipData

GATE = "quick"
CASES = {}
ROOT2 = 2 ** -.5


def case(function):
    CASES[function.__name__.replace("_", "-")] = function
    return function


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def near(a, b, what, within=1e-6):
    a, b = np.asarray(a, float), np.asarray(b, float)
    expect(a.shape == b.shape, f"{what}: {a.shape} != {b.shape}")
    expect(np.abs(a - b).max(initial=0) <= within, f"{what}: differ by {np.abs(a - b).max(initial=0):.3g}")


def refused(call, what):
    try:
        call()
    except ValueError:
        return
    raise AssertionError(f"{what}: no ValueError")


def play():
    return importlib.import_module("clips.play")


# made-up clips and table -----------------------------------------------------------------------------

def q(axis, degrees):
    half = np.radians(degrees) / 2
    out = np.array([0., 0, 0, np.cos(half)])
    out["xyz".index(axis)] = np.sin(half)
    return out


def mul(a, b):
    return np.array([a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
                     a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
                     a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
                     a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]])


def clip(name, turns, seconds=1.0, pelvis=None, **meta):
    """`turns`: joint -> the turn of each key."""
    keys = len(next(iter(turns.values())))
    offsets = np.zeros((keys, 3)) if pelvis is None else np.array(pelvis, float)
    meta = {"version": 1, "kind": "loop", "layer": "body", **meta}
    return ClipData(name=name, times=np.linspace(0, seconds, keys), meta=meta, pelvis=offsets,
                    rotations={j: np.array(v, float) for j, v in turns.items()})


def still(name, turns, **meta):
    return clip(name, {j: [v, v] for j, v in turns.items()}, **meta)


TWO_HANDS = {"upperarm-r": mul(q("x", -30), q("z", 30)), "forearm-r": q("x", -90), "upperarm-l": q("x", -30),
             "forearm-l": q("x", -40)}


def clips():
    stances = {"left": [[0, .6]], "right": [[.5, 1.1]]}
    made = [
        clip("idle", {"spine1": [q("x", 0), q("x", 10), q("x", 0)]}, seconds=4.0),
        clip("forward-walk", {"thigh-l": [q("x", -30), q("x", 0), q("x", 30), q("x", 0), q("x", -30)],
                              "upperarm-r": [q("x", 20), q("x", 0), q("x", -20), q("x", 0), q("x", 20)]},
             speed=.64, direction=0, contacts=stances, pelvis=[(0, 0, 0), (0, .02, 0), (0, 0, 0), (0, .02, 0), (0, 0, 0)]),
        clip("back-walk", {"thigh-l": [q("x", 10), q("x", -10), q("x", 10)]}, speed=.64, direction=180,
             contacts=stances),
        clip("right-walk", {"thigh-l": [q("z", 10), q("z", 0), q("z", 10)]}, speed=.64, direction=-90,
             contacts=stances),
        still("hold-one-hand", {"upperarm-r": q("x", -40), "upperarm-l": q("x", -15), "thigh-l": q("x", 9)},
              kind="hold", layer="upper"),
        still("hold-shield", {"upperarm-l": q("x", -50), "forearm-l": q("x", -60)}, kind="hold", layer="left-arm"),
        still("hold-two-hand", {**TWO_HANDS}, kind="hold", layer="upper"),
        still("hold-bow", {"upperarm-l": q("x", -80), "upperarm-r": q("x", -10)}, kind="hold", layer="upper"),
        clip("attack-one", {"spine2": [q("y", 0), q("y", 30), q("y", 0)], "upperarm-r": [q("x", 0), q("x", -90), q("x", 0)],
                            "thigh-r": [q("x", 0), q("x", -20), q("x", 0)]}, seconds=.4, kind="once", strike=.2),
        clip("flinch", {"spine1": [q("x", 5), q("x", 25)]}, seconds=.2, kind="additive", layer="upper"),
        still("chest-rig", {"spine2": q("y", 20)}, kind="hold", layer="upper", chest="rig"),
        still("arm-rig", {"upperarm-l": q("z", 10)}, kind="hold", layer="left-arm", chest="rig"),
        still("lean", {"pelvis": q("y", 30), "spine1": q("x", 10), "spine2": q("x", 7)}),
        still("left-wave", {"upperarm-l": q("z", 40)}, kind="hold", layer="left-arm", mirror="right-wave"),
    ]
    return {c.name: c for c in made}


def table():
    hold = lambda name, **more: {"carry": "one-hand", "hold": name, "swings": [], **more}
    return {"kinds": {"unarmed": {"carry": "one-hand", "swings": []}, "one-hand-blade": hold("hold-one-hand"),
                      "shield": hold("hold-shield"), "spear": hold("hold-two-hand", carry="two-hand"),
                      "bow": hold("hold-bow", carry="bow", hand="left"),
                      "light": hold("hold-shield", holdHanging="hold-one-hand"),
                      "dagger": hold("hold-that-is-not-shipped")}}


def rig():
    return kit.load_rig()


def posed(turns, pelvis=(0, 0, 0)):
    return kit.pose(rig(), turns, pelvis=pelvis)


def at(name, seconds, **kwargs):
    return play().pose_of(clips(), table(), name, seconds, **kwargs)


# the cases -------------------------------------------------------------------------------------------

@case
def sampling():
    near(at("idle", 0).joints, posed({}), "idle at the start")
    near(at("idle", 1.0).joints, posed({"spine1": q("x", 5)}), "half way between two keys")
    near(at("idle", 5.0).joints, at("idle", 1.0).joints, "a loop wraps")
    near(at("attack-one", 9.0).joints, posed({}), "a clip that plays once stays on its last key")
    near(at("forward-walk", .25).joints, posed({"upperarm-r": q("x", 0)}, (0, .02, 0)), "the pelvis moves")
    sample = at("idle", 1.0)
    expect(sample.joints.shape == (len(rig().joints), 4, 4) and sample.joints.dtype == np.float64, "shape of joints")
    expect(sample.main_hand_left is False, "no main hand on the left")
    near(sample.ground, (0, 0, 0), "idle does not travel")


@case
def ground():
    per_second = .64 * rig().height / kit.contract("human_rig")["worldHeight"]
    near(at("forward-walk", 2.5).ground, (0, 0, 2.5 * per_second), "forward is +Z")
    near(at("back-walk", 1.0).ground, (0, 0, -per_second), "backwards")
    near(at("right-walk", 1.0).ground, (-per_second, 0, 0), "right is -X")


@case
def holds():
    base = q("x", 10)
    near(at("idle", 2.0, main_hand="one-hand-blade").joints,
         posed({"spine1": base, "upperarm-r": q("x", -40)}), "the main hand takes the right arm only")
    near(at("idle", 2.0, off_hand="shield").joints,
         posed({"spine1": base, "upperarm-l": q("x", -50), "forearm-l": q("x", -60)}), "the off hand takes the left arm")
    near(at("idle", 2.0, main_hand="spear").joints,
         posed({"spine1": base, **TWO_HANDS}),
         "two hands for a two-handed kind")
    near(at("idle", 0, main_hand="shield").joints, posed({"upperarm-r": q("x", -50), "forearm-r": q("x", -60)}),
         "a left-arm hold is mirrored for the main hand")
    near(at("idle", 0, off_hand="lantern").joints, posed({"upperarm-l": q("x", -15)}), "the hold of a hanging light")
    near(at("idle", 0, main_hand="unarmed").joints, posed({}), "unarmed has no hold")
    near(at("idle", 0, main_hand="dagger").joints, posed({"upperarm-r": q("x", -40)}),
         "a hold that is not shipped is replaced by hold-one-hand")
    # three quarters of the hold while moving
    part = q("x", 20 + (-40 - 20) * .75)
    near(at("forward-walk", 0, main_hand="one-hand-blade").joints,
         posed({"thigh-l": q("x", -30), "upperarm-r": part}), "the hold while walking")


@case
def bow_hand():
    free = at("idle", 0, main_hand="bow")
    expect(free.main_hand_left is True, "the bow is in the left hand")
    near(free.joints, posed({"upperarm-l": q("x", -80), "upperarm-r": q("x", -10)}), "both arms draw")
    full = at("idle", 0, main_hand="bow", off_hand="shield")
    expect(full.main_hand_left is False, "with a full off hand the bow stays on the right")


@case
def upper_clip():
    near(at("idle", 0, upper="attack-one", upper_seconds=.2).joints,
         posed({"spine2": q("y", 30), "upperarm-r": q("x", -90), "thigh-r": q("x", -20)}), "standing, the legs join in")
    near(at("forward-walk", 0, upper="attack-one", upper_seconds=.2).joints,
         posed({"thigh-l": q("x", -30), "spine2": q("y", 30), "upperarm-r": q("x", -90)}), "the gait keeps the legs")
    near(at("idle", 2.0, upper="hold-shield").joints,
         posed({"spine1": q("x", 10), "upperarm-l": q("x", -50), "forearm-l": q("x", -60)}), "an arm clip keeps the rest")
    near(at("idle", 2.0, upper="flinch", upper_seconds=.2).joints,
         posed({"spine1": mul(q("x", 10), q("x", 20))}), "an additive clip adds its change")
    near(at("idle", 0, upper="attack-one", upper_seconds=.2, main_hand="one-hand-blade").joints[rig().joints.index("hand-r")],
         at("idle", 0, upper="attack-one", upper_seconds=.2).joints[rig().joints.index("hand-r")],
         "the action has the arm, not the hold")


@case
def chest_in_the_actor():
    spine2 = rig().joints.index("spine2")
    out = at("lean", 0, upper="chest-rig").joints
    near(out[spine2][:3, :3], posed({"spine2": q("y", 20)})[spine2][:3, :3], "the chest does not follow the pelvis")


@case
def a_swing_keeps_its_arms():
    bare = at("attack-one", .2).joints
    near(at("attack-one", .2, main_hand="one-hand-blade", off_hand="shield").joints, bare, "no hold over a swing")
    swung = change("idle", "attack-one", [1.2], main_hand="one-hand-blade")[0]
    hand = rig().joints.index("hand-r")
    near(swung.joints[hand], at("attack-one", .2).joints[hand], "the hold has faded out under the swing")


@case
def past_the_end():
    near(at("idle", 0, upper="flinch", upper_seconds=.5).joints, at("idle", 0, upper="flinch", upper_seconds=.2).joints,
         "an additive clip stays on its last key")


@case
def chest_without_a_track():
    spine2 = rig().joints.index("spine2")
    near(at("lean", 0, upper="arm-rig").joints[spine2], at("lean", 0).joints[spine2], "the chest of the base stays")


@case
def mirrored_clip():
    names = play().clip_names_of(clips())
    expect("right-wave" in names and "left-wave" in names, f"the mirrored clip is missing: {names}")
    expect(names == sorted(names), "the names are sorted")
    near(at("right-wave", 0).joints, posed({"upperarm-r": q("z", -40)}), "left and right are swapped")


@case
def second_hand():
    r = rig()
    hand = r.sockets["grip-l"]
    for point in ((0.0, -.25, 0.0), (0.0, .2, 0.0)):
        out = at("idle", 0, main_hand="spear", second_hand=point).joints
        joint, local = r.sockets["grip-r"]
        goal = (out[r.joints.index(joint)] @ local @ (*point, 1))[:3]
        grip = (out[r.joints.index(hand[0])] @ hand[1])[:3, 3]
        shoulder = out[r.joints.index("upperarm-l")][:3, 3]
        rest = posed({})
        places = [rest[r.joints.index(j)][:3, 3] for j in ("upperarm-l", "forearm-l")] + [(rest[r.joints.index(hand[0])] @ hand[1])[:3, 3]]
        reach = np.linalg.norm(places[1] - places[0]) + np.linalg.norm(places[2] - places[1])
        expect(np.linalg.norm(goal - shoulder) < reach - .03, f"the made-up pose puts the point out of reach: {goal}")
        near(grip, goal, f"the left hand is at {point}", within=.005)
    near(at("idle", 0, main_hand="spear", off_hand="shield", second_hand=(0, -.25, 0)).joints,
         at("idle", 0, main_hand="spear", off_hand="shield").joints, "a full off hand does not reach")
    near(at("idle", 0, main_hand="one-hand-blade", second_hand=(0, -.25, 0)).joints,
         at("idle", 0, main_hand="one-hand-blade").joints, "a one-handed kind does not reach")


@case
def unknown_names():
    refused(lambda: at("no-such", 0), "clip")
    refused(lambda: at("idle", 0, upper="no-such"), "upper clip")
    refused(lambda: at("idle", 0, main_hand="no-such"), "main hand kind")
    refused(lambda: at("idle", 0, off_hand="no-such"), "off hand kind")
    refused(lambda: change("idle", "no-such", [0]), "second clip")


def change(first, second, seconds, switch_at=1.0, **kwargs):
    return play().transition_of(clips(), table(), first, second, np.array(seconds, float), switch_at=switch_at, **kwargs)


def smooth(x):
    return x * x * (3 - 2 * x)


def thigh(degrees, pelvis=0.0):
    return posed({"thigh-l": q("x", degrees)}, (0, pelvis, 0))[rig().joints.index("thigh-l")]


@case
def idle_to_walk():
    blend = kit.contract("clip_format")["blends"]["idle-to-gait"]
    expect((blend["seconds"], blend["startPhase"]) == (.2, .67), "the case is written for these numbers")
    index = rig().joints.index("thigh-l")
    before, middle, after = change("idle", "forward-walk", [.5, 1.1, 1.5])
    near(before.joints, at("idle", .5).joints, "before the change")
    # phase .67 + .1 of a one-second stride, halfway through the fade
    walk = at("forward-walk", .77).joints[index]
    angle = np.degrees(np.arctan2(walk[2, 1], walk[1, 1]))
    near(middle.joints[index][:3, :3], thigh(angle * smooth(.5))[:3, :3], "halfway through the fade", within=1e-3)
    near(after.joints, at("forward-walk", .67 + .5).joints, "after the fade, with the phase it started at")
    per_second = .64 * rig().height / kit.contract("human_rig")["worldHeight"]
    near([s.ground[2] for s in (before, middle, after)], [0, .1 * per_second, .5 * per_second], "ground from the switch")
    right = change("idle", "right-walk", [1.5])[0]
    near(right.joints, at("right-walk", .17 + .5).joints, "to the right the stride starts at its own phase")


@case
def walk_to_idle():
    middle, after = change("forward-walk", "idle", [1.1, 1.5])
    per_second = .64 * rig().height / kit.contract("human_rig")["worldHeight"]
    near(after.ground, (0, 0, per_second), "the actor stops at the change")
    near(after.joints, at("idle", .5).joints, "after the fade")
    index = rig().joints.index("thigh-l")
    near(middle.joints[index][:3, :3], thigh(-30 * (1 - smooth(.5)))[:3, :3], "the old stride stands still", within=1e-3)


@case
def reversal():
    after = change("forward-walk", "back-walk", [1.6], switch_at=1.25)[0]
    # stance share .6 - old phase .25 = .35
    near(after.joints, at("back-walk", .35 + .35).joints, "the phase is mirrored")


@case
def transition_keeps_the_hold():
    out = change("idle", "forward-walk", [.5, 2.0], main_hand="one-hand-blade")
    near(out[0].joints, at("idle", .5, main_hand="one-hand-blade").joints, "before")
    near(out[1].joints, at("forward-walk", .67 + 1.0, main_hand="one-hand-blade").joints, "after")


@case
def fit_poses():
    poses = {"poses": [{"name": "bend", "turns": {"forearm-l": q("x", -90).tolist()}, "pelvis": [0, -.1, 0]}]}
    made, kinds = clips(), table()
    quick = play().fit_poses_of(made, kinds, "quick", poses)
    expect([name for name, _ in quick] == ["bend"], "quick is the table")
    near(quick[0][1].joints, posed({"forearm-l": q("x", -90)}, (0, -.1, 0)), "a pose of the table, with its helpers")
    one = play().fit_poses_of(made, kinds, "clip:forward-walk", poses)
    expect(len(one) == len(made["forward-walk"].times), f"every key: {len(one)}")
    near(one[1][1].joints, at("forward-walk", .25).joints, "the second key")
    expect(len({name for name, _ in one}) == len(one), "names are unique")
    arm = play().fit_poses_of(made, kinds, "clip:hold-shield", poses)
    near(arm[0][1].joints, at("idle", 0, upper="hold-shield").joints, "a clip of an arm is shown over idle")
    full = [name for name, _ in play().fit_poses_of(made, kinds, "full", poses)]
    expect(len(set(full)) == len(full), "names are unique in full")
    keys = sum(len(c.times) for c in made.values())
    expect(len(full) > keys, "full holds more than the keys")
    for part in ("forward-walk+attack-one", "back-walk+hold-shield"):
        expect(any(part in name for name in full), f"full has no {part}")
    refused(lambda: play().fit_poses_of(made, kinds, "some", poses), "group")
    refused(lambda: play().fit_poses_of(made, kinds, "clip:no-such", poses), "clip of a group")


@case
def shipped_through_the_contract():
    """The contract's functions read the shipped files; what is not there yet is made up."""
    module = play()
    real_table, real_shipped, real_read = kit.table, kit.shipped, kit.read_clip
    family = importlib.import_module("clips._family")
    real_assets = family.assets
    made = clips()
    try:
        if not family.assets():
            family.assets = lambda: sorted(made)
            kit.shipped = lambda path: (path.rsplit("/", 1)[1][:-4].encode() if path.startswith("animations/clips/")
                                        else real_shipped(path))
            kit.read_clip = lambda data: made[data.decode()]
        if not (TOOLS / "clips" / "_fit_poses.json").exists():
            kit.table = lambda family, name: {"poses": [{"name": "rest", "turns": {}, "pelvis": [0, 0, 0]}]}
        module.forget()
        names = clip_player.clip_names()
        expect("idle" in names, f"idle is shipped: {names}")
        sample = clip_player.pose_at("idle", 0.0, main_hand="one-hand-blade", off_hand="shield")
        expect(isinstance(sample, clip_player.PoseSample), "pose_at gives a PoseSample")
        samples = clip_player.transition("idle", "forward-walk", np.array([0.0, 1.0]), switch_at=.5)
        expect(len(samples) == 2, "one sample for each moment")
        expect(clip_player.fit_poses("quick"), "quick poses")
    finally:
        kit.table, kit.shipped, kit.read_clip, family.assets = real_table, real_shipped, real_read, real_assets
        if hasattr(module, "forget"):
            module.forget()


@case
def enemies_are_handed_on():
    calls = []
    if not (TOOLS / "clips" / "enemyplay.py").exists():
        fake = types.ModuleType("clips.enemyplay")
        fake.enemy_clips = lambda model: calls.append(("clips", model)) or ["walk"]
        fake.enemy_pose_at = lambda model, clip, seconds, **kw: calls.append(("pose", model, clip, seconds, kw))
        fake.enemy_transition = lambda model, a, b, seconds, **kw: calls.append(("change", model, a, b, seconds, kw))
        sys.modules["clips.enemyplay"] = fake
        importlib.import_module("clips").enemyplay = fake
        clip_player.enemy_clips("wolf")
        clip_player.enemy_pose_at("wolf", "walk", .5, speed=2.0, hit="hit", hit_seconds=.1)
        clip_player.enemy_transition("wolf", "walk", "gallop", 3, switch_at=1.0, speed=2.0)
        expect(calls == [("clips", "wolf"), ("pose", "wolf", "walk", .5, {"speed": 2.0, "hit": "hit", "hit_seconds": .1}),
                         ("change", "wolf", "walk", "gallop", 3, {"switch_at": 1.0, "speed": 2.0})], f"{calls}")
    else:
        expect(clip_player.enemy_clips("wolf"), "the wolf has clips")


# the feet of shipped and of mirrored gaits -------------------------------------------------------------

PHASES = np.arange(16) / 16


def shipped_walk():
    return kit.read_clip(kit.shipped("animations/clips/human/forward-walk.glb"))


def copied(source, name, **meta):
    return dataclasses.replace(source, name=name, meta={**source.meta, **meta})


def walks():
    """Forward, back and left walks; the loader mirrors the left one into the right one."""
    made = {name: gaitlib().gait(name, {"direction": direction}, rig())
            for name, direction in (("forward-walk", 0.), ("back-walk", 180.), ("left-walk", 90.))}
    made["left-walk"].meta["mirror"] = "right-walk"
    return made


def gaitlib():
    return importlib.import_module("clips.gaitlib")


def feet_of(made):
    """The stances of each walk. Those of the right walk are written out here, not read from the mirrored clip."""
    feet = {name: walk.meta["contacts"] for name, walk in made.items()}
    left = feet["left-walk"]
    feet["right-walk"] = {"left": left["right"], "right": left["left"]}
    return feet


def stands(stances, phase):
    return any((phase - start) % 1.0 <= end - start for start, end in stances)


def alike(feet, first, phase_first, second, phase_second):
    """How many of the two feet stand or swing the same in both gaits."""
    return sum(stands(feet[first][foot], phase_first) == stands(feet[second][foot], phase_second)
               for foot in ("left", "right"))


def sampled(made, first, second, moment, switch_at):
    """The phase at which `transition_of` reads each of the two gaits at `moment`."""
    module = play()
    real, seen = module._sample, {}

    def spy(source, seconds):
        seen[source.name] = (seconds / float(source.times[-1])) % 1.0
        return real(source, seconds)

    module._sample = spy
    try:
        module.transition_of(made, table(), first, second, np.array([moment]), switch_at=switch_at)
    finally:
        module._sample = real
    return seen[first], seen[second]


def feet_through(changes):
    """Switch at 16 phases. `changes`: (first, second, the phase taken for a switch at phase .25).

    The phase taken is found in the pose, one stride after the switch, when the fade is over.
    """
    made = walks()
    feet = feet_of(made)
    lengths = {name: float(made.get(name, made["left-walk"]).times[-1]) for name in feet}
    wrong = []
    for first, second, quarter in changes:
        poses = [play().pose_of(made, table(), second, phase * lengths[second]).joints for phase in PHASES]
        same, taken = 0, []
        for phase in PHASES:
            switch_at = (1 + phase) * lengths[first]
            got = play().transition_of(made, table(), first, second, np.array([switch_at + lengths[second]]),
                                       switch_at=switch_at)[0].joints
            off = [np.abs(got - pose).max() for pose in poses]
            found = int(np.argmin(off))
            expect(off[found] < 1e-6, f"{first} to {second} at {phase}: no phase of the grid, off by {off[found]:.3g}")
            taken.append(float(PHASES[found]))
            same += alike(feet, first, phase, second, PHASES[found])
        if same != 32 or taken[4] != quarter:
            wrong.append(f"{first} to {second}: {same} of 32 feet alike, .25 taken to {taken[4]}")
    expect(not wrong, "; ".join(wrong))


@case
def shipped_walk_reversed():
    walk = shipped_walk()
    made = {"forward-walk": walk, "back-walk": copied(walk, "back-walk", direction=180)}
    stride = float(walk.times[-1])
    got = play().transition_of(made, table(), "forward-walk", "back-walk", np.array([1.0, 2.25 * stride]),
                               switch_at=1.25 * stride)
    expect(len(got) == 2, f"one sample for each moment: {len(got)}")
    # stance share .625 - old phase .25 = .375
    near(got[1].joints, play().pose_of(made, table(), "back-walk", .375 * stride).joints, "the phase is mirrored")


@case
def mirrored_contacts():
    walk = copied(shipped_walk(), "forward-walk", mirror="twin")
    twin = play()._expanded({"forward-walk": walk})["twin"]
    expect(twin.meta["contacts"] == {"left": [[.5, 1.125]], "right": [[0, .625]]}, f"{twin.meta['contacts']}")
    near(twin.rotations["thigh-l"], walk.rotations["thigh-r"] * (1, -1, -1, 1), "the joint tracks are swapped")
    one = copied(walk, "forward-walk", contacts={"right": [[0, .5]]})
    expect(play()._expanded({"forward-walk": one})["twin"].meta["contacts"] == {"left": [[0, .5]]},
           "a foot that is not named stays unnamed")
    bare = dataclasses.replace(walk, meta={key: value for key, value in walk.meta.items() if key != "contacts"})
    expect("contacts" not in play()._expanded({"forward-walk": bare})["twin"].meta, "no contacts are made up")


@case
def feet_through_a_reversal():
    # The strafes here are mirrored walks of gaitlib. The tuned strafes will differ from them in the distance
    # covered, not in the half cycle by which a mirrored gait lands later.
    feet_through([("left-walk", "right-walk", .875), ("right-walk", "left-walk", .875),
                  ("forward-walk", "back-walk", .375), ("back-walk", "forward-walk", .375)])


@case
def feet_through_a_change_of_sector():
    right = [("forward-walk", "right-walk"), ("right-walk", "forward-walk"),
             ("back-walk", "right-walk"), ("right-walk", "back-walk")]
    feet_through([(first, second, .75) for first, second in right]
                 + [(first, second, .25) for first, second in
                    (("forward-walk", "left-walk"), ("left-walk", "forward-walk"), ("back-walk", "left-walk"))])
    made = walks()
    feet = feet_of(made)
    half_fade = kit.contract("clip_format")["blends"]["gait"]["seconds"] / 2
    for first, second in right:
        length = float(made.get(first, made["left-walk"]).times[-1])
        for phase in PHASES:
            switch_at = (1 + phase) * length
            old, new = sampled(made, first, second, switch_at + half_fade, switch_at)
            # half way between two stances' ends, so that rounding cannot turn a foot that stands into one that swings
            expect(alike(feet, first, old + 1e-6, second, new + 1e-6) == 2,
                   f"{first} to {second} at {phase}, in the fade: phases {old:.3f} and {new:.3f}")


@case
def change_to_its_own_mirror():
    # The shipped walk is the same on both sides, half a stride apart: in step, no joint turns differently.
    # During a fade the figure is set on the ground, which moves its height, so only the turns are compared.
    walk = copied(shipped_walk(), "forward-walk", mirror="twin")
    made = {"forward-walk": walk}
    worst = 0.0
    for switch_at in (PHASES + 1) * float(walk.times[-1]):
        moments = switch_at + np.array([0, .05, .1, .15, .3])
        got = play().transition_of(made, table(), "forward-walk", "twin", moments, switch_at=switch_at)
        for moment, sample in zip(moments, got):
            alone = play().pose_of(made, table(), "forward-walk", moment).joints
            worst = max(worst, np.abs(sample.joints[:, :3, :3] - alone[:, :3, :3]).max())
    expect(worst < 1e-3, f"the legs change by {worst:.3g}")


@case
def gait_without_a_landing():
    for feet in ({"right": [[0, .6]]}, {"left": [], "right": [[0, .6]]}):
        made = walks()
        made["forward-walk"].meta["contacts"] = feet
        for other in ("back-walk", "left-walk"):
            for first, second in (("forward-walk", other), (other, "forward-walk")):
                refused(lambda: play().transition_of(made, table(), first, second, np.array([1.0]), switch_at=.5),
                        f"{first} to {second} with {feet}")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", default="*")
    args = parser.parse_args()
    failed = []
    chosen = [name for name in CASES if fnmatch.fnmatch(name, args.only)]
    for name in chosen:
        try:
            CASES[name]()
        except Exception as error:  # a stub raises NotImplementedError: a failure of the case, not of the run
            failed.append(name)
            print(f"FAIL {name}: {type(error).__name__}: {error}")
    print(f"check_play: {len(failed)} of {len(chosen)} failed")
    return 1 if failed or not chosen else 0


if __name__ == "__main__":
    raise SystemExit(main())
