"""R088: worn feet items have shaped soles (spec 3.1)."""
import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R088",)

# Chosen: a foot's waist is clearly narrower than its ball; 12% of a 6 px sole is most of a pixel.
MAX_WAIST_TO_BALL = 0.88
# Chosen: half a pixel, the least that shows.
MIN_ARCH = 0.0125


def the_four_feet_items_have_a_waist_and_an_arch():
    feet = surfaces.WORN["Feet"]
    assert len(feet) == 4, f"R088: 4 feet items expected, {len(feet)} listed"
    surfaces.require("R088", feet)
    problems = []
    for item in feet:
        mesh = surfaces.model(item)
        for side, name in ((1, "left"), (-1, "right")):
            sole = surfaces.sole(mesh, side)
            if sole is None:
                problems.append(f"{item}: no underside on the {name} foot")
                continue
            if sole.waist_to_ball > MAX_WAIST_TO_BALL:
                problems.append(f"{item} {name}: the waist is {sole.waist_to_ball:.0%} of the ball's width, "
                                f"at most {MAX_WAIST_TO_BALL:.0%}")
            if sole.arch < MIN_ARCH:
                problems.append(f"{item} {name}: the arch is raised by {sole.arch:.4f}, at least {MIN_ARCH}")
    surfaces.report("R088", problems)


run(surfaces.self_check, the_four_feet_items_have_a_waist_and_an_arch)
