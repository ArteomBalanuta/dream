"""Finds the assets of the families, builds each in its own process and replaces the files atomically."""
from __future__ import annotations


def discover(root):
    raise NotImplementedError("artkit: discover")


def build(jobs, out_root, workers=None, *, write=True):
    raise NotImplementedError("artkit: build")


def fresh(family, name):
    raise NotImplementedError("artkit: fresh")


def build_tables(root, names, *, write=True):
    raise NotImplementedError("artkit: build_tables")
