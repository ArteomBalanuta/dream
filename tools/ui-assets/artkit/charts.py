"""Charts in an atlas: a rectangle for each chart by the size of its surface, and triangles and texels from the grid.

A chart is a grid points[row, column]; the step to the next column crossed with the step to the next row points
outward. The UV of a point is its place in the grid, (column / (C-1), row / (R-1)), inside the chart's rectangle.
"""
import numpy as np

from contracts.artkit import Layout, Mesh, ShapeError, Texels, Weights

LINES = 9          # grid lines measured each way, at the same places of the grid whatever its density
CORNER = np.pi / 3  # a sharper turn of a grid line is a corner, not a sampled curve
SAME_PLACE = 1e-6  # corners this close are one: the files round positions to 1e-5
STEPS = 40         # of the search for the largest density that fits


def _points(chart) -> np.ndarray:
    points = np.asarray(chart.points, float)
    if points.ndim != 3 or points.shape[2] != 3 or min(points.shape[:2]) < 2:
        raise ShapeError(f"{chart.name}: points of shape {points.shape} are no grid of at least 2 by 2")
    if not np.isfinite(points).all():
        raise ShapeError(f"{chart.name}: points that are not finite")
    return points


def _named_once(charts) -> list:
    charts = list(charts)
    if not charts:
        raise ShapeError("no chart")
    names = [chart.name for chart in charts]
    twice = sorted({name for name in names if names.count(name) > 1})
    if twice:
        raise ShapeError(f"{twice[0]}: two charts with one name")
    return charts


# layout --------------------------------------------------------------------------------------

def _length(line: np.ndarray, closed: bool) -> float:
    """Of the curve through the points of one grid line: each step counts as an arc with the turn at its ends, so that
    a circle is as long with few points as with many."""
    steps = np.diff(line, axis=0)
    chords = np.linalg.norm(steps, axis=1)
    steps, chords = steps[chords > SAME_PLACE], chords[chords > SAME_PLACE]
    if len(chords) < 2:
        return float(chords.sum())
    unit = steps / chords[:, None]
    turns = np.arccos(np.clip((unit * np.roll(unit, -1, axis=0)).sum(1), -1, 1))  # after each step
    if closed:
        before, after = np.roll(turns, 1), turns
    else:  # an end has the turn of the other end of its step
        before, after = np.r_[turns[0], turns[:-1]], np.r_[turns[:-1], turns[-2]]
    before, after = (np.where(t > CORNER, 0, t) for t in (before, after))
    half = (before + after) / 4
    return float((chords / np.sinc(half / np.pi)).sum())


def _extent(chart) -> tuple[float, float]:
    """Width along the columns and height along the rows, in model units."""
    points = _points(chart)
    found = []
    for grid, closed in ((points, chart.wrap), (points.transpose(1, 0, 2), False)):
        at = np.linspace(0, len(grid) - 1, LINES)
        low = np.minimum(at.astype(int), len(grid) - 2)
        share = (at - low)[:, None, None]
        lines = grid[low] * (1 - share) + grid[low + 1] * share
        found.append(max(_length(line, closed) for line in lines))
    if max(found) <= SAME_PLACE:
        raise ShapeError(f"{chart.name}: a chart without a surface")
    return found[0], found[1]


def _pack(cells: list[tuple[str, int, int]], size: int, pad: int) -> dict | None:
    """Shelves, the tallest first. None when the atlas is too small."""
    rects = {}
    x = y = shelf = 0
    for name, w, h in sorted(cells, key=lambda cell: (-cell[2], -cell[1], cell[0])):
        if x + w + 2 * pad > size:
            x, y, shelf = 0, y + shelf, 0
        if w + 2 * pad > size or y + h + 2 * pad > size:
            return None
        rects[name] = (x + pad, y + pad, w, h)
        x, shelf = x + w + 2 * pad, max(shelf, h + 2 * pad)
    return rects


def layout(charts, size: int) -> Layout:
    charts = _named_once(charts)
    extents = [(chart.name, *_extent(chart)) for chart in charts]
    pad = max(1, round(size / 128))  # half of the gutter: 4 texels at 256, 8 at 512

    def at(density: float) -> dict | None:
        return _pack([(name, max(2, round(w * density)), max(2, round(h * density))) for name, w, h in extents],
                     size, pad)

    best = at(0)
    if best is None:
        raise ShapeError(f"atlas of {size} texels is full: {len(charts)} charts do not fit")
    low, high = 0.0, size / max(max(w, h) for _, w, h in extents)
    for _ in range(STEPS):
        middle = (low + high) / 2
        found = at(middle)
        if found is None:
            high = middle
        else:
            low, best = middle, found
    return Layout(size, {chart.name: best[chart.name] for chart in charts})


# build_mesh ----------------------------------------------------------------------------------

def _rows(chart, count: int) -> tuple[np.ndarray, np.ndarray]:
    """Joints and weights of every point, row by row; a single row is spread."""
    joints, weights = np.asarray(chart.weights.joints), np.asarray(chart.weights.weights, float)
    if joints.shape != weights.shape or joints.shape not in ((1, 4), (count, 4)):
        raise ShapeError(f"{chart.name}: weights of shape {joints.shape}, expected (1, 4) or ({count}, 4)")
    if not np.isfinite(weights).all():
        raise ShapeError(f"{chart.name}: weights that are not finite")
    return (np.broadcast_to(joints, (count, 4)).astype(np.int64),
            np.broadcast_to(weights, (count, 4)))


def _faces(points: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Two triangles per cell, (2 per cell, 3) point numbers, and which of them have three places."""
    rows, cols = points.shape[:2]
    first = (np.arange(rows - 1)[:, None] * cols + np.arange(cols - 1)).ravel()
    faces = np.stack([first, first + 1, first + cols + 1, first, first + cols + 1, first + cols], 1).reshape(-1, 3)
    corners = points.reshape(-1, 3)[faces]
    edges = np.linalg.norm(corners - np.roll(corners, 1, axis=1), axis=2)
    return faces, (edges > SAME_PLACE).all(1)


def _texels(rect, rows: int, cols: int, kept: np.ndarray):
    """The texels of a rectangle whose middle lies in a triangle that is kept: their places (x, y), (u, v), triangle
    and the weights of its corners. A middle on an edge gets one of the two triangles."""
    x, y, w, h = rect
    column, row = (a.ravel() for a in np.meshgrid(np.arange(w), np.arange(h)))
    u, v = (column + .5) / w, (row + .5) / h
    across, down = u * (cols - 1), v * (rows - 1)
    j, i = np.minimum(across.astype(int), cols - 2), np.minimum(down.astype(int), rows - 2)
    a, b = across - j, down - i
    upper = 2 * (i * (cols - 1) + j)  # corners (0,0), (0,1), (1,1) of the cell; the next one is (0,0), (1,1), (1,0)
    edge = np.abs(a - b) < 1e-9
    second = np.where(edge, ~kept[upper], b > a)
    face = upper + second
    shares = np.where(second[:, None], np.stack([1 - b, a, b - a], 1), np.stack([1 - a, a - b, b], 1))
    mine = kept[face]
    xy = np.stack([x + column, y + row], 1)
    return xy[mine], u[mine], v[mine], face[mine], shares[mine]


def build_mesh(charts, layout: Layout) -> tuple[Mesh, Texels]:
    charts = _named_once(charts)
    size = layout.size
    positions, normals, uvs, faces, joints, weights, parts = [], [], [], [], [], [], []
    xys, places, directions, texel_u, texel_v, names, materials = [], [], [], [], [], [], []
    first_point = first_face = 0
    for chart in charts:
        points = _points(chart)
        rows, cols = points.shape[:2]
        count = rows * cols
        if chart.name not in layout.rects:
            raise ShapeError(f"{chart.name}: the layout does not know this chart")
        normal = np.asarray(chart.normals, float)
        if normal.shape != points.shape or not np.isfinite(normal).all():
            raise ShapeError(f"{chart.name}: normals must be finite and one per point")
        grid_faces, kept = _faces(points)
        if not kept.any():
            raise ShapeError(f"{chart.name}: every triangle is without area")
        x, y, w, h = layout.rects[chart.name]
        u, v = np.meshgrid(np.linspace(0, 1, cols), np.linspace(0, 1, rows))
        points, normal = points.reshape(-1, 3), normal.reshape(-1, 3)
        joint, weight = _rows(chart, count)
        positions.append(points)
        normals.append(normal)
        uvs.append(np.stack([x + u.ravel() * w, y + v.ravel() * h], 1) / size)
        faces.append(grid_faces[kept] + first_point)
        joints.append(joint)
        weights.append(weight)
        parts.append((chart.name, first_face, first_face + int(kept.sum())))

        xy, tu, tv, face, shares = _texels(layout.rects[chart.name], rows, cols, kept)
        corners = grid_faces[face]
        place = np.einsum("nk,nkc->nc", shares, points[corners])
        direction = np.einsum("nk,nkc->nc", shares, normal[corners])
        xys.append(xy)
        places.append(place)
        directions.append(direction / np.maximum(np.linalg.norm(direction, axis=1, keepdims=True), 1e-12))
        texel_u.append(tu)
        texel_v.append(tv)
        names += [chart.name] * len(xy)
        materials += [chart.material] * len(xy)
        first_point += count
        first_face = parts[-1][2]

    fields = [("name", f"U{max(len(c.name) for c in charts)}"),
              ("material", f"U{max(1, *(len(c.material) for c in charts))}"), ("u", float), ("v", float)]
    of = np.empty(len(names), fields)
    of["name"], of["material"] = names, materials
    of["u"], of["v"] = np.concatenate(texel_u), np.concatenate(texel_v)
    mesh = Mesh(np.concatenate(positions), np.concatenate(normals), np.concatenate(uvs),
                np.concatenate(faces).astype(np.int64), Weights(np.concatenate(joints), np.concatenate(weights)),
                tuple(parts))
    return mesh, Texels(np.concatenate(xys).astype(np.int64), np.concatenate(places), np.concatenate(directions), of,
                        size)
