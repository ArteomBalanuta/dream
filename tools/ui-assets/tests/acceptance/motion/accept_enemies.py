"""Wolf, hound and skeleton blend between their clips, move at the speed of their feet, show a hit and bite on time.

Every pose comes from contracts/clip_player.py, the meshes from contracts/artkit.read_enemy, the numbers of an enemy
from contracts/clip_format.json. The measures are in _enemies_measure.py and are shown to work by
accept_enemy_measures.py.

For the eye (R172 to R175): `python tools/ui-assets/pictures strip enemy <enemy> <clip> <next clip> --speed <m/s>` shows a
change, `strip enemy <enemy> <clip> --hit <hit clip>` a hit, and `pictures enemy <enemy> --clip <attack> --at <strike>`
the pose of the bite. No test here sees the game's window, nor the moment at which the game draws the damage.
"""
import json
from functools import cache
from pathlib import Path
import sys

import numpy as np

import _enemies_measure as measure
from _accept import run

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from contracts import artkit, clip_player  # noqa: E402

REQUIREMENTS = ("R172", "R173", "R174", "R175", "R177")

ROOT = Path(__file__).resolve().parents[5]
FORMAT = json.loads((ROOT / "tools/ui-assets/contracts/clip_format.json").read_text(encoding="utf-8"))["enemies"]

# the names each model's clips have; the two gaits are those of clip_format.json
NAMES = {
    "wolf": {"idle": "AnimalArmature|Idle", "walk": "AnimalArmature|Walk", "full": "AnimalArmature|Gallop",
             "attack": "AnimalArmature|Attack", "die": "AnimalArmature|Death", "feet": 4, "striking": ["Head"]},
    "hound": {"idle": "idle", "walk": "walk", "full": "gallop", "attack": "attack", "die": "die", "feet": 4,
              "striking": ["fl-foot", "fr-foot"]},
    "skeleton": {"idle": "idle", "walk": "walk", "full": "run", "attack": "attack", "die": "die", "feet": 2,
                 "striking": ["arm-r-hand"]},
}

# (speed, the most a gait may slide being half of this: its slide at 1fbfac0d, see accept_enemy_measures.py).
# Hound and skeleton move at the speeds of clip_format.json, which are those of enemies.json. The wolf is judged at the
# 1.0 and 3.0 of enemies.json, its real speeds (D-30); the 0.52 and 1.52 of clip_format.json are the ground speeds of
# its own clips, which no wolf moves at, so their slide is printed and has no bound.
GAITS = {
    "wolf": [("walk", 1.0, 0.652), ("full", 3.0, 0.698), ("walk", 0.52, None), ("full", 1.52, None)],
    "hound": [("walk", 1.3, 0.685), ("full", 3.8, 0.843)],
    "skeleton": [("walk", 1.25, 0.029), ("full", 3.6, 0.627)],
}


@cache
def model_of(name: str):
    return artkit.read_enemy((ROOT / "dream/animations" / FORMAT[name]["file"]).read_bytes())


def seconds_of(model, clip: str) -> float:
    assert clip in model.clips, f"the model has no clip {clip!r}, only {sorted(model.clips)}"
    return float(model.clips[clip][0][-1])


def poses(name: str, clip: str, seconds, **how) -> np.ndarray:
    return np.array([clip_player.enemy_pose_at(name, clip, float(at), **how).joints for at in seconds])


def hit_clips(name: str) -> list[str]:
    found = [clip for clip in clip_player.enemy_clips(name) if "hit" in clip.lower()]
    assert found, f"{name}: no clip of a hit among {clip_player.enemy_clips(name)}"
    return found


def change_of(name: str, first: str, second: str, share: float):
    """A change from one clip to another at `share` of the first, and the two alone over the same frames.

    The frames are 60 a second, from two before the change to .3 s after it, which is past the longest enemy blend.
    """
    model, clips = model_of(name), NAMES[name]
    long_first, long_second = seconds_of(model, clips[first]), seconds_of(model, clips[second])
    switch_at = share * long_first + 2 * measure.FRAME
    if first not in ("attack", "die"):
        switch_at += long_first  # a loop has a frame before every phase, one length in
    times = switch_at + np.arange(-2, 19) * measure.FRAME
    gaits = {"walk", "full"}
    # a change of gait keeps the phase (enemy-gait), every other clip starts at its beginning
    entry = (switch_at / long_first % 1) * long_second if {first, second} <= gaits else 0.0
    alone = times - switch_at + entry
    if second in ("attack", "die"):
        alone = np.maximum(alone, 0.0)
    change = np.array([sample.joints for sample in clip_player.enemy_transition(
        name, clips[first], clips[second], times, switch_at=switch_at)])
    return change, poses(name, clips[first], times), poses(name, clips[second], alone % long_second)


def r172_r177_no_joint_turns_more_than_12_degrees_because_of_a_change_of_clip():
    refused = []
    for name, clips in NAMES.items():
        model = model_of(name)
        joints = measure.skinned_joints(model)
        worst: dict[str, tuple[float, str]] = {}
        changes = [(a, b) for a in ("idle", "walk", "full", "attack") for b in ("idle", "walk", "full", "attack", "die")
                   if a != b]
        for first, second in changes:
            for phase in range(8):
                change, one, other = change_of(name, first, second, phase / 8)
                degrees, frame, joint = measure.added_turn(change, one, other, model.parents, joints)
                ends = np.stack([change[-1], one[-1]])
                assert measure.frame_turns(ends, model.parents)[:, joints].max() > 1.0, \
                    f"{name} {first} to {second} at {phase}/8: .3 s later the pose is still that of {first} alone"
                key = f"{first} to {second}"
                if degrees > worst.get(key, (0.0, ""))[0]:
                    worst[key] = degrees, f"at {phase}/8, frame {frame}, joint {model.joints[joint]}"

        # a hit comes on and goes off: the frame in which it does is a change of clip too
        for clip in hit_clips(name):
            length = seconds_of(model, clip)
            for base in ("idle", "walk", "full"):
                for phase in range(8):
                    at = seconds_of(model, clips[base]) * (1 + phase / 8)
                    around = [at - measure.FRAME, at]
                    plain = poses(name, clips[base], around)
                    on = np.array([plain[0], poses(name, clips[base], [at], hit=clip, hit_seconds=0.0)[0]])
                    off = np.array([poses(name, clips[base], around[:1], hit=clip, hit_seconds=length)[0], plain[1]])
                    for edge, change in (("on", on), ("off", off)):
                        degrees, _, joint = measure.added_turn(change, plain, plain, model.parents, joints)
                        key = f"{clip} {edge} {base}"
                        if degrees > worst.get(key, (0.0, ""))[0]:
                            worst[key] = degrees, f"at {phase}/8, joint {model.joints[joint]}"

        refused += [f"{name} {key}: {degrees:.1f} degrees added in one frame ({where}), limit 12"
                    for key, (degrees, where) in worst.items() if degrees > 12.0]
    assert not refused, "\n".join(refused)


def r173_r177_the_feet_follow_the_ground_and_slide_at_most_half_as_much():
    refused = []
    times = np.arange(0.0, 4.0, 1.0 / measure.CONTACT_RATE)
    for name, clips in NAMES.items():
        model, size, feet = model_of(name), FORMAT[name]["size"], clips["feet"]
        scale = measure.scale_of(model, size)
        for gait, speed, old in GAITS[name]:
            clip = clips[gait]
            samples = [clip_player.enemy_pose_at(name, clip, float(at), speed=speed) for at in times]
            ground = measure.ground_error(np.array([s.ground for s in samples]), times, speed, scale)
            if ground > measure.PIXEL:
                refused.append(f"{name} {clip} at {speed}: the ground is up to {ground:.3f} units from speed times "
                               f"time, limit {measure.PIXEL}")
            paths = measure.sole_paths(model, np.array([s.joints for s in samples]), size, feet)
            slid = measure.slide(paths, speed)
            bound = None if old is None else measure.slide_bound(old, paths, speed)
            limit = "no bound" if bound is None else f"limit {bound:.3f}"
            print(f"  slide {name} {clip} at {speed}: {slid:.3f} of the ground covered ({limit})")
            if bound is not None and slid > bound:
                refused.append(f"{name} {clip} at {speed}: the feet slide {slid:.3f} of the ground covered, "
                               f"{limit} (at 1fbfac0d {old})")
    assert not refused, "\n".join(refused)


def r174_a_hit_moves_the_body_standing_and_running_and_is_no_death():
    refused = []
    seen = 2 * measure.PIXEL  # REQ-4: a movement of 2 px or more is visible
    for name, clips in NAMES.items():
        found = hit_clips(name)
        model = model_of(name)
        scale = measure.scale_of(model, FORMAT[name]["size"])
        standing = measure.skin(model, poses(name, clips["idle"], [0.0]))
        died = measure.skin(model, poses(name, clips["die"], [seconds_of(model, clips["die"])]))
        fall = measure.sink(died, standing, scale)
        assert fall > seen, f"{name}: death lowers the body by only {fall:.3f}, so it cannot be told from a hit"
        full = max(gait["speed"] for gait in FORMAT[name]["gaits"].values())
        for clip in found:
            length = seconds_of(model, clip)
            since = np.arange(0.0, length, measure.FRAME)
            for base, speed in (("idle", None), ("full", full)):
                case = f"{name} {clip} on {base}"
                plain = measure.skin(model, poses(name, clips[base], 1.0 + since, speed=speed))
                struck = measure.skin(model, np.array([clip_player.enemy_pose_at(
                    name, clips[base], float(1.0 + at), speed=speed, hit=clip, hit_seconds=float(at)).joints
                    for at in since]))
                moved = measure.farthest_move(struck, plain, scale)
                if moved < seen:
                    refused.append(f"{case}: the body moves {moved:.3f}, visible from {seen}")
                # half of the fall of death: a reaction that goes deeper reads as the beginning of one
                sunk = measure.sink(struck, plain, scale)
                if sunk > fall / 2:
                    refused.append(f"{case}: the body comes down {sunk:.3f}, limit {fall / 2:.3f} (half of its death)")
                after = 1.0 + length + 0.25
                left = measure.farthest_move(
                    measure.skin(model, poses(name, clips[base], [after], speed=speed, hit=clip,
                                              hit_seconds=length + 0.25)),
                    measure.skin(model, poses(name, clips[base], [after], speed=speed)), scale)
                if left > measure.PIXEL:
                    refused.append(f"{case}: .25 s after the hit the body is still {left:.3f} away, "
                                   f"limit {measure.PIXEL}")
    assert not refused, "\n".join(refused)


def r175_the_blow_of_the_attack_arrives_at_the_strike_of_the_contract():
    refused = []
    for name, clips in NAMES.items():
        model, strike = model_of(name), FORMAT[name]["strike"]
        length = seconds_of(model, clips["attack"])
        times = strike + np.arange(-int(strike / measure.FRAME), int((length - strike) / measure.FRAME) + 1) \
            * measure.FRAME
        scale = measure.scale_of(model, FORMAT[name]["size"])
        part = measure.weighted_to(model, clips["striking"])
        points = measure.skin(model, poses(name, clips["attack"], times), part) * scale
        drawn, farthest, near = measure.blow(points[..., 2].max(axis=1), times, strike)
        print(f"  blow {name}: drawn back to {drawn:.3f}, farthest {farthest:.3f}, at the strike {near:.3f}")
        if farthest - drawn < 2 * measure.PIXEL:
            refused.append(f"{name}: {clips['striking']} goes only {farthest - drawn:.3f} forward after being drawn back")
        if farthest - near > measure.PIXEL:
            refused.append(f"{name}: at {strike} s, a frame either way, {clips['striking']} reaches {near:.3f}; the blow "
                           f"goes on to {farthest:.3f}, limit {measure.PIXEL} less")
    assert not refused, "\n".join(refused)


run(r172_r177_no_joint_turns_more_than_12_degrees_because_of_a_change_of_clip,
    r173_r177_the_feet_follow_the_ground_and_slide_at_most_half_as_much,
    r174_a_hit_moves_the_body_standing_and_running_and_is_no_death,
    r175_the_blow_of_the_attack_arrives_at_the_strike_of_the_contract)
