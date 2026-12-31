"""The body form as a distance field, weights and triangles."""
from __future__ import annotations


def load_body_form():
    raise NotImplementedError("artkit: load_body_form")


def body_field(form, parts=None):
    raise NotImplementedError("artkit: body_field")


def body_weights(form, points):
    raise NotImplementedError("artkit: body_weights")


def body_mesh(form):
    raise NotImplementedError("artkit: body_mesh")
