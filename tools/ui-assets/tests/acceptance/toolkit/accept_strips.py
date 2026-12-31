"""Film strips of the windowless picture tool.

The R000 tests show on made-up strips that frames are counted and told apart.
"""
import numpy as np
from PIL import Image, ImageDraw

import _pictures_read as read
from _accept import run

REQUIREMENTS = ("R000",)


def _strip(arms):
    """One made-up figure per entry, in cells with frames and ruled ground; the entry is the length of an arm."""
    canvas = Image.new("RGB", (80 * len(arms), 140), (40, 40, 40))
    draw = ImageDraw.Draw(canvas)
    for i, arm in enumerate(arms):
        x = 80 * i
        draw.line((x, 0, x, 139), fill=(90, 90, 90))
        draw.rectangle((x + 30, 30, x + 49, 119), fill=(180, 150, 120))
        draw.rectangle((x + 50, 60, x + 50 + arm, 66), fill=(180, 150, 120))
        draw.text((x + 4, 128), "0 deg", fill=(255, 255, 255))
    for y in (100, 119):
        draw.line((0, y, canvas.width - 1, y), fill=(120, 120, 120))
    return np.asarray(canvas, dtype=np.int16).copy()


def r000_frames_are_counted_without_ground_and_text():
    assert len(read.frames(_strip((4, 8, 12, 16, 20)))) == 5


def r000_frames_that_repeat_are_not_different():
    assert read.distinct(read.frames(_strip((4, 8, 12, 16)))) == 4
    assert read.distinct(read.frames(_strip((4, 4, 4, 4)))) == 1
    assert read.distinct(read.frames(_strip((4, 12, 4, 12)))) == 2


run(r000_frames_are_counted_without_ground_and_text,
    r000_frames_that_repeat_are_not_different)
