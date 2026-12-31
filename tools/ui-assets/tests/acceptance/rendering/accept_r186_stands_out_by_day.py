"""R186: the figure separates from the ground by day.

The bare body and each full set, turned four ways, against ActorLook's ground at real size.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R186",)


def edge_stands_off_the_ground_by_day():
    look.report("R186", look.outline_problems("R186", "day", look.LOOK["outline"]["day"]))

run(look.self_check, edge_stands_off_the_ground_by_day)
