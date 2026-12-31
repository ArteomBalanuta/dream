"""The figure family: the player's body, and the table of the body form. No villager is built yet."""
from typing import TYPE_CHECKING

from figure import form

if TYPE_CHECKING:
    from contracts.artkit import Output, Table


def assets() -> list[str]:
    """The names of this family's assets. form.py and sculpt.py make none."""
    return ["human"]


def build(name: str) -> "list[Output]":
    """Everything that belongs to one asset, as bytes."""
    if name != "human":
        raise ValueError(f"figure: unknown asset {name!r}")
    from contracts.artkit import Output
    from figure import player

    return [Output("animations/players/human.glb", player.build())]


def tables() -> "list[Table]":
    """contracts/body_form.json as the field and the rig give it now."""
    from contracts.artkit import Table, contract, json_bytes

    return [Table("body_form", json_bytes(form.content(contract("human_rig"))))]
