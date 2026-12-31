"""R056: the figure has a neck that joins the head."""
import numpy as np

import _body as body
from _accept import run

REQUIREMENTS = ("R056",)


JOINED = (2.0, 2.45)      # from below the neck joint (2.12) to inside the head (joint 2.25)
NECK_FROM = 2.2           # above the slope of the shoulders, one third of the way from the neck joint to the chin


def the_neck_joins_chest_and_head():
    points, faces = body.body()
    faults = []
    for y in np.arange(*JOINED, .01):
        middle = body.central(points, faces, y)
        if middle is None:
            faults.append(f"R056 human.glb: nothing between chest and head at height {y:.2f}")
        elif not middle[2]:
            faults.append(f"R056 human.glb: the surface is open at height {y:.2f}")
    assert not faults, "\n".join(faults[:20])


def the_neck_is_one_column_no_wider_than_the_head():
    points, faces = body.body()
    under = body.chin(points, faces) - .02
    head = max(body.span(points, faces, under + .04, float(points[:, 1].max())))
    heights = np.arange(NECK_FROM, max(under, NECK_FROM + .03), .01)
    faults = []
    for y in heights:
        loops = body.clusters(points, faces, y)
        if len(loops) != 1:
            faults.append(f"R056 human.glb: {len(loops)} outlines at height {y:.2f}, one neck expected")
        elif loops[0][1][0] - loops[0][0][0] > head:
            faults.append(f"R056 human.glb: {loops[0][1][0] - loops[0][0][0]:.3f} wide at height {y:.2f}, "
                          f"wider than the head ({head:.3f})")
    assert not faults, "\n".join(faults[:20])

run(body.self_check, the_neck_joins_chest_and_head, the_neck_is_one_column_no_wider_than_the_head)
