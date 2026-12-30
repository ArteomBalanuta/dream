"""Helper of the accept_*.py files below this folder; tools/dev/acceptance.ps1 runs them.

A file names its requirements on a line of its own, REQUIREMENTS = ("R012",), and ends with
run(first_test, second_test). The runner puts this folder on the module path, so a file in a
subfolder imports the helper the same way.
"""
import os
import sys
import traceback
from typing import Callable, NoReturn


class Skip(Exception):
    """Raised by a test that cannot run here. A skipped test is never a success."""


def run(*tests: Callable[[], object]) -> NoReturn:
    """Runs the tests and ends the process: exit 0 all passed, 1 one is red, 3 one was skipped or none given."""
    if os.environ.get("DREAM_ACCEPTANCE") != "1":
        print("SKIP acceptance test: run it with tools/dev/acceptance.ps1")
        sys.exit(3)
    failed = skipped = 0
    for test in tests:
        name = getattr(test, "__name__", repr(test))
        try:
            test()
        except Skip as why:
            skipped += 1
            print(f"SKIP {name}: {why}")
        except KeyboardInterrupt:
            raise
        except BaseException:  # a test that calls sys.exit must not end the file as passed
            failed += 1
            traceback.print_exc(file=sys.stdout)
            print(f"FAIL {name}")
        else:
            print(f"ok {name}")
    # The runner takes exit 0 for a pass only with this line, so a file that never gets here is not one.
    print(f"acceptance: ran {len(tests)}, failed {failed}, skipped {skipped}", flush=True)
    sys.exit(1 if failed else 3 if skipped or not tests else 0)
