"""The plain plate cuirass with its shirt and sleeves: its shape and paint are those of _plate."""
from dataclasses import replace

from contracts import artkit as kit
from equipment import _item, _plate

FACTS = _plate.CUIRASS
charts = _plate.cuirass
paint = _plate.cuirass_paint


def lay(mesh):
    """As _plate lays it, in model units: its drop is already of world size, and the item steps scale once."""
    laid = _plate.cuirass_down(mesh)
    return replace(laid, positions=laid.positions * (kit.load_rig().height / _item.WORLD_HEIGHT))
