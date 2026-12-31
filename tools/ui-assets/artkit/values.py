"""Canonical JSON, the design hash, seeded noise and the comparison of two versions of an art file."""
from __future__ import annotations


def json_bytes(value) -> bytes:
    raise NotImplementedError("artkit: json_bytes")


def design_hash(charts, textures) -> str:
    raise NotImplementedError("artkit: design_hash")


def rng(name: str):
    raise NotImplementedError("artkit: rng")


def same_art(a: bytes, b: bytes, suffix: str) -> str | None:
    raise NotImplementedError("artkit: same_art")
