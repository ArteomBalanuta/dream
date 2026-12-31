"""The limits of D-toolchain.md 4.1 that refuse the new assets let them through now, and still refuse absurd ones.

The id counts (27 worn, 23 held) and the 32 joints are only printed: the ledger leaves open whether they have to
change. All of it runs in a temporary copy of the repository; see _limits_copy.py for what counts as a refusal.
"""
import re

from _accept import run
from _limits_copy import REPO, UI_ABSURD, UI_OLD, item_refusals, ui_refusals, ui_total
from _limits_glb import item_files

REQUIREMENTS = ("R225",)
# One more icon page above the old budget of dream/ui.
UI_BETTER = UI_OLD + 100_000


def r225_a_better_interface_sheet_is_not_refused():
    _print_disputed_limits()
    if ui_total() + 16 < UI_BETTER:
        found = ui_refusals(UI_BETTER)
        assert not found, (f"dream/ui of {UI_BETTER} bytes, one icon page over the old budget of {UI_OLD}, is still "
                           f"refused: {found}")
    assert ui_refusals(ui_total() + UI_ABSURD), "the budget of dream/ui is gone, not changed"


def _print_disputed_limits() -> None:
    """Printed, not judged: whether the ledger wants these changed is an open reading of R225."""
    for name, pattern in (("tools/ui-assets/tests/check_actors.py", r"^MAX_JOINTS\s*=.*$"),
                          ("dream.Tests/Rendering/Actors/ArmourMeshCatalogTests.cs", r"^.*\b27\b.*$"),
                          ("dream.Tests/Rendering/Actors/WeaponMeshCatalogTests.cs", r"^.*\b23\b.*$")):
        path = REPO / name
        if not path.is_file():
            print(f"  disputed: {name} is gone")
            continue
        for line in re.findall(pattern, path.read_text(encoding="utf-8"), re.M):
            print(f"  disputed: {name}: {line.strip()}")


def r225_an_item_drop_within_the_contract_is_let_through_and_an_absurd_one_is_not():
    # ItemManifest allows a drop 1200 triangles and 90,000 bytes; check_drops.py had 900 and 40,000.
    sibling = item_files(drop_rings=12, drop_bytes=30_000)
    found = item_refusals(item_files(drop_rings=24, drop_bytes=80_000), sibling)
    assert not found, f"a drop of 1196 triangles and 80,000 bytes is refused: {found}"
    found = item_refusals(item_files(drop_rings=250, drop_bytes=400_000), sibling)
    assert found, "no check refuses a made-up item drop of 12,044 triangles and 400,000 bytes"


run(
    r225_a_better_interface_sheet_is_not_refused,
    r225_an_item_drop_within_the_contract_is_let_through_and_an_absurd_one_is_not,
)
