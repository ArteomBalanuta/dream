"""The plate set: the plain cuirass with its shirt and sleeves.

Breast, back, belt, three fauld lames, a cap and two lames at each shoulder and a plate on each upper arm; under them a
closed mail shirt and sleeves. Both arms are shaped from one description, each on its own side of the body.

Every piece is a closed shell round a part of the body form: rays from inside the body find its surface, and the faces
of the piece are set at their distances from it. So a piece follows the shoulder's ledge and the thighs, which a stack
of ellipses (`plate`) cannot.
"""
import numpy as np

from contracts import artkit as kit
from contracts.artkit import BodyForm, Chart, Mesh, Painter, ShapeError

from equipment import _item

CUIRASS = {
    "slot": "Body",
    "set": "plate",
    "tier": "Rare",
    "hides": ["chest", "belly", "shoulder-l", "shoulder-r", "upper-arm-l", "upper-arm-r", "elbow-l", "elbow-r",
              "forearm-upper-l", "forearm-upper-r"],
    "held": None,
    "icon": {"yaw": 0, "pitch": 0, "roll": 0, "omit": []},
    "colours": {},
    "texture": 256,
}

DROP_ACROSS = .441      # world units: today's chest drop at the size the game gives the cuirass
ARM_PARTS = ("shoulder", "upperarm", "forearm")  # of the body form, each with -l or -r
FARTHEST = .6           # no ray leaves the body later than this
PUSHES = 80

# The shirt from below the hip to the collar. A row is (height the rays start at, their rise in degrees, distance of the
# inner face). Below y 1.30 it lies outside the hose of the thigh. The collar rows fit the shoulder's ledge, where an
# even spread leaves faces standing off it.
SHIRT = ((1.195, 0, .045), (1.305, 0, .045), (1.41, 0, .010), (1.60, 0, .010), (1.82, 0, .010), (1.927, 0, .010),
         (1.953, 2.2, .0179), (1.97, 17, .0085), (1.948, 43.5, .0085), (1.974, 52.9, .0085), (1.971, 62, .0095))
# Breast and back, open at the sides under the arms. Their lower rows stand far enough off the mail that it stays behind
# them while the spine leans in standing and walking; the back's band is the narrower one.
BREAST = ((1.47, 0, .0575), (1.60, 0, .0575), (1.74, 0, .0575), (1.86, 0, .047), (1.97, 0, .047), (1.97, 3, .0465))
BACK = ((1.47, 0, .052), (1.60, 0, .052), (1.74, 0, .0385), (1.86, 0, .0385), (1.97, 0, .0385), (1.97, 3, .038))
# A row of an arm's piece is (place along the bones, rise towards the neck in degrees): 0 is the shoulder joint, 1 the
# elbow, 2 the wrist.
# The rows and the turn of the columns are fitted so that no face stands off a concave place like the armpit; the
# elbow's rows stand further off, or the body shows behind a fully bent arm.
SLEEVE = ((0, 84, .0071), (0, 58.9, .0068), (0, 35.4, .0064), (0, 25, .0064), (0, 0, .0061), (.114, 0, .0061),
          (.36, 0, .0062), (.533, 0, .0071), (.95, 0, .0104), (1.0, 0, .0101), (1.10, 0, .009), (1.30, 0, .0072),
          (1.50, 0, .008))
SLEEVE_TURN = .192      # of one column step


def _surface(field, origins, ways) -> np.ndarray:
    """The last place inside the body along each ray; `origins` and `ways` are (..., 3)."""
    shape = origins.shape
    origins, ways = origins.reshape(-1, 3), ways.reshape(-1, 3)
    along = np.linspace(0, FARTHEST, 61)
    inside = field((origins[:, None] + along[None, :, None] * ways[:, None]).reshape(-1, 3)).reshape(len(origins), -1) < 0
    if not inside.any(1).all():
        raise ShapeError("cuirass: a ray that never meets the body")
    near = along[inside.shape[1] - 1 - inside[:, ::-1].argmax(1)]
    far = near + along[1]
    for _ in range(14):
        middle = (near + far) / 2
        within = field(origins + middle[:, None] * ways) < 0
        near, far = np.where(within, middle, near), np.where(within, far, middle)
    return (origins + near[:, None] * ways).reshape(shape)


def _closed(grid, wrap):
    return np.concatenate([grid, grid[:, :1]], axis=1) if wrap else grid


def _normals(grid, wrap) -> np.ndarray:
    """Column step crossed with row step, at every point of a grid; `wrap`: its last column repeats the first."""
    if wrap:
        around = np.concatenate([grid[:, -2:-1], grid, grid[:, 1:2]], axis=1)
        across = around[:, 2:] - around[:, :-2]
    else:
        across = np.gradient(grid, axis=1)
    found = np.cross(across, np.gradient(grid, axis=0))
    length = np.linalg.norm(found, axis=-1, keepdims=True)
    if not (length > 1e-12).all():
        raise ShapeError("cuirass: a piece without area")
    return found / length


def _cleared(field, points, distance, wrap, name) -> np.ndarray:
    """Moves the points of a grid outward until they, the edges and the triangles between them keep `distance`.

    The cells are split as the inner face, whose columns run the other way, splits them.
    """
    rows, cols = points.shape[:2]
    ids = np.arange(rows * cols).reshape(rows, cols)
    right = np.roll(ids, -1, axis=1) if wrap else ids[:, 1:]
    left = ids if wrap else ids[:, :-1]
    a, b, c, d = left[:-1], right[:-1], right[1:], left[1:]
    groups = [ids.reshape(-1, 1)]
    for corners in (((left, right), (ids[:-1], ids[1:]), (b, d)), ((a, b, d), (b, c, d))):
        groups.append(np.concatenate([np.stack([x.ravel() for x in one], 1) for one in corners]))
    flat, distance = points.reshape(-1, 3).copy(), distance.ravel()
    for _ in range(PUSHES):
        short, way = np.zeros(len(flat)), np.zeros_like(flat)
        spare = np.maximum(field(flat) - distance, 0)
        for group in groups:
            middles = flat[group].mean(1)
            missing = distance[group].mean(1) - field(middles)
            bad = np.flatnonzero(missing > 1e-4)
            if not len(bad):
                continue
            # the corners move the way that leads the short place itself out of the body, those nearest to it most
            out = kit.gradient(field, middles[bad])
            share = 1 / (spare[group[bad]] + .002)
            moves = missing[bad, None] * share * group.shape[1] / share.sum(1, keepdims=True)
            for corner in range(group.shape[1]):
                order = np.argsort(moves[:, corner])
                ids_, more = group[bad[order], corner], moves[order, corner] > short[group[bad[order], corner]]
                short[ids_[more]], way[ids_[more]] = moves[order[more], corner], out[order[more]]
        if not short.any():
            return flat.reshape(points.shape)
        flat += way * short[:, None]
    raise ShapeError(f"{name}: cannot be cleared from the body")


def _mirrored(points, start) -> np.ndarray:
    """A piece round the middle plane with its right half made the mirror image of its left one.

    The cells of a grid are split one way all round, so clearing it moves the two halves differently; the body is the
    same on both sides, and what keeps clear of it on the left keeps clear on the right.
    """
    flip = np.array((-1., 1., 1.))
    twin = np.linalg.norm(start[0][:, None] * flip - start[0][None], axis=-1).argmin(1)
    right = start[0][:, 0] < -1e-6
    points = points.copy()
    points[:, right] = points[:, twin[right]] * flip
    return points


def _bound_to(parts):
    """The body's weights as the parts a soft piece covers give them.

    From the whole body a point by the armpit takes the arm's weights although it covers the chest, and a raised arm
    then drags the shirt off it.
    """
    form = kit.load_body_form()
    covered = BodyForm(form.version, form.rig, {name: form.parts[name] for name in parts})
    return lambda points: kit.body_weights(covered, points)


def _shell(name, material, field, surface, clear, thick, weights, layer, wrap) -> list[Chart]:
    """A closed piece over the grid `surface` of places on the body: outer face `name`, inner face and edges.

    `clear` holds the inner face's distance for each row. `weights` is one row for a hard plate; for a soft layer it
    gives the weights at any points.
    """
    distance = np.broadcast_to(np.asarray(clear, float)[:, None], surface.shape[:2])
    start = surface + kit.gradient(field, surface.reshape(-1, 3)).reshape(surface.shape) * distance[..., None]
    # which way the columns run decides the side the normals point to
    if np.einsum("rci,rci->", _normals(_closed(start, wrap), wrap), _closed(start - surface, wrap)) < 0:
        surface, start = surface[:, ::-1], start[:, ::-1]
    inner = _cleared(field, start, distance, wrap, name)
    if name == "under.shirt":      # the one piece that fits both shoulders closely
        inner = _mirrored(inner, start)
    within = _closed(inner, wrap)
    outer = within + _normals(within, wrap) * thick
    parts = [("", outer, wrap), ("inner", within[:, ::-1], wrap),
             ("edge0", np.stack([outer[0, ::-1], within[0, ::-1]]), wrap),
             ("edge1", np.stack([outer[-1], within[-1]]), wrap)]
    if not wrap:
        parts += [("side0", np.stack([outer[:, 0], within[:, 0]]), False),
                  ("side1", np.stack([outer[::-1, -1], within[::-1, -1]]), False)]
    charts = []
    for part, grid, wrapped in parts:
        held = weights(grid.reshape(-1, 3)) if callable(weights) else weights
        charts.append(Chart(f"{name}.{part}" if part else name, grid, _normals(grid, wrapped), material, held, layer,
                            wrapped))
    return charts


def _sampled(rows, nv, density) -> np.ndarray:
    """The rows of a table at the places a density asks for, evenly by row."""
    rows = np.array(rows, float)
    at = np.linspace(0, len(rows) - 1, _item.steps(nv, density) + 1)
    return np.stack([np.interp(at, np.arange(len(rows)), column) for column in rows.T], 1)


def _angles(arc, nu, density, offset=0.) -> tuple[np.ndarray, bool]:
    """Angles round a piece, 0 = front, 90 = the figure's left, and whether it closes on itself."""
    if arc is None:
        count = max(5, _item.steps(nu, density))
        return np.radians(np.linspace(0, 360, count, endpoint=False) + offset * 360 / count), True
    return np.radians(np.linspace(arc[0], arc[1], _item.steps(nu, density) + 1)), False


def _round_trunk(name, material, field, rows, weights, *, density, nu, nv, thick=.012, arc=None, layer=0):
    """A piece round the trunk's upright axis; rows as in SHIRT."""
    rows = _sampled(rows, nv, density)
    angles, wrap = _angles(arc, nu, density)
    rise = np.radians(rows[:, 1])[:, None]
    ways = np.stack([np.cos(rise) * np.sin(angles), np.sin(rise) * np.ones_like(angles),
                     np.cos(rise) * np.cos(angles)], -1)
    origins = np.zeros_like(ways)
    origins[..., 1], origins[..., 2] = rows[:, 0:1], -.005
    return _shell(name, material, field, _surface(field, origins, ways), rows[:, 2], thick, weights, layer, wrap)


def _round_arm(name, material, field, side, rows, weights, *, density, nu, nv, thick=.012, arc=None, layer=0, offset=0.):
    """A piece round the bones of one arm; rows as in SLEEVE. `arc` runs from the front over the outer side."""
    rig = kit.load_rig()
    shoulder, elbow, wrist = (rig.rest[rig.joints.index(f"{joint}-{side}"), :3, 3]
                              for joint in ("upperarm", "forearm", "hand"))

    def unit(vectors):
        return vectors / np.linalg.norm(vectors, axis=-1, keepdims=True)

    rows = _sampled(rows, nv, density)
    place, rise = rows[:, 0], np.radians(rows[:, 1])
    centres = np.where(place[:, None] <= 1, shoulder + (elbow - shoulder) * place[:, None],
                       elbow + (wrist - elbow) * (place[:, None] - 1))
    # the axis turns gently through the elbow
    turn = np.clip((place - .75) / .5, 0, 1)[:, None]
    turn = turn * turn * (3 - 2 * turn)
    axis = unit(unit(elbow - shoulder) * (1 - turn) + unit(wrist - elbow) * turn)
    front = unit(np.array((0., 0., 1.)) - axis * axis[:, 2:3])
    outward = unit(np.cross(front, axis))
    outward = outward * np.sign(outward[:, :1]) * np.sign(shoulder[0])
    angles, wrap = _angles(arc, nu, density, offset)
    round_ = front[:, None] * np.cos(angles)[None, :, None] + outward[:, None] * np.sin(angles)[None, :, None]
    ways = round_ * np.cos(rise)[:, None, None] - axis[:, None] * np.sin(rise)[:, None, None]
    origins = np.broadcast_to(centres[:, None], ways.shape)
    surface = _surface(field, origins, ways)
    return _shell(name, material, field, surface, rows[:, 2], thick, weights, layer, wrap)


def _trunk(form, density) -> list[Chart]:
    shirt_on = kit.body_field(form, ["torso", "neck", "thigh-l", "thigh-r"])
    chest = kit.body_field(form, ["torso", "neck"])
    hips = kit.body_field(form, ["torso", "thigh-l", "thigh-r"])
    charts = _round_trunk("under.shirt", "iron", shirt_on, SHIRT, _bound_to(("torso", "neck")), density=density, nu=18,
                          nv=10, thick=.010)
    for name, rows, arc in (("main.breast", BREAST, (-78, 78)), ("main.back", BACK, (102, 258))):
        charts += _round_trunk(name, "steel", chest, rows, kit.rigid("spine2"), density=density, nu=10, nv=4, arc=arc,
                               layer=1)
    # the belt rides the pelvis with the top lame under it, or the two cross as the spine leans
    charts += _round_trunk("main.belt", "leather", hips, ((1.432, 0, .080), (1.468, 0, .080)), kit.rigid("pelvis"),
                           density=density, nu=16, nv=2, layer=2)
    # each lame flares over the top of the one below it
    for number, (top, bottom) in enumerate(((1.440, 1.378), (1.400, 1.310), (1.330, 1.235)), 1):
        # the top one stays under the belt
        lame = ((bottom, 0, .080), ((top + bottom) / 2, 0, .070), (top, 0, .055 if number == 1 else .062))
        charts += _round_trunk(f"main.fauld-{number}", "steel", hips, lame, kit.rigid("pelvis"), density=density,
                               nu=16, nv=2, layer=1)
    return charts


def _arm(form, side, density) -> list[Chart]:
    """One arm and its shoulder."""
    parts = [f"{name}-{side}" for name in ARM_PARTS]
    field = kit.body_field(form, parts)
    half, upper = f"shoulder-half-{side}", f"upperarm-{side}"
    charts = _round_arm(f"under.sleeve-{side}", "iron", field, side, SLEEVE, _bound_to(parts), density=density, nu=14,
                        nv=12, thick=.010, offset=SLEEVE_TURN)
    charts += _round_arm(f"main.upperarm-{side}", "steel", field, side,
                         ((.46, 0, .0242), (.63, 0, .0242), (.80, 0, .0242)), kit.rigid(upper), density=density, nu=10,
                         nv=2, thick=.010)
    for name, layer, places, weights, arc, nu, nv in (
            ("lame-2", 1, ((.24, 0), (.34, 0), (.44, 0)), kit.lame(upper, half, .5), (-25, 205), 8, 2),
            ("lame-1", 2, ((.11, 0), (.20, 0), (.30, 0)), kit.rigid(half), (-20, 200), 8, 2),
            ("cap", 3, ((0, 78), (0, 52), (0, 26), (0, 0), (.17, 0)), kit.rigid(half), (-5, 185), 8, 4)):
        clear = .0245 + layer * .016 - .0005 * (layer == 3)
        charts += _round_arm(f"main.{name}-{side}", "steel", field, side, [(*at, clear) for at in places], weights,
                             density=density, nu=nu, nv=nv, arc=arc, layer=layer)
    return charts


def cuirass(density: float) -> list[Chart]:
    form = kit.load_body_form()
    return _trunk(form, density) + _arm(form, "l", density) + _arm(form, "r", density)


def cuirass_paint(painter: Painter) -> None:
    """Dark mail, steel plates with worn edges, a leather belt."""
    materials = kit.contract("actor_asset")["materials"]
    for kind in ("iron", "steel", "leather"):
        painter.fill(kind, materials[kind]["albedo"])
    painter.noise("iron", .15, 60)
    painter.noise("steel", .08, 9)
    painter.noise("leather", .12, 25)
    painter.wear(.15)


def cuirass_down(mesh: Mesh) -> Mesh:
    """The plates on their back, without shirt and sleeves, at the size of a drop."""
    faces, spans, count = [], [], 0
    for name, first, end in mesh.parts:
        if not name.startswith("under."):
            faces.append(mesh.faces[first:end])
            spans.append((name, count, count + end - first))
            count += end - first
    used, faces = np.unique(np.concatenate(faces), return_inverse=True)

    def on_its_back(vectors):
        return np.stack([vectors[:, 0], vectors[:, 2], -vectors[:, 1]], 1)

    positions = on_its_back(mesh.positions[used])
    low, high = positions.min(0), positions.max(0)
    positions = positions - ((low[0] + high[0]) / 2, low[1], (low[2] + high[2]) / 2)
    positions *= DROP_ACROSS / max(high[0] - low[0], high[2] - low[2])
    return Mesh(positions, on_its_back(mesh.normals[used]), mesh.uvs[used].copy(), faces.reshape(-1, 3), None,
                tuple(spans))
