"""What the feet and the body of a clip do: sliding, the ground, and the shape of a gait.

Lengths are in rig units. The points of the sole and the smallest visible way are those the game is judged by.
"""
NEAR = .006          # a sole point under this height in two samples stands on the ground
DOWN = .025          # a foot whose lowest point is under this height is down
VISIBLE = .05        # two pixels of the figure on screen


def sample(clip, rig, rate=240):
    """The clip played at `rate` samples a second: joint matrices and the points of both soles."""
    raise NotImplementedError("clips.measure: sample")


def slide(motion, speed):
    """The largest movement over the ground of a standing sole point, per second, with `speed` rig units/s of travel."""
    raise NotImplementedError("clips.measure: slide")


def depth(motion):
    """The height of the lowest sole point in any sample; negative is below the ground."""
    raise NotImplementedError("clips.measure: depth")


def float_height(motion, contacts):
    """For each foot the greatest height of its lowest point while `contacts` says it stands."""
    raise NotImplementedError("clips.measure: float_height")


def knee_lift(motion, side):
    raise NotImplementedError("clips.measure: knee_lift")


def heel_first(motion, side):
    raise NotImplementedError("clips.measure: heel_first")


def toe_last(motion, side):
    raise NotImplementedError("clips.measure: toe_last")


def pelvis_way(motion):
    """The way of the pelvis from side to side and up and down."""
    raise NotImplementedError("clips.measure: pelvis_way")


def counter_turn(motion):
    raise NotImplementedError("clips.measure: counter_turn")


def swing(motion, joint):
    """The largest turn of the joint in the world against the first sample, in degrees."""
    raise NotImplementedError("clips.measure: swing")


def sharpest_corner(motion, joint):
    """The largest change of the joint's turning speed within two samples, as a share of the range of that speed."""
    raise NotImplementedError("clips.measure: sharpest_corner")
