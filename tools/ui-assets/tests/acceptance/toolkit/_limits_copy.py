"""A throwaway copy of the repository, the checks run in it, and how a refusal is told from noise.

A broken example and its harmless sibling change the same thing of the same file. A check refuses the broken one
only if it reports a problem there that it does not report for the sibling. Problem lines are compared with every
number taken out, so a comparison of bytes, or of a manifest with a build, says the same for both and counts for nothing.

A check has to print its refusal, not let an exception escape: one that ends in a traceback has crashed. Its FAIL
lines from before the traceback still count; when nothing else tells a refusal, the test fails and names the crash.
"""
from __future__ import annotations

import atexit
import hashlib
import json
import os
import re
import shutil
import stat
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from functools import cache
from pathlib import Path
from typing import NamedTuple

from _limits_glb import PAD_HOOK, pad_glb

REPO = Path(__file__).resolve().parents[5]
TRACKED = ("tools", "skills", "dream")
LEFT_OUT = "dream/animations/library/"
TESTS = "tools/ui-assets/tests"
# The longest one check may take. check_items.py alone has needed 11 minutes on a busy machine, and a check ended
# early would read as a broken test, not as a missing limit.
CHECK_SECONDS = 3600
TRACEBACK = "Traceback (most recent call last)"
SOURCES = "tools/ui-assets/tests/check_sources.py"
GLTF = "tools/ui-assets/gltfwrite.py"
# check_loader.py's budget of dream/ui at 1fbfac0d.
UI_OLD = 16_000_000
# R264 lets all of this change add 60 MB to a bundle, so 100 MB of one folder is absurd under any budget.
UI_ABSURD = 100_000_000
UI_PROBE = "dream/ui/items/zz_limits_probe.bin"
# D-toolchain.md 4.1: check_actors.py, bytes.
ACTOR_OLD = {"villager": 320_000, "human": 320_000, "hound": 420_000, "skeleton": 900_000}
# Over the 16,000,000 bytes that ActorAssetFormat allows any actor file.
ACTOR_ABSURD = 20_000_000


class Check(NamedTuple):
    name: str
    args: tuple[str, ...]  # the script, relative to the root, and its options


def tracked_files(repo: Path) -> list[str]:
    out = subprocess.run(["git", "-C", str(repo), "ls-files", "-z", "--", *TRACKED], capture_output=True, check=True)
    names = [n for n in out.stdout.decode("utf-8").split("\0") if n]
    return [n for n in names if not n.startswith(LEFT_OUT)]


def make_copy(repo: Path, names: list[str]) -> Path:
    """The files `names` of the working tree in a new temporary folder."""
    root = Path(tempfile.mkdtemp(prefix="dream-limits-"))
    try:
        for name in names:
            source = repo / name
            if source.is_file():
                (root / name).parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, root / name)
    except BaseException:
        remove(root)
        raise
    return root


def remove(root: Path) -> None:
    def writable(function, path, _):
        os.chmod(path, stat.S_IWRITE)
        function(path)

    if root.exists():
        shutil.rmtree(root, onerror=writable)


@contextmanager
def temporary_copy(repo: Path, names: list[str]):
    root = make_copy(repo, names)
    try:
        yield root
    finally:
        remove(root)


@cache
def copy(which: str = "broken") -> Path:
    """A copy of this process, made when first asked for and removed when the process ends. There are two, so that a
    broken example and its sibling can be checked at the same time; some checks take minutes."""
    names = tracked_files(REPO)
    assert names, "git lists no tracked file under tools, skills and dream"
    root = make_copy(REPO, names)
    atexit.register(remove, root)
    return root


@contextmanager
def changed(root: Path, files: dict[str, bytes], appended: dict[str, str] | None = None):
    """Writes `files` (path below the root: bytes) and appends `appended` to sources; all is put back afterwards."""
    appended = appended or {}
    before = {name: (root / name).read_bytes() if (root / name).is_file() else None for name in [*files, *appended]}
    try:
        for name, data in files.items():
            (root / name).parent.mkdir(parents=True, exist_ok=True)
            (root / name).write_bytes(data)
        for name, text in appended.items():
            assert before[name] is not None, f"{name} is not there to be changed"
            (root / name).write_bytes(before[name] + text.encode("utf-8"))
        yield
    finally:
        for name, data in before.items():
            if data is None:
                (root / name).unlink(missing_ok=True)
            else:
                (root / name).write_bytes(data)


def listed_checks(root: Path) -> list[Check]:
    """The checks of the art gates of the copy: group art, and what only art-full runs, with its parts."""
    script = str(root / "tools" / "dev" / "pygates.ps1")

    def listing(group: str) -> list[list[str]]:
        out = subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Root",
                              str(root), "-Python", sys.executable, "-Group", group, "-List"],
                             capture_output=True, text=True, timeout=120)
        assert out.returncode == 0, f"pygates -Group {group} -List ends with {out.returncode}: {out.stdout}{out.stderr}"
        return [line.split() for line in out.stdout.splitlines() if line.startswith("art-")]

    checks = [Check(words[0], tuple(words[1:])) for words in listing("art")]
    quick = {c.args[0] for c in checks}
    for words in listing("art-full"):
        name, path = words[0], words[1]
        if path in quick:
            continue
        if "--parts" not in words:
            checks.append(Check(name, tuple(words[1:])))
            continue
        parts = run_check(root, Check(name, tuple(words[1:])), {})
        assert parts.returncode == 0, f"{name} --parts ends with {parts.returncode}: {parts.stdout}"
        checks += [Check(f"{name}-{part}", (path, "--full", "--part", part)) for part in parts.stdout.split()]
    assert checks, "the list of art checks is empty"
    return checks


def older_checks(root: Path, names: tuple[str, ...]) -> list[Check]:
    """The checks directly in tests/ that hold limits of D-toolchain.md 4.1, as long as they exist."""
    return [Check(name, (f"{TESTS}/{name}.py",)) for name in names if (root / TESTS / f"{name}.py").is_file()]


def run_check(root: Path, check: Check, env: dict[str, str]) -> subprocess.CompletedProcess:
    child = {k: v for k, v in os.environ.items() if k != "PYTHONPATH"}
    child.update(env)
    child["PYTHONIOENCODING"] = "utf-8"
    child["PYTHONUNBUFFERED"] = "1"  # so that what a check printed before a crash stands before the traceback
    script = str(root / check.args[0].replace("\\", "/"))
    return subprocess.run([sys.executable, "-B", script, *check.args[1:]], cwd=root, env=child, text=True,
                          encoding="utf-8", errors="replace", stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                          timeout=CHECK_SECONDS)


def crashed(output: str, returncode: int) -> bool:
    return returncode != 0 and TRACEBACK in output


def problem_lines(output: str, returncode: int) -> list[str]:
    """The lines that report a problem. A check that fails without saying FAIL reports with all its lines, unless it
    crashed: then only the FAIL lines before the traceback count."""
    crash = crashed(output, returncode)
    if crash:
        output = output[:output.index(TRACEBACK)]
    lines = [line.strip() for line in output.splitlines() if line.strip()]
    failed = [line for line in lines if re.search(r"\bFAIL\b", line)]
    return failed if failed or returncode == 0 or crash else lines


def template(line: str) -> str:
    """A line without its hashes and numbers."""
    line = re.sub(r"\b(?=[0-9a-f]*\d)[0-9a-f]{8,64}\b", "#", line)
    return re.sub(r"\d+(?:[.,_]\d+)*(?:e[-+]?\d+)?", "#", line)


def new_problems(broken: dict[str, list[str]], sibling: dict[str, list[str]]) -> list[str]:
    """The problem lines of the broken example that no line of the same check for the sibling matches."""
    out = []
    for name, lines in broken.items():
        known = {template(line) for line in sibling.get(name, [])}
        out += [f"{name}: {line}" for line in lines if template(line) not in known]
    return out


class Judged(NamedTuple):
    lines: dict[str, list[str]]  # check -> its problem lines
    crashes: dict[str, str]  # check that crashed -> the last line of its traceback


def judged(results: dict[str, tuple[str, int]]) -> Judged:
    """What each check told, from its output and return code."""
    return Judged({name: problem_lines(*result) for name, result in results.items()},
                  {name: result[0].strip().splitlines()[-1].strip()
                   for name, result in results.items() if crashed(*result)})


def differences(broken: Judged, sibling: Judged) -> tuple[list[str], dict[str, str]]:
    """The new problems of the broken example, and the checks that crashed on either side."""
    # A check that crashed on the sibling gives nothing to compare with.
    compared = {name: lines for name, lines in broken.lines.items() if name not in sibling.crashes}
    crashes = {**broken.crashes, **{f"{name} on the sibling": why for name, why in sibling.crashes.items()}}
    return new_problems(compared, sibling.lines), crashes


def settle(found: list[str], crashes: dict[str, str]) -> list[str]:
    """The refusals; an AssertionError when there are none and a check crashed, since that tells nothing."""
    if found or not crashes:
        return found
    raise AssertionError("crashed, so nothing is told: " + "; ".join(f"{n}: {why}" for n, why in crashes.items()))


def judge(root: Path, checks: list[Check], files: dict[str, bytes], appended: dict[str, str] | None = None,
          env: dict[str, str] | None = None) -> Judged:
    """What every check tells while the copy holds these changes."""
    with changed(root, files, appended), ThreadPoolExecutor(max_workers=4) as pool:
        done = pool.map(lambda c: (c.name, run_check(root, c, env or {})), checks)
        # The copy's own path differs from run to run, so it must not make two lines differ.
        return judged({name: (without(result.stdout, root), result.returncode) for name, result in done})


def without(output: str, root: Path) -> str:
    """The output with the root's path, however it is written, replaced."""
    for written in (str(root), root.as_posix(), str(root).replace("\\", "\\\\")):
        output = output.replace(written, "<copy>")
    return output


def compare(checks: list[Check], broken: dict, sibling: dict) -> tuple[list[str], dict[str, str]]:
    """The differences of the broken example and the sibling, both checked at once."""
    with ThreadPoolExecutor(max_workers=2) as pool:
        bad = pool.submit(judge, copy(), checks, **broken)
        good = pool.submit(judge, copy("sibling"), checks, **sibling)
        return differences(bad.result(), good.result())


def reading(root: Path, checks: list[Check], words: tuple[str, ...]) -> list[Check]:
    """The checks whose source, or a module of tools/ui-assets it imports, holds one of the words."""
    tools = root / "tools" / "ui-assets"

    def text_of(path: Path, seen: set[Path]) -> str:
        if path in seen or not path.is_file():
            return ""
        seen.add(path)
        text = path.read_text(encoding="utf-8", errors="replace")
        for found in re.finditer(r"^\s*(?:from|import)\s+([\w.]+)", text, re.M):
            relative = found.group(1).replace(".", "/") + ".py"
            for base in (path.parent, tools):
                text += text_of(base / relative, seen)
        return text

    def holds(check: Check) -> bool:
        path = root / check.args[0].replace("\\", "/")
        text = f"{check.args[0]} {text_of(path, set())}"
        return any(word in text for word in words)

    return [c for c in checks if holds(c)]


def refusals(words: tuple[str, ...], broken: dict, sibling: dict, older: tuple[str, ...] = ()) -> list[str]:
    """What the checks report for the broken example and not for the sibling; empty: nothing refuses it.

    `broken` and `sibling` are the arguments of judge (files, appended, env). The art checks that read this kind of
    file run first; the other art checks run only when those let it pass, so no refusal is missed.
    """
    root = copy()
    art = listed_checks(root)
    first = reading(root, art, words)
    groups = [first + older_checks(root, older), [c for c in art if c not in first]]
    assert any(groups), "no check to run"
    crashes = {}
    for checks in groups:
        if checks:
            found, failed = compare(checks, broken, sibling)
            if found:
                return found
            crashes |= failed
    return settle([], crashes)


# outside imports ------------------------------------------------------------

def source_probe(source: str) -> list[str]:
    name = "tools/ui-assets/gen_zz_limits_probe.py"
    return source_refusals({"files": {name: source.encode()}}, {"files": {name: b"import math\n"}})


def source_refusals(broken: dict, sibling: dict) -> list[str]:
    checks = older_checks(copy(), ("check_sources",))
    assert checks, "tools/ui-assets/tests/check_sources.py is not there"
    return settle(*compare(checks, broken, sibling))


# the interface's byte budget -----------------------------------------------

def ui_total() -> int:
    return sum(p.stat().st_size for p in (copy() / "dream" / "ui").rglob("*") if p.is_file())


def ui_refusals(size: int) -> list[str]:
    """What is reported once dream/ui holds `size` bytes, and not while it holds 16 bytes more than today."""
    add = size - ui_total()
    assert add > 16, f"dream/ui already holds {ui_total()} bytes, over the {size} of this example"
    return refusals(("dream/ui", '"ui"'), {"files": {UI_PROBE: bytes(add)}}, {"files": {UI_PROBE: bytes(16)}},
                    older=("check_loader",))


# generators that are made to build something absurd ------------------------

def hooked(files: dict, hook: tuple[str, str], env: dict) -> dict:
    """The arguments of judge for a generator with `hook` added; the mark file says whether the hook acted."""
    return {"files": files, "appended": {hook[0]: hook[1]}, "env": {**env, "LIMITS_MARK": str(_mark())}}


@cache
def _mark() -> Path:
    folder = tempfile.TemporaryDirectory(prefix="dream-limits-mark-")
    _keep.append(folder)  # removed when the process ends
    return Path(folder.name) / "mark"


_keep: list = []


def acted() -> str:
    mark = _mark()
    return "" if mark.is_file() else " (the copy's generator never built the shipped file that was to be changed)"


def padded(sizes: dict[str, int]) -> dict:
    """The files `sizes` names, each of that many bytes, on disk and as their generators build them."""
    files, hashes = {}, {}
    for name, size in sizes.items():
        data = (copy() / name).read_bytes()
        files[name] = pad_glb(data, size)
        hashes[hashlib.sha1(data).hexdigest()] = size
    return hooked(files, (GLTF, PAD_HOOK), {"LIMITS_PAD": json.dumps(hashes)})


def room(name: str) -> int:
    """The smallest harmless growth of a file: its size and 128 bytes, a multiple of 4."""
    return ((copy() / name).stat().st_size + 128) // 4 * 4


# the actors' byte ceilings -------------------------------------------------

def actors() -> dict[str, int]:
    """Each generated actor file and its ceiling of 1fbfac0d."""
    root = copy() / "dream" / "animations"
    paths = [*sorted((root / "npcs").glob("*.glb")), root / "enemies" / "hound.glb", root / "enemies" / "skeleton.glb"]
    out = {}
    for path in paths:
        if path.is_file():
            old = next((v for k, v in ACTOR_OLD.items() if path.stem.startswith(k)), None)
            assert old, f"{path.name}: 4.1 names no ceiling of an actor of this name"
            out[path.relative_to(copy()).as_posix()] = old
    kinds = {Path(name).stem.split("-")[0] for name in out}
    assert kinds & {"villager", "human"} and {"hound", "skeleton"} <= kinds, f"actors are missing: only {sorted(out)}"
    return out


def actor_problems(sizes: dict[str, int]) -> Judged:
    root = copy()
    checks = older_checks(root, ("check_actors",))
    assert checks, "tools/ui-assets/tests/check_actors.py is not there"
    return judge(root, checks, **padded(sizes))


@cache
def actor_sibling() -> Judged:
    return actor_problems({name: room(name) for name in actors()})


def refused_actors(sizes: dict[str, int]) -> set[str]:
    """The files of `sizes` that check_actors.py refuses at these sizes."""
    found, crashes = differences(actor_problems(sizes), actor_sibling())
    if crashes:  # it judges each file by itself, so a crash leaves the files after it unjudged
        settle([], crashes)
    return {name for name in sizes if any(Path(name).stem in line for line in found)}


# new items -----------------------------------------------------------------

def item_refusals(broken: dict, sibling: dict) -> list[str]:
    return refusals(("equipment",), {"files": broken}, {"files": sibling})
