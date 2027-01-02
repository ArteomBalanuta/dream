"""Forms -> one atlas, painted by place in space, and one GLB: a mesh node for each part, all on one skin, with the
clips it is given."""
import io
from collections import namedtuple

import numpy as np
from PIL import Image

from contracts import artkit as kit
from enemies._form import curve, face_normals, vec
from enemies._rig import pack_glb, unit

Texels = namedtuple("Texels", "positions normals")
Occluder = namedtuple("Occluder", "positions faces")
CEILING = 0.42                      # base colour, linear


class Texel:
    """What a paint function sees: place, normal, u along and v around in the form's own chart, and the field of a
    body (None for a tube, blade or sheet)."""

    def __init__(self, position, normal, u, v, field=None):
        self.position = position
        self.normal = normal
        self.u = u
        self.v = v
        self.field = field

    def ridge(self, step=0.006):
        """Above 0 on a ridge of the body, below in a crease."""
        if self.field is None:
            return np.zeros(len(self.position))
        return self.field.curvature(self.position, self.normal, step)


def _cross(u, v):
    return u[:, 0] * v[:, 1] - u[:, 1] * v[:, 0]


def cover(uv, faces, size):
    """Each texel -> the face it lies in (or next to its middle), and its barycentrics."""
    corners = uv[faces] * size
    low = np.clip(np.floor(corners.min(1) - 0.5), 0, size - 1).astype(int)
    high = np.clip(np.ceil(corners.max(1) + 0.5), 0, size).astype(int)
    width, height = (high - low).T
    counts = width * height
    face = np.repeat(np.arange(len(faces)), counts)
    k = np.arange(len(face)) - np.repeat(np.cumsum(counts) - counts, counts)
    x = low[face, 0] + k % width[face]
    y = low[face, 1] + k // width[face]
    a, b, c = corners[face, 0], corners[face, 1], corners[face, 2]
    p = np.stack([x + 0.5, y + 0.5], 1)
    area = _cross(b - a, c - a)
    ok = np.abs(area) > 1e-09
    divisor = np.where(ok, area, 1)
    shares = np.stack([_cross(c - b, p - b), _cross(a - c, p - c), _cross(b - a, p - a)], 1) / divisor[:, None]
    inside = shares.min(1)
    ok &= inside > -0.35
    face, x, y, shares, inside = face[ok], x[ok], y[ok], shares[ok], inside[ok]
    texel = y * size + x
    order = np.lexsort((face, -np.minimum(inside, 0), texel))
    texel = texel[order]
    first = np.r_[True, texel[1:] != texel[:-1]]
    chosen = order[first]
    shares = np.clip(shares[chosen], 0, None)
    return texel[first], face[chosen], shares / shares.sum(1, keepdims=True), inside[chosen] >= -1e-09


def _sleeves(form):
    """A body -> pieces (points used, faces, places in world units): one sleeve for each limb with one seam, and the
    few faces that would fold as flat patches. Also the count of those."""
    points, faces = form["P"], form["F"]
    names = list(form["sleeves"])
    owners = form["owner"]
    distance = np.stack([np.min([form["near"][:, i] for i, o in enumerate(owners) if o in n], 0) for n in names], 1)
    cost = distance[faces].mean(1)
    edges = {}
    for number, corners in enumerate(faces):
        for a, b in ((corners[0], corners[1]), (corners[1], corners[2]), (corners[2], corners[0])):
            edges.setdefault((min(a, b), max(a, b)), []).append(number)
    neighbours = np.array([e for e in edges.values() if len(e) == 2])
    own = cost.argmin(1)
    for _ in range(12):                                     # straight borders: each face asks its neighbours
        votes = np.zeros((len(faces), len(names)))
        np.add.at(votes, (neighbours[:, 0], own[neighbours[:, 1]]), 1)
        np.add.at(votes, (neighbours[:, 1], own[neighbours[:, 0]]), 1)
        own = (votes - 40 * (cost - cost.min(1, keepdims=True))).argmax(1)
    pieces = []
    folded = np.zeros(len(faces), bool)
    normals = face_normals(points, faces)
    area = np.linalg.norm(normals, axis=1)
    for number, name in enumerate(names):
        face = np.flatnonzero(own == number)
        if not len(face):
            continue
        axis, seam = form["sleeves"][name]
        line = curve(axis, 48) if len(axis) > 2 else np.linspace(axis[0], axis[1], 48)
        ahead = unit(np.gradient(line, axis=0))
        lengths = np.r_[0, np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))]
        use, local = np.unique(faces[face], return_inverse=True)
        local = local.reshape(-1, 3)
        p = points[use]
        i = ((p[:, None] - line[None]) ** 2).sum(2).argmin(1)
        off = p - line[i]
        along = (off * ahead[i]).sum(1)
        radial = off - along[:, None] * ahead[i]
        r = np.linalg.norm(radial, axis=1)
        s = lengths[i] + along
        reference = unit(-seam - ahead[i] * (ahead[i] @ -seam)[:, None])
        angle = np.arctan2((radial * np.cross(ahead[i], reference)).sum(1), (radial * reference).sum(1))
        for end, sign in ((0, -1), (47, 1)):
            beyond = (i == end) & (along * sign > 0)
            if beyond.any():
                q = np.percentile(r[beyond], 85)
                s[beyond] = lengths[end] + sign * (along[beyond] * sign + np.clip(q - r[beyond], 0, None))
        stations = np.linspace(s.min(), s.max(), 15)
        near = np.exp(-((s[None] - stations[:, None]) / (stations[1] - stations[0] + 1e-09)) ** 2 * 2) + 1e-09
        radius = (near * r).sum(1) / near.sum(1)
        radius = np.maximum(radius, 0.25 * radius.max())
        corner_angle = angle[local]
        wraps = corner_angle.max(1) - corner_angle.min(1) > np.pi
        lift = wraps[:, None] & (corner_angle < 0)
        lifted = local + lift * len(use)
        keys, split = np.unique(lifted, return_inverse=True)
        split = split.reshape(-1, 3)
        v = keys % len(use)
        uv = np.stack([s[v], (angle[v] + 2 * np.pi * (keys >= len(use))) * np.interp(s[v], stations, radius)], 1)
        x = uv[split]
        turning = ((x[:, 1, 0] - x[:, 0, 0]) * (x[:, 2, 1] - x[:, 0, 1])
                   - (x[:, 1, 1] - x[:, 0, 1]) * (x[:, 2, 0] - x[:, 0, 0]))
        sense = np.sign((np.sign(turning) * area[face]).sum()) or 1.0
        edge = np.linalg.norm(x - np.roll(x, 1, 1), axis=2).max(1)
        corners = points[faces[face]]
        real = np.linalg.norm(corners - np.roll(corners, 1, 1), axis=2).max(1)
        fold = (turning * sense < 0.07 * area[face]) | (edge > 4.5 * real)
        folded[face[fold]] = True
        if (~fold).any():
            kept, renumbered = np.unique(split[~fold], return_inverse=True)
            pieces.append((use[v[kept]], renumbered.reshape(-1, 3), uv[kept]))
    pieces.extend(_patches(points, faces, normals, neighbours, folded))
    return pieces, int(folded.sum())


def _patches(points, faces, normals, neighbours, folded):
    """The folded faces as flat patches of neighbours that look one way."""
    left = set(np.flatnonzero(folded))
    adjacent = {i: [] for i in left}
    for a, b in neighbours:
        if a in adjacent and b in adjacent:
            adjacent[a].append(b)
            adjacent[b].append(a)
    patches = []
    while left:
        i = min(left)
        first = unit(normals[i])
        got = [i]
        left.discard(i)
        n = first
        for a in got:
            for b in adjacent[a]:
                if b in left and unit(normals[b]) @ n > 0.35:
                    left.discard(b)
                    got.append(b)
                    n = unit(normals[got].sum(0))
        use, local = np.unique(faces[got], return_inverse=True)
        x = unit(np.cross(n, vec(0, 1, 0.1) if abs(n[1]) < 0.9 else vec(1, 0, 0)))
        uv = np.stack([points[use] @ x, points[use] @ np.cross(n, x)], 1)
        centred = uv - uv.mean(0)
        axes = np.linalg.eigh(centred.T @ centred)[1]
        patches.append((use, local.reshape(-1, 3), centred @ axes[:, ::-1]))
    return patches


def _pack(boxes, bins):
    """Tallest first, in shelves; bins: (x, y, width, height). -> places (x, y, turned) or None."""
    shelves = []
    free = [list(b) for b in bins]
    out = [None] * len(boxes)
    for i in sorted(range(len(boxes)), key=lambda i: (-min(boxes[i]), -max(boxes[i]), i)):
        w, h = boxes[i]
        best = None
        for shelf in shelves:                               # a shelf: x, y, length left, thickness, along x?
            for turn in (False, True):
                a, b = (h, w) if turn else (w, h)
                along, across = (a, b) if shelf[4] else (b, a)
                if along <= shelf[2] and across <= shelf[3] and (best is None or shelf[3] - across < best[0]):
                    best = (shelf[3] - across, shelf, turn, along)
        if best is None or best[0] > 0.5 * min(w, h):
            for space in sorted(free, key=lambda b: -max(b[2], b[3])):
                lies = space[2] >= space[3]
                length, thickness = (space[2], space[3]) if lies else (space[3], space[2])
                long, short = max(w, h), min(w, h)
                if long <= length and short <= thickness:
                    shelf = [space[0], space[1], length, short, lies]
                    shelves.append(shelf)
                    if lies:
                        space[1] += short
                        space[3] -= short
                    else:
                        space[0] += short
                        space[2] -= short
                    turn = (w >= h) != lies
                    best = (0, shelf, turn, long)
                    break
            if best is None:
                return None
        _, shelf, turn, along = best
        out[i] = (shelf[0], shelf[1], turn)
        shelf[2] -= along
        if shelf[4]:
            shelf[0] += along
        else:
            shelf[1] += along
    return out


def _natural_size(form):
    """How long and wide a tube, blade or sheet is in the world: the size of its chart."""
    points, places, faces = form["P"], form["L"], form["F"]
    edges = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    length = np.linalg.norm(points[edges[:, 0]] - points[edges[:, 1]], axis=1)
    step = np.abs(places[edges[:, 0]] - places[edges[:, 1]])
    along = (step[:, 1] < 1e-09) & (step[:, 0] > 1e-09)
    around = (step[:, 0] < 1e-09) & (step[:, 1] > 1e-09)

    def measure(chosen, axis):
        return np.percentile(length[chosen] / step[chosen, axis], 80) if chosen.any() else length.max()

    return np.array([measure(along, 0), measure(around, 1)]) * (form.get("size") or 1.0)


def assemble(parts, size=512, gutter=3):
    """parts: {name: [forms]} -> the forms with their places in the atlas [(part, form)], and the atlas's texels."""
    forms = [(part, form) for part, listed in parts.items() for form in listed]
    wanted = {}
    todo = []
    for i, (part, form) in enumerate(forms):
        if form["chart"] is None:
            pieces, _ = _sleeves(form)
            for n, (use, faces, uv) in enumerate(pieces):
                low, high = uv.min(0), uv.max(0)
                extent = np.maximum(high - low, 0.0001)
                key = (i, n)
                wanted[key] = extent * (form.get("size") or 1.0)
                cut = {name: form[name][use] for name in "PNJW"}
                todo.append((key, part, dict(form, **cut, F=faces, L=(uv - low) / extent)))
            continue
        key = form["chart"] if isinstance(form["chart"], str) else i
        todo.append((key, part, form))
        if key not in wanted:
            wanted[key] = _natural_size(form)
    keys = list(wanted)
    low, high = 1.0, 4000.0

    def fit(scale):
        boxes = [tuple(np.maximum(np.ceil(wanted[k] * scale), 3).astype(int) + gutter) for k in keys]
        return _pack(boxes, [(0, 0, size, size)])

    for _ in range(22):
        middle = (low + high) / 2
        if fit(middle) is None:
            high = middle
        else:
            low = middle
    place = dict(zip(keys, fit(low)))
    out = []
    for key, part, form in todo:
        x, y, turn = place[key]
        w, h = np.maximum(np.ceil(wanted[key] * low), 3)
        places = form["L"]
        a = gutter / 2 + 0.5 + places[:, 0] * (w - 1)
        b = gutter / 2 + 0.5 + places[:, 1] * (h - 1)
        out.append((part, dict(form, UV=np.stack([x + (b if turn else a), y + (a if turn else b)], 1) / size)))
    return out, _texels(out, size)


def _texels(out, size):
    """For every covered texel: its place in the atlas, its form, and place, normal and chart place there."""
    offset = 0
    joined = {name: [] for name in ("P", "N", "F", "UV", "L")}
    owner = []
    for i, (_, form) in enumerate(out):
        for name in joined:
            joined[name].append(form[name] + offset if name == "F" else form[name])
        offset += len(form["P"])
        owner += [i] * len(form["F"])
    joined = {name: np.concatenate(values) for name, values in joined.items()}
    texel, face, shares, _ = cover(joined["UV"], joined["F"], size)
    corners = joined["F"][face]

    def blend(values):
        return np.einsum("tk,tkd->td", shares, values[corners])

    return dict(at=texel, form=np.array(owner)[face], P=blend(joined["P"]), N=unit(blend(joined["N"])),
                L=blend(joined["L"]), size=size)


def paint(out, texels, directions=64):
    """Colour, surface (occlusion, roughness, metal) and glow of every texel -> images."""
    count = len(texels["at"])
    colour = np.zeros((count, 3))
    surface = np.ones((count, 3))
    glow = np.zeros((count, 3))
    own = np.array([not isinstance(form["chart"], str) for _, form in out])[texels["form"]]
    parts = sorted({part for part, _ in out})
    shade = np.ones(count)
    for part in parts:          # a part is darkened by itself and by what every look has: the parts without a look
        mine = own & np.isin(texels["form"], [i for i, (q, _) in enumerate(out) if q == part])
        by = [form for q, form in out if q == part or not q.startswith("look-")]
        if mine.any():
            shade[mine] = kit.occlusion(Texels(texels["P"][mine], texels["N"][mine]),
                                        [Occluder(f["P"], f["F"]) for f in by], directions=directions)
    for i, (_, form) in enumerate(out):
        mine = texels["form"] == i
        if not mine.any():
            continue
        places = texels["L"][mine]
        seen = Texel(texels["P"][mine], texels["N"][mine], places[:, 0], places[:, 1], form.get("field"))
        painted = form["paint"](seen)
        k = int(mine.sum())
        colour[mine] = np.broadcast_to(painted["c"], (k, 3))
        surface[mine, 0] = np.clip(shade[mine] * painted.get("ao", 1.0), 0, 1)
        surface[mine, 1] = painted.get("r", 0.9)
        surface[mine, 2] = painted.get("m", 0.0)
        shines = np.ndim(painted.get("glow", 0.0))
        glow[mine] = np.broadcast_to(np.asarray(painted.get("glow", 0.0)), (k, 3)) if shines else 0.0
    return _images(texels, np.clip(colour, 0, CEILING), surface, np.clip(glow, 0, 1))


def _images(texels, colour, surface, glow):
    """The texels as pictures, their charts widened so that smaller copies of a texture do not bleed."""
    size = texels["size"]
    image = np.zeros((size * size, 9))
    image[:, 3] = 1
    image[texels["at"]] = np.concatenate([colour, surface, glow], 1)
    have = np.zeros(size * size, bool)
    have[texels["at"]] = True
    image = image.reshape(size, size, 9)
    have = have.reshape(size, size)
    for _ in range(5):
        values = np.pad(image, ((1, 1), (1, 1), (0, 0)))
        known = np.pad(have, 1)
        total = np.zeros_like(image)
        number = np.zeros((size, size))
        for dy in (0, 1, 2):
            for dx in (0, 1, 2):
                total += values[dy:dy + size, dx:dx + size] * known[dy:dy + size, dx:dx + size, None]
                number += known[dy:dy + size, dx:dx + size]
        new = ~have & (number > 0)
        image[new] = total[new] / number[new][:, None]
        have |= new
    half = image[:, :, 3:6].reshape(size // 2, 2, size // 2, 2, 3).mean((1, 3))
    fill = image[have][:, :3].mean(0)
    image[~have, :3] = fill

    def bytes_of(values):
        return np.floor(np.clip(values, 0, 1) * 255 + 0.5).astype(np.uint8)

    return dict(base=bytes_of(image[:, :, :3]), surface=bytes_of(half), glow=bytes_of(image[:, :, 6:9]))


def png(image, colours=256):
    """An indexed PNG: a third of the bytes of a full one."""
    stream = io.BytesIO()
    picture = Image.fromarray(image)
    count = len(np.unique(image.reshape(-1, image.shape[2]), axis=0))
    if colours and count > 1:
        picture = picture.quantize(min(colours, count), method=Image.Quantize.MEDIANCUT, kmeans=3,
                                   dither=Image.Dither.NONE)
    picture.save(stream, format="PNG", optimize=True)
    return stream.getvalue()


class _Writer:
    """The binary chunk of a GLB and the tables that point into it."""

    def __init__(self, document):
        self.document = document
        self.data = bytearray()

    def view(self, raw, **extra):
        while len(self.data) % 4:
            self.data.append(0)
        view = dict(buffer=0, byteOffset=len(self.data), byteLength=len(raw), **extra)
        self.document["bufferViews"].append(view)
        self.data.extend(raw)
        return len(self.document["bufferViews"]) - 1

    def accessor(self, values, component, kind, bounds=False, **extra):
        values = np.ascontiguousarray(values, {5121: "u1", 5123: "<u2", 5126: "<f4"}[component])
        target = {name: extra.pop(name) for name in ("target",) if name in extra}
        view = self.view(values.tobytes(), **target)
        accessor = dict(bufferView=view, componentType=component, count=len(values), type=kind, **extra)
        if bounds:
            flat = values.reshape(len(values), -1)
            accessor.update(min=flat.min(0).tolist(), max=flat.max(0).tolist())
        self.document["accessors"].append(accessor)
        return len(self.document["accessors"]) - 1


def write(rig, name, out, textures, clips, colours=(96, 40, 28)):
    """The GLB of the forms. clips: [(Glb, its clip name, the name in the new file)].

    Joints, names and rest pose are those of the clip file, its nodes without a mesh."""
    source = rig.glb
    document = dict(asset=dict(version="2.0", generator="dream enemy drafts",
                               extras=dict(dreamActor=dict(version=1, kind="enemy", rig=name))),
                    scene=0, accessors=[], bufferViews=[], meshes=[], animations=[])
    writer = _Writer(document)
    given = source.doc["nodes"]
    dropped = [i for i, node in enumerate(given) if "mesh" in node or node["name"] in rig.leave_out]
    kept = [i for i in range(len(source.names)) if i not in dropped]
    number = {i: k for k, i in enumerate(kept)}
    nodes = []
    for i in kept:
        node = {k: v for k, v in given[i].items() if k in ("name", "translation", "rotation", "scale")}
        children = [number[x] for x in given[i].get("children", ()) if x in number]
        if children:
            node["children"] = children
        nodes.append(node)
    roots = [number[i] for i in kept if source.parent[i] < 0]
    used = sorted({int(j) for _, form in out for j in np.unique(form["J"][form["W"] > 0])})
    for part in dict.fromkeys(part for part, _ in out):
        mesh = _mesh(writer, rig, [form for q, form in out if q == part], used)
        document["meshes"].append(dict(name=part, primitives=[mesh]))
        nodes.append(dict(name=part, mesh=len(document["meshes"]) - 1, skin=0))
        roots.append(len(nodes) - 1)
    inverse = np.linalg.inv(rig.rest[used]).transpose(0, 2, 1).reshape(-1, 16)
    document.update(nodes=nodes, scenes=[dict(nodes=roots)],
                    skins=[dict(joints=[number[j] for j in used],
                                inverseBindMatrices=writer.accessor(inverse, 5126, "MAT4"))])
    _material(writer, name, textures, colours)
    _animations(writer, nodes, clips)
    while len(writer.data) % 4:
        writer.data.append(0)
    document["buffers"] = [dict(byteLength=len(writer.data))]
    return pack_glb(document, writer.data)


def _mesh(writer, rig, forms, used):
    """The one primitive of a part: its forms joined, equal points made one."""
    joint_number = {j: k for k, j in enumerate(used)}
    places, normals, uvs, joints, weights, faces = [], [], [], [], [], []
    offset = 0
    for form in forms:
        w = np.round(form["W"] * 255).astype(int)
        w[np.arange(len(w)), w.argmax(1)] += 255 - w.sum(1)
        j = np.where(w > 0, form["J"], used[0])
        places.append(form["P"] / rig.scale)
        normals.append(form["N"])
        uvs.append(form["UV"])
        joints.append(np.vectorize(joint_number.get)(j))
        weights.append(w)
        faces.append(form["F"] + offset)
        offset += len(form["P"])
    places, normals, uvs, joints, weights, faces = (
        np.concatenate(values) for values in (places, normals, uvs, joints, weights, faces))
    places = places.astype("<f4")
    normals = np.round(normals, 3)
    uvs = np.round(uvs, 5)
    rows = np.concatenate([places, normals, uvs, joints, weights], 1)
    _, first, inverse = np.unique(rows, axis=0, return_index=True, return_inverse=True)
    order = np.argsort(first)
    rank = np.empty(len(order), int)
    rank[order] = np.arange(len(order))
    first = first[order]
    faces = rank[inverse.reshape(-1)][faces]
    places, normals, uvs, joints, weights = (values[first] for values in (places, normals, uvs, joints, weights))
    faces = faces[(faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 2] != faces[:, 0])]
    attributes = dict(POSITION=writer.accessor(places, 5126, "VEC3", True, target=34962),
                      NORMAL=writer.accessor(normals, 5126, "VEC3", target=34962),
                      TEXCOORD_0=writer.accessor(uvs, 5126, "VEC2", target=34962),
                      JOINTS_0=writer.accessor(joints, 5121, "VEC4", target=34962),
                      WEIGHTS_0=writer.accessor(weights, 5121, "VEC4", target=34962, normalized=True))
    return dict(attributes=attributes, indices=writer.accessor(faces.ravel(), 5123, "SCALAR", target=34963),
                material=0)


def _material(writer, name, textures, colours):
    document = writer.document
    images = [png(textures["base"], colours[0]), png(textures["surface"], colours[1])]
    if textures["glow"].any():
        images.append(png(textures["glow"], colours[2]))
    document["images"] = [dict(bufferView=writer.view(raw), mimeType="image/png") for raw in images]
    document["textures"] = [dict(source=i) for i in range(len(images))]
    material = dict(name=name,
                    pbrMetallicRoughness=dict(baseColorFactor=[1, 1, 1, 1], metallicFactor=1, roughnessFactor=1,
                                              baseColorTexture=dict(index=0),
                                              metallicRoughnessTexture=dict(index=1)),
                    occlusionTexture=dict(index=1))
    if len(images) > 2:
        material.update(emissiveTexture=dict(index=2), emissiveFactor=[1, 1, 1])
    document["materials"] = [material]


def _animations(writer, nodes, clips):
    """The clips' tracks of the nodes the model has, all in one buffer view."""
    document = writer.document
    by_name = {node["name"]: i for i, node in enumerate(nodes)}
    data = bytearray()
    view = len(document["bufferViews"])

    def keys(values, kind, bounds=False):
        values = np.ascontiguousarray(values, "<f4")
        accessor = dict(bufferView=view, byteOffset=len(data), componentType=5126, count=len(values), type=kind)
        data.extend(values.tobytes())
        if bounds:
            accessor.update(min=[float(values.min())], max=[float(values.max())])
        document["accessors"].append(accessor)
        return len(document["accessors"]) - 1

    for source, clip, new_name in clips:
        animation = next(a for a in source.doc["animations"] if a["name"] == clip)
        inputs = {}
        samplers, channels = [], []
        for channel in animation["channels"]:
            sampler = animation["samplers"][channel["sampler"]]
            times = source.array(sampler["input"])
            same = times.tobytes()
            node = source.names[channel["target"]["node"]]
            if node not in by_name:
                continue
            if same not in inputs:
                inputs[same] = keys(times, "SCALAR", True)
            path = channel["target"]["path"]
            output = keys(source.array(sampler["output"]), "VEC4" if path == "rotation" else "VEC3")
            samplers.append(dict(input=inputs[same], output=output))
            channels.append(dict(sampler=len(samplers) - 1, target=dict(node=by_name[node], path=path)))
        document["animations"].append(dict(name=new_name, channels=channels, samplers=samplers))
    if data:
        writer.view(data)
    if not document["animations"]:
        del document["animations"]
