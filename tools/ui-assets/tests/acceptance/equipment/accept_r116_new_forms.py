"""R116: every one of the 23 held models has a new form.

A new form is a model of its own within the triangle limits of its slot, and not one made of boxes.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R116",)


def every_held_model_has_a_new_form():
    problems = []
    for model in held.load("R116", held.HELD):
        low, high = held.TRIANGLES_OFF_HAND if model.item in held.SHIELDS else held.TRIANGLES_MAIN_HAND
        if not low <= len(model.faces) <= high:
            problems.append(f"{model.item}: {len(model.faces)} triangles, {low} to {high} expected")
        share = held.axis_share(model.positions, model.faces)
        if share > held.MAX_AXIS_SHARE:
            problems.append(f"{model.item}: {share:.0%} of its surface faces one of six directions, "
                            f"limit {held.MAX_AXIS_SHARE:.0%}")
    held.report("R116", problems)

run(held.self_check, every_held_model_has_a_new_form)
