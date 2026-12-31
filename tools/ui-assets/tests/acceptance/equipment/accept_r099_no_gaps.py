"""R099: pieces of any two slots can be worn together without visible gaps at the size the game shows.

Where two slots meet on the body (neck, waist, wrists, ankles), no stretch along the body over 2 px may be left bare
between the two pieces, over the poses of fit_poses("quick") and eight turns. What shows there, body or background,
makes no difference. Below a cap or a crown the neck and face may be bare. A back piece must rest on the shoulders.
Pairs of slots that do not meet have no place for a gap.
"""
import numpy as np

import _fit
from _accept import run

REQUIREMENTS = ("R099",)
HELMS = ("worn.head.iron-helm", "worn.head.greathelm")  # the head pieces that close down to the body


def pieces_of_any_two_slots_leave_no_gap():
    _fit.require_files("R099", clips=False)
    pairs = _fit.worn_pairs()
    body, pieces = _fit.load()
    names, joints = _fit.with_rest(body, _fit.quick_poses())
    matrices = _fit.skin_matrices(joints, body.rest)
    prepared = _fit.prepare(body, _fit.GAP_SPACING)
    assert np.isin(["scalp", "neck", "chest", "belly", "hips"], body.region).all(), \
        "R099: read_asset gives no parts of human.glb named after the regions scalp, neck, chest, belly and hips"
    meeting = _fit.junctions(body, prepared)
    rays = np.unique(np.concatenate([limb.index for chains in meeting.values() for limb in chains]))
    covers = [c for _, c in _fit.pool_map(_fit.piece_heights, (prepared, matrices, rays), pieces)]
    _, normals = _fit.posed_body(body, prepared.at, matrices)

    high = prepared.points[:, 1] > _fit.SHOULDERS
    under_body, _ = _fit.posed_body(body, _fit.Samples(*(a[high] for a in prepared.at)), matrices)
    under_piece, hanging = {}, {}
    for i, piece in enumerate(pieces):
        slot = _fit.slot_of(piece.name)
        if slot == "body":
            at = _fit.sample(piece.positions, piece.faces, _fit.SPACING)
            chosen = _fit.on_faces(piece.positions, piece.faces, at)[:, 1] > _fit.SHOULDERS
            posed, _ = _fit.posed_surface(piece, matrices)
            under_piece[i] = _fit.on_faces(posed, piece.faces, _fit.Samples(*(a[chosen] for a in at)))
        elif slot == "back":
            chosen = piece.positions[:, 1] > _fit.SHOULDERS
            assert chosen.any(), f"R099: {piece.name} has no point as high as the shoulders, so it does not rest there"
            hanging[i] = _fit.posed_surface(piece, matrices)[0][:, chosen]

    problems, measured = [], 0
    for i, j in pairs:
        first, second = pieces[i], pieces[j]
        slots = (_fit.slot_of(first.name), _fit.slot_of(second.name))
        measured += 1
        if slots == ("body", "back"):
            worst, pose = max((_fit.loose_at_shoulders(hanging[j][p],
                                                       np.concatenate([under_body[p], under_piece[i][p]])), p)
                              for p in range(len(names)))
            if worst > _fit.ATTACH_LIMIT:
                problems.append(f"R099: {first.name} + {second.name}: the back piece stands {worst * _fit.PX:.1f} px "
                                f"off the shoulders in {names[pose]}, limit {_fit.ATTACH_LIMIT * _fit.PX:.0f} px")
            continue
        if slots == ("head", "body") and first.name not in HELMS:
            continue
        for limb in meeting.get(slots, []):
            # both pieces of a junction reach into it; one that does not is not where it is worn
            absent = [pieces[k].name for k in (i, j) if not covers[k][0][limb.index].any()]
            if absent:
                problems += [f"R099: {name}: covers nothing at the {limb.name}, where it meets the {other} piece"
                             for name, other in zip((first.name, second.name), slots[::-1]) if name in absent]
                continue
            worst, pose = max((_fit.widest_gap(limb, covers[i][p], covers[j][p], normals[p], matrices[p, :, :, :3]), p)
                              for p in range(len(names)))
            if worst > _fit.GAP_LIMIT_PX:
                problems.append(f"R099: {first.name} + {second.name}: a gap of {worst:.1f} px at the {limb.name} "
                                f"in {names[pose]}, limit {_fit.GAP_LIMIT_PX:.0f} px")
    problems = list(dict.fromkeys(problems))  # a piece that is absent is named once
    assert measured == _fit.PAIR_COUNT, f"R099: {measured} of {_fit.PAIR_COUNT} pairs measured"
    _fit.report(problems)


if __name__ == "__main__":  # the worker processes import this file again
    run(_fit.self_check, pieces_of_any_two_slots_leave_no_gap)
