"""Holds the shipped art of the families against a fresh build of it.

Each asset's files are the same art as what its family builds now, the generated tables are fresh, and the family
folders of dream/animations hold no file that no asset owns. Nothing below the repository is written.
No family ships an asset yet, so the check first proves on made-up ones that it finds what it looks for.
Usage: python check_assets.py [--full] [--only PATTERN] [--selftest]
"""
import argparse
import contextlib
import fnmatch
import importlib
import json
import struct
import sys
import tempfile
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit

GATE = "quick"
GAME = TOOLS.parents[1] / "dream"
FAMILIES = ("equipment", "clips", "figure")
# below dream/animations: what the families write, and there the files the old generators still own
FOLDERS = ("equipment", "clips", "players", "npcs")
OLD_FILES = ("players/player-grim.glb", "npcs/villager-smith.glb", "npcs/villager-vendor.glb",
             "npcs/villager-warden.glb")
ONLY_WITH_FULL = ("fit_poses",)     # stale on purpose in the task that changes a clip
ALWAYS_MADE = ("body_form",)        # a table that no family makes any more would otherwise pass


def check(tools: Path, game: Path, only: str | None, full: bool) -> list[str]:
    """The problems of the families below `tools` and their files below `game`. LookupError: `only` matches nothing."""
    jobs_of = importlib.import_module("artkit.jobs")
    jobs = kit.discover(tools)
    if only is not None:
        jobs = [job for job in jobs if fnmatch.fnmatch(job.name, only)]
        if not jobs:
            raise LookupError(f"no asset matches {only}")
    report = kit.build(jobs, game, write=False)
    problems = [f"{asset}: {error}" for asset, error in report.failed.items()]
    problems += [f"{path}: missing or not the art its family builds now" for path in report.stale]
    if only is not None:
        return problems

    tables = jobs_of.build_tables(tools, None, write=False)
    problems += [f"{family}: {error}" for family, error in tables.failed.items()]
    problems += [f"table {name}: not what its family makes now" for name in tables.stale
                 if full or name not in ONLY_WITH_FULL]
    problems += [f"table {name}: no family makes it" for name in ALWAYS_MADE
                 if name not in (*tables.unchanged, *tables.stale) and not tables.failed]

    owned = {path.casefold() for path in (*report.unchanged, *report.stale)}
    owned.update(f"animations/{path}" for path in OLD_FILES)
    # an asset that failed to build keeps every file it may write: its failure is the problem
    for asset in report.failed:
        family, name = asset.split("/", 1)
        owned.update(pattern.format(name).casefold() for pattern in jobs_of.PATHS.get(family, ()))
    for folder in FOLDERS:
        for path in sorted((game / "animations" / folder).rglob("*")):
            relative = path.relative_to(game).as_posix()
            if path.is_file() and relative.casefold() not in owned:
                problems.append(f"{relative}: no asset owns it")
    return problems


# the self test ----------------------------------------------------------------------------------

# A made-up equipment family with one held item, and a figure family with the table of the body form.
EQUIPMENT = '''from contracts import artkit as kit


def assets():
    return ["blade"]


def build(name):
    charts = kit.prism("blade", "steel", [(-.04, 0), (.04, 0), (0, .6)], (0, 0, 0), (1, 0, 0), (0, 1, 0), .02,
                       kit.rigid("hand-r"))
    mesh, texels = kit.build_mesh(charts, kit.layout(charts, 64))
    mesh = type(mesh)(mesh.positions, mesh.normals, mesh.uvs, mesh.faces, None, mesh.parts)
    painter = kit.Painter(texels, name)
    painter.fill("steel", (.3, .3, .33))
    data = kit.item_glb(kit.Asset(name, mesh, painter.textures()), kit.load_rig(), "held")
    return [kit.Output("animations/equipment/blade.glb", data),
            kit.Output("animations/equipment/blade.json", kit.json_bytes({"name": name}))]
'''
FIGURE = '''from contracts import artkit as kit


def assets():
    return []


def tables():
    return [kit.Table("body_form", kit.json_bytes({"made": 1}))]
'''


def forget_families() -> None:
    for name in [m for m in sys.modules if m.split(".")[0] in FAMILIES]:
        del sys.modules[name]
    importlib.invalidate_caches()


@contextlib.contextmanager
def made_up(folder: Path):
    """Two families below `folder`, first on sys.path while the block runs."""
    tools, game = folder / "tools", folder / "dream"
    for family, source in (("equipment", EQUIPMENT), ("figure", FIGURE)):
        (tools / family).mkdir(parents=True)
        (tools / family / "_family.py").write_text(source, encoding="utf-8")
    (tools / "contracts").mkdir()
    forget_families()
    sys.path.insert(0, str(tools))
    try:
        yield tools, game
    finally:
        sys.path.remove(str(tools))
        forget_families()


def moved_vertex(data: bytes) -> bytes:
    """The same GLB with its first position moved by a hundredth of a unit."""
    length = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + length])
    number = doc["meshes"][0]["primitives"][0]["attributes"]["POSITION"]
    accessor = doc["accessors"][number]
    at = 28 + length + doc["bufferViews"][accessor["bufferView"]].get("byteOffset", 0) + accessor.get("byteOffset", 0)
    out = bytearray(data)
    struct.pack_into("<f", out, at, struct.unpack_from("<f", out, at)[0] + .01)
    return bytes(out)


def selftest() -> list[str]:
    """What the check gets wrong on made-up art: nothing when it passes good files and finds each broken one."""
    problems = []
    with tempfile.TemporaryDirectory() as folder, made_up(Path(folder).resolve()) as (tools, game):
        glb = game / "animations" / "equipment" / "blade.glb"
        table = tools / "contracts" / "body_form.json"
        foreign = game / "animations" / "npcs" / "stray.glb"
        report = kit.build(kit.discover(tools), game, 1)
        importlib.import_module("artkit.jobs").build_tables(tools, None)
        if report.failed or not glb.is_file() or not table.is_file():
            return [f"selftest: the made-up art did not build: {dict(report.failed)}"]
        old = game / "animations" / OLD_FILES[0]
        old.parent.mkdir(parents=True)
        old.write_bytes(b"old")

        def expect(what: str, wanted: str | None) -> None:
            found = check(tools, game, None, False)
            if wanted is None and found:
                problems.append(f"selftest: {what} is reported: {found}")
            elif wanted is not None and not any(wanted in line for line in found):
                problems.append(f"selftest: {what} is not reported: {found}")

        def broken(path: Path, data: bytes, what: str, wanted: str) -> None:
            good = path.read_bytes() if path.is_file() else None
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            expect(what, wanted)
            if good is None:
                path.unlink()
            else:
                path.write_bytes(good)

        expect("freshly built art", None)
        built = glb.read_bytes()
        broken(glb, moved_vertex(built), "a changed vertex", "blade.glb: missing or not the art")
        broken(glb, built[:len(built) // 2], "a cut GLB", "blade.glb: missing or not the art")
        broken(foreign, built, "a foreign file", "stray.glb: no asset owns it")
        broken(table, b'{"made":2}\n', "a stale table", "table body_form: not what")
        glb.unlink()
        expect("a missing file", "blade.glb: missing or not the art")
    return problems


# run --------------------------------------------------------------------------------------------

def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true", help="hold fit_poses fresh too")
    parser.add_argument("--only", metavar="PATTERN", help="only the assets whose name matches")
    parser.add_argument("--selftest", action="store_true", help="only prove the check on made-up art")
    options = parser.parse_args()
    problems = []
    try:
        problems += selftest()
        if not options.selftest:
            problems += check(TOOLS, GAME, options.only, options.full)
    except LookupError as error:
        print(error)
        return 2
    except Exception as error:
        problems.append(f"{type(error).__name__}: {' '.join(str(error).split())}")
    for problem in problems:
        print(problem)
    print(f"assets: {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
