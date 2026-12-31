"""R050: the knees bend without visible tearing or collapsing in every shipped clip."""
import _bend
from _accept import run

REQUIREMENTS = ("R050",)


def the_knees_bend_in_every_shipped_clip():
    _bend.judge_bend("R050", "knee")


run(_bend.self_check, the_knees_bend_in_every_shipped_clip)
