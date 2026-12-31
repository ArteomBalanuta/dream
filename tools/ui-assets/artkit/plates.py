"""Plates and sheets: grids of points that keep their distance from the body.

A chart's step along a column index crossed with its step along a row index points outward.
"""
import numpy as np

from contracts import artkit as kit
from contracts.artkit import Chart, RigError, ShapeError, Weights

LAYER_STEP = .016       # a plate's thickness .012 and the gap .004 between two layers
MARGIN = 2e-5           # writers round positions to 1e-5, so a clearance is kept with room for that
PUSHES = 64


def _numbers(value, what):
    try:
        found = np.array(value, dtype=float)
    except (TypeError, ValueError):
        raise ShapeError(f"{what}: not an array of numbers") from None
    if not np.isfinite(found).all():
        raise ShapeError(f"{what}: not finite")
    return found


def _whole(value, least, what):
    if isinstance(value, bool) or not isinstance(value, (int, np.integer)) or value < least:
        raise ShapeError(f"{what}: {value!r} is not a whole number of {least} or more")
    return int(value)


def curve(x, y, at) -> np.ndarray:
    """Monotone cubic through (x, y) at `at`; `y` may hold several values a point. Outside x it keeps the end values."""
    x, y, at = _numbers(x, "curve: x"), _numbers(y, "curve: y"), _numbers(at, "curve: at")
    if x.ndim != 1 or len(x) < 2 or (np.diff(x) <= 0).any() or y.ndim < 1 or len(y) != len(x):
        raise ShapeError("curve: needs two or more rising x and one y for each")
    values = y.reshape(len(x), -1)
    step = np.diff(x)[:, None]
    secant = np.diff(values, axis=0) / step
    slope = np.concatenate([secant[:1], np.zeros_like(values[1:-1]), secant[-1:]])
    if len(x) > 2:
        # the weighted harmonic mean of the neighbouring secants, flat where they disagree in sign (Fritsch, Carlson)
        before, after = secant[:-1], secant[1:]
        w1, w2 = 2 * step[1:] + step[:-1], step[1:] + 2 * step[:-1]
        same = before * after > 0
        below = w1 / np.where(same, before, 1) + w2 / np.where(same, after, 1)
        slope[1:-1] = np.where(same, (w1 + w2) / np.where(same, below, 1), 0)
    q = np.clip(at.ravel(), x[0], x[-1])
    i = np.clip(np.searchsorted(x, q, "right") - 1, 0, len(x) - 2)
    h = step[i]
    t = (q - x[i])[:, None] / h
    got = ((2 * t**3 - 3 * t**2 + 1) * values[i] + (t**3 - 2 * t**2 + t) * h * slope[i]
           + (-2 * t**3 + 3 * t**2) * values[i + 1] + (t**3 - t**2) * h * slope[i + 1])
    return got.reshape(at.shape + y.shape[1:])


def limb(a, b, rows) -> np.ndarray:
    """Rows (t, r_side, r_front[, dx[, dz]]) along the bone from `a` to `b` -> rows for `plate`."""
    a, b = _numbers(a, "limb: a"), _numbers(b, "limb: b")
    if a.shape != (3,) or b.shape != (3,):
        raise ShapeError("limb: a bone runs between two points")
    found = []
    for row in rows:
        row = _numbers(row, "limb: rows")
        if row.ndim != 1 or not 3 <= len(row) <= 5:
            raise ShapeError("limb: a row is t, r_side, r_front and optionally dx and dz")
        t, side, front, dx, dz = np.concatenate([row, np.zeros(5 - len(row))])
        found.append([*(a + (b - a) * t + [dx, 0, dz]), side, front])
    if not found:
        raise ShapeError("limb: no rows")
    return np.array(found)


def _unit(vectors, what):
    length = np.linalg.norm(vectors, axis=-1, keepdims=True)
    if not (length > 1e-12).all():
        raise ShapeError(f"{what}: has no area")
    return vectors / length


def _crosses(points, wrap):
    """Column step crossed with row step at every point; `wrap`: the last column repeats the first."""
    if wrap:
        around = np.concatenate([points[:, -2:-1], points, points[:, 1:2]], axis=1)
        across = around[:, 2:] - around[:, :-2]
    else:
        across = np.gradient(points, axis=1)
    return np.cross(across, np.gradient(points, axis=0))


def _normals(points, wrap, what):
    return _unit(_crosses(points, wrap), what)


def _chart(name, material, points, weights, layer, wrap):
    return Chart(name, points, _normals(points, wrap, name), material, weights, layer, wrap)


def _samples(rows, cols, wrap):
    """Index sets whose mean is a point of the grid's surface: the points, the middles of the edges and diagonals and
    the middles of the triangles of either diagonal. `cols` counts the distinct columns."""
    ids = np.arange(rows * cols).reshape(rows, cols)
    right = np.roll(ids, -1, axis=1) if wrap else ids[:, 1:]
    left = ids if wrap else ids[:, :-1]
    a, b, c, d = left[:-1], right[:-1], right[1:], left[1:]

    def stack(*corners):
        return np.stack([x.ravel() for x in corners], 1)

    return [ids.reshape(-1, 1),
            np.concatenate([stack(left, right), stack(ids[:-1], ids[1:]), stack(a, c), stack(b, d)]),
            np.concatenate([stack(a, b, c), stack(a, c, d), stack(a, b, d), stack(b, c, d)])]


def _distances(base, points, name):
    found = np.asarray(base(points), dtype=float)
    if found.shape != (len(points),) or not np.isfinite(found).all():
        raise ShapeError(f"{name}: the base field gives no distance")
    return found


def _outward(base, points, name):
    found = np.asarray(kit.gradient(base, points), dtype=float)
    if found.shape != points.shape or not np.isfinite(found).all():
        raise ShapeError(f"{name}: the base field gives no direction")
    return found


def _push(base, points, distance, samples, name):
    """Moves points outward until every sample of the surface lies `distance` or more from `base`."""
    points = points.copy()
    # the points alone first: a triangle between points deep inside would throw its corners far too far out
    for groups in (samples[:1], samples):
        for _ in range(PUSHES):
            short = np.zeros(len(points))
            for ids in groups:
                missing = distance + MARGIN - _distances(base, points[ids].mean(axis=1), name)
                np.maximum.at(short, ids.ravel(), np.repeat(missing, ids.shape[1]))
            move = short > MARGIN / 2
            if not move.any():
                break
            points[move] += _outward(base, points[move], name) * short[move, None]
        else:
            raise ShapeError(f"{name}: cannot be cleared to {distance} from the base")
    return points


def _rigid_weights(weights, name):
    rig = kit.load_rig()
    joints, share = np.asarray(weights.joints), _numbers(weights.weights, f"{name}: weights")
    if joints.shape != (1, 4) or share.shape != (1, 4) or not np.issubdtype(joints.dtype, np.integer):
        raise ShapeError(f"{name}: a plate takes one row of weights, from rigid or lame")
    if (share < 0).any() or abs(share.sum() - 1) > 1e-6:
        raise ShapeError(f"{name}: weights are 0 or more and sum to 1")
    used = joints[share > 0]
    if (used < 0).any() or (used >= len(rig.joints)).any():
        raise RigError(f"{name}: unknown joint")
    names = {rig.joints[j] for j in used}
    if not (len(names) == 1 or (len(names) == 2 and names & set(rig.helpers))):
        raise ShapeError(f"{name}: a plate rides one joint, or a joint and a helper")


def _angles(nu, arc, name):
    if arc is None:
        return np.radians(np.linspace(-180, 180, nu + 1))
    ends = _numbers(arc, f"{name}: arc")
    if ends.shape != (2,) or not 0 < ends[1] - ends[0] < 360:
        raise ShapeError(f"{name}: an arc runs upward over less than 360 degrees")
    return np.radians(np.linspace(ends[0], ends[1], nu + 1))


def _surface(rows, angles, nv, wrap, name):
    """The grid the rows describe, rows along the first axis, and each point's offset from its row's centre."""
    r = curve(np.linspace(0, 1, len(rows)), rows, np.linspace(0, 1, nv + 1))
    offset = np.zeros((nv + 1, len(angles), 3))
    offset[..., 0] = r[:, 3:4] * np.sin(angles)
    offset[..., 2] = r[:, 4:5] * np.cos(angles)
    points = r[:, None, :3] + offset
    if wrap:
        points[:, -1] = points[:, 0]
    return points, offset


def _faces_inward(points, offset, base, wrap, name):
    normals = _normals(points, wrap, name)
    if base is None:
        way = offset
    else:
        way = _outward(base, points.reshape(-1, 3), name).reshape(points.shape)
    side = np.einsum("rci,rci->rc", normals, way).mean() / max(np.linalg.norm(way, axis=-1).mean(), 1e-12)
    if abs(side) < 1e-3:
        raise ShapeError(f"{name}: no outward side")
    return side < 0


def plate(name, material, rows, weights, *, layer, base, clear, nu=20, nv=6, arc=None, keel=None, hem0=None,
          hem1=None, thick=.012, rim=None, rim_material=None) -> list[Chart]:
    """A closed rigid plate: outer face `name`, then `name.inner` and the edges.

    `rows` (cx, cy, cz, r_side, r_front) describe the outer face; `arc` is in degrees, 0 = front, 90 = the figure's
    left, None = all round. The inner face is pushed to `clear` from `base` and lies `layer` times LAYER_STEP further
    out. Without a `base` there is nothing to clear, so `clear` must be 0.
    """
    for option, value in (("keel", keel), ("hem0", hem0), ("hem1", hem1), ("rim", rim), ("rim_material", rim_material)):
        if value is not None:
            raise NotImplementedError(f"artkit: plate({option})")
    wrap = arc is None
    nu, nv = _whole(nu, 3 if wrap else 1, f"{name}: nu"), _whole(nv, 1, f"{name}: nv")
    layer = _whole(layer, 0, f"{name}: layer")
    thick, clear = _numbers(thick, f"{name}: thick"), _numbers(clear, f"{name}: clear")
    if thick.ndim or thick <= 0 or clear.ndim or clear < 0:
        raise ShapeError(f"{name}: thick is above 0 and clear is 0 or more")
    if base is None and clear != 0:
        raise ShapeError(f"{name}: clear without a base")
    rows = _numbers(rows, f"{name}: rows")
    if rows.ndim != 2 or len(rows) < 2 or rows.shape[1] != 5 or (rows[:, 3:] <= thick).any():
        raise ShapeError(f"{name}: two or more rows of cx, cy, cz and two radii above thick")
    _rigid_weights(weights, name)

    angles = _angles(nu, arc, name)
    points, offset = _surface(rows, angles, nv, wrap, name)
    if _faces_inward(points, offset, base, wrap, name):
        # columns run the other way, so that the rows keep their order
        points, offset = _surface(rows, angles[::-1], nv, wrap, name)

    def closed(grid):
        return np.concatenate([grid, grid[:, :1]], axis=1) if wrap else grid

    cols = nu if wrap else nu + 1
    face = points[:, :cols]
    under = face - _normals(points, wrap, name)[:, :cols] * thick
    if base is None:
        under = under + _normals(closed(under), wrap, name)[:, :cols] * (layer * LAYER_STEP)
    else:
        samples = _samples(nv + 1, cols, wrap)
        flat = _push(base, under.reshape(-1, 3), float(clear), samples, name)
        if layer:
            flat = flat + _outward(base, flat, name) * (layer * LAYER_STEP)
            flat = _push(base, flat, float(clear) + layer * LAYER_STEP, samples, name)
        under = flat.reshape(under.shape)
    under = closed(under)
    over = under + _normals(under, wrap, name) * thick

    def chart(part, grid, wrapped):
        return _chart(f"{name}.{part}" if part else name, material, grid, weights, layer, wrapped)

    def edge(part, outer, within, wrapped):
        return chart(part, np.stack([outer, within]), wrapped)

    # each edge runs so that its column step crossed with the step from outer to inner points away from the plate
    charts = [chart("", over, wrap), chart("inner", under[:, ::-1], wrap),
              edge("edge0", over[0, ::-1], under[0, ::-1], wrap), edge("edge1", over[-1], under[-1], wrap)]
    if not wrap:
        charts += [edge("side0", over[:, 0], under[:, 0], False),
                   edge("side1", over[::-1, -1], under[::-1, -1], False)]
    return charts


def sheet(name, material, rows, cols, at, weights, *, layer) -> list[Chart]:
    """One open chart of `rows` by `cols` points.

    `at(u, v)` takes two (rows, cols) arrays, u from 0 to 1 along the columns and v from 0 to 1 down the rows, and
    gives the points (rows, cols, 3). `weights` holds one row, or one for each point, row by row.
    """
    rows, cols = _whole(rows, 2, f"{name}: rows"), _whole(cols, 2, f"{name}: cols")
    layer = _whole(layer, 0, f"{name}: layer")
    if len(weights.weights) not in (1, rows * cols) or len(weights.joints) != len(weights.weights):
        raise ShapeError(f"{name}: one row of weights, or one for each of the {rows * cols} points")
    u, v = np.meshgrid(np.linspace(0, 1, cols), np.linspace(0, 1, rows))
    points = _numbers(at(u, v), f"{name}: points")
    if points.shape != (rows, cols, 3):
        raise ShapeError(f"{name}: points have the shape {points.shape}, not {(rows, cols, 3)}")
    crosses = _crosses(points, False)
    # a tip, where a row or column is in one place, has no direction of its own: it takes the nearest one there is
    has = np.linalg.norm(crosses, axis=-1) > 1e-12
    good = np.argwhere(has)
    if len(good):
        for bad in np.argwhere(~has):
            row, col = good[np.abs(good - bad).sum(axis=1).argmin()]
            crosses[tuple(bad)] = crosses[row, col]
    return [Chart(name, points, _unit(crosses, name), material, weights, layer, False)]


def _other_side(name):
    swap = {"-l": "-r", "-r": "-l"}
    return ".".join(part[:-2] + swap[part[-2:]] if part[-2:] in swap else part for part in name.split("."))


def mirrored(charts) -> list[Chart]:
    """The charts mirrored in x, left and right swapped in names and joints; they still face outward."""
    charts = list(charts)
    if not charts:
        raise ShapeError("mirrored: no charts")
    joints = kit.load_rig().joints
    index = {joint: i for i, joint in enumerate(joints)}
    flip = np.array([-1., 1., 1.])
    found = []
    for chart in charts:
        rows, cols = chart.points.shape[:2]
        ids, share = chart.weights.joints.copy(), chart.weights.weights.copy()
        for old in np.unique(ids[share > 0]):
            if not 0 <= old < len(joints) or _other_side(joints[old]) not in index:
                raise RigError(f"{chart.name}: a joint without another side")
        swapped = np.array([index.get(_other_side(joint), i) for i, joint in enumerate(joints)])
        ids[share > 0] = swapped[ids[share > 0]]
        if len(ids) > 1:
            # columns are reversed below, and each point keeps its own weights
            ids, share = (a.reshape(rows, cols, -1)[:, ::-1].reshape(a.shape) for a in (ids, share))
        found.append(Chart(_other_side(chart.name), chart.points[:, ::-1] * flip, chart.normals[:, ::-1] * flip,
                           chart.material, Weights(ids, share), chart.layer, chart.wrap))
    return found
