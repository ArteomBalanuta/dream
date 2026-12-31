"""R117: blades have taper, a fuller and an edge.

Measured on cuts across the five swords and daggers and the field blade.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R117",)


def blades_have_taper_fuller_and_edge():
    held.report("R117", [f"{model.item}: {problem}" for model in held.load("R117", held.BLADES)
                         for problem in held.blade_problems(model.positions, model.faces)])

run(held.self_check, blades_have_taper_fuller_and_edge)
