"""R086: cloaks, mantles and the regalia have folds, not flat sheets."""
import _details as d
from _accept import run

REQUIREMENTS = ("R086",)

ITEMS = ["worn.back.travel-cloak", "worn.back.hooded-cloak", "worn.back.grave-mantle",
         "worn.back.sorcerer-mantle", "worn.body.sorcerer-regalia"]


def the_cloth_pieces_have_folds():
    d.require(ITEMS)
    joints = list(d.artkit.load_rig().joints)
    failures = []
    for item in ITEMS:
        asset = d.read(f"{d.EQUIPMENT}/{item}.glb")
        cloth = d.without_arms(d.soup(asset), asset, joints)
        if d.flat(cloth):
            failures.append(f"R086 {item}: a flat sheet, everything within {d.HALF_PIXEL} of one plane")
            continue
        count = d.ridges(cloth)
        if count < d.RIDGES:
            failures.append(f"R086 {item}: {count} ridges side by side at least {d.RIDGE_DEPTH} deep, "
                            f"at least {d.RIDGES} wanted")
    assert not failures, "\n".join(failures)


run(d.self_check, the_cloth_pieces_have_folds)
