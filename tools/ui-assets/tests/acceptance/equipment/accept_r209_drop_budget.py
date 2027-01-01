"""R209: the budget of ground drops is changed on purpose, with a new number and a check that can fail."""
from pathlib import Path

import _numbers as n
from _accept import run

REQUIREMENTS = ("R209",)

ITEM = "held.weapon.sword"    # one of the two items that ship first
DROP = f"{n.EQUIPMENT_ASSETS}/{ITEM}.drop.glb"
MANIFEST = f"{n.EQUIPMENT_ASSETS}/{ITEM}.json"
PASS_TRIANGLES, PASS_BYTES = 1000, 45_000    # chosen: just over the 900 and 40,000 of check_drops.py at 1fbfac0d
MAX_TRIANGLES, MAX_BYTES = 1200, 90_000      # item_manifest.json, drop.triangles and drop.bytes
TRIANGLE_WORDS = r"triang|\btris\b"
BYTE_WORDS = r"byte|\bsize\b|\bKB\b"


def _drop(triangles: int = 0, size: int = 0):
    """The drop written anew, with at least `triangles` triangles (one more at most) and at least `size` bytes."""
    def change(root: Path) -> None:
        grow = lambda glb: n.grow_triangles(glb, triangles)
        n.edit_glb(root, DROP, grow, size=size, section="drop")

    return change


def the_drop_budget_has_a_new_number_that_can_fail():
    n.Judged(n.missing_checks(n.ROOT, (n.EQUIPMENT,)) + n.missing_files(DROP, MANIFEST)).report("R209")
    cases = [
        n.Case(f"{ITEM} drop of {PASS_TRIANGLES} triangles and {PASS_BYTES} bytes",
               _drop(PASS_TRIANGLES - 1, PASS_BYTES), False, f"{TRIANGLE_WORDS}|{BYTE_WORDS}|budget", (ITEM,)),
        n.Case(f"{ITEM} drop over {MAX_TRIANGLES} triangles", _drop(triangles=MAX_TRIANGLES + 1), True,
               TRIANGLE_WORDS, (ITEM,)),
        n.Case(f"{ITEM} drop over {MAX_BYTES} bytes", _drop(size=MAX_BYTES + 1), True, BYTE_WORDS, (ITEM,)),
    ]
    n.judge(cases, _drop(), (n.OLD_DROPS,)).report("R209")


run(n.self_check, the_drop_budget_has_a_new_number_that_can_fail)
