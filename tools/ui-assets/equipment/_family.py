"""The equipment family: one module in this folder for each asset."""
from pathlib import Path
from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from contracts.artkit import Output


def assets() -> list[str]:
    """The names of this family's assets: the modules of its folder, without the shared ones."""
    return sorted(path.stem for path in Path(__file__).resolve().parent.glob("*.py") if not path.stem.startswith("_"))


def build(name: str) -> "list[Output]":
    """Everything that belongs to one asset, as bytes."""
    if name not in assets():
        raise ValueError(f"equipment: unknown asset {name!r}")
    raise NotImplementedError(f"equipment: build of {name!r}")
