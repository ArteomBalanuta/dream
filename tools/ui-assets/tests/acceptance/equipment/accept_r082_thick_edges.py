"""R082: the worn models show thickness at their edges (spec 3.1)."""
import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R082",)

# Chosen: half a pixel at 1440 x 1024 and 18 m, the least that shows.
MIN_THICKNESS = 0.0125
# Chosen: tips of spikes and points are thinner than any thickness; together they are a small part of a surface.
MAX_THIN_SHARE = 0.02


def all_27_worn_models_have_thickness():
    surfaces.require("R082", surfaces.WORN_IDS)
    problems = []
    for item in surfaces.WORN_IDS:
        mesh = surfaces.model(item)
        holes = surfaces.open_edges(mesh)
        if holes:
            problems.append(f"{item}: {holes} boundary edges after welding, none allowed")
        folds = surfaces.folded_edges(mesh)
        if folds:
            problems.append(f"{item}: {folds} edges where the two sides meet with no thickness, none allowed")
        share = surfaces.thin_share(mesh, MIN_THICKNESS)
        if share > MAX_THIN_SHARE:
            problems.append(f"{item}: {share:.1%} of the surface is thinner than {MIN_THICKNESS}, "
                            f"at most {MAX_THIN_SHARE:.0%}")
    surfaces.report("R082", problems)


run(surfaces.self_check, all_27_worn_models_have_thickness)
