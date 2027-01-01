"""R224: a check enforces the colour ceiling on the new assets."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _broken  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R224",)


def a_cuirass_brighter_than_the_ceiling_is_refused():
    _broken.must_be_refused("R224", {"a base colour of .60 on 1% of its texels": _broken.too_bright})


run(_broken.self_check, a_cuirass_brighter_than_the_ceiling_is_refused)
