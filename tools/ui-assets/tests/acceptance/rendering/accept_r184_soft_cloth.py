"""R184: cloth looks soft under light.

The cloth of the cloaks and mantles that ship, the grave mantle of the plate set at least, shaded on a ball beside a ball of steel, has less contrast than steel and no
highlight: no point is, from any side, more than 1.3 times as bright as it is from most sides. The ball takes away
the light and dark of the form, which alone makes a matte ball's brightest point 1.47 times its median in daylight.

For the user's eye (D-23), which no number here replaces: the cloaks in day and torch light, in the pictures of
`python tools/ui-assets/pictures item worn.back.travel-cloak worn.back.hooded-cloak worn.back.grave-mantle
worn.back.sorcerer-mantle --look day torch` (artifacts/pictures/) and worn in the game.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R184",)

# The only cloak the covering slices bring; the three others are measured as they arrive.
FIRST = "worn.back.grave-mantle"
# chosen: at least a third of a cloak is cloth, or what one sees of it is clasps, plates and trim.
CLOTH_SHARE = 1 / 3


def cloth_is_softer_than_steel_and_has_no_highlight():
    look.need_files("R184", [look.item_file(FIRST)], "model of the plate set's mantle")
    balls, problems = {}, []
    for item in [i for i in look.CLOAKS if look.item_file(i).is_file()]:
        maps = look.texels(look.load("R184", look.item_file(item)))
        cloth = look.kinds(maps["albedo"], maps["metal"], maps["roughness"]) == look.SEVEN.index("cloth")
        if cloth.mean() < CLOTH_SHARE:
            problems.append(f"{item}: {cloth.mean():.0%} of its surface is as matte as cloth, at least "
                            f"{CLOTH_SHARE:.0%} wanted")
            continue
        median = {f: float(look.np.median(maps[f][cloth])) for f in ("metal", "roughness", "trim")}
        balls[item] = look.sphere(look.np.median(maps["albedo"][cloth], axis=0), **median)
    row = look.material_of("R184", "steel")
    steel = look.sphere(row.albedo, row.metal, row.roughness)
    for name in look.LOOK["steelContrast"]["lights"]:
        light = look.look_light("R184", name)
        limit = look.contrast(look.luminance(look.shade("R184", steel, look.to_eye(), light)))
        for item, ball in balls.items():
            own = look.contrast(look.luminance(look.shade("R184", ball, look.to_eye(), light)))
            if own >= limit:
                problems.append(f"{item}, {name}: contrast {own:.2f}, below the {limit:.2f} of steel wanted")
            views, sees = look.eyes(ball["normal"])
            lum = look.np.array([look.luminance(look.shade("R184", ball, view, light)) for view in views])
            peak = look.highlight(lum, sees)
            if peak > look.HIGHLIGHT:
                problems.append(f"{item}, {name}: a highlight of {peak:.2f} times the median, at most "
                                f"{look.HIGHLIGHT} allowed")
    look.report("R184", problems)

run(look.self_check, cloth_is_softer_than_steel_and_has_no_highlight)
