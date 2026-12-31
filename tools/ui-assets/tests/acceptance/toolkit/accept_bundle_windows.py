"""R262: the Windows bundle still builds. tools/dev/package.ps1 makes and verifies the win-x64 archive of HEAD."""
import tempfile
from pathlib import Path

from _accept import run

from _builds_run import build_bundle, missing_pack_is_a_skip

REQUIREMENTS = ("R262",)


def r000_a_missing_pack_is_a_skip():
    with tempfile.TemporaryDirectory() as scratch:
        missing_pack_is_a_skip("win-x64", "linux-x64", Path(scratch))


def r262_the_windows_bundle_builds():
    build_bundle("win-x64", "dream.exe")


run(r000_a_missing_pack_is_a_skip, r262_the_windows_bundle_builds)
