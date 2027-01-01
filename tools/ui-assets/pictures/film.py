"""Film strips: one row of frames at one zoom on one ground line, over a ruled ground that moves.

A strip of a change shows what ClipPlayer.transition gives, from .1 s before the change to .1 s after the blend, and
below each frame the turn that the change adds: the largest, over all joints, of the joint's step in the 1/60 s before
the frame minus the larger step the two clips make by themselves. The tool has no blend of its own, so the end of the
blend is found in the poses: the first moment from which the change is the second clip alone.
"""
import math
from pathlib import Path
from typing import NamedTuple

import numpy as np
from PIL import Image, ImageDraw

from contracts import actor_look
from contracts import artkit as kit
from contracts import clip_player
from pictures import actors, assets, draw, label
from pictures.errors import Usage

RULE = .72      # the lines of the ruled ground, as a share of the ground's colour
SPACING = .25   # world units between them
TALLEST = 900   # pixels of the tallest frame of an enlarged strip
MARGINS = {"real": 8, "enlarged": 24}
MOST_FRAMES = 120
AROUND = .1     # seconds shown before a change and after its blend
STEP = 1 / 60   # over which the turn of a frame is measured
SAME = .05      # degrees within which a change is the second clip alone
FINE = 1 / 240  # of the search for the end of a blend
LOOKS, YAWS, SIZES = ("neutral",), (45.0,), ("real", "enlarged")


class Cell(NamedTuple):
    """One figure of a sheet: posed parts, or an old picture that is kept."""
    parts: list | None
    rig_height: float
    ground: np.ndarray           # (3,) rig units the ground has moved under the figure
    texts: tuple = ()            # lines below the figure
    old: tuple | None = None     # (RGBA pixels, (x, y) of the pixel of (0,0,0) in them)
    zoom: float | None = None    # None: 1 for a real picture, else the sheet's own


class Scene(NamedTuple):
    rows: list                   # of lists of Cell, all of one length; a Cell without parts and old is empty ground
    camera: dict
    look: str
    yaw: float
    size: str                    # "real" or "enlarged"
    grounded: bool = True        # the sheet reaches down to the feet; False: just around the figures


def _frames(value: str) -> int:
    number = int(value)
    if not 1 <= number <= MOST_FRAMES:
        raise Usage(f"--frames {value}: from 1 to {MOST_FRAMES}")
    return number


def _phase(value: str) -> float:
    number = float(value)
    if not 0 <= number <= 1:
        raise Usage(f"--phase {value}: from 0 to 1")
    return number


def arguments(command: str, parser) -> None:
    """The command's own options."""
    if command == "strip clip":
        parser.add_argument("clip")
    elif command == "strip transition":
        parser.add_argument("first", metavar="from")
        parser.add_argument("second", metavar="to")
        parser.add_argument("--phase", type=_phase, default=.25, help="of the first clip, where it changes")
    else:
        parser.add_argument("enemy")
        parser.add_argument("clip")
        parser.add_argument("second", nargs="?", metavar="to")
        parser.add_argument("--speed", type=actors.seconds, help="world units a second")
        parser.add_argument("--hit", help="a hit on top of the clip")
    parser.add_argument("--frames", type=_frames, default=12)


# a change of clips ------------------------------------------------------------------------------

def _locals(joints: np.ndarray, parents) -> np.ndarray:
    """(J,4,4) each joint against its parent."""
    parents = np.asarray(parents)
    above = joints[parents]
    above[parents < 0] = np.eye(4)
    return np.linalg.solve(above, joints)


def _turns(before: np.ndarray, after: np.ndarray) -> np.ndarray:
    """Degrees between the turns of two sets of local matrices, joint by joint."""
    one, two = (m[:, :3, :3] / np.linalg.norm(m[:, :3, :3], axis=1, keepdims=True) for m in (before, after))
    cosine = (np.einsum("jab,jab->j", one, two) - 1) / 2
    return np.degrees(np.arccos(np.clip(cosine, -1, 1)))


def _blend_end(changed, alone, length: float, switch: float, longest: float, parents, height: float, compared) -> float:
    """Seconds from the change to the end of its blend.

    `changed(times)` is the change, `alone(times)` the second clip by itself, both as joint matrices. After the longest
    blend the change is the second clip, at an offset of its own: 0, where a gait does not enter at another phase.
    """
    def local(poses):
        return [_locals(joints, parents)[compared] for joints in poses]

    def apart(wanted, offset, since):
        """The largest difference of the change and the second clip, in degrees; a move counts as a turn."""
        far = 0.0
        for one, two in zip(wanted, local(alone([offset + s for s in since]))):
            moved = np.linalg.norm(one[:, :3, 3] - two[:, :3, 3], axis=1).max() / (height * 1e-3) * SAME
            far = max(far, float(_turns(one, two).max()), float(moved))
        return far

    # several moments, since a gait has the same pose twice a cycle in some joints
    probes = longest + np.array((0.0, .043, .097, .151, .23))
    wanted = local(changed(switch + probes))
    offset = 0.0
    if apart(wanted, offset, probes) >= SAME:
        width = max(length, FINE) / 200
        offset = min(np.arange(200) * width, key=lambda o: apart(wanted[:2], o, probes[:2]))
        for _ in range(6):
            offset = min(offset + np.linspace(-width, width, 11), key=lambda o: apart(wanted, o, probes))
            width /= 5

    since = np.arange(0, longest + FINE, FINE)
    wanted = local(changed(switch + since))
    end = 0.0
    for one, moment in zip(wanted, since):
        if apart([one], offset, [moment]) >= SAME:
            end = float(moment) + FINE
    return end, float(offset)


def _added_turns(changed, first, second, times: np.ndarray, switch: float, offset: float, parents) -> list[float]:
    """Per frame the turn the change adds (D-17), nothing below zero."""
    before = np.maximum(times - STEP, 0)
    added = []
    steps = []
    for poses, at, then in ((changed, times, before), (first, times, before),
                            (second, offset + times - switch, offset + before - switch)):
        steps.append([_turns(_locals(a, parents), _locals(b, parents)) for a, b in zip(poses(then), poses(at))])
    for own, one, two in zip(*steps):
        added.append(max(0.0, float((own - np.maximum(one, two)).max())))
    return added


def _switch(phase: float, length: float, loops: bool) -> float:
    """The moment of the change; a looping clip that would change before the strip starts changes a cycle later."""
    switch = phase * length
    while loops and length > 0 and switch < AROUND:
        switch += length
    return switch


def _window(switch: float, end: float, count: int) -> np.ndarray:
    start = max(switch - AROUND, 0.0)
    return np.linspace(start, switch + end + AROUND, count)


def _longest_blend() -> float:
    return max(blend["seconds"] for blend in kit.contract("clip_format")["blends"].values())


# the three strips -------------------------------------------------------------------------------

def _loops(name: str) -> bool:
    """Whether a human clip goes round; a mirrored clip has no file and is as the one it mirrors."""
    for other in [name, *clip_player.clip_names()]:
        try:
            meta = kit.read_clip(kit.shipped(f"animations/clips/human/{other}.glb")).meta
        except kit.ArtError:
            continue
        if other == name or meta.get("mirror") == name:
            return meta["kind"] == "loop"
    return False


def _posed(run, joints: np.ndarray, main_left: bool) -> list:
    return assets.figure(run.sources, run.rig, run.items, assets.Pose(joints, main_left), body=True)


def _clip_cells(options, run) -> tuple[str, str, list[Cell]]:
    clip = run.sources.clip(options.clip)
    count = options.frames
    steps = count if _loops(options.clip) else max(count - 1, 1)
    cells = []
    for number in range(count):
        at = number * clip.length / steps
        posed = assets.pose(run.rig, run.items, options.clip, at)
        ground = clip_player.pose_at(options.clip, at).ground
        cells.append(Cell(_posed(run, posed.joints, posed.main_hand_left), run.rig.height, ground, (f"{at:.3f} s",)))
    return options.clip, f"clip {options.clip}, {count} frames", cells


def _hands(items: list) -> dict:
    """What the ClipPlayer is told of the held items."""
    held = {item.facts["slot"]: item for item in items if item.facts["slot"] in assets.HANDS}
    main, off = held.get("MainHand"), held.get("OffHand")
    second = None if main is None else main.facts["held"].get("secondHand")
    return {"main_hand": None if main is None else assets.hold_kind(main),
            "off_hand": None if off is None else assets.hold_kind(off),
            "second_hand": None if second is None else tuple(second)}


def _texts(at: float, added: float) -> tuple:
    return f"{at:.3f} s", f"+{added:.1f} deg".upper()


def _transition_cells(options, run) -> tuple[str, str, list[Cell]]:
    first, second = options.first, options.second
    lengths = [run.sources.clip(name).length for name in (first, second)]
    switch = _switch(options.phase, lengths[0], _loops(first))
    rig = run.rig
    compared = [j for j, name in enumerate(rig.joints) if name not in rig.cloth]

    def changed(times, **hands):
        return [sample.joints for sample in
                clip_player.transition(first, second, np.asarray(times, float), switch_at=switch, **hands)]

    def alone(name, **hands):
        return lambda times: [clip_player.pose_at(name, max(float(at), 0.0), **hands).joints for at in times]

    end, offset = _blend_end(changed, alone(second), lengths[1], switch, _longest_blend(), rig.parents, rig.height,
                             compared)
    times = _window(switch, end, options.frames)
    hands = _hands(run.items)
    added = _added_turns(lambda at: changed(at, **hands), alone(first, **hands), alone(second, **hands), times, switch,
                         offset, rig.parents)
    samples = clip_player.transition(first, second, times, switch_at=switch, **hands)
    cells = [Cell(_posed(run, sample.joints, sample.main_hand_left), rig.height, sample.ground, _texts(at, turn))
             for sample, at, turn in zip(samples, times, added)]
    return (f"{first}-to-{second}",
            f"{first} to {second} at {switch:.2f} s, blend {end:.2f} s, below: turn the change adds", cells)


def _enemy_cells(options, run) -> tuple[str, str, list[Cell]]:
    if run.items:
        raise Usage("--wear does not apply to enemies")
    if options.second is not None and options.hit is not None:
        raise Usage("<to> with --hit: a change of clips takes no --hit")
    it = actors.read_enemy(run.sources, options.enemy)
    first = it.clip(options.clip)
    speed, count = options.speed, options.frames
    period = it.period(first, speed)
    name = f"{it.name}.{actors.short(first)}"
    said = f"{it.name} {actors.short(first)}" + ("" if speed is None else f" at {speed:g} m/s")

    if options.second is None:
        hit = None if options.hit is None else it.clip(options.hit)
        steps = count if it.loops(first) else max(count - 1, 1)
        times = np.arange(count) * period / steps
        samples = [clip_player.enemy_pose_at(it.name, first, at, speed=speed, hit=hit, hit_seconds=at)
                   for at in times]
        texts = [(f"{at:.3f} s",) for at in times]
        if hit is not None:
            said += f", hit {actors.short(hit)}"
    else:
        second = it.clip(options.second)
        switch = _switch(.25, period, it.loops(first))

        def changed(times):
            return clip_player.enemy_transition(it.name, first, second, np.asarray(times, float), switch_at=switch,
                                                speed=speed)

        def joints_of(times):
            return [sample.joints for sample in changed(times)]

        def alone(clip):
            return lambda times: [clip_player.enemy_pose_at(it.name, clip, max(float(at), 0.0), speed=speed).joints
                                  for at in times]

        parents = it.model.parents
        end, offset = _blend_end(joints_of, alone(second), it.period(second, speed), switch, _longest_blend(),
                                 parents, it.rig_height, list(range(len(parents))))
        times = _window(switch, end, count)
        added = _added_turns(joints_of, alone(first), alone(second), times, switch, offset, parents)
        samples = changed(times)
        texts = [_texts(at, turn) for at, turn in zip(times, added)]
        name += f"-to-{actors.short(second)}"
        said += f" to {actors.short(second)}, below: turn the change adds"
    cells = [Cell(it.parts(sample.joints), it.rig_height, sample.ground, text) for sample, text in zip(samples, texts)]
    return name, f"{said}, {actors.CAPTION}", cells


_CELLS = {"strip clip": _clip_cells, "strip transition": _transition_cells, "strip enemy": _enemy_cells}


def plan(command: str, options, run) -> list[tuple]:
    """(name, moment, look, yaw, size, make, arguments) of every picture; draws nothing."""
    name, moment, cells = _CELLS[command](options, run)
    return [(name, moment, look, yaw, size, make_sheet, (Scene([cells], run.camera, look, yaw, size),))
            for look in run.looks or LOOKS for yaw in run.yaws or YAWS for size in run.sizes or SIZES]


# drawing ----------------------------------------------------------------------------------------

def _extents(scene: Scene) -> tuple[dict, np.ndarray, np.ndarray]:
    """The zoom of each posed cell, and how far the figures reach from their feet, up-left and down-right."""
    about = {}
    for at, cell in _cells(scene):
        if cell.parts is not None:
            points = np.concatenate([part.positions for part in cell.parts])
            about[at] = draw.project(points, scene.camera, cell.rig_height, scene.yaw)
    # one zoom for all that have none of their own: the tallest of them fills the height
    tallest = max((np.ptp(points[:, 1]) for at, points in about.items() if scene.rows[at[0]][at[1]].zoom is None),
                  default=0.0)
    shared = TALLEST / tallest if scene.size == "enlarged" and tallest > 0 else 1.0
    zooms = {}
    low, high = (np.zeros(2), np.zeros(2)) if scene.grounded else (np.full(2, np.inf), np.full(2, -np.inf))
    for at, cell in _cells(scene):
        if at in about:
            zooms[at] = shared if cell.zoom is None else cell.zoom
            reach = about[at] * zooms[at]
            low, high = np.minimum(low, reach.min(axis=0)), np.maximum(high, reach.max(axis=0))
        elif cell.old is not None:
            rows, columns = np.nonzero(cell.old[0][:, :, 3])
            if len(rows):
                origin = np.array(cell.old[1])
                low = np.minimum(low, (columns.min(), rows.min()) - origin)
                high = np.maximum(high, (columns.max() + 1, rows.max() + 1) - origin)
    if not np.isfinite(low).all():  # nothing to see
        low, high = np.zeros(2), np.zeros(2)
    return zooms, np.ceil(-low).astype(int), np.ceil(high).astype(int)


def _cells(scene: Scene):
    for row, cells in enumerate(scene.rows):
        for column, cell in enumerate(cells):
            yield (row, column), cell


def _rule(view: np.ndarray, origin, cell: Cell, zoom: float, scene: Scene, colour) -> None:
    """Lines on the ground every SPACING, which move against the way the ground has gone under the figure."""
    spacing = SPACING * cell.rig_height / 1.2
    reach = cell.rig_height
    ends = []
    for axis in (0, 2):
        shift = -cell.ground[axis] % spacing
        for number in range(-math.ceil(reach / spacing), math.ceil(reach / spacing)):
            line = np.zeros((2, 3))
            line[:, axis] = number * spacing + shift
            line[:, 2 - axis] = -reach, reach
            ends.append(line)
    pixels = draw.project(np.concatenate(ends), scene.camera, cell.rig_height, scene.yaw, zoom) + origin
    picture = Image.fromarray(view.copy())
    pen = ImageDraw.Draw(picture)
    for one, two in pixels.reshape(-1, 2, 2):
        pen.line([tuple(one), tuple(two)], fill=colour, width=1 if scene.size == "real" else 2)
    view[:] = np.asarray(picture)


def _paste(view: np.ndarray, pixels: np.ndarray, corner) -> np.ndarray | None:
    """Puts the covered pixels of RGBA `pixels` at `corner` (x, y) of `view`; their box in the view."""
    left, top = (int(round(v)) for v in corner)
    rows, columns = np.nonzero(pixels[:, :, 3])
    inside = (rows + top >= 0) & (rows + top < view.shape[0]) & (columns + left >= 0) & (columns + left < view.shape[1])
    rows, columns = rows[inside], columns[inside]
    if not len(rows):
        return None
    view[rows + top, columns + left] = pixels[rows, columns, :3]
    return np.array((columns.min() + left, rows.min() + top, columns.max() + left + 1, rows.max() + top + 1))


def make_sheet(scene: Scene, lines: list, path: str) -> dict:
    """Draws and writes one sheet: rows of cells of one size, each figure on the same spot of its cell."""
    zooms, before, after = _extents(scene)
    margin = MARGINS[scene.size]
    columns = len(scene.rows[0])
    texts = [list(cell.texts) for _, cell in _cells(scene) if cell.texts]
    below = max((label.size(text)[1] for text in texts), default=0)
    foot_width, foot = label.size(lines)
    figure = before + after + 2 * margin
    wide = max([int(figure[0]), math.ceil(foot_width / columns)] + [label.size(text)[0] for text in texts])
    high = int(figure[1])
    origin = np.array((margin + before[0] + (wide - figure[0]) // 2, margin + before[1]))

    light = actor_look.lights()[scene.look]
    ground = np.round(np.array(actor_look.ground(light)) * 255).astype(np.uint8)
    rule = tuple(int(v) for v in np.round(ground * RULE))
    image = np.empty((len(scene.rows) * (high + below) + foot, columns * wide, 3), np.uint8)
    image[:] = ground
    boxes = []
    for at, cell in _cells(scene):
        if cell.parts is None and cell.old is None:
            continue
        left, top = at[1] * wide, at[0] * (high + below)
        view = image[top:top + high, left:left + wide]
        if cell.parts is not None:
            _rule(view, origin, cell, zooms[at], scene, rule)
            cut = draw.cut(cell.parts, scene.camera, cell.rig_height, scene.look, scene.yaw, zooms[at])
            drawn = _paste(view, cut.image, origin - cut.origin)
        else:
            _rule(view, origin, cell, cell.zoom or 1.0, scene, rule)
            drawn = _paste(view, cell.old[0], origin - cell.old[1])
        if drawn is not None:
            boxes.append(drawn + (left, top, left, top))
        if cell.texts:
            label.draw(image[top + high:top + high + below, left:left + wide], list(cell.texts))
    label.draw(image, lines)
    draw._write(Path(path), image)
    boxes = np.array(boxes or [(0, 0, 0, 0)])
    x, y = (int(v) for v in boxes[:, :2].min(axis=0))
    right, bottom = (int(v) for v in boxes[:, 2:].max(axis=0))
    return {"width": image.shape[1], "height": image.shape[0],
            "figure": {"x": x, "y": y, "width": right - x, "height": bottom - y}}
