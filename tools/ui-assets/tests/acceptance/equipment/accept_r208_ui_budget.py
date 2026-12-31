"""R208: the size limit of dream/ui is changed on purpose, with a new number and a check that can fail."""
from pathlib import Path

import _numbers as n
from _accept import run

REQUIREMENTS = ("R208",)

MUST_PASS = 16_500_000    # bytes, chosen: just over the 16,000,000 that check_loader.py allows at 1fbfac0d
MUST_FAIL = 60_100_000    # bytes: spec 10.2, all new assets together add at most 60 MB to a bundle
FILLER = "dream/ui/menu/zz_size_probe.bin"
WORDS = r"\bMB\b|byte|budget|size"


def _grown_to(total: int):
    def change(root: Path) -> None:
        now = sum(p.stat().st_size for p in (root / "dream" / "ui").rglob("*") if p.is_file())
        (root / FILLER).write_bytes(bytes(max(total - now, 0)))    # empty when dream/ui already ships larger

    return change


def the_ui_budget_has_a_new_number_that_can_fail():
    n.Judged(n.missing_checks(n.ROOT, (n.EQUIPMENT,))).report("R208")
    cases = [n.Case(f"dream/ui at {MUST_PASS} bytes", _grown_to(MUST_PASS), False, WORDS, ("dream/ui",)),
             n.Case(f"dream/ui at {MUST_FAIL} bytes", _grown_to(MUST_FAIL), True, WORDS, ("dream/ui",))]
    harmless = lambda root: (root / FILLER).write_bytes(bytes(1024))
    n.judge(cases, harmless, (n.OLD_LOADER,)).report("R208")


run(n.self_check, the_ui_budget_has_a_new_number_that_can_fail)
