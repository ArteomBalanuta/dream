"""The equipment family: one module in this folder for each asset."""
import importlib.util
import re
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
    # here, so that this file can be imported alone
    from equipment import _item

    # an item's name has dots and dashes, so its module is loaded by path
    spec = importlib.util.spec_from_file_location("equipment_" + re.sub(r"\W", "_", name),
                                                  Path(__file__).resolve().parent / f"{name}.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return _item.outputs(name, module)
