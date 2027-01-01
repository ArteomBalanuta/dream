"""The Risen Skeleton: bare bones with a cold light inside, in the rests of a harness. 18 joints, drawn 1.2 high.

Parts: body, flame (the light over the brow), tabard, harness, helm, shield, hood, crown, mantle. Looks are sets of
parts. Every function that shapes it takes `rig`, the joints.
"""
import math

import numpy as np

from enemies import _atlas
from enemies._atlas import Texel
from enemies._form import (Flesh, blade, fbm, grid, mix, noise, ring, sheet, smoothstep, solid, strands, tube, vec,
                           welded_normals)
from enemies._rig import unit
from enemies._skins import DEEP, EDGE, OLD, RUST, bone, cloth, iron, leather, rim, shaft

AUTHORED = 2.563961982727051          # height of the file at rest, the game takes the size from it
HEIGHT = 1.2                          # height it is drawn at
JOINTS = ("root", "spine1", "chest", "neck", "head", "jaw",
          *(f"{limb}-{side}-{part}" for limb, parts in (("arm", ("upper", "lower", "hand")),
                                                         ("leg", ("upper", "lower", "foot")))
            for side in "lr" for part in parts))
LOOKS = dict(bare=("body", "look-flame", "look-tabard", "look-harness"),
             warden=("body", "look-tabard", "look-harness", "look-helm", "look-shield"),
             shrouded=("body", "look-tabard", "look-hood"),
             crowned=("body", "look-flame", "look-tabard", "look-harness", "look-crown", "look-mantle"))
SIX = ("idle", "walk", "run", "attack", "hit", "die")        # the movements of the plain model
TRUNK = ["spine1", "chest"]
COLD = vec(0.16, 0.62, 1.0)
ICE = vec(0.62, 0.92, 1.0)
CLOTH, CLOTH2 = vec(0.06, 0.07, 0.098), vec(0.11, 0.028, 0.03)
HEM, WINE = vec(0.215, 0.2, 0.17), vec(0.26, 0.165, 0.065)
GOLD = vec(0.34, 0.225, 0.08)
STEEL = dict(much=0.42, base=vec(0.125, 0.12, 0.124))
EDGE_PAINT = rim(320, EDGE * 0.72, 0.45)
_LIMB = shaft(200, 0.18, 0.0)


def plate(seed=0):
    """The harness's iron."""
    return iron(300 + seed, **STEEL)


def limb_paint(texel):
    """Bone of the limbs: darker at the joints."""
    painted = _LIMB(texel)
    ends = smoothstep(0.86, 0.99, texel.u) * 0.7 + smoothstep(0.1, 0.0, texel.u) * 0.5
    painted["c"] = mix(painted["c"], OLD * 0.55, ends)
    painted["ao"] = 1.0
    return painted


def _trunk_ends(rig):
    return {"spine1": rig.at["chest"], "chest": rig.at["neck"]}


def _brow(rig):
    """The middle of the skull."""
    return rig.at["head"] + vec(0, 0.078, 0.002)


def long_bone(a, b, r, first=1.75, last=1.6, off=(0, 0, 0), count=8, sides=6):
    """A slender shaft with two swollen ends, slightly bowed."""
    a, b = vec(*a), vec(*b)
    u = np.array([0, 0.05, 0.16, 0.34, 0.6, 0.84, 0.95, 1.0])
    swell = np.array([0.5 * first, first, 1.05, 0.8, 0.78, 1.02, last, 0.5 * last])
    line = a + np.outer(u, b - a) + np.outer(np.sin(u * np.pi), vec(*off))
    return tube(np.column_stack([line, swell * r]), count, sides, up=(0, 0, 1))


# skull ------------------------------------------------------------------------------------------------

def _cranium(rig, centre):
    flesh = Flesh(rig, 0.018)

    def add(start, end, start_radius, end_radius, **shape):
        flesh.add("head", centre + vec(*start), centre + vec(*end), start_radius, end_radius, **shape)

    # cranium, forehead, brow
    add((0, 0.012, -0.022), (0, 0.005, 0.014), 0.0635, 0.06)
    add((0, 0.028, 0.01), (0, 0.02, 0.03), 0.046, 0.04, blend=0.02)
    add((-0.031, -0.008, 0.047), (0.031, -0.008, 0.047), 0.0205, 0.0205, blend=0.01)
    for k in (1, -1):                               # cheekbone, its arch, the rim of the socket
        add((0.046 * k, -0.036, 0.026), (0.026 * k, -0.05, 0.06), 0.0135, 0.0125, blend=0.01)
        add((0.046 * k, -0.036, 0.026), (0.056 * k, -0.026, -0.01), 0.011, 0.008, blend=0.008)
        add((0.05 * k, -0.008, 0.032), (0.047 * k, -0.034, 0.03), 0.0085, 0.008, blend=0.007)
    add((0, -0.04, 0.042), (0, -0.064, 0.064), 0.0235, 0.0185, blend=0.014)
    add((0, -0.016, 0.062), (0, -0.03, 0.07), 0.008, 0.0065, blend=0.008)
    for k in (1, -1):
        flesh.cut(centre + vec(0.0255 * k, -0.026, 0.078), centre + vec(0.027 * k, -0.024, 0.038), 0.0185, 0.013,
                  0.005)
        flesh.cut(centre + vec(0.068 * k, -0.006, 0.026), centre + vec(0.06 * k, -0.016, 0.002), 0.016, 0.018, 0.014)
        flesh.cut(centre + vec(0.052 * k, -0.058, 0.03), centre + vec(0.04 * k, -0.06, 0.04), 0.011, 0.01, 0.008)
    flesh.cut(centre + vec(0.004, -0.045, 0.094), centre + vec(0.003, -0.034, 0.07), 0.0068, 0.004, 0.003)
    flesh.cut(centre + vec(-0.004, -0.045, 0.094), centre + vec(-0.003, -0.034, 0.07), 0.0068, 0.004, 0.003)
    flesh.sleeve(["head"], [centre + vec(0, 0.085, -0.012), centre + vec(0, 0.03, -0.006),
                            centre + vec(0, -0.03, 0.01), centre + vec(0, -0.085, 0.05)], (0, 0.2, -1))
    return flesh


def _skull_paint(centre):
    surface = bone(40, grain=(0, 1, 0))

    def paint(texel):
        painted = surface(texel)
        q = texel.position - centre
        socket = np.minimum(np.linalg.norm(q - vec(0.026, -0.026, 0.056), axis=1),
                            np.linalg.norm(q + vec(0.026, 0.026, -0.056), axis=1))
        pit = smoothstep(0.0215, 0.012, socket)
        split = np.abs(q[:, 0] - 0.02 - 0.011 * np.sin(q[:, 2] * 75) - 0.004 * np.sin(q[:, 1] * 260))
        crack = (smoothstep(0.0032, 0.0008, split) * smoothstep(0.015, 0.03, q[:, 1])
                 * smoothstep(-0.055, -0.03, q[:, 2]))
        suture = (smoothstep(0.0026, 0.0008, np.abs(q[:, 2] + 0.01 - 0.003 * np.sin(q[:, 0] * 420)))
                  * smoothstep(0.03, 0.045, q[:, 1]))
        nose = smoothstep(0.013, 0.007, np.linalg.norm((q - vec(0, -0.04, 0.078)) * vec(1, 0.7, 1), axis=1))
        painted["c"] = mix(painted["c"], DEEP, np.clip(pit + crack * 0.9 + nose, 0, 1))
        painted["c"] = mix(painted["c"], OLD * 0.5, suture * 0.6)
        painted["glow"] = COLD * (pit * 0.55 + crack * 0.35)[:, None]
        return painted

    return paint


def _mandible(rig):
    j = rig.at["jaw"]
    flesh = Flesh(rig, 0.012)
    for k in (1, -1):
        flesh.add("jaw", j + vec(0.043 * k, 0.034, -0.016), j + vec(0.039 * k, -0.004, 0.002), 0.009, 0.0105)
        flesh.add("jaw", j + vec(0.039 * k, -0.004, 0.002), j + vec(0.013 * k, -0.004, 0.047), 0.0105, 0.0115)
    flesh.add("jaw", j + vec(-0.012, -0.006, 0.048), j + vec(0.012, -0.006, 0.048), 0.013, 0.013)
    flesh.sleeve(["jaw"], [j + vec(0.05, 0.03, -0.02), j + vec(0.04, -0.006, 0.004), j + vec(0.014, -0.018, 0.046),
                           j + vec(-0.014, -0.018, 0.046), j + vec(-0.04, -0.006, 0.004),
                           j + vec(-0.05, 0.03, -0.02)], (0, -1, -0.3))
    return flesh


def _eye_light(texel):
    return dict(c=DEEP, glow=np.broadcast_to(mix(COLD, ICE, 0.45), texel.position.shape))


def skull(rig):
    """Skull, jaw, the lights in the sockets and the teeth."""
    centre = _brow(rig)
    forms = [dict(_cranium(rig, centre).mesh(0.0052, 1050, _skull_paint(centre)), size=1.35)]
    j = rig.at["jaw"]
    forms.append(_mandible(rig).mesh(0.0056, 330, bone(41)))
    for k in (1, -1):
        eye = [(*centre + vec(0.026 * k, -0.027, 0.047), 0.003), (*centre + vec(0.026 * k, -0.027, 0.053), 0.0115),
               (*centre + vec(0.026 * k, -0.027, 0.0585), 0.0095), (*centre + vec(0.026 * k, -0.027, 0.062), 0.002)]
        forms.append(solid(rig, tube(eye, 4, 6), "head", _eye_light, "eye"))
    for i in range(8):
        a = (i - 3.5) * 0.3
        p = centre + vec(0.0205 * math.sin(a), -0.073, 0.05 + 0.027 * math.cos(a))
        if i != 5:
            shape = blade(p, (0, -1, 0.1), (math.cos(a), 0, -math.sin(a)), 0.0135, 0.0068, 0.7, rows=3, sides=3,
                          wide=((0, 0.9), (0.55, 1.0)))
            forms.append(solid(rig, shape, "head", shaft(60, 0.0), "tooth"))
        p = j + vec(0.02 * math.sin(a), 0.002, 0.022 + 0.029 * math.cos(a))
        if i != 2:
            shape = blade(p, (0, 1, 0.1), (math.cos(a), 0, -math.sin(a)), 0.0125, 0.0062, 0.7, rows=3, sides=3,
                          wide=((0, 0.9), (0.55, 1.0)))
            forms.append(solid(rig, shape, "jaw", shaft(60, 0.0), "tooth"))
    return forms


def flame(rig, big=1.0, centre=None, chart="flame"):
    """The light licks over the brow: what the camera sees from above."""
    centre = _brow(rig) if centre is None else centre

    def light(texel):
        fade = (1.0 - 0.65 * smoothstep(0.45, 1, texel.u))[:, None]
        return dict(c=DEEP, r=0.6, glow=mix(ICE, COLD, smoothstep(0.05, 0.55, texel.u)) * fade)

    forms = []
    for k in (1, -1):
        tongue = ((vec(0.027 * k, -0.03, 0.066), 0.006, 0.0045), (vec(0.03 * k, -0.008, 0.0775), 0.0095, 0.006),
                  (vec(0.036 * k, 0.022, 0.0705), 0.0086, 0.0062), (vec(0.044 * k, 0.051, 0.05), 0.0086, 0.006),
                  (vec(0.05 * k, 0.074, 0.02), 0.001, 0.001))
        shape = tube([(*centre + vec(*p), x * big, y * big) for p, x, y in tongue], 7, 6, up=(0, 0.5, 1), point=True)
        forms.append(solid(rig, shape, "head", light, chart))
    return forms


# trunk and limbs --------------------------------------------------------------------------------------

def _heart(texel):
    veins = np.abs(fbm(texel.position, 30, 212, 2) - 0.5)
    g = smoothstep(0.14, 0.0, np.abs(texel.position[:, 1] - 0.865)) * (0.16 + 0.85 * smoothstep(0.085, 0.0, veins))
    colour = mix(vec(0.03, 0.032, 0.04), vec(0.06, 0.1, 0.13), g)
    return dict(c=colour, r=0.8, glow=mix(COLD, ICE, smoothstep(0.6, 1.0, g)) * (g * 0.95)[:, None])


def _vertebrae(rig):
    """The column's vertebrae and their thorns."""
    forms = []
    ends = _trunk_ends(rig)
    for y in np.linspace(0.645, 0.995, 10):
        z = np.interp(y, [0.6, 0.7, 0.82, 0.93, 1.0], [-0.012, -0.018, -0.034, -0.03, -0.002])
        disc = [(0, y - 0.011, z, 0.018, 0.018), (0, y - 0.007, z, 0.0265, 0.0235),
                (0, y + 0.007, z, 0.0265, 0.0235), (0, y + 0.011, z, 0.018, 0.018)]
        forms.append(solid(rig, tube(disc, 4, 5, up=(0, 0, 1), smooth=False), TRUNK, limb_paint, "vertebra",
                           ends=ends))
        thorn = blade((0, y, z - 0.012), (0, -0.32, -1), (1, 0, 0), 0.044, 0.018, 0.9, rows=3, sides=3)
        forms.append(solid(rig, thorn, TRUNK, shaft(211, 0.3, 0.3), "thorn", ends=ends))
    return forms


def _rib_cage(rig):
    forms = []
    ends = _trunk_ends(rig)
    sizes = ((0.968, 0.072, 0.056), (0.93, 0.094, 0.074), (0.89, 0.108, 0.085), (0.849, 0.113, 0.089),
             (0.808, 0.108, 0.086), (0.768, 0.094, 0.075))
    for i, (y, rx, rz) in enumerate(sizes):
        for k in (1, -1):
            angles = np.radians([8, 42, 86, 126, 158 - 9 * max(0, i - 2)])
            stop = 4 if (i, k) in ((3, -1), (5, 1)) else 5
            rib = [(k * rx * math.sin(t), y - 0.052 * (t / np.pi) ** 1.1 + 0.008, -0.006 - rz * math.cos(t),
                    0.0112 - 0.0006 * abs(i - 2), 0.0074) for t in angles][:stop]
            forms.append(solid(rig, tube(rib, 7, 5, point=stop < 5), TRUNK, shaft(213 + i % 3, 0.25, 0.35),
                               "rib%d" % (i % 3), ends=ends))
    return forms


def _collar_bones(rig):
    forms = []
    for k in (1, -1):
        collar = [(0.012 * k, 0.962, 0.055, 0.0105), (0.055 * k, 0.985, 0.052, 0.0085),
                  (0.118 * k, 0.978, 0.012, 0.0115)]
        forms.append(solid(rig, tube(collar, 8, 6), "chest", limb_paint, "collar"))

        def shoulder_blade(u, v, k=k):
            return (k * (0.04 + 0.084 * v * (1 - 0.86 * u ** 1.3) + 0.02 * u), 0.98 - 0.03 * v - (0.125 - 0.03 * v) * u,
                    -0.074 - 0.016 * math.sin(np.pi * v) * (1 - 0.5 * u) + 0.024 * v * (1 - u))

        forms.append(solid(rig, sheet(shoulder_blade, 5, 4, 0.009), "chest", bone(216), "blade-bone"))
    return forms


def cage(rig):
    """Spine, ribs, breast bone, collar bones, and the grave light behind the ribs."""
    at = rig.at
    column = [(0, 0.6, -0.012, 0.023), (0, 0.7, -0.018, 0.019), (0, 0.82, -0.034, 0.02), (0, 0.93, -0.03, 0.018),
              (0, 1.0, -0.002, 0.017), (0, 1.06, 0.018, 0.015)]
    column_ends = {"root": at["spine1"], "spine1": at["chest"], "chest": at["neck"], "neck": at["head"]}
    forms = [solid(rig, tube(column, 16, 7, up=(0, 0, 1)), ["root", "spine1", "chest", "neck"],
                   shaft(210, 0.0, 0.2, 60), ends=column_ends)]
    forms += _vertebrae(rig)
    flesh = Flesh(rig, 0.05)
    flesh.add("chest", (0, 0.955, 0.0), (0, 0.85, 0.004), 0.05, 0.068, flat=1.15)
    flesh.add("spine1", (0, 0.85, 0.004), (0, 0.76, 0.0), 0.062, 0.032, flat=1.1)
    flesh.sleeve(["spine1", "chest"], [(0, 1.01, 0), (0, 0.85, 0.004), (0, 0.72, 0)], (0, 0, -1))
    forms.append(flesh.mesh(0.012, 200, _heart))
    forms += _rib_cage(rig)
    breast_bone = [(0, 0.958, 0.058, 0.017, 0.009), (0, 0.9, 0.081, 0.012, 0.008), (0, 0.83, 0.084, 0.016, 0.008),
                   (0, 0.795, 0.078, 0.003, 0.004)]
    forms.append(solid(rig, tube(breast_bone, 8, 6, up=(0, 0, 1)), TRUNK, limb_paint, "sternum",
                       ends=_trunk_ends(rig)))
    return forms + _collar_bones(rig)


def hips(rig):
    """The pelvis."""
    flesh = Flesh(rig, 0.018)
    y = rig.at["root"][1]

    def add(a, b, ra, rb):
        flesh.add("root", a, b, ra, rb)

    for k in (1, -1):
        add((0.03 * k, y + 0.002, -0.04), (0.07 * k, y + 0.05, -0.03), 0.018, 0.015)
        add((0.07 * k, y + 0.05, -0.03), (0.086 * k, y + 0.046, 0.012), 0.0135, 0.0125)
        add((0.086 * k, y + 0.046, 0.012), (0.07 * k, y + 0.008, 0.034), 0.013, 0.015)
        add((0.07 * k, y + 0.008, 0.03), (0.028 * k, y - 0.046, 0.026), 0.016, 0.0115)
        add((0.06 * k, y - 0.004, 0.006), (0.04 * k, y - 0.052, -0.008), 0.016, 0.012)
        flesh.cut((0.052 * k, y - 0.034, 0.05), (0.046 * k, y - 0.03, 0.0), 0.009, 0.009, 0.006)
    add((0, y + 0.032, -0.042), (0, y - 0.035, -0.034), 0.025, 0.012)
    add((-0.028, y - 0.048, 0.026), (0.028, y - 0.048, 0.026), 0.0115, 0.0115)
    flesh.sleeve(["root"], [(0, y + 0.075, -0.01), (0, y + 0.02, -0.005), (0, y - 0.07, 0.005)], (0, 0, -1))
    return [flesh.mesh(0.0068, 440, bone(42))]


def _arm(rig, s, k):
    u, low, h = (rig.at[f"arm-{s}-{n}"] for n in ("upper", "lower", "hand"))
    shape = long_bone(u, low + vec(0, 0.01, 0), 0.0132, off=(0.006 * k, 0, -0.004))
    forms = [solid(rig, shape, f"arm-{s}-upper", limb_paint, "humerus")]
    for d in (0.0105, -0.0105):
        shape = long_bone(low + vec(d * 0.4, -0.004, d * 0.5), h + vec(d, 0.018, 0), 0.0084, 1.7, 1.5,
                          (d * 0.8, 0, 0), 7, 5)
        forms.append(solid(rig, shape, f"arm-{s}-lower", limb_paint, "ulna"))
    hand = f"arm-{s}-hand"
    palm = [(*h + vec(0, 0.016, 0), 0.01, 0.008), (*h + vec(0, 0.004, 0.002), 0.0185, 0.0115),
            (*h + vec(0, -0.014, 0.006), 0.022, 0.0115), (*h + vec(0, -0.032, 0.012), 0.021, 0.009),
            (*h + vec(0, -0.037, 0.013), 0.012, 0.005)]
    forms.append(solid(rig, tube(palm, 5, 6, up=(0, 0, 1)), hand, limb_paint, "palm"))
    for i in range(4):
        x = (i - 1.5) * 0.0115
        finger = [(*h + vec(x, -0.03, 0.012), 0.0064), (*h + vec(x * 1.1, -0.043, 0.02), 0.005),
                  (*h + vec(x * 1.18, -0.056, 0.024), 0.0062), (*h + vec(x * 1.1, -0.07, 0.012), 0.005),
                  (*h + vec(x, -0.067, -0.007), 0.0026)]
        forms.append(solid(rig, tube(finger, 5, 4), hand, limb_paint, "finger"))
    thumb = [(*h + vec(0.018 * -k, -0.006, 0.01), 0.007), (*h + vec(0.026 * -k, -0.026, 0.022), 0.0058),
             (*h + vec(0.018 * -k, -0.046, 0.03), 0.003)]
    forms.append(solid(rig, tube(thumb, 4, 4), hand, limb_paint, "finger"))
    return forms


def _foot(rig, s, k):
    n = f"leg-{s}-foot"
    c = rig.at[n]
    flesh = Flesh(rig, 0.01)
    flesh.add(n, c + vec(0, 0.004, -0.03), c + vec(0, 0.01, 0.002), 0.0145, 0.0165)
    flesh.add(n, c + vec(0, 0.01, 0.002), c + vec(0.004 * k, -0.012, 0.052), 0.0155, 0.0135)
    for i in range(5):
        x = i - 2
        knuckle = vec(x * 0.012 + 0.005 * k, -0.0265 + 0.0012 * abs(x), 0.078 - 0.004 * abs(x))
        flesh.add(n, c + vec(x * 0.0085 + 0.003 * k, -0.014, 0.046), c + knuckle, 0.0072, 0.0066, blend=0.0035)
        flesh.add(n, c + knuckle, c + vec(x * 0.0135 + 0.006 * k, -0.029, 0.101 - 0.006 * abs(x)), 0.0066, 0.0058,
                  blend=0.003)
    flesh.sleeve([n], [c + vec(0, 0.006, -0.045), c + vec(0, 0.008, 0), c + vec(0.005 * k, -0.015, 0.05),
                       c + vec(0.006 * k, -0.028, 0.108)], (0, -1, 0))
    return flesh.mesh(0.0056, 310, bone(43, 0.92))


def _leg(rig, s, k):
    a, b, c = (rig.at[f"leg-{s}-{n}"] for n in ("upper", "lower", "foot"))
    upper, lower = f"leg-{s}-upper", f"leg-{s}-lower"
    femur = long_bone(a + vec(0, 0.012, 0), b + vec(0, 0.012, 0), 0.018, 1.45, 1.65, (0.008 * k, 0, 0.01), 8, 7)
    tibia = long_bone(b + vec(0, -0.006, 0), c + vec(0, 0.012, 0), 0.016, 1.7, 1.25, (0, 0, 0.006), 8, 7)
    fibula = long_bone(b + vec(0.017 * k, -0.02, -0.01), c + vec(0.015 * k, 0.014, -0.006), 0.007, count=7, sides=4)
    knee = tube([(*b + vec(0, 0.008, z), x) for z, x in ((0.018, 0.004), (0.023, 0.0145), (0.031, 0.014),
                                                          (0.036, 0.003))], 5, 8)
    return [solid(rig, femur, upper, limb_paint, "femur"), solid(rig, tibia, lower, limb_paint, "tibia"),
            solid(rig, fibula, lower, limb_paint, "fibula"), solid(rig, knee, lower, bone(217), "knee"),
            _foot(rig, s, k)]


def limbs(rig):
    """Arms, hands, legs and feet."""
    forms = []
    for s, k in (("l", 1), ("r", -1)):
        forms += _arm(rig, s, k)
        forms += _leg(rig, s, k)
    return forms


# rusted harness: domed plates, lames, rolled rims -----------------------------------------------------

def lame(rig, centre, axis, up, r, arc, drop, flare, joint, paint, name, rows=3, cols=7, rim_radius=0.0062,
         torn=0.0, seed=0):
    """A strip of a shell round `centre`: `axis` points along the limb, `up` to the outside.

    r = (front-back radius, outer radius)."""
    c, ax, up = vec(*centre), unit(vec(*axis)), unit(vec(*up))
    up = unit(up - ax * (ax @ up))
    side = np.cross(ax, up)
    ragged = np.random.default_rng(seed).uniform(0, torn, cols)

    def at(u, v):
        t = math.radians((v - 0.5) * arc)
        q = u * (1 - np.interp(v, np.linspace(0, 1, cols), ragged))
        grown = 1 + flare * q
        out = up * math.cos(t) * r[1] + side * math.sin(t) * r[0]
        return c + ax * drop * (q + 0.22 * math.cos(t) * q) + out * grown

    forms = [solid(rig, sheet(at, rows, cols, 0.006), joint, paint, name)]
    if rim_radius:
        edge = tube([(*at(1, v), rim_radius) for v in np.linspace(0, 1, cols)], cols, 4)
        forms.append(solid(rig, edge, joint, EDGE_PAINT, "rim"))
    return forms


def pauldron(rig, k=1, big=1.0, paint=None, edge=None, torn=0.0, chart="steel"):
    """The dome over a shoulder, with its comb and three lames."""
    paint, edge = paint or plate(1), edge or EDGE_PAINT
    s = "l" if k > 0 else "r"
    u = rig.at[f"arm-{s}-upper"]
    down = vec(0.16 * k, -1, 0)
    owners = {f"arm-{s}-upper": 0.5, "chest": 0.5}

    def dome(along, v):
        a = math.radians(-46 + 128 * along)
        t = (v - 0.5) * 2
        return u + vec(k * 0.08 * big * math.sin(a), 0.004 + 0.07 * big * math.cos(a) - 0.018 * t * t,
                       0.07 * big * (1 - 0.25 * abs(along - 0.5)) * t * (1 - 0.1 * t * t))

    outline = ([dome(0, v) for v in np.linspace(0, 1, 7)] + [dome(x, 1) for x in np.linspace(0.15, 1, 6)]
               + [dome(1, v) for v in np.linspace(0.87, 0, 7)] + [dome(x, 0) for x in np.linspace(0.85, 0, 6)])
    forms = [solid(rig, sheet(dome, 6, 7, 0.008), owners, paint, chart + "-dome"),
             solid(rig, tube([(*p, 0.0075) for p in outline], 20, 4), owners, edge, chart + "-dome-rim")]
    comb = [(*dome(x, 0.5) + vec(k * 0.004, 0.005, 0), 0.0035 + 0.004 * math.sin(np.pi * x),
             0.004 + 0.012 * math.sin(np.pi * x)) for x in np.linspace(0.02, 0.98, 8)]
    forms.append(solid(rig, tube(comb, 7, 5, up=(k * 0.5, 1, 0)), owners, edge, chart + "-comb"))
    for i in range(3):
        shares = {f"arm-{s}-upper": 0.72 + 0.1 * i, "chest": 0.28 - 0.1 * i}
        forms += lame(rig, u + vec(k * 0.004, -0.022 - 0.03 * i, 0), down, (k, 0.1, 0),
                      (0.062 * big - 0.006 * i, 0.07 * big - 0.008 * i), 168, 0.042, 0.1, shares, paint,
                      chart + "-lame", torn=torn if i == 2 else 0, seed=i)
    return forms


def breast(rig):
    """The left half of a breastplate; the right half is broken away and shows the ribs."""
    broken = [0.6, 0.72, 0.62, 0.78, 0.66, 0.8, 0.7, 0.62, 0.74]
    ends = _trunk_ends(rig)

    def at(u, v):
        a = math.radians(108 - v * 150 * np.interp(u, np.linspace(0, 1, 9), broken) / 0.75)
        y = 0.974 - 0.215 * u - 0.02 * math.cos(a) * (1 - u)
        g = 1 - 0.3 * u ** 2.2
        return vec(0.127 * g * math.sin(a), y, 0.006 + (0.112 + 0.02 * math.sin(np.pi * u)) * g * math.cos(a))

    forms = [solid(rig, sheet(at, 6, 10, 0.007), TRUNK, plate(2), ends=ends)]
    for u, radius in ((0, 0.0075), (1, 0.007)):
        edge = tube([(*at(u, v), radius) for v in np.linspace(0, 1, 10)], 10, 4)
        forms.append(solid(rig, edge, TRUNK, EDGE_PAINT, "rim", ends=ends))
    ridge = [(*at(u, 0.58 - 0.1 * u) + vec(0.0, 0, 0.003), 0.003,
              0.008 * math.sin(np.pi * min(u + 0.1, 1)) + 0.002) for u in np.linspace(0.06, 0.9, 7)]
    forms.append(solid(rig, tube(ridge, 9, 5, up=(0, 0, 1)), TRUNK, EDGE_PAINT, "rim", ends=ends))
    return forms


def _belt(rig, y):
    belt = ring(rig, (0, y + 0.058, -0.002), (0, 1, 0), np.array([1.0] * 15) * 0.078, 0.016, 0.006, "root",
                leather(seed=330), sides=14)
    points = belt["P"]
    points[:, 0] *= 1.2
    points[:, 2] = (points[:, 2] + 0.002) * 0.84 - 0.002
    buckle = [(0, y + 0.06, z, x) for z, x in ((0.06, 0.004), (0.066, 0.021), (0.074, 0.02), (0.078, 0.004))]
    return [belt, solid(rig, tube(buckle, 4, 7), "root", EDGE_PAINT, "buckle")]


def harness(rig):
    """Belt, hip plates, one greave, half a breastplate and the left pauldron."""
    y = rig.at["root"][1]
    forms = _belt(rig, y)
    for k, s in ((1, "l"), (-1, "r")):
        count = 3 if k > 0 else 2
        for i in range(count):
            shares = {"root": 0.72 - 0.16 * i, f"leg-{s}-upper": 0.28 + 0.16 * i}
            forms += lame(rig, (k * 0.05, y + 0.05 - 0.034 * i, 0.004), (k * 0.22, -1, 0.04), (k, 0.12, 0.25),
                          (0.062 + 0.004 * i, 0.054 + 0.01 * i), 128, 0.046, 0.16, shares, plate(3), "fauld",
                          torn=0.3 if i == count - 1 else 0, seed=5 + i, rim_radius=0.0052)
    b, c = rig.at["leg-r-lower"], rig.at["leg-r-foot"]
    forms += lame(rig, b + vec(0, -0.034, 0.004), c - b, (0, 0, 1), (0.036, 0.04), 236, 0.165, -0.18, "leg-r-lower",
                  plate(4), "greave", rows=4)
    poleyn = [(*b + vec(0, 0.006, z), x) for z, x in ((0.01, 0.006), (0.021, 0.032), (0.034, 0.029), (0.046, 0.004))]
    forms.append(solid(rig, tube(poleyn, 6, 8), "leg-r-lower", plate(5), "poleyn"))
    return forms + breast(rig) + pauldron(rig, 1, 1.05, torn=0.25)


# cloth ------------------------------------------------------------------------------------------------

def hang(rig, x0, x1, top, bottom, z, z_bottom, cols, rows, seed, paint, joint="root", legs=0.55, wave=0.01,
         tear=0.34):
    """Hanging cloth with torn tongues at its hem."""
    across = np.linspace(0, 1, cols)
    ragged = np.random.default_rng(seed).uniform(0, 1, cols)
    lengths = 1 - tear * ragged * np.where(np.arange(cols) % 2, 1.0, 0.35)
    middle = (x0 + x1) / 2

    def at(u, v):
        q = u * np.interp(v, across, lengths)
        return vec(middle + (x0 + (x1 - x0) * v - middle) * (1 + 0.22 * q), top + (bottom - top) * q,
                   z + (z_bottom - z) * q ** 1.3 + wave * math.sin(v * 9 + seed) * (0.3 + q))

    form = solid(rig, sheet(at, rows, cols, 0.006), joint, paint)
    if legs:
        points = form["P"]
        d = (top - points[:, 1]) / max(top - bottom, 1e-06)
        w = np.clip(d * 1.25 - 0.15, 0, 1) * legs
        left = smoothstep(-0.05, 0.05, points[:, 0])
        joints = [rig.index["root"], rig.index["leg-l-upper"], rig.index["leg-r-upper"], 0]
        form["J"] = np.tile(joints, (len(points), 1))
        form["W"] = np.stack([1 - w, w * left, w * (1 - left), 0 * w], 1)
    return form


def drape(rig, form, top=0.4, low=0.22, most=0.96):
    """The lower end of cloth behind the legs follows the shins: on its knees the dead one wears it over its calves
    and not through the ground."""
    points = form["P"]
    q = smoothstep(top, low, points[:, 1]) * most
    left = smoothstep(-0.06, 0.06, points[:, 0])
    shares = np.zeros((len(points), len(rig.names)))
    for k in range(4):
        np.add.at(shares, (np.arange(len(points)), form["J"][:, k]), form["W"][:, k])
    shares *= (1 - q)[:, None]
    shares[:, rig.index["leg-l-lower"]] += q * left
    shares[:, rig.index["leg-r-lower"]] += q * (1 - left)
    joints = np.argsort(-shares, axis=1, kind="stable")[:, :4]
    weights = np.take_along_axis(shares, joints, 1)
    form["J"], form["W"] = joints, weights / weights.sum(1, keepdims=True)
    return form


def tabard(rig):
    """Cloth before and behind the legs."""
    y = rig.at["root"][1]
    paint = cloth(CLOTH * 1.15, HEM, 340, 260, 0.5, (0.8, 1.0))
    front = hang(rig, -0.058, 0.058, y + 0.055, 0.24, 0.074, 0.06, 7, 7, 3, paint, legs=0.9)
    back = hang(rig, -0.066, 0.066, y + 0.055, 0.175, -0.064, -0.1, 7, 7, 4, paint)
    return [front, drape(rig, back)]


# sword, helm, shield ----------------------------------------------------------------------------------

def _blade_steel(texel):
    e = np.abs(np.cos(2 * np.pi * texel.v))
    t = fbm(texel.position, 50, 350)
    r = smoothstep(0.56, 0.74, t) * smoothstep(1.0, 0.2, texel.u)
    colour = mix(vec(0.15, 0.145, 0.148), vec(0.38, 0.385, 0.4), smoothstep(0.25, 0.95, e))
    grain = noise(np.stack([texel.u * 60, texel.v * 90, 0 * texel.u], 1), 1.0, 351)
    colour = mix(colour, RUST * 0.9, r * 0.8) * (0.82 + 0.36 * grain)[:, None]
    return dict(c=colour, r=0.3 + 0.34 * r, m=1 - 0.6 * r)


def sword(rig):
    """Long notched blade in the right fist, along the game's blade axis."""
    h = rig.at["arm-r-hand"] + vec(0, -0.028, 0.012)
    d = unit(vec(0, math.sin(math.radians(-37)), math.cos(math.radians(-37))))
    w = vec(1, 0, 0)
    n = np.cross(d, w)

    def at(s, x=0, y=0):
        return h + d * s + w * x + n * y

    stations = np.array([0.066, 0.1, 0.16, 0.235, 0.25, 0.262, 0.33, 0.395, 0.405, 0.42, 0.47, 0.515, 0.548])
    stations = 0.066 + (stations - 0.066) * 0.8
    wide = np.array([0.0215, 0.023, 0.0218, 0.0208, 0.013, 0.0203, 0.0193, 0.0183, 0.0125, 0.0175, 0.0158, 0.0118,
                     0.001])
    back = np.array([0.0215, 0.023, 0.0218, 0.0208, 0.0206, 0.0203, 0.0193, 0.0135, 0.0185, 0.0175, 0.0158, 0.0118,
                     0.001])
    rings = np.stack([np.stack([at(s, a), at(s, a * 0.12, 0.0062 * (1 - i / 14)), at(s, -b),
                                at(s, -b * 0.12, -0.0062 * (1 - i / 14)), at(s, a)])
                      for i, (s, a, b) in enumerate(zip(stations, wide, back))])
    forms = [solid(rig, grid(rings), "arm-r-hand", _blade_steel, flat=True, size=1.3)]
    guard = [(*at(0.05, -0.068), 0.006), (*at(0.061, -0.034), 0.009), (*at(0.06, 0), 0.012),
             (*at(0.061, 0.034), 0.009), (*at(0.05, 0.068), 0.006)]
    forms.append(solid(rig, tube(guard, 7, 5), "arm-r-hand", EDGE_PAINT, "guard"))
    grip = [(*at(-0.055), 0.0085), (*at(0.0), 0.0095), (*at(0.055), 0.0085)]
    forms.append(solid(rig, tube(grip, 4, 7), "arm-r-hand", leather(seed=352), "grip"))
    pommel = [(*at(-0.082), 0.003), (*at(-0.076), 0.013), (*at(-0.062), 0.0155), (*at(-0.054), 0.005)]
    forms.append(solid(rig, tube(pommel, 5, 7), "arm-r-hand", EDGE_PAINT, "pommel"))
    return forms


def _slit_light(texel):
    off = np.abs(texel.u - 0.5) * 2
    fade = (1.0 - 0.15 * smoothstep(0.5, 1.0, off))[:, None]
    return dict(c=DEEP, r=0.6, glow=mix(ICE, COLD, smoothstep(0.0, 0.5, off)) * fade)


def helm(rig):
    """A tall sallet, dented, with a tail over the neck; cold light burns in the slit and in the breaths above it."""
    c = rig.at["head"] + vec(0, 0.08, -0.004)

    def shell(u, v, out=0.0):
        t = 2 * math.pi * v
        front = (1 + math.cos(t)) / 2
        low = np.interp(front, [0, 0.35, 0.8, 1], [-0.07, -0.03, 0.004, 0.016])
        a = u * math.pi / 2
        g = math.sin(a) ** 0.62
        y = low + (0.1 - low) * math.cos(a) ** 0.9
        flare = 1 + 0.3 * (1 - front) ** 2 * u ** 6 + 0.05 * u ** 6
        dent = -0.008 * math.exp(-((u - 0.55) / 0.16) ** 2 - ((v - 0.16) / 0.05) ** 2)
        grown = g + (dent + out) / 0.085
        return c + vec(0.082 * grown * flare * math.sin(t), y + out * 0.5 * math.cos(a),
                       0.094 * grown * flare * math.cos(t) + 0.004)

    rings = np.stack([[shell(u, v) for v in np.linspace(0, 1, 23)] for u in np.linspace(0.03, 1, 10)])
    rings[:, -1] = rings[:, 0]
    forms = [solid(rig, grid(rings), "head", plate(6))]
    edge = tube([(*shell(1, v), 0.008) for v in np.linspace(0, 1, 25)], 24, 4)
    forms.append(solid(rig, edge, "head", EDGE_PAINT, "helm-rim"))
    ridge = ([shell(u, 0) + vec(0, 0.006, 0.004) for u in np.linspace(0.7, 0.05, 6)]
             + [shell(u, 0.5) + vec(0, 0.006, -0.004) for u in np.linspace(0.05, 0.8, 7)])
    rise = np.sin(np.linspace(0.15, 3.0, 13)) * 0.022
    comb = tube([(*p + vec(0, x * 0.7, 0), 0.005, 0.006 + x) for p, x in zip(ridge, rise)], 14, 5)
    forms.append(solid(rig, comb, "head", EDGE_PAINT, "helm-comb"))

    def nasal(u, v):
        return c + vec(0.013 * (1 - 0.5 * u) * (v - 0.5) * 2, 0.016 - 0.08 * u,
                       0.1 + 0.004 * math.cos((v - 0.5) * 3) - 0.004 * u)

    forms.append(solid(rig, sheet(nasal, 5, 4, 0.008), "head", plate(7), "nasal"))
    for k in (1, -1):
        # the sight, seen from above
        slit = [(*shell(0.9, k * v % 1, 0.0035), 0.0045, x)
                for v, x in ((0.03, 0.002), (0.055, 0.0062), (0.095, 0.007), (0.135, 0.0058), (0.165, 0.002))]
        forms.append(solid(rig, tube(slit, 7, 6, up=(0, 0.8, 0.6)), "head", _slit_light, "slit"))
        for v, a, b in ((0.05, 0.7, 0.5), (0.11, 0.72, 0.52), (0.19, 0.76, 0.54), (0.36, 0.72, 0.54)):
            breath = [(*shell(u, k * v % 1, 0.0022), x, 0.0022)
                      for u, x in zip(np.linspace(a, b, 4), (0.0015, 0.0056, 0.0052, 0.001))]
            forms.append(solid(rig, tube(breath, 5, 5, up=(0, 1, 0.6)), "head", _slit_light, "breath"))
    return forms


def _shield_wood(texel):
    v = np.where(texel.v < 0.5, texel.v * 2, (1 - texel.v) * 2)
    p = fbm(texel.position, 40, 360)
    cross = (np.maximum(smoothstep(0.075, 0.05, np.abs(v - 0.5)),
                        smoothstep(0.036, 0.022, np.abs(texel.u - 0.3))) * smoothstep(0.3, 0.52, p))
    grain = np.broadcast_to(vec(0, 1, 0), texel.position.shape)
    g = strands(texel.position, grain, 160, 361, 0.06)
    seam = smoothstep(0.012, 0.004, np.abs(v * 5 % 1 - 0.5) - 0.48 + 0.012)
    colour = mix(vec(0.06, 0.03, 0.03), vec(0.115, 0.078, 0.046), smoothstep(0.42, 0.66, p)) * (0.55 + 0.9 * g)[:, None]
    colour = mix(colour, vec(0.3, 0.28, 0.235) * (0.7 + 0.5 * g)[:, None], cross)
    return dict(c=mix(colour, DEEP, seam * 0.6), r=0.66, m=0.0)


def shield(rig):
    """A tall kite shield with a bite out of its edge, on the left forearm."""
    low, hand = rig.at["arm-l-lower"], rig.at["arm-l-hand"]
    c = low * 0.45 + hand * 0.55 + vec(0.04, -0.01, 0.01)

    def at(u, v):
        x = (v - 0.5) * 2
        w = 0.122 * np.interp(u, [0, 0.12, 0.35, 0.62, 0.85, 1], [0.78, 1, 1, 0.74, 0.36, 0.03])
        bite = 0.03 * math.exp(-((u - 0.3) / 0.07) ** 2) * (x > 0.55)
        return c + vec(0.036 * (1 - (x * w / 0.122) ** 2) + 0.012 * math.sin(np.pi * u),
                       0.165 - 0.42 * u + 0.018 * (1 - x * x) * (u < 0.1), x * (w - bite))

    forms = [solid(rig, sheet(at, 12, 9, 0.01), "arm-l-lower", _shield_wood)]
    outline = ([at(0, v) for v in np.linspace(0, 1, 6)] + [at(u, 1) for u in np.linspace(0.06, 1, 13)]
               + [at(u, 0) for u in np.linspace(0.94, 0, 12)])
    forms.append(solid(rig, tube([(*p, 0.0085) for p in outline], 30, 4), "arm-l-lower", EDGE_PAINT, "shield-rim"))
    m = at(0.3, 0.5)
    boss = [(m[0] + x, m[1], m[2], r) for x, r in ((-0.006, 0.008), (0.004, 0.036), (0.02, 0.028), (0.034, 0.004))]
    forms.append(solid(rig, tube(boss, 7, 11), "arm-l-lower", plate(8), "boss"))
    return forms


# hood, crown, mantle ----------------------------------------------------------------------------------

def cloak(rig, paint, width=0.118, bottom=0.13, seed=7, z=-0.104, tear=0.3):
    """Falls from the shoulders; the chest holds the top, the thighs push its lower half."""
    form = hang(rig, -width, width, 1.0, bottom, z, z - 0.066, 11, 11, seed, paint, "chest", 0, 0.012, tear)
    points = form["P"]
    x = points[:, 0].copy()
    d = np.clip((0.985 - points[:, 1]) / 0.85, 0, 1)
    points[:, 2] += (0.034 * (np.abs(x) / width) ** 4 * (1 - d * 0.5)
                     + 0.05 * smoothstep(0.06, 0.0, d) * (np.abs(x) < 9)
                     - 0.012 * np.exp(-((d - 0.14) / 0.09) ** 2))
    points[:, 0] = x * (1.08 + 0.35 * d)
    form["N"] = welded_normals(points, form["F"])
    a, c = smoothstep(0.16, 0.36, d), smoothstep(0.5, 1.0, d) * 0.55
    left = smoothstep(-0.07, 0.07, points[:, 0])
    joints = [rig.index[n] for n in ("chest", "root", "leg-l-upper", "leg-r-upper")]
    form["J"] = np.tile(joints, (len(points), 1))
    form["W"] = np.stack([1 - a, a * (1 - c), a * c * left, a * c * (1 - left)], 1)
    return [drape(rig, form)]


def _hood_shell(centre):
    def shell(u, v):
        t = math.radians(-148 + 296 * v)
        a = u * math.pi / 2
        back = (1 - math.cos(t)) / 2
        g = math.sin(a) ** 0.5
        y = 0.12 * (1 - u ** 1.9) - 0.115 * u ** 2.2
        return centre + vec(0.094 * g * math.sin(t + math.pi) * (1 - 0.1 * u), y + 0.012 * (1 - back) * u,
                            0.112 * g * math.cos(t + math.pi) + 0.006 - 0.06 * (1 - u) ** 2 + 0.03 * (1 - g)
                            + 0.03 * (1 - back) ** 2 * u)

    return shell


def _hood_paint(centre):
    """The hood's cloth; its lining is lit from within and cold light smokes out over the brow."""
    woven = cloth(CLOTH * 1.1, HEM, 370, 260, 0.5, (2.0, 3.0))
    inner_centre = centre + vec(0, -0.02, 0.01)

    def paint(texel):
        painted = woven(texel)
        inner = (texel.normal * (texel.position - inner_centre)).sum(1) < 0
        v = np.where(texel.v < 0.5, texel.v * 2, (1 - texel.v) * 2)
        edge = np.minimum(v, 1 - v)
        close = smoothstep(0.3, 0.0, edge)
        painted["c"] = mix(painted["c"], HEM, smoothstep(0.09, 0.01, edge) * 0.8 * ~inner)
        t = fbm(texel.position, 40, 371)
        g = inner * close * (0.45 + 0.9 * t) + ~inner * smoothstep(0.06, 0.0, edge) * 0.42
        q = texel.position - centre
        slit = (~inner * smoothstep(0.0125, 0.006, np.abs(q[:, 0] - 0.005 * np.sin(q[:, 1] * 75))) * (q[:, 2] < -0.01)
                * smoothstep(-0.062, -0.04, q[:, 1]) * smoothstep(0.112, 0.088, q[:, 1]) * (0.62 + 0.5 * t))
        g = np.maximum(g, slit * 0.85)
        painted["c"] = mix(painted["c"], DEEP, smoothstep(0.1, 0.5, slit))
        painted["glow"] = mix(COLD, ICE, smoothstep(0.7, 1.1, g)) * np.clip(g, 0, 0.95)[:, None]
        return painted

    return paint


def _hood_hem(texel):
    shine = 0.55 * smoothstep(0.1, 0.3, texel.u) * smoothstep(0.9, 0.7, texel.u)
    colour = mix(HEM * 0.8, HEM, noise(texel.position, 70, 372))
    return dict(c=colour, r=0.95, glow=COLD * shine[:, None])


def _cape(rig):
    """The torn cape of the hood over chest and upper arms."""
    ragged = 1 - 0.32 * np.random.default_rng(5).uniform(0, 1, 25) * (np.arange(25) % 2)
    ragged[-1] = ragged[0]

    def cape(u, v):
        t = v * 2 * math.pi
        q = u * np.interp(v, np.linspace(0, 1, 25), ragged)
        return vec(0, 1.01, -0.004) + vec((0.06 + 0.145 * q ** 0.8) * math.sin(t),
                                          0.062 * (1 - q) ** 3 + 0.03 - 0.15 * q ** 1.6,
                                          (0.062 + 0.078 * q ** 0.8) * math.cos(t) + 0.012 * (1 - q) ** 2)

    outer = np.stack([[cape(u, v) for v in np.linspace(0, 1, 25)] for u in np.linspace(0, 1, 7)])
    inner = np.stack([[cape(u, v) + vec(0, -0.007, 0) for v in np.linspace(0, 1, 25)]
                      for u in np.linspace(1, 0.0, 7)])
    rings = np.concatenate([outer, inner, outer[:1]])
    rings[:, -1] = rings[:, 0]
    woven = cloth(CLOTH * 1.1, HEM, 373, 260, 0.5, (0.8, 1.0))

    def paint(texel):
        down = 1 - np.abs(2 * np.clip(texel.u * 13 / 12, 0, 1) - 1)
        return woven(Texel(texel.position, texel.normal, down, texel.v))

    form = solid(rig, grid(rings, ends=(False, False)), "chest", paint)
    points = form["P"]
    w = smoothstep(0.1, 0.22, np.abs(points[:, 0])) * 0.5
    left = points[:, 0] > 0
    upper_arm = np.where(left, rig.index["arm-l-upper"], rig.index["arm-r-upper"])
    form["J"] = np.stack([np.full(len(points), rig.index["chest"]), upper_arm, 0 * left, 0 * left], 1)
    form["W"] = np.stack([1 - w, w, 0 * w, 0 * w], 1)
    return form


def hood(rig):
    """A deep pointed hood with a torn cape and a cloak below it."""
    c = rig.at["head"] + vec(0, 0.078, 0)
    shell = _hood_shell(c)
    owners = {"head": 0.8, "neck": 0.2}
    forms = [solid(rig, sheet(shell, 10, 17, 0.007), owners, _hood_paint(c))]
    hem = ([(*shell(u, 0), 0.008) for u in np.linspace(1, 0.05, 7)]
           + [(*shell(u, 1), 0.008) for u in np.linspace(0.05, 1, 7)])
    forms.append(solid(rig, tube(hem, 20, 5), owners, _hood_hem, "hood-hem"))
    forms += flame(rig, 1.35, _brow(rig) + vec(0, 0.002, 0.012))
    cape = _cape(rig)
    return forms + [cape] + cloak(rig, cloth(CLOTH * 1.1, HEM, 374, 260, 0.5, (0.8, 1.0)))


def _crown_wisp(texel):
    fade = (0.95 - 0.4 * smoothstep(0.5, 1, texel.u))[:, None]
    return dict(c=DEEP, r=0.6, glow=mix(ICE, COLD, smoothstep(0.05, 0.5, texel.u)) * fade)


def _collar_leaf():
    metal = plate(9)

    def paint(texel):
        painted = metal(texel)
        return dict(painted, c=mix(painted["c"], GOLD, smoothstep(0.66, 0.95, texel.u)))

    return paint


def crown(rig):
    """A broken gold crown, standing leaves behind the skull and the right pauldron."""
    c = rig.at["head"] + vec(0, 0.112, -0.006)
    gold = rim(380, GOLD, 0.3)
    count = 9
    heights = [0.118, 0.066, 0.105, 0.04, 0.092, 0.098, 0.06, 0.11, 0.07]

    def at(a):
        return c + vec(0.069 * math.sin(a), 0, 0.074 * math.cos(a))

    forms = [ring(rig, c, (0, 1, 0), 0.072, 0.0165, 0.0052, "head", gold, sides=16, sect=4)]
    forms += [ring(rig, c + vec(0, 0.016 * e, 0), (0, 1, 0), 0.074, 0.0035, 0.0045, "head", gold, "crown-hoop",
                   sides=13) for e in (-1, 1)]

    def leaf(texel):
        painted = gold(texel)
        painted["c"] = mix(vec(0.085, 0.062, 0.038), painted["c"], smoothstep(0.05, 0.5, texel.u))
        return painted

    for i in range(count):
        a = 2 * np.pi * i / count
        shape = blade(at(a) + vec(0, 0.008, 0), (math.sin(a) * 0.2, 1, math.cos(a) * 0.2),
                      (math.cos(a), 0, -math.sin(a)), heights[i], 0.03, 0.34, rows=4, sides=4,
                      wide=((0, 0.55), (0.35, 1.0), (0.7, 0.55)))
        forms.append(solid(rig, shape, "head", leaf, "crown-leaf"))
    # standing leaves behind the skull
    for i, a in enumerate(np.radians([-112, -78, -42, 0, 42, 78, 112])):
        shape = blade((0.098 * math.sin(a), 0.972, -0.018 - 0.062 * math.cos(a)),
                      (math.sin(a) * 0.42, 1, -0.3 * math.cos(a)), (math.cos(a), 0, math.sin(a)),
                      (0.15, 0.2, 0.235, 0.215, 0.235, 0.2, 0.15)[i], 0.064, 0.16, rows=5, sides=4,
                      wide=((0, 0.7), (0.4, 1.0), (0.75, 0.6)))
        forms.append(solid(rig, shape, "chest", _collar_leaf(), "collar-leaf"))
    # cold light licks up inside the crown: seen from behind too
    for a, h in ((math.pi, 0.084), (math.pi - 1.15, 0.066), (math.pi + 1.15, 0.066)):
        b = c + vec(0.05 * math.sin(a), 0.012, 0.054 * math.cos(a))
        tongue = [(*b, 0.0078, 0.0055),
                  (*b + vec(0.004 * math.sin(a), h * 0.45, 0.004 * math.cos(a)), 0.0112, 0.007),
                  (*b + vec(0.016 * math.sin(a), h, 0.016 * math.cos(a)), 0.001, 0.001)]
        shape = tube(tongue, 4, 5, up=(math.sin(a), 0.2, math.cos(a)), point=True)
        forms.append(solid(rig, shape, "head", _crown_wisp, "wisp"))
    return forms + pauldron(rig, -1, 0.95)


def mantle(rig):
    """A wine-red cloak."""
    return cloak(rig, cloth(CLOTH2 * 1.1, WINE, 375, 260, 0.45, (0.84, 1.0)), 0.108, 0.1, 9, tear=0.2)


def _finish(parts):
    """The plain form keeps the authored rest height to the last bit: the game takes the size from it."""
    for forms in parts.values():
        for form in forms:
            form["P"][:, 1] = np.maximum(form["P"][:, 1], 0)
    skull_form = parts["body"][0]
    top = skull_form["P"][:, 1].max()
    skull_form["P"][np.abs(skull_form["P"][:, 1] - top) < 1e-09, 1] = HEIGHT
    lowest = min(parts["body"], key=lambda f: f["P"][:, 1].min())
    lowest["P"][lowest["P"][:, 1] < lowest["P"][:, 1].min() + 1e-09, 1] = 0.0


def build(rig, clips, looks):
    """The model's bytes. `rig` is on the skeleton's clip file; `clips` {name: Glb} replaces clips of that file.

    With `looks` the parts of the four looks and every movement come with it."""
    body = skull(rig) + cage(rig) + hips(rig) + limbs(rig) + sword(rig)
    if looks:
        makers = dict(flame=flame, tabard=tabard, harness=harness, helm=helm, shield=shield, hood=hood, crown=crown,
                      mantle=mantle)
        parts = {"body": body, **{"look-" + name: make(rig) for name, make in makers.items()}}
    else:
        parts = dict(body=body + flame(rig) + tabard(rig) + harness(rig))
    _finish(parts)
    out, texels = _atlas.assemble(parts)
    textures = _atlas.paint(out, texels, directions=48)
    moves = [(clips.get(a["name"], rig.glb), a["name"], a["name"]) for a in rig.glb.doc["animations"]
             if looks or a["name"] in SIX]
    return _atlas.write(rig, "skeleton", out, textures, moves, (160, 80, 48))
