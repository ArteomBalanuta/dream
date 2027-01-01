"""The plain sword: its shape and paint are those of _blades."""
from dataclasses import replace

from contracts import artkit as kit
from equipment import _blades, _item

FACTS = _blades.SWORD
charts = _blades.sword
paint = _blades.sword_paint


def lay(mesh):
    """As _blades lays it, in model units: its drop is already of world size, and the item steps scale once."""
    laid = _blades.sword_down(mesh)
    return replace(laid, positions=laid.positions * (kit.load_rig().height / _item.WORLD_HEIGHT))
