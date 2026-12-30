"""The human body as one distance field, in model units: +Y up, +Z forward, +X the figure's left.

A field maps (N,3) points to (N,) distances, negative inside. The right arm and leg are the mirrored left ones.
Nothing here opens a file or draws a random number: the same rig gives the same body.
"""
from __future__ import annotations

from typing import Callable, Mapping

import numpy as np

Field = Callable[[np.ndarray], np.ndarray]

LIMB_BLEND = 0.02      # between a limb and the trunk: small, so armpit and crotch stay open
CROWN = 2.6805         # top of the hair; the drawn scale depends on it
GRIP_RADIUS = 0.026    # of what the fist closes round
HEEL_Z, TOE_Z = -0.10, 0.22


def _v(*values: float) -> np.ndarray:
    return np.array(values, float)


def _length(q: np.ndarray) -> np.ndarray:
    return np.sqrt(np.einsum("...i,...i->...", q, q))


def cone(p, a, b, ra: float, rb: float) -> np.ndarray:
    """A round stick from a to b whose radius runs from ra to rb."""
    ab = b - a
    t = np.clip((p - a) @ ab / (ab @ ab), 0.0, 1.0)
    return _length(p - a - t[..., None] * ab) - (ra + (rb - ra) * t)


def ellipsoid(p, centre, radii) -> np.ndarray:
    q = (p - centre) / radii
    k0 = _length(q)
    k1 = _length(q / radii)
    return k0 * (k0 - 1.0) / np.maximum(k1, 1e-9)


def smin(a: np.ndarray, b: np.ndarray, k: float) -> np.ndarray:
    """Smooth union: the two surfaces are joined by a fillet of blend radius k."""
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b + (a - b) * h - k * h * (1.0 - h)


def _joints(rig: Mapping) -> dict[str, np.ndarray]:
    return {j["name"]: _v(*j["at"]) for j in rig["joints"]}


def _grip(rig: Mapping) -> np.ndarray:
    return next(_v(*s["at"]) for s in rig["sockets"] if s["name"] == "grip-l")


# ------------------------------------------------------------------ trunk, neck, head

def _trunk_shapes(p: np.ndarray) -> np.ndarray:
    d = ellipsoid(p, _v(0, 1.33, -0.005), _v(0.19, 0.17, 0.14))                      # hips
    d = smin(d, ellipsoid(p, _v(0, 1.55, 0), _v(0.152, 0.22, 0.116)), 0.085)          # waist, about .30 wide
    d = smin(d, ellipsoid(p, _v(0, 1.84, 0.005), _v(0.195, 0.235, 0.15)), 0.08)      # chest
    return smin(d, cone(p, _v(-0.185, 2.0, -0.015), _v(0.185, 2.0, -0.015), 0.08, 0.08), 0.08)   # shoulder girdle


def _neck_shapes(p: np.ndarray) -> np.ndarray:
    d = cone(p, _v(0, 2.04, -0.02), _v(0, 2.36, -0.005), 0.09, 0.07)
    for side in (1.0, -1.0):                                                          # the slope into the shoulders
        d = smin(d, cone(p, _v(0.035 * side, 2.17, -0.025), _v(0.17 * side, 2.045, -0.02), 0.042, 0.04), 0.05)
    return d


def _head_shapes(p: np.ndarray) -> np.ndarray:
    m = p.copy()
    m[..., 0] = np.abs(m[..., 0])                                                     # the face is symmetric
    d = ellipsoid(p, _v(0, 2.490, -0.004), _v(0.106, 0.174, 0.128))                   # skull
    d = smin(d, ellipsoid(p, _v(0, 2.405, 0.028), _v(0.082, 0.082, 0.096)), 0.04)     # jaw and chin
    d = smin(d, ellipsoid(m, _v(0.052, 2.455, 0.074), _v(0.034, 0.03, 0.036)), 0.03)  # cheekbones
    d = smin(d, cone(m, _v(0.0, 2.522, 0.108), _v(0.062, 2.516, 0.088), 0.017, 0.015), 0.025)   # brow
    eye = ellipsoid(m, _v(0.042, 2.486, 0.136), _v(0.027, 0.018, 0.019))
    d = -smin(-d, eye, 0.016)                                                         # eye sockets
    d = smin(d, cone(p, _v(0, 2.492, 0.112), _v(0, 2.446, 0.134), 0.013, 0.018), 0.018)          # nose
    d = smin(d, ellipsoid(m, _v(0.104, 2.470, -0.012), _v(0.018, 0.038, 0.028)), 0.014)          # ears
    hair = ellipsoid(p, _v(0, CROWN - 0.172, -0.010), _v(0.113, 0.172, 0.135))
    line = 2.505 + 0.55 * p[..., 2]                                                   # hairline: high in front, low behind
    return smin(d, np.maximum(hair, (line - p[..., 1]) * 0.9), 0.012)


def _trunk(p: np.ndarray) -> np.ndarray:
    d = smin(_trunk_shapes(p), _neck_shapes(p), 0.05)
    return smin(d, _head_shapes(p), 0.03)


# ------------------------------------------------------------------ left arm and hand

def _arm_shapes(p: np.ndarray, j: Mapping[str, np.ndarray]) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Shoulder mass, upper arm, forearm."""
    sh, el, wr = j["upperarm-l"], j["forearm-l"], j["hand-l"]
    shoulder = ellipsoid(p, sh + _v(0.015, -0.03, 0), _v(0.09, 0.125, 0.093))
    upper = cone(p, sh, el, 0.076, 0.057)
    fore = smin(cone(p, el, wr, 0.053, 0.038), ellipsoid(p, el * 0.72 + wr * 0.28, _v(0.061, 0.14, 0.065)), 0.04)
    return shoulder, upper, fore


def _hand(p: np.ndarray, j: Mapping[str, np.ndarray], grip: np.ndarray) -> np.ndarray:
    """A fist round a grip that runs along Z. The fingers curl from the back of the hand under the grip and the thumb
    lies over it. The side towards the body stays open by the width of the grip, since each part of the body form is
    one stack of rings and a stack cannot hold a hole."""
    wr = j["hand-l"]
    gx, gy = grip[0], grip[1]
    d = cone(p, wr, _v(gx + 0.026, gy + 0.062, 0.040), 0.037, 0.034)                          # heel of the hand
    d = smin(d, ellipsoid(p, _v(gx + 0.032, gy + 0.048, 0.044), _v(0.030, 0.064, 0.052)), 0.02)      # back of the hand
    # four fingers: an arc round the grip in the XY plane, as wide as the palm in Z, with rounded edges
    x, y, z = p[..., 0] - gx, p[..., 1] - gy, p[..., 2]
    start, end = np.radians(80.0), np.radians(-178.0)
    angle = np.arctan2(y, x)
    angle = np.where(angle > np.radians(130.0), angle - 2.0 * np.pi, angle)
    near = np.clip(angle, end, start)
    ring = 0.0455
    off = np.hypot(x - ring * np.cos(near), y - ring * np.sin(near))
    round_ = 0.011
    a = off - 0.0195 + round_
    b = np.abs(z - 0.050) - 0.047 + round_
    fingers = np.hypot(np.maximum(a, 0), np.maximum(b, 0)) + np.minimum(np.maximum(a, b), 0) - round_
    for groove in (0.027, 0.050, 0.073):                                                             # between the fingers
        fingers = fingers + 0.0035 * np.exp(-((z - groove) / 0.0065) ** 2)
    d = smin(d, fingers, 0.012)
    thumb = cone(p, _v(gx + 0.030, gy + 0.060, 0.072), _v(gx + 0.004, gy + 0.050, 0.096), 0.026, 0.020)
    thumb = smin(thumb, cone(p, _v(gx + 0.004, gy + 0.050, 0.096), _v(gx - 0.030, gy + 0.046, 0.086), 0.020, 0.016), 0.008)
    d = smin(d, thumb, 0.012)
    hole = np.hypot(np.maximum(p[..., 0] - gx, 0.0), p[..., 1] - gy)                  # the grip and its way out
    return np.maximum(d, GRIP_RADIUS - hole)


def _arm(p: np.ndarray, j: Mapping[str, np.ndarray], grip: np.ndarray) -> np.ndarray:
    shoulder, upper, fore = _arm_shapes(p, j)
    d = smin(shoulder, upper, 0.05)
    d = smin(d, fore, 0.03)
    return smin(d, _hand(p, j, grip), 0.012)


# ------------------------------------------------------------------ left leg and boot

def _leg_shapes(p: np.ndarray, j: Mapping[str, np.ndarray]) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Thigh, shin with the boot's cuff, foot in its boot."""
    hip, knee, ankle = j["thigh-l"], j["shin-l"], j["foot-l"]
    thigh = cone(p, hip + _v(0.012, 0.02, 0), knee, 0.116, 0.068)
    calf = ellipsoid(p, _v(0.148, 0.56, -0.032), _v(0.070, 0.17, 0.078))
    shin = smin(cone(p, knee, ankle, 0.062, 0.046), calf, 0.05)
    axis = ankle - knee
    top, low = knee + axis * 0.70, knee + axis * 0.86                                  # the cuff, below the calf
    shin = smin(shin, cone(p, top, low, 0.070, 0.062), 0.016)
    foot = ellipsoid(p, _v(0.157, 0.085, -0.035), _v(0.052, 0.085, -0.035 - HEEL_Z))
    foot = smin(foot, ellipsoid(p, _v(0.158, 0.028, -0.030), _v(0.054, 0.045, -0.030 - HEEL_Z)), 0.02)    # heel
    foot = smin(foot, ellipsoid(p, _v(0.168, 0.048, 0.080), _v(0.061, 0.056, TOE_Z - 0.080)), 0.045)      # instep, toes
    foot = smin(foot, cone(p, ankle, _v(0.157, 0.09, -0.025), 0.052, 0.055), 0.04)
    z = p[..., 2]
    foot = np.maximum.reduce([foot, -p[..., 1], HEEL_Z - z, z - TOE_Z])                # sole, heel and toe tip
    return thigh, shin, foot


def _leg(p: np.ndarray, j: Mapping[str, np.ndarray]) -> np.ndarray:
    thigh, shin, foot = _leg_shapes(p, j)
    return np.maximum(smin(smin(thigh, shin, 0.04), foot, 0.03), -p[..., 1])


# ------------------------------------------------------------------ the body

_FLIP = np.array([-1.0, 1.0, 1.0])


def parts(rig: Mapping) -> dict[str, Field]:
    """The five fields the body is joined from, for telling which of them a point of the skin belongs to."""
    j, grip = _joints(rig), _grip(rig)
    return {
        "trunk": _trunk,
        "arm-l": lambda p: _arm(p, j, grip),
        "arm-r": lambda p: _arm(p * _FLIP, j, grip),
        "leg-l": lambda p: _leg(p, j),
        "leg-r": lambda p: _leg(p * _FLIP, j),
    }


def body(rig: Mapping) -> Field:
    """The whole body: negative inside."""
    fields = list(parts(rig).values())

    def field(p: np.ndarray) -> np.ndarray:
        d = fields[0](p)
        for other in fields[1:]:
            d = smin(d, other(p), LIMB_BLEND)
        return d

    return field


def segments(rig: Mapping) -> dict[str, Field]:
    """The shapes each part of the body form stands for, the left ones for limbs."""
    j, grip = _joints(rig), _grip(rig)
    return {
        "torso": _trunk_shapes,
        "neck": _neck_shapes,
        "head": _head_shapes,
        "shoulder-l": lambda p: _arm_shapes(p, j)[0],
        "upperarm-l": lambda p: _arm_shapes(p, j)[1],
        "forearm-l": lambda p: _arm_shapes(p, j)[2],
        "hand-l": lambda p: _hand(p, j, grip),
        "thigh-l": lambda p: _leg_shapes(p, j)[0],
        "shin-l": lambda p: _leg_shapes(p, j)[1],
        "foot-l": lambda p: _leg_shapes(p, j)[2],
    }
