"""R103: each set has a silhouette of its own that can be told from the others at the default window size.

Measured: the body with each full set on, in the rest pose, as the game's camera sees it at 1440 x 1024 and 18 m. Every
two sets differ, at the turn where they differ most, in a share of the pixels of both outlines together.

The rest pose, because it needs no clip and the sets are all drawn in the same one. Body regions an item hides are
drawn all the same: they lie inside the piece that hides them.
"""
from itertools import combinations

import _sets
from _accept import run

REQUIREMENTS = ("R103",)
# Chosen: one pixel all round a figure of this size is about .17 of the union; an outline that differs by no more than
# that cannot be told apart.
MIN_DIFFERING_SHARE = 0.20


def every_two_sets_have_different_outlines():
    assert len(_sets.SETS) == 4
    _sets.require(_sets.SET_ITEMS, body=True)
    body = [(mesh.positions, mesh.faces) for mesh in _sets.meshes(_sets.artkit.read_asset(_sets.BODY.read_bytes()))]
    outlines = {}
    for name, members in _sets.SETS.items():
        parts = list(body)
        for item in members:
            if item != _sets.SECOND_LEGS:
                parts += [(mesh.positions, mesh.faces) for mesh in _sets.meshes(_sets.asset(item))]
        outlines[name] = {turn: _sets.outline(parts, turn) for turn in _sets.TURNS}
    faults = []
    for first, second in combinations(outlines, 2):
        share = max(_sets.differing_share(outlines[first][t], outlines[second][t]) for t in _sets.TURNS)
        if share < MIN_DIFFERING_SHARE:
            faults.append(f"{first} and {second}: outlines differ by {share:.3f} of their union at most, "
                          f"at least {MIN_DIFFERING_SHARE} expected")
    assert not faults, "R103:\n" + "\n".join(faults)


run(_sets.self_check, every_two_sets_have_different_outlines)
