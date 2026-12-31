"""The content of contracts/body_form.json: the body's skin as rings, made from the field and the rig.

A part is a stack of rings. Sample k of a ring lies at centre + r[k] * (cos(a) * u + sin(a) * v), a = 2 pi k / 24.
Closed as a solid, a part is its rings joined sample to sample, each quad split in two, with a fan to the centre
of its first and of its last ring. The body is the union of the parts and of their mirror images.
Torso, neck and head are stored whole: their centres lie on the middle plane and their right samples repeat the left.

STATIONS holds where the rings stand. The places were searched once for the closest fit to the field and are
data here, so that building the form stays quick and gives the same result every time.
"""
from __future__ import annotations

from typing import Mapping

import numpy as np

from figure import sculpt

SAMPLES = 24
OVERLAP = 0.02          # how far past its own shapes a part follows the joined skin, so fillets are covered
SMOOTHING_ROUNDS = 12
SETTLING_ROUNDS = 4     # how often the samples are moved to share the sag of the straight faces between them
LIMIT = 0.004

# Where the surface between rings may lie farther from the field: left side or centre, model space at rest.
PLACES = (
    ("armpit", "shoulder-l", (0.20, 1.90, -0.01), 0.09, 0.010),
    ("crotch", "thigh-l", (0.0, 1.18, 0.0), 0.09, 0.010),
    ("neck", "neck", (0.0, 2.10, -0.01), 0.12, 0.010),
    ("neck", "neck", (0.0, 2.32, 0.01), 0.09, 0.010),
    ("nose", "head", (0.0, 2.465, 0.135), 0.045, 0.012),
    ("ears", "head", (0.108, 2.47, -0.012), 0.05, 0.012),
    ("thumb", "hand-l", (0.41, 1.045, 0.09), 0.055, 0.012),
    ("finger ridges", "hand-l", (0.43, 0.97, 0.05), 0.085, 0.012),
    ("torso", "torso", (0.132, 1.412, 0.0), 0.10, 0.0045),            # the hollow above the hips
    ("torso", "torso", (0.18, 2.0, -0.015), 0.12, 0.0045),            # the top of the shoulders
)

# part -> (slicing normal or None for the bone itself, joint it runs from, joint or point it runs to)
FRAMES = {
    "torso": ((0, 1, 0), "pelvis", "neck"),
    "neck": ((0, 1, 0), "neck", "head"),
    "head": ((0, 1, 0), "head", (0.0, sculpt.CROWN, 0.01)),
    "shoulder-l": (None, "upperarm-l", "forearm-l"),
    "upperarm-l": (None, "upperarm-l", "forearm-l"),
    "forearm-l": (None, "forearm-l", "hand-l"),
    "hand-l": ((0, -1, 0), "hand-l", "fingers-l"),
    "thigh-l": (None, "thigh-l", "shin-l"),
    "shin-l": (None, "shin-l", "foot-l"),
    "foot-l": ((0, 0, 1), "foot-l", "toe-l"),
}

# part -> rings as (distance from `from` along the slicing normal, offset of the centre along u, along v)
STATIONS: dict[str, tuple[tuple[float, float, float], ...]] = {
    "torso": (
        (-0.132, 0.0, -0.035), (-0.098, 0.0, -0.0049), (-0.045, 0.0, 0.0218), (0.0496, 0.0, -0.0035), (0.1496, 0.0, -0.0151),
        (0.2766, 0.0, -0.01), (0.3593, 0.0, 0.0085), (0.4983, 0.0, 0.0152), (0.6005, 0.0, 0.0177), (0.6495, 0.0, 0.0075),
        (0.7131, 0.0, -0.0238), (0.7619, 0.0, -0.0141), (0.7941, 0.0, -0.0479), (0.8253, 0.0, -0.0035),
    ),
    "neck": (
        (-0.1899, 0.0, -0.012), (-0.1147, 0.0, -0.0097), (-0.0239, 0.0, -0.0062), (0.0133, 0.0, -0.0086), (0.0656, 0.0, -0.0048),
        (0.1187, 0.0, -0.0011), (0.1865, 0.0, 0.003), (0.2091, 0.0, 0.008), (0.2317, 0.0, 0.0097), (0.3296, 0.0, 0.004),
    ),
    "head": (
        (0.0404, 0.0, -0.004), (0.063, 0.0, -0.0086), (0.1372, 0.0, 0.0119), (0.1687, 0.0, 0.0072), (0.1947, 0.0, -0.0165),
        (0.214, 0.0, -0.0038), (0.2342, 0.0, -0.0081), (0.2625, 0.0, 0.0105), (0.2834, 0.0, 0.0207), (0.2947, 0.0, -0.0287),
        (0.3287, 0.0, -0.0112), (0.3852, 0.0, -0.028), (0.4191, 0.0, -0.02), (0.4303, 0.0, -0.02),
    ),
    "shoulder-l": (
        (-0.0967, 0.016, -0.004), (-0.094, 0.0171, 0.0025), (-0.071, 0.0242, -0.0044), (-0.0625, 0.0155, -0.0004),
        (-0.0392, 0.0023, -0.0004), (-0.0279, 0.0045, 0.0), (-0.0059, 0.0032, -0.0002), (0.0162, 0.0019, 0.0001), (0.0189, 0.026, 0.0007),
        (0.0465, 0.0322, 0.0085), (0.0492, -0.0011, -0.0073), (0.0768, -0.0015, 0.002), (0.1016, -0.0088, 0.0014), (0.176, -0.004, 0.004),
    ),
    "upperarm-l": (
        (-0.0956, 0.012, 0.004), (-0.0058, 0.0006, -0.0002), (0.1224, 0.0002, 0.0012), (0.1588, 0.0, 0.0), (0.186, 0.0, 0.0),
        (0.3223, 0.0, 0.0), (0.3768, 0.0, 0.0), (0.404, 0.0, 0.0), (0.4404, 0.0013, 0.0014), (0.4494, 0.0014, 0.0015),
        (0.4585, 0.0016, 0.0029), (0.4676, 0.0015, 0.0043), (0.4767, 0.0015, 0.0054), (0.5312, -0.004, 0.004),
    ),
    "forearm-l": (
        (-0.0735, 0.004, 0.004), (-0.0179, 0.0001, 0.0031), (-0.002, 0.0014, 0.0015), (0.0537, 0.0038, 0.0029), (0.0934, 0.0013, 0.0022),
        (0.1332, -0.001, -0.0014), (0.173, -0.0043, -0.0023), (0.2048, -0.0058, -0.0032), (0.2286, -0.0051, -0.004), (0.2764, 0.0, 0.0),
        (0.3798, 0.0, 0.0), (0.4195, 0.0, 0.0), (0.4434, 0.004, 0.003), (0.4732, 0.0, 0.0),
    ),
    "hand-l": (
        (-0.0567, -0.004, -0.004), (0.0359, 0.032, 0.028), (0.0769, 0.0251, 0.0214), (0.1167, 0.0214, 0.0368), (0.1503, 0.0443, 0.0406),
        (0.1833, 0.0323, 0.0153), (0.1947, 0.0021, 0.046), (0.2134, 0.0049, 0.0306), (0.2191, 0.0047, 0.0291), (0.2247, 0.004, -0.004),
    ),
    "thigh-l": (
        (-0.1555, 0.012, 0.004), (-0.1407, -0.0061, -0.0301), (-0.1147, -0.0042, 0.0037), (-0.0678, -0.0021, -0.0037),
        (-0.0528, 0.0069, 0.0179), (-0.0227, 0.0002, -0.0014), (0.0559, 0.0283, 0.0019), (0.1212, 0.003, 0.0087), (0.1582, 0.0097, 0.0113),
        (0.2771, 0.0053, -0.007), (0.401, 0.0035, -0.007), (0.5088, 0.0013, -0.0044), (0.5904, 0.0006, -0.0162), (0.6532, 0.004, -0.004),
    ),
    "shin-l": (
        (-0.08, 0.0, 0.0), (0.0014, 0.0002, -0.0022), (0.0536, 0.0011, -0.0127), (0.0953, 0.0018, -0.0195), (0.137, 0.0012, -0.0216),
        (0.1787, 0.0015, -0.0217), (0.2204, 0.0004, -0.0197), (0.2726, 0.0003, -0.0151), (0.3456, 0.0, -0.004), (0.3664, 0.0, -0.0011),
        (0.3977, 0.0, 0.0), (0.4812, 0.0, 0.0), (0.5597, 0.0, 0.008), (0.6356, 0.0, 0.0),
    ),
    "foot-l": (
        (-0.07, -0.012, -0.084), (-0.068, 0.0026, -0.0917), (-0.0603, 0.0022, -0.085), (-0.0506, 0.0023, -0.0964),
        (-0.0409, -0.0097, -0.0872), (-0.0151, -0.012, -0.0608), (-0.0037, -0.0132, -0.0454), (0.0075, 0.003, -0.0864),
        (0.0373, 0.0119, -0.08), (0.068, 0.0111, -0.0976), (0.0882, 0.008, -0.1029), (0.1818, 0.0127, -0.1176), (0.2335, 0.0126, -0.1164),
        (0.2496, 0.012, -0.116),
    ),
}


def frame(part: str, joints: Mapping[str, np.ndarray]) -> tuple[np.ndarray, ...]:
    """from, to, slicing normal, u and v of a part."""
    normal, first, second = FRAMES[part]
    start = joints[first]
    end = joints[second] if isinstance(second, str) else np.array(second, float)
    n = np.array(normal, float) if normal is not None else (end - start) / np.linalg.norm(end - start)
    seed = np.array((1.0, 0.0, 0.0))
    u = seed - n * (seed @ n)
    u /= np.linalg.norm(u)
    v = np.cross(u, n)
    if v[2] < -1e-9 or (abs(v[2]) <= 1e-9 and v[1] < 0):      # v points forward, or up where the rings face forward
        v = -v
    return start, end, n, u, v


def solid(part: str, full: sculpt.Field, own: sculpt.Field) -> sculpt.Field:
    """The joined body near the part's own shapes."""
    return lambda p: np.maximum(full(p), own(p) - OVERLAP)


def cast(field: sculpt.Field, centre: np.ndarray, directions: np.ndarray, reach: float = 0.45) -> np.ndarray:
    """Distance from the centre to the first point outside, along each direction. 0 where the centre is outside."""
    if field(centre[None])[0] >= 0:
        return np.zeros(len(directions))
    step = 0.004
    high = np.full(len(directions), reach)
    open_ = np.arange(len(directions))                  # the rays still inside
    for begin in np.arange(0.0, reach, step * 16):      # march in blocks, so that a short ray stops early
        steps = begin + step * np.arange(1, 17)
        outside = field(centre + directions[open_, None, :] * steps[None, :, None]) >= 0
        found = outside.any(1)
        high[open_[found]] = steps[outside[found].argmax(1)]
        open_ = open_[~found]
        if not len(open_):
            break
    low = high - step
    for _ in range(18):
        mid = 0.5 * (low + high)
        inside = field(centre + directions * mid[:, None]) < 0
        low = np.where(inside, mid, low)
        high = np.where(inside, high, mid)
    return 0.5 * (low + high)


def around(u: np.ndarray, v: np.ndarray, samples: int = SAMPLES) -> np.ndarray:
    angles = 2.0 * np.pi * np.arange(samples) / samples
    return np.cos(angles)[:, None] * u + np.sin(angles)[:, None] * v


def _smooth_step(x: np.ndarray) -> np.ndarray:
    x = np.clip(x, 0.0, 1.0)
    return x * x * (3.0 - 2.0 * x)


# chain -> joints from the root outwards, without their side
_CHAINS = {
    "trunk": ("pelvis", "spine1", "spine2", "neck", "head"),
    "arm": ("clavicle", "upperarm", "forearm", "hand", "fingers"),
    "leg": ("pelvis", "thigh", "shin", "foot", "toe"),
}
_HALVES = (("clavicle", "upperarm", "shoulder-half"), ("upperarm", "forearm", "elbow-half"), ("forearm", "hand", "wrist-half"),
           ("pelvis", "thigh", "hip-half"), ("thigh", "shin", "knee-half"))


def weights(rig: Mapping, points: np.ndarray) -> np.ndarray:
    """(N, joints): how far each joint of the rig moves a point of the skin, before smoothing."""
    names = [j["name"] for j in rig["joints"]]
    index = {name: i for i, name in enumerate(names)}
    at = {j["name"]: np.array(j["at"], float) for j in rig["joints"]}
    width = {band["joint"]: 2.0 * band["halfWidth"] for band in rig["bands"]}
    fields = sculpt.parts(rig)
    distance = np.stack([field(points) for field in fields.values()], 1)
    share = np.exp(-(distance - distance.min(1, keepdims=True)) / 0.018)
    share /= share.sum(1, keepdims=True)
    result = np.zeros((len(points), len(names)))

    for column, key in enumerate(fields):
        kind, _, side = key.partition("-")
        chain = [n if n in ("pelvis", "spine1", "spine2", "neck", "head") else f"{n}-{side}" for n in _CHAINS[kind]]
        pivots = [at[n] for n in chain]
        # past[k]: how far a point has passed the plane that halves the angle at joint k of the chain
        past = [np.ones(len(points))]
        for k in range(1, len(chain)):
            into = pivots[k] - pivots[k - 1] if k > 1 else None
            out = pivots[k + 1] - pivots[k] if k + 1 < len(chain) else pivots[k] - pivots[k - 1]
            if chain[k] == "toe-" + side:
                out = np.array((0.0, 0.0, 1.0))
            if kind == "trunk":
                normal = np.array((0.0, 1.0, 0.0))
            else:
                into = out if into is None else into
                normal = into / np.linalg.norm(into) + out / np.linalg.norm(out)
                normal /= np.linalg.norm(normal)
            bare = _CHAINS[kind][k]
            past.append(_smooth_step((points - pivots[k]) @ normal / width[bare] + 0.5))
        past.append(np.zeros(len(points)))
        for k in range(1, len(past)):
            past[k] = np.minimum(past[k], past[k - 1])
        for k, name in enumerate(chain):
            result[:, index[name]] += share[:, column] * (past[k] - past[k + 1])

    for parent, child, half in _HALVES:          # the half joint takes what parent and child share
        sides = ("l", "r")
        parents = [parent if parent == "pelvis" else f"{parent}-{s}" for s in sides]
        children = [result[:, index[f"{child}-{s}"]].copy() for s in sides]
        held = [result[:, index[p]].copy() for p in parents]
        if parents[0] == parents[1]:             # one parent for both sides: each side has its part of it
            total = np.maximum(children[0] + children[1], 1e-12)
            held = [held[0] * children[0] / total, held[0] * children[1] / total]
        for s, p, b, a in zip(sides, parents, children, held):
            moved = np.minimum(a, b)
            result[:, index[p]] -= moved
            result[:, index[f"{child}-{s}"]] -= moved
            result[:, index[f"{half}-{s}"]] += 2.0 * moved
    return result


def _smoothed(grid: np.ndarray) -> np.ndarray:
    """12 rounds over the grid of ring samples: each halfway to the mean of its neighbours."""
    for _ in range(SMOOTHING_ROUNDS):
        total = np.roll(grid, 1, 1) + np.roll(grid, -1, 1)
        count = np.full(grid.shape[0], 2.0)
        total[1:] += grid[:-1]
        total[:-1] += grid[1:]
        count[1:] += 1
        count[:-1] += 1
        grid = 0.5 * grid + 0.5 * total / count[:, None, None]
    return grid


def _named(row: np.ndarray, names: list[str]) -> list:
    """The four largest, brought to a sum of exactly 1."""
    top = sorted(np.argsort(-row, kind="stable")[:4], key=lambda i: (-round(float(row[i]), 9), i))
    top = [i for i in top if row[i] >= 0.005 * row[top[0]]]
    values = [round(float(row[i] / row[top].sum()), 6) for i in top]
    values[0] = round(values[0] + 1.0 - sum(values), 6)
    return [[names[i], value] for i, value in zip(top, values)]


def _plain(vector: np.ndarray) -> list[float]:
    return [round(float(x), 6) + 0.0 for x in vector]


def settle(radii: np.ndarray, centres: np.ndarray, directions: np.ndarray, full: sculpt.Field, own: sculpt.Field) -> np.ndarray:
    """Samples on the skin leave the faces between them inside it wherever it is rounded. Each sample stands out
    by half of what its faces miss, so the surface lies on both sides of the skin and half as far from it."""
    limit_up = np.full(radii.shape, np.inf)
    down = directions[:, 1] < -1e-9
    limit_up[:, down] = np.maximum(centres[:, 1:2], 0.0) / -directions[down, 1]          # nothing below the ground
    for _ in range(SETTLING_ROUNDS):
        points = centres[:, None, :] + radii[..., None] * directions[None]
        beside = np.roll(points, -1, 1)
        # midpoints of the edges along a ring, of the edges between rings, and of the diagonals
        probes = (0.5 * (points + beside), 0.5 * (points[:-1] + points[1:]), 0.5 * (points[:-1] + beside[1:]))
        total, count = np.zeros(radii.shape), np.zeros(radii.shape)
        for kind, probe in enumerate(probes):
            flat = probe.reshape(-1, 3)
            miss = full(flat)
            skin = (np.abs(miss) < 0.012) & (own(flat) < 0.012)                            # not an inner wall
            miss = np.where(skin, miss, 0.0).reshape(probe.shape[:2])
            used = skin.reshape(probe.shape[:2]).astype(float)
            ends = (((0, 0), (0, 1)), ((0, 0), (1, 0)), ((0, 0), (1, 1)))[kind]
            for ring_step, sample_step in ends:
                rows = slice(ring_step, ring_step + miss.shape[0])
                total[rows] += np.roll(miss, sample_step, 1)
                count[rows] += np.roll(used, sample_step, 1)
        move = np.where(radii > 0, total / np.maximum(count, 1.0), 0.0)
        radii = np.minimum(np.maximum(radii - 0.6 * move, 0.0), limit_up)
    return radii


def rings(rig: Mapping, part: str, stations, full: sculpt.Field, own: sculpt.Field) -> list[dict]:
    """The rings of one part, without weights."""
    joints = {j["name"]: np.array(j["at"], float) for j in rig["joints"]}
    start, end, n, u, v = frame(part, joints)
    field = solid(part, full, own)
    directions = around(u, v)
    bone = end - start
    centres = np.array([start + n * along + u * du + v * dv for along, du, dv in stations])
    radii = settle(np.array([cast(field, centre, directions) for centre in centres]), centres, directions, full, own)
    if start[0] == 0 and end[0] == 0:                    # a part on the middle plane is the same on both sides
        right = np.flatnonzero(directions[:, 0] < -1e-9)
        radii[:, right] = radii[:, (SAMPLES // 2 - right) % SAMPLES]
    result = []
    for centre, radius in zip(centres, radii):
        result.append({"t": round(float((centre - start) @ bone / (bone @ bone)), 6) + 0.0, "centre": _plain(centre),
                       "u": _plain(u), "v": _plain(v), "r": _plain(radius)})
    return result


def content(rig: Mapping) -> dict:
    """body_form.json as plain values, floats rounded to 6 digits."""
    joints = {j["name"]: np.array(j["at"], float) for j in rig["joints"]}
    names = [j["name"] for j in rig["joints"]]
    full = sculpt.body(rig)
    own = sculpt.segments(rig)
    result = []
    for part in FRAMES:
        made = rings(rig, part, STATIONS[part], full, own[part])
        start, end = frame(part, joints)[:2]
        angles = 2.0 * np.pi * np.arange(SAMPLES) / SAMPLES
        points = np.array([np.array(ring["centre"]) + np.array(ring["r"])[:, None]
                           * (np.cos(angles)[:, None] * ring["u"] + np.sin(angles)[:, None] * ring["v"]) for ring in made])
        grid = _smoothed(weights(rig, points.reshape(-1, 3)).reshape(len(made), SAMPLES, len(names)))
        for ring, row in zip(made, grid):
            ring["weights"] = [_named(sample, names) for sample in row]
        result.append({"name": part, "from": _plain(start), "to": _plain(end), "rings": made})
    return {
        "version": 1, "rig": rig["version"], "samples": SAMPLES, "parts": result,
        "tolerance": {"limit": LIMIT, "places": [{"name": name, "part": part, "at": list(at), "radius": radius, "limit": limit}
                                                 for name, part, at, radius, limit in PLACES]},
    }
