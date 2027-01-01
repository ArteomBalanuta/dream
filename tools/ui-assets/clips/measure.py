"""What the feet and the body of a clip do: sliding, the ground, and the shape of a gait.

Lengths are in rig units, the figure faces +Z and its left is +X. The points of the sole and the smallest visible way
are those the game is judged by.
"""
from typing import NamedTuple

import numpy as np

from clips import gaitlib
from contracts import artkit as kit

NEAR = .006          # a sole point under this height in two samples stands on the ground
DOWN = .025          # a foot whose lowest point is under this height is down
VISIBLE = .05        # two pixels of the figure on screen
KNEE_DOWN = .13      # a knee joint under this height touches the ground

# heel, inner ball, outer ball and tip of the left boot in the rest pose; the right one mirrors x
SOLE = (("foot", (.155, 0, -.08)), ("toe", (.12, 0, .13)), ("toe", (.215, 0, .13)), ("toe", (.17, 0, .18)))
FEET = {"left": "l", "right": "r"}


class Motion(NamedTuple):
    rig: object
    times: np.ndarray            # (N,) seconds, one cycle; the last sample equals the first
    joints: np.ndarray           # (N,J,4,4)
    soles: dict                  # side -> (N,4,3)
    seconds: float


def sample(clip, rig, rate=240):
    """The clip played at `rate` samples a second: joint matrices and the points of both soles."""
    seconds = float(clip.times[-1])
    times = np.linspace(0, seconds, int(round(seconds * rate)) + 1)
    at = np.clip(np.searchsorted(clip.times, times, "right") - 1, 0, len(clip.times) - 2)
    share = ((times - clip.times[at]) / (clip.times[at + 1] - clip.times[at]))[:, None]
    turns = {}
    for joint, keys in clip.rotations.items():
        a, b = keys[at], keys[at + 1]
        dot = (a * b).sum(1, keepdims=True)
        b = np.where(dot < 0, -b, b)
        angle = np.arccos(np.clip(np.abs(dot), 0, 1))
        sine = np.sin(angle)
        near = sine < 1e-6
        sine = np.where(near, 1, sine)
        turns[joint] = (np.where(near, 1 - share, np.sin((1 - share) * angle) / sine) * a
                        + np.where(near, share, np.sin(share * angle) / sine) * b)
    pelvis = clip.pelvis[at] + (clip.pelvis[at + 1] - clip.pelvis[at]) * share
    joints = np.stack([kit.pose(rig, {joint: q[i] for joint, q in turns.items()}, pelvis=pelvis[i])
                       for i in range(len(times))])
    soles = {}
    for side, mirror in (("l", 1), ("r", -1)):
        points = []
        for joint, place in SOLE:
            index = rig.joints.index(f"{joint}-{side}")
            local = np.array(place) * (mirror, 1, 1) - rig.rest[index, :3, 3]
            points.append(joints[:, index, :3, :3] @ local + joints[:, index, :3, 3])
        soles[side] = np.stack(points, 1)
    return Motion(rig, times, joints, soles, seconds)


def slide(motion, speed, frame=1 / 60):
    """The largest movement over the ground of a standing sole point, per second, with `speed` rig units/s of travel.
    It is taken between two frames of the game, begun at every sample."""
    step = motion.times[1]
    lag = max(1, int(round(frame / step)))
    worst = 0.
    for points in motion.soles.values():
        first = points[:-1]                                    # the last sample repeats the first
        later = np.roll(first, -lag, axis=0)
        moved = later - first
        moved[..., 2] += speed * step * lag
        stands = (first[..., 1] < NEAR) & (later[..., 1] < NEAR)
        worst = max(worst, float((np.hypot(moved[..., 0], moved[..., 2])[stands] / (step * lag)).max(initial=0)))
    return worst


def depth(motion):
    """The height of the lowest sole point in any sample; negative is below the ground."""
    return float(min(points[..., 1].min() for points in motion.soles.values()))


def float_height(motion, contacts):
    """For each foot the greatest height of its lowest point while `contacts` says it stands."""
    phase = motion.times / motion.seconds
    out = {}
    for foot, stances in contacts.items():
        stands = np.zeros(len(phase), bool)
        for start, end in stances:
            stands |= ((phase - start) % 1 <= end - start + 1e-9)
        out[foot] = float(motion.soles[FEET[foot]][stands, :, 1].min(1).max())
    return out


def _place(motion, joint):
    return motion.joints[:, motion.rig.joints.index(joint), :3, 3]


def leg_gap(motion):
    """The least distance between the middle lines of the two legs, each from the middle of the thigh to the ankle, in
    rig units. A leg is about .13 thick there: closer than that, one goes through the other."""
    along = np.linspace(0, 1, 25)[:, None]

    def leg(side):
        hip, knee, ankle = (_place(motion, f"{part}-{side}")[:, None] for part in ("thigh", "shin", "foot"))
        return np.concatenate([hip + (knee - hip) * along[12:], knee + (ankle - knee) * along], 1)

    return float(min(np.linalg.norm(one[:, None] - other[None], axis=2).min()
                     for one, other in zip(leg("l"), leg("r"))))


def _down(motion, side):
    return motion.soles[side][..., 1].min(1) <= DOWN


def knee_lift(motion, side):
    """How much higher the knee comes against its hip in the swing than it mostly is while the foot is down."""
    height = _place(motion, f"shin-{side}")[:, 1] - _place(motion, f"thigh-{side}")[:, 1]
    down = _down(motion, side)
    if down.all() or not down.any():
        return float("nan")
    return float(height[~down].max() - np.median(height[down]))


def heel_first(motion, side):
    """The least height of the tip of the toe above the heel in a sample in which the foot lands."""
    down, points = _down(motion, side)[:-1], motion.soles[side][:-1]
    lands = down & ~np.roll(down, 1)
    return float((points[lands, 3, 1] - points[lands, 0, 1]).min()) if lands.any() else float("nan")


def toe_last(motion, side):
    """The least height of the heel above the tip of the toe in the last sample before the foot is lifted."""
    down, points = _down(motion, side)[:-1], motion.soles[side][:-1]
    leaves = down & ~np.roll(down, -1)
    return float((points[leaves, 0, 1] - points[leaves, 3, 1]).min()) if leaves.any() else float("nan")


def pelvis_way(motion, direction=0.):
    """The way of the pelvis from side to side of a travel towards `direction` degrees, and up and down."""
    place = _place(motion, "pelvis")
    angle = np.radians(direction)
    across = place[:, 0] * np.cos(angle) - place[:, 2] * np.sin(angle)
    return float(np.ptp(across)), float(np.ptp(place[:, 1]))


def counter_turn(motion):
    """How far a shoulder goes forward and back against the hips, against the legs: positive when the left shoulder
    leads while the right foot does."""
    def ahead(joint):
        return _place(motion, f"{joint}-l")[:, 2] - _place(motion, f"{joint}-r")[:, 2]

    def width(joint):
        index = motion.rig.joints.index
        return abs(motion.rig.rest[index(f"{joint}-l"), 0, 3] - motion.rig.rest[index(f"{joint}-r"), 0, 3])

    twist = (ahead("upperarm") - width("upperarm") / width("thigh") * ahead("thigh"))[:-1]
    order = np.argsort(ahead("foot")[:-1])
    quarter = len(order) // 4
    return float((twist[order[:quarter]].mean() - twist[order[-quarter:]].mean()) / 2)


def _turns(motion, joint):
    return motion.joints[:, motion.rig.joints.index(joint), :3, :3]


def _vectors(rotations):
    """Axis times angle in radians of small turns."""
    skew = np.stack([rotations[:, 2, 1] - rotations[:, 1, 2], rotations[:, 0, 2] - rotations[:, 2, 0],
                     rotations[:, 1, 0] - rotations[:, 0, 1]], 1) / 2
    sine = np.linalg.norm(skew, axis=1, keepdims=True)
    angle = np.arctan2(sine, (np.trace(rotations, axis1=1, axis2=2)[:, None] - 1) / 2)
    return skew * np.where(sine > 1e-9, angle / np.where(sine > 1e-9, sine, 1), 1)


def swing(motion, joint):
    """The largest turn of the joint in the world against the first sample, in degrees."""
    turns = _turns(motion, joint)
    trace = np.einsum("ab,nab->n", turns[0], turns)
    return float(np.degrees(np.arccos(np.clip((trace - 1) / 2, -1, 1))).max())


def sharpest_corner(motion, joint):
    """The largest change of the joint's turning speed within two samples, as a share of the range of that speed."""
    turns = _turns(motion, joint)
    speeds = _vectors(np.swapaxes(turns[:-1], 1, 2) @ turns[1:])
    spread = np.linalg.norm(speeds[:, None] - speeds[None], axis=2).max()
    corner = np.linalg.norm(speeds[2:] - speeds[:-2], axis=1).max()
    return float(corner / spread) if spread > 0 else float("nan")


# one clip in time --------------------------------------------------------------------------------------

def turned(motion, degrees):
    """The motion with its soles turned so that a travel towards `degrees`, positive to the left, runs along +Z: the
    way `slide` measures."""
    angle = np.radians(-degrees)
    turn = np.array([[np.cos(angle), 0, np.sin(angle)], [0, 1, 0], [-np.sin(angle), 0, np.cos(angle)]])
    return motion._replace(soles={side: points @ turn.T for side, points in motion.soles.items()})


def _tracks(clip):
    """(joint names, turns (keys, joints, 4)) of a clip."""
    names = sorted(clip.rotations)
    return names, np.stack([clip.rotations[name] for name in names], 1)


def _poses(clip, names, seconds):
    """The turns of `names` at many times, (times, joints, 4): a loop wraps, any other clip stops at its ends, and a
    joint without a track rests."""
    own, turns = _tracks(clip)
    length = float(clip.times[-1])
    seconds = np.asarray(seconds, float)
    if clip.meta["kind"] == "loop":
        seconds = seconds % length
    seconds = np.clip(seconds, 0, length)
    at = np.clip(np.searchsorted(clip.times, seconds, "right") - 1, 0, len(clip.times) - 2)
    share = ((seconds - clip.times[at]) / (clip.times[at + 1] - clip.times[at]))[:, None, None]
    sampled = gaitlib.slerp(turns[at], turns[at + 1], share)
    out = np.tile([0., 0, 0, 1], (len(seconds), len(names), 1))
    for i, name in enumerate(names):
        if name in own:
            out[:, i] = sampled[:, own.index(name)]
    return out


def _turned_between(turns):
    """Degrees each joint turns from each pose to the next, (times - 1, joints)."""
    dot = np.abs((turns[1:] * turns[:-1]).sum(-1))
    return np.degrees(2 * np.arccos(np.clip(dot, 0, 1)))


def _worst(values, names):
    at = np.unravel_index(np.argmax(values), values.shape)
    return float(values[at]), names[at[-1]]


def joint_step(clip, frame=1 / 60):
    """(degrees, joint) of the largest turn a joint makes against its parent within one frame of the game."""
    names = sorted(clip.rotations)
    seconds = float(clip.times[-1])
    starts = np.arange(0, seconds if clip.meta["kind"] == "loop" else max(seconds - frame, 0) + 1e-9, frame / 4)
    pairs = np.stack([_poses(clip, names, starts), _poses(clip, names, starts + frame)])
    return _worst(_turned_between(pairs)[0], names)


def change_step(first, second, at, fade, offset, follow=False, frame=1 / 60):
    """(degrees, joint) by which a joint turns in one frame of a cross-fade beyond the larger of the turns the two
    clips make by themselves (motion.md 6). The fade begins at `at` seconds of `first` and takes `fade` seconds;
    `second` is then at `offset` seconds. With `follow` the old clip goes on at the new one's rate, so that both keep one
    stride phase. A gait that gives way to a standing clip has no way gone and stays where it was. No foot rule, lean or lag
    of the arms."""
    names = sorted(set(first.rotations) | set(second.rotations))
    count = int(np.ceil(fade / frame)) + 1
    worst = 0., ""
    for sub in (0., .5):                    # the change need not fall on a frame
        since = (np.arange(-1, count + 1) + sub) * frame
        if follow:
            old_times = at + since * np.where(since < 0, 1, float(first.times[-1]) / float(second.times[-1]))
        elif "speed" in first.meta and "speed" not in second.meta:
            old_times = np.minimum(at + since, at)
        else:
            old_times = at + since
        old = _poses(first, names, old_times)
        new = _poses(second, names, offset + np.maximum(since, 0))
        alone = _turned_between(_poses(first, names, at + since))
        weight = np.clip(np.maximum(since, 0) / fade, 0, 1) if fade > 0 else np.ones_like(since)
        weight = weight * weight * (3 - 2 * weight)
        mixed = np.where((since < 0)[:, None, None], old, gaitlib.slerp(old, new, weight[:, None, None]))
        beyond = _turned_between(mixed) - np.maximum(alone, _turned_between(new))
        worst = max(worst, _worst(beyond, names))
    return worst


def breath(motion, height, world_height):
    """The least way of the chest and the shoulders over any 5 s and any 1 s of a loop, as a share of what the game
    asks of it: two pixels in 5 s, a tenth of a pixel in 1 s (R163)."""
    index = motion.rig.joints.index
    spine = index("spine2")
    local = np.array([0, 1.85, .22]) - motion.rig.rest[spine, :3, 3]
    points = np.stack([motion.joints[:, spine, :3, :3] @ local + motion.joints[:, spine, :3, 3],
                       _place(motion, "upperarm-l"), _place(motion, "upperarm-r")], 1)[:-1]
    rate = (len(motion.times) - 1) / motion.seconds
    loop = np.concatenate([points] * (int(np.ceil(5 / motion.seconds)) + 1))
    out = []
    for seconds, least in ((5, VISIBLE), (1, VISIBLE / 20)):
        window = int(round(seconds * rate))
        out.append(min(np.linalg.norm(loop[f:f + window] - loop[f], axis=2).max() for f in range(len(points))) / least)
    return tuple(float(share) for share in out)


class Fall(NamedTuple):
    speeds: tuple       # rig units/s of the hips in each third of the fall
    rise: float         # the most the hips go up between two samples of the fall
    knees_down: float   # the speed of the hips, rig units/s, when the first knee is on the ground
    seconds: float      # from the start of the clip to the ground


def fall(motion, pixel=.025):
    """How the hips go to the ground in a clip that ends lying."""
    height = _place(motion, "pelvis")[:, 1]
    ground = int(np.argmax(height <= height[-1] + pixel))
    start = int(np.nonzero(height[:ground + 1] >= height[0] - pixel)[0].max())
    rate = (len(motion.times) - 1) / motion.seconds
    third = (ground - start) // 3
    ends = (start, start + third, start + 2 * third, ground)
    speeds = tuple(float((height[a] - height[b]) / (b - a) * rate) for a, b in zip(ends, ends[1:]))
    knees = np.minimum(_place(motion, "shin-l")[:, 1], _place(motion, "shin-r")[:, 1])
    down = np.nonzero(knees[:ground + 1] <= KNEE_DOWN)[0]
    knee_speed = float((height[down[0] - 1] - height[down[0] + 1]) / 2 * rate) if len(down) else float("nan")
    return Fall(speeds, float(np.diff(height[start:ground + 1]).max(initial=0)), knee_speed, ground / rate)


def toe_first(motion, side):
    """`heel_first` for a step backwards: the least height of the heel above the tip of the toe as a foot lands."""
    down, points = _down(motion, side)[:-1], motion.soles[side][:-1]
    lands = down & ~np.roll(down, 1)
    return float((points[lands, 0, 1] - points[lands, 3, 1]).min()) if lands.any() else float("nan")


def heel_last(motion, side):
    """`toe_last` for a step backwards: the least height of the tip of the toe above the heel as a foot is lifted."""
    down, points = _down(motion, side)[:-1], motion.soles[side][:-1]
    leaves = down & ~np.roll(down, -1)
    return float((points[leaves, 3, 1] - points[leaves, 0, 1]).min()) if leaves.any() else float("nan")
