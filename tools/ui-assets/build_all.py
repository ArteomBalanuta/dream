"""Regenerates the generated art under dream/.

    python build_all.py [ui_out_root] [--only PATTERN] [--tables [NAME,...]] [--workers N] [--check]

Without options the old generators run one after another, then the assets of all families are built (contracts/artkit.py).
--only builds the assets whose name matches PATTERN and no old generator. --tables builds the generated tables, all
that exist or those named. --workers sets the number of asset processes, as does DREAM_ART_WORKERS. --check writes
nothing below the repository and compares. Exit code 0: all well; 1: an asset failed or is stale; 2: wrong use or no
match.

The old generators are of two kinds, because they do not share an output root:

  * the UI sprite sheets, which all take one out_root and write under it (dream/ui/ by default);
  * the forged 3D actors and props, which each write into the directory the engine loads them from
    (dream/animations/...). Those are listed with an explicit call, because they differ: the player ships
    under the one filename PlayerModelAssetDefinition asks for, the villagers write one GLB per variant.

dream/animations/enemies/wolf.glb is NOT generated: it is the third-party pack the hound is replacing, and
gen_char_beast writes hound.glb beside it without touching it, and gen_char_skeleton writes skeleton.glb there too.
"""
import argparse
import importlib
import os
import sys
import tempfile
from pathlib import Path, PurePosixPath
from typing import Sequence

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from contracts import artkit as kit  # noqa: E402

DEFAULT_UI_ROOT = HERE.parents[1] / "dream" / "ui"
WORKERS_VARIABLE = "DREAM_ART_WORKERS"
# the suffixes artkit.same_art judges by content; any other file has to be equal byte for byte
ART_SUFFIXES = (".glb", ".png", ".json")
EVERY_TABLE = object()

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


def asset_root(out_root: Path) -> Path:
    """dream/, i.e. the ui root's parent when that is called ui like the default dream/ui."""
    return out_root.parent if out_root.name == "ui" else out_root


def run_old(out_root: Path, names: Sequence[str] | None = None) -> None:
    """Runs the old generators, or those named, in the order of the two tables. `out_root` is the ui output folder."""
    if names is not None:
        unknown = sorted(set(names) - {*UI_GENERATORS, *(name for name, _ in ASSET_GENERATORS)})
        if unknown:
            raise LookupError(f"no old generator named {', '.join(unknown)}")
    out_root = Path(out_root)
    for name in UI_GENERATORS:
        if names is None or name in names:
            print(name, flush=True)
            importlib.import_module(name).main(out_root)
    for name, run in ASSET_GENERATORS:
        if names is None or name in names:
            print(name, flush=True)
            run(importlib.import_module(name), asset_root(out_root))


def _result(report) -> int:
    print(f"{len(report.written)} written, {len(report.unchanged)} unchanged")
    for name in report.stale:
        print(f"stale: {name}")
    for name, error in report.failed.items():
        print(f"failed: {name}: {error}")
    return 1 if report.stale or report.failed else 0


def _difference(shipped: Path, built: Path) -> str | None:
    import artkit

    old = artkit.store.read_file(shipped)
    if old is None:
        return "there is no such file"
    new = artkit.store.read_file(built)
    if built.suffix not in ART_SUFFIXES:
        return None if old == new else "the bytes differ"
    try:
        return artkit.same_art(old, new, built.suffix)
    except ValueError as error:
        return f"cannot be compared: {error}"


def _check_old(out_root: Path) -> int:
    """Runs the old generators into a temporary folder and compares each file they write with the one in place."""
    with tempfile.TemporaryDirectory(prefix="build_all-", ignore_cleanup_errors=True) as temporary:
        # laid out like the real folders: a root called ui has animations/ beside it, any other one holds it
        beside = out_root.name == "ui"
        ui = Path(temporary) / ("ui" if beside else "out")
        run_old(ui)
        built = asset_root(ui)
        stale = 0
        for path in sorted(p for p in built.rglob("*") if p.is_file()):
            relative = path.relative_to(built)
            difference = _difference(asset_root(out_root) / relative, path)
            if difference:
                stale += 1
                print(f"stale: {relative.as_posix()}: {difference}")
    print(f"old generators: {stale} stale files")
    return 1 if stale else 0


def _tables(names: list[str] | None, write: bool) -> int:
    import artkit

    try:
        report = artkit.jobs.build_tables(HERE, names, write=write)
    except LookupError as error:  # a name without a table
        print(f"build_all: {error}", file=sys.stderr)
        return 2
    return _result(report)


def _assets(out_root: Path, pattern: str | None, workers: int | None, write: bool) -> int:
    jobs = kit.discover(HERE)
    if pattern is not None:
        jobs = sorted((job for job in jobs if PurePosixPath(job.name).match(pattern)),
                      key=lambda job: (job.name, job.family))
        if not jobs:
            print(f"build_all: no asset matches {pattern!r}", file=sys.stderr)
            return 2
    return _result(kit.build(jobs, asset_root(out_root), workers, write=write))


def _arguments(argv: Sequence[str] | None) -> argparse.Namespace:
    """The options, checked; wrong use ends in SystemExit(2) before anything is built."""
    parser = argparse.ArgumentParser(prog="build_all.py", description="Regenerates the generated art under dream/.",
                                     allow_abbrev=False)
    parser.add_argument("ui_out_root", nargs="?", help="the ui output folder, dream/ui by default")
    parser.add_argument("--only", metavar="PATTERN", help="build only the assets with a matching name")
    parser.add_argument("--tables", nargs="?", const=EVERY_TABLE, metavar="NAME,...",
                        help="build only the generated tables, all that exist or those named")
    parser.add_argument("--workers", type=int, metavar="N", help=f"asset processes, else {WORKERS_VARIABLE}")
    parser.add_argument("--check", action="store_true", help="write nothing, compare with the files in place")
    args = parser.parse_args(argv)

    if args.tables is not None:
        for value, option in ((args.ui_out_root, "ui_out_root"), (args.only, "--only"), (args.workers, "--workers")):
            if value is not None:
                parser.error(f"--tables does not take {option}")
        if args.tables is not EVERY_TABLE:
            args.tables = args.tables.split(",")
            if not all(args.tables):
                parser.error("--tables has an empty name")
        return args
    if args.only is not None and not PurePosixPath(args.only).parts:
        parser.error("--only needs a pattern")
    if args.workers is None and os.environ.get(WORKERS_VARIABLE):
        try:
            args.workers = int(os.environ[WORKERS_VARIABLE])
        except ValueError:
            parser.error(f"{WORKERS_VARIABLE} is not a number: {os.environ[WORKERS_VARIABLE]!r}")
    if args.workers is not None and args.workers < 1:
        parser.error("the number of workers has to be at least 1")
    return args


def main(argv: Sequence[str] | None = None) -> int:
    try:
        args = _arguments(argv)
    except SystemExit as stop:
        return stop.code
    out_root = DEFAULT_UI_ROOT if args.ui_out_root is None else Path(args.ui_out_root)
    write = not args.check
    try:
        if args.tables is not None:
            return _tables(None if args.tables is EVERY_TABLE else args.tables, write)
        old = 0
        if args.only is None:
            # an old generator that raises ends the run here, with exit code 1
            if args.check:
                old = _check_old(out_root)
            else:
                run_old(out_root)
        return max(old, _assets(out_root, args.only, args.workers, write))
    except kit.ArtError as error:
        print(f"build_all: {type(error).__name__}: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
