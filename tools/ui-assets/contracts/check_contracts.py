"""The Python contracts ArtKit, ClipPlayer and ActorLook: names, parameters, types and the forwarding rule.

A contract declares signatures and passes each call on to its implementation when it is called. While the module or the
name is missing, the call raises NotImplementedError with its own name. Every case here puts its own stand-in where the
implementation will be, so the answers stay the same once the real one exists.
"""
import contextlib
import dataclasses
import inspect
import subprocess
import sys
import tempfile
from importlib.util import find_spec
from pathlib import Path
from types import ModuleType

HERE = Path(__file__).resolve().parent
TOOLS = HERE.parent
# Python puts the script's folder first, where `artkit` would find contracts/artkit.py. Replace it, never add to it.
sys.path[0] = str(TOOLS)

errs: list[str] = []


def expect(ok: bool, message: str) -> None:
    if not ok:
        errs.append(message)


# What each contract forwards to: (module, name in the NotImplementedError)
TARGETS = {"artkit": ("artkit", "artkit"), "clip_player": ("clips.play", "clip_player"),
           "actor_look": ("enginelook", "actor_look")}

# Parameters with their kinds and defaults, without annotations.
FUNCTIONS = {
    "artkit": {
        "load_rig": "()",
        "pose": "(rig, turns, *, pelvis=(0, 0, 0), root=(0, 0, 0))",
        "skin": "(rig, mesh, joints)",
        "load_body_form": "()",
        "body_field": "(form, parts=None)",
        "body_weights": "(form, points)",
        "body_mesh": "(form)",
        "cone": "(a, b, ra, rb)",
        "ellipsoid": "(centre, radii)",
        "union": "(fields, blend)",
        "surface_nets": "(field, lo, hi, cell)",
        "gradient": "(field, points, step=0.002)",
        "curve": "(x, y, at)",
        "plate": "(name, material, rows, weights, *, layer, base, clear, nu=20, nv=6, arc=None, keel=None, "
                 "hem0=None, hem1=None, thick=0.012, rim=None, rim_material=None)",
        "limb": "(a, b, rows)",
        "sheet": "(name, material, rows, cols, at, weights, *, layer)",
        "prism": "(name, material, outline, origin, ex, ey, thick, weights, *, bulge=0.0, layer=0)",
        "loft": "(name, material, sections, weights, *, layer=0, caps=True)",
        "tube": "(name, material, path, radii, weights, *, sides=8, layer=0)",
        "spike": "(name, material, base, direction, radius, length, weights, *, sides=3, layer=0)",
        "mirrored": "(charts)",
        "rigid": "(joint)",
        "lame": "(joint, helper, share)",
        "smooth": "(points, reach, blend)",
        "cloth": "(points, chains)",
        "layout": "(charts, size)",
        "build_mesh": "(charts, layout)",
        "unwrap": "(skin, size, *, gutter=4)",
        "occlusion": "(texels, occluders, *, directions=72)",
        "raster": "(positions, faces, view, width, height)",
        "coverage": "(rig, meshes, joints, yaw, pitch=50.0, px_per_unit=160.0)",
        "show_through": "(rig, body, items, joints, openings=(), yaws=range(0, 360, 45))",
        "stretch": "(rig, mesh, joints, percentile=99.0)",
        "piercing": "(rig, under, over, joints)",
        "clearance": "(mesh, field)",
        "open_edges": "(mesh)",
        "item_glb": "(asset, rig, kind)",
        "body_glb": "(asset, rig, regions)",
        "clip_glb": "(clip, rig)",
        "json_bytes": "(value)",
        "read_asset": "(data)",
        "read_clip": "(data)",
        "read_enemy": "(data)",
        "contract": "(name)",
        "table": "(family, name)",
        "shipped": "(path)",
        "design_hash": "(charts, textures)",
        "rng": "(name)",
        "discover": "(root)",
        "build": "(jobs, out_root, workers=None, *, write=True)",
        "fresh": "(family, name)",
    },
    "clip_player": {
        "clip_names": "()",
        "pose_at": "(clip, seconds, *, upper=None, upper_seconds=0.0, main_hand=None, off_hand=None, second_hand=None)",
        "transition": "(first, second, seconds, *, switch_at, main_hand=None, off_hand=None, second_hand=None)",
        "fit_poses": "(group)",
        "enemy_clips": "(model)",
        "enemy_pose_at": "(model, clip, seconds, *, speed=None, hit=None, hit_seconds=0.0)",
        "enemy_transition": "(model, first, second, seconds, *, switch_at, speed=None)",
    },
    "actor_look": {
        "lights": "()",
        "shade": "(surface, view, light, *, tint=NEUTRAL, flash=0.0, rim=(0, 0, 0), sun_visibility=1.0)",
        "ground": "(light, albedo=(0.2, 0.19, 0.15))",
        "material": "(kind)",
        "tint": "(tier)",
        "tinted": "(albedo, trim, tint)",
        "material_report": "(surface, rgb, *, ground, edge)",
    },
}

PAINTER = {
    "__init__": "(self, texels, name)",
    "fill": "(self, material, colour)",
    "shade": "(self, material, along, dark, light)",
    "noise": "(self, material, amount, scale)",
    "wear": "(self, amount)",
    "line": "(self, chart, v, width, colour)",
    "ao": "(self, occ, strength)",
    "trim": "(self, chart_or_material)",
    "put": "(self, where, *, colour=None, roughness=None, metal=None, trim=None, glow=None)",
    "textures": "(self)",
}

# name -> (shape, fields in order, defaults); shape is "frozen" (a frozen dataclass) or "tuple" (a NamedTuple)
TYPES = {
    "artkit": {
        "Rig": ("frozen", "joints parents rest helpers sockets cloth regions height version", {}),
        "Weights": ("frozen", "joints weights", {}),
        "Chart": ("frozen", "name points normals material weights layer wrap", {}),
        "Skin": ("frozen", "positions normals faces weights groups", {}),
        "Ring": ("tuple", "t centre u v r weights", {}),
        "BodyForm": ("frozen", "version rig parts", {}),
        "Mesh": ("frozen", "positions normals uvs faces weights parts", {}),
        "Asset": ("frozen", "name mesh textures second", {"second": None}),
        "ClipData": ("frozen", "name times rotations pelvis meta root", {"root": None}),
        "Output": ("frozen", "path data", {}),
        "EnemyModel": ("frozen", "joints parents rest inverse_bind mesh colour texture clips", {}),
        "Layout": ("tuple", "size rects", {}),
        "Texels": ("tuple", "xy positions normals chart size", {}),
        "Table": ("tuple", "name data", {}),
        "Job": ("tuple", "family name", {}),
        "Report": ("tuple", "written unchanged stale failed", {}),
    },
    "clip_player": {
        "PoseSample": ("tuple", "joints ground main_hand_left", {}),
        "EnemySample": ("tuple", "joints ground", {}),
    },
    "actor_look": {
        "Light": ("tuple", "name exposure ambient_sky ambient_ground ambient_scale floor sun_direction sun_colour "
                           "moon_direction moon_colour points", {}),
        "Tint": ("tuple", "primary accent", {}),
        "Surface": ("tuple", "albedo normal position occlusion roughness metal trim glow", {}),
        "PointLight": ("tuple", "position colour radius", {}),
        "Material": ("tuple", "kind albedo metal roughness roughness_range trim", {}),
    },
}

ALIASES = {"artkit": ("Quat", "Field"), "clip_player": (), "actor_look": ("Vec3", "Array", "NEUTRAL")}
ERRORS = ("RigError", "ShapeError", "FormatError", "OutputError")


def load() -> dict:
    found = {}
    try:
        from contracts import artkit
        found["artkit"] = artkit
    except ImportError as e:
        errs.append(f"contracts/artkit.py: {e}")
    try:
        from contracts import clip_player
        found["clip_player"] = clip_player
    except ImportError as e:
        errs.append(f"contracts/clip_player.py: {e}")
    try:
        from contracts import actor_look
        found["actor_look"] = actor_look
    except ImportError as e:
        errs.append(f"contracts/actor_look.py: {e}")
    return found


def bare(function, module) -> str:
    """The signature without annotations; a default that is the module's NEUTRAL is shown by that name."""
    class Named:
        def __repr__(self):
            return "NEUTRAL"

    neutral = getattr(module, "NEUTRAL", Named)
    signature = inspect.signature(function)
    params = [p.replace(annotation=p.empty, default=Named() if p.default is neutral else p.default)
              for p in signature.parameters.values()]
    return str(signature.replace(parameters=params, return_annotation=signature.empty))


def check_surface(short: str, module) -> None:
    where = f"{short}:"
    own = {n: v for n, v in vars(module).items()
           if not n.startswith("_") and getattr(v, "__module__", None) == module.__name__}
    functions = {n for n, v in own.items() if inspect.isfunction(v)}
    expect(functions == set(FUNCTIONS[short]),
           f"{where} functions missing {sorted(set(FUNCTIONS[short]) - functions)}, "
           f"extra {sorted(functions - set(FUNCTIONS[short]))}")
    for name in sorted(functions & set(FUNCTIONS[short])):
        got = bare(own[name], module)
        expect(got == FUNCTIONS[short][name], f"{where} {name}{got}, expected {name}{FUNCTIONS[short][name]}")
    for name, (shape, fields, defaults) in TYPES[short].items():
        cls = own.get(name)
        if cls is None:
            errs.append(f"{where} type {name} is missing")
            continue
        if shape == "frozen":
            frozen = dataclasses.is_dataclass(cls) and cls.__dataclass_params__.frozen
            expect(frozen, f"{where} {name} is not a frozen dataclass")
            if not frozen:
                continue
            got = [f.name for f in dataclasses.fields(cls)]
            got_defaults = {f.name: f.default for f in dataclasses.fields(cls) if f.default is not dataclasses.MISSING}
        else:
            expect(issubclass(cls, tuple) and hasattr(cls, "_fields"), f"{where} {name} is not a NamedTuple")
            got, got_defaults = list(getattr(cls, "_fields", ())), getattr(cls, "_field_defaults", {})
        expect(got == fields.split(), f"{where} {name} fields {got}")
        expect(got_defaults == defaults, f"{where} {name} defaults {got_defaults}")
    for name in ALIASES[short]:
        expect(hasattr(module, name), f"{where} {name} is missing")


def check_values(found: dict) -> None:
    artkit, look = found.get("artkit"), found.get("actor_look")
    if artkit is not None:
        base = getattr(artkit, "ArtError", None)
        expect(isinstance(base, type) and base.__bases__ == (ValueError,), "artkit: ArtError is not a ValueError")
        for name in ERRORS:
            cls = getattr(artkit, name, None)
            expect(isinstance(cls, type) and cls.__bases__ == (base,), f"artkit: {name} is not an ArtError")
    if look is not None and hasattr(look, "NEUTRAL"):
        expect(look.NEUTRAL == ((1.0, 1.0, 1.0), (1.0, 1.0, 1.0)), f"actor_look: NEUTRAL is {look.NEUTRAL}")


@contextlib.contextmanager
def standing(name: str, module):
    """Puts `module` (None: no such module) where `name` will be, and restores what was there."""
    missing = object()
    before = sys.modules.get(name, missing)
    sys.modules[name] = module
    try:
        yield
    finally:
        if before is missing:
            sys.modules.pop(name, None)
        else:
            sys.modules[name] = before


def raised(call) -> str:
    try:
        call()
    except NotImplementedError as e:
        return str(e)
    except Exception as e:  # noqa: BLE001 - any other outcome is the finding
        return f"{type(e).__name__}: {e}"
    return "returned"


def arguments(function) -> tuple[list, dict]:
    """A distinct object for every parameter, as positional and keyword-only arguments."""
    params = inspect.signature(function).parameters.values()
    return ([object() for p in params if p.kind is not p.KEYWORD_ONLY],
            {p.name: object() for p in params if p.kind is p.KEYWORD_ONLY})


def check_forwarding(short: str, module) -> None:
    target, owner = TARGETS[short]
    for name in FUNCTIONS[short]:
        function = getattr(module, name, None)
        if function is None:
            continue
        args, kwargs = arguments(function)
        want = f"{owner}: {name}"
        for label, stand_in in (("no module", None), ("no name", ModuleType(target))):
            with standing(target, stand_in):
                got = raised(lambda: function(*args, **kwargs))
            expect(got == want, f"{short}.{name} with {label}: {got}, expected NotImplementedError {want!r}")

        seen, answer = [], object()
        stand_in = ModuleType(target)
        setattr(stand_in, name, lambda *a, **k: seen.append((a, k)) or answer)
        signature = inspect.signature(function)
        sent = signature.bind(*args, **kwargs).arguments
        required = [p for p in signature.parameters.values() if p.default is p.empty]
        few = [object() for p in required if p.kind is not p.KEYWORD_ONLY]
        few_named = {p.name: object() for p in required if p.kind is p.KEYWORD_ONLY}
        with standing(target, stand_in):
            for given, given_named, expected in ((args, kwargs, sent), (few, few_named, None)):
                seen.clear()
                try:
                    result = function(*given, **given_named)
                    got = signature.bind(*seen[0][0], **seen[0][1]).arguments
                except Exception as e:  # noqa: BLE001
                    errs.append(f"{short}.{name} does not reach its implementation: {type(e).__name__}: {e}")
                    break
                if expected is None:  # the contract's defaults are what the implementation receives
                    bound = signature.bind(*given, **given_named)
                    bound.apply_defaults()
                    expected = bound.arguments
                expect(result is answer, f"{short}.{name} does not return what the implementation returns")
                expect(set(got) == set(expected) and all(got[k] is expected[k] for k in got),
                       f"{short}.{name} hands on {sorted(got)}, not the arguments and defaults it was given")


def check_painter(artkit) -> None:
    painter = getattr(artkit, "Painter", None)
    if painter is None:
        errs.append("artkit: Painter is missing")
        return
    methods = {n for n, v in vars(painter).items()
               if inspect.isfunction(v) and (n == "__init__" or not n.startswith("_"))}
    expect(methods == set(PAINTER), f"artkit.Painter methods {sorted(methods)}")
    for name in sorted(methods & set(PAINTER)):
        got = bare(getattr(painter, name), artkit)
        expect(got == PAINTER[name], f"artkit.Painter.{name}{got}, expected {PAINTER[name]}")

    texels, label = object(), object()
    for case, stand_in in (("no module", None), ("no name", ModuleType("artkit"))):
        with standing("artkit", stand_in):
            got = raised(lambda: painter(texels, label))
            expect(got == "artkit: Painter", f"artkit.Painter() with {case}: {got}")
            bare_object = object.__new__(painter)
            for name in sorted(set(PAINTER) - {"__init__"}):
                args, kwargs = arguments(getattr(painter, name))
                got = raised(lambda: getattr(painter, name)(bare_object, *args[1:], **kwargs))
                expect(got == f"artkit: Painter.{name}", f"artkit.Painter.{name} with {case}: {got}")

    seen = []

    class Working:
        def __init__(self, *a):
            seen.append(("__init__", a, {}))

    for name in set(PAINTER) - {"__init__"}:
        setattr(Working, name, lambda self, *a, _n=name, **k: seen.append((_n, a, k)) or _n)
    stand_in = ModuleType("artkit")
    stand_in.Painter = Working
    with standing("artkit", stand_in):
        try:
            made = painter(texels, label)
            expect(seen[-1][1] == (texels, label), "artkit.Painter() does not hand on texels and name")
            for name in sorted(set(PAINTER) - {"__init__"}):
                args, kwargs = arguments(getattr(painter, name))
                result = getattr(made, name)(*args[1:], **kwargs)
                _, a, k = seen[-1]
                signature = inspect.signature(getattr(painter, name))
                sent = signature.bind(made, *args[1:], **kwargs).arguments
                got = signature.bind(made, *a, **k).arguments
                expect(result == name and set(got) == set(sent) and all(got[x] is sent[x] for x in got),
                       f"artkit.Painter.{name} does not pass on to the implementation")
        except Exception as e:  # noqa: BLE001
            errs.append(f"artkit.Painter does not reach its implementation: {type(e).__name__}: {e}")


def check_target() -> None:
    try:
        from contracts._forward import target
    except ImportError as e:
        errs.append(f"contracts/_forward.py: {e}")
        return
    stand_in = ModuleType("artkit")
    stand_in.raster = ModuleType("artkit.raster")  # a submodule that shares its name with a function
    stand_in.nothing = None
    with standing("artkit", stand_in):
        got = raised(lambda: target("artkit", "artkit", "raster"))
        expect(got == "artkit: raster", f"a submodule is taken for the function of its name: {got}")
        expect(raised(lambda: target("artkit", "artkit", "nothing")) == "returned", "a name that holds None is lost")


def run(code: str, *paths: Path) -> subprocess.CompletedProcess:
    prelude = f"import sys; sys.path[:0] = {[str(p) for p in paths]!r}\n"
    return subprocess.run([sys.executable, "-B", "-c", prelude + code], capture_output=True, text=True, timeout=30)


def check_import_does_no_work() -> None:
    done = run("from contracts import artkit, clip_player, actor_look\n"
               "print([m for m in ('artkit', 'clips', 'clips.play', 'enginelook') if m in sys.modules])", TOOLS)
    expect(done.returncode == 0 and done.stdout.strip() == "[]",
           f"importing the contracts loads an implementation: {done.stdout.strip()} {done.stderr.strip()[-300:]}")


def check_own_errors_come_through() -> None:
    calls = (("artkit/__init__.py", "artkit", "load_rig()"), ("clips/play.py", "clip_player", "clip_names()"),
             ("enginelook.py", "actor_look", "lights()"))
    broken = (("import no_such_package_here", "ModuleNotFoundError no_such_package_here"),
              ("from sys import no_such_name", "ImportError sys"),
              ("import {own}.no_such_part", "ModuleNotFoundError {own}.no_such_part"))
    for path, short, call in calls:
        own = TARGETS[short][0]
        for line, want in broken:
            if "{own}" in line and not path.endswith("__init__.py"):
                continue
            with tempfile.TemporaryDirectory() as folder:
                file = Path(folder) / path
                file.parent.mkdir(parents=True, exist_ok=True)
                if file.parent != Path(folder):  # a regular package here wins over a real one further down the path
                    (file.parent / "__init__.py").touch()
                file.write_text(line.format(own=own) + "\n", encoding="utf-8")
                done = run(f"from contracts import {short}\n"
                           f"try:\n    {short}.{call}\n"
                           "except ImportError as e:\n    print(type(e).__name__, e.name)\n", Path(folder), TOOLS)
                expect(done.stdout.strip() == want.format(own=own),
                       f"{path} with {line.format(own=own)!r}: {done.stdout.strip()} {done.stderr.strip()[-300:]}")


def probe() -> None:
    """Run as a script from contracts/: says where `artkit` is found, and calls through while there is none."""
    spec = find_spec("artkit")
    if spec is None:
        from contracts import artkit
        print(raised(artkit.load_rig))
    else:
        where = [Path(p).resolve() for p in (spec.submodule_search_locations or [spec.origin])]
        print("package" if where == [TOOLS / "artkit"] else f"artkit is found at {where}")


def check_start_from_contracts() -> None:
    done = subprocess.run([sys.executable, "-B", Path(__file__).name, "--probe"], cwd=HERE, capture_output=True,
                          text=True, timeout=30)
    expect(done.stdout.strip() in ("artkit: load_rig", "package"),
           f"started from contracts/: {done.stdout.strip()} {done.stderr.strip()[-300:]}")


# The command line of the picture tool: what a caller can rely on
PICTURE_WORDS = (
    "pictures item", "pictures set", "pictures clip", "pictures strip clip", "pictures strip transition",
    "pictures compare", "pictures enemy", "pictures strip enemy", "pictures villager", "pictures drop",
    "--wear", "--with", "--clip", "--at", "--phase", "--strike", "--frames", "--speed", "--hit", "--fresh", "--size",
    "--distance", "--yaw", "--look", "--alone", "--allow-missing", "--out", "--workers",
    "pictures.json", "| 0 |", "| 1 |", "| 2 |", "| 3 |",
)


def check_picture_tool() -> None:
    path = HERE / "picture_tool.md"
    if not path.is_file():
        errs.append("contracts/picture_tool.md is missing")
        return
    text = path.read_text(encoding="utf-8")
    for word in PICTURE_WORDS:
        expect(word in text, f"picture_tool.md does not state {word}")


def main() -> None:
    found = load()
    for short, module in found.items():
        check_surface(short, module)
        check_forwarding(short, module)
    check_values(found)
    if "artkit" in found:
        check_painter(found["artkit"])
    check_target()
    check_import_does_no_work()
    check_own_errors_come_through()
    check_start_from_contracts()
    check_picture_tool()
    for e in errs:
        print("FAIL", e)
    total = sum(len(v) for v in FUNCTIONS.values())
    print(f"contracts: {len(errs)} problems, {total} functions")
    sys.exit(1 if errs else 0)


if sys.argv[1:] == ["--probe"]:
    probe()
else:
    main()
