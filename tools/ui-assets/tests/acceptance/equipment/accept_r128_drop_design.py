"""R128: the ground drop of an item shows the same design as its worn or held model."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _design as D  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R128",)


def test_r128_each_drop_shows_the_design_of_its_model():
    assert len(D.ITEMS) == 50
    D.require_files("R128")
    D.report("R128", [problem for vid in D.ITEMS for problem in D.drop_problems(vid)])


run(D.self_check, test_r128_each_drop_shows_the_design_of_its_model)
