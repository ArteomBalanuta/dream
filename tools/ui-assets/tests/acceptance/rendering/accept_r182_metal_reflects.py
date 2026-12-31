"""R182: metal on actors has something to reflect.

With sun, moon and point lights off, a ball of each metal still shows more than one brightness, and it moves as the
eye moves.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R182",)


def metal_mirrors_something_without_any_lamp():
    light = look.look_light("R182", "neutral")
    light = look.unlit_by_points(light)._replace(sun_colour=(0.0, 0.0, 0.0), moon_colour=(0.0, 0.0, 0.0))
    first = look.to_eye()
    second = look.turned(first, 90)
    problems = []
    for kind in ("steel", "iron", "gold"):
        row = look.material_of("R182", kind)
        ball = look.sphere(row.albedo, row.metal, row.roughness)
        both = (ball["normal"] @ first > 0.2) & (ball["normal"] @ second > 0.2)
        ball = {field: None if value is None else value[both] for field, value in ball.items()}
        seen = [look.luminance(look.shade("R182", ball, view, light)) for view in (first, second)]
        problems += look.reflection_problems(kind, *seen)
    look.report("R182", problems)

run(look.self_check, metal_mirrors_something_without_any_lamp)
