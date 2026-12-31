"""R181: steel, iron, gold, leather, cloth, wood and bone can be told apart at a glance.

Each kind has to be on a shipped item, and the seven, shaded alike, lie at least look.setKinds.minLab apart in day,
neutral and torch light. Cloth has no colour in the contract, so it takes the median of the shipped cloth.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R181",)

# chosen: a twentieth of an item's surface is a patch one can see on it.
PATCH = 0.05


def seven_kinds_are_on_items_and_look_apart():
    look.need_files("R181", [look.item_file(i) for i in look.ITEMS], "item models")
    carried, cloth = set(), []
    for item in look.ITEMS:
        maps = look.texels(look.load("R181", look.item_file(item)))
        found = look.kinds(maps["albedo"], maps["metal"], maps["roughness"])
        for number, kind in enumerate(look.SEVEN):
            mine = found == number
            if mine.mean() >= PATCH and look.albedo_fits(kind, maps["albedo"][mine]):
                carried.add(kind)
                if kind == "cloth":
                    cloth.append(maps["albedo"][mine])
    problems = [f"{kind}: no shipped item carries it on {PATCH:.0%} of its surface with the kind's colour, metalness "
                f"and roughness" for kind in look.SEVEN if kind not in carried]
    if not cloth:
        problems.append("cloth: no shipped texel fits its metalness and roughness, so it has no colour to compare")
    look.report("R181", problems)

    rows = {kind: look.material_of("R181", kind) for kind in look.SEVEN}
    colour = {kind: row.albedo for kind, row in rows.items()}
    colour["cloth"] = look.np.median(look.np.concatenate(cloth), axis=0)
    for name in look.LOOK["setKinds"]["lights"]:
        light = look.look_light("R181", name)
        shown = {}
        for kind, row in rows.items():
            ball = look.sphere(colour[kind], row.metal, row.roughness)
            shown[kind] = look.shade("R181", ball, look.to_eye(), light).mean(axis=0)
        problems += [f"{name}: {pair}" for pair in look.close_pairs(shown)]
    look.report("R181", problems)

run(look.self_check, seven_kinds_are_on_items_and_look_apart)
