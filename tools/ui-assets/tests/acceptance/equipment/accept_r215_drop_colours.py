"""R215: the colour limits of drops are changed on purpose, with new numbers and a check that can fail.

"Changed" is read as widened from the saturation p95 of .35 at 1fbfac0d. If a later change narrows it on purpose, the
case that must pass is wrong."""
import _numbers as n
from _accept import run

REQUIREMENTS = ("R215",)

ITEM = "held.weapon.sword"    # one of the two items that ship first
DROP = f"{n.EQUIPMENT_ASSETS}/{ITEM}.drop.glb"
MANIFEST = f"{n.EQUIPMENT_ASSETS}/{ITEM}.json"
PASS_SATURATION = 0.40    # chosen: just over the .35 of check_props.py at 1fbfac0d
BRIGHTEST = 0.35          # HSV value of the repainted texels: under the .42 albedo ceiling of actor_asset.json


def _drop(paint=None):
    change = (lambda glb: n.paint_base(glb, paint)) if paint else None
    return lambda root: n.edit_glb(root, DROP, change, section="drop")


def the_colour_limits_of_drops_have_new_numbers_that_can_fail():
    n.Judged(n.missing_checks(n.ROOT, (n.EQUIPMENT,)) + n.missing_files(DROP, MANIFEST)).report("R215")
    cases = [
        n.Case(f"{ITEM} drop at saturation p95 {PASS_SATURATION}",
               _drop(lambda rgb: n.tinted(rgb, PASS_SATURATION, BRIGHTEST)), False, r"satur|chroma\b", (ITEM,)),
        n.Case(f"{ITEM} drop fully saturated", _drop(lambda rgb: n.tinted(rgb, 1.0, BRIGHTEST)), True,
               r"satur|chroma\b|\bhue", (ITEM,)),
        n.Case(f"{ITEM} drop painted white", _drop(lambda rgb: rgb * 0 + 1), True,
               r"bright|value|white|albedo|ceiling|chrome|p99|\bV\b", (ITEM,)),
    ]
    n.judge(cases, _drop(), (n.OLD_DROPS,)).report("R215")


run(n.self_check, the_colour_limits_of_drops_have_new_numbers_that_can_fail)
