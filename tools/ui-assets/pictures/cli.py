"""The command line of contracts/picture_tool.md: `item` and `clip`; the other commands are not there yet."""
import argparse
import json
import math
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

from contracts import artkit as kit
from pictures import assets, draw
from pictures.errors import Missing, Usage, unknown

COMMANDS = ("item", "clip")
LATER = ("set", "strip", "compare", "enemy", "villager", "drop")
LATER_OPTIONS = ("--wear", "--with", "--allow-missing")
LOOKS = ("neutral", "day", "night", "torch")
YAWS = (45.0, 225.0)
NOTES = ("not in the picture: received shadows, clouds, fog, mist, bloom, MSAA",
         "cloth at rest",
         "a picture may refuse an asset, never approve it")


class _Parser(argparse.ArgumentParser):
    def error(self, message):
        raise Usage(f"{message}\n{self.format_usage().strip()}")


def _parsed(argv: list[str]) -> argparse.Namespace:
    if not argv:
        raise Usage(f"a command is needed: {', '.join(COMMANDS + LATER)}")
    command, rest = argv[0], argv[1:]
    if command in LATER:
        raise Usage(f"{command!r} is not there yet")
    if command not in COMMANDS:
        raise unknown("command", command, COMMANDS + LATER)
    for option in LATER_OPTIONS:
        if any(word == option or word.startswith(f"{option}=") for word in rest):
            raise Usage(f"{option} is not there yet")

    parser = _Parser(prog=f"pictures {command}", allow_abbrev=False)
    if command == "item":
        parser.add_argument("names", nargs="+", metavar="visual-id")
        parser.add_argument("--clip", help="pose; the rest pose without it")
        parser.add_argument("--at", type=float, help="seconds into the clip")
        parser.add_argument("--alone", action="store_true", help="without the body")
    else:
        parser.add_argument("clip")
        moment = parser.add_mutually_exclusive_group(required=True)
        moment.add_argument("--at", type=float, help="seconds into the clip")
        moment.add_argument("--phase", type=float, help="0..1 of the clip")
        moment.add_argument("--strike", action="store_true", help="the moment of the strike")
    parser.add_argument("--size", choices=("real", "enlarged", "both"), default="both")
    parser.add_argument("--distance", type=float, help="of the camera, metres")
    parser.add_argument("--yaw", type=float, nargs="+", default=list(YAWS), help="turns of the figure, degrees")
    parser.add_argument("--look", choices=LOOKS + ("all",), default="all")
    parser.add_argument("--out", help="target folder")
    parser.add_argument("--workers", type=int, help="processes")
    options = parser.parse_args(rest)
    options.command = command

    if command == "item" and options.at is not None and options.clip is None:
        raise Usage("--at needs --clip")
    if options.at is not None and not (math.isfinite(options.at) and options.at >= 0):
        raise Usage(f"--at {options.at}: seconds from 0 on")
    if command == "clip" and options.phase is not None and not 0 <= options.phase <= 1:
        raise Usage(f"--phase {options.phase}: from 0 to 1")
    if not all(map(math.isfinite, options.yaw)):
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


def _figures(options, sources: assets.Sources, rig):
    """(name, moment for the label, meshes) of each figure to draw. Everything is read and checked here."""
    if options.command == "clip":
        seconds, said = _moment(options, sources.clip(options.clip))
        posed = assets.pose(rig, [], options.clip, seconds)
        yield options.clip, f"clip {options.clip} {said}", assets.figure(sources, rig, [], posed, body=True)
        return
    items = [sources.item(name) for name in dict.fromkeys(options.names)]
    seconds, said = 0.0, "rest pose"
    if options.clip is not None:
        sources.clip(options.clip)
        seconds = options.at or 0.0
        said = f"clip {options.clip} at {seconds:.2f} s"
    for item in items:
        posed = assets.pose(rig, [item], options.clip, seconds)
        yield item.name, said, assets.figure(sources, rig, [item], posed, body=not options.alone)


def _run(argv: list[str]) -> None:
    options = _parsed(argv)
    sources = assets.Sources()
    camera = _camera(sources, options.distance)
    sources.tool_json("contracts/human_rig.json")
    sources.tool_json("contracts/actor_asset.json")
    rig = kit.load_rig()
    figures = list(_figures(options, sources, rig))

    names = [name for name, _, _ in figures]
    folder_name = names[0] if len(names) == 1 else f"{names[0]}+{len(names) - 1}"
    folder = Path(options.out) if options.out else (
        assets.REPO / "artifacts" / "pictures" / f"{options.command}-{folder_name}")
    looks = LOOKS if options.look == "all" else (options.look,)
    sizes = ("real", "enlarged") if options.size == "both" else (options.size,)

    jobs, listed = [], []
    for name, said, parts in figures:
        for look in looks:
            for yaw in dict.fromkeys(options.yaw):
                for size in sizes:
                    file = f"{name}.{look}.{yaw:g}.{size}.png"
                    lines = [f"{name}  {said}", f"{look}  yaw {yaw:g}  {camera['distance']:g} m  {size}",
                             "no shadows, clouds, fog, bloom, msaa; cloth at rest"]
                    jobs.append(draw.Job(parts, camera, rig.height, look, yaw, size, lines, str(folder / file)))
                    listed.append({"file": file, "id": name, "moment": said, "look": look, "yaw": yaw, "size": size})

    folder.mkdir(parents=True, exist_ok=True)
    workers = min(options.workers or min(8, os.cpu_count() or 1), len(jobs))
    if workers == 1:
        drawn = list(map(draw.make, jobs))
    else:
        with ProcessPoolExecutor(workers) as pool:
            drawn = list(pool.map(draw.make, jobs))

    report = {"command": argv, "inputs": sources.inputs,
              "pictures": [entry | result for entry, result in zip(listed, drawn)], "notes": list(NOTES)}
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
