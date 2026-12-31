"""R223: a check limits texture sizes."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _broken  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R223",)


def a_cuirass_with_a_base_texture_of_1024_px_is_refused():
    _broken.must_be_refused("R223", {"a base texture of 1,024 px": _broken.a_big_texture})


run(_broken.self_check, a_cuirass_with_a_base_texture_of_1024_px_is_refused)
