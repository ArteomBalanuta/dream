"""R012: after every slice the game's tests pass. Runs the full suite once, by tools/dev/test.ps1.

The suite never starts beside another testhost: test.ps1 refuses then, which is a skip here.
"""
import os
import re
import sys

from _accept import Skip, run

from _builds_run import POWERSHELL, ROOT, checkout_left_alone, child_environment, run_command, tail

REQUIREMENTS = ("R012",)

# test.ps1 ends with 3 when a testhost already runs.
REFUSED = 3
SUMMARY = re.compile(r"^Full: exit 0, [\d.]+s, passed (\d+), failed 0, skipped \d+\s*$", re.M)


def run_suite(start) -> int:
    """Asks `start` once for the full suite and returns the number of tests that passed."""
    code, output = start([*POWERSHELL, str(ROOT / "tools" / "dev" / "test.ps1"), "-Area", "Full"])
    if code == REFUSED:
        raise Skip("a test suite is already running, and a second one would fail falsely:\n" + tail(output, 3))
    assert code == 0, f"the full suite ended with {code}:\n{tail(output, 80)}"
    found = SUMMARY.search(output)
    assert found and int(found.group(1)) > 0, f"no test is reported as passed:\n{tail(output)}"
    return int(found.group(1))


def r000_the_suite_runs_without_acceptance():
    before = os.environ.get("DREAM_ACCEPTANCE")
    ask = "import os; print(repr(os.environ.get('DREAM_ACCEPTANCE')), repr(os.environ.get('PYTHONPATH')))"
    code, output = run_command([sys.executable, "-B", "-c", ask], 60, child_environment())
    assert code == 0 and output.strip() == "None None", f"the child sees {output.strip()!r} (exit {code})"
    assert os.environ.get("DREAM_ACCEPTANCE") == before == "1", "the caller's own environment changed"


def r000_a_running_testhost_is_a_skip():
    asked = []

    def answer(code: int, output: str):
        def start(command):
            asked.append(command)
            return code, output
        return start

    try:
        run_suite(answer(REFUSED, "refusing to start: 1 testhost process(es) running (ids 4711)"))
    except Skip as why:
        assert "4711" in str(why), why
    else:
        raise AssertionError("a refused suite is not a skip")
    assert len(asked) == 1, f"the suite was asked for {len(asked)} times"

    assert run_suite(answer(0, "Full: exit 0, 230.5s, passed 12, failed 0, skipped 3")) == 12
    for code, output in ((1, "Full: exit 1, 9s, passed 11, failed 1, skipped 0"),
                         (0, "Full: exit 0, 9s, passed 0, failed 0, skipped 0"),
                         (0, "no summary at all"),
                         (124, "timeout after 20 min")):
        try:
            run_suite(answer(code, output))
        except AssertionError:
            continue
        raise AssertionError(f"exit {code} with {output!r} passes")


def r012_the_full_suite_passes():
    with checkout_left_alone():
        passed = run_suite(lambda command: run_command(command, 1800))
    print(f"{passed} tests passed")


run(r000_the_suite_runs_without_acceptance, r000_a_running_testhost_is_a_skip, r012_the_full_suite_passes)
