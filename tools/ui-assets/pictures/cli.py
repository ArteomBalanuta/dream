"""The command line of contracts/picture_tool.md.

`item`, `set`, `clip` and `drop` are planned here; `strip` by film, `enemy` and `villager` by actors, `compare` by
compare. Everything is read and checked before the first picture is drawn.
"""
import argparse
import json
import math
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import Callable, NamedTuple

from contracts import artkit as kit
from pictures import actors, assets, compare, draw, film, label
from pictures.errors import Missing, NoModel, Usage, unknown

COMMANDS = ("item", "set", "clip", "strip", "compare", "enemy", "villager", "drop")
STRIPS = ("clip", "transition", "enemy")
# the commands that another module plans, by what its `arguments` and `plan` are told
PLANNERS = {"strip clip": film, "strip transition": film, "strip enemy": film, "compare": compare, "enemy": actors,
            "villager": actors}
LOOKS = ("neutral", "day", "night", "torch")
YAWS = (45.0, 225.0)
SIZES = ("real", "enlarged")
NOTES = ("not in the picture: received shadows, clouds, fog, mist, bloom, MSAA",
         "cloth at rest",
         "a picture may refuse an asset, never approve it")


class _Parser(argparse.ArgumentParser):
    def error(self, message):
        raise Usage(f"{message}\n{self.format_usage().strip()}")


def _common(parser: argparse.ArgumentParser) -> None:
    """The options every command takes. Without --size, --yaw or --look each command has its own choice."""
    parser.add_argument("--allow-missing", action="store_true", help="today's model for a known item without a new one")
    parser.add_argument("--size", choices=("real", "enlarged", "both"))
    parser.add_argument("--distance", type=float, help="of the camera, metres")
    parser.add_argument("--yaw", type=float, nargs="+", help="turns of the figure, degrees")
    parser.add_argument("--look", choices=LOOKS + ("all",))
    parser.add_argument("--out", help="target folder")
    parser.add_argument("--workers", type=int, help="processes")


def _parsed(argv: list[str]) -> argparse.Namespace:
    if not argv:
        raise Usage(f"a command is needed: {', '.join(COMMANDS)}")
    command, rest = argv[0], argv[1:]
    if command not in COMMANDS:
        raise unknown("command", command, COMMANDS)
    if command == "strip":
        if not rest:
            raise Usage(f"strip needs one of: {', '.join(STRIPS)}")
        if rest[0] not in STRIPS:
            raise unknown("strip", rest[0], STRIPS)
        command, rest = f"strip {rest[0]}", rest[1:]

    parser = _Parser(prog=f"pictures {command}", allow_abbrev=False)
    planner = PLANNERS.get(command)
    if planner is not None:
        planner.arguments(command, parser)
        parser.add_argument("--wear", metavar="entries", help="gear: <id>, set.<name> or off.<id>, joined by +")
    elif command in ("item", "drop"):
        parser.add_argument("names", nargs="+", metavar="visual-id")
    elif command == "set":
        parser.add_argument("set")
    else:
        parser.add_argument("clip")
        moment = parser.add_mutually_exclusive_group(required=True)
        moment.add_argument("--at", type=float, help="seconds into the clip")
        moment.add_argument("--phase", type=float, help="0..1 of the clip")
        moment.add_argument("--strike", action="store_true", help="the moment of the strike")
        parser.add_argument("--wear", metavar="entries", help="gear: <id>, set.<name> or off.<id>, joined by +")
    if command in ("item", "set"):
        parser.add_argument("--with", dest="extra", metavar="entries", help="items beside, as in --wear of clip")
        parser.add_argument("--clip", help="pose; the rest pose without it")
        parser.add_argument("--at", type=float, help="seconds into the clip")
    if command == "item":
        parser.add_argument("--alone", action="store_true", help="without the body")
    _common(parser)
    options = parser.parse_args(rest)
    options.command = command

    if command in ("item", "set") and options.at is not None and options.clip is None:
        raise Usage("--at needs --clip")
    at = getattr(options, "at", None) if planner is None else None
    if at is not None and not (math.isfinite(at) and at >= 0):
        raise Usage(f"--at {at}: seconds from 0 on")
    if command == "clip" and options.phase is not None and not 0 <= options.phase <= 1:
        raise Usage(f"--phase {options.phase}: from 0 to 1")
    if not all(map(math.isfinite, options.yaw or ())):
        raise Usage("--yaw: finite degrees")
    if options.workers is not None and options.workers < 1:
        raise Usage("--workers: at least 1")
    return options


def _camera(sources: assets.Sources, distance: float | None) -> dict:
    camera = sources.tool_json("pictures/camera.json")
    near, far = camera["distanceRange"]
    if distance is not None:
        if not near <= distance <= far:
            raise Usage(f"--distance {distance}: from {near} to {far}")
        camera["distance"] = distance
    return camera


def _moment(options, clip: assets.Clip) -> tuple[float, str]:
    """Seconds into the clip of the `clip` command, and how the label says it."""
    if options.strike:
        if clip.strike is None:
            raise Usage(f"clip {options.clip!r} has no strike")
        return float(clip.strike), f"strike ({clip.strike:.2f} s)"
    if options.phase is not None:
        seconds = options.phase * clip.length
        return seconds, f"phase {options.phase:.2f} ({seconds:.2f} s)"
    return options.at, f"at {options.at:.2f} s"


class _Figure(NamedTuple):
    name: str             # of the files
    said: str             # the moment, for the label
    parts: list           # assets.Part
    stand_ins: list       # ids drawn as today's models
    height: float         # of parts' units that the camera's figure height stands for
    longest: bool = False  # the enlarged picture is measured by the longer side


def _extra(text: str | None) -> list[str]:
    return [] if text is None else assets.entries(text)


def _standing_in(sources: assets.Sources, names: list[str]) -> list[str]:
    return [name for name in names if name in sources.stand_ins]


def _drops(options, sources: assets.Sources, camera: dict):
    names = list(dict.fromkeys(options.names))
    for name in names:
        sources.check_item(name)
    without = []
    for name in names:
        try:
            parts = assets.dropped(sources, name, options.allow_missing)
        except NoModel as error:
            without.append(str(error))
            continue
        # a drop is made in world units, so the figure's height there stands for itself
        yield _Figure(name, "drop", parts, _standing_in(sources, [name]), camera["figureHeight"], longest=True)
    if without:
        raise NoModel("; ".join(without))


def _figures(options, sources: assets.Sources, camera: dict):
    """Each figure to draw. Everything is read and checked here."""
    if options.command == "drop":
        yield from _drops(options, sources, camera)
        return
    sources.tool_json("contracts/human_rig.json")
    rig = kit.load_rig()

    def figure(name, said, items, clip, seconds, body=True):
        posed = assets.pose(rig, items, clip, seconds)
        return _Figure(name, said, assets.figure(sources, rig, items, posed, body=body),
                       _standing_in(sources, [item.name for item in items]), rig.height)

    if options.command == "clip":
        seconds, said = _moment(options, sources.clip(options.clip))
        items = assets.resolve(sources, _extra(options.wear), options.allow_missing)
        yield figure(options.clip, f"clip {options.clip} {said}", items, options.clip, seconds)
        return

    seconds, said = 0.0, "rest pose"
    if options.clip is not None:
        sources.clip(options.clip)
        seconds = options.at or 0.0
        said = f"clip {options.clip} at {seconds:.2f} s"
    if options.command == "set":
        wanted = [(options.set, [f"set.{options.set}"])]
    else:
        for name in options.names:
            sources.check_item(name)
        wanted = [(name, [name]) for name in dict.fromkeys(options.names)]
    extra = _extra(options.extra)
    for name, own in wanted:
        items = assets.resolve(sources, own + extra, options.allow_missing)
        yield figure(name, said, items, options.clip, seconds, body=not getattr(options, "alone", False))


class _Run(NamedTuple):
    """What film, actors and compare are given. `looks`, `yaws` and `sizes` are None when not asked for."""
    sources: assets.Sources
    rig: object
    camera: dict
    items: list           # of --wear
    allow_missing: bool
    looks: tuple | None
    yaws: tuple | None
    sizes: tuple | None
    resolve: Callable     # entries -> items
    read: Callable        # a path from the repository root -> bytes


def _asked(options) -> tuple[tuple | None, tuple | None, tuple | None]:
    """(looks, yaws, sizes) as asked for; None where the command line says nothing."""
    looks = None if options.look is None else LOOKS if options.look == "all" else (options.look,)
    yaws = None if options.yaw is None else tuple(dict.fromkeys(options.yaw))
    sizes = None if options.size is None else SIZES if options.size == "both" else (options.size,)
    return looks, yaws, sizes


def _lines(name: str, said: str, look: str, yaw: float, size: str, camera: dict, stand_ins: list) -> list[str]:
    cloth = "" if said == "drop" else "; cloth at rest"
    lines = [f"{name}  {said}", f"{look}  yaw {yaw:g}  {camera['distance']:g} m  {size}",
             f"no shadows, clouds, fog, bloom, msaa{cloth}"]
    unsaid = [item for item in stand_ins if item not in said]
    return lines + (label.listed("stand-in", unsaid) if unsaid else [])


def _entry(name: str, said: str, look: str, yaw: float, size: str, stand_ins: list) -> dict:
    return {"file": f"{name}.{look}.{yaw:g}.{size}.png", "id": name, "moment": said, "look": look, "yaw": yaw,
            "size": size, "standIns": stand_ins}


def _standing(options, sources: assets.Sources, camera: dict) -> list[tuple]:
    """(entry of pictures.json, make, what it takes before the path) of every picture of item, set, clip and drop."""
    looks, yaws, sizes = _asked(options)
    planned = []
    for name, said, parts, stand_ins, height, longest in list(_figures(options, sources, camera)):
        for look in looks or LOOKS:
            for yaw in yaws or YAWS:
                for size in sizes or SIZES:
                    lines = _lines(name, said, look, yaw, size, camera, stand_ins)
                    job = draw.Job(parts, camera, height, look, yaw, size, lines, "", longest)
                    planned.append((_entry(name, said, look, yaw, size, stand_ins), _standing_picture, (job,)))
    return planned


def _planned(options, sources: assets.Sources, camera: dict) -> list[tuple]:
    """As `_standing`, for the commands of film, actors and compare."""
    sources.tool_json("contracts/human_rig.json")

    def resolve(entries: list) -> list:
        return assets.resolve(sources, entries, options.allow_missing)

    looks, yaws, sizes = _asked(options)
    run = _Run(sources, kit.load_rig(), camera, resolve(_extra(options.wear)), options.allow_missing, looks, yaws,
               sizes, resolve, sources.read)
    found = PLANNERS[options.command].plan(options.command, options, run)
    stand_ins = sorted(sources.stand_ins)
    return [(_entry(name, said, look, yaw, size, stand_ins), make,
             (*arguments, _lines(name, said, look, yaw, size, camera, stand_ins)))
            for name, said, look, yaw, size, make, arguments in found]


def _standing_picture(job: draw.Job, path: str) -> dict:
    return draw.make(job._replace(path=path))


def _drawn(job: tuple) -> dict:
    make, arguments = job
    return make(*arguments)


def _run(argv: list[str]) -> None:
    options = _parsed(argv)
    sources = assets.Sources()
    camera = _camera(sources, options.distance)
    sources.tool_json("contracts/actor_asset.json")
    planned = (_planned if options.command in PLANNERS else _standing)(options, sources, camera)

    names = list(dict.fromkeys(entry["id"] for entry, _, _ in planned))
    folder_name = names[0] if len(names) == 1 else f"{names[0]}+{len(names) - 1}"
    folder = Path(options.out) if options.out else (
        assets.REPO / "artifacts" / "pictures" / f"{argv[0]}-{folder_name}")
    jobs = [(make, (*arguments, str(folder / entry["file"]))) for entry, make, arguments in planned]

    folder.mkdir(parents=True, exist_ok=True)
    workers = min(options.workers or min(8, os.cpu_count() or 1), len(jobs))
    if workers == 1:
        drawn = list(map(_drawn, jobs))
    else:
        with ProcessPoolExecutor(workers) as pool:
            drawn = list(pool.map(_drawn, jobs))

    notes = list(NOTES) + [f"stand-in: {name}" for name in sorted(sources.stand_ins)]
    report = {"command": argv, "inputs": sources.inputs,
              "pictures": [entry | result for (entry, _, _), result in zip(planned, drawn)], "notes": notes}
    beside = folder / f"pictures.json.{os.getpid()}.tmp"
    beside.write_text(json.dumps(report, indent=1, sort_keys=True), encoding="utf-8", newline="\n")
    os.replace(beside, folder / "pictures.json")
    print(f"pictures: {len(jobs)} in {folder}")


def main(argv: list[str]) -> int:
    """Draws what `argv` asks for; 0 done, 1 internal error, 2 wrong use, 3 a missing or broken asset."""
    try:
        _run(argv)
    except Usage as error:
        print(f"pictures: {error}", file=sys.stderr)
        return 2
    except (Missing, kit.ArtError) as error:
        print(f"pictures: {error}", file=sys.stderr)
        return 3
    except Exception:  # anything else is a fault of the tool
        sys.excepthook(*sys.exc_info())
        return 1
    return 0
