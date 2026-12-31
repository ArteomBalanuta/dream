"""R087: no worn piece reads as a box, a drum, a washer or a slab (spec 3.1).

For the user's eye: a measure can refuse a plain solid, only a look can say what a piece reads as. Look at
`python tools/ui-assets/pictures item <the 27 worn ids> --size enlarged`.
"""
import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R087",)

# A part is a connected piece. Chosen: below 4 x 4 px a form cannot be read.
READABLE = 4 * surfaces.PIXEL
# Chosen: 0.4 px off a plain solid is not seen, and 95% leaves room for the joins.
TOLERANCE = 0.01
MAX_SHARE = 0.95


def no_piece_of_the_27_worn_models_is_a_plain_solid():
    print(f"for the user's eye: python tools/ui-assets/pictures item {' '.join(surfaces.WORN_IDS)} --size enlarged")
    surfaces.require("R087", surfaces.WORN_IDS)
    problems = []
    for item in surfaces.WORN_IDS:
        for number, piece in enumerate(surfaces.pieces(surfaces.model(item))):
            long, wide = surfaces.size_across(piece)
            if wide <= READABLE:
                continue
            share, solid = surfaces.plain_solid_share(piece, TOLERANCE)
            if share >= MAX_SHARE:
                problems.append(f"{item}: piece {number} ({long:.2f} x {wide:.2f}) is a {solid} on {share:.0%} "
                                f"of its surface, below {MAX_SHARE:.0%}")
    surfaces.report("R087", problems)


run(surfaces.self_check, no_piece_of_the_27_worn_models_is_a_plain_solid)
