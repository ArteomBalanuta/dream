"""R220: a check measures the fit of the real surfaces of the equipment."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _broken  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R220",)


def a_cuirass_of_the_wrong_size_is_refused():
    _broken.must_be_refused("R220", {"a size 20% too large": _broken.sized(_broken.TOO_LARGE),
                                     "a size 10% too small": _broken.sized(_broken.TOO_SMALL)})


run(_broken.self_check, a_cuirass_of_the_wrong_size_is_refused)
