"""R130: items with different worn or held models do not share one drop model."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _design as D  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R130",)


def test_r130_fifty_designs_and_no_two_drops_alike():
    assert len(D.ITEMS) == 50
    D.require_files("R130")
    problems = []
    for what, value in (("design", lambda vid: D.manifest(vid).get("design")),
                        ("drop vertices", lambda vid: D.fingerprint(D.vertices_of(D.read(D.paths(vid)[2]))))):
        seen = {}
        for vid in D.ITEMS:
            found = value(vid)
            if not found:
                problems.append(f"{vid}: no {what}")
            elif found in seen:
                problems.append(f"{vid}: the same {what} as {seen[found]}")
            else:
                seen[found] = vid
    D.report("R130", problems)


run(D.self_check, test_r130_fifty_designs_and_no_two_drops_alike)
