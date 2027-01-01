"""Watches generation and gate runs for accept_generation.py and accept_plain_gates.py.

Run as a script it is the driver of one build: `_generation_watch.py <out_root> <workers|default>` asks ArtKit for the
family assets and builds them into <out_root>. It runs in a process of its own, so that the watch put on its path
reaches it and every process it starts.
"""
import ast
import contextlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import venv
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[3]
REPO = TOOLS.parents[1]
BASE = "1fbfac0d"
# Modules that only a generator with its output committed may use (R204, R205).
OPTIONAL = ("scipy", "skimage", "xatlas", "fast_simplification")
ASSET_FOLDERS = ("equipment", "clips/human")
ART_SUFFIXES = (".glb", ".gltf", ".bin", ".png", ".jpg")
# Manifests and tables that a generator writes; other JSON below dream/ is content written by hand.
GENERATED_JSON = ("animations/equipment/", "animations/clips/", "animations/drops/", "ui/")

# Put on the path of a build: says which process runs which asset module, and keeps each one busy long enough that
# processes which run side by side are seen to overlap.
BUILD_WATCH = '''
import json, os, sys, time

LOG = os.environ.get("GENERATION_WATCH_LOG")
ROOT = os.path.normcase(os.environ.get("GENERATION_WATCH_TOOLS", ""))
FOLDERS = %(folders)r
STRETCH = float(os.environ.get("GENERATION_WATCH_STRETCH", "0"))
# A process id is given out again once a process has ended, so each process also carries its start.
STARTED = time.time_ns()

# A file for each process: lines that several append to one file can be lost.
def record(asset, what):
    line = {"pid": os.getpid(), "process": [os.getpid(), STARTED], "asset": asset, "what": what, "at": time.time()}
    os.makedirs(LOG, exist_ok=True)
    with open(os.path.join(LOG, "%%d-%%d.jsonl" %% (os.getpid(), STARTED)), "a", encoding="utf-8") as log:
        log.write(json.dumps(line) + "\\n")

def watch(event, args):
    if event != "exec" or getattr(args[0], "co_name", "") != "<module>":
        return
    path = os.path.normcase(os.path.abspath(args[0].co_filename))
    folder, name = os.path.split(path)
    for below in FOLDERS:
        if folder == os.path.join(ROOT, os.path.normcase(below)) and not name.startswith("_"):
            asset = below.split("/")[0] + "/" + os.path.splitext(name)[0]
            record(asset, "enter")
            time.sleep(STRETCH)
            record(asset, "leave")

if LOG and ROOT:
    sys.addaudithook(watch)
''' % {"folders": ASSET_FOLDERS}

# Installed into the bare environment of the gates: refuses the optional packages and every connection that leaves
# the machine, and notes both, so that a gate which catches the error and goes on is still seen.
GATE_WATCH = '''
import importlib.abc, json, os, sys, time

LOG = %(log)r
OPTIONAL = %(optional)r
WATCHED = {os.path.normcase(path) for path in %(watched)r}
LOCAL = ("", "localhost", "127.0.0.1", "::1", "0.0.0.0", "::")

OWN = os.path.join(LOG, "%%d-%%d.jsonl" %% (os.getpid(), time.time_ns()))

# A file for each process: lines that several append to one file can be lost.
def record(kind, what):
    os.makedirs(LOG, exist_ok=True)
    with open(OWN, "a", encoding="utf-8") as log:
        log.write(json.dumps({"kind": kind, "what": what}) + "\\n")

class Refuse(importlib.abc.MetaPathFinder):
    def find_spec(self, name, path=None, target=None):
        if name.split(".")[0] in OPTIONAL:
            record("import", name)
            raise ModuleNotFoundError("refused: " + name, name=name)
        return None

def watch(event, args):
    if event == "open" and isinstance(args[0], str):
        path = os.path.normcase(os.path.abspath(args[0]))
        if path in WATCHED:
            record("open", path)
        return
    if event == "socket.connect":
        address = args[1]
        host = address[0] if isinstance(address, tuple) else ""
    elif event in ("socket.getaddrinfo", "socket.gethostbyname"):
        host = args[0]
    else:
        return
    host = host.decode() if isinstance(host, bytes) else host or ""
    if host not in LOCAL and not host.startswith("127."):
        record("connect", host)
        raise OSError("refused: no network in a gate (" + host + ")")

sys.meta_path.insert(0, Refuse())
sys.addaudithook(watch)
'''


# processes ------------------------------------------------------------------------------------

def run(command: list, *, env: dict | None = None, seconds: float = 900) -> tuple[int, str]:
    """Runs a command of this repository; after `seconds` it and what it started are ended."""
    process = subprocess.Popen([str(part) for part in command], cwd=REPO, env=env, stdout=subprocess.PIPE,
                               stderr=subprocess.STDOUT, text=True, errors="replace")
    try:
        output, _ = process.communicate(timeout=seconds)
    except subprocess.TimeoutExpired:
        if os.name == "nt":
            subprocess.run(["taskkill", "/F", "/T", "/PID", str(process.pid)], capture_output=True, check=False)
        process.kill()
        output, _ = process.communicate()
        return 124, f"{output}\nended after {seconds} s"
    return process.returncode, output


def git(*arguments: str) -> list[str]:
    done = subprocess.run(["git", "-c", "core.quotepath=false", *arguments], cwd=REPO, capture_output=True, text=True,
                          encoding="utf-8", check=True)
    return [line for line in done.stdout.splitlines() if line]


@contextlib.contextmanager
def checkout_unchanged():
    """Fails when what is inside changes a tracked file or leaves a new one that git does not ignore."""
    def state():
        return git("status", "--porcelain") + git("diff", "--stat")

    before = state()
    yield
    after = state()
    assert after == before, f"the checkout changed: {sorted(set(after) ^ set(before))}"


def records(folder: Path) -> list[dict]:
    """The lines of every process, those of one process in their order."""
    return [json.loads(line) for path in sorted(folder.glob("*.jsonl"))
            for line in path.read_text(encoding="utf-8").splitlines() if line]


# new art --------------------------------------------------------------------------------------

def is_art(path: str) -> bool:
    """Whether a path below dream/ is a piece of art."""
    path = path.removeprefix("dream/")
    if not path.startswith(("animations/", "ui/")):
        return False
    return path.endswith(ART_SUFFIXES) or (path.endswith(".json") and path.startswith(GENERATED_JSON))


def new_art() -> list[str]:
    """The art below dream/ that was added or changed since the analysed commit, relative to dream/."""
    changed = git("diff", "--name-only", "--no-renames", "--diff-filter=AM", BASE, "--", "dream")
    changed += git("ls-files", "--others", "--exclude-standard", "--", "dream")
    return sorted({path.removeprefix("dream/") for path in changed if is_art(path)})


def files(root: Path) -> dict[str, bytes]:
    return {path.relative_to(root).as_posix(): path.read_bytes() for path in sorted(root.rglob("*")) if path.is_file()}


def differences(built: dict[str, bytes], wanted: dict[str, bytes]) -> list[str]:
    """What keeps `built` from being byte for byte the same art as `wanted`, which may hold more files."""
    if not built:
        return ["nothing was built"]
    problems = []
    for path, data in sorted(built.items()):
        if path not in wanted:
            problems.append(f"{path}: built, but not there to compare with")
        elif wanted[path] != data:
            problems.append(f"{path}: {len(data)} bytes built, {len(wanted[path])} there, not the same")
    return problems


# builds ---------------------------------------------------------------------------------------

class Build:
    """One run of ArtKit's build in a process of its own, watched."""

    def __init__(self, folder: Path, workers: int | None, stretch: float = 0.):
        self.out = folder / "dream"
        self.out.mkdir(parents=True)
        log = folder / "watch"
        (folder / "sitecustomize.py").write_text(BUILD_WATCH, encoding="utf-8")
        env = dict(os.environ, PYTHONPATH=str(folder), PYTHONDONTWRITEBYTECODE="1",
                   GENERATION_WATCH_LOG=str(log), GENERATION_WATCH_TOOLS=str(TOOLS),
                   GENERATION_WATCH_STRETCH=str(stretch))
        code, output = run([sys.executable, "-B", Path(__file__).resolve(), self.out,
                            "default" if workers is None else workers], env=env, seconds=3600)
        lines = [line for line in output.splitlines() if line.startswith("RESULT ")]
        assert code == 0 and lines, f"the build with {workers or 'the default'} workers ended with {code}:\n{output[-3000:]}"
        result = json.loads(lines[-1].removeprefix("RESULT "))
        assert "missing" not in result, f"ArtKit cannot build the new art yet: {result['missing']}"
        self.driver: int = result["driver"]
        self.jobs: list[tuple[str, str]] = [tuple(job) for job in result["jobs"]]
        assert self.jobs, "no asset to build: ArtKit finds none in the families equipment, clips and figure"
        assert not result["failed"], f"assets that did not build: {result['failed']}"
        self.records = records(log)
        self.files = files(self.out)

    def modules(self) -> list[str]:
        """The built assets that are one module each, as the watch names them."""
        return [f"{family}/{name}" for family, name in self.jobs if family in ("equipment", "clips")]


def drive(out: str, workers: str) -> dict:
    sys.path.insert(0, str(TOOLS))
    from contracts import artkit

    try:
        # The contract does not say whether the root is the tools' folder or the repository.
        jobs = artkit.discover(TOOLS) or artkit.discover(REPO)
        report = artkit.build(jobs, Path(out), None if workers == "default" else int(workers))
    except NotImplementedError as error:
        return {"missing": str(error)}
    return {"driver": os.getpid(), "jobs": [list(job) for job in jobs], "failed": dict(report.failed)}


def _process(line: dict):
    return tuple(line.get("process", (line["pid"],)))


def process_problems(seen: list[dict], driver: int, assets: list[str]) -> list[str]:
    """R206: every asset is built in a process of its own, and more than one of them runs at once."""
    if len(assets) < 2:
        return [f"{len(assets)} assets to build: separate processes cannot be told apart below two"]
    ran: dict[tuple, set[str]] = {}
    for line in seen:
        if line["pid"] != driver:
            ran.setdefault(_process(line), set()).add(line["asset"])
    problems = [f"process {process[0]} built more than one asset: {sorted(names)}"
                for process, names in sorted(ran.items()) if len(names) > 1]
    elsewhere = set().union(*ran.values()) if ran else set()
    problems += [f"{asset}: not built in a process of its own" for asset in assets if asset not in elsewhere]
    if most_at_once(seen, driver) < 2:
        problems.append("by default no two assets are built at once")
    return problems


def most_at_once(seen: list[dict], driver: int) -> int:
    """The largest number of processes other than the driver that were inside an asset at the same time."""
    inside: dict[tuple, int] = {}
    most = 0
    for line in sorted(seen, key=lambda line: (line["at"], line["what"] == "enter")):
        if line["pid"] == driver:
            continue
        inside[_process(line)] = inside.get(_process(line), 0) + (1 if line["what"] == "enter" else -1)
        most = max(most, sum(1 for depth in inside.values() if depth > 0))
    return most


# imports --------------------------------------------------------------------------------------

def imported(source: str) -> set[str]:
    """Every dotted name a source file imports."""
    names: set[str] = set()
    for node in ast.walk(ast.parse(source)):
        if isinstance(node, ast.Import):
            names |= {alias.name for alias in node.names}
        elif isinstance(node, ast.ImportFrom):
            prefix = f"{node.module}." if node.module else ""
            names |= {prefix + alias.name for alias in node.names}
    return names


def users_of(sources: dict[str, str], packages: tuple[str, ...]) -> set[str]:
    """The files that import one of the packages, themselves or through another of the files."""
    names = {path: imported(source) for path, source in sources.items()}
    found = {path for path, used in names.items() if any(name.split(".")[0] in packages for name in used)}
    while True:
        stems = {Path(path).stem for path in found}
        more = {path for path, used in names.items()
                if path not in found and any(set(name.split(".")) & stems for name in used)}
        if not more:
            return found
        found |= more


def constant_name(source: str) -> str | None:
    """The NAME a design gives its asset, which is the name of its file."""
    for node in ast.parse(source).body:
        if (isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == "NAME" for t in node.targets)
                and isinstance(node.value, ast.Constant) and isinstance(node.value.value, str)):
            return node.value.value
    return None


def _plain(name: str) -> str:
    """A file name without what two spellings of it differ in: SkeletonWarrior ships as skeleton_warrior.glb."""
    return "".join(c for c in name.lower() if c.isalnum())


def optional_outputs(sources: dict[str, str], tracked: list[str]) -> tuple[dict[str, list[str]], list[str]]:
    """Of the generators that use an optional package: the tracked files each one made, and what is not committed.

    A skill's scripts/ folder holds the library and its command line, which make nothing without a design.
    """
    outputs: dict[str, list[str]] = {}
    problems = []
    for path in sorted(users_of(sources, OPTIONAL)):
        if path.startswith("skills/") and Path(path).parent.name == "scripts":
            continue
        name = constant_name(sources[path])
        if name is None:
            problems.append(f"{path}: uses an optional package, and no NAME says which file it makes")
            continue
        outputs[path] = [file for file in tracked if file.endswith(".glb") and _plain(Path(file).stem) == _plain(name)]
        if not outputs[path]:
            problems.append(f"{path}: {name}.glb is not tracked by git")
    return outputs, problems


def tracked_sources() -> dict[str, str]:
    return {path: (REPO / path).read_text(encoding="utf-8") for path in git("ls-files", "--", "*.py")
            if (REPO / path).is_file()}


# gates ----------------------------------------------------------------------------------------

class BareGates:
    """An environment without pip that holds only numpy and Pillow, and runs Python gates watched."""

    def __init__(self, folder: Path, watched: list[Path]):
        self.home = folder / "venv"
        venv.EnvBuilder(with_pip=False).create(self.home)
        scripts = "Scripts" if os.name == "nt" else "bin"
        self.python = self.home / scripts / ("python.exe" if os.name == "nt" else "python")
        code, output = run([self.python, "-I", "-c", "import sysconfig; print(sysconfig.get_path('purelib'))"])
        assert code == 0, f"the new environment does not start: {output}"
        self.site = Path(output.strip())
        self._copy_packages()
        self.log = folder / "gates"
        (self.site / "sitecustomize.py").write_text(
            GATE_WATCH % {"log": str(self.log), "optional": OPTIONAL, "watched": [str(path) for path in watched]},
            encoding="utf-8")

    def _copy_packages(self) -> None:
        import numpy
        import PIL

        for package in (numpy, PIL):
            source = Path(package.__file__).resolve().parent
            beside = source.parent
            shutil.copytree(source, self.site / source.name, ignore=shutil.ignore_patterns("__pycache__"))
            # The libraries a wheel carries beside its package, and what says which version it is.
            stem = "pillow" if source.name == "PIL" else source.name
            for extra in beside.iterdir():
                lower = extra.name.lower()
                if extra.is_dir() and (lower == f"{stem}.libs" or (lower.startswith(f"{stem}-")
                                                                  and lower.endswith(".dist-info"))):
                    shutil.copytree(extra, self.site / extra.name)

    def env(self) -> dict:
        env = {key: value for key, value in os.environ.items() if not key.upper().startswith("PYTHON")}
        env["PATH"] = f"{self.python.parent}{os.pathsep}{env.get('PATH', '')}"
        env["PYTHONDONTWRITEBYTECODE"] = "1"
        return env

    def quick_group(self) -> tuple[int, str]:
        shell = shutil.which("powershell") or shutil.which("pwsh")
        assert shell, "no PowerShell to run tools/dev/pygates.ps1 with"
        return run([shell, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", REPO / "tools" / "dev" / "pygates.ps1",
                    "-Group", "quick", "-Python", self.python], env=self.env(), seconds=1800)


@contextlib.contextmanager
def temporary():
    """A folder that is removed afterwards, also after a failure."""
    folder = tempfile.TemporaryDirectory(prefix="generation-", ignore_cleanup_errors=True)
    try:
        yield Path(folder.name)
    finally:
        folder.cleanup()


if __name__ == "__main__":
    print("RESULT " + json.dumps(drive(sys.argv[1], sys.argv[2])))
