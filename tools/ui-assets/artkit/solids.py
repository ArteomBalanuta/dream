"""Solid forms as charts: prisms, lofts, tubes and spikes.

A chart is a grid of points; column step x row step points outward. A cap is a grid with one row drawn into one point.
The first chart of a form has the name given, the others add `.<part>`.
"""
from __future__ import annotations

import numpy as np

from contracts.artkit import Chart, ShapeError, Weights


def _numbers(value, what):
    found = np.array(value, np.float64)
    if not np.isfinite(found).all():
        raise ShapeError(f"{what} is not finite")
    return found


def _unit(vector, what):
    length = np.linalg.norm(vector)
    if not length > 1e-12:
        raise ShapeError(f"{what} has no direction")
    return vector / length


def _check_weights(name, weights, rows):
    """One row for the whole form, or `rows` of them."""
    joints, share = np.asarray(weights.joints), np.asarray(weights.weights)
    if joints.shape != share.shape or joints.ndim != 2 or joints.shape[1] != 4 or len(joints) not in (1, rows):
        raise ShapeError(f"{name}: weights need one row" + (f" or {rows}" if rows > 1 else ""))
    if not np.isfinite(share).all():
        raise ShapeError(f"{name}: weights are not finite")


def _triangle_normals(points):
    """Per cell of an (R,C,3) grid its two triangles' (corner places, area vector)."""
    at = np.arange(points.shape[0] * points.shape[1]).reshape(points.shape[:2])
    a, b, c, d = at[:-1, :-1].ravel(), at[:-1, 1:].ravel(), at[1:, 1:].ravel(), at[1:, :-1].ravel()
    corners = np.concatenate([np.stack([a, b, c], 1), np.stack([a, c, d], 1)])
    p = points.reshape(-1, 3)[corners]
    return corners, np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])


def _chart(name, material, points, weights, layer, wrap=False):
    """A chart with area-weighted normals. The points of a row drawn into one place share one normal."""
    # a cell gives all four corners the same share, so the way it is cut in two does not lean the normals
    cell = np.cross(points[1:, 1:] - points[:-1, :-1], points[1:, :-1] - points[:-1, 1:])
    normals = np.zeros_like(points)
    for rows in (slice(None, -1), slice(1, None)):
        for cols in (slice(None, -1), slice(1, None)):
            normals[rows, cols] += cell
    if wrap:
        seam = normals[:, 0] + normals[:, -1]
        normals[:, 0] = normals[:, -1] = seam
    for row in range(len(points)):
        if not np.allclose(points[row], points[row, 0], rtol=0, atol=1e-12):
            continue
        normals[row] = normals[row, :-1 if wrap else None].sum(0)
        if wrap:
            # the point of a cone: the line from the middle of the ring beside it leaves every face on one side,
            # which the sum over unequal faces need not
            axis = points[row, 0] - points[row - 1 if row else 1, :-1].mean(0)
            if np.linalg.norm(axis) > 1e-9:
                normals[row] = np.copysign(1, axis @ normals[row, 0]) * axis
    length = np.linalg.norm(normals, axis=-1, keepdims=True)
    # a point where every face has no area has no side; such faces are never drawn
    normals = np.where(length > 1e-12, normals / np.maximum(length, 1e-12), (0., 1., 0.))
    return Chart(name, points, normals, material, weights, layer, wrap)


def _require_outward(name, grids):
    """A ShapeError unless the closed surface of these grids holds a volume with its faces outward."""
    every = np.concatenate([g.reshape(-1, 3) for g in grids])
    centre, size = every.mean(0), np.linalg.norm(np.ptp(every, axis=0))
    volume = 0.
    for grid in grids:
        corners, _ = _triangle_normals(grid)
        p = grid.reshape(-1, 3)[corners] - centre
        volume += float((p[:, 0] * np.cross(p[:, 1], p[:, 2])).sum()) / 6
    if not volume > 1e-12 * size ** 3:
        raise ShapeError(f"{name}: the form is " + ("inside out" if volume < -1e-12 * size ** 3 else "empty"))


def _cap(ring, centre, at_start):
    """The disc that closes a ring whose points run counter-clockwise about the way from the start to the end."""
    middle = np.broadcast_to(centre, ring.shape)
    return np.stack([middle, ring] if at_start else [ring, middle])


def prism(name, material, outline, origin, ex, ey, thick, weights, *, bulge=0., layer=0):
    """An outline in the plane of ex and ey, `thick` across it; flat faces with hard edges. The front is the side of
    ex x ey, and `bulge` raises a point on it. The outline may run either way round; every edge must be seen from its
    mean point."""
    outline = _numbers(outline, f"{name}: outline")
    origin, ex, ey = (_numbers(v, f"{name}: {what}") for v, what in ((origin, "origin"), (ex, "ex"), (ey, "ey")))
    if outline.ndim != 2 or outline.shape[1] != 2 or len(outline) < 3:
        raise ShapeError(f"{name}: an outline is at least three points (x, y)")
    if not (np.isfinite(thick) and thick > 0 and np.isfinite(bulge) and bulge >= 0):
        raise ShapeError(f"{name}: thickness {thick} and bulge {bulge} give no solid")
    _check_weights(name, weights, 1)
    ex = _unit(ex, f"{name}: ex")
    ey = _unit(ey - (ey @ ex) * ex, f"{name}: ey beside ex")
    ez = np.cross(ex, ey)

    mean = outline.mean(0)
    arm = outline - mean
    after = np.roll(arm, -1, axis=0)
    turn = arm[:, 0] * after[:, 1] - arm[:, 1] * after[:, 0]
    if turn.sum() < 0:
        outline, arm, after = outline[::-1], arm[::-1], np.roll(arm[::-1], -1, axis=0)
        turn = arm[:, 0] * after[:, 1] - arm[:, 1] * after[:, 0]
    # one turn about the mean, always forward: a simple outline that the fan from the mean fills once
    angles = np.arctan2(turn, (arm * after).sum(1))
    if not ((turn > 1e-12).all() and abs(angles.sum() - 2 * np.pi) < 1e-6):
        raise ShapeError(f"{name}: the outline crosses itself or has no area about its mean point")

    loop = origin + outline[:, :1] * ex + outline[:, 1:] * ey
    centre = origin + mean[0] * ex + mean[1] * ey
    half = thick / 2 * ez
    front, back = loop + half, loop - half
    after_front, after_back = np.roll(front, -1, axis=0), np.roll(back, -1, axis=0)

    faces = []
    if bulge > 0:
        apex = centre + half + bulge * ez
        faces += [(name if k == 0 else f"{name}.front{k}", np.stack([[front[k], after_front[k]], [apex, apex]]), False)
                  for k in range(len(loop))]
    else:
        faces.append((name, _cap(np.concatenate([front, front[:1]]), centre + half, False), True))
    faces.append((f"{name}.back", _cap(np.concatenate([back, back[:1]]), centre - half, True), True))
    faces += [(f"{name}.side{k}", np.stack([[back[k], after_back[k]], [front[k], after_front[k]]]), False)
              for k in range(len(loop))]
    _require_outward(name, [grid for _, grid, _ in faces])
    return [_chart(part, material, grid, weights, layer, wrap) for part, grid, wrap in faces]


def loft(name, material, sections, weights, *, layer=0, caps=True):
    """A skin over closed sections of equally many points, each counter-clockwise about the way to the next one and
    without the first point repeated. `weights`: one row, or one per point, section by section."""
    if len(sections) < 2 or len({np.shape(s) for s in sections}) != 1:
        raise ShapeError(f"{name}: a loft needs two or more sections of one length")
    rings = _numbers(sections, f"{name}: sections")
    if rings.ndim != 3 or rings.shape[1] < 3 or rings.shape[2] != 3:
        raise ShapeError(f"{name}: a section is at least three points (x, y, z)")
    count, points = rings.shape[:2]
    _check_weights(name, weights, count * points)

    side = np.concatenate([rings, rings[:, :1]], axis=1)
    ends = [_cap(side[0], rings[0].mean(0), True), _cap(side[-1], rings[-1].mean(0), False)]
    _require_outward(name, [side, *ends])

    def rows(numbers):
        """The weights of the caller's points `numbers`."""
        if len(weights.joints) == 1:
            return weights
        return Weights(np.asarray(weights.joints)[numbers.ravel()], np.asarray(weights.weights)[numbers.ravel()])

    number = np.arange(count * points).reshape(count, points)
    around = np.concatenate([number, number[:, :1]], axis=1)
    charts = [_chart(name, material, side, rows(around), layer, True)]
    if caps:
        # the centre of a cap takes the weights of the ring point beside it
        for part, grid, ring in (("start", ends[0], around[0]), ("end", ends[1], around[-1])):
            charts.append(_chart(f"{name}.{part}", material, grid, rows(np.stack([ring, ring])), layer, True))
    return charts


def _ring(centre, a, b, radius, sides):
    """sides + 1 points about centre, from a towards b; the last is the first."""
    angle = 2 * np.pi * (np.arange(sides + 1) % sides) / sides
    return centre + radius * (np.cos(angle)[:, None] * a + np.sin(angle)[:, None] * b)


def _across(way):
    """A unit vector at right angles to the unit vector `way`."""
    other = np.array((0., 0., 1.) if abs(way[2]) < .9 else (1., 0., 0.))
    return _unit(np.cross(other, way), "axis")


def _sides(name, sides):
    if sides < 3:
        raise ShapeError(f"{name}: {sides} sides enclose nothing")


def tube(name, material, path, radii, weights, *, sides=8, layer=0):
    """Rings of `sides` about the points of a path, one radius per point, closed at both ends. A turn of more than a
    right angle at one point folds the tube there; give a bend more points."""
    path, radii = _numbers(path, f"{name}: path"), _numbers(radii, f"{name}: radii")
    if path.ndim != 2 or path.shape[1] != 3 or len(path) < 2 or radii.shape != (len(path),):
        raise ShapeError(f"{name}: a path is two or more points, each with a radius")
    if not ((radii >= 0).all() and radii.any()):
        raise ShapeError(f"{name}: radii must be 0 or more, and not all 0")
    _sides(name, sides)
    _check_weights(name, weights, 1)
    steps = [_unit(step, f"{name}: a step of the path") for step in np.diff(path, axis=0)]
    ways = [steps[0]] + [_unit(a + b, f"{name}: a turn of the path") for a, b in zip(steps, steps[1:])] + [steps[-1]]

    rings, a = [], _across(ways[0])
    for centre, way, radius in zip(path, ways, radii):
        # carried along the path, so the rings do not twist against each other
        a = a - (a @ way) * way
        a = a / np.linalg.norm(a) if np.linalg.norm(a) > 1e-6 else _across(way)
        rings.append(_ring(centre, a, np.cross(way, a), radius, sides))
    side = np.stack(rings)
    grids = [(name, side), (f"{name}.start", _cap(side[0], path[0], True)),
             (f"{name}.end", _cap(side[-1], path[-1], False))]
    _require_outward(name, [grid for _, grid in grids])
    return [_chart(part, material, grid, weights, layer, True) for part, grid in grids]


def spike(name, material, base, direction, radius, length, weights, *, sides=3, layer=0):
    """A pyramid of `sides` flat faces on a base of `radius` about `base`, its point `length` along `direction`."""
    base, direction = _numbers(base, f"{name}: base"), _numbers(direction, f"{name}: direction")
    if not (np.isfinite(radius) and radius > 0 and np.isfinite(length) and length > 0):
        raise ShapeError(f"{name}: radius {radius} and length {length} give no solid")
    _sides(name, sides)
    _check_weights(name, weights, 1)
    way = _unit(direction, f"{name}: direction")
    a = _across(way)
    ring = _ring(base, a, np.cross(way, a), radius, sides)
    apex = base + length * way
    grids = [(name if k == 0 else f"{name}.{k}", np.stack([ring[k:k + 2], [apex, apex]]), False) for k in range(sides)]
    grids.append((f"{name}.base", _cap(ring, base, True), True))
    _require_outward(name, [grid for _, grid, _ in grids])
    return [_chart(part, material, grid, weights, layer, wrap) for part, grid, wrap in grids]
