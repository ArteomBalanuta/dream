"""What the surfaces are made of. Each function gives a paint function: it takes what a texel sees and returns colour
c, roughness r, metal m, glow and an extra share of occlusion ao.

Colours are linear and at or below .42; no light is painted in, only wear: creases gather dirt, ridges are rubbed bare.
"""
import numpy as np

from enemies._form import fbm, mix, noise, smoothstep, strands, vec
from enemies._rig import unit

BONE, OLD, DEEP = vec(0.4, 0.36, 0.285), vec(0.215, 0.17, 0.118), vec(0.03, 0.02, 0.02)
IRON, RUST, EDGE = vec(0.105, 0.1, 0.105), vec(0.15, 0.08, 0.048), vec(0.3, 0.29, 0.275)
LINEN, LINEN2 = vec(0.29, 0.262, 0.215), vec(0.12, 0.098, 0.076)
FLESH = vec(0.115, 0.034, 0.028)


def crack(points, frequency, seed, width=0.05):
    """Thin broken lines: 1 on the line."""
    wobble = np.stack([noise(points, frequency * 1.7, seed + 9 + i) - 0.5 for i in range(3)], 1)
    moved = points + 0.35 / frequency * wobble
    off = np.abs(fbm(moved, frequency, seed, 2) - 0.5)
    return smoothstep(width, width * 0.25, off) * smoothstep(0.42, 0.58, noise(points, frequency * 0.6, seed + 5))


def bone(seed=0, light=1.0, stain=1.0, grain=(0, 0, 1)):
    """The bone of a body: grain, cracks, dirt in the creases."""

    def paint(texel):
        position, normal = texel.position, texel.normal
        ridge = texel.ridge(0.005)
        blot = fbm(position, 30, seed + 1)
        lines = strands(position, np.broadcast_to(unit(vec(*grain)), position.shape), 260, seed + 2, 0.03)
        age = smoothstep(0.5, 0.78, blot) * 0.75 * stain + smoothstep(0.15, -0.8, normal[:, 1]) * 0.45
        colour = mix(BONE, OLD, np.clip(age, 0, 0.95))
        colour = colour * (0.8 + 0.36 * lines)[:, None]
        broken = crack(position, 26, seed + 3)
        colour = mix(colour, DEEP * 2, broken * 0.75)
        colour = mix(colour, OLD * 0.45, smoothstep(0.0, -0.35, ridge) * 0.85)
        colour = mix(colour, np.minimum(BONE * 1.06, 0.42), smoothstep(0.1, 0.5, ridge) * 0.5)
        return dict(c=colour * light, r=np.clip(0.46 + 0.18 * blot + 0.2 * broken, 0, 1), m=0.0)

    return paint


def shaft(seed=0, tip=0.25, root=0.0, ring=0.0):
    """Bone of tubes and blades: dirty at its root, pale along the middle; u runs along it."""

    def paint(texel):
        u, v = texel.u, texel.v * 2 * np.pi
        coil = np.stack([u * 5, np.cos(v), np.sin(v)], 1)
        blot = fbm(coil, 2.2, seed + 1)
        lines = noise(np.stack([u * 2, np.cos(v) * 6, np.sin(v) * 6], 1), 3.0, seed + 2)
        colour = mix(BONE, OLD, smoothstep(0.45, 0.8, blot) * 0.8) * (0.8 + 0.36 * lines)[:, None]
        colour = mix(colour, OLD * 0.45, smoothstep(0.34, 0.0, u) * (0.25 + root))
        colour = mix(colour, OLD * 0.7, smoothstep(1 - tip, 1.0, u) * 0.55)
        broken = (smoothstep(0.05, 0.01, np.abs(fbm(coil + 4, 3.0, seed + 4, 2) - 0.5))
                  * smoothstep(0.45, 0.6, noise(coil, 1.5, seed + 6)))
        colour = mix(colour, DEEP * 2, broken * 0.6)
        if ring:
            bands = smoothstep(0.3, 0.9, np.sin(u * ring) * 0.5 + 0.5)
            colour = mix(colour, OLD * 0.5, bands * 0.55 * smoothstep(1.0, 0.6, u))
        return dict(c=colour, r=np.clip(0.44 + 0.16 * blot, 0, 1), m=0.0, ao=0.55 + 0.45 * smoothstep(0.0, 0.3, u))

    return paint


def iron(seed=0, base=IRON, rust=RUST, much=0.5, bright=EDGE):
    """Beaten iron: rust in blots and runs, rubbed bright on the ridges."""

    def paint(texel):
        position = texel.position
        blot = fbm(position, 26, seed + 1)
        run = strands(position, np.broadcast_to(vec(0, 1, 0), position.shape), 90, seed + 2, 0.08)
        rusted = smoothstep(0.62 - 0.3 * much, 0.8 - 0.3 * much, blot * 0.65 + run * 0.35)
        pit = noise(position, 170, seed + 3)
        colour = mix(base, rust, rusted) * (0.75 + 0.5 * pit)[:, None]
        edge = np.minimum(np.minimum(texel.v, 1 - texel.v) * 2.0, np.minimum(texel.u, 1 - texel.u))
        worn = smoothstep(0.05, 0.0, edge) * (0.35 + 0.65 * noise(position, 60, seed + 4)) * (texel.field is None)
        colour = mix(colour, bright, worn * 0.6)
        slant = np.broadcast_to(unit(vec(0.3, 1, 0.5)), position.shape)
        scratch = smoothstep(0.7, 0.78, strands(position, slant, 150, seed + 6, 0.05))
        colour = mix(colour, bright, scratch * 0.35 * (1 - rusted))
        return dict(c=colour, r=0.4 + 0.36 * rusted + 0.08 * pit, m=0.88 - 0.62 * rusted)

    return paint


def rim(seed=0, base=EDGE, much=0.35):
    """A rolled edge of metal, brighter than its plate."""

    def paint(texel):
        blot = fbm(texel.position, 40, seed)
        rusted = smoothstep(0.7 - much * 0.4, 0.88 - much * 0.4, blot)
        speck = (0.82 + 0.3 * noise(texel.position, 150, seed + 1))[:, None]
        return dict(c=mix(base, RUST, rusted) * speck, r=0.34 + 0.35 * rusted, m=0.92 - 0.6 * rusted)

    return paint


def leather(colour=vec(0.085, 0.05, 0.034), seed=0):
    """Cracked leather."""

    def paint(texel):
        blot = fbm(texel.position, 45, seed)
        broken = crack(texel.position, 55, seed + 2, 0.07)
        shaded = mix(colour * 0.7, colour * 1.35, blot)
        return dict(c=mix(shaded, colour * 0.35, broken * 0.7), r=0.52 + 0.14 * blot, m=0.0)

    return paint


def cloth(colour, hem, seed=0, weave=420, worn=0.5, tail=(0.8, 0.99)):
    """Woven stuff: threads, folds rubbed pale, a dirty torn hem. u runs down."""

    def paint(texel):
        position = texel.position
        blot = fbm(position, 24, seed + 1)
        flat = position[:, 2] * 0
        thread = (noise(np.stack([texel.u * weave, texel.v * 24, flat], 1), 1.0, seed + 2) * 0.5
                  + noise(np.stack([texel.u * 24, texel.v * weave, flat], 1), 1.0, seed + 3) * 0.5)
        woven = mix(colour * 1.15, colour * 0.5, smoothstep(0.3, 0.8, blot)) * (0.72 + 0.56 * thread)[:, None]
        woven = mix(woven, hem, smoothstep(*tail, texel.u + 0.1 * (blot - 0.5)) * 0.85)
        stain = smoothstep(0.6, 0.74, fbm(position, 11, seed + 7))
        return dict(c=mix(woven, woven * 0.45, stain * worn), r=0.95, m=0.0)

    return paint
