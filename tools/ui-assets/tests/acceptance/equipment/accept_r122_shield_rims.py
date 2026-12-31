"""R122: shields have rims.

All round, the board is thicker at its outline than further in.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R122",)


def shields_have_rims():
    problems = []
    for model in held.load("R122", held.SHIELDS):
        ratios = held.rim_ratios(model.positions, model.faces)
        share = float((ratios >= held.RIM_RATIO).mean())
        if share < held.RIM_ROUND:
            problems.append(f"{model.item}: {share:.0%} of the way round is {held.RIM_RATIO} times as thick at the "
                            f"edge as inside (median {float(sorted(ratios)[len(ratios) // 2]):.2f}), "
                            f"{held.RIM_ROUND:.0%} expected")
    held.report("R122", problems)

run(held.self_check, shields_have_rims)
