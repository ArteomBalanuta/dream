"""artkit.rigid_parts against gen_char_player.py, whose helpers it holds a copy of: the same results for the same
input, every value the same, and no old generator loaded by importing it.

Usage: python check_artkit_rigid.py [--full] [--only PATTERN]
"""
import argparse
import dataclasses
import fnmatch
import importlib
import inspect
import subprocess
import sys
from pathlib import Path

import numpy as np

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import gen_char_player as P  # noqa: E402

R = importlib.import_module("artkit.rigid_parts")

GATE = "quick"
CHILD_SECONDS = 60
# The names other generators and checks take from gen_char_player.py, without the old player itself.
LISTED = ("_oct", "quat_x", "plate", "loft", "_render_arrays", "encode_atlas", "unwrap_axes", "split_parts", "_clip",
          "bake_material", "ALBEDO_LIFT", "ATLAS_SIZE", "UNITS_PER_U", "U_PER_M", "ARM_OFFSET_U", "PELVIS_U")
FULL = False


def same(a, b, where: str) -> None:
    """Equal in type, shape, dtype and every number."""
    if type(a).__name__ != type(b).__name__:
        raise AssertionError(f"{where}: {type(a).__name__} and {type(b).__name__}")
    if isinstance(a, np.ndarray):
        if a.dtype != b.dtype or a.shape != b.shape or not np.array_equal(a, b):
            raise AssertionError(f"{where}: arrays differ ({a.dtype}{a.shape}, {b.dtype}{b.shape})")
        return
    if dataclasses.is_dataclass(a):
        for f in dataclasses.fields(a):
            same(getattr(a, f.name), getattr(b, f.name), f"{where}.{f.name}")
        return
    if isinstance(a, dict):
        same(list(a), list(b), f"{where} keys")
        for key in a:
            same(a[key], b[key], f"{where}[{key!r}]")
        return
    if isinstance(a, (tuple, list)):
        if len(a) != len(b):
            raise AssertionError(f"{where}: {len(a)} and {len(b)} entries")
        for i, (x, y) in enumerate(zip(a, b)):
            same(x, y, f"{where}[{i}]")
        return
    if hasattr(a, "__dict__"):
        same(vars(a), vars(b), where)
        return
    if a != b:
        raise AssertionError(f"{where}: {a!r} and {b!r}")


def outcome(function, args, kwargs):
    try:
        return "result", function(*args, **kwargs)
    except (ValueError, KeyError) as error:
        return "error", (type(error).__name__, str(error))


def compare(name: str, *args, **kwargs):
    ours = getattr(R, name)
    theirs = getattr(P, name)
    expected = outcome(theirs, args, kwargs)
    same(outcome(ours, args, kwargs), expected, f"{name}{args!r:.60}")
    return expected[1]


OUTLINE = [(-1.0, -0.6), (1.0, -0.6), (1.2, 0.4), (0.0, 1.1), (-1.2, 0.4)]
RINGS = [(0.0, 1.0, 0.8, 0.0, 0.0), (1.5, 1.2, 0.9, 0.1, 0.0), (3.0, 0.5, 0.4, 0.0, 0.2)]


def loft_case() -> None:
    compare("loft", RINGS)
    for sides in (6, 8, 13 if FULL else 10):
        compare("loft", RINGS, sides)


def plate_case() -> None:
    compare("plate", OUTLINE, 0.4)
    for options in ({"taper": 0.9}, {"rings": 1}, {"bevel": 0.12}, {"bevel": 0.2, "bevel_drop": 0.45},
                    {"taper": 1.0, "rings": 2, "bevel": 0.1}):
        compare("plate", OUTLINE, 0.3, **options)
    compare("plate", OUTLINE[:2], 0.3)


def disc_case() -> None:
    outline = np.asarray(OUTLINE, dtype=np.float64)
    for rings in (1, 2):
        compare("_disc", outline, outline.mean(axis=0), 0.25, rings)


def oct_case() -> None:
    compare("_oct", 1.4, 0.9)
    compare("_oct", 2.0, 1.1, cut=0.2, front=0.7, taper_x=0.5)


def unwrap_axes_case() -> None:
    compare("unwrap_axes", [P.loft(RINGS), P.plate(OUTLINE, 0.3)])


def split_parts_case() -> None:
    compare("split_parts", [("torso", 1, "cloth.red"), ("head", 2, "ember.eye"), ("head", 3, "bone")])


def render_arrays_case() -> None:
    for mesh in (P.loft(RINGS), P.plate(OUTLINE, 0.3)):
        uv = np.linspace(0.0, 1.0, len(mesh.v) * 2).reshape(-1, 2)
        compare("_render_arrays", mesh, uv)


def quat_x_case() -> None:
    for degrees in (0.0, 1.2, -90.0, 180.0, 401.5):
        compare("quat_x", degrees)


def clip_case() -> None:
    index = {"torso": 1, "root": 0}
    times = [0.0, 0.5, 1.0]
    turns = [P.quat_x(a) for a in (0.0, 5.0, 0.0)]
    compare("_clip", "idle", times, {"torso": turns}, {"root": [[0.0, d, 0.0] for d in (0.0, 0.1, 0.0)]}, index=index)
    compare("_clip", "still", times, index=index)


def bake_material_case() -> None:
    for key in [*P.CUSTOM, *P.MATERIALS, "no.such.material"]:
        compare("bake_material", key)


def encode_atlas_case() -> None:
    size = 64 if FULL else 16
    rgba = (np.arange(size * size * 4).reshape(size, size, 4) * 7 % 256).astype(np.uint8)
    compare("encode_atlas", rgba)
    compare("encode_atlas", rgba // 8, lift=1.5)


FUNCTIONS = {"loft": loft_case, "plate": plate_case, "_disc": disc_case, "_oct": oct_case,
             "unwrap_axes": unwrap_axes_case, "split_parts": split_parts_case, "_render_arrays": render_arrays_case,
             "quat_x": quat_x_case, "_clip": clip_case, "bake_material": bake_material_case,
             "encode_atlas": encode_atlas_case}


def names_case() -> None:
    missing = [name for name in LISTED if not hasattr(R, name)]
    if missing:
        raise AssertionError(f"rigid_parts lacks {', '.join(missing)}")


def values_case() -> None:
    """Every value and every function of the module is compared with the original's."""
    for name, value in vars(R).items():
        if name.startswith("__") or inspect.ismodule(value) or name == "annotations":
            continue
        if inspect.isfunction(value):
            if value.__module__ == R.__name__ and name not in FUNCTIONS:
                raise AssertionError(f"no case compares the function {name}")
            continue
        if not hasattr(P, name):
            raise AssertionError(f"{name} is not in gen_char_player.py")
        same(value, getattr(P, name), name)


def import_case() -> None:
    code = (f"import sys; sys.path.insert(0, {str(TOOLS)!r}); import artkit.rigid_parts as r; r.quat_x(0.0); "
            "print(' '.join(m for m in sys.modules if m.startswith('gen_')))")
    done = subprocess.run([sys.executable, "-I", "-c", code], capture_output=True, text=True, errors="replace",
                          timeout=CHILD_SECONDS)
    if done.returncode or done.stdout.strip():
        raise AssertionError(f"importing it gave exit {done.returncode}, loaded {done.stdout.strip()!r} "
                             f"{done.stderr.strip()[-200:]}")


CASES = {"names": names_case, "values": values_case, "import": import_case,
         **{name.lstrip("_"): case for name, case in FUNCTIONS.items()}}


def main() -> int:
    global FULL
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--full", action="store_true", help="larger inputs")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    args = parser.parse_args()
    FULL = args.full
    names = [n for n in CASES if args.only is None or fnmatch.fnmatchcase(n, args.only)]
    if not names:
        print(f"no case matches {args.only!r}")
        return 2
    problems = 0
    for name in names:
        try:
            CASES[name]()
        except Exception as error:
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {' '.join(str(error).split())}")
    print(f"artkit rigid: {len(names)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
