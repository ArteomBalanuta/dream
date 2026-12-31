"""R097: gauntlets bend at the wrist."""
import _bend
from _accept import run

REQUIREMENTS = ("R097",)


def gauntlets_bend_at_the_wrist():
    _bend.judge_follow("R097", _bend.HANDS_ITEMS, "hand")


run(_bend.self_check, gauntlets_bend_at_the_wrist)
