"""The sample of an acceptance test. R000 is no requirement, so no real id looks proved by it."""
import os

from _accept import run

REQUIREMENTS = ("R000",)


def the_runner_asks_for_acceptance_tests():
    assert os.environ.get("DREAM_ACCEPTANCE") == "1"


run(the_runner_asks_for_acceptance_tests)
