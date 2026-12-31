"""R102: items that belong together share a design language, so that a full set reads as one suit.

Measured: the colour of the suit. For each set of D-28 the main colours of its own items are on the mean nearer to each
other than to the items of every other set.

For the user's eye: whether each set reads as one suit, in shape and ornament as much as in colour. Look at
`python tools/ui-assets/pictures set <leather|iron|plate|sorcerer>` (pictures below artifacts/pictures/set-<name>/), at
real size and enlarged. This test does not call the look verified.
"""
import _sets
from _accept import run

REQUIREMENTS = ("R102",)


def each_set_is_nearer_to_itself_than_to_the_others():
    assert len(_sets.SETS) == 4
    _sets.require(_sets.SET_ITEMS)
    colours = {item: _sets.main_colour(_sets.item_samples(item)) for item in _sets.SET_ITEMS}
    faults = _sets.suit_faults(colours, _sets.SETS)
    assert not faults, "R102:\n" + "\n".join(faults[:20])


run(_sets.self_check, each_set_is_nearer_to_itself_than_to_the_others)
