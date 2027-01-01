"""The clip family: one module in the human folder for each clip, and the table of the fit poses."""
from pathlib import Path
from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from contracts.artkit import Output, Table


def assets() -> list[str]:
    """The names of this family's assets: the modules of human/, without the shared ones."""
    folder = Path(__file__).resolve().parent / "human"
    return sorted(path.stem for path in folder.glob("*.py") if not path.stem.startswith("_"))


def build(name: str) -> "list[Output]":
    """Everything that belongs to one asset, as bytes."""
    if name not in assets():
        raise ValueError(f"clips: unknown asset {name!r}")
    import importlib.util

    from contracts.artkit import Output, clip_glb, load_rig

    # loaded by path: a clip name has hyphens
    spec = importlib.util.spec_from_file_location(f"clips_human_{name.replace('-', '_')}",
                                                  Path(__file__).resolve().parent / "human" / f"{name}.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return [Output(f"animations/clips/human/{name}.glb", clip_glb(module.clip(), load_rig()))]


def tables() -> "list[Table]":
    """clips/_fit_poses.json: the range poses of the fit checks."""
    from contracts.artkit import Table
    from clips import fitposes

    return [Table("fit_poses", fitposes.table_bytes())]
