"""Adds up the shipped art and holds it to its shares: what is new may grow by 60 MB (1 MB = 1,000,000 bytes).

The growth is that of dream/animations and dream/ui against the base bytes. New files count to the share of their
place; older files count to the sum only. Text counts with LF, as it is stored. Made-up folders prove the rules first.
Usage: python check_budget.py [--full] [--only SHARE]
"""
import argparse
import fnmatch
import sys
import tempfile
from pathlib import Path

GATE = "quick"
GAME = Path(__file__).resolve().parents[4] / "dream"
MB = 1_000_000
FOLDERS = ("animations", "ui")

# The bytes of both folders, and of dream/ui among them: those of commit 1fbfac0d, and with them what master f7a2a74f
# added since, which is not new art of the overhaul: 22_094 in ui/hud and 342 in animations/actions.json.
BASE_BYTES = 510_004_358 + 22_436
BASE_UI_BYTES = 15_629_972 + 22_094

# by path below dream/, the first that fits; drops stand before the items, whose folder they share
SHARE_PATHS = (
    ("drops", "animations/equipment/*.drop.glb"),
    ("items", "animations/equipment/*"),
    ("body and villagers", "animations/players/human.glb"),
    ("body and villagers", "animations/npcs/human-*.glb"),
    ("clips", "animations/clips/*"),
)
LIMITS = {"items": 30 * MB, "body and villagers": 8 * MB, "clips": 4 * MB, "drops": 3 * MB,
          "growth of dream/ui": 6 * MB, "all growth": 60 * MB}


def stored_size(path: Path) -> int:
    """The size of the file in git: a text file, one without a NUL near its start, with LF."""
    with path.open("rb") as file:
        start = file.read(8000)
        if b"\0" in start:
            return path.stat().st_size
        data = start + file.read()
    return len(data) - data.count(b"\r\n")


def sizes(game: Path) -> dict[str, int]:
    """path below `game` -> bytes, of all shipped art."""
    return {path.relative_to(game).as_posix(): stored_size(path)
            for folder in FOLDERS for path in (game / folder).rglob("*") if path.is_file()}


def share_of(path: str) -> str | None:
    return next((share for share, pattern in SHARE_PATHS if fnmatch.fnmatchcase(path, pattern)), None)


def used(found: dict[str, int], base: int = BASE_BYTES, base_ui: int = BASE_UI_BYTES) -> dict[str, int]:
    """name in LIMITS -> bytes."""
    totals = dict.fromkeys(LIMITS, 0)
    for path, size in found.items():
        if share := share_of(path):
            totals[share] += size
    totals["growth of dream/ui"] = sum(size for path, size in found.items() if path.startswith("ui/")) - base_ui
    totals["all growth"] = sum(found.values()) - base
    return totals


def over(totals: dict[str, int], names) -> list[str]:
    return [f"{name}: {totals[name] / MB:.3f} MB, over {LIMITS[name] / MB:g} MB"
            for name in names if totals[name] > LIMITS[name]]


# the self test -------------------------------------------------------------------------------------

def _file(game: Path, path: str, size: int) -> None:
    """A file of `size` zero bytes, which count as they are."""
    (game / path).parent.mkdir(parents=True, exist_ok=True)
    with (game / path).open("wb") as file:
        file.truncate(size)


def selftest() -> list[str]:
    """What the rules get wrong on made-up folders."""
    problems = []

    def expect(what: str, files: dict[str, int], wanted: list[str]) -> None:
        with tempfile.TemporaryDirectory(prefix="budget-") as folder:
            game = Path(folder)
            # the base: one old file in each folder, so growth is what the files below add
            _file(game, "ui/old.bin", 100)
            _file(game, "animations/players/player-grim.glb", 900)
            for path, size in files.items():
                _file(game, path, size)
            found = [line.split(":")[0] for line in over(used(sizes(game), 1000, 100), LIMITS)]
        if found != wanted:
            problems.append(f"selftest: {what} is over in {found}, not {wanted}")

    full = {"animations/equipment/worn.cap.glb": 30 * MB, "animations/equipment/worn.cap.drop.glb": 3 * MB,
            "animations/players/human.glb": 5 * MB, "animations/npcs/human-smith.glb": 3 * MB,
            "animations/clips/human/idle.glb": 4 * MB, "ui/new.bin": 6 * MB}
    expect("every share full, drops apart from items", full, [])
    for name, path in (("items", "animations/equipment/worn.coat.glb"), ("drops", "animations/equipment/b.drop.glb"),
                       ("body and villagers", "animations/npcs/human-warden.glb"),
                       ("clips", "animations/clips/human/walk.glb"), ("growth of dream/ui", "ui/more.bin")):
        expect(f"an over-full share of {name}", {**full, path: 1}, [name])
    # the shares are full, 51 MB: 9 MB are left for what has no share
    expect("an old file in no share", {**full, "animations/drops/sword.glb": 9 * MB}, [])
    expect("an over-full sum", {**full, "animations/drops/sword.glb": 9 * MB + 1}, ["all growth"])

    with tempfile.TemporaryDirectory(prefix="budget-") as folder:
        game = Path(folder)
        (game / "ui").mkdir()
        (game / "ui" / "a.json").write_bytes(b"{\r\n}\r\n")
        (game / "ui" / "a.png").write_bytes(b"\x89PNG\r\n\0\r\n")
        if (found := sizes(game)) != {"ui/a.json": 4, "ui/a.png": 9}:
            problems.append(f"selftest: text with CRLF and a binary file count {found}")
    return problems


# run -----------------------------------------------------------------------------------------------

def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="the same: every file is counted in both forms")
    parser.add_argument("--only", metavar="SHARE", help="only the shares whose name matches")
    options = parser.parse_args()
    names = [name for name in LIMITS if options.only is None or fnmatch.fnmatch(name, options.only)]
    if not names:
        print(f"no share matches {options.only}; there are: {', '.join(LIMITS)}")
        return 2
    problems = []
    try:
        problems += selftest()
        totals = used(sizes(GAME))
        for name in names:
            print(f"{name}: {totals[name] / MB:.3f} of {LIMITS[name] / MB:g} MB")
        problems += over(totals, names)
    except Exception as error:
        problems.append(f"{type(error).__name__}: {' '.join(str(error).split())}")
    for problem in problems:
        print(problem)
    print(f"budget: {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
