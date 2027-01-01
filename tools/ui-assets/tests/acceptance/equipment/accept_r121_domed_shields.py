"""R121: shields are domed or curved.

The front stands up in the middle against the sides, whatever its boss and rim do.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R121",)


def shields_are_domed_or_curved():
    problems = []
    for model in held.load("R121", held.SHIELDS):
        rise, width = held.dome_rise(model.positions, model.faces)
        if rise < held.MIN_DOME * width:
            problems.append(f"{model.item}: the front rises {rise:.4f} over a width of {width:.3f}, "
                            f"at least {held.MIN_DOME:.0%} expected")
    held.report("R121", problems)

run(held.self_check, shields_are_domed_or_curved)
