"""Measures of the details of worn models: sleeves, lames, rolled rims, straps and folds.

Lengths are rig units; one unit is 40 px at 1440 x 1024 and 18 m (picture_tool.md), so .025 is 1 px.
`self_check()` accepts one made-up shape and refuses a bad one for every measure; it needs numpy only.
"""
import json
import math
import sys
from pathlib import Path
from typing import NamedTuple

import numpy as np

UI = Path(__file__).resolve().parents[3]                        # tools/ui-assets
ROOT = UI.parents[1]
sys.path.insert(0, str(UI))

from contracts import artkit, clip_player                       # noqa: E402

EQUIPMENT = "dream/animations/equipment"
BODY = "dream/animations/players/human.glb"

PIXEL = .025                # rig units of one pixel at real size
HALF_PIXEL = .0125          # the least that shows: overlap, depth of a fold, width of a strap

# R041, D-26
ARM_COVER = .97             # share of the upper arm's surface under the item
ARM_FROM, ARM_TO = .2, .85  # part of shoulder to elbow that is upper arm; the rest is shoulder and elbow (chosen)
ARM_REACH = .25             # an item surface further out than 10 px is no sleeve on this arm (chosen)
ARM_SINK = PIXEL            # cloth may lie up to 1 px inside the skin and still cover it (chosen)

# R083
ROW = 3                     # plates in a row
PLATE_AREA = .02            # smaller parts, both sides counted, are rivets and buckles (chosen: about 4 x 4 px)
LAME_GAP = .05              # plates further apart than 2 px do not lie on each other (chosen)
LAME_STEP = math.cos(math.radians(60))  # the next step of a row turns by less than 60 degrees (chosen)

# R084
RIM_THICKER = 1.4           # thickness at the rim against the plate further in
RIM_INWARD = .05            # how much further in the plate is measured
RIM_DEPTHS = (.004, .01, .016, .022)    # where the roll is looked for: within 1 px of the edge (chosen)
RIM_SHARE = .5              # share of the rim's length

# R085
STRAP_WIDTH = .08
STRAP_ASPECT = 5.
STRAP_LIES = .03            # a strap is at most about 1 px off what it lies on (chosen)
STRAP_ON = .7               # share of the strap that has the piece beneath it (chosen: ends may hang free)

# R086
RIDGES = 4
RIDGE_DEPTH = HALF_PIXEL
RIDGE_APART = math.radians(60)  # folds are closer than this around the body; corners of a box are not (chosen)
RIDGE_LEVELS = 24
RIDGE_TOP = .75             # sections above this share of the height are shoulders and collar (chosen)


# ---- files ----------------------------------------------------------------------------------

def require(ids, body=False):
    """Fails with the count and the missing paths, before any contract is called."""
    paths = [f"{EQUIPMENT}/{i}.glb" for i in ids]
    missing = [p for p in paths if not (ROOT / p).is_file()]
    lines = []
    if missing:
        lines.append(f"{len(paths)} worn models expected, {len(paths) - len(missing)} found in {EQUIPMENT}; missing:")
        lines += [f"  {p}" for p in missing[:18]]
    if body and not (ROOT / BODY).is_file():
        lines.append(f"the body is missing: {BODY}")
    assert not lines, "\n".join(lines)


def read(path):
    return artkit.read_asset((ROOT / path).read_bytes())


def meshes(asset):
    return [m for m in (asset.mesh, asset.second) if m is not None]


class Soup(NamedTuple):
    points: np.ndarray      # (V,3)
    faces: np.ndarray       # (F,3)
    uvs: np.ndarray         # (V,2)


def soup(asset, rig=None, joints=None):
    """All primitives as one mesh, at rest or posed."""
    points, faces, uvs, at = [], [], [], 0
    for mesh in meshes(asset):
        p = mesh.positions if joints is None else artkit.skin(rig, mesh, joints)[0]
        points.append(np.asarray(p, float))
        faces.append(np.asarray(mesh.faces) + at)
        uvs.append(np.asarray(mesh.uvs, float))
        at += len(p)
    return Soup(np.concatenate(points), np.concatenate(faces), np.concatenate(uvs))


# ---- geometry -------------------------------------------------------------------------------

def normals_areas(points, faces):
    a, b, c = (points[faces[:, k]] for k in range(3))
    n = np.cross(b - a, c - a)
    length = np.linalg.norm(n, axis=1)
    return n / np.maximum(length, 1e-12)[:, None], length / 2


def hits(origins, directions, points, faces, low, high):
    """(R,F) the distance along each ray to each triangle, inf where it misses or lies outside low..high."""
    out = np.full((len(origins), len(faces)), np.inf)
    if not len(faces) or not len(origins):
        return out
    corners = points[faces]
    bottom, top = corners.min(1), corners.max(1)
    reach = max(abs(low), abs(high))
    cells = np.unique(np.floor(origins / .08).astype(np.int64), axis=0, return_inverse=True)[1].reshape(-1)
    order = np.argsort(cells, kind="stable")
    for rows in np.split(order, np.flatnonzero(np.diff(cells[order])) + 1):
        near = np.flatnonzero(((top >= origins[rows].min(0) - reach)
                               & (bottom <= origins[rows].max(0) + reach)).all(1))
        if len(near):                               # only triangles a ray of this cell can reach
            out[np.ix_(rows, near)] = _cast(origins[rows], directions[rows], points, faces[near], low, high)
    return out


def _cast(origins, directions, points, faces, low, high):
    out = np.full((len(origins), len(faces)), np.inf)
    a = points[faces[:, 0]]
    e1, e2 = points[faces[:, 1]] - a, points[faces[:, 2]] - a
    step = max(1, 400_000 // len(faces))
    for i in range(0, len(origins), step):
        o, d = origins[i:i + step], directions[i:i + step]
        p = np.cross(d[:, None, :], e2[None, :, :])
        det = np.einsum("rfk,fk->rf", p, e1)
        ok = np.abs(det) > 1e-12
        inv = np.where(ok, 1. / np.where(ok, det, 1.), 0.)
        s = o[:, None, :] - a[None, :, :]
        u = np.einsum("rfk,rfk->rf", s, p) * inv
        q = np.cross(s, e1[None, :, :])
        v = np.einsum("rk,rfk->rf", d, q) * inv
        t = np.einsum("rfk,fk->rf", q, e2) * inv
        ok &= (u >= -1e-9) & (v >= -1e-9) & (u + v <= 1 + 1e-9) & (t >= low) & (t <= high)
        out[i:i + step] = np.where(ok, t, np.inf)
    return out


def samples(points, faces, spacing):
    """Points spread over the triangles: positions, face number and the area each stands for."""
    a, b, c = (points[faces[:, k]] for k in range(3))
    longest = np.max([np.linalg.norm(b - a, axis=1), np.linalg.norm(c - b, axis=1),
                      np.linalg.norm(a - c, axis=1)], axis=0)
    counts = np.clip(np.ceil(longest / spacing), 1, 40).astype(int)
    areas = normals_areas(points, faces)[1]
    where, face, weight = [], [], []
    for n in np.unique(counts):
        grid = [((i + 1 / 3) / n, (j + 1 / 3) / n) for i in range(n) for j in range(n - i)]
        grid += [((i + 2 / 3) / n, (j + 2 / 3) / n) for i in range(n) for j in range(n - i - 1)]
        uv = np.array(grid)
        ids = np.flatnonzero(counts == n)
        p = (a[ids, None, :] + uv[None, :, :1] * (b - a)[ids, None, :] + uv[None, :, 1:] * (c - a)[ids, None, :])
        where.append(p.reshape(-1, 3))
        face.append(np.repeat(ids, len(uv)))
        weight.append(np.repeat(areas[ids] / len(uv), len(uv)))
    return np.concatenate(where), np.concatenate(face), np.concatenate(weight)


def welded(points, faces):
    """Faces by welded vertex, and one position for each."""
    _, first, index = np.unique(np.round(points / 1e-4).astype(np.int64), axis=0, return_index=True,
                                return_inverse=True)
    return points[first], index.reshape(-1)[faces]


def components(count, pairs):
    """A label for each of `count` things joined by `pairs`."""
    parent = list(range(count))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for i, j in pairs:
        parent[find(int(i))] = find(int(j))
    return np.array([find(i) for i in range(count)], int)


def parts(points, faces):
    """The connected parts: a list of face number arrays."""
    w, f = welded(points, faces)
    label = components(len(w), np.concatenate([f[:, [0, 1]], f[:, [1, 2]]]))[f[:, 0]]
    return [np.flatnonzero(label == k) for k in np.unique(label)]


def rig_segments():
    """The body's bones at rest, with the ends beyond head, fingers and toes: (S,2,3)."""
    data = json.loads((UI / "contracts" / "human_rig.json").read_text(encoding="utf-8"))
    joints = {j["name"]: j for j in data["joints"]}
    out = []
    for joint in data["joints"]:
        parent = joints.get(joint["parent"])
        if joint["kind"] == "body" and parent and parent["kind"] == "body" and parent["name"] != "root":
            out.append((parent["at"], joint["at"]))
        for start, beyond in (("head", (0, .3, 0)), ("fingers", (0, -.12, 0)), ("toe", (0, 0, .12))):
            if joint["name"] == start or joint["name"].startswith(start + "-"):
                out.append((joint["at"], np.add(joint["at"], beyond)))
    return np.array(out, float)


def outward(points, segments):
    """From the nearest bone to each point, as unit vectors."""
    a, ab = segments[:, 0], segments[:, 1] - segments[:, 0]
    t = np.clip(((points[:, None, :] - a) * ab).sum(2) / np.maximum((ab * ab).sum(1), 1e-12), 0, 1)
    away = points[:, None, :] - (a + t[:, :, None] * ab)
    best = away[np.arange(len(points)), np.argmin((away * away).sum(2), axis=1)]
    return best / np.maximum(np.linalg.norm(best, axis=1), 1e-12)[:, None]


# ---- R041: cover ----------------------------------------------------------------------------

def upper_arm_faces(body, joint_names, rig_json=None):
    """Faces of both upper arms of the body at rest, by place along the bone and by weight."""
    data = rig_json or json.loads((UI / "contracts" / "human_rig.json").read_text(encoding="utf-8"))
    at = {j["name"]: np.array(j["at"], float) for j in data["joints"]}
    mesh = body.mesh
    points, faces = np.asarray(mesh.positions, float), np.asarray(mesh.faces)
    joints, weights = np.asarray(mesh.weights.joints), np.asarray(mesh.weights.weights, float)
    centres = points[faces].mean(1)
    chosen = np.zeros(len(faces), bool)
    for side in "lr":
        a, b = at[f"upperarm-{side}"], at[f"forearm-{side}"]
        arm = [joint_names.index(f"{n}-{side}") for n in ("upperarm", "shoulder-half", "elbow-half", "forearm")]
        on_arm = (weights * np.isin(joints, arm)).sum(1)[faces].mean(1)
        t = (centres - a) @ (b - a) / ((b - a) @ (b - a))
        away = np.linalg.norm(centres - a - t[:, None] * (b - a), axis=1)
        chosen |= (on_arm >= .5) & (t >= ARM_FROM) & (t <= ARM_TO) & (away < .25)
    return np.flatnonzero(chosen)


def covered_share(skin, skin_faces, item):
    """Share of the area of `skin_faces` from which a ray along the normal meets the item."""
    faces = skin.faces[skin_faces]
    normals = normals_areas(skin.points, faces)[0]
    at, face, area = samples(skin.points, faces, .05)
    n = normals[face]
    under = np.isfinite(hits(at - n * ARM_SINK, n, item.points, item.faces, 0., ARM_REACH + ARM_SINK)).any(1)
    return float(area[under].sum() / area.sum())


# ---- R083: lames ----------------------------------------------------------------------------

def _overlap(cloud_a, cloud_b, points, faces_a, faces_b, d):
    """Whether two plates lie on each other along the step d and each reaches past the other."""
    covered = []
    for (at, normal), other in ((cloud_a, faces_b), (cloud_b, faces_a)):
        box = points[other].reshape(-1, 3)
        near = ((at > box.min(0) - LAME_GAP) & (at < box.max(0) + LAME_GAP)).all(1)
        near &= np.abs(normal @ d) < .7             # end faces that meet are no overlap
        found = np.isfinite(hits(at[near], normal[near], points, other, 0., LAME_GAP)).any(1)
        covered.append(at[near][found])
    both = np.concatenate(covered)
    if not len(both):
        return False
    along = both @ d
    low_a, high_a = np.percentile(cloud_a[0] @ d, [0, 100])
    low_b, high_b = np.percentile(cloud_b[0] @ d, [0, 100])
    return (along.max() - along.min() >= HALF_PIXEL and low_b - low_a >= HALF_PIXEL
            and high_b - high_a >= HALF_PIXEL)


def longest_row(item):
    """The most plates in a row, up to ROW, each overlapping the next."""
    normals, areas = normals_areas(item.points, item.faces)
    plates = [p for p in parts(item.points, item.faces) if areas[p].sum() >= PLATE_AREA]
    clouds, centres = [], []
    for plate in plates:
        at, face, weight = samples(item.points, item.faces[plate], .01)
        clouds.append((at, normals[plate][face]))
        centres.append((at * weight[:, None]).sum(0) / weight.sum())
    steps = {}
    for i in range(len(plates)):
        for j in range(i + 1, len(plates)):
            d = centres[j] - centres[i]
            length = np.linalg.norm(d)
            box_i, box_j = clouds[i][0], clouds[j][0]
            if length < HALF_PIXEL or (box_i.min(0) > box_j.max(0) + LAME_GAP).any() \
                    or (box_j.min(0) > box_i.max(0) + LAME_GAP).any():
                continue
            d = d / length
            if _overlap(clouds[i], clouds[j], item.points, item.faces[plates[i]], item.faces[plates[j]], d):
                steps.setdefault(i, []).append((j, d))   # the same test holds from j back to i
                steps.setdefault(j, []).append((i, -d))
    for i, nexts in steps.items():
        for j, d in nexts:
            if any(k != i and d @ e >= LAME_STEP for k, e in steps.get(j, ())):
                return ROW
    return 2 if steps else min(len(plates), 1)


# ---- R084: rims -----------------------------------------------------------------------------

def _outline(points, faces, segments):
    """The outer side of a part: its faces, and the edges where it ends, each with its face."""
    w, f = welded(points, faces)
    normals = normals_areas(points, faces)[0]
    outer = (normals * outward(points[faces].mean(1), segments)).sum(1) > .5
    edges = {}
    for i, face in enumerate(f):
        for k in range(3):
            a, b, c = int(face[k]), int(face[(k + 1) % 3]), int(face[(k + 2) % 3])
            edges.setdefault((min(a, b), max(a, b)), []).append((i, c))
    ends = []
    for edge, on in edges.items():
        out = [(i, c) for i, c in on if outer[i]]
        if len(out) == 1:
            ends.append((edge, out[0][1]))
    return w, f, np.flatnonzero(outer), ends


def _thickness(at, n, points, faces, normals):
    """Along n through `at`: from the outer side nearest to it down to the side below; None if there is none."""
    t = hits((at - n * .1)[None], n[None], points, faces, 0., .2)[0] - .1
    found = np.isfinite(t)
    out = t[found & (normals @ n > 0)]
    if not len(out):
        return None
    top = out[np.argmin(np.abs(out))]
    below = t[found & (normals @ n < 0) & (t < top - 1e-5)]
    return float(top - below.max()) if len(below) else None


def rim_lengths(item, segments):
    """(length of rim that is thickened, length of rim measured) over all plates of the item."""
    areas = normals_areas(item.points, item.faces)[1]
    thick = total = 0.
    for part in parts(item.points, item.faces):
        if areas[part].sum() < PLATE_AREA:
            continue
        faces = item.faces[part]
        normals = normals_areas(item.points, faces)[0]
        w, _, _, ends = _outline(item.points, faces, segments)
        stride = max(1, len(ends) // 150)           # enough places on a finely cut rim; the length is scaled back
        for (a, b), third in ends[::stride]:
            edge = w[b] - w[a]
            length = np.linalg.norm(edge)
            if length < 1e-6:
                continue
            edge = edge / length
            mid = (w[a] + w[b]) / 2
            n = outward(mid[None], segments)[0]
            n = n - edge * (n @ edge)
            n /= max(np.linalg.norm(n), 1e-12)
            inward = np.cross(n, edge)
            if inward @ (w[third] - mid) < 0:
                inward = -inward
            found = [(_thickness(mid + inward * s, n, item.points, faces, normals), s) for s in RIM_DEPTHS]
            found = [(t, s) for t, s in found if t is not None]
            if not found:
                continue
            rim, depth = max(found)
            plate = _thickness(mid + inward * (depth + RIM_INWARD), n, item.points, faces, normals)
            if plate is None:                       # a plate narrower than the step in says nothing
                continue
            total += length * stride
            thick += length * stride * (rim >= RIM_THICKER * plate)
    return thick, total


# ---- R085: straps ---------------------------------------------------------------------------

def band(points, faces, segments):
    """(width, length) of the outer side of a part read as a ribbon or a closed belt; None if it is neither."""
    w, f, outer, ends = _outline(points, faces, segments)
    if not ends:
        return None
    area = normals_areas(points, faces)[1][outer].sum()
    rim = sum(np.linalg.norm(w[b] - w[a]) for (a, b), _ in ends)
    used = sorted({v for edge, _ in ends for v in edge})
    index = {v: i for i, v in enumerate(used)}
    loops = len(set(components(len(used), [(index[a], index[b]) for (a, b), _ in ends]).tolist()))
    if loops == 1:
        width = (rim - math.sqrt(max(rim * rim - 16 * area, 0.))) / 4
    elif loops == 2:
        width = 2 * area / rim
    else:
        return None
    return (float(width), float(area / width)) if width > 0 else None


def straps(item, segments):
    """Face numbers of every part that is a narrow long band and lies on the rest of the item."""
    normals = normals_areas(item.points, item.faces)[0]
    out = []
    for part in parts(item.points, item.faces):
        size = band(item.points, item.faces[part], segments)
        if size is None or not (HALF_PIXEL <= size[0] <= STRAP_WIDTH and size[1] >= STRAP_ASPECT * size[0]):
            continue
        rest = np.setdiff1d(np.arange(len(item.faces)), part)
        if not len(rest):
            continue
        at, face, area = samples(item.points, item.faces[part], .03)
        n = normals[part][face]
        low = item.points[item.faces[part]].reshape(-1, 3).min(0) - STRAP_LIES
        high = item.points[item.faces[part]].reshape(-1, 3).max(0) + STRAP_LIES
        corners = item.points[item.faces[rest]]
        rest = rest[((corners.max(1) >= low) & (corners.min(1) <= high)).all(1)]
        on = np.zeros(len(at), bool)
        for direction in (n, -n):
            on |= np.isfinite(hits(at, direction, item.points, item.faces[rest], 0., STRAP_LIES)).any(1)
        if area[on].sum() >= STRAP_ON * area.sum():
            out.append(part)
    return out


def is_soft(item, faces, surface_map):
    """Whether most of these faces are leather or cloth by the surface map: no metal, and the roughness of one."""
    table = json.loads((UI / "contracts" / "actor_asset.json").read_text(encoding="utf-8"))["materials"]
    at, face, area = samples(item.points, item.faces[faces], .03)
    tri = item.faces[faces][face]
    a, b, c = (item.points[tri[:, k]] for k in range(3))
    v0, v1, v2 = b - a, c - a, at - a
    d00, d01, d11 = (v0 * v0).sum(1), (v0 * v1).sum(1), (v1 * v1).sum(1)
    d20, d21 = (v2 * v0).sum(1), (v2 * v1).sum(1)
    den = np.maximum(d00 * d11 - d01 * d01, 1e-18)
    v, w = (d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den
    uv = item.uvs[tri[:, 0]] * (1 - v - w)[:, None] + item.uvs[tri[:, 1]] * v[:, None] + item.uvs[tri[:, 2]] * w[:, None]
    height, width = surface_map.shape[:2]
    x = np.clip((uv[:, 0] % 1 * width).astype(int), 0, width - 1)
    y = np.clip((uv[:, 1] % 1 * height).astype(int), 0, height - 1)
    texel = surface_map[y, x].astype(float) / 255
    rough, metal = texel[:, 1], texel[:, 2]
    fits = np.zeros(len(at), bool)
    for kind in ("leather", "cloth"):
        low, high = table[kind]["roughnessRange"]
        fits |= (rough >= low - 1 / 255) & (rough <= high + 1 / 255)
    fits &= metal < .5
    return bool(area[fits].sum() > .5 * area.sum())


# ---- R086: folds ----------------------------------------------------------------------------

def _peaks(r):
    """Places of `r` that stand out by RIDGE_DEPTH above the lows on both sides."""
    out = []
    i = 1
    while i < len(r) - 1:
        j = i
        while j + 1 < len(r) and abs(r[j + 1] - r[i]) < 1e-9:
            j += 1
        if r[i] > r[i - 1] and j + 1 < len(r) and r[i] > r[j + 1]:
            sides = []
            for side in (r[:i][::-1], r[j + 1:]):
                higher = np.flatnonzero(side > r[i] + 1e-9)
                sides.append(side[:higher[0] if len(higher) else len(side)].min())
            if r[i] - max(sides) >= RIDGE_DEPTH - 1e-9:
                out.append((i + j) // 2)
        i = j + 1
    return out


def ridges(item):
    """The most folds side by side in one level section of the outer surface, seen from the upright axis."""
    used = item.points[item.faces].reshape(-1, 3)
    low, high = used[:, 1].min(), used[:, 1].max()
    angles = np.linspace(-math.pi, math.pi, 240, endpoint=False)
    directions = np.stack([np.sin(angles), np.zeros_like(angles), -np.cos(angles)], 1)    # middle of the run: back
    best = 0
    for y in np.linspace(low, low + (high - low) * RIDGE_TOP, RIDGE_LEVELS + 2)[1:-1]:
        corners = item.points[item.faces][:, :, 1]
        cut = item.faces[(corners.min(1) <= y) & (corners.max(1) >= y)]
        if not len(cut):
            continue
        t = hits(np.tile((0., y, 0.), (len(angles), 1)), directions, item.points, cut, 0., 2.)
        r = np.where(np.isfinite(t), t, -np.inf).max(1)
        seen = np.isfinite(r)
        if seen.all():                              # closed all round: start the run at a low
            shift = int(np.argmin(r))
            r, order = np.roll(r, -shift), np.roll(angles, -shift)
            r, order = np.append(r, r[0]), np.append(order, order[0])
            seen = np.ones(len(r), bool)
        else:
            shift = int(np.argmin(seen))
            r, order, seen = np.roll(r, -shift), np.roll(angles, -shift), np.roll(seen, -shift)
        edges = np.flatnonzero(np.diff(np.concatenate([[False], seen, [False]]).astype(int)))
        for start, end in zip(edges[::2], edges[1::2]):
            run, before = 0, None
            for k in _peaks(r[start:end]):
                angle = order[start + k]
                near = before is not None and abs((angle - before + math.pi) % (2 * math.pi) - math.pi) <= RIDGE_APART
                run, before = (run + 1 if near else 1), angle
                best = max(best, run)
    return best


def flat(item):
    """Whether the item is one flat sheet: nearly every point within half a pixel of one plane."""
    used = item.points[np.unique(item.faces)]
    centred = used - used.mean(0)
    normal = np.linalg.svd(centred, full_matrices=False)[2][2]
    return bool((np.abs(centred @ normal) <= HALF_PIXEL).mean() >= .95)


def without_arms(item, asset, joint_names):
    """The item without the faces that follow the arms: sleeves are no folds of the piece."""
    arm = [i for i, n in enumerate(joint_names)
           if n.startswith(("upperarm", "forearm", "elbow-half", "wrist-half", "hand", "fingers"))]
    on = np.concatenate([(np.asarray(m.weights.weights, float) * np.isin(m.weights.joints, arm)).sum(1)
                         for m in meshes(asset)])
    return Soup(item.points, item.faces[on[item.faces].mean(1) < .5], item.uvs)


# ---- made-up shapes -------------------------------------------------------------------------

def _join(*soups):
    points, faces, uvs, at = [], [], [], 0
    for s in soups:
        points.append(s.points)
        faces.append(s.faces + at)
        uvs.append(s.uvs)
        at += len(s.points)
    return Soup(np.concatenate(points), np.concatenate(faces), np.concatenate(uvs))


def _grid(at, rows, cols, wrap):
    """A grid of points at(i, j) as triangles; `wrap` joins the last column to the first."""
    points = np.array([at(i, j) for i in range(rows) for j in range(cols)], float)
    faces = []
    for i in range(rows - 1):
        for j in range(cols if wrap else cols - 1):
            a, b = i * cols + j, i * cols + (j + 1) % cols
            faces += [(a, b, a + cols), (b, b + cols, a + cols)]
    return Soup(points, np.array(faces), np.zeros((len(points), 2)))


def _ring(profile, sides=32):
    """A closed profile of (radius, height), counter-clockwise, turned round the upright axis."""
    def at(i, j):
        r, y = profile[i % len(profile)]
        a = 2 * math.pi * j / sides
        return r * math.sin(a), y, r * math.cos(a)
    return _grid(at, len(profile) + 1, sides, True)


def _band(r, y0, y1, thick=.008, roll=0.):
    """A round plate from y0 to y1; `roll` thickens a bead .012 wide at both ends."""
    out = r + thick
    profile = [(r, y0), (out + roll, y0), (out + roll, y0 + .012), (out, y0 + .013), (out, y1 - .013),
               (out + roll, y1 - .012), (out + roll, y1), (r, y1), (r, y1 - (y1 - y0) / 3), (r, y0 + (y1 - y0) / 3)]
    return _ring(profile)


def _cloth(wave, folds=6, half=math.radians(70), ys=(0., .5, 1.)):
    """A sheet round the back, its radius waving `folds` times."""
    def at(i, j):
        a = -half + 2 * half * j / 96
        r = .3 + wave * math.cos(folds * math.pi * a / half)
        return r * math.sin(a), ys[i], -r * math.cos(a)
    return _grid(at, len(ys), 97, False)


def self_check():
    """Each measure accepts a good made-up shape and refuses a bad one."""
    axis = np.array([[(0., 0., 0.), (0., 1., 0.)]])
    arm = _ring([(.06, y) for y in np.linspace(.1, .5, 9)], 16)
    every = np.arange(len(arm.faces))
    long_sleeve = _ring([(.08, .08), (.08, .52)])
    short_sleeve = _ring([(.08, .08), (.08, .3)])
    assert covered_share(arm, every, long_sleeve) >= ARM_COVER, "cover: a whole sleeve is refused"
    assert covered_share(arm, every, short_sleeve) < ARM_COVER, "cover: half a sleeve is accepted"

    upper = np.array([.365, 1.575, -.03]) - (.275, 2.02, -.01)        # shoulder to elbow of the rig
    along = np.linspace(0, 1, 21)
    bone = _grid(lambda i, j: np.array((.275, 2.02, -.01)) + along[i] * upper
                 + (.05 * math.sin(j * math.pi / 4), 0, .05 * math.cos(j * math.pi / 4)), 21, 8, True)
    names = ["upperarm-l", "shoulder-half-l", "elbow-half-l", "forearm-l",
             "upperarm-r", "shoulder-half-r", "elbow-half-r", "forearm-r", "spine2"]
    for joint, expected in (("upperarm-l", True), ("spine2", False)):
        table = np.zeros((len(bone.points), 4), int) + names.index(joint)
        made = artkit.Mesh(bone.points, None, bone.uvs, bone.faces,
                           artkit.Weights(table, np.tile((1., 0, 0, 0), (len(bone.points), 1))), ())
        chosen = upper_arm_faces(artkit.Asset("made", made, {}), names)
        middle = (bone.points[bone.faces[chosen]].mean(1) - (.275, 2.02, -.01)) @ upper / (upper @ upper)
        if expected:
            assert len(chosen) and middle.min() >= ARM_FROM and middle.max() <= ARM_TO, "arm: the upper arm is missed"
        else:
            assert not len(chosen), "arm: the torso beside the arm is taken for the arm"

    assert flat(_cloth(0.)) is False and flat(_grid(lambda i, j: (j * .1, i * .1, .3), 4, 4, False)), \
        "flat: a flat sheet is not told from a curved one"

    lames = _join(_band(.15, .30, .40), _band(.165, .23, .33), _band(.18, .16, .26))
    apart = _join(_band(.15, .30, .40), _band(.15, .19, .29), _band(.15, .08, .18))
    two = _join(_band(.15, .30, .40), _band(.165, .23, .33))
    assert longest_row(lames) == ROW, "lames: three overlapping plates are refused"
    assert longest_row(apart) < ROW, "lames: plates that do not overlap are accepted"
    assert longest_row(two) < ROW, "lames: two plates are accepted as three"

    thick, total = rim_lengths(_band(.15, 0., .2, roll=.008), axis)
    assert total > 1 and thick >= RIM_SHARE * total, f"rim: a rolled rim is refused ({thick:.2f} of {total:.2f})"
    thick, total = rim_lengths(_band(.15, 0., .2), axis)
    assert total > 1 and thick < RIM_SHARE * total, f"rim: a plain edge is accepted ({thick:.2f} of {total:.2f})"

    piece = _band(.15, 0., .4)
    belt = _join(piece, _band(.16, .18, .22))
    broad = _join(piece, _band(.16, .1, .3))
    loose = _join(piece, _band(.25, .18, .22))
    assert len(straps(belt, axis)) == 1, "strap: a belt on the piece is refused"
    assert not straps(broad, axis), "strap: a broad band is accepted"
    assert not straps(loose, axis), "strap: a ring that floats is accepted"
    skin_map = np.zeros((4, 4, 4), np.uint8)
    skin_map[..., 1] = 133                          # roughness .52, no metal: leather
    assert is_soft(belt, np.arange(8), skin_map), "strap: leather is refused"
    skin_map[..., 2] = 255
    assert not is_soft(belt, np.arange(8), skin_map), "strap: metal is accepted"

    folded = ridges(_cloth(.02))
    assert folded >= RIDGES, f"folds: a folded sheet is refused ({folded})"
    assert ridges(_cloth(0.)) == 0, "folds: a smooth sheet is accepted"
    assert ridges(_cloth(.003)) == 0, "folds: ripples of .006 are accepted"
    box = _grid(lambda i, j: (((.3, 0, .3), (.3, 0, -.3), (-.3, 0, -.3), (-.3, 0, .3))[j][0], float(i),
                              ((.3, 0, .3), (.3, 0, -.3), (-.3, 0, -.3), (-.3, 0, .3))[j][2]), 2, 4, True)
    assert ridges(box) < RIDGES, "folds: the corners of a box are accepted"
