"""Regenerates every generated asset under dream/. Usage: python build_all.py [ui_out_root]

Two families, because they do not share an output root:

  * the UI sprite sheets, which all take one out_root and write under it (dream/ui/ by default);
  * the forged 3D actors and props, which each write into the directory the engine loads them from
    (dream/animations/...). Those are listed with an explicit call, because they differ: the player ships
    under the one filename PlayerModelAssetDefinition asks for, the villagers write one GLB per variant.

dream/animations/enemies/wolf.glb is NOT generated: it is the third-party pack the hound is replacing, and
gen_char_beast writes hound.glb beside it without touching it, and gen_char_skeleton writes skeleton.glb there too.
"""
import importlib
import sys
from pathlib import Path
from typing import Sequence

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

UI_GENERATORS = ("gen_window", "gen_hud", "gen_items", "gen_fx", "gen_particles", "gen_menu")

ASSET_GENERATORS = (
    ("gen_char_player", lambda m, root: m.main(str(root / "animations" / "players"), "player-grim.glb")),
    ("gen_char_npc", lambda m, root: m.main(str(root / "animations" / "npcs"))),
    ("gen_char_beast", lambda m, root: m.main(str(root / "animations" / "enemies"))),
    ("gen_char_skeleton", lambda m, root: m.main(str(root / "animations" / "enemies"))),
    ("gen_props", lambda m, root: m.main(str(root / "animations" / "props"))),
    ("gen_ground_flora", lambda m, root: m.main(root / "animations" / "ground")),
    ("gen_ground_stone", lambda m, root: m.main(root / "animations" / "ground")),
    ("gen_ground_decals", lambda m, root: m.main(root / "animations" / "ground")),
    ("gen_drops", lambda m, root: m.main(root / "animations" / "drops")),
)


def run_old(out_root: Path, names: Sequence[str] | None = None) -> None:
    raise NotImplementedError("artkit: run_old")


def main(argv: Sequence[str] | None = None) -> int:
    raise NotImplementedError("artkit: main")


if __name__ == "__main__":
    sys.exit(main())
