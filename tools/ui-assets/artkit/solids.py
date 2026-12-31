"""Solid forms as charts: prisms, lofts, tubes and spikes."""
from __future__ import annotations


def prism(name, material, outline, origin, ex, ey, thick, weights, *, bulge=0., layer=0):
    raise NotImplementedError("artkit: prism")


def loft(name, material, sections, weights, *, layer=0, caps=True):
    raise NotImplementedError("artkit: loft")


def tube(name, material, path, radii, weights, *, sides=8, layer=0):
    raise NotImplementedError("artkit: tube")


def spike(name, material, base, direction, radius, length, weights, *, sides=3, layer=0):
    raise NotImplementedError("artkit: spike")
