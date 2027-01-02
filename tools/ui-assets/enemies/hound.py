"""The Grave Howler: a starved hound, its hide torn open over the ribs, embers inside. 22 joints, drawn 0.81 high.

Every function that shapes it takes `rig`, the joints, and those that lie on the hide take `trunk`, the body.
"""
import math

import numpy as np

from contracts import artkit as kit
from enemies import _atlas
from enemies._form import (Flesh, blade, chain, fbm, mix, noise, ring, sheet, smoothstep, solid, strands, tube,
                           vec)
from enemies._rig import unit
from enemies._skins import DEEP, FLESH, LINEN, LINEN2, OLD, bone, cloth, iron, leather, rim, shaft

AUTHORED = 1.5910965204238892          # height of the file at rest, the game takes the size from it
HEIGHT = 0.81                          # height it is drawn at
SPINE = ["root", "spine1", "spine2", "chest", "neck"]
TAIL = ["root", "tail1", "tail2", "tail3"]
JOINTS = (*SPINE, "head", "jaw", "tail1", "tail2", "tail3",
          *(f"{leg}-{part}" for leg in ("fl", "fr", "hl", "hr") for part in ("upper", "lower", "foot")))
LOOKS = dict(grave=("body",), chained=("body", "look-chained"), buried=("body", "look-buried"),
             horned=("body", "look-horned"))
HIDE, HIDE2, SKIN = vec(0.098, 0.082, 0.088), vec(0.03, 0.026, 0.031), vec(0.185, 0.14, 0.128)
EMBER = vec(1.0, 0.215, 0.035)
HOT = vec(1.0, 0.48, 0.12)
SKULL = vec(0, 0.715, 0.69)            # the middle of the brain case
# short slanted cracks beside the vertebrae, none like the other: side, z, x, length, width, tilt
SPLITS = ((1, -0.135, 0.026, 0.017, 0.0062, 0.5), (-1, -0.085, 0.03, 0.022, 0.007, 0.7),
          (1, -0.03, 0.034, 0.014, 0.0055, 0.2), (-1, 0.025, 0.027, 0.018, 0.0064, 0.9),
          (1, 0.075, 0.03, 0.023, 0.007, 0.6), (-1, 0.145, 0.033, 0.015, 0.0058, 0.3),
          (1, 0.205, 0.028, 0.018, 0.0064, 0.8), (-1, 0.275, 0.036, 0.02, 0.0066, 0.5),
          (1, 0.345, 0.04, 0.016, 0.006, 0.7))


def back_height(z):
    """The height of the back's line at `z`."""
    return np.interp(z, [-0.1, 0, 0.12, 0.24, 0.36, 0.47, 0.56, 0.64],
                     [0.575, 0.612, 0.655, 0.678, 0.69, 0.7, 0.722, 0.738])


def _spine_ends(rig):
    at = rig.at
    return {"root": at["spine1"], "spine1": at["spine2"], "spine2": at["chest"], "chest": at["neck"],
            "neck": at["head"]}


def _tail_ends(rig):
    at = rig.at
    return {"tail1": at["tail2"], "tail2": at["tail3"], "tail3": at["tail3"] + vec(0, -0.02, -0.14)}


def tear(points):
    """Below 0 where the hide is gone: one long ragged wound on each flank and two small ones."""
    q = np.abs(points[:, :1]) * vec(1, 0, 0) + points * vec(0, 1, 1)
    ragged = 0.02 * (fbm(q, 34, 8, 2) - 0.5) + 0.01 * (noise(q, 95, 9) - 0.5)
    d = Flesh.cone(q, vec(0.12, 0.598, 0.262), vec(0.12, 0.57, 0.415), 0.05, 0.06)
    for a, b, x, y in (((0.112, 0.56, 0.29), (0.094, 0.52, 0.205), 0.034, 0.016),
                       ((0.112, 0.625, 0.345), (0.1, 0.655, 0.3), 0.03, 0.012)):
        d = np.minimum(d, Flesh.cone(q, vec(*a), vec(*b), x, y))
    return d + ragged * smoothstep(0.06, 0.0, np.abs(d))


def _hair_flow(points):
    """The way the hair lies: back along the trunk, down the legs."""
    leg = smoothstep(0.47, 0.33, points[:, 1])
    d = np.stack([0 * leg, -0.3 - 1.0 * leg, -1 + 0.75 * leg], 1)
    return unit(d)


def _back_fire(position, normal):
    """The hide has split along the spine: 1 where the fire shows."""
    split = np.zeros(len(position))
    wobble = 0.01 * (fbm(position, 55, 51) - 0.5)
    for side, z, x, length, width, tilt in SPLITS:
        length = 1.15 * length
        d = unit(vec(side * tilt, 0, -1))
        q = position - vec(side * x, 0, z)
        along = q[:, 0] * d[0] + q[:, 2] * d[2]
        across = q[:, 0] * d[2] - q[:, 2] * d[0] + wobble
        narrow = 1.35 * width * np.sqrt(np.clip(1 - (along / length) ** 2, 0.0001, 1))
        split = np.maximum(split, smoothstep(1.0, 0.35, np.abs(across) / narrow) * (np.abs(along) < length))
    return split * smoothstep(0.15, 0.45, normal[:, 1])


def hide(trunk):
    """The paint of the hide: hair, bare skin, the wounds with their meat and the fire inside."""

    def paint(texel):
        position, normal = texel.position, texel.normal
        ridge = texel.ridge(0.007)
        d = _hair_flow(position)
        d = unit(d - normal * (d * normal).sum(1, keepdims=True))
        fine = strands(position, d, 210, 1, 0.03)
        coarse = strands(position, d, 95, 2, 0.05)
        patch = strands(position, d, 24, 3, 0.13) * 0.6 + 0.4 * fbm(position, 12, 23)
        bare = np.clip(smoothstep(0.52, 0.7, fbm(position, 20, 4)) * 0.55 + smoothstep(0.12, 0.5, ridge) * 0.8
                       + smoothstep(0.1, -0.8, normal[:, 1]) * 0.25, 0, 1)
        wisps = strands(position, d, 52, 21, 0.075)
        tuft = smoothstep(0.3, 0.72, wisps * 0.6 + coarse * 0.4)
        lit = HIDE * 1.75
        colour = mix(HIDE2, lit, tuft * (0.55 + 0.45 * smoothstep(-0.3, 0.6, normal[:, 1])))
        colour = colour * (0.55 + 0.9 * fine)[:, None]
        colour = mix(colour, HIDE2 * 0.6, smoothstep(0.52, 0.7, patch) * 0.35)
        sinew = strands(position, d, 130, 22, 0.1)
        colour = mix(colour, SKIN * (0.5 + 0.85 * sinew)[:, None], bare * 0.72)
        colour = mix(colour, HIDE2 * 0.35, smoothstep(-0.02, -0.34, ridge) * 0.85)
        wound = tear(position)
        under = -trunk.field(position, holes=False) if len(position) else 0 * wound
        inside = smoothstep(0.0015, 0.006, under) * smoothstep(0.004, 0.001, wound)
        edge = smoothstep(0.026, 0.003, wound + 0.014 * (wisps - 0.5)) * (1 - inside)
        lip = smoothstep(0.006, 0.001, wound) * (1 - inside)
        grain = np.broadcast_to(vec(0, 1, 0.2), position.shape)
        meat = FLESH * (0.3 + 1.2 * strands(position, grain, 120, 9, 0.04))[:, None]
        colour = mix(colour, FLESH * (0.7 + 0.8 * sinew)[:, None], edge * 0.8)
        colour = mix(colour, vec(0.2, 0.115, 0.085), lip * 0.7)
        colour = mix(colour, meat, inside)
        deep = smoothstep(0.008, 0.034, under)
        low = smoothstep(0.64, 0.53, position[:, 1])
        veins = np.abs(fbm(position, 42, 11, 2) - 0.5)
        fire = inside * np.clip(deep * (0.22 + 0.5 * low) + (0.25 + 0.75 * deep) * smoothstep(0.075, 0.01, veins), 0, 1)
        throat = (smoothstep(0.04, 0.012, np.abs(position[:, 0])) * smoothstep(0.0, -0.5, normal[:, 1])
                  * smoothstep(0.49, 0.52, position[:, 2]) * smoothstep(0.7, 0.63, position[:, 2])
                  * smoothstep(0.07, 0.015, veins) * 0.5)
        split = _back_fire(position, normal)
        colour = mix(colour, vec(0.03, 0.012, 0.01), smoothstep(0.0, 0.25, split) * 0.9)
        fire = np.maximum(fire, split * 0.9)
        glow = mix(EMBER, HOT, smoothstep(0.6, 1, fire)) * (fire * 0.85)[:, None] + EMBER * throat[:, None]
        return dict(c=colour, r=np.clip(0.62 + 0.24 * fine - 0.14 * bare - 0.2 * inside, 0, 1), glow=glow)

    return paint


def _front_leg(flesh, side, k):
    add = flesh.add
    x = 0.101 * k
    upper, lower, foot = f"f{side}-upper", f"f{side}-lower", f"f{side}-foot"
    # blade bone and its muscle
    add(upper, (x * 0.6, 0.668, 0.42), (x * 0.92, 0.53, 0.492), 0.026, 0.04, flat=0.62, blend=0.018)
    add(upper, (x * 0.72, 0.64, 0.375), (x * 0.96, 0.5, 0.455), 0.024, 0.036, flat=0.7, blend=0.014)
    # arm and triceps
    add(upper, (x, 0.5, 0.49), (x, 0.33, 0.466), 0.04, 0.024, blend=0.014)
    add(upper, (x * 1.06, 0.475, 0.452), (x * 1.02, 0.345, 0.444), 0.03, 0.013, blend=0.012)
    # elbow, forearm, wrist, dewclaw pad
    add(upper, (x, 0.318, 0.44), (x, 0.3, 0.425), 0.016, 0.01, blend=0.01)
    add(lower, (x, 0.31, 0.472), (x, 0.215, 0.497), 0.0265, 0.0185, blend=0.01)
    add(lower, (x, 0.215, 0.497), (x, 0.118, 0.52), 0.0185, 0.0145, blend=0.01)
    add(lower, (x, 0.125, 0.5), (x, 0.112, 0.498), 0.01, 0.009, blend=0.008)
    add(foot, (x, 0.104, 0.521), (x, 0.08, 0.545), 0.0185, 0.0215, blend=0.01)
    for i in range(4):
        a = i - 1.5
        knuckle = (x + a * 0.0165, 0.081 - 0.003 * abs(a), 0.572 - 0.004 * abs(a))
        add(foot, (x + a * 0.012, 0.079, 0.55), knuckle, 0.0105, 0.0115, blend=0.005)
        add(foot, knuckle, (x + a * 0.019, 0.067, 0.594 - 0.006 * abs(a)), 0.011, 0.0092, blend=0.004)


def _hind_leg(flesh, side, k):
    add = flesh.add
    x = 0.105 * k
    upper, lower, foot = f"h{side}-upper", f"h{side}-lower", f"h{side}-foot"
    # haunch, thigh, back of the thigh
    add(upper, (x * 0.5, 0.575, -0.05), (x * 0.92, 0.47, -0.03), 0.046, 0.06, flat=0.66, blend=0.022)
    add(upper, (x * 0.95, 0.48, 0.0), (x, 0.32, 0.016), 0.05, 0.026, blend=0.016)
    add(upper, (x * 0.96, 0.49, -0.062), (x * 1.0, 0.335, -0.04), 0.036, 0.016, blend=0.014)
    add(lower, (x, 0.303, 0.012), (x, 0.235, -0.052), 0.0285, 0.024, blend=0.01)
    add(lower, (x, 0.235, -0.052), (x, 0.17, -0.112), 0.022, 0.014, blend=0.01)
    add(lower, (x, 0.18, -0.126), (x, 0.164, -0.13), 0.012, 0.0105, blend=0.008)
    add(lower, (x, 0.163, -0.113), (x, 0.045, -0.055), 0.015, 0.014, blend=0.007)
    add(foot, (x, 0.036, -0.055), (x, 0.026, -0.012), 0.0165, 0.019, blend=0.009)
    for i in range(4):
        a = i - 1.5
        knuckle = (x + a * 0.0155, 0.0255 - 0.002 * abs(a), 0.01 - 0.003 * abs(a))
        add(foot, (x + a * 0.0115, 0.024, -0.01), knuckle, 0.01, 0.0108, blend=0.005)
        add(foot, knuckle, (x + a * 0.018, 0.0105, 0.031 - 0.005 * abs(a)), 0.0104, 0.0088, blend=0.004)


def _trunk_ribs(flesh):
    """Ribs under the hide."""
    for z in (0.225, 0.262, 0.3, 0.34, 0.38, 0.42, 0.455):
        for k in (1, -1):
            angles = np.radians([30, 65, 100, 135])
            x = np.interp(z, [0.2, 0.33, 0.46], [0.062, 0.078, 0.084])
            y = np.interp(z, [0.2, 0.33, 0.46], [0.07, 0.1, 0.108])
            arc = [vec(k * x * math.sin(t), 0.59 - 0.05 * (z - 0.2) + y * math.cos(t), z - 0.03 * t / np.pi)
                   for t in angles]
            for start, end in zip(arc, arc[1:]):
                flesh.add(["spine2", "chest"][z > 0.33], start, end, 0.0095, 0.0095, blend=0.008)


def _trunk_sleeves(flesh):
    flesh.sleeve(SPINE, [(0, 0.545, -0.1), (0, 0.575, 0.04), (0, 0.6, 0.18), (0, 0.575, 0.34), (0, 0.6, 0.47),
                         (0, 0.67, 0.6), (0, 0.7, 0.66)], (0, -1, 0))
    flesh.sleeve(["tail1", "tail2", "tail3"],
                 [(0, 0.562, -0.108), (0, 0.548, -0.233), (0, 0.512, -0.358), (0, 0.455, -0.505)], (0, -1, 0))
    for side, k in (("l", 1), ("r", -1)):
        x, y = 0.101 * k, 0.105 * k
        flesh.sleeve([f"f{side}-upper"], [(x * 0.8, 0.665, 0.41), (x * 0.95, 0.51, 0.475), (x, 0.33, 0.466)],
                     (-k, 0, 0))
        flesh.sleeve([f"f{side}-lower", f"f{side}-foot"],
                     [(x, 0.31, 0.47), (x, 0.215, 0.497), (x, 0.11, 0.52), (x, 0.075, 0.555), (x, 0.066, 0.595)],
                     (-k, -0.6, -0.6))
        flesh.sleeve([f"h{side}-upper"], [(y * 0.7, 0.585, -0.05), (y * 0.95, 0.47, -0.02), (y, 0.325, 0.01)],
                     (-k, 0, 0))
        flesh.sleeve([f"h{side}-lower", f"h{side}-foot"],
                     [(y, 0.303, 0.01), (y, 0.235, -0.052), (y, 0.163, -0.113), (y, 0.05, -0.06), (y, 0.02, -0.01),
                      (y, 0.012, 0.03)], (-k, -0.6, -0.6))


def body(rig):
    """The flesh of trunk, neck, legs and tail, and its form."""
    flesh = Flesh(rig, 0.035)
    add = flesh.add
    # pelvis, waist, barrel, keel, neck
    add("root", (0, 0.542, -0.06), (0, 0.548, 0.01), 0.06, 0.06)
    add("spine1", (0, 0.574, 0.02), (0, 0.622, 0.15), 0.056, 0.036, flat=0.85)
    add("spine2", (0, 0.622, 0.15), (0, 0.598, 0.29), 0.038, 0.08, flat=0.8)
    add("chest", (0, 0.582, 0.31), (0, 0.548, 0.455), 0.102, 0.112, flat=0.8)
    add("chest", (0, 0.47, 0.45), (0, 0.545, 0.525), 0.05, 0.066, flat=0.72)
    add("neck", (0, 0.612, 0.5), (0, 0.676, 0.605), 0.068, 0.05)
    add("neck", (0, 0.676, 0.605), (0, 0.702, 0.66), 0.049, 0.046)
    for z in np.linspace(-0.05, 0.55, 13):              # knobs of the spine
        joint = ("neck" if z > 0.5 else "chest" if z > 0.38 else "spine2" if z > 0.22
                 else "spine1" if z > 0.07 else "root")
        add(joint, (0, back_height(z) - 0.02, z - 0.008), (0, back_height(z) - 0.016, z + 0.008), 0.015, 0.015,
            blend=0.014)
    for side, k in (("l", 1), ("r", -1)):
        _front_leg(flesh, side, k)
        _hind_leg(flesh, side, k)
    add("root", (0, 0.548, -0.08), (0, 0.562, -0.108), 0.038, 0.026)
    add("tail1", (0, 0.562, -0.108), (0, 0.548, -0.233), 0.025, 0.0165)
    add("tail2", (0, 0.548, -0.233), (0, 0.512, -0.358), 0.0165, 0.011)
    add("tail3", (0, 0.512, -0.358), (0, 0.455, -0.505), 0.011, 0.0045)
    for k in (1, -1):                                   # the starved flank
        flesh.cut((0.078 * k, 0.575, 0.115), (0.08 * k, 0.56, 0.19), 0.036, 0.03, 0.03)
    _trunk_ribs(flesh)
    _trunk_sleeves(flesh)
    flesh.holes.append(tear)
    form = flesh.mesh(0.0072, 2500, hide(flesh), 0.03,
                      keep=lambda p: 1 + 1.5 * ((p[:, 1] < 0.11) | (p[:, 2] > 0.6)))
    return flesh, form


def onto(trunk, points, out):
    """Places moved to the distance `out` from the unhurt body."""
    points = np.array(points, float)

    def whole(p):
        return trunk.field(p, holes=False)

    for _ in range(4):
        outward = kit.gradient(whole, points, 0.0015)
        points = points - outward * (whole(points) - out)[:, None] * 0.9
    return points


def claws(rig):
    """Four claws on each foot."""
    forms = []

    def paint(texel):
        return dict(c=mix(OLD * 0.55, OLD * 0.22, smoothstep(0.1, 0.9, texel.u)), r=0.38)

    for side, k in (("l", 1), ("r", -1)):
        for n, x, y, z in (("f", 0.101, 0.066, 0.598), ("h", 0.105, 0.0115, 0.034)):
            for i in range(4):
                a = i - 1.5
                root = z - 0.0055 * abs(a)
                shape = blade((k * x + a * 0.0185, y + 0.002, root - 0.004), (a * 0.1, 0.1 if n == "f" else -0.02, 1),
                              (1, 0, 0), 0.024 if n == "f" else 0.026, 0.0125, 1.15, (0, -0.006, 0), 3, 4,
                              ((0, 1.0), (0.4, 0.8)))
                forms.append(solid(rig, shape, f"{n}{side}-foot", paint, "claw"))
    return forms


def _skull_paint(trunk):
    under_the_hide = hide(trunk)

    def paint(texel):
        painted = bone(40, grain=(0, -0.3, 1))(texel)
        q = texel.position - SKULL
        q = q * np.sign(q[:, :1] + 1e-09) * vec(1, 0, 0) + q * vec(0, 1, 1)
        socket = np.linalg.norm((q - vec(0.031, 0.006, 0.046)) * vec(1, 1, 0.8), axis=1)
        pit = smoothstep(0.021, 0.012, socket)
        painted["c"] = mix(painted["c"], DEEP, pit)
        suture = (smoothstep(0.0028, 0.0008, np.abs(q[:, 0] - 0.0012 * np.sin(q[:, 2] * 700)))
                  * (q[:, 1] > -0.02) * smoothstep(0.2, 0.17, q[:, 2]))
        painted["c"] = mix(painted["c"], OLD * 0.35, suture * 0.8)
        covered = smoothstep(0.006, -0.016,
                             q[:, 2] + 0.45 * q[:, 1] + 0.01 * (fbm(texel.position, 60, 44) - 0.5))
        fur = under_the_hide(texel)
        raw = smoothstep(0.0, 0.5, covered) * smoothstep(1.0, 0.5, covered)
        painted["c"] = mix(painted["c"], mix(fur["c"], FLESH * 0.8, raw), covered)
        painted["r"] = painted["r"] * (1 - covered) + fur["r"] * covered
        painted["glow"] = EMBER * (pit * 0.3)[:, None]
        return painted

    return paint


def _skull_flesh(rig):
    flesh = Flesh(rig, 0.016)

    def add(start, end, start_radius, end_radius, **shape):
        flesh.add("head", SKULL + vec(*start), SKULL + vec(*end), start_radius, end_radius, **shape)

    def cut(start, end, start_radius, end_radius, blend):
        flesh.cut(SKULL + vec(*start), SKULL + vec(*end), start_radius, end_radius, blend)

    # brain case, its crest, nose bone
    add((0, 0.006, -0.022), (0, 0.006, 0.018), 0.046, 0.042, flat=0.92)
    add((0, 0.03, -0.03), (0, 0.034, 0.012), 0.012, 0.01, blend=0.012)
    add((0, 0.01, 0.026), (0, -0.022, 0.112), 0.034, 0.0205, flat=0.88)
    add((0, -0.022, 0.112), (0, -0.04, 0.196), 0.021, 0.0165, flat=0.95)
    add((0, -0.036, 0.19), (0, -0.044, 0.212), 0.0155, 0.012)
    for k in (1, -1):                                   # brow, cheek arch, tooth row
        add((0.02 * k, 0.03, 0.03), (0.036 * k, 0.024, 0.05), 0.0115, 0.0095, blend=0.008)
        add((0.036 * k, 0.024, 0.05), (0.04 * k, 0.006, 0.07), 0.0085, 0.007, blend=0.007)
        add((0.044 * k, -0.018, -0.01), (0.043 * k, -0.018, 0.035), 0.01, 0.009, blend=0.008)
        add((0.043 * k, -0.018, 0.035), (0.026 * k, -0.024, 0.082), 0.01, 0.011, blend=0.009)
        add((0.016 * k, -0.036, 0.09), (0.011 * k, -0.052, 0.19), 0.011, 0.0098, blend=0.008)
        # eye, temple, nostril, hollow of the cheek
        cut((0.056 * k, 0.008, 0.047), (0.02 * k, 0.002, 0.044), 0.0185, 0.0095, 0.005)
        cut((0.06 * k, 0.006, 0.004), (0.04 * k, 0.004, 0.008), 0.0175, 0.01, 0.01)
        cut((0.013 * k, -0.022, 0.214), (0.007 * k, -0.032, 0.186), 0.0085, 0.0045, 0.004)
        cut((0.034 * k, -0.012, 0.098), (0.026 * k, -0.018, 0.15), 0.0085, 0.006, 0.01)
    flesh.sleeve(["head"], [SKULL + vec(0, 0.006, -0.055), SKULL + vec(0, 0.004, 0.03),
                            SKULL + vec(0, -0.02, 0.11), SKULL + vec(0, -0.04, 0.215)], (0, -1, 0))
    return flesh


def _brow_flame(texel):
    fade = (1.0 - 0.75 * smoothstep(0.5, 1, texel.u))[:, None]
    glow = mix(vec(1.0, 0.62, 0.22), EMBER, smoothstep(0.05, 0.55, texel.u)) * fade
    return dict(c=DEEP, r=0.6, glow=glow)


def _ear(texel):
    torn = np.abs(texel.v - 0.5) * 2 * smoothstep(0.95, 0.5, texel.u)
    colour = mix(HIDE * 0.8, FLESH * 0.9, smoothstep(0.25, 0.5, torn) * 0.6)
    grain = np.broadcast_to(unit(vec(0.5, 0.4, -1)), texel.position.shape)
    hairs = (0.6 + 0.7 * strands(texel.position, grain, 200, 50, 0.03))[:, None]
    return dict(c=colour * hairs, r=0.8, ao=0.6 + 0.4 * smoothstep(0, 0.3, texel.u))


def head(rig, trunk):
    """Skull, the ember over the brow, ears and upper teeth."""
    flesh = _skull_flesh(rig)
    forms = [dict(flesh.mesh(0.0046, 1000, _skull_paint(trunk)), size=1.5)]
    for k in (1, -1):
        brow = ((vec(0.034 * k, 0.01, 0.052), (0.0075, 0.006)), (vec(0.039 * k, 0.026, 0.046), (0.01, 0.006)),
                (vec(0.036 * k, 0.039, 0.018), (0.0085, 0.006)), (vec(0.036 * k, 0.046, -0.014), (0.005, 0.004)),
                (vec(0.042 * k, 0.05, -0.046), (0.001, 0.001)))
        shape = tube([(*SKULL + vec(*p), *r) for p, r in brow], 7, 6, up=(0, 1, 0.4), point=True)
        # the ember runs over the brow: what the camera sees from above
        forms.append(solid(rig, shape, "head", _brow_flame, "flame"))
        shape = blade(SKULL + vec(0.036 * k, 0.026, -0.03), (0.55 * k, 0.42, -1), (0.5, -0.2, 0.8 * k), 0.112,
                      0.052, 0.2, (0.012 * k, -0.014, 0), 6, 6, ((0, 0.55), (0.25, 1.0), (0.6, 0.72), (0.85, 0.28)))
        forms.append(solid(rig, shape, "head", _ear, "ear"))
        for z, length, width in ((0.2, 0.043, 0.0135), (0.182, 0.016, 0.009), (0.164, 0.02, 0.01),
                                 (0.145, 0.016, 0.01), (0.124, 0.02, 0.012), (0.102, 0.016, 0.012)):
            x = np.interp(z, [0.09, 0.2], [0.0195, 0.0115])
            fang = length > 0.03
            shape = blade(SKULL + vec(x * k, -0.04 - 0.11 * (z - 0.09), z), (0.05 * k, -1, 0.05), (0, 0, 1), length,
                          width, 0.8, (0, 0, -0.006 if fang else 0), 4 if fang else 3, 4 if fang else 3,
                          ((0, 1.0), (0.35, 0.9)))
            forms.append(solid(rig, shape, "head", shaft(60, 0.0), "fang" if fang else "tooth"))
    return forms


def _jaw_place(x, y, z):
    return vec(x, 0.66 + y, 0.703 + z)


def _jaw_paint(texel):
    painted = bone(70, grain=(0, -0.4, 1))(texel)
    p = texel.position - vec(0, 0.66, 0.703)
    inner = (smoothstep(0.022, 0.012, np.abs(p[:, 0]) + 0.05 * p[:, 2])
             * smoothstep(0.0, 0.5, texel.normal[:, 1]))
    raw = smoothstep(0.1, 0.9, inner)
    covered = smoothstep(0.012, -0.01, p[:, 2] + 0.012 * (fbm(texel.position, 60, 71) - 0.5))
    painted["c"] = mix(mix(painted["c"], FLESH, raw), HIDE * 0.7, covered)
    painted["glow"] = EMBER * (raw * smoothstep(0.13, 0.0, p[:, 2]) * 0.75)[:, None]
    painted["r"] = painted["r"] * (1 - raw) + 0.35 * raw
    return painted


def jaw(rig):
    """The lower jaw with its teeth."""
    q = _jaw_place
    flesh = Flesh(rig, 0.01)
    for k in (1, -1):
        flesh.add("jaw", q(0.036 * k, 0.022, -0.018), q(0.033 * k, -0.014, 0.006), 0.0085, 0.012)
        flesh.add("jaw", q(0.033 * k, -0.014, 0.006), q(0.022 * k, -0.04, 0.07), 0.0125, 0.0115)
        flesh.add("jaw", q(0.022 * k, -0.04, 0.07), q(0.01 * k, -0.07, 0.16), 0.0112, 0.01)
    flesh.add("jaw", q(-0.007, -0.071, 0.164), q(0.007, -0.071, 0.164), 0.0125, 0.0125)
    flesh.add("jaw", q(0, -0.03, 0.02), q(0, -0.064, 0.14), 0.0135, 0.0075, flat=1.5)
    flesh.sleeve(["jaw"], [q(0, 0.0, -0.02), q(0, -0.035, 0.06), q(0, -0.07, 0.175)], (0, -1, 0))
    forms = [dict(flesh.mesh(0.0046, 360, _jaw_paint), size=1.4)]
    for k in (1, -1):
        for t, length, width in ((0.97, 0.04, 0.012), (0.82, 0.014, 0.009), (0.68, 0.018, 0.01),
                                 (0.54, 0.015, 0.01), (0.4, 0.018, 0.011)):
            base = q(np.interp(t, [0, 0.4, 1], [0.033, 0.024, 0.0105]) * k,
                     np.interp(t, [0, 0.4, 1], [-0.005, -0.03, -0.061]),
                     np.interp(t, [0, 0.4, 1], [0.006, 0.07, 0.166]))
            fang = length > 0.03
            shape = blade(base, (0.02 * k, 1, 0.04), (0, 0, 1), length, width, 0.8,
                          (0, 0, -0.005 if fang else 0), 4 if fang else 3, 4 if fang else 3, ((0, 1.0), (0.35, 0.9)))
            forms.append(solid(rig, shape, "jaw", shaft(60, 0.0), "fang" if fang else "tooth"))
    return forms


def ribs(rig, trunk):
    """Bare ribs over the wound; both ends dive under the hide."""
    forms = []
    for i, z in enumerate((0.232, 0.272, 0.312, 0.352, 0.39, 0.424)):
        rx = np.interp(z, [0.23, 0.33, 0.46], [0.07, 0.084, 0.087])
        ry = np.interp(z, [0.23, 0.33, 0.46], [0.08, 0.11, 0.118])
        middle_height = 0.588 - 0.05 * (z - 0.2)
        angles = np.radians([26, 50, 76, 102, 128, 152])
        bulge = np.sin((angles - angles[0]) / (angles[-1] - angles[0]) * np.pi)
        for k in (1, -1):
            stop = 4 if (i, k) in ((1, 1), (4, -1)) else 6
            arc = [(k * rx * math.sin(t), middle_height + ry * math.cos(t), z - 0.04 * (t / np.pi) + 0.014)
                   for t in angles]
            line = onto(trunk, arc, -0.016 + 0.0215 * bulge ** 0.6)[:stop]
            radius = (0.0086 + 0.003 * bulge) * (1 - 0.06 * abs(i - 2))
            shape = tube([(*p, x, x * 0.78) for p, x in zip(line, radius)], 8, 5, up=(k, 0, 0), point=stop < 6)
            forms.append(solid(rig, shape, ["spine2", "chest"], shaft(80 + i, 0.25, 0.2), "rib%d" % (i % 3),
                               ends=_spine_ends(rig)))
    return forms


def crest(rig):
    """Broken spines along the back: the tall saw edge is the outline of the howler."""
    forms = []
    for i, z in enumerate(np.linspace(-0.08, 0.596, 15)):
        height = (0.05 + 0.074 * math.exp(-((z - 0.4) / 0.16) ** 2)) * (1, 0.62, 1.1, 0.8)[i % 4]
        shape = blade((0.004 * (-1) ** i, back_height(z) - 0.024, z), (0.06 * (-1) ** i, 1, -0.72), (0, 0.6, 1),
                      height + 0.022, 0.036, 0.62, (0, 0.004, -0.046), 5, 5, ((0, 1.0), (0.22, 0.92), (0.6, 0.52)))
        forms.append(solid(rig, shape, SPINE, shaft(90, 0.3, 0.5), "spine%d" % (i % 3), ends=_spine_ends(rig)))
    for i in range(6):
        t = i / 5
        z = -0.125 - 0.31 * t
        y = np.interp(z, [-0.44, -0.358, -0.233, -0.108], [0.487, 0.512, 0.548, 0.566])
        shape = blade((0, y + 0.004, z), (0, 0.9, -1), (0, 1, 0.6), 0.042 - 0.02 * t, 0.019, 0.7, (0, 0, -0.006), 4, 4)
        forms.append(solid(rig, shape, TAIL, shaft(90, 0.3, 0.5), "spine1", ends=_tail_ends(rig)))
    return forms


def _hair_paint(texel):
    grain = noise(np.stack([texel.v * 9, texel.u * 1.5, 0 * texel.u], 1), 1.0, 12)
    colour = mix(HIDE2 * 0.9, vec(0.15, 0.13, 0.13), smoothstep(0.25, 1.0, texel.u)) * (0.55 + 0.9 * grain)[:, None]
    return dict(c=colour, r=0.84, ao=0.45 + 0.55 * smoothstep(0, 0.5, texel.u))


def hair(rig):
    """Ragged hair: a collar at neck and withers, strips at belly, elbows, hocks and tail."""
    forms = []
    random = np.random.default_rng(3)
    spine_ends, tail_ends = _spine_ends(rig), _tail_ends(rig)

    def lock(base, direction, side, length, width, joint, normal, ends=None, thick=0.3):
        shape = blade(base, direction, side, length, width, thick, (0, -0.1 * length, 0), 4, 3, ((0, 0.8), (0.35, 1.0)))
        forms.append(solid(rig, shape, joint, _hair_paint, "hair", ends=ends, soften=(unit(vec(*normal)), 0.55)))

    for z, y, radius, count, length in ((0.606, 0.668, 0.046, 8, 0.085), (0.566, 0.64, 0.058, 9, 0.105),
                                        (0.52, 0.612, 0.07, 9, 0.115)):
        for i in range(count):
            a = math.radians(-128 + 256 * (i + 0.5) / count) + random.uniform(-0.1, 0.1)
            s, c = math.sin(a), math.cos(a)
            if abs(a) < 0.3:
                continue
            lock((radius * 0.9 * s, y + radius * 0.95 * c, z), (0.45 * s, 0.3 * c - 0.42, -1), (c, -s, 0),
                 length * random.uniform(0.75, 1.25), 0.046, ["chest", "neck"], (s, c, 0), spine_ends)
    for i, z in enumerate((0.055, 0.1, 0.145, 0.19, 0.235)):
        lock((0.012 * (-1) ** i, 0.59 - 0.17 * max(0, z - 0.15), z + 0.02), (0.25 * (-1) ** i, -0.62, -1),
             (1, 0, 0.2), 0.085, 0.046, ["spine1", "spine2"], (0, -1, 0), spine_ends, 0.2)
    for side, k in (("l", 1), ("r", -1)):
        elbow = ((0.455, 0.428, 0.085), (0.405, 0.428, 0.085), (0.355, 0.432, 0.075), (0.315, 0.428, 0.06))
        for i, (y, z, length) in enumerate(elbow):
            lock((0.1 * k + 0.01 * (-1) ** i, y, z), (0.1 * k, -1, -0.42), (0.5, 0.3, 1), length, 0.04,
                 f"f{side}-upper", (k * 0.5, 0, -0.8))
        hock = ((0.47, -0.088, 0.09), (0.415, -0.08, 0.09), (0.36, -0.062, 0.08), (0.3, -0.04, 0.075))
        for i, (y, z, length) in enumerate(hock):
            lock((0.104 * k + 0.01 * (-1) ** i, y, z), (0.08 * k, -1, -0.45), (0.5, 0.3, 1), length, 0.042,
                 f"h{side}-upper" if i < 3 else f"h{side}-lower", (k * 0.5, 0, -0.8))
        for i, (y, z) in enumerate(((0.255, 0.47), (0.215, 0.482))):
            lock((0.101 * k, y, z), (0.05 * k, -1, -0.25), (0.5, 0.2, 1), 0.058, 0.026, f"f{side}-lower", (0, 0, -1))
    for i in range(7):
        z = -0.255 - 0.034 * i
        y = np.interp(z, [-0.505, -0.358, -0.233], [0.455, 0.512, 0.548])
        lock((0.004 * (-1) ** i, y - 0.004, z), (0.18 * (-1) ** i, -0.62, -1), (0, 1, -0.6), 0.08, 0.03, TAIL,
             (0, -1, 0), tail_ends, 0.3)
    return forms


def _collar(rig, iron_paint, edge):
    centre, axis = vec(0, 0.668, 0.59), unit(vec(0, 0.5, 1))
    x = vec(1, 0, 0)
    y = np.cross(axis, x)
    forms = [ring(rig, centre, axis, 0.071, 0.022, 0.0075, "neck", iron_paint, sides=20)]
    forms += [ring(rig, centre + axis * 0.022 * e, axis, 0.074, 0.0055, 0.0075, "neck", edge, "hoop", sides=20)
              for e in (-1, 1)]
    for i in range(9):
        a = 2 * np.pi * (i + 0.5) / 9
        d = x * math.cos(a) + y * math.sin(a)
        spike = [(*centre + d * 0.068, 0.0155), (*centre + d * 0.084, 0.0115), (*centre + d * 0.106, 0.006),
                 (*centre + d * 0.132, 0.001)]
        forms.append(solid(rig, tube(spike, 5, 5, up=axis, point=True), "neck", edge, "spike"))
    return forms


def _broken_chains(rig, iron_paint):
    def left_share(t):
        return {"neck": 1 - 0.8 * t, "chest": 0.8 * t} if t < 0.99 else "chest"

    def right_share(t):
        return {"neck": 1 - t, "chest": t} if 0 < t < 1 else "neck" if t == 0 else "chest"

    forms = chain(rig, [(0.052, 0.625, 0.59), (0.085, 0.535, 0.58), (0.094, 0.45, 0.556), (0.08, 0.365, 0.54)],
                  left_share, 9, 0.027, iron_paint)
    forms += chain(rig, [(-0.055, 0.64, 0.575), (-0.116, 0.6, 0.52), (-0.114, 0.515, 0.44), (-0.106, 0.44, 0.375)],
                   right_share, 9, 0.027, iron_paint)
    return forms


def chained(rig, trunk):
    """Spiked iron collar, torn chains, a strapped muzzle, a shackle: it broke loose."""
    iron_paint, edge, straps = iron(100, much=0.55), rim(101), leather(vec(0.11, 0.066, 0.044), 102)
    forms = _collar(rig, iron_paint, edge)
    forms += _broken_chains(rig, iron_paint)
    muzzle = SKULL + vec(0, -0.021, 0.096)
    forms.append(ring(rig, muzzle, (0, -0.24, 1), 0.029, 0.0075, 0.0035, "head", straps, sides=16))
    forms.append(ring(rig, muzzle, (0, -0.24, 1), 0.0308, 0.003, 0.0032, "head", edge, "hoop", sides=16))
    for k in (1, -1):
        strap = onto(trunk, [(k * 0.05, 0.695, 0.335), (k * 0.1, 0.655, 0.35), (k * 0.118, 0.6, 0.36),
                             (k * 0.112, 0.545, 0.375), (k * 0.07, 0.475, 0.395), (k * 0.012, 0.44, 0.405)], 0.007)
        shape = tube([(*p, 0.0125, 0.0045) for p in strap], 10, 4, up=unit(strap - vec(0, 0.58, 0.37))[0])
        forms.append(solid(rig, shape, "chest", straps, "strap"))
    for side, k in (("l", 1), ("r", -1)):
        forms.append(ring(rig, (0.101 * k, 0.165, 0.508), (0, -1, 0.25), 0.027, 0.016, 0.0055, f"f{side}-lower",
                          iron_paint, "cuff", sides=12))
        forms.append(ring(rig, (0.101 * k, 0.181, 0.504), (0, -1, 0.25), 0.0285, 0.004, 0.0055, f"f{side}-lower",
                          edge, "hoop", sides=12))
    return forms + chain(rig, [(0.101, 0.15, 0.54), (0.118, 0.118, 0.572), (0.136, 0.101, 0.578),
                               (0.158, 0.098, 0.562)], "fl-lower", 4, 0.022, iron_paint)


def _lying_sheet(rows, cols, points):
    """The points of a grid as the function a sheet asks for."""
    table = {(round(u, 6), round(v, 6)): points[i, j]
             for i, u in enumerate(np.linspace(0, 1, rows)) for j, v in enumerate(np.linspace(0, 1, cols))}
    return sheet(lambda u, v: table[round(u, 6), round(v, 6)], rows, cols, 0.006 if rows == 9 else 0.01)


def _shroud(rig, trunk, z0, z1, side, drop, seed, paint):
    """One side of the torn linen over the back."""
    random = np.random.default_rng(seed)
    lengths = 1 - 0.42 * random.uniform(0, 1, 9) * np.where(np.arange(9) % 2, 1, 0.3)
    down, across = np.meshgrid(np.linspace(0, 1, 9), np.linspace(0, 1, 9), indexing="ij")
    z = z0 + (z1 - z0) * across
    q = down * np.interp(across, np.linspace(0, 1, 9), lengths)
    a = np.minimum(q * 2.3, 1.7)
    rx = np.interp(z, [-0.05, 0.1, 0.2, 0.33, 0.5], [0.085, 0.066, 0.064, 0.094, 0.1]) + 0.02
    points = np.stack([side * rx * np.sin(a), back_height(z) + 0.012 - (1 - np.cos(a)) * 0.105, z], 2)
    lies = a < 1.45
    on_body = onto(trunk, points.reshape(-1, 3), 0.011).reshape(points.shape)
    points = np.where(lies[..., None], on_body, points)
    hanging = np.maximum(0, q - 0.63)
    points[..., 1] -= hanging * drop
    points[..., 0] += side * (0.01 * np.sin(across * 9 + seed) * q + hanging * 0.05)
    points[..., 2] -= 0.05 * q * q
    shape = _lying_sheet(9, 9, points)
    return solid(rig, shape, SPINE[:4], paint, ends=_spine_ends(rig))


def buried(rig, trunk):
    """Grave linen: a torn shroud over the back, bands round neck and legs, ends that trail."""

    def wrap(seed):
        return cloth(LINEN * 0.62, LINEN2 * 0.65, seed, 300, 0.75, (0.45, 1.0))

    band = wrap(110)
    spine_ends, tail_ends = _spine_ends(rig), _tail_ends(rig)
    forms = [_shroud(rig, trunk, -0.02, 0.22, 1, 0.62, 2, wrap(2)),
             _shroud(rig, trunk, 0.03, 0.36, -1, 0.54, 5, wrap(5))]
    for i, (z, radius) in enumerate(((0.545, 0.082), (0.572, 0.076), (0.6, 0.07))):
        forms.append(ring(rig, (0, 0.632 + (z - 0.545) * 0.72, z), (0.1 * (-1) ** i, 0.62 + 0.2 * (z - 0.57) * 10, 1),
                          radius, 0.017, 0.0045, "neck", band, "band", sides=16))
    for z, x, length in ((0.56, 0.045, 0.26), (0.57, -0.03, 0.2)):
        shape = blade((x, 0.6, z), (0.15 * np.sign(x), -1, -0.1), (1, 0, 0.4), length, 0.046, 0.12, (0, 0, -0.07), 7,
                      4, ((0, 0.9), (0.6, 1.0), (0.85, 0.7)))
        forms.append(solid(rig, shape, ["neck", "chest"], band, "strip", ends=spine_ends))
    for leg in ("fl", "hr"):
        foot, lower = rig.at[leg + "-foot"], rig.at[leg + "-lower"]
        for n, t in enumerate((0.22, 0.37, 0.52)):
            p = foot + (lower - foot) * t + vec(0, 0, 0 if leg == "fl" else -0.045 * math.sin(t * 2.2))
            forms.append(ring(rig, p, lower - foot + vec(0.03 * (-1) ** n, 0, 0), 0.0245 + 0.006 * t, 0.015, 0.004,
                              leg + "-lower", band, "bandage", sides=10))
    shape = blade((0, 0.548, -0.235), (0.1, -1, -0.55), (1, 0, 0), 0.24, 0.05, 0.12, (0.03, 0, -0.05), 7, 4,
                  ((0, 0.9), (0.6, 1.0), (0.85, 0.7)))
    forms.append(solid(rig, shape, ["tail1", "tail2"], band, "strip", ends=tail_ends))
    return forms


def _shoulder_plate(seed):
    surface = bone(seed, 0.8)

    def paint(texel):
        painted = surface(texel)
        across = texel.v % 0.5
        edge = np.minimum(np.minimum(across, 0.5 - across) * 2, 1 - texel.u)
        shaded = mix(painted["c"] * 0.28, painted["c"], smoothstep(0.0, 0.75, texel.u))
        painted["c"] = shaded * (0.55 + 0.45 * smoothstep(0.0, 0.1, edge))[:, None]
        return painted

    return paint


def _horn_paint():
    horn = shaft(120, 0.0, 0.5, 75)

    def paint(texel):
        painted = horn(texel)
        painted["c"] = mix(painted["c"] * vec(0.42, 0.36, 0.3), painted["c"], smoothstep(0.45, 1.0, texel.u))
        # the fire of the skull shines through the grooves near the roots
        grooves = smoothstep(0.25, 0.75, np.sin(texel.u * 75) * 0.5 + 0.5)
        shine = (smoothstep(0.46, 0.06, texel.u) * grooves
                 * smoothstep(0.34, 0.56, noise(texel.position, 42, 125)))
        painted["glow"] = EMBER * (shine * 0.66)[:, None]
        return painted

    return paint


def horned(rig, trunk):
    """Two horns swept back over the neck, bone plates on the shoulders."""
    forms = []
    dark = _horn_paint()
    for k in (1, -1):
        horn = [(0.026 * k, 0.738, 0.692, 0.018), (0.07 * k, 0.792, 0.672, 0.0195), (0.128 * k, 0.828, 0.612, 0.0165),
                (0.16 * k, 0.828, 0.52, 0.012), (0.144 * k, 0.864, 0.432, 0.001)]
        forms.append(solid(rig, tube(horn, 15, 8, point=True), "head", dark, "horn"))
        for i in range(3):
            down, across = np.meshgrid(np.linspace(0, 1, 5), np.linspace(0, 1, 7), indexing="ij")
            t = (across - 0.5) * 2
            points = np.stack([k * (0.09 + 0.03 * down), 0.69 - 0.052 * i - 0.064 * down - 0.016 * t * t * down,
                               0.445 + (0.066 - 0.006 * i) * t * (1 - 0.4 * down * down) - 0.03 * down], 2)
            lying = onto(trunk, points.reshape(-1, 3), 0.006).reshape(points.shape)
            lift, taper = (0.018 * down ** 1.5 + 0.004)[..., None], 1 - 0.5 * t[..., None] ** 2
            lying = lying + vec(k, 0.25, 0) * lift * taper
            owners = {"chest": 0.6, f"f{('l' if k > 0 else 'r')}-upper": 0.4}
            forms.append(solid(rig, _lying_sheet(5, 7, lying), owners, _shoulder_plate(130 + i), "plate%d" % i))
    return forms


def _finish(parts):
    """The tallest tip at the authored height, nothing under the floor, the lowest claw on it."""
    spines = (f for f in parts["body"] if str(f["chart"]).startswith("spine"))
    tip = max(spines, key=lambda f: f["P"][:, 1].max())
    tip["P"][tip["P"][:, 1].argmax(), 1] = HEIGHT       # the game takes the size from the height at rest
    for forms in parts.values():
        for form in forms:
            form["P"][:, 1] = np.maximum(form["P"][:, 1], 0)
    lowest = np.concatenate([f["P"][:, 1] for f in parts["body"]]).min()
    for form in parts["body"]:
        form["P"][:, 1] = np.where(form["P"][:, 1] < lowest + 1e-07, 0.0, form["P"][:, 1])


def build(rig, clips, looks):
    """The model's bytes. `rig` is on the hound's clip file; `clips` {name: Glb} replaces clips of that file.

    With `looks` the parts of the four looks come with it."""
    trunk, trunk_form = body(rig)
    forms = [dict(trunk_form, size=1.15)] + head(rig, trunk) + jaw(rig) + ribs(rig, trunk)
    forms += crest(rig) + claws(rig) + hair(rig)
    parts = dict(body=forms)
    if looks:
        parts.update({"look-chained": chained(rig, trunk), "look-buried": buried(rig, trunk),
                      "look-horned": horned(rig, trunk)})
    _finish(parts)
    out, texels = _atlas.assemble(parts, 512)
    textures = _atlas.paint(out, texels)
    moves = [(clips.get(a["name"], rig.glb), a["name"], a["name"]) for a in rig.glb.doc["animations"]]
    return _atlas.write(rig, "hound", out, textures, moves)
