"""R219: checks of the real surfaces replace the checks that measure boxes.

Both damages leave the bounding box of the cuirass as it was, so a check that only measures boxes passes them.
"""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _broken  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R219",)


def a_surface_damage_inside_an_unchanged_box_is_refused():
    _broken.must_be_refused("R219", {"a hole in its surface": _broken.a_hole,
                                     "its surface standing off the body": _broken.standing_off})


run(_broken.self_check, a_surface_damage_inside_an_unchanged_box_is_refused)
