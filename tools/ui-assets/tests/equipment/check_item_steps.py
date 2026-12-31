"""Proves the steps every item module shares on a made-up held and a made-up worn module held in memory: the three
files, the measured fields of the manifest, the order of paint and occlusion, the drop, and that two builds agree.
Usage: python check_item_steps.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import json
import shutil
import subprocess
import sys
import tempfile
import types
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import numpy as np

from contracts import actor_look
from contracts import artkit as kit

GATE = "quick"

# The tint of ActorLook, for a tree that does not have it yet; the same text runs in the child process.
FAKE_LOOK = '''
import numpy as np
import enginelook
from contracts import actor_look
from contracts import artkit as kit

if not hasattr(enginelook, "tint"):
    def tint(tier):
        if tier is None:
            return actor_look.NEUTRAL
        row = kit.contract("actor_asset")["tints"][tier]
        return actor_look.Tint(tuple(row["primary"]), tuple(row["accent"]))
    enginelook.tint = tint
if not hasattr(enginelook, "tinted"):
    def tinted(albedo, trim, tint):
        trim = np.asarray(trim)[:, None]
        factor = np.asarray(tint.primary) * (1 - trim) + np.asarray(tint.accent) * trim
        return np.minimum(np.asarray(albedo) * factor, kit.contract("actor_asset")["albedoCeiling"])
    enginelook.tinted = tinted
'''

HELD = '''
from dataclasses import replace

import numpy as np

from contracts import artkit as kit
from equipment import _item

FACTS = {
    "slot": "MainHand", "set": None, "tier": "Rare", "hides": [],
    "held": {"grip": "Hand", "kind": "one-hand-blade", "ranged": False, "socket": "grip", "secondHand": None,
             "flame": None, "lengthMetres": 9.0, "gripRadius": 9.0},
    "icon": {"yaw": 1, "pitch": 2, "roll": 3, "omit": []},
    "colours": {"leather": (.125, .068, .043)},
    "texture": 128,
}
LAID = []


def _ring(y, radius, count):
    at = np.linspace(0, 2 * np.pi, count, endpoint=False)
    return np.stack([radius * np.cos(at), np.full(count, y), -radius * np.sin(at)], 1)


def charts(density):
    hand = kit.rigid("hand-r")
    around = _item.steps(16, density)
    grip = kit.loft("main.grip", "leather",
                    [_ring(y, .026, around) for y in np.linspace(-.1, .12, _item.steps(6, density))], hand)
    blade = kit.prism("main.blade", "steel", [(-.04, .13), (.04, .13), (0, .9)], (0, 0, 0), (1, 0, 0), (0, 1, 0),
                      .02, hand)
    return grip + blade


def lay(mesh):
    """On the flat of the blade: +Y turns to +Z, and the lowest point comes to y = 0."""
    turn = np.array([[1., 0, 0], [0, 0, -1], [0, 1, 0]])
    positions, normals = mesh.positions @ turn.T, mesh.normals @ turn.T
    positions = positions - (0, positions[:, 1].min(), 0)
    laid = replace(mesh, positions=positions, normals=normals)
    LAID.append((mesh, laid))
    return laid
'''

WORN = '''
from dataclasses import replace

import numpy as np

from contracts import artkit as kit
from equipment import _item

MARK = (.31, .12, .09)
FACTS = {
    "slot": "Body", "set": "plate", "tier": "Epic", "hides": ["chest", "belly"], "held": None,
    "icon": {"yaw": 0, "pitch": 10, "roll": 0, "omit": ["under"]},
    "colours": {"cloth": (.07, .078, .1)},
    "texture": 256,
}
LAID = []
PAINTED = []


def _rows(low, high, side, front):
    return [(0, low, 0, side, front), (0, high, 0, side, front)]


def charts(density):
    chest = kit.rigid("spine2")
    shirt = kit.plate("under.shirt", "cloth", _rows(1.45, 1.95, .24, .18), chest, layer=0, base=None, clear=0,
                      nu=_item.steps(20, density), nv=_item.steps(8, density))
    breast = kit.plate("main.breast", "steel", _rows(1.5, 1.9, .30, .23), chest, layer=0, base=None, clear=0,
                       nu=_item.steps(20, density), nv=_item.steps(8, density), arc=(-80, 80))

    def inside(u, v):  # in the middle of the left thigh, where only the body can shade it
        return np.stack([.103 + .06 * u, 1.05 - .06 * v, np.zeros_like(u)], -1)

    hidden = kit.sheet("main.hidden", "steel", _item.steps(4, density), _item.steps(4, density), inside, chest,
                       layer=0)
    return shirt + breast + hidden


def paint(painter):
    PAINTED.append(True)
    painter.fill("cloth", MARK)      # after the colours of FACTS, or they would cover it
    painter.ao(0., 1.)               # before the baked occlusion, which takes its place


def lay(mesh):
    """Without the soft layer, on its back."""
    kept = [(name, first, end) for name, first, end in mesh.parts if not name.startswith("under.")]
    faces = np.concatenate([mesh.faces[first:end] for _, first, end in kept])
    used, local = np.unique(faces, return_inverse=True)
    turn = np.array([[1., 0, 0], [0, 0, 1], [0, -1, 0]])
    positions, normals = mesh.positions[used] @ turn.T, mesh.normals[used] @ turn.T
    positions = positions - (0, positions[:, 1].min(), 0)
    parts, end = [], 0
    for name, first, last in kept:
        parts.append((name, end, end + last - first))
        end += last - first
    weights = type(mesh.weights)(mesh.weights.joints[used], mesh.weights.weights[used])
    laid = replace(mesh, positions=positions, normals=normals, uvs=mesh.uvs[used], faces=local.reshape(-1, 3),
                   weights=weights, parts=tuple(parts))
    LAID.append((mesh, laid))
    return laid
'''

MODULES = {"held.weapon.probe": HELD, "worn.body.probe": WORN}
PLATES = {"held.weapon.probe": 2, "worn.body.probe": 3}

failures: list[str] = []


def expect(condition: bool, message: str) -> None:
    if not condition:
        failures.append(message)


def made_up(name: str) -> types.ModuleType:
    module = types.ModuleType("made_up_" + name.replace(".", "_"))
    exec(compile(MODULES[name], name, "exec"), module.__dict__)
    return module


class Built:
    """One made-up item, built once: its module, its files and what they hold."""

    def __init__(self, name: str):
        from equipment import _item

        self.name = name
        self.module = made_up(name)
        self.outputs = _item.outputs(name, self.module)
        data = [output.data for output in self.outputs]
        self.glb, self.drop_glb = data[0], data[1]
        self.manifest = json.loads(data[2])
        self.asset, self.drop = kit.read_asset(self.glb), kit.read_asset(self.drop_glb)


built: dict[str, Built] = {}


def item(name: str) -> Built:
    if name not in built:
        built[name] = Built(name)
    return built[name]


def marker(data: bytes) -> dict:
    length = int.from_bytes(data[12:16], "little")
    return json.loads(data[20:20 + length])["asset"]["extras"]["dreamActor"]


def full_mesh(module):
    """The mesh of the full item, which still knows its charts; a file does not."""
    charts = module.charts(1.0)
    return kit.build_mesh(charts, kit.layout(charts, module.FACTS["texture"]))[0]


def texels(found, part: str, role: str) -> np.ndarray:
    """The pixels of `role` inside the atlas rectangle of one chart."""
    mesh = full_mesh(found.module)
    name, first, end = next(listed for listed in mesh.parts if listed[0] == part)
    uvs = mesh.uvs[mesh.faces[first:end].ravel()]
    pixels = found.asset.textures[role]
    low = np.floor(uvs.min(axis=0) * pixels.shape[0] + .5).astype(int)
    high = np.floor(uvs.max(axis=0) * pixels.shape[0] + .5).astype(int)
    return pixels[low[1]:high[1], low[0]:high[0]]


def chart_uvs(module) -> list[tuple[np.ndarray, np.ndarray]]:
    """The rectangle of every chart of the full item, as uv bounds."""
    mesh = full_mesh(module)
    return [(mesh.uvs[mesh.faces[first:end].ravel()].min(axis=0), mesh.uvs[mesh.faces[first:end].ravel()].max(axis=0))
            for _, first, end in mesh.parts]


# the cases --------------------------------------------------------------------------------------

def steps_are_rounded_and_never_below_two() -> None:
    from equipment import _item

    for n, density, wanted in ((12, 1.0, 12), (12, .5, 6), (5, .5, 3), (3, .25, 2), (2, .5, 2), (1, 1.0, 2),
                               (20, .5, 10)):
        found = _item.steps(n, density)
        expect(found == wanted and type(found) is int, f"steps({n}, {density}) is {found!r}, not {wanted}")


def three_files_in_their_order() -> None:
    for name in MODULES:
        found = item(name)
        wanted = [f"animations/equipment/{name}{end}" for end in (".glb", ".drop.glb", ".json")]
        paths = [output.path for output in found.outputs]
        expect(paths == wanted, f"{name}: files {paths}")
        kind = "held" if name.startswith("held.") else "worn"
        expect(marker(found.glb)["kind"] == kind, f"{name}: the model is of kind {marker(found.glb)['kind']}")
        expect(marker(found.drop_glb)["kind"] == "drop", f"{name}: the drop is of kind {marker(found.drop_glb)['kind']}")
        expect((found.asset.mesh.weights is None) == (kind == "held"), f"{name}: wrong weights for a {kind} item")
        expect(found.asset.second is None and found.drop.second is None, f"{name}: more than one draw")
        text = found.outputs[2].data
        expect(text == kit.json_bytes(found.manifest), f"{name}: the manifest is not what json_bytes writes")


def manifest_has_the_fields_of_the_contract() -> None:
    contract = kit.contract("item_manifest")
    for name in MODULES:
        found = item(name)
        slot = found.module.FACTS["slot"]
        flat = {}
        for key, value in found.manifest.items():
            if isinstance(value, dict):
                flat.update({f"{key}.{inner}": below for inner, below in value.items()})
            else:
                flat[key] = value
        wanted = {key for key, rule in contract["fields"].items() if slot in rule["for"]}
        expect(set(flat) == wanted, f"{name}: missing {sorted(wanted - set(flat))}, too many {sorted(set(flat) - wanted)}")
        kinds = {"string": str, "enum": str, "integer": int, "number": (int, float), "boolean": bool,
                 "strings": list, "vec3": list}
        for key in wanted & set(flat):
            rule, value = contract["fields"][key], flat[key]
            if value is None:
                expect(rule.get("nullable", False), f"{name}: {key} is null")
                continue
            expect(isinstance(value, kinds[rule["type"]]), f"{name}: {key} is {value!r}, not a {rule['type']}")
            if rule["type"] == "enum":
                expect(value in rule["values"], f"{name}: {key} is {value!r}")
        facts = found.module.FACTS
        for key, value in (("schema", "dream.equipment/1"), ("id", name), ("slot", slot), ("set", facts["set"]),
                           ("tier", facts["tier"]), ("hides", facts["hides"]), ("icon", facts["icon"])):
            expect(found.manifest.get(key) == value, f"{name}: {key} is {found.manifest.get(key)!r}, not {value!r}")


def measured_fields_come_from_the_finished_mesh() -> None:
    for name in MODULES:
        found = item(name)
        mesh, model = found.asset.mesh, found.manifest["model"]
        wanted = {"bytes": len(found.glb), "triangles": len(mesh.faces), "vertices": len(mesh.positions),
                  "plates": PLATES[name], "draws": 1, "texturePixels": found.asset.textures["base"].shape[0]}
        for key, value in wanted.items():
            expect(model[key] == value, f"{name}: model.{key} is {model[key]}, the file has {value}")
        expect(model["texturePixels"] == found.module.FACTS["texture"], f"{name}: the texture has another size")
        for key, value in (("min", mesh.positions.min(axis=0)), ("max", mesh.positions.max(axis=0))):
            expect(np.allclose(model[key], value, atol=1.5e-5), f"{name}: model.{key} is {model[key]}, not {value}")

        drop, positions = found.manifest["drop"], found.drop.mesh.positions
        expect(drop["bytes"] == len(found.drop_glb), f"{name}: drop.bytes is {drop['bytes']}")
        expect(drop["triangles"] == len(found.drop.mesh.faces), f"{name}: drop.triangles is {drop['triangles']}")
        radius = float(np.hypot(positions[:, 0], positions[:, 2]).max())
        height = float(positions[:, 1].max())
        expect(abs(drop["radius"] - radius) < 1.5e-5, f"{name}: drop.radius is {drop['radius']}, not {radius}")
        expect(abs(drop["height"] - height) < 1.5e-5, f"{name}: drop.height is {drop['height']}, not {height}")


def held_fields_are_measured_and_taken_over() -> None:
    held = item("held.weapon.probe").manifest["held"]
    expect(abs(held["lengthMetres"] - 1.0 / 1.408) < 2e-5, f"held.lengthMetres is {held['lengthMetres']}, not the mesh's")
    expect(abs(held["gripRadius"] - .026) < .001, f"held.gripRadius is {held['gripRadius']}, not the mesh's .026")
    facts = item("held.weapon.probe").module.FACTS["held"]
    for key in ("grip", "kind", "ranged", "socket", "secondHand", "flame"):
        expect(held[key] == facts[key], f"held.{key} is {held[key]!r}, not {facts[key]!r}")


def design_covers_plates_and_paint() -> None:
    for name in MODULES:
        found = item(name)
        design = kit.design_hash(found.module.charts(1.0), found.asset.textures)
        expect(found.manifest["design"] == design, f"{name}: design is not the hash of the charts and textures")
        expect(found.manifest["drop"]["from"] == found.manifest["design"], f"{name}: drop.from differs from design")


def paint_comes_after_fill_and_before_occlusion() -> None:
    found = item("worn.body.probe")
    expect(found.module.PAINTED == [True], f"paint was called {len(found.module.PAINTED)} times")
    colour = texels(found, "under.shirt", "base")[..., :3].reshape(-1, 3)
    mark = np.floor(np.asarray(found.module.MARK) * 255 + .5)
    expect((np.abs(colour - mark) <= 1).all(), f"the shirt is {np.median(colour, axis=0)}, paint gave {mark}")
    open_share = texels(found, "main.breast", "surface")[..., 0]
    expect(open_share.mean() > 100, f"the breast's occlusion is {open_share.mean():.0f} of 255: paint ran after it")
    blade = texels(item("held.weapon.probe"), "main.blade", "base")[..., :3]
    blade = blade[blade.any(axis=-1)]   # a triangle leaves a part of its rectangle unused
    steel = np.floor(np.asarray(kit.contract("actor_asset")["materials"]["steel"]["albedo"]) * 255 + .5)
    expect((np.abs(blade - steel) <= 1).all(), "a kind without a colour of its own does not have the table's")


def occlusion_is_against_the_item_and_the_body() -> None:
    found = item("worn.body.probe")
    hidden = texels(found, "main.hidden", "surface")[..., 0]
    expect(hidden.mean() < 40, f"a sheet inside the thigh is {hidden.mean():.0f} of 255 open: the body does not shade")
    held = texels(item("held.weapon.probe"), "main.grip", "surface")[..., 0]
    expect(held.min() < 255, "a held item is not shaded by itself")
    expect(held.mean() > 100, f"a held item is {held.mean():.0f} of 255 open: the body shades it")


def drop_is_the_thinned_item_laid_down_in_world_units() -> None:
    scale = 1.2 / kit.load_rig().height
    for name in MODULES:
        found = item(name)
        expect(len(found.module.LAID) == 1, f"{name}: lay was called {len(found.module.LAID)} times")
        given, laid = found.module.LAID[-1]
        thinned = found.module.charts(.5)
        mesh, _ = kit.build_mesh(thinned, kit.layout(found.module.charts(1.0), found.module.FACTS["texture"]))
        expect(given.faces.shape == mesh.faces.shape and np.allclose(given.positions, mesh.positions)
               and np.allclose(given.uvs, mesh.uvs), f"{name}: lay did not get the mesh of density .5 in the same atlas")
        expect(len(given.faces) < len(found.asset.mesh.faces), f"{name}: the drop is not thinner than the item")
        for (low, high), (part, first, end) in zip(chart_uvs(found.module), given.parts):
            uvs = given.uvs[given.faces[first:end].ravel()]
            expect((uvs >= low - 1e-6).all() and (uvs <= high + 1e-6).all(), f"{name}: {part} left its place")
        drop = found.drop.mesh
        expect(drop.weights is None, f"{name}: a drop with weights")
        expect(drop.positions.shape == laid.positions.shape
               and np.allclose(drop.positions, laid.positions * scale, atol=2e-5),
               f"{name}: the drop is not what lay returned, scaled by {scale:.5f}")
        expect(abs(drop.positions[:, 1].min()) < 2e-5, f"{name}: the drop does not lie on y = 0")


def drop_wears_the_tint_without_trim() -> None:
    for name in MODULES:
        found = item(name)
        full, drop = found.asset.textures, found.drop.textures
        expect(drop["base"].shape[0] == 128, f"{name}: the drop's base colour has {drop['base'].shape[0]} px")
        expect(drop["surface"].shape[0] <= 128, f"{name}: the drop's surface map has {drop['surface'].shape[0]} px")
        expect((drop["surface"][..., 3] == 0).all(), f"{name}: a drop with a trim mask")

        def sized(pixels, size):
            have = pixels.shape[0]
            if have >= size:
                share = have // size
                return pixels.reshape(size, share, size, share, -1).mean(axis=(1, 3))
            return pixels.repeat(size // have, 0).repeat(size // have, 1).astype(float)

        base = sized(full["base"], 128)[..., :3] / 255
        trim = sized(full["surface"], 128)[..., 3] / 255
        tint = actor_look.tint(found.module.FACTS["tier"])
        wanted = actor_look.tinted(base.reshape(-1, 3), trim.reshape(-1), tint).reshape(base.shape)
        wanted = np.minimum(wanted, .40)
        worst = np.abs(drop["base"][..., :3].astype(float) - wanted * 255).max()
        expect(worst <= 1.5, f"{name}: the drop's base colour is {worst:.1f} of 255 from the tinted item")
        expect(drop["base"][..., :3].max() <= 102, f"{name}: a channel of the drop is above .40")


CHILD = '''
import hashlib
import sys
sys.dont_write_bytecode = True
sys.path[:0] = [sys.argv[1], sys.argv[2]]
exec(open(sys.argv[3], encoding="utf-8").read())
from equipment import _family

print(" ".join(_family.assets()))
try:
    _family.build("held.weapon.none")
except ValueError:
    print("ValueError")
for name in _family.assets():
    for output in _family.build(name):
        print(output.path, hashlib.sha256(output.data).hexdigest())
'''


def the_family_loads_modules_by_path_and_builds_the_same_again() -> None:
    import hashlib

    wanted = [f"{output.path} {hashlib.sha256(output.data).hexdigest()}"
              for name in sorted(MODULES) for output in item(name).outputs]
    folder = Path(tempfile.mkdtemp(prefix="dream-item-"))
    try:
        family = folder / "equipment"
        family.mkdir()
        for source in ("_family.py", "_item.py"):
            shutil.copy(TOOLS / "equipment" / source, family / source)
        for name, text in MODULES.items():
            (family / f"{name}.py").write_text(text, encoding="utf-8")
        fake = folder / "look.txt"
        fake.write_text(FAKE_LOOK, encoding="utf-8")
        done = subprocess.run([sys.executable, "-c", CHILD, str(folder), str(TOOLS), str(fake)], cwd=folder,
                              capture_output=True, text=True, timeout=240)
        lines = done.stdout.splitlines()
        expect(done.returncode == 0, f"the child ended with {done.returncode}: {done.stderr.strip()[-400:]}")
        expect(lines[:2] == [" ".join(sorted(MODULES)), "ValueError"], f"the family answers {lines[:2]}")
        expect(lines[2:] == wanted, "a second build in another process, loaded by path, gives other files")
    finally:
        shutil.rmtree(folder, ignore_errors=True)


CASES = (steps_are_rounded_and_never_below_two, three_files_in_their_order, manifest_has_the_fields_of_the_contract,
         measured_fields_come_from_the_finished_mesh, held_fields_are_measured_and_taken_over,
         design_covers_plates_and_paint, paint_comes_after_fill_and_before_occlusion,
         occlusion_is_against_the_item_and_the_body, drop_is_the_thinned_item_laid_down_in_world_units,
         drop_wears_the_tint_without_trim, the_family_loads_modules_by_path_and_builds_the_same_again)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN", help="only the cases whose name matches")
    options = parser.parse_args()
    cases = [case for case in CASES if options.only is None or fnmatch.fnmatch(case.__name__, options.only)]
    if not cases:
        print(f"no case matches {options.only}")
        return 2
    exec(FAKE_LOOK, {})
    for case in cases:
        try:
            case()
        except Exception as error:  # one broken case must not hide the others
            failures.append(f"{case.__name__}: {type(error).__name__}: {' '.join(str(error).split())}")
    for failure in failures:
        print("FAIL", failure)
    print(f"item steps: {len(failures)} problems in {len(cases)} cases")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
