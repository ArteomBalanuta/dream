"""R090: pauldrons move with the arm."""
import numpy as np

import _bend
from _accept import run
from contracts import artkit

REQUIREMENTS = ("R090",)


def pauldrons_move_with_the_arm():
    rig, body, items, sides = _bend.shoulders("R090")
    problems = _bend.shoulder_problems("R090", items)
    raised = artkit.pose(rig, {"upperarm-l": _bend.quaternion((0, 0, 1), _bend.RAISE_DEGREES),
                               "upperarm-r": _bend.quaternion((0, 0, 1), -_bend.RAISE_DEGREES)})
    body_raised, _ = artkit.skin(rig, body, raised)
    for name, mesh, pieces in items:
        posed, _ = artkit.skin(rig, mesh, raised)
        for word, parts in pieces.items():
            shells = [_bend.surface_of(mesh, [part]) for part in parts]
            areas = [np.linalg.norm(np.cross(mesh.positions[f[:, 1]] - mesh.positions[f[:, 0]],
                                             mesh.positions[f[:, 2]] - mesh.positions[f[:, 0]]), axis=1).sum()
                     for f in shells]
            turn = np.average([_bend.turn_degrees(mesh.positions[part], posed[part]) for part in parts],
                              weights=areas)
            gap = _bend.distance_to_surface(posed[np.concatenate(parts)], body_raised[sides[word][0]])
            label = f"R090 {name} {word}"
            if turn < _bend.PIECE_TURNS:
                problems.append(f"{label}: the shoulder piece turns {turn:.0f} degrees when the arm is raised "
                                f"{_bend.RAISE_DEGREES}, at least {_bend.PIECE_TURNS} expected")
            if gap > _bend.PIECE_STAYS:
                problems.append(f"{label}: with the arm raised {_bend.RAISE_DEGREES} degrees the piece is {gap:.3f} "
                                f"units from the shoulder, at most {_bend.PIECE_STAYS:.3f}")
    _bend.report(problems)


run(_bend.self_check, pauldrons_move_with_the_arm)
