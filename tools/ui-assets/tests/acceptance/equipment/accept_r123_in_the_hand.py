"""R123: held items sit in the hand, not in the arm.

Each model is put on its socket at rest: its grip passes through the fist, it stays out of the forearm, and a
shield lies on the outside.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R123",)


def held_items_sit_in_the_hand():
    problems = []
    for model in held.load("R123", held.HELD):
        grip = model.held.get("grip")
        if grip not in ("Hand", "Shield", "Hanging"):
            problems.append(f"{model.item}: held.grip is {grip}")
            continue
        problems += [f"{model.item}: {problem}"
                     for problem in held.placement_problems(model.item, model.positions, model.faces, grip)]
    held.report("R123", problems)

run(held.self_check, held_items_sit_in_the_hand)
