"""R080: every one of the 27 worn models has a new sculpted form (spec 3.1)."""
import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R080",)

# Chosen: a box with every edge and corner bevelled looks 26 ways; a sculpted form looks more.
MIN_DIRECTIONS = 40
DIRECTION_DEGREES = 10.0


def all_27_worn_models_are_sculpted():
    surfaces.require("R080", surfaces.WORN_IDS)
    problems = []
    for slot, ids in surfaces.WORN.items():
        low, high = surfaces.TRIANGLES[slot]
        for item in ids:
            mesh = surfaces.model(item)
            if not low <= len(mesh.faces) <= high:
                problems.append(f"{item}: {len(mesh.faces)} triangles, {slot} takes {low} to {high}")
            directions = surfaces.face_directions(mesh, DIRECTION_DEGREES)
            if directions < MIN_DIRECTIONS:
                problems.append(f"{item}: faces look {directions} ways, at least {MIN_DIRECTIONS}")
    surfaces.report("R080", problems)


run(surfaces.self_check, all_27_worn_models_are_sculpted)
