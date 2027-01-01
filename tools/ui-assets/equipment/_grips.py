"""Parts of the things held in a hand. Frame of the grip: origin in the fist, +Y along the item, +Z the leading edge,
X the normal of a blade's flat.

A chart is a grid of points; column step x row step points outward. A point of a form is found from its share of the
way, never from the grid's size, so that a thinner grid of a drop keeps its place in the atlas.
"""
import numpy as np

from contracts import artkit as kit
from contracts.artkit import Chart
from equipment import _item

HAND = "hand-r"  # a held item is rigid, but a chart needs a row of weights


def shares(n, density):
    """Equal steps from 0 to 1: `n` points at density 1."""
    return np.linspace(0, 1, _item.steps(n, density))


def chart(name, material, points, wrap=False):
    """A chart with area-weighted normals. The points of a row drawn into one place share one normal."""
    cell = np.cross(points[1:, 1:] - points[:-1, :-1], points[1:, :-1] - points[:-1, 1:])
    normals = np.zeros_like(points)
    for rows in (slice(None, -1), slice(1, None)):
        for cols in (slice(None, -1), slice(1, None)):
            normals[rows, cols] += cell
    if wrap:
        normals[:, 0] = normals[:, -1] = normals[:, 0] + normals[:, -1]
    for row in range(len(points)):
        if np.allclose(points[row], points[row, 0], rtol=0, atol=1e-9):
            normals[row] = normals[row].sum(0)
    length = np.linalg.norm(normals, axis=-1, keepdims=True)
    normals = np.where(length > 1e-12, normals / np.maximum(length, 1e-12), (0., 1., 0.))
    return Chart(name, points, normals, material, kit.rigid(HAND), 0, wrap)


def cap(name, material, ring, start):
    """The flat end of a closed ring of points, at the start or the end of the way the ring runs along."""
    middle = np.broadcast_to(ring[:-1].mean(0), ring.shape)
    return chart(name, material, np.stack([middle, ring] if start else [ring, middle]), True)


def closed(name, material, rings, hard=()):
    """Closed rings (R,S+1,3) one after the other: a hard edge at the rings `hard`, a cap at an end that is no point."""
    cuts = [0, *hard, len(rings) - 1]
    found = [chart(name if k == 0 else f"{name}.{k}", material, rings[a:b + 1], True)
             for k, (a, b) in enumerate(zip(cuts, cuts[1:]))]
    for part, ring, start in (("start", rings[0], True), ("end", rings[-1], False)):
        if np.ptp(ring, axis=0).max() > 1e-9:
            found.append(cap(f"{name}.{part}", material, ring, start))
    return found


def turned(name, material, profile, density, *, sides=8, sx=1., sz=1., at=(0, 0, 0), axis="y", hard=()):
    """A solid turned from a profile of (place along the axis, radius), places rising. `sx` and `sz` press the round
    into an oval. `axis`: "y", or "x" and "-x" for a disc across the flat."""
    angle = 2 * np.pi * shares(max(sides, 4) + 1, max(density, .75))
    turn = np.stack([np.sin(angle) * sx, np.zeros_like(angle), np.cos(angle) * sz], 1)
    turn[-1] = turn[0]
    rings = np.stack([turn * radius + (0, place, 0) for place, radius in profile])
    if axis == "x":
        rings = rings[..., [1, 2, 0]]
    elif axis == "-x":
        rings = rings[..., [1, 2, 0]] * (-1, -1, 1)
    return closed(name, material, rings + np.asarray(at, float), hard)


def grip(name, material, low, high, radius, density, *, sides=10, rows=7, swell=.06, sx=.92, sz=1.10):
    """Oval, thickest in the middle of the fist."""
    share = shares(rows, density)
    round_ = radius * (1 + swell * (.5 - (2 * share - 1) ** 2))
    return turned(name, material, list(zip(low + (high - low) * share, round_)), density, sides=sides, sx=sx, sz=sz)
