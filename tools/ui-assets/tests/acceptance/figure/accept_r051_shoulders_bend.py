"""R051: the shoulders bend without visible tearing or collapsing in every shipped clip."""
import _bend
from _accept import run

REQUIREMENTS = ("R051",)


def the_shoulders_bend_in_every_shipped_clip():
    _bend.judge_bend("R051", "shoulder")


run(_bend.self_check, the_shoulders_bend_in_every_shipped_clip)
