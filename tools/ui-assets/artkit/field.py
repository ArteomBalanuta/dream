"""Distance fields, negative inside, and the surface and gradient of one."""
from __future__ import annotations

import numpy as np

from contracts.artkit import ShapeError

_BLOCK = 200_000                 # points given to a field at once
_CORNERS = np.array([(i & 1, i >> 1 & 1, i >> 2 & 1) for i in range(8)])


def _array(value, shape, what):
    found = np.array(value, np.float64)
    if found.shape != shape or not np.isfinite(found).all():
        raise ShapeError(f"{what} is not finite numbers of shape {shape}")
    return found


def _positive(value, what):
    if not (np.isfinite(value) and value > 0):
        raise ShapeError(f"{what} must be above 0, not {value}")
    return float(value)


def cone(a, b, ra, rb):
    """A segment from a to b with a radius that goes from ra to rb, round at both ends."""
    a, b = _array(a, (3,), "cone: a"), _array(b, (3,), "cone: b")
    if not (np.isfinite(ra) and np.isfinite(rb) and ra >= 0 and rb >= 0 and ra + rb > 0):
        raise ShapeError(f"cone: radii {ra} and {rb} give no shape")
    axis = b - a
    length2 = float(axis @ axis)
    if length2 == 0:
        raise ShapeError("cone: both ends are one point")

    def field(points):
        points = np.asarray(points, np.float64)
        t = np.clip((points - a) @ axis / length2, 0, 1)
        return np.linalg.norm(points - a - t[..., None] * axis, axis=-1) - (ra + (rb - ra) * t)

    return field


def ellipsoid(centre, radii):
    """Exact on the surface and for a ball; elsewhere close to the distance."""
    centre, radii = _array(centre, (3,), "ellipsoid: centre"), _array(radii, (3,), "ellipsoid: radii")
    if not (radii > 0).all():
        raise ShapeError(f"ellipsoid: radii {radii.tolist()} give no shape")

    def field(points):
        q = (np.asarray(points, np.float64) - centre) / radii
        k0 = np.linalg.norm(q, axis=-1)
        k1 = np.linalg.norm(q / radii, axis=-1)
        # at the centre itself the quotient is 0 / 0
        return np.where(k1 > 0, k0 * (k0 - 1) / np.where(k1 > 0, k1, 1), -radii.min())

    return field


def union(fields, blend):
    """The nearest of the fields; `blend` rounds the joins over that width, 0 is the plain minimum."""
    fields = tuple(fields)
    if not fields:
        raise ShapeError("union: no fields")
    if not (np.isfinite(blend) and blend >= 0):
        raise ShapeError(f"union: blend {blend}")

    def field(points):
        d = fields[0](points)
        for other in fields[1:]:
            e = other(points)
            if blend == 0:
                d = np.minimum(d, e)
            else:
                h = np.clip(.5 + .5 * (e - d) / blend, 0, 1)
                d = e + (d - e) * h - blend * h * (1 - h)
        return d

    return field


def _sample(field, points):
    values = np.concatenate([np.asarray(field(points[i:i + _BLOCK]), np.float64)
                             for i in range(0, len(points), _BLOCK)])
    if values.shape != (len(points),) or not np.isfinite(values).all():
        raise ShapeError("the field does not give one finite distance per point")
    return values


def surface_nets(field, lo, hi, cell):
    """Points and faces of the surface inside the box lo..hi: one point in every cell the surface crosses, a quad
    around every grid edge it cuts. The box must hold the whole shape."""
    lo, hi = _array(lo, (3,), "surface_nets: lo"), _array(hi, (3,), "surface_nets: hi")
    cell = _positive(cell, "surface_nets: cell")
    if not (hi > lo).all():
        raise ShapeError("surface_nets: the box is empty")
    n = np.ceil((hi - lo) / cell).astype(int) + 1
    axes = [lo[i] + cell * np.arange(n[i]) for i in range(3)]
    grid = np.stack(np.meshgrid(*axes, indexing="ij"), -1)
    values = _sample(field, grid.reshape(-1, 3)).reshape(tuple(n))
    inside = values < 0
    if not inside.any():
        raise ShapeError("surface_nets: the shape is empty")
    border = np.ones(tuple(n), bool)
    border[1:-1, 1:-1, 1:-1] = False
    if (inside & border).any():
        raise ShapeError("surface_nets: the shape is inside out or leaves the box")

    # the point of a cell is the mean of the places where the surface cuts its edges
    total, cuts = np.zeros(tuple(n - 1) + (3,)), np.zeros(tuple(n - 1))
    for first in _CORNERS:
        for axis in range(3):
            if first[axis]:
                continue
            second = first.copy()
            second[axis] = 1
            a, b = (values[tuple(slice(c[k], n[k] - 1 + c[k]) for k in range(3))] for c in (first, second))
            cut = (a < 0) != (b < 0)
            t = np.where(cut, a / np.where(cut, a - b, 1), 0)[..., None]
            total += cut[..., None] * (first + t * (second - first))
            cuts += cut
    used = cuts > 0
    number = np.full(used.shape, -1, np.int64)
    number[used] = np.arange(used.sum())
    points = lo + cell * (np.argwhere(used) + total[used] / cuts[used][:, None])

    faces = []
    for axis in range(3):
        low = [slice(1, n[k] - 1) for k in range(3)]
        low[axis] = slice(0, n[axis] - 1)
        high = list(low)
        high[axis] = slice(1, n[axis])
        start = inside[tuple(low)]
        cut = start != inside[tuple(high)]
        offset = np.ones(3, int)
        offset[axis] = 0
        edge = np.argwhere(cut) + offset
        u, v = np.zeros(3, int), np.zeros(3, int)
        u[(axis + 1) % 3] = v[(axis + 2) % 3] = 1
        quad = np.stack([number[tuple((edge - step).T)] for step in (u + v, v, 0 * u, u)], 1)
        leaving = start[cut]
        quad[~leaving] = quad[~leaving][:, ::-1]
        faces += [quad[:, [0, 1, 2]], quad[:, [0, 2, 3]]]
    return points, np.concatenate(faces)


def gradient(field, points, step=2e-3):
    """Unit vectors in the direction in which the distance grows, by central differences."""
    points = np.array(points, np.float64)
    if points.ndim != 2 or points.shape[1] != 3 or not np.isfinite(points).all():
        raise ShapeError("gradient: points are not finite numbers of shape (N, 3)")
    step = _positive(step, "gradient: step")
    if not len(points):
        return points
    slope = np.stack([_sample(field, points + step * axis) - _sample(field, points - step * axis)
                      for axis in np.eye(3)], 1)
    length = np.linalg.norm(slope, axis=1)
    if not (length > 0).all():
        raise ShapeError("gradient: the field has no direction at a point")
    return slope / length[:, None]
