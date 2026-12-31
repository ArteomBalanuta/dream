"""R118: guards and grips are shaped.

A shaped guard stands out from the grip and is no block; a shaped grip is no plain rod.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R118",)


def guards_and_grips_are_shaped():
    problems = []
    for model in held.load("R118", held.BLADES):
        found = held.guard_and_grip_problems(model.positions, model.faces)
        low, high = held.GRIP_RADIUS
        stated = model.held.get("gripRadius")
        if stated is None or not low <= stated <= high:
            found.append(f"held.gripRadius is {stated}, {low} to {high} expected")
        problems += [f"{model.item}: {problem}" for problem in found]
    held.report("R118", problems)

run(held.self_check, guards_and_grips_are_shaped)
