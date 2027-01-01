"""R212: the limit of 3 to 14 parts for a worn model is changed on purpose to 2 to 24 plates, and a check can fail
on it."""
import json
from pathlib import Path

import _numbers as n
from _accept import run

REQUIREMENTS = ("R212",)

ITEM = "worn.body.plate-cuirass"    # the worn item that ships first
MODEL = f"{n.EQUIPMENT_ASSETS}/{ITEM}.glb"
MANIFEST = f"{n.EQUIPMENT_ASSETS}/{ITEM}.json"
MAX_PLATES = 24    # item_manifest.json, model.plates
OLD_TEST = "dream.Tests/Rendering/Actors/ArmourMeshCatalogTests.cs"


def _model(change=None):
    return lambda root: n.edit_glb(root, MODEL, change, section="model")


def _with_plates(count: int):
    """As many plates as `count` both on the surface and in the manifest."""
    def change(root: Path) -> None:
        declared = json.loads((root / MANIFEST).read_text(encoding="utf-8")).get("model", {}).get("plates", 0)

        def add(glb):
            n.add_pieces(glb, max(count - n.count_pieces(glb), count - declared, 1))

        _model(add)(root)
        n.declare(root, MANIFEST, "model", "plates", count)

    return change


def the_part_limit_of_worn_models_has_a_new_number_that_can_fail():
    failures = n.missing_checks(n.ROOT, (n.EQUIPMENT,)) + n.missing_files(MODEL, MANIFEST)
    old = n.ROOT / OLD_TEST    # gone with the old figure is as good as changed
    if old.is_file() and n.asserts_old_part_count(old.read_text(encoding="utf-8-sig")):
        failures.append("ArmourMeshCatalogTests.cs still asserts 3 to 14 parts")
    n.Judged(failures).report("R212")
    cases = [n.Case(f"{ITEM} with {MAX_PLATES + 1} plates (at most {MAX_PLATES})", _with_plates(MAX_PLATES + 1), True,
                    r"plate|\bparts?\b|piece", (ITEM,))]
    n.judge(cases, _model(), ()).report("R212")


run(n.self_check, the_part_limit_of_worn_models_has_a_new_number_that_can_fail)
