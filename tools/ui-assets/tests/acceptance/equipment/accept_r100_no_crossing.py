"""R100: pieces of any two slots can be worn together without visibly crossing surfaces at the size the game shows.

Along the rays of the body, each piece has an outer height. Over a patch that two pieces both cover one of them is on
top; where the other is on top by more than 1 px, it has come through. That area is at most .5% of what the smaller
piece covers, in every pose of fit_poses("quick"). Cloth is at rest in those poses and swings in the game, so it is
judged at rest only: moving cloth is shown here in part, and cloth through the legs in motion is R112.
"""
import numpy as np

import _fit
from _accept import run

REQUIREMENTS = ("R100",)


def pieces_of_any_two_slots_do_not_cross():
    _fit.require_files("R100", clips=False)
    pairs = _fit.worn_pairs()
    body, pieces = _fit.load()
    _fit.report(_fit.empty_pieces("R100", pieces))
    names, joints = _fit.with_rest(body, _fit.quick_poses())
    prepared = _fit.prepare(body, _fit.SPACING)
    shared = (prepared, _fit.skin_matrices(joints, body.rest), np.arange(len(prepared.points)))
    results = [h for h, _ in _fit.pool_map(_fit.piece_heights, shared, pieces)]
    welded = _fit.welded_faces(body.mesh.positions, body.mesh.faces)
    area = [prepared.at.area[np.isfinite(h[0])].sum() for h in results]  # at rest
    problems = [f"R100: {p.name} covers none of the body at rest, a worn piece was expected over it"
                for p, a in zip(pieces, area) if a <= 0 and _fit.slot_of(p.name) != "companion"]
    measured = 0
    for i, j in pairs:
        measured += 1
        smaller = min(area[i], area[j])
        if smaller <= 0:  # the wisp covers no body, so nothing can cross it here
            continue
        worst, pose = max((_fit.crossing_area(results[i][p], results[j][p], prepared.at, welded), p)
                          for p in range(len(names)))
        if worst > _fit.AREA_SHARE * smaller:
            problems.append(f"R100: {pieces[i].name} + {pieces[j].name}: surfaces cross by more than 1 px on "
                            f"{worst / smaller:.2%} of the smaller piece in {names[pose]}, "
                            f"limit {_fit.AREA_SHARE:.1%}")
    assert measured == _fit.PAIR_COUNT, f"R100: {measured} of {_fit.PAIR_COUNT} pairs measured"
    _fit.report(problems)


if __name__ == "__main__":  # the worker processes import this file again
    run(_fit.self_check, pieces_of_any_two_slots_do_not_cross)
