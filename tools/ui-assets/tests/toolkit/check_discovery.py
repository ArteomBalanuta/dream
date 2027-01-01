"""Proves on temporary folders that the gate script finds art checks and families by their place.

Each case builds a small repository of made-up checks and runs tools/dev/pygates.ps1 on it with -Root.
Usage: python check_discovery.py [--full] [--only PATTERN]
"""
import argparse
import os
import shutil
import stat
import subprocess
import sys
import tempfile
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[4]
SCRIPT = REPO / "tools" / "dev" / "pygates.ps1"
TESTS = "tools/ui-assets/tests"
LIMIT_SECONDS = 5
CHILD_SECONDS = 12

failures: list[str] = []


def expect(condition: bool, message: str) -> None:
    if not condition:
        failures.append(message)


def add(root: Path, relative: str, text: str) -> Path:
    path = root / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")
    return path


def records(path: Path, extra: str = "") -> str:
    """The body of a made-up check that writes its arguments to a file of its own, named after `path`. Checks run at
    the same time, and Windows loses lines that two of them append to one file."""
    return (f"{extra}import os, sys, time\n"
            f"with open({str(path)!r} + f'.{{time.time_ns()}}.{{os.getpid()}}', 'w', encoding='utf-8') as out:\n"
            f"    out.write(' '.join(sys.argv[1:]) + '\\n')\n")


def written(path: Path) -> list[Path]:
    """`path` itself and the files the made-up checks named after it, the earliest first."""
    return sorted(path.parent.glob(f"{path.name}*"))


def lines(path: Path) -> list[str]:
    return [line for part in written(path) for line in part.read_text(encoding="utf-8").splitlines()]


def gates(root: Path, group: str, *more: str) -> tuple[int, str]:
    environment = {key: value for key, value in os.environ.items() if key.upper() != "PSMODULEPATH"}
    done = subprocess.run(
        ["powershell.exe", "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(SCRIPT),
         "-Group", group, "-Root", str(root), "-Python", sys.executable, *more],
        capture_output=True, text=True, errors="replace", timeout=120, env=environment)
    return done.returncode, done.stdout + done.stderr


def git(root: Path, *arguments: str) -> None:
    subprocess.run(["git", "-C", str(root), "-c", "user.name=t", "-c", "user.email=t@example.invalid",
                    *arguments], check=True, capture_output=True, timeout=60)


def found_without_a_list(root: Path) -> None:
    ran = root / "ran.txt"
    add(root, f"{TESTS}/toolkit/check_one.py", records(ran))
    code, output = gates(root, "art")
    expect(code == 0 and "art-toolkit-one" in output, f"a first check does not run:\n{output}")
    add(root, f"{TESTS}/equipment/check_two.py", records(ran))
    code, output = gates(root, "art")
    expect(code == 0 and "art-equipment-two" in output, f"a new check is not found:\n{output}")
    expect(lines(ran) == ["", "", ""], f"the short form takes no option, got {lines(ran)}")

    add(root, f"{TESTS}/toolkit/check_red.py", "raise SystemExit(3)\n")
    code, output = gates(root, "art")
    expect(code == 1 and "FAIL art-toolkit-red" in output, f"a red check does not fail the group:\n{output}")


def families_list_their_own_modules(root: Path) -> None:
    tools = root / "tools" / "ui-assets"
    for family, folder in (("equipment", "equipment"), ("clips", "clips/human")):
        source = REPO / "tools" / "ui-assets" / family / "_family.py"
        if not source.exists():
            failures.append(f"{family}/_family.py is missing")
            continue
        add(root, f"tools/ui-assets/{family}/_family.py", source.read_text(encoding="utf-8"))
        ask = ("import sys\n"
               "sys.path.insert(0, sys.argv[1])\n"
               f"from {family} import _family\n"
               "print(_family.assets())\n"
               "try:\n"
               "    _family.build('no-such-asset')\n"
               "except ValueError:\n"
               "    print('ValueError')\n")

        def answer() -> list[str]:
            done = subprocess.run([sys.executable, "-B", "-c", ask, str(tools)], cwd=root,
                                  capture_output=True, text=True, timeout=60)
            return done.stdout.splitlines() or done.stderr.splitlines()[-1:]

        expect(answer() == ["[]", "ValueError"], f"{family}: an empty family answers {answer()}")
        for name in ("zeta", "worn.body.iron", "_shared"):
            add(root, f"tools/ui-assets/{folder}/{name}.py", "")
        if family == "clips":
            add(root, "tools/ui-assets/clips/play.py", "")
        expect(answer() == ["['worn.body.iron', 'zeta']", "ValueError"], f"{family}: new modules give {answer()}")


def unknown_mark_fails(root: Path) -> None:
    ran = root / "ran.txt"
    add(root, f"{TESTS}/toolkit/check_fine.py", records(ran))
    add(root, f"{TESTS}/toolkit/check_odd.py", 'GATE = "nightly"\n')
    code, output = gates(root, "art")
    expect(code == 1 and "check_odd.py" in output, f"an unknown mark: exit {code}\n{output}")
    expect(not lines(ran), "an unknown mark still started a check")


def parts_run_once_each(root: Path) -> None:
    ran = root / "ran.txt"
    add(root, f"{TESTS}/toolkit/check_plain.py", records(root / "plain.txt"))
    add(root, f"{TESTS}/toolkit/check_parted.py",
        "PARTS = True\n"
        "import sys, time\n"
        "if '--parts' in sys.argv:\n"
        "    print('one')\n"
        "    print('two.b')\n"
        "    raise SystemExit(0)\n"
        f"with open({str(ran)!r}, 'a', encoding='utf-8') as out:\n"
        "    out.write('start ' + ' '.join(sys.argv[1:]) + '\\n')\n"
        "    out.flush()\n"
        "    time.sleep(0.5)\n"
        "    out.write('end\\n')\n")
    code, output = gates(root, "art-full", "-Throttle", "4")
    expect(code == 0, f"parts: exit {code}\n{output}")
    expect(lines(ran) == ["start --full --part one", "end", "start --full --part two.b", "end"],
           f"parts are not run once each, one after another: {lines(ran)}")
    expect(lines(root / "plain.txt") == ["--full"], f"art-full calls a check with {lines(root / 'plain.txt')}")

    add(root, f"{TESTS}/toolkit/check_parted.py", "PARTS = True\nraise SystemExit(2)\n")
    code, output = gates(root, "art-full")
    expect(code == 1 and "FAIL art-toolkit-parted" in output, f"a failing list of parts: exit {code}\n{output}")


def since_hands_on_changed_names(root: Path) -> None:
    asked = root / "asked.txt"
    add(root, f"{TESTS}/toolkit/check_parted.py", records(asked, "PARTS = True\n"))
    add(root, "tools/ui-assets/equipment/foo.py", "")
    add(root, "dream/animations/equipment/bar.drop.glb", "old")
    add(root, ".gitignore", "asked.txt*\nartifacts/\n")
    git(root, "init", "--quiet")
    git(root, "add", ".")
    git(root, "commit", "--quiet", "-m", "base")

    code, output = gates(root, "art-full", "-Since", "HEAD")
    expect(code == 0 and lines(asked) == ["--parts --changed="], f"nothing changed: {lines(asked)}\n{output}")

    for part in written(asked):
        part.unlink()
    add(root, "tools/ui-assets/equipment/foo.py", "x = 1\n")
    add(root, "dream/animations/equipment/bar.drop.glb", "new")
    git(root, "commit", "--quiet", "-am", "change")
    add(root, "tools/ui-assets/clips/human/walk.py", "")
    code, output = gates(root, "art-full", "-Since", "HEAD~1")
    expect(code == 0 and lines(asked) == ["--parts --changed bar,foo,walk"], f"-Since: {lines(asked)}\n{output}")

    code, output = gates(root, "art-full", "-Since", "no-such-commit")
    expect(code == 1, f"an unknown commit: exit {code}\n{output}")


def over_the_limit_is_ended_with_its_children(root: Path) -> None:
    started = root / "started"
    survived = root / "survived"
    child = f"import time; time.sleep({CHILD_SECONDS}); open({str(survived)!r}, 'w').close()"
    add(root, f"{TESTS}/toolkit/check_hangs.py",
        "import subprocess, sys, time\n"
        f"subprocess.Popen([sys.executable, '-c', {child!r}])\n"
        f"open({str(started)!r}, 'w').close()\n"
        "time.sleep(60)\n")
    bystander = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(90)"])
    try:
        before = time.monotonic()
        code, output = gates(root, "art", "-LimitSeconds", str(LIMIT_SECONDS))
        took = time.monotonic() - before
        expect(code == 1 and "FAIL art-toolkit-hangs" in output, f"over the limit: exit {code}\n{output}")
        expect(f"over {LIMIT_SECONDS} s" in output, f"the limit is not named:\n{output}")
        expect(took < 40, f"over the limit, but the run took {took:.0f} s")
        expect(started.exists(), "the hanging check never started its child")
        time.sleep(max(0.0, CHILD_SECONDS + 3 - (time.monotonic() - before)))
        expect(not survived.exists(), "the child of an ended check went on running")
        expect(bystander.poll() is None, "a process the script did not start was ended")
    finally:
        bystander.kill()
        bystander.wait()


def writable_then_retry(function, path, _info) -> None:
    os.chmod(path, stat.S_IWRITE)
    function(path)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only")
    parser.parse_args()
    if os.name != "nt":
        print("discovery: skipped, the gate script is proved under Windows PowerShell")
        return 0
    cases = (found_without_a_list, families_list_their_own_modules, unknown_mark_fails, parts_run_once_each,
             since_hands_on_changed_names, over_the_limit_is_ended_with_its_children)
    for case in cases:
        root = Path(tempfile.mkdtemp(prefix="dream-discovery-"))
        try:
            case(root)
        except Exception as error:  # one broken case must not hide the others
            failures.append(f"{case.__name__}: {type(error).__name__}: {error}")
        finally:
            shutil.rmtree(root, onerror=writable_then_retry)
    for failure in failures:
        print("FAIL", failure)
    print(f"discovery: {len(failures)} problems in {len(cases)} cases")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
