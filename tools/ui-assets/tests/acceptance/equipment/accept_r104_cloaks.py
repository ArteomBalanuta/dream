"""R104: cloaks and mantles fit the same style as the sets.

Measured: colour. Each of the four cloaks and mantles is on the mean nearer in main colour to the rest of its own set
than to the items of every other set.

For the user's eye: whether cloth, cut and ornament fit the set. Look at
`python tools/ui-assets/pictures set <leather|iron|plate|sorcerer>`, each full set with its cloak or mantle, front and
back (--yaw 45 225). This test does not call the look verified.
"""
import _sets
from _accept import run

REQUIREMENTS = ("R104",)


def each_cloak_is_nearest_to_its_own_set():
    assert len(_sets.CLOAKS) == 4
    _sets.require(_sets.SET_ITEMS)
    colours = {item: _sets.main_colour(_sets.item_samples(item)) for item in _sets.SET_ITEMS}
    faults = _sets.cloak_faults(colours, _sets.SETS, _sets.CLOAKS)
    assert not faults, "R104:\n" + "\n".join(faults[:20])


run(_sets.self_check, each_cloak_is_nearest_to_its_own_set)
