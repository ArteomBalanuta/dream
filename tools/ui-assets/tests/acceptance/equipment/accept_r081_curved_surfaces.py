"""R081: the surfaces of the worn models are continuous and curved and follow the body (spec 3.1)."""
import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R081",)

# Chosen: a curve built of flat faces bends little from one face to the next; a corner bends 45 degrees or more.
MAX_BEND_DEGREES = 40.0
MIN_GENTLE_SHARE = 0.8
# Chosen: 5 px at 1440 x 1024, about the width of a limb less one. Cloaks, wings and the wisp hang or float free.
MAX_MEDIAN_DISTANCE = 0.12
BODY_SLOTS = ("Head", "Body", "Hands", "Legs", "Feet")


def all_27_worn_models_are_curved_and_follow_the_body():
    surfaces.require("R081", surfaces.WORN_IDS, body=True)
    body = surfaces.body()
    problems = []
    for slot, ids in surfaces.WORN.items():
        for item in ids:
            mesh = surfaces.model(item)
            share = surfaces.gentle_edge_share(mesh, MAX_BEND_DEGREES)
            if share < MIN_GENTLE_SHARE:
                problems.append(f"{item}: {share:.0%} of the edges inside its parts bend less than "
                                f"{MAX_BEND_DEGREES:g} degrees, at least {MIN_GENTLE_SHARE:.0%}")
            if slot in BODY_SLOTS:
                distance = surfaces.median_distance(mesh, body)
                if distance >= MAX_MEDIAN_DISTANCE:
                    problems.append(f"{item}: median distance to the body {distance:.3f}, below {MAX_MEDIAN_DISTANCE}")
    surfaces.report("R081", problems)


run(surfaces.self_check, all_27_worn_models_are_curved_and_follow_the_body)
