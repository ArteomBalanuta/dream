"""The clearance table: distances from the body in rig units."""
from typing import NamedTuple


class Band(NamedTuple):
    inner: float
    outer: float
