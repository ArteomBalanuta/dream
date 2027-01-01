"""Forms of the enemies: distance fields made into light meshes, tubes, blades and sheets, bound to joints.

Lengths are in world units at the drawn size; the writer divides by the model's scale. A form is a dict: P places,
N normals, F faces, J and W the four joints of each point and their shares, L the place in the form's own chart
(share along, share around), chart its place in the atlas, paint the surface, size its share of the atlas.
"""
import heapq
import math

import numpy as np

from contracts import artkit as kit
from enemies._rig import unit


def vec(*values):
    """A vector of floats."""
    return np.array(values, float)


def smoothstep(low, high, x):
    """0 at `low`, 1 at `high`, smooth between; `low` may lie above `high`."""
    t = np.clip((np.asarray(x, float) - low) / np.where(np.equal(high, low), 1e-09, np.subtract(high, low)), 0, 1)
    return t * t * (3 - 2 * t)


def mix(first, second, share):
    """Between two colours or places, one share for each row."""
    share = np.asarray(share, float)
    return np.asarray(first, float) * (1 - share[..., None]) + np.asarray(second, float) * share[..., None]


# noise ----------------------------------------------------------------------------------------------

def _hash(cells, seed):
    mixed = np.full(len(cells), seed * 7919 + 17, np.uint64)
    for axis in range(3):
        mixed = (mixed ^ cells[:, axis].astype(np.int64).astype(np.uint64)) * np.uint64(11400714819323198485)
        mixed ^= mixed >> np.uint64(29)
    return (mixed >> np.uint64(40)).astype(float) / float(1 << 24)


def noise(points, frequency, seed=0):
    """Value noise 0..1, the same on every machine; `frequency` may be one number or one for each axis."""
    scaled = np.asarray(points, float) * frequency
    cell = np.floor(scaled)
    t = scaled - cell
    t = t * t * (3 - 2 * t)
    cell = cell.astype(np.int64)
    total = np.zeros(len(scaled))
    for corner in np.ndindex(2, 2, 2):
        total += np.prod(np.where(corner, t, 1 - t), 1) * _hash(cell + corner, seed)
    return total


def fbm(points, frequency, seed=0, octaves=3):
    """Noise of several sizes laid over each other."""
    total = sum(noise(points, frequency * 2.03 ** i, seed + i) * 0.5 ** i for i in range(octaves))
    return total / sum(0.5 ** i for i in range(octaves))


def strands(points, directions, frequency, seed=0, length=0.03, steps=7):
    """Noise drawn out along a direction, one for each point: hair, sinew, brushed steel."""
    total = sum(noise(points + directions * (length * (i / (steps - 1) - 0.5)), frequency, seed) for i in range(steps))
    return total / steps


# shares ----------------------------------------------------------------------------------------------

def rigid(rig, count, joint):
    """`count` points on one joint, or on shares {name: share}."""
    shares = {joint: 1.0} if isinstance(joint, str) else {name: share for name, share in joint.items() if share > 0}
    joints = np.zeros((count, 4), int)
    weights = np.zeros((count, 4))
    for slot, (name, share) in enumerate(shares.items()):
        joints[:, slot] = rig.index[name]
        weights[:, slot] = share
    return joints, weights / weights.sum(1, keepdims=True)


def soft(rig, joints, distances, blend):
    """Shares by distance (points, joints); a joint may stand in the list more than once."""
    weights = np.exp(-(distances - distances.min(1, keepdims=True)) / blend)
    names = sorted(set(joints), key=joints.index)
    columns = [weights[:, [i for i, joint in enumerate(joints) if joint == name]].max(1) for name in names]
    weights = np.stack(columns, 1)
    order = np.argsort(-weights, 1, kind="stable")[:, :4]
    most = np.take_along_axis(weights, order, 1)
    most = np.pad(most, ((0, 0), (0, 4 - most.shape[1])))
    order = np.pad(order, ((0, 0), (0, 4 - order.shape[1])))
    most[most < 0.03] = 0
    numbers = np.array([rig.index[name] for name in names])[order]
    numbers[most == 0] = 0
    return numbers, most / most.sum(1, keepdims=True)


def near(rig, points, joints, blend=0.03, ends=None):
    """Shares by distance to each joint, or to the bone from it to its place in `ends`."""
    distances = []
    for joint in joints:
        start = rig.at[joint]
        end = np.asarray((ends or {}).get(joint, start), float)
        bone = end - start
        square = bone @ bone
        t = np.clip((points - start) @ bone / square, 0, 1) if square > 0 else np.zeros(len(points))
        distances.append(np.linalg.norm(points - start - t[:, None] * bone, axis=1))
    return soft(rig, joints, np.stack(distances, 1), blend)


# bodies ----------------------------------------------------------------------------------------------

def _smooth_min(d, e, blend):
    h = np.clip(0.5 + 0.5 * (e - d) / blend, 0, 1)
    return e + (d - e) * h - blend * h * (1 - h)


def _smooth_max(d, e, blend):
    return -_smooth_min(-d, -e, blend)


def decimate(points, faces, target, keep=None):
    """Quadric edge collapse of a closed mesh. keep: a weight for each point; above 1 holds detail there longer."""
    places = [tuple(p) for p in points.tolist()]
    array = np.asarray(places)
    normal = np.cross(array[faces[:, 1]] - array[faces[:, 0]], array[faces[:, 2]] - array[faces[:, 0]])
    area = np.linalg.norm(normal, axis=1)
    normal = normal / np.maximum(area, 1e-15)[:, None]
    offset = -(normal * array[faces[:, 0]]).sum(1)
    half = area * 0.5
    a, b, c = normal.T
    d = offset
    planes = [a * a, a * b, a * c, a * d, b * b, b * c, b * d, c * c, c * d, d * d]
    face_quadrics = np.stack(planes, 1) * half[:, None]
    quadrics = np.zeros((len(places), 10))
    for corner in range(3):
        np.add.at(quadrics, faces[:, corner], face_quadrics)
    if keep is not None:
        quadrics *= np.asarray(keep)[:, None]
    quadrics = [tuple(q) for q in quadrics.tolist()]
    faces = [list(f) for f in faces.tolist()]
    touching = [set() for _ in places]
    alive = [True] * len(faces)
    version = [0] * len(places)
    live = len(faces)
    for number, face in enumerate(faces):
        for point in face:
            touching[point].add(number)

    def cost(u, v):
        total = [x + y for x, y in zip(quadrics[u], quadrics[v])]
        a, b, c, d, e, f, g, h, i, j = total
        det = a * (e * h - f * f) - b * (b * h - f * c) + c * (b * f - e * c)
        pu, pv = places[u], places[v]
        length2 = (pu[0] - pv[0]) ** 2 + (pu[1] - pv[1]) ** 2 + (pu[2] - pv[2]) ** 2
        best = None
        middle = ((pu[0] + pv[0]) / 2, (pu[1] + pv[1]) / 2, (pu[2] + pv[2]) / 2)
        candidates = [middle, pu, pv]
        if abs(det) > 0.0001 * (a + e + h) ** 3:
            x = -(d * (e * h - f * f) - b * (g * h - f * i) + c * (g * f - e * i)) / det
            y = -(a * (g * h - i * f) - d * (b * h - f * c) + c * (b * i - g * c)) / det
            z = -(a * (e * i - f * g) - b * (b * i - g * c) + d * (b * f - e * c)) / det
            if (x - middle[0]) ** 2 + (y - middle[1]) ** 2 + (z - middle[2]) ** 2 < length2:
                candidates.insert(0, (x, y, z))
        for p in candidates:
            x, y, z = p
            r = (a * x * x + 2 * b * x * y + 2 * c * x * z + 2 * d * x + e * y * y + 2 * f * y * z + 2 * g * y
                 + h * z * z + 2 * i * z + j)
            if best is None or r < best[0] - 1e-18:
                best = (r, p)
        return max(best[0], 0) + 1e-07 * length2 * (a + e + h), best[1]

    heap = []

    def push(u, v):
        if u > v:
            u, v = v, u
        r, p = cost(u, v)
        heapq.heappush(heap, (r, u, v, version[u], version[v], p))

    edges = {(min(x, y), max(x, y)) for f in faces for x, y in ((f[0], f[1]), (f[1], f[2]), (f[2], f[0]))}
    for u, v in edges:
        push(u, v)

    def face_normal(p, q, r):
        x = (q[0] - p[0], q[1] - p[1], q[2] - p[2])
        y = (r[0] - p[0], r[1] - p[1], r[2] - p[2])
        return x[1] * y[2] - x[2] * y[1], x[2] * y[0] - x[0] * y[2], x[0] * y[1] - x[1] * y[0]

    def flips(u, v, p, shared):
        for end in (u, v):
            for f in touching[end] - shared:
                before = face_normal(*[places[x] for x in faces[f]])
                after = face_normal(*[p if x == end else places[x] for x in faces[f]])
                length_before = math.sqrt(before[0] ** 2 + before[1] ** 2 + before[2] ** 2)
                length_after = math.sqrt(after[0] ** 2 + after[1] ** 2 + after[2] ** 2)
                dot = before[0] * after[0] + before[1] * after[1] + before[2] * after[2]
                if dot < 0.25 * length_before * length_after or length_after < 1e-12:
                    return True
        return False

    while live > target and heap:
        _, u, v, at_u, at_v, p = heapq.heappop(heap)
        if version[u] != at_u or version[v] != at_v or not touching[u] or not touching[v]:
            continue
        around_u = {x for f in touching[u] for x in faces[f]} - {u}
        around_v = {x for f in touching[v] for x in faces[f]} - {v}
        if len(around_u & around_v) != 2 or len(around_u | around_v) < 5:
            continue
        shared = touching[u] & touching[v]
        if flips(u, v, p, shared):
            continue
        for f in shared:
            alive[f] = False
            live -= 1
            for x in faces[f]:
                touching[x].discard(f)
        for f in list(touching[v]):
            faces[f][faces[f].index(v)] = u
            touching[u].add(f)
        touching[v] = set()
        places[u] = p
        quadrics[u] = tuple(x + y for x, y in zip(quadrics[u], quadrics[v]))
        version[u] += 1
        version[v] += 1
        for x in {x for f in touching[u] for x in faces[f]} - {u}:
            push(u, x)
    left = np.array([f for f, kept in zip(faces, alive) if kept])
    used, left = np.unique(left, return_inverse=True)
    return np.asarray(places)[used], left.reshape(-1, 3)


class Flesh:
    """A body of round cones joined smoothly; each cone belongs to a joint. `cut` takes away, and a field in `holes`
    takes away what lies below 0 in it."""

    def __init__(self, rig, blend=0.03):
        self.rig = rig
        self.blend = blend
        self.cones = []
        self.cuts = []
        self.holes = []
        self.sleeves = {}

    def add(self, joint, start, end, start_radius, end_radius, flat=1.0, blend=None):
        """A round cone of a joint; `flat` below 1 makes it narrow from side to side."""
        self.cones.append((joint, vec(*start), vec(*end), start_radius, end_radius, flat, blend or self.blend))
        return self

    def sleeve(self, joints, axis, seam):
        """How the skin of these joints is taken off: a sleeve round this axis, cut open on the side `seam`."""
        self.sleeves[tuple(joints)] = (np.asarray(axis, float), vec(*seam))
        return self

    def cut(self, start, end, start_radius, end_radius, blend=0.012, flat=1.0):
        """A round cone taken away."""
        self.cuts.append((vec(*start), vec(*end), start_radius, end_radius, blend, flat))
        return self

    @staticmethod
    def cone(points, start, end, start_radius, end_radius, flat=1.0):
        """Distance from a round cone."""
        axis = end - start
        square = axis @ axis
        t = np.clip((points - start) @ axis / square, 0, 1) if square > 0 else np.zeros(len(points))
        off = (points - start - t[:, None] * axis) * vec(1 / flat, 1, 1)
        radius = start_radius + (end_radius - start_radius) * t
        return (np.linalg.norm(off, axis=1) - radius) * min(1.0, flat) ** 0.5

    def field(self, points, holes=True):
        """Distance from the body's surface, below 0 inside."""
        d = None
        for _, start, end, start_radius, end_radius, flat, blend in self.cones:
            e = self.cone(points, start, end, start_radius, end_radius, flat)
            d = e if d is None else _smooth_min(d, e, blend)
        for start, end, start_radius, end_radius, blend, flat in self.cuts:
            d = _smooth_max(d, -self.cone(points, start, end, start_radius, end_radius, flat), blend)
        if holes:
            for hole in self.holes:
                d = _smooth_max(d, -hole(points), 0.007)
        return d

    def gradient(self, points):
        """Outward unit vectors."""
        return kit.gradient(self.field, points, 0.0015)

    def curvature(self, points, normals, step=0.006):
        """Above 0 on a ridge, below in a crease."""
        outside = self.field(points + normals * step)
        inside = self.field(points - normals * step)
        return (outside + inside - 2 * self.field(points)) / step

    def distances(self, points):
        """(points, cones): how far each point is from each cone."""
        return np.stack([self.cone(points, a, b, x, y, flat) for _, a, b, x, y, flat, _ in self.cones], 1)

    def joints(self):
        """The joint of each cone."""
        return [cone[0] for cone in self.cones]

    def mesh(self, cell, triangles, paint, skin=0.018, keep=None):
        """The body as a form of about `triangles` faces; `skin` is how softly the joints share it."""
        low = np.min([np.minimum(a, b) - max(x, y) * 1.2 for _, a, b, x, y, *_ in self.cones], 0) - 4 * cell
        high = np.max([np.maximum(a, b) + max(x, y) * 1.2 for _, a, b, x, y, *_ in self.cones], 0) + 4 * cell
        points, faces = kit.surface_nets(self.field, low, high, cell)
        for _ in range(2):
            points = points - self.gradient(points) * np.clip(self.field(points), -cell / 2, cell / 2)[:, None]
        points, faces = decimate(points, faces, triangles, None if keep is None else keep(points))
        normals = self.gradient(points)
        distances = self.distances(points)
        joints, weights = soft(self.rig, self.joints(), distances, skin)
        return dict(P=points, N=normals, F=faces, J=joints, W=weights, L=np.zeros((len(points), 2)), chart=None,
                    paint=paint, field=self, sleeves=self.sleeves, near=distances, owner=self.joints())


# shapes ----------------------------------------------------------------------------------------------

def curve(points, count):
    """Catmull-Rom through points; rows may hold more than x y z."""
    p = np.asarray(points, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    u = np.linspace(0, len(p) - 3 - 1e-09, count)
    i = u.astype(int)
    t = (u - i)[:, None]
    a, b, c, d = p[i], p[i + 1], p[i + 2], p[i + 3]
    return 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3)


def grid(rings, wrap=True, ends=(True, True)):
    """A mesh of points (rows, columns, 3) -> places, faces, chart places (row share, column share).

    With `wrap` the last column is the first again, a seam of the texture, and `ends` closes the first and last row."""
    rows, columns = rings.shape[:2]
    i = np.arange(rows - 1)[:, None] * columns
    j = np.arange(columns - 1)[None]
    a, b = (i + j).ravel(), (i + j + 1).ravel()
    c, d = (i + columns + j + 1).ravel(), (i + columns + j).ravel()
    faces = [np.stack([a, b, c], 1), np.stack([a, c, d], 1)]
    points = rings.reshape(-1, 3)
    u, v = np.meshgrid(np.linspace(0, 1, rows), np.linspace(0, 1, columns), indexing="ij")
    places = np.stack([u.ravel(), v.ravel()], 1)
    if wrap:
        j = np.arange(columns - 1)
        for row, closed, flip in ((0, ends[0], True), (rows - 1, ends[1], False)):
            if closed:
                middle = len(points)
                points = np.vstack([points, rings[row, :-1].mean(0)])
                places = np.vstack([places, [row / (rows - 1), 0.5]])
                fan = np.stack([np.full(columns - 1, middle), row * columns + j, row * columns + j + 1], 1)
                faces.append(fan[:, ::-1] if flip else fan)
    return points, np.concatenate(faces), places


def _tip(points, faces, places, tip, sides, last_row):
    """Closes the open end of a grid with one point."""
    columns = sides + 1
    number = len(points)
    j = np.arange(sides) + last_row * columns
    fan = np.stack([np.full(sides, number), j, j + 1], 1)
    return np.vstack([points, tip]), np.vstack([faces, fan]), np.vstack([places, [1.0, 0.5]])


def tube(path, count=12, sides=10, up=(0, 1, 0), smooth=True, point=False):
    """A tube. path rows: x y z radius [radius], the first radius across, the second along `up`.

    With `point` the last ring is one point."""
    p = np.asarray(path, float)
    p = p if p.shape[1] == 5 else np.column_stack([p[:, :3], p[:, 3], p[:, 3]])
    line = curve(p, count) if smooth and len(p) > 2 else p
    count = len(line)
    ahead = unit(np.gradient(line[:, :3], axis=0))
    up = np.broadcast_to(vec(*up), ahead.shape)
    across = unit(np.cross(up, ahead))
    along = np.cross(ahead, across)
    angle = np.linspace(0, 2 * np.pi, sides + 1)
    ones = np.ones_like(angle)
    radius = np.maximum(line[:, 3:], 0.0001)
    rings = (line[:, None, :3]
             + across[:, None] * (np.cos(angle) * ones)[None, :, None] * radius[:, None, :1]
             + along[:, None] * (np.sin(angle) * ones)[None, :, None] * radius[:, None, 1:2])
    rings[:, -1] = rings[:, 0]
    if not point:
        return grid(rings)
    points, faces, places = grid(rings[:-1], ends=(True, False))
    places[:, 0] *= (count - 2) / (count - 1)
    return _tip(points, faces, places, line[-1, :3], sides, count - 2)


def blade(base, direction, side, length, width, thick=0.35, bend=(0, 0, 0), rows=4, sides=4,
          wide=((0, 0.62), (0.3, 1.0), (0.65, 0.68))):
    """A lock of fur, a spine, a tooth: pointed. `bend` is how far the tip is pulled aside."""
    direction, side, bend = unit(vec(*direction)), vec(*side), vec(*bend)
    side = unit(side - direction * (side @ direction))
    out = np.cross(direction, side)
    u = np.linspace(0, 1, rows)
    widths = width * np.interp(u, *zip(*wide, (1, 0)))
    line = vec(*base) + np.outer(u * length, direction) + np.outer(u ** 1.7, bend)
    angle = np.linspace(0, 2 * np.pi, sides, endpoint=False)
    rings = (line[:-1, None] + side * (np.cos(angle)[None, :, None] * widths[:-1, None, None] * 0.5)
             + out * (np.sin(angle)[None, :, None] * widths[:-1, None, None] * thick * 0.5))
    rings = np.concatenate([rings, rings[:, :1]], 1)
    points, faces, places = grid(rings, ends=(True, False))
    places[:, 0] *= (rows - 2) / (rows - 1)
    return _tip(points, faces, places, line[-1], sides, rows - 2)


def sheet(top, rows, cols, thick=0.008):
    """A closed cloth or plate: top(u 0..1 down, v 0..1 across) -> point. Both sides and the edges lie in one chart,
    the back in its second half."""
    u, v = np.meshgrid(np.linspace(0, 1, rows), np.linspace(0, 1, cols), indexing="ij")
    middle = np.stack([np.stack([np.asarray(top(a, b), float) for a, b in zip(x, y)]) for x, y in zip(u, v)])
    normal = unit(np.cross(np.gradient(middle, axis=0), np.gradient(middle, axis=1)))
    front, back = middle + normal * thick / 2, middle - normal * thick / 2
    loop = np.concatenate([front, back[:, ::-1], front[:, :1]], 1)
    around = 2 * cols + 1
    r = np.arange(rows - 1)[:, None] * around
    j = np.arange(around - 1)[None]
    a, b = (r + j).ravel(), (r + j + 1).ravel()
    c, d = (r + around + j + 1).ravel(), (r + around + j).ravel()
    faces = [np.stack([a, b, c], 1), np.stack([a, c, d], 1)]
    for row, flip in ((0, False), (rows - 1, True)):
        j = np.arange(cols - 1)
        a, b = row * around + j, row * around + j + 1
        c, d = row * around + 2 * cols - 2 - j, row * around + 2 * cols - 1 - j
        cap = np.concatenate([np.stack([c, b, a], 1), np.stack([d, c, a], 1)])
        faces.append(cap[:, ::-1] if flip else cap)
    across = np.concatenate([v[0] * 0.5, 0.5 + 0.5 * (1 - v[0][::-1]), [1.0]])
    across[cols] = 0.5 + 0.5 / (2 * cols)
    places = np.stack([np.repeat(np.linspace(0, 1, rows), around), np.tile(across, rows)], 1)
    return loop.reshape(-1, 3), np.concatenate(faces), places


def face_normals(points, faces):
    """The faces' normals, twice their area long."""
    return np.cross(points[faces[:, 1]] - points[faces[:, 0]], points[faces[:, 2]] - points[faces[:, 0]])


def welded_normals(points, faces):
    """A normal for each point; points at the same place share theirs."""
    _, place = np.unique(np.round(points, 7), axis=0, return_inverse=True)
    place = place.reshape(-1)
    total = np.zeros((place.max() + 1, 3))
    normals = face_normals(points, faces)
    for corner in range(3):
        np.add.at(total, place[faces[:, corner]], normals)
    return unit(total)[place]


def solid(rig, shape, joint, paint, chart=True, flat=False, blend=0.03, ends=None, size=None, soften=None):
    """A tube, blade or sheet -> form. joint: a name, shares {name: share}, or a list to blend by distance.

    chart: True is a place of its own in the atlas, a word a place shared by all with that word.
    soften (normal, share): bends the normals towards a direction, for fur."""
    points, faces, places = shape
    centre = points.mean(0)
    volume = np.einsum("ij,ij->i", points[faces[:, 0]] - centre,
                       np.cross(points[faces[:, 1]] - centre, points[faces[:, 2]] - centre)).sum()
    if volume < 0:
        faces = faces[:, ::-1]
    normals = welded_normals(points, faces)
    if soften is not None:
        normals = unit(normals * (1 - soften[1]) + np.asarray(soften[0]) * soften[1])
    if flat:
        normals = np.repeat(unit(face_normals(points, faces)), 3, 0)
        points, places = points[faces].reshape(-1, 3), places[faces].reshape(-1, 2)
        faces = np.arange(len(points)).reshape(-1, 3)
    if isinstance(joint, list):
        joints, weights = near(rig, points, joint, blend, ends)
    else:
        joints, weights = rigid(rig, len(points), joint)
    return dict(P=points, N=normals, F=faces, J=joints, W=weights, L=places, chart=chart, paint=paint, size=size)


def euler(x=0, y=0, z=0):
    """A turn by degrees: about z first, then x, then y."""
    a, b, c = np.radians([x, y, z])
    about_x = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
    about_y = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]])
    about_z = np.array([[math.cos(c), -math.sin(c), 0], [math.sin(c), math.cos(c), 0], [0, 0, 1]])
    return about_y @ about_x @ about_z


def ring(rig, centre, axis, radius, wide, thick, joint, paint, chart=True, sides=18, sect=4, **options):
    """A band round an axis: `wide` along it, `thick` away from it."""
    centre, axis = vec(*centre), unit(vec(*axis))
    first = unit(np.cross(vec(0, 1, 0), axis)) if abs(axis[1]) < 0.95 else vec(1, 0, 0)
    second = np.cross(axis, first)
    angle = np.linspace(0, 2 * np.pi, sides + 1)
    out = first * np.cos(angle)[:, None] + second * np.sin(angle)[:, None]
    out[-1] = out[0]
    line = centre + out * np.broadcast_to(radius, len(angle))[:, None]
    turn = np.linspace(0, 2 * np.pi, sect + 1) + np.pi / 4 * (sect == 4)
    corner = 1.15 if sect == 4 else 1.0
    rings = (line[:, None] + axis * (np.cos(turn) * corner * wide)[None, :, None]
             + out[:, None] * (np.sin(turn) * corner * thick)[None, :, None])
    rings[:, -1] = rings[:, 0]
    rings[-1] = rings[0]
    return solid(rig, grid(rings, ends=(False, False)), joint, paint, chart, **options)


def chain(rig, path, joint, count, size, paint, chart="link", sides=8, sect=4, **options):
    """Links along a path, every second one turned. `joint` may be a function of the share of the way."""
    line = curve(path, count)
    ahead = unit(np.gradient(line, axis=0))
    links = []
    for i in range(count):
        x = unit(np.cross(ahead[i], vec(0.3, 0.2, 1)))
        y = np.cross(ahead[i], x)
        across = x if i % 2 else y
        angle = np.linspace(0, 2 * np.pi, sides + 1)
        oval = (ahead[i] * np.cos(angle)[:, None] * size * 0.86
                + across * np.sin(angle)[:, None] * size * 0.52)
        oval[-1] = oval[0]
        middle = line[i] + oval
        out = unit(oval)
        flat = np.cross(ahead[i], across)
        turn = np.linspace(0, 2 * np.pi, sect + 1)
        rings = (middle[:, None] + out[:, None] * (np.cos(turn) * size * 0.21)[None, :, None]
                 + flat * (np.sin(turn) * size * 0.21)[None, :, None])
        rings[:, -1] = rings[:, 0]
        rings[-1] = rings[0]
        owner = joint(i / (count - 1)) if callable(joint) else joint
        links.append(solid(rig, grid(rings, ends=(False, False)), owner, paint, chart, **options))
    return links
