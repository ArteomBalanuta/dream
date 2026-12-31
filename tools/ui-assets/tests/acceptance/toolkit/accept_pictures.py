"""Single pictures of the windowless picture tool: items, sets, clips, the game's camera and the two sizes.

What only the eye can judge is written to artifacts/pictures/acceptance/<id>/ for the user; the test of that id
says what to look at.

The R000 tests show on made-up pictures that each measure used here passes a good example and fails a bad one.
"""
import hashlib
import os
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

import _pictures_read as read
from _accept import run

REQUIREMENTS = ("R000", "R237", "R238", "R239", "R240", "R241", "R242", "R243", "R246", "R038")

# The 27 worn and 23 held ids of the game's catalogues (D-22).
WORN = [f"worn.{slot}.{name}" for slot, names in (
    ("head", "leather-cap iron-helm greathelm sorcerer-crown"),
    ("body", "leather-vest chain-hauberk plate-cuirass sorcerer-regalia"),
    ("hands", "leather-gloves iron-gauntlets plate-gauntlets sorcerer-gauntlets"),
    ("legs", "leather-leggings chain-chausses plated-leggings plate-greaves sorcerer-greaves"),
    ("feet", "leather-boots iron-boots plate-sabatons sorcerer-sabatons"),
    ("back", "travel-cloak hooded-cloak grave-mantle sorcerer-mantle gossamer-wings"),
    ("companion", "ember-wisp")) for name in names.split()]
HELD = [f"held.{kind}.{name}" for kind, names in (
    ("weapon", "dagger sword short-sword iron-blade hand-axe mace greatsword axe hammer spear staff bone-staff bow "
               "short-bow"),
    ("shield", "buckler kite tower"),
    ("tool", "blade builder maul torch lantern"),
    ("gear", "ward-lantern")) for name in names.split()]
SETS = ("leather", "iron", "plate", "sorcerer")                   # D-28
ONE = ["--look", "neutral", "--yaw", "45"]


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


# the requirements -----------------------------------------------------------------------------

# Loaded by the tool's processes: it refuses whatever would open a window, use the GPU or start the game, and
# leaves a mark that it was there.
GUARD = """
import os
import sys

REFUSED = {"OpenGL", "OpenTK", "glfw", "moderngl", "pyglet", "pygame", "tkinter", "vispy", "PyQt5", "PyQt6",
           "PySide2", "PySide6", "wx"}


def refuse(event, args):
    if event == "import" and args[0].split(".")[0] in REFUSED:
        raise RuntimeError("refused: import " + args[0])
    if event == "subprocess.Popen":
        program = os.path.basename(str(args[0] or args[1][0])).lower()
        if not program.startswith("python"):
            raise RuntimeError("refused: start " + program)
    if event in ("os.system", "os.startfile"):
        raise RuntimeError("refused: " + event)
    if event == "ctypes.dlopen" and any(n in str(args[0]).lower() for n in ("opengl", "d3d", "glfw", "vulkan")):
        raise RuntimeError("refused: load " + str(args[0]))


sys.addaudithook(refuse)
open(os.path.join(os.path.dirname(__file__), "loaded"), "a").close()
"""


def r237_equipment_is_drawn_on_the_real_skeleton_without_a_window():
    read.need_tool()
    gait, _ = read.a_gait(read.shipped_clips())
    with tempfile.TemporaryDirectory(prefix="dream-guard-") as guard:
        Path(guard, "sitecustomize.py").write_text(GUARD, encoding="utf-8")
        env = {**os.environ, "PYTHONPATH": os.pathsep.join([guard, os.environ.get("PYTHONPATH", "")])}
        bare = read.picture(["clip", gait, "--phase", "0.25", *ONE], env=env)
        out = read.render(["clip", gait, "--phase", "0.25", "--wear", "worn.body.plate-cuirass", "--allow-missing",
                           *ONE, "--size", "real"], env=env)
        later = read.picture(["clip", gait, "--phase", "0.5", "--wear", "worn.body.plate-cuirass",
                              "--allow-missing", *ONE], env=env)
        assert Path(guard, "loaded").is_file(), "the guard against windows was not loaded, so nothing is shown"
    geared = read.load(read.pictures(out, "real")[0])
    assert read.differ(bare, geared), "the cuirass does not show on the figure"
    assert read.differ(geared, later), "the figure in the cuirass does not move with the clip"
    # "real skeleton": the body it stands on is among the inputs pictures.json records
    digest = hashlib.sha256((read.DREAM / read.BODY).read_bytes()).hexdigest()
    assert digest in (out / "pictures.json").read_text(encoding="utf-8"), f"pictures.json does not name {read.BODY}"


def r238_any_single_item_is_drawn():
    read.need_tool()

    def draw(item):
        shape = read.figure(read.picture(["item", item, "--alone", "--allow-missing", "--workers", "1", *ONE],
                                         size="enlarged"))
        return read.crop(shape)

    shapes = read.in_parallel(draw, [*WORN, *HELD])
    # four items nobody can take for one another
    four = ["held.weapon.sword", "held.shield.kite", "worn.head.greathelm", "worn.body.plate-cuirass"]
    for i, first in enumerate(four):
        for second in four[i + 1:]:
            a, b = read.stand(shapes[first], shapes[second])
            assert (a != b).any(), f"{first} and {second} give one and the same picture"
    wrong = read.call(["item", "held.weapon.swrod", "--out", tempfile.mkdtemp(prefix="dream-pictures-")])
    answer = wrong.stdout + wrong.stderr
    assert wrong.returncode == 2 and "held.weapon.sword" in answer, f"unknown id: exit {wrong.returncode}\n{answer}"


def r239_any_full_set_is_drawn():
    """To look at: artifacts/pictures/acceptance/R239/<set>/. Each set is whole, with no bare gap between pieces."""
    read.need_tool()
    idle = ["--clip", "idle", "--at", "0"]
    bare = read.picture(["clip", "idle", "--at", "0", *ONE])

    def draw(name):
        out = read.render(["set", name, *idle, "--allow-missing", *ONE, "--workers", "1"], out=read.KEPT / "R239" / name)
        return read.load(read.pictures(out, "real")[0])

    drawn = read.in_parallel(draw, list(SETS))
    for i, name in enumerate(SETS):
        assert read.differ(bare, drawn[name]), f"set {name} does not show on the figure"
        for other in SETS[i + 1:]:
            assert read.differ(drawn[name], drawn[other]), f"sets {name} and {other} look the same"


def r240_any_clip_is_drawn_at_any_moment():
    read.need_tool()
    moments = (0.25, 0.5)

    def draw(name):
        length = float(read.clip(name).times[-1])
        shown, meant = [], []
        for phase in moments:
            picture = read.picture(["clip", name, "--phase", str(phase), "--workers", "1", *ONE])
            points, faces, _ = read.posed(name, phase * length)
            expected = read.silhouette(read.project(points, 45), faces)
            off = read.outline_difference(read.figure(picture), expected)
            assert off <= .1, f"at phase {phase}, {off:.0%} of the outline is over 2 px from the clip's pose"
            shown.append(picture)
            meant.append(expected)
        moved = read.outline_difference(*meant) > .05
        assert not moved or read.differ(*shown), "the pose changes between the moments and the picture does not"
        return moved

    moved = read.in_parallel(draw, read.shipped_clips())
    assert any(moved.values()), "no shipped clip moves between a quarter and half of it"
    gait, _ = read.a_gait(read.shipped_clips())
    at = read.picture(["clip", gait, "--at", str(.25 * float(read.clip(gait).times[-1])), *ONE])
    by_phase = read.picture(["clip", gait, "--phase", "0.25", *ONE])
    assert not read.differ(at, by_phase), "--at and --phase give different pictures of one moment"


def _bare(yaw, size, extra=()):
    return read.picture(["clip", "idle", "--at", "0", "--look", "neutral", "--yaw", str(yaw), *extra], size=size)


def r241_the_camera_is_the_games():
    """Pitch 50, field of view 35, yaw 45: the posed body and its grips fall where the game's camera puts them."""
    read.need_tool()
    points, faces, grips = read.posed("idle", 0.0)
    for yaw in (45, 225):
        projected = read.project(points, yaw)
        enlarged = read.figure(_bare(yaw, "enlarged"))
        scale = read.height(enlarged) / float(np.ptp(projected[:, 1]))
        expected = read.silhouette(projected, faces, scale)
        common = read.overlap(enlarged, expected)
        # 5 degrees of pitch change the figure's height by 7 %, which leaves less than .9 in common
        assert common >= .9, f"yaw {yaw}: only {common:.0%} in common with the body seen by the game's camera"

        # A known point: what a sword in a hand adds lies at that hand's grip, not at the other one.
        bare = _bare(yaw, "real")
        shape = read.figure(bare)
        top, _, left, _ = read.box(shape)
        offset = np.array([left, top]) - projected.min(axis=0)
        where = {socket: read.project([point], yaw)[0] + offset for socket, point in grips.items()}
        for entry, mine, other in (("held.weapon.sword", "grip-r", "grip-l"),
                                   ("off.held.weapon.sword", "grip-l", "grip-r")):
            armed = _bare(yaw, "real", ["--wear", entry, "--allow-missing"])
            ys, xs = np.nonzero(read.changed(bare, armed, read.figure(armed) | shape))
            assert len(ys), f"yaw {yaw}: {entry} adds nothing to the picture"
            added = np.stack([xs, ys], 1)
            near = {s: float(np.linalg.norm(added - where[s], axis=1).min()) for s in (mine, other)}
            # the grip lies inside the fist; its pommel and guard show within a tenth of a unit, 4 px
            assert near[mine] <= 4 < near[other], (
                f"yaw {yaw}: {entry} shows {near[mine]:.0f} px from {mine} and {near[other]:.0f} px from {other}")


def r242_pictures_at_the_real_size():
    """The figure is as high as in the game at 1440x1024 and 18 m, about 91 px (D-69), within 2 px (REQ-4)."""
    read.need_tool()
    points, _, _ = read.posed("idle", 0.0)
    for yaw in (45, 225):
        got = read.height(read.figure(_bare(yaw, "real")))
        expected = float(np.ptp(read.project(points, yaw)[:, 1]))
        assert abs(got - expected) <= read.VISIBLE, f"yaw {yaw}: {got} px high, the game shows {expected:.0f} px"


def r243_enlarged_pictures():
    """The same camera with the figure 900 px high (contract PictureTool); 2 % for how the idle stands."""
    read.need_tool()
    out = read.render(["clip", "idle", "--at", "0", *ONE, "--size", "both"])
    sizes = {size: read.load(read.pictures(out, size)[0]) for size in ("real", "enlarged")}
    shapes = {size: read.figure(picture) for size, picture in sizes.items()}
    got = read.height(shapes["enlarged"])
    assert abs(got - 900) <= 18, f"enlarged: the figure is {got} px high, not 900"
    points, faces, _ = read.posed("idle", 0.0)
    projected = read.project(points, 45)
    expected = read.silhouette(projected, faces, got / float(np.ptp(projected[:, 1])))
    common = read.overlap(shapes["enlarged"], expected)
    assert common >= .9, f"enlarged: only {common:.0%} in common with the game's view of the body"
    assert got >= 5 * read.height(shapes["real"]), "the enlarged picture is not larger than the real one"


def r246_every_finished_item_set_and_clip_gives_its_picture():
    """To look at: artifacts/pictures/acceptance/R246/. The test shows that the pictures can be made, not that a
    slice delivered them: those lie in the git-ignored artifacts/."""
    read.need_tool()
    manifests = sorted((read.DREAM / "animations" / "equipment").glob("*.json"))
    assert manifests, "no finished item: dream/animations/equipment/*.json is empty"
    cases = [("item", path.stem) for path in manifests]
    cases += [("set", name) for name in SETS]                   # without --allow-missing: every piece is finished
    cases += [("clip", name) for name in read.shipped_clips()]

    def draw(case):
        command, name = case
        moment = ["--phase", "0.5"] if command == "clip" else []
        out = read.render([command, name, *moment, *ONE, "--size", "real", "--workers", "1"],
                          out=read.KEPT / "R246" / f"{command}-{name}")
        read.figure(read.load(read.pictures(out, "real")[0]))

    read.in_parallel(draw, cases)


def _halves(picture):
    middle = picture.shape[1] // 2
    return picture[:, :middle], picture[:, middle:]


def r038_the_new_art_beside_the_old_is_a_large_step():
    """To look at: artifacts/pictures/acceptance/R038/: left the art of 1fbfac0d, right the new one. The user is asked
    whether the step is large, not a tuning of today's parts; a quarter of the outline moved by more than 2 px is
    the least that can be, and says nothing about whether it is better."""
    read.need_tool()
    gait, fastest = read.a_gait(read.shipped_clips())

    def draw(case):
        name, what, extra = case
        out = read.render(["compare", what, *extra, *ONE, "--size", "real", "--workers", "1"],
                          out=read.KEPT / "R038" / name)
        old, new = _halves(read.load(read.pictures(out, "real")[0]))
        return read.figure(old), read.figure(new)

    large = [("player", "player", []),
             ("walk", "player", ["--clip", gait, "--at", "0.25"]),
             ("run", "player", ["--clip", fastest, "--at", "0.25"]),
             *((name, name, []) for name in SETS)]
    shapes = read.in_parallel(lambda i: draw(large[i]), list(range(len(large))))
    for i, (name, _, _) in enumerate(large):
        off = read.outline_difference(*shapes[i])
        assert off >= .25, f"{name}: only {off:.0%} of the outline is more than 2 px from the old one"
    # each item has its pair too; how far one item differs is for the eye
    read.in_parallel(lambda item: draw((item, item, [])), [*WORN, *HELD])


run(r000_the_figure_is_found_beside_its_label,
    r000_a_change_of_the_figure_is_seen_and_of_the_label_is_not,
    r000_an_outline_differs_by_shape_and_not_by_colour_or_place,
    r000_the_camera_projects_as_the_game_does,
    r000_a_silhouette_overlaps_itself_and_not_another_shape,
    r237_equipment_is_drawn_on_the_real_skeleton_without_a_window,
    r238_any_single_item_is_drawn,
    r239_any_full_set_is_drawn,
    r240_any_clip_is_drawn_at_any_moment,
    r241_the_camera_is_the_games,
    r242_pictures_at_the_real_size,
    r243_enlarged_pictures,
    r246_every_finished_item_set_and_clip_gives_its_picture,
    r038_the_new_art_beside_the_old_is_a_large_step)
