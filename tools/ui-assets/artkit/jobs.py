"""Finds the assets of the families, builds each in its own process and replaces the files atomically.

A family is a folder that holds _family.py, imported by its folder name from sys.path. One process builds one asset
and hands its bytes back; only the caller's process writes. A report names files by their path under dream/, tables
by their name, and a failed asset as "family/name".
"""
from __future__ import annotations

import os
import time
from concurrent.futures import ProcessPoolExecutor, ThreadPoolExecutor
from concurrent.futures.process import BrokenProcessPool
from pathlib import Path
from typing import Sequence

from contracts._forward import target
from contracts.artkit import ArtError, Job, Output, OutputError, Report, Table

# what each family may write under dream/, by the name of the asset
PATHS = {
    "equipment": ("animations/equipment/{}.glb", "animations/equipment/{}.drop.glb",
                  "animations/equipment/{}.json"),
    "clips": ("animations/clips/human/{}.glb",),
    "figure": ("animations/players/{}.glb", "animations/npcs/{}.glb"),
}
# the generated files outside dream/, below tools/ui-assets
TABLES = {
    "body_form": "contracts/body_form.json",
    "fit_poses": "clips/_fit_poses.json",
    "play_moments": "clips/_play_moments.json",
}
TEMPORARY = ".artkit-tmp"
TRIES = 10
PAUSE_SECONDS = .1
LEFT_OVER_SECONDS = 3600
BLAS_THREADS = "OPENBLAS_NUM_THREADS"


# families ------------------------------------------------------------------------------------

def _member(family: str, name: str):
    return target(f"{family}._family", family, name)


def _families(root: Path) -> list[str]:
    """The family folders of `root`, each proven to be the one that an import of its name gives."""
    found = []
    for path in sorted(root.glob("*/_family.py")):
        family = path.parent.name
        imported = Path(_member(family, "__file__")).resolve()
        if imported != path.resolve():
            raise ArtError(f"{family}: the imported family is {imported}, not {path}")
        found.append(family)
    return found


def discover(root: Path) -> list[Job]:
    """Job(family, name) of every asset below `root`, sorted."""
    return sorted({Job(family, name) for family in _families(Path(root)) for name in _member(family, "assets")()})


def _checked(family: str, name: str, outputs) -> list[tuple[str, bytes]]:
    """The outputs of one asset as (path, data), or an OutputError."""
    plain = not any(c in name for c in "/\\:") and name not in ("", ".", "..")
    allowed = {pattern.format(name) for pattern in PATHS.get(family, ())} if plain else set()
    checked: dict[str, tuple[str, bytes]] = {}
    for output in outputs:
        if output.path not in allowed:
            raise OutputError(f"{family}/{name}: may not write {output.path!r}")
        if not isinstance(output.data, bytes):
            raise OutputError(f"{family}/{name}: {output.path} is {type(output.data).__name__}, not bytes")
        # one file for two spellings on Windows
        if output.path.casefold() in checked:
            raise OutputError(f"{family}/{name}: two outputs name {output.path}")
        checked[output.path.casefold()] = (output.path, output.data)
    return list(checked.values())


def fresh(family: str, name: str) -> list[Output]:
    """What the family builds now, in memory, nothing written; also a name that assets() does not list yet."""
    return [Output(*output) for output in _checked(family, name, _member(family, "build")(name))]


# failures ------------------------------------------------------------------------------------

def _one_line(error: BaseException) -> str:
    return " ".join(f"{type(error).__name__}: {error}".split())


def _describe(family: str, error: BaseException) -> str:
    """The error and the last line of the family's own folder that it passed through."""
    text = _one_line(error)
    try:
        folder = Path(_member(family, "__file__")).resolve().parent
    except Exception:  # the family itself does not import
        return text
    places = []
    trace = error.__traceback__
    while trace is not None:
        places.append((trace.tb_frame.f_code.co_filename, trace.tb_lineno))
        trace = trace.tb_next
    if isinstance(error, SyntaxError) and error.filename:
        places.append((error.filename, error.lineno))
    for filename, line in reversed(places):
        path = Path(filename).resolve()
        if path.is_relative_to(folder):
            return f"{text} ({family}/{path.relative_to(folder).as_posix()}:{line})"
    return text


# workers -------------------------------------------------------------------------------------

def _work(family: str, name: str) -> tuple[list[tuple[str, bytes]] | None, str | None]:
    """In the worker: (outputs, None) or (None, what went wrong). Only plain values go back."""
    try:
        return _checked(family, name, _member(family, "build")(name)), None
    except BaseException as error:  # a module that calls sys.exit is a failed asset like any other
        return None, _describe(family, error)


def _in_own_process(job: Job) -> tuple[list[tuple[str, bytes]] | None, str | None]:
    # a pool of its own: a process that dies breaks only this pool, so it is known whose it was
    try:
        with ProcessPoolExecutor(max_workers=1, max_tasks_per_child=1) as pool:
            return pool.submit(_work, job.family, job.name).result()
    except BrokenProcessPool:
        return None, "the worker process ended without a result"
    except Exception as error:  # no process could be started, or the result could not come back
        return None, _one_line(error)


def _run(jobs: Sequence[Job], workers: int | None) -> list[tuple[list[tuple[str, bytes]] | None, str | None]]:
    """The result of every job, in the order of `jobs`."""
    if not jobs:
        return []
    before = os.environ.get(BLAS_THREADS)
    # read by numpy when a worker loads it; the number of threads must not reach the result
    os.environ[BLAS_THREADS] = "1"
    try:
        with ThreadPoolExecutor(min(16, os.cpu_count() or 1) if workers is None else workers) as threads:
            return list(threads.map(_in_own_process, jobs))
    finally:
        if before is None:
            del os.environ[BLAS_THREADS]
        else:
            os.environ[BLAS_THREADS] = before


# writing -------------------------------------------------------------------------------------

def _same(path: Path, data: bytes) -> bool:
    """Whether the file already holds this art."""
    import artkit

    old = artkit.store.read_file(path)
    return old is not None and artkit.same_art(old, data, path.suffix) is None


def _remove(path: Path) -> None:
    try:
        path.unlink(missing_ok=True)
    except OSError:
        pass  # a later build removes it once it is old


def _replace(path: Path, data: bytes) -> None:
    """The file holds either its old bytes or all of the new ones, whenever the process ends."""
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(f"{path.name}.{os.getpid()}{TEMPORARY}")
    try:
        temporary.write_bytes(data)
        for attempt in range(1, TRIES + 1):
            try:
                os.replace(temporary, path)
                return
            except OSError:  # a running game holds the target open
                if attempt == TRIES:
                    raise
                time.sleep(PAUSE_SECONDS)
    finally:
        _remove(temporary)


def _remove_left_overs(folders) -> None:
    for folder in folders:
        for path in folder.glob(f"*{TEMPORARY}"):
            try:
                age = time.time() - path.stat().st_mtime
            except OSError:
                continue  # another build just renamed or removed it
            if age > LEFT_OVER_SECONDS:
                _remove(path)


def build(jobs: Sequence[Job], out_root: Path, workers: int | None = None, *, write=True) -> Report:
    """Builds every job and writes what is not the same art already; with write=False only compares.

    Nothing is written before all assets are built and their paths checked. Assets are written in the order of their
    names, and of each one the GLBs first, so a manifest never announces a mesh that is not there.
    """
    out_root = Path(out_root)
    jobs = sorted(set(jobs), key=lambda job: (job.name, job.family))
    if write:
        _remove_left_overs({(out_root / pattern).parent for patterns in PATHS.values() for pattern in patterns})
    results = _run(jobs, workers)

    claims: dict[str, list[str]] = {}
    for job, (outputs, _) in zip(jobs, results):
        for path, _data in outputs or ():
            claims.setdefault(path.casefold(), []).append(f"{job.family}/{job.name}")

    written, unchanged, stale, failed = [], [], [], {}
    for job, (outputs, error) in zip(jobs, results):
        asset = f"{job.family}/{job.name}"
        shared = [path for path, _ in outputs or () if len(claims[path.casefold()]) > 1]
        if shared:
            error = f"OutputError: {shared[0]} is claimed by {' and '.join(claims[shared[0].casefold()])}"
        if error is not None:
            failed[asset] = error
            continue
        try:
            for path, data in sorted(outputs, key=lambda output: (not output[0].endswith(".glb"), output[0])):
                if _same(out_root / path, data):
                    unchanged.append(path)
                elif not write:
                    stale.append(path)
                else:
                    _replace(out_root / path, data)
                    written.append(path)
        except Exception as problem:  # the rest of this asset stays as it was
            failed[asset] = _one_line(problem)
    return Report(tuple(written), tuple(unchanged), tuple(stale), failed)


# tables --------------------------------------------------------------------------------------

def _tables_of(family: str) -> list[Table]:
    try:
        tables = _member(family, "tables")
    except NotImplementedError:
        return []  # a family need not have any
    made = list(tables())
    for table in made:
        if table.name not in TABLES:
            raise OutputError(f"{family}: there is no table {table.name!r}")
        if not isinstance(table.data, bytes):
            raise OutputError(f"{family}: table {table.name} is {type(table.data).__name__}, not bytes")
    return made


def build_tables(root: Path, names: Sequence[str] | None, *, write: bool = True) -> Report:
    """The generated files below `root` (tools/ui-assets), those named or all that the families have.

    A name that no family has a table for is a LookupError, and then nothing is written.
    """
    root = Path(root)
    made: dict[str, list[tuple[str, bytes]]] = {}
    failed: dict[str, str] = {}
    for family in _families(root):
        try:
            for table in _tables_of(family):
                made.setdefault(table.name, []).append((family, table.data))
        except Exception as error:
            failed[family] = _describe(family, error)

    wanted = sorted(made) if names is None else sorted(set(names))
    # with a family that failed, a missing table may well be its own, and its failure says more
    unknown = [name for name in wanted if name not in made and (name not in TABLES or not failed)]
    if unknown:
        raise LookupError(f"no table {', '.join(unknown)}")
    if write:
        _remove_left_overs({(root / path).parent for path in TABLES.values()})

    written, unchanged, stale = [], [], []
    for name in wanted:
        if name not in made:
            continue
        if len(made[name]) > 1:
            for family, _ in made[name]:
                failed[family] = f"OutputError: table {name} is claimed by {' and '.join(f for f, _ in made[name])}"
            continue
        family, data = made[name][0]
        path = root / TABLES[name]
        try:
            if _same(path, data):
                unchanged.append(name)
            elif not write:
                stale.append(name)
            else:
                _replace(path, data)
                written.append(name)
        except Exception as error:
            failed[family] = _one_line(error)
    return Report(tuple(written), tuple(unchanged), tuple(stale), failed)
