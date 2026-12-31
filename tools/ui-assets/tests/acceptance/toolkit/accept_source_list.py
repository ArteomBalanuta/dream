"""check_sources.py refuses an import outside its list, and a list longer than the number it states."""
import re

from _accept import run
from _limits_copy import SOURCES, copy, source_probe, source_refusals

REQUIREMENTS = ("R214",)


def r214_an_import_outside_the_list_is_refused():
    found = source_probe("import scipy\n")
    assert any("scipy" in line for line in found), f"check_sources.py accepts a generator that imports scipy: {found}"


def r214_a_list_longer_than_its_stated_number_is_refused():
    text = (copy() / SOURCES).read_text(encoding="utf-8")
    longer, times = re.subn(r"(OUTSIDE\s*=\s*frozenset\(\{)", r'\1"zz_limits_probe", ', text)
    assert times == 1, "check_sources.py has no list OUTSIDE = frozenset({...}) to lengthen"
    found = source_refusals({"files": {SOURCES: longer.encode()}}, {"files": {SOURCES: (text + "# probe\n").encode()}})
    assert found, "check_sources.py accepts a list of outside modules that is longer than its stated number"


run(
    r214_an_import_outside_the_list_is_refused,
    r214_a_list_longer_than_its_stated_number_is_refused,
)
