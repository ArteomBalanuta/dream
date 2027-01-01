"""R106: the ember wisp fits the same style as the sets.

Measured: what one style asks of the files. The ember wisp: the colours of its surface lie within those of the four sets, it
has the same material maps, and its texels are about as fine as theirs.

For the user's eye: whether its form and ornament fit. Look at
`python tools/ui-assets/pictures set <leather|iron|plate|sorcerer> --with worn.companion.ember-wisp`, with each set. This test does not call the
look verified.
"""
import numpy as np

import _sets
from _accept import run

REQUIREMENTS = ("R106",)
# Chosen: a tenth of so small a shape is about a pixel or less at real size, so an accent may leave the sets' range.
MIN_SHARE_WITHIN = 0.90
# Chosen: up to twice as fine or as coarse reads as the same grain; beyond that one looks blurred beside the other.
MAX_DENSITY_RATIO = 2.0


def fits_the_sets():
    item = _sets.WISP
    _sets.require((*_sets.SET_ITEMS, item))
    found = _sets.asset(item)
    missing = [role for role in ("base", "surface") if role not in found.textures]
    assert not missing, f"R106: {item} lacks the material maps {missing}"

    bounds = _sets.colour_range([_sets.item_samples(member) for member in _sets.SET_ITEMS])
    share = _sets.share_within(_sets.item_samples(item), bounds)
    usual = float(np.median([_sets.texel_density(_sets.asset(member)) for member in _sets.SET_ITEMS]))
    ratio = _sets.texel_density(found) / usual
    faults = []
    if share < MIN_SHARE_WITHIN:
        faults.append(f"{item}: {share:.2f} of its surface has a colour within the sets' Lab range "
                      f"{np.round(bounds[0], 1)} to {np.round(bounds[1], 1)}, at least {MIN_SHARE_WITHIN} expected")
    if not 1 / MAX_DENSITY_RATIO <= ratio <= MAX_DENSITY_RATIO:
        faults.append(f"{item}: texel density {ratio:.2f} times the sets' median, "
                      f"{1 / MAX_DENSITY_RATIO} to {MAX_DENSITY_RATIO} expected")
    assert not faults, "R106:\n" + "\n".join(faults)


run(_sets.self_check, fits_the_sets)
