"""The enemy forge as a command: the same bytes twice, refused inputs, and the form of its source.

Usage: python check_forge.py [--full] [--only PATTERN]
"""
import argparse
import ast
import fnmatch
import functools
import io
import json
import re
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

GATE = "quick"

ROOT = Path(__file__).resolve().parents[4]
FORGE = ROOT / "tools" / "ui-assets" / "enemies"
MODULES = ("__main__", "cli", "_rig", "_form", "_atlas", "_skins", "hound", "wolf", "skeleton", "clips", "example")
FORBIDDEN = ("dream/animations", "os.environ", "gfx-analysis")
DRIVE = re.compile(r"(?<![A-Za-z])[A-Za-z]:[\\/]")
WIDEST = 120
LONGEST = 10  # seconds; a good call takes a few, so one that is still running never ends


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def forge(*arguments):
    """The command's code and what it wrote to stderr."""
    command = [sys.executable, str(FORGE), *map(str, arguments)]
    try:
        done = subprocess.run(command, capture_output=True, text=True, timeout=LONGEST)
    except subprocess.TimeoutExpired:
        return None, f"still running after {LONGEST} s"
    return done.returncode, done.stderr.strip()


def built_example(folder):
    code, _ = forge("example", "--out", folder)
    files = sorted(Path(folder).rglob("*.glb"))
    expect(code == 0 and files, "the forge made no file")
    return files


def refused(arguments, code, *named):
    """The command ends with `code`, its message names what is wrong, and no model is left behind."""
    with tempfile.TemporaryDirectory() as folder:
        got, message = forge(*arguments, "--out", folder)
        expect(got == code, f"the forge ended with {got}, {code} wanted")
        expect(all(word in message for word in named), f"the forge's message does not name {' and '.join(named)}")
        expect(not list(Path(folder).rglob("*.glb")), "the forge left a model behind")


def case_same_bytes_twice():
    with tempfile.TemporaryDirectory() as first, tempfile.TemporaryDirectory() as second:
        one, two = built_example(first), built_example(second)
        expect([f.name for f in one] == [f.name for f in two], "two builds made different files")
        for a, b in zip(one, two):
            expect(a.read_bytes() == b.read_bytes(), f"{a.name} differs between two builds")


def case_input_not_given():
    refused(["build", "--only", "greywolf"], 2, "--wolf")
    refused(["build", "--only", "hound"], 2, "--hound")


def case_input_unfit():
    with tempfile.TemporaryDirectory() as folder:
        missing = Path(folder) / "nowhere.glb"
        refused(["build", "--only", "hound", "--hound", missing], 3, "nowhere.glb")
        plain = Path(folder) / "text.glb"
        plain.write_text("this is no model", encoding="utf-8")
        refused(["build", "--only", "hound", "--hound", plain], 3, "text.glb")
        example = built_example(Path(folder) / "example")[0]
        refused(["build", "--only", "hound", "--hound", example], 3, "spine1")


@functools.cache
def example_bytes():
    """The example's file, built once for the cases that only start from it."""
    with tempfile.TemporaryDirectory() as folder:
        return built_example(folder)[0].read_bytes()


def parts_of(data):
    """A GLB's table and its binary chunk."""
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length]), data[28 + length:]


def write_glb(path, table, binary):
    """A GLB of this table, given as an object or as the chunk's own bytes, and this binary chunk."""
    text = table if isinstance(table, bytes) else json.dumps(table).encode()
    text += b" " * (-len(text) % 4)
    head = struct.pack("<4sIIII", b"glTF", 2, 28 + len(text) + len(binary), len(text), 0x4E4F534A)
    path.write_bytes(head + text + struct.pack("<II", len(binary), 0x004E4942) + binary)


def dressed(folder, enemy, model, movements):
    """The example's table with the enemy's joints and these movements, each a copy of the example's one."""
    table, binary = parts_of(example_bytes())
    path = folder / "bare.glb"
    write_glb(path, table, binary)
    with tempfile.TemporaryDirectory() as out:
        _, message = forge("build", "--only", model, f"--{enemy}", path, "--out", out)
    expect("no joint " in message, f"the forge does not say which joints the {enemy} needs")
    first = len(table["nodes"])
    table["nodes"] += [dict(name=name) for name in message.split("no joint ")[1].split(", ")]
    table["nodes"][0].setdefault("children", []).extend(range(first, len(table["nodes"])))
    table["animations"] = [dict(table["animations"][0], name=name) for name in movements]
    return table, binary


def case_input_damaged():
    with tempfile.TemporaryDirectory() as temporary:
        folder = Path(temporary)
        (folder / "folder.glb").mkdir()
        refused(["build", "--only", "hound", "--hound", folder / "folder.glb"], 3, "folder.glb")
        table, binary = parts_of(example_bytes())
        table["nodes"][0]["children"].append(len(table["nodes"]))
        write_glb(folder / "child.glb", table, binary)
        refused(["build", "--only", "hound", "--hound", folder / "child.glb"], 3, "child.glb")
        table, binary = dressed(folder, "hound", "hound", ("idle", "walk", "gallop", "attack", "die"))
        write_glb(folder / "cut.glb", table, binary[:4])
        refused(["build", "--only", "hound", "--hound", folder / "cut.glb"], 3, "cut.glb")


def case_input_ring():
    with tempfile.TemporaryDirectory() as temporary:
        folder = Path(temporary)
        table, binary = parts_of(example_bytes())
        one, two = len(table["nodes"]), len(table["nodes"]) + 1
        table["nodes"] += [dict(name="one", children=[two]), dict(name="two", children=[one])]
        write_glb(folder / "loose.glb", table, binary)           # no root leads into this ring
        refused(["build", "--only", "hound", "--hound", folder / "loose.glb"], 3, "loose.glb", "ring")
        table["nodes"][0].setdefault("children", []).append(one)
        write_glb(folder / "below.glb", table, binary)           # the walk from the root would never leave this one
        refused(["build", "--only", "hound", "--hound", folder / "below.glb"], 3, "below.glb", "two parents")


def case_input_nested():
    with tempfile.TemporaryDirectory() as temporary:
        path = Path(temporary) / "nested.glb"
        write_glb(path, b"[" * 200_000 + b"]" * 200_000, b"")
        refused(["build", "--only", "hound", "--hound", path], 3, "nested.glb")


def case_movement_missing():
    with tempfile.TemporaryDirectory() as temporary:
        folder = Path(temporary)
        for enemy, movements in (("hound", ("idle", "gallop", "attack", "die")),
                                 ("skeleton", ("idle", "run", "attack", "hit", "die"))):
            write_glb(folder / f"{enemy}.glb", *dressed(folder, enemy, enemy, movements))
            refused(["build", "--only", enemy, f"--{enemy}", folder / f"{enemy}.glb"], 3, f"{enemy}.glb", "walk")
        write_glb(folder / "wolf.glb", *dressed(folder, "wolf", "greywolf", ("AnimalArmature|Death",)))
        refused(["build", "--only", "greywolf", "--wolf", folder / "wolf.glb"], 3, "wolf.glb", "AnimalArmature")


def case_source_rules():
    for name in MODULES:
        expect((FORGE / f"{name}.py").is_file(), f"the forge has no module {name}")
    expect(not (FORGE / "_family.py").exists(), "the forge has a _family.py, so the art build would run it")
    for path in sorted(FORGE.rglob("*.py")):
        text = path.read_text(encoding="utf-8")
        for number, line in enumerate(text.splitlines(), 1):
            expect(len(line) <= WIDEST, f"{path.name}:{number} is over {WIDEST} columns")
            expect(not DRIVE.search(line), f"{path.name}:{number} names a drive path")
            for word in FORBIDDEN:
                expect(word not in line, f"{path.name}:{number} names {word}")
        starts = [node.lineno for node in ast.walk(ast.parse(text)) if isinstance(node, ast.stmt)]
        doubled = sorted(line for line in set(starts) if starts.count(line) > 1)
        expect(not doubled, f"{path.name}: two statements in line {doubled[:5]}")


CASES = {n[5:].replace("_", "-"): f for n, f in list(globals().items()) if n.startswith("case_")}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="the same cases; there is no longer form")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    args = parser.parse_args(argv)
    chosen = {n: f for n, f in CASES.items() if args.only is None or fnmatch.fnmatch(n, args.only)}
    if not chosen:
        print(f"no case matches {args.only!r}; cases: {', '.join(CASES)}")
        return 2
    problems = 0
    for name, case in chosen.items():
        try:
            case()
        except Exception as error:
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {' '.join(str(error).split())[:400]}")
    print(f"forge: {problems} problems in {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
