"""Film strips of the windowless picture tool.

What only the eye can judge is written to artifacts/pictures/acceptance/R289/ for the user.

The R000 tests show on made-up strips that frames are counted and told apart.
"""
import json

import numpy as np
from PIL import Image, ImageDraw

import _pictures_read as read
from _accept import run

REQUIREMENTS = ("R000", "R244", "R245", "R289")
ONE = ["--look", "neutral", "--yaw", "45", "--size", "real"]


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


# the requirements -----------------------------------------------------------------------------

def _strip_of(args, out=None):
    folder = read.render(["strip", *args, *ONE], out=out)
    found = read.pictures(folder, "real")
    assert len(found) == 1, f"one strip expected, got {[p.name for p in found]}"
    return read.frames(read.load(found[0]))


def r244_a_film_strip_of_a_clip():
    read.need_tool()
    gait, _ = read.a_gait(read.shipped_clips())
    for asked, extra in ((12, []), (8, ["--frames", "8"])):          # 12 is the default of the contract
        cuts = _strip_of(["clip", gait, *extra])
        assert len(cuts) == asked, f"strip clip {gait}: {len(cuts)} figures, {asked} frames asked"
        assert read.distinct(cuts) == asked, f"strip clip {gait}: only {read.distinct(cuts)} of {asked} differ"


def r245_a_film_strip_of_a_transition():
    read.need_tool()
    slow, fast = read.a_gait(read.shipped_clips())
    cuts = _strip_of(["transition", slow, fast, "--frames", "10"])
    assert len(cuts) == 10, f"strip transition {slow} {fast}: {len(cuts)} figures, 10 frames asked"
    assert read.distinct(cuts) == 10, f"strip transition {slow} {fast}: only {read.distinct(cuts)} of 10 differ"
    other = _strip_of(["transition", fast, slow, "--frames", "10"])
    assert any(read.distinct([a, b]) == 2 for a, b in zip(cuts, other)), "the order of the two clips changes nothing"


def r289_a_film_strip_of_each_clip_at_the_games_size():
    """To look at: artifacts/pictures/acceptance/R289/<clip>/. Each attack has anticipation, a clear strike and a
    follow-through, and each cast and stance reads at the size of the game."""
    read.need_tool()
    names = read.shipped_clips()
    table = json.loads((read.DREAM / "animations" / "actions.json").read_text(encoding="utf-8"))
    named = {swing for kind in table["kinds"].values() for swing in kind["swings"]}
    named |= {clip for row in table["skills"].values() for key, clip in row.items() if isinstance(clip, str)}
    assert named, "actions.json names no swing and no cast"
    assert not named - set(names), f"clips of the action table do not ship: {sorted(named - set(names))[:8]}"

    def draw(name):
        cuts = _strip_of(["clip", name, "--workers", "1"], out=read.KEPT / "R289" / name)
        assert len(cuts) == 12, f"{len(cuts)} figures, 12 frames asked"
        figure = max(read.height(cut.any(axis=2)) for cut in cuts)
        # the bare figure is about 91 px at the game's size (D-69); a raised weapon or a fall changes it by half
        assert 45 <= figure <= 180, f"the figures are {figure} px high, not at the game's size"

    read.in_parallel(draw, names)


run(r000_frames_are_counted_without_ground_and_text,
    r000_frames_that_repeat_are_not_different,
    r244_a_film_strip_of_a_clip,
    r245_a_film_strip_of_a_transition,
    r289_a_film_strip_of_each_clip_at_the_games_size)
