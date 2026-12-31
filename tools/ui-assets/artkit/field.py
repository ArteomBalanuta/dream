"""Distance fields, negative inside, and the surface and gradient of one."""
from __future__ import annotations


def cone(a, b, ra, rb):
    raise NotImplementedError("artkit: cone")


def ellipsoid(centre, radii):
    raise NotImplementedError("artkit: ellipsoid")


def union(fields, blend):
    raise NotImplementedError("artkit: union")


def surface_nets(field, lo, hi, cell):
    raise NotImplementedError("artkit: surface_nets")


def gradient(field, points, step=2e-3):
    raise NotImplementedError("artkit: gradient")
