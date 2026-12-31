"""The clip family: one module in the human folder for each clip."""
from pathlib import Path
from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from contracts.artkit import Output


def assets() -> list[str]:
    """The names of this family's assets: the modules of human/, without the shared ones."""
    folder = Path(__file__).resolve().parent / "human"
    return sorted(path.stem for path in folder.glob("*.py") if not path.stem.startswith("_"))


def build(name: str) -> "list[Output]":
    """Everything that belongs to one asset, as bytes."""
    if name not in assets():
        raise ValueError(f"clips: unknown asset {name!r}")
    raise NotImplementedError(f"clips: build of {name!r}")
