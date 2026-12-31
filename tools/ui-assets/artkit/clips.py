"""Clip files: one skeleton-only GLB per clip, held to contracts/clip_format.json."""
from __future__ import annotations


def clip_glb(clip, rig) -> bytes:
    raise NotImplementedError("artkit: clip_glb")


def read_clip(data: bytes):
    raise NotImplementedError("artkit: read_clip")
