"""Plates and sheets: grids of points that keep their distance from the body.

A chart's step along a column index crossed with its step along a row index points outward.
"""
import numpy as np

from contracts import artkit as kit
from contracts.artkit import Chart, RigError, ShapeError, Weights

THICKNESS = .012        # of the plates that the layers above are built over
GAP = .004              # between two layers
LAYER_STEP = THICKNESS + GAP
MARGIN = 2e-5           # writers round positions to 1e-5, so a clearance is kept with room for that
PUSHES = 64
PARTINGS = 100          # rounds of PART to take a layer out of the one below
PART = .002
SMOOTHINGS = 20         # rounds to take the folds out of a layer
EDGES = ("edge0", "edge1", "side0", "side1")    # the edges a rim can lie on
# a rim's cross section: (out beyond the edge, up from the plate) in heights of the rim; the foot goes down the edge
ROLL = ((-1.3, -.1), (-.35, 1.), (.75, .25))
FOOT = (.1, .75)        # out in heights of the rim, down in thicknesses of the plate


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


def _triangles(ids):
    """Both triangles of every cell of a grid of point numbers, split as `build_mesh` splits them."""
    a, b, c, d = ids[:-1, :-1], ids[:-1, 1:], ids[1:, 1:], ids[1:, :-1]
    return np.concatenate([np.stack([a, b, c], -1).reshape(-1, 3), np.stack([a, c, d], -1).reshape(-1, 3)])


def _pierced(edged, faces):
    """Which triangles of `edged` have an edge through one of `faces`, and which of `faces` are passed through."""
    start = edged.reshape(-1, 3)
    end = np.roll(edged, -1, axis=1).reshape(-1, 3)
    low, high = faces.min(axis=1), faces.max(axis=1)
    near = np.ones((len(start), len(faces)), bool)
    for axis in range(3):
        near &= np.minimum(start[:, axis], end[:, axis])[:, None] <= high[:, axis]
        near &= np.maximum(start[:, axis], end[:, axis])[:, None] >= low[:, axis]
    i, j = np.nonzero(near)
    origin, step = start[i], end[i] - start[i]
    corner, one, two = faces[j, 0], faces[j, 1] - faces[j, 0], faces[j, 2] - faces[j, 0]
    across = np.cross(step, two)
    det = np.einsum("ij,ij->i", across, one)
    flat = np.abs(det) <= 1e-14
    scale = 1 / np.where(flat, 1, det)
    offset = origin - corner
    u = np.einsum("ij,ij->i", offset, across) * scale
    turned = np.cross(offset, one)
    v = np.einsum("ij,ij->i", step, turned) * scale
    w = np.einsum("ij,ij->i", two, turned) * scale
    hit = ~flat & (u >= 0) & (v >= 0) & (u + v <= 1) & (w >= 0) & (w <= 1)
    return i[hit] // 3, j[hit]


def _closed_parts(outer, within, wrap):
    """The charts of a closed plate between two grids of points or point numbers: (part, grid, wraps).

    Each edge runs so that its column step crossed with the step from outer to inner points away from the plate."""
    found = [("", outer, wrap), ("inner", within[:, ::-1], wrap),
             ("edge0", np.stack([outer[0, ::-1], within[0, ::-1]]), wrap),
             ("edge1", np.stack([outer[-1], within[-1]]), wrap)]
    if not wrap:
        found += [("side0", np.stack([outer[:, 0], within[:, 0]]), False),
                  ("side1", np.stack([outer[::-1, -1], within[::-1, -1]]), False)]
    return found


def _faces_of(parts):
    """The corners of every triangle of these charts."""
    found = []
    for _, grid, _ in parts:
        rows, cols = grid.shape[:2]
        found.append(grid.reshape(rows * cols, -1)[_triangles(np.arange(rows * cols).reshape(rows, cols))])
    return np.concatenate(found)


def _part(base, flat, numbers, shell, below, name):
    """Moves points of the inner face outward until no face of the plate over it crosses one of `below`.

    `shell(flat)` gives the plate's triangles and `numbers` the inner point behind each of their corners."""
    for round_ in range(PARTINGS + 1):
        mine = shell(flat)
        first, _ = _pierced(mine, below)
        _, second = _pierced(below, mine)
        crossing = np.unique(numbers[np.concatenate([first, second])])
        if not len(crossing):
            return flat
        if round_ < PARTINGS:
            flat[crossing] += _outward(base, flat[crossing], name) * PART
    raise ShapeError(f"{name}: cannot be kept out of the layer below")


def _closed(grid, wrap):
    """`grid` with its first column repeated at the end when the plate runs all round."""
    return np.concatenate([grid, grid[:, :1]], axis=1) if wrap else grid


def _turned(asked, grid, wrap, name):
    """Which points of a closed grid have a normal, or a triangle, turned against the one at the same place of the
    `asked` grid."""
    rows, cols = grid.shape[:2]
    marked = (np.einsum("rci,rci->rc", _normals(grid, wrap, name), _normals(asked, wrap, name)) <= 0).ravel()
    ids = _triangles(np.arange(rows * cols).reshape(rows, cols))

    def faces(points):
        a, b, c = points.reshape(-1, 3)[ids].transpose(1, 0, 2)
        return np.cross(b - a, c - a)

    marked[ids[np.einsum("ij,ij->i", faces(grid), faces(asked)) <= 0]] = True
    marked = marked.reshape(rows, cols)
    if wrap:
        marked[:, 0] |= marked[:, -1]
        marked[:, -1] = marked[:, 0]
    return marked


def _smoothed(grid, marked, wrap):
    """The distinct columns of a closed grid; marked points and those next to them move halfway to the mean of
    their four neighbours."""
    cols = grid.shape[1] - wrap
    points, marked = grid[:, :cols], marked[:, :cols]
    if wrap:
        around = np.concatenate([marked[:, -1:], marked, marked[:, :1]], axis=1)
        sides = np.concatenate([points[:, -1:], points, points[:, :1]], axis=1)
    else:
        around = np.pad(marked, ((0, 0), (1, 1)))
        # an edge point's missing neighbour continues the edge in a straight line
        sides = np.pad(points, ((0, 0), (1, 1), (0, 0)), "reflect", reflect_type="odd")
    near = np.lib.stride_tricks.sliding_window_view(np.pad(around, ((1, 1), (0, 0))), (3, 3)).any(axis=(-1, -2))
    ends = np.pad(points, ((1, 1), (0, 0), (0, 0)), "reflect", reflect_type="odd")
    mean = (sides[:, :-2] + sides[:, 2:] + ends[:-2] + ends[2:]) / 4
    return np.where(near[..., None], (points + mean) / 2, points)


def _check_clear(base, charts, clear):
    """Every chart, the outer face and the edges too, keeps `clear` from `base`."""
    for chart in charts:
        rows, cols = chart.points.shape[:2]
        points = chart.points.reshape(-1, 3)
        nearest = min(_distances(base, points[ids].mean(axis=1), chart.name).min()
                      for ids in _samples(rows, cols, False))
        if nearest < clear:
            raise ShapeError(f"{chart.name}: comes to {nearest:.6f} from the base, not {clear}")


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


def _called(name, option, call):
    """What a caller's function gives, as numbers; its own failure to take the arguments is a wrong value."""
    try:
        return _numbers(call(), f"{name}: {option}")
    except ShapeError:
        raise
    except (TypeError, ValueError) as error:
        raise ShapeError(f"{name}: {option}: {error}") from None


def _hem(hem, u, plain, name, option):
    """The share of the rows at which an edge lies, for each column."""
    if hem is None:
        return np.full(len(u), plain)
    if not callable(hem):
        raise ShapeError(f"{name}: {option} is a function of u, not {hem!r}")
    found = [_called(name, option, lambda: hem(float(x))) for x in u]
    if any(share.ndim for share in found):
        raise ShapeError(f"{name}: {option} gives one share of the rows for each u")
    return np.array(found)


def _surface(rows, angles, u, nv, name, *, wrap, keel, hem0, hem1, floor):
    """The grid the rows describe, rows along the first axis, and each point's offset from its row's centre.

    `u` runs from -1 to 1 across the plate, one for each of the `angles`; every radius stays above `floor`."""
    first, last = _hem(hem0, u, 0., name, "hem0"), _hem(hem1, u, 1., name, "hem1")
    if not (last - first > 1e-6).all():
        raise ShapeError(f"{name}: hem0 reaches hem1, the first edge lies before the last")
    v = first + (last - first) * np.linspace(0, 1, nv + 1)[:, None]
    r = curve(np.linspace(0, 1, len(rows)), rows, v)
    # beyond the rows their first and last step go on
    steps = len(rows) - 1
    r = r + np.maximum(v - 1, 0)[..., None] * (rows[-1] - rows[-2]) * steps
    r = r + np.minimum(v, 0)[..., None] * (rows[1] - rows[0]) * steps
    if not (r[..., 3:] > floor).all():
        raise ShapeError(f"{name}: hem0 or hem1 takes the rows to a radius that is not above {floor}")
    offset = np.zeros((nv + 1, len(angles), 3))
    offset[..., 0] = r[..., 3] * np.sin(angles)
    offset[..., 2] = r[..., 4] * np.cos(angles)
    if keel is not None:
        if not callable(keel):
            raise ShapeError(f"{name}: keel is a function of angle and v, not {keel!r}")
        degrees = np.array(np.broadcast_to(np.degrees(angles), v.shape))
        factor = _called(name, "keel", lambda: np.broadcast_to(keel(degrees, v.copy()), v.shape))
        if not (r[..., 3:].min(axis=-1) * factor > floor).all():
            raise ShapeError(f"{name}: keel takes a radius to {floor} or less")
        offset *= factor[..., None]
    points = r[..., :3] + offset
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


def _layers(base, asked, under, outer_chart, *, layer, thick, clear, wrap, name):
    """The inner face of a plate on layer `layer`, built from `under` (distinct columns) one level at a time.

    Every level is pushed clear of what lies below it, and smoothed where either of its faces folds: where it turns
    against the `asked` surface."""
    rows, cols = under.shape[:2]
    samples = _samples(rows, cols, wrap)
    ids = _closed(np.arange(rows * cols).reshape(rows, cols), wrap)
    numbers = _faces_of(_closed_parts(ids, ids, wrap))[..., 0]

    def shell(points, depth):
        within = _closed(points.reshape(under.shape), wrap)
        return _faces_of(_closed_parts(within + _normals(within, wrap, name) * depth, within, wrap))

    def settled(flat, distance, depth, below):
        for round_ in range(SMOOTHINGS + 1):
            flat = _push(base, flat, distance, samples, name)
            if below is not None:
                flat = _part(base, flat, numbers, lambda points: shell(points, depth), below, name)
            inner = _closed(flat.reshape(under.shape), wrap)
            outer = inner + _normals(inner, wrap, name) * depth
            marked = _turned(asked, inner, wrap, name) | _turned(asked, outer, wrap, name)
            if not marked.any() or round_ == SMOOTHINGS:
                return flat
            if round_ == 0:
                # a face that is too close to the base is refused for that, not for folding
                _check_clear(base, [outer_chart(outer)], clear)
            flat = _smoothed(inner, marked, wrap).reshape(-1, 3)

    # this plate's own thickness counts only at its own level
    flat = settled(under.reshape(-1, 3), clear, THICKNESS if layer else thick, None)
    for level in range(1, layer + 1):
        inner = _closed(flat.reshape(under.shape), wrap)
        outer = inner + _normals(inner, wrap, name) * THICKNESS
        start = outer + _normals(outer, wrap, name) * GAP
        below = shell(flat, THICKNESS)
        flat = start[:, :cols].reshape(-1, 3)
        # along a tilted normal the gap gains less than GAP of distance from the base
        short = _distances(base, outer[:, :cols].reshape(-1, 3), name) + GAP - _distances(base, flat, name)
        flat = flat + _outward(base, flat, name) * np.maximum(short, 0)[:, None]
        flat = settled(flat, clear + level * LAYER_STEP, thick if level == layer else THICKNESS, below)
    return flat.reshape(under.shape)


def _rim_heights(rim, rim_material, wrap, name):
    """Edge -> height of its rim, checked with the material."""
    if rim is None:
        if rim_material is not None:
            raise ShapeError(f"{name}: rim_material without rim")
        return {}
    edges = EDGES[:2] if wrap else EDGES
    if not isinstance(rim, dict) or not rim or any(edge not in edges for edge in rim):
        raise ShapeError(f"{name}: rim is a height for each edge named, of edge0 and edge1, "
                         f"and with an arc of side0 and side1; not {rim!r}")
    for edge, height in rim.items():
        if isinstance(height, bool) or not isinstance(height, (int, float, np.number)) or not 0 < height < np.inf:
            raise ShapeError(f"{name}: rim {edge} has a height above 0, not {height!r}")
    if rim_material is not None and (not isinstance(rim_material, str)
                                     or rim_material not in kit.contract("actor_asset")["materials"]):
        raise ShapeError(f"{name}: rim_material {rim_material!r} is not a material kind")
    return {edge: float(rim[edge]) for edge in EDGES if edge in rim}


def _roll(base, path, normals, within, *, height, thick, closed, longer, clear, name):
    """The grid and normals of a closed roll along an edge of a plate.

    `path` are the edge's points, `normals` the plate's there and `within` the points next to them on the plate. A
    `closed` path joins its ends; an open one is closed to a point at each end, and `longer` says which ends go on
    past the corner to meet the rim of the next edge. Columns go round the cross section, rows along the edge."""
    if closed:
        along = np.roll(path, -1, axis=0) - np.roll(path, 1, axis=0)
    else:
        along = np.gradient(path, axis=0)
    along = _unit(along, name)
    up = _unit(normals - np.einsum("ij,ij->i", normals, along)[:, None] * along, name)
    out = np.cross(up, along)
    if np.einsum("ij,ij->", out, path - within) < 0:
        out = -out
    path = path.copy()
    for end, way, goes_on in ((0, -1, longer[0]), (-1, 1, longer[1])):
        if goes_on:
            path[end] += way * along[end] * ROLL[-1][0] * height
    section = [(a * height, b * height) for a, b in ROLL] + [(FOOT[0] * height, -FOOT[1] * thick)]
    points = np.stack([path + out * a + up * b for a, b in section], axis=1)
    count, round_ = points.shape[:2]
    ids = np.arange(count * round_).reshape(count, round_)
    flat = points.reshape(-1, 3)
    if closed:
        ids = np.concatenate([ids, ids[:1]])
    else:
        tips = points[[0, -1]].mean(axis=1)
        tip = len(flat) + np.arange(2)
        ids = np.concatenate([np.full((1, round_), tip[0]), ids, np.full((1, round_), tip[1])])
        flat = np.concatenate([flat, tips])
    ids = _closed(ids, True)
    a, b, c = flat[ids.ravel()[_triangles(np.arange(ids.size).reshape(ids.shape))]].transpose(1, 0, 2)
    if np.einsum("ij,ij->", a, np.cross(b, c)) < 0:
        ids = ids[:, ::-1]
    if base is not None:
        flat = _push(base, flat, clear, [ids.ravel()[group] for group in _samples(*ids.shape, False)], name)
    grid = flat[ids]
    if closed:
        crosses = _crosses(np.concatenate([grid[-2:-1], grid, grid[1:2]]), True)[1:-1]
    else:
        crosses = _crosses(grid, True)
        crosses[0], crosses[-1] = -along[0], along[-1]
    return grid, _unit(crosses, name)


def _rims(base, outer, heights, turned, *, thick, clear, name):
    """(edge, grid, normals) of the rim on every edge named. `turned`: the columns run from the arc's second angle."""
    points, normals = outer.points, outer.normals
    sides = ("side1", "side0") if turned else ("side0", "side1")       # the names of the first and last column
    found = []
    for edge, height in heights.items():
        across = edge.startswith("edge")        # a row of the grid, else a column
        at, within = (0, 1) if edge == ("edge0" if across else sides[0]) else (-1, -2)
        if across:
            line = lambda grid, i: grid[i, :grid.shape[1] - outer.wrap]
            longer = tuple(not outer.wrap and side in heights for side in sides)
        else:
            line = lambda grid, i: grid[:, i]
            longer = ("edge0" in heights, "edge1" in heights)
        found.append((edge, *_roll(base, line(points, at), line(normals, at), line(points, within), height=height,
                                   thick=thick, closed=outer.wrap, longer=longer, clear=clear,
                                   name=f"{name}.rim-{edge}")))
    return found


def plate(name, material, rows, weights, *, layer, base, clear, nu=20, nv=6, arc=None, keel=None, hem0=None,
          hem1=None, thick=.012, rim=None, rim_material=None) -> list[Chart]:
    """A closed rigid plate: outer face `name`, then `name.inner`, the edges and the rims.

    `rows` (cx, cy, cz, r_side, r_front) describe the outer face; `arc` is in degrees, 0 = front, 90 = the figure's
    left, None = all round. The inner face is pushed to `clear` from `base`. A higher layer is built over the layers
    below it, made from the same arguments and THICKNESS thick, and lies `layer` times LAYER_STEP further from the
    base or more. A chart that still comes closer to the base than `clear` is refused. Without a `base` there is
    nothing to clear, so `clear` must be 0. A face turned against the surface the rows ask for is a fold: it is
    smoothed out, and a plate whose outer face still has one is refused. Name the body parts the plate covers in
    `base`: a field of the whole body pushes it far out.

    v is the share of the rows at a point and u runs from -1 to 1 across the plate with the angle (angle / 180 all
    round). `keel(angle in degrees, v)` takes two arrays and gives factors on both radii. `hem0(u)` and `hem1(u)` give
    the v of the first and last edge; beyond 0 and 1 the last step of the rows goes on. `rim` maps edges (edge0, edge1,
    and with an arc side0 at its first angle and side1 at its second) to the height of a closed roll, chart
    `name.rim-<edge>`, of `rim_material` or else the plate's material; it keeps `clear` too. An edge tucked under
    another plate takes none. The plates below a higher layer are built without rims.
    """
    wrap = arc is None
    nu, nv = _whole(nu, 3 if wrap else 1, f"{name}: nu"), _whole(nv, 1, f"{name}: nv")
    layer = _whole(layer, 0, f"{name}: layer")
    thick, clear = _numbers(thick, f"{name}: thick"), _numbers(clear, f"{name}: clear")
    if thick.ndim or thick <= 0 or clear.ndim or clear < 0:
        raise ShapeError(f"{name}: thick is above 0 and clear is 0 or more")
    if base is None and clear != 0:
        raise ShapeError(f"{name}: clear without a base")
    rows = _numbers(rows, f"{name}: rows")
    # a higher layer is inset by the standard thickness as well
    if (rows.ndim != 2 or len(rows) < 2 or rows.shape[1] != 5
            or (rows[:, 3:] <= (max(thick, THICKNESS) if layer else thick)).any()):
        raise ShapeError(f"{name}: two or more rows of cx, cy, cz and two radii above thick, "
                         f"above {THICKNESS} too for a higher layer")
    _rigid_weights(weights, name)
    heights = _rim_heights(rim, rim_material, wrap, name)

    angles = _angles(nu, arc, name)
    u = np.clip(angles / np.pi, -1, 1) if wrap else np.linspace(-1, 1, nu + 1)
    shape = dict(wrap=wrap, keel=keel, hem0=hem0, hem1=hem1, floor=max(thick, THICKNESS) if layer else thick)
    points, offset = _surface(rows, angles, u, nv, name, **shape)
    turned = _faces_inward(points, offset, base, wrap, name)
    if turned:
        # columns run the other way, so that the rows keep their order
        points, offset = _surface(rows, angles[::-1], u[::-1], nv, name, **shape)

    cols = nu if wrap else nu + 1
    face = points[:, :cols]
    # the layers below are standard plates, so a higher one starts from their inner face
    under = face - _normals(points, wrap, name)[:, :cols] * (THICKNESS if layer else thick)
    if base is None:
        under = under + _normals(_closed(under, wrap), wrap, name)[:, :cols] * (layer * LAYER_STEP)
    else:
        outer_chart = lambda grid: _chart(name, material, grid, weights, layer, wrap)
        under = _layers(base, points, under, outer_chart, layer=layer, thick=thick, clear=float(clear), wrap=wrap, name=name)
    under = _closed(under, wrap)
    over = under + _normals(under, wrap, name) * thick

    def chart(part, grid, wrapped):
        return _chart(f"{name}.{part}" if part else name, material, grid, weights, layer, wrapped)

    charts = [chart(*found) for found in _closed_parts(over, under, wrap)]
    # the roll closes on itself round its cross section, whatever the plate does
    charts += [Chart(f"{name}.rim-{edge}", grid, normals, material if rim_material is None else rim_material,
                     weights, layer, True)
               for edge, grid, normals in _rims(base, charts[0], heights, turned, thick=float(thick),
                                                clear=float(clear), name=name)]
    if base is not None:
        _check_clear(base, charts, float(clear))
        if _turned(points, over, wrap, name).any():
            raise ShapeError(f"{name}: the outer face folds against the surface of its rows")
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
