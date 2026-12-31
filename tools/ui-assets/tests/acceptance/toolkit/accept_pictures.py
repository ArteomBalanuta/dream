"""Single pictures of the windowless picture tool: items, sets, clips, the game's camera and the two sizes.

The R000 tests show on made-up pictures that each measure used here passes a good example and fails a bad one.
"""
import numpy as np
from PIL import Image, ImageDraw

import _pictures_read as read
from _accept import run

REQUIREMENTS = ("R000",)


# made-up pictures -----------------------------------------------------------------------------

BACK = (40, 40, 40)


def _drawn(*shapes, size=(240, 200)):
    """A picture with a label strip on top; a shape is ("box" or "oval", x0, y0, x1, y1, colour)."""
    canvas = Image.new("RGB", size, BACK)
    draw = ImageDraw.Draw(canvas)
    draw.rectangle((0, 0, size[0] - 1, 14), fill=(0, 0, 0))
    draw.text((4, 2), "id clip 0.00 neutral real", fill=(255, 255, 255))
    for kind, x0, y0, x1, y1, colour in shapes:
        (draw.rectangle if kind == "box" else draw.ellipse)((x0, y0, x1 - 1, y1 - 1), fill=colour)
    return np.asarray(canvas, dtype=np.int16).copy()


MAN = ("box", 90, 60, 130, 150, (180, 150, 120))


def r000_the_figure_is_found_beside_its_label():
    assert read.box(read.figure(_drawn(MAN))) == (60, 150, 90, 130)
    try:
        read.figure(_drawn())
    except AssertionError:
        return
    raise AssertionError("a picture with nothing but its label passed for a figure")


def r000_a_change_of_the_figure_is_seen_and_of_the_label_is_not():
    other_label = _drawn(MAN)
    other_label[2:12, 150:200] = 255
    assert not read.differ(_drawn(MAN), other_label)
    with_item = _drawn(MAN, ("box", 130, 90, 138, 120, (200, 200, 220)))
    assert read.differ(_drawn(MAN), with_item)
    one_pixel = _drawn(MAN)
    one_pixel[100, 100] = 0
    assert not read.differ(_drawn(MAN), one_pixel)


def r000_an_outline_differs_by_shape_and_not_by_colour_or_place():
    man = read.figure(_drawn(MAN))
    moved = read.figure(_drawn(("box", 40, 50, 80, 140, (20, 200, 20))))
    assert read.outline_difference(man, moved) == 0
    wider_by_a_pixel = read.figure(_drawn(("box", 89, 60, 131, 150, MAN[5])))
    assert read.outline_difference(man, wider_by_a_pixel) == 0
    other = read.figure(_drawn(("oval", 70, 40, 150, 150, MAN[5])))
    assert read.outline_difference(man, other) > .25


def r000_the_camera_projects_as_the_game_does():
    # a post of the figure's height, seen at pitch 50: cos 50 of 1.2 units at 90.2 px a unit is 69.6 px, and
    # perspective takes about 2 px of it
    feet, crown = read.project([[0, 0, 0], [0, read.REST_HEIGHT, 0]], 45)
    assert 66 < feet[1] - crown[1] < 71, feet[1] - crown[1]
    # facing the camera, the figure's left hand is on the right of the picture; turned away, on the left
    for yaw, side in ((45, 1), (225, -1)):
        left, middle = read.project([[1, 1, 0], [0, 1, 0]], yaw)
        assert (left[0] - middle[0]) * side > 20, (yaw, left, middle)


def r000_a_silhouette_overlaps_itself_and_not_another_shape():
    points = np.array([[0, 0], [30, 0], [30, 90], [0, 90]], float)
    square = read.silhouette(points, [(0, 1, 2), (0, 2, 3)])
    assert read.overlap(square, read.silhouette(points + 50, [(0, 1, 2), (0, 2, 3)])) > .99
    assert read.overlap(square, read.silhouette(points * (1.3, 1), [(0, 1, 2), (0, 2, 3)])) < .8


run(r000_the_figure_is_found_beside_its_label,
    r000_a_change_of_the_figure_is_seen_and_of_the_label_is_not,
    r000_an_outline_differs_by_shape_and_not_by_colour_or_place,
    r000_the_camera_projects_as_the_game_does,
    r000_a_silhouette_overlaps_itself_and_not_another_shape)
