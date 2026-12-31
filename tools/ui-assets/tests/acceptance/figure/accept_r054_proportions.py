"""R054: the figure has human, heroic proportions with a tapered torso."""
import numpy as np

import _body as body
from _accept import run

REQUIREMENTS = ("R054",)


HEADS = (7.0, 8.5)        # chosen: heads in the height, from a tall human to a heroic figure
TAPER = 1.3               # chosen: shoulders at least this many times the waist, which reads as a V at 40 px a unit
SHOULDERS = (1.85, 2.08)  # around the shoulder joints (2.02)
WAIST = (1.42, 1.8)       # between the hips (1.3) and the chest (spine2, 1.72)


def the_head_is_a_seventh_to_an_eighth_of_the_height():
    points, faces = body.body()
    height = float(np.ptp(points[:, 1]))
    head = float(points[:, 1].max()) - body.chin(points, faces)
    assert HEADS[0] <= height / head <= HEADS[1], (
        f"R054 human.glb: height {height:.3f} is {height / head:.2f} heads of {head:.3f}; "
        f"{HEADS[0]} to {HEADS[1]} expected")


def the_torso_tapers():
    points, faces = body.body()
    widths = []
    for y in np.arange(*WAIST, .02):
        middle = body.central(points, faces, y)
        assert middle, f"R054 human.glb: no trunk at height {y:.2f}"
        widths.append(float(middle[1][0] - middle[0][0]))
    shoulders = max(body.span(points, faces, *SHOULDERS), default=0.)
    assert shoulders >= TAPER * min(widths), (
        f"R054 human.glb: shoulders {shoulders:.3f}, waist {min(widths):.3f}, "
        f"{shoulders / min(widths):.2f} times; at least {TAPER} expected")

run(body.self_check, the_head_is_a_seventh_to_an_eighth_of_the_height, the_torso_tapers)
