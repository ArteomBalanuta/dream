"""R098: in every clip no body surface shows through a worn piece.

At rest each covered point of the body is bound to the outermost triangle of the piece over it; in every key of every
clip its distance outside that triangle is measured. Regions the item hides are not drawn, so they do not count.
Cloth is at rest in the poses of ClipPlayer and swings in the game, so what lies under cloth is judged at rest only:
moving cloth is shown here in part, and cloth through the legs in motion is R112.
"""
import _fit
from _accept import run

REQUIREMENTS = ("R098",)


def no_body_surface_shows_through_a_worn_piece():
    _fit.require_files("R098", clips=True)
    body, pieces = _fit.load()
    _fit.report(_fit.empty_pieces("R098", pieces))
    named = set(body.region)
    unreadable = sorted({f"R098: {p.name} hides the region {r}, and read_asset gives no part of human.glb that name"
                         for p in pieces for r in p.hides if r not in named})
    _fit.report(unreadable)
    names, joints = _fit.with_rest(body, _fit.clip_poses())
    shared = (_fit.prepare(body, _fit.SPACING), _fit.skin_matrices(joints, body.rest))
    results = _fit.pool_map(_fit.through_of_piece, shared, pieces)
    problems = []
    for piece, (share, pose, area) in zip(pieces, results):
        # the wisp floats beside the body, so it covers none of it
        if area == 0 and _fit.slot_of(piece.name) != "companion":
            problems.append(f"R098: {piece.name} covers none of the body at rest, a worn piece was expected over it")
        elif share > _fit.AREA_SHARE:
            problems.append(f"R098: {piece.name}: the body shows by more than 1 px on {share:.2%} of the covered area "
                            f"in {names[pose]}, limit {_fit.AREA_SHARE:.1%}")
    _fit.report(problems)


if __name__ == "__main__":  # the worker processes import this file again
    run(_fit.self_check, no_body_surface_shows_through_a_worn_piece)
