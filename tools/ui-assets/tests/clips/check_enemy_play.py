"""The enemies are posed as their files have them: keys, speed, a hit on top and the change between two clips.

Usage: python check_enemy_play.py [--full] [--only PATTERN]

The poses are held against matrices this check composes itself from ArtKit's read_enemy and clip_format.json.
"""
import argparse
import fnmatch
import math
import sys
from functools import cache
from pathlib import Path

GATE = "quick"

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import numpy as np  # noqa: E402

from clips import enemyplay  # noqa: E402
from contracts import artkit as kit  # noqa: E402

FORMAT = kit.contract("clip_format")
ENEMIES = FORMAT["enemies"]
MODELS = ("wolf", "hound", "skeleton")
# model -> (idle, walk, full speed, attack, death), the names in its file
NAMES = {
    "wolf": ("AnimalArmature|Idle", "AnimalArmature|Walk", "AnimalArmature|Gallop", "AnimalArmature|Attack",
             "AnimalArmature|Death"),
    "hound": ("idle", "walk", "gallop", "attack", "die"),
    "skeleton": ("idle", "walk", "walk", "attack", "die"),      # its file ships no run yet
}
CLOSE = 1e-6
FULL = False


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def close(got, expected, message, tolerance=CLOSE):
    got, expected = np.asarray(got, float), np.asarray(expected, float)
    expect(got.shape == expected.shape, f"{message}: shape {got.shape}, expected {expected.shape}")
    worst = float(np.max(np.abs(got - expected), initial=0.0))
    expect(worst <= tolerance, f"{message}: off by {worst:.3g}")


# the reference -----------------------------------------------------------------------------------

@cache
def model_of(name):
    return kit.read_enemy(kit.shipped("animations/" + ENEMIES[name]["file"]))


def rotation(quat):
    x, y, z, w = np.asarray(quat, float) / np.linalg.norm(quat)
    return np.array(((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)),
                     (2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)),
                     (2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y))))


def locals_of(model, joints):
    """Each joint's matrix against its parent, from matrices against the model."""
    return np.array([joints[j] if p < 0 else np.linalg.solve(joints[p], joints[j]) for j, p in enumerate(model.parents)])


def worlds_of(model, local):
    out = np.empty_like(local)
    for j, parent in enumerate(model.parents):          # parents come first
        out[j] = local[j] if parent < 0 else out[parent] @ local[j]
    return out


def turns_of(model, joints):
    """(J,3,3) each joint's turn against its parent, without its scale."""
    local = locals_of(model, joints)[:, :3, :3]
    return local / np.linalg.norm(local, axis=1, keepdims=True)


def keyed(model, clip, key):
    """The pose of one key: the joint's own track where it has one, else its rest."""
    _, turns, positions = model.clips[clip]
    local = locals_of(model, model.rest)
    for j, name in enumerate(model.joints):
        if name in turns:
            local[j, :3, :3] = rotation(turns[name][key]) * np.linalg.norm(local[j, :3, :3], axis=0)
        if name in positions:
            local[j, :3, 3] = positions[name][key]
    return worlds_of(model, local)


def angle(a, b):
    """Degrees between turns, (J,)."""
    step = np.swapaxes(a, -1, -2) @ b
    skew = np.stack([step[..., 2, 1] - step[..., 1, 2], step[..., 0, 2] - step[..., 2, 0],
                     step[..., 1, 0] - step[..., 0, 1]], axis=-1)
    return np.degrees(np.arctan2(np.linalg.norm(skew, axis=-1), np.trace(step, axis1=-1, axis2=-2) - 1.0))


def scale_of(name):
    """World units in one model unit: the enemy's size is the height of its mesh at rest."""
    model = model_of(name)
    mesh = model.mesh
    matrices = model.rest @ model.inverse_bind
    points = np.c_[mesh.positions, np.ones(len(mesh.positions))]
    height = np.ptp(np.einsum("vk,vkij,vj->vi", mesh.weights.weights, matrices[mesh.weights.joints], points)[:, 1])
    return ENEMIES[name]["size"] / height


def length(name, clip):
    return float(model_of(name).clips[clip][0][-1])


def own_speed(name, clip):
    return next((g["speed"] for g in ENEMIES[name]["gaits"].values() if g["clip"] == clip), 0.0)


def pose(name, clip, seconds, **how):
    return enemyplay.enemy_pose_at(name, clip, seconds, **how).joints


def smooth(u):
    u = min(max(u, 0.0), 1.0)
    return u * u * (3 - 2 * u)


def part_of_the_way(model, got, start, end, share, message):
    """Every joint of `got` has gone `share` of the way from the pose `start` to the pose `end`."""
    a, b, c = turns_of(model, start), turns_of(model, end), turns_of(model, got)
    whole = angle(a, b)
    close(angle(a, c), share * whole, f"{message}: turn from the first", 1e-3)
    close(angle(c, b), (1 - share) * whole, f"{message}: turn to the second", 1e-3)
    moved = [locals_of(model, m)[:, :3, 3] for m in (start, end, got)]
    close(moved[2], (1 - share) * moved[0] + share * moved[1], f"{message}: positions", 1e-5)


# cases -------------------------------------------------------------------------------------------

def clips_are_those_of_the_file():
    for name in MODELS:
        expect(sorted(enemyplay.enemy_clips(name)) == sorted(model_of(name).clips), f"{name}: clips")


def keys_are_posed_as_the_file_has_them():
    for name in MODELS:
        model = model_of(name)
        for clip in NAMES[name]:
            times = model.clips[clip][0]
            # the last key of a loop is the first again, so it is left to the one-shots
            keys = range(len(times) - 1) if FULL else sorted({0, len(times) // 3, len(times) - 2})
            for key in keys:
                sample = enemyplay.enemy_pose_at(name, clip, float(times[key]))
                expect(sample.joints.shape == (len(model.joints), 4, 4) and sample.joints.dtype == np.float64,
                       f"{name} {clip}: joints of shape {sample.joints.shape}")
                close(sample.joints, keyed(model, clip, key), f"{name} {clip} key {key}", 1e-5)


def between_keys_the_turn_goes_the_short_way():
    for name in MODELS:
        model = model_of(name)
        for clip in NAMES[name]:
            times = model.clips[clip][0]
            got = pose(name, clip, float(times[0] + times[1]) / 2)
            part_of_the_way(model, got, keyed(model, clip, 0), keyed(model, clip, 1), 0.5, f"{name} {clip}")


def loops_wrap_and_one_shots_hold():
    for name in MODELS:
        model = model_of(name)
        idle, walk, full, attack, death = NAMES[name]
        for clip in (idle, walk, full):
            at = 0.3 * length(name, clip)
            close(pose(name, clip, at + 2 * length(name, clip)), pose(name, clip, at), f"{name} {clip} wraps", 1e-5)
        for clip in (attack, death):
            last = keyed(model, clip, len(model.clips[clip][0]) - 1)
            close(pose(name, clip, length(name, clip)), last, f"{name} {clip} ends on its last key", 1e-5)
            close(pose(name, clip, length(name, clip) + 1.0), last, f"{name} {clip} stays there", 1e-5)
            close(pose(name, clip, -0.5), keyed(model, clip, 0), f"{name} {clip} before it starts", 1e-5)


def the_ground_moves_by_speed_times_time():
    for name in MODELS:
        idle, walk, full, attack, _ = NAMES[name]
        scale = scale_of(name)
        for clip in (walk, full):
            for speed in (None, 0.0, 2.0):
                travelled = (own_speed(name, clip) if speed is None else speed) * 1.7
                ground = enemyplay.enemy_pose_at(name, clip, 1.7, speed=speed).ground
                close(ground, (0.0, 0.0, travelled / scale), f"{name} {clip} at {speed}", 1e-6)
        for clip in (idle, attack):
            for speed in (None, 2.0):
                close(enemyplay.enemy_pose_at(name, clip, 1.7, speed=speed).ground, (0, 0, 0),
                      f"{name} {clip} at {speed} does not move")


def a_gait_plays_at_the_rate_of_its_speed():
    for name in ("hound", "skeleton"):
        low, high = ENEMIES[name]["playback"]
        for clip in NAMES[name][1:3]:
            own = own_speed(name, clip)
            close(pose(name, clip, 0.2, speed=own), pose(name, clip, 0.2), f"{name} {clip} at its own speed")
            for factor, rate in ((1.3, 1.3), (0.8, 0.8), (10.0, high), (0.0, low)):
                close(pose(name, clip, 0.2, speed=factor * own), pose(name, clip, 0.2 * rate),
                      f"{name} {clip} at {factor} of its speed")
        idle = NAMES[name][0]
        close(pose(name, idle, 0.2, speed=9.0), pose(name, idle, 0.2), f"{name}: an idle keeps its rate")


def the_wolf_widens_its_leg_swing_beyond_its_fastest_rate():
    model, numbers = model_of("wolf"), ENEMIES["wolf"]
    high, most = numbers["playback"][1], numbers["widen"]["max"]
    legs = np.array([name in numbers["widen"]["joints"] for name in model.joints])
    clip = NAMES["wolf"][2]
    own, times = own_speed("wolf", clip), model.clips[clip][0]
    for beyond, widened in ((1.2, 1.2), (3.0, most)):
        # the mean turn of each joint over the keys, which the widening swings about
        keys = np.array([turns_of(model, keyed(model, clip, k)) for k in range(len(times) - 1)])
        u, _, vt = np.linalg.svd(keys.sum(axis=0))
        mean = u @ vt
        swung = []
        for key in range(len(times) - 1):
            at = float(times[key]) / high
            got = turns_of(model, pose("wolf", clip, at, speed=own * high * beyond))
            plain = turns_of(model, keyed(model, clip, key))
            close(got[~legs], plain[~legs], f"at {beyond}: a joint that is no leg", 1e-5)
            moving = legs & (angle(mean, plain) > 3.0)
            swung += list(angle(mean, got)[moving] / angle(mean, plain)[moving])
        expect(swung, "no leg swings at all")
        # the mean of quaternions and the mean of matrices differ a little
        close(np.median(swung), widened, f"swing at {beyond} of the fastest rate", 0.03)
    close(pose("wolf", clip, 0.1, speed=own * high), pose("wolf", clip, 0.1 * high), "up to the fastest rate: as keyed",
          1e-5)


def a_hit_is_laid_on_top():
    model = model_of("wolf")
    idle, _, full, attack, _ = NAMES["wolf"]
    hit = "AnimalArmature|Idle_HitReact_Left"
    fade, whole = FORMAT["blends"]["enemy-hit"]["seconds"], length("wolf", hit)
    first = keyed(model, hit, 0)
    for base, speed in ((idle, None), (full, own_speed("wolf", full)), (attack, None)):
        plain = pose("wolf", base, 0.25, speed=speed)
        for seconds in (-0.1, 0.0, whole, whole + 0.25):
            close(pose("wolf", base, 0.25, speed=speed, hit=hit, hit_seconds=seconds), plain,
                  f"{base}: no hit at {seconds}", 1e-5)
        key = len(model.clips[hit][0]) // 2
        at = float(model.clips[hit][0][key])
        for seconds, weight in ((at, 1.0), (fade / 2, 0.5), (whole - fade / 4, smooth(0.25))):
            got = pose("wolf", base, 0.25, speed=speed, hit=hit, hit_seconds=seconds)
            then = pose("wolf", hit, seconds)
            added = angle(turns_of(model, first), turns_of(model, then))
            close(angle(turns_of(model, plain), turns_of(model, got)), weight * added, f"{base}: turn added", 1e-3)
            moved = [locals_of(model, m)[:, :3, 3] for m in (plain, got, first, then)]
            close(moved[1] - moved[0], weight * (moved[3] - moved[2]), f"{base}: travel added", 1e-5)
            if weight == 1.0:
                close(turns_of(model, got),
                      turns_of(model, plain) @ np.swapaxes(turns_of(model, first), 1, 2) @ turns_of(model, then),
                      f"{base}: the difference from the first key, on the joint's own axes", 1e-5)


def a_change_is_the_first_clip_then_the_second():
    for name in MODELS:
        model = model_of(name)
        idle, walk, full, attack, death = NAMES[name]
        # first, second, blend of the table
        for first, second, blend in ((idle, walk, "enemy-idle"), (walk, full, "enemy-gait"), (full, idle, "enemy-idle"),
                                     (full, attack, "enemy-bite-in"), (attack, idle, "enemy-bite-out"),
                                     (attack, death, "enemy-death"), (walk, death, "enemy-death")):
            row = FORMAT["blends"][blend]
            over, switch = row["seconds"], 0.37
            since = np.array([-0.1, 0.0, over / 4, over / 2, over, over + 0.3])
            asked = switch + since
            kept = asked.copy()
            changed = enemyplay.enemy_transition(name, first, second, asked, switch_at=switch)
            close(asked, kept, "the moments asked for are left as they were", 0.0)
            expect(len(changed) == len(since), f"{name}: {len(changed)} poses for {len(since)} moments")
            entry = switch / length(name, first) % 1 * length(name, second) if row["matchPhase"] else 0.0
            for sample, t, tau in zip(changed, asked, since):
                one, two = pose(name, first, float(t)), pose(name, second, float(entry + max(tau, 0.0)))
                label = f"{name} {first} to {second} {tau:+.3f} s"
                if tau <= 0:
                    close(sample.joints, one, label, 1e-5)
                elif tau >= over - 1e-9:
                    close(sample.joints, two, label, 1e-5)
                else:
                    part_of_the_way(model, sample.joints, one, two, smooth(tau / over), label)


def a_change_of_clip_keeps_the_ground_under_the_feet():
    for name in MODELS:
        idle, walk, full, attack, _ = NAMES[name]
        scale, switch = scale_of(name), 0.5
        seconds = switch + np.arange(-6, 25) / 120
        for first, second, blend in ((walk, full, "enemy-gait"), (full, idle, "enemy-idle"), (idle, walk, "enemy-idle")):
            over = FORMAT["blends"][blend]["seconds"]
            before, after = own_speed(name, first), own_speed(name, second)
            for speed in (None, 2.0):
                ground = np.array([s.ground for s in enemyplay.enemy_transition(
                    name, first, second, seconds, switch_at=switch, speed=speed)])
                one = before if speed is None or before == 0 else speed
                two = after if speed is None or after == 0 else speed
                fine = np.linspace(0.0, seconds[-1], 200001)
                rate = np.array([one + (two - one) * smooth((t - switch) / over) for t in fine])
                way = np.r_[0.0, np.cumsum((rate[1:] + rate[:-1]) / 2 * np.diff(fine))]
                close(ground[:, 2] * scale, np.interp(seconds, fine, way), f"{name} {first} to {second} at {speed}",
                      1e-4)
                close(ground[:, :2], np.zeros((len(seconds), 2)), "the ground moves only ahead")
        # a gait at a given speed keeps that rate on both sides of the change
        got = enemyplay.enemy_transition(name, walk, full, np.array([switch + 1.0]), switch_at=switch,
                                         speed=2 * own_speed(name, walk))[0]
        rates = [min(2 * own_speed(name, walk) / own_speed(name, clip), ENEMIES[name]["playback"][1])
                 for clip in (walk, full)]
        entry = switch * rates[0] / length(name, walk) % 1 * length(name, full)
        if name != "wolf":
            close(got.joints, pose(name, full, entry + rates[1] * 1.0), f"{name}: phase and rate after the change", 1e-5)


def unknown_names_are_refused():
    calls = [lambda: enemyplay.enemy_clips("boar"), lambda: enemyplay.enemy_pose_at("boar", "idle", 0.0),
             lambda: enemyplay.enemy_pose_at("hound", "fly", 0.0),
             lambda: enemyplay.enemy_pose_at("hound", "idle", 0.0, hit="fly"),
             lambda: enemyplay.enemy_transition("hound", "idle", "fly", np.array([0.0]), switch_at=0.0),
             lambda: enemyplay.enemy_transition("hound", "fly", "idle", np.array([0.0]), switch_at=0.0),
             lambda: enemyplay.enemy_pose_at("hound", "idle", math.nan),
             lambda: enemyplay.enemy_pose_at("hound", "walk", 0.0, speed=-1.0)]
    for number, call in enumerate(calls):
        try:
            call()
        except ValueError:
            continue
        raise AssertionError(f"call {number} is not refused")


CASES = [clips_are_those_of_the_file, keys_are_posed_as_the_file_has_them, between_keys_the_turn_goes_the_short_way,
         loops_wrap_and_one_shots_hold, the_ground_moves_by_speed_times_time, a_gait_plays_at_the_rate_of_its_speed,
         the_wolf_widens_its_leg_swing_beyond_its_fastest_rate, a_hit_is_laid_on_top,
         a_change_is_the_first_clip_then_the_second, a_change_of_clip_keeps_the_ground_under_the_feet,
         unknown_names_are_refused]


def main():
    global FULL
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="every key")
    parser.add_argument("--only", metavar="PATTERN", help="the cases whose names match")
    options = parser.parse_args()
    FULL = options.full
    cases = [c for c in CASES if options.only is None or fnmatch.fnmatchcase(c.__name__, options.only)]
    if not cases:
        print(f"check_enemy_play: no case matches {options.only!r}")
        return 2
    problems = 0
    for case in cases:
        try:
            case()
        except Exception as error:
            problems += 1
            print(f"FAIL {case.__name__}: {type(error).__name__}: {' '.join(str(error).split())[:300]}")
    print(f"check_enemy_play: {problems} problems, {len(cases)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
