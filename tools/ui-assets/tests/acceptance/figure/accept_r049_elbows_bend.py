"""R049: the elbows bend without visible tearing or collapsing in every shipped clip."""
import _bend
from _accept import run

REQUIREMENTS = ("R049",)


def the_elbows_bend_in_every_shipped_clip():
    _bend.judge_bend("R049", "elbow")


run(_bend.self_check, the_elbows_bend_in_every_shipped_clip)
