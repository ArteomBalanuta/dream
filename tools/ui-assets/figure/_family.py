"""The figure family: the body and the villagers, none of them built yet, and the table of the body form."""
from typing import TYPE_CHECKING

from figure import form

if TYPE_CHECKING:
    from contracts.artkit import Output, Table


def assets() -> list[str]:
    """The names of this family's assets. form.py and sculpt.py make none."""
    return []


def build(name: str) -> "list[Output]":
    """Everything that belongs to one asset, as bytes."""
    raise ValueError(f"figure: unknown asset {name!r}")


def tables() -> "list[Table]":
    """contracts/body_form.json as the field and the rig give it now."""
    from contracts.artkit import Table, contract, json_bytes

    return [Table("body_form", json_bytes(form.content(contract("human_rig"))))]
