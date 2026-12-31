"""R183: metal does not look like grey plastic.

Steel has bright and dark parts in day and neutral light without washing out: on a ball, and on the steel of the
shipped plate set as the camera sees it.

For the user's eye (D-23), which no number here replaces: the plate set in day and torch light, in the pictures of
`python tools/ui-assets/pictures set plate --look day torch` (artifacts/pictures/set-plate/) and worn in the game.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R183",)

# chosen: a patch of 10 x 10 px of steel at real size; less is no plate armour.
STEEL_PIXELS = 100


def steel_has_bright_and_dark_parts():
    look.need_files("R183", [look.item_file(i) for i in look.SETS["plate"]], "models of the plate set")
    pieces = [look.load("R183", look.item_file(i)) for i in look.SETS["plate"]]
    row = look.material_of("R183", "steel")
    ball = look.sphere(row.albedo, row.metal, row.roughness)
    problems = []
    for name in look.LOOK["steelContrast"]["lights"]:
        light = look.look_light("R183", name)
        lum = look.luminance(look.shade("R183", ball, look.to_eye(), light))
        problems += look.steel_problems(f"a ball of steel, {name}", lum)
        found = []
        for piece in pieces:
            for facing in look.FRONT_AND_BACK:
                samples = look.draw([piece], facing)
                values = samples.values
                steel = look.kinds(values["albedo"], values["metal"], values["roughness"]) == look.SEVEN.index("steel")
                colour, share = look.to_pixels(samples, look.shade("R183", values, look.to_eye(), light))
                part = look.to_pixels(samples, steel.astype(float))[0]
                found.append(look.luminance(colour[(share >= 0.5) & (part >= 0.5)]))
        found = look.np.concatenate(found)
        if len(found) < STEEL_PIXELS:
            problems.append(f"plate set, {name}: {len(found)} px of steel at real size, at least {STEEL_PIXELS} wanted")
        else:
            problems += look.steel_problems(f"the steel of the plate set, {name}", found)
    look.report("R183", problems)

run(look.self_check, steel_has_bright_and_dark_parts)
