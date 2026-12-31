"""R092: every helm has a profile of its own (spec 3.1)."""
from itertools import combinations

import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R092",)

# Chosen: at least 15% of the two outlines together belongs to only one of them; less is the same shape.
MAX_OVERLAP = 0.85


def no_two_head_items_share_an_outline():
    heads = surfaces.WORN["Head"]
    assert len(heads) == 4, f"R092: 4 head items expected, {len(heads)} listed"
    surfaces.require("R092", heads)
    meshes = {item: surfaces.model(item) for item in heads}
    problems = []
    for first, second in combinations(heads, 2):
        for view in ("front", "side"):
            share = surfaces.overlap(meshes[first], meshes[second], view)
            if share > MAX_OVERLAP:
                problems.append(f"{first} and {second} from the {view}: outlines overlap by {share:.0%}, "
                                f"at most {MAX_OVERLAP:.0%}")
    surfaces.report("R092", problems)


run(surfaces.self_check, no_two_head_items_share_an_outline)
