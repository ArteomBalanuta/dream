"""R120: bows have real limbs.

Each of the two limbs is curved and thins towards its tip.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R120",)


def bows_have_real_limbs():
    held.report("R120", [f"{model.item}: {problem}" for model in held.load("R120", held.BOWS)
                         for problem in held.limb_problems(model.positions, model.faces)])

run(held.self_check, bows_have_real_limbs)
