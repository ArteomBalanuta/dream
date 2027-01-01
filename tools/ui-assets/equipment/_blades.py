"""Bladed weapons: the shapes and paint of each, and how it lies as a drop."""
from dataclasses import replace

import numpy as np

from contracts import artkit as kit
from equipment import _grips

SWORD = {
    "slot": "MainHand",
    "set": None,
    "tier": "Uncommon",
    "hides": [],
    "held": {"grip": "Hand", "kind": "one-hand-blade", "ranged": False, "lengthMetres": .95, "socket": "grip",
             "gripRadius": .026, "secondHand": None, "flame": None},
    "icon": {"yaw": 90, "pitch": 0, "roll": -45, "omit": []},
    "colours": {},
    "texture": 256,
}

_BASE, _POINT = .098, 1.200    # the blade, from inside the collar to the tip; the nut ends 1.338 below the tip
_TIP = .085                    # the share of the blade that draws to the point
_FULLER = .64                  # the share of the blade where the fuller begins to run out
_HALF_WIDTHS = (.050, .049, .041, .030, .026)    # at 0, .1, .5, .9 and 1 of the straight part
_DEEP = .0050                  # of the fuller
# the section, a strip between two hard edges at a time: the columns of `ring` below
_STRIPS = (("blade", (0, 1)), ("blade.fuller", (1, 2, 3)), ("blade.bevel1", (3, 4)), ("blade.bevel2", (4, 5)),
           ("blade.fuller1", (5, 6, 7)), ("blade.bevel3", (7, 8)))
_LONG = .73                    # the longest side of the drop: that of the blade a long sword drops as today


def _blade(density):
    # rows by their share of the way; more of them near the point, at the same places at every density
    share = _grips.shares(18, density)
    at = np.interp(share, (0, .68, .76, .84, .92, 1), (0, 1 - _TIP, *(1 - _TIP * np.array((.70, .42, .17))), 1))
    width = kit.curve((0, .1, .5, .9, 1), _HALF_WIDTHS, np.clip(at / (1 - _TIP), 0, 1))
    point = np.clip((at - (1 - _TIP)) / _TIP, 0, 1)
    width = width * (1 - point ** 1.7)
    thick = .0125 * (1 - .45 * at) * (1 - .55 * point ** 2)
    width[-1] = thick[-1] = 0
    out = np.clip((at - _FULLER) / .10, 0, 1)
    fuller = 1 - out * out * (3 - 2 * out)
    middle = thick * 1.10 * (1 - fuller) + (thick - _DEEP) * fuller
    middle[-1] = 0
    shoulder = .36 * width * (1 - .4 * (1 - fuller))
    none = np.zeros_like(width)
    y = _BASE + (_POINT - _BASE) * at
    section = ((none, width), (thick, shoulder), (middle, none), (thick, -shoulder), (none, -width),
               (-thick, -shoulder), (-middle, none), (-thick, shoulder), (none, width))
    ring = np.stack([np.stack([x, y, z], -1) for x, z in section], 1)
    found = [_grips.chart(name, "steel", ring[:, list(columns)]) for name, columns in _STRIPS]
    return found + [_grips.cap("blade.base", "steel", ring[0], True)]


def _quillons(density):
    """Along Z, thick at the middle and drawn thin, ending in a flattened leaf, bent toward the blade."""
    s = 2 * _grips.shares(11, density) - 1
    out = np.abs(s)
    z, y = .170 * s, .088 + .040 * out ** 1.8
    half = .0150 * (1 - .52 * np.sin(np.pi * np.clip(out / .86, 0, 1)) * np.clip(out * 1.6, 0, 1))
    leaf = .020 * np.sin(np.pi * np.clip((1 - out) / .24, 0, 1)) ** .8 + .003
    half = np.where(out > .78, leaf, half)
    thick = .0130 * (1 - .55 * out) * np.where(out > .99, .3, 1)
    way = np.stack([np.zeros_like(y), np.gradient(y), np.gradient(z)], 1)
    way /= np.linalg.norm(way, axis=1, keepdims=True)
    flat = np.array((1., 0., 0.))
    up = np.cross(way, flat)
    angle = 2 * np.pi * _grips.shares(9, max(density, .75))
    rings = (np.stack([np.zeros_like(y), y, z], 1)[:, None]
             + np.cos(angle)[None, :, None] * (thick[:, None] * flat)[:, None]
             + np.sin(angle)[None, :, None] * (half[:, None] * up)[:, None])
    rings[:, -1] = rings[:, 0]
    return _grips.closed("trim.guard", "gold", rings)


def sword(density) -> list:
    charts = _blade(density) + _quillons(density)
    charts += _grips.turned("trim.collar", "steel", [(.080, .030), (.098, .034), (.112, .026)], density,
                            sx=.85, sz=1.3)
    charts += _grips.grip("grip", "leather", -.060, .076, .026, density)
    half = .019
    disc = [(-half, 0), (-half * .95, .015), (-half * .55, .029), (-half * .30, .036),
            (half * .30, .036), (half * .55, .029), (half * .95, .015), (half, 0)]
    charts += _grips.turned("trim.pommel", "steel", disc, density, sides=12, at=(0, -.094, 0), axis="x", hard=(3, 4))
    charts += _grips.turned("trim.nut", "steel", [(-.138, .006), (-.132, .010), (-.124, .012)], density, sides=6)
    for number, axis in enumerate(("x", "-x")):
        charts += _grips.turned(f"trim.inlay{number}", "gold", [(.016, .012), (.0205, .010), (.022, 0)], density,
                                at=(0, -.094, 0), axis=axis, hard=(1,))
    return charts


def sword_paint(painter) -> None:
    """Ground bevels, the fuller dark with oil, wire round the grip; the steel of the hilt takes the tint."""
    painter.shade("steel", (0, 1, 0), (.275, .290, .320), (.320, .336, .366))
    painter.noise("steel", .06, 6.)
    painter.noise("leather", .12, 30.)
    painter.noise("gold", .04, 20.)
    fuller_ends = .68 * _FULLER / (1 - _TIP)    # in the rows of the blade, see _blade
    for name in ("blade.fuller", "blade.fuller1"):
        painter.line(name, fuller_ends / 2, fuller_ends, (.170, .180, .205))
    for turn in np.linspace(.1, .9, 5):
        painter.line("grip", turn, .055, (.215, .225, .245))
    for chart in sword(1.0):
        if chart.material == "steel" and chart.name.startswith("trim."):
            painter.trim(chart.name)
    painter.wear(.08)


def sword_down(mesh):
    """On its flat side, the length along Z, as long as the drop of a long sword is today."""
    turn = [2, 0, 1]    # (x, y, z) -> (z, x, y): the flat looks up and no face turns over
    points = mesh.positions[:, turn]
    low, high = points.min(0), points.max(0)
    scale = _LONG / (high - low).max()
    at = np.array(((low[0] + high[0]) / 2, low[1], (low[2] + high[2]) / 2))
    return replace(mesh, positions=(points - at) * scale, normals=mesh.normals[:, turn])
