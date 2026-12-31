"""R221: a check fails when a surface that must be closed is open."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _broken  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R221",)


def a_cuirass_without_one_triangle_is_refused():
    _broken.must_be_refused("R221", {"one triangle removed": _broken.one_triangle_less})


run(_broken.self_check, a_cuirass_without_one_triangle_is_refused)
