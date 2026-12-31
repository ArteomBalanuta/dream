"""R270: flame points stay as they are and move with the hand.

Both readings of the question share this: the flame of the torch and of both lanterns keeps its place on the item
and moves as one piece with the hand in every quick pose.
"""
import _held as held
from _accept import run

REQUIREMENTS = ("R270",)


def flames_keep_their_place_and_move_with_the_hand():
    models = held.load("R270", held.LIGHTS)
    problems = [f"{model.item}: {problem}" for model in models
                for problem in held.flame_problems(model.item, model.positions, model.held)]
    held.report("R270", problems)
    poses = held.fit_poses()
    for model in models:
        hanging = model.held.get("grip") == "Hanging"
        for side in ("r", "l"):
            problems += [f"{model.item}: {problem}"
                         for problem in held.hand_problems(poses, side, model.held["flame"], hanging)]
    held.report("R270", problems)

run(held.self_check, flames_keep_their_place_and_move_with_the_hand)
