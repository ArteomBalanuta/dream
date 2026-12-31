"""Unwraps a free mesh into the atlas."""
from __future__ import annotations

from contracts.artkit import Mesh, Skin, Texels


def unwrap(skin: Skin, size: int, *, gutter=4) -> tuple[Mesh, Texels]:
    raise NotImplementedError("artkit: unwrap")
