"""R178: equipment carries textures with painted or baked colour."""
import _look as look
from _accept import run

REQUIREMENTS = ("R178",)


def every_item_has_painted_maps():
    look.need_files("R178", [look.item_file(i) for i in look.ITEMS], "item models")
    problems = []
    for item in look.ITEMS:
        asset = look.load("R178", look.item_file(item))
        wrong = look.map_size_problem(item, asset.textures, *look.size_range(item))
        problems += wrong
        if not wrong and look.colour_count(look.texels(asset)["albedo"]) < 2:
            problems.append(f"{item}: its base map has one colour where the mesh uses it, more than one wanted")
    look.report("R178", problems)

run(look.self_check, every_item_has_painted_maps)
