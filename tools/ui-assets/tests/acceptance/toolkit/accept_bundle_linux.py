"""R263: the Linux bundle still builds. tools/dev/package.ps1 makes and verifies the linux-x64 archive of HEAD."""
import tempfile
from pathlib import Path

from _accept import run

from _builds_run import build_bundle, missing_pack_is_a_skip

REQUIREMENTS = ("R263",)


def r000_a_missing_pack_is_a_skip():
    with tempfile.TemporaryDirectory() as scratch:
        missing_pack_is_a_skip("linux-x64", "win-x64", Path(scratch))


def r263_the_linux_bundle_builds():
    build_bundle("linux-x64", "dream")


run(r000_a_missing_pack_is_a_skip, r263_the_linux_bundle_builds)
