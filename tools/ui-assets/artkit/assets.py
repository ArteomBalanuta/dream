"""Item and body files: the writers item_glb and body_glb and the reader read_asset."""
from __future__ import annotations


def item_glb(asset, rig, kind):
    raise NotImplementedError("artkit: item_glb")


def body_glb(asset, rig, regions):
    raise NotImplementedError("artkit: body_glb")


def read_asset(data):
    raise NotImplementedError("artkit: read_asset")
