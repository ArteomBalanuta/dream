"""R213: the triangle cap of 40 to 360 per unit shape is changed on purpose to a budget per slot, and a check can
fail on it."""
import _numbers as n
from _accept import run

REQUIREMENTS = ("R213",)

ITEM = "worn.body.plate-cuirass"    # the worn item that ships first
MODEL = f"{n.EQUIPMENT_ASSETS}/{ITEM}.glb"
MANIFEST = f"{n.EQUIPMENT_ASSETS}/{ITEM}.json"
MAX_TRIANGLES = 4500    # item_manifest.json, model.triangles, slot Body
OLD_TEST = "dream.Tests/Rendering/Actors/EquipmentShapeLibraryTests.cs"


def _model(change=None):
    return lambda root: n.edit_glb(root, MODEL, change, section="model")


def the_triangle_cap_has_a_new_number_that_can_fail():
    failures = n.missing_checks(n.ROOT, (n.EQUIPMENT,)) + n.missing_files(MODEL, MANIFEST)
    old = n.ROOT / OLD_TEST    # gone with the old figure is as good as changed
    if old.is_file() and n.keeps_old_triangle_cap(old.read_text(encoding="utf-8-sig")):
        failures.append("EquipmentShapeLibraryTests.cs still caps unit shapes at 40 to 360 triangles")
    n.Judged(failures).report("R213")
    over = MAX_TRIANGLES + 1    # a closed surface can only take two more, so this may come out as two over
    cases = [n.Case(f"{ITEM} with {over} triangles (slot Body: at most {MAX_TRIANGLES})",
                    _model(lambda glb: n.grow_triangles(glb, over)), True, r"triang|\btris\b", (ITEM,))]
    n.judge(cases, _model(), ()).report("R213")


run(n.self_check, the_triangle_cap_has_a_new_number_that_can_fail)
