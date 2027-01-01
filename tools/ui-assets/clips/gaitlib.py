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
    speed=.64, direction=0., t=1., d=15 / 24, width=.034, clear=.026, toe_out=6., strike=-20., flat=.20, heel_off=.50,
    off=46., off_power=2., shift=0.,
    # thigh forward, knee and foot pitch in degrees at shares of the swing
    swing=((.30, 6, 60, 34), (.62, 28, 42, -2), (.86, 28, 9, -18)),
    drop=.016, bob=.0145, bob2=-.0015, sway=.020, surge=.004,
    yaw=7., yaw_phase=-.02, list=4.5, list_phase=.12, tilt=2., tilt_swing=1.,
    lean=2.5, chest_yaw=8., chest_lag=.04, chest_list=3.6, crunch=1.5, crunch_phase=.08, head_yaw=.12, head_lean=.35,
    nod=1., nod_phase=.14,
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
    return _norm(np.append(np.cross(a, b), 1 + a @ b))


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

def _hips_height(body, pelvis, turn, ankles):
    """The pelvis places (metres), lowered where a leg would have to stretch beyond its reach."""
    highest = np.full(len(pelvis), np.inf)
    for side, leg in body.legs.items():
        hip = pelvis * body.unit + rotate(turn, leg.hip)
        aim = ankles[side] * body.unit
        flat = np.hypot(aim[:, 0] - hip[:, 0], aim[:, 2] - hip[:, 2])
        reach = SOFT * np.linalg.norm(leg.thigh + leg.shin)
        top = aim[:, 1] + np.sqrt(np.maximum(reach**2 - flat**2, 0))
        highest = np.minimum(highest, pelvis[:, 1] + (top - hip[:, 1]) / body.unit)
    out = pelvis.copy()
    out[:, 1] -= EASE * np.logaddexp(0, (pelvis[:, 1] - highest) / EASE)
    return out


def _leg(body, leg, pelvis, turn, ankle, foot, pole):
    """Local turns of thigh, shin and foot that put the ankle (metres) at its place with the foot turned as `foot`,
    the knee towards `pole`."""
    hip = pelvis * body.unit + rotate(turn, leg.hip)
    way = ankle * body.unit - hip
    a, b = leg.thigh, leg.shin
    # |a + Rx(bend) b| is the way's length: A cos(bend) + B sin(bend) = C
    cos_part, sin_part = a[1] * b[1] + a[2] * b[2], a[2] * b[1] - a[1] * b[2]
    wanted = ((way**2).sum(-1) - a @ a - b @ b) / 2 - a[0] * b[0]
    most = np.hypot(cos_part, sin_part)
    bend = np.degrees(np.arctan2(sin_part, cos_part) + np.arccos(np.clip(wanted / most, -1, 1)))
    bend = np.clip(bend, 0, BEND)
    shin = qx(bend)
    bent = a + rotate(shin, b)

    def frame(line, toward):
        line = _norm(line)
        side = _norm(toward - (toward * line).sum(-1, keepdims=True) * line)
        return np.stack([line, side, np.cross(line, side)], -1)

    local = frame(bent, np.broadcast_to(a, bent.shape))
    world = frame(way, pole)
    thigh = _from_matrix(world @ np.swapaxes(local, -1, -2))
    return mul(inverse(turn), thigh), shin, mul(inverse(mul(thigh, shin)), foot)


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
    offsets[-1] = offsets[0]
    for joint, turns in rotations.items():
        turns = turns.copy()
        for i in range(1, keys):
            if turns[i] @ turns[i - 1] < 0:
                turns[i] = -turns[i]
        turns[-1] = turns[0]
        rotations[joint] = turns
    return kit.ClipData(name, np.linspace(0, seconds, keys), rotations, offsets, meta)


def _wave(phase, offset=0., times=1):
    return np.cos(2 * np.pi * times * (phase - offset))


def gait(name, row, rig):
    """One cycle of a gait as ClipData; `row` holds the numbers in which it differs from the default gait."""
    unknown = set(row) - set(GAIT)
    if unknown:
        raise ValueError(f"gaitlib: {name}: unknown numbers {sorted(unknown)}")
    g = {**GAIT, **row}
    body = figure(rig)
    size = body.scale
    for key in ("width", "clear", "drop", "bob", "bob2", "sway", "surge", "shift"):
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
    forward = np.cos(heading)
    lean_x, lean_z = np.cos(heading), -np.sin(heading)

    def tipped(degrees):
        return mul(qz(lean_z * degrees * one), qx(lean_x * degrees * one))

    # hips
    pelvis = np.tile(body.pelvis / body.unit, (keys, 1))
    pelvis[:, 1] += -g["drop"] + g["bob"] * _wave(phase, middle, 2) + g["bob2"] * _wave(phase, middle, 4)
    pelvis += (g["sway"] * _wave(phase, middle + .02))[:, None] * across
    pelvis += (g["surge"] * np.sin(4 * np.pi * (phase - middle)))[:, None] * travel
    yaw = -g["yaw"] * forward * _wave(phase, g["yaw_phase"])
    roll = g["list"] * _wave(phase, g["list_phase"])
    tilt = g["tilt"] + g["tilt_swing"] * _wave(phase, middle, 2)
    hips = mul(tipped(tilt), qy(yaw), qz(roll))

    # feet: where each ankle goes
    ankles, turns, pitches, toes = {}, {}, {}, {}
    for (side, sign), offset in zip(SIDES, (0., .5)):
        leg = body.legs[side]
        own = (phase - offset) % 1
        out = g["toe_out"] * sign
        heel = leg.sole[0][1] / body.unit
        joint = leg.toe / body.unit
        aside = sign * g["width"] * across
        hip_side = np.array([body.legs["l"].hip[0] / body.unit, 0, 0])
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
        hips_at = body.pelvis / body.unit + leg.hip / body.unit - (0, g["drop"], 0)
        thigh, shin = np.linalg.norm(leg.thigh) / body.unit, np.linalg.norm(leg.shin) / body.unit
        points = []
        for share, forward_angle, knee, _ in g["swing"]:
            a, b = np.radians(forward_angle), np.radians(forward_angle - knee)
            along = hips_at @ travel + thigh * np.sin(a) + shin * np.sin(b)
            high = hips_at[1] - thigh * np.cos(a) - shin * np.cos(b)
            sideways = (last[1] * share + first[1] * (1 - share)) @ across
            points.append(travel * along + across * sideways + (0, high, 0))
        shares = [0] + [s[0] for s in g["swing"]] + [1]
        place[swings] = spline(shares, np.stack([first[1]] + points + [last[1]]), u,
                               (first[1] - first[0]) / e * swung, (last[1] - last[0]) / e * swung)
        angle[swings] = spline(shares, [[first_pitch[1]]] + [[s[3]] for s in g["swing"]] + [[last_pitch[1]]], u,
                               (first_pitch[1] - first_pitch[0]) / e * swung,
                               (last_pitch[1] - last_pitch[0]) / e * swung)[:, 0]
        # just off the ground and just above it the foot stays over its footprint, or it would skid there
        for phases, weight in ((own[swings], 1 - smooth(u / .35)), (own[swings] - 1, smooth((u - .5) / .45))):
            over = ankle(phases, angle[swings])
            over[:, 1] = place[swings, 1]
            place[swings] += weight[:, None] * (over - place[swings])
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
        ankles[side], turns[side], pitches[side], toes[side] = place, turn, angle, toe

    pelvis = _hips_height(body, pelvis, hips, ankles)
    rotations = {"pelvis": hips}
    for side, sign in SIDES:
        out = g["toe_out"] * sign
        pole = rotate(qy((out * .6 + sign * g["knee_out"]) * one), np.array([0, .25, 1.]))
        leg = _leg(body, body.legs[side], pelvis, hips, ankles[side], turns[side], pole)
        rotations.update(zip((f"thigh-{side}", f"shin-{side}", f"foot-{side}"), leg))
        rotations[f"toe-{side}"] = qx(toes[side])

    # spine: the chest is set against the figure and lags behind the hips
    def chest_turn(lag):
        return g["chest_yaw"] * forward * _wave(phase, g["yaw_phase"] + lag)

    crunch = g["crunch"] * _wave(phase, middle + g["crunch_phase"], 2)
    low = mul(tipped(g["tilt"] * .5 + g["lean"] * .5 + .4 * crunch),
              qy(yaw * .35 + .40 * chest_turn(g["chest_lag"] * .5)),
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
            "contacts": {"left": [[0, stance]], "right": [[.5, round(.5 + d, 6)]]}}
    return _clip(name, seconds, body, rotations, pelvis, meta)


# keyed clips -----------------------------------------------------------------------------------------

# hips: px (left +), dr (drop below rest), pz metres, py pp pr degrees; chest cy cp cr and head hy hp hr, against the
# figure; per side: af arm forward, ao out, at twist inward, el elbow, wr wrist, cu collarbone up, cf forward; foot fx
# fz (the ankle of the flat foot, metres) and fy toe out
BODY = ("px", "dr", "pz", "py", "pp", "pr", "cy", "cp", "cr", "hy", "hp", "hr")
LIMB = ("af", "ao", "at", "el", "wr", "cu", "cf", "fx", "fz", "fy")
CHANNELS = BODY + tuple(name + side for side, _ in SIDES for name in LIMB)
# how far each channel trails its keys, seconds: breath and weight run from the hips out to the hands
LAG = {"cy": .02, "cp": .02, "cr": .02, "hy": .045, "hp": .05, "hr": .05}
LAG.update({name + side: lag for side, _ in SIDES
            for name, lag in (("cu", .02), ("cf", .02), ("af", .035), ("ao", .035), ("at", .035), ("el", .06),
                              ("wr", .09))})


def keyed(name, poses, rig, keys):
    """A closed loop through keyed poses of body channels as ClipData. `poses` is a list of (seconds, {channel:
    value}); a channel keeps its value until a pose names it again, and the first pose names all it uses. The last pose
    is at the end of the loop and equals the first."""
    body = figure(rig)
    current = {}
    times, rows = [], []
    for at, pose in poses:
        unknown = set(pose) - set(CHANNELS)
        if unknown:
            raise ValueError(f"gaitlib: {name}: unknown channels {sorted(unknown)}")
        current.update(pose)
        times.append(at)
        rows.append([float(current.get(channel, 0.)) for channel in CHANNELS])
    seconds = times[-1]
    rows = np.array(rows)
    t = np.linspace(0, seconds, keys)
    values = {}
    for i, channel in enumerate(CHANNELS):
        at = (t - LAG.get(channel, 0.) * 1.6) % seconds
        values[channel] = (np.full(keys, rows[0, i]) if np.ptp(rows[:, i]) < 1e-9
                           else spline(times, rows[:, i], at, periodic=True)[:, 0])
    c = values
    one = np.ones(keys)

    pelvis = np.stack([c["px"], body.pelvis[1] / body.unit - c["dr"], c["pz"]], 1)
    hips = mul(qy(c["py"]), qx(c["pp"]), qz(c["pr"]))
    chest = mul(qy(c["cy"]), qx(c["cp"]), qz(c["cr"]))
    low = slerp(hips, chest, .45)
    head = mul(qy(c["hy"]), qx(c["hp"]), qz(c["hr"]))
    neck = slerp(chest, head, .5)
    rotations = {"pelvis": hips, "spine1": mul(inverse(hips), low), "spine2": mul(inverse(low), chest),
                 "neck": mul(inverse(chest), neck), "head": mul(inverse(neck), head)}

    ankles, feet = {}, {}
    for side, sign in SIDES:
        ankles[side] = np.stack([c["fx" + side], np.full(keys, -body.legs[side].sole[0][1][1] / body.unit),
                                 c["fz" + side]], 1)
        feet[side] = qy(sign * c["fy" + side])
    pelvis = _hips_height(body, pelvis, hips, ankles)
    for side, sign in SIDES:
        pole = rotate(qy(sign * c["fy" + side] * .7 + c["py"] * .3), np.array([0, .2, 1.]))
        leg = _leg(body, body.legs[side], pelvis, hips, ankles[side], feet[side], pole)
        rotations.update(zip((f"thigh-{side}", f"shin-{side}", f"foot-{side}"), leg))
        rotations[f"toe-{side}"] = qx(0 * one)
        rotations[f"clavicle-{side}"] = mul(qy(-sign * c["cf" + side]), qz(sign * c["cu" + side]))
        arm = _arm(body.legs[side],
                   mul(qz(sign * c["ao" + side]), qx(-c["af" + side]), qy(-sign * c["at" + side])),
                   qx(-c["el" + side]), mul(qx(c["wr" + side]), qz(-sign * 3. * one)))
        rotations.update(zip((f"upperarm-{side}", f"forearm-{side}", f"hand-{side}"), arm))
    return _clip(name, seconds, body, rotations, pelvis, {"version": 1, "kind": "loop", "layer": "body"})
