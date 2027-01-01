"""What the feet and the body of a clip do: sliding, the ground, and the shape of a gait.

Lengths are in rig units, the figure faces +Z and its left is +X. The points of the sole and the smallest visible way
are those the game is judged by.
"""
from typing import NamedTuple

import numpy as np

from contracts import artkit as kit

NEAR = .006          # a sole point under this height in two samples stands on the ground
DOWN = .025          # a foot whose lowest point is under this height is down
VISIBLE = .05        # two pixels of the figure on screen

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


def pelvis_way(motion):
    """The way of the pelvis from side to side and up and down."""
    place = _place(motion, "pelvis")
    return float(np.ptp(place[:, 0])), float(np.ptp(place[:, 1]))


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
