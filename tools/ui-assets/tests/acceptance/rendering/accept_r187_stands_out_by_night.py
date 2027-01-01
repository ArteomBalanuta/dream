"""R187: the figure separates from the ground by night.

The bare body and each full set, turned four ways, against ActorLook's ground at real size, without point lights.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R187",)


def edge_stands_off_the_ground_by_night():
    look.report("R187", look.outline_problems("R187", "night", look.LOOK["outline"]["night"]))

run(look.self_check, edge_stands_off_the_ground_by_night)
