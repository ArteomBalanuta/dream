"""Reads a binary glTF file into its JSON part, one array per accessor and its images."""
from __future__ import annotations

from typing import NamedTuple

import numpy as np


class Glb(NamedTuple):
    doc: dict
    arrays: tuple[np.ndarray, ...]
    images: tuple[bytes, ...]


def parse(data: bytes) -> Glb:
    raise NotImplementedError("artkit: parse")
