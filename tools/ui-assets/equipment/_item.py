"""The steps every item module shares: mesh, bake, paint, drop and manifest."""
from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from contracts.artkit import Output


def steps(n: int, density: float) -> int:
    """`n` points of a plate at `density`: rounded, at least 2."""
    raise NotImplementedError("equipment: steps")


def outputs(name: str, module) -> "list[Output]":
    """The GLB, the drop and the manifest of one item module, in this order."""
    raise NotImplementedError("equipment: outputs")
