"""Contract ActorLook: how the game shades an actor, for Python tools. Forwards to enginelook.py.

NumPy only. Arrays hold N points; colours are linear game values.
"""
from __future__ import annotations

from typing import NamedTuple

import numpy as np

from contracts._forward import target


def _to(name: str):
    return target("enginelook", "actor_look", name)


Vec3 = tuple[float, float, float]
Array = np.ndarray


class PointLight(NamedTuple):
    position: Vec3
    colour: Vec3
    radius: float


class Light(NamedTuple):
    name: str
    exposure: float
    ambient_sky: Vec3
    ambient_ground: Vec3
    ambient_scale: float
    floor: float
    sun_direction: Vec3
    sun_colour: Vec3            # colour times strength
    moon_direction: Vec3
    moon_colour: Vec3
    points: tuple[PointLight, ...]


class Tint(NamedTuple):
    primary: Vec3
    accent: Vec3


NEUTRAL = Tint((1.0, 1.0, 1.0), (1.0, 1.0, 1.0))


class Surface(NamedTuple):
    albedo: Array               # (N,3), before the tint
    normal: Array               # (N,3)
    position: Array             # (N,3), rig units
    occlusion: Array            # (N,)
    roughness: Array            # (N,)
    metal: Array                # (N,)
    trim: Array                 # (N,)
    glow: Array | None


class Material(NamedTuple):     # one row of the material table in actor_asset.json
    kind: str
    albedo: Vec3 | None
    metal: float
    roughness: float
    roughness_range: tuple[float, float]
    trim: float


def lights() -> dict[str, Light]:
    """"neutral", "day", "night", "torch", "brazier". `day` is the game's noon; `neutral` is fixed for good."""
    return _to("lights")()


def shade(surface: Surface, view: Array, light: Light, *, tint: Tint = NEUTRAL, flash: float = 0.0,
          rim: Vec3 = (0, 0, 0), sun_visibility: Array | float = 1.0) -> Array:
    """(N,3), what the screen shows, 0..1. Pure; ValueError for shapes that do not match, numbers that are not finite,
    and an unknown name."""
    return _to("shade")(surface, view, light, tint=tint, flash=flash, rim=rim, sun_visibility=sun_visibility)


def ground(light: Light, albedo: Vec3 = (.20, .19, .15)) -> Vec3:
    return _to("ground")(light, albedo)


def material(kind: str) -> Material:
    """The row of the material table in actor_asset.json."""
    return _to("material")(kind)


def tint(tier: str | None) -> Tint:
    """The row under `tints`; None = NEUTRAL (body, villagers, drops)."""
    return _to("tint")(tier)


def tinted(albedo: Array, trim: Array, tint: Tint) -> Array:
    """The albedo with the tint and its ceiling; `shade` calls it."""
    return _to("tinted")(albedo, trim, tint)


def material_report(surface: Surface, rgb: Array, *, ground: Vec3, edge: Array) -> dict[str, float]:
    """The numbers by which materials are judged; `edge` is (N,) bool, the pixel touches the ground. A pixel's kind is
    the row whose metalness, roughness and albedo before the tint it fits; one that fits none counts for no kind."""
    return _to("material_report")(surface, rgb, ground=ground, edge=edge)
