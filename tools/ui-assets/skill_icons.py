"""Icons of the eight new skills, 32x32 u, drawn with the relief, light and materials of gen_hud.py.

`draw` gives one icon as a float sprite that uiart.Atlas takes as it is. The key digit of the quickbar covers
the upper left corner, so no icon has its main shape there.
"""
from __future__ import annotations

import importlib
import math

import numpy as np

import forge
import uiart as U

NAMES = ("skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
         "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry")
# The step between the colour levels kept, which holds the eight to their share of the HUD sheet.
_STEP = 8


def draw(name, kit=None):
    """Float RGBA of 32x32 u at kit.PPU px/u; the same bytes for the same name. kit is the module gen_hud."""
    paint = _PAINTERS[name]
    kit = kit or importlib.import_module("gen_hud")
    r = kit.BarRelief(32, 32, "iron.black", 0.0)
    emit, finish = paint(r, kit)
    return _coarsen(kit._lit(r, name, emit=emit, **finish))


# helpers ------------------------------------------------------------------------------


def _coarsen(img):
    """The same picture in fewer colour levels: flat over each atlas pixel, so the atlas keeps these very bytes."""
    px = U.downsample(img).astype(int)
    px = np.minimum((px + _STEP // 2) // _STEP * _STEP, 255).astype(np.float32) / 255
    return np.repeat(np.repeat(px, U.SS, axis=0), U.SS, axis=1)


def _polar(cx, cy, radius, degrees):
    """A point on a circle; 0 degrees points right, 90 down."""
    a = math.radians(degrees)
    return cx + radius * math.cos(a), cy + radius * math.sin(a)


def _arc(cx, cy, radius, a0, a1, n=16):
    return [_polar(cx, cy, radius, a) for a in np.linspace(a0, a1, n)]


def _glow(r, pts, width, colour, fade=None):
    """Emission along a polyline: a soft band, optionally scaled by a map over the canvas."""
    off = width - forge.Capsule(pts, width).sdf(r.xu, r.yu)
    band = np.exp(-(off / width) ** 2)
    if fade is not None:
        band = band * fade
    return (band[..., None] * np.array(colour, np.float32)).astype(np.float32)


def _top(r, x, y):
    return float(r.h[int(y * r.H_px / r.h_u), int(x * r.W_px / r.w_u)])


# the eight ------------------------------------------------------------------------------


def _whirlwind(r, kit):
    # two curved blades, one behind the other round a circle, each dragging a pale trail
    c = (16.5, 16.5)
    for turn in (0, 180):
        outer = [_polar(*c, 11.6 - 1.6 * t, turn - 70 + 125 * t) for t in np.linspace(0, 1, 14)]
        inner = [_polar(*c, 10.0 - 4.6 * math.sin(math.pi * min(t * 1.15, 1.0)) ** 0.8, turn - 70 + 125 * t)
                 for t in np.linspace(0.86, 0.06, 12)]
        tip = _polar(*c, 11.9, turn - 82)
        r.plate(kit.P_([tip] + outer + inner), z=0.6, bevel=1.5, profile="chamfer", rise=0.8,
                mat="steel.armour", tint=(1.25, 1.35, 1.45))
        r.sweep([_polar(*c, 9.4, turn + 52), _polar(*c, 7.4, turn + 66)], 1.15, 0.9, mat="iron.warm", tint=(3.6, 2.2, 1.3), step_px=2.0)
        r.sweep(_arc(*c, 12.6, turn + 66, turn + 108), list(np.linspace(0.75, 0.25, 16)), 0.4,
                mat="ivory", tint=(0.52, 0.70, 0.95), step_px=2.0)
    r.dome(*c, 1.7, z=0.6, mat="brass", seed="whirlwind.hub", collar=False)
    return None, dict(wear=0.24, grime=0.5, rust=0.04, dust=0.02, detail=0.7, exposure=0.68)


def _leap_slam(r, kit):
    # a leather boot coming down, toe to the right, over an arc of cracked ground
    leather = dict(mat="iron.warm", tint=(5.0, 2.9, 1.5))
    boot = [(13.2, 3.4), (20.6, 3.4), (20.4, 12.0), (22.6, 14.6), (27.0, 16.0), (28.6, 18.6), (28.2, 21.0),
            (12.4, 21.0), (12.0, 15.0), (13.6, 10.0)]
    r.plate(kit.P_(boot), z=0.5, bevel=2.2, profile="rolled", rise=0.7, wobble=0.08, nick=0.02, seed="leap.boot", **leather)
    r.plate(kit.P_([(12.6, 3.0), (21.2, 3.0), (21.2, 6.6), (12.6, 6.6)]), z=1.4, bevel=0.9, profile="rolled", rise=0.6,
            mat="iron.warm", tint=(6.6, 4.0, 2.0))
    r.plate(kit.P_([(11.8, 19.8), (28.8, 19.8), (28.4, 22.8), (11.8, 22.8)]), z=1.1, bevel=0.8, profile="chamfer", rise=0.7,
            mat="steel.armour", tint=(0.9, 0.75, 0.6))
    z = _top(r, 17.0, 12.0)
    for y in (10.2, 13.4):
        r.sweep([(13.8, y + 0.6), (19.6, y - 0.6)], 0.5, z + 0.3, mat="brass", step_px=2.0)
    dust = dict(mat="ivory", tint=(0.46, 0.38, 0.30))
    # the ground: an arc broken into four slabs, highest under the heel
    for a0, a1 in ((36, 60), (67, 86), (93, 114), (121, 144)):
        r.sweep(_arc(19.5, 5.0, 23.4, a0, a1), 1.0, 0.6, step_px=2.0, **dust)
    for pts in (((9.0, 24.4), (6.8, 22.4), (7.0, 20.6)), ((29.6, 23.6), (30.2, 21.0))):
        r.sweep(list(pts), 0.6, 0.5, step_px=2.0, **dust)
    return None, dict(wear=0.24, grime=0.7, rust=0.08, dust=0.08, detail=0.9, exposure=0.66)


def _ground_slam(r, kit):
    # a hammer head driven down to the left, and a crack with ember in it running away to the right
    r.sweep([(14.0, 15.4), (27.6, 3.6)], 1.25, 0.9, mat="iron.warm", tint=(4.2, 2.5, 1.4), step_px=2.0)
    head = [(3.6, 16.6), (10.8, 8.6), (13.2, 10.8), (14.8, 10.0), (19.0, 14.6), (17.8, 16.0), (19.8, 18.2), (12.6, 26.0)]
    r.plate(kit.P_(head), z=1.0, bevel=2.0, profile="chamfer", rise=0.8, mat="steel.armour", tint=(0.88, 0.85, 0.86), nick=0.03, seed="slam.head")
    z = _top(r, 11.6, 17.4)
    r.sweep([(7.0, 13.6), (15.8, 22.0)], 0.7, z + 0.1, mat="brass", step_px=2.0)
    crack = [(12.0, 27.6), (17.0, 25.4), (19.6, 28.0), (23.4, 24.8), (25.8, 26.6), (30.2, 23.0)]
    r.sweep(crack, list(np.linspace(1.9, 0.7, len(crack))), 0.3, mat="iron.warm", tint=(2.4, 1.2, 0.7), step_px=2.0)
    fork = [(23.4, 24.8), (24.6, 21.0), (27.4, 19.6)]
    r.sweep(fork, 0.7, 0.3, mat="iron.warm", tint=(2.4, 1.2, 0.7), step_px=2.0)
    emit = _glow(r, crack, 0.55, (0.75, 0.17, 0.02)) + _glow(r, fork, 0.35, (0.45, 0.09, 0.01))
    return emit * (r.a > 0.5)[..., None], dict(wear=0.26, grime=0.7, rust=0.1, dust=0.04, detail=0.9, exposure=0.60)


def _dash_strike(r, kit):
    # a sword lying flat, point to the right, three lines of speed behind it
    steel = dict(mat="steel.armour", tint=(1.25, 1.5, 1.8))
    r.plate(kit.P_([(13.0, 13.8), (25.0, 14.0), (31.0, 17.0), (25.0, 20.0), (13.0, 20.2)]), z=0.6, bevel=3.0,
            profile="chamfer", rise=0.5, **steel)
    r.sweep([(13.0, 17.0), (26.0, 17.0)], 0.5, 1.9, step_px=2.0, **steel)
    r.sweep([(12.4, 10.6), (12.4, 23.4)], 1.15, 1.4, mat="brass", step_px=2.0)
    r.sweep([(6.8, 17.0), (12.0, 17.0)], 1.35, 1.0, mat="iron.warm", tint=(3.6, 2.2, 1.3), step_px=2.0)
    r.dome(6.0, 17.0, 1.7, z=0.9, mat="brass", seed="dash.pommel", collar=False)
    cold = dict(mat="ivory", tint=(0.46, 0.70, 1.15))
    for x0, x1, y in ((3.0, 9.0, 12.4), (1.4, 3.2, 17.0), (3.0, 17.0, 25.2)):
        r.sweep([(x0, y), (x1, y)], [0.25, 0.9], 0.4, step_px=2.0, **cold)
    r.sweep([(15.0, 9.8), (24.0, 9.8)], [0.2, 0.75], 0.4, step_px=2.0, **cold)
    return None, dict(wear=0.18, grime=0.45, rust=0.0, dust=0.02, detail=0.6, exposure=0.55)


def _multishot(r, kit):
    # five arrows spread like a fan from one hand
    foot = (16.0, 30.0)
    for i, degrees in enumerate((-150, -120, -90, -60, -30)):
        reach = 20.0 if degrees == -90 else 18.4 if degrees in (-120, -60) else 16.0
        neck, tip = _polar(*foot, reach - 4.6, degrees), _polar(*foot, reach + 1.0, degrees)
        r.sweep([_polar(*foot, 2.0, degrees), neck], 0.62, 0.5 + 0.05 * i, mat="iron.warm", tint=(5.4, 3.2, 1.6), step_px=2.0)
        barbs = [_polar(*foot, reach - 5.4, degrees + side * 11.0) for side in (-1, 1)]
        r.plate(kit.P_([tip, barbs[1], neck, barbs[0]]), z=1.0, bevel=1.0, profile="chamfer", rise=0.8,
                mat="steel.armour", tint=(1.15, 1.15, 1.2))
    r.sweep(_arc(*foot, 5.4, -152, -28), 0.9, 1.1, mat="brass", step_px=2.0)
    return None, dict(wear=0.22, grime=0.55, rust=0.04, dust=0.03, detail=0.7, exposure=0.76)


def _falling_star(r, kit):
    # a dark rock with a burning tail, coming from the upper right
    head = (11.4, 20.8)
    for end, wide in (((29.4, 3.0), 3.6), ((30.0, 13.0), 1.6), ((19.6, 2.2), 1.6)):
        mid = ((head[0] + end[0]) / 2, (head[1] + end[1]) / 2)
        r.sweep([head, mid, end], [wide, wide * 0.6, 0.2], 0.2, mat="iron.warm", tint=(5.0, 2.0, 0.7), step_px=2.0)
    rock = [(4.6, 18.4), (8.0, 14.4), (13.4, 13.8), (17.8, 17.2), (18.6, 22.6), (15.0, 27.2), (9.4, 28.0), (5.0, 24.4)]
    r.plate(kit.P_(rock), z=3.0, bevel=3.4, profile="chamfer", rise=0.7, mat="stone", tint=(0.55, 0.48, 0.46),
            wobble=0.35, nick=0.08, wob_scale=3.0, seed="star.rock")
    for x, y, rad in ((9.0, 20.0, 1.6), (13.6, 23.6, 1.2), (12.8, 17.6, 0.9)):
        r.pocket(forge.Ellipse(x, y, rad, rad), depth=0.9, wall=0.6, seed=f"star.pit{rad}")
    tail = np.clip((r.yu - head[1]) / (3.0 - head[1]), 0, 1)
    emit = _glow(r, [head, (29.4, 3.0)], 1.1, (0.80, 0.24, 0.02), 1.0 - 0.8 * tail)
    # the fire shows on the tail and on the leading edge of the rock's far side, not over its face
    face = forge.Poly(rock).sdf(r.xu, r.yu)
    emit = emit * np.where(face > 0, 0.0, 1.0)[..., None]
    rim = np.exp(-((face - 0.6) / 0.6) ** 2) * np.clip(((r.xu - head[0]) - (r.yu - head[1])) / 8.0, 0, 1)
    emit = emit + rim[..., None] * np.array((0.9, 0.30, 0.03), np.float32)
    return (emit * (r.a > 0.5)[..., None]).astype(np.float32), dict(wear=0.2, grime=0.7, rust=0.0, dust=0.04, detail=1.0, exposure=0.82)


def _frost_nova(r, kit):
    # six spikes of ice from one centre
    c = (16.5, 16.5)
    ice = dict(mat="ivory", tint=(0.28, 0.66, 1.70))
    glow = np.zeros((r.H_px, r.W_px, 3), np.float32)
    for k in range(6):
        degrees = -90 + 60 * k
        tip = _polar(*c, 13.6, degrees)
        shoulders = [_polar(*c, 7.0, degrees + side * 15.0) for side in (-1, 1)]
        roots = [_polar(*c, 2.4, degrees + side * 30.0) for side in (-1, 1)]
        r.plate(kit.P_([roots[0], shoulders[0], tip, shoulders[1], roots[1]]), z=0.5, bevel=1.5, profile="chamfer", rise=0.9, **ice)
        glow = glow + _glow(r, [c, _polar(*c, 10.0, degrees)], 0.35, (0.02, 0.07, 0.16))
        r.sweep([_polar(*c, 8.6, degrees + 23.0), _polar(*c, 10.4, degrees + 30.0)], 0.55, 0.4, step_px=2.0, **ice)
    r.dome(*c, 3.0, z=1.2, mat="steel.armour", seed="nova.core", collar=False)
    return glow * (r.a > 0.5)[..., None], dict(wear=0.1, grime=0.3, rust=0.0, dust=0.0, detail=0.5, exposure=0.36)


def _war_cry(r, kit):
    # a brass horn raised to the upper right, two arcs of sound before its mouth
    spine = [(4.4, 20.6), (5.6, 25.0), (9.4, 26.6), (13.4, 24.8), (16.4, 20.6), (18.2, 17.4)]
    r.sweep(spine, [0.8, 1.2, 1.7, 2.4, 3.3, 4.4], 0.6, mat="brass", step_px=2.0)
    mouth = (19.2, 16.0)
    lip = [(mouth[0] - 3.9, mouth[1] - 3.0), (mouth[0] + 3.9, mouth[1] + 3.0)]
    r.sweep(lip, 1.3, 4.4, mat="brass", step_px=2.0)
    for i, rad in ((1, 2.0), (3, 3.1)):
        x, y = spine[i]
        r.sweep([(x - rad * 0.55, y - rad * 0.75), (x + rad * 0.55, y + rad * 0.75)], 0.6, 0.6 + rad, mat="iron.warm", step_px=2.0)
    r.sweep([(3.6, 18.6), (5.2, 20.2)], 1.0, 1.4, mat="iron.black", step_px=2.0)
    for radius, wide in ((7.0, 0.95), (11.4, 1.1)):
        r.sweep(_arc(*mouth, radius, -82, -22), wide, 0.5, mat="ivory", tint=(0.62, 0.13, 0.11), step_px=2.0)
    return None, dict(wear=0.3, grime=0.75, rust=0.12, dust=0.04, detail=0.9, exposure=0.64)


_PAINTERS = dict(zip(NAMES, (_whirlwind, _leap_slam, _ground_slam, _dash_strike, _multishot, _falling_star, _frost_nova, _war_cry)))
