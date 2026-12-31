"""R180: textures of equipment and body carry detail and occlusion where it can be seen at the game's sizes.

Both are read from what the camera sees at real size, without any light, so that shading cannot stand in for paint.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R180",)


def body_and_items_keep_detail_and_occlusion_at_real_size():
    look.need_files("R180", [look.BODY], "body model")
    look.need_files("R180", [look.item_file(i) for i in look.ITEMS], "item models")
    paths = {"body": look.BODY, **{i: look.item_file(i) for i in look.ITEMS}}
    problems = []
    for name, path in paths.items():
        asset = look.load("R180", path)
        shares, occlusion = [], []
        for facing in look.FRONT_AND_BACK:
            samples = look.draw([asset], facing)
            values = samples.values
            painted, share = look.to_pixels(samples, look.luminance(values["albedo"]) * values["occlusion"])
            seen = share >= 0.5
            shares.append(look.detail_share(painted, seen))
            occlusion.append(look.to_pixels(samples, values["occlusion"])[0][seen])
        spread = look.spread(look.np.concatenate(occlusion))
        problems += look.detail_problems(name, sum(shares) / len(shares), spread)
    look.report("R180", problems)

run(look.self_check, body_and_items_keep_detail_and_occlusion_at_real_size)
