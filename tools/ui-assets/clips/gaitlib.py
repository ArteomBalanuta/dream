"""The generator of gaits and keyed clips: feet are placed first and the legs follow them.

Lengths are read from the rig, so a change of its proportions means regenerating, not redrawing.
"""


def gait(name, row, rig):
    """One cycle of a gait as ClipData; `row` holds the numbers in which it differs from the default gait."""
    raise NotImplementedError("clips.gaitlib: gait")


def keyed(name, poses, rig, keys):
    """A closed loop through keyed poses of body channels as ClipData."""
    raise NotImplementedError("clips.gaitlib: keyed")
