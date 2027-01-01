"""Film strips: one row of frames at one zoom on one ruled ground."""
from typing import NamedTuple

import numpy as np

RULE = .86      # the lines of the ruled ground, as a share of the ground's colour


class Cell(NamedTuple):
    """One figure of a sheet: posed parts, or an old picture that is kept."""
    parts: list | None
    rig_height: float
    ground: np.ndarray           # (3,) rig units the ground has moved under the figure
    texts: tuple = ()            # lines below the figure
    old: tuple | None = None     # (RGBA pixels, (x, y) of the pixel of (0,0,0) in them)
    zoom: float | None = None    # None: 1 for a real picture, else the sheet's own


class Scene(NamedTuple):
    rows: list                   # of lists of Cell, all of one length; a Cell without parts and old is empty ground
    camera: dict
    look: str
    yaw: float
    size: str                    # "real" or "enlarged"


def arguments(command: str, parser) -> None:
    """The command's own options."""
    raise NotImplementedError


def plan(command: str, options, run) -> list[tuple]:
    """(name, moment, look, yaw, size, make, arguments) of every picture; draws nothing."""
    return []


def make_sheet(scene: Scene, lines: list, path: str) -> dict:
    """Draws and writes one sheet."""
    raise NotImplementedError
