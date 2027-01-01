"""R096: greaves bend at the knee."""
import _bend
from _accept import run

REQUIREMENTS = ("R096",)


def greaves_bend_at_the_knee():
    _bend.judge_follow("R096", _bend.LEGS_ITEMS, "shin")


run(_bend.self_check, greaves_bend_at_the_knee)
