"""R052: the hips bend without visible tearing or collapsing in every shipped clip."""
import _bend
from _accept import run

REQUIREMENTS = ("R052",)


def the_hips_bend_in_every_shipped_clip():
    _bend.judge_bend("R052", "hip")


run(_bend.self_check, the_hips_bend_in_every_shipped_clip)
