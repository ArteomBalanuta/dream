"""R094: the gossamer wings and the ember wisp are among the 27 new worn models (spec 3.1, 3.2).

Whether they must also follow the body is open. Judged here: both have a worn model, the wings show beyond the
back and the wisp lies clear of the body.
"""
import numpy as np

import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R094",)

WINGS = "worn.back.gossamer-wings"
WISP = "worn.companion.ember-wisp"
# The back ends at the shoulder joints, x = 0.275 (contracts/human_rig.json).
BACK_HALF_WIDTH = 0.275
# Chosen: 10 px at 1440 x 1024 and 18 m, a wing seen from the front and not a fringe.
MIN_BEYOND = 10 * surfaces.PIXEL
# Chosen: a pixel of ground between wisp and body.
MIN_CLEAR = surfaces.PIXEL


def the_wings_show_beyond_the_back_on_both_sides():
    surfaces.require("R094", (WINGS,))
    x = surfaces.model(WINGS).points[:, 0]
    reach = BACK_HALF_WIDTH + MIN_BEYOND
    problems = [f"{WINGS}: reaches {value:.3f} on the {side}, at least {reach:.3f}"
                for side, value in (("left", x.max()), ("right", -x.min())) if value < reach]
    surfaces.report("R094", problems)


def the_wisp_lies_clear_of_the_body():
    surfaces.require("R094", (WISP,), body=True)
    body, wisp = surfaces.body(), surfaces.model(WISP)
    points = np.concatenate([wisp.points, surfaces.samples(wisp, 2)[0]])
    distance = surfaces.distance_to(points, body)
    problems = []
    if distance.min() < MIN_CLEAR:
        problems.append(f"{WISP}: {distance.min():.4f} from the body, at least {MIN_CLEAR}")
    within = int(surfaces.inside(wisp.points, body).sum())
    if within:
        problems.append(f"{WISP}: {within} of its points lie inside the body")
    surfaces.report("R094", problems)


run(surfaces.self_check, the_wings_show_beyond_the_back_on_both_sides, the_wisp_lies_clear_of_the_body)
