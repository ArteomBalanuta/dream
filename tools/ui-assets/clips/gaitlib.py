"""The generator of gaits and keyed clips: feet are placed first and the legs follow them.

Lengths are read from the rig, so a change of its proportions means regenerating, not redrawing. The numbers of a clip
are metres of the figure in the world and degrees; one metre is height / worldHeight rig units. Arms are authored as if
they hung straight down and are then carried over to the rig's own rest pose. Knees and elbows are hinges about the
rig's X, as clip_format's jointRange has them. The left foot is side +1.
"""
from typing import NamedTuple

import numpy as np

from contracts import artkit as kit

SIDES = (("l", 1), ("r", -1))
DESIGN_LEG = .5094          # thigh and shin in metres of the figure the numbers were made on
SOFT = .996                 # the leg is never asked for more than this share of its reach
EASE = .006                 # metres over which the hips give way before a leg would be overstretched
HEEL_BACK = -.05            # rig units from the ankle to the back of the heel
TOE_FORWARD = .05           # rig units from the toe joint to the tip
BEND = 138.                 # the most a knee bends

# the walk's numbers are the default gait; `d` is the share of the cycle a foot stands, `t` the cycle in seconds
GAIT = dict(
    speed=.64, direction=0., t=1., d=15 / 24, width=.034, around=0., clear=.026, toe_out=6., strike=-20., flat=.20, heel_off=.50,
    off=46., off_power=2., shift=0.,
    # thigh forward, knee and foot pitch in degrees at shares of the swing
    swing=((.30, 6, 60, 34), (.62, 28, 42, -2), (.86, 28, 9, -18)),
    drop=.016, bob=.0145, bob2=-.0015, sway=.020, surge=.004,
    yaw=7., yaw_phase=-.02, list=4.5, list_phase=.12, tilt=2., tilt_swing=1.,
    lean=2.5, chest_yaw=8., chest_lag=.04, chest_list=3.6, crunch=1.5, crunch_phase=.08, head_yaw=.12, head_lean=.35,
    nod=1., nod_phase=.14,
    # a strafe turns the hips (and the feet further) towards the travel while the chest keeps the aim; `knee` is -1
    # where the shin folds towards the front of the travel, as it does going backwards
    pelvis_yaw=0., foot_yaw=0., knee=1,
    # shares of the swing over which a foot just off the ground, or just above it, stays over its footprint. A long
    # share is safe but throws the foot far ahead at speed
    leave=.35, settle=.50,
    # whether a swinging leg may pull the hips down when its path is beyond its reach. In a gait with a flight it must
    # not: the leg is drawn in instead
    flight=False,
    # how much of the ground's speed the foot has just before it lands. Below 1 it is no longer held over its
    # footprint: at a sprint a full match would stretch the leg far ahead and snap the knee
    paw=1., fall=0.,        # and the speed, in metres a second, with which it then comes down
    arm_forward=16., arm_back=22., arm_base=-3., arm_lag=.05, out=9., out_back=2., inward=10., elbow=15.,
    elbow_swing=16., elbow_lag=.10, wrist=-6., wrist_lag=.16, wrist_swing=8., shrug=1.5, clavicle=4., knee_out=4.)


# quaternions, x y z w, any leading shape --------------------------------------------------------------

def _norm(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def mul(*turns):
    out = np.asarray(turns[0], float)
    for turn in turns[1:]:
        ax, ay, az, aw = np.moveaxis(out, -1, 0)
        bx, by, bz, bw = np.moveaxis(np.asarray(turn, float), -1, 0)
        out = np.stack([aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                        aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz], -1)
    return out


def inverse(q):
    return np.asarray(q) * (-1, -1, -1, 1)


def rotate(q, v):
    q, v = np.asarray(q, float), np.asarray(v, float)
    u, w = q[..., :3], q[..., 3:]
    t = 2 * np.cross(u, v)
    return v + w * t + np.cross(u, t)


def _axis(number, degrees):
    half = np.radians(np.asarray(degrees, float)) / 2
    out = np.zeros(half.shape + (4,))
    out[..., number], out[..., 3] = np.sin(half), np.cos(half)
    return out


def qx(degrees):
    return _axis(0, degrees)


def qy(degrees):
    return _axis(1, degrees)


def qz(degrees):
    return _axis(2, degrees)


def slerp(a, b, t):
    dot = (a * b).sum(-1, keepdims=True)
    b = np.where(dot < 0, -b, b)
    angle = np.arccos(np.clip(np.abs(dot), 0, 1))
    sine = np.sin(angle)
    near = sine < 1e-6
    sine = np.where(near, 1, sine)
    return _norm(np.where(near, 1 - t, np.sin((1 - t) * angle) / sine) * a
                 + np.where(near, t, np.sin(t * angle) / sine) * b)


def _from_matrix(m):
    xx, yy, zz = m[..., 0, 0], m[..., 1, 1], m[..., 2, 2]
    squares = np.stack([1 + xx - yy - zz, 1 - xx + yy - zz, 1 - xx - yy + zz, 1 + xx + yy + zz], -1)
    a, b, c = m[..., 2, 1] - m[..., 1, 2], m[..., 0, 2] - m[..., 2, 0], m[..., 1, 0] - m[..., 0, 1]
    p, q, r = m[..., 1, 0] + m[..., 0, 1], m[..., 0, 2] + m[..., 2, 0], m[..., 2, 1] + m[..., 1, 2]
    rows = ((squares[..., 0], p, q, a), (p, squares[..., 1], r, b), (q, r, squares[..., 2], c),
            (a, b, c, squares[..., 3]))
    table = np.stack([np.stack(row, -1) for row in rows], -2)
    best = np.argmax(squares, -1)
    return _norm(np.take_along_axis(table, best[..., None, None], -2)[..., 0, :])


def _between(a, b):
    """The shortest turn that takes direction a to direction b."""
    a, b = _norm(a), _norm(b)
    return _norm(np.concatenate([np.cross(a, b), 1 + (a * b).sum(-1, keepdims=True)], -1))


# curves ----------------------------------------------------------------------------------------------

def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def spline(x, y, at, start=None, end=None, periodic=False):
    """A cubic spline through the keys, twice differentiable; clamped where an end slope is given."""
    x, y, at = np.asarray(x, float), np.asarray(y, float).reshape(len(x), -1), np.asarray(at, float)
    n, h = len(x), np.diff(x)
    slopes = np.diff(y, axis=0) / h[:, None]
    a, b = np.zeros((n, n)), np.zeros((n, y.shape[1]))
    for i in range(1, n - 1):
        a[i, i - 1:i + 2] = h[i], 2 * (h[i] + h[i - 1]), h[i - 1]
        b[i] = 3 * (h[i] * slopes[i - 1] + h[i - 1] * slopes[i])
    if periodic:
        a[0, 0], a[0, -1] = 1, -1
        a[-1, 0], a[-1, 1], a[-1, -2], a[-1, -1] = 2 * h[-1], h[-1], h[0], 2 * h[0]
        b[-1] = 3 * (h[0] * slopes[-1] + h[-1] * slopes[0])
    else:
        if start is None:
            a[0, :2], b[0] = (2, 1), 3 * slopes[0]
        else:
            a[0, 0], b[0] = 1, start
        if end is None:
            a[-1, -2:], b[-1] = (1, 2), 3 * slopes[-1]
        else:
            a[-1, -1], b[-1] = 1, end
    m = np.linalg.solve(a, b)
    i = np.clip(np.searchsorted(x, at, "right") - 1, 0, n - 2)
    step, u = h[i][:, None], ((at - x[i]) / h[i])[:, None]
    return ((2 * u**3 - 3 * u**2 + 1) * y[i] + (u**3 - 2 * u**2 + u) * step * m[i]
            + (-2 * u**3 + 3 * u**2) * y[i + 1] + (u**3 - u**2) * step * m[i + 1])


# the figure ------------------------------------------------------------------------------------------

class Leg(NamedTuple):                  # rig units, rest offsets
    hip: np.ndarray                     # thigh from pelvis
    thigh: np.ndarray                   # shin from thigh
    shin: np.ndarray                    # foot from shin
    toe: np.ndarray                     # toe from foot
    sole: tuple                         # (joint, offset): heel, ball and tip
    align: np.ndarray                   # carries the straight upper arm to the rig's
    lower: np.ndarray                   # and the straight forearm


class Figure(NamedTuple):
    unit: float                         # rig units of one metre
    pelvis: np.ndarray                  # its rest place, rig units
    legs: dict                          # side -> Leg
    scale: float                        # legs against those of DESIGN_LEG


def figure(rig):
    human = kit.contract("human_rig")
    unit = human["height"] / human["worldHeight"]
    at = {joint: rig.rest[i, :3, 3] for i, joint in enumerate(rig.joints)}
    legs = {}
    for side, _ in SIDES:
        def bone(a, b):
            return at[f"{b}-{side}"] - at[f"{a}-{side}"]

        ankle, ball = at[f"foot-{side}"][1], at[f"toe-{side}"][1]
        sole = (("foot", np.array([0, -ankle, HEEL_BACK])), ("toe", np.array([0, -ball, 0])),
                ("toe", np.array([0, -ball, TOE_FORWARD])))
        legs[side] = Leg(at[f"thigh-{side}"] - at["pelvis"], bone("thigh", "shin"), bone("shin", "foot"),
                         bone("foot", "toe"), sole, _between(bone("upperarm", "forearm"), np.array([0, -1., 0])),
                         _between(bone("forearm", "hand"), np.array([0, -1., 0])))
    length = np.mean([np.linalg.norm(leg.thigh) + np.linalg.norm(leg.shin) for leg in legs.values()]) / unit
    return Figure(unit, at["pelvis"], legs, round(float(length) / DESIGN_LEG, 3))


# legs ------------------------------------------------------------------------------------------------

def _hips_height(body, pelvis, turn, ankles, stands=None):
    """The pelvis places (metres), lowered where a leg would have to stretch beyond its reach; with `stands` only the
    standing legs count."""
    highest = np.full(len(pelvis), np.inf)
    for side, leg in body.legs.items():
        hip = pelvis * body.unit + rotate(turn, leg.hip)
        aim = ankles[side] * body.unit
        flat = np.hypot(aim[:, 0] - hip[:, 0], aim[:, 2] - hip[:, 2])
        reach = SOFT * np.linalg.norm(leg.thigh + leg.shin)
        top = aim[:, 1] + np.sqrt(np.maximum(reach**2 - flat**2, 0))
        most = pelvis[:, 1] + (top - hip[:, 1]) / body.unit
        highest = np.minimum(highest, most if stands is None else np.where(stands[side], most, np.inf))
    out = pelvis.copy()
    out[:, 1] -= EASE * np.logaddexp(0, (pelvis[:, 1] - highest) / EASE)
    return out


def _within_reach(body, leg, pelvis, turn, ankle, swings):
    """The ankle places (metres) of a swinging leg, drawn in where it would have to stretch beyond its reach."""
    hip = pelvis + rotate(turn, leg.hip) / body.unit
    way = ankle - hip
    length = np.linalg.norm(way, axis=1, keepdims=True)
    reach = SOFT * np.linalg.norm(leg.thigh + leg.shin) / body.unit
    drawn = hip + way / length * (length - EASE * np.logaddexp(0, (length - reach) / EASE))
    return np.where(swings[:, None], drawn, ankle)


def _leg(body, leg, pelvis, turn, ankle, foot, pole):
    """Local turns of thigh, shin and foot that put the ankle (metres) at its place with the foot turned as `foot`,
    the knee towards `pole`."""
    hip = pelvis * body.unit + rotate(turn, leg.hip)
    thigh, bend = _two_bones(leg.thigh, leg.shin, ankle * body.unit - hip, pole, 1)
    shin = qx(bend)
    return mul(inverse(turn), thigh), shin, mul(inverse(mul(thigh, shin)), foot)


def _two_bones(a, b, way, pole, sign):
    """The turn of the upper of two bones in the figure's space and the bend between them in degrees, so that they
    span `way` with the joint towards `pole`. Sign 1 is a knee, -1 an elbow."""
    # |a + Rx(bend) b| is the way's length: A cos(bend) + B sin(bend) = C
    cos_part, sin_part = a[1] * b[1] + a[2] * b[2], a[2] * b[1] - a[1] * b[2]
    wanted = ((way**2).sum(-1) - a @ a - b @ b) / 2 - a[0] * b[0]
    most = np.hypot(cos_part, sin_part)
    bend = np.degrees(np.arctan2(sin_part, cos_part) + sign * np.arccos(np.clip(wanted / most, -1, 1)))
    bend = np.clip(bend, 0, BEND) if sign > 0 else np.clip(bend, -135, 0)
    bent = a + rotate(qx(bend), b)

    def frame(line, toward):
        line = _norm(line)
        side = _norm(toward - (toward * line).sum(-1, keepdims=True) * line)
        return np.stack([line, side, np.cross(line, side)], -1)

    # the joint stands out on the side of the upper bone
    local = frame(bent, np.broadcast_to(a, bent.shape))
    world = frame(way, pole)
    return _from_matrix(world @ np.swapaxes(local, -1, -2)), bend


def _eased_ankle(foot, free):
    """The foot's local turn with its twist and side bend held inside the ankle's range, as far as the foot is `free`
    (0..1): in the air a foot follows its shin instead of keeping the heading of its footprint."""
    q = np.where(foot[..., 3:] < 0, -foot, foot)
    length = np.hypot(q[..., 1], q[..., 3])
    twist = np.zeros_like(q)
    twist[..., 1], twist[..., 3] = q[..., 1] / length, q[..., 3] / length
    swing = mul(q, inverse(twist))

    def held(degrees, free_to, most):
        over = np.maximum(np.abs(degrees) - free_to, 0)
        return np.sign(degrees) * (np.minimum(np.abs(degrees), free_to)
                                   + (most - free_to) * np.tanh(over / (most - free_to)))

    half = np.arccos(np.clip(swing[..., 3], -1, 1))
    per = np.degrees(2 * half) / np.maximum(np.sin(half), 1e-9)
    flex, side = swing[..., 0] * per, held(swing[..., 2] * per, 16., 26.)
    angle = np.radians(np.hypot(flex, side)) / 2
    scale = np.sin(angle) / np.maximum(np.degrees(2 * angle), 1e-9)
    bent = np.stack([flex * scale, 0 * flex, side * scale, np.cos(angle)], -1)
    turned = np.degrees(2 * np.arctan2(twist[..., 1], twist[..., 3]))
    return slerp(foot, mul(bent, qy(held(turned, 18., 32.))), np.asarray(free)[..., None])


# arms ------------------------------------------------------------------------------------------------

def _hinge(turn):
    """The turn without its side bend: flexion about X, at most to straight, after the twist about Y."""
    q = np.where(turn[..., 3:] < 0, -turn, turn)
    x, y, z, w = np.moveaxis(q, -1, 0)
    length = np.hypot(y, w)
    ty, tw = y / length, w / length
    flex = np.minimum(2 * np.arctan2(x * tw + z * ty, w * tw + y * ty), 0)
    twist = np.zeros_like(q)
    twist[..., 1], twist[..., 3] = ty, tw
    return mul(qx(np.degrees(flex)), twist)


def _arm(leg, upper, fore, hand):
    """Local turns of the rig from those of a straight arm."""
    top = mul(upper, leg.align)
    middle = mul(inverse(leg.align), fore, leg.lower)
    end = mul(inverse(leg.lower), hand, leg.lower)
    held = _hinge(middle)
    return top, held, mul(inverse(held), middle, end)


# a clip ----------------------------------------------------------------------------------------------

def _clip(name, seconds, body, rotations, pelvis, meta):
    keys = len(pelvis)
    offsets = pelvis * body.unit - body.pelvis
    loop = meta["kind"] == "loop"
    if loop:
        offsets[-1] = offsets[0]
    for joint, turns in rotations.items():
        turns = turns.copy()
        for i in range(1, keys):
            if turns[i] @ turns[i - 1] < 0:
                turns[i] = -turns[i]
        if loop:
            turns[-1] = turns[0]
        rotations[joint] = turns
    return kit.ClipData(name, np.linspace(0, seconds, keys), rotations, offsets, meta)


def _wave(phase, offset=0., times=1):
    return np.cos(2 * np.pi * times * (phase - offset))


def gait(name, row, rig, **facts):
    """One cycle of a gait as ClipData; `row` holds the numbers in which it differs from the default gait."""
    unknown = set(row) - set(GAIT)
    if unknown:
        raise ValueError(f"gaitlib: {name}: unknown numbers {sorted(unknown)}")
    g = {**GAIT, **row}
    body = figure(rig)
    size = body.scale
    for key in ("width", "around", "clear", "drop", "bob", "bob2", "sway", "surge", "shift"):
        g[key] *= size
    # a longer leg takes a longer stride at the same speed
    seconds = round(g["t"] * size, 6)
    keys = 49
    phase = (np.arange(keys) / (keys - 1)) % 1
    one = np.ones(keys)
    d = g["d"]
    heading = np.radians(g["direction"])
    travel = np.array([np.sin(heading), 0, np.cos(heading)])
    across = np.array([np.cos(heading), 0, -np.sin(heading)])
    cycle = g["speed"] * seconds
    stride = cycle * d
    middle = d / 2
    forward = np.cos(heading - np.radians(g["pelvis_yaw"]))
    hip_line = rotate(qy(g["pelvis_yaw"]), np.array([1., 0, 0]))
    aside_sign = 1. if hip_line @ across > -1e-9 else -1.       # the left foot stays on the left hip's side
    lean_x, lean_z = np.cos(heading), -np.sin(heading)

    def tipped(degrees):
        return mul(qz(lean_z * degrees * one), qx(lean_x * degrees * one))

    # hips
    pelvis = np.tile(body.pelvis / body.unit, (keys, 1))
    pelvis[:, 1] += -g["drop"] + g["bob"] * _wave(phase, middle, 2) + g["bob2"] * _wave(phase, middle, 4)
    pelvis += (g["sway"] * _wave(phase, middle + .02))[:, None] * across * aside_sign
    pelvis += (g["surge"] * np.sin(4 * np.pi * (phase - middle)))[:, None] * travel
    swing_yaw = -g["yaw"] * forward * _wave(phase, g["yaw_phase"])
    yaw = g["pelvis_yaw"] + swing_yaw
    roll = g["list"] * _wave(phase, g["list_phase"])
    tilt = g["tilt"] + g["tilt_swing"] * _wave(phase, middle, 2)
    hips = mul(tipped(tilt), qy(yaw), qz(roll))

    # feet: where each ankle goes
    ankles, turns, pitches, toes, standing = {}, {}, {}, {}, {}
    for (side, sign), offset in zip(SIDES, (0., .5)):
        leg = body.legs[side]
        own = (phase - offset) % 1
        out = g["toe_out"] * sign + g["foot_yaw"]
        heel = leg.sole[0][1] / body.unit
        joint = leg.toe / body.unit
        aside = sign * aside_sign * g["width"] * across
        hip_side = body.legs["l"].hip[0] / body.unit * hip_line
        aside = aside + sign * (hip_side @ travel) * travel

        def pitch(p):
            u = p / d
            down = g["strike"] * (1 - np.clip(u / g["flat"], 0, 1)) ** 2
            return down + g["off"] * np.clip((u - g["heel_off"]) / (1 - g["heel_off"]), 0, 1) ** g["off_power"]

        def ankle(p, angle):
            turn = mul(np.broadcast_to(qy(out), (len(p), 4)), qx(angle))
            place = (stride / 2 + g["shift"] - cycle * p)[:, None] * travel + aside
            place = place - np.array([0, 0, .02]) * size
            flat_ankle = place + np.array([0, -heel[1], 0])
            # the foot pitches about its heel before it is flat, about its toe joint after
            on_heel = flat_ankle + rotate(qy(out), heel * (0, 1, 1)) - rotate(turn, heel)
            on_toe = flat_ankle + rotate(qy(out), joint) - rotate(turn, joint)
            return np.where((angle < 0)[:, None], on_heel, on_toe)

        stands = own <= d
        swings = ~stands
        angle = np.zeros(keys)
        place = np.zeros((keys, 3))
        angle[stands] = pitch(own[stands])
        place[stands] = ankle(own[stands], angle[stands])
        e = 1e-4
        leaving, landing = np.array([d - e, d]), np.array([0, e])
        first, last = ankle(leaving, pitch(leaving)), ankle(landing, pitch(landing))
        first_pitch, last_pitch = pitch(leaving), pitch(landing)
        swung = 1 - d
        u = (own[swings] - d) / swung
        hips_at = (body.pelvis + rotate(qy(g["pelvis_yaw"]), leg.hip)) / body.unit - (0, g["drop"], 0)
        thigh, shin = np.linalg.norm(leg.thigh) / body.unit, np.linalg.norm(leg.shin) / body.unit
        points = []
        for share, forward_angle, knee, _ in g["swing"]:
            a, b = np.radians(forward_angle), np.radians(forward_angle - g["knee"] * knee)
            along = hips_at @ travel + thigh * np.sin(a) + shin * np.sin(b)
            high = hips_at[1] - thigh * np.cos(a) - shin * np.cos(b)
            sideways = (last[1] * share + first[1] * (1 - share)) @ across
            points.append(travel * along + across * sideways + (0, high, 0))
        shares = [0] + [s[0] for s in g["swing"]] + [1]
        place[swings] = spline(shares, np.stack([first[1]] + points + [last[1]]), u,
                               (first[1] - first[0]) / e * swung,
                                (last[1] - last[0]) * (g["paw"], 1, g["paw"]) / e * swung
                               - np.array([0, g["fall"] * swung * seconds, 0]))
        angle[swings] = spline(shares, [[first_pitch[1]]] + [[s[3]] for s in g["swing"]] + [[last_pitch[1]]], u,
                               (first_pitch[1] - first_pitch[0]) / e * swung,
                               (last_pitch[1] - last_pitch[0]) / e * swung)[:, 0]
        # just off the ground and just above it the foot stays over its footprint, or it would skid there
        for phases, weight in ((own[swings], 1 - smooth(u / g["leave"])),
                               (own[swings] - 1, smooth((u - g["settle"]) / (.95 - g["settle"])) * (g["paw"] >= 1))):
            over = ankle(phases, angle[swings])
            over[:, 1] = place[swings, 1]
            place[swings] += weight[:, None] * (over - place[swings])
        # in a strafe the swinging leg goes round the standing one instead of through it
        place[swings] += (g["around"] * np.sin(np.pi * u) ** 2)[:, None] * sign * aside_sign * across
        toe = np.zeros(keys)
        toe[stands] = -np.maximum(angle[stands], 0)
        toe[swings] = -max(g["off"], 0) * (1 - smooth(u / .45)) - max(g["strike"], 0) * smooth((u - .4) / .5)
        turn = mul(np.broadcast_to(qy(out), (keys, 4)), qx(angle))

        # no skimming: the swinging sole stays clear of the floor until just before it lands
        flexed = mul(turn[swings], qx(toe[swings]))
        lowest = []
        for joint_name, point in leg.sole:
            if joint_name == "foot":
                lowest.append(rotate(turn[swings], np.broadcast_to(point / body.unit, (len(u), 3))))
            else:
                lowest.append(rotate(turn[swings], np.broadcast_to(joint, (len(u), 3)))
                              + rotate(flexed, np.broadcast_to(point / body.unit, (len(u), 3))))
        lowest = place[swings] + np.stack(lowest)
        lowest = lowest[..., 1].min(0)
        clear = g["clear"] * np.minimum(smooth(u / .15), smooth((1 - u) / .15))
        raised = place[swings]
        raised[:, 1] += (np.minimum(smooth(u / .06), smooth((1 - u) / .06)) * .003
                         * np.logaddexp(0, (clear - lowest) / .003))
        raised[:, 1] += np.maximum(0, -(lowest + np.maximum(0, clear - lowest)))
        place[swings] = raised
        ankles[side], turns[side], pitches[side], toes[side], standing[side] = place, turn, angle, toe, stands

    pelvis = _hips_height(body, pelvis, hips, ankles, standing if g["flight"] else None)
    for side, _ in SIDES if g["flight"] else ():
        ankles[side] = _within_reach(body, body.legs[side], pelvis, hips, ankles[side], ~standing[side])
    rotations = {"pelvis": hips}
    for side, sign in SIDES:
        out = g["toe_out"] * sign + g["foot_yaw"]
        pole = rotate(qy((sign * (g["toe_out"] * .6 + g["knee_out"]) + g["foot_yaw"] * .85 + g["pelvis_yaw"] * .15) * one),
                      np.array([0, .25, 1.]))
        thigh, shin, foot = _leg(body, body.legs[side], pelvis, hips, ankles[side], turns[side], pole)
        if g["foot_yaw"]:
            u = ((phase - (0. if sign > 0 else .5)) % 1 - d) / (1 - d)
            foot = _eased_ankle(foot, smooth(u / .25) * smooth((1 - u) / .25))
        rotations.update({f"thigh-{side}": thigh, f"shin-{side}": shin, f"foot-{side}": foot})
        rotations[f"toe-{side}"] = qx(toes[side])

    # spine: the chest is set against the figure and lags behind the hips
    def chest_turn(lag):
        return g["chest_yaw"] * forward * _wave(phase, g["yaw_phase"] + lag)

    crunch = g["crunch"] * _wave(phase, middle + g["crunch_phase"], 2)
    low = mul(tipped(g["tilt"] * .5 + g["lean"] * .5 + .4 * crunch),
              qy(g["pelvis_yaw"] * .48 + swing_yaw * .35 + .40 * chest_turn(g["chest_lag"] * .5)),
              qz(roll * .30 - g["chest_list"] * .2 * _wave(phase, g["list_phase"] + .02)))
    high = mul(tipped(g["lean"] + crunch), qy(chest_turn(g["chest_lag"])),
               qz(-g["chest_list"] * _wave(phase, g["list_phase"] + g["chest_lag"])))
    head = mul(tipped(g["lean"] * g["head_lean"] + g["nod"] * _wave(phase, middle + g["nod_phase"], 2)),
               qy(g["head_yaw"] * chest_turn(g["chest_lag"] + .05)),
               qz(-.35 * g["chest_list"] * _wave(phase, g["list_phase"] + g["chest_lag"] + .06)))
    neck = slerp(high, head, .5)
    rotations["spine1"] = mul(inverse(hips), low)
    rotations["spine2"] = mul(inverse(low), high)
    rotations["neck"] = mul(inverse(high), neck)
    rotations["head"] = mul(inverse(neck), head)

    # arms swing against the legs; elbow and wrist trail
    reach = max(abs(forward), .35)
    for side, sign in SIDES:
        a = -sign * _wave(phase, g["yaw_phase"] + g["arm_lag"])
        bend = (-sign * _wave(phase, g["yaw_phase"] + g["arm_lag"] + g["elbow_lag"]) + 1) / 2
        wrist = -sign * _wave(phase, g["yaw_phase"] + g["arm_lag"] + g["wrist_lag"])
        front = (a + 1) / 2
        swung = g["arm_base"] + reach * (g["arm_forward"] - g["arm_back"]) / 2 \
            + reach * (g["arm_forward"] + g["arm_back"]) / 2 * a
        rotations[f"clavicle-{side}"] = mul(qy(-sign * g["clavicle"] * a * reach),
                                            qz(sign * g["shrug"] * _wave(phase, middle + .04, 2)))
        arm = _arm(body.legs[side],
                   mul(qz(sign * (g["out"] + g["out_back"] * (1 - front))), qx(-swung),
                       qy(-sign * (g["inward"] * (.35 + .65 * front)))),
                   qx(-(g["elbow"] + g["elbow_swing"] * reach * bend)),
                   mul(qx(g["wrist"] - g["wrist_swing"] * reach * wrist), qz(-sign * 3. * one)))
        rotations.update(zip((f"upperarm-{side}", f"forearm-{side}", f"hand-{side}"), arm))

    stance = round(d, 6)
    meta = {"version": 1, "kind": "loop", "layer": "body", "speed": g["speed"], "direction": g["direction"],
            "contacts": {"left": [[0, stance]], "right": [[.5, round(.5 + d, 6)]]}, **facts}
    return _clip(name, seconds, body, rotations, pelvis, meta)


# a body on the ground ---------------------------------------------------------------------------------

def _chain(rig, joint):
    """The indices of a joint and all above it, from the root down."""
    path, index = [], rig.joints.index(joint)
    while index >= 0:
        path.append(index)
        index = rig.parents[index]
    return path[::-1]


def _placed(rig, rotations, pelvis, joint, unit):
    """The turn of a joint in the figure's space and its place in metres, for every key."""
    keys = len(pelvis)
    turn, place = np.tile([0., 0, 0, 1], (keys, 1)), np.zeros((keys, 3))
    above = np.zeros(3)
    for index in _chain(rig, joint):
        name, rest = rig.joints[index], rig.rest[index, :3, 3]
        place = pelvis.copy() if name == "pelvis" else place + rotate(turn, rest - above) / unit
        if name in rotations:
            turn = mul(turn, rotations[name])
        above = rest
    return turn, place


def lie_down(rig, knee=.066, hand=.052, elbow=.055, legs=None):
    """For `keyed(after=...)`: limbs that would sink lie on the ground. A knee swings outward round the line from hip to
    ankle, an arm bends. The heights are metres of the joint above the ground. `legs` may place the legs instead."""
    def after(body, rotations, pelvis):
        keys = len(pelvis)
        if legs is not None:
            legs(body, rotations, pelvis)
        for side, sign in SIDES if legs is None else ():
            leg = body.legs[side]
            hips = rotations["pelvis"]
            hip = _placed(rig, rotations, pelvis, f"thigh-{side}", body.unit)[1]
            at = _placed(rig, rotations, pelvis, f"shin-{side}", body.unit)[1]
            foot, ankle = _placed(rig, rotations, pelvis, f"foot-{side}", body.unit)
            line = _norm(ankle - hip)
            middle = hip + ((at - hip) * line).sum(-1, keepdims=True) * line
            arm = at - middle
            across = np.cross(line, arm)
            outward = rotate(hips, np.array([float(sign), 0, 0]))
            way = np.sign((across * outward).sum(-1) + 1e-9)
            best, done = np.zeros(keys), np.zeros(keys, bool)
            for degrees in np.arange(0, 125, 2.5):
                a = np.radians(degrees) * way
                height = (middle + arm * np.cos(a)[:, None] + across * np.sin(a)[:, None])[:, 1]
                fits = (height >= knee) & ~done
                best[fits] = degrees
                done |= fits
            best[~done] = 90
            window = np.exp(-.5 * (np.arange(-6, 7) / 2.6) ** 2)
            best = np.convolve(np.pad(best, 6, mode="edge"), window / window.sum(), "valid")
            a = (np.radians(best) * way)[:, None]
            pole = arm * np.cos(a) + across * np.sin(a)
            thigh, shin, turned = _leg(body, leg, pelvis, hips, ankle, foot, pole)
            rotations.update({f"thigh-{side}": thigh, f"shin-{side}": shin, f"foot-{side}": turned})
        for side, sign in SIDES:
            above, _ = _placed(rig, rotations, pelvis, f"clavicle-{side}", body.unit)
            shoulder = _placed(rig, rotations, pelvis, f"upperarm-{side}", body.unit)[1]
            bend = _placed(rig, rotations, pelvis, f"forearm-{side}", body.unit)[1]
            wrist = _placed(rig, rotations, pelvis, f"hand-{side}", body.unit)[1]
            lowest = np.minimum(wrist[:, 1] - hand, bend[:, 1] - elbow)
            near = smooth(1 - lowest / .10)
            goal = wrist.copy()
            goal[:, 1] = hand + np.logaddexp(0, (wrist[:, 1] - hand) / .012) * .012
            rise = np.maximum(0, elbow + .01 - bend[:, 1])
            pole = bend + np.array([0, 3., 0]) * rise[:, None] - (shoulder + goal) / 2
            a, b = (rig.rest[rig.joints.index(f"{n}-{side}"), :3, 3] - rig.rest[rig.joints.index(f"{m}-{side}"), :3, 3]
                    for m, n in (("upperarm", "forearm"), ("forearm", "hand")))
            upper, angle = _two_bones(a, b, (goal - shoulder) * body.unit, pole, -1)
            old = rotations[f"forearm-{side}"]
            twist = _norm(old * (0, 1, 0, 1))
            rotations[f"upperarm-{side}"] = slerp(rotations[f"upperarm-{side}"], mul(inverse(above), upper),
                                                  near[:, None])
            rotations[f"forearm-{side}"] = slerp(old, mul(qx(np.clip(angle, -135, 0)), twist), near[:, None])

            # the hand lies flat instead of pointing into the ground
            palm, wrist = _placed(rig, rotations, pelvis, f"hand-{side}", body.unit)
            way = rotate(palm, np.array([0, -1., 0]))
            least = np.clip((.022 - wrist[:, 1]) / .10, -1, .1)
            up = least + np.logaddexp(0, (way[:, 1] - least) / .05) * .05
            # straight down has no way to fall to: then outward and ahead
            flat = way * (1, 0, 1) + np.array([.25 * sign, 0, .25])
            flat /= np.maximum(np.linalg.norm(flat, axis=1, keepdims=True), 1e-6)
            laid = flat * np.sqrt(np.maximum(1 - up ** 2, 0))[:, None] + up[:, None] * (0, 1, 0)
            fore = mul(palm, inverse(rotations[f"hand-{side}"]))
            hand_turn = mul(inverse(fore), _between(way, laid), palm)
            hand_turn[1:] *= np.cumprod(np.where((hand_turn[1:] * hand_turn[:-1]).sum(1) < 0, -1., 1.))[:, None]
            window = np.exp(-.5 * (np.arange(-5, 6) / 2.2) ** 2)
            rotations[f"hand-{side}"] = _norm(np.stack(
                [np.convolve(np.pad(part, 5, mode="edge"), window / window.sum(), "valid") for part in hand_turn.T], 1))
    return after


def over_knees(rig, seconds, at, poses, knee=.043):
    """For `lie_down(legs=...)`: from `at` on, the knees stay where they came down and the body goes over them. `poses`
    holds (seconds, (thigh forward, thigh out, knee, ankle down, toe) left, the same right) in degrees against the
    joint above. The hips then stand as high as what touches the ground allows: knee, toe, belly, chest or face."""
    # metres from the joint to the front of the body, which is what it lies on
    fronts = (("pelvis", (0, .02, .064)), ("spine2", (0, .08, .072)), ("spine2", (0, -.02, .064)),
              ("head", (0, .06, .068)), ("toe-l", (0, 0, .035)), ("toe-r", (0, 0, .035)))

    def after(body, rotations, pelvis):
        keys = len(pelvis)
        t = np.linspace(0, seconds, keys)
        first = int(np.searchsorted(t, at - 1e-9))
        times = [pose[0] for pose in poses]
        taken = smooth((t - t[first]) / .16)[:, None]

        def knees():
            return np.stack([_placed(rig, rotations, pelvis, f"shin-{side}", body.unit)[1] for side, _ in SIDES], 1)

        for index, (side, sign) in enumerate(SIDES):
            flex, out, bend, down, toe = (curve(times, [pose[1 + index][i] for pose in poses], t) for i in range(5))
            goal = {"thigh": mul(qz(sign * out), qx(-flex)), "shin": qx(bend), "foot": qx(down), "toe": qx(toe)}
            for joint, turns in goal.items():
                own = rotations[f"{joint}-{side}"]
                fixed = np.where((np.arange(keys) < first)[:, None], own, own[first])
                rotations[f"{joint}-{side}"] = slerp(fixed, turns, taken)
        place = knees().mean(1)
        pelvis[first:, 0] += place[first, 0] - place[first:, 0]
        pelvis[first:, 2] += place[first, 2] - place[first:, 2]
        need = [knee - knees()[:, side, 1] for side in (0, 1)]
        for joint, front in fronts:
            turn, at_ = _placed(rig, rotations, pelvis, joint, body.unit)
            need.append((.014 if joint.startswith("toe") else .004) - (at_ + rotate(turn, np.array(front)))[:, 1])
        # the highest wins, without an edge where one takes over from another
        lift = np.logaddexp.reduce(np.array(need) / .006, axis=0) * .006
        eased = lift - lift[first] * smooth(1 - (t - t[first]) / .10)
        pelvis[first:, 1] += eased[first:]
    return after


def gathering(seconds, start, ground, power):
    """For `keyed(after=...)`: a fall that gathers speed. The hips leave their height at `start` and are down at
    `ground`, the drop growing with the time to the power of `power`; every joint is retimed with them. The hips of the
    poses must only sink, or there is no one moment for a height."""
    def after(body, rotations, pelvis):
        keys = len(pelvis)
        t = np.linspace(0, seconds, keys)
        # a flat stretch is given a slope too small to see, so that a height still names one moment
        height = np.minimum.accumulate(pelvis[:, 1]) - 1e-5 * t
        top, bottom = float(np.interp(start, t, height)), float(pelvis[-1, 1]) + .002
        down = float(np.interp(-bottom, -height, t))
        share = np.clip((t - start) / (ground - start), 0, 1)
        when = np.interp(-(top - (top - bottom) * share ** power), -height, t)
        when = np.where(t <= start, t, when)
        when = np.where(t >= ground, down + (t - ground) * (seconds - down) / (seconds - ground), when)
        index = np.clip(np.searchsorted(t, when, "right") - 1, 0, keys - 2)
        part = ((when - t[index]) / (t[1] - t[0]))[:, None]
        for joint, turns in rotations.items():
            between = slerp(turns[index], turns[index + 1], part)
            # between two twisted forearms lies a bent elbow: it stays a hinge
            rotations[joint] = _hinge(between) if joint.startswith("forearm") else between
        pelvis[:] = pelvis[index] + (pelvis[index + 1] - pelvis[index]) * part
    return after


def one_after_another(*steps):
    """Several `after` hooks of `keyed` as one."""
    def after(body, rotations, pelvis):
        for step in steps:
            step(body, rotations, pelvis)
    return after

# keyed clips -----------------------------------------------------------------------------------------

# hips: px (left +), dr (drop below rest), pz metres, py pp pr degrees; chest cy cp cr and head hy hp hr, against
# the figure, ht the head on its own neck, which alone turns it when lying; per side: af arm forward, ao out, at
# twist inward, el elbow, wr wrist, cu collarbone up, cf forward; foot fx fz (the ankle of the flat foot, metres),
# fy toe out, ft pitch (toes down +, about the toe joint; toes up -, about the heel), fl lift (metres), tb toe
# bend, kn knee outward
BODY = ("px", "dr", "pz", "py", "pp", "pr", "cy", "cp", "cr", "hy", "hp", "hr", "ht")
LIMB = ("af", "ao", "at", "el", "wr", "cu", "cf", "fx", "fz", "fy", "ft", "fl", "tb", "kn")
CHANNELS = BODY + tuple(name + side for side, _ in SIDES for name in LIMB)
# how far each channel trails its keys, seconds: breath and weight run from the hips out to the hands
LAG = {"cy": .02, "cp": .02, "cr": .02, "hy": .045, "hp": .05, "hr": .05, "ht": .05}
LAG.update({name + side: lag for side, _ in SIDES
            for name, lag in (("cu", .02), ("cf", .02), ("af", .035), ("ao", .035), ("at", .035), ("el", .06),
                              ("wr", .09))})
UPPER = ("spine", "neck", "head", "clavicle", "upperarm", "forearm", "hand")

# the first and last pose of idle, from which everything that is not a gait sets out: the weight on the right leg
REST = dict(px=-.010, dr=.014, pz=-.004, py=-9., pp=1., pr=-2.6, cy=5., cp=.5, cr=1.6, hy=2., hp=2., hr=-.8,
            afl=4., aol=10., atl=12., ell=24., wrl=-8., cul=0., cfl=0., afr=0., aor=11., atr=10., elr=20., wrr=-6.,
            cur=0., cfr=0., fxl=.082, fzl=.030, fyl=14., fxr=-.070, fzr=-.034, fyr=20.)


def added(**more):
    """The rest pose with something added to it."""
    return {**REST, **{channel: REST.get(channel, 0.) + value for channel, value in more.items()}}


def hanging(body, side, thigh, knee, pitch, dr=0., pz=0.):
    """The foot channels of a leg in the air, from the angles of its thigh (forward +) and knee and the pitch of the
    foot. `dr` and `pz` are the hips of the same pose."""
    leg = body.legs[side]
    a, b = np.radians(thigh), np.radians(thigh - knee)
    upper, lower = np.linalg.norm(leg.thigh) / body.unit, np.linalg.norm(leg.shin) / body.unit
    hip, flat = body.pelvis[1] / body.unit - dr, -leg.sole[0][1][1] / body.unit
    pivot = (leg.sole[0][1] if pitch < 0 else leg.toe) / body.unit * (0, 1, 1)
    moved = pivot - rotate(qx(pitch), pivot)
    along = pz + upper * np.sin(a) + lower * np.sin(b) - moved[2]
    lifted = hip - upper * np.cos(a) - lower * np.cos(b) - flat - moved[1]
    return {"fz" + side: float(along), "fl" + side: float(lifted), "ft" + side: pitch}


def leap(rig):
    """The poses of a leap that its clips share, so that each begins where the one before it ends.

    The game gives the body 5 metres a second at once and there is no crouch before it. The first pose is therefore the
    end of the push: legs stretched, toes still at the ground, the arms already thrown up. From there the left knee
    drives up and the right leg trails; over the top both legs are drawn in; in the fall they reach for the ground under
    spread arms."""
    body = figure(rig)

    def pose(left, right, **more):
        hips = {name: more.get(name, 0.) for name in ("dr", "pz")}
        return {**REST, "pr": 0., "px": 0., "fxl": .064, "fxr": -.064, "fyl": 7., "fyr": 9., **more,
                **hanging(body, "l", *left, **hips), **hanging(body, "r", *right, **hips)}

    return {
        "push": pose((2, 10, 50), (-8, 8, 58), dr=-.036, pp=6., py=-4., cy=4., cp=-4., hy=0., hp=-14., hr=0.,
                     afl=-14., aol=16., atl=6., ell=44., wrl=-6., cul=7., afr=20., aor=14., atr=10., elr=58., wrr=-10.,
                     cur=10.),
        "off": pose((20, 42, 42), (-18, 14, 62), dr=-.026, pp=8., py=-7., cy=8., cp=-2., hy=0., hp=-14., hr=0.,
                    afl=-32., aol=22., atl=4., ell=48., wrl=0., cul=6., afr=70., aor=18., atr=12., elr=62., wrr=-4.,
                    cur=12.),
        "drive": pose((67, 98, 20), (-22, 34, 60), dr=-.010, pp=10., py=-10., cy=12., cp=8., cr=-2., hy=2., hp=-4.,
                      hr=0., afl=-40., aol=32., atl=4., ell=58., wrl=8., cul=5., afr=70., aor=28., atr=14., elr=70.,
                      wrr=6., cur=9.),
        "top": pose((70, 98, 14), (22, 92, 44), dr=.0, pp=14., py=-8., cy=8., cp=20., cr=-1., hy=0., hp=8., hr=0.,
                    afl=-12., aol=52., atl=8., ell=62., wrl=4., cul=5., afr=36., aor=48., atr=10., elr=66., wrr=8.,
                    cur=6.),
        "open": pose((46, 60, 10), (16, 66, 28), dr=.0, pp=6., py=-6., cy=5., cp=12., cr=0., hy=0., hp=18., hr=0.,
                     afl=10., aol=64., atl=10., ell=50., wrl=14., cul=12., afr=26., aor=60., atr=10., elr=54., wrr=14.,
                     cur=12.),
        "reach": pose((26, 36, 4), (12, 50, 18), dr=.004, pp=3., py=-7., cy=4., cp=8., cr=0., hy=0., hp=20., hr=0.,
                      afl=14., aol=52., atl=12., ell=44., wrl=18., cul=11., afr=20., aor=48., atr=10., elr=48., wrr=18.,
                      cur=11., fxl=.080, fxr=-.072, fyl=13., fyr=17.),
    }


def curve(x, y, at):
    """A monotone cubic through the keys: it never swings past one."""
    x, y = np.asarray(x, float), np.asarray(y, float)
    h, slope = np.diff(x), np.diff(y) / np.diff(x)
    m = np.zeros(len(x))
    for i in range(1, len(x) - 1):
        if slope[i - 1] * slope[i] > 0:
            a, b = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (a + b) / (a / slope[i - 1] + b / slope[i])
    at = np.clip(at, x[0], x[-1])
    i = np.clip(np.searchsorted(x, at, "right") - 1, 0, len(x) - 2)
    u = (at - x[i]) / h[i]
    return ((2 * u**3 - 3 * u**2 + 1) * y[i] + (u**3 - 2 * u**2 + u) * h[i] * m[i]
            + (-2 * u**3 + 3 * u**2) * y[i + 1] + (u**3 - u**2) * h[i] * m[i + 1])


def channels(poses, keys, loop=True):
    """(seconds, {channel: values}) of keyed poses. A channel keeps its value until a pose names it again, and the
    first pose names all it uses. Every channel trails its keys by LAG; the ends of a clip that is no loop are exact."""
    current = {}
    times, rows = [], []
    for at, pose in poses:
        unknown = set(pose) - set(CHANNELS)
        if unknown:
            raise ValueError(f"gaitlib: unknown channels {sorted(unknown)}")
        current.update(pose)
        times.append(at)
        rows.append([float(current.get(channel, 0.)) for channel in CHANNELS])
    seconds = times[-1]
    rows = np.array(rows)
    t = np.linspace(0, seconds, keys)
    values = {}
    for i, channel in enumerate(CHANNELS):
        lag = LAG.get(channel, 0.)
        if np.ptp(rows[:, i]) < 1e-9:
            values[channel] = np.full(keys, rows[0, i])
        elif loop:
            values[channel] = spline(times, rows[:, i], (t - lag * 1.6) % seconds, periodic=True)[:, 0]
        else:
            ends = smooth(np.minimum(t, seconds - t) / min(.10, seconds / 3))
            values[channel] = curve(times, rows[:, i], t - lag * ends)
    return seconds, values


def keyed(name, poses, rig, keys, *, kind="loop", layer="body", after=None, **facts):
    """A clip through keyed poses of body channels as ClipData. `poses` is a list of (seconds, {channel: value}). A
    loop's last pose is at the end of the loop and equals the first. An `additive` clip holds whole poses too: its
    reader takes the first key off, and only so do its angles stay within jointRange. It keys no legs, which belong to
    the clip below and to the feet. `after(body, rotations, pelvis)` may change the finished turns."""
    body = figure(rig)
    loop = kind == "loop"
    seconds, c = channels(poses, keys, loop)
    one = np.ones(keys)

    pelvis = np.stack([c["px"], body.pelvis[1] / body.unit - c["dr"], c["pz"]], 1)
    hips = mul(qy(c["py"]), qx(c["pp"]), qz(c["pr"]))
    chest = mul(qy(c["cy"]), qx(c["cp"]), qz(c["cr"]))
    low = slerp(hips, chest, .45)
    head = mul(qy(c["hy"]), qx(c["hp"]), qz(c["hr"]))
    if c["ht"].any():
        head = mul(head, qy(c["ht"]))
    neck = slerp(chest, head, .5)
    rotations = {"pelvis": hips, "spine1": mul(inverse(hips), low), "spine2": mul(inverse(low), chest),
                 "neck": mul(inverse(chest), neck), "head": mul(inverse(neck), head)}

    ankles, feet = {}, {}
    for side, sign in SIDES:
        leg = body.legs[side]
        pitch = c["ft" + side]
        flat = qy(sign * c["fy" + side])
        feet[side] = mul(flat, qx(pitch))
        heel = np.broadcast_to(leg.sole[0][1] / body.unit, (keys, 3))
        pivot = np.where((pitch < 0)[:, None], heel, leg.toe / body.unit)
        place = np.stack([c["fx" + side], np.full(keys, -leg.sole[0][1][1] / body.unit), c["fz" + side]], 1)
        ankles[side] = place + rotate(flat, pivot) - rotate(feet[side], pivot) + c["fl" + side][:, None] * (0, 1, 0)
    pelvis = _hips_height(body, pelvis, hips, ankles)
    for side, sign in SIDES:
        # beyond 25 degrees of pitch the knees go with the hips, or they would turn over in a fall
        bent = np.where(np.abs(c["pp"]) > 25, c["pp"] - np.sign(c["pp"]) * 25, 0) * 1.4
        pole = rotate(mul(qy(sign * (c["fy" + side] * .7 + c["kn" + side]) + c["py"] * .3), qx(bent)),
                      np.array([0, .2, 1.]))
        leg = _leg(body, body.legs[side], pelvis, hips, ankles[side], feet[side], pole)
        rotations.update(zip((f"thigh-{side}", f"shin-{side}", f"foot-{side}"), leg))
        on_ground = 1 - smooth((c["fl" + side] - .005) / .075)
        rotations[f"toe-{side}"] = qx(np.maximum(c["tb" + side] - np.maximum(c["ft" + side], 0) * on_ground, -64))
        rotations[f"clavicle-{side}"] = mul(qy(-sign * c["cf" + side]), qz(sign * c["cu" + side]))
        arm = _arm(body.legs[side],
                   mul(qz(sign * c["ao" + side]), qx(-c["af" + side]), qy(-sign * c["at" + side])),
                   qx(-c["el" + side]), mul(qx(c["wr" + side]), qz(-sign * 3. * one)))
        rotations.update(zip((f"upperarm-{side}", f"forearm-{side}", f"hand-{side}"), arm))
    if after is not None:
        after(body, rotations, pelvis)
    if layer == "upper" or kind == "additive":
        with_hips = ("pelvis",) if layer == "body" else ()
        rotations = {joint: turns for joint, turns in rotations.items() if joint.startswith(UPPER + with_hips)}
        if layer == "upper":
            pelvis = np.tile(body.pelvis / body.unit, (keys, 1))
    return _clip(name, seconds, body, rotations, pelvis, {"version": 1, "kind": kind, "layer": layer, **facts})
