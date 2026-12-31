"""Helpers of the build, suite and archive tests: run a command of the repository and judge what it said.

No process is ever ended here but one this module started, by its id.
"""
import contextlib
import os
import re
import shutil
import subprocess
import sys
import tarfile
import zipfile
from pathlib import Path

from _accept import Skip

ROOT = Path(__file__).resolve().parents[5]
POWERSHELL = ["powershell.exe", "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File"]
# What a self-contained publish of net10.0 takes its runtime from.
FRAMEWORK = "10."
# NuGet's codes for a package that no source holds: the machine lacks it, the checkout is not at fault.
MISSING_PACKAGE = re.compile(r"^.*error NU110[123]:.*$", re.M)
# An export is about 550 MB, a published bundle about 600 MB, and the archive comes on top.
FREE_BYTES_NEEDED = 4 * 1024 ** 3


def child_environment() -> dict:
    """The caller's environment without what the acceptance runner set, so that a child starts no acceptance test."""
    env = dict(os.environ)
    for name in ("DREAM_ACCEPTANCE", "PYTHONPATH"):
        env.pop(name, None)
    env.update(DOTNET_CLI_UI_LANGUAGE="en", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", NuGetAudit="false",
               MSBUILDDISABLENODEREUSE="1", DOTNET_CLI_USE_MSBUILD_SERVER="0", UseSharedCompilation="false")
    return env


def run_command(command: list, seconds: int, env: dict | None = None) -> tuple[int, str]:
    """Runs one command from the repository root: its exit code and everything it printed."""
    process = subprocess.Popen(command, cwd=ROOT, env=env or child_environment(), stdin=subprocess.DEVNULL,
                               stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")
    try:
        output, _ = process.communicate(timeout=seconds)
    except BaseException:
        # Our own tree, by the id of the process we started.
        if os.name == "nt":
            subprocess.run(["taskkill", "/PID", str(process.pid), "/T", "/F"], capture_output=True)
        process.kill()
        raise
    return process.returncode, output


def tail(output: str, lines: int = 40) -> str:
    return "\n".join(output.splitlines()[-lines:])


def git(*arguments: str) -> str:
    code, output = run_command(["git", "-c", "core.quotepath=false", *arguments], 300)
    assert code == 0, f"git {' '.join(arguments)} ended with {code}:\n{tail(output)}"
    return output


@contextlib.contextmanager
def checkout_left_alone():
    """Red when the body changed a tracked file or left a new one that git does not ignore."""
    def state() -> str:
        return git("status", "--porcelain", "--untracked-files=all") + git("diff", "HEAD", "--stat")

    before = state()
    yield
    after = state()
    assert after == before, f"the checkout changed.\nbefore:\n{before}\nafter:\n{after}"


def package_folder() -> Path:
    code, output = run_command(["dotnet", "nuget", "locals", "global-packages", "-l"], 120)
    found = re.search(r"global-packages:\s*(.+)", output)
    assert code == 0 and found, f"dotnet did not name its package folder (exit {code}):\n{tail(output)}"
    return Path(found.group(1).strip())


def require_runtime_pack(rid: str, packages: Path) -> None:
    """Skips when the package cache has no runtime to publish a self-contained bundle of this platform with."""
    pack = f"microsoft.netcore.app.runtime.{rid}"
    folder = packages / pack
    if not (folder.is_dir() and any(v.name.startswith(FRAMEWORK) for v in folder.iterdir())):
        raise Skip(f"the runtime pack {pack} ({FRAMEWORK}x) is not in the package cache {packages}")


def judge_restore(code: int, output: str) -> None:
    missing = MISSING_PACKAGE.findall(output)
    if code != 0 and missing:
        raise Skip("the package cache lacks a package the restore needs:\n" + "\n".join(sorted(set(missing))))
    assert code == 0, f"dotnet restore ended with {code}:\n{tail(output)}"


def export_head(sha: str, folder: Path) -> None:
    """The export that package.ps1 -NoRestore builds from: HEAD's files and the marker that says it is whole."""
    packed = folder.with_name(f"{sha}.tar")
    folder.mkdir(parents=True)
    try:
        git("-c", "core.autocrlf=false", "archive", "--format=tar", "-o", str(packed), sha)
        with tarfile.open(packed) as archive:
            archive.extractall(folder, filter="data")
    finally:
        packed.unlink(missing_ok=True)
    (folder / ".export-complete").write_text(sha + "\n", encoding="ascii")


def build_bundle(rid: str, program: str) -> None:
    """tools/dev/package.ps1 makes and verifies the archive of one platform, without the network.

    package.ps1 restores both platforms at once, so the export and its one-platform restore are made here.
    Everything this makes under artifacts/ is removed again.
    """
    packages = package_folder()
    require_runtime_pack(rid, packages)
    sha = git("rev-parse", "HEAD").strip()
    source = ROOT / "artifacts" / "dist-src" / sha
    if source.exists():
        raise Skip(f"{source} is there from another packaging run, which this test does not touch")
    free = shutil.disk_usage(ROOT).free
    if free < FREE_BYTES_NEEDED:
        raise Skip(f"{free / 1024 ** 3:.1f} GB free on the drive of the checkout, an export and a bundle need 4")

    name = f"dream-acceptance-{os.getpid()}-{rid}"
    dist = ROOT / "artifacts" / "dist"
    archive = dist / f"{name}.{'zip' if rid.startswith('win') else 'tar.gz'}"
    env = child_environment()
    # package.ps1 takes `python` from the path when the checkout has no .venv.
    env["PATH"] = str(Path(sys.executable).parent) + os.pathsep + env["PATH"]
    with checkout_left_alone():
        try:
            export_head(sha, source)
            restore_env = dict(env, RuntimeIdentifiers=rid)
            judge_restore(*run_command(["dotnet", "restore", str(source / "dream" / "dream.csproj"),
                                        "-p:SelfContained=true", "--source", str(packages)], 600, restore_env))
            code, output = run_command([*POWERSHELL, str(ROOT / "tools" / "dev" / "package.ps1"), "-Rid", rid,
                                        "-Version", f"acceptance-{os.getpid()}", "-NoRestore"], 900, env)
            if code != 0 and "vcomp140.dll not found" in output:
                raise Skip("this machine has no vcomp140.dll (the Visual C++ redistributable)")
            assert code == 0, f"package.ps1 -Rid {rid} ended with {code}:\n{tail(output)}"
            assert f"verify {rid}: ok" in output, f"package.ps1 did not say it verified the archive:\n{tail(output)}"
            assert archive.is_file(), f"package.ps1 ended with 0 and wrote no {archive}"
            names = archived_names(archive)
            assert f"{name}/{program}" in names, f"{archive.name} holds {len(names)} files and no {name}/{program}"
            print(f"{archive.name}: {len(names)} files, {archive.stat().st_size / 1024 ** 2:.1f} MB")
        finally:
            shutil.rmtree(source, ignore_errors=True)
            shutil.rmtree(dist / rid / name, ignore_errors=True)
            archive.unlink(missing_ok=True)


def archived_names(archive: Path) -> list:
    if archive.suffix == ".zip":
        with zipfile.ZipFile(archive) as packed:
            return packed.namelist()
    with tarfile.open(archive, "r:gz") as packed:
        return packed.getnames()


def missing_pack_is_a_skip(rid: str, other: str, scratch: Path) -> None:
    """The self-test of both archive tests: only the pack of the platform asked for decides."""
    def skipped(packages: Path) -> str | None:
        try:
            require_runtime_pack(rid, packages)
        except Skip as why:
            return str(why)
        return None

    empty, others, old, held = (scratch / n for n in ("empty", "others", "old", "held"))
    empty.mkdir()
    (others / f"microsoft.netcore.app.runtime.{other}" / "10.0.0").mkdir(parents=True)
    (old / f"microsoft.netcore.app.runtime.{rid}" / "8.0.1").mkdir(parents=True)
    (held / f"microsoft.netcore.app.runtime.{rid}" / "10.0.0").mkdir(parents=True)
    for without in (empty, others, old):
        why = skipped(without)
        assert why and f"runtime.{rid}" in why, f"{without.name}: expected a skip that names the pack, got {why!r}"
    assert skipped(held) is None, "a cache that holds the pack is skipped"

    line = f"x.csproj : error NU1101: Unable to find package Microsoft.NETCore.App.Host.{rid}."
    try:
        judge_restore(1, line)
    except Skip as why:
        assert "NU1101" in str(why), why
    else:
        raise AssertionError("a restore that lacks a package is not a skip")
    try:
        judge_restore(1, "x.csproj : error MSB4025: the project file could not be loaded.")
    except AssertionError:
        pass
    else:
        raise AssertionError("any other failed restore is red")
