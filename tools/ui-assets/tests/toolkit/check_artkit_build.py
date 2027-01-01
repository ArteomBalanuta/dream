"""The command line of build_all.py and its run of the old generators, on made-up generators and a made-up library.

No case starts a real old generator: every name in build_all's two tables is replaced in sys.modules first, and the
library functions build_all calls are always replaced too, also when the real ones exist.

Usage: python check_artkit_build.py [--full] [--only PATTERN]
"""
import argparse
import contextlib
import fnmatch
import importlib
import io
import os
import subprocess
import sys
import tempfile
import types
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
REPO = TOOLS.parents[1]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import build_all  # noqa: E402
from contracts import artkit as kit  # noqa: E402

artkit = importlib.import_module("artkit")

GATE = "quick"
CHILD_SECONDS = 60
UI = ("gen_window", "gen_hud", "gen_items", "gen_fx", "gen_particles", "gen_menu")
# name, folder below the asset root, the folder is handed over as text, what follows it
ASSETS = (
    ("gen_char_player", "players", True, ("player-grim.glb",)),
    ("gen_char_npc", "npcs", True, ()),
    ("gen_char_beast", "enemies", True, ()),
    ("gen_char_skeleton", "enemies", True, ()),
    ("gen_props", "props", True, ()),
    ("gen_ground_flora", "ground", False, ()),
    ("gen_ground_stone", "ground", False, ()),
    ("gen_ground_decals", "ground", False, ()),
    ("gen_drops", "drops", False, ()),
)
ALL_OLD = UI + tuple(name for name, *_ in ASSETS)
JOBS = [kit.Job("clips", "walk.human"), kit.Job("equipment", "worn.body.b"), kit.Job("equipment", "worn.body.a"),
        kit.Job("figure", "body")]
_ABSENT = object()


def expect(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def equal(got, expected, what: str) -> None:
    expect(got == expected, f"{what}: got {got!r}, expected {expected!r}")


def old_calls(out_root: Path, names=ALL_OLD) -> list:
    """The calls build_all made before it had options: UI generators get the output folder, the others a folder below
    dream/, which is the output folder's parent when that is called ui."""
    asset_root = out_root.parent if out_root.name == "ui" else out_root
    calls = [(name, (out_root,)) for name in UI]
    for name, folder, as_text, more in ASSETS:
        path = asset_root / "animations" / folder
        calls.append((name, ((str(path) if as_text else path), *more)))
    return [c for c in calls if c[0] in names]


def snapshot(folder: Path) -> dict:
    return {p.relative_to(folder).as_posix(): (p.read_bytes(), p.stat().st_mtime_ns)
            for p in folder.rglob("*") if p.is_file()}


class Fakes:
    """Stands in for the old generators and for the library. `log` holds every call in order."""

    def __init__(self):
        self.log: list = []
        self.writes: dict = {}           # generator -> {path below its folder: bytes}
        self.folders: dict = {}          # generator -> the folder it was given
        self.jobs = list(JOBS)
        self.report = kit.Report((), (), (), {})
        self.table_report = kit.Report((), (), (), {})
        self.build_error = None
        self.table_error = None
        self.compared: list = []
        self.read: list = []
        self._undo: list = []

    def _generator(self, name: str):
        def main(*args):
            self.log.append((name, args))
            self.folders[name] = Path(args[0])
            for relative, data in self.writes.get(name, {}).items():
                path = Path(args[0]) / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
        return types.SimpleNamespace(main=main)

    def _discover(self, root):
        self.log.append(("discover", Path(root)))
        return sorted(self.jobs)

    def _build(self, jobs, out_root, workers=None, *, write=True):
        self.log.append(("build", tuple(j.name for j in jobs), Path(out_root), workers, write))
        if self.build_error:
            raise self.build_error
        return self.report

    def _build_tables(self, root, names, *, write=True):
        self.log.append(("tables", Path(root), None if names is None else tuple(names), write))
        if self.table_error:
            raise self.table_error
        return self.table_report

    def _same_art(self, a: bytes, b: bytes, suffix: str):
        """Upper and lower case count as the same art, so a case can tell this from a comparison of bytes."""
        self.compared.append(suffix)
        return None if a.lower() == b.lower() else "the content differs"

    def _read_file(self, path):
        self.read.append(Path(path))
        return Path(path).read_bytes() if Path(path).is_file() else None

    def _set(self, holder, name: str, value) -> None:
        self._undo.append((holder, name, holder.__dict__.get(name, _ABSENT)))
        setattr(holder, name, value)

    def __enter__(self):
        names = [*build_all.UI_GENERATORS, *(name for name, _ in build_all.ASSET_GENERATORS)]
        equal(tuple(names), ALL_OLD, "the old generators of build_all")
        self._modules = {name: sys.modules.get(name) for name in names}
        for name in names:
            sys.modules[name] = self._generator(name)
        self._set(kit, "discover", self._discover)
        self._set(kit, "build", self._build)
        self._set(artkit, "jobs", types.SimpleNamespace(build_tables=self._build_tables))
        self._set(artkit, "same_art", self._same_art)
        self._set(artkit, "store", types.SimpleNamespace(read_file=self._read_file))
        self._workers = os.environ.pop("DREAM_ART_WORKERS", None)
        return self

    def __exit__(self, *exc):
        for name, module in self._modules.items():
            if module is None:
                sys.modules.pop(name, None)
            else:
                sys.modules[name] = module
        for holder, name, value in reversed(self._undo):
            if value is _ABSENT:
                delattr(holder, name)
            else:
                setattr(holder, name, value)
        os.environ.pop("DREAM_ART_WORKERS", None)
        if self._workers is not None:
            os.environ["DREAM_ART_WORKERS"] = self._workers
        return False


def run(*argv) -> tuple[int, str]:
    text = io.StringIO()
    with contextlib.redirect_stdout(text), contextlib.redirect_stderr(text):
        code = build_all.main([str(a) for a in argv])
    return code, text.getvalue()


# run_old -------------------------------------------------------------------------------------

def old_order_and_folders(tmp: Path) -> None:
    for out_root in (tmp / "ui", tmp / "elsewhere"):
        with Fakes() as fakes, contextlib.redirect_stdout(io.StringIO()):
            build_all.run_old(out_root)
        equal(fakes.log, old_calls(out_root), f"run_old into {out_root.name}")


def old_by_name(tmp: Path) -> None:
    wanted = ("gen_drops", "gen_hud", "gen_char_player")
    with Fakes() as fakes, contextlib.redirect_stdout(io.StringIO()):
        build_all.run_old(tmp, wanted)
    equal(fakes.log, old_calls(tmp, wanted), "run_old of three names, in the order of the tables")
    with Fakes() as fakes:
        try:
            build_all.run_old(tmp, ["gen_hud", "gen_nothing"])
        except LookupError as error:
            expect("gen_nothing" in str(error), f"the error does not name gen_nothing: {error}")
        else:
            raise AssertionError("an unknown name is accepted")
    equal(fakes.log, [], "calls with an unknown name")


# without options -----------------------------------------------------------------------------

def full_run(tmp: Path) -> None:
    default = REPO / "dream" / "ui"
    for argv, out_root in (((), default), ((tmp / "ui",), tmp / "ui"), ((tmp / "other",), tmp / "other")):
        asset_root = out_root.parent if out_root.name == "ui" else out_root
        with Fakes() as fakes:
            code, text = run(*argv)
        equal(code, 0, f"exit code with {argv}: {text}")
        every = tuple(j.name for j in sorted(JOBS))
        equal(fakes.log, old_calls(out_root) + [("discover", TOOLS), ("build", every, asset_root, None, True)],
              f"calls with {argv}")


def full_run_without_assets(tmp: Path) -> None:
    with Fakes() as fakes:
        fakes.jobs = []
        code, text = run(tmp / "ui")
    equal(code, 0, f"exit code when no family lists an asset: {text}")
    equal(fakes.log[:len(ALL_OLD)], old_calls(tmp / "ui"), "the old generators")


def failed_asset(tmp: Path) -> None:
    with Fakes() as fakes:
        fakes.report = kit.Report(("a",), (), (), {"worn.body.a": "ShapeError: flat"})
        code, text = run(tmp / "ui")
    equal(code, 1, "exit code with a failed asset")
    expect("worn.body.a" in text and "ShapeError: flat" in text, f"the failure is not reported: {text}")
    with Fakes() as fakes:
        fakes.build_error = kit.OutputError("two assets name x.glb")
        code, text = run("--only", "*")
    equal(code, 1, "exit code when the build refuses the outputs")
    expect("two assets name x.glb" in text, f"the refusal is not reported: {text}")


DRIVER = """import sys, types
sys.path.insert(0, {tools!r})
import build_all
def generator(name):
    def main(*args):
        with open({log!r}, "a", encoding="utf-8") as out:
            out.write(name + "\\n")
        if name == {broken!r}:
            raise RuntimeError("made to fail in " + name)
    return types.SimpleNamespace(main=main)
for name in [*build_all.UI_GENERATORS, *(n for n, _ in build_all.ASSET_GENERATORS)]:
    sys.modules[name] = generator(name)
from contracts import artkit as kit
def refuse(*args, **kwargs):
    raise SystemExit(9)
kit.discover = kit.build = refuse
sys.exit(build_all.main({argv!r}))
"""


def child(tmp: Path, argv: list, broken: str | None) -> tuple[int, list, str]:
    log = tmp / "called.txt"
    log.unlink(missing_ok=True)
    driver = tmp / "driver.py"
    driver.write_text(DRIVER.format(tools=str(TOOLS), log=str(log), broken=broken, argv=argv), encoding="utf-8")
    done = subprocess.run([sys.executable, str(driver)], capture_output=True, text=True, errors="replace",
                          timeout=CHILD_SECONDS)
    called = log.read_text(encoding="utf-8").split() if log.exists() else []
    return done.returncode, called, done.stdout + done.stderr


def old_generator_raises(tmp: Path) -> None:
    for broken in ("gen_items", "gen_props"):
        code, called, text = child(tmp, [str(tmp / "ui")], broken)
        equal(code, 1, f"exit code when {broken} raises: {text}")
        equal(called, list(ALL_OLD[:ALL_OLD.index(broken) + 1]), f"generators started when {broken} raises")
        expect(f"made to fail in {broken}" in text, f"the error is not shown: {text}")


def exit_code_of_the_script(tmp: Path) -> None:
    code, called, text = child(tmp, ["--nonsense"], None)
    equal((code, called), (2, []), f"wrong use in a process of its own: {text}")


# --only --------------------------------------------------------------------------------------

def only_matching_sorted(tmp: Path) -> None:
    for argv, out_root in ((("--only", "worn.*"), REPO / "dream"), ((tmp / "ui", "--only", "worn.*"), tmp)):
        with Fakes() as fakes:
            code, text = run(*argv)
        equal(code, 0, f"exit code: {text}")
        equal(fakes.log, [("discover", TOOLS), ("build", ("worn.body.a", "worn.body.b"), out_root, None, True)],
              f"calls with {argv}")
    with Fakes() as fakes:
        code, text = run("--only", "*")
    equal(fakes.log[-1][1], ("body", "walk.human", "worn.body.a", "worn.body.b"), "assets in the order of names")


def only_without_match(tmp: Path) -> None:
    for pattern in ("no-such*", "WORN.*"):
        with Fakes() as fakes:
            code, text = run(tmp / "ui", "--only", pattern)
        equal(code, 2, f"exit code for {pattern}")
        equal(fakes.log, [("discover", TOOLS)], f"calls for {pattern}")
        expect(pattern in text, f"the pattern is not named: {text}")
    equal(list(tmp.iterdir()), [], "files written")


# --tables ------------------------------------------------------------------------------------

def tables(tmp: Path) -> None:
    for argv, names in ((("--tables",), None), (("--tables", "body_form"), ("body_form",)),
                        (("--tables", "body_form,fit_poses"), ("body_form", "fit_poses"))):
        with Fakes() as fakes:
            code, text = run(*argv)
        equal(code, 0, f"exit code with {argv}: {text}")
        equal(fakes.log, [("tables", TOOLS, names, True)], f"calls with {argv}")


def tables_unknown_and_failed(tmp: Path) -> None:
    with Fakes() as fakes:
        fakes.table_error = LookupError("no table fit_poses")
        code, text = run("--tables", "fit_poses")
    equal(code, 2, "exit code for a name without a table")
    expect("fit_poses" in text, f"the name is not given: {text}")
    for report in (kit.Report((), (), (), {"body_form": "ArtError: no"}), kit.Report((), (), ("body_form",), {})):
        with Fakes() as fakes:
            fakes.table_report = report
            code, text = run("--tables")
        equal(code, 1, f"exit code with {report}")
        expect("body_form" in text, f"the table is not named: {text}")
    with Fakes() as fakes:
        fakes.table_error = kit.FormatError("bad table")
        code, text = run("--tables")
    equal(code, 1, "exit code when a table is refused")


# --workers -----------------------------------------------------------------------------------

def workers(tmp: Path) -> None:
    cases = ((None, ("--workers", "3"), 3), ("5", (), 5), ("5", ("--workers", "2"), 2), ("", (), None),
             ("nonsense", ("--workers", "2"), 2))
    for variable, options, expected in cases:
        with Fakes() as fakes:
            if variable is not None:
                os.environ["DREAM_ART_WORKERS"] = variable
            code, text = run(tmp / "ui", *options)
        what = f"DREAM_ART_WORKERS={variable!r} {options}"
        equal(code, 0, f"exit code with {what}: {text}")
        equal(fakes.log[-1][3], expected, f"workers with {what}")
        equal(fakes.log[:len(ALL_OLD)], old_calls(tmp / "ui"), f"old generators with {what}")


def workers_wrong(tmp: Path) -> None:
    for variable, options in ((None, ("--workers", "0")), (None, ("--workers", "-1")), (None, ("--workers", "two")),
                              (None, ("--workers",)), ("0", ()), ("many", ()), ("-4", ("--only", "*"))):
        with Fakes() as fakes:
            if variable is not None:
                os.environ["DREAM_ART_WORKERS"] = variable
            code, _ = run(tmp / "ui", *options)
        what = f"DREAM_ART_WORKERS={variable!r} {options}"
        equal((code, fakes.log), (2, []), f"exit code and calls with {what}")


# wrong use -----------------------------------------------------------------------------------

def wrong_use(tmp: Path) -> None:
    for argv in (("--nonsense",), ("-x",), ("--onl", "*"), ("--only",), ("--only", ""), ("--only", "."),
                 ("a", "b"), ("--tables", ""), ("--tables", "body_form,"), ("--tables", "--only", "*"),
                 (tmp / "ui", "--tables"), ("--tables", "--workers", "2")):
        with Fakes() as fakes:
            code, _ = run(*argv)
        equal((code, fakes.log), (2, []), f"exit code and calls with {argv}")
    with Fakes() as fakes:
        code, text = run("--help")
    equal((code, fakes.log), (0, []), "exit code and calls with --help")
    expect("--check" in text, f"the help does not list --check: {text}")


# --check -------------------------------------------------------------------------------------

WRITES = {"gen_hud": {"hud/a.png": b"HUD"}, "gen_particles": {"particles/p.json": b"{}"},
          "gen_drops": {"drops.glb": b"DROPS", "notes.txt": b"Notes"}}
SHIPPED = {"ui/hud/a.png": b"HUD", "ui/particles/p.json": b"{}", "animations/drops/drops.glb": b"DROPS",
           "animations/drops/notes.txt": b"Notes", "animations/enemies/wolf.glb": b"not generated"}


def shipped_tree(tmp: Path, name: str, **changes) -> Path:
    """A made-up dream/ folder; returns its ui folder, or the folder itself when `name` is not used as ui's parent."""
    root = tmp / name
    files = dict(SHIPPED)
    for relative, data in changes.get("files", {}).items():
        files[relative] = data
    for relative, data in files.items():
        if data is None:
            continue
        path = root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    return root / "ui"


def check_same(tmp: Path) -> None:
    out_root = shipped_tree(tmp, "same", files={"animations/drops/drops.glb": b"drops"})
    before = snapshot(tmp)
    with Fakes() as fakes:
        fakes.writes = WRITES
        code, text = run("--check", out_root)
    equal(code, 0, f"exit code when all is the same art: {text}")
    equal(snapshot(tmp), before, "the shipped folder after --check")
    equal([c[0] for c in fakes.log], [*ALL_OLD, "discover", "build"], "calls, in order")
    equal(fakes.log[-1][2:], (out_root.parent, None, False), "the families' folder and write")
    expect(sorted(set(fakes.compared)) == [".glb", ".json", ".png"], f"suffixes compared as art: {fakes.compared}")
    for name, folder in fakes.folders.items():
        expect(not folder.resolve().is_relative_to(tmp.resolve()), f"{name} was given the shipped folder {folder}")
        expect(not folder.resolve().is_relative_to(REPO), f"{name} was given a folder of the repository: {folder}")
        expect(not folder.exists(), f"the temporary folder is left behind: {folder}")
    expect("gen_hud" in text, f"no progress is printed: {text}")


def check_different(tmp: Path) -> None:
    changes = {"ui/hud/a.png": b"OTHER", "ui/particles/p.json": None, "animations/drops/notes.txt": b"notes"}
    out_root = shipped_tree(tmp, "different", files=changes)
    before = snapshot(tmp)
    with Fakes() as fakes:
        fakes.writes = WRITES
        code, text = run(out_root, "--check")
    equal(code, 1, f"exit code: {text}")
    equal(snapshot(tmp), before, "the shipped folder after --check")
    for name in ("ui/hud/a.png", "ui/particles/p.json", "animations/drops/notes.txt"):
        expect(name in text, f"{name} is not reported: {text}")
    expect("drops.glb" not in text and "wolf.glb" not in text, f"a file that is not stale is reported: {text}")
    equal(fakes.log[-1][0], "build", "the families are still checked")


def check_other_folder(tmp: Path) -> None:
    """An output folder not called ui holds the sprite sheets and animations/ side by side."""
    out_root = tmp / "flat"
    for relative, data in {"hud/a.png": b"HUD", "animations/drops/drops.glb": b"DROPS"}.items():
        path = out_root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    with Fakes() as fakes:
        fakes.writes = {"gen_hud": WRITES["gen_hud"], "gen_drops": {"drops.glb": b"DROPS"}}
        code, text = run("--check", out_root)
    equal(code, 0, f"exit code: {text}")
    equal(fakes.log[-1][2], out_root, "the families' folder")


def check_default_folder(tmp: Path) -> None:
    with Fakes() as fakes:
        fakes.writes = {"gen_hud": {"no-such-file.png": b"x"}}
        code, text = run("--check")
    equal(code, 1, f"exit code: {text}")
    expect(REPO / "dream" / "ui" / "no-such-file.png" in fakes.read, f"not compared with dream/: {fakes.read}")
    expect(not (REPO / "dream" / "ui" / "no-such-file.png").exists(), "--check wrote below dream/")
    expect(not fakes.folders["gen_hud"].resolve().is_relative_to(REPO), "a generator was given a repository folder")


def check_assets_only(tmp: Path) -> None:
    for report, expected in ((kit.Report((), ("a",), (), {}), 0), (kit.Report((), (), ("worn.body.a",), {}), 1),
                             (kit.Report((), (), (), {"worn.body.a": "ArtError: no"}), 1)):
        with Fakes() as fakes:
            fakes.report = report
            code, text = run("--check", "--only", "worn.*")
        equal(code, expected, f"exit code with {report}")
        equal(fakes.log, [("discover", TOOLS), ("build", ("worn.body.a", "worn.body.b"), REPO / "dream", None, False)],
              "calls")
        expect(expected == 0 or "worn.body.a" in text, f"the asset is not named: {text}")
    with Fakes() as fakes:
        fakes.report = kit.Report((), (), ("worn.body.a",), {})
        code, text = run("--check", shipped_tree(tmp, "clean"))
    equal(code, 1, f"a stale asset after clean old generators (their files are not written here): {text}")
    with Fakes() as fakes:
        code, _ = run("--check", "--tables", "body_form")
    equal((code, fakes.log), (0, [("tables", TOOLS, ("body_form",), False)]), "--check --tables")


CASES = (old_order_and_folders, old_by_name, full_run, full_run_without_assets, failed_asset, old_generator_raises,
         exit_code_of_the_script, only_matching_sorted, only_without_match, tables, tables_unknown_and_failed, workers,
         workers_wrong, wrong_use, check_same, check_different, check_other_folder, check_default_folder,
         check_assets_only)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--full", action="store_true", help="the same cases; there is nothing longer to run")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    args = parser.parse_args()
    cases = [c for c in CASES if args.only is None or fnmatch.fnmatchcase(c.__name__, args.only)]
    if not cases:
        print(f"no case matches {args.only!r}")
        return 2
    problems = 0
    for case in cases:
        try:
            with tempfile.TemporaryDirectory() as tmp:
                case(Path(tmp))
        except (Exception, SystemExit) as error:
            problems += 1
            print(f"FAIL {case.__name__}: {type(error).__name__}: {' '.join(str(error).split())}")
    print(f"artkit build: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
