"""The only module of ArtKit that opens anything."""
from __future__ import annotations

from pathlib import Path
from typing import Mapping

import numpy as np


def read_file(path: Path) -> bytes | None:
    raise NotImplementedError("artkit: read_file")


def pixels(png: bytes) -> np.ndarray:
    raise NotImplementedError("artkit: pixels")


def contract(name: str) -> Mapping:
    raise NotImplementedError("artkit: contract")


def table(family: str, name: str) -> Mapping:
    raise NotImplementedError("artkit: table")


def shipped(path: str) -> bytes:
    raise NotImplementedError("artkit: shipped")
