"""`list`, `example` and `build`. Only this module touches files.

Codes: 0 done, 1 internal error, 2 wrong use (an input not given), 3 an input missing on disk or unfit. A job whose
input is missing or unfit writes nothing.
"""
import argparse
import json
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

from artkit.store import read_file
from contracts.artkit import ArtError
from enemies import clips, example, hound, skeleton, wolf
from enemies._rig import Glb, Joints

INPUTS = ("hound", "skeleton", "wolf")
WOLVES = {name: kind for kind, name in wolf.NAMES.items()}
MODELS = ("hound", "hound-looks", "skeleton", "skeleton-looks", *wolf.NAMES.values())
# the movements the game plays; the wolves' models hold none, only their deaths are made from the file's
NEEDED_CLIPS = dict(hound=("idle", "walk", "gallop", "attack", "die"), skeleton=skeleton.SIX, wolf=(clips.DEATH,))
OWN_DEATHS = dict(grey=("clips/greywolf-death.glb", clips.greywolf_death),
                  dire=("clips/direwolf-death.glb", clips.direwolf_death),
                  ash=("clips/prowler-death.glb", clips.prowler_death))


class Usage(Exception):
    """The command was used wrongly."""


class _Parser(argparse.ArgumentParser):
    def error(self, message):
        raise Usage(message)


def input_of(model):
    """Which clip file a model is made from."""
    return "wolf" if model in WOLVES else model.split("-")[0]


def _rig(name, glb):
    if name == "hound":
        return Joints(glb, hound.AUTHORED, hound.HEIGHT, needs=hound.JOINTS)
    if name == "skeleton":
        return Joints(glb, skeleton.AUTHORED, skeleton.HEIGHT, needs=skeleton.JOINTS)
    return Joints(glb, wolf.AUTHORED, wolf.HEIGHT, leave_out=wolf.LEAVE_OUT, needs=wolf.JOINTS)


def make(model, data):
    """One model and its clips: {path below the output folder: bytes}. `data` is the clip file's."""
    source = Glb(data)
    rig = _rig(input_of(model), source)
    if model in WOLVES:
        kind = WOLVES[model]
        made = wolf.build(rig, kind)
        path, death = OWN_DEATHS[kind]
        return {f"{model}.glb": made, path: death(source, made)}
    looks = model.endswith("-looks")
    if input_of(model) == "hound":
        own = {"die": clips.hound_die(source), "gallop": clips.hound_gallop(source)}
        module = hound
    else:
        own = {"die": clips.skeleton_die(source)}
        module = skeleton
    files = {f"{model}.glb": module.build(rig, {name: Glb(raw) for name, raw in own.items()}, looks)}
    if not looks:
        files.update({f"clips/{input_of(model)}-{name}.glb": raw for name, raw in own.items()})
    return files


def _checked(name, path):
    """The bytes of a clip file that has the joints and clips its enemy asks for, every clip of it readable."""
    try:
        data = read_file(path)
        if data is None:
            raise ArtError("no such file")
        glb = Glb(data)
        _rig(name, glb)
        held = [animation["name"] for animation in glb.doc.get("animations", ())]
        for clip in (*NEEDED_CLIPS[name], *held):      # the model takes over every clip the file holds
            clips.tracks(glb, clip)
        if name == "wolf":
            clips.check_death(glb)
    except (ArtError, OSError, ValueError, KeyError, IndexError, TypeError, RecursionError) as error:
        raise ArtError(f"--{name} {path}: {error}") from error
    return data


def _write(folder, files):
    for relative, data in files.items():
        target = folder / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        beside = target.with_name(target.name + ".new")
        beside.write_bytes(data)
        os.replace(beside, target)
        print(f"{relative}: {len(data):,} bytes")


def _build(options):
    wanted = [model for model in MODELS if not options.only or model in options.only]
    needed = [name for name in INPUTS if any(input_of(model) == name for model in wanted)]
    missing = [f"--{name}" for name in needed if getattr(options, name) is None]
    if missing:
        raise Usage(f"clip file not given: {', '.join(missing)}")
    data = {name: _checked(name, getattr(options, name)) for name in needed}
    workers = options.workers or min(len(wanted), os.cpu_count() or 1)
    if workers < 2:
        for model in wanted:
            _write(options.out, make(model, data[input_of(model)]))
        return
    with ProcessPoolExecutor(workers) as pool:
        jobs = [pool.submit(make, model, data[input_of(model)]) for model in wanted]
        for job in jobs:
            _write(options.out, job.result())


def _listing():
    """All that the checks know of the forge."""

    def model(name, file, source, scale, rest_height, movements, idle, looks):
        return dict(name=name, file=file, input=source, scale=scale, rest_height=rest_height, movements=movements,
                    idle=idle, looks={look: list(parts) for look, parts in looks.items()})

    plain = dict(plain=("body",))
    models = [model("example", "example.glb", None, 1.0, None, [], "idle", example.LOOKS)]
    for module, name in ((hound, "hound"), (skeleton, "skeleton")):
        scale = module.HEIGHT / module.AUTHORED
        for file, looks in ((name, plain), (f"{name}-looks", module.LOOKS)):
            models.append(model(file, f"{file}.glb", name, scale, module.AUTHORED, [], "idle", looks))
    for kind, name in wolf.NAMES.items():
        scale = wolf.HEIGHT / wolf.AUTHORED if kind == "grey" else clips.DIRE_SCALE
        models.append(model(name, f"{name}.glb", "wolf", scale, None, ["input", OWN_DEATHS[kind][0]], "Idle", plain))
    return dict(models=models)


def _parsed(argv):
    parser = _Parser(prog="enemies", allow_abbrev=False)
    commands = parser.add_subparsers(dest="command", required=True, parser_class=_Parser)
    commands.add_parser("list", help="the models as JSON", allow_abbrev=False)
    for command in ("example", "build"):
        sub = commands.add_parser(command, allow_abbrev=False)
        sub.add_argument("--out", type=Path, required=True, help="target folder")
        if command == "build":
            for name in INPUTS:
                sub.add_argument(f"--{name}", type=Path, metavar="FILE", help=f"the {name}'s clip file")
            sub.add_argument("--only", nargs="+", choices=MODELS, metavar="NAME", help="models to make")
            sub.add_argument("--workers", type=int, help="processes")
    options = parser.parse_args(argv)
    if options.command == "build" and options.workers is not None and options.workers < 1:
        raise Usage("--workers: at least 1")
    return options


def main(argv):
    """Runs one command and returns its exit code."""
    try:
        options = _parsed(argv)
        if options.command == "list":
            print(json.dumps(_listing(), indent=1))
        elif options.command == "example":
            _write(options.out, {"example.glb": example.build()})
        else:
            _build(options)
    except Usage as error:
        print(f"enemies: {error}", file=sys.stderr)
        return 2
    except ArtError as error:
        print(f"enemies: {' '.join(str(error).split())}", file=sys.stderr)
        return 3
    except Exception as error:
        print(f"enemies: internal error: {type(error).__name__}: {error}", file=sys.stderr)
        return 1
    return 0
