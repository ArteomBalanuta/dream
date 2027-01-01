"""Proves ArtKit from end to end: every call goes through contracts.artkit and reaches the real library.

The units of the package have their own checks beside this one; here they work together.
Usage: python check_artkit.py [--full] [--only PATTERN]
"""
import argparse
import contextlib
import dataclasses
import fnmatch
import importlib
import inspect
import io
import os
import subprocess
import sys
import tempfile
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
for folder in (str(HERE), str(TOOLS)):
    if folder not in sys.path:
        sys.path.insert(0, folder)

import numpy as np

from contracts import artkit as kit
from contracts.artkit import Asset, ClipData, Job, Output, ShapeError, Skin

GATE = "quick"
PAINTING = ("fill", "shade", "noise", "wear", "line", "ao", "trim", "put", "textures")
CASES = {}


def case(function):
    CASES[function.__name__.replace("_", "-")] = function
    return function


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def near(a, b, within, what):
    a, b = np.asarray(a, float), np.asarray(b, float)
    expect(a.shape == b.shape, f"{what}: {a.shape} != {b.shape}")
    expect(np.abs(a - b).max(initial=0) <= within, f"{what}: differ by {np.abs(a - b).max(initial=0):.2g}")


# the small art: from the forms to the parts of a file ----------------------------------------------

def plate_charts():
    """A plate on the left upper arm and its mirror image."""
    rows = kit.limb((.22, 2.0, 0), (.36, 1.56, -.03), [(0, .12, .12), (.5, .13, .13), (1, .1, .1)])
    base = kit.cone((.2, 2.0, 0), (.36, 1.56, -.03), .09, .06)
    charts = kit.plate("guard-l", "steel", rows, kit.lame("upperarm-l", "shoulder-half-l", .5), layer=1, base=base,
                       clear=.02, nu=12, nv=4)
    return charts + kit.mirrored(charts)


def blade_charts():
    hand = kit.rigid("hand-r")
    blade = kit.prism("blade", "steel", [(-.04, 0), (.04, 0), (.03, .6), (0, .7), (-.03, .6)], (0, 0, 0), (1, 0, 0),
                      (0, 1, 0), .02, hand, bulge=.008)
    square = np.array([(.02, 0, .02), (.02, 0, -.02), (-.02, 0, -.02), (-.02, 0, .02)])
    haft = kit.loft("haft", "wood", [square - (0, .2, 0), square], hand)
    guard = kit.tube("cross", "gold", [(-.1, 0, 0), (.1, 0, 0)], [.02, .02], hand, sides=6)
    point = kit.spike("pommel", "iron", (0, -.2, 0), (0, -1, 0), .03, .06, hand)
    return blade + haft + guard + point


def painted(charts, size, name, occluders=()):
    mesh, texels = kit.build_mesh(charts, kit.layout(charts, size))
    painter = kit.Painter(texels, name)
    for material in sorted({chart.material for chart in charts}):
        painter.fill(material, (.2, .18, .16))
    painter.ao(kit.occlusion(texels, [mesh, *occluders], directions=16), .5)
    return mesh, painter.textures()


def worn_item(name="guard"):
    charts = plate_charts()
    mesh, textures = painted(charts, 128, name)
    return Asset(name, mesh, textures)


def held_item(name="blade"):
    mesh, textures = painted(blade_charts(), 128, name)
    return Asset(name, dataclasses.replace(mesh, weights=None), textures)


def small_body(name="small-body"):
    """A free mesh on the body form's weights, unwrapped and painted, with its two regions."""
    shape = kit.union([kit.cone((0, 1.35, 0), (0, 1.9, 0), .17, .2), kit.ellipsoid((0, 2.2, 0), (.13, .16, .13))], .05)
    points, faces = kit.surface_nets(shape, (-.3, 1.1, -.3), (.3, 2.45, .3), .04)
    high = points[faces][:, :, 1].mean(1) > 2.0
    groups = (("chest", np.flatnonzero(~high)), ("face", np.flatnonzero(high)))
    form = kit.load_body_form()
    skin = Skin(points, kit.gradient(shape, points), faces, kit.body_weights(form, points), groups)
    mesh, texels = kit.unwrap(skin, 256)
    painter = kit.Painter(texels, name)
    painter.put(np.ones(len(texels.xy), bool), colour=(.3, .2, .15), roughness=.6, metal=0)
    asset = Asset(name, mesh, painter.textures())
    regions = {part: np.arange(first, end) for part, first, end in mesh.parts}
    return asset, regions


def clips():
    """An idle clip, and a skill in which `pelvis` and `root` move differently."""
    times = np.arange(9) / 16
    swing = np.sin(times / times[-1] * np.pi)

    def turn(degrees):
        half = np.radians(degrees) * swing / 2
        return np.stack([np.sin(half), 0 * half, 0 * half, np.cos(half)], 1)

    pelvis = np.stack([0 * swing, -.05 * swing, 0 * swing], 1)
    idle = ClipData("idle-test", times, {"spine1": turn(10), "upperarm-l": turn(-30)}, pelvis,
                    {"version": 1, "kind": "once", "layer": "body"})
    leap = ClipData("leap-test", times, {"spine1": turn(10)}, pelvis,
                    {"version": 1, "kind": "once", "layer": "body", "marks": [.25]},
                    np.stack([0 * swing, .8 * swing, .3 * swing], 1))
    return idle, leap


def same_mesh(a, b, what):
    near(a.positions, b.positions, 1e-5, f"{what} positions")
    near(a.normals, b.normals, 1e-6, f"{what} normals")
    near(a.uvs, b.uvs, 1e-6, f"{what} uvs")
    expect(np.array_equal(a.faces, b.faces), f"{what}: other faces")
    expect((a.weights is None) == (b.weights is None), f"{what}: weights on one side only")
    if a.weights is not None:
        def dense(weights):
            out = np.zeros((len(weights.joints), 64))
            np.add.at(out, (np.arange(len(out))[:, None], weights.joints), weights.weights)
            return out
        near(dense(a.weights), dense(b.weights), 2 / 65535, f"{what} weights")


def same_textures(written, read, what, trim_cleared=False):
    expect(set(written) == set(read), f"{what}: textures {sorted(written)} != {sorted(read)}")
    for role, pixels in written.items():
        if role == "surface" and trim_cleared:
            pixels = pixels.copy()
            pixels[:, :, 3] = 0
        expect(np.array_equal(pixels, read[role]), f"{what}: other {role} texture")


# every function -------------------------------------------------------------------------------------

@case
def every_function():
    called = set()

    def call(name, *args, **more):
        called.add(name)
        return getattr(kit, name)(*args, **more)

    rig = call("load_rig")
    joints = call("pose", rig, {"forearm-l": (np.sin(-np.pi / 4), 0, 0, np.cos(np.pi / 4))})
    form = call("load_body_form")
    body = call("body_mesh", form)
    call("skin", rig, body, joints)
    call("body_field", form)(np.zeros((1, 3)))
    weights = call("body_weights", form, np.array([(0, 1.6, .2)]))
    expect(len(weights.joints) == 1, "one weight row for one point")

    shape = call("union", [call("cone", (0, 0, 0), (0, .4, 0), .1, .08),
                           call("ellipsoid", (0, .5, 0), (.12, .1, .12))], .03)
    points, faces = call("surface_nets", shape, (-.2, -.2, -.2), (.2, .7, .2), .04)
    call("gradient", shape, points)

    call("curve", (0, 1), (0, 1), np.array([.5]))
    hand = call("rigid", "hand-r")
    rows = call("limb", (0, 0, 0), (0, .5, 0), [(0, .1, .1), (1, .08, .08)])
    plate = call("plate", "cuff-l", "steel", rows, call("lame", "forearm-l", "elbow-half-l", .5), layer=0, base=None,
                 clear=0)
    call("mirrored", plate)
    flag = call("sheet", "flag", "cloth", 4, 3,
                lambda u, v: np.stack([u * .3, -v * .5, 0 * u], -1), hand, layer=0)
    call("prism", "tag", "iron", [(0, 0), (.1, 0), (0, .1)], (0, 0, 0), (1, 0, 0), (0, 1, 0), .02, hand)
    square = np.array([(.02, 0, .02), (.02, 0, -.02), (-.02, 0, -.02), (-.02, 0, .02)])
    call("loft", "rod", "wood", [square, square + (0, .3, 0)], hand)
    call("tube", "ring", "gold", [(0, 0, 0), (0, .2, 0)], [.03, .02], hand)
    call("spike", "thorn", "bone", (0, 0, 0), (0, 1, 0), .03, .1, hand)

    call("smooth", points, {"spine1": call("cone", (0, 0, 0), (0, .2, 0), .05, .05),
                            "spine2": call("cone", (0, .2, 0), (0, .5, 0), .05, .05)}, .05)
    chain = kit.contract("human_rig")["chains"][0]["joints"]
    call("cloth", flag[0].points.reshape(-1, 3), [chain])

    charts = blade_charts()
    mesh, texels = call("build_mesh", charts, call("layout", charts, 128))
    group = (("all", np.arange(len(faces))),)
    call("unwrap", Skin(points, kit.gradient(shape, points), faces, kit.body_weights(form, points), group), 256)
    occlusion = call("occlusion", texels, [mesh], directions=8)
    view = np.array([(64, 0, 0, 32), (0, -64, 0, 48), (0, 0, -64, 0), (0, 0, 0, 1)], float)
    triangles = call("raster", mesh.positions, mesh.faces, view, 64, 64)[0]
    expect((triangles >= 0).any(), "raster drew nothing")

    painter = kit.Painter(texels, "every")
    everywhere = np.ones(len(texels.xy), bool)
    used = {
        "fill": lambda: painter.fill("steel", (.3, .3, .33)),
        "shade": lambda: painter.shade("wood", (0, 1, 0), (.1, .06, .03), (.25, .16, .08)),
        "noise": lambda: painter.noise("steel", .1, 20),
        "wear": lambda: painter.wear(.2),
        "line": lambda: painter.line("blade", .5, .05, (.1, .1, .1)),
        "ao": lambda: painter.ao(occlusion, .5),
        "trim": lambda: painter.trim("wood"),
        "put": lambda: painter.put(everywhere, roughness=.5),
        "textures": lambda: painter.textures(),
    }
    expect(set(used) == set(PAINTING), "a Painter method without a call")
    for paint in used.values():
        paint()
    try:
        painter.trim("gold")
    except ShapeError:
        pass
    else:
        raise AssertionError("trim on gold was taken")

    textures = painter.textures()
    asset = held_item()
    data = call("item_glb", asset, rig, "held")
    call("read_asset", data)
    body_asset, regions = small_body()
    call("body_glb", body_asset, rig, regions)
    call("read_clip", call("clip_glb", clips()[0], rig))
    for enemy in kit.contract("clip_format")["enemies"].values():
        data = call("shipped", "animations/" + enemy["file"])
        inside = {a["name"] for a in importlib.import_module("artkit.glb").parse(data).doc["animations"]}
        expect(set(call("read_enemy", data).clips) == inside, f"{enemy['file']}: other clips than in the file")

    call("json_bytes", {"a": .5})
    call("contract", "actor_asset")
    call("design_hash", charts, textures)
    call("rng", "every").random()
    store = importlib.import_module("artkit.store")
    with tempfile.TemporaryDirectory() as folder:
        # no family ships a table yet, so one is made
        (Path(folder) / "figure").mkdir()
        (Path(folder) / "figure" / "_made.json").write_bytes(b'{"a":1}\n')
        real, store._TOOLS = store._TOOLS, Path(folder)
        try:
            expect(call("table", "figure", "made") == {"a": 1}, "the made table")
        finally:
            store._TOOLS = real
    with made_families() as root:
        jobs = call("discover", root)
        expect(len(jobs) == sum(map(len, ASSETS.values())), f"discovered {jobs}")
        expect(call("fresh", "clips", "idle-test")[0].path == "animations/clips/human/idle-test.glb", "fresh")
        report = call("build", [Job("clips", "idle-test")], root / "out", 1)
        expect(not report.failed and len(report.written) == 1, f"built {report}")

    rest = rig.rest
    seen = call("coverage", rig, [body], rest, 45)
    expect(seen.ndim == 2 and (seen == 0).any() and (seen == -1).any(), "coverage of the body")
    expect(call("show_through", rig, body, [body], rest, yaws=(0,)) == 0, "show_through at rest")
    expect(call("stretch", rig, body, rest) < 1e-9, "stretch at rest")
    expect(call("piercing", rig, body, body, rest) == 0, "a mesh pierces itself")
    gap = call("clearance", body, call("body_field", form))
    expect(gap.shape == (len(body.positions),), "clearance: one distance a point")
    expect(call("open_edges", mesh) == 0, "the closed solids of the blade have open edges")
    every = {name for name, value in vars(kit).items()
             if inspect.isfunction(value) and value.__module__ == kit.__name__ and not name.startswith("_")}
    expect(every == called, f"not called: {sorted(every - called)}; not in the contract: {sorted(called - every)}")


# from the forms to the bytes and back ---------------------------------------------------------------

@case
def worn_and_held_item_and_drop():
    rig = kit.load_rig()
    worn, held = worn_item(), held_item()
    for kind, asset in (("worn", worn), ("held", held)):
        read = kit.read_asset(kit.item_glb(asset, rig, kind))
        expect(read.name == asset.name and read.second is None, f"{kind}: {read.name}")
        same_mesh(asset.mesh, read.mesh, kind)
        same_textures(asset.textures, read.textures, kind)
    read = kit.read_asset(kit.item_glb(held, rig, "drop"))
    same_mesh(held.mesh, read.mesh, "drop")
    same_textures(held.textures, read.textures, "drop", trim_cleared=True)
    expect(held.textures["surface"][:, :, 3].any(), "the drop's case needs painted trim")


@case
def body_and_clips():
    rig = kit.load_rig()
    asset, regions = small_body()
    read = kit.read_asset(kit.body_glb(asset, rig, regions))
    expect([part[0] for part in read.mesh.parts] == ["face", "chest"], f"regions {read.mesh.parts}")
    for name, first, end in read.mesh.parts:
        # the file holds vertices region by region, so faces are compared by their corners
        expect(end - first == len(regions[name]), f"{name}: {end - first} faces")
        near(read.mesh.positions[read.mesh.faces[first:end]], asset.mesh.positions[asset.mesh.faces[regions[name]]],
             1e-5, f"{name} corners")
        near(read.mesh.uvs[read.mesh.faces[first:end]], asset.mesh.uvs[asset.mesh.faces[regions[name]]], 1e-6,
             f"{name} uvs")
    same_textures(asset.textures, read.textures, "body", trim_cleared=True)
    for clip in clips():
        read = kit.read_clip(kit.clip_glb(clip, rig))
        expect(read.name == clip.name and read.meta == clip.meta, f"{clip.name}: {read.name} {read.meta}")
        near(read.times, clip.times, 1e-6, f"{clip.name} times")
        expect(set(read.rotations) == set(clip.rotations), f"{clip.name}: tracks {sorted(read.rotations)}")
        for joint, turns in clip.rotations.items():
            near(read.rotations[joint], turns, 1e-6, f"{clip.name} {joint}")
        near(read.pelvis, clip.pelvis, 2e-5, f"{clip.name} pelvis")
        expect((read.root is None) == (clip.root is None), f"{clip.name}: root")
        if clip.root is not None:
            near(read.root, clip.root, 2e-5, f"{clip.name} root")


# a mesh of body size --------------------------------------------------------------------------------

BONES = (("pelvis", "spine1", .17, .16), ("spine1", "spine2", .16, .2), ("spine2", "neck", .2, .09),
         ("neck", "head", .08, .08))
LIMBS = (("spine2", "upperarm", .1, .1), ("upperarm", "forearm", .09, .065), ("forearm", "hand", .065, .045),
         ("hand", "fingers", .05, .045), ("pelvis", "thigh", .13, .12), ("thigh", "shin", .12, .075),
         ("shin", "foot", .08, .055), ("foot", "toe", .065, .05))


def rig_body(rig):
    at = {name: rig.rest[i][:3, 3] for i, name in enumerate(rig.joints)}
    shapes = [kit.cone(at[a], at[b], ra, rb) for a, b, ra, rb in BONES]
    shapes.append(kit.ellipsoid(at["head"] + (0, .14, 0), (.15, .18, .15)))
    for side in ("-l", "-r"):
        shapes += [kit.cone(at[a if a in at else a + side], at[b + side], ra, rb) for a, b, ra, rb in LIMBS]
    return kit.union(shapes, .03)


@case
def body_size_unwrap():
    rig = kit.load_rig()
    shape = rig_body(rig)
    points, faces = kit.surface_nets(shape, (-.65, -.1, -.35), (.65, 2.75, .4), .0238)
    expect(15000 <= len(faces) <= 18000, f"made mesh: {len(faces)} faces")
    # 26 spread places, each region the faces nearest one of them
    middle = points[faces].mean(1)
    seeds = [0]
    away = np.linalg.norm(middle - middle[0], axis=1)
    for _ in range(len(rig.regions) - 1):
        seeds.append(int(away.argmax()))
        away = np.minimum(away, np.linalg.norm(middle - middle[seeds[-1]], axis=1))
    nearest = np.stack([np.linalg.norm(middle - middle[s], axis=1) for s in seeds], 1).argmin(1)
    groups = tuple((name, np.flatnonzero(nearest == i)) for i, name in enumerate(rig.regions))
    expect(len(groups) == 26 and min(len(g) for _, g in groups) > 0, "26 regions, none empty")
    weights = kit.body_weights(kit.load_body_form(), points)
    skin = Skin(points, kit.gradient(shape, points), faces, weights, groups)
    mesh, texels = kit.unwrap(skin, 512, gutter=4)
    # the flatten check counts texels, stretch, borders and gutter on its own
    importlib.import_module("check_artkit_flatten").verify(skin, 512, mesh, texels)


# the same everywhere --------------------------------------------------------------------------------

def design():
    asset = held_item()
    return f"{kit.design_hash(blade_charts(), asset.textures)} {kit.rng('same').integers(0, 2**62)}"


def child(code, **env):
    path = f"import sys; sys.path[:0] = [{str(HERE)!r}, {str(TOOLS)!r}]\n"
    done = subprocess.run([sys.executable, "-c", path + code], capture_output=True, text=True,
                          env={**os.environ, **env})
    expect(done.returncode == 0, f"child ended with {done.returncode}: {done.stderr.strip()[-600:]}")
    return done.stdout.strip()


@case
def design_hash_and_rng_in_two_processes():
    code = "import check_artkit; print(check_artkit.design())"
    one, other = child(code, PYTHONHASHSEED="1"), child(code, PYTHONHASHSEED="2")
    expect(one == other == design(), f"{one} != {other}")
    expect(kit.rng("same").integers(0, 2**62) != kit.rng("other").integers(0, 2**62), "rng ignores the name")


@case
def committed_body_form_table():
    build_all = importlib.import_module("build_all")
    locked = TOOLS / "contracts" / "body_form.json"
    before = (locked.read_bytes(), locked.stat().st_mtime_ns)
    with contextlib.redirect_stdout(io.StringIO()) as said:
        # --check first: a stale table is reported here without being written
        expect(build_all.main(["--check", "--tables", "body_form"]) == 0, f"--check: {said.getvalue()}")
        expect(build_all.main(["--tables", "body_form"]) == 0, f"--tables: {said.getvalue()}")
    expect((locked.read_bytes(), locked.stat().st_mtime_ns) == before, "the locked file was touched")


# the build ------------------------------------------------------------------------------------------

FAMILIES = ("equipment", "clips", "figure")
# family -> asset -> the function of this file that gives its outputs
ASSETS = {"equipment": {"guard": "build_worn", "blade": "build_held"},
          "clips": {"idle-test": "build_clip"},
          "figure": {"small-body": "build_body"}}
FAMILY = '''import check_artkit

ASSETS = {assets!r}


def assets():
    return list(ASSETS)


def build(name):
    return getattr(check_artkit, ASSETS[name])(name)
'''


def build_worn(name):
    data = kit.item_glb(worn_item(name), kit.load_rig(), "worn")
    return [Output(f"animations/equipment/{name}.glb", data),
            Output(f"animations/equipment/{name}.json", kit.json_bytes({"name": name, "kind": "worn"}))]


def build_held(name):
    asset = held_item(name)
    return [Output(f"animations/equipment/{name}.glb", kit.item_glb(asset, kit.load_rig(), "held")),
            Output(f"animations/equipment/{name}.drop.glb", kit.item_glb(asset, kit.load_rig(), "drop"))]


def build_clip(name):
    return [Output(f"animations/clips/human/{name}.glb", kit.clip_glb(clips()[0], kit.load_rig()))]


def build_body(name):
    asset, regions = small_body(name)
    return [Output(f"animations/players/{name}.glb", kit.body_glb(asset, kit.load_rig(), regions))]


def forget_families():
    for name in [m for m in sys.modules if m.split(".")[0] in FAMILIES]:
        del sys.modules[name]
    importlib.invalidate_caches()


@contextlib.contextmanager
def made_families():
    """A temporary folder, first on sys.path, that holds three families which use the library."""
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder).resolve()
        for family, assets in ASSETS.items():
            (root / family).mkdir()
            (root / family / "_family.py").write_text(FAMILY.format(assets=assets), encoding="utf-8")
        forget_families()
        sys.path.insert(0, str(root))
        try:
            yield root
        finally:
            sys.path.remove(str(root))
            forget_families()


@case
def same_bytes_with_1_4_and_16_processes():
    with made_families() as root:
        jobs = kit.discover(root)
        built = []
        for workers, order in ((1, jobs), (4, jobs[::-1]), (16, jobs)):
            out = root / f"out-{workers}"
            report = kit.build(order, out, workers)
            expect(not report.failed, f"{workers} processes: {dict(report.failed)}")
            built.append({p.relative_to(out).as_posix(): p.read_bytes() for p in out.rglob("*") if p.is_file()})
        expect(len(built[0]) == 6, f"files {sorted(built[0])}")
        for other in built[1:]:
            expect(other.keys() == built[0].keys(), f"files {sorted(other)}")
            differ = [path for path in other if other[path] != built[0][path]]
            expect(not differ, f"other bytes: {differ}")


@case
def imports_leave_the_old_generators_out():
    code = ("from contracts import artkit as kit\nkit.load_rig()\nimport artkit\n"
            "print(sorted(m for m in sys.modules if m.startswith('gen_') or m == 'artkit.rigid_parts'))")
    loaded = child(code)
    expect(loaded == "[]", f"loaded {loaded}")


# run ------------------------------------------------------------------------------------------------

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true", help="the same cases: none is left out without it")
    parser.add_argument("--only", metavar="PATTERN")
    options = parser.parse_args()
    names = [name for name in CASES if options.only is None or fnmatch.fnmatch(name, options.only)]
    if not names:
        print(f"no case matches {options.only}")
        return 2
    problems = 0
    for name in names:
        try:
            CASES[name]()
        except Exception as error:
            problems += 1
            print(f"{name}: {type(error).__name__}: {' '.join(str(error).split())}")
    print(f"artkit: {problems} problems in {len(names)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
