"""Proves artkit.jobs on made-up families in temporary folders: discovery, one process per asset, atomic replacement.

Usage: python check_artkit_jobs.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from types import SimpleNamespace

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

GATE = "quick"
FAMILIES = ("equipment", "clips", "figure")
DIES_AT_RENAME = 7

# A made-up family. PLAN gives each asset either its outputs, as (path, data) pairs, or a way to fail.
FAMILY = '''import os
import sys
import time

from contracts.artkit import Output, Table

PLAN = {plan!r}
LISTED = {listed!r}
TABLES = {tables!r}


def assets():
    return list(LISTED)


def fail_here():
    raise KeyError("no such band")


def build(name):
    made = PLAN[name]
    if made == "raise":
        fail_here()
    if made == "exit":
        sys.exit("gave up")
    if made == "die":
        os._exit(3)
    if made == "syntax":
        compile("x = 1\\ny = (\\n", os.path.join(os.path.dirname(__file__), "broken.py"), "exec")
    if made == "env":
        seen = os.environ.get("OPENBLAS_NUM_THREADS", "unset")
        return [Output("animations/equipment/%s.json" % name, seen.encode())]
    if isinstance(made, float):
        time.sleep(made)
        made = [("animations/equipment/%s.glb" % name, b"slow " + name.encode())]
    return [Output(path, data) for path, data in made]
'''

TABLES = '''

def tables():
    if TABLES == "raise":
        fail_here()
    return [Table(name, data) for name, data in TABLES]
'''

jobs = None
kit = None


def load() -> None:
    """The module under test, and a small stand-in for each neighbour that is not there."""
    global jobs, kit
    jobs = importlib.import_module("artkit.jobs")
    kit = importlib.import_module("contracts.artkit")
    package = importlib.import_module("artkit")
    if not hasattr(package, "same_art"):
        package.same_art = same_art
    if not hasattr(package, "store"):
        package.store = SimpleNamespace(read_file=read_file)


def same_art(a: bytes, b: bytes, suffix: str):
    if a == b or (suffix == ".json" and json.loads(a) == json.loads(b)):
        return None
    return "differs"


def read_file(path: Path):
    return path.read_bytes() if path.is_file() else None


def expect(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def raises(kind, action) -> BaseException:
    try:
        action()
    except NotImplementedError:
        raise
    except kind as error:
        return error
    raise AssertionError(f"no {kind.__name__}")


def forget_families() -> None:
    for name in [m for m in sys.modules if m.split(".")[0] in FAMILIES]:
        del sys.modules[name]
    importlib.invalidate_caches()


def family(root: Path, name: str, plan: dict, *, listed=None, tables=None) -> Path:
    folder = root / name
    folder.mkdir(parents=True, exist_ok=True)
    source = FAMILY.format(plan=plan, listed=sorted(plan) if listed is None else listed, tables=tables)
    path = folder / "_family.py"
    path.write_text(source + ("" if tables is None else TABLES), encoding="utf-8")
    return path


class Made:
    """A temporary folder with made-up families, first on sys.path while it lives."""

    def __enter__(self):
        self.holder = tempfile.TemporaryDirectory()
        base = Path(self.holder.name).resolve()
        self.root, self.out = base / "tools", base / "dream"
        self.root.mkdir()
        self.out.mkdir()
        forget_families()
        sys.path.insert(0, str(self.root))
        return self

    def __exit__(self, *exc):
        sys.path.remove(str(self.root))
        forget_families()
        self.holder.cleanup()

    def put(self, path: str, data: bytes) -> Path:
        target = self.out / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        return target

    def files(self, folder: Path | None = None) -> dict:
        folder = folder or self.out
        return {p.relative_to(folder).as_posix(): p.read_bytes() for p in sorted(folder.rglob("*")) if p.is_file()}


class Renames:
    """Records every os.replace; `before(number, target)` may step in ahead of the real one."""

    def __init__(self, before=None):
        self.targets: list[str] = []
        self.before = before

    def __enter__(self):
        self.real = os.replace

        def replace(source, target):
            self.targets.append(Path(target).name)
            if self.before:
                self.before(len(self.targets), Path(target))
            self.real(source, target)

        os.replace = replace
        return self

    def __exit__(self, *exc):
        os.replace = self.real


def item(name: str, mark: bytes = b"new") -> list:
    """What an equipment asset makes, the manifest first so that the order is the writer's own."""
    stem = f"animations/equipment/{name}"
    return [(f"{stem}.json", b'{"of": "' + mark + b'"}'), (f"{stem}.drop.glb", mark + b" drop"),
            (f"{stem}.glb", mark + b" mesh")]


def job(name: str, of: str = "equipment"):
    return kit.Job(of, name)


# cases ----------------------------------------------------------------------------------------

def discovers_sorted_jobs(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {}, listed=["b", "a.one"])
        family(made.root, "clips", {}, listed=["walk"])
        (made.root / "figure").mkdir()
        got = jobs.discover(made.root)
        expected = [job("walk", "clips"), job("a.one"), job("b")]
        expect(got == expected and all(isinstance(j, kit.Job) for j in got), f"got {got}")


def refuses_a_family_from_elsewhere(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {}, listed=["a"])
        other = made.root.parent / "other"
        family(other, "equipment", {}, listed=["b"])
        raises(kit.ArtError, lambda: jobs.discover(other))


def same_bytes_for_any_process_count(full: bool) -> None:
    runs = [(1, False), (1, True), (4, False), (4, True), (16, False), (16, True)] if full else \
        [(1, False), (4, True), (16, False)]
    with Made() as made:
        plan = {name: item(name) for name in "abc"}
        family(made.root, "equipment", plan)
        wanted = {path: data for outputs in plan.values() for path, data in outputs}
        for workers, backwards in runs:
            out = made.root.parent / f"out-{workers}-{backwards}"
            order = sorted((job(n) for n in plan), reverse=backwards)
            report = jobs.build(order, out, workers)
            expect(not report.failed, f"{workers} workers: {report.failed}")
            expect(made.files(out) == wanted, f"{workers} workers, backwards {backwards}: {made.files(out)}")
            expect(sorted(report.written) == sorted(wanted) and not report.unchanged and not report.stale,
                   f"report: {report}")


def writes_in_name_order_and_meshes_first(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": 1.5, "b": item("b")})
        with Renames() as seen:
            report = jobs.build([job("b"), job("a")], made.out, 2)
        expect(not report.failed, f"{report.failed}")
        expect(seen.targets == ["a.glb", "b.drop.glb", "b.glb", "b.json"], f"renamed in the order {seen.targets}")


def reports_only_the_asset_that_raises(full: bool) -> None:
    with Made() as made:
        path = family(made.root, "equipment",
                      {"a": item("a"), "b": "raise", "c": item("c"), "d": "exit", "e": "syntax"})
        old = made.put("animations/equipment/b.glb", b"old")
        report = jobs.build([job(n) for n in "abcde"], made.out, 4)
        expect(sorted(report.failed) == ["equipment/b", "equipment/d", "equipment/e"], f"failed: {report.failed}")
        line = path.read_text(encoding="utf-8").splitlines().index('    raise KeyError("no such band")') + 1
        text = report.failed["equipment/b"]
        expect("KeyError" in text and "no such band" in text and f"_family.py:{line}" in text and "\n" not in text,
               f"b: {text!r}")
        expect("SystemExit" in report.failed["equipment/d"], f"d: {report.failed['equipment/d']!r}")
        expect("SyntaxError" in report.failed["equipment/e"] and "broken.py:2" in report.failed["equipment/e"],
               f"e: {report.failed['equipment/e']!r}")
        expect(old.read_bytes() == b"old", "the old file of the failed asset changed")
        expect(len(report.written) == 6 and len(made.files()) == 7, f"written {report.written}")


def reports_only_the_asset_whose_process_ends(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": 0.5, "b": "die", "c": 0.5})
        report = jobs.build([job(n) for n in "abc"], made.out, 3)
        expect(list(report.failed) == ["equipment/b"], f"failed: {report.failed}")
        expect(sorted(made.files()) == ["animations/equipment/a.glb", "animations/equipment/c.glb"],
               f"{sorted(made.files())}")


def refuses_paths_that_are_not_the_assets_own(full: bool) -> None:
    with Made() as made:
        glb = "animations/equipment/"
        family(made.root, "equipment", {
            "up": [(glb + "up.glb", b"1"), ("../x", b"1")],
            "other": [(glb + "else.glb", b"1")],
            "root": [(str(made.out / "root.glb"), b"1")],
            "x": [(glb + "x.drop.glb", b"1")],
            "x.drop": [(glb + "x.drop.glb", b"2")],
            "twice": [(glb + "twice.glb", b"1"), (glb + "TWICE.glb", b"2")],
            "good": item("good")})
        family(made.root, "clips", {"walk": [("animations/players/walk.glb", b"1")]})
        family(made.root, "figure", {"human": [("animations/players/human.glb", b"body")],
                                     "human-smith": [("animations/npcs/human-smith.glb", b"smith")]})
        names = ("up", "other", "root", "x", "x.drop", "twice", "good")
        every = [job(n) for n in names] + [job("walk", "clips"), job("human", "figure"), job("human-smith", "figure")]
        report = jobs.build(every, made.out, 8)
        bad = ["clips/walk"] + sorted(f"equipment/{n}" for n in names if n != "good")
        expect(sorted(report.failed) == bad, f"failed: {sorted(report.failed)}")
        expect(all("OutputError" in text for text in report.failed.values()), f"{report.failed}")
        wanted = [f"{glb}good.drop.glb", f"{glb}good.glb", f"{glb}good.json",
                  "animations/npcs/human-smith.glb", "animations/players/human.glb"]
        expect(sorted(made.files()) == sorted(wanted), f"{sorted(made.files())}")
        expect(not (made.out.parent / "x").exists(), "a file was written outside the output folder")


def leaves_the_same_art_and_names_the_stale(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": item("a")})
        stem = "animations/equipment/a"
        same = made.put(f"{stem}.json", b'{"of":   "new"}')
        made.put(f"{stem}.glb", b"old mesh")
        before = made.files()
        checked = jobs.build([job("a")], made.out, write=False)
        expect(sorted(checked.stale) == [f"{stem}.drop.glb", f"{stem}.glb"], f"stale: {checked.stale}")
        expect(checked.unchanged == (f"{stem}.json",) and not checked.written and not checked.failed, f"{checked}")
        expect(made.files() == before, "a run that only compares wrote")
        os.utime(same, (1_000_000, 1_000_000))
        report = jobs.build([job("a")], made.out)
        expect(report.unchanged == (f"{stem}.json",) and len(report.written) == 2 and not report.stale, f"{report}")
        expect(same.stat().st_mtime == 1_000_000 and same.read_bytes() == before[f"{stem}.json"],
               "a file with the same art was touched")


def a_held_target_is_tried_ten_times(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": item("a")})
        stem = "animations/equipment/a"
        made.put(f"{stem}.glb", b"old mesh")
        manifest = made.put(f"{stem}.json", b'{"of": "old"}')
        with open(made.out / f"{stem}.glb", "rb"), Renames() as seen:
            started = time.monotonic()
            report = jobs.build([job("a")], made.out)
            took = time.monotonic() - started
        expect(seen.targets.count("a.glb") == 10, f"{seen.targets.count('a.glb')} tries")
        expect(took >= .9, f"the tries took {took:.2f} s")
        expect(list(report.failed) == ["equipment/a"] and "a.glb" in report.failed["equipment/a"], f"{report.failed}")
        expect((made.out / f"{stem}.glb").read_bytes() == b"old mesh", "the held file changed")
        expect(manifest.read_bytes() == b'{"of": "old"}', "the manifest went ahead of its mesh")
        expect(not [p for p in made.files() if p.endswith(".artkit-tmp")], f"left over: {sorted(made.files())}")


def a_target_let_go_is_replaced(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": item("a")})
        target = made.put("animations/equipment/a.glb", b"old mesh")
        handle = open(target, "rb")
        try:
            with Renames(lambda number, to: handle.close() if number == 4 else None):
                report = jobs.build([job("a")], made.out)
        finally:
            handle.close()
        expect(not report.failed and target.read_bytes() == b"new mesh", f"{report.failed}")


def die_at_the_rename(root: Path, out: Path) -> None:
    """The child of the case below: builds, and ends itself between writing a file and renaming it."""
    load()
    sys.path.insert(0, str(root))

    def die(source, target):
        # the temporary name carries the id of the process that writes; a venv's launcher has another one
        named = Path(source).name == f"{Path(target).name}.{os.getpid()}.artkit-tmp"
        os._exit(DIES_AT_RENAME if named else DIES_AT_RENAME + 1)

    os.replace = die
    jobs.build([job("a")], out, 1)


def a_kill_before_the_rename_keeps_the_old_file(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": [("animations/equipment/a.glb", b"new mesh")]})
        target = made.put("animations/equipment/a.glb", b"old mesh")
        child = subprocess.Popen([sys.executable, __file__, "--die", str(made.root), str(made.out)],
                                 stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            code = child.wait(timeout=60)
        finally:
            if child.poll() is None:
                child.kill()
        expect(code == DIES_AT_RENAME, f"the child ended with {code}")
        expect(target.read_bytes() == b"old mesh", "the old file is not whole")
        left = list(target.parent.glob("a.glb.*.artkit-tmp"))
        expect(len(left) == 1 and left[0].read_bytes() == b"new mesh", f"files: {sorted(made.files())}")


def removes_only_old_temporary_files(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {})
        folders = ("equipment", "clips/human", "players", "npcs")
        old = [made.put(f"animations/{f}/a.glb.11.artkit-tmp", b"x") for f in folders]
        young = made.put("animations/equipment/b.glb.12.artkit-tmp", b"x")
        keep = made.put("animations/equipment/c.glb", b"x")
        for path, age in [*((p, 3700) for p in old), (young, 3500), (keep, 7200)]:
            os.utime(path, (time.time() - age,) * 2)
        jobs.build([], made.out, write=False)
        expect(all(p.exists() for p in old), "a run that only compares removed a file")
        jobs.build([], made.out)
        expect(not any(p.exists() for p in old), "an old temporary file stayed")
        expect(young.exists() and keep.exists(), "a young temporary file or a real file went")


def workers_get_one_blas_thread(full: bool) -> None:
    before = os.environ.get("OPENBLAS_NUM_THREADS")
    try:
        with Made() as made:
            family(made.root, "equipment", {"a": "env"})
            for value in (None, "7"):
                os.environ.pop("OPENBLAS_NUM_THREADS", None)
                if value:
                    os.environ["OPENBLAS_NUM_THREADS"] = value
                out = made.root.parent / f"env-{value}"
                report = jobs.build([job("a")], out)
                expect(not report.failed, f"{report.failed}")
                expect((out / "animations/equipment/a.json").read_bytes() == b"1", "a worker saw another value")
                expect(os.environ.get("OPENBLAS_NUM_THREADS") == value, "the parent's value was not put back")
    finally:
        os.environ.pop("OPENBLAS_NUM_THREADS", None)
        if before is not None:
            os.environ["OPENBLAS_NUM_THREADS"] = before


def fresh_builds_in_memory(full: bool) -> None:
    with Made() as made:
        family(made.root, "equipment", {"a": item("a"), "new": item("new"), "up": [("../x", b"1")], "r": "raise"},
               listed=["a"])
        got = jobs.fresh("equipment", "new")
        expect(got == [kit.Output(path, data) for path, data in item("new")], f"got {got}")
        expect(not made.files() and sorted(p.name for p in made.root.parent.iterdir()) == ["dream", "tools"],
               "fresh wrote a file")
        raises(kit.OutputError, lambda: jobs.fresh("equipment", "up"))
        raises(KeyError, lambda: jobs.fresh("equipment", "r"))


def builds_the_tables_that_exist(full: bool) -> None:
    with Made() as made:
        family(made.root, "figure", {}, tables=[("body_form", b'{"v": 1}')])
        family(made.root, "clips", {}, tables=[("fit_poses", b'{"f": 1}')])
        family(made.root, "equipment", {})
        body, poses = made.root / "contracts/body_form.json", made.root / "clips/_fit_poses.json"

        checked = jobs.build_tables(made.root, None, write=False)
        expect(sorted(checked.stale) == ["body_form", "fit_poses"] and not body.exists() and not poses.exists(),
               f"missing tables are stale and stay missing: {checked}")

        one = jobs.build_tables(made.root, ["fit_poses"])
        expect(one.written == ("fit_poses",) and not one.failed, f"{one}")
        expect(poses.read_bytes() == b'{"f": 1}' and not body.exists(), "another table was touched")

        body.parent.mkdir(exist_ok=True)
        body.write_bytes(b'{"v":1}')
        every = jobs.build_tables(made.root, None)
        expect(sorted(every.unchanged) == ["body_form", "fit_poses"] and not every.written, f"{every}")
        expect(body.read_bytes() == b'{"v":1}', "a table with the same content was rewritten")
        body.write_bytes(b'{"v": 0}')
        expect(jobs.build_tables(made.root, None, write=False).stale == ("body_form",), "a changed table is stale")

        for name in ("play_moments", "no_such"):
            raises(LookupError, lambda: jobs.build_tables(made.root, ["body_form", name]))
        expect(body.read_bytes() == b'{"v": 0}', "a table was written before the wrong name was seen")


def reports_a_family_whose_tables_fail(full: bool) -> None:
    with Made() as made:
        family(made.root, "figure", {}, tables="raise")
        family(made.root, "clips", {}, tables=[("fit_poses", b"{}")])
        family(made.root, "equipment", {}, tables=[("elsewhere", b"{}")])
        for names in (None, ["fit_poses", "body_form"]):
            report = jobs.build_tables(made.root, names)
            expect(sorted(report.failed) == ["equipment", "figure"], f"{names}: {report.failed}")
            expect("KeyError" in report.failed["figure"] and "OutputError" in report.failed["equipment"],
                   f"{report.failed}")
        expect((made.root / "clips/_fit_poses.json").is_file(), "the good table was not written")
        expect(not (made.root / "contracts").exists(), "a failed table was written")


CASES = (discovers_sorted_jobs, refuses_a_family_from_elsewhere, same_bytes_for_any_process_count,
         writes_in_name_order_and_meshes_first, reports_only_the_asset_that_raises,
         reports_only_the_asset_whose_process_ends, refuses_paths_that_are_not_the_assets_own,
         leaves_the_same_art_and_names_the_stale, a_held_target_is_tried_ten_times, a_target_let_go_is_replaced,
         a_kill_before_the_rename_keeps_the_old_file, removes_only_old_temporary_files, workers_get_one_blas_thread,
         fresh_builds_in_memory, builds_the_tables_that_exist, reports_a_family_whose_tables_fail)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN")
    parser.add_argument("--die", nargs=2, metavar=("ROOT", "OUT"), help=argparse.SUPPRESS)
    options = parser.parse_args()
    if options.die:
        die_at_the_rename(Path(options.die[0]), Path(options.die[1]))
        return 0
    cases = [c for c in CASES if not options.only or fnmatch.fnmatch(c.__name__, options.only)]
    if not cases:
        print(f"no case matches {options.only!r}")
        return 2
    load()
    problems = 0
    for case in cases:
        try:
            case(options.full)
        except Exception as error:  # every exception is a problem of that case
            problems += 1
            print(f"FAIL {case.__name__}: {type(error).__name__}: {' '.join(str(error).split())}")
    print(f"artkit jobs: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
