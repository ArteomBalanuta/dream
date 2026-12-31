"""R119: axe heads are curved.

Seen from the flat side, the cutting edge of the axe and the hand axe is an arc.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R119",)


def axe_heads_are_curved():
    held.report("R119", [f"{model.item}: {problem}" for model in held.load("R119", held.AXES)
                         for problem in held.cutting_edge_problems(model.positions, model.faces)])

run(held.self_check, axe_heads_are_curved)
