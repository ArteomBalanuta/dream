"""R089: pauldrons sit on the shoulder."""
import numpy as np

import _bend
from _accept import run

REQUIREMENTS = ("R089",)


def pauldrons_sit_on_the_shoulder():
    _, body, items, sides = _bend.shoulders("R089")
    problems = _bend.shoulder_problems("R089", items)
    for name, mesh, pieces in items:
        for word, parts in pieces.items():
            faces, shoulder = sides[word][0], sides[word][1]
            shell = _bend.surface_of(mesh, parts)
            gap = _bend.distance_to_surface(mesh.positions[np.unique(shell)], body.positions[faces])
            height = _bend.area_centre(mesh.positions, shell)[1] - shoulder[1]
            label = f"R089 {name} {word}"
            if gap > _bend.PIECE_ON:
                problems.append(f"{label}: the shoulder piece is {gap:.3f} units from the body's shoulder, at most "
                                f"{_bend.PIECE_ON}")
            if height <= 0:
                problems.append(f"{label}: the shoulder piece is centred {-height:.3f} units below the shoulder "
                                f"joint, above it expected")
    _bend.report(problems)


run(_bend.self_check, pauldrons_sit_on_the_shoulder)
