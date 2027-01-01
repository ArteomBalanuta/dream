"""R188: at night a figure outside the torchlight can still be seen as a dark shape.

Night light without any point light: along its edge the body is darker than the ground behind it.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R188",)


def body_is_a_dark_shape_against_the_ground():
    look.need_files("R188", [look.BODY], "body model")
    body = look.load("R188", look.BODY)
    light = look.unlit_by_points(look.look_light("R188", "night"))
    ground = look.ground_of("R188", light)
    share = look.darker_share(look.outline("R188", [body], light, ground), float(look.luminance(ground)))
    assert share >= look.DARK_EDGE, (f"R188: the body is darker than the ground on {share:.0%} of its edge, at least "
                                     f"{look.DARK_EDGE:.0%} wanted")

run(look.self_check, body_is_a_dark_shape_against_the_ground)
